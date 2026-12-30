using System;
using System.IO;
namespace OrclFileExplorer.Tests
{
    static class CloudButtonTests
    {
        [Test] static void CloudBindingIsLocalAndReversible()
        {
            using (var d = new TempDir())
            {
                string work = Directory.CreateDirectory(Path.Combine(d.Path, "Cloud Work")).FullName;
                string home = Directory.CreateDirectory(Path.Combine(d.Path, "Cloud")).FullName;
                string path = Path.Combine(work, "Проекти");
                string local = Path.Combine(home, "Проекти");
                string[] roots = { home, work };
                Func<string,bool> exists = delegate(string s) { return File.Exists(s) || Directory.Exists(s); };
                Directory.CreateDirectory(local);
                Assert.Equal(local, ShortcutsPane.LocalTarget(path,home,roots,exists), "missing folder resolved");
                Assert.Equal(path, ShortcutsPane.LocalTarget(path,null,roots,exists), "reset");
                Assert.Equal(local, ShortcutsPane.LocalTarget(@"%OneDriveCommercial%\Проекти",home,roots,exists), "account not installed");
                Assert.Equal(path, ShortcutsPane.LocalTarget(path,work,roots,exists), "same root");
                Directory.CreateDirectory(path);
                Assert.Equal(path, ShortcutsPane.LocalTarget(path,home,roots,exists), "keep working link");
                File.WriteAllText(Path.Combine(local, "Doc.txt"), "");
                Assert.Equal(Path.Combine(local,"Doc.txt"), ShortcutsPane.LocalTarget(Path.Combine(path,"Doc.txt"),home,roots,exists), "file");
                string outside = Path.Combine(d.Path, "CloudX", "Проекти");
                Assert.Equal(outside, ShortcutsPane.LocalTarget(outside,home,roots,exists), "outside OneDrive");
            }
        }
    }
}
