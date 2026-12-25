using System;
using System.Linq;
using DacEqSwitcher;

// The sliders' EQ model: every filter form Equalizer APO's editor offers, written back so it
// sounds exactly like the original line; mode/centre-corner switches that keep the sound;
// whole files with Left/Right blocks and other commands; automatic preamp.
static class MT
{
    static int fails;
    static void Check(bool ok, string what) { if (!ok) fails++; Console.WriteLine((ok ? "ok    " : "FAIL  ") + what); }

    static double Diff(string a, string b, double rate = 48000)
    {
        var ra = EqText.Analyse(a, 600, 10, 23000, "", rate);
        var rb = EqText.Analyse(b, 600, 10, 23000, "", rate);
        double d = 0;
        for (int i = 0; i < ra.L.Length; i++)
        {
            if (Math.Max(ra.L[i], rb.L[i]) > -40) d = Math.Max(d, Math.Abs(ra.L[i] - rb.L[i]));   // deep in a filter's skirt tiny rounding looks big in dB
            if (Math.Max(ra.R[i], rb.R[i]) > -40) d = Math.Max(d, Math.Abs(ra.R[i] - rb.R[i]));
        }
        return d;
    }

    static int Main()
    {
        string[] lines =
        {
            "Filter: ON PK Fc 1000 Hz Gain -3 dB Q 1.41",
            "Filter: ON PEQ Fc 250 Hz Gain 4.5 dB BW Oct 0.8",
            "Filter: ON Modal Fc 63 Hz Gain -6 dB Q 8",
            "Filter 3: ON PK Fc 1234,5 Hz Gain 2 dB Q 0.7",
            "Filter: ON LSC Fc 105 Hz Gain 5.5 dB Q 0.71",
            "Filter: ON HSC Fc 10000 Hz Gain -4 dB Q 0.7",
            "Filter: ON LS Fc 120 Hz Gain 6 dB",
            "Filter: ON HS Fc 8000 Hz Gain 3 dB",
            "Filter: ON LS 6dB Fc 200 Hz Gain 4 dB",
            "Filter: ON HS 12 dB Fc 5000 Hz Gain -5 dB",
            "Filter: ON LSC 9 dB Fc 90 Hz Gain 6 dB",
            "Filter: ON LS Fc 100 Hz Gain 4 dB Q 0.9",
            "Filter: ON LP Fc 18000 Hz",
            "Filter: ON LPQ Fc 15000 Hz Q 1.2",
            "Filter: ON HP Fc 30 Hz",
            "Filter: ON HPQ Fc 25 Hz Q 0.5",
            "Filter: ON BP Fc 1000 Hz",
            "Filter: ON BP Fc 1000 Hz Q 2",
            "Filter: ON BP Fc 1000 Hz BW Oct 1.5",
            "Filter: ON NO Fc 60 Hz",
            "Filter: ON NO Fc 60 Hz Q 10",
            "Filter: ON AP Fc 500 Hz Q 0.7",
            "Filter: ON AP Fc 500 Hz BW Oct 2",
            "Filter: OFF PK Fc 1000 Hz Gain 9 dB Q 1",
        };
        foreach (var l in lines)
        {
            var f = EqFilter.Parse(l);
            if (f == null) { Check(false, "parsed: " + l); continue; }
            f.Original = null;
            string built = f.Line();
            Check(Diff(l, built) < 1e-6, "written back as it sounds: " + l + "  ->  " + built);
            var again = EqFilter.Parse(built);
            Check(again != null && again.Type == f.Type && again.Mode == f.Mode && again.Corner == f.Corner && again.On == f.On, "reads back the same form: " + built);
        }
        foreach (var l in new[] { "Filter: ON IIR Order 1 Coefficients 1 0 1 0", "Filter: ON PK Fc 1000 Hz Gain `g` dB Q 1", "Filter: ON PK Fc 1000 Hz Gain 3 dB", "Filter: ON XYZ Fc 1 Hz" })
            Check(EqFilter.Parse(l) == null, "left as text: " + l);

        // ---- switching how a value is given keeps the sound
        Func<string, Action<EqFilter>, string> after = (l, act) => { var f = EqFilter.Parse(l); act(f); return f.Line(); };
        var cases = new[]
        {
            Tuple.Create("Filter: ON PK Fc 1000 Hz Gain -3 dB Q 1.41", (Action<EqFilter>)(f => f.SetMode('B')), "peak Q -> bandwidth"),
            Tuple.Create("Filter: ON PK Fc 1000 Hz Gain -3 dB BW Oct 1", (Action<EqFilter>)(f => f.SetMode('Q')), "peak bandwidth -> Q"),
            Tuple.Create("Filter: ON LSC Fc 105 Hz Gain 5.5 dB Q 0.71", (Action<EqFilter>)(f => f.SetMode('S')), "shelf Q -> slope"),
            Tuple.Create("Filter: ON LSC 9 dB Fc 90 Hz Gain 6 dB", (Action<EqFilter>)(f => f.SetMode('Q')), "shelf slope -> Q"),
            Tuple.Create("Filter: ON LS Fc 120 Hz Gain 6 dB", (Action<EqFilter>)(f => f.SetMode('S')), "shelf fixed -> slope"),
            Tuple.Create("Filter: ON LS Fc 120 Hz Gain 6 dB", (Action<EqFilter>)(f => f.SetMode('Q')), "shelf fixed -> Q"),
            Tuple.Create("Filter: ON LSC Fc 105 Hz Gain 5.5 dB Q 0.71", (Action<EqFilter>)(f => f.SetCorner(true)), "low shelf centre -> corner"),
            Tuple.Create("Filter: ON HS 12 dB Fc 5000 Hz Gain -5 dB", (Action<EqFilter>)(f => f.SetCorner(false)), "high shelf corner -> centre"),
            Tuple.Create("Filter: ON HS Fc 8000 Hz Gain 3 dB", (Action<EqFilter>)(f => f.SetCorner(true)), "high shelf fixed centre -> corner"),
            Tuple.Create("Filter: ON BP Fc 1000 Hz Q 2", (Action<EqFilter>)(f => f.SetMode('B')), "band-pass Q -> bandwidth"),
        };
        foreach (var c in cases)
        {
            string b = after(c.Item1, c.Item2);
            double d = Diff(c.Item1, b);
            Check(d < 0.02, c.Item3 + " keeps the sound (max " + d.ToString("0.0000") + " dB): " + b);
        }
        var t = EqFilter.Parse("Filter: ON PK Fc 1000 Hz Gain -3 dB Q 1.41");
        t.SetType(FilterType.LowPass);
        Check(t.Line() == "Filter: ON LP Fc 1000 Hz", "peak -> low-pass: " + t.Line());
        t.SetType(FilterType.LowShelf);
        Check(t.Line() == "Filter: ON LSC Fc 1000 Hz Gain -3 dB Q 0.71", "low-pass -> low shelf keeps Fc and gain: " + t.Line());
        t.SetType(FilterType.HighShelf);
        Check(t.Line() == "Filter: ON HSC Fc 1000 Hz Gain -3 dB Q 0.71", "low shelf -> high shelf: " + t.Line());
        foreach (FilterType ty in Enum.GetValues(typeof(FilterType)))
        {
            var f = new EqFilter { Original = null };
            f.SetType(ty);
            foreach (var m in f.Modes())
            {
                f.SetMode(m);
                var r = EqFilter.Parse(f.Line());
                Check(r != null && r.Type == ty && r.Mode == m, EqFilter.TypeNames[(int)ty] + " / " + EqFilter.ModeName(m) + ": " + f.Line());
            }
        }

        // ---- the sliders show only Q: an imported bandwidth / slope / default width
        foreach (var l in new[] { "Filter: ON PK Fc 1000 Hz Gain -3 dB BW Oct 1", "Filter: ON HS 12 dB Fc 5000 Hz Gain -5 dB",
                                  "Filter: ON LSC 9 dB Fc 90 Hz Gain 6 dB", "Filter: ON LP Fc 18000 Hz", "Filter: ON NO Fc 60 Hz", "Filter: ON BP Fc 1000 Hz BW Oct 1.5" })
        {
            var f = EqFilter.Parse(l);
            double eq = f.EquivalentQ();
            f.UseQ();
            Check(f.Line() == l, "shown as Q " + eq.ToString("0.###") + ", line untouched until edited: " + l);
            Check(Diff(l, "Filter: ON " + EqFilter.Parse(l).Line().Split(new[] { "ON " }, StringSplitOptions.None)[1]) < 1e-9 && f.Mode == 'Q', "now held as a Q");
            f.SetFc(f.Fc);   // no change: still the original line
            var g = f.Clone(); g.SetGain(g.Gain + 0); g.Original = null;
            Check(Diff(l, g.Line()) < 0.002 && g.Line().Contains(" Q ") && !g.Line().Contains("BW") , "written as Q once edited, same sound: " + g.Line());
        }
        var bw1 = EqFilter.Parse("Filter: ON PK Fc 1000 Hz Gain -3 dB BW Oct 1");
        Check(Math.Abs(bw1.EquivalentQ() - 1.414) < 0.01, "1 octave is Q " + bw1.EquivalentQ().ToString("0.000") + " (about 1.41)");

        // ---- whole EQs
        string autoeq = "Preamp: -6.4 dB\r\nFilter 1: ON LSC Fc 105 Hz Gain 5.5 dB Q 0.70\r\nFilter 2: ON PK Fc 3000 Hz Gain -2.1 dB Q 1.4\r\nFilter 3: ON HSC Fc 10000 Hz Gain 4 dB Q 0.7\r\n";
        string why;
        var doc = EqDoc.Parse(autoeq, out why);
        Check(doc != null && doc.Blocks[0].Preamp == -6.4 && doc.Blocks[0].Filters.Count == 3 && doc.Blocks.Count == 1, "an AutoEQ file: preamp and three filters, all channels");
        Check(Diff(autoeq, doc.ToText()) < 1e-9, "written back unchanged in sound");
        string lr = "# measured with a coupler\r\nPreamp: -3 dB\r\nFilter: ON PK Fc 100 Hz Gain 2 dB Q 1\r\nGraphicEQ: 20 0; 1000 -2; 20000 0\r\nChannel: L\r\n# left bud\r\nFilter: ON PK Fc 5000 Hz Gain -4 dB Q 3\r\nChannel: R\r\nPreamp: -0.5 dB\r\nFilter: ON PK Fc 6000 Hz Gain 2 dB Q 2\r\nDelay: 0.1 ms\r\nChannel: all\r\n";
        doc = EqDoc.Parse(lr, out why);
        Check(doc != null && doc.Blocks.Count == 3 && doc.Blocks[1].Channel == "L" && doc.Blocks[2].Channel == "R" && doc.Blocks[1].Filters.Count == 1 && doc.Blocks[2].Preamp == -0.5
              && doc.Blocks[0].Other.Any(l => l.StartsWith("GraphicEQ")) && doc.Blocks[2].Other.Any(l => l.StartsWith("Delay")), "Left and Right blocks, per-channel preamp, other commands kept");
        Check(doc.Header.Contains("# measured with a coupler") && doc.Blocks[1].Filters[0].Comments.Contains("# left bud"), "comments kept with what they describe");
        Check(Diff(lr, doc.ToText()) < 1e-9, "Left/Right EQ written back unchanged in sound");
        var d2 = EqDoc.Parse(doc.ToText(), out why);
        Check(d2 != null && d2.ToText() == doc.ToText(), "reading and writing again changes nothing");
        Check(EqDoc.Parse("Copy: L=R R=L\r\nFilter: ON PK Fc 1000 Hz Gain 1 dB Q 1", out why) == null && why.Contains("Copy"), "an EQ that mixes channels stays text-only: " + why);
        Check(EqDoc.Parse("Channel: C\r\nPreamp: -1 dB", out why) == null, "an EQ for other channels stays text-only: " + why);
        var fresh = new EqDoc();
        fresh.Blocks.Add(new EqBlock { Channel = "L" });
        Check(fresh.ToText().Trim() == "", "an added but empty Left tab writes nothing");
        fresh.Blocks[1].Filters.Add(new EqFilter { Fc = 2000, Gain = 3, Q = 2 });
        Check(fresh.ToText().Contains("Channel: L") && EqDoc.Parse(fresh.ToText(), out why).Blocks[1].Filters.Count == 1, "a Left filter goes under Channel: L");

        // ---- several tabs for the same channel, in order
        var multi = new EqDoc();
        multi.Blocks[0].Filters.Add(new EqFilter { Fc = 100, Gain = 2, Q = 1 });
        multi.Blocks.Add(new EqBlock { Channel = "L", Filters = { new EqFilter { Fc = 3000, Gain = -2, Q = 2 } } });
        multi.Blocks.Add(new EqBlock { Channel = "all", Filters = { new EqFilter { Fc = 8000, Gain = 1, Q = 1 } } });
        multi.Blocks.Add(new EqBlock { Channel = "L", Filters = { new EqFilter { Fc = 5000, Gain = 4, Q = 3 } } });
        string mt = multi.ToText();
        var back = EqDoc.Parse(mt, out why);
        Check(back != null && string.Join(",", back.Blocks.Select(b => b.Channel)) == "all,L,all,L" && back.ToText() == mt,
              "All, Left, All, Left stay four tabs in order: " + mt.Replace("\r\n", " | "));
        Check(mt.TrimEnd().EndsWith("Channel: all"), "the file ends back on all channels");
        string merged = "Filter: ON PK Fc 100 Hz Gain 2 dB Q 1\r\nFilter: ON PK Fc 8000 Hz Gain 1 dB Q 1\r\nChannel: L\r\nFilter: ON PK Fc 3000 Hz Gain -2 dB Q 2\r\nFilter: ON PK Fc 5000 Hz Gain 4 dB Q 3\r\nChannel: all";
        Check(Diff(mt, merged) < 1e-9, "and sound the same as one All and one Left with those filters");

        // ---- automatic preamp
        foreach (var txt in new[]
        {
            "Filter: ON PK Fc 1000 Hz Gain 6 dB Q 1",
            "Filter: ON LSC Fc 100 Hz Gain 6 dB Q 0.7\r\nFilter: ON PK Fc 150 Hz Gain 4 dB Q 1",
            "Filter: ON PK Fc 3000 Hz Gain 12 dB Q 30",
            "Filter: ON HS Fc 15000 Hz Gain 8 dB",
            "Channel: L\r\nFilter: ON PK Fc 5000 Hz Gain 5 dB Q 2\r\nChannel: R\r\nFilter: ON PK Fc 5000 Hz Gain 2 dB Q 2\r\nChannel: all",
            "Filter: ON PK Fc 1000 Hz Gain -6 dB Q 1",
        })
        {
            double pre = EqDoc.AutoPreampFor(txt, "", 48000);
            double peakAfter = EqDoc.PeakDb("Preamp: " + EqFilter.Num(pre, 2) + " dB\r\n" + txt, "", 48000);
            Check(peakAfter <= 1e-6 && (pre == 0 || peakAfter > -0.1), "automatic preamp " + pre + " dB leaves the loudest frequency at " + peakAfter.ToString("0.000") + " dB: " + txt.Replace("\r\n", " | "));
        }
        double naive = 6 + 4;   // adding up gains (what simple EQs do) overshoots for overlapping filters
        double real = -EqDoc.AutoPreampFor("Filter: ON LSC Fc 100 Hz Gain 6 dB Q 0.7\r\nFilter: ON PK Fc 150 Hz Gain 4 dB Q 1", "", 48000);
        Check(real < naive && real > 6, "overlapping filters are measured, not added up (" + real + " dB, not " + naive + ")");

        Console.WriteLine(fails == 0 ? "EQ model: all checks passed" : "EQ model: " + fails + " FAILED");
        return fails;
    }
}
