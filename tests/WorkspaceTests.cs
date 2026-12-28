using System.Windows.Forms;
namespace OrclFileExplorer.Tests
{
    static class WorkspaceTests
    {
        [Test]
        static void ReservedChords()
        {
            Keys custom = Keys.Control | Keys.Shift;
            foreach (Keys key in new[] { Keys.C, Keys.T, Keys.P, Keys.N, Keys.D1, Keys.Escape, Keys.Delete })
                Assert.True(!MainForm.AllowedKey(custom | key), "reserved shortcut " + key);
            Assert.True(MainForm.AllowedKey(custom | Keys.K), "valid shortcut");
            Assert.True(!MainForm.AllowedKey(Keys.K), "plain letter");
            Assert.True(!MainForm.AllowedKey(Keys.Alt | custom | Keys.K), "AltGr");
        }
        [Test]
        static void IconScaleBounds()
        {
            for (int p = 75; p <= 200; p += 5)
            {
                int small = MainForm.ThumbnailPixels(48, p);
                int middle = MainForm.ThumbnailPixels(96, p);
                int large = MainForm.ThumbnailPixels(256, p);
                Assert.True(small >= 32 && small < middle && middle < large && large <= 256, "icon limits " + p);
                Assert.True(MainForm.LogicalThumbnail(small,p) <= 64 && MainForm.LogicalThumbnail(middle,p) > 64, "view mapping " + p);
            }
        }
    }
}
