using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Windows.Forms;

namespace OrclFileExplorer
{
    partial class QuickLook
    {
        readonly Timer frames = new Timer(), slides = new Timer();
        Image gif;
        MemoryStream gifBytes;
        byte[] frameDelays;
        int frame, frameCount, generation;
        bool playing, paused;
        static int slideSeconds = 4;

        internal static int Delay(byte[] times, int index)
        {
            if (times == null || index < 0 || index >= times.Length / 4) return 100;
            int ticks = BitConverter.ToInt32(times, index * 4);
            return ticks <= 0 ? 100 : Math.Min(ticks, 65535) * 10;
        }

        void StopFrames()
        {
            generation++;
            frames.Stop();
            if (gif != null) gif.Dispose();
            if (gifBytes != null) gifBytes.Dispose();
            gif = null; gifBytes = null; frameDelays = null;
        }

        async void AnimateGif(string file)
        {
            int id = generation;
            try
            {
                byte[] bytes = await System.Threading.Tasks.Task.Run(delegate {
                    FileInfo info = new FileInfo(file);
                    if (ToolJob.Placeholder(info.Attributes) || info.Length > 32 * 1024 * 1024) return null;
                    return File.ReadAllBytes(file);
                });
                if (id != generation || IsDisposed || bytes == null || !ViewerOn) return;
                gifBytes = new MemoryStream(bytes, false);
                gif = Image.FromStream(gifBytes);
                if (gif.RawFormat.Guid != ImageFormat.Gif.Guid || (long)gif.Width * gif.Height > 16000000 ||
                    (frameCount = gif.GetFrameCount(FrameDimension.Time)) < 2) { StopFrames(); return; }
                frame = 0;
                try { frameDelays = gif.GetPropertyItem(0x5100).Value; } catch (ArgumentException) { }
                image.SetImage(new Bitmap(gif), gif.Size, null);
                onScreen = file;
                frames.Interval = Delay(frameDelays, 0);
                frames.Start();
            }
            catch (Exception ex) { if (id == generation && !IsDisposed) { StopFrames(); Program.Trace(ex.Message); } }
        }

        void InitPlayback()
        {
            frames.Tick += delegate {
                if (gif == null || !ViewerOn || !Visible) return;
                try
                {
                    frame = (frame + 1) % frameCount;
                    gif.SelectActiveFrame(FrameDimension.Time, frame);
                    image.ReplaceFrame(new Bitmap(gif));
                    frames.Interval = Delay(frameDelays, frame);
                }
                catch (Exception ex) { StopFrames(); Program.Trace(ex.Message); }
            };
            slides.Tick += delegate {
                if (Form.ActiveForm != this || !playing || paused) return;
                if (files == null || files.Count == 0) { EndSlides(); return; }
                int index = files.FindIndex(Same(path));
                for (int j = 1; j <= files.Count; j++)
                {
                    string next = files[(index + j) % files.Count];
                    if (Pictures.IsPictureKind(next) && next != path) { Go(next); return; }
                }
                EndSlides();
            };
        }

        void EndSlides()
        {
            slides.Stop(); playing = paused = false; UpdateTitle();
        }
        bool PlaybackKey(Keys key, bool repeat)
        {
            if (playing && key == Keys.Escape) { if (!repeat) EndSlides(); return true; }
            if (key != Keys.S || !ViewerOn) return false;
            if (repeat) return true;
            if (!playing)
            {
                string seconds = InputBox.Ask(this, "Slideshow", "Seconds per picture (1–600). S pauses, Esc stops.", slideSeconds.ToString());
                int n;
                if (seconds == null) return true;
                if (!int.TryParse(seconds, out n) || n < 1 || n > 600)
                { MessageBox.Show(this, "Enter a whole number from 1 to 600."); return true; }
                slideSeconds = n; slides.Interval = n * 1000; playing = true;
            }
            else paused = !paused;
            slides.Enabled = !paused;
            UpdateTitle();
            return true;
        }
    }
}
