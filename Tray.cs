using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class Desk {
 Panel sidePanel;
 SwitchButton toggle;
 bool running;
 const int Reload=0x8004, Toggle=0x8005, Query=0x8006, SearchCopy=0x8008;
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern IntPtr FindWindow(string name,string title);
 [DllImport("user32.dll")]static extern bool PostMessage(IntPtr h,int msg,IntPtr w,IntPtr l);
 [DllImport("user32.dll",CharSet=CharSet.Unicode)]static extern int RegisterWindowMessage(string name);
 [DllImport("user32.dll")]static extern IntPtr SendMessageTimeout(IntPtr h,int msg,IntPtr w,IntPtr l,int flags,int timeout,out IntPtr result);
 [DllImport("user32.dll")]static extern uint GetWindowThreadProcessId(IntPtr h,out uint pid);
 [DllImport("user32.dll")]static extern bool AllowSetForegroundWindow(uint pid);
 static void OpenCopySearch(){
  var h=Core;
  uint pid;
  if(h==IntPtr.Zero||GetWindowThreadProcessId(h,out pid)==0||pid==0)return;
  AllowSetForegroundWindow(pid);
  PostMessage(h,SearchCopy,IntPtr.Zero,IntPtr.Zero);
 }
 static readonly int Restore=RegisterWindowMessage("ReplyNest.Editor.Restore.2");
 static IntPtr Core {get{return FindWindow("ReplyNest.Core.2",null);}}
 static void Notify(int msg){
  var h=Core;
  if(h!=IntPtr.Zero)PostMessage(h,msg,IntPtr.Zero,IntPtr.Zero);
 }
 protected override void WndProc(ref Message m){
  if(m.Msg==Restore&&Restore!=0&&Visible&&Enabled){
   WindowState=FormWindowState.Normal;Activate();BringToFront();
   if(m.WParam.ToInt32()==3)BeginInvoke((Action)ImportRows);
   if(m.WParam.ToInt32()==8)BeginInvoke((Action)ConfigureTrigger);
  }
  base.WndProc(ref m);
 }
 static void ConfigureStartup(){
  string shortcut=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"ReplyNest.lnk");
  string target=Path.Combine(Application.StartupPath,"ReplyNest.exe");
  dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
  dynamic link=shell.CreateShortcut(shortcut);
  if(File.Exists(shortcut)){
   if(!String.Equals((string)link.TargetPath,target,StringComparison.OrdinalIgnoreCase))throw new Exception("捷徑由其他程式建立。");
   File.Delete(shortcut);
  }else{link.TargetPath=target;link.Arguments="--tray";link.Save();}
 }
 void SyncState(){
  IntPtr result;
  var h=Core;
  bool on=h!=IntPtr.Zero&&SendMessageTimeout(h,Query,IntPtr.Zero,IntPtr.Zero,2,100,out result)!=IntPtr.Zero&&result.ToInt32()==2;
  if(on!=running||toggle.Enabled!=(h!=IntPtr.Zero))DisplayState(on,h!=IntPtr.Zero);
 }
 void DisplayState(bool on,bool connected){
  running=toggle.Checked=on;toggle.Enabled=connected;
  toggle.AccessibleDescription=on?"已啟用，按一下暫停":"已暫停，按一下啟用";
  speed.Text=on?"— ms":connected?"已暫停":"引擎未連線";
 }
 ContextMenuStrip editorMenu;
 bool exitFromMenu;
 void InitEditorMenu(SoftButton more){
  var menu=editorMenu=new ContextMenuStrip{ShowImageMargin=false,AutoClose=true};
  menu.Items.Add("開啟話術窩",null,delegate{search.Focus();});
  var lookup=new ToolStripMenuItem("搜尋話術"){ShortcutKeyDisplayString="Ctrl+Alt+Space"};
  menu.Items.Add(lookup);
  lookup.Click+=delegate{BeginInvoke((Action)OpenCopySearch);};
  menu.Items.Add("批次匯入",null,delegate{BeginInvoke((Action)ImportRows);});
  menu.Items.Add(new ToolStripSeparator());
  var expand=new SwitchItem("自動展開");
  menu.Items.Add(expand);
  expand.Click+=delegate{Notify(Toggle);};
  var settings=new ToolStripMenuItem("設定");
  menu.Items.Add(settings);
  settings.DropDownItems.Add("觸發符號…",null,delegate{BeginInvoke((Action)ConfigureTrigger);});
  var startup=new SwitchItem("登入時啟動");
  settings.DropDownItems.Add(startup);
  settings.DropDownOpening+=delegate{
   startup.Checked=File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"ReplyNest.lnk"));
  };
  startup.Click+=delegate{BeginInvoke((Action)delegate{
   try{ConfigureStartup();}catch(Exception e){MessageBox.Show(e.Message,"登入時啟動");}
  });};
  settings.DropDownItems.Add("開啟話術資料夾",null,delegate{
   BeginInvoke((Action)delegate{Process.Start(Path.GetDirectoryName(Library.Live));});
  });
  menu.Items.Add(new ToolStripSeparator());
  var quit=menu.Items.Add("結束 ReplyNest",null,delegate{
   BeginInvoke((Action)delegate{exitFromMenu=true;Close();});
  });
  StyleMenu((ToolStripDropDownMenu)settings.DropDown,176);
  StyleMenu(menu,224);
  quit.ForeColor=Color.FromArgb(161,54,61);
  more.Click+=delegate{
   if(menu.Visible){menu.Close();return;}
   expand.Checked=running;
   expand.Enabled=lookup.Enabled=toggle.Enabled;
   menu.Show(more,more.Width-menu.Width,-menu.Height-4);
  };
  Deactivate+=delegate{if(menu.Visible)menu.Close();};
  FormClosed+=delegate{menu.Dispose();if(exitFromMenu)Notify(0x10);};
 }
 void InitTray(){
  Icon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);
  toggle=Put(sidePanel,new SwitchButton{Font=Face(14,true),ForeColor=Ink},20,571,121,40,"自動展開");
  toggle.Click+=delegate{Notify(Toggle);};
  var more=Btn(sidePanel,"選單 ▴",238,571,86,Mist,Ink);
  InitEditorMenu(more);
  FormClosing+=delegate(object o,FormClosingEventArgs e){if(!LeaveEdit()){exitFromMenu=false;e.Cancel=true;}};
  if(lib.IsLive){
   var sync=new Timer{Interval=350};
   sync.Tick+=delegate{if(!editorMenu.Visible)SyncState();};sync.Start();
   FormClosed+=delegate{sync.Dispose();};
   lib.Saved+=delegate{Notify(Reload);};
   Notify(Reload);DisplayState(false,false);SyncState();
   if(Array.IndexOf(Environment.GetCommandLineArgs(),"--import")>=0)BeginInvoke((Action)ImportRows);
   if(Array.IndexOf(Environment.GetCommandLineArgs(),"--trigger")>=0)BeginInvoke((Action)ConfigureTrigger);
  }else DisplayState(true,true);
 }
}