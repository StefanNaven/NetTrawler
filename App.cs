using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("NetTrawler")]
[assembly: System.Reflection.AssemblyProduct("NetTrawler")]
[assembly: System.Reflection.AssemblyCompany("Rossolution")]
[assembly: System.Reflection.AssemblyDescription("Discover what's on your network.")]

namespace NetTrawler {
    static class Palette {
        public static bool Dark;
        public static Color Bg, Panel, Ink, Muted, Line, Accent, Select;
        public static void Set(bool dark) {
            Dark = dark;
            Bg = ColorTranslator.FromHtml(dark ? "#172127" : "#F1F4F3");
            Panel = ColorTranslator.FromHtml(dark ? "#202E36" : "#FFFFFF");
            Ink = ColorTranslator.FromHtml(dark ? "#E4EDED" : "#20363D");
            Muted = ColorTranslator.FromHtml(dark ? "#A8BEC5" : "#526B74");
            Line = ColorTranslator.FromHtml(dark ? "#394D57" : "#D6E0E2");
            Accent = ColorTranslator.FromHtml(dark ? "#70D4BE" : "#147865");
            Select = ColorTranslator.FromHtml(dark ? "#324F59" : "#DEEEE9");
        }
    }
    sealed class Radar : Control {
        public Radar() { DoubleBuffered = true; Size = new Size(54, 54); }
        protected override void OnPaint(PaintEventArgs e) {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = new Pen(Palette.Accent, 1.8f)) {
                e.Graphics.DrawEllipse(p, 5, 5, 42, 42); e.Graphics.DrawEllipse(p, 15, 15, 22, 22);
                e.Graphics.DrawLine(p, 26, 26, 43, 9); e.Graphics.DrawLine(p, 26, 5, 26, 47); e.Graphics.DrawLine(p, 5, 26, 47, 26);
            }
            using (var b = new SolidBrush(Palette.Accent)) { e.Graphics.FillEllipse(b, 12, 31, 7, 7); e.Graphics.FillEllipse(b, 31, 16, 7, 7); }
        }
    }
    sealed class ActionButton : Button {
        public bool Primary;
        public ActionButton() { SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true); }
        protected override void OnPaint(PaintEventArgs e) {
            Color fill = Primary && Enabled ? Palette.Dark ? ColorTranslator.FromHtml("#306F61") : Palette.Accent : Palette.Panel;
            e.Graphics.Clear(fill);
            using (var p = new Pen(Focused ? Palette.Accent : Palette.Line)) e.Graphics.DrawRectangle(p, 0, 0, Width - 1, Height - 1);
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, !Enabled ? Palette.Muted : Primary ? Color.White : Palette.Ink, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, new Rectangle(4, 4, Width - 8, Height - 8));
        }
    }
    public sealed class MainForm : Form {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr window, int message, IntPtr parameter, string text);
        readonly ComboBox adapters = new ComboBox(), preset = new ComboBox();
        readonly TextBox range = new TextBox(), ports = new TextBox(), search = new TextBox();
        readonly NumericUpDown timeout = new NumericUpDown();
        readonly CheckBox dns = new CheckBox(), discovered = new CheckBox();
        readonly Button scan = new ActionButton { Primary = true }, cancel = new ActionButton(), export = new ActionButton(), theme = new ActionButton();
        readonly Button saveScan = new ActionButton(), openScan = new ActionButton(), compareScan = new ActionButton();
        readonly ContextMenuStrip hostMenu = new ContextMenuStrip();
        NoteBook notes = new NoteBook();
        bool noteLoadFailed;
        Snapshot snapshot;
        readonly string dataDirectory;
        readonly Label summary = new Label(), status = new Label(), network = new Label(), details = new Label();
        readonly DataGridView grid = new DataGridView();
        readonly ProgressBar progress = new ProgressBar();
        readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
        readonly ConcurrentQueue<HostResult> incoming = new ConcurrentQueue<HostResult>();
        readonly List<HostResult> results = new List<HostResult>();
        readonly Stopwatch elapsed = new Stopwatch();
        List<AdapterInfo> interfaces = new List<AdapterInfo>();
        CancellationTokenSource cancellation;
        bool running, partial, closing;
        int total, sortColumn; bool descending;
        readonly string themePath;

        public MainForm() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Rossolution", "NetTrawler")) { }
        internal MainForm(string directory) {
            dataDirectory = directory; themePath = Path.Combine(directory, "theme.txt");
            bool dark = false;
            try { dark = File.Exists(themePath) && File.ReadAllText(themePath).Trim() == "dark"; } catch (IOException) { } catch (UnauthorizedAccessException) { }
            Palette.Set(dark);
            Text = "NetTrawler · Rossolution"; Font = new Font("Segoe UI", 10); StartPosition = FormStartPosition.CenterScreen;
            AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
            Size = new Size(1240, 820); MinimumSize = new Size(1060, 740);
            var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(24, 16, 24, 12), ColumnCount = 1, RowCount = 8 };
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 80));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 88));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 86));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 77));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 34));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 28));
            Controls.Add(root);
            var header = new Panel { Dock = DockStyle.Fill };
            header.Controls.Add(new Radar { Location = new Point(0, 4) });
            header.Controls.Add(new Label { Text = "NetTrawler", Font = new Font("Segoe UI", 25, FontStyle.Bold), Location = new Point(66, 0), AutoSize = true });
            header.Controls.Add(new Label { Text = "Discover what's on your network.", Location = new Point(69, 48), AutoSize = true, Tag = "muted" });
            theme.Text = dark ? "Ljust tema" : "Mörkt tema"; theme.Size = new Size(116, 35); theme.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            header.Controls.Add(theme); header.Resize += delegate { theme.Location = new Point(header.ClientSize.Width - theme.Width, 10); };
            Button[] historyButtons = { saveScan, openScan, compareScan };
            string[] historyTitles = { "Spara skanning", "Öppna skanning", "Jämför…" };
            for (int i = 0; i < historyButtons.Length; i++) { historyButtons[i].Text = historyTitles[i]; historyButtons[i].Size = new Size(125, 35); header.Controls.Add(historyButtons[i]); }
            header.Resize += delegate { for (int i = 0; i < historyButtons.Length; i++) historyButtons[i].Location = new Point(header.ClientSize.Width - 116 - (3 - i) * 133 - 8, 10); };
            saveScan.Enabled = compareScan.Enabled = false;
            saveScan.Click += delegate { SaveSnapshot(); }; openScan.Click += delegate { OpenSnapshot(); }; compareScan.Click += delegate { CompareSnapshot(); };
            theme.Click += delegate { Palette.Set(!Palette.Dark); theme.Text = Palette.Dark ? "Ljust tema" : "Mörkt tema"; ApplyTheme(); try { Directory.CreateDirectory(Path.GetDirectoryName(themePath)); File.WriteAllText(themePath, Palette.Dark ? "dark" : "light"); } catch (IOException) { status.Text = "Temat ändrat; inställningen kunde inte sparas."; } catch (UnauthorizedAccessException) { status.Text = "Temat ändrat; inställningen kunde inte sparas."; } };
            root.Controls.Add(header, 0, 0);

            var targets = Columns(40, 40, 20);
            adapters.DropDownStyle = ComboBoxStyle.DropDownList; adapters.Dock = DockStyle.Fill;
            StyleCombo(adapters); StyleCombo(preset);
            range.Dock = DockStyle.Fill;
            scan.Text = "Skanna nätverket"; scan.Dock = DockStyle.Fill; scan.Click += async delegate { await StartScan(); };
            targets.Controls.Add(Field("NÄTVERKSKORT", adapters), 0, 0);
            targets.Controls.Add(Field("IP-INTERVALL / CIDR", range), 1, 0);
            targets.Controls.Add(Field("", scan), 2, 0); root.Controls.Add(targets, 0, 1);
            var options = Columns(22, 45, 13, 20);
            preset.DropDownStyle = ComboBoxStyle.DropDownList; preset.Items.AddRange(new object[] { "Vanliga tjänster · 30 portar", "Webb · 80, 443, 8000, 8080, 8443", "Windows · 135, 139, 445, 3389", "Egna TCP-portar" }); preset.SelectedIndex = 0;
            ports.Text = PortCatalog.Standard; ports.Dock = DockStyle.Fill;
            preset.SelectedIndexChanged += delegate { if (preset.SelectedIndex == 0) ports.Text = PortCatalog.Standard; else if (preset.SelectedIndex == 1) ports.Text = "80,443,8000,8080,8443"; else if (preset.SelectedIndex == 2) ports.Text = "135,139,445,3389"; };
            ports.TextChanged += delegate { if ((preset.SelectedIndex == 0 && ports.Text != PortCatalog.Standard) || (preset.SelectedIndex == 1 && ports.Text != "80,443,8000,8080,8443") || (preset.SelectedIndex == 2 && ports.Text != "135,139,445,3389")) preset.SelectedIndex = 3; };
            timeout.Minimum = 100; timeout.Maximum = 3000; timeout.Increment = 100; timeout.Value = 500; timeout.Dock = DockStyle.Fill;
            dns.Text = "Slå upp värdnamn"; dns.Checked = true; dns.Dock = DockStyle.Fill;
            options.Controls.Add(Field("PORTPROFIL", preset), 0, 0); options.Controls.Add(Field("TCP-PORTAR · KOMMA ELLER INTERVALL", ports), 1, 0);
            options.Controls.Add(Field("TIMEOUT · MS", timeout), 2, 0); options.Controls.Add(Field("NAMNUPPTÄCKT", dns), 3, 0); root.Controls.Add(options, 0, 2);

            var toolbar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Margin = new Padding(0) };
            toolbar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 275)); toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 135)); toolbar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 145));
            discovered.Text = "Endast upptäckta"; discovered.Checked = true; discovered.AutoSize = true; discovered.Anchor = AnchorStyles.Left;
            search.Dock = DockStyle.Fill; search.Margin = new Padding(6, 8, 8, 8); search.AccessibleName = "Sök IP, namn, MAC eller tjänst";
            search.HandleCreated += delegate { SendMessage(search.Handle, 0x1501, new IntPtr(1), "Sök IP, namn, MAC eller tjänst"); };
            var searchBox = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0) }; searchBox.Controls.Add(search);
            search.TextChanged += delegate { RefreshGrid(); }; discovered.CheckedChanged += delegate { RefreshGrid(); };
            cancel.Text = "Avbryt"; cancel.Enabled = false; cancel.Dock = DockStyle.Fill; cancel.Margin = new Padding(4, 5, 4, 7); cancel.Click += delegate { if (cancellation != null) { cancellation.Cancel(); cancel.Enabled = false; status.Text = "Avbryter…"; } };
            export.Text = "Exportera CSV"; export.Enabled = false; export.Dock = DockStyle.Fill; export.Margin = new Padding(4, 5, 0, 7); export.Click += delegate { Export(); };
            toolbar.Controls.Add(discovered, 0, 0); toolbar.Controls.Add(searchBox, 1, 0); toolbar.Controls.Add(cancel, 2, 0); toolbar.Controls.Add(export, 3, 0); root.Controls.Add(toolbar, 0, 3);

            grid.Dock = DockStyle.Fill; grid.ReadOnly = true; grid.AllowUserToAddRows = false; grid.AllowUserToDeleteRows = false; grid.AllowUserToResizeRows = false; grid.RowHeadersVisible = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect; grid.MultiSelect = false; grid.AutoGenerateColumns = false; grid.BackgroundColor = Palette.Panel; grid.BorderStyle = BorderStyle.None;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal; grid.ColumnHeadersHeight = 42; grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing; grid.RowTemplate.Height = 36;
            string[] headings = { "IP-ADRESS", "NAMN / VÄRDNAMN", "MAC-ADRESS", "STATUS", "PING", "ÖPPNA TJÄNSTER (TCP)" }; int[] widths = { 135, 170, 160, 155, 70, 300 };
            for (int i = 0; i < headings.Length; i++) grid.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = headings[i], Width = widths[i], MinimumWidth = 60, SortMode = DataGridViewColumnSortMode.Programmatic, AutoSizeMode = i == 5 ? DataGridViewAutoSizeColumnMode.Fill : DataGridViewAutoSizeColumnMode.None });
            grid.ColumnHeaderMouseClick += delegate(object sender, DataGridViewCellMouseEventArgs e) { descending = sortColumn == e.ColumnIndex ? !descending : false; sortColumn = e.ColumnIndex; RefreshGrid(); };
            grid.SelectionChanged += delegate { ShowDetails(); };
            grid.ContextMenuStrip = hostMenu;
            grid.CellMouseDown += delegate(object sender, DataGridViewCellMouseEventArgs e) { if (e.Button == MouseButtons.Right && e.RowIndex >= 0) { grid.ClearSelection(); grid.CurrentCell = grid.Rows[e.RowIndex].Cells[0]; grid.Rows[e.RowIndex].Selected = true; } };
            hostMenu.Opening += delegate(object sender, System.ComponentModel.CancelEventArgs e) { hostMenu.Items.Clear(); var h = SelectedHost(); if (h == null) { e.Cancel = true; return; } BuildHostMenu(h); };
            grid.CellDoubleClick += delegate(object sender, DataGridViewCellEventArgs e) { if (e.RowIndex >= 0) EditNote(); };
            root.Controls.Add(grid, 0, 4);
            var below = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 2, ColumnCount = 1, Margin = new Padding(0, 9, 0, 0) };
            below.RowStyles.Add(new RowStyle(SizeType.Absolute, 29)); below.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            summary.Text = "Redo att upptäcka nätverket"; summary.Dock = DockStyle.Fill; summary.Font = new Font(Font, FontStyle.Bold);
            details.Text = "Välj ett nätverk och klicka på Skanna. Sökfältet filtrerar IP, namn, MAC och tjänster."; details.Dock = DockStyle.Fill; details.Tag = "muted";
            below.Controls.Add(summary, 0, 0); below.Controls.Add(details, 0, 1); root.Controls.Add(below, 0, 5);
            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Margin = new Padding(0) };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 230));
            status.Text = "Skanna nätverk som du äger eller har tillåtelse att inventera."; status.Dock = DockStyle.Fill; status.Tag = "muted";
            progress.Dock = DockStyle.Fill; progress.Margin = new Padding(5, 5, 0, 8); bottom.Controls.Add(status, 0, 0); bottom.Controls.Add(progress, 1, 0); root.Controls.Add(bottom, 0, 6);
            network.Text = "ROSSOLUTION  /  MAC: lokalt nät · Tjänster: portbaserade namn · IPv4 / TCP"; network.Dock = DockStyle.Fill; network.Tag = "muted"; network.Font = new Font("Segoe UI", 9); root.Controls.Add(network, 0, 7);

            adapters.SelectedIndexChanged += delegate { var a = adapters.SelectedItem as AdapterInfo; if (a != null) { range.Text = a.Cidr; status.Text = "Gateway: " + (a.Gateway.Length == 0 ? "saknas" : a.Gateway) + " · Egen IP: " + a.Address; } };
            try { interfaces = AdapterInfo.Read(); foreach (var a in interfaces) adapters.Items.Add(a); if (adapters.Items.Count > 0) adapters.SelectedIndex = 0; else { range.Text = "192.168.1.0/24"; status.Text = "Inget aktivt IPv4-nätverkskort. Ange ett IP-intervall manuellt."; } }
            catch (NetworkInformationException e) { range.Text = "192.168.1.0/24"; status.Text = "Kunde inte läsa nätverkskorten: " + e.Message; }
            timer.Interval = 250; timer.Tick += delegate { Drain(); }; timer.Start();
            FormClosing += delegate(object sender, FormClosingEventArgs e) { if (running) { e.Cancel = true; closing = true; cancellation.Cancel(); status.Text = "Avbryter och stänger…"; } };
            FormClosed += delegate { timer.Stop(); timer.Dispose(); };
            try { string path = Path.Combine(dataDirectory, "devices.xml"); if (File.Exists(path)) { notes = LocalFiles.Read<NoteBook>(path); if (notes.Items == null || notes.Items.Any(n => n == null || n.Key == null || n.Name == null || n.Notes == null)) throw new InvalidDataException("Ogiltiga enhetsanteckningar."); } }
            catch (Exception e) { noteLoadFailed = true; notes = new NoteBook(); status.Text = "Enhetsanteckningar kunde inte läsas: " + e.Message; }
            ApplyTheme();
        }
        static TableLayoutPanel Columns(params int[] sizes) {
            var p = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = sizes.Length, RowCount = 1, Margin = new Padding(0) };
            p.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            foreach (int s in sizes) p.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, s)); return p;
        }
        static void StyleCombo(ComboBox combo) {
            combo.DrawMode = DrawMode.OwnerDrawFixed;
            combo.DrawItem += delegate(object sender, DrawItemEventArgs e) {
                using (var b = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? Palette.Select : Palette.Panel)) e.Graphics.FillRectangle(b, e.Bounds);
                if (e.Index >= 0) TextRenderer.DrawText(e.Graphics, combo.Items[e.Index].ToString(), combo.Font, e.Bounds, Palette.Ink, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                e.DrawFocusRectangle();
            };
        }
        static Control Field(string title, Control input) {
            var p = new Panel { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 12, 10) };
            p.Controls.Add(new Label { Text = title, Location = new Point(0, 0), Size = new Size(500, 22), Font = new Font("Segoe UI", 8.5f, FontStyle.Bold), Tag = "muted" });
            input.Margin = new Padding(0); input.Dock = DockStyle.None; input.Location = new Point(0, 25); input.Size = new Size(100, 34); input.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            p.Controls.Add(input); p.Resize += delegate { input.Width = p.ClientSize.Width; }; return p;
        }
        void ApplyTheme() {
            Recolor(this);
            grid.EnableHeadersVisualStyles = false;
            grid.BackgroundColor = Palette.Panel; grid.GridColor = Palette.Line;
            grid.DefaultCellStyle.BackColor = Palette.Panel; grid.DefaultCellStyle.ForeColor = Palette.Ink; grid.DefaultCellStyle.SelectionBackColor = Palette.Select; grid.DefaultCellStyle.SelectionForeColor = Palette.Ink;
            grid.DefaultCellStyle.Padding = new Padding(5, 0, 0, 0);
            grid.ColumnHeadersDefaultCellStyle.BackColor = Palette.Panel; grid.ColumnHeadersDefaultCellStyle.ForeColor = Palette.Muted; grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Palette.Panel; grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Palette.Ink;
            grid.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            scan.BackColor = Palette.Dark ? ColorTranslator.FromHtml("#306F61") : Palette.Accent; scan.ForeColor = Color.White;
            Invalidate(true);
        }
        internal static void Recolor(Control c) {
            c.BackColor = c is TextBox || c is ComboBox || c is NumericUpDown || c is Button ? Palette.Panel : Palette.Bg;
            c.ForeColor = c.Tag as string == "muted" ? Palette.Muted : Palette.Ink;
            var button = c as Button; if (button != null) { button.FlatStyle = FlatStyle.Flat; button.FlatAppearance.BorderColor = Palette.Line; button.Cursor = Cursors.Hand; }
            foreach (Control child in c.Controls) Recolor(child); c.Invalidate();
        }
        async Task StartScan() {
            if (running) return;
            AddressRange target; int[] selectedPorts;
            try { target = AddressRange.Parse(range.Text); selectedPorts = PortCatalog.Parse(ports.Text); }
            catch (FormatException e) { MessageBox.Show(this, e.Message, "Kontrollera skanningen", MessageBoxButtons.OK, MessageBoxIcon.Information); return; }
            cancellation = new CancellationTokenSource(); running = true; partial = true; results.Clear(); grid.Rows.Clear();
            snapshot = new Snapshot { CapturedUtc = DateTime.UtcNow, Scope = CurrentScope(), Target = range.Text.Trim(), TestedPorts = selectedPorts, Timeout = (int)timeout.Value, Partial = true };
            total = target.Count; progress.Maximum = total; progress.Value = 0; SetRunning(true); elapsed.Restart();
            status.Text = "Skannar " + AddressRange.Address(target.First) + " – " + AddressRange.Address(target.Last) + " · " + selectedPorts.Length + " TCP-portar";
            bool resolve = dns.Checked; int milliseconds = (int)timeout.Value;
            try {
                await Task.Run(() => Scanner.Run(target, selectedPorts, milliseconds, resolve, interfaces, cancellation.Token, host => incoming.Enqueue(host)));
                partial = false; status.Text = "Slutförd · " + elapsed.Elapsed.TotalSeconds.ToString("N1") + " s · Inget svar kan bero på brandvägg eller timeout.";
            } catch (OperationCanceledException) { status.Text = "Avbruten · Delresultat från färdigkontrollerade adresser har behållits."; }
            catch (Exception e) { status.Text = "Skanningen stoppades · Delresultat behålls."; MessageBox.Show(this, e.Message, "Skanningsfel", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            finally {
                elapsed.Stop(); running = false; Drain(); snapshot.Partial = partial; RefreshGrid(); UpdateSummary(); SetRunning(false); cancellation.Dispose(); cancellation = null;
                if (closing) Close();
            }
        }
        void SetRunning(bool value) {
            foreach (Control c in new Control[] { scan, adapters, range, ports, preset, timeout, dns }) c.Enabled = !value;
            cancel.Enabled = value; export.Enabled = results.Count > 0;
            openScan.Enabled = !value; saveScan.Enabled = compareScan.Enabled = !value && snapshot != null && results.Count > 0;
        }
        void Drain() {
            HostResult host; bool changed = false;
            while (incoming.TryDequeue(out host)) { results.Add(host); changed = true; }
            if (changed) { progress.Value = Math.Min(results.Count, progress.Maximum); RefreshGrid(); export.Enabled = true; }
            if (changed || running) UpdateSummary();
        }
        void UpdateSummary() {
            summary.Text = results.Count(h => h.Responded) + " svarar   ·   " + results.Count(h => !h.Responded && h.Mac.Length > 0) + " ARP-poster   ·   " + results.Sum(h => h.Ports.Count) + " öppna portar   ·   " + results.Count + " / " + total + " adresser" + (running ? "   ·   " + elapsed.Elapsed.ToString(@"mm\:ss") : partial ? "   ·   DELRESULTAT" : "");
        }
        void RefreshGrid() {
            string selected = grid.CurrentRow != null && grid.CurrentRow.Tag != null ? ((HostResult)grid.CurrentRow.Tag).Address : null;
            int scroll = grid.FirstDisplayedScrollingRowIndex;
            string query = search.Text.Trim();
            var visible = results.Where(h => (!discovered.Checked || h.Responded || h.Mac.Length > 0) &&
                (query.Length == 0 || (h.Address + " " + h.Hostname + " " + h.Mac + " " + h.Services + " " + h.Role + " " + h.Status + " " + Note(h).Name + " " + Note(h).Notes).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0));
            Func<HostResult, IComparable> key = h => h.Number;
            if (sortColumn == 1) key = h => DisplayName(h); else if (sortColumn == 2) key = h => h.Mac; else if (sortColumn == 3) key = h => h.Status; else if (sortColumn == 4) key = h => h.PingMs ?? long.MaxValue; else if (sortColumn == 5) key = h => h.Ports.Count;
            var ordered = descending ? visible.OrderByDescending(key).ThenBy(h => h.Number) : visible.OrderBy(key).ThenBy(h => h.Number);
            grid.SuspendLayout(); grid.Rows.Clear();
            foreach (var h in ordered) {
                int row = grid.Rows.Add(h.Address, DisplayName(h), h.Mac.Length == 0 ? "—" : h.Mac, h.Status, h.PingMs.HasValue ? h.PingMs.Value + " ms" : "—", h.Services.Length == 0 ? "—" : h.Services);
                grid.Rows[row].Tag = h;
                grid.Rows[row].Cells[1].ToolTipText = "Värdnamn: " + h.Hostname + " · Källa: " + (h.NameSource.Length > 0 ? h.NameSource : "okänd") + "\n" + h.NameDetail + "\n" + Note(h).Notes;
                if (h.Address == selected) grid.CurrentCell = grid.Rows[row].Cells[0];
            }
            if (scroll >= 0 && grid.Rows.Count > 0) grid.FirstDisplayedScrollingRowIndex = Math.Min(scroll, grid.Rows.Count - 1);
            foreach (DataGridViewColumn c in grid.Columns) c.HeaderCell.SortGlyphDirection = c.Index == sortColumn ? descending ? SortOrder.Descending : SortOrder.Ascending : SortOrder.None;
            grid.ResumeLayout(); ShowDetails();
        }
        void ShowDetails() {
            var h = grid.CurrentRow == null ? null : grid.CurrentRow.Tag as HostResult;
            details.Text = h == null ? "Sök IP, namn, MAC eller tjänst. Avmarkera Endast upptäckta för att se adresser utan svar." :
                h.Address + (h.Role.Length > 0 ? " · " + h.Role : "") + " · Namn: " + (h.Hostname.Length > 0 ? h.Hostname + " (" + (h.NameSource.Length > 0 ? h.NameSource : "källa okänd") + ")" : "saknas") + " · " + (h.Evidence.Length > 0 ? "Svar via " + h.Evidence : "Inget aktivt svar bekräftat") + "\n" + (h.NameDetail.Length > 0 ? h.NameDetail + " " : "") + (Note(h).Notes.Length > 0 ? Note(h).Notes.Replace("\r", " ").Replace("\n", " ") : "Högerklicka för åtgärder · Dubbelklicka för namn och anteckning.");
        }
        string CurrentScope() {
            var adapter = adapters.SelectedItem as AdapterInfo;
            if (adapter == null) return "Manuellt nätverk";
            string[] parts = adapter.Cidr.Split('/'); int prefix = int.Parse(parts[1]);
            uint mask = prefix == 0 ? 0 : uint.MaxValue << (32 - prefix);
            return AddressRange.Address(AddressRange.Number(adapter.Address) & mask) + "/" + prefix + " · gateway " + adapter.Gateway;
        }
        DeviceNote Note(HostResult host) { return notes.Find(host, snapshot == null ? CurrentScope() : snapshot.Scope); }
        string DisplayName(HostResult host) { var note = Note(host); return note.Name.Length > 0 ? note.Name : host.Hostname.Length > 0 ? host.Hostname : "—"; }
        HostResult SelectedHost() { return grid.CurrentRow == null ? null : grid.CurrentRow.Tag as HostResult; }
        internal void SaveNote(HostResult host, string name, string text) {
            if (noteLoadFailed) throw new InvalidDataException("Den befintliga devices.xml kunde inte läsas och skrivs därför inte över. Säkerhetskopiera eller reparera filen och starta om programmet.");
            var updated = new NoteBook { Items = new List<DeviceNote>(notes.Items) };
            updated.Set(new DeviceNote { Key = Note(host).Key, Name = name.Trim(), Notes = text.Trim() });
            LocalFiles.Write(Path.Combine(dataDirectory, "devices.xml"), updated);
            notes = updated; RefreshGrid();
        }
        void EditNote() {
            var host = SelectedHost(); if (host == null) return;
            var note = Note(host);
            using (var dialog = new NoteDialog(host.Address, note)) {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { SaveNote(host, dialog.DeviceName, dialog.Notes); status.Text = "Namn och anteckning sparade lokalt."; }
                catch (Exception e) { MessageBox.Show(this, e.Message, "Kunde inte spara anteckningen"); }
            }
        }
        void MenuAction(ToolStripItemCollection items, string title, Action action, bool enabled) {
            var item = items.Add(title); item.Enabled = enabled;
            item.Click += delegate { try { action(); } catch (Exception e) { MessageBox.Show(this, e.Message, "Åtgärden kunde inte utföras"); } };
        }
        void BuildHostMenu(HostResult host) {
            MenuAction(hostMenu.Items, "Namn och anteckning…", EditNote, true);
            hostMenu.Items.Add(new ToolStripSeparator());
            MenuAction(hostMenu.Items, "Kopiera IP-adress", () => Clipboard.SetText(host.Address), true);
            MenuAction(hostMenu.Items, "Kopiera MAC-adress", () => Clipboard.SetText(host.Mac), host.Mac.Length > 0);
            MenuAction(hostMenu.Items, "Kopiera enhetsrad", () => Clipboard.SetText(string.Join("\t", new[] { host.Address, DisplayName(host), host.Hostname, host.Mac, host.Status, host.Services, Note(host).Notes })), true);
            var web = new ToolStripMenuItem("Öppna webbgränssnitt"); hostMenu.Items.Add(web);
            foreach (int port in host.Ports.Where(p => new[] { 80, 443, 8000, 8080, 8443 }.Contains(p))) {
                int selectedPort = port; bool secure = port == 443 || port == 8443;
                MenuAction(web.DropDownItems, (secure ? "HTTPS" : "HTTP") + " · " + port, () => Process.Start(new ProcessStartInfo((secure ? "https://" : "http://") + host.Address + ":" + selectedPort + "/") { UseShellExecute = true }), true);
            }
            web.Enabled = web.DropDownItems.Count > 0;
            MenuAction(hostMenu.Items, "Fjärrskrivbord (RDP)", () => Process.Start(new ProcessStartInfo("mstsc.exe", "/v:" + host.Address) { UseShellExecute = true }), true);
            MenuAction(hostMenu.Items, "SSH i terminal", () => Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -NoExit -Command ssh.exe " + host.Address) { UseShellExecute = true }), true);
            MenuAction(hostMenu.Items, "Kontinuerlig ping", () => Process.Start(new ProcessStartInfo("ping.exe", "-t " + host.Address) { UseShellExecute = true }), true);
        }
        internal Snapshot CaptureSnapshot() {
            if (snapshot == null) throw new InvalidOperationException("Gör eller öppna en skanning först.");
            snapshot.Hosts = results.ToList(); snapshot.Partial = partial; return snapshot;
        }
        internal void LoadSnapshot(string path) {
            var loaded = LocalFiles.Read<Snapshot>(path); loaded.Validate();
            snapshot = loaded; partial = loaded.Partial; results.Clear(); results.AddRange(loaded.Hosts);
            range.Text = loaded.Target; ports.Text = string.Join(",", loaded.TestedPorts); timeout.Value = Math.Max(timeout.Minimum, Math.Min(timeout.Maximum, loaded.Timeout));
            total = results.Count; progress.Maximum = Math.Max(1, total); progress.Value = total; search.Clear();
            RefreshGrid(); UpdateSummary(); SetRunning(false);
            status.Text = "Öppnad: " + loaded.CapturedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm") + " · " + loaded.Scope + (partial ? " · Delresultat" : "");
        }
        void SaveSnapshot() {
            using (var dialog = new SaveFileDialog { Filter = "NetTrawler-skanning (*.netscan)|*.netscan", FileName = "NetTrawler-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".netscan" }) {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { LocalFiles.Write(dialog.FileName, CaptureSnapshot()); status.Text = "Skanning sparad" + (partial ? " · Delresultat" : "") + " · " + dialog.FileName; }
                catch (Exception e) { MessageBox.Show(this, e.Message, "Kunde inte spara skanningen"); }
            }
        }
        void OpenSnapshot() {
            using (var dialog = new OpenFileDialog { Filter = "NetTrawler-skanning (*.netscan)|*.netscan", Title = "Öppna sparad skanning" }) {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { LoadSnapshot(dialog.FileName); } catch (Exception e) { MessageBox.Show(this, e.Message, "Kunde inte öppna skanningen"); }
            }
        }
        void CompareSnapshot() {
            using (var dialog = new OpenFileDialog { Filter = "NetTrawler-skanning (*.netscan)|*.netscan", Title = "Välj tidigare skanning att jämföra med aktuellt resultat" }) {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { var before = LocalFiles.Read<Snapshot>(dialog.FileName); var after = CaptureSnapshot(); using (var view = new ComparisonDialog(before, after)) view.ShowDialog(this); }
                catch (Exception e) { MessageBox.Show(this, e.Message, "Kunde inte jämföra skanningarna"); }
            }
        }
        void Export() {
            using (var dialog = new SaveFileDialog { Filter = "CSV (*.csv)|*.csv", FileName = "NetTrawler-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".csv", Title = "Exportera samtliga färdigkontrollerade adresser" }) {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
                try { Csv.Write(dialog.FileName, results.ToArray(), partial, Note); status.Text = "CSV sparad · " + results.Count + " adresser, oberoende av sökfilter" + (partial ? " · Delresultat" : ""); }
                catch (IOException e) { MessageBox.Show(this, e.Message, "Kunde inte exportera"); } catch (UnauthorizedAccessException e) { MessageBox.Show(this, e.Message, "Kunde inte exportera"); }
            }
        }
        internal void Render(string path, bool dark) {
            Palette.Set(dark); theme.Text = dark ? "Ljust tema" : "Mörkt tema"; ApplyTheme(); Show(); Application.DoEvents();
            using (var bitmap = new Bitmap(Width, Height)) { DrawToBitmap(bitmap, new Rectangle(0, 0, Width, Height)); bitmap.Save(path); }
            Hide();
        }
        internal void Preview(IEnumerable<HostResult> hosts) {
            range.Text = "192.168.1.0/24"; preset.SelectedIndex = 0; dns.Checked = true;
            results.Clear(); results.AddRange(hosts); total = results.Count; partial = false; RefreshGrid(); UpdateSummary(); SetRunning(false);
            status.Text = "Exempeldata för gränssnittstest · Dessa enheter har inte skannats.";
        }
        protected override void Dispose(bool disposing) {
            if (disposing) { timer.Dispose(); hostMenu.Dispose(); }
            base.Dispose(disposing);
        }
    }
    static class Program {
        [STAThread] static void Main() { Application.EnableVisualStyles(); Application.SetCompatibleTextRenderingDefault(false); Application.Run(new MainForm()); }
    }
}
