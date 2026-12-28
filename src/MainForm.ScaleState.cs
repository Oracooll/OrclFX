using System;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Collections.Generic;

namespace OrclFileExplorer
{
    partial class MainForm
    {
        bool savingScale;

        void SaveScaleSelection(StringBuilder output)
        {
            BrowserTab tab = ActivePane.ActiveTab;
            if (tab == null || !tab.Created || tab.IsFindResults || string.IsNullOrEmpty(tab.Folder) ||
                Util.IsNetworkPath(tab.Folder) || !Path.IsPathRooted(tab.Folder)) return;
            foreach (string file in tab.SelectedPaths(2000))
                output.AppendLine("restoreitem=" + file);
        }

        void RestoreAfterScale()
        {
            if (earlyLines == null || Array.IndexOf(Environment.GetCommandLineArgs(), "--restart") < 0) return;
            Queue<string> files = new Queue<string>();
            foreach (string line in earlyLines)
                if (line.StartsWith("restoreitem=", StringComparison.Ordinal) && files.Count < 2000)
                    files.Enqueue(line.Substring(12));
            if (files.Count == 0) return;
            int attempts = 0, last = LastInputTick;
            bool first = true;
            Timer retry = new Timer { Interval = 180 };
            Disposed += delegate { retry.Dispose(); };
            retry.Tick += delegate {
                if (last != LastInputTick || ++attempts > 100) { retry.Dispose(); return; }
                BrowserTab t = ActivePane.ActiveTab;
                if (t == null || !t.Created || t.IsFindResults || string.IsNullOrEmpty(t.Folder)) return;
                for (int i = 0; i < 50 && files.Count > 0; i++)
                {
                    string p = files.Peek();
                    try
                    {
                        if (Util.IsNetworkPath(p) || !Path.IsPathRooted(p)) { files.Dequeue(); continue; }
                        if (!Util.SameFolder(Path.GetDirectoryName(p), t.Folder))
                        { if (attempts < 12) return; files.Dequeue(); continue; }
                        if (File.Exists(p) || Directory.Exists(p))
                        {
                            if (t.SelectPath(p, first ? 0x1Du : 1u)) first = false;
                            else if (attempts < 25) return;
                        }
                    }
                    catch (ArgumentException) { }
                    files.Dequeue();
                }
                if (files.Count == 0) retry.Dispose();
            };
            retry.Start();
        }

        internal static int LogicalThumbnail(int px, int percent)
        {
            return px == 256 ? 256 : (int)Math.Round(px * 100.0 / percent);
        }
        internal static int ThumbnailPixels(int size, int percent)
        {
            return Math.Min(256, Math.Max(32, (int)Math.Round(size * percent / 100.0)));
        }
        void ApplyThumbnailScale(BrowserTab t)
        {
            int mode, size;
            if (t == null || !t.Created || !t.GetViewMode(out mode, out size) || mode != 1) return;
            if (scaleIcons && (size == ThumbnailPixels(48, TextStyle.Scale) || size == ThumbnailPixels(96, TextStyle.Scale)
                || size == ThumbnailPixels(256, TextStyle.Scale))) return;
            int logical = scaleIcons ? size : LogicalThumbnail(size, TextStyle.Scale);
            ApplyView(t, 1, logical <= 64 ? 48 : logical <= 160 ? 96 : 256);
        }
        void ApplyView(BrowserTab tab, int mode, int size)
        {
            if (!scaleIcons || mode != 1) { tab.SetViewMode(mode, size); return; }
            int before, previous, after, actual;
            if (!tab.GetViewMode(out before, out previous)) return;
            int target = ThumbnailPixels(size, TextStyle.Scale);
            if (before == mode && previous == target) return;
            tab.SetViewMode(mode, target);
            if (!tab.GetViewMode(out after, out actual) || after != mode || actual != target)
            {
                tab.SetViewMode(before, previous);
                Notice("Windows did not accept the requested thumbnail size.");
            }
        }
    }
}
