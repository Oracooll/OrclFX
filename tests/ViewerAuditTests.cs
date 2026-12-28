using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;

namespace OrclFileExplorer.Tests
{
    static class ViewerAuditTests
    {
        [Test] static void P095FrameAndTiming()
        {
            Assert.Equal(100, QuickLook.Delay(null, 0), "absent delay");
            Assert.Equal(100, QuickLook.Delay(new byte[3], 0), "short delay");
            Assert.Equal(100, QuickLook.Delay(new byte[4], -1), "bad index");
            Assert.Equal(80, QuickLook.Delay(new byte[] {4,0,0,0,8,0,0,0}, 1), "next frame");
            Assert.Equal(655350, QuickLook.Delay(BitConverter.GetBytes(int.MaxValue), 0), "bounded");
            using (var view = new ImageView { Size = new Size(200,100) })
            {
                view.SetImage(new Bitmap(100,50), new Size(100,50), null);
                view.ZoomBy(3, view.Centre, false);
                float zoom = view.Zoom;
                view.ReplaceFrame(new Bitmap(100,50));
                Assert.Equal(zoom, view.Zoom, "frame preserves zoom");
            }
        }

        [Test] static void P096SlideshowFileSelection()
        {
            Assert.True(Pictures.IsPictureKind("a.GIF"), "animated images");
            Assert.True(Pictures.IsPictureKind("b.JPeG"), "case");
            Assert.True(!Pictures.IsPictureKind("a.gif.tmp"), "suffix");
            Assert.True(!Pictures.IsPictureKind("photo.txt"), "skip other files");
            Assert.True(!Pictures.IsPictureKind("doc"), "skip extensionless");
        }

        [Test] static void P097TwoImages()
        {
            using (var d = new TempDir())
            {
                string a = Path.Combine(d.Path, "a.png"), b = Path.Combine(d.Path, "b.png");
                using (var i = new Bitmap(50,60)) i.Save(a, System.Drawing.Imaging.ImageFormat.Png);
                using (var i = new Bitmap(200,100)) i.Save(b, System.Drawing.Imaging.ImageFormat.Png);
                var left = Pictures.LoadEx(a, new Size(4096,4096), false);
                var right = Pictures.LoadEx(b, new Size(4096,4096), false);
                try
                {
                    Assert.True(left != null && right != null, "available");
                    Assert.Equal(new Size(50,60), left.Original, "left");
                    Assert.Equal(new Size(200,100), right.Original, "right");
                    File.Delete(a); File.Delete(b);
                    Assert.True(!File.Exists(a) && !File.Exists(b), "not locked");
                    Assert.True(Pictures.LoadEx(a, new Size(4096,4096), false) == null, "unavailable");
                }
                finally
                {
                    if (left != null) left.Bitmap.Dispose();
                    if (right != null) right.Bitmap.Dispose();
                }
            }
        }

        [Test] static void P098RelativeZoom()
        {
            using (var a = new ImageView { Size = new Size(400,200), Enlarge = true })
            using (var b = new ImageView { Size = new Size(400,200), Enlarge = true })
            {
                a.SetImage(new Bitmap(40,20), new Size(400,200), null);
                b.MatchView(a);
                Assert.True(!b.HasImage, "ignore unloaded view");
                b.SetImage(new Bitmap(80,40), new Size(800,400), null);
                int notifications = 0;
                b.ZoomChanged += delegate { notifications++; };
                b.MatchView(a);
                Assert.True(b.IsFit, "fit");
                a.ZoomBy(2, a.Centre, false);
                b.MatchView(a);
                Assert.True(!b.IsFit, "link");
                Assert.Near(a.Zoom / 2, b.Zoom, "relative zoom");
                Assert.Equal(0, notifications, "no feedback");
            }
        }
    }
}
