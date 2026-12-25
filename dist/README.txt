DAC EQ Switcher
===============

Switches your Equalizer APO EQ automatically when you change a setting on your
Topping DAC: output (headphones / line out), input, headphone gain, PCM filter,
the DAC's own EQ preset, sample rate and more. You choose which settings
trigger which EQ. It also replaces the Topping web app: every DAC setting toppingctl
can change is in the app.

Supported DACs are the ones toppingctl can read: Topping DX1 II and DX5 II.
(toppingctl also knows the D90 III Discrete, but can't read its settings yet.)

REQUIREMENTS
  - Windows 10 or 11 (uses the .NET Framework 4.8 built into Windows; nothing to install)
  - Equalizer APO, installed on your DAC (equalizerapo on SourceForge)

GETTING STARTED
  1. Put DacEqSwitcher.exe anywhere you like (for example a folder in Documents) and run it.
     Windows may show "Windows protected your PC" because the file isn't signed:
     click "More info", then "Run anyway".
  2. Home: click "Set up" at the bottom (asks for administrator permission once).
  3. EQ profiles (second icon on the left): Import your EQs (Peace .peace, Equalizer APO / AutoEQ / REW .txt,
     or an impulse response .wav/.flac for convolution), or click New and build one with
     the sliders (see THE EQ EDITOR). Home shows the response graph.
  4. Home > EQ > New rule: add rules such as "Output is Headphones -> use EM6L".
     Rules are checked top to bottom; the first match wins, and "When no rule matches"
     picks the EQ otherwise. Click a rule on Home to pick another saved EQ for it; the
     same menu has Edit <EQ>, Edit rule, Move up / Move down and Delete rule.
  5. Settings (gear icon): tick "Start with Windows". Close the window: the app keeps running in the
     notification area (click its icon to reopen it).

DAC CONTROLS
  Everything toppingctl can change for your model is in the app:
    DX1 II: volume, mute, input, headphone gain, PCM filter (Home), power (top
            right). Settings > DAC: whether mute also mutes the optical output.
    DX5 II: volume, input, headphone gain, PCM filter (Home), power, recalling
            scenes C1/C2 and ~30 more settings (Settings > DAC, each read back from
            the DAC to confirm it changed).
  Volume follows the slider live as you drag it. Each slider position is one of the
  DAC's real steps (DX1 II: 1 dB below -10 dB, 0.5 dB above), and the mouse wheel,
  arrow keys and -/+ buttons move exactly one step. Going above -10 dB asks first:
  while dragging, the DAC holds at -10 dB until you let go and confirm.
  Things toppingctl can't do aren't offered: changing the DX1 II's output (use the
  knob), saving scenes, factory reset or firmware updates.
  toppingctl marks DX1 II control as tested on one unit, so the app asks once before
  sending anything to a DX1 II.

THE EQ EDITOR
  Each EQ is edited with sliders, like Peace. Changes are saved, and heard if that EQ is
  playing, as you make them.
    - Preamp (top left): type a value, or scroll over it. The "Auto" button sets it for you
      (the box then shows the value it chose and can't be typed in until Auto is off): it measures the combined
      response of every filter on both channels (overlapping boosts add up exactly as
      they really do, not by adding gains), up to the top frequency your DAC's sample
      rate allows, and lowers the preamp just enough that nothing goes above 0 dB.
      "Peak" beside it shows the loudest frequency after the EQ.
    - One column per filter: type, a gain slider, and boxes to type the gain, frequency
      and Q. In a box: Enter applies, Esc undoes, the wheel nudges (Shift: finer), and
      "1.2k" means 1200. On the slider: double-click for 0 dB. The dot switches a filter
      off without removing it; x removes it. "Add filter" puts a new one in the widest
      gap.
    - Every filter type Equalizer APO has: peak, low/high shelf, low/high-pass,
      band-pass, notch and all-pass. Shelves come as "Low shelf" (the frequency is the
      middle of the slope, as AutoEQ uses) and "Low shelf (corner)" (where it starts to
      rise); switching between them keeps the sound the same.
    - Width is always a Q. Presets written with a bandwidth in octaves, a shelf slope
      (dB/oct) or Equalizer APO's default width play exactly as imported; their Q box
      shows the Q that gives exactly the same filter, and a filter is written as Q only
      once you change it.
    - GraphicEQ, Convolution, Delay and other commands from imported files show as cards
      next to the filters: they're kept as they were imported, and x removes them.
    - Export saves the EQ as an Equalizer APO .txt file (plus any files it uses).
    - An imported EQ that mixes channels or branches (Copy, If, Include …) plays exactly
      as imported but can't be shown as sliders: edit the file and import it again.

LEFT, RIGHT AND SWAP L/R
  Every EQ starts with one "All" tab. "+" adds another tab: All, Left or Right, as many
  of each as you like (a second Left is "Left 2"). Each starts with six flat filters (63 Hz to
  6.3 kHz, 0 dB) and applies on top
  of the tabs before it, in order; its preamp box sets that tab's level. Right-click a
  tab to remove it. Left and Right always mean your left and right speaker or earpiece.
    - Swap L/R (top right of the editor) swaps the music's left and right channels
      before the EQ, e.g. for IEMs worn the other way round. Each side keeps its own EQ.
      It belongs to that EQ: it only applies when a rule picks that EQ (so each output
      can differ), and stays while the EQ switch is off.

EQUALIZER APO COMMANDS
  An EQ can use anything Equalizer APO understands: Preamp, Filter (PK/PEQ/Modal, LP/HP,
  LPQ/HPQ, BP, NO, AP, LS/HS, LSC/HSC with Q, BW Oct or slope, LS/HS 6dB/12dB, IIR with
  your own coefficients), GraphicEQ, Convolution, Delay, Copy, Channel, Stage, Include,
  Device, If/ElseIf/Else/EndIf, Eval and `inline expressions`, VSTPlugin and
  LoudnessCorrection, and importing passes them to Equalizer APO unchanged.
    - The graph and clipping check follow Equalizer APO's own maths (ported from its
      source): every filter type, GraphicEQ's minimum-phase FIR, convolution impulse
      responses (WAV and FLAC), Delay/Copy (crossfeed), channels, expressions and Ifs.
      VST plug-ins and loudness correction run but can't be drawn; the note under the
      editor says so, and lists anything Equalizer APO would skip.
    - Filters depend on the sample rate. Everything uses the rate Windows runs your DAC
      at (Sound settings > your DAC > Format).
    - Convolution impulse responses must match the DAC's sample rate, or Equalizer APO
      skips them. Use "If: sampleRate == 44100" ... "EndIf:" to pick one per rate.
    - Files an EQ uses (impulse responses, included files) are kept with it: importing
      brings them along. The Convolution button adds an impulse response to the tab
      shown; x on its card removes it. The EQ and its files
      are copied into Equalizer APO's config folder when it's in use.
    - Equalizer APO's command names are case-sensitive ("preamp:" is ignored); importing
      corrects them, and the note under the editor flags lines Equalizer APO won't read.

IF EQUALIZER APO IS REMOVED FROM THE DAC
  Equalizer APO is installed on a Windows playback device, not on the DAC itself. It can
  drop off: the DAC reconnects as a new device (another USB port, a driver or Windows
  update), or an update or uninstall removes it from the same device. Either way the EQ
  stops. The app checks every few seconds and, by default, puts it back by itself, then
  restarts Windows Audio. Windows asks for administrator permission each time
  (Settings > Equalizer APO to turn this off). It's put back:
    - as it was on the DAC's earlier device, if Windows made a new one; else
    - as the app last saw it working on the DAC (remembered automatically); else
    - with the settings Equalizer APO's own Device Selector would pick.
  If you cancel the permission prompt, Home shows "Equalizer APO ..." with a Fix button.
  If Equalizer APO itself is damaged or uninstalled, the app says so instead: reinstall it.
  Using the same USB port every time usually keeps Windows from making a new device.

GOOD TO KNOW
  - EQ on/off: the EQ switch at the top of Home, "EQ on" in the tray menu, or
    middle-click the tray icon. Off bypasses Equalizer APO's EQ (the tray icon becomes
    a hollow ring); on puts back whatever your rules pick. It's remembered across restarts.
  - Pause (tray menu or Home) frees the DAC so Topping Tune / Topping Home can
    connect. Only one program can talk to the DAC at a time. The EQ stays on; rules
    switch again when you resume.
  - The power button on Home puts the DAC itself in standby or wakes it.
  - Input, gain and filter on the DX1 II can only be learned when you change them on
    the DAC (asking for them would reset them, so the app never does). Until then the
    app uses the value it last saw.
  - The DAC only changes when you change something in the app; rules only switch the
    Equalizer APO EQ.
  - If Equalizer APO's config.txt also applies another EQ, Home tells you
    and can turn it off (a backup of config.txt is kept).

UPDATES
  The app checks once a day for a new version of itself (one small request to GitHub)
  and of Equalizer APO (one to SourceForge). App updates are offered
  on Home and in the tray menu; one click installs them. For Equalizer APO
  you get a download link (it needs admin rights and a restart, so it isn't automatic). New versions are
  built automatically whenever toppingctl changes, and only released after every DAC
  command has been checked byte-for-byte against toppingctl. Turn the check off in
  Settings if you prefer. Releases: https://github.com/ZN98/dac-eq-switcher/releases

WHERE THINGS ARE
  Your EQs and settings:   %APPDATA%\DacEqSwitcher
  In Equalizer APO:        config\daceqswitcher_active.txt, plus one Include line in config.txt;
                           EQs with files also use config\DAC EQ Switcher\<EQ name>\

REMOVING IT
  Untick "Start with Windows", exit from the tray menu, delete the exe and
  %APPDATA%\DacEqSwitcher, and remove the "DAC EQ Switcher" lines from Equalizer APO's config.txt.

LICENCE AND CREDITS
  DAC EQ Switcher is free software under the GNU General Public License, version 3 or
  later (LICENSE.txt). Source code: https://github.com/ZN98/dac-eq-switcher
  Device support, register map and setting names come from toppingctl
  (github.com/gjcourt/toppingctl, Apache-2.0, see toppingctl-LICENSE.txt).
  The response graph follows Equalizer APO's own processing, ported from its source
  (sourceforge.net/projects/equalizerapo, Jonas Thedering, GPL-2.0-or-later); its
  expressions follow muParserX (Ingo Berg, BSD-2-Clause).
  Not affiliated with Topping or the Equalizer APO project.
