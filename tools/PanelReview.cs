using System;
using System.IO;
using System.Drawing;
using System.Windows.Forms;
using System.Reflection;
using System.Text;
using System.Collections.Generic;
namespace OrclFileExplorer {
    class Review {
        static void Test(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("pass "+name);}
        static BindingFlags flags=BindingFlags.Instance|BindingFlags.NonPublic;
        static object Call(object owner,string name,params object[] args){return owner.GetType().GetMethod(name, flags).Invoke(owner,args);}
        static object Field(object owner,string name){return owner.GetType().GetField(name, flags|BindingFlags.Public).GetValue(owner);}
        static void Pump(int n){for(int i=0;i<n;i++){Application.DoEvents();System.Threading.Thread.Sleep(20);}}
        [STAThread] static int Main() {
            string tmp=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
            try {
                Directory.CreateDirectory(tmp);
                string st=Path.Combine(tmp,"state.txt"), sc=Path.Combine(tmp,"shortcuts.txt");
                Environment.SetEnvironmentVariable("DUALPANE_STATE",st);
                Environment.SetEnvironmentVariable("DUALPANE_SHORTCUTS",sc);
                string root=Directory.CreateDirectory(Path.Combine(tmp,"Left")).FullName;
                string right=Directory.CreateDirectory(Path.Combine(tmp,"Right")).FullName;
                string child=Directory.CreateDirectory(Path.Combine(root,"Child")).FullName;
                string other=Directory.CreateDirectory(Path.Combine(right,"Child")).FullName;
                string a=Path.Combine(root,"\u0424\u0430\u0439\u043b.txt"), b=Path.Combine(root,"Test.txt");
                File.WriteAllText(a,"x");File.WriteAllText(b,"y");File.WriteAllText(sc,"");
                File.WriteAllText(st,"theme=2\nuiscale="+(Environment.GetEnvironmentVariable("ORCL_TEST_SCALE")??"125")+"\ntouch=1\ntreepane=0\nshortcuts=0\npanes=2\nrestoreitem="+a+"\npane0.tab=U|"+root+"\npane1.tab=U|"+right+"\npane2.tab=U|"+root+"\npane3.tab=U|"+right+"\nbinding=New tab|"+(int)(Keys.Control|Keys.Shift|Keys.K)+"\nhideviews=1\nhidethemes=1\n");
                Application.EnableVisualStyles();
                using(MainForm f = new MainForm()){
                    Pane l=f.Panes[0],r=f.Panes[1];
                    BrowserTab first=l.ActiveTab,second=r.ActiveTab;
                    Test(Util.SameFolder(first.SavedFolder,root)&&Util.SameFolder(second.SavedFolder,right),"loaded isolated session");
                    f.SetActivePane(l);Test(!MainForm.AllowedKey(Keys.Control|Keys.Shift|Keys.T),"076 built-in protected");Test((bool)Call(f,"CommandKey",Keys.Control|Keys.Shift|Keys.K)&&l.Tabs.Count==2,"074+076 loaded binding dispatch");
                    BrowserTab tab=l.ActiveTab;tab.Color=2;l.CloseTab(tab);
                    Test((bool)Call(f,"PanelShortcut",Keys.Control|Keys.Shift|Keys.T)&&l.ActiveTab.Color==2&&l.Tabs.Count==2,"060 restore shortcut");
                    tab=l.ActiveTab;l.ToggleLock(tab);
                    l.TransferTab(tab,r);
                    Test(l.Tabs.Count==1&&r.Tabs.Count==2&&tab.Pane==r&&tab.Locked&&r.ActiveTab==tab&&tab.Color==2,"067 transfer");
                    f.DuplicateTo(tab,l);
                    Test(l.ActiveTab!=tab&&l.ActiveTab.Color==2&&l.ActiveTab.Locked&&l.ActiveTab.SavedFolder==tab.SavedFolder,"068 independent copy");
                    BrowserTab copy=l.ActiveTab;
                    l.SwapWith(r);
                    Test(r.ActiveTab==copy&&l.ActiveTab==tab&&tab.Pane==l&&copy.Pane==r,"069 swap ownership");
                    using(ToolStripMenuItem m=f.PaneChoices("test",l,delegate(Pane p){}))Test(m.DropDownItems.Count==1&&m.DropDownItems[0].Text.Contains(root),"070 visible target");
                    f.SetHome(l,first);Test(File.Exists(st+".homes"),"063 saves home");
                    f.Shortcuts.Add(a,null,false); Test(f.Shortcuts.Entries.GetEnumerator().MoveNext(),"080 file stored");
                    f.Shortcuts.TestRemoveFirst();
                    Test(File.Exists(a),"080 shortcut removal preserves file");
                    TitleBar title=(TitleBar)Field(f,"titleBar");
                    Test(title.HideViews&&title.HideThemes,"075 toolbar prefs");
                    StringBuilder cmd=new StringBuilder();Call(f,"SaveCommands",cmd);
                    Test(cmd.ToString().Contains("binding=New tab"),"076 binding roundtrip");
                    Test(MainForm.ThumbnailPixels(96,200)==192&&MainForm.ThumbnailPixels(256,200)==256,"079 icon limits");
                    l.SwapWith(r);l.Select(0);r.Select(0);f.SetActivePane(l);
                    f.CreateControl();IntPtr h=f.Handle;
                    f.Opacity=0;f.ShowInTaskbar=false; f.Show();Pump(45);f.SetActivePane(l); title.HideViews=title.HideThemes=false; f.MinimumSize=new Size(500,500);f.Width=1350;Pump(10); title.FitButtons(); Console.WriteLine("scale left:"+title.ScaleButton.Left+" width:"+title.Width); Test(title.ScaleButton.Visible&&title.ScaleButton.Left>=0,"078 scale still visible");
                    l.ShowActive();r.ShowActive(); Pump(60);
                    Test(l.ActiveTab.Created&&r.ActiveTab.Created,"native views");
                    Test(l.ActiveTab.SelectedPaths(10).Contains(a),"077 restart restore from file");Test(l.ActiveTab.SelectPath(a,0x1d),"selection");Pump(10);
                    Console.WriteLine("view count "+l.ActiveTab.Count(Native.SVGIO_ALLVIEW)+" selected "+l.ActiveTab.Count(Native.SVGIO_SELECTION));Test(l.ActiveTab.SelectedPaths(10).Contains(a),"061 Unicode selection");
                    Test(l.ActiveTab.ViewPaths(10,true).Contains(child),"066 folder export includes directories");
                    StringBuilder saved=new StringBuilder();Call(f,"SaveScaleSelection",saved);
                    Test(saved.ToString().Contains(a),"077 saved selection");
                    Call(f,"Link",l,r);l.ActiveTab.Navigate(child);Pump(80);
                    Test(Util.SameFolder(r.ActiveTab.Folder,other),"073 linked navigation");
                    l.Nav(Native.SBSP_NAVIGATEBACK);Pump(60);
                    Test(Util.SameFolder(l.ActiveTab.Folder,root)&&Util.SameFolder(r.ActiveTab.Folder,right),"062/064 back");
                    l.Nav(Native.SBSP_NAVIGATEFORWARD);Pump(60);
                    Test(Util.SameFolder(l.ActiveTab.Folder,child),"064 forward");
                    Test(((List<string>)Field(f,"recentFolders")).Contains(child),"065 MRU");
                    BrowserTab live=l.ActiveTab;IntPtr original=live.ViewWindow();
                    l.TransferTab(live,r);Pump(25);
                    Test(live.Pane==r&&live.ViewWindow()==original&&Util.SameFolder(live.Folder,child),"067 live host and directory");
                    r.SwapWith(l);Pump(25);
                    Test(live.Pane==l&&live.ViewWindow()==original&&Util.SameFolder(live.Folder,child),"069 live swap");
                    Test(Field(f,"linkA")==null,"073 unlink on transfer");
                    f.SetPaneCount(4);Pump(20);
                    using(ToolStripMenuItem menu=f.PaneChoices("test",l,delegate(Pane p){}))Test(menu.DropDownItems.Count==3,"070 visible 4");
                    Pane third=f.Panes[2], fourth=f.Panes[3];
                    for(int i=1;i<=4;i++) {
                        Pane dest=f.Panes[i%4];
                        live.Pane.TransferTab(live,dest);
                        Pump(5);
                        Test(live.Pane==dest && dest.ActiveTab==live && live.ViewWindow()==original,"moving live tab to pane "+(i%4+1));
                        HashSet<BrowserTab> unique=new HashSet<BrowserTab>();
                        foreach(Pane pane in f.Panes) {
                            Test(pane.ActiveTab!=null,"pane has active tab");
                            foreach(BrowserTab current in pane.Tabs)
                                Test(current.Pane==pane && unique.Add(current),"one owner per tab");
                        }
                    }
                    BrowserTab sole=third.ActiveTab;
                    third.TransferTab(sole,fourth);Pump(5);
                    Test(third.ActiveTab!=null && third.ActiveTab!=sole,"source replacement when only tab moved");
                    fourth.CloseTab(sole);Pump(5);
                    Test(sole.Host.IsDisposed && !fourth.Tabs.Contains(sole),"moved tab closes cleanly");
                    Test((bool)Call(f,"PanelShortcut",Keys.Control|Keys.Shift|Keys.T),"restore after move");
                    Test(Util.SameFolder(fourth.ActiveTab.SavedFolder,root),"restored moved path");
                    Test(!(bool)Call(f,"PanelShortcut",Keys.Control|Keys.T),"new-tab key not consumed");
                    Test(!(bool)Call(f,"PanelShortcut",Keys.F5),"refresh key not consumed");
                    string absent=Directory.CreateDirectory(Path.Combine(root,"only-here")).FullName;
                    fourth.Select(fourth.ActiveIndex);
                    BrowserTab partner=third.AddTab(right,false,true);
                    Pump(15);
                    Call(f,"Link",fourth,third);
                    fourth.ActiveTab.Navigate(absent);
                    Pump(40);
                    Test(Field(f,"linkA")==null && !Directory.Exists(Path.Combine(right,"only-here")) &&
                         Util.SameFolder(partner.Folder,right),"missing linked child leaves partner intact");
                    f.SetPaneCount(1);Pump(20);
                    using(ToolStripMenuItem menu=f.PaneChoices("test",f.ActivePane,delegate(Pane p){}))Test(menu.DropDownItems.Count==0&&!menu.Enabled,"070 disable single");
                    Test(Native.ShellTransfer(IntPtr.Zero,new[]{a,b},right,false)&&File.Exists(Path.Combine(right,"\u0424\u0430\u0439\u043b.txt"))&&File.Exists(Path.Combine(right,"Test.txt")),"071 shell multicopy");
                    Test(Native.ShellTransfer(IntPtr.Zero,new[]{a,b},other,true)&&File.Exists(Path.Combine(other,"\u0424\u0430\u0439\u043b.txt"))&&!File.Exists(a)&&!File.Exists(b),"072 shell multimove");
                    f.SetPaneCount(4);Pump(20);
                    f.Close();Pump(5);
                    Test(f.IsDisposed && !live.Created && File.ReadAllText(st).Contains("panes=4"),"save and close four panes");
                }
                return 0;
            }catch(Exception ex){Console.WriteLine(ex.ToString());return 2;}
            finally { try { Directory.Delete(tmp,true); } catch (IOException) { Console.WriteLine("Check test artifacts in "+tmp); } }
        }
    }
}
