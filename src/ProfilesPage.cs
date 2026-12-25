using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace DacEqSwitcher
{
    /// EQ profiles: list on the left, the sliders on the right (the response graph is on Home).
    sealed class ProfilesPage : Page
    {
        readonly ListBox list;
        readonly EqEditor eqEd;
        readonly Label locked;            // shown instead of the sliders for an EQ they can't show
        readonly Switch swSwap;
        readonly FlowLayoutPanel swapBox;
        readonly TableLayoutPanel topRow;
        EqDoc doc;                         // the EQ as sliders (null: text only)
        string savedText;
        readonly Timer saveTimer = new Timer { Interval = 600 };
        readonly Label info, empty;
        readonly Btn btnSave, btnRename, btnDelete, btnFiles, btnExport;
        readonly ToolTip tip = new ToolTip { AutoPopDelay = 30000 };
        readonly Timer analyseTimer = new Timer { Interval = 300 };
        string editing;
        bool dirty, loading;

        public ProfilesPage(AppCore core, MainForm shell) : base(core, shell)
        {
            var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Margin = new Padding(0) };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 260));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            var title = Ui.Text("EQ profiles", Theme.F(15f, FontStyle.Bold));
            title.Margin = new Padding(0, 0, 0, 12);
            grid.Controls.Add(title, 0, 0);
            var newBtn = new Btn("New", Btn.Kinds.Accent).WithIcon(Icons.Plus);
            var importBtn = new Btn("Import…");
            foreach (var b in new[] { newBtn, importBtn }) { b.Width = b.GetPreferredSize(Size.Empty).Width; b.Margin = new Padding(8, 0, 0, 0); }
            newBtn.Click += (s, e) => New();
            importBtn.Click += (s, e) => Import();
            var actions = Ui.Row(importBtn, newBtn);
            actions.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            grid.Controls.Add(actions, 1, 0);

            // list
            var listCard = new Card { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 12, 0), Padding = new Padding(8) };
            list = new ListBox
            {
                Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, BackColor = Theme.Card, ForeColor = Theme.Text, Font = Theme.Body,
                DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 36, IntegralHeight = false,
            };
            list.DrawItem += DrawItem;
            list.SelectedIndexChanged += (s, e) => SelectFromList();
            list.HandleCreated += (s, e) => Theme.DarkScrollBars(list);
            listCard.Controls.Add(list);
            grid.Controls.Add(listCard, 0, 1);

            // editor
            var right = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Margin = new Padding(0) };
            right.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            right.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            right.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
            var edCard = new Card { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 12), Padding = new Padding(14, 12, 14, 12) };
            var edGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Margin = new Padding(0), BackColor = Theme.Card };
            edGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            edGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            var topRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, AutoSize = true, Margin = new Padding(0, 0, 0, 4), BackColor = Theme.Card };
            topRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            topRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            topRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            topRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            // Swap L/R belongs to the EQ: on for an IEM-style fit (left earpiece in the right ear) and the like
            swSwap = new Switch { AccessibleName = "Swap left and right for this EQ", Anchor = AnchorStyles.Right, Margin = new Padding(0) };
            swSwap.Click += (s, e) =>
            {
                if (editing == null) return;
                Core.SetSwap(editing, swSwap.Checked);
                Analyse();
            };
            tip.SetToolTip(swSwap, "Swaps the music's left and right channels before this EQ (only when this EQ is used),\n" +
                                   "e.g. for earphones worn swapped. The Left/Right EQ stays with its own speaker or earpiece.");
            var swapLbl = Ui.Text("Swap L/R", Theme.Body, Theme.Text);
            swapLbl.Anchor = AnchorStyles.Right;
            swapLbl.Margin = new Padding(16, 0, 10, 0);
            tip.SetToolTip(swapLbl, tip.GetToolTip(swSwap));
            // Swap L/R sits on the editor's top line (beside the preamp); for an EQ shown as a note, on its own line
            swapBox = Ui.Row(swapLbl, swSwap);
            swapLbl.Anchor = AnchorStyles.None;
            swSwap.Anchor = AnchorStyles.None;
            this.topRow = topRow;
            edGrid.Controls.Add(topRow, 0, 0);

            var body = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0), BackColor = Theme.Card };
            locked = Ui.Text("", Theme.Body, Theme.Muted);
            locked.Dock = DockStyle.Fill;
            locked.AutoSize = false;
            locked.Visible = false;
            eqEd = new EqEditor(tip) { Dock = DockStyle.Fill };
            eqEd.Changed += () => { if (loading) return; ScheduleSave(); analyseTimer.Interval = 80; analyseTimer.Stop(); analyseTimer.Start(); };
            eqEd.BlockChanged += b => Analyse();
            empty = Ui.Text("No EQ profiles yet. Click New, or Import a Peace (.peace), Equalizer APO, AutoEQ or REW (.txt) file, or an impulse response (.wav, .flac …) for convolution.", Theme.Body, Theme.Muted);
            empty.Dock = DockStyle.Fill;
            empty.AutoSize = false;
            body.Controls.Add(eqEd);
            body.Controls.Add(locked);
            body.Controls.Add(empty);
            edGrid.Controls.Add(body, 0, 1);
            edCard.Controls.Add(edGrid);
            right.Controls.Add(edCard, 0, 0);
            saveTimer.Tick += (s, e) => { saveTimer.Stop(); Save(); };
            Disposed += (s, e) => saveTimer.Dispose();


            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 7, RowCount = 1, Margin = new Padding(0) };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            for (int i = 0; i < 5; i++) bottom.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            info = Ui.Text("", Theme.Small, Theme.Muted);
            info.AutoSize = false;          // one line under the sliders; the full text is in the tooltip
            info.Dock = DockStyle.Fill;
            info.Height = TextRenderer.MeasureText("Ag", Theme.Small).Height + 4;
            info.Margin = new Padding(4, 0, 0, 8);
            info.TextAlign = ContentAlignment.MiddleLeft;
            info.AutoEllipsis = true;
            btnFiles = new Btn("Files");
            btnRename = new Btn("Rename");
            btnDelete = new Btn("Delete");
            btnSave = new Btn("Saved", Btn.Kinds.Accent);
            btnExport = new Btn("Export…");
            btnExport.Click += (s, e) => Export();
            tip.SetToolTip(btnExport, "Save this EQ as an Equalizer APO file (.txt) to use or share elsewhere");
            tip.SetToolTip(btnSave, "Changes are saved (and applied, if this EQ is playing) as you make them");
            foreach (var b in new[] { btnExport, btnFiles, btnRename, btnDelete, btnSave }) { b.Width = Math.Max(90, b.GetPreferredSize(Size.Empty).Width); b.Margin = new Padding(8, 0, 0, 0); b.Anchor = AnchorStyles.Right; }
            btnFiles.Click += (s, e) => FilesMenu();
            tip.SetToolTip(btnFiles, "Impulse responses (Convolution) and other files (Include) this EQ uses");
            btnRename.Click += (s, e) => Rename();
            btnDelete.Click += (s, e) => Delete();
            btnSave.Click += (s, e) => Save();
            right.Controls.Add(info, 0, 1);
            bottom.Controls.Add(btnExport, 2, 0);
            bottom.Controls.Add(btnFiles, 3, 0);
            bottom.Controls.Add(btnRename, 4, 0);
            bottom.Controls.Add(btnDelete, 5, 0);
            bottom.Controls.Add(btnSave, 6, 0);
            right.Controls.Add(bottom, 0, 2);
            grid.Controls.Add(right, 1, 1);
            Controls.Add(grid);

            analyseTimer.Tick += (s, e) => { analyseTimer.Stop(); Analyse(); };
            Disposed += (s, e) => analyseTimer.Dispose();
        }

        void DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var g = e.Graphics;
            Theme.Smooth(g);
            using (var b = new SolidBrush(Theme.Card)) g.FillRectangle(b, e.Bounds);
            bool sel = (e.State & DrawItemState.Selected) != 0;
            var r = new RectangleF(e.Bounds.X + 1, e.Bounds.Y + 2, e.Bounds.Width - 2, e.Bounds.Height - 4);
            if (sel) Theme.Fill(g, Theme.Selected, r, 8);
            string name = (string)list.Items[e.Index];
            bool active = name == Core.ActiveProfile && Core.EqOn;
            var rect = new Rectangle(e.Bounds.X + 12, e.Bounds.Y, e.Bounds.Width - (active ? 70 : 20), e.Bounds.Height);
            Theme.DrawText(g, name, Theme.Body, sel ? Theme.Text : Theme.Muted, rect, TextFormatFlags.VerticalCenter);
            if (active)
            {
                var f = Theme.F(8f, FontStyle.Bold);
                var pr = new RectangleF(e.Bounds.Right - 52, e.Bounds.Y + (e.Bounds.Height - 18) / 2f, 42, 18);
                Theme.Fill(g, Theme.Accent, pr, 7);
                Theme.DrawText(g, "Now", f, Theme.OnAccent, Rectangle.Round(pr), TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }
        }

        public override void RefreshState() { list.Invalidate(); }

        public override void Shown()
        {
            Core.RefreshSampleRate();
            Reload(editing);
        }

        /// Equalizer APO works at the rate Windows runs the DAC at.
        static double Rate { get { return EqText.DeviceSampleRate; } }

        public void Select(string name)
        {
            if (name != null && list.Items.Contains(name)) list.SelectedItem = name;
        }

        void Reload(string keep)
        {
            var names = Core.Profiles.Names();
            loading = true;
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var n in names) list.Items.Add(n);
            list.EndUpdate();
            loading = false;
            editing = null;
            if (keep != null && names.Contains(keep)) list.SelectedItem = keep;
            else if (names.Count > 0) list.SelectedIndex = 0;
            else ShowEditor(null, null);
        }

        void SelectFromList()
        {
            if (loading) return;
            var name = list.SelectedItem as string;
            if (name == editing) return;
            if (!CanLeave()) { loading = true; list.SelectedItem = editing; loading = false; return; }
            string text = "";
            try { text = name == null ? "" : Core.Profiles.Read(name); } catch (Exception ex) { Shell.Error(ex.Message); }
            ShowEditor(name, text);
        }

        void ShowEditor(string name, string text)
        {
            editing = name;
            bool has = name != null;
            empty.Visible = !has;
            swapBox.Visible = has;
            btnRename.Enabled = btnDelete.Enabled = btnFiles.Enabled = btnExport.Enabled = has;
            swSwap.Checked = has && Core.SwapFor(name);
            savedText = text ?? "";
            string why = null;
            doc = has ? EqDoc.Parse(savedText, out why) : null;
            loading = true;
            if (doc != null) eqEd.Load(doc);
            loading = false;
            eqEd.Visible = doc != null;
            locked.Visible = has && doc == null;
            // Swap L/R: on the editor's top line, or on its own line above the note
            if (doc != null) { if (swapBox.Parent != null) swapBox.Parent.Controls.Remove(swapBox); eqEd.SetHeaderRight(swapBox); topRow.Visible = false; }
            else { if (swapBox.Parent != null) swapBox.Parent.Controls.Remove(swapBox); topRow.Controls.Add(swapBox, 3, 0); topRow.Visible = has; }
            if (has && doc == null)
                locked.Text = "This EQ " + Reword(why) + ", so it can't be edited with sliders. It plays exactly as it was imported.\n\n" +
                              "To change it, edit the original file and import it again (or Export it, edit that and import it).";
            SetDirty(false);
            Analyse();
        }

        static string Reword(string why) { return why == null ? "can't be shown as sliders" : why.Replace("it uses", "uses").Replace("it selects", "selects"); }

        /// The EQ's Equalizer APO text as it is now.
        string CurrentText() { return doc == null ? savedText : doc.ToText(); }

        void ScheduleSave()
        {
            if (editing == null) return;
            SetDirty(true);
            saveTimer.Stop();
            saveTimer.Start();
        }

        static readonly System.Text.RegularExpressions.Regex LineRe = new System.Text.RegularExpressions.Regex(@"^Line (\d+)");

        void SetDirty(bool d)
        {
            dirty = d && editing != null;
            btnSave.Enabled = dirty;
            btnSave.Text = dirty ? "Save" : "Saved";
        }

        void Analyse()
        {
            if (editing == null) { info.Text = ""; return; }
            string baseDir = Core.BaseDirFor(editing);
            if (doc != null && doc.AutoPreamp)
            {
                // automatic preamp at the rate the DAC really runs at
                double pre;
                try { pre = EqDoc.AutoPreampFor(doc.TextWithoutPreamp(), baseDir, EqText.DeviceSampleRate); }
                catch { pre = doc.Blocks[0].Preamp; }
                if (pre != doc.Blocks[0].Preamp) { doc.Blocks[0].Preamp = pre; eqEd.RefreshPreamp(); ScheduleSave(); }
            }
            EqText.Response r;
            string text = CurrentText();
            try { r = EqText.Analyse(text, 1000, 20, 20000, baseDir, Rate); }
            catch (Exception ex) { info.Text = "Couldn't check this EQ: " + ex.Message; info.ForeColor = Theme.Warn; return; }
            double peak = r.PeakDb;
            if (doc != null)
            {
                try { peak = EqDoc.PeakDb(text, baseDir, Rate); } catch { }
                eqEd.SetPeak(peak);
            }
            var parts = new List<string>();
            var details = new List<string>();
            Color c = Theme.Muted;
            if (peak > 0.05) { parts.Add("May clip: lower the Preamp by " + Math.Ceiling(peak * 10) / 10 + " dB" + (doc == null ? "" : " (or switch on Auto)")); c = Theme.Warn; }
            var bad = EqText.UnknownLines(text);
            if (bad.Count > 0)
            {
                parts.Add(string.Join(", ", bad.Take(3).Select(n => "Line " + n)) + (bad.Count > 3 ? "…" : "") + (bad.Count == 1 ? " isn't" : " aren't") + " understood by Equalizer APO");
                details.Add("Equalizer APO ignores lines it doesn't recognise. Command names are case-sensitive (Preamp, Filter, GraphicEQ, Convolution …).");
                c = Theme.Warn;
            }
            if (r.Notes.Count > 0)
            {
                parts.Add(r.Notes.Count == 1 ? r.Notes[0] : r.Notes.Count + " notes (hover)");
                details.AddRange(r.Notes);
                if (r.Notes.Any(n => n.Contains("skips it") || n.Contains("wasn't found") || n.Contains("ignores"))) c = Theme.Warn;
            }
            if (Core.SwapFor(editing)) parts.Add("Swap L/R is on: the music is swapped before this EQ, so Left still means your left side");
            var files = Core.Profiles.Files(editing);
            if (files.Count > 0) details.Add("Files: " + string.Join(", ", files));
            info.Text = string.Join("  ·  ", parts);
            info.ForeColor = c;
            tip.SetToolTip(info, string.Join("\n", parts.Concat(details).Distinct()));
        }

        void Export()
        {
            if (editing == null) return;
            Save();
            using (var dlg = new SaveFileDialog { Title = "Export “" + editing + "”", FileName = editing + ".txt", DefaultExt = "txt", Filter = "Equalizer APO configuration (*.txt)|*.txt|All files (*.*)|*.*" })
            {
                if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(dlg.FileName, CurrentText().Replace("\r\n", "\n").Replace("\n", "\r\n"), new System.Text.UTF8Encoding(false));
                    // files the EQ uses (impulse responses, includes) go next to it, where its relative paths find them
                    var files = Core.Profiles.Files(editing);
                    string dir = Path.GetDirectoryName(dlg.FileName);
                    int copied = 0;
                    foreach (var f in files)
                    {
                        string to = Path.Combine(dir, f);
                        if (File.Exists(to)) continue;
                        Directory.CreateDirectory(Path.GetDirectoryName(to));
                        File.Copy(Path.Combine(Core.Profiles.FilesDir(editing), f), to);
                        copied++;
                    }
                    if (files.Count > 0)
                        MessageBox.Show(FindForm(), "Exported, with the " + files.Count + " file" + (files.Count == 1 ? "" : "s") + " it uses next to it" +
                            (copied < files.Count ? " (" + (files.Count - copied) + " already there were left as they were)" : "") + ".", Program.Name);
                }
                catch (Exception ex) { Shell.Error(ex.Message); }
            }
        }

        void FilesMenu()
        {
            if (editing == null) return;
            var m = Theme.Menu();
            var files = Core.Profiles.Files(editing);
            var add = m.Items.Add("Add impulse response…", null, (s, e) => AddFiles());
            add.Enabled = doc != null;
            add.ToolTipText = "Adds a convolution (WAV, FLAC …) to the channel shown (All, Left or Right)";
            if (files.Count > 0)
            {
                m.Items.Add(new ToolStripSeparator());
                foreach (var f in files)
                {
                    string file = f;
                    var item = new ToolStripMenuItem(file);
                    item.DropDown = Theme.Menu();
                    if (doc != null && AudioFile.IsAudio(file))
                        item.DropDownItems.Add("Use again (convolution on the channel shown)", null, (s, e) => InsertLine(file));
                    item.DropDownItems.Add("Remove", null, (s, e) =>
                    {
                        if (MessageBox.Show(FindForm(), "Remove “" + file + "” from this EQ?", Program.Name, MessageBoxButtons.OKCancel) != DialogResult.OK) return;
                        try { Core.Profiles.RemoveFile(editing, file); } catch (Exception ex) { Shell.Error(ex.Message); return; }
                        if (doc != null)
                            foreach (var bl in doc.Blocks) bl.Other.RemoveAll(l => EqText.CommandOf(l) == "Convolution" && l.Substring(l.IndexOf(':') + 1).Trim() == file);
                        if (doc != null) { loading = true; eqEd.Load(doc, eqEd.Block); loading = false; Save(); }
                        if (editing == Core.ActiveProfile) Core.Changed();
                        Analyse();
                    });
                    m.Items.Add(item);
                }
            }
            m.Show(btnFiles, new Point(0, btnFiles.Height));
        }

        void AddFiles()
        {
            using (var dlg = new OpenFileDialog
            {
                Title = "Add impulse responses to “" + editing + "”", Multiselect = true,
                Filter = "Impulse responses (*.wav;*.flac;*.ogg;*.aiff;*.w64;*.caf)|*.wav;*.flac;*.ogg;*.oga;*.aif;*.aiff;*.w64;*.rf64;*.caf|All files (*.*)|*.*",
            })
            {
                if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
                foreach (var f in dlg.FileNames)
                {
                    try { InsertLine(Core.Profiles.AddFile(editing, f)); }
                    catch (Exception ex) { Shell.Error(Path.GetFileName(f) + ": " + ex.Message); }
                }
                Save();
                if (editing == Core.ActiveProfile) Core.Changed();
            }
        }


        /// Adds an impulse response to the channel shown (a convolution is per channel and linear).
        void InsertLine(string file)
        {
            if (doc == null || !AudioFile.IsAudio(file)) return;
            doc.Blocks[eqEd.Block].Other.Add("Convolution: " + file);
            loading = true;
            eqEd.Load(doc, eqEd.Block);
            loading = false;
            ScheduleSave();
            Analyse();
        }

        public override bool CanLeave()
        {
            if (dirty && editing != null) Save();   // changes are saved as they're made; save what's pending
            return true;
        }

        public void Save()
        {
            saveTimer.Stop();
            if (editing == null) return;
            string text = CurrentText();
            if (text == savedText) { SetDirty(false); return; }
            try { Core.Profiles.Save(editing, text); }
            catch (Exception ex) { Shell.Error(ex.Message); return; }
            savedText = text;
            SetDirty(false);
            if (editing == Core.ActiveProfile) Core.Changed();   // Equalizer APO picks it up now
        }

        void New()
        {
            if (!CanLeave()) return;
            string name = Shell.Prompt("Name for the new EQ:", "New EQ");
            if (name == null) return;
            name = Core.Profiles.UniqueName(name);
            Core.Profiles.Save(name, EqDoc.AutoMarker + "\r\nPreamp: 0 dB\r\n");
            Reload(name);
        }

        void Import()
        {
            if (!CanLeave()) return;
            using (var dlg = new OpenFileDialog
            {
                Title = "Import EQ", Multiselect = true,
                Filter = "EQ files and impulse responses|*.peace;*.txt;*.cfg;*.wav;*.flac;*.ogg;*.oga;*.aif;*.aiff;*.w64;*.rf64;*.caf|All files (*.*)|*.*",
            })
            {
                if (dlg.ShowDialog(FindForm()) != DialogResult.OK) return;
                string last = null;
                var notes = new List<string>();
                var problems = new List<string>();
                foreach (var file in dlg.FileNames)
                {
                    try
                    {
                        last = Core.Profiles.Import(file, notes);
                    }
                    catch (ImportException ex) { problems.Add(Path.GetFileName(file) + ": " + ex.Message); }
                    catch (IOException ex) { problems.Add(Path.GetFileName(file) + ": " + ex.Message); }
                }
                Reload(last ?? editing);
                if (problems.Count > 0 || notes.Count > 0)
                    MessageBox.Show(FindForm(), string.Join("\n\n", problems.Concat(notes)), Program.Name, MessageBoxButtons.OK,
                        problems.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            }
        }

        void Rename()
        {
            if (editing == null || !CanLeave()) return;
            string to = Shell.Prompt("New name:", editing);
            if (to == null) return;
            to = ProfileStore.CleanName(to);
            if (to.Length == 0 || to == editing) return;
            if (Core.Profiles.Exists(to)) { Shell.Error("An EQ called “" + to + "” already exists."); return; }
            string from = editing;
            try { Core.Profiles.Rename(from, to); } catch (Exception ex) { Shell.Error(ex.Message); return; }
            Core.Eapo.RemoveSynced(from);
            foreach (var r in Core.Settings.Rules) if (r.Profile == from) r.Profile = to;
            Core.ProfileRenamed(from, to);
            if (Core.Settings.DefaultProfile == from) Core.Settings.DefaultProfile = to;
            Core.SaveSettings();
            Reload(to);
            Core.Changed();
        }

        void Delete()
        {
            if (editing == null) return;
            int uses = Core.Settings.Rules.Count(r => r.Profile == editing) + (Core.Settings.DefaultProfile == editing ? 1 : 0);
            string msg = "Delete the EQ “" + editing + "”?" + (uses > 0 ? "\n\nRules that use it will switch to No EQ." : "");
            if (MessageBox.Show(FindForm(), msg, Program.Name, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            try { Core.Profiles.Delete(editing); } catch (Exception ex) { Shell.Error(ex.Message); return; }
            Core.Eapo.RemoveSynced(editing);
            foreach (var r in Core.Settings.Rules) if (r.Profile == editing) r.Profile = "";
            Core.ProfileRenamed(editing, null);
            if (Core.Settings.DefaultProfile == editing) Core.Settings.DefaultProfile = "";
            Core.SaveSettings();
            SetDirty(false);
            Reload(null);
            Core.Changed();
        }
    }
}
