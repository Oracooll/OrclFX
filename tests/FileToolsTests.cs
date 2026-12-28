using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;

namespace OrclFileExplorer.Tests
{
    static class FileToolsTests
    {
        static void Fails(Action work)
        {
            bool failed = false;
            try { work(); }
            catch (Exception ex) { failed = ex is IOException || ex is InvalidDataException || ex is ArgumentException || ex is InvalidOperationException || ex is OperationCanceledException; }
            Assert.True(failed, "Expected rejection");
        }

        [Test] static void P081Filter()
        {
            using (var d = new TempDir())
            {
                var job = new ToolJob();
                d.File("Проект.txt", "a");
                d.File("sub/hidden.txt", "b");
                var items = job.Walk(d.Path, false, (p,e) => { throw new Exception(e); }).ToList();
                Assert.Equal(2, items.Count, "no recursion");
                Assert.Equal(1, items.Count(new ToolQuery { Mask = "*.TXT" }.Compile()), "case-insensitive glob");
                Assert.Equal(1, items.Count(new ToolQuery { Mask = "роек" }.Compile()), "substring");
                Assert.Equal(2, items.Count(new ToolQuery { Mask = "" }.Compile()), "empty filter");
                Assert.Equal(2, items.Count(new ToolQuery { Mask = "s?b;*.TXT" }.Compile()), "multiple masks");
                Assert.Equal(0, items.Count(new ToolQuery { Mask = "[abc]" }.Compile()), "literal brackets");
            }
        }

        [Test] static void P082Bounds()
        {
            using (var d = new TempDir())
            {
                string p = d.File("a", "123");
                File.SetLastWriteTime(p, new DateTime(2024, 2, 29, 23, 59, 59));
                var f = new FileInfo(p);
                Assert.True(new ToolQuery { Minimum = "3", Maximum = "3", From = "2024-02-29", To = "2024-02-29" }.Compile()(f), "inclusive endpoints");
                Assert.True(!new ToolQuery { Maximum = "2" }.Compile()(f), "smaller max");
                Fails(() => new ToolQuery { Minimum = "-1" }.Compile());
                Fails(() => new ToolQuery { From = "2023-02-29" }.Compile());
                Fails(() => new ToolQuery { Minimum = "2", Maximum = "1" }.Compile());
                Fails(() => new ToolQuery { To = "2022-01-01", From = "2022-01-02" }.Compile());
                Fails(() => new ToolJob { Stop = true }.Walk(d.Path, true, (x,y) => { }).ToList());
            }
        }

        [Test] static void P083Saved()
        {
            using (var d = new TempDir())
            {
                string path = Path.Combine(d.Path, "queries.json");
                Assert.Equal(0, ToolQuery.Read(path).Count, "no store");
                Fails(() => new ToolQuery { Name = " " }.Save(path));
                new ToolQuery { Name = "A", Mask = "*.png", Deep = true }.Save(path);
                Assert.True(ToolQuery.Read(path)[0].Deep, "restore options");
                new ToolQuery { Name = "a", Mask = "*.jpg" }.Save(path);
                Assert.Equal("*.jpg", ToolQuery.Read(path).Single().Mask, "case insensitive replace");
                new ToolQuery { Name = "Име", Mask = "*;?" }.Save(path);
                Assert.Equal("Име", ToolQuery.Read(path)[0].Name, "unicode name");
                File.WriteAllText(path, "[null]");
                Fails(() => new ToolQuery { Name = "x" }.Save(path));
                Assert.Equal("[null]", File.ReadAllText(path), "corruption preserved");
            }
        }

        [Test] static void P084Digest()
        {
            using (var d = new TempDir())
            {
                string p = d.File("test", "abc");
                var job = new ToolJob();
                Assert.Equal("BA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD", ToolHash.Digest(p, job), "known digest");
                Assert.True(job.Progress.Contains("100%"), "progress");
                Assert.Equal(64, ToolHash.Digest(d.File("empty",""), job).Length, "zero length");
                Fails(() => ToolHash.Digest(p, new ToolJob { Stop = true }));
                Fails(() => ToolHash.Digest(p+"missing", job));
                Fails(() => ToolHash.Digest(d.File("multi",new string('a',270000)), new ToolJob { Stop = true }));
            }
        }

        [Test] static void P085Duplicates()
        {
            using (var d = new TempDir())
            {
                string x = d.File("a","hello"), y = d.File("sub/b","hello"), z = d.File("c","hallo");
                var job = new ToolJob();
                Assert.True(ToolHash.Same(x, y, job), "same bytes");
                Assert.True(!ToolHash.Same(x, z, job), "same size distinct");
                Assert.True(ToolJob.Placeholder((FileAttributes)0x400000), "recall");
                int count = 0;
                ToolHash.Duplicates(d.Path, job, (a,b) => count++, (a,b) => { throw new Exception(b); });
                Assert.Equal(1, count, "one pair");
                Assert.True(File.Exists(y), "no delete");
                Assert.True(ToolJob.Placeholder(FileAttributes.Offline), "offline");
                Assert.True(ToolJob.Placeholder((FileAttributes)0x40000), "recall on open");
            }
        }

        [Test] static void P086Rename()
        {
            using (var d = new TempDir())
            {
                Assert.Equal("Trip 003.jpg", ToolRename.Render("a.jpg", "Trip ###", "", "", 3), "numbering");
                Assert.Equal("Bb.txt", ToolRename.Render("Ab.txt", "{name}", "A", "B", 1), "replace");
                Fails(() => ToolRename.Render("a", "CON", "", "", 1));
                Fails(() => ToolRename.Render("a", "../move", "", "", 1));
                Fails(() => ToolRename.Render("a.png", "LPT1", "", "", 1));
                Fails(() => ToolRename.Render("a", "trailing ", "", "", 1));
                string x=d.File("a.txt","a"), y=d.File("b.txt","b");
                Assert.True(ToolRename.Plan(new[] {x,y}, "same", "", "", new ToolJob()).Any(r => r.Error != null), "collisions");
                Assert.True(File.Exists(x) && File.Exists(y), "preview does not move");
            }
        }

        [Test] static void P087Undo()
        {
            using (var d = new TempDir())
            {
                string path = d.File("a.txt", "old");
                var move = ToolRename.Plan(new[] {path}, "new", "", "", new ToolJob())[0];
                var undo = move.Move();
                Assert.True(!File.Exists(path), "renamed");
                Assert.Equal(move.New, undo.Old, "reverse entry");
                d.File("a.txt", "appeared");
                Fails(() => undo.Move());
                Assert.Equal("appeared", File.ReadAllText(path), "no overwrite");
                File.Delete(path);
                undo.Move();
                Assert.Equal("old", File.ReadAllText(path), "undo");
                undo = move.Move();
                File.AppendAllText(move.New, "!");
                Fails(() => undo.Move());
                Assert.True(!File.Exists(path), "changed item stays put");
            }
        }

        sealed class Pair : IDisposable
        {
            readonly TempDir d = new TempDir();
            public readonly string Left, Right;
            public Pair()
            {
                Left = Directory.CreateDirectory(Path.Combine(d.Path, "left")).FullName;
                Right = Directory.CreateDirectory(Path.Combine(d.Path, "right")).FullName;
            }
            public string A(string path, string value) { return d.File("left/" + path, value); }
            public string B(string path, string value) { return d.File("right/" + path, value); }
            public List<ToolSync> Rows(bool deep = false, bool hash = false) { return ToolSync.Compare(Left, Right, deep, hash, new ToolJob()); }
            public void Dispose() { d.Dispose(); }
        }

        [Test] static void P088Compare()
        {
            using (var p = new Pair())
            {
                Assert.Equal(0, p.Rows().Count, "empty roots");
                p.A("first","a"); p.B("last","b"); p.A("both","aaa"); p.B("both","bb");
                var rows = p.Rows();
                Assert.Equal(3, rows.Count, "union");
                Assert.Equal("New", rows.Single(x => x.Name == "first").Status, "new");
                Assert.True(!rows.Single(x => x.Name == "last").Eligible, "target only");
                Assert.True(rows.Single(x => x.Name == "both").Eligible, "different");
                Assert.Equal(2, Directory.GetFiles(p.Right).Length, "preview untouched");
                Assert.True(!rows.Any(r => r.Completed), "no implicit actions");
            }
        }

        [Test] static void P089Recurse()
        {
            using (var p = new Pair())
            {
                p.A("nested/file","text");
                Assert.Equal(0, p.Rows().Count, "top only");
                Assert.Equal(@"nested\file", p.Rows(true).Single().Name, "relative");
                p.B("nested","not a folder");
                Assert.True(!p.Rows(true).Any(r => r.Eligible), "blocked path");
                Fails(() => ToolSync.Compare(p.Left, p.Left, true, false, new ToolJob()));
                Fails(() => ToolSync.Compare(p.Left, Path.Combine(p.Left,"nested"), true, false, new ToolJob()));
                Fails(() => ToolSync.Compare(Path.Combine(p.Left,"nested"), p.Left, true, false, new ToolJob()));
            }
        }

        [Test] static void P090Hash()
        {
            using (var p = new Pair())
            {
                string x = p.A("a","xx"), y = p.B("a","yy");
                File.SetLastWriteTimeUtc(y, File.GetLastWriteTimeUtc(x));
                Assert.Equal("Metadata matches", p.Rows().Single().Status, "same metadata");
                var r = p.Rows(true, true).Single();
                Assert.True(r.Eligible, "different bytes");
                File.WriteAllText(y,"xx");
                Assert.Equal("SHA-256 matches", p.Rows(true,true).Single().Status, "same content");
                File.AppendAllText(x,"changed");
                Fails(() => r.Source.Verify(x));
                Assert.True(p.Rows(true,true).Single().Eligible, "different lengths");
                Fails(() => ToolSync.Compare(p.Left, p.Right, true, true, new ToolJob { Stop = true }));
            }
        }

        [Test] static void P091Preview()
        {
            using (var p = new Pair())
            {
                p.A("a","xx"); p.A("b","abc");
                var rows = p.Rows();
                Assert.Equal(5L, rows.Sum(r => r.Source.Size), "bytes");
                Assert.True(!rows.Any(r => r.Requested), "explicit opt-in");
                Assert.True(rows.All(r => r.Destination.StartsWith(p.Right)), "destination");
                Assert.True(!ToolSync.Compare(p.Right,p.Left,false,false,new ToolJob()).Any(r => r.Eligible), "reverse");
                Assert.Equal(0, Directory.GetFiles(p.Right).Length, "no changes");
                Fails(() => ToolSync.Compare(p.Left, "", false, false, new ToolJob()));
            }
        }

        [Test] static void P092NewOnly()
        {
            using (var p = new Pair())
            {
                string path = p.A("a/b","a");
                var r = p.Rows(true).Single();
                Fails(() => r.Copy(new ToolJob()));
                r.Requested = true;
                string target = p.B("a/b","new");
                Fails(() => r.Copy(new ToolJob()));
                Assert.Equal("new", File.ReadAllText(target), "late appearance");
                File.Delete(target);
                Fails(() => r.Copy(new ToolJob { Stop = true }));
                Assert.True(!File.Exists(target), "no cancelled copy");
                r.Copy(new ToolJob());
                Assert.Equal(File.ReadAllText(path), File.ReadAllText(target), "copied bytes");
                Fails(() => r.Copy(new ToolJob()));
            }
        }

        [Test] static void P093Replace()
        {
            using (var p = new Pair())
            {
                p.A("a","left"); string y = p.B("a","right");
                File.SetLastWriteTimeUtc(y, DateTime.UtcNow.AddDays(1));
                var r = p.Rows().Single();
                Assert.True(r.NewerTarget && !r.Requested, "newer target excluded by default");
                r.Requested = true;
                File.AppendAllText(y,"!");
                Fails(() => r.Copy(new ToolJob()));
                Assert.Equal("right!", File.ReadAllText(y), "changed target untouched");
                r = p.Rows().Single();
                r.Requested = true;
                r.Copy(new ToolJob());
                Assert.Equal("left", File.ReadAllText(y), "requested replacement");
                Assert.Equal(1, Directory.GetFiles(p.Right).Length, "no temporary files");
                p.A("a","source changed after copy");
                r = p.Rows().Single();
                r.Requested = true;
                File.SetAttributes(y, FileAttributes.ReadOnly);
                try { Fails(() => r.Copy(new ToolJob())); }
                finally { File.SetAttributes(y, FileAttributes.Normal); }
            }
        }

        [Test] static void P094Retry()
        {
            using (var p = new Pair())
            {
                p.A("a","one"); p.A("b","two"); p.A("c","three");
                var rows = p.Rows();
                rows[0].Requested = rows[1].Requested = true;
                ToolSync.Apply(rows, new ToolJob { Stop = true });
                Assert.True(rows[0].Status == "Pending", "stopped");
                string blocker = p.B("b","new");
                ToolSync.Apply(rows, new ToolJob());
                Assert.True(rows[0].Completed && !rows[1].Completed, "partial success");
                Assert.True(rows[1].Status.StartsWith("Skipped"), "failure visible");
                p.B("a","changed");
                File.Delete(blocker);
                ToolSync.Apply(rows, new ToolJob());
                Assert.True(rows[1].Completed && !rows[2].Completed, "only retry requested");
                Assert.Equal("changed",File.ReadAllText(rows[0].Destination),"no replay");
                Assert.True(!File.Exists(rows[2].Destination), "not selected");
            }
        }
    }
}
