using System;
using System.IO;
using System.Windows.Forms;
using System.Diagnostics;
using System.Reflection;
class Setup {
 [STAThread]static void Main(string[] args){
  Application.EnableVisualStyles();
  try{
   if(!Environment.Is64BitOperatingSystem)throw new Exception("需要 64 位元 Windows。");
   if(!Array.Exists(args,x=>x=="--install")&&MessageBox.Show("為目前使用者安裝 ReplyNest 話術窩，建立開始功能表捷徑並啟動。","安裝 ReplyNest",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
   var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Programs\ReplyNest");
   Directory.CreateDirectory(dir);
   var target=Path.Combine(dir,"ReplyNest.exe");
   foreach(var proc in Process.GetProcessesByName("ReplyNest"))
    if(proc.SessionId==Process.GetCurrentProcess().SessionId)throw new Exception("請從系統匣選「結束 ReplyNest」後再安裝。");
   var tmp=target+"."+Guid.NewGuid()+".tmp";
   using(var src=Assembly.GetExecutingAssembly().GetManifestResourceStream("ReplyNest.exe"))
   using(var dest=File.Create(tmp))src.CopyTo(dest);
   if(File.Exists(target))File.Replace(tmp,target,null);else File.Move(tmp,target);
   dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
   dynamic link=shell.CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs),"ReplyNest 話術窩.lnk"));
   link.TargetPath=target;link.WorkingDirectory=dir;link.IconLocation=target+",0";link.Save();
   Process.Start(target);
  }catch(Exception e){Environment.ExitCode=1;MessageBox.Show(e.Message,"安裝未完成");}
 }
}
