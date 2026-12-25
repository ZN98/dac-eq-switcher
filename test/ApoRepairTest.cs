using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Win32;
using DacEqSwitcher;

// Equalizer APO on a reconnected DAC: detection, and the repair (a port of Equalizer APO's
// DeviceAPOInfo install) against a stand-in registry, for each install mode Equalizer APO uses.
static class AR
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) fails++; Console.WriteLine((ok ? "ok    " : "FAIL  ") + what); }

    const string Root = @"Software\DacEqTest\HKLM";
    const string Render = Root + @"\SOFTWARE\Microsoft\Windows\CurrentVersion\MMDevices\Audio\Render";
    const string Child = Root + @"\SOFTWARE\EqualizerAPO\Child APOs";
    const string LFX = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},1", GFX = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},2",
                 SFX = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},5", MFX = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},6", EFX = "{d04e05a6-594b-4fb6-a80d-01af5eed7d1d},7";
    const string SMODES = "{d3993a3f-99c2-4402-b5ec-a92a0367664b},5", MMODES = "{d3993a3f-99c2-4402-b5ec-a92a0367664b},6", EMODES = "{d3993a3f-99c2-4402-b5ec-a92a0367664b},7";
    const string DISABLE = "{1da5d803-d492-4edd-8c23-e0c0ffee7f0e},5";
    const string OLD = "{11111111-1111-1111-1111-111111111111}", NEW = "{22222222-2222-2222-2222-222222222222}", OTHER = "{33333333-3333-3333-3333-333333333333}";
    const string DRIVER_SFX = "{AAAAAAAA-0000-0000-0000-000000000001}", DRIVER_MFX = "{AAAAAAAA-0000-0000-0000-000000000002}";

    static void Endpoint(string guid, int state, string device, string connection, Action<RegistryKey> fx)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(Render + "\\" + guid))
        {
            k.SetValue("DeviceState", state, RegistryValueKind.DWord);
            using (var p = k.CreateSubKey("Properties"))
            {
                p.SetValue("{b3f8fa53-0004-438e-9003-51a46e139bfc},6", device);
                p.SetValue("{a45c254e-df1c-4efd-8020-67d146a850e0},2", connection);
            }
            if (fx != null) using (var f = k.CreateSubKey("FxProperties")) fx(f);
        }
    }

    static void ChildApo(string guid, string pre, string post, string version = "2", bool silent = false, bool noAdjust = false)
    {
        using (var k = Registry.CurrentUser.CreateSubKey(Child + "\\" + guid))
        {
            if (version != null) k.SetValue("Version", version);
            k.SetValue("PreMixChild", pre);
            k.SetValue("PostMixChild", post);
            k.SetValue("AllowSilentBufferModification", silent ? "true" : "false");
            if (noAdjust) k.SetValue("DisableAutomaticAdjustment", "true");
        }
    }

    static object Fx(string guid, string name) { using (var k = Registry.CurrentUser.OpenSubKey(Render + "\\" + guid + "\\FxProperties")) return k == null ? null : k.GetValue(name); }
    static object Ch(string guid, string name) { using (var k = Registry.CurrentUser.OpenSubKey(Child + "\\" + guid)) return k == null ? null : k.GetValue(name); }
    static void Reset() { try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\DacEqTest"); } catch { } Registered(); }

    // Equalizer APO itself, as its installer registers it with Windows
    static void Registered()
    {
        foreach (var g in new[] { ApoDevices.PreMixGuid, ApoDevices.PostMixGuid })
        {
            Registry.CurrentUser.CreateSubKey(Root + @"\SOFTWARE\Classes\AudioEngine\AudioProcessingObjects\" + g).Dispose();
            Registry.CurrentUser.CreateSubKey(Root + @"\SOFTWARE\Classes\CLSID\" + g).Dispose();
        }
    }

    static int Helper(string exe, string args)
    {
        var p = Process.Start(new ProcessStartInfo("mono", "\"" + exe + "\" --eapo-repair " + args) { UseShellExecute = false });
        p.WaitForExit();
        return p.ExitCode;
    }

    // the DAC was set up with Equalizer APO in one mode; it comes back as a new device carrying the driver's own effects
    static void Scenario(string mode)
    {
        Reset();
        Endpoint(OLD, 4, "DX1 II", "Speakers", f =>
        {
            if (mode == "lfx") { f.SetValue(LFX, ApoDevices.PreMixGuid); f.SetValue(GFX, ApoDevices.PostMixGuid); }
            else if (mode == "sfx-mfx") { f.SetValue(SFX, ApoDevices.PreMixGuid); f.SetValue(MFX, ApoDevices.PostMixGuid); }
            else { f.SetValue(SFX, ApoDevices.PreMixGuid); f.SetValue(EFX, ApoDevices.PostMixGuid); }
        });
        ChildApo(OLD, DRIVER_SFX, mode == "lfx" ? "" : DRIVER_MFX, silent: mode == "sfx-efx", noAdjust: mode == "sfx-efx");
        Endpoint(NEW, 1, "DX1 II", "Speakers", f =>
        {
            f.SetValue(SFX, DRIVER_SFX); f.SetValue(MFX, DRIVER_MFX); f.SetValue(DISABLE, 1, RegistryValueKind.DWord);
            f.SetValue(SMODES, new[] { "{AAAA}" }, RegistryValueKind.MultiString);
        });
        Endpoint(OTHER, 1, "Realtek(R) Audio", "Speakers", f => f.SetValue(SFX, ApoDevices.PreMixGuid));
    }

    static int Main(string[] args)
    {
        Environment.SetEnvironmentVariable("DACEQ_TEST_HKLM", Root);
        string data = Path.Combine(Path.GetTempPath(), "daceq-repair-" + Guid.NewGuid().ToString("N"));
        Environment.SetEnvironmentVariable("DACEQ_DATA", data);
        string exe = args[0];

        // ---- detection
        Scenario("sfx-mfx");
        var st = ApoDevices.Check("Topping DX1 II");
        Check(st.NeedsFix && st.Missing.Guid == NEW && st.Template != null && st.Template.Guid == OLD,
              "a reconnected DAC on a new Windows device without Equalizer APO is found, with its earlier device to copy from");
        Check(st.Dac.Count == 2, "only the DAC's devices are considered (not the PC's other speakers)");

        // ---- repair, Equalizer APO's default mode on Windows 10/11 (SFX/MFX)
        string msg;
        int code = ApoDevices.Repair(NEW, OLD, null, out msg);
        Check(code == ApoDevices.Ok, "repair (SFX/MFX) returns ok" + (msg != null ? ": " + msg : ""));
        Check((string)Fx(NEW, SFX) == ApoDevices.PreMixGuid && (string)Fx(NEW, MFX) == ApoDevices.PostMixGuid && Fx(NEW, EFX) == null,
              "Equalizer APO is in the new device's SFX and MFX slots");
        Check(((string[])Fx(NEW, SMODES))[0] == "{AAAA}" && ((string[])Fx(NEW, MMODES))[0] == "{C18E2F7E-933D-4965-B7D1-1EEF228D2AF3}",
              "processing modes: kept where the driver had them, default where it didn't");
        Check(Fx(NEW, DISABLE) == null, "audio enhancements are switched back on, as Device Selector does");
        Check((string)Ch(NEW, SFX) == DRIVER_SFX && (string)Ch(NEW, MFX) == DRIVER_MFX && (string)Ch(NEW, LFX) == "!VALUE" && (string)Ch(NEW, GFX) == "!VALUE" && (string)Ch(NEW, EFX) == "!VALUE",
              "the driver's own effects are recorded so Equalizer APO can chain and later restore them");
        Check((string)Ch(NEW, "PreMixChild") == DRIVER_SFX && (string)Ch(NEW, "PostMixChild") == DRIVER_MFX,
              "the driver's effects still run inside Equalizer APO, as they did on the earlier device");
        Check((string)Ch(NEW, "Version") == "2" && (string)Ch(NEW, "AllowSilentBufferModification") == "false" && Ch(NEW, "DisableAutomaticAdjustment") == null,
              "the earlier device's options are copied");
        Check(!ApoDevices.Check("Topping DX1 II").NeedsFix, "afterwards the DAC is reported as fine");
        Check((string)Fx(OLD, SFX) == ApoDevices.PreMixGuid && (string)Fx(OTHER, SFX) == ApoDevices.PreMixGuid, "the earlier device and other devices are untouched");

        // ---- LFX/GFX mode
        Scenario("lfx");
        code = ApoDevices.Repair(NEW, OLD, null, out msg);
        Check(code == ApoDevices.Ok && (string)Fx(NEW, LFX) == ApoDevices.PreMixGuid && (string)Fx(NEW, GFX) == ApoDevices.PostMixGuid
              && Fx(NEW, SFX) == null && Fx(NEW, MFX) == null, "LFX/GFX mode: Equalizer APO in LFX/GFX, the driver's SFX/MFX moved inside it");
        Check((string)Ch(NEW, "PreMixChild") == DRIVER_SFX && (string)Ch(NEW, "PostMixChild") == "", "LFX/GFX mode: pre-mix chains the driver's effect, post-mix as before (none)");

        // ---- SFX/EFX mode with non-default options
        Scenario("sfx-efx");
        code = ApoDevices.Repair(NEW, OLD, null, out msg);
        Check(code == ApoDevices.Ok && (string)Fx(NEW, SFX) == ApoDevices.PreMixGuid && (string)Fx(NEW, EFX) == ApoDevices.PostMixGuid
              && (string)Fx(NEW, MFX) == DRIVER_MFX, "SFX/EFX mode: Equalizer APO in SFX/EFX, the driver's MFX left alone");
        Check((string)Ch(NEW, "AllowSilentBufferModification") == "true" && (string)Ch(NEW, "DisableAutomaticAdjustment") == "true",
              "SFX/EFX mode: troubleshooting options copied");

        // ---- a device with no effects key yet: created, as Device Selector does
        Scenario("sfx-mfx");
        using (var k = Registry.CurrentUser.OpenSubKey(Render + "\\" + NEW, true)) k.DeleteSubKeyTree("FxProperties");
        code = ApoDevices.Repair(NEW, OLD, null, out msg);
        Check(code == ApoDevices.Ok && (string)Fx(NEW, SFX) == ApoDevices.PreMixGuid && (string)Fx(NEW, MFX) == ApoDevices.PostMixGuid
              && (string)Fx(NEW, "{b725f130-47ef-101a-a5f1-02608c9eebac},10") == "Equalizer APO",
              "a device with no effects key gets one, with Equalizer APO in it" + (msg != null ? ": " + msg : ""));
        Check(new[] { LFX, GFX, SFX, MFX, EFX }.All(n => (string)Ch(NEW, n) == "!KEY") && (string)Ch(NEW, "PreMixChild") == "" && (string)Ch(NEW, "PostMixChild") == "",
              "there were no driver effects to keep, and Equalizer APO is told so (uninstalling removes the key again)");
        Scenario("sfx-mfx");
        ChildApo(OLD, DRIVER_SFX, DRIVER_MFX, version: "3");
        Check(ApoDevices.Repair(NEW, OLD, null, out msg) == ApoDevices.NoTemplate && Ch(NEW, "Version") == null,
              "an installation format this app doesn't know isn't copied: " + msg);

        // ---- removed from the same device (a Windows or driver update, an uninstall): no earlier device to copy
        Reset();
        Endpoint(NEW, 1, "TOPPING DX1 II", "Speakers", f => { f.SetValue(SFX, DRIVER_SFX); f.SetValue(MFX, DRIVER_MFX); });
        ChildApo(NEW, DRIVER_SFX, DRIVER_MFX);   // what the old installation left behind
        st = ApoDevices.Check("Topping DX1 II");
        Check(st.NeedsFix && st.Missing.Guid == NEW && st.Template == null, "Equalizer APO removed from the DAC's current device is noticed");
        var remembered = new ApoDevices.InstallState { Mode = 1, PreMix = true, PostMix = true, UseOriginalPre = true, UseOriginalPost = false, AllowSilent = true, AutoAdjust = false };
        Check(ApoDevices.InstallState.Parse(remembered.ToString()).ToString() == remembered.ToString(), "the remembered setup reads back the same: " + remembered);
        Check(Helper(exe, NEW + " - /tmp " + remembered) == ApoDevices.Ok, "the elevated helper puts it back the way it was remembered");
        Check((string)Fx(NEW, SFX) == ApoDevices.PreMixGuid && (string)Fx(NEW, MFX) == ApoDevices.PostMixGuid && Fx(NEW, EFX) == null
              && (string)Ch(NEW, "PreMixChild") == DRIVER_SFX && (string)Ch(NEW, "PostMixChild") == ""
              && (string)Ch(NEW, "AllowSilentBufferModification") == "true" && (string)Ch(NEW, "DisableAutomaticAdjustment") == "true",
              "remembered setup: SFX/MFX, the driver's pre-mix effect chained, its post-mix not, both options as they were");
        string why;
        Check(ApoDevices.ReadState(NEW, out why).ToString() == remembered.ToString(), "and reading it back gives the same setup");
        Check(!ApoDevices.Check("Topping DX1 II").NeedsFix, "afterwards the DAC is reported as fine");
        var core = new AppCore();
        core.CheckApoDevice(true);
        Check(core.Settings.ApoInstall == remembered.ToString(), "the app remembers how Equalizer APO is set up on the DAC while it works");
        core.Dispose();
        var core2 = new AppCore();
        Check(core2.Settings.ApoInstall == remembered.ToString(), "and keeps it across restarts");
        core2.Dispose();

        // ---- nothing remembered either: Equalizer APO's own defaults for a new device
        Reset();
        Endpoint(NEW, 1, "TOPPING DX1 II", "Speakers", f => { f.SetValue(SFX, DRIVER_SFX); f.SetValue(MFX, DRIVER_MFX); });
        Check(Helper(exe, NEW + " - /tmp -") == ApoDevices.Ok, "with nothing remembered, the elevated helper installs Equalizer APO's defaults");
        Check((string)Fx(NEW, SFX) == ApoDevices.PreMixGuid && (string)Fx(NEW, EFX) == ApoDevices.PostMixGuid && (string)Fx(NEW, MFX) == DRIVER_MFX
              && (string)Ch(NEW, "PreMixChild") == DRIVER_SFX && (string)Ch(NEW, "PostMixChild") == ""
              && (string)Ch(NEW, "AllowSilentBufferModification") == "false" && Ch(NEW, "DisableAutomaticAdjustment") == null,
              "defaults: SFX/EFX as Device Selector picks on Windows 10/11 (the driver's SFX chained inside, its MFX left running in its slot)");
        Reset();
        Endpoint(NEW, 1, "TOPPING DX1 II", "Speakers", f => f.SetValue(LFX, DRIVER_SFX));
        var d = ApoDevices.DefaultState(NEW);
        Check(d.Mode == 0 && d.PreMix && d.PostMix, "defaults: LFX/GFX when the driver only has LFX/GFX effects (as Device Selector)");
        Reset();
        Endpoint(NEW, 1, "TOPPING DX1 II", "Speakers", null);
        Check(Helper(exe, NEW + " - /tmp -") == ApoDevices.Ok && (string)Fx(NEW, SFX) == ApoDevices.PreMixGuid && (string)Fx(NEW, EFX) == ApoDevices.PostMixGuid,
              "defaults on a device with no effects key at all");

        // ---- Equalizer APO itself not installed: the device is left alone
        Reset();
        Registry.CurrentUser.DeleteSubKeyTree(Root + @"\SOFTWARE\Classes");
        Endpoint(NEW, 1, "TOPPING DX1 II", "Speakers", f => f.SetValue(SFX, DRIVER_SFX));
        Check(!ApoDevices.ApoRegistered() && ApoDevices.Install(NEW, ApoDevices.DefaultState(NEW), null, out msg) == ApoDevices.NotInstalled
              && (string)Fx(NEW, SFX) == DRIVER_SFX, "without Equalizer APO registered with Windows, the device isn't touched (it would lose its sound)");
        Check(ApoDevices.InstallState.Parse("mode=9;pre=1;post=1;opre=1;opost=1;silent=0;auto=1") == null && ApoDevices.InstallState.Parse("junk") == null
              && ApoDevices.InstallState.Parse("mode=1;pre=0;post=0;opre=1;opost=1;silent=0;auto=1") == null, "bad remembered setups are refused");
        Reset();
        Endpoint(OLD, 4, "DX1 II", "Speakers", f => f.SetValue(SFX, ApoDevices.PreMixGuid));
        Check(!ApoDevices.Check("Topping DX1 II").NeedsFix, "nothing is reported while the DAC is unplugged");
        Reset();
        Endpoint(NEW, 1, "DX1 II", "Speakers", f => f.SetValue(MFX, ApoDevices.PostMixGuid));
        Check(!ApoDevices.Check("Topping DX1 II").NeedsFix, "nothing is reported when Equalizer APO is on the DAC");

        // ---- the elevated entry point only accepts device GUIDs
        Scenario("sfx-mfx");
        Check(Helper(exe, "\"" + NEW + "\\..\\x\" " + OLD + " /tmp") == ApoDevices.Failed && Fx(NEW, SFX) as string == DRIVER_SFX, "the elevated helper rejects anything but device GUIDs");
        Check(Helper(exe, NEW + " " + OLD + " /tmp junk") == ApoDevices.Failed && Fx(NEW, SFX) as string == DRIVER_SFX, "and anything but a valid setup");
        Check(Helper(exe, NEW + " " + OLD + " /tmp") == ApoDevices.Ok && (string)Fx(NEW, SFX) == ApoDevices.PreMixGuid, "the elevated helper repairs the device (2.5's arguments)");
        Scenario("sfx-mfx");
        Check(Helper(exe, NEW + " " + OLD + " /tmp " + remembered) == ApoDevices.Ok && (string)Fx(NEW, MFX) == ApoDevices.PostMixGuid
              && (string)Ch(NEW, "PostMixChild") == DRIVER_MFX, "an earlier device's setup wins over the remembered one (it's the same DAC's latest)");

        Reset();
        try { Directory.Delete(data, true); } catch { }
        Console.WriteLine(fails == 0 ? "Equalizer APO device repair: all checks passed" : "Equalizer APO device repair: " + fails + " FAILED");
        return fails;
    }
}
