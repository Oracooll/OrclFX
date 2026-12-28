// Capture only the test windows. No desktop capture and no real locations in the sample tabs.
using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Reflection;
using System.Runtime.InteropServices;
namespace OrclFileExplorer
{
    class Showcase
    {
        [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr handle, IntPtr target, uint flags);
        [DllImport("user32.dll")] static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        static void Pump(int n)
        {
            for(int i=0;i<n;i++){Application.DoEvents(); System.Threading.Thread.Sleep(20);}
        }
        static void Capture(Form f, string name)
        {
            using (var b = new Bitmap(f.Width, f.Height))
            using (var g = Graphics.FromImage(b))
            {
                IntPtr dc = g.GetHdc();
                try { if(!PrintWindow(f.Handle,dc,2)) throw new IOException("Cannot capture "+name); }
                finally { g.ReleaseHdc(dc); }
                b.Save(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name+".png"),ImageFormat.Png);
            }
        }
        [STAThread] static void Main()
        {
            string root = Path.Combine(Path.GetTempPath(), "OrclFX-demo-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                SetThreadDpiAwarenessContext(new IntPtr(-4));
                Application.EnableVisualStyles();
                string state = Path.Combine(root,"state.txt");
                Environment.SetEnvironmentVariable("DUALPANE_STATE",state);
                Environment.SetEnvironmentVariable("DUALPANE_SHORTCUTS",Path.Combine(root,"links.txt"));
                string config = "theme=2\nwindow=0,0,1800,880\nactivepane=1\npanes=3\ntreepane=0\nshortcuts=0\npreview=0\ndefaultview=4/16\n";
                string[] folders = { "Projects", "Design", "Exports", "Archive", "Media", "Studio" };
                for(int i=0;i<folders.Length;i++)
                {
                    string dir = Directory.CreateDirectory(Path.Combine(root,folders[i])).FullName;
                    config += "pane"+(i%3)+".tab="+(i==0?"L":"U")+"|"+dir+"\n";
                }
                string[] samples = { "Atlas|Berlin|Cobalt|Discovery|Florence|Horizon|Island|Kyoto|Lima|Oslo|Prague|Studio",
                    "Brand assets|Fonts|Illustrations|Icons|Logos|Mockups|Photography|References|Textures|Typography",
                    "Campaign|Digital|Final artwork|Print|Social|Video|Web" };
                for(int i=0;i<3;i++)
                {
                    int j=0;
                    foreach(string item in samples[i].Split('|'))
                    {
                        string dir=Directory.CreateDirectory(Path.Combine(root,folders[i],item)).FullName;
                        Directory.SetLastWriteTime(dir,new DateTime(2026,11,26,10,30,0).AddHours(-17*j++));
                    }
                }
                File.WriteAllText(state,config);
                using (MainForm f = new MainForm())
                {
                    f.Show(); Pump(125);
                    f.SetActivePane(f.Panes[1]); Pump(12);
                    Capture(f,"workspace");
                    using (var timer=new Timer { Interval=550 })
                    {
                        timer.Tick+=delegate {
                            timer.Stop();
                            foreach(Form box in Application.OpenForms)
                            {
                                if (box.Text!="Command palette") continue;
                                foreach(Control c in box.Controls) if(c is TextBox) c.Text="pane";
                                box.Refresh();
                                Capture(box,"palette");
                                box.DialogResult=DialogResult.Cancel;
                                return;
                            }
                            throw new Exception("Missing palette");
                        };
                        timer.Start();
                        typeof(MainForm).GetMethod("Palette",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(f,new object[]{false});
                    }
                    f.SetPaneCount(2); Pump(30);
                    Capture(f,"dual");
                    f.Close();
                }
            }
            finally { Directory.Delete(root,true); }
        }
    }
}
