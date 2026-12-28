using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace OrclFileExplorer
{
    // One session's closed tabs, independent of the persistent layouts and their own undo.
    sealed class ClosedTabs
    {
        readonly List<TabSpec> entries = new List<TabSpec>();
        public int Count { get { return entries.Count; } }

        public void Push(TabSpec spec)
        {
            if (entries.Count == 10) entries.RemoveAt(0);
            entries.Add(spec);
        }

        public TabSpec Pop()
        {
            if (Count == 0) return null;
            TabSpec result = entries[Count - 1];
            entries.RemoveAt(Count - 1);
            return result;
        }
    }

    // Visit positions, rather than a global MRU: A -> B -> A has two distinct A entries.
    sealed class FolderTrail
    {
        readonly List<string> paths = new List<string>();
        int cursor = -1;
        public int Position { get { return cursor; } }
        public string At(int index) { return index >= 0 && index < paths.Count ? paths[index] : null; }

        public int Requested = -1;
        public void Arrive(string path)
        {
            int requested = Requested;
            Requested = -1;
            if (string.IsNullOrEmpty(path)) return;
            if (Util.SameFolder(At(requested), path)) { cursor = requested; return; }
            if (Util.SameFolder(At(cursor), path)) return;
            if (cursor + 1 < paths.Count) paths.RemoveRange(cursor + 1, paths.Count - cursor - 1);
            paths.Add(path);
            if (paths.Count > 64) paths.RemoveAt(0);
            cursor = paths.Count - 1;
        }
    }

    static class PanelData
    {
        public static string Paths(List<string> paths) { return string.Join(Environment.NewLine, paths.ToArray()); }

        public static int MouseDirection(int message, long wp)
        {
            if (message < 0x20B || message > 0x20D) return 0;
            int button = (int)(wp >> 16) & 0xffff;
            return button == 1 ? -1 : button == 2 ? 1 : 0;
        }

        public static void ReadHomes(string file, string[] homes)
        {
            if (!File.Exists(file)) return;
            string[] lines = File.ReadAllLines(file);
            Array.Copy(lines, homes, Math.Min(lines.Length, homes.Length));
        }

        public static void SetHome(string file, string[] homes, int index, string path)
        {
            Util.WithFileLock(file, delegate
            {
                string[] copy = new string[homes.Length];
                ReadHomes(file, copy);
                copy[index] = path;
                Util.WriteAllTextAtomic(file, string.Join("\n", copy));
                Array.Copy(copy, homes, copy.Length);
                return true;
            });
        }

        public static void Remember(List<string> recent, string path)
        {
            if (!FullPath(path)) return;
            recent.RemoveAll(delegate(string p) { return Util.SameFolder(path, p); });
            recent.Insert(0, path);
            if (recent.Count > 50) recent.RemoveAt(recent.Count - 1);
        }

        public static bool Matches(string path, string query)
        {
            foreach (string word in query.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                if (path.IndexOf(word, StringComparison.OrdinalIgnoreCase) < 0) return false;
            return true;
        }

        static string Cell(string s)
        {
            s = s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ');
            string clean = s.TrimStart();
            return clean.Length > 0 && "=+-@".IndexOf(clean[0]) >= 0 ? "'" + s : s;
        }

        public static string Table(List<string> paths)
        {
            StringBuilder rows = new StringBuilder("Name\tSize (bytes)\tDate modified\tPath");
            foreach (string path in paths)
            {
                string bytes = "", date = "";
                try
                {
                    FileSystemInfo f = Directory.Exists(path) ? (FileSystemInfo)new DirectoryInfo(path) : new FileInfo(path);
                    if (f.Exists)
                    {
                        if (f is FileInfo) bytes = ((FileInfo)f).Length.ToString();
                        date = f.LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss");
                    }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                rows.AppendLine().Append(Cell(Path.GetFileName(path.TrimEnd('\\')))).Append('\t')
                    .Append(bytes).Append('\t').Append(date).Append('\t').Append(Cell(path));
            }
            return rows.ToString();
        }

        internal static bool FullPath(string path)
        {
            return !string.IsNullOrEmpty(path) && (path.StartsWith(@"\\", StringComparison.Ordinal) ||
                path.Length >= 3 && path[1] == ':' && (path[2] == '\\' || path[2] == '/'));
        }

        public static string TransferProblem(List<string> paths, string destination)
        {
            if (paths.Count == 0) return "Select one or more files or folders first.";
            if (!FullPath(destination)) return "Choose a destination folder.";
            destination = Path.GetFullPath(destination);
            if (destination.Length >= 260) return "The destination path is too long for this shell operation.";
            foreach (string input in paths)
            {
                if (!FullPath(input)) return "Choose files or folders with full paths.";
                string path = Path.GetFullPath(input).TrimEnd('\\');
                if (Util.SameFolder(path, Path.GetPathRoot(input))) return "A drive or share root cannot be transferred.";
                if (path.Length >= 260 || Path.Combine(destination, Path.GetFileName(path)).Length >= 260)
                    return "A path is too long for this shell operation.";
                if (Util.Rebase(destination, path, path) != null) return "A folder cannot be transferred into itself.";
                if (Util.SameFolder(Path.GetDirectoryName(path), destination)) return "An item is already in this folder.";
            }
            return null;
        }
    }
}
