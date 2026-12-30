using System;
using System.Drawing;
using System.Windows.Forms;

namespace NetTrawler {
    sealed class NoteDialog : Form {
        readonly TextBox name = new TextBox(), notes = new TextBox();
        public string DeviceName { get { return name.Text; } }
        public string Notes { get { return notes.Text; } }
        public NoteDialog(string address, DeviceNote note) {
            Text = "Namn och anteckning · " + address; Size = new Size(540, 410); MinimumSize = Size;
            StartPosition = FormStartPosition.CenterParent; Font = new Font("Segoe UI", 10); MinimizeBox = false; MaximizeBox = false;
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(20), ColumnCount = 1, RowCount = 6 };
            foreach (int height in new[] { 25, 38, 25 }) layout.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
            layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
            name.Text = note.Name; name.MaxLength = 120; name.Dock = DockStyle.Fill;
            notes.Text = note.Notes; notes.MaxLength = 4000; notes.Multiline = true; notes.ScrollBars = ScrollBars.Vertical; notes.Dock = DockStyle.Fill;
            layout.Controls.Add(new Label { Text = "Eget namn", AutoSize = true }, 0, 0); layout.Controls.Add(name, 0, 1);
            layout.Controls.Add(new Label { Text = "Anteckning", AutoSize = true }, 0, 2); layout.Controls.Add(notes, 0, 3);
            layout.Controls.Add(new Label { Text = "Sparas lokalt. Töm båda fälten för att ta bort märkningen.", Dock = DockStyle.Fill }, 0, 4);
            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
            var save = new ActionButton { Text = "Spara", DialogResult = DialogResult.OK, Size = new Size(110, 32), Primary = true };
            var cancel = new ActionButton { Text = "Avbryt", DialogResult = DialogResult.Cancel, Size = new Size(110, 32) };
            actions.Controls.Add(save); actions.Controls.Add(cancel); layout.Controls.Add(actions, 0, 5); Controls.Add(layout); AcceptButton = save; CancelButton = cancel;
            MainForm.Recolor(this);
        }
    }
    sealed class ComparisonDialog : Form {
        public ComparisonDialog(Snapshot before, Snapshot after) {
            var changes = Comparison.Between(before, after);
            Text = "Jämför skanningar · NetTrawler"; Size = new Size(1100, 650); MinimumSize = new Size(800, 450);
            StartPosition = FormStartPosition.CenterParent; Font = new Font("Segoe UI", 10);
            var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), RowCount = 3, ColumnCount = 1 };
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 110)); layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100)); layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
            layout.Controls.Add(new Label { Dock = DockStyle.Fill, Text = "Tidigare: " + before.CapturedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") + "   →   Aktuellt: " + after.CapturedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss") +
                "\n" + changes.Count + " adresser med ändringar eller begränsad jämförbarhet · Jämförelse per IP-adress.\nBara gemensamt kontrollerade portar jämförs. Timeout: " + before.Timeout + " / " + after.Timeout + " ms.\n" +
                (before.Partial || after.Partial ? "Delresultat ingår. Okontrollerade adresser räknas inte som saknade." : "Uteblivet svar eller en port utan bekräftad anslutning bevisar inte att enheten eller tjänsten är borta.") }, 0, 0);
            var table = new DataGridView { Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false, RowHeadersVisible = false, BackgroundColor = Palette.Panel, AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.AllCells, SelectionMode = DataGridViewSelectionMode.FullRowSelect };
            table.Columns.Add("address", "IP-adress"); table.Columns.Add("before", "Tidigare"); table.Columns.Add("after", "Aktuellt"); table.Columns.Add("description", "Förändring");
            table.Columns[0].Width = 130; table.Columns[1].Width = table.Columns[2].Width = 145; table.Columns[3].AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
            table.DefaultCellStyle.WrapMode = DataGridViewTriState.True;
            foreach (var c in changes) table.Rows.Add(c.Address, c.Before, c.After, c.Description);
            if (changes.Count == 0) table.Rows.Add("—", "—", "—", "Inga ändringar hittades bland jämförbara adresser och portar.");
            layout.Controls.Add(table, 0, 1);
            var close = new ActionButton { Text = "Stäng", Dock = DockStyle.Right, Width = 110, DialogResult = DialogResult.Cancel, Margin = new Padding(3, 8, 3, 0) }; layout.Controls.Add(close, 0, 2);
            Controls.Add(layout); CancelButton = close; MainForm.Recolor(this);
            table.BackgroundColor = Palette.Panel; table.GridColor = Palette.Line; table.EnableHeadersVisualStyles = false;
            table.DefaultCellStyle.BackColor = Palette.Panel; table.DefaultCellStyle.ForeColor = Palette.Ink; table.DefaultCellStyle.SelectionBackColor = Palette.Select; table.DefaultCellStyle.SelectionForeColor = Palette.Ink;
            table.ColumnHeadersDefaultCellStyle.BackColor = Palette.Panel; table.ColumnHeadersDefaultCellStyle.ForeColor = Palette.Ink;
        }
    }
}
