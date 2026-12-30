using System;
using System.Collections.Generic;
using System.IO;
using Entries = System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string,string>>;

namespace OrclFileExplorer.Tests
{
    static class SharedShortcutTests
    {
        [Test] static void SharedAccountAndCanonicalLocation()
        {
            string home = @"D:\Cloud", business = @"E:\Work", local = @"C:\Settings";
            Assert.Equal(home, AppPaths.ChooseDrive("auto", home, business, business), "personal when OneDrive points at work");
            Assert.Equal(business, AppPaths.ChooseDrive("work", home, business, home), "explicit work");
            Assert.True(AppPaths.ChooseDrive("personal", null, business, business) == null, "never substitute another account");
            Assert.Equal(@"D:\Cloud\Documents\OrclFX\shortcuts.txt", AppPaths.ListPath(home, local), "even without Documents backup");
            Assert.Equal(@"C:\Settings\shortcuts.txt", AppPaths.ListPath(null, local), "local fallback");
        }

        [Test] static void TwoPCsReadAndEditTheSameList()
        {
            string[] keys = { "OneDrive", "OneDriveConsumer", "OneDriveCommercial" };
            string[] saved = Array.ConvertAll(keys, Environment.GetEnvironmentVariable);
            try
            {
                using (var d = new TempDir())
                {
                    string a = Path.Combine(d.Path, "a.txt"), b = Path.Combine(d.Path, "b.txt");
                    string first = @"C:\Users\Me\OneDrive", second = @"D:\My cloud";
                    Environment.SetEnvironmentVariable(keys[0], first);
                    Environment.SetEnvironmentVariable(keys[1], first);
                    Environment.SetEnvironmentVariable(keys[2], null);
                    var entries = new Entries {
                        new KeyValuePair<string,string>("Проекти", first + @"\Projects"),
                        new KeyValuePair<string,string>("File", first + @"\Projects\%TEMP%.txt")
                    };
                    ShortcutList.SaveMerged(a, new Entries(), entries);
                    File.Copy(a,b);
                    Environment.SetEnvironmentVariable(keys[0], @"E:\Business");
                    Environment.SetEnvironmentVariable(keys[1], second);
                    Environment.SetEnvironmentVariable(keys[2], @"E:\Business");
                    var remote = ShortcutList.Parse(ShortcutList.ReadLines(b));
                    Assert.Equal(second + @"\Projects", remote[0].Value, "same folder on a different drive");
                    Assert.Equal(second + @"\Projects\%TEMP%.txt", remote[1].Value, "literal percent");
                    Assert.Equal(@"%OneDriveCommercial%\Work", ShortcutList.ToPortable(@"E:\Business\Work"), "explicit work alias");
                    var changed = new Entries { new KeyValuePair<string,string>("Нов етикет", remote[0].Value) };
                    ShortcutList.SaveMerged(b, remote, changed);
                    File.Copy(b,a,true);
                    Environment.SetEnvironmentVariable(keys[0], first);
                    Environment.SetEnvironmentVariable(keys[1], null);
                    Environment.SetEnvironmentVariable(keys[2], null);
                    var result = ShortcutList.Parse(ShortcutList.ReadLines(a));
                    Assert.Equal(1, result.Count, "removal propagated");
                    Assert.Equal("Нов етикет", result[0].Key, "label propagated");
                    Assert.Equal(first + @"\Projects", result[0].Value, "OneDrive only");
                }
            }
            finally { for(int i=0;i<keys.Length;i++) Environment.SetEnvironmentVariable(keys[i],saved[i]); }
        }
    }
}
