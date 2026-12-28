using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Reflection;
using System.Linq;
namespace OrclFileExplorer
{
    class PlaybackReview
    {
        static void Pump(int n)
        {
            for(int i=0;i<n;i++){Application.DoEvents();System.Threading.Thread.Sleep(20);}
        }
        const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Instance;
        static object Get(object obj,string field){return obj.GetType().GetField(field,Flags).GetValue(obj);}
        static void Check(bool ok,string label){if(!ok)throw new Exception(label);Console.WriteLine("pass "+label);}
        [STAThread] static void Main()
        {
            string root = Path.Combine(Path.GetTempPath(),"OrclFX-qa-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                string state = Path.Combine(root,"state.txt");
                Environment.SetEnvironmentVariable("DUALPANE_STATE",state);
                Environment.SetEnvironmentVariable("DUALPANE_SHORTCUTS",Path.Combine(root,"links.txt"));
                string folder=Directory.CreateDirectory(Path.Combine(root,"Pictures")).FullName;
                string other=Directory.CreateDirectory(Path.Combine(root,"Target")).FullName;
                string gif=Path.Combine(folder,"animation.gif"), png=Path.Combine(folder,"still.png");
                // Two pixels over time, black then white, 80 ms and 120 ms.
                string hex="47494638396101000100800000000000ffffff21f90400080000002c000000000100010000020244010021f904000c0000002c00000000010001000002024c01003b";
                File.WriteAllBytes(gif,Enumerable.Range(0,hex.Length/2).Select(i=>Convert.ToByte(hex.Substring(2*i,2),16)).ToArray());
                using(var b=new Bitmap(150,90)) b.Save(png,System.Drawing.Imaging.ImageFormat.Png);
                File.WriteAllText(state,"theme=2\nwindow=0,0,1300,700\npanes=2\nshortcuts=0\ntreepane=0\npane0.tab=U|"+folder+"\npane1.tab=U|"+other);
                Application.EnableVisualStyles();
                using(MainForm f = new MainForm())
                {
                    f.Show();Pump(60);
                    BrowserTab t=f.Panes[0].ActiveTab;
                    using (var q=new QuickLook(f,t,gif))
                    {
                        q.Show(f);Pump(30);
                        Check((int)Get(q,"frameCount")==2 && ((Timer)Get(q,"frames")).Enabled,"GIF running");
                        int start=(int)Get(q,"frame");
                        bool changed=false;
                        for(int i=0;i<20;i++){Pump(1);if ((int)Get(q,"frame")!=start)changed=true;}
                        Check(changed,"frame progression");
                        q.ShowFile(png);Pump(10);
                        Check(Get(q,"gif")==null && !((Timer)Get(q,"frames")).Enabled,"frame cleanup");
                        q.ShowFile(gif);q.ShowFile(png);Pump(10);
                        Check(Get(q,"gif")==null,"late decoder discarded");
                        using(var answer=new Timer { Interval=350 })
                        {
                            answer.Tick+=delegate {
                                answer.Stop();
                                foreach(Form dialog in Application.OpenForms)
                                    if(dialog.Text=="Slideshow"){dialog.DialogResult=DialogResult.OK;return;}
                            };
                            answer.Start();
                            q.HandleKey(Keys.S,IntPtr.Zero,false);
                        }
                        Check((bool)Get(q,"playing"),"slideshow starts");
                        q.HandleKey(Keys.S,IntPtr.Zero,false);
                        Check((bool)Get(q,"paused"),"pause");
                        q.HandleKey(Keys.S,IntPtr.Zero,false);
                        Check(!(bool)Get(q,"paused"),"resume");
                        q.HandleKey(Keys.Escape,IntPtr.Zero,false);
                        Check(!(bool)Get(q,"playing") && !q.IsDisposed,"escape stops");
                        q.Close();
                    }
                    using (var timer=new Timer { Interval=650 })
                    {
                        int step=0;
                        timer.Tick+=delegate {
                            var box=Application.OpenForms.OfType<FileToolsDialog>().FirstOrDefault();
                            if(box==null || ++step>8)throw new Exception("Missing results dialog");
                            if(!box.Grid.Enabled)return;
                            if(step==1) {
                                Check(box.Grid.Items.Count==2,"quick filter initial items");
                                box.Inputs.Controls.OfType<TextBox>().Last().Text="*.png";
                            } else if(box.Grid.Items.Count==1) {
                                Check(box.Grid.Items[0].Text=="still.png","live mask");
                                timer.Stop();box.Close();
                            }
                        };
                        timer.Start();
                        typeof(MainForm).GetMethod("ToolFind",Flags).Invoke(f,new object[]{true});
                    }
                    f.Close();
                }
            }
            finally { Directory.Delete(root,true); }
        }
    }
}
