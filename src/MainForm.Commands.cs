using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace OrclFileExplorer
{
    partial class MainForm
    {
        sealed class Command
        {
            public string Name, BuiltIn;
            public Action Run;
            public Keys Key;
            public override string ToString()
            {
                return Name + (Key == Keys.None ? BuiltIn : "    " + new KeysConverter().ConvertToString(Key));
            }
        }

        readonly List<Command> commands = new List<Command>();
        bool scaleIcons;
        void Register(string name, Action run, string standard = "")
        {
            commands.Add(new Command { Name = name, Run = run, BuiltIn = standard == "" ? "" : "    " + standard });
        }

        void InitCommands(string[] settings)
        {
            Register("Find files", ShowFind, "Ctrl+F");
            Register("Quick filter", delegate { ToolFind(true); });
            Register("Advanced and saved searches", delegate { ToolFind(false); });
            Register("Check SHA-256", delegate { ToolInspect(false); });
            Register("Find duplicates", delegate { ToolInspect(true); });
            Register("Batch rename files", delegate { ToolBatch(false); });
            Register("Compare folders / one-way sync", ToolCompare);
            string[] names = { "Automatic", "Light", "Dark", "Paper" };
            for (int i = 0; i < names.Length; i++)
            {
                int index = i;
                Register("Theme: " + names[i], delegate { titleBar.ThemeButtons[index].TestClick(); });
            }
            Register("New tab", delegate { ActivePane.NewTab(); }, "Ctrl+T");
            Register("Open terminal here", delegate { if (ActivePane.ActiveTab != null) OpenTerminal(ActivePane.ActiveTab); }, "Ctrl+Alt+T");
            Register("Toggle folder tree", delegate { SetShowTree(!ShowTree); }, "Alt+T");
            Register("Toggle preview", delegate { SetShowPreview(!ShowPreview); }, "Alt+P");
            Register("Toggle shortcuts", delegate { SetShowShortcuts(!ShowShortcuts); }, "Alt+S");
            Register("Toggle touch mode", delegate { SetTouchMode(!TouchWanted); });
            Register("Themes and text", delegate { titleBar.ThemesButton.TestClick(); });
            Register("Toggle bold text", ToggleBold);
            Register("Reset interface scale", delegate { SetScale(100); }, "Ctrl+0");
            Register("Reopen closed tab", delegate { ReopenClosed(); }, "Ctrl+Shift+T");
            Register("Go to pane home", OpenHome, "Alt+Home");
            Register("Copy selection or folder as table", delegate { ExportSelection(true); });
            Register("Jump to folder", delegate { QuickJump(); }, "Ctrl+G");
            Register("Copy full paths", delegate { ExportSelection(false); }, "Ctrl+Shift+C");
            for (int i = 1; i <= 4; i++)
            {
                int count = i;
                Register(count + (count == 1 ? " pane" : " panes"), delegate { SetPaneCount(count); }, "Alt+" + count);
            }
            for (int i = 0; i < AllViewNames.Length; i++)
            {
                int k = i;
                Register("View: " + AllViewNames[i], delegate { SetViewMode(AllViewModes[k,0], AllViewModes[k,1]); }, "Ctrl+Shift+" + (k+1));
            }
            Register("Compare two selected pictures", ComparePhotos);
            if (settings == null) return;
            foreach (string line in settings)
            {
                if (line == "hideviews=1") titleBar.HideViews = true;
                if (line == "hidethemes=1") titleBar.HideThemes = true;
                if (line == "scaleicons=1") scaleIcons = true;
                if (!line.StartsWith("binding=")) continue;
                string[] parts = line.Substring(8).Split('|');
                int n;
                if (parts.Length != 2 || !int.TryParse(parts[1], out n) || !AllowedKey((Keys)n)) continue;
                Command c = commands.Find(delegate(Command x) { return x.Name == parts[0]; });
                if (c != null && !commands.Exists(delegate(Command x) { return x.Key == (Keys)n; })) c.Key = (Keys)n;
            }
            titleBar.FitButtons();
        }

        void SaveCommands(System.Text.StringBuilder sb)
        {
            if (titleBar.HideViews) sb.AppendLine("hideviews=1");
            if (titleBar.HideThemes) sb.AppendLine("hidethemes=1");
            if (scaleIcons) sb.AppendLine("scaleicons=1");
            foreach (Command c in commands)
                if (c.Key != Keys.None) sb.AppendLine("binding=" + c.Name + "|" + (int)c.Key);
        }

        internal static bool AllowedKey(Keys chord)
        {
            Keys k = chord & Keys.KeyCode;
            return (chord & Keys.Modifiers) == (Keys.Control | Keys.Shift) &&
                k >= Keys.A && k <= Keys.Z && "ABDIJKMOQRY".IndexOf((char)k) >= 0;
        }

        bool CommandKey(Keys chord)
        {
            if (chord == (Keys.Control | Keys.Shift | Keys.P))
            {
                if (!keyRepeat) Palette(false);
                return true;
            }
            foreach (Command c in commands)
                if (c.Key != Keys.None && c.Key == chord) { if (!keyRepeat) c.Run(); return true; }
            return false;
        }

        internal void AddExtraTools(ToolStripItemCollection items)
        {
            items.Add("Command palette…   Ctrl+Shift+P", null, delegate { Palette(false); });
            ToolStripMenuItem menu = new ToolStripMenuItem("Workspace settings");
            menu.DropDown.Renderer = new MenuRenderer();
            items.Add(menu);
            menu.DropDownItems.Add("Keyboard shortcuts…", null, delegate { Palette(true); });
            menu.DropDownItems.Add("Reset custom shortcuts", null, delegate {
                foreach (Command c in commands) c.Key = Keys.None;
                StateChanged();
            });
            ToolStripMenuItem views = new ToolStripMenuItem("View buttons");
            views.Checked = !titleBar.HideViews;
            views.Click += delegate { titleBar.HideViews = !titleBar.HideViews; titleBar.FitButtons(); StateChanged(); };
            menu.DropDownItems.Add(views);
            ToolStripMenuItem themes = new ToolStripMenuItem("Theme buttons");
            themes.Checked = !titleBar.HideThemes;
            themes.Click += delegate { titleBar.HideThemes = !titleBar.HideThemes; titleBar.FitButtons(); StateChanged(); };
            menu.DropDownItems.Add(themes);
            menu.DropDownItems.Add("Reset title bar", null, delegate {
                titleBar.HideViews = titleBar.HideThemes = false;
                titleBar.FitButtons(); StateChanged();
            });
            ToolStripMenuItem sizes = new ToolStripMenuItem("Scale thumbnails with the interface");
            sizes.Checked = scaleIcons;
            sizes.Click += delegate {
                scaleIcons = !scaleIcons; StateChanged();
                foreach (Pane p in Panes) if (p.Visible) ApplyThumbnailScale(p.ActiveTab);
            };
            menu.DropDownItems.Add(sizes);
            items.Add("Compare two selected pictures…", null, delegate { ComparePhotos(); });
            AddFileTools(items);
        }

        internal static void StyleDialog(Form dialog)
        {
            dialog.ShowIcon = false;
            dialog.HandleCreated += delegate {
                int dark = Theme.Dark ? 1 : 0;
                try { Native.DwmSetWindowAttribute(dialog.Handle, 20, ref dark, 4); } catch { }
            };
        }

        void Palette(bool assign)
        {
            Command chosen;
            using (Form f = new Form())
            {
                StyleDialog(f);
                f.Font = Font; f.BackColor = Theme.Menu;
                f.Text = assign ? "Keyboard shortcuts   /   Choose a command" : "Command palette";
                f.StartPosition = FormStartPosition.CenterParent;
                f.ClientSize = new Size(Math.Min(Native.Px(480), Screen.FromControl(this).WorkingArea.Width - 48),
                    Math.Min(Native.Px(365), Screen.FromControl(this).WorkingArea.Height - 90));
                f.Padding = new Padding(Native.Px(12));
                f.MinimizeBox = f.MaximizeBox = f.ShowInTaskbar = false;
                TextBox query = new TextBox { Dock = DockStyle.Top, BackColor = Theme.Input, ForeColor = Theme.Text };
                ListBox list = new ListBox { Dock = DockStyle.Fill, BackColor = Theme.Menu, ForeColor = Theme.Text, IntegralHeight = false };
                f.Controls.Add(list); f.Controls.Add(query);
                EventHandler update = delegate {
                    list.Items.Clear();
                    foreach (Command c in commands)
                        if (c.ToString().IndexOf(query.Text.Trim(), StringComparison.OrdinalIgnoreCase) >= 0) list.Items.Add(c);
                    if (list.Items.Count != 0) list.SelectedIndex = 0;
                };
                query.TextChanged += update; update(null, EventArgs.Empty);
                query.AccessibleName = "Find a command";
                list.AccessibleName = "Matching commands";
                f.KeyPreview = true;
                f.KeyDown += delegate(object sender, KeyEventArgs e) {
                    if (e.KeyCode == Keys.Escape) f.DialogResult = DialogResult.Cancel;
                    else if (e.KeyCode == Keys.Enter && list.SelectedIndex >= 0) f.DialogResult = DialogResult.OK;
                    else if (query.Focused && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down) && list.Items.Count != 0)
                        list.SelectedIndex = Math.Max(0, Math.Min(list.Items.Count - 1, list.SelectedIndex + (e.KeyCode == Keys.Up ? -1 : 1)));
                    else return;
                    e.SuppressKeyPress = true;
                };
                list.DoubleClick += delegate { if (list.SelectedIndex >= 0) f.DialogResult = DialogResult.OK; };
                f.Shown += delegate { query.Focus(); };
                if (f.ShowDialog(this) != DialogResult.OK) return;
                chosen = list.SelectedItem as Command;
            }
            if (chosen == null) return;
            if (!assign) { chosen.Run(); return; }
            string input = InputBox.Ask(this, chosen.Name, "Ctrl+Shift + one of A B D I J K M O Q R Y, blank clears",
                chosen.Key == Keys.None ? "" : ((Keys)(chosen.Key & Keys.KeyCode)).ToString());
            if (input == null) return;
            input = input.Trim().ToUpperInvariant();
            if (input.Length == 0) chosen.Key = Keys.None;
            else
            {
                Keys key = Keys.Control | Keys.Shift | (Keys)input[0];
                if (input.Length != 1 || !AllowedKey(key)) { Notice("Unavailable shortcut. Choose a listed letter."); return; }
                Command used = commands.Find(delegate(Command c) { return c != chosen && c.Key == key; });
                if (used != null) { Notice("Already assigned to " + used.Name); return; }
                chosen.Key = key;
            }
            StateChanged(); Notice(chosen.ToString());
        }
    }
}
