// OrclFX: A file pane: tab strip, address bar and the tabs' Explorer views.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Media;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

namespace OrclFileExplorer
{
    class Pane : Panel
    {
        public readonly MainForm Main;
        public readonly List<BrowserTab> Tabs = new List<BrowserTab>();
        int active = -1;
        readonly TabStrip strip;
        readonly Panel addrBar = new Panel(), addrBorder = new Panel(), addrInner = new Panel(), content = new Panel();
        readonly PaperShade shade = new PaperShade(); // Paper theme: beige over the file list while the pane is inactive
        readonly Panel spacerL = new Panel(), spacerR = new Panel();
        readonly Panel navBar = new Panel(); // touch mode: the buttons on a row of their own, the address under them
        readonly TextBox addr = new TextBox();
        readonly GlyphButton back, fwd, up, newFolderBtn, newFileBtn, refreshBtn, menuBtn;
        readonly Breadcrumb crumbs;

        public Pane(MainForm main)
        {
            Main = main;
            Dock = DockStyle.Fill;
            Padding = new Padding(FrameWidth);
            strip = new TabStrip(this);
            content.Dock = DockStyle.Fill;
            content.Controls.Add(shade);

            back = new GlyphButton("", "Back (Alt+Left)", DockStyle.Left);
            fwd = new GlyphButton("", "Forward (Alt+Right)", DockStyle.Left);
            up = new GlyphButton("", "Up one level (Backspace, or double-click empty space)", DockStyle.Left);
            menuBtn = new GlyphButton("", "Menu", DockStyle.Right);
            back.Click += delegate { Nav(Native.SBSP_NAVIGATEBACK); };
            fwd.Click += delegate { Nav(Native.SBSP_NAVIGATEFORWARD); };
            back.SetTip("Back (Alt+Left). Right-click for history.");
            fwd.SetTip("Forward (Alt+Right). Right-click for history.");
            back.MouseUp += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Right) Main.ShowTrail(this, back, -1); };
            fwd.MouseUp += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Right) Main.ShowTrail(this, fwd, 1); };
            up.Click += delegate { Nav(Native.SBSP_PARENT); };
            menuBtn.Click += delegate { ShowMainMenu(); };
            newFolderBtn = new GlyphButton("\uE8F4", "New folder (Ctrl+Shift+N)", DockStyle.Left);
            newFileBtn = new GlyphButton("\uE8A5", "New text file", DockStyle.Left);
            newFolderBtn.Click += delegate { Main.CreateNew(this, true); };
            newFileBtn.Click += delegate { Main.CreateNew(this, false); };
            refreshBtn = new GlyphButton("", "Refresh (Ctrl+R or F5)", DockStyle.Left);
            refreshBtn.Click += delegate { Main.RefreshTab(ActiveTab); if (ActiveTab != null) ActiveTab.Activate(); };

            addrBar.Dock = DockStyle.Top;
            addrBar.Height = TouchMode.Hit(38);
            addrBar.Padding = new Padding(Native.Px(4), Native.Px(5), Native.Px(4), Native.Px(5));
            spacerL.Dock = DockStyle.Left; spacerL.Width = Native.Px(6);
            spacerR.Dock = DockStyle.Right; spacerR.Width = Native.Px(4);
            addrBorder.Dock = DockStyle.Fill;
            addrBorder.Padding = new Padding(1);
            addrInner.Dock = DockStyle.Fill;
            addr.BorderStyle = BorderStyle.None;
            addr.KeyDown += AddrKeyDown;
            addrInner.Controls.Add(addr);
            // The clickable path covers the text box except while an address is being typed.
            crumbs = new Breadcrumb(this);
            crumbs.Dock = DockStyle.Fill;
            addrInner.Controls.Add(crumbs);
            crumbs.BringToFront();
            addr.GotFocus += delegate { crumbs.Visible = false; };
            addr.LostFocus += delegate
            {
                // Switching to another app (or a dialog) keeps a half-typed address for when the user comes back.
                if (Form.ActiveForm != Main) return;
                BrowserTab t = ActiveTab;
                if (t != null) addr.Text = t.Address;
                crumbs.Visible = true;
            };
            addrInner.Resize += delegate { addr.SetBounds(Native.Px(8), (addrInner.Height - addr.Height) / 2, Math.Max(10, addrInner.Width - Native.Px(16)), addr.Height); };
            addrBorder.Controls.Add(addrInner);
            // Dock order: the last control added docks first.
            addrBar.Controls.Add(addrBorder);
            addrBar.Controls.Add(spacerR);
            // (Touch mode: finger-sized buttons would leave a narrow pane no room for the address.)
            Panel buttons = TouchMode.On ? navBar : addrBar;
            if (TouchMode.On)
            {
                navBar.Dock = DockStyle.Top;
                navBar.Height = TouchMode.Hit(36);
                navBar.Padding = new Padding(Native.Px(4), Native.Px(2), Native.Px(4), 0);
                addrBar.Height = Native.Px(44);
                addrBar.Padding = new Padding(Native.Px(8), Native.Px(4), Native.Px(4), Native.Px(6));
            }
            if (TouchMode.On)
            {
                foreach (GlyphButton b in new[] { back, fwd, up, newFolderBtn, newFileBtn, refreshBtn, menuBtn }) b.Width = Native.Px(42);
                // A narrow pane: the buttons least needed step aside (all are in the menu or on the keyboard) rather
                // than going under the menu button.
                navBar.Resize += delegate
                {
                    GlyphButton[] spare = { newFileBtn, newFolderBtn, refreshBtn, up };
                    int room = navBar.ClientSize.Width - navBar.Padding.Horizontal - Native.Px(42) * 3; // back, forward, menu
                    for (int i = spare.Length - 1; i >= 0; i--)
                    {
                        bool fits = room >= Native.Px(42);
                        if (spare[i].Visible != fits) spare[i].Visible = fits;
                        if (fits) room -= Native.Px(42);
                    }
                };
            }
            buttons.Controls.Add(menuBtn);
            if (!TouchMode.On) addrBar.Controls.Add(spacerL);
            buttons.Controls.Add(refreshBtn);
            buttons.Controls.Add(newFileBtn);
            buttons.Controls.Add(newFolderBtn);
            buttons.Controls.Add(up);
            buttons.Controls.Add(fwd);
            buttons.Controls.Add(back);

            Controls.Add(content);
            Controls.Add(addrBar);
            if (TouchMode.On) Controls.Add(navBar);
            Controls.Add(strip);
        }

        public int ActiveIndex { get { return active; } }
        public BrowserTab ActiveTab { get { return active >= 0 && active < Tabs.Count ? Tabs[active] : null; } }
        public bool IsActivePane { get { return Main.ActivePane == this; } }

        public void ApplyTheme()
        {
            addrBar.BackColor = navBar.BackColor = spacerL.BackColor = spacerR.BackColor = content.BackColor = Theme.Window;
            addrInner.BackColor = addr.BackColor = crumbs.BackColor = Theme.Input;
            foreach (BrowserTab t in Tabs) t.Host.BackColor = Theme.Window;
            ApplyActiveLook();
            back.Invalidate(); fwd.Invalidate(); up.Invalidate(); newFolderBtn.Invalidate(); newFileBtn.Invalidate(); refreshBtn.Invalidate(); menuBtn.Invalidate();
        }

        // The active pane's frame (Themes › Text and contrast › Focus visibility: 2, 4 or 6 pixels).
        public static int Frame;
        public static readonly int[] FrameWidths = { 2, 4, 6 };
        public static readonly string[] FrameNames = { "Normal", "Strong", "Strongest" };
        static int FrameWidth { get { return Native.Px(FrameWidths[Frame]); } }
        public void ApplyFrame() { if (Padding.Left != FrameWidth) Padding = new Padding(FrameWidth); }

        public void ApplyActiveLook()
        {
            // The active pane gets an accent frame, an accent address box and full-strength text;
            // the inactive one is unframed with dimmed address text.
            // (In a tinted theme, while the Shortcuts pane was clicked last, every file pane looks inactive.)
            bool on = IsActivePane && !(Theme.Tinted && Main.ShortcutsActive);
            BackColor = on ? Theme.Accent : Theme.Window;
            addrBorder.BackColor = on ? Theme.Accent : Theme.Border;
            addr.ForeColor = on ? Theme.Text : Theme.TextDim;
            bool shaded = Theme.Tinted && !on;
            if (shade.Visible != shaded) shade.Visible = shaded;
            if (shaded) shade.BringToFront();
            crumbs.Invalidate();
            strip.Invalidate();
        }

        public BrowserTab AddTab(string folder, bool locked, bool activate, bool atEnd = false)
        {
            BrowserTab t = new BrowserTab(this, folder, locked);
            int at = atEnd || active < 0 ? Tabs.Count : TabOrder.InsertIndex(Tabs.ConvertAll(delegate(BrowserTab x) { return x.Locked; }), active);
            Tabs.Insert(at, t);
            if (active >= at) active++;
            content.Controls.Add(t.Host);
            if (activate || active < 0) Select(at);
            else strip.Invalidate();
            Main.StateChanged();
            return t;
        }

        // Replaces all tabs (locked ones too) with these, showing tab sel. Used to switch to a saved layout.
        public void ReplaceTabs(List<TabSpec> specs, int sel)
        {
            List<BrowserTab> old = new List<BrowserTab>(Tabs);
            foreach (TabSpec s in specs) AddTab(s.Folder, s.Locked, false, true).Color = LayoutFile.ClampColor(s.Color);
            if (Tabs.Count == old.Count) return; // nothing to show instead: keep the tabs
            BrowserTab cur = ActiveTab;
            active = -1;
            foreach (BrowserTab t in old)
            {
                Tabs.Remove(t);
                t.Destroy();
                content.Controls.Remove(t.Host);
                t.Host.Dispose();
                if (t.Icon != null) { t.Icon.Dispose(); t.Icon = null; }
            }
            Select(Math.Max(0, Math.Min(sel, Tabs.Count - 1)));
            strip.Invalidate();
            Main.StateChanged();
        }

        public void NewTab()
        {
            BrowserTab t = ActiveTab;
            AddTab(t != null ? t.KeptFolder : Native.ThisPC, false, true);
        }

        public void Select(int i)
        {
            if (i < 0 || i >= Tabs.Count) return;
            BrowserTab old = ActiveTab;
            active = i;
            Main.SetActivePane(this);
            Main.CheckLinkedTabs();
            ShowActive();
            if (old != null && old != ActiveTab) { old.Host.Visible = false; ActiveTab.RetryMissing(); }
            strip.Invalidate();
            if (Main.Ready)
            {
                BrowserTab t = ActiveTab;
                // A transfer can queue activation of both the source's replacement and the moved tab.
                BeginInvoke((MethodInvoker)delegate { if (IsActivePane && ActiveTab == t) t.Activate(); });
            }
            Main.StateChanged();
        }

        internal int TestTabHeight { get { return strip.Height; } }
        internal void TestClickRefresh() { refreshBtn.TestClick(); }

        public void ShowActive()
        {
            BrowserTab t = ActiveTab;
            if (t == null || !Main.Ready) return;
            t.Host.Visible = true;
            t.Host.BringToFront();
            if (shade.Visible) shade.BringToFront();
            t.EnsureCreated();
            t.Resize();
            t.StyleOldList();
            ShowAddress(t);
            Main.UpdateStatus();
            if (IsActivePane) Main.ActiveFolderChanged();
        }

        void ShowAddress(BrowserTab t)
        {
            if (!addr.Focused) addr.Text = t.Address;
            crumbs.Visible = !addr.Focused; // also after typing was left for another window
            crumbs.SetPath(t.IsFindResults ? "" : t.Address, t.Title);
        }

        // Opens a folder from the address bar in this tab, or in a new tab.
        public void GoTo(string path, bool newTab)
        {
            BrowserTab t = ActiveTab;
            if (newTab || t == null) { AddTab(path, false, true); return; }
            if (!t.Navigate(path)) { SystemSounds.Beep.Play(); return; }
            t.Activate();
        }

        public void CloseTab(BrowserTab t)
        {
            if (t.Locked || Tabs.Count <= 1) { SystemSounds.Beep.Play(); return; }
            int i = Tabs.IndexOf(t);
            if (i < 0) return;
            Main.RememberClosed(t);
            BrowserTab cur = ActiveTab;
            Tabs.RemoveAt(i);
            if (t == cur) { active = -1; Select(Math.Min(i, Tabs.Count - 1)); }
            else active = Tabs.IndexOf(cur);
            t.Destroy();
            content.Controls.Remove(t.Host);
            t.Host.Dispose();
            if (t.Icon != null) { t.Icon.Dispose(); t.Icon = null; }
            strip.Invalidate();
            Main.StateChanged();
        }

        public void MoveTab(int from, int to)
        {
            if (from < 0 || from >= Tabs.Count || to < 0 || to >= Tabs.Count) return;
            BrowserTab cur = ActiveTab, t = Tabs[from];
            Tabs.RemoveAt(from);
            Tabs.Insert(to, t);
            active = Tabs.IndexOf(cur);
            strip.Invalidate();
            Main.StateChanged();
        }

        internal bool CancelDrag() { return strip.CancelDrag(); }

        // Keep the Explorer browser and its history alive when moving a tab.
        internal void TransferTab(BrowserTab tab, Pane target)
        {
            if (target == this || !Tabs.Contains(tab) || !Main.VisiblePanes().Contains(target)) return;
            Main.EndLinkFor(this);
            if (Tabs.Count == 1) AddTab(Native.ThisPC, false, false);
            int previous = Tabs.IndexOf(tab);
            BrowserTab keep = ActiveTab;
            Tabs.RemoveAt(previous);
            tab.Host.Visible = false;
            active = Tabs.IndexOf(keep);
            if (active < 0) Select(Math.Min(previous, Tabs.Count - 1));
            strip.Invalidate();
            tab.Pane = target;
            target.Tabs.Add(tab);
            target.content.Controls.Add(tab.Host);
            target.Select(target.Tabs.Count - 1);
        }

        internal void SwapWith(Pane target)
        {
            if (target == this || !Main.VisiblePanes().Contains(target)) return;
            Main.EndLinkFor(this);
            Main.EndLinkFor(target);
            BrowserTab here = ActiveTab, there = target.ActiveTab;
            List<BrowserTab> original = new List<BrowserTab>(Tabs);
            Tabs.Clear();
            Tabs.AddRange(target.Tabs);
            target.Tabs.Clear();
            target.Tabs.AddRange(original);
            active = Tabs.IndexOf(there);
            target.active = target.Tabs.IndexOf(here);
            foreach (BrowserTab tab in Tabs) { tab.Pane = this; content.Controls.Add(tab.Host); }
            foreach (BrowserTab tab in target.Tabs) { tab.Pane = target; target.content.Controls.Add(tab.Host); }
            target.ShowActive();
            Select(active);
            target.RefreshTabs();
        }

        public void CycleTab(int d)
        {
            if (Tabs.Count > 1) Select((active + d + Tabs.Count) % Tabs.Count);
        }

        public void RefreshTabs() { strip.Invalidate(); }

        public void ToggleLock(BrowserTab t)
        {
            t.Locked = !t.Locked;
            t.LockedFolder = t.Locked ? t.KeptFolder : null; // a tab standing in for a missing folder locks that folder
            Main.CheckLinkedTabs();
            strip.Invalidate();
            Main.StateChanged();
        }

        public void Nav(uint flags)
        {
            BrowserTab t = ActiveTab;
            if (t != null && t.Created) { t.Nav(flags); t.Activate(); }
        }

        public void TabNavigated(BrowserTab t)
        {
            Main.TrackFolder(t);
            Main.ApplyDefaultView(t); // a default view chosen in the title bar always wins
            if (t == ActiveTab)
            {
                ShowAddress(t);
                Main.UpdateStatus();
                if (IsActivePane) Main.ActiveFolderChanged();
            }
            strip.Invalidate();
            Main.StateChanged();
        }

        public void FocusAddress()
        {
            addr.Focus();
            addr.SelectAll();
        }

        void AddrKeyDown(object sender, KeyEventArgs e)
        {
            BrowserTab t = ActiveTab;
            if (t == null) return;
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                string p = Environment.ExpandEnvironmentVariables(addr.Text.Trim().Trim('"'));
                if (p.Length == 0) return;
                if (!t.Navigate(p)) { SystemSounds.Beep.Play(); return; }
                t.Activate();
            }
            else if (e.KeyCode == Keys.Escape)
            {
                e.SuppressKeyPress = true;
                addr.Text = t.Address;
                t.Activate();
            }
        }

        public void ShowTabMenu(BrowserTab t, Point screen)
        {
            ContextMenuStrip m = Main.NewMenu();
            if (t != null)
            {
                BrowserTab tab = t;
                m.Items.Add("Set as pane home (Alt+Home)", null, delegate { Main.SetHome(this, tab); });
                m.Items.Add(tab.Locked ? "Unlock tab" : "Lock tab to this folder", null, delegate { ToggleLock(tab); });
                m.Items.Add("Duplicate tab", null, delegate { AddTab(tab.KeptFolder, false, true); });
                if (Main.PaneCount > 1)
                    m.Items.Add(Main.PaneChoices("Duplicate tab to", this, delegate(Pane p) { Main.DuplicateTo(tab, p); }));
                m.Items.Add(Main.PaneCount > 2 ? "Open in next pane" : "Open in other pane", null, delegate { Main.Other(this).AddTab(tab.KeptFolder, false, true); });
                ToolStripItem add = m.Items.Add("Add to Shortcuts", null, delegate { Main.Shortcuts.Add(tab.Address, tab.Title); });
                add.Enabled = Util.IsNetworkPath(tab.Address) ? Path.IsPathRooted(tab.Address) : Directory.Exists(tab.Address);
                ToolStripMenuItem colour = new ToolStripMenuItem("Colour");
                colour.DropDown.Renderer = m.Renderer;
                for (int i = 0; i < Theme.TabColorNames.Length; i++)
                {
                    int c = i;
                    ToolStripMenuItem it = new ToolStripMenuItem(Theme.TabColorNames[i], Theme.TabColorSwatch(i), delegate { Main.SetTabColor(tab, c); });
                    it.Checked = tab.Color == i;
                    colour.DropDownItems.Add(it);
                }
                m.Items.Add(colour);
                AddItem(m.Items, "Open terminal here", "Ctrl+Alt+T", delegate { Main.OpenTerminal(tab); });
                m.Items.Add(new ToolStripSeparator());
                ToolStripItem close = m.Items.Add("Close tab", null, delegate { CloseTab(tab); });
                close.Enabled = !tab.Locked && Tabs.Count > 1;
                m.Items.Add("Close other unlocked tabs", null, delegate
                {
                    Select(Tabs.IndexOf(tab));
                    foreach (BrowserTab x in Tabs.ToArray()) if (x != tab && !x.Locked) CloseTab(x);
                });
                m.Items.Add(new ToolStripSeparator());
            }
            m.Items.Add("New tab", null, delegate { NewTab(); });
            m.Show(screen);
        }

        void ShowMainMenu() { ShowMainMenu(menuBtn, new Point(menuBtn.Width, menuBtn.Height), ToolStripDropDownDirection.BelowLeft); }

        // The main menu (this pane's tab commands plus the app-wide ones), shown at a point of anchor.
        public void ShowMainMenu(Control anchor, Point at, ToolStripDropDownDirection direction)
        {
            ContextMenuStrip m = Main.NewMenu();
            BrowserTab t = ActiveTab;
            AddItem(m.Items, "New tab", "Ctrl+T", delegate { NewTab(); });
            if (t != null) AddItem(m.Items, t.Locked ? "Unlock this tab" : "Lock this tab to this folder", null, delegate { ToggleLock(t); });
            if (t != null) AddItem(m.Items, "Refresh", "Ctrl+R", delegate { Main.RefreshTab(t); });
            if (t != null) AddItem(m.Items, "Open terminal here", "Ctrl+Alt+T", delegate { Main.OpenTerminal(t); });
            if (t != null && MainForm.ClipboardHasImageOnly()) AddItem(m.Items, "Paste picture as PNG file", "Ctrl+V", delegate { Main.PasteImage(t); });
            m.Items.Add(Main.LayoutsMenu(m.Renderer));
            Main.AddPanelTools(m.Items);
            Main.AddExtraTools(m.Items);
            m.Items.Add(new ToolStripSeparator());

            ToolStripMenuItem tree = AddItem(m.Items, "Tree pane", "Alt+T", delegate { Main.SetShowTree(!Main.ShowTree); });
            tree.Checked = Main.ShowTree;
            ToolStripMenuItem preview = AddItem(m.Items, "Preview pane", "Alt+P", delegate { Main.SetShowPreview(!Main.ShowPreview); });
            preview.Checked = Main.ShowPreview;
            ToolStripMenuItem shortcuts = AddItem(m.Items, "Show Shortcuts pane", null, delegate { Main.SetShowShortcuts(!Main.ShowShortcuts); });
            shortcuts.Checked = Main.ShowShortcuts;
            ToolStripMenuItem viewMenu = new ToolStripMenuItem("View mode");
            int curMode = 0, curSize = 0;
            bool haveMode = t != null && t.Created && t.GetViewMode(out curMode, out curSize);
            for (int i = 0; i < MainForm.AllViewNames.Length; i++)
            {
                int vm = MainForm.AllViewModes[i, 0], vs = MainForm.AllViewModes[i, 1];
                ToolStripMenuItem it = AddItem(viewMenu.DropDownItems, MainForm.AllViewNames[i], "Ctrl+Shift+" + (i + 1), delegate { Main.SetViewMode(vm, vs); });
                it.Checked = haveMode && curMode == vm && (vm != 1 || (vs == 256 ? curSize > 160 : vs == 96 ? curSize > 64 && curSize <= 160 : curSize <= 64));
                it.Enabled = haveMode;
            }
            viewMenu.DropDown.Renderer = m.Renderer;
            m.Items.Add(viewMenu);
            ToolStripMenuItem panesMenu = new ToolStripMenuItem("Panes side by side");
            string[] paneNames = { "One pane", "Two panes", "Three panes", "Four panes" };
            for (int i = 0; i < 4; i++)
            {
                int count = i + 1;
                ToolStripMenuItem it = AddItem(panesMenu.DropDownItems, paneNames[i], "Alt+" + count, delegate { Main.SetPaneCount(count); });
                it.Checked = Main.PaneCount == count;
            }
            panesMenu.DropDown.Renderer = m.Renderer;
            m.Items.Add(panesMenu);
            ToolStripMenuItem view = new ToolStripMenuItem("View options");
            ToolStripMenuItem hidden = AddItem(view.DropDownItems, "Show hidden files", "Ctrl+H", delegate { Main.ToggleHidden(); });
            hidden.Checked = Native.GetShowHidden();
            ToolStripMenuItem exts = AddItem(view.DropDownItems, "Show file name extensions", "Ctrl+E", delegate { Main.ToggleExtensions(); });
            exts.Checked = Native.GetShowExtensions();
            ToolStripMenuItem fit = AddItem(view.DropDownItems, "Auto-fit Name column", null, delegate { Main.SetAutoFit(!Main.AutoFit); });
            fit.Checked = Main.AutoFit;
            ToolStripMenuItem natural = AddItem(view.DropDownItems, "Natural number sorting (2 before 10)", null, delegate { Main.ToggleNaturalSort(); });
            natural.Checked = Native.GetNaturalSort();
            natural.Enabled = !Native.NaturalSortForcedByAdmin();
            ToolStripMenuItem sizes = AddItem(view.DropDownItems, "Folder sizes", null, delegate { Main.ToggleFolderSizes(); });
            sizes.Checked = Main.FolderSizes;
            view.DropDown.Renderer = m.Renderer;
            m.Items.Add(view);
            ToolStripMenuItem theme = new ToolStripMenuItem("Theme");
            AddItem(theme.DropDownItems, "Themes and text…", null, delegate { Main.ShowThemes(null); });
            theme.DropDownItems.Add(new ToolStripSeparator());
            ToolStripMenuItem automatic = AddItem(theme.DropDownItems, Theme.AutoKind == ThemeChoice.ByHour ? "Automatic (by the hour)" : "Automatic (as Windows)", null,
                delegate { Main.ChooseTheme(delegate { Theme.Auto = Theme.AutoKind; }); });
            automatic.Checked = Theme.Auto != ThemeChoice.ByHand;
            // The built-in light themes, the dark ones, then yours, each group after a line.
            List<Palette> all = Theme.All();
            for (int i = 0; i < all.Count; i++)
            {
                Palette chosen = all[i];
                if (i > 0 && (all[i - 1].Dark != chosen.Dark || all[i - 1].Mine != chosen.Mine)) theme.DropDownItems.Add(new ToolStripSeparator());
                ToolStripMenuItem it = AddItem(theme.DropDownItems, chosen.Name, null, delegate { Main.ChooseTheme(delegate { Theme.Auto = ThemeChoice.ByHand; Theme.Manual = chosen.Id; }); });
                it.Checked = Theme.Auto == ThemeChoice.ByHand && chosen.SameAs(Theme.Current);
            }
            theme.DropDown.Renderer = m.Renderer;
            m.Items.Add(theme);
            ToolStripMenuItem bold = AddItem(m.Items, "Bold text", null, delegate { Main.ToggleBold(); });
            bold.Checked = Main.TextWeightWanted > 0;
            m.Items.Add(new ToolStripSeparator());

            if (!Installer.IsRunningInstalledCopy())
                AddItem(m.Items, "Install on this computer…", null, delegate { Installer.InstallFromMenu(); });
            Updater.Release update = Main.AvailableUpdate;
            AddItem(m.Items, update != null ? "Update to version " + Util.FormatVersion(update.Version) + "…" : "Check for updates…", null,
                delegate { if (update != null) Main.OfferUpdate(update); else Main.CheckForUpdates(true); });
            ToolStripMenuItem auto = AddItem(m.Items, "Check for updates automatically", null, delegate { Main.SetAutoUpdateCheck(!Main.AutoUpdateCheck); });
            auto.Checked = Main.AutoUpdateCheck;
            AddItem(m.Items, "Keyboard shortcuts", null, delegate { Main.ShowHelp(); });
            AddItem(m.Items, "About " + Program.AppName, null, delegate
            {
                MessageBox.Show(Main, Program.AppName + " " + Installer.Version + "\n\nA light multi-pane file manager built on the Windows Explorer view.\n\nSettings: " + MainForm.StateFile + "\nShortcuts (shared through OneDrive): " + ShortcutsPane.ListFile,
                    "About " + Program.AppName, MessageBoxButtons.OK, MessageBoxIcon.Information);
            });
            m.Show(anchor, at, direction);
        }

        static ToolStripMenuItem AddItem(ToolStripItemCollection items, string text, string keys, EventHandler click)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(text, null, click);
            if (keys != null) it.ShortcutKeyDisplayString = keys;
            items.Add(it);
            return it;
        }
    }
}
