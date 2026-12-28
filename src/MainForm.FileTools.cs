using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace OrclFileExplorer
{
    partial class MainForm
    {
        readonly List<ToolRename> renameJournal = new List<ToolRename>();

        public void AddFileTools(ToolStripItemCollection items)
        {
            var menu = new ToolStripMenuItem("File tools");
            menu.DropDown.Renderer = new MenuRenderer();
            items.Add(menu);
            menu.DropDownItems.Add("Quick filter…", null, delegate { ToolFind(true); });
            menu.DropDownItems.Add("Advanced && saved searches…", null, delegate { ToolFind(false); });
            menu.DropDownItems.Add("Check SHA-256…", null, delegate { ToolInspect(false); });
            menu.DropDownItems.Add("Find duplicates…", null, delegate { ToolInspect(true); });
            menu.DropDownItems.Add("Batch rename files…", null, delegate { ToolBatch(false); });
            menu.DropDownItems.Add("Undo last batch rename…", null, delegate { ToolBatch(true); }).Enabled = renameJournal.Count > 0;
            menu.DropDownItems.Add("Compare folders / one-way sync…", null, delegate { ToolCompare(); });
        }

        string ToolFolder()
        {
            var root = FindRootFor(ActivePane.ActiveTab);
            if (root == null) Notice("Open a folder first.");
            return root;
        }

        void ToolFind(bool quick)
        {
            string root = ToolFolder();
            if (root == null) return;
            using (var d = new FileToolsDialog(this, quick ? "Quick filter   ·   Esc to return" : "Advanced search",
                "Name", "Size", "Modified", "Location"))
            {
                var folder = d.Field("Folder", root, 425);
                folder.ReadOnly = quick;
                var mask = d.Field("Name or mask", "", 225);
                TextBox lo = null, hi = null, from = null, to = null;
                CheckBox deep = null;
                ComboBox names = null;
                Func<ToolQuery> criteria = delegate
                {
                    return quick ? new ToolQuery { Mask = mask.Text } :
                        new ToolQuery { Name = names.Text, Mask = mask.Text, Minimum = lo.Text, Maximum = hi.Text,
                            From = from.Text, To = to.Text, Deep = deep.Checked };
                };
                int revision = 0;
                mask.TextChanged += delegate { revision++; };
                Action run = delegate
                {
                    int started = revision;
                    ToolQuery q = criteria();
                    string path = folder.Text;
                    var match = q.Compile();
                    d.Grid.Items.Clear();
                    d.Run(job =>
                    {
                        var rows = new List<ListViewItem>();
                        int errors = 0;
                        foreach (var f in job.Walk(path, q.Deep, (s, msg) => errors++))
                        {
                            if (!match(f)) continue;
                            rows.Add(FileToolsDialog.Row(f.FullName, f.Name, f is FileInfo ? Util.FormatBytes(((FileInfo)f).Length) : "Folder",
                                f.LastWriteTime.ToString("g"), Path.GetDirectoryName(f.FullName)));
                            if (rows.Count == ToolJob.Limit) break;
                        }
                        return Tuple.Create(rows, errors);
                    }, r =>
                    {
                        if (started == revision) d.Display(r.Item1, r.Item1.Count + (r.Item1.Count == ToolJob.Limit ? " (limit)" : "") +
                            " results, " + r.Item2 + " inaccessible folders. Double-click to open the folder in a new tab.");
                    }, quick);
                };
                if (quick)
                {
                    d.Live(mask, run);
                    d.Shown += delegate { mask.Focus(); d.Try(run); };
                }
                else
                {
                    lo = d.Field("Min bytes", "", 95);
                    hi = d.Field("Max bytes", "", 95);
                    from = d.Field("From yyyy-MM-dd", "", 112);
                    to = d.Field("To yyyy-MM-dd", "", 112);
                    deep = d.Check("Subfolders", true);
                    names = new ComboBox { Width = Native.Px(190), AccessibleName = "Saved searches" };
                    d.Inputs.Controls.Add(new Label { AutoSize = true, Text = "Saved searches" });
                    d.Inputs.Controls.Add(names);
                    string store = Path.Combine(Path.GetDirectoryName(StateFile), "file-searches.json");
                    Action load = delegate
                    {
                        names.Items.Clear();
                        names.DisplayMember = "Name";
                        foreach (ToolQuery q in ToolQuery.Read(store)) names.Items.Add(q);
                    };
                    d.Try(load);
                    names.SelectionChangeCommitted += delegate
                    {
                        var q = names.SelectedItem as ToolQuery;
                        if (q == null) return;
                        mask.Text = q.Mask; lo.Text = q.Minimum; hi.Text = q.Maximum; from.Text = q.From; to.Text = q.To; deep.Checked = q.Deep;
                    };
                    d.AcceptButton = d.ActionButton("Search", run);
                    d.ActionButton("Save search", delegate
                    {
                        ToolQuery q = criteria();
                        if (names.Items.Cast<ToolQuery>().Any(v => string.Equals(v.Name, q.Name.Trim(), StringComparison.OrdinalIgnoreCase))
                            && !d.Confirm("Replace the saved search?")) return;
                        q.Save(store);
                        load();
                        names.Text = q.Name;
                        d.Note("Saved. Select a search and click Search to run it here.");
                    });
                }
                string open = null;
                d.Grid.DoubleClick += delegate
                {
                    if (d.Grid.SelectedItems.Count != 1) return;
                    string path = (string)d.Grid.SelectedItems[0].Tag;
                    open = Directory.Exists(path) ? path : Path.GetDirectoryName(path);
                    d.Close();
                };
                d.ShowDialog(this);
                if (open != null) ActivePane.AddTab(open, false, true);
            }
        }

        void ToolInspect(bool duplicates)
        {
            string root = ToolFolder();
            if (root == null) return;
            var files = ActivePane.ActiveTab.SelectedPaths(2);
            if (!duplicates && files.Count != 1) { Notice("Select one local file."); return; }
            using (var d = new FileToolsDialog(this, duplicates ? "Duplicate files" : "SHA-256",
                duplicates ? new[] { "Original", "Identical file or issue" } : new[] { "File", "SHA-256" }))
            {
                if (duplicates)
                {
                    d.Field("Folder", root, 650).ReadOnly = true;
                    d.Shown += delegate
                    {
                        d.Run(job =>
                        {
                            var rows = new List<ListViewItem>();
                            Action<string,string> add = (a,b) =>
                            {
                                if (rows.Count >= ToolJob.Limit) throw new InvalidOperationException("Too many results. Choose a smaller folder.");
                                rows.Add(FileToolsDialog.Row(null, a, b));
                            };
                            ToolHash.Duplicates(root, job, add, (path, error) => add(path, "Skipped: " + error));
                            return rows;
                        }, rows => d.Display(rows, rows.Count + " rows including issues. Online-only files and links are excluded. Ctrl+C copies selected rows."));
                    };
                }
                else
                {
                    string path = files[0];
                    d.Field("File", path, 645).ReadOnly = true;
                    var expected = d.Field("Expected (optional)", "", 655);
                    var actual = d.Field("SHA-256", "", 730);
                    actual.ReadOnly = true;
                    Action compare = delegate
                    {
                        string s = expected.Text.Trim();
                        d.Note(actual.Text == "" ? "" : s == "" ? "Paste the expected SHA-256 to compare." :
                            s.Equals(actual.Text, StringComparison.OrdinalIgnoreCase) ? "Match" : "Does not match");
                    };
                    expected.TextChanged += delegate { compare(); };
                    d.Shown += delegate
                    {
                        d.Run(job => ToolHash.Digest(path, job), hash =>
                        {
                            actual.Text = hash;
                            compare();
                            d.Grid.Items.Add(FileToolsDialog.Row(null, Path.GetFileName(path), hash));
                        }, true);
                    };
                }
                d.ShowDialog(this);
            }
        }

        void ToolBatch(bool undo)
        {
            if (!undo && ActivePane.ActiveTab == null) return;
            var files = undo ? null : ActivePane.ActiveTab.SelectedPaths(ToolJob.Limit + 1);
            if (!undo && (files.Count == 0 || files.Count > ToolJob.Limit)) { Notice("Select 1–20,000 regular files."); return; }
            using (var d = new FileToolsDialog(this, undo ? "Undo batch rename (this session)" : "Batch rename files",
                "Current path", "New name", "Status"))
            {
                var pattern = undo ? null : d.Field("Pattern", "{name}", 220);
                var find = undo ? null : d.Field("Find", "", 120);
                var replace = undo ? null : d.Field("Replace", "", 120);
                var list = new List<ToolRename>();
                Button apply = null;
                Action show = delegate
                {
                    bool conflict = list.Any(r => r.Error != null);
                    apply.Enabled = !conflict && list.Any(r => r.Ready);
                    d.Display(list.Select(r => FileToolsDialog.Row(r, r.Old, Path.GetFileName(r.New) ?? "",
                        r.Error ?? (r.Ready ? "Ready" : "Unchanged"))), conflict ? "Resolve all conflicts before starting." :
                        list.Count(r => r.Ready) + " changes. {name} keeps the stem, ### numbers files. Extensions stay unchanged.");
                };
                Action preview = delegate
                {
                    apply.Enabled = false;
                    d.Grid.Items.Clear();
                    string format = undo ? null : pattern.Text, a = undo ? null : find.Text, b = undo ? null : replace.Text;
                    d.Run(job =>
                    {
                        if (!undo) return ToolRename.Plan(files, format, a, b, job);
                        var copy = new List<ToolRename>(renameJournal);
                        foreach (var r in copy)
                        {
                            job.Check();
                            r.Error = null;
                            try { r.Validate(); } catch (Exception ex) { r.Error = ex.Message; }
                        }
                        return copy;
                    }, result => { list = result; show(); });
                };
                d.ActionButton("Preview", preview);
                apply = d.ActionButton(undo ? "Undo" : "Rename", delegate
                {
                    if (!d.Confirm("Apply " + list.Count(r => r.Ready) + " changes?")) return;
                    apply.Enabled = false;
                    d.Run(job =>
                    {
                        foreach (var row in list) { job.Check(); row.Validate(); }
                        var rows = new List<ListViewItem>();
                        int succeeded = 0;
                        foreach (var row in list.Where(r => r.Ready))
                        {
                            string message;
                            if (job.Stop) message = "Stopped";
                            else try
                            {
                                ToolRename reverse = row.Move();
                                if (undo) renameJournal.Remove(row);
                                else
                                {
                                    if (succeeded == 0) renameJournal.Clear();
                                    renameJournal.Add(reverse);
                                }
                                succeeded++;
                                message = "Done";
                            }
                            catch (Exception ex) { message = ex.Message; }
                            rows.Add(FileToolsDialog.Row(null, row.Old, Path.GetFileName(row.New), message));
                        }
                        return Tuple.Create(rows, succeeded);
                    }, result => d.Display(result.Item1, result.Item2 + " of " + result.Item1.Count + " changes completed."));
                });
                apply.Enabled = false;
                if (!undo) foreach (var box in new[] { pattern, find, replace })
                    box.TextChanged += delegate { apply.Enabled = false; d.Grid.Items.Clear(); };
                d.Shown += delegate { d.Try(preview); };
                d.ShowDialog(this);
            }
        }

        void ToolCompare()
        {
            string root = ToolFolder();
            if (root == null) return;
            using (var d = new FileToolsDialog(this, "Compare files and sync from source to target",
                "Relative path", "Source", "Target", "Status"))
            {
                var source = d.Field("Source", root, 350);
                var target = d.Field("Target", PaneCount > 1 ? FindRootFor(Other(ActivePane).ActiveTab) : "", 350);
                var deep = d.Check("Include subfolders", false);
                var content = d.Check("Verify SHA-256", false);
                d.Grid.CheckBoxes = true;
                var list = new List<ToolSync>();
                Button copy = null;
                bool report = false;
                string[] columns = new string[2];
                Func<ToolStamp,string> details = s => s == null ? "" : Util.FormatBytes(s.Size) + "   " +
                    DateTime.FromFileTimeUtc(s.Time).ToLocalTime().ToString("g");
                Action show = delegate
                {
                    d.Display(list.Select(r => FileToolsDialog.Row(r, r.Name, details(r.Source), details(r.Target), r.Status)),
                        report ? list.Count(r => r.Completed) + " copied. Check unresolved rows to retry. Ctrl+C copies selected rows." :
                        list.Count(r => r.Eligible) + " potential changes, " + Util.FormatBytes(list.Where(r => r.Eligible).Sum(r => r.Source.Size)) +
                        ". Check individual files to copy or replace. No deletions.");
                    copy.Text = report ? "Retry checked" : "Copy checked";
                    copy.Enabled = list.Any(r => r.Eligible && !r.Completed && (!report || r.Requested));
                };
                Action clear = delegate
                {
                    list.Clear();
                    d.Grid.Items.Clear();
                    copy.Enabled = false;
                    report = false;
                    d.Note("Preview to compare regular files. Links and online-only files are excluded.");
                };
                Action preview = delegate
                {
                    clear();
                    columns[0] = source.Text;
                    columns[1] = target.Text;
                    bool recurse = deep.Checked, hash = content.Checked;
                    d.Run(job => ToolSync.Compare(columns[0], columns[1], recurse, hash, job),
                        result => { list = result; show(); });
                };
                d.ActionButton("Compare / preview", preview);
                d.ActionButton("Reverse and preview", delegate
                {
                    string value = source.Text;
                    source.Text = target.Text;
                    target.Text = value;
                    preview();
                });
                d.Grid.ItemCheck += delegate(object sender, ItemCheckEventArgs e)
                {
                    var r = (ToolSync)d.Grid.Items[e.Index].Tag;
                    if (!r.Eligible || r.Completed || report && !r.Requested) e.NewValue = CheckState.Unchecked;
                };
                copy = d.ActionButton("Copy checked", delegate
                {
                    var selected = d.Grid.CheckedItems.Cast<ListViewItem>().Select(i => (ToolSync)i.Tag)
                        .Where(r => r.Eligible && !r.Completed && (!report || r.Requested)).ToList();
                    if (selected.Count == 0) { d.Note("Check the files to copy first."); return; }
                    int replacements = selected.Count(r => r.Target != null);
                    if (!d.Confirm("From: " + columns[0] + "\nTo: " + columns[1] + "\n\nCopy " + selected.Count + " files (" +
                        Util.FormatBytes(selected.Sum(r => r.Source.Size)) + ")?\nExisting files to replace: " + replacements +
                        "\nNewer targets included: " + selected.Count(r => r.NewerTarget) + "\nReplacements cannot be undone.")) return;
                    foreach (var r in selected) r.Requested = true;
                    d.Run(job => { ToolSync.Apply(selected, job); return true; }, done => { report = true; show(); });
                });
                source.TextChanged += delegate { clear(); };
                target.TextChanged += delegate { clear(); };
                deep.CheckedChanged += delegate { clear(); };
                content.CheckedChanged += delegate { clear(); };
                clear();
                d.ShowDialog(this);
            }
        }
    }
}
