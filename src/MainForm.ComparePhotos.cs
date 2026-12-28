using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace OrclFileExplorer
{
    partial class MainForm
    {
        void ComparePhotos()
        {
            BrowserTab t = ActivePane.ActiveTab;
            if (t == null || !t.Created) return;
            var files = t.SelectedPaths(3);
            if (files.Count != 2 || !files.TrueForAll(Pictures.IsPictureKind))
            {
                Notice("Select two picture files to compare.");
                return;
            }
            using (Form f = new Form())
            {
                StyleDialog(f);
                f.Text = "OrclFX   /   Compare pictures";
                f.Font = Font;
                f.BackColor = Theme.Menu;
                f.ForeColor = Theme.Text;
                f.StartPosition = FormStartPosition.CenterParent;
                Rectangle work = Screen.FromControl(this).WorkingArea;
                f.Size = new Size(work.Width * 9 / 10, work.Height * 4 / 5);
                f.KeyPreview = true;
                f.KeyDown += delegate(object sender, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) f.Close(); };
                CheckBox linked = new CheckBox { Text = "Link zoom and pan", Checked = true, Dock = DockStyle.Top, Height = Native.Px(38) };
                TableLayoutPanel table = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 1, ColumnCount = 2 };
                int readyViews = 0;
                ImageView[] views = new ImageView[2];
                for (int i = 0; i < 2; i++)
                {
                    table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
                    Panel panel = new Panel { Dock = DockStyle.Fill };
                    Label name = new Label { Dock = DockStyle.Top, Text = Path.GetFileName(files[i]), AutoEllipsis = true,
                        Height = Native.Px(34), UseMnemonic = false };
                    ImageView view = views[i] = new ImageView { Dock = DockStyle.Fill, Enlarge = true };
                    panel.Controls.Add(view); panel.Controls.Add(name);
                    table.Controls.Add(panel, i, 0);
                    string file = files[i];
                    f.Shown += async delegate {
                        Pictures.PictureData data = null;
                        try
                        {
                            data = await System.Threading.Tasks.Task.Run(delegate { return Pictures.LoadEx(file, new Size(4096,4096), false); });
                            if (view.IsDisposed || !f.Visible) return;
                            if (data == null) { name.Text += "  (unavailable)"; return; }
                            name.Text += "    " + data.Original.Width + " × " + data.Original.Height;
                            view.SetImage(data.Bitmap, data.Original, data.Info);
                            data = null;
                            if (++readyViews == 2 && linked.Checked) view.MatchView(view == views[0] ? views[1] : views[0]);
                        }
                        catch (Exception ex) { if (!name.IsDisposed) name.Text = ex.Message; }
                        finally { if (data != null) PictureLoader.Dispose(data); }
                    };
                }
                for (int i = 0; i < 2; i++)
                {
                    ImageView from = views[i], to = views[1-i];
                    Action sync = delegate { if (linked.Checked && readyViews == 2) to.MatchView(from); };
                    from.ZoomChanged += sync;
                    from.PanChanged += sync;
                    from.WheelStepped += delegate(int dir) { from.ZoomBy(dir > 0 ? 0.8f : 1.25f, from.Centre); };
                    from.DoubleClicked += delegate { from.ToggleActualSize(from.Centre); };
                }
                linked.CheckedChanged += delegate { if (linked.Checked) views[1].MatchView(views[0]); };
                f.Controls.Add(table); f.Controls.Add(linked);
                f.ShowDialog(this);
            }
        }
    }
}
