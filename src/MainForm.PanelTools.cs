using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace OrclFileExplorer
{
    partial class MainForm
    {
        readonly ClosedTabs closedTabs = new ClosedTabs();
        internal void RememberClosed(BrowserTab tab)
        {
            closedTabs.Push(new TabSpec(tab.SavedFolder, tab.Locked, tab.Color));
        }

        void ReopenClosed()
        {
            TabSpec spec = closedTabs.Pop();
            if (spec == null) { Notice("No closed tabs in this session."); return; }
            ActivePane.AddTab(spec.Folder, spec.Locked, true).Color = spec.Color;
            ActivePane.RefreshTabs();
        }

        bool PanelShortcut(Keys chord)
        {
            if (chord == Keys.Escape) foreach (Pane pane in Panes) if (pane.CancelDrag()) return true;
            switch (chord)
            {
                case Keys.Control | Keys.Shift | Keys.T: if (!keyRepeat) ReopenClosed(); return true;
                case Keys.Control | Keys.Shift | Keys.C:
                    if (ShortcutsActive) return false;
                    if (!keyRepeat) ExportSelection(false);
                    return true;
                case Keys.Alt | Keys.Home: OpenHome(); return true;
                case Keys.Control | Keys.G: if (!keyRepeat) QuickJump(); return true;
                default: return false;
            }
        }

        bool PanelMouse(ref Message message)
        {
            int dir = PanelData.MouseDirection(message.Msg, message.WParam.ToInt64());
            if (dir == 0 || !Ready || ActiveForm != this || !Native.Contains(Handle, message.HWnd)) return false;
            foreach (Pane pane in VisiblePanes())
            {
                if (!pane.ClientRectangle.Contains(pane.PointToClient(Cursor.Position))) continue;
                // Consume both edges so the shell doesn't also send an app command.
                if (message.Msg != 0x20C)
                {
                    LastInputTick = Environment.TickCount;
                    SetActivePane(pane);
                    pane.Nav(dir < 0 ? Native.SBSP_NAVIGATEBACK : Native.SBSP_NAVIGATEFORWARD);
                }
                return true;
            }
            return false;
        }

        readonly string[] paneHomes = new string[4];
        readonly string homeFile = StateFile + ".homes";
        void InitPanelTools()
        {
            try { PanelData.ReadHomes(homeFile, paneHomes); }
            catch (Exception ex) { Program.LogError(ex); }
        }

        internal void SetHome(Pane pane, BrowserTab tab)
        {
            try
            {
                PanelData.SetHome(homeFile, paneHomes, Array.IndexOf(Panes, pane), tab.SavedFolder);
                Notice("Home folder set to " + tab.SavedFolder);
            }
            catch (Exception ex) { Notice("Couldn't save home folder: " + ex.Message); }
        }

        void OpenHome()
        {
            string path = paneHomes[Array.IndexOf(Panes, ActivePane)];
            if (string.IsNullOrEmpty(path)) { Notice("Right-click a tab and choose Set as pane home first."); return; }
            ActivePane.GoTo(path, false);
        }

        internal void ShowTrail(Pane pane, Control anchor, int direction)
        {
            BrowserTab tab = pane.ActiveTab;
            if (tab == null) return;
            FolderTrail trail = tab.Trail;
            ContextMenuStrip menu = NewMenu();
            for (int i = trail.Position + direction; trail.At(i) != null; i += direction)
            {
                int position = i;
                string path = trail.At(i);
                menu.Items.Add(path.Replace("&", "&&"), null, delegate
                {
                    if (pane.ActiveTab == tab && trail.At(position) == path) tab.Visit(position);
                });
            }
            if (menu.Items.Count == 0) menu.Items.Add("No history in this direction").Enabled = false;
            menu.Show(anchor, new Point(0, anchor.Height));
        }

        readonly List<string> recentFolders = new List<string>();
        internal void TrackFolder(BrowserTab tab)
        {
            if (tab.IsFindResults || tab.MissingFolder != null)
            {
                if (tab == linkA || tab == linkB) StopLink("Linked navigation stopped outside a folder.");
                return;
            }
            tab.Trail.Arrive(tab.Folder);
            PanelData.Remember(recentFolders, tab.Folder);
            FollowFolder(tab);
        }

        void QuickJump()
        {
            using (Form dialog = new Form())
            {
                dialog.Text = "Go to folder";
                dialog.Font = Font;
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.MinimizeBox = dialog.MaximizeBox = false;
                dialog.ClientSize = new Size(Math.Min(Native.Px(620), Screen.FromControl(this).WorkingArea.Width - 48),
                    Math.Min(Native.Px(400), Screen.FromControl(this).WorkingArea.Height - 90));
                dialog.Padding = new Padding(Native.Px(10));
                dialog.BackColor = Theme.Window;
                TextBox query = new TextBox { Dock = DockStyle.Top, ForeColor = Theme.Text, BackColor = Theme.Input };
                ListBox list = new ListBox { Dock = DockStyle.Fill, ForeColor = Theme.Text, BackColor = Theme.Window,
                    IntegralHeight = false, HorizontalScrollbar = true };
                Button clear = new Button { Dock = DockStyle.Bottom, Text = "Clear recent folders", Height = TouchMode.Hit(34), ForeColor = Theme.Text, FlatStyle = FlatStyle.Flat };
                dialog.Controls.Add(list);
                dialog.Controls.Add(clear);
                dialog.Controls.Add(query);
                List<string> favorites = new List<string>();
                foreach (KeyValuePair<string,string> entry in Shortcuts.Entries)
                    if (Util.IsNetworkPath(entry.Key) || !File.Exists(entry.Key)) favorites.Add(entry.Key);
                Action update = delegate
                {
                    List<string> choices = new List<string>(recentFolders);
                    foreach (Pane pane in Panes)
                        foreach (BrowserTab tab in pane.Tabs) choices.Add(tab.SavedFolder);
                    choices.AddRange(favorites);
                    HashSet<string> shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    list.Items.Clear();
                    foreach (string path in choices)
                        if (!string.IsNullOrEmpty(path) && Path.IsPathRooted(path) && shown.Add(path.TrimEnd('\\')) &&
                            PanelData.Matches(path, query.Text)) list.Items.Add(path);
                    if (list.Items.Count > 0) list.SelectedIndex = 0;
                };
                query.TextChanged += delegate { update(); };
                clear.Click += delegate { recentFolders.Clear(); update(); query.Focus(); };
                dialog.KeyPreview = true;
                dialog.KeyDown += delegate(object sender, KeyEventArgs e)
                {
                    if (e.KeyCode == Keys.Escape) dialog.DialogResult = DialogResult.Cancel;
                    else if (e.KeyCode == Keys.Enter && list.SelectedItem != null) dialog.DialogResult = DialogResult.OK;
                    else if (query.Focused && (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down) && list.Items.Count != 0)
                        list.SelectedIndex = Math.Max(0, Math.Min(list.Items.Count - 1, list.SelectedIndex + (e.KeyCode == Keys.Up ? -1 : 1)));
                    else return;
                    e.SuppressKeyPress = true;
                };
                list.DoubleClick += delegate { if (list.SelectedItem != null) dialog.DialogResult = DialogResult.OK; };
                dialog.Shown += delegate { query.Focus(); };
                update();
                if (dialog.ShowDialog(this) == DialogResult.OK && list.SelectedItem != null)
                {
                    string path = (string)list.SelectedItem;
                    if (Util.IsNetworkPath(path)) OpenNetworkChoice(path);
                    else ActivePane.GoTo(path, false);
                }
            }
        }

        void OpenNetworkChoice(string path)
        {
            BrowserTab requestedBy = ActivePane.ActiveTab;
            string at = requestedBy.SavedFolder;
            Notice("Checking " + path + "…");
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string folder = File.Exists(path) ? Path.GetDirectoryName(path) : path;
                bool exists = Directory.Exists(folder);
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (ActivePane.ActiveTab != requestedBy || !Util.SameFolder(at, requestedBy.SavedFolder)) return;
                        if (exists) ActivePane.GoTo(folder, false);
                        else Notice("Folder unavailable: " + folder);
                    });
                }
                catch (InvalidOperationException) { }
            });
        }

        [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
        int exportJob;
        void ExportSelection(bool table)
        {
            BrowserTab tab = ActivePane.ActiveTab;
            if (tab == null || !tab.Created) return;
            List<string> paths = tab.SelectedPaths(int.MaxValue);
            if (table && paths.Count == 0 && tab.Count(Native.SVGIO_SELECTION) == 0)
                paths = tab.ViewPaths(int.MaxValue, true);
            if (paths.Count == 0) { Notice("Select files or folders with a file system path."); return; }
            int job = ++exportJob;
            if (!table) { PutExport(PanelData.Paths(paths), paths.Count); return; }
            uint sequence = GetClipboardSequenceNumber();
            Notice("Preparing table…");
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    string text = PanelData.Table(paths);
                    BeginInvoke((MethodInvoker)delegate
                    {
                        if (job != exportJob) return;
                        if (GetClipboardSequenceNumber() != sequence) { Notice("Clipboard changed. Please copy the table again."); return; }
                        PutExport(text, paths.Count);
                    });
                }
                catch (Exception ex)
                {
                    try { BeginInvoke((MethodInvoker)delegate { Notice("Couldn't prepare table: " + ex.Message); }); }
                    catch (InvalidOperationException) { }
                }
            });
        }

        void PutExport(string text, int count)
        {
            try { Clipboard.SetText(text, TextDataFormat.UnicodeText); Notice("Copied " + count + " item(s)."); }
            catch (ExternalException ex) { Notice("Clipboard unavailable: " + ex.Message); }
        }

        internal ToolStripMenuItem PaneChoices(string text, Pane source, Action<Pane> choose)
        {
            ToolStripMenuItem menu = new ToolStripMenuItem(text);
            menu.DropDown.Renderer = new MenuRenderer();
            foreach (Pane p in VisiblePanes())
            {
                Pane target = p;
                if (target == source || target.ActiveTab == null) continue;
                string name = (Array.IndexOf(Panes, target) + 1) + "   " + target.ActiveTab.SavedFolder.Replace("&", "&&");
                menu.DropDownItems.Add(name, null, delegate
                {
                    if (VisiblePanes().Contains(target) && VisiblePanes().Contains(source)) choose(target);
                });
            }
            menu.Enabled = menu.DropDownItems.Count > 0;
            return menu;
        }

        internal void DuplicateTo(BrowserTab tab, Pane target)
        {
            BrowserTab copy = target.AddTab(tab.SavedFolder, tab.Locked, true);
            copy.Color = tab.Color;
            target.RefreshTabs();
        }

        internal void AddPanelTools(ToolStripItemCollection items)
        {
            Pane source = ActivePane;
            ToolStripMenuItem tools = new ToolStripMenuItem("Pane tools");
            tools.DropDown.Renderer = new MenuRenderer();
            ToolStripItemCollection group = tools.DropDownItems;
            group.Add("Reopen closed tab", null, delegate { ReopenClosed(); }).Enabled = closedTabs.Count != 0;
            group.Add("Go to pane home", null, delegate { OpenHome(); });
            group.Add("Jump to folder…", null, delegate { QuickJump(); });
            group.Add(new ToolStripSeparator());
            group.Add("Copy full paths", null, delegate { ExportSelection(false); });
            group.Add("Copy selection or folder as table", null, delegate { ExportSelection(true); });
            group.Add(new ToolStripSeparator());
            group.Add(PaneChoices("Duplicate tab to", source, delegate(Pane p) { DuplicateTo(source.ActiveTab, p); }));
            group.Add(PaneChoices("Swap panes with", source, delegate(Pane p) { source.SwapWith(p); }));
            AddTransfer(group, source, false);
            AddTransfer(group, source, true);
            if (linkA != null) group.Add("Stop linked navigation", null, delegate { StopLink("Linked navigation stopped."); });
            else group.Add(PaneChoices("Link navigation with", source, delegate(Pane p) { Link(source, p); }));
            items.Add(tools);
        }

        void AddTransfer(ToolStripItemCollection items, Pane source, bool move)
        {
            string label = move ? "Move selection to" : "Copy selection to";
            if (PaneCount == 2)
            {
                Pane target = Other(source);
                items.Add(label + " other pane…", null, delegate { Transfer(source, target, move); });
            }
            else items.Add(PaneChoices(label, source, delegate(Pane p) { Transfer(source, p, move); }));
        }

        static string ActualFolder(BrowserTab tab)
        {
            return tab == null || tab.IsFindResults || tab.MissingFolder != null || tab.WaitingForNetwork ||
                !Path.IsPathRooted(tab.Address) ? null : tab.Address;
        }

        void Transfer(Pane source, Pane destination, bool move)
        {
            if (source == destination || !VisiblePanes().Contains(source) || !VisiblePanes().Contains(destination)) return;
            BrowserTab from = source.ActiveTab, to = destination.ActiveTab;
            if (from == null || !from.Created) return;
            try
            {
                List<string> paths = from.SelectedPaths(int.MaxValue);
                if (paths.Count != from.Count(Native.SVGIO_SELECTION))
                {
                    Notice("Only files and folders with file system paths can be transferred.");
                    return;
                }
                string folder = ActualFolder(to);
                string problem = PanelData.TransferProblem(paths, folder);
                if (problem != null) { Notice(problem); return; }
                string verb = move ? "Move" : "Copy";
                if (MessageBox.Show(this, verb + " " + paths.Count + " selected item(s) to pane " +
                    (Array.IndexOf(Panes, destination) + 1) + "?\n\n" + folder, verb + " to pane",
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
                if (source.ActiveTab != from || destination.ActiveTab != to ||
                    !Util.SameFolder(ActualFolder(to), folder) || !Directory.Exists(folder))
                {
                    Notice("Destination changed or no longer available.");
                    return;
                }
                if (!Native.ShellTransfer(Handle, paths.ToArray(), folder, move))
                    Notice(verb + " stopped. Check both panes for completed items.");
            }
            catch (Exception ex) { Notice("Transfer stopped: " + ex.Message); }
        }

        BrowserTab linkA, linkB;
        string rootA, rootB, expectedPath;
        BrowserTab following;
        int linkGeneration;

        void Link(Pane a, Pane b)
        {
            BrowserTab x = a.ActiveTab, y = b.ActiveTab;
            string first = ActualFolder(x), second = ActualFolder(y);
            if (first == null || second == null || x.Locked || y.Locked)
            {
                Notice("Choose two unlocked folder tabs for linked navigation.");
                return;
            }
            linkGeneration++;
            linkA = x; linkB = y;
            rootA = first; rootB = second;
            Notice("Linked navigation: " + first + " ↔ " + second);
        }

        void StopLink(string reason)
        {
            linkGeneration++;
            linkA = linkB = following = null;
            expectedPath = null;
            Notice(reason);
        }

        internal void EndLinkFor(Pane pane)
        {
            if (linkA != null && (pane == linkA.Pane || pane == linkB.Pane))
                StopLink("Linked navigation stopped.");
        }

        internal void CheckLinkedTabs()
        {
            if (linkA != null && (!VisiblePanes().Contains(linkA.Pane) || !VisiblePanes().Contains(linkB.Pane) ||
                linkA.Pane.ActiveTab != linkA || linkB.Pane.ActiveTab != linkB || linkA.Locked || linkB.Locked))
                StopLink("Linked navigation stopped after a pane or tab changed.");
        }

        void FollowFolder(BrowserTab tab)
        {
            CheckLinkedTabs();
            if (linkA == null || tab != linkA && tab != linkB) return;
            string here = ActualFolder(tab);
            if (here == null) { StopLink("Linked navigation stopped outside a folder."); return; }
            if (following == tab)
            {
                following = null;
                if (Util.SameFolder(here, expectedPath)) return;
            }
            BrowserTab other = tab == linkA ? linkB : linkA;
            string next = tab == linkA ? Util.Rebase(here, rootA, rootB) : Util.Rebase(here, rootB, rootA);
            int ticket = ++linkGeneration;
            if (next == null) { StopLink("Linked navigation stopped outside the linked roots."); return; }
            if (Util.SameFolder(ActualFolder(other), next)) return;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                bool found = Directory.Exists(next);
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        CheckLinkedTabs();
                        if (ticket != linkGeneration || IsDisposed || Disposing || !tab.Created || !other.Created) return;
                        if (!found) { StopLink("Linked navigation stopped. Folder unavailable: " + next); return; }
                        following = other;
                        expectedPath = next;
                        if (!other.Navigate(next)) StopLink("Linked navigation couldn't open " + next);
                    });
                }
                catch (InvalidOperationException) { }
            });
        }
    }
}
