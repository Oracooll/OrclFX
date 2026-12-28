using System;
using System.Collections.Generic;
using System.IO;

namespace OrclFileExplorer.Tests
{
    static class PanelDataTests
    {
        [Test] static void ClosedHistory()
        {
            ClosedTabs tabs = new ClosedTabs();
            Assert.True(tabs.Pop() == null, "empty history");
            for (int i = 0; i < 13; i++) tabs.Push(new TabSpec("C:\\" + i, true, i % 4));
            Assert.Equal(10, tabs.Count, "bounded history");
            for (int i = 12; i >= 3; i--)
            {
                TabSpec tab = tabs.Pop();
                Assert.True(tab.Locked && tab.Color == i % 4 && tab.Folder == "C:\\" + i, "LIFO and tab state");
            }
        }

        [Test] static void PathList()
        {
            Assert.Equal("C:\\файл\r\nD:\\dir\\a b", PanelData.Paths(new List<string> { @"C:\файл", @"D:\dir\a b" }), "one Unicode path per line");
        }

        [Test] static void SideButtons()
        {
            Assert.Equal(-1, PanelData.MouseDirection(0x20B, 65537), "X1 with modifiers");
            Assert.Equal(1, PanelData.MouseDirection(0x20B, 131072), "X2");
            Assert.Equal(0, PanelData.MouseDirection(0x20A, 65536), "wheel ignored");
            Assert.Equal(0, PanelData.MouseDirection(0x20B, 196608), "unknown button ignored");
        }

        [Test] static void SeparateHomes()
        {
            using (TempDir dir = new TempDir())
            {
                string file = Path.Combine(dir.Path, "test.homes");
                PanelData.SetHome(file, new string[4], 3, @"\\share\home");
                PanelData.SetHome(file, new string[4], 0, @"C:\проекти");
                string[] after = new string[4];
                PanelData.ReadHomes(file, after);
                Assert.Sequence(new[] { @"C:\проекти", "", "", @"\\share\home" }, after, "read merged homes");
            }
        }

        [Test] static void TabHistory()
        {
            FolderTrail trail = new FolderTrail();
            foreach (string dir in new[] {"A","B","C","A","a\\"}) trail.Arrive(dir);
            Assert.Equal(3, trail.Position, "refresh is not a new visit");
            trail.Requested = 1; trail.Arrive("B");
            Assert.Equal("C", trail.At(trail.Position + 1), "forward still present");
            trail.Requested = 3; trail.Arrive("A");
            Assert.Equal(3, trail.Position, "forward to repeated entry");
            trail.Requested = 0; trail.Arrive("A");
            trail.Arrive("D");
            Assert.True(trail.At(2) == null && trail.At(-1) == null, "new branch discards old forward list");
            for (int i = 0; i < 80; i++) trail.Arrive(i.ToString());
            Assert.Equal("16", trail.At(0), "old visits expire");
        }

        [Test] static void FolderJump()
        {
            List<string> recent = new List<string>();
            for (int i = 0; i < 60; i++) PanelData.Remember(recent, @"C:\Docs\" + i);
            PanelData.Remember(recent, @"C:\DOCS\10\");
            Assert.Equal(50, recent.Count, "bounded history");
            Assert.True(PanelData.Matches(recent[0], "10  docs"), "case, order, duplicate handling");
            Assert.True(!PanelData.Matches(recent[0], "11"), "miss");
        }

        [Test] static void FileTable()
        {
            using (TempDir dir = new TempDir())
            {
                string file = dir.File("=1+1.txt", "abc");
                string table = PanelData.Table(new List<string> { file, dir.Path });
                Assert.True(table.Contains("\r\n'=1+1.txt\t3\t"), "formula neutralized, size numeric");
                Assert.True(table.EndsWith("\t" + dir.Path), "directory row");
                foreach (string line in table.Split('\n')) Assert.Equal(4, line.Split('\t').Length, "fixed column count");
            }
        }

        [Test] static void DestinationChecks()
        {
            List<string> paths = new List<string> { @"C:\src\project" };
            foreach (string bad in new[] { null, "relative", @"C:relative", @"\relative", @"C:\src", @"C:\src\PROJECT", @"C:\src\project\sub", @"C:\src\project\a\..\sub" })
                Assert.True(PanelData.TransferProblem(paths, bad) != null, "invalid target " + bad);
            Assert.True(PanelData.TransferProblem(paths, @"C:\src\project2") == null, "segment boundary");
            Assert.True(PanelData.TransferProblem(paths, @"D:\destination") == null, "other volume");
            paths.Add(@"D:\destination\inside");
            Assert.True(PanelData.TransferProblem(paths, @"D:\destination") != null, "validate every item");
            Assert.True(PanelData.TransferProblem(new List<string>(), @"D:\") != null, "empty selection");
            Assert.True(PanelData.TransferProblem(new List<string> { @"C:\" }, @"D:\") != null, "drive root");
        }

        [Test] static void RelativeNavigation()
        {
            Assert.Equal(@"D:\backup\A\B", Util.Rebase(@"C:\Projects\A\B", @"c:\projects\", @"D:\backup\"), "under linked root");
            Assert.Equal(@"D:\", Util.Rebase(@"C:\Projects", @"C:\Projects", @"D:\"), "back to root");
            Assert.True(Util.Rebase(@"C:\Projects2", @"C:\Projects", @"D:\") == null, "outside linked root");
        }
    }
}
