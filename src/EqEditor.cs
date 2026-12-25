// DAC EQ Switcher - Copyright 2026 ZN98 - GPL-3.0-or-later (see LICENSE and NOTICE).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace DacEqSwitcher
{
    /// Vertical dB slider: drag, wheel (0.5 dB, Shift 0.1 dB), arrow keys, double-click for 0 dB.
    sealed class VSlider : Control
    {
        double value, range = 12;
        bool dragging;
        public event Action Changing, Committed;
        public double Step = 0.1;

        public VSlider()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public double Range { get { return range; } set { range = Math.Max(1, value); Invalidate(); } }
        public double Value { get { return value; } set { this.value = value; Invalidate(); } }
        public bool Dragging { get { return dragging; } }

        float Top_ { get { return 12 * Theme.Scale; } }
        float Bottom_ { get { return Height - 12 * Theme.Scale; } }
        float Y(double v) { double c = Math.Max(-range, Math.Min(range, v)); return (float)(Top_ + (Bottom_ - Top_) * (range - c) / (2 * range)); }
        double V(float y) { double t = (y - Top_) / Math.Max(1, Bottom_ - Top_); return Math.Round((range - t * 2 * range) / Step) * Step; }

        void Set(double v, bool commit)
        {
            v = Math.Round(Math.Max(-range, Math.Min(range, v)) / Step) * Step;
            if (Math.Abs(v - value) > 1e-9) { value = v; Invalidate(); var h = Changing; if (h != null) h(); }
            if (commit) { var c = Committed; if (c != null) c(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            Focus();
            dragging = true;
            Capture = true;
            Set(V(e.Y), false);
        }
        protected override void OnMouseMove(MouseEventArgs e) { base.OnMouseMove(e); if (dragging) Set(V(e.Y), false); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!dragging) return;
            dragging = false;
            Capture = false;
            Set(value, true);
        }
        protected override void OnDoubleClick(EventArgs e) { base.OnDoubleClick(e); if (Enabled) Set(0, true); }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (!Enabled) return;
            double step = (ModifierKeys & Keys.Shift) != 0 ? 0.1 : 0.5;
            Set(value + Math.Sign(e.Delta) * step, true);
            var hm = e as HandledMouseEventArgs;
            if (hm != null) hm.Handled = true;
        }
        protected override bool IsInputKey(Keys k) { return k == Keys.Up || k == Keys.Down || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            double step = e.Shift ? 0.1 : 0.5;
            if (e.KeyCode == Keys.Up) Set(value + step, true);
            else if (e.KeyCode == Keys.Down) Set(value - step, true);
            else if (e.KeyCode == Keys.PageUp) Set(value + 3, true);
            else if (e.KeyCode == Keys.PageDown) Set(value - 3, true);
            else if (e.KeyCode == Keys.Home || e.KeyCode == Keys.D0 || e.KeyCode == Keys.NumPad0) Set(0, true);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Card);
            Theme.Smooth(g);
            float s = Theme.Scale, cx = Width / 2f, tw = 6 * s;
            var track = new RectangleF(cx - tw / 2, Top_, tw, Bottom_ - Top_);
            Theme.Fill(g, Theme.Track, track, tw / 2);
            // ticks every 6 dB
            using (var p = new Pen(Theme.Line))
                for (double t = -range; t <= range + 1e-9; t += range > 18 ? 12 : 6)
                    g.DrawLine(p, cx - 10 * s, Y(t), cx - 6 * s, Y(t));
            using (var p = new Pen(Theme.Muted, 1.2f)) g.DrawLine(p, cx - 12 * s, Y(0), cx + 12 * s, Y(0));
            if (!Enabled) return;
            float y0 = Y(0), y1 = Y(value);
            var fill = new RectangleF(cx - tw / 2, Math.Min(y0, y1), tw, Math.Abs(y1 - y0));
            if (fill.Height > 0.5f) Theme.Fill(g, Theme.Accent, fill, tw / 2);
            float d = 16 * s;
            using (var b = new SolidBrush(Theme.Text)) g.FillEllipse(b, cx - d / 2, y1 - d / 2, d, d);
            using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, cx - d / 2 + 3 * s, y1 - d / 2 + 3 * s, d - 6 * s, d - 6 * s);
            if (Focused) using (var p = new Pen(Color.FromArgb(160, Theme.Accent), 1.5f)) g.DrawEllipse(p, cx - d / 2 - 2 * s, y1 - d / 2 - 2 * s, d + 4 * s, d + 4 * s);
        }
    }

    /// A number you can type (Enter or leaving the box applies it, Esc undoes) or nudge with the
    /// mouse wheel. Accepts "1.5", "1,5", "2k", "-3 dB".
    sealed class NumBox : Panel
    {
        readonly TextBox box;
        double value;
        public string Suffix = "";
        public int Decimals = 2;
        public bool OneDecimal;   // always show one decimal (dB values: "4.0")
        public double Min = double.MinValue, Max = double.MaxValue;
        public Func<double, int, bool, double> Nudge;   // (value, wheel direction, fine) -> new value
        public event Action<double> Committed;

        public NumBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Inset;
            Height = (int)(28 * Theme.Scale);
            box = new TextBox { BorderStyle = BorderStyle.None, BackColor = Theme.Inset, ForeColor = Theme.Text, Font = Theme.Body, TextAlign = HorizontalAlignment.Right };
            Controls.Add(box);
            box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { Commit(); box.SelectAll(); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Escape) { Show(); box.SelectAll(); e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down) { Wheel(e.KeyCode == Keys.Up ? 1 : -1, e.Shift); e.SuppressKeyPress = true; }
            };
            box.Leave += (s, e) => Commit();
            box.Enter += (s, e) => { Invalidate(); BeginInvoke((Action)box.SelectAll); };
            box.Leave += (s, e) => Invalidate();
            box.MouseWheel += (s, e) =>
            {
                Wheel(Math.Sign(e.Delta), (ModifierKeys & Keys.Shift) != 0);
                var hm = e as HandledMouseEventArgs;
                if (hm != null) hm.Handled = true;
            };
            Cursor = Cursors.IBeam;
            Click += (s, e) => box.Focus();
        }

        public double Value { get { return value; } set { this.value = value; Show(); } }
        public bool ReadOnly { get { return box.ReadOnly; } set { box.ReadOnly = value; box.ForeColor = value ? Theme.Muted : Theme.Text; } }

        new void Show()
        {
            string t = EqFilter.Num(value, Decimals);
            if (OneDecimal && t.IndexOf('.') < 0) t += ".0";
            box.Text = t;
        }

        void Wheel(int dir, bool fine)
        {
            if (box.ReadOnly || Nudge == null || dir == 0) return;
            Set(Nudge(value, dir, fine));
        }

        void Set(double v)
        {
            v = Math.Max(Min, Math.Min(Max, v));
            value = Math.Round(v, Decimals);
            Show();
            var h = Committed;
            if (h != null) h(value);
        }

        void Commit()
        {
            if (box.ReadOnly) return;
            double v;
            if (!TryParse(box.Text, out v)) { Show(); return; }
            if (Math.Abs(v - value) < 1e-12) { Show(); return; }
            Set(v);
        }

        public static bool TryParse(string s, out double v)
        {
            s = (s ?? "").Trim().Replace(',', '.').Replace(" ", "");
            foreach (var unit in new[] { "dB/oct", "dB", "Hz", "oct", "Q" })
                if (s.EndsWith(unit, StringComparison.OrdinalIgnoreCase)) s = s.Substring(0, s.Length - unit.Length);
            double mul = 1;
            if (s.EndsWith("k", StringComparison.OrdinalIgnoreCase)) { mul = 1000; s = s.Substring(0, s.Length - 1); }
            if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) || double.IsNaN(v) || double.IsInfinity(v)) return false;
            v *= mul;
            return true;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (box == null) return;
            float s = Theme.Scale;
            int sw = Suffix.Length > 0 ? TextRenderer.MeasureText(Suffix, Theme.Small).Width + (int)(4 * s) : 0;
            int pad = (int)(8 * s);
            box.Width = Math.Max(10, Width - pad * 2 - sw);
            box.Location = new Point(pad, (Height - box.PreferredHeight) / 2 + 1);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Card);
            Theme.Smooth(g);
            float s = Theme.Scale;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Theme.Fill(g, Theme.Inset, r, 7 * s);
            Theme.Stroke(g, box.Focused ? Theme.Accent : Theme.CardBorder, r, 7 * s, box.Focused ? 1.3f : 1);
            if (Suffix.Length > 0)
                Theme.DrawText(g, Suffix, Theme.Small, Theme.Muted, new Rectangle(0, 0, Width - (int)(8 * s), Height), TextFormatFlags.Right | TextFormatFlags.VerticalCenter);
        }
    }

    /// One filter as a column: type, gain slider, gain / frequency / Q boxes.
    sealed class FilterColumn : Panel
    {
        public readonly EqFilter F;
        public event Action Changed, RemoveRequested;
        readonly Label num;
        readonly Btn onOff, remove;
        readonly Dropdown type, freqMode, qMode;
        readonly VSlider slider;
        readonly NumBox gain, fc, q;
        readonly ToolTip tip;

        public FilterColumn(EqFilter f, int index, ToolTip tip)
        {
            F = f;
            this.tip = tip;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Inset;
            float s = Theme.Scale;
            Width = (int)(118 * s);
            Margin = new Padding(0, 0, (int)(8 * s), 0);
            Padding = new Padding(0);

            num = Ui.Text((index + 1).ToString(), Theme.F(9f, FontStyle.Bold), Theme.Muted);
            onOff = new Btn("", Btn.Kinds.Ghost) { Size = new Size((int)(26 * s), (int)(22 * s)), Radius = 6 };
            onOff.Click += (o, e) => { F.SetOn(!F.On); Refresh_(); Fire(); };
            remove = new Btn("✕", Btn.Kinds.Ghost) { Size = new Size((int)(24 * s), (int)(22 * s)), Radius = 6, Font = Theme.Small, TextColor = Theme.Muted };
            remove.AccessibleName = "Remove filter " + (index + 1);
            remove.Click += (o, e) => { var h = RemoveRequested; if (h != null) h(); };
            tip.SetToolTip(remove, "Remove this filter");

            type = new Dropdown { Height = (int)(30 * s), Radius = 8, Font = Theme.Small };
            type.SetItems(EqFilter.TypeNames);
            type.Committed += i => { F.SetType((FilterType)i); Refresh_(); Fire(); };

            slider = new VSlider();
            slider.Changing += () => { F.SetGain(slider.Value); gain.Value = F.Gain; Fire(); };
            tip.SetToolTip(slider, "Gain: drag, scroll (Shift: finer), arrow keys; double-click for 0 dB");

            gain = Box("dB", 2, -60, 60, (v, d, fine) => v + d * (fine ? 0.1 : 0.5));
            gain.OneDecimal = true;
            gain.Committed += v => { F.SetGain(v); slider.Value = F.Gain; Fire(); };
            fc = Box("Hz", 2, 1, 100000, (v, d, fine) => Math.Round(v * Math.Pow(fine ? 1.01 : 1.06, d), v >= 1000 ? 0 : 1));
            fc.Committed += v => { F.SetFc(v); fc.Value = F.Fc; Fire(); };
            q = Box("Q", 4, 0.01, 100, (v, d, fine) => Math.Round(v * Math.Pow(fine ? 1.02 : 1.1, d), 3));
            q.Committed += v => { F.SetQ(v); q.Value = F.Q; Fire(); };
            tip.SetToolTip(fc, "Frequency: type a value (e.g. 1.2k) or scroll");

            freqMode = new Dropdown { Height = (int)(26 * s), Radius = 7, Font = Theme.Small };
            freqMode.SetItems(new[] { "Centre", "Corner" });
            freqMode.Committed += i => { F.SetCorner(i == 1); Refresh_(); Fire(); };
            tip.SetToolTip(freqMode, "Centre: Fc is the middle of the slope. Corner: Fc is where it's 3 dB (or half the gain) from flat.\nSwitching keeps the sound the same.");
            qMode = new Dropdown { Height = (int)(26 * s), Radius = 7, Font = Theme.Small };
            qMode.Committed += i => { var m = F.Modes(); if (i >= 0 && i < m.Length) F.SetMode(m[i]); Refresh_(); Fire(); };
            tip.SetToolTip(qMode, "How the width is given. Switching keeps the sound the same where possible.");

            Controls.AddRange(new Control[] { num, onOff, remove, type, slider, gain, fc, freqMode, q, qMode });
            Refresh_();
        }

        NumBox Box(string suffix, int dec, double min, double max, Func<double, int, bool, double> nudge)
        {
            return new NumBox { Suffix = suffix, Decimals = dec, Min = min, Max = max, Nudge = nudge };
        }

        void Fire() { onOff.Invalidate(); Invalidate(); var h = Changed; if (h != null) h(); }

        public double Range { set { slider.Range = value; } }

        public void Refresh_()
        {
            type.SelectedIndex = (int)F.Type;
            slider.Value = F.Gain;
            slider.Enabled = F.HasGain;
            gain.Value = F.Gain;
            gain.Visible = F.HasGain;
            fc.Value = F.Fc;
            freqMode.Visible = F.IsShelf;
            freqMode.SelectedIndex = F.Corner ? 1 : 0;
            var modes = F.Modes();
            qMode.SetItems(modes.Select(EqFilter.ModeName));
            qMode.SelectedIndex = Array.IndexOf(modes, F.Mode);
            qMode.Enabled = modes.Length > 1;
            q.Suffix = EqFilter.ModeUnit(F.Mode);
            q.Decimals = F.Mode == 'S' ? 2 : 4;
            q.Value = F.Q;
            q.ReadOnly = F.Mode == 'F';
            q.PerformLayout();
            tip.SetToolTip(onOff, F.On ? "On (click to bypass this filter)" : "Off (click to turn on)");
            onOff.Text = F.On ? "●" : "○";
            onOff.TextColor = F.On ? Theme.Accent : Theme.Muted;
            num.ForeColor = F.On ? Theme.Muted : Color.FromArgb(110, Theme.Muted);
            PerformLayout();
            Invalidate();
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (num == null) return;
            float s = Theme.Scale;
            int pad = (int)(8 * s), w = Width - pad * 2, gap = (int)(6 * s), y = (int)(8 * s);
            num.Location = new Point(pad + (int)(2 * s), y + (int)(3 * s));
            onOff.Location = new Point(Width / 2 - onOff.Width / 2, y);
            remove.Location = new Point(Width - pad - remove.Width + (int)(4 * s), y);
            y += onOff.Height + gap;
            type.SetBounds(pad, y, w, type.Height);
            y += type.Height + gap;
            // bottom up: Q mode, Q, frequency mode (shelves), frequency, gain
            int b = Height - pad;
            b -= qMode.Height; qMode.SetBounds(pad, b, w, qMode.Height); b -= (int)(3 * s);
            b -= q.Height; q.SetBounds(pad, b, w, q.Height); b -= gap;
            b -= freqMode.Height; freqMode.SetBounds(pad, b, w, freqMode.Height); b -= (int)(3 * s);
            b -= fc.Height; fc.SetBounds(pad, b, w, fc.Height); b -= gap;
            b -= gain.Height; gain.SetBounds(pad, b, w, gain.Height); b -= gap;
            slider.SetBounds(pad, y, w, Math.Max(40, b - y));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : Theme.Card);
            Theme.Smooth(g);
            float s = Theme.Scale;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Theme.Fill(g, Theme.Inset, r, 10 * s);
            Theme.Stroke(g, F.On ? Theme.CardBorder : Theme.Line, r, 10 * s, 1, !F.On);
            if (!F.HasGain)
                Theme.DrawText(g, "no gain", Theme.Small, Theme.Muted, new Rectangle(0, slider.Bottom - (int)(40 * s), Width, (int)(20 * s)), TextFormatFlags.HorizontalCenter);
        }
    }

    /// Equalizer APO as sliders (like Peace): All / Left / Right tabs, a preamp (with an automatic
    /// setting) and a column per filter. Edits the EqDoc; Changed fires on every edit.
    sealed class EqEditor : Panel
    {
        public event Action Changed;
        public event Action<int> BlockChanged;
        EqDoc doc;
        int block;
        readonly FlowLayoutPanel tabs, strip;
        readonly Btn addChannel;
        readonly Label preTitle, peakLbl, autoLbl;
        readonly VSlider preSlider;
        readonly NumBox preBox;
        readonly Switch swAuto;
        readonly InsetPanel preCol;

        /// A rounded inset box on the card (repaints fully when resized).
        sealed class InsetPanel : Panel
        {
            public InsetPanel()
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                BackColor = Theme.Inset;
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.Clear(Theme.Card);
                Theme.Smooth(e.Graphics);
                float s = Theme.Scale;
                var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
                Theme.Fill(e.Graphics, Theme.Inset, r, 10 * s);
                Theme.Stroke(e.Graphics, Theme.CardBorder, r, 10 * s);
            }
        }
        readonly ToolTip tip;
        static readonly string[] BlockNames = { "All channels", "Left", "Right" };

        public EqEditor(ToolTip tip)
        {
            this.tip = tip;
            BackColor = Theme.Card;
            float s = Theme.Scale;
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Margin = new Padding(0), Padding = new Padding(0), BackColor = Theme.Card };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, (int)(132 * s)));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            // channel tabs
            var tabRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 0, 0, (int)(10 * s)), BackColor = Theme.Card };
            tabs = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), BackColor = Theme.Card };
            addChannel = new Btn("Left / Right", Btn.Kinds.Dashed).WithIcon(Icons.Plus);
            addChannel.Height = (int)(30 * s);
            addChannel.Width = addChannel.GetPreferredSize(Size.Empty).Width;
            addChannel.Radius = 8;
            addChannel.Click += (o, e) => AddChannelMenu();
            tip.SetToolTip(addChannel, "Add an EQ for one side only. It adds to the All channels EQ, which stays as it is.");
            tabRow.Controls.Add(tabs);
            tabRow.Controls.Add(addChannel);
            grid.Controls.Add(tabRow, 0, 0);
            grid.SetColumnSpan(tabRow, 2);

            // preamp column
            preCol = new InsetPanel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, (int)(10 * s), 0) };
            preTitle = Ui.Text("Preamp", Theme.F(9.5f, FontStyle.Bold));
            preSlider = new VSlider { Range = 24 };
            preSlider.Changing += () => { SetPreamp(preSlider.Value, true); };
            tip.SetToolTip(preSlider, "Lowers (or raises) everything, to leave room for boosts. Drag, scroll, double-click for 0 dB.");
            preBox = new NumBox { Suffix = "dB", Decimals = 2, OneDecimal = true, Min = -60, Max = 30, Nudge = (v, d, fine) => v + d * (fine ? 0.1 : 0.5) };
            preBox.Committed += v => SetPreamp(v, true);
            autoLbl = Ui.Text("Auto", Theme.Small, Theme.Text);
            swAuto = new Switch { AccessibleName = "Automatic preamp" };
            swAuto.Click += (o, e) =>
            {
                doc.AutoPreamp = swAuto.Checked;
                RefreshPreamp();
                Fire();
            };
            const string autoTip = "Automatic preamp: measures the combined response of every filter (both channels,\n" +
                                   "up to the DAC's top frequency) and lowers the preamp just enough that nothing goes above 0 dB.";
            tip.SetToolTip(swAuto, autoTip);
            tip.SetToolTip(autoLbl, autoTip);
            peakLbl = Ui.Text("", Theme.Small, Theme.Muted);
            peakLbl.AutoSize = false;
            peakLbl.TextAlign = ContentAlignment.MiddleCenter;
            peakLbl.BackColor = Theme.Inset;
            preCol.Controls.AddRange(new Control[] { preTitle, preSlider, preBox, autoLbl, swAuto, peakLbl });
            preCol.Layout += (o, e) => LayoutPreamp();
            grid.Controls.Add(preCol, 0, 1);

            // filters
            strip = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, AutoScroll = true, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0), BackColor = Theme.Card };
            strip.HandleCreated += (o, e) => Theme.DarkScrollBars(strip);
            strip.Resize += (o, e) => SizeColumns();
            grid.Controls.Add(strip, 1, 1);
            Controls.Add(grid);
        }

        public EqDoc Doc { get { return doc; } }
        public int Block { get { return block; } }

        void Fire() { var h = Changed; if (h != null) h(); }

        public void Load(EqDoc d, int showBlock = 0)
        {
            doc = d;
            block = d.Blocks[showBlock].Added ? showBlock : 0;
            RebuildTabs();
            RebuildStrip();
            RefreshPreamp();
        }

        void RebuildTabs()
        {
            float s = Theme.Scale;
            tabs.SuspendLayout();
            foreach (Control c in tabs.Controls.Cast<Control>().ToList()) c.Dispose();
            tabs.Controls.Clear();
            for (int b = 0; b < 3; b++)
            {
                if (!doc.Blocks[b].Added) continue;
                int k = b;
                int n = doc.Blocks[b].Filters.Count;
                var t = new Btn(BlockNames[b] + (n > 0 ? "  " + n : ""), b == block ? Btn.Kinds.Inset : Btn.Kinds.Ghost)
                { Height = (int)(30 * s), Radius = 8, Margin = new Padding(0, 0, (int)(6 * s), 0), TextColor = b == block ? Theme.Accent : Theme.Muted };
                t.Width = t.GetPreferredSize(Size.Empty).Width;
                t.Click += (o, e) => ShowBlock(k);
                if (b > 0)
                {
                    var menu = Theme.Menu();
                    menu.Items.Add("Remove the " + BlockNames[b] + " EQ", null, (o, e) => RemoveBlock(k));
                    t.ContextMenuStrip = menu;
                    tip.SetToolTip(t, BlockNames[b] + " only, on top of All channels. Right-click to remove.");
                }
                tabs.Controls.Add(t);
            }
            tabs.ResumeLayout();
            addChannel.Visible = !doc.Blocks[1].Added || !doc.Blocks[2].Added;
        }

        void ShowBlock(int b)
        {
            if (b == block) return;
            block = b;
            RebuildTabs();
            RebuildStrip();
            RefreshPreamp();
            var h = BlockChanged;
            if (h != null) h(b);
        }

        void AddChannelMenu()
        {
            var m = Theme.Menu();
            for (int b = 1; b < 3; b++)
            {
                if (doc.Blocks[b].Added) continue;
                int k = b;
                m.Items.Add("Add a " + BlockNames[b] + " EQ", null, (o, e) =>
                {
                    doc.Blocks[k].Added = true;
                    ShowBlock(k);
                    RebuildTabs();
                });
            }
            m.Show(addChannel, new Point(0, addChannel.Height + 2));
        }

        void RemoveBlock(int b)
        {
            var bl = doc.Blocks[b];
            if (!bl.IsEmpty && MessageBox.Show(FindForm(), "Remove the " + BlockNames[b] + " EQ (" + bl.Filters.Count + " filters)? All channels stays as it is.",
                                               Program.Name, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            doc.Blocks[b] = new EqBlock();
            block = 0;
            RebuildTabs();
            RebuildStrip();
            RefreshPreamp();
            Fire();
            var h = BlockChanged;
            if (h != null) h(0);
        }

        // ------------------------------------------------------------ preamp --
        void SetPreamp(double v, bool fromUser)
        {
            v = Math.Round(Math.Max(-60, Math.Min(30, v)), 2);
            var bl = doc.Blocks[block];
            if (block == 0 && doc.AutoPreamp && fromUser) { doc.AutoPreamp = false; swAuto.Checked = false; }
            if (v == bl.Preamp) return;
            bl.Preamp = v;
            preBox.Value = v;
            if (!preSlider.Dragging) preSlider.Value = v;
            Fire();
        }

        /// After the page set the automatic preamp (or loaded the EQ).
        public void RefreshPreamp()
        {
            if (doc == null) return;
            var bl = doc.Blocks[block];
            preTitle.Text = block == 0 ? "Preamp" : BlockNames[block] + " level";
            preSlider.Range = Math.Max(24, Math.Ceiling(Math.Abs(bl.Preamp) / 6) * 6);
            if (!preSlider.Dragging) preSlider.Value = bl.Preamp;
            preBox.Value = bl.Preamp;
            swAuto.Checked = doc.AutoPreamp;
            swAuto.Visible = autoLbl.Visible = block == 0;
            tip.SetToolTip(preSlider, block == 0 ? "Lowers (or raises) everything, to leave room for boosts. Drag, scroll, double-click for 0 dB."
                                                 : "Turns the " + BlockNames[block].ToLowerInvariant() + " channel down or up (balance).");
            LayoutPreamp();
        }

        /// The loudest frequency after the EQ, shown under the preamp.
        public void SetPeak(double db)
        {
            peakLbl.Text = "Peak " + (db > 0.005 ? "+" : "") + EqFilter.Num(Math.Round(db, 1), 1) + " dB";
            peakLbl.ForeColor = db > 0.05 ? Theme.Warn : Theme.Muted;
            tip.SetToolTip(peakLbl, db > 0.05 ? "Some frequencies go above 0 dB and may clip: lower the preamp, or switch on Auto." : "Nothing goes above 0 dB.");
        }

        void LayoutPreamp()
        {
            float s = Theme.Scale;
            int pad = (int)(10 * s), w = preCol.Width - pad * 2, y = (int)(10 * s);
            preTitle.Location = new Point(pad, y);
            y += preTitle.Height + (int)(6 * s);
            int b = preCol.Height - pad;
            peakLbl.SetBounds(pad - (int)(4 * s), b - (int)(18 * s), w + (int)(8 * s), (int)(18 * s));
            b -= (int)(22 * s);
            if (swAuto.Visible)
            {
                swAuto.Location = new Point(preCol.Width - pad - swAuto.Width, b - swAuto.Height);
                autoLbl.Location = new Point(pad, b - swAuto.Height + (swAuto.Height - autoLbl.Height) / 2);
                b -= swAuto.Height + (int)(8 * s);
            }
            preBox.SetBounds(pad, b - preBox.Height, w, preBox.Height);
            b -= preBox.Height + (int)(6 * s);
            preSlider.SetBounds(pad, y, w, Math.Max(40, b - y));
        }

        // ------------------------------------------------------------ filters --
        void RebuildStrip()
        {
            float s = Theme.Scale;
            strip.SuspendLayout();
            foreach (Control c in strip.Controls.Cast<Control>().ToList()) c.Dispose();
            strip.Controls.Clear();
            var bl = doc.Blocks[block];
            double range = Range(bl);
            for (int i = 0; i < bl.Filters.Count; i++)
            {
                var f = bl.Filters[i];
                var col = new FilterColumn(f, i, tip) { Range = range };
                col.Changed += () =>
                {
                    double r = Range(bl);
                    foreach (var c in strip.Controls.OfType<FilterColumn>()) c.Range = r;
                    Fire();
                };
                col.RemoveRequested += () =>
                {
                    bl.Filters.Remove(f);
                    RebuildStrip();
                    RebuildTabs();
                    Fire();
                };
                strip.Controls.Add(col);
            }
            var add = new Btn("Add filter", Btn.Kinds.Dashed).WithIcon(Icons.Plus);
            add.Width = (int)(118 * s);
            add.Radius = 10;
            add.Margin = new Padding(0, 0, (int)(8 * s), 0);
            add.Click += (o, e) => AddFilter();
            strip.Controls.Add(add);
            // commands the sliders don't show (GraphicEQ, Convolution, Delay, IIR …): kept as imported, removable
            for (int i = 0; i < bl.Other.Count; i++)
            {
                string line = bl.Other[i];
                if (line.Trim().Length == 0 || line.TrimStart().StartsWith("#")) continue;
                strip.Controls.Add(new OtherCard(line, tip, () =>
                {
                    bl.Other.Remove(line);
                    RebuildStrip();
                    Fire();
                }));
            }
            strip.ResumeLayout();
            SizeColumns();
        }

        static double Range(EqBlock bl)
        {
            double m = bl.Filters.Where(f => f.HasGain).Select(f => Math.Abs(f.Gain)).DefaultIfEmpty(0).Max();
            return Math.Max(12, Math.Min(60, Math.Ceiling((m + 0.01) / 6) * 6));
        }

        void SizeColumns()
        {
            int h = strip.ClientSize.Height - (strip.HorizontalScroll.Visible ? SystemInformation.HorizontalScrollBarHeight : 0) - 2;
            foreach (Control c in strip.Controls) c.Height = Math.Max(200, h);
        }

        /// A command the sliders don't show, as a column: what it is, and a button to remove it.
        sealed class OtherCard : Panel
        {
            readonly string title, detail;
            public OtherCard(string line, ToolTip tip, Action remove)
            {
                SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
                float s = Theme.Scale;
                BackColor = Theme.Inset;
                Width = (int)(118 * s);
                Margin = new Padding(0, 0, (int)(8 * s), 0);
                int colon = line.IndexOf(':');
                title = colon > 0 ? line.Substring(0, colon).Trim() : line.Trim();
                detail = colon > 0 ? line.Substring(colon + 1).Trim() : "";
                if (title == "GraphicEQ") detail = detail.Split(';').Length + " points";
                var x = new Btn("✕", Btn.Kinds.Ghost) { Size = new Size((int)(24 * s), (int)(22 * s)), Radius = 6, Font = Theme.Small, TextColor = Theme.Muted };
                x.Location = new Point(Width - (int)(28 * s), (int)(8 * s));
                x.Anchor = AnchorStyles.Top | AnchorStyles.Right;
                x.Click += (o, e) => remove();
                tip.SetToolTip(x, "Remove this from the EQ");
                tip.SetToolTip(this, line.Length > 400 ? line.Substring(0, 400) + "…" : line);
                Controls.Add(x);
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.Clear(Parent != null ? Parent.BackColor : Theme.Card);
                Theme.Smooth(g);
                float s = Theme.Scale;
                var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
                Theme.Fill(g, Theme.Inset, r, 10 * s);
                Theme.Stroke(g, Theme.CardBorder, r, 10 * s);
                int pad = (int)(10 * s);
                Theme.DrawText(g, title, Theme.F(9f, FontStyle.Bold), Theme.Text, new Rectangle(pad, (int)(36 * s), Width - pad * 2, (int)(20 * s)), TextFormatFlags.Left);
                Theme.DrawText(g, detail, Theme.Small, Theme.Muted, new Rectangle(pad, (int)(58 * s), Width - pad * 2, (int)(120 * s)), TextFormatFlags.Left | TextFormatFlags.WordBreak);
                Theme.DrawText(g, "as imported", Theme.Small, Theme.Muted, new Rectangle(pad, Height - (int)(28 * s), Width - pad * 2, (int)(20 * s)), TextFormatFlags.Left);
            }
        }

        void AddFilter()
        {
            var bl = doc.Blocks[block];
            // a frequency in the widest free gap (log scale) between 20 Hz and 20 kHz
            var fs = bl.Filters.Select(f => f.Fc).Where(x => x >= 20 && x <= 20000).OrderBy(x => x).ToList();
            double fc = 1000;
            if (fs.Count > 0)
            {
                var pts = new List<double> { 20 };
                pts.AddRange(fs);
                pts.Add(20000);
                double best = -1;
                for (int i = 0; i + 1 < pts.Count; i++)
                {
                    double gap = Math.Log(pts[i + 1] / pts[i]);
                    if (gap > best) { best = gap; fc = Math.Sqrt(pts[i] * pts[i + 1]); }
                }
                fc = fc >= 1000 ? Math.Round(fc / 100) * 100 : fc >= 100 ? Math.Round(fc / 10) * 10 : Math.Round(fc);
            }
            bl.Filters.Add(new EqFilter { Type = FilterType.Peak, Mode = 'Q', Fc = fc, Gain = 0, Q = 1.41 });
            RebuildStrip();
            RebuildTabs();
            Fire();
            BeginInvoke((Action)(() => strip.ScrollControlIntoView(strip.Controls[bl.Filters.Count - 1])));
        }
    }
}
