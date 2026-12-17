using System;
using System.IO;
using System.Drawing;
using System.Diagnostics;
using System.Linq;
using System.Windows.Forms;
using System.Runtime.InteropServices;
partial class Desk {
 Panel sidePanel;
 Expansion engine;
 NotifyIcon tray;
 bool exiting,registered;
 SwitchButton toggle;
 SwitchItem toggleMenu;
 Icon normalIcon,pauseIcon;
 Timer guard;
 [DllImport("user32.dll")]static extern bool RegisterHotKey(IntPtr hwnd,int id,uint modifiers,uint key);
 [DllImport("user32.dll")]static extern bool UnregisterHotKey(IntPtr hwnd,int id);
 [DllImport("user32.dll")]static extern bool SetForegroundWindow(IntPtr h);
 static readonly int RestoreMessage=RegisterWindowMessage("ReplyNest.Restore.1");
 [DllImport("user32.dll")]static extern int RegisterWindowMessage(string name);
 [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,int msg,IntPtr a,IntPtr b);
 static void RaiseExisting(){PostMessage(new IntPtr(65535),RestoreMessage,IntPtr.Zero,IntPtr.Zero);}
 protected override void WndProc(ref Message m){
  if(m.Msg==RestoreMessage&&RestoreMessage!=0&&tray!=null)RestoreDesk();
  if(m.Msg==0x312&&m.WParam.ToInt32()==81&&engine!=null)Picker();
  base.WndProc(ref m);
 }
 void RestoreDesk(){Show();WindowState=FormWindowState.Normal;Activate();BringToFront();}
 static bool OtherEngine(){
  foreach(var p in Process.GetProcessesByName("espansod"))using(p){
   try{if(p.SessionId==Process.GetCurrentProcess().SessionId)return true;}catch(InvalidOperationException){}
  }
  return false;
 }
 void SetRunning(bool on){
  string reason="";
  if(on&&OtherEngine()){on=false;reason="Espanso 正在執行，請先關閉";}
  try{if(on)engine.Start();else engine.Stop();}catch(Exception e){reason=e.Message;}
  toggle.Checked=toggleMenu.Checked=engine.Running;
  toggle.AccessibleDescription=toggleMenu.AccessibleDescription=engine.Running?"已啟用，按一下暫停":"已暫停，按一下啟用";
  tray.Icon=engine.Running?normalIcon:pauseIcon;
  tray.Text=engine.Running?"ReplyNest · 展開中":"ReplyNest · 已暫停";
  speed.Text=engine.Running?"— ms":"已暫停";
  if(reason!=""){speed.Text=reason;tray.ShowBalloonTip(3000,"ReplyNest",reason,ToolTipIcon.Info);}
 }
 void InitTray(){
  engine=new Expansion(this,delegate(string s){speed.Text=s;if(tray!=null)tray.ShowBalloonTip(2200,"ReplyNest",s,ToolTipIcon.Info);});
  engine.Load(lib.Rows);
  normalIcon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
  using(var stream=typeof(Desk).Assembly.GetManifestResourceStream("Paused.ico"))pauseIcon=new Icon(stream,32,32);
  Icon=normalIcon;
  var menu=new ContextMenuStrip{Font=Face(14),ShowImageMargin=false};
  menu.Items.Add("開啟話術窩",null,delegate{RestoreDesk();});
  lookup=new ToolStripMenuItem("搜尋話術");menu.Items.Add(lookup);
  lookup.Click+=delegate{BeginInvoke((Action)delegate{Picker(true);});};
  menu.Items.Add("批次匯入",null,delegate{RestoreDesk();ImportRows();});
  menu.Items.Add(new ToolStripSeparator());
  toggleMenu=new SwitchItem("自動展開");menu.Items.Add(toggleMenu);
  toggleMenu.Click+=delegate{SetRunning(!engine.Running);};
  var settings=new ToolStripMenuItem("設定");menu.Items.Add(settings);
  var startup=new SwitchItem("登入時啟動");
  string shortcut=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"ReplyNest.lnk");
  startup.Checked=File.Exists(shortcut);settings.DropDownItems.Add(startup);
  startup.Click+=delegate{
   try{
    dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
    dynamic link=shell.CreateShortcut(shortcut);
    if(File.Exists(shortcut)){
     if(!String.Equals((string)link.TargetPath,Application.ExecutablePath,StringComparison.OrdinalIgnoreCase))throw new Exception("捷徑由其他程式建立。");
     File.Delete(shortcut);
    }else{link.TargetPath=Application.ExecutablePath;link.Arguments="--tray";link.Save();}
    startup.Checked=File.Exists(shortcut);
   }catch(Exception e){MessageBox.Show(e.Message);}
  };
  settings.DropDownItems.Add("開啟話術資料夾",null,delegate{Process.Start(Path.GetDirectoryName(Library.Live));});
  menu.Items.Add(new ToolStripSeparator());
  menu.Items.Add("結束 ReplyNest",null,delegate{RestoreDesk();exiting=true;Close();});
  StyleMenu((ToolStripDropDownMenu)settings.DropDown,176);
  StyleMenu(menu,224);
  menu.Items[menu.Items.Count-1].ForeColor=Color.FromArgb(161,54,61);
  tray=new NotifyIcon{ContextMenuStrip=menu,Icon=normalIcon,Text="ReplyNest",Visible=true};
  tray.DoubleClick+=delegate{RestoreDesk();};
  toggle=Put(sidePanel,new SwitchButton{Font=Face(14,true),ForeColor=Ink},20,571,121,40,"自動展開");
  toggle.Click+=delegate{SetRunning(!engine.Running);};
  var more=Btn(sidePanel,"選單 ▴",238,571,86,Mist,Ink);
  more.Click+=delegate{menu.Show(more,more.Width-menu.Width,-menu.Height-4);};
  registered=RegisterHotKey(Handle,81,0x4003,32);
  lookup.ShortcutKeyDisplayString=registered?"Ctrl+Alt+Space":"快捷鍵已占用";
  if(!registered){status.Text="快捷鍵已占用";shortcutText.Text="搜尋快捷鍵已占用，請改用選單";}
  SetRunning(true);
  guard=new Timer{Interval=15000};
  guard.Tick+=delegate{if(engine.Running&&OtherEngine())SetRunning(true);};guard.Start();
  Resize+=delegate{if(WindowState==FormWindowState.Minimized)Hide();};
  FormClosing+=delegate(object o,FormClosingEventArgs e){
   if(!exiting&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();return;}
   if(e.CloseReason==CloseReason.UserClosing&&!LeaveEdit()){e.Cancel=true;exiting=false;}
  };
  FormClosed+=delegate{guard.Dispose();if(registered)UnregisterHotKey(Handle,81);tray.Visible=false;tray.Dispose();menu.Dispose();engine.Dispose();pauseIcon.Dispose();normalIcon.Dispose();};
  if(Environment.GetCommandLineArgs().Contains("--tray"))Hide();
 }
}
