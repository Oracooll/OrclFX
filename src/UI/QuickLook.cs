// OrclFX: the Space Viewer (Space in a file list): a large view of the selected file, with a pane on its
// left holding thumbnails of every picture in the folder. Either pane can be turned off from the title bar (viewer only, or
// thumbnails only). Pictures can be zoomed (wheel, Up / Down, 1 = 100 %), moved, shown full screen (F, or middle
// click / double-click), turned without losing quality ([ and ]), deleted to the Recycle Bin (Del) and described (I).
// Left / Right step through the folder; Space or Esc closes. The OrclFX icon at the top left opens its settings
// (ViewerSettings). While it's open it gets those keys wherever the keyboard focus is in the app (MainForm.FilterMessage);
// in full screen the title bar comes over the top edge and Esc works over Windows' previews too (QuickLook.FullScreen).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace OrclFileExplorer
{
    partial class QuickLook : Form
    {
        // Remembered between uses (and in the settings file).
        public static bool ShowThumbs = true, ShowViewer = true, ShowInfo;
        public static int ThumbSize = 160, ThumbWidth = 360; // ThumbWidth in 96-dpi pixels

        readonly MainForm main;
        readonly BrowserTab tab;
        readonly ViewerBar bar;
        readonly Panel body = new Panel(), viewerHost = new Panel(), splitter = new Panel();
        readonly ImageView image = new ImageView();
        readonly PreviewPane preview = new PreviewPane();
        readonly ThumbGrid thumbs = new ThumbGrid();
        readonly System.Windows.Forms.Timer refocus = new System.Windows.Forms.Timer();
        readonly PictureLoader loader;
        List<string> files;            // the folder's files in the order shown
        string path;
        string onScreen;               // the file actually shown (path may still be loading): Del and turning act on it
        bool fullScreen;
        FormWindowState stateBefore;
        Rectangle boundsBefore;
        // Full screen shows the picture alone: the panes as set are kept for afterwards.
        bool ThumbsOn { get { return ShowThumbs && !fullScreen; } }
        bool ViewerOn { get { return ShowViewer || fullScreen; } }
        bool EnlargeNow { get { return ViewerSettings.Enlarge == 2 || ViewerSettings.Enlarge == 1 && fullScreen; } }
        // Full screen: the mouse pointer hides when it's still.
        readonly System.Windows.Forms.Timer pointerWatch = new System.Windows.Forms.Timer();
        readonly System.Windows.Forms.Timer clickWait = new System.Windows.Forms.Timer(); // a left click, until it's clear it isn't a double-click
        Point pointerAt;
        int pointerStill;
        bool pointerHidden;

        public QuickLook(MainForm main, BrowserTab tab, string path)
        {
            this.main = main;
            this.tab = tab;
            this.path = path;
            InitPlayback();
            Text = "Space Viewer";
            Icon = main.Icon;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Font = main.Font;
            Rectangle area = Screen.FromControl(main).WorkingArea;
            Size = new Size(area.Width * 4 / 5, area.Height * 5 / 6);
            Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
            MinimumSize = new Size(Native.Px(480), Native.Px(320));
            BackColor = Theme.Window;

            bar = new ViewerBar(this);
            image.Dock = preview.Dock = DockStyle.Fill;
            image.BackColor = ViewerSettings.BackColor;
            image.Font = Font;
            image.ShowInfo = ShowInfo;
            image.Enlarge = EnlargeNow;
            image.WheelStepped += delegate(int d) { Step(d); };
            image.Swiped += delegate(int d) { Program.Trace("quick look: swipe " + (d > 0 ? "left (next)" : "right (previous)")); Step(d); };
            image.Clicked += delegate(MouseButtons b)
            {
                // (The click that brought the viewer to the front only did that: ImageView doesn't report it.)
                if (b == MouseButtons.Middle) MiddleClick();
                else if (ViewerSettings.ClickSteps != ViewerSettings.ClickStepsOff && b == MouseButtons.Right) Step(ClickStep(false));
                else if (ViewerSettings.ClickSteps != ViewerSettings.ClickStepsOff && b == MouseButtons.Left)
                {
                    // A left click waits to see if a second one follows (a double-click does something else).
                    clickWait.Stop();
                    clickWait.Interval = SystemInformation.DoubleClickTime;
                    clickWait.Start();
                }
            };
            image.SecondPress += delegate { clickWait.Stop(); };
            clickWait.Tick += delegate { clickWait.Stop(); Step(ClickStep(true)); };
            image.DoubleClicked += delegate
            {
                clickWait.Stop(); // (its first click wasn't "previous")
                Program.Trace("quick look: double-click");
                if (ViewerSettings.FullScreenClicks) ToggleFullScreen();
                else image.ToggleActualSize(image.PointToClient(Cursor.Position));
            };
            FullScreenBarStart();
            pointerWatch.Interval = 250;
            pointerWatch.Tick += delegate { WatchPointer(); };
            // (Only for the picture really on screen: the next one may still be loading.)
            image.WantsFullSize += delegate { if (string.Equals(onScreen, this.path, StringComparison.OrdinalIgnoreCase)) loader.LoadFull(this.path, image.Original); };
            image.ZoomChanged += delegate { UpdateTitle(); };
            preview.Visible = false;
            viewerHost.Controls.Add(image);
            viewerHost.Controls.Add(preview);
            thumbs.BackColor = Theme.Window;
            thumbs.Font = Font;
            thumbs.ThumbSize = ThumbSize;
            thumbs.ItemClicked += delegate(string p) { TakeFocus(); Go(p); };
            thumbs.ThumbSizeChanged += delegate(int s) { ThumbSize = s; main.StateChanged(); };
            splitter.Width = TouchMode.Bar;
            TouchMode.AllowDrag(splitter);
            splitter.BackColor = Theme.Border;
            splitter.Cursor = Cursors.VSplit;
            int dragX = 0, startW = 0;
            splitter.MouseDown += delegate(object s, MouseEventArgs e) { dragX = Cursor.Position.X; startW = thumbs.Width; splitter.Capture = true; };
            splitter.MouseMove += delegate(object s, MouseEventArgs e)
            {
                if (!splitter.Capture) return;
                thumbs.Width = Math.Max(Native.Px(120), Math.Min(body.Width - Native.Px(200), startW + (Cursor.Position.X - dragX)));
            };
            splitter.MouseUp += delegate { splitter.Capture = false; ThumbWidth = (int)Math.Round(thumbs.Width * 96.0 / Native.Px(96)); main.StateChanged(); };
            body.Dock = DockStyle.Fill;
            body.Resize += delegate { FitThumbs(); };
            body.Controls.Add(viewerHost);
            body.Controls.Add(splitter);
            body.Controls.Add(thumbs);
            Controls.Add(body);
            Controls.Add(bar);
            preview.ApplyTheme();
            ApplyPanes();

            MethodInvoker darkFrame = delegate
            {
                int dark = Theme.Dark ? 1 : 0;
                Native.DwmSetWindowAttribute(Handle, 20, ref dark, 4);
                Native.SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020); // frame changed
            };
            HandleCreated += delegate { darkFrame(); };
            // (PictureLoader asks which screen the window is on, which makes the window's handle already.)
            loader = new PictureLoader(this);
            if (IsHandleCreated) darkFrame();
            // Windows' preview handlers (PDF, Office …) run in another process and may take the keyboard focus
            // when they load: take it back shortly after each file.
            refocus.Interval = 400;
            refocus.Tick += delegate { refocus.Stop(); TakeFocus(); };
            preview.Loaded += delegate { TakeFocus(); refocus.Stop(); refocus.Start(); };
            // (Not in FormClosing: closing the main window asks this one first, and may then be cancelled.)
            Shown += delegate
            {
                KeyHookStart();
                ShowFile(this.path);
                // The folder's list after the first picture is on screen (a big folder takes a moment).
                BeginInvoke((MethodInvoker)delegate
                {
                    if (IsDisposed) return;
                    files = tab.Created ? tab.FilePaths(50000) : new List<string>();
                    if (files.FindIndex(Same(this.path)) < 0) files.Insert(0, this.path);
                    thumbs.SetItems(files.FindAll(Pictures.IsImageFile), this.path);
                    UpdateTitle();
                    if (Pictures.IsPictureKind(this.path)) Preload();
                });
            };
        }

        static Predicate<string> Same(string p) { return delegate(string x) { return string.Equals(x, p, StringComparison.OrdinalIgnoreCase); }; }

        public string ShownPath { get { return path; } }

        // ---- panes

        void ApplyPanes()
        {
            if (!ShowThumbs && !ShowViewer) ShowViewer = true;
            body.SuspendLayout();
            thumbs.Visible = ThumbsOn;
            viewerHost.Visible = ViewerOn;
            splitter.Visible = ThumbsOn && ViewerOn;
            thumbs.Dock = ViewerOn ? DockStyle.Left : DockStyle.Fill;
            FitThumbs();
            splitter.Dock = DockStyle.Left;
            viewerHost.Dock = DockStyle.Fill;
            body.ResumeLayout(true);
            bar.ThumbsButton.Checked = ShowThumbs;
            bar.ViewerButton.Checked = ShowViewer;
            bar.InfoButton.Checked = ShowInfo;
        }

        // The thumbnail pane's saved width, but never so wide that the picture pane has no room (a width saved on a
        // bigger screen).
        void FitThumbs()
        {
            if (!ViewerOn || !ThumbsOn) return;
            int w = Math.Max(Native.Px(120), Math.Min(Native.Px(ThumbWidth), body.Width - Native.Px(200)));
            if (thumbs.Width != w) thumbs.Width = w;
        }

        public void TogglePane(bool thumbsPane)
        {
            if (fullScreen) return; // the picture alone until full screen is left
            if (thumbsPane) ShowThumbs = !ShowThumbs; else ShowViewer = !ShowViewer;
            // At least one pane stays: turning off the last one shows the other.
            if (!ShowThumbs && !ShowViewer) { if (thumbsPane) ShowViewer = true; else ShowThumbs = true; }
            ApplyPanes();
            if (ShowViewer) ShowFile(path);
            else { StopFrames(); EndSlides(); preview.Unload(); image.Clear(null); }
            UpdateTitle();
            main.StateChanged();
        }

        public void ToggleInfo()
        {
            ShowInfo = image.ShowInfo = !ShowInfo;
            bar.InfoButton.Checked = ShowInfo;
            image.Invalidate();
            main.StateChanged();
        }

        // ---- showing a file

        public void ShowFile(string p)
        {
            StopFrames();
            path = p;
            thumbs.Select(p);
            UpdateTitle();
            Program.Trace("quick look shows " + p);
            if (!ViewerOn) return;
            loader.DropFull(p);
            if (Pictures.IsPictureKind(p))
            {
                preview.Unload();
                preview.Visible = false;
                image.Visible = true;
                if (string.Equals(Path.GetExtension(p), ".gif", StringComparison.OrdinalIgnoreCase)) AnimateGif(p);
                Pictures.PictureData d = loader.CachedCopy(p);
                if (d != null) { image.SetImage(d.Bitmap, d.Original, d.Info); onScreen = p; }
                else loader.Load(p); // shown when it arrives (the previous picture stays until then)
                Preload();
            }
            else
            {
                image.Visible = false;
                image.Clear(null);
                preview.Visible = true;
                preview.Show(p);
                onScreen = p;
            }
        }

        // The neighbours are decoded in the background, so stepping to them is instant.
        void Preload()
        {
            int i = files == null ? -1 : files.FindIndex(Same(path));
            if (i < 0) return;
            List<string> next = new List<string>();
            for (int k = i + 1; k < files.Count && next.Count < 2; k++) if (Pictures.IsPictureKind(files[k])) next.Add(files[k]);
            for (int k = i - 1; k >= 0; k--) if (Pictures.IsPictureKind(files[k])) { next.Add(files[k]); break; }
            loader.Preload(next);
        }

        // d's bitmap is this window's own copy: used or disposed here.
        internal void Loaded(string p, Pictures.PictureData d, bool full)
        {
            if (IsDisposed || gif != null || p != path || !ViewerOn || !image.Visible) { PictureLoader.Dispose(d); return; }
            if (d == null)
            {
                if (full) return;
                // Not a picture this app can read after all: Windows' preview instead.
                image.Visible = false;
                preview.Visible = true;
                preview.Show(p);
                onScreen = p;
                return;
            }
            string size = d.Bitmap.Width + "x" + d.Bitmap.Height; // (before the bitmap goes to the view, which may let it go)
            if (full)
            {
                // Only onto the same picture's screen-sized copy (not one still on screen from before).
                if (!string.Equals(onScreen, p, StringComparison.OrdinalIgnoreCase) || d.Original != image.Original && d.Original != Size.Empty) { PictureLoader.Dispose(d); return; }
                image.SetFullSize(d.Bitmap, d.Half);
            }
            else
            {
                // The same picture again (asked for twice while going back and forth): kept as it is, zoom and all.
                if (string.Equals(onScreen, p, StringComparison.OrdinalIgnoreCase) && image.HasImage && image.Original == d.Original) { PictureLoader.Dispose(d); return; }
                image.SetImage(d.Bitmap, d.Original, d.Info);
                onScreen = p;
            }
            Program.Trace("quick look picture " + Path.GetFileName(p) + (full ? " (full size) " : " ") + size);
        }

        void UpdateTitle()
        {
            int i = files == null ? -1 : files.FindIndex(Same(path));
            string t = Path.GetFileName(path.TrimEnd('\\'));
            if (i >= 0) t += "   " + (i + 1) + " / " + files.Count;
            if (ViewerOn && image.Visible && image.HasImage) t += "   " + Math.Round(image.Zoom * 100) + " %";
            if (playing) t += paused ? "    Paused (S)" : "    Slideshow (S / Esc)";
            Text = t;
            bar.Invalidate();
        }

        // Goes to a file: shows it and selects it in the file list.
        void Go(string p)
        {
            if (p == null) { System.Media.SystemSounds.Beep.Play(); return; }
            // Only while the list still shows this file's folder (another folder may have a file of the same name).
            if (tab.Created && !tab.IsFindResults && Util.SameFolder(Path.GetDirectoryName(p), tab.Address))
            {
                bool mine = Form.ActiveForm == this;
                tab.SelectPath(p, 0x1 | 0x4 | 0x8 | 0x10);
                // Selecting in the list can pull the keyboard to the main window: the viewer keeps it.
                if (mine && Form.ActiveForm != this) Activate();
                if (mine) TakeFocus();
            }
            ShowFile(p);
        }

        public void Step(int d) { Step(d, false); }

        // page: Page Up / Page Down, which stop at the first or last item instead of beeping.
        void Step(int d, bool page)
        {
            if (!ViewerOn)
            {
                // Thumbnails only: the arrows move around the grid.
                Go(thumbs.Neighbour(Pictures.IsImageFile(path) ? path : null, d, page));
                return;
            }
            int i = files == null ? -1 : files.FindIndex(Same(path));
            int n = i + d;
            // After the last file the first, and before the first the last (when the settings say so).
            if (ViewerSettings.Wrap && !page && files != null && files.Count > 0 && i >= 0) n = ((n % files.Count) + files.Count) % files.Count;
            Go(files != null && n >= 0 && n < files.Count ? files[n] : null);
        }

        // ---- delete and turn

        // The file on screen, if it's the current one and a file (not a folder, not one still loading).
        string ActOn()
        {
            // With the viewer: the picture really on screen. Thumbnails only: the thumbnail that is selected.
            bool shown = ViewerOn ? onScreen != null && string.Equals(onScreen, path, StringComparison.OrdinalIgnoreCase)
                                    : string.Equals(thumbs.Selected, path, StringComparison.OrdinalIgnoreCase);
            if (!shown) { System.Media.SystemSounds.Beep.Play(); return null; }
            if (Directory.Exists(path) || !File.Exists(path)) { System.Media.SystemSounds.Beep.Play(); return null; }
            return path;
        }

        public void DeleteCurrent()
        {
            clickWait.Stop();
            if (playing) EndSlides();
            string gone = ActOn();
            if (gone == null) return;
            int i = files == null ? -1 : files.FindIndex(Same(gone));
            // A preview handler (here, and in the main window's preview pane) may hold the file open.
            preview.ReleaseFile();
            main.ReleasePreviewOf(gone);
            bool deleted;
            try { deleted = Native.ShellRecycle(Handle, gone) && !File.Exists(gone); }
            finally { main.ResumePreview(); }
            if (!deleted)
            {
                main.Notice("⚠ " + Path.GetFileName(gone) + " wasn't deleted.");
                ShowFile(gone); // shown again (its preview was closed for the delete)
                return;
            }
            main.Notice(Path.GetFileName(gone) + " was moved to the Recycle Bin.");
            Program.Trace("quick look deleted " + gone);
            loader.Forget(gone);
            thumbs.Remove(gone);
            if (i >= 0) files.RemoveAt(i);
            if (files == null || files.Count == 0) { Close(); return; }
            if (!ViewerOn)
            {
                // Thumbnails only: the next picture (or the one before, at the end).
                string next = null;
                for (int k = Math.Max(0, i); k < files.Count && next == null; k++) if (Pictures.IsImageFile(files[k])) next = files[k];
                for (int k = Math.Min(i, files.Count) - 1; k >= 0 && next == null; k--) if (Pictures.IsImageFile(files[k])) next = files[k];
                if (next == null) { Close(); return; }
                Go(next);
                return;
            }
            Go(files[Math.Min(Math.Max(0, i), files.Count - 1)]);
        }

        public void Turn(bool cw)
        {
            clickWait.Stop();
            if (ActOn() == null) return;
            if (!Pictures.IsPictureKind(path)) { System.Media.SystemSounds.Beep.Play(); return; }
            string problem = Rotation.Turn(path, cw);
            if (problem != null) { main.Notice("⚠ " + problem); Program.Trace("quick look turn: " + problem); return; }
            Program.Trace("quick look turned " + Path.GetFileName(path) + (cw ? " right" : " left"));
            loader.Forget(path);
            thumbs.Refresh(path);
            onScreen = null; // (the turned one is new: not "the same picture again", even when square)
            ShowFile(path);
        }

        // ---- full screen

        public void ToggleFullScreen()
        {
            if (fullScreen && ViewerSettings.ConfirmExit)
            {
                ShowPointer();
                if (MessageBox.Show(this, "Leave full screen?", "Space Viewer", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) { TakeFocus(); return; }
            }
            fullScreen = !fullScreen;
            if (fullScreen)
            {
                stateBefore = WindowState;
                boundsBefore = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                bar.Visible = false;
                WindowState = FormWindowState.Normal;
                FormBorderStyle = FormBorderStyle.None;
                Bounds = Screen.FromControl(this).Bounds;
            }
            else
            {
                FullScreenBar(false);
                FormBorderStyle = FormBorderStyle.Sizable;
                Bounds = boundsBefore;
                WindowState = stateBefore;
                bar.Visible = true;
            }
            // The picture alone, fitted to the screen's width or height; afterwards the panes as they were.
            ApplyPanes();
            image.Enlarge = EnlargeNow;
            if (fullScreen) { image.FitToWindow(); if (!ShowViewer) ShowFile(path); }
            else if (!ShowViewer) { preview.Unload(); image.Clear(null); }
            image.Invalidate();
            bar.FullButton.Checked = fullScreen;
            pointerStill = 0;
            pointerAt = Cursor.Position;
            if (fullScreen) pointerWatch.Start(); else { pointerWatch.Stop(); ShowPointer(); }
            if (fullScreen) FullScreenBar(true); // (over the top a moment, then when the pointer touches the top edge)
            UpdateTitle();
            TakeFocus();
        }

        public bool FullScreen { get { return fullScreen; } }

        // Where a click with the left (or right) button steps, as the settings say.
        static int ClickStep(bool left)
        {
            int forLeft = ViewerSettings.ClickSteps == ViewerSettings.ClickLeftNext ? 1 : -1;
            return left ? forLeft : -forLeft;
        }

        // Middle click on the picture: into full screen (when the settings say so), and out of it.
        void MiddleClick()
        {
            Program.Trace("quick look: middle click");
            if (fullScreen ? ViewerSettings.ExitMiddle : ViewerSettings.FullScreenClicks) ToggleFullScreen();
        }

        void WatchPointer()
        {
            if (!fullScreen || !ViewerSettings.HideCursor || Form.ActiveForm != this) { ShowPointer(); return; }
            Point p = Cursor.Position;
            if (p != pointerAt) { pointerAt = p; pointerStill = 0; ShowPointer(); return; }
            pointerStill += pointerWatch.Interval;
            if (pointerStill >= 2000 && !pointerHidden && image.Visible && image.ClientRectangle.Contains(image.PointToClient(p))) { Cursor.Hide(); pointerHidden = true; }
        }

        void ShowPointer()
        {
            if (!pointerHidden) return;
            Cursor.Show();
            pointerHidden = false;
        }

        // ---- settings

        public void OpenSettings()
        {
            ShowPointer();
            if (!ViewerSettings.ShowDialog(this, image.DrawingStatus)) { TakeFocus(); return; }
            image.BackColor = ViewerSettings.BackColor;
            image.Enlarge = EnlargeNow;
            image.SettingsChanged();
            UpdateTitle();
            main.StateChanged();
            Program.Trace("quick look settings changed");
            TakeFocus();
        }

        // Test hooks.
        internal void TestMiddleClick() { MiddleClick(); }
        internal void TestDoubleClick() { if (ViewerSettings.FullScreenClicks) ToggleFullScreen(); else image.ToggleActualSize(image.Centre); }
        internal void TestGlide() { image.TestGlide(delegate(string s) { Program.Trace("glide: " + s); }); }
        internal string TestState { get { return "full screen " + fullScreen + ", thumbnails " + thumbs.Visible + ", viewer " + viewerHost.Visible + ", zoom " + Math.Round(image.Zoom * 100) + " %" + (image.IsFit ? " (fit)" : ""); } }

        // ---- keys

        void TakeFocus()
        {
            if (IsDisposed || !Visible || Form.ActiveForm != this) return; // never from another app
            Native.SetFocus(Handle);
        }

        // A key pressed anywhere in the app while the viewer is open (target: the window it was sent to). True when
        // the viewer used it. Typing in the text preview's Search box is left alone.
        public bool HandleKey(Keys key, IntPtr target, bool repeat)
        {
            Program.Trace("quick look key " + key + (repeat ? " (held)" : ""));
            if ((Control.ModifierKeys & (Keys.Control | Keys.Alt)) != 0) return false;
            // Anything editable gets its keys (only the read-only text preview is the viewer's).
            TextBox box = Control.FromHandle(target) as TextBox;
            if (box != null ? !box.ReadOnly : target != IntPtr.Zero && Native.ClassName(target).IndexOf("Edit", StringComparison.OrdinalIgnoreCase) >= 0) return false;
            if (PlaybackKey(key, repeat)) return true;
            // A held key repeats: never for the ones that change files.
            if (repeat && (key == Keys.Delete || key == Keys.OemOpenBrackets || key == Keys.OemCloseBrackets || key == Keys.Space || key == Keys.Escape ||
                key == Keys.Enter || key == Keys.F || key == Keys.I || key == Keys.T || key == Keys.V)) return true;
            clickWait.Stop(); // (a click still waiting to step comes after nothing else)
            bool shift = (Control.ModifierKeys & Keys.Shift) != 0;
            Point centre = image.Centre;
            bool picture = ViewerOn && image.Visible && image.HasImage;
            float step = ViewerSettings.ZoomFactor;
            switch (key)
            {
                case Keys.Escape: if (fullScreen) ToggleFullScreen(); else Close(); return true;
                case Keys.Space: if (shift) return false; Close(); return true;
                case Keys.Right: Step(1); return true;
                case Keys.Left: Step(-1); return true;
                // Up / Down zoom at the centre of the picture (with thumbnails only, they move around the grid).
                case Keys.Down: if (!ViewerOn) Step(thumbs.Columns); else if (picture) image.ZoomBy(1 / step, centre); return true;
                case Keys.Up: if (!ViewerOn) Step(-thumbs.Columns); else if (picture) image.ZoomBy(step, centre); return true;
                case Keys.PageDown: if (ViewerOn) Step(1); else Step(thumbs.Columns * thumbs.VisibleRows, true); return true;
                case Keys.PageUp: if (ViewerOn) Step(-1); else Step(-thumbs.Columns * thumbs.VisibleRows, true); return true;
                case Keys.Home:
                case Keys.End:
                    {
                        IList<string> list = ViewerOn ? (IList<string>)files : thumbs.Items;
                        if (list != null && list.Count > 0) Go(list[key == Keys.Home ? 0 : list.Count - 1]);
                        return true;
                    }
                case Keys.Enter: case Keys.F: ToggleFullScreen(); return true;
                case Keys.I: ToggleInfo(); return true;
                case Keys.T: TogglePane(true); return true;
                case Keys.V: TogglePane(false); return true;
                case Keys.Delete: DeleteCurrent(); return true;
                case Keys.OemOpenBrackets: Turn(false); return true;
                case Keys.OemCloseBrackets: Turn(true); return true;
                case Keys.D1: case Keys.NumPad1: if (picture) image.ToggleActualSize(centre); return true;
                case Keys.D0: case Keys.NumPad0: if (picture) image.FitToWindow(); return true;
                case Keys.Oemplus: case Keys.Add: if (picture) image.ZoomBy(step, centre); return true;
                case Keys.OemMinus: case Keys.Subtract: if (picture) image.ZoomBy(1 / step, centre); return true;
            }
            return false;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            // Normally MainForm's message filter has handled these already; this is the fallback.
            if ((keyData & (Keys.Control | Keys.Alt)) == 0 && HandleKey(keyData & Keys.KeyCode, msg.HWnd, ((long)msg.LParam & 0x40000000) != 0)) return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ---- frame: our own title bar instead of Windows' caption (as in the main window)

        bool forwardingWheel;

        protected override void WndProc(ref Message m)
        {
            const int WM_NCCALCSIZE = 0x83, WM_NCHITTEST = 0x84, WM_MOUSEWHEEL = 0x20A;
            // With "scroll inactive windows" off, Windows sends the wheel to the window with the focus (this one):
            // passed on to the pane under the pointer.
            if (m.Msg == WM_MOUSEWHEEL && m.HWnd == Handle && !forwardingWheel)
            {
                int lp = unchecked((int)(long)m.LParam);
                Point pt = new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF));
                IntPtr under = IntPtr.Zero;
                if (image.Visible && image.RectangleToScreen(image.ClientRectangle).Contains(pt)) under = image.Handle;
                else if (thumbs.Visible && thumbs.RectangleToScreen(thumbs.ClientRectangle).Contains(pt)) under = thumbs.Handle;
                if (under != IntPtr.Zero)
                {
                    // (Guarded: a pane that doesn't use it passes it back up to this window.)
                    forwardingWheel = true;
                    try { Native.SendMessage(under, WM_MOUSEWHEEL, m.WParam, m.LParam); }
                    finally { forwardingWheel = false; }
                    m.Result = IntPtr.Zero;
                    return;
                }
            }
            if (m.Msg == WM_NCCALCSIZE && m.WParam != IntPtr.Zero && FormBorderStyle != FormBorderStyle.None)
            {
                RECT before = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                base.WndProc(ref m);
                RECT after = (RECT)Marshal.PtrToStructure(m.LParam, typeof(RECT));
                after.top = before.top + (WindowState == FormWindowState.Maximized ? Native.GetSystemMetrics(33) + Native.GetSystemMetrics(92) : 0);
                Marshal.StructureToPtr(after, m.LParam, false);
                return;
            }
            if (m.Msg == WM_NCHITTEST && FormBorderStyle != FormBorderStyle.None)
            {
                base.WndProc(ref m);
                if ((int)m.Result == 1)
                {
                    int lp = unchecked((int)(long)m.LParam);
                    Point p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                    int edge = Native.Px(6);
                    if (WindowState != FormWindowState.Maximized && p.Y < edge)
                        m.Result = (IntPtr)(p.X < edge * 2 ? 13 : p.X > ClientSize.Width - edge * 2 ? 14 : 12);
                    else if (bar.Visible && p.Y < bar.Bottom)
                        m.Result = (IntPtr)2; // HTCAPTION
                }
                return;
            }
            base.WndProc(ref m);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            base.OnFormClosed(e);
            pointerWatch.Stop();
            StopFrames(); frames.Dispose(); slides.Dispose();
            pointerWatch.Dispose();
            KeyHookStop();
            barWatch.Stop();
            barWatch.Dispose();
            clickWait.Stop();
            clickWait.Dispose();
            ShowPointer();
            refocus.Stop();
            loader.Quit();
            preview.Shutdown();
            refocus.Dispose();
            preview.Dispose();
            thumbs.Dispose();
            image.Dispose();
            main.QuickLookClosed(this);
        }

        // ---- the title bar

        class ViewerBar : Control
        {
            readonly QuickLook form;
            public readonly GlyphButton ThumbsButton, ViewerButton, InfoButton, FullButton;
            readonly ToolTip tip = TextStyle.NewTips();
            bool iconHot;

            // The OrclFX icon at the left: a button that opens the settings.
            Rectangle IconSpot { get { return new Rectangle(Native.Px(4), Native.Px(6), Native.Px(32), Height - Native.Px(10)); } }

            protected override void OnMouseMove(MouseEventArgs e)
            {
                base.OnMouseMove(e);
                bool hot = IconSpot.Contains(e.Location);
                if (hot != iconHot) { iconHot = hot; Invalidate(); }
                Cursor = hot ? Cursors.Hand : Cursors.Default;
            }

            protected override void OnMouseLeave(EventArgs e)
            {
                base.OnMouseLeave(e);
                if (iconHot) { iconHot = false; Invalidate(); }
            }

            protected override void OnMouseClick(MouseEventArgs e)
            {
                base.OnMouseClick(e);
                if (e.Button == MouseButtons.Left && IconSpot.Contains(e.Location)) { iconHot = false; Invalidate(); form.OpenSettings(); }
            }

            protected override void Dispose(bool disposing)
            {
                if (disposing) tip.Dispose();
                base.Dispose(disposing);
            }

            public ViewerBar(QuickLook f)
            {
                form = f;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                SetStyle(ControlStyles.Selectable, false);
                Dock = DockStyle.Top;
                Height = TouchMode.Hit(34);
                // Docked from the right in the order made: close first.
                GlyphButton close = Button("", "Close (Space or Esc)", 46);
                close.HoverBack = Color.FromArgb(196, 43, 28);
                close.HoverFore = Color.White;
                close.Click += delegate { form.Close(); };
                GlyphButton max = Button("", "Maximize", 46);
                max.Click += delegate { form.WindowState = form.WindowState == FormWindowState.Maximized ? FormWindowState.Normal : FormWindowState.Maximized; };
                form.Resize += delegate { max.Glyph = form.WindowState == FormWindowState.Maximized ? "" : ""; };
                GlyphButton min = Button("", "Minimize", 46);
                min.Click += delegate { form.WindowState = FormWindowState.Minimized; };
                Gap();
                FullButton = Button("", "Full screen (F or Enter; Esc to leave)", 36);
                FullButton.Click += delegate { form.ToggleFullScreen(); };
                GlyphButton del = Button("", "Move to the Recycle Bin (Del)", 36);
                del.Click += delegate { form.DeleteCurrent(); };
                GlyphButton right = Button("", "Turn right ( ] ) without losing quality", 36);
                right.Painter = delegate(Graphics g, Rectangle r, Color c) { DrawTurn(g, r, c, true); };
                right.Click += delegate { form.Turn(true); };
                GlyphButton left = Button("", "Turn left ( [ ) without losing quality", 36);
                left.Painter = delegate(Graphics g, Rectangle r, Color c) { DrawTurn(g, r, c, false); };
                left.Click += delegate { form.Turn(false); };
                InfoButton = Button("", "Picture details (I)", 36);
                InfoButton.Click += delegate { form.ToggleInfo(); };
                Gap();
                // (Made from the right: the thumbnail pane's button ends up at the left, as the pane does.)
                ViewerButton = Button("", "Viewer pane (V)", 36);
                ViewerButton.Painter = delegate(Graphics g, Rectangle r, Color c) { DrawPane(g, r, c, false); };
                ViewerButton.Click += delegate { form.TogglePane(false); };
                ThumbsButton = Button("", "Thumbnail pane (T). Ctrl+mouse wheel over it makes the thumbnails bigger or smaller", 36);
                ThumbsButton.Painter = delegate(Graphics g, Rectangle r, Color c) { DrawPane(g, r, c, true); };
                ThumbsButton.Click += delegate { form.TogglePane(true); };
                tip.SetToolTip(this, "Space Viewer settings");
                form.Activated += delegate { Invalidate(); };
                form.Deactivate += delegate { Invalidate(); };
            }

            GlyphButton Button(string glyph, string tip, int width)
            {
                GlyphButton b = new GlyphButton(glyph, tip, DockStyle.Right);
                b.Width = TouchMode.Hit(width);
                Controls.Add(b);
                b.BringToFront();
                return b;
            }

            void Gap()
            {
                Spacer p = new Spacer();
                p.Dock = DockStyle.Right;
                p.Width = Native.Px(14);
                Controls.Add(p);
                p.BringToFront();
            }

            class Spacer : Control
            {
                public Spacer() { SetStyle(ControlStyles.Selectable, false); }
                protected override void OnPaint(PaintEventArgs e)
                {
                    e.Graphics.Clear(Theme.Bar);
                    using (Pen p = new Pen(Theme.Border)) e.Graphics.DrawLine(p, 0, Height - 1, Width, Height - 1);
                }
                protected override void WndProc(ref Message m)
                {
                    if (m.Msg == 0x84) { m.Result = (IntPtr)(-1); return; } // part of the caption
                    base.WndProc(ref m);
                }
            }

            // Window pictograms: thumbnails = a column of small squares at the left; viewer = the rest filled.
            static void DrawPane(Graphics g, Rectangle r, Color c, bool thumbsPane)
            {
                using (Pen p = new Pen(c))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(150, c)))
                {
                    g.DrawRectangle(p, r.X, r.Y, r.Width - 1, r.Height - 1);
                    int col = r.Width * 6 / 16;
                    if (thumbsPane)
                    {
                        int s = Math.Max(2, (col - 3) / 2);
                        for (int y = r.Y + 2; y + s <= r.Bottom - 2; y += s + 1)
                        {
                            g.FillRectangle(b, r.X + 2, y, s, s);
                            g.FillRectangle(b, r.X + 3 + s, y, s, s);
                        }
                    }
                    else g.FillRectangle(b, r.X + col + 1, r.Y + 2, r.Width - col - 3, r.Height - 4);
                }
            }

            static void DrawTurn(Graphics g, Rectangle r, Color c, bool cw)
            {
                SmoothingMode old = g.SmoothingMode;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen p = new Pen(c, Math.Max(1.4f, Native.Px(1) * 1.4f)))
                {
                    RectangleF a = new RectangleF(r.X + r.Width / 2f - r.Height / 2f + 1, r.Y + 1, r.Height - 2, r.Height - 2);
                    float start = cw ? 160 : 20, sweep = cw ? 250 : -250;
                    g.DrawArc(p, a, start, sweep);
                    // The arrow head where the arc ends.
                    double ang = (start + sweep) * Math.PI / 180, tangent = ang + (cw ? Math.PI / 2 : -Math.PI / 2);
                    float ex = a.X + a.Width / 2 + (float)Math.Cos(ang) * a.Width / 2, ey = a.Y + a.Height / 2 + (float)Math.Sin(ang) * a.Height / 2;
                    float h = Native.Px(4);
                    for (int s = -1; s <= 1; s += 2)
                    {
                        double back = tangent + Math.PI + s * 0.6;
                        g.DrawLine(p, ex, ey, ex + (float)Math.Cos(back) * h, ey + (float)Math.Sin(back) * h);
                    }
                }
                g.SmoothingMode = old;
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.Clear(Theme.Bar);
                if (iconHot) using (SolidBrush hb = new SolidBrush(Theme.Hover)) g.FillRectangle(hb, IconSpot);
                int s = Native.Px(16), x = Native.Px(12);
                if (form.Icon != null) g.DrawIcon(form.Icon, new Rectangle(x, (Height - s) / 2, s, s));
                int right = Width;
                foreach (Control c in Controls) if (c.Visible) right = Math.Min(right, c.Left);
                TextRenderer.DrawText(g, form.Text, Font, new Rectangle(x + s + Native.Px(10), 0, Math.Max(0, right - x - s - Native.Px(20)), Height),
                    Form.ActiveForm == form ? Theme.Text : Theme.TextDim, TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                using (Pen p = new Pen(Theme.Border)) g.DrawLine(p, 0, Height - 1, Width, Height - 1);
            }

            protected override void WndProc(ref Message m)
            {
                if (m.Msg == 0x84)
                {
                    // The icon is a button (HTCLIENT); the rest is HTTRANSPARENT: the form treats it as its caption.
                    int lp = unchecked((int)(long)m.LParam);
                    Point p = PointToClient(new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)));
                    m.Result = (IntPtr)(IconSpot.Contains(p) ? 1 : -1);
                    return;
                }
                base.WndProc(ref m);
            }
        }
    }

    // Decodes pictures for the Space Viewer in the background: the one asked for first, then its neighbours. A few
    // screen-sized pictures are kept; the full-size one is made only when zooming in past it.
    class PictureLoader
    {
        readonly QuickLook owner;
        readonly object gate = new object();
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        readonly Dictionary<string, Pictures.PictureData> cache = new Dictionary<string, Pictures.PictureData>(StringComparer.OrdinalIgnoreCase);
        readonly List<string> order = new List<string>();  // oldest first
        string want, full;
        Size fullOriginal;
        int epoch;   // bumped by Forget: a decode that started before it is out of date
        List<string> preload = new List<string>();
        volatile bool quit;
        readonly Size screenBox;

        public PictureLoader(QuickLook owner)
        {
            this.owner = owner;
            Rectangle s = Screen.FromControl(owner).Bounds;
            screenBox = new Size(Math.Max(s.Width, s.Height), Math.Max(s.Width, s.Height));
            Thread thread = new Thread(Run);
            thread.IsBackground = true;
            thread.Start();
        }

        // A copy of a kept picture for the window (the kept one may be dropped by this thread at any time).
        public Pictures.PictureData CachedCopy(string p)
        {
            lock (gate)
            {
                Pictures.PictureData d;
                if (!cache.TryGetValue(p, out d)) return null;
                order.Remove(p); // just used: kept longest
                order.Add(p);
                return CopyOf(d);
            }
        }

        static Pictures.PictureData CopyOf(Pictures.PictureData d)
        {
            Pictures.PictureData c = new Pictures.PictureData();
            c.Bitmap = Copy(d.Bitmap);
            c.Original = d.Original;
            c.Info = d.Info;
            return c;
        }


        // A copy in the fast premultiplied format (new Bitmap(b) would make it plain ARGB).
        // (Copied as memory, not drawn: drawing would hold GDI+'s lock, and with it the windows' drawing.)
        static Bitmap Copy(Bitmap b)
        {
            const System.Drawing.Imaging.PixelFormat pf = System.Drawing.Imaging.PixelFormat.Format32bppPArgb;
            Rectangle all = new Rectangle(0, 0, b.Width, b.Height);
            Bitmap c = new Bitmap(b.Width, b.Height, pf);
            try
            {
                System.Drawing.Imaging.BitmapData from = b.LockBits(all, System.Drawing.Imaging.ImageLockMode.ReadOnly, pf);
                try
                {
                    System.Drawing.Imaging.BitmapData to = c.LockBits(all, System.Drawing.Imaging.ImageLockMode.WriteOnly, pf);
                    try
                    {
                        if (from.Stride == to.Stride) Native.CopyMemory(to.Scan0, from.Scan0, (UIntPtr)((long)from.Stride * b.Height));
                        else for (int y = 0; y < b.Height; y++) Native.CopyMemory(to.Scan0 + y * to.Stride, from.Scan0 + y * from.Stride, (UIntPtr)(b.Width * 4));
                    }
                    finally { c.UnlockBits(to); }
                }
                finally { b.UnlockBits(from); }
                return c;
            }
            catch { c.Dispose(); throw; }
        }

        public void Load(string p) { lock (gate) { want = p; full = null; } wake.Set(); }
        public void LoadFull(string p, Size original) { lock (gate) { full = p; fullOriginal = original; } wake.Set(); }
        // Another picture is shown: a full-size one still waiting for the one before isn't made.
        public void DropFull(string unless) { lock (gate) if (full != null && !string.Equals(full, unless, StringComparison.OrdinalIgnoreCase)) full = null; }
        public void Preload(List<string> ps) { lock (gate) preload = ps; wake.Set(); }
        public void Quit() { quit = true; wake.Set(); }

        public void Forget(string p)
        {
            lock (gate)
            {
                Pictures.PictureData d;
                if (cache.TryGetValue(p, out d)) { d.Bitmap.Dispose(); cache.Remove(p); order.Remove(p); }
                epoch++;
            }
        }

        void Run()
        {
            try { Work(); }
            finally
            {
                WicDecode.EndThread();
                lock (gate)
                {
                    foreach (Pictures.PictureData d in cache.Values) d.Bitmap.Dispose();
                    cache.Clear();
                    order.Clear();
                }
            }
        }

        void Work()
        {
            while (!quit)
            {
                wake.WaitOne();
                while (!quit)
                {
                    string p;
                    bool isFull = false;
                    int started;
                    Size original;
                    lock (gate)
                    {
                        started = epoch;
                        original = fullOriginal;
                        if (want != null) { p = want; want = null; }
                        else if (full != null) { p = full; full = null; isFull = true; }
                        else
                        {
                            p = null;
                            while (preload.Count > 0 && p == null) { string x = preload[0]; preload.RemoveAt(0); if (!cache.ContainsKey(x)) p = x; }
                            if (p == null) break;
                        }
                    }
                    Pictures.PictureData d = null;
                    try
                    {
                        if (isFull)
                        {
                            // Up to about 60 megapixels: bigger pictures are shown a little below 100 %.
                            Size o = original;
                            double k = Math.Min(1.0, Math.Sqrt(60e6 / Math.Max(1.0, (double)o.Width * o.Height)));
                            // Half of it too when that's still well above the screen-sized copy.
                            Size fullBox = new Size((int)(o.Width * k), (int)(o.Height * k));
                            double ks = Math.Min(1.0, Math.Min((double)screenBox.Width / Math.Max(1, o.Width), (double)screenBox.Height / Math.Max(1, o.Height)));
                            Size halfBox = fullBox.Width / 2 > o.Width * ks * 1.2 ? new Size(fullBox.Width / 2, fullBox.Height / 2) : Size.Empty;
                            DateTime t0 = DateTime.UtcNow;
                            d = Pictures.LoadEx(p, fullBox, false, halfBox);
                            Program.Trace("picture loader: full size in " + (DateTime.UtcNow - t0).TotalMilliseconds.ToString("0") + " ms" + (d != null && d.Half != null ? " (and half)" : ""));
                            lock (gate) if (d != null && epoch != started) { d.Bitmap.Dispose(); if (d.Half != null) d.Half.Dispose(); continue; } // turned meanwhile
                        }
                        else
                        {
                            d = CachedCopy(p);
                            if (d == null)
                            {
                                Pictures.PictureData made = Pictures.LoadEx(p, screenBox, true);
                                if (made != null)
                                    lock (gate)
                                    {
                                        if (epoch != started) { made.Bitmap.Dispose(); continue; } // the file changed meanwhile
                                        d = CopyOf(made);
                                        Keep(p, made);
                                    }
                            }
                        }
                    }
                    catch { d = null; }
                    // d is a copy the window owns from here on.
                    if (quit) { Dispose(d); return; }
                    Pictures.PictureData result = d;
                    bool f = isFull;
                    try { owner.BeginInvoke((MethodInvoker)delegate { owner.Loaded(p, result, f); }); }
                    catch { Dispose(result); return; }
                }
            }
        }

        internal static void Dispose(Pictures.PictureData d)
        {
            if (d == null) return;
            d.Bitmap.Dispose();
            if (d.Half != null) d.Half.Dispose();
        }

        void Keep(string p, Pictures.PictureData d)
        {
            lock (gate)
            {
                cache[p] = d;
                order.Remove(p);
                order.Add(p);
                while (order.Count > 5)
                {
                    Pictures.PictureData old;
                    if (cache.TryGetValue(order[0], out old)) { old.Bitmap.Dispose(); cache.Remove(order[0]); }
                    order.RemoveAt(0);
                }
            }
        }
    }
}
