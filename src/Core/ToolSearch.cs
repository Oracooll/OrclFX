using System;
using System.IO;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace OrclFileExplorer
{
    // One instance per preview or application. Never touch a control from the worker.
    sealed class ToolJob
    {
        public volatile bool Stop;
        public volatile string Progress = "Working…";
        public void Check() { if (Stop) throw new OperationCanceledException(); }
        public const int Limit = 20000;
        public static bool Placeholder(FileAttributes a)
        {
            return (a & (FileAttributes.Offline | (FileAttributes)0x40000 | (FileAttributes)0x400000)) != 0;
        }

        // Do not turn unreadable paths into "missing" items during comparison.
        public IEnumerable<FileSystemInfo> Walk(string root, bool deep, Action<string,string> problem)
        {
            Stack<DirectoryInfo> pending = new Stack<DirectoryInfo>();
            pending.Push(new DirectoryInfo(root));
            while (pending.Count != 0)
            {
                Check();
                DirectoryInfo dir = pending.Pop();
                Progress = dir.FullName;
                FileSystemInfo[] list;
                try { list = dir.GetFileSystemInfos(); }
                catch (Exception ex) { problem(dir.FullName, ex.Message); continue; }
                foreach (FileSystemInfo f in list)
                {
                    Check();
                    if (f is DirectoryInfo && deep)
                    {
                        if ((f.Attributes & FileAttributes.ReparsePoint) != 0 || Placeholder(f.Attributes))
                            problem(f.FullName, "Skipped link or online-only folder");
                        else pending.Push((DirectoryInfo)f);
                    }
                    yield return f;
                }
            }
        }
    }

    sealed class ToolQuery
    {
        public string Name { get; set; }
        public string Mask { get; set; }
        public string Minimum { get; set; }
        public string Maximum { get; set; }
        public string From { get; set; }
        public string To { get; set; }
        public bool Deep { get; set; }

        static long Bytes(string s, long fallback)
        {
            if (string.IsNullOrWhiteSpace(s)) return fallback;
            long value;
            if (long.TryParse(s, out value) && value >= 0) return value;
            throw new ArgumentException("Enter a non-negative size in bytes.");
        }

        static DateTime Day(string s, DateTime fallback)
        {
            if (string.IsNullOrWhiteSpace(s)) return fallback;
            DateTime d;
            if (DateTime.TryParseExact(s.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d;
            throw new ArgumentException("Use yyyy-MM-dd for dates.");
        }

        public Func<FileSystemInfo,bool> Compile()
        {
            long min = Bytes(Minimum, 0), max = Bytes(Maximum, long.MaxValue);
            DateTime from = Day(From, DateTime.MinValue), to = Day(To, DateTime.MaxValue);
            if (min > max || from > to) throw new ArgumentException("Check the range. The lower limit must come first.");
            bool folders = string.IsNullOrWhiteSpace(Minimum) && string.IsNullOrWhiteSpace(Maximum);
            List<Regex> patterns = new List<Regex>();
            foreach (string part in (Mask ?? "").Split(';'))
            {
                string s = part.Trim();
                if (s.Length == 0) continue;
                string rx = Regex.Escape(s);
                if (s.Contains("*") || s.Contains("?")) rx = "^" + rx.Replace(@"\*", ".*").Replace(@"\?", ".") + "$";
                patterns.Add(new Regex(rx, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100)));
            }
            return delegate(FileSystemInfo f)
            {
                FileInfo file = f as FileInfo;
                return (file == null ? folders : file.Length >= min && file.Length <= max)
                    && f.LastWriteTime.Date >= from && f.LastWriteTime.Date <= to
                    && (patterns.Count == 0 || patterns.Any(r => r.IsMatch(f.Name)));
            };
        }

        public static List<ToolQuery> Read(string path)
        {
            if (!File.Exists(path)) return new List<ToolQuery>();
            var result = new JavaScriptSerializer().Deserialize<List<ToolQuery>>(File.ReadAllText(path));
            if (result == null || result.Any(q => q == null || string.IsNullOrWhiteSpace(q.Name)))
                throw new InvalidDataException("Invalid saved search list.");
            return result;
        }

        public void Save(string path)
        {
            Name = (Name ?? "").Trim();
            if (Name.Length == 0) throw new ArgumentException("Name this search first.");
            Compile();
            Util.WithFileLock(path, delegate
            {
                var list = Read(path);
                list.RemoveAll(q => string.Equals(Name, q.Name, StringComparison.OrdinalIgnoreCase));
                list.Insert(0, this);
                Util.WriteAllTextAtomic(path, new JavaScriptSerializer().Serialize(list));
                return true;
            });
        }
    }

    static class ToolHash
    {
        const int Chunk = 131072;
        public static string Digest(string path, ToolJob job)
        {
            job.Check();
            FileInfo f = new FileInfo(path);
            if (!f.Exists || ToolJob.Placeholder(f.Attributes) || (f.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Missing, linked or online-only file.");
            DateTime time = f.LastWriteTimeUtc;
            long size = f.Length;
            using (var stream = File.Open(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var sha = SHA256.Create())
            {
                byte[] buffer = new byte[Chunk];
                int n;
                while ((n = stream.Read(buffer, 0, Chunk)) != 0)
                {
                    job.Check();
                    sha.TransformBlock(buffer, 0, n, null, 0);
                    job.Progress = f.Name + "   " + (int)(100.0 * stream.Position / Math.Max(1L, size)) + "%";
                }
                sha.TransformFinalBlock(buffer, 0, 0);
                f.Refresh();
                if (!f.Exists || f.LastWriteTimeUtc != time || stream.Position != size)
                    throw new IOException("File changed. Check again.");
                return BitConverter.ToString(sha.Hash).Replace("-", "");
            }
        }

        public static bool Same(string a, string b, ToolJob job)
        {
            using (var x = File.OpenRead(a))
            using (var y = File.OpenRead(b))
            {
                if (x.Length != y.Length) return false;
                byte[] p = new byte[Chunk], q = new byte[Chunk];
                while (true)
                {
                    job.Check();
                    int n = x.Read(p, 0, Chunk);
                    if (n != y.Read(q, 0, Chunk)) return false;
                    if (n == 0) return true;
                    for (int i = 0; i < n; i++) if (p[i] != q[i]) return false;
                }
            }
        }

        public static void Duplicates(string root, ToolJob job, Action<string,string> pair, Action<string,string> issue)
        {
            var files = job.Walk(root, true, issue).OfType<FileInfo>()
                .Where(f => !ToolJob.Placeholder(f.Attributes) && (f.Attributes & FileAttributes.ReparsePoint) == 0)
                .Take(100001).ToList();
            if (files.Count > 100000) throw new InvalidOperationException("More than 100,000 files. Choose a smaller folder.");
            foreach (var group in files.GroupBy(f => f.Length))
            {
                job.Check();
                if (group.Count() < 2) continue;
                var first = new Dictionary<string,string>();
                foreach (FileInfo f in group)
                {
                    job.Check();
                    try
                    {
                        string hash = Digest(f.FullName, job), path;
                        if (!first.TryGetValue(hash, out path)) first.Add(hash, f.FullName);
                        else if (Same(path, f.FullName, job)) pair(path, f.FullName);
                    }
                    catch (IOException ex) { issue(f.FullName, ex.Message); }
                    catch (UnauthorizedAccessException ex) { issue(f.FullName, ex.Message); }
                }
            }
        }
    }
}
