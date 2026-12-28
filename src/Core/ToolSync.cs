using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.ComponentModel;

namespace OrclFileExplorer
{
    sealed class ToolSync
    {
        // Native copy also carries the file's alternate streams, including its Windows download-zone metadata.
        delegate uint Progress(long total, long copied, long streamSize, long streamCopied, uint stream,
            uint reason, IntPtr source, IntPtr destination, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool CopyFileEx(string from, string to, Progress callback, IntPtr data, IntPtr cancel, uint flags);
        public ToolStamp Source, Target;
        public string Name, Status, Destination;
        public bool Eligible;
        public bool Completed;
        public bool Requested;
        public bool NewerTarget { get { return Target != null && Source != null && Target.Time > Source.Time; } }

        static string Root(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !Path.IsPathRooted(path) ||
                Path.GetPathRoot(path).Length < 3 || !Directory.Exists(path))
                throw new IOException("Choose two existing folders.");
            string full = Path.GetFullPath(path).TrimEnd('\\') + "\\";
            GuardDirectory(full);
            return full;
        }

        static void GuardDirectory(string value)
        {
            for (var dir = new DirectoryInfo(value); dir != null; dir = dir.Parent)
            {
                if (!dir.Exists) throw new IOException("Folder is no longer available.");
                if ((dir.Attributes & FileAttributes.ReparsePoint) != 0 || ToolJob.Placeholder(dir.Attributes))
                    throw new IOException("Cannot synchronise through folder links or online-only folders.");
            }
        }

        sealed class Tree
        {
            public Dictionary<string,ToolStamp> Files = new Dictionary<string,ToolStamp>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string,string> Problems = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            public HashSet<string> Dirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            readonly string root;
            public Tree(string folder, bool deep, ToolJob job)
            {
                root = folder;
                foreach (var item in job.Walk(root, deep, Problem))
                {
                    if (Files.Count + Dirs.Count > 100000) throw new IOException("Too many entries. Compare a smaller folder.");
                    string key = item.FullName.Substring(root.Length);
                    if (Files.ContainsKey(key) || Dirs.Contains(key)) { Problems[key] = "Case collision"; continue; }
                    if (item is DirectoryInfo) { Dirs.Add(key); continue; }
                    try { Files.Add(key, new ToolStamp(item.FullName)); }
                    catch (Exception ex) { Problems[key] = ex.Message; }
                }
            }

            void Problem(string path, string error)
            {
                if (path.TrimEnd('\\').Length < root.Length) throw new IOException(error);
                Problems[path.Substring(root.Length)] = error;
            }

            public string Blocked(string key)
            {
                if (Dirs.Contains(key)) return "Folder conflicts with file";
                for (string part = key; !string.IsNullOrEmpty(part); part = Path.GetDirectoryName(part))
                {
                    if (Problems.ContainsKey(part)) return Problems[part];
                    if (part != key && Files.ContainsKey(part)) return "File blocks subfolder";
                }
                return null;
            }
        }

        public static List<ToolSync> Compare(string from, string to, bool deep, bool hash, ToolJob job)
        {
            string left = Root(from), right = Root(to);
            if (left.StartsWith(right, StringComparison.OrdinalIgnoreCase) || right.StartsWith(left, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Choose separate folders, outside one another.");
            Tree a = new Tree(left, deep, job), b = new Tree(right, deep, job);
            var result = new List<ToolSync>();
            foreach (string key in a.Files.Keys.Concat(b.Files.Keys).Concat(a.Problems.Keys).Concat(b.Problems.Keys)
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(k => k, StringComparer.OrdinalIgnoreCase))
            {
                job.Check();
                var row = new ToolSync { Name = key, destinationRoot = right, Destination = Path.Combine(right, key) };
                result.Add(row);
                a.Files.TryGetValue(key, out row.Source);
                b.Files.TryGetValue(key, out row.Target);
                string issue = a.Blocked(key) ?? b.Blocked(key);
                if (issue != null) { row.Status = "Skipped: " + issue; continue; }
                if (row.Source == null) { row.Status = "Target only"; continue; }
                if (row.Target == null) { row.Status = "New"; row.Eligible = true; continue; }
                row.Destination = row.Target.Path;
                bool same = row.Source.Size == row.Target.Size && row.Source.Time == row.Target.Time;
                if (hash && row.Source.Size == row.Target.Size)
                {
                    try
                    {
                        same = ToolHash.Digest(row.Source.Path, job) == ToolHash.Digest(row.Target.Path, job);
                        row.Source.Verify(row.Source.Path);
                        row.Target.Verify(row.Target.Path);
                    }
                    catch (OperationCanceledException) { throw; }
                    catch (Exception ex) { row.Status = "Recheck: " + ex.Message; continue; }
                }
                row.Status = same ? (hash ? "SHA-256 matches" : "Metadata matches")
                    : (row.NewerTarget ? "Target newer" : "Different");
                row.Eligible = !same;
            }
            return result;
        }

        static void EnsureParent(string folder)
        {
            Stack<string> missing = new Stack<string>();
            var existing = new DirectoryInfo(folder);
            while (existing != null && !existing.Exists) { missing.Push(existing.FullName); existing = existing.Parent; }
            if (existing == null) throw new IOException("Destination unavailable.");
            GuardDirectory(existing.FullName);
            while (missing.Count > 0)
            {
                string next = missing.Pop();
                Directory.CreateDirectory(next);
                GuardDirectory(next);
            }
        }

        public void Copy(ToolJob job)
        {
            if (!Requested || !Eligible || Completed) throw new InvalidOperationException("Not selected for copying.");
            job.Check();
            GuardDirectory(Path.GetDirectoryName(Source.Path));
            Source.Verify(Source.Path);
            string parent = Path.GetDirectoryName(Destination);
            GuardDirectory(destinationRoot);
            EnsureParent(parent);
            string stage = Path.Combine(parent, Guid.NewGuid().ToString("N") + ".tmp");
            bool own = false;
            try
            {
                Progress monitor = delegate(long total, long copied, long streamSize, long streamCopied,
                    uint stream, uint reason, IntPtr source, IntPtr destination, IntPtr data)
                {
                    job.Progress = Name + "   " + (int)(100.0 * copied / Math.Max(1L, total)) + "%";
                    return job.Stop ? 1u : 0u;
                };
                if (!CopyFileEx(Source.Path, stage, monitor, IntPtr.Zero, IntPtr.Zero, 1)) // fail if exists
                {
                    int error = Marshal.GetLastWin32Error();
                    job.Check();
                    throw new IOException(new Win32Exception(error).Message);
                }
                own = true;
                Source.Verify(Source.Path);
                job.Check();
                GuardDirectory(parent);
                if (Target == null) File.Move(stage, Destination);
                else
                {
                    Target.Verify(Destination);
                    if ((File.GetAttributes(Destination) & FileAttributes.ReadOnly) != 0)
                        throw new IOException("Destination is read-only.");
                    // Keep the original until the replacement succeeds. Some file systems can
                    // fail after moving the target to the backup but before installing the stage.
                    string backup = Path.Combine(parent, Guid.NewGuid().ToString("N") + ".bak");
                    try { File.Replace(stage, Destination, backup); }
                    catch (Exception ex)
                    {
                        if (File.Exists(backup))
                        {
                            if (!File.Exists(Destination))
                                try { File.Move(backup, Destination); } catch { }
                            if (File.Exists(backup)) throw new IOException(ex.Message + " Original saved at " + backup);
                        }
                        throw;
                    }
                    own = false;
                    Completed = true;
                    try { Target.Verify(backup); File.Delete(backup); }
                    catch { Status = "Copied. Original retained at " + backup; return; }
                }
                own = false;
                Completed = true;
                Status = "Copied";
            }
            finally
            {
                if (own && File.Exists(stage))
                {
                    File.SetAttributes(stage, File.GetAttributes(stage) & ~FileAttributes.ReadOnly);
                    File.Delete(stage);
                }
            }
        }

        string destinationRoot;

        public static void Apply(IEnumerable<ToolSync> rows, ToolJob job)
        {
            foreach (var row in rows.Where(r => r.Requested && r.Eligible && !r.Completed))
            {
                if (job.Stop) { row.Status = "Pending"; continue; }
                try { row.Copy(job); }
                catch (OperationCanceledException) { row.Status = "Stopped"; }
                catch (Exception ex) { row.Status = "Skipped: " + ex.Message; }
            }
        }
    }
}
