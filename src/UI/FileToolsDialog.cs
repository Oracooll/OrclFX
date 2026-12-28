using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace OrclFileExplorer
{
    // One modal preview surface for search, checksums, batch rename and one-way copy.
    sealed class FileToolsDialog : Form
    {
        public readonly ListView Grid = new ListView();
        public readonly FlowLayoutPanel Inputs = new FlowLayoutPanel();
        readonly FlowLayoutPanel commands = new FlowLayoutPanel();
        readonly Label note = new Label();
        readonly Button stop;
        readonly Timer timer = new Timer { Interval = 120 };
        readonly Timer debounce = new Timer { Interval = 260 };
        ToolJob active;
        bool closing;

        public FileToolsDialog(Form owner, string title, params string[] headings)
        {
            MainForm.StyleDialog(this);
            Font = owner.Font;
            Text = title + "   —   OrclFX";
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Theme.Menu;
            ForeColor = Theme.Text;
            Padding = new Padding(12);
            AutoScaleMode = AutoScaleMode.None;
            var bounds = Screen.FromControl(owner).WorkingArea;
            ClientSize = new Size(Math.Min(bounds.Width - 48, Native.Px(1000)), Math.Min(bounds.Height - 92, Native.Px(570)));
            MinimumSize = new Size(Math.Min(580, Width), Math.Min(400, Height));
            Inputs.Dock = DockStyle.Top;
            Inputs.AutoSize = true;
            Inputs.AutoScroll = true;
            Inputs.MaximumSize = new Size(0, ClientSize.Height / 2);
            commands.AutoSize = true;
            commands.Dock = DockStyle.Bottom;
            note.Dock = DockStyle.Bottom;
            note.Height = Font.Height * 2;
            note.TextAlign = ContentAlignment.MiddleLeft;
            note.AutoEllipsis = true;
            note.UseMnemonic = false;
            Grid.Dock = DockStyle.Fill;
            Grid.FullRowSelect = true;
            Grid.HideSelection = false;
            Grid.ShowItemToolTips = true;
            Grid.BackColor = Theme.Input;
            Grid.ForeColor = Theme.Text;
            Grid.View = View.Details;
            foreach (string h in headings) Grid.Columns.Add(h, Math.Max(150, (ClientSize.Width - 60) / headings.Length));
            Grid.KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Control && e.KeyCode == Keys.C && Grid.SelectedItems.Count > 0)
                {
                    Try(delegate { Clipboard.SetText(string.Join(Environment.NewLine, Grid.SelectedItems.Cast<ListViewItem>()
                        .Select(i => string.Join("\t", i.SubItems.Cast<ListViewItem.ListViewSubItem>().Select(s => s.Text))))); });
                    e.SuppressKeyPress = true;
                }
            };
            Controls.Add(Grid);
            Controls.Add(note);
            Controls.Add(commands);
            Controls.Add(Inputs);
            stop = ActionButton("Stop", delegate { if (active != null) active.Stop = true; });
            stop.Enabled = false;
            timer.Tick += delegate { if (active != null) note.Text = active.Progress; };
            FormClosing += delegate(object sender, FormClosingEventArgs e)
            {
                debounce.Stop();
                if (active == null) return;
                active.Stop = true;
                closing = true;
                e.Cancel = true;
            };
            KeyPreview = true;
            KeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; Close(); }
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { timer.Dispose(); debounce.Dispose(); }
            base.Dispose(disposing);
        }

        public void Try(Action body)
        {
            try { body(); }
            catch (Exception ex) { MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        }
        public void Note(string text) { note.Text = text; }

        public Button ActionButton(string text, Action action)
        {
            var b = new Button { AutoSize = true, Text = text, FlatStyle = FlatStyle.Flat, ForeColor = Theme.Text };
            b.Click += delegate { Try(action); };
            commands.Controls.Add(b);
            return b;
        }

        public TextBox Field(string caption, string value, int width)
        {
            Inputs.Controls.Add(new Label { AutoSize = true, Text = caption, Padding = new Padding(0, 5, 0, 0) });
            var box = new TextBox { Width = Math.Min(Native.Px(width), ClientSize.Width - 72), Text = value,
                ForeColor = Theme.Text, BackColor = Theme.Input, AccessibleName = caption };
            Inputs.Controls.Add(box);
            return box;
        }

        public CheckBox Check(string text, bool initial)
        {
            var b = new CheckBox { AutoSize = true, Text = text, Checked = initial };
            Inputs.Controls.Add(b);
            return b;
        }

        public static ListViewItem Row(object value, params string[] columns)
        {
            return new ListViewItem(columns) { Tag = value, ToolTipText = string.Join(Environment.NewLine, columns) };
        }

        public void Display(IEnumerable<ListViewItem> rows, string message)
        {
            Grid.BeginUpdate();
            try { Grid.Items.Clear(); Grid.Items.AddRange(rows.ToArray()); }
            finally { Grid.EndUpdate(); }
            note.Text = message;
        }

        public void Live(TextBox text, Action run)
        {
            text.TextChanged += delegate
            {
                if (active != null) active.Stop = true;
                debounce.Stop();
                debounce.Start();
            };
            debounce.Tick += delegate
            {
                if (active != null) return;
                debounce.Stop();
                Try(run);
            };
        }

        public void Run<T>(Func<ToolJob,T> work, Action<T> done, bool live = false)
        {
            if (active != null) return;
            ToolJob job = active = new ToolJob();
            var worker = new BackgroundWorker();
            Inputs.Enabled = live;
            Grid.Enabled = false;
            var enabled = commands.Controls.Cast<Button>().Where(b => b.Enabled).ToList();
            foreach (var b in enabled) b.Enabled = false;
            stop.Enabled = true;
            timer.Start();
            worker.DoWork += delegate(object sender, DoWorkEventArgs e)
            {
                try { e.Result = work(job); }
                catch (OperationCanceledException) { e.Cancel = true; }
            };
            worker.RunWorkerCompleted += delegate(object sender, RunWorkerCompletedEventArgs e)
            {
                worker.Dispose();
                timer.Stop();
                active = null;
                if (closing) { Close(); return; }
                Grid.Enabled = Inputs.Enabled = true;
                stop.Enabled = false;
                foreach (var b in enabled) b.Enabled = true;
                if (e.Error != null) note.Text = e.Error.Message;
                else if (e.Cancelled) note.Text = "Stopped";
                else Try(delegate { done((T)e.Result); });
            };
            worker.RunWorkerAsync();
        }

        public bool Confirm(string message)
        {
            return MessageBox.Show(this, message, Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }
    }
}
