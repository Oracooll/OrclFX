using System;
using System.Drawing;
using System.Windows.Forms;

namespace OrclFileExplorer
{
    partial class MainForm
    {
        int scaleWanted, wheelRemainder;
        readonly Timer scaleDelay = new Timer { Interval = 650 };
        readonly Timer menuDelay = new Timer { Interval = SystemInformation.DoubleClickTime };

        void InitScale()
        {
            ShowScale(TextStyle.Scale);
            titleBar.Smaller.Click += delegate { SetScale(scaleWanted - TextStyle.ScaleStep); };
            titleBar.Larger.Click += delegate { SetScale(scaleWanted + TextStyle.ScaleStep); };
            titleBar.Smaller.MouseDoubleClick += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) SetScale(scaleWanted - TextStyle.ScaleStep); };
            titleBar.Larger.MouseDoubleClick += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) SetScale(scaleWanted + TextStyle.ScaleStep); };
            titleBar.ScaleButton.Click += delegate { menuDelay.Start(); };
            titleBar.ScaleButton.MouseDoubleClick += delegate(object sender, MouseEventArgs e) { if (e.Button == MouseButtons.Left) SetScale(100); };
            menuDelay.Tick += delegate { menuDelay.Stop(); if (ActiveForm == this) ScaleMenu(); };
            scaleDelay.Tick += delegate
            {
                if (ActiveForm != this || menuDelay.Enabled) return;
                scaleDelay.Stop();
                RequestRebuild(TextSizeWanted, TextWeightWanted, TouchWanted, "interface scale");
            };
            Disposed += delegate { scaleDelay.Dispose(); menuDelay.Dispose(); };
        }

        void ShowScale(int value)
        {
            scaleWanted = value;
            titleBar.ScaleButton.Glyph = value + "%";
            titleBar.ScaleButton.Invalidate();
            titleBar.Smaller.Enabled = value > TextStyle.MinScale;
            titleBar.Larger.Enabled = value < TextStyle.MaxScale;
        }

        void SetScale(int value)
        {
            menuDelay.Stop();
            value = TextStyle.NormalizeScale(value);
            if (value == scaleWanted || restarting) return;
            ShowScale(value);
            scaleDelay.Stop();
            scaleDelay.Start();
        }

        bool ScaleKey(Keys key, bool shift)
        {
            if (key == Keys.Oemplus || key == Keys.Add) SetScale(scaleWanted + TextStyle.ScaleStep);
            else if (!shift && (key == Keys.OemMinus || key == Keys.Subtract)) SetScale(scaleWanted - TextStyle.ScaleStep);
            else if (!shift && (key == Keys.D0 || key == Keys.NumPad0)) SetScale(100);
            else return false;
            return true;
        }

        bool ScaleWheel(ref Message m)
        {
            if (ActiveForm != this) return false;
            Control hit = titleBar.GetChildAtPoint(titleBar.PointToClient(Cursor.Position));
            if (hit != titleBar.ScaleButton && hit != titleBar.Smaller && hit != titleBar.Larger) return false;
            wheelRemainder += (short)(m.WParam.ToInt64() >> 16);
            SetScale(scaleWanted + wheelRemainder / 120 * TextStyle.ScaleStep);
            wheelRemainder %= 120;
            return true;
        }

        void ScaleMenu()
        {
            bool pending = scaleDelay.Enabled;
            scaleDelay.Stop();
            ContextMenuStrip menu = NewMenu();
            ToolStripItem caption = menu.Items.Add("Interface scale  " + scaleWanted + "%");
            caption.Enabled = false;
            TrackBar slider = new TrackBar {
                Minimum = TextStyle.MinScale / TextStyle.ScaleStep, Maximum = TextStyle.MaxScale / TextStyle.ScaleStep,
                Value = scaleWanted / TextStyle.ScaleStep, TickFrequency = 5, Width = Native.Px(190)
            };
            slider.ValueChanged += delegate { caption.Text = "Interface scale  " + slider.Value * TextStyle.ScaleStep + "%"; };
            menu.Items.Add(new ToolStripControlHost(slider));
            menu.Items.Add(new ToolStripSeparator());
            foreach (int preset in new int[] { 75, 90, 100, 110, 125, 150, 175, 200 })
            {
                int target = preset;
                ToolStripMenuItem item = new ToolStripMenuItem(target == 100 ? "100%  (Ctrl+0)" : target + "%");
                item.Checked = target == scaleWanted;
                item.Click += delegate { SetScale(target); };
                menu.Items.Add(item);
            }
            menu.Closed += delegate(object sender, ToolStripDropDownClosedEventArgs e)
            {
                if (e.CloseReason != ToolStripDropDownCloseReason.Keyboard && e.CloseReason != ToolStripDropDownCloseReason.ItemClicked)
                    SetScale(slider.Value * TextStyle.ScaleStep);
                if (pending) scaleDelay.Start();
            };
            slider.MouseUp += delegate { menu.Close(); };
            slider.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) menu.Close(); };
            menu.Show(titleBar.ScaleButton, new Point(0, titleBar.Height));
        }
    }
}
