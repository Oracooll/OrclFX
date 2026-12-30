using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace OrclFileExplorer
{
    partial class ShortcutsPane
    {
        // Keep the shared identity separate from the path opened on this machine.
        sealed class ShortcutItem : ListViewItem
        {
            public string Source;
            public readonly List<string> Aliases = new List<string>();
            public ShortcutItem(string label, string path, string source) : base(label, path) { Source = source; }
        }

        static string SharedPath(ListViewItem item) { return ((ShortcutItem)item).Source; }
        readonly GlyphButton cloudButton = new GlyphButton("\uE753", "Choose OneDrive for missing shortcuts", DockStyle.Right);
        readonly List<string> roots = new List<string>();
        readonly string cloudFile = AppPaths.StateFile + ".shortcut-root";
        string selectedRoot;

        void AddRoot(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path) || Util.IsNetworkPath(path)) return;
            foreach (string known in roots) if (Util.SameFolder(known, path)) return;
            roots.Add(path);
        }

        void DiscoverRoots()
        {
            roots.Clear();
            AddRoot(AppPaths.Personal);
            AddRoot(AppPaths.Work);
            AddRoot(Environment.GetEnvironmentVariable("OneDrive"));
            try
            {
                using (RegistryKey accounts = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\OneDrive\Accounts"))
                {
                    if (accounts != null)
                        foreach (string name in accounts.GetSubKeyNames())
                        {
                            if (name != "Personal" && !name.StartsWith("Business", StringComparison.OrdinalIgnoreCase)) continue;
                            using (RegistryKey account = accounts.OpenSubKey(name))
                                if (account != null) AddRoot(account.GetValue("UserFolder") as string);
                        }
                }
            }
            catch (Exception ex) { Program.Trace("OneDrive accounts: " + ex.Message); }
            roots.Sort(delegate(string a, string b) { return b.Length.CompareTo(a.Length); });
        }

        void InitCloudButton()
        {
            DiscoverRoots();
            try
            {
                if (File.Exists(cloudFile))
                {
                    string saved = File.ReadAllText(cloudFile).Trim();
                    selectedRoot = roots.Find(delegate(string r) { return Util.SameFolder(r, saved); });
                }
            }
            catch (Exception ex) { Program.Trace("Shortcut root: " + ex.Message); }
            cloudButton.AccessibleName = "Choose OneDrive for shortcuts";
            cloudButton.Width = TouchMode.Hit(32);
            cloudButton.Click += delegate { ShowCloudMenu(); };
            headerBar.Controls.Add(cloudButton);
            CloudTip();
        }

        void CloudTip()
        {
            cloudButton.Checked = selectedRoot != null;
            cloudButton.SetTip("OneDrive for missing shortcuts on this PC\n" + (selectedRoot ?? "Use saved paths"));
        }

        static bool ExistsHere(string path) { return Directory.Exists(path) || File.Exists(path); }

        internal static string LocalTarget(string path, string target, IEnumerable<string> sources, Func<string,bool> exists)
        {
            if (string.IsNullOrEmpty(target) || string.IsNullOrEmpty(path)) return path;
            foreach (string source in WithTokens(sources))
            {
                string mapped = Util.Rebase(path, source, target);
                if (mapped == null) continue;
                if (Util.SameFolder(mapped, path) || exists(path)) return path;
                try
                {
                    if (Util.Rebase(Path.GetFullPath(mapped), target, target) == null) return path;
                    return exists(mapped) ? mapped : path;
                }
                catch (ArgumentException) { return path; }
                catch (IOException) { return path; }
                catch (NotSupportedException) { return path; }
            }
            return path;
        }

        static IEnumerable<string> WithTokens(IEnumerable<string> roots)
        {
            foreach (string r in roots) yield return r;
            yield return "%OneDriveCommercial%";
            yield return "%OneDriveConsumer%";
            yield return "%OneDrive%";
        }

        string ResolveOnThisPC(string path)
        {
            return LocalTarget(path, selectedRoot, roots, ExistsHere);
        }

        void ChooseCloud(string root)
        {
            if (editingItem != null || !FlushPending()) { main.Notice("Finish editing or saving shortcuts first."); return; }
            try { Util.WriteAllTextAtomic(cloudFile, root ?? "default"); }
            catch (Exception ex) { MessageBox.Show(main, ex.Message, "OneDrive shortcuts"); return; }
            selectedRoot = root;
            CloudTip();
            if (File.Exists(ListFile)) LoadList();
            else SetEntries(baseEntries);
            int found = 0;
            foreach (ShortcutItem item in list.Items)
            {
                if (!Util.SameFolder(item.Source, (string)item.Tag)) found++;
                foreach (string alias in item.Aliases) if (!Util.SameFolder(alias, (string)item.Tag)) found++;
            }
            main.Notice(root == null ? "Shortcuts use saved paths." : found + " shortcuts resolved on this PC using " + root);
        }

        void ShowCloudMenu()
        {
            DiscoverRoots();
            ContextMenuStrip menu = main.NewMenu();
            menu.Items.Add("Missing shortcuts on this PC").Enabled = false;
            var reset = new ToolStripMenuItem("Use saved paths", null, delegate { ChooseCloud(null); });
            reset.Checked = selectedRoot == null;
            menu.Items.Add(reset);
            foreach (string path in roots)
            {
                string root = path;
                string type = Util.SameFolder(root, AppPaths.Personal) ? "Personal" :
                    Util.SameFolder(root, AppPaths.Work) || roots.Count > 1 ? "Work" : "OneDrive";
                var item = new ToolStripMenuItem(type + "   " + root.Replace("&", "&&"), null, delegate { ChooseCloud(root); });
                item.Checked = Util.SameFolder(selectedRoot, root);
                item.Enabled = Directory.Exists(root);
                menu.Items.Add(item);
                if (item.Enabled && baseEntries.Count != 0)
                    CountMatches(item, root, new List<string>(roots), baseEntries);
            }
            if (roots.Count == 0) menu.Items.Add("No local OneDrive accounts found").Enabled = false;
            menu.Items.Add(new ToolStripSeparator());
            SharingMenu(menu);
            menu.Show(cloudButton, new Point(0, cloudButton.Height));
        }

        static async void CountMatches(ToolStripMenuItem item, string target, List<string> roots,
            List<KeyValuePair<string,string>> entries)
        {
            int count = await System.Threading.Tasks.Task.Run(delegate {
                int n = 0;
                foreach (var s in entries)
                    if (!Util.SameFolder(s.Value, LocalTarget(s.Value, target, roots, ExistsHere))) n++;
                return n;
            });
            if (!item.IsDisposed && item.Owner != null) item.ShortcutKeyDisplayString = count + " found";
        }
    }
}
