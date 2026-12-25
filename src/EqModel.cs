// DAC EQ Switcher - Copyright 2026 ZN98 - GPL-3.0-or-later (see LICENSE and NOTICE).
// Filter types, parameter modes and their conversions follow Equalizer APO's Configuration
// Editor (Editor/guis/BiQuadFilterGUI.cpp), Copyright (C) Jonas Thedering, GPL-2.0-or-later.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace DacEqSwitcher
{
    enum FilterType { Peak, LowShelf, HighShelf, LowPass, HighPass, BandPass, Notch, AllPass }

    /// One Equalizer APO biquad filter ("Filter: ON PK Fc 1000 Hz Gain -3 dB Q 1.41") as the
    /// sliders edit it. Mode is how the third value is given: 'Q' Q factor, 'B' bandwidth in
    /// octaves, 'S' shelf slope in dB/oct, 'F' fixed (Equalizer APO's default for the type).
    sealed class EqFilter
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        public bool On = true;
        public FilterType Type = FilterType.Peak;
        public bool Corner;          // shelves: Fc is the corner (-3 dB point), not the centre
        public char Mode = 'Q';
        public double Fc = 1000, Gain, Q = 1.41;
        public string Original;      // the line as loaded, written back as-is until the filter is edited
        public List<string> Comments = new List<string>();

        public static readonly string[] TypeNames = { "Peak", "Low shelf", "High shelf", "Low-pass", "High-pass", "Band-pass", "Notch", "All-pass" };

        public bool HasGain { get { return Type == FilterType.Peak || IsShelf; } }
        public bool IsShelf { get { return Type == FilterType.LowShelf || Type == FilterType.HighShelf; } }

        /// The ways the third value can be given for a type (as Equalizer APO's editor offers them).
        public static char[] Modes(FilterType t, bool corner)
        {
            switch (t)
            {
                case FilterType.Peak: return new[] { 'Q', 'B' };
                case FilterType.LowShelf: case FilterType.HighShelf: return corner ? new[] { 'S', 'Q' } : new[] { 'F', 'S', 'Q' };
                case FilterType.LowPass: case FilterType.HighPass: return new[] { 'F', 'Q' };
                case FilterType.BandPass: case FilterType.Notch: return new[] { 'F', 'Q', 'B' };
                default: return new[] { 'Q', 'B' };
            }
        }
        public char[] Modes() { return Modes(Type, Corner); }

        public static string ModeName(char m) { return m == 'Q' ? "Q" : m == 'B' ? "Bandwidth (oct)" : m == 'S' ? "Slope (dB/oct)" : "Fixed"; }
        public static string ModeUnit(char m) { return m == 'Q' ? "Q" : m == 'B' ? "oct" : m == 'S' ? "dB/oct" : ""; }

        /// Equalizer APO's value when nothing is given (BiQuadFilterFactory).
        double FixedValue()
        {
            if (IsShelf) return 0.9;
            if (Type == FilterType.Notch) return 30;
            return Math.Sqrt(0.5);
        }

        public EqFilter Clone()
        {
            var f = (EqFilter)MemberwiseClone();
            f.Comments = new List<string>(Comments);
            return f;
        }

        // ------------------------------------------------------------ editing --
        void Edited() { Original = null; }

        public void SetOn(bool on) { if (on != On) { On = on; Edited(); } }
        public void SetFc(double v) { v = Math.Max(1, Math.Min(v, 100000)); if (v != Fc) { Fc = v; Edited(); } }
        public void SetGain(double v) { v = Math.Max(-60, Math.Min(v, 60)); if (v != Gain) { Gain = v; Edited(); } }
        public void SetQ(double v)
        {
            if (Mode == 'F') return;
            v = Mode == 'B' ? Math.Max(0.01, Math.Min(v, 10)) : Mode == 'S' ? Math.Max(0.1, Math.Min(v, 48)) : Math.Max(0.01, Math.Min(v, 100));
            if (v != Q) { Q = v; Edited(); }
        }

        /// The shelf slope S (Equalizer APO's "S", 1 = steepest without overshoot) the current values give.
        double ShelfS()
        {
            if (Mode == 'F') return 0.9;
            if (Mode == 'S') return Q / 12.0;
            double a = Math.Pow(10, Gain / 40);
            return 1.0 / ((1.0 / (Q * Q) - 2.0) / (a + 1.0 / a) + 1.0);
        }

        public void SetType(FilterType t)
        {
            if (t == Type) return;
            bool shelfBefore = IsShelf;
            Type = t;
            if (IsShelf && shelfBefore) { }   // low <-> high shelf: keep how it's given
            else if (IsShelf) { Corner = false; Mode = 'Q'; Q = 0.71; }
            else if (t == FilterType.Peak) { if (Mode != 'Q' && Mode != 'B') { Mode = 'Q'; Q = 1.41; } }
            else if (t == FilterType.AllPass) { if (Mode != 'Q' && Mode != 'B') { Mode = 'Q'; Q = 0.71; } }
            else if (t == FilterType.LowPass || t == FilterType.HighPass) { Mode = 'F'; Q = FixedValue(); }
            else if (t == FilterType.BandPass) { if (Mode != 'Q' && Mode != 'B') { Mode = 'F'; Q = FixedValue(); } }
            else if (t == FilterType.Notch) { Mode = 'F'; Q = FixedValue(); }
            if (!Modes().Contains(Mode)) { Mode = Modes()[0]; if (Mode == 'F') Q = FixedValue(); }
            Edited();
        }

        /// Changes how the third value is given, keeping the sound where the maths allows (as Equalizer APO's editor).
        public void SetMode(char m)
        {
            if (m == Mode || !Modes().Contains(m)) return;
            if (m == 'F') Q = FixedValue();
            else if (IsShelf)
            {
                double s = ShelfS();
                double a = Math.Pow(10, Gain / 40);
                if (m == 'S') Q = Round(s * 12.0, 2);
                else Q = Round(1.0 / Math.Sqrt(Math.Max(1e-9, (a + 1.0 / a) * (1.0 / s - 1.0) + 2.0)), 4);
            }
            else if (m == 'B') Q = Round(QToBw(Q), 4);                     // from Q (or the fixed Q)
            else if (m == 'Q' && Mode == 'B') Q = Round(BwToQ(Q), 4);
            Mode = m;
            Edited();
        }

        /// The Q that gives exactly this filter (whatever form the width was given in).
        public double EquivalentQ()
        {
            if (Mode == 'Q') return Q;
            var c = Clone();
            c.SetMode('Q');
            return c.Q;
        }

        /// Puts the width as a Q (same sound). The sliders show only Q, so an edited filter is written with Q;
        /// filters that aren't edited keep their original line.
        public void UseQ()
        {
            if (Mode == 'Q') return;
            var original = Original;
            SetMode('Q');
            Original = original;   // only the form changed: until a value is edited, write the original line
        }

        /// Shelves: switches between centre and corner frequency, moving Fc so the sound stays the same.
        public void SetCorner(bool corner)
        {
            if (!IsShelf || corner == Corner) return;
            double s = ShelfS();
            double factor = Math.Pow(10.0, Math.Abs(Gain) / 80.0 / s);
            if ((!corner) == (Type == FilterType.LowShelf)) Fc *= factor; else Fc /= factor;
            Fc = Round(Fc, 2);
            if (corner && Mode == 'F') { Mode = 'S'; Q = Round(0.9 * 12, 2); }
            Corner = corner;
            Edited();
        }

        static double Asinh(double x) { return Math.Log(x + Math.Sqrt(x * x + 1)); }

        // Q <-> bandwidth exactly as Equalizer APO computes them (BiQuad: alpha = sin w / 2Q for Q,
        // sin w * sinh(ln2/2 * BW * w / sin w) for bandwidth), at the DAC's rate. (Equalizer APO's
        // editor uses the analog formula, which drifts slightly towards high frequencies.)
        double Warp()
        {
            double w = 2 * Math.PI * Fc / EqText.DeviceSampleRate;
            return w > 0 && w < Math.PI ? Math.Sin(w) / w : 1;
        }
        double QToBw(double q) { return 2.0 / Math.Log(2) * Asinh(1.0 / (2.0 * q)) * Warp(); }
        double BwToQ(double bw) { return 1.0 / (2.0 * Math.Sinh(Math.Log(2) / 2 * bw / Warp())); }
        static double Round(double v, int d) { return Math.Round(v, d); }

        // ------------------------------------------------------------ text --
        public static string Num(double v, int decimals)
        {
            var s = Math.Round(v, decimals).ToString("0." + new string('#', decimals), Inv);
            return s == "-0" ? "0" : s;
        }

        /// The Equalizer APO line (BiQuadFilterGUI::store).
        public string Line()
        {
            if (Original != null) return Original;
            string kw;
            switch (Type)
            {
                case FilterType.Peak: kw = "PK"; break;
                case FilterType.LowPass: kw = Mode == 'F' ? "LP" : "LPQ"; break;
                case FilterType.HighPass: kw = Mode == 'F' ? "HP" : "HPQ"; break;
                case FilterType.BandPass: kw = "BP"; break;
                case FilterType.LowShelf: kw = !Corner && Mode != 'F' ? "LSC" : "LS"; break;
                case FilterType.HighShelf: kw = !Corner && Mode != 'F' ? "HSC" : "HS"; break;
                case FilterType.Notch: kw = "NO"; break;
                default: kw = "AP"; break;
            }
            var s = "Filter: " + (On ? "ON " : "OFF ") + kw;
            if (IsShelf && Mode == 'S') s += " " + Num(Q, 2) + " dB";
            s += " Fc " + Num(Fc, 2) + " Hz";
            if (HasGain) s += " Gain " + Num(Gain, 2) + " dB";
            if (Mode == 'Q') s += " Q " + Num(Q, 4);
            else if (Mode == 'B') s += " BW Oct " + Num(Q, 4);
            return s;
        }

        static readonly Regex ReType = new Regex(@"^\s*(ON|OFF)\s+([A-Za-z]+)");
        static readonly Regex ReFreq = new Regex(@"\s+Fc\s*([-+0-9.eE ]+)\s*H\s*z");
        static readonly Regex ReGain = new Regex(@"\s+Gain\s*([-+0-9.eE]+)\s*dB");
        static readonly Regex ReQ = new Regex(@"\s+Q\s*([-+0-9.eE]+)");
        static readonly Regex ReBW = new Regex(@"\s+BW\s+Oct\s*([-+0-9.eE]+)");
        static readonly Regex ReSlope = new Regex(@"^\s*([-+0-9.eE]+)\s*dB");

        static readonly Dictionary<string, FilterType> Keywords = new Dictionary<string, FilterType>
        {
            { "PK", FilterType.Peak }, { "PEQ", FilterType.Peak }, { "Modal", FilterType.Peak },
            { "LS", FilterType.LowShelf }, { "LSC", FilterType.LowShelf }, { "HS", FilterType.HighShelf }, { "HSC", FilterType.HighShelf },
            { "LP", FilterType.LowPass }, { "LPQ", FilterType.LowPass }, { "HP", FilterType.HighPass }, { "HPQ", FilterType.HighPass },
            { "BP", FilterType.BandPass }, { "NO", FilterType.Notch }, { "AP", FilterType.AllPass },
        };

        static bool Number(string s, out double v)
        {
            return double.TryParse(s.Replace(" ", "").Replace("\u00A0", ""), NumberStyles.Float, Inv, out v) && !double.IsNaN(v) && !double.IsInfinity(v);
        }

        /// A filter line the sliders can show, or null (IIR, expressions, a type or form they don't cover:
        /// such lines stay in the EQ exactly as they are).
        public static EqFilter Parse(string line)
        {
            if (EqText.CommandOf(line) != "Filter" || line.IndexOf('`') >= 0) return null;
            string p = line.Substring(line.IndexOf(':') + 1).Replace(',', '.');
            var tm = ReType.Match(p);
            if (!tm.Success) return null;
            FilterType type;
            string kw = tm.Groups[2].Value;
            if (!Keywords.TryGetValue(kw, out type)) return null;
            string rest = p.Substring(tm.Index + tm.Length);
            var f = new EqFilter { On = tm.Groups[1].Value == "ON", Type = type, Original = line };
            double v;
            var m = ReFreq.Match(rest);
            if (!m.Success || !Number(m.Groups[1].Value, out v) || v <= 0) return null;
            f.Fc = v;
            m = ReGain.Match(rest);
            bool hasGain = m.Success && Number(m.Groups[1].Value, out v);
            if (hasGain) f.Gain = v;
            if (f.HasGain && !hasGain) return null;
            if (!f.HasGain) f.Gain = 0;
            double q = 0, bw = 0, slope = 0;
            bool hasQ = (m = ReQ.Match(rest)).Success && Number(m.Groups[1].Value, out q) && q != 0;
            bool hasBw = (m = ReBW.Match(rest)).Success && Number(m.Groups[1].Value, out bw) && bw != 0;
            bool hasSlope = (m = ReSlope.Match(rest)).Success && Number(m.Groups[1].Value, out slope) && slope != 0;
            switch (type)
            {
                case FilterType.Peak:
                    if (hasBw) { f.Mode = 'B'; f.Q = bw; }
                    else if (hasQ) { f.Mode = 'Q'; f.Q = q; }
                    else return null;
                    break;
                case FilterType.LowShelf:
                case FilterType.HighShelf:
                    bool c = kw[kw.Length - 1] != 'C';
                    if (hasSlope) { f.Mode = 'S'; f.Q = slope; f.Corner = c; }
                    else if (hasQ) { f.Mode = 'Q'; f.Q = q; f.Corner = c; }
                    else { f.Mode = 'F'; f.Q = 0.9; f.Corner = false; }
                    break;
                case FilterType.LowPass:
                case FilterType.HighPass:
                    if (hasBw) return null;
                    if (hasQ) { f.Mode = 'Q'; f.Q = q; } else { f.Mode = 'F'; f.Q = Math.Sqrt(0.5); }
                    break;
                case FilterType.BandPass:
                case FilterType.Notch:
                    if (hasBw) { f.Mode = 'B'; f.Q = bw; }
                    else if (hasQ) { f.Mode = 'Q'; f.Q = q; }
                    else { f.Mode = 'F'; f.Q = f.FixedValue(); }
                    break;
                default:
                    if (hasBw) { f.Mode = 'B'; f.Q = bw; }
                    else if (hasQ) { f.Mode = 'Q'; f.Q = q; }
                    else return null;
                    break;
            }
            return f;
        }
    }

    /// One channel block (All, Left or Right): its preamp, its filters and any other lines
    /// (GraphicEQ, Convolution, Delay, IIR filters, comments …) kept exactly as they are.
    sealed class EqBlock
    {
        public double Preamp;
        public List<EqFilter> Filters = new List<EqFilter>();
        public List<string> Other = new List<string>();
        public bool Added;   // shown as a tab (Left/Right), even while empty

        public bool IsEmpty { get { return Preamp == 0 && Filters.Count == 0 && Other.All(l => l.Trim().Length == 0); } }

        public EqBlock Clone()
        {
            return new EqBlock { Preamp = Preamp, Added = Added, Filters = Filters.Select(f => f.Clone()).ToList(), Other = new List<string>(Other) };
        }
    }

    /// An EQ as the sliders see it: All, Left and Right blocks (ChannelBlocks), each with a preamp
    /// and filters. Converts to and from ordinary Equalizer APO text.
    sealed class EqDoc
    {
        public const string AutoMarker = "# DAC EQ Switcher: automatic preamp";
        public EqBlock[] Blocks = { new EqBlock { Added = true }, new EqBlock(), new EqBlock() };
        public List<string> Header = new List<string>();   // comments at the top
        public bool AutoPreamp;

        static readonly Regex RePreamp = new Regex(@"^\s*([-+0-9.eE]+)\s*dB\s*$");

        public EqDoc Clone()
        {
            return new EqDoc { Blocks = Blocks.Select(b => b.Clone()).ToArray(), Header = new List<string>(Header), AutoPreamp = AutoPreamp };
        }

        /// The EQ as sliders, or null with the reason it can only be edited as text.
        public static EqDoc Parse(string text, out string reason)
        {
            reason = null;
            var split = ChannelBlocks.Separate(text ?? "");
            if (!split.Separated) { reason = split.Reason; return null; }
            var doc = new EqDoc();
            for (int b = 0; b < 3; b++)
            {
                var block = doc.Blocks[b];
                block.Added = b == 0 || split.Blocks[b].Trim().Length > 0;
                var pending = new List<string>();
                bool started = false;
                foreach (var raw in EqText.SplitLines(split.Blocks[b]))
                {
                    string line = raw.TrimEnd();
                    string t = line.Trim();
                    if (t.Length == 0) continue;
                    if (t.StartsWith("#"))
                    {
                        if (t == AutoMarker) { doc.AutoPreamp = true; continue; }
                        if (b == 0 && !started) doc.Header.Add(line); else pending.Add(line);
                        continue;
                    }
                    started = true;
                    string cmd = EqText.CommandOf(line);
                    if (cmd == "Preamp")
                    {
                        var m = RePreamp.Match(line.Substring(line.IndexOf(':') + 1).Replace(',', '.'));
                        double v;
                        if (m.Success && double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out v))
                        {
                            block.Preamp += v;
                            pending.Clear();   // a comment above the preamp is about the preamp
                            continue;
                        }
                    }
                    else if (cmd == "Filter")
                    {
                        var f = EqFilter.Parse(line);
                        if (f != null) { f.Comments.AddRange(pending); pending.Clear(); block.Filters.Add(f); continue; }
                    }
                    block.Other.AddRange(pending);
                    pending.Clear();
                    block.Other.Add(line);
                }
                block.Other.AddRange(pending);
                block.Preamp = Math.Round(block.Preamp, 4);
            }
            return doc;
        }

        public string BlockText(int b)
        {
            var block = Blocks[b];
            var lines = new List<string>();
            if (b == 0)
            {
                lines.AddRange(Header);
                if (AutoPreamp) lines.Add(AutoMarker);
            }
            if (block.Preamp != 0 || (b == 0 && (AutoPreamp || block.Filters.Count > 0)))
                lines.Add("Preamp: " + EqFilter.Num(block.Preamp, 2) + " dB");
            foreach (var f in block.Filters) { lines.AddRange(f.Comments); lines.Add(f.Line()); }
            lines.AddRange(block.Other);
            return string.Join("\r\n", lines);
        }

        public string ToText()
        {
            return ChannelBlocks.Compose(Enumerable.Range(0, 3).Select(BlockText).ToArray()).TrimEnd('\r', '\n') + "\r\n";
        }

        /// The text with the All preamp at 0 dB, to measure how much the rest boosts.
        public string TextWithoutPreamp()
        {
            var d = Clone();
            d.Blocks[0].Preamp = 0;
            d.AutoPreamp = false;
            return d.ToText();
        }

        /// The preamp that keeps the loudest frequency of either channel at 0 dB at most: measured
        /// on the combined response of everything in the EQ (filters interact; one shelf plus one
        /// peak can boost more than either), at the DAC's rate, up to its Nyquist frequency,
        /// with the peak refined between the measuring points. Rounded down to 0.1 dB.
        public static double AutoPreampFor(string textWithoutPreamp, string baseDir, double sampleRate)
        {
            double peak = PeakDb(textWithoutPreamp, baseDir, sampleRate);
            return peak <= 0 ? 0 : -Math.Ceiling(peak * 10 - 1e-9) / 10;
        }

        public static double PeakDb(string text, string baseDir, double sampleRate)
        {
            double nyq = sampleRate / 2;
            const int n = 2400;
            var r = EqText.Analyse(text, n, 2, nyq, baseDir, sampleRate);
            double peak = double.MinValue;
            int at = 0;
            for (int i = 0; i < r.Freqs.Length; i++)
            {
                double v = Math.Max(r.L[i], r.R[i]);
                if (v > peak) { peak = v; at = i; }
            }
            // refine between the neighbouring points (a narrow peak can sit between them)
            double lo = r.Freqs[Math.Max(0, at - 1)], hi = r.Freqs[Math.Min(r.Freqs.Length - 1, at + 1)];
            if (hi > lo)
            {
                var fine = EqText.Analyse(text, 200, lo, hi, baseDir, sampleRate);
                for (int i = 0; i < fine.Freqs.Length; i++) peak = Math.Max(peak, Math.Max(fine.L[i], fine.R[i]));
            }
            return peak == double.MinValue ? 0 : peak;
        }
    }
}
