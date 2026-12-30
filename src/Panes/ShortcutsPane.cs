// OrclFX: Shortcuts pane: the shared list of saved folders along the bottom.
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
    partial class ShortcutsPane : Panel
    {
        readonly MainForm main;
        readonly Label header = new Label();
        readonly Panel headerBar = new Panel();
        // As arranged, Name A-Z, Name Z-A, Folder path A-Z. Sorting only changes the display: the shared
        // file keeps the arranged order (each item's Name holds its arranged position).
        readonly GlyphButton[] sortButtons = new GlyphButton[4];
        static readonly string[] SortNames = { "As arranged", "Name A to Z", "Name Z to A", "Folder path A to Z" };
        int sortMode, nextSeq;
        readonly ListView list = new ListView();
        readonly ImageList icons = new ImageList(), largeIcons = new ImageList();
        readonly List<Image> paddedIcons = new List<Image>(); // touch mode's taller icon pictures
        int widthValue;        // 0 = fit the longest name
        bool widthInChars;
        readonly Label notice = new Label();
        readonly HashSet<string> unavailable = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        FileSystemWatcher watcher;
        readonly Timer reloadTimer = new Timer();
        bool loadedOk;                 // the shared list has been read (or didn't exist yet)
        DateTime knownStamp;           // last-write time of the file as we last read or wrote it
        bool dirty;                    // changes made here that aren't in the shared file yet
        List<KeyValuePair<string, string>> pendingLegacy;
        // The list as last read from / written to the shared file (label, path), arranged order: the common
        // ancestor for merging changes made here with changes made on another computer meanwhile.
        List<KeyValuePair<string, string>> baseEntries = new List<KeyValuePair<string, string>>();
        string saveError;
        readonly Timer saveRetry = new Timer();
        bool checking, checkAgain;
        ListViewItem editingItem;
        // While editing a label: true = the edit renames the real folder, false = only the shortcut's label.
        bool renamingFolder, editRequested;
        string labelBeforeEdit;
        readonly HashSet<string> iconsPending = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        // Folder icons are looked up on a background STA thread (the shell needs COM, and a slow or offline
        // drive mustn't freeze the window). Finished icons wait in iconsReady until the list can show them.
        readonly Queue<string> iconQueue = new Queue<string>();
        readonly List<KeyValuePair<string, Icon>> iconsReady = new List<KeyValuePair<string, Icon>>();
        readonly List<KeyValuePair<string, Icon>> largeReady = new List<KeyValuePair<string, Icon>>(); // for Large icons and Tiles
        bool iconWorkerRunning, iconsClosed;

        // The list lives in OneDrive (when present) so every computer signed in to it shares the same shortcuts.
        // Old per-computer shortcuts still waiting to be moved into the shared file (kept in state.txt until then).
        public List<KeyValuePair<string, string>> PendingLegacy { get { return pendingLegacy; } }

        // For closing: saves changes still waiting for a retry. False if they couldn't be saved.
        public bool FlushPending()
        {
            if (!dirty) return true;
            bool ok = SaveList();
            ShowAvailability();
            return ok;
        }

        public static readonly string ListFile = AppPaths.ShortcutsFile;

        public string NoticeText { get { return notice.Visible ? notice.Text : null; } }

        const string LongHeader = "Shortcuts  ·  drop files or folders here to add them, double-click to open (Ctrl+double-click or middle-click: new tab), F2 renames the folder, right-click for more";
        readonly ToolTip hintTip = TextStyle.NewTips();
        bool sideways;

        // The pane's own view (settings key "shortcutsview"), independent of the file panes' views: -1 = automatic
        // (one shortcut per row at the left or right of the window, flowing columns at the top or bottom).
        public static readonly string[] ViewNames = { "Details", "List", "Small icons", "Tiles", "Large icons" };
        static readonly View[] Views = { View.Details, View.List, View.SmallIcon, View.Tile, View.LargeIcon };
        int viewSetting = -1;
        public int ViewSetting { get { return viewSetting; } set { viewSetting = value >= -1 && value < ViewNames.Length ? value : -1; ApplyView(); } }
        int EffectiveView { get { return viewSetting >= 0 ? viewSetting : sideways ? 0 : 1; } }

        public void SetView(int v)
        {
            if (v == viewSetting) return;
            ViewSetting = v;
            main.StateChanged();
            main.Notice("Shortcuts view: " + (v < 0 ? "automatic (" + ViewNames[EffectiveView] + ")" : ViewNames[v]));
        }

        void ApplyView()
        {
            int v = EffectiveView;
            list.BeginUpdate();
            if (v == 0)
            {
                // Details with one column and no header: a plain list, one shortcut per row.
                if (list.Columns.Count == 0) list.Columns.Add("");
                list.HeaderStyle = ColumnHeaderStyle.None;
                list.FullRowSelect = true;
            }
            if (v == 3) list.TileSize = new Size(Native.Px(220), Native.Px(40));
            list.View = Views[v];
            list.EndUpdate();
            RefreshItemIcons(); // (the icons looked up again in the list this view uses)
            if (v == 0) FitRowColumn();
            if (v == 1) ApplyWidth();
            // Again once the pane has its new size (it's still the old one while the window rearranges).
            if (list.IsHandleCreated) list.BeginInvoke((MethodInvoker)delegate { if (EffectiveView == 0) FitRowColumn(); });
        }

        // At the left or right of the window the title is short; the view follows when it's automatic.
        public void SetSideways(bool on)
        {
            sideways = on;
            header.Text = on ? "Shortcuts" : LongHeader;
            ApplyView();
        }

        [DllImport("user32.dll")] static extern bool ShowScrollBar(IntPtr hwnd, int bar, bool show);

        // Details: the one column as wide as the list (set directly: the list may hold a width it got in List view).
        void FitRowColumn()
        {
            if (list.View != View.Details || list.Columns.Count == 0 || !list.IsHandleCreated) return;
            int w = list.ClientSize.Width - 2;
            const int LVM_SETCOLUMNWIDTH = 0x101E;
            if (w > 20) Native.SendMessage(list.Handle, LVM_SETCOLUMNWIDTH, IntPtr.Zero, (IntPtr)w);
            // A horizontal scrollbar left over from List view (rows never need one): the list shows it again if
            // it really needs it.
            ShowScrollBar(list.Handle, 0 /* SB_HORZ */, false);
        }

        public ShortcutsPane(MainForm m)
        {
            main = m;
            Dock = DockStyle.Fill;
            headerBar.Dock = DockStyle.Top;
            headerBar.Height = TouchMode.Hit(24);
            header.Dock = DockStyle.Fill;
            header.Padding = new Padding(Native.Px(8), 0, 0, 0);
            header.TextAlign = ContentAlignment.MiddleLeft;
            header.AutoEllipsis = true;
            header.Text = LongHeader;
            header.UseMnemonic = false;
            headerBar.Controls.Add(header);
            TouchMode.AllowDrag(header); // dragged with a finger too
            // Dragging the title strip moves the pane to an edge of the window (like the Windows taskbar).
            Point pressed = Point.Empty;
            bool down = false;
            header.MouseDown += delegate(object s, MouseEventArgs e) { if (e.Button == MouseButtons.Left) { down = true; pressed = Cursor.Position; header.Capture = true; } };
            header.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!down) return;
                Size slop = SystemInformation.DragSize;
                if (!main.ShortcutsDragging && Math.Abs(Cursor.Position.X - pressed.X) <= slop.Width && Math.Abs(Cursor.Position.Y - pressed.Y) <= slop.Height) return;
                header.Cursor = Cursors.SizeAll;
                main.ShortcutsDragMove(Cursor.Position);
            };
            MouseEventHandler up = delegate(object s, MouseEventArgs e)
            {
                if (!down) return;
                down = false;
                header.Capture = false;
                header.Cursor = Cursors.Default;
                if (main.ShortcutsDragging) main.ShortcutsDragEnd(e.Button == MouseButtons.Left);
            };
            header.MouseUp += up;
            header.MouseCaptureChanged += delegate { if (down && !header.Capture) { down = false; header.Cursor = Cursors.Default; if (main.ShortcutsDragging) main.ShortcutsDragEnd(false); } };
            hintTip.SetToolTip(header, "Drag this strip to the bottom, left, right or top of the window to move the Shortcuts pane there.\n" + LongHeader);
            for (int i = sortButtons.Length - 1; i >= 0; i--) // docked right: the last added sits furthest right
            {
                int mode = i;
                sortButtons[i] = new GlyphButton("", "Sort shortcuts: " + SortNames[i], DockStyle.Right);
                sortButtons[i].Width = TouchMode.Hit(28);
                sortButtons[i].Painter = delegate(Graphics g, Rectangle r, Color col) { DrawSortIcon(g, r, col, mode); };
                sortButtons[i].Click += delegate { SetSortMode(mode); };
            }
            InitCloudButton();
            for (int i = 0; i < sortButtons.Length; i++) headerBar.Controls.Add(sortButtons[i]);
            sortButtons[0].Checked = true;

            icons.ColorDepth = ColorDepth.Depth32Bit;
            // (Touch mode: taller, so the rows are; the icons are centred in them.)
            icons.ImageSize = new Size(Native.Px(16), TouchMode.On ? Native.Px(32) : Native.Px(16));
            largeIcons.ColorDepth = ColorDepth.Depth32Bit;
            largeIcons.ImageSize = new Size(Native.Px(32), Native.Px(32));
            list.Dock = DockStyle.Fill;
            list.View = View.List;
            list.Resize += delegate { FitRowColumn(); };
            list.BorderStyle = BorderStyle.None;
            list.SmallImageList = icons;
            list.LargeImageList = largeIcons;
            // Ctrl+mouse wheel: the pane's own view (the title bar's view buttons are for the file panes).
            int wheel = 0;
            list.MouseWheel += delegate(object s, MouseEventArgs e)
            {
                if ((ModifierKeys & Keys.Control) == 0) return;
                HandledMouseEventArgs h = e as HandledMouseEventArgs;
                if (h != null) h.Handled = true;
                wheel += e.Delta;
                int steps = wheel / 120;
                if (steps == 0) return;
                wheel -= steps * 120;
                SetView(Math.Max(0, Math.Min(ViewNames.Length - 1, EffectiveView + steps)));
            };
            list.MultiSelect = false;
            list.LabelEdit = true;
            list.ShowItemToolTips = true;
            list.AllowDrop = true;
            list.HideSelection = true;
            // A single click only selects; double-click or Enter opens (Ctrl: in a new tab).
            list.ItemActivate += delegate
            {
                if (list.SelectedItems.Count == 0) return;
                ListViewItem it = list.SelectedItems[0];
                if (unavailable.Contains((string)it.Tag)) { SystemSounds.Beep.Play(); CheckAvailability(); return; }
                OpenShortcut((string)it.Tag, (ModifierKeys & Keys.Control) != 0 ? 1 : 0);
            };
            list.MouseDown += delegate(object s, MouseEventArgs e)
            {
                ListViewItem it = list.GetItemAt(e.X, e.Y);
                if (e.Button == MouseButtons.Middle && it != null) OpenShortcut((string)it.Tag, 1);
            };
            list.MouseUp += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Right) ShowMenu(list.GetItemAt(e.X, e.Y), list.PointToScreen(e.Location));
            };
            list.KeyDown += delegate(object s, KeyEventArgs e)
            {
                ListViewItem it = list.SelectedItems.Count > 0 ? list.SelectedItems[0] : null;
                if (it == null) return;
                if (e.KeyCode == Keys.Delete) { Remove(it); e.Handled = true; }
                else if (e.KeyCode == Keys.F2) { BeginRename(it, !Util.IsNetworkPath((string)it.Tag) && !unavailable.Contains((string)it.Tag) && Directory.Exists((string)it.Tag)); e.Handled = true; }
            };
            list.AfterLabelEdit += AfterLabelEdit;
            // Editing starts only from F2 or the menu, never from a slow click on a selected item.
            list.BeforeLabelEdit += delegate(object s, LabelEditEventArgs e) { if (!editRequested) e.CancelEdit = true; editRequested = false; };
            // The dragged folders are worked out once per drag: checking every file on every mouse move would
            // stall dragging thousands of files, or files from a network share.
            list.DragEnter += delegate(object s, DragEventArgs e) { dragFolders = DroppedFolders(e.Data).Count; ListDragOver(s, e); };
            list.DragOver += ListDragOver;
            list.DragLeave += delegate { dragFolders = 0; };
            list.DragDrop += ListDragDrop;
            // Theme and width are applied once the list has finished creating its items (not during creation).
            list.HandleCreated += delegate { list.BeginInvoke((MethodInvoker)delegate { ApplyTheme(); ApplyWidth(); }); };

            notice.Dock = DockStyle.Bottom;
            notice.Height = Native.Px(22);
            notice.Padding = new Padding(Native.Px(8), 0, Native.Px(8), 0);
            notice.TextAlign = ContentAlignment.MiddleLeft;
            notice.AutoEllipsis = true;
            notice.UseMnemonic = false;
            notice.Visible = false;
            reloadTimer.Interval = 700;
            reloadTimer.Tick += delegate { reloadTimer.Stop(); LoadList(); };
            saveRetry.Interval = 5000;
            saveRetry.Tick += delegate { if (editingItem != null) return; if (SaveList()) saveRetry.Stop(); ShowAvailability(); };

            Controls.Add(list);
            Controls.Add(notice);
            Controls.Add(headerBar);
            list.ListViewItemSorter = new ShortcutSorter(0);
        }

        void QueueIcon(string path)
        {
            lock (iconQueue)
            {
                iconQueue.Enqueue(path);
                if (iconWorkerRunning) return;
                iconWorkerRunning = true;
            }
            System.Threading.Thread th = new System.Threading.Thread(IconWorker);
            th.IsBackground = true;
            th.SetApartmentState(System.Threading.ApartmentState.STA);
            th.Start();
        }

        // shell32 #660: sets up the system icon cache for this thread's icon lookups. Without it, lookups made
        // while the app is still starting can come back empty.
        [DllImport("shell32.dll", EntryPoint = "#660")]
        static extern bool FileIconInit(bool restoreCache);

        void IconWorker()
        {
            try { FileIconInit(true); } catch { }
            while (true)
            {
                string path;
                lock (iconQueue)
                {
                    if (iconQueue.Count == 0) { iconWorkerRunning = false; break; }
                    path = iconQueue.Dequeue();
                }
                Icon ic = LoadIcon(path, false);
                // Still nothing for a folder that exists: try once more a moment later.
                if (ic == null && Directory.Exists(path)) { System.Threading.Thread.Sleep(500); ic = LoadIcon(path, false); }
                Icon large = ic == null ? null : LoadIcon(path, true);
                lock (iconsReady)
                {
                    // The pane was closed meanwhile: nobody will use the icon.
                    if (iconsClosed) { if (ic != null) ic.Dispose(); if (large != null) large.Dispose(); continue; }
                    iconsReady.Add(new KeyValuePair<string, Icon>(path, ic));
                    if (large != null) largeReady.Add(new KeyValuePair<string, Icon>(path, large));
                }
                // Before the window exists, OnHandleCreated picks the icons up instead.
                if (IsHandleCreated) try { BeginInvoke((MethodInvoker)ApplyIcons); } catch { }
            }
        }

        static Icon LoadIcon(string path, bool large)
        {
            IntPtr pidl = Native.ParsePath(path);
            if (pidl == IntPtr.Zero) return null;
            try { return large ? Native.LargeIcon(pidl) : Native.SmallIcon(pidl); }
            catch { return null; }
            finally { Marshal.FreeCoTaskMem(pidl); }
        }

        void ApplyIcons()
        {
            List<KeyValuePair<string, Icon>> ready, readyLarge;
            lock (iconsReady)
            {
                ready = new List<KeyValuePair<string, Icon>>(iconsReady); iconsReady.Clear();
                readyLarge = new List<KeyValuePair<string, Icon>>(largeReady); largeReady.Clear();
            }
            // Both image lists hold the same folders in the same order: an item's icon is a position, looked up in
            // whichever list the view uses (a folder without a large icon gets its small one, enlarged).
            Dictionary<string, Icon> large = new Dictionary<string, Icon>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, Icon> r in readyLarge) if (r.Value != null) large[r.Key] = r.Value;
            if (IsDisposed) return;
            foreach (KeyValuePair<string, Icon> r in ready)
            {
                iconsPending.Remove(r.Key);
                Icon big;
                large.TryGetValue(r.Key, out big);
                // the ImageList keeps using the icon until its handle exists: don't dispose it here
                if (r.Value != null && !icons.Images.ContainsKey(r.Key))
                {
                    if (TouchMode.On)
                    {
                        // (Kept until the pane goes: an image list without a window yet still uses the picture.)
                        Image padded = TouchMode.Padded(r.Value, icons.ImageSize);
                        paddedIcons.Add(padded);
                        icons.Images.Add(r.Key, padded);
                    }
                    else icons.Images.Add(r.Key, r.Value);
                    if (largeIcons.Images.ContainsKey(r.Key)) largeIcons.Images.RemoveByKey(r.Key);
                    largeIcons.Images.Add(r.Key, big ?? r.Value);
                }
            }
            if (ready.Count == 0) return;
            RefreshItemIcons();
            Program.Trace("shortcut icons: " + icons.Images.Count + " of " + list.Items.Count);
        }

        // The list keeps each item's icon as a position in the image list, worked out when the item is added
        // (or its key set). An icon that arrives later, or a removed one that shifts the others, needs every
        // item to look its icon up again by its key (the folder path).
        void RefreshItemIcons()
        {
            if (!list.IsHandleCreated) return; // positions are worked out when the list is created
            list.BeginUpdate();
            foreach (ListViewItem it in list.Items) it.ImageKey = (string)it.Tag;
            list.EndUpdate();
        }

        internal string TestColumns()
        {
            const int LVM_GETCOLUMNWIDTH = 0x101D;
            string r = "view " + list.View + ", client " + list.ClientSize.Width + ", columns " + list.Columns.Count + ":";
            for (int i = 0; i < Math.Max(1, list.Columns.Count); i++) r += " " + Native.SendMessage(list.Handle, LVM_GETCOLUMNWIDTH, (IntPtr)i, IntPtr.Zero);
            return r;
        }

        internal void TestRemoveFirst() { if (list.Items.Count > 0) Remove(list.Items[0]); }

        // For the test hook's log: per item, the icon position the list shows and the one it should show.
        internal string IconReport()
        {
            List<string> r = new List<string>();
            foreach (ListViewItem it in list.Items)
            {
                LVITEM li = new LVITEM();
                li.mask = 0x2; // LVIF_IMAGE
                li.iItem = it.Index;
                SendMessage(list.Handle, 0x104B /* LVM_GETITEMW */, IntPtr.Zero, ref li);
                r.Add(it.Text + "=" + li.iImage + "/" + icons.Images.IndexOfKey((string)it.Tag));
            }
            return string.Join(", ", r.ToArray());
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct LVITEM
        {
            public uint mask;
            public int iItem, iSubItem;
            public uint state, stateMask;
            public IntPtr pszText;
            public int cchTextMax, iImage;
            public IntPtr lParam;
            public int iIndent, iGroupId;
            public uint cColumns;
            public IntPtr puColumns, piColFmt;
            public int iGroup;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, ref LVITEM item);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyIcons();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (watcher != null) { watcher.EnableRaisingEvents = false; watcher.Dispose(); watcher = null; }
                reloadTimer.Dispose();
                saveRetry.Dispose();
                lock (iconQueue) iconQueue.Clear();
                lock (iconsReady)
                {
                    iconsClosed = true;
                    foreach (KeyValuePair<string, Icon> r in iconsReady) if (r.Value != null) r.Value.Dispose();
                    foreach (KeyValuePair<string, Icon> r in largeReady) if (r.Value != null) r.Value.Dispose();
                    iconsReady.Clear();
                    largeReady.Clear();
                }
                icons.Dispose();
                largeIcons.Dispose();
                foreach (Image i in paddedIcons) i.Dispose();
                paddedIcons.Clear();
            }
            base.Dispose(disposing);
        }

        // ---- sorting

        public int SortMode { get { return sortMode; } set { SetSortMode(value, false); } }

        void SetSortMode(int mode) { SetSortMode(mode, true); }

        void SetSortMode(int mode, bool save)
        {
            sortMode = Math.Max(0, Math.Min(SortNames.Length - 1, mode));
            for (int i = 0; i < sortButtons.Length; i++) sortButtons[i].Checked = i == sortMode;
            list.ListViewItemSorter = new ShortcutSorter(sortMode);
            ApplyWidth();
            if (save) main.StateChanged();
        }

        class ShortcutSorter : System.Collections.IComparer
        {
            readonly int mode;
            public ShortcutSorter(int m) { mode = m; }
            public int Compare(object x, object y)
            {
                ListViewItem a = (ListViewItem)x, b = (ListViewItem)y;
                switch (mode)
                {
                    case 1: return Native.CompareNatural(a.Text, b.Text);
                    case 2: return Native.CompareNatural(b.Text, a.Text);
                    case 3: return Native.CompareNatural((string)a.Tag, (string)b.Tag);
                    default: return string.CompareOrdinal(a.Name, b.Name); // arranged position
                }
            }
        }

        // Items in their arranged order (what the shared file stores), whatever the current sort.
        List<ListViewItem> Arranged()
        {
            List<ListViewItem> r = new List<ListViewItem>();
            foreach (ListViewItem it in list.Items) r.Add(it);
            r.Sort(delegate(ListViewItem a, ListViewItem b) { return string.CompareOrdinal(a.Name, b.Name); });
            return r;
        }

        static void DrawSortIcon(Graphics g, Rectangle r, Color c, int mode)
        {
            using (Pen p = new Pen(c))
            using (SolidBrush b = new SolidBrush(c))
            using (Font f = new Font("Segoe UI", 6.5f * TextStyle.Zoom, FontStyle.Bold))
            {
                int ax = r.Right - Native.Px(4); // arrow column on the right
                if (mode == 0)
                {
                    // as arranged: rows with a grip
                    for (int k = 0; k < 3; k++) { int y = r.Y + 2 + k * (r.Height - 4) / 2; g.DrawLine(p, r.X, y, r.X + r.Width * 6 / 10, y); }
                    g.DrawLine(p, ax, r.Y, ax, r.Bottom - 1);
                    g.DrawLine(p, ax - 2, r.Y + 2, ax, r.Y); g.DrawLine(p, ax + 2, r.Y + 2, ax, r.Y);
                    g.DrawLine(p, ax - 2, r.Bottom - 3, ax, r.Bottom - 1); g.DrawLine(p, ax + 2, r.Bottom - 3, ax, r.Bottom - 1);
                    return;
                }
                if (mode == 3)
                {
                    // folder path: a small folder
                    int fw = r.Width * 6 / 10, fh = r.Height * 6 / 10, fy = r.Y + (r.Height - fh) / 2;
                    g.DrawRectangle(p, r.X, fy, fw, fh);
                    g.DrawLine(p, r.X, fy, r.X + fw / 3, fy - 2); g.DrawLine(p, r.X + fw / 3, fy - 2, r.X + fw / 2, fy);
                }
                else
                {
                    string top = mode == 1 ? "A" : "Z", bottom = mode == 1 ? "Z" : "A";
                    TextRenderer.DrawText(g, top, f, new Rectangle(r.X - 1, r.Y - 3, r.Width / 2 + 2, r.Height / 2 + 4), c, TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter);
                    TextRenderer.DrawText(g, bottom, f, new Rectangle(r.X - 1, r.Y + r.Height / 2 - 2, r.Width / 2 + 2, r.Height / 2 + 4), c, TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter);
                }
                // downward arrow
                g.DrawLine(p, ax, r.Y, ax, r.Bottom - 1);
                g.DrawLine(p, ax - 2, r.Bottom - 3, ax, r.Bottom - 1);
                g.DrawLine(p, ax + 2, r.Bottom - 3, ax, r.Bottom - 1);
            }
        }

        // Saved as "0" (fit), "<n>c" (characters) or "<n>p" (pixels).
        public string WidthSetting
        {
            get { return widthValue == 0 ? "0" : widthValue + (widthInChars ? "c" : "p"); }
            set
            {
                int n;
                string v = (value ?? "").Trim();
                widthInChars = v.EndsWith("c");
                widthValue = int.TryParse(v.TrimEnd('c', 'p'), out n) && n > 0 ? Math.Min(n, 2000) : 0; // the dialog allows up to 2000
                ApplyWidth();
            }
        }

        // In list view every column has the same width; names longer than it end in "…".
        void ApplyWidth()
        {
            if (!list.IsHandleCreated) return;
            if (list.View == View.Details) { FitRowColumn(); return; }
            if (list.View != View.List) return; // the column width is List view's
            int px;
            if (widthValue == 0) px = -1; // LVSCW_AUTOSIZE: fit the longest name
            else if (!widthInChars) px = widthValue;
            else
            {
                const string sample = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
                double avg = TextRenderer.MeasureText(sample, list.Font).Width / (double)sample.Length;
                px = (int)Math.Round(widthValue * avg) + Native.Px(16) + Native.Px(12);
            }
            const int LVM_SETCOLUMNWIDTH = 0x101E;
            Native.SendMessage(list.Handle, LVM_SETCOLUMNWIDTH, IntPtr.Zero, (IntPtr)px);
        }

        void AskWidth()
        {
            using (Form f = new Form())
            {
                f.Text = "Shortcut column width";
                f.FormBorderStyle = FormBorderStyle.FixedDialog;
                f.StartPosition = FormStartPosition.CenterParent;
                f.MinimizeBox = f.MaximizeBox = f.ShowInTaskbar = false;
                f.Font = main.Font;
                f.BackColor = Theme.Menu;
                f.ForeColor = Theme.Text;
                f.ClientSize = new Size(Native.Px(320), Native.Px(110));
                Label l = new Label();
                l.Text = "Maximum width of each column:";
                l.AutoSize = true;
                l.Location = new Point(Native.Px(12), Native.Px(14));
                NumericUpDown num = new NumericUpDown();
                num.Minimum = 1; num.Maximum = 2000;
                num.Value = widthValue > 0 ? widthValue : 30;
                num.Location = new Point(Native.Px(12), Native.Px(40));
                num.Width = Native.Px(90);
                ComboBox unit = new ComboBox();
                unit.DropDownStyle = ComboBoxStyle.DropDownList;
                unit.Items.AddRange(new object[] { "characters", "pixels" });
                unit.SelectedIndex = widthValue > 0 && !widthInChars ? 1 : 0;
                unit.Location = new Point(Native.Px(110), Native.Px(40));
                unit.Width = Native.Px(110);
                Button ok = new Button();
                ok.Text = "OK"; ok.DialogResult = DialogResult.OK;
                ok.Location = new Point(Native.Px(150), Native.Px(76)); ok.Width = Native.Px(75);
                Button cancel = new Button();
                cancel.Text = "Cancel"; cancel.DialogResult = DialogResult.Cancel;
                cancel.Location = new Point(Native.Px(233), Native.Px(76)); cancel.Width = Native.Px(75);
                foreach (Control x in new Control[] { num, unit })
                {
                    x.BackColor = Theme.Input;
                    x.ForeColor = Theme.Text;
                }
                f.Controls.AddRange(new Control[] { l, num, unit, ok, cancel });
                f.AcceptButton = ok;
                f.CancelButton = cancel;
                f.HandleCreated += delegate
                {
                    int dark = Theme.Dark ? 1 : 0;
                    Native.DwmSetWindowAttribute(f.Handle, 20, ref dark, 4);
                };
                if (f.ShowDialog(main) != DialogResult.OK) return;
                widthValue = (int)num.Value;
                widthInChars = unit.SelectedIndex == 0;
                ApplyWidth();
                main.StateChanged();
            }
        }

        public IEnumerable<KeyValuePair<string, string>> Entries
        {
            get
            {
                foreach (ListViewItem it in list.Items)
                    yield return new KeyValuePair<string, string>((string)it.Tag, it.Text);
            }
        }

        public void ApplyTheme()
        {
            header.BackColor = headerBar.BackColor = Theme.Bar;
            header.ForeColor = Theme.TextDim;
            foreach (GlyphButton b in sortButtons) b.Invalidate();
            cloudButton.Invalidate();
            ApplyActiveLook();
            list.ForeColor = Theme.Text;
            notice.BackColor = Theme.Bar;
            notice.ForeColor = Theme.Dark ? Color.FromArgb(255, 170, 90) : Color.FromArgb(176, 80, 0);
            if (list.IsHandleCreated) Native.SetWindowTheme(list.Handle, Theme.Dark ? "DarkMode_Explorer" : "Explorer", null);
            try { ShowAvailability(); } catch { }
            list.Invalidate();
        }

        // In a tinted theme (Paper, Mint ...), the list looks like the active file pane's (white, or Windows' dark
        // grey) while the Shortcuts pane is the one clicked last; otherwise it's in the theme's background.
        public void ApplyActiveLook()
        {
            Color back = Theme.Tinted && main.ShortcutsActive ? Theme.ListBack : Theme.Window;
            if (list.BackColor != back) list.BackColor = back;
        }

        // ---- shared list file (OneDrive)

        // Called once at startup: load the shared list, or create it from the shortcuts this computer had before.
        public void LoadOrMigrate(List<KeyValuePair<string, string>> legacy)
        {
            if (File.Exists(ListFile)) LoadList();
            else
            {
                loadedOk = true;
                baseEntries = new List<KeyValuePair<string, string>>();
                CheckAvailability();
            }
            // Shortcuts from very old versions, kept in this computer's settings: added to the shared list (once
            // they're in it, they're no longer kept in the settings).
            if (legacy.Count > 0)
            {
                foreach (KeyValuePair<string, string> s in legacy) if (!Contains(s.Value)) Add(s.Value, s.Key, false);
                dirty = true;
                if (!SaveList()) { pendingLegacy = legacy; saveRetry.Start(); }
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ListFile));
                // shortcuts*.txt: the list, and the copies OneDrive makes when two computers changed it at once.
                watcher = new FileSystemWatcher(Path.GetDirectoryName(ListFile),
                    Path.GetFileNameWithoutExtension(ListFile) + "*" + Path.GetExtension(ListFile));
                watcher.NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size;
                watcher.SynchronizingObject = this;
                FileSystemEventHandler h = delegate { OnListFileChanged(); };
                watcher.Changed += h;
                watcher.Created += h;
                watcher.Renamed += delegate { OnListFileChanged(); };
                // If the watcher's buffer overflows it stops reporting; reload and keep watching.
                watcher.Error += delegate { try { watcher.EnableRaisingEvents = true; } catch { } OnListFileChanged(); };
                watcher.EnableRaisingEvents = true;
                // Close the gap between startup read and watcher registration.
                if (File.Exists(ListFile)) OnListFileChanged();
            }
            catch { }
        }

        void OnListFileChanged()
        {
            try
            {
                // Our own save (unless OneDrive has also left a new conflict copy to merge).
                if (File.Exists(ListFile) && File.GetLastWriteTimeUtc(ListFile) == knownStamp && NewConflictCopies().Count == 0) return;
            }
            catch { }
            reloadTimer.Interval = 700;
            reloadTimer.Stop();
            reloadTimer.Start();
        }

        // Conflict copies merged but not yet removed (their content is in the list once it's saved).
        readonly List<string> copiesToDelete = new List<string>();

        // Only a copy that's unchanged since it was merged: OneDrive may have put a new one under the same name,
        // which is then merged on the next reload instead.
        void DeleteMergedCopies()
        {
            foreach (string c in copiesToDelete.ToArray())
                try
                {
                    DateTime merged;
                    if (!File.Exists(c) || !mergedCopies.TryGetValue(c, out merged) || File.GetLastWriteTimeUtc(c) != merged) { copiesToDelete.Remove(c); continue; }
                    File.Delete(c);
                    copiesToDelete.Remove(c);
                }
                catch { }
        }

        // Conflict copies already merged, with their last-write time when merged.
        readonly Dictionary<string, DateTime> mergedCopies = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);

        List<string> NewConflictCopies()
        {
            List<string> r = new List<string>();
            foreach (string c in ShortcutList.ConflictCopies(ListFile))
            {
                DateTime done;
                try { if (mergedCopies.TryGetValue(c, out done) && done == File.GetLastWriteTimeUtc(c)) continue; } catch { continue; }
                r.Add(c);
            }
            return r;
        }

        void LoadList()
        {
            // Never replace the list while a rename is being typed; try again shortly.
            if (editingItem != null) { reloadTimer.Stop(); reloadTimer.Start(); return; }
            string[] lines;
            DateTime stamp;
            try
            {
                stamp = File.GetLastWriteTimeUtc(ListFile);
                lines = ShortcutList.ReadLines(ListFile);
                if (!ShortcutList.IsIntact(lines)) throw new IOException("Incomplete shortcuts list.");
            }
            catch
            {
                // OneDrive may still be downloading or syncing the file. Keep what we have, don't save, retry.
                if (!loadedOk)
                {
                    notice.Text = "\u26A0  The shared shortcuts list can't be read yet (OneDrive may still be syncing it). Changes won't be saved until it loads.";
                    notice.Visible = true;
                }
                reloadTimer.Interval = 5000;
                reloadTimer.Stop();
                reloadTimer.Start();
                return;
            }
            loadedOk = true;
            knownStamp = stamp;
            List<KeyValuePair<string, string>> remote = ShortcutList.Parse(lines);
            // OneDrive's conflict copies hold changes another computer made at the same time: add them.
            List<string> conflicts = new List<string>();
            List<KeyValuePair<string, string>> incoming = remote;
            foreach (string c in NewConflictCopies())
                try
                {
                    DateTime written = File.GetLastWriteTimeUtc(c);
                    incoming = ShortcutList.Union(incoming, ShortcutList.Parse(File.ReadAllLines(c, Encoding.UTF8)));
                    conflicts.Add(c);
                    mergedCopies[c] = written; // even if it can't be deleted, it isn't merged again
                }
                catch { } // still syncing: next time
            if (dirty || conflicts.Count > 0)
            {
                // Changes made here haven't been saved yet (a save failed, or the file wasn't readable when they
                // were made), or a conflict copy has to be merged: keep everything and save the result.
                List<KeyValuePair<string, string>> merged = dirty ? ShortcutList.Merge(baseEntries, CurrentEntries(), incoming) : incoming;
                baseEntries = remote;
                SetEntries(merged);
                dirty = true;
                copiesToDelete.AddRange(conflicts); // removed once their content is saved (now or on a retry)
                if (SaveList()) DeleteMergedCopies();
                else saveRetry.Start();
                ShowAvailability();
                return;
            }
            baseEntries = remote;
            SetEntries(baseEntries);
        }

        // Replaces the displayed list (arranged order) without saving.
        void SetEntries(List<KeyValuePair<string, string>> entries)
        {
            // Before the list has a handle, BeginUpdate can defer inserts until EndUpdate.
            // Keep our own index so aliases also fold on the very first load.
            var staged = new Dictionary<string, ShortcutItem>(StringComparer.OrdinalIgnoreCase);
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                nextSeq = 0;
                foreach (KeyValuePair<string, string> s in entries) AddEntry(s.Value, s.Key, false, staged);
            }
            finally { list.EndUpdate(); }
            ApplyWidth();
            CheckAvailability();
        }

        List<KeyValuePair<string, string>> CurrentEntries()
        {
            List<KeyValuePair<string, string>> r = new List<KeyValuePair<string, string>>();
            // While a label is being edited (for a folder rename it shows the folder's name), save it as it was.
            foreach (ShortcutItem it in Arranged())
            {
                string label = it == editingItem && labelBeforeEdit != null ? labelBeforeEdit : it.Text;
                r.Add(new KeyValuePair<string, string>(label, it.Source));
                foreach (string alias in it.Aliases) r.Add(new KeyValuePair<string, string>(label, alias));
            }
            return r;
        }

        bool SaveList()
        {
            if (!loadedOk) return false; // never overwrite a list we couldn't read
            try
            {
                List<KeyValuePair<string, string>> local = CurrentEntries();
                // Merges whatever another window or computer saved meanwhile, all under the file's lock.
                List<KeyValuePair<string, string>> entries = ShortcutList.SaveMerged(ListFile, baseEntries, local);
                if (!SameEntries(entries, local)) SetEntries(entries);
                knownStamp = File.GetLastWriteTimeUtc(ListFile);
                baseEntries = entries;
                dirty = false;
                DeleteMergedCopies();
                pendingLegacy = null;
                saveError = null;
                return true;
            }
            catch (Exception ex)
            {
                if (saveError != ex.Message) Program.LogError(ex); // retried every 5 s: logged once
                saveError = ex.Message;
                return false;
            }
        }

        static bool SameEntries(List<KeyValuePair<string, string>> a, List<KeyValuePair<string, string>> b)
        {
            if (a.Count != b.Count) return false;
            for (int i = 0; i < a.Count; i++) if (a[i].Key != b[i].Key || a[i].Value != b[i].Value) return false;
            return true;
        }

        bool Contains(string path)
        {
            foreach (ListViewItem x in list.Items) if (Util.SameFolder((string)x.Tag, path)) return true;
            return false;
        }

        void BeginRename(ListViewItem it, bool folder)
        {
            it = Current(it);
            if (it == null) return;
            string path = (string)it.Tag;
            if (folder && (unavailable.Contains(path) || !Util.IsNetworkPath(path) && !Directory.Exists(path) || Path.GetDirectoryName(path.TrimEnd('\\')) == null))
            {
                SystemSounds.Beep.Play();
                MessageBox.Show(main, Directory.Exists(path) ? "A drive can't be renamed from here." : "This folder isn't available on this computer, so it can't be renamed.",
                    "Rename folder", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            renamingFolder = folder;
            labelBeforeEdit = it.Text;
            editingItem = it;
            // When renaming the folder, edit its real name (the label may differ).
            if (folder) it.Text = Path.GetFileName(path.TrimEnd('\\'));
            editRequested = true;
            it.BeginEdit();
        }

        void AfterLabelEdit(object sender, LabelEditEventArgs e)
        {
            ListViewItem it = editingItem;
            string label = e.Label == null ? null : e.Label.Trim();
            string before = labelBeforeEdit;
            e.CancelEdit = true; // we set the final text ourselves, after the edit box closes
            if (it == null) return;
            BeginInvoke((MethodInvoker)delegate
            {
                editingItem = null;
                if (it.ListView == null) return; // the list was reloaded meanwhile
                if (label == null || label.Length == 0 || label.Contains("|")) { it.Text = before; return; }
                if (!renamingFolder) { it.Text = label; ApplyWidth(); ListChanged(); return; }
                if (!RenameFolder(it, label)) it.Text = before;
            });
        }

        bool RenameFolder(ListViewItem it, string newName)
        {
            string oldPath = ((string)it.Tag).TrimEnd('\\');
            if (newName == Path.GetFileName(oldPath) || !Path.IsPathRooted(oldPath)) return false;
            if (newName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || newName.Trim('.').Length == 0)
            {
                MessageBox.Show(main, "A folder name can't contain any of these characters:  \\ / : * ? \" < > |", "Rename folder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            string newPath = Path.Combine(Path.GetDirectoryName(oldPath), newName);
            bool caseOnly = newPath.Equals(oldPath, StringComparison.OrdinalIgnoreCase);
            if (!caseOnly && (Directory.Exists(newPath) || File.Exists(newPath)))
            {
                MessageBox.Show(main, "There is already an item named \"" + newName + "\" in that folder.", "Rename folder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            if (!Native.ShellRename(main.Handle, oldPath, newPath) || !Directory.Exists(newPath)) return false;
            // Point this and any other shortcuts (and open tabs) inside the old folder at the new one.
            foreach (ListViewItem x in list.Items)
            {
                string moved = Util.Rebase((string)x.Tag, oldPath, newPath);
                if (moved == null) continue;
                x.Tag = moved;
                var shortcut = (ShortcutItem)x;
                shortcut.Source = Util.Rebase(shortcut.Source, oldPath, newPath) ?? moved;
                for (int k = shortcut.Aliases.Count - 1; k >= 0; k--)
                {
                    string alias = Util.Rebase(shortcut.Aliases[k], oldPath, newPath) ?? shortcut.Aliases[k];
                    if (Util.SameFolder(alias, moved)) shortcut.Aliases.RemoveAt(k);
                    else shortcut.Aliases[k] = alias;
                }
                x.ToolTipText = moved;
            }
            it.Text = newName;
            ApplyWidth();
            ListChanged();
            main.FolderRenamed(oldPath, newPath);
            return true;
        }

        void ListChanged()
        {
            if (sortMode != 0) list.Sort();
            dirty = true;
            // A failed save is kept (the list on screen is the truth) and retried until it succeeds.
            if (!SaveList()) saveRetry.Start();
            ShowAvailability();
            main.StateChanged();
        }

        // Checks in the background (a missing network share can take a while to time out).
        public void CheckAvailability()
        {
            // One check at a time; a request that arrives meanwhile runs once the current one finishes.
            if (!IsHandleCreated) return; // results could not be delivered yet; OnShown checks again
            if (checking) { checkAgain = true; return; }
            checking = true;
            List<string> paths = new List<string>();
            foreach (ListViewItem it in list.Items) paths.Add((string)it.Tag);
            System.Threading.Thread th = new System.Threading.Thread(delegate()
            {
                List<string> missing = new List<string>();
                foreach (string p in paths)
                {
                    bool ok;
                    try { ok = Directory.Exists(p) || File.Exists(p); } catch { ok = false; }
                    if (!ok) missing.Add(p);
                }
                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        checking = false;
                        unavailable.Clear();
                        foreach (string p in missing) unavailable.Add(p);
                        ShowAvailability();
                        if (checkAgain) { checkAgain = false; CheckAvailability(); }
                    });
                }
                catch { checking = false; } // window not created yet: the check after startup will run again
            });
            th.IsBackground = true;
            th.Start();
        }

        void ShowAvailability()
        {
            List<string> names = new List<string>();
            foreach (ListViewItem it in list.Items)
            {
                string p = (string)it.Tag;
                bool missing = unavailable.Contains(p);
                it.ForeColor = missing ? Theme.TextDim : Theme.Text;
                it.ToolTipText = missing ? "Not available on this computer: " + p : p;
                if (missing) names.Add(it.Text);
            }
            if (saveError != null || (!loadedOk && notice.Visible))
            {
                if (saveError != null)
                {
                    notice.Text = "\u26A0  Shortcuts couldn't be saved (" + saveError + "); retrying. They're kept here meanwhile.";
                    notice.Visible = true;
                }
                if (main.Shortcuts != null) main.UpdateStatus();
                return;
            }
            notice.Visible = names.Count > 0;
            if (names.Count > 0)
                notice.Text = "\u26A0  " + names.Count + (names.Count == 1 ? " shortcut points to an item that isn't" : " shortcuts point to items that aren't") +
                    " available on this computer: " + string.Join(", ", names.ToArray());
            if (main.Shortcuts != null) main.UpdateStatus();
        }

        async void OpenShortcut(string path, int mode)
        {
            try
            {
                int kind = await System.Threading.Tasks.Task.Run(delegate { return File.Exists(path) ? 1 : Directory.Exists(path) ? 2 : 0; });
                if (IsDisposed || main.IsDisposed) return;
                if (kind == 1)
                {
                    if (mode == 0) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
                    else main.OpenFolder(Path.GetDirectoryName(path), mode);
                }
                else if (kind == 2) main.OpenFolder(path, mode);
                else MessageBox.Show(main, "Shortcut unavailable: " + path);
            }
            catch (Exception ex) { MessageBox.Show(main, ex.Message, "Open shortcut"); }
        }

        public void Add(string path, string label, bool save = true)
        {
            AddEntry(path, label, save, null);
        }

        void AddEntry(string path, string label, bool save, Dictionary<string, ShortcutItem> staged)
        {
            if (string.IsNullOrEmpty(path)) return;
            string source = path;
            if (!save) path = ResolveOnThisPC(source);
            string key = path.TrimEnd('\\') + "|" + label;
            ShortcutItem match;
            if (staged != null && staged.TryGetValue(key, out match))
            {
                if (!Util.SameFolder(match.Source, source) && !match.Aliases.Exists(a => Util.SameFolder(a, source)))
                    match.Aliases.Add(source);
                return;
            }
            if (staged == null) foreach (ShortcutItem x in list.Items)
            {
                if (Util.SameFolder(SharedPath(x), source) || x.Aliases.Exists(a => Util.SameFolder(a, source)) ||
                    (save && Util.SameFolder((string)x.Tag, path)))
                { x.Selected = true; x.EnsureVisible(); return; }
                // Fold identical labels at the same resolved path only on this PC.
                // Preserve both shared records when another shortcut is edited.
                if (!save && x.Text == label && Util.SameFolder((string)x.Tag, path))
                {
                    x.Aliases.Add(source);
                    return;
                }
            }
            if (string.IsNullOrEmpty(label)) label = Path.GetFileName(path.TrimEnd('\\'));
            if (string.IsNullOrEmpty(label)) label = path;
            label = label.Replace('|', '-');
            if (!icons.Images.ContainsKey(path) && iconsPending.Add(path)) QueueIcon(path);
            ListViewItem it = new ShortcutItem(label, path, source);
            if (staged != null) staged[key] = (ShortcutItem)it;
            it.Name = (nextSeq++).ToString("D9");
            it.Tag = path;
            it.ToolTipText = path;
            list.Items.Add(it);
            ApplyWidth();
            if (save) ListChanged();
        }

        // The list's item for the same folder: a menu opened before the list was reloaded holds an item that's
        // no longer in it. Null when the shortcut is gone.
        ListViewItem Current(ListViewItem it)
        {
            if (it == null || it.ListView != null) return it;
            foreach (ListViewItem x in list.Items) if (Util.SameFolder((string)x.Tag, (string)it.Tag)) return x;
            return null;
        }

        void Remove(ListViewItem it)
        {
            it = Current(it);
            if (it == null) return;
            if (((ShortcutItem)it).Aliases.Count > 0 && MessageBox.Show(main,
                "This shortcut combines multiple saved paths. Remove all of them from the shared list?",
                "Remove shortcut", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            list.Items.Remove(it);
            // Drop its cached icon (the image list keeps one per folder).
            if (icons.Images.ContainsKey((string)it.Tag))
            {
                icons.Images.RemoveByKey((string)it.Tag);
                if (largeIcons.Images.ContainsKey((string)it.Tag)) largeIcons.Images.RemoveByKey((string)it.Tag);
                RefreshItemIcons(); // the icons after it moved up one place
            }
            unavailable.Remove((string)it.Tag);
            ApplyWidth();
            ShowAvailability();
            ListChanged();
        }

        void MoveItem(ListViewItem it, int to)
        {
            it = Current(it);
            if (it == null) return;
            to = Math.Max(0, Math.Min(list.Items.Count - 1, to));
            if (it.Index == to || sortMode != 0) return;
            // Renumber the arranged positions and let the list re-sort (inserting would be re-sorted anyway).
            List<ListViewItem> order = Arranged();
            order.Remove(it);
            order.Insert(to, it);
            for (int k = 0; k < order.Count; k++) order[k].Name = k.ToString("D9");
            nextSeq = order.Count;
            list.Sort();
            ListChanged();
        }


        int dragFolders;   // folders in the current drag (from DragEnter)

        static List<string> DroppedFolders(IDataObject data)
        {
            List<string> result = new List<string>();
            string[] files = data.GetDataPresent(DataFormats.FileDrop) ? data.GetData(DataFormats.FileDrop) as string[] : null;
            if (files != null) foreach (string f in files) if (Directory.Exists(f) || File.Exists(f)) result.Add(f);
            return result;
        }

        void ListDragOver(object sender, DragEventArgs e)
        {
            if (dragFolders == 0) e.Effect = DragDropEffects.None;
            else if ((e.AllowedEffect & DragDropEffects.Link) != 0) e.Effect = DragDropEffects.Link;
            else if ((e.AllowedEffect & DragDropEffects.Copy) != 0) e.Effect = DragDropEffects.Copy;
            else e.Effect = DragDropEffects.None;
        }

        void ListDragDrop(object sender, DragEventArgs e)
        {
            // Adds shortcuts only. Nothing on disk is moved, copied or renamed from this pane.
            foreach (string f in DroppedFolders(e.Data)) Add(f, null);
        }

        void SharingMenu(ContextMenuStrip menu)
        {
            string root = AppPaths.ListRoot;
            string location = root == null ? "Local only" : Util.SameFolder(root, AppPaths.Personal) ?
                "OneDrive Personal" : Util.SameFolder(root, AppPaths.Work) ? "OneDrive Work" : "OneDrive";
            var group = new ToolStripMenuItem("Shared list  ·  " + location);
            group.DropDown.Renderer = menu.Renderer;
            var choices = group.DropDownItems;
            choices.Add("List location…", null, delegate {
                MessageBox.Show(main, ListFile + "\n\n" + (root == null ?
                    "This list is local. Check your OneDrive account and restart OrclFX." :
                    "Use the same OneDrive account on each PC. OrclFX reads the list at startup and watches for changes delivered by OneDrive."),
                    "Shortcuts  ·  " + location);
            });
            choices.Add("Reload from disk", null, delegate { LoadList(); }).Enabled = File.Exists(ListFile);
            choices.Add(new ToolStripSeparator());
            foreach (string id in new[] { "auto", "personal", "work" })
            {
                string choice = id;
                var button = new ToolStripMenuItem(choice == "auto" ? "Automatic (prefer personal)" :
                    choice == "personal" ? "OneDrive Personal" : "OneDrive Work");
                button.Checked = AppPaths.Account == choice;
                button.Enabled = choice == "auto" || (choice == "personal" ? AppPaths.Personal : AppPaths.Work) != null;
                button.Click += delegate {
                    try
                    {
                        AppPaths.SetAccount(choice);
                        MessageBox.Show(main, button.Text + " will be used after you restart OrclFX. Existing lists stay in their own accounts.", "Shared shortcuts");
                    }
                    catch (Exception ex) { MessageBox.Show(main, ex.Message, "Shared shortcuts"); }
                };
                choices.Add(button);
            }
            menu.Items.Add(group);
        }

        void ShowMenu(ListViewItem it, Point screen)
        {
            ContextMenuStrip m = main.NewMenu();
            if (it != null)
            {
                string path = (string)it.Tag;
                m.Items.Add("Open", null, delegate { OpenShortcut(path, 0); });
                bool isFile = !Util.IsNetworkPath(path) && File.Exists(path);
                m.Items.Add(isFile ? "Open containing folder in new tab" : "Open in new tab", null, delegate { OpenShortcut(path, 1); });
                m.Items.Add(isFile ? "Open containing folder in other pane" : "Open in other pane", null, delegate { OpenShortcut(path, 2); });
                m.Items.Add(new ToolStripSeparator());
                ToolStripMenuItem renameFolder = new ToolStripMenuItem("Rename folder", null, delegate { BeginRename(it, true); });
                renameFolder.ShortcutKeyDisplayString = "F2";
                if (!isFile && !Util.IsNetworkPath(path) && !unavailable.Contains(path)) m.Items.Add(renameFolder); else renameFolder.Dispose();
                m.Items.Add("Rename shortcut label only", null, delegate { BeginRename(it, false); });
                ToolStripItem left = m.Items.Add("Move earlier", null, delegate { MoveItem(it, it.Index - 1); });
                left.Enabled = it.Index > 0 && sortMode == 0;
                ToolStripItem right = m.Items.Add("Move later", null, delegate { MoveItem(it, it.Index + 1); });
                right.Enabled = it.Index < list.Items.Count - 1 && sortMode == 0;
                m.Items.Add("Remove", null, delegate { Remove(it); });
                m.Items.Add(new ToolStripSeparator());
            }
            ToolStripMenuItem view = new ToolStripMenuItem("View");
            ToolStripMenuItem auto = new ToolStripMenuItem("Automatic (rows at the sides, columns at the top or bottom)", null, delegate { SetView(-1); });
            auto.Checked = viewSetting < 0;
            view.DropDownItems.Add(auto);
            view.DropDownItems.Add(new ToolStripSeparator());
            for (int i = 0; i < ViewNames.Length; i++)
            {
                int v = i;
                ToolStripMenuItem vi = new ToolStripMenuItem(ViewNames[i], null, delegate { SetView(v); });
                vi.Checked = viewSetting == i;
                if (i == 0) vi.ShortcutKeyDisplayString = "Ctrl+mouse wheel";
                view.DropDownItems.Add(vi);
            }
            view.DropDown.Renderer = m.Renderer;
            m.Items.Add(view);
            ToolStripMenuItem position = new ToolStripMenuItem("Position");
            for (int i = 0; i < MainForm.ShortcutsDockNames.Length; i++)
            {
                int dock = i;
                ToolStripMenuItem pi = new ToolStripMenuItem(MainForm.ShortcutsDockNames[i], null, delegate { main.SetShortcutsDock(dock); });
                pi.Checked = main.ShortcutsDock == i;
                position.DropDownItems.Add(pi);
            }
            position.DropDown.Renderer = m.Renderer;
            m.Items.Add(position);
            ToolStripMenuItem width = new ToolStripMenuItem("Column width");
            width.Enabled = list.View == View.List;
            ToolStripMenuItem fit = new ToolStripMenuItem("Fit longest name", null, delegate { widthValue = 0; ApplyWidth(); main.StateChanged(); });
            fit.Checked = widthValue == 0;
            ToolStripMenuItem set = new ToolStripMenuItem(widthValue == 0 ? "Set width…" : "Set width… (now " + widthValue + (widthInChars ? " characters" : " px") + ")", null, delegate { AskWidth(); });
            set.Checked = widthValue != 0;
            width.DropDownItems.Add(fit);
            width.DropDownItems.Add(set);
            width.DropDown.Renderer = m.Renderer;
            m.Items.Add(width);
            SharingMenu(m);
            m.Items.Add(new ToolStripSeparator());
            BrowserTab t = main.ActivePane.ActiveTab;
            ToolStripItem add = m.Items.Add("Add current folder", null, delegate { if (t != null) Add(t.Address, t.Title); });
            // No disk check for network folders here: a slow or lost share would freeze the menu.
            add.Enabled = t != null && (Util.IsNetworkPath(t.Address) ? Path.IsPathRooted(t.Address) : Directory.Exists(t.Address));
            m.Show(screen);
        }
    }
}
