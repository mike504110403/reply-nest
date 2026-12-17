using System;
using System.IO;
using System.Windows.Forms;
using System.Diagnostics;
using System.Reflection;
using System.Collections.Generic;
using System.Threading;

[assembly: AssemblyVersion("0.2.0.0")]
class Setup {
 // Stage each file beside its destination, including the shortcut on redirected profiles.
 class Change {
  public readonly string Target, Stage, Backup;
  bool applied, existed;
  public Change(string target){
   Target=target;
   var prefix=target+"."+Guid.NewGuid();
   Stage=prefix+(target.EndsWith(".lnk")?".lnk":".tmp");
   Backup=prefix+".bak";
  }
  public void Extract(){
   using(var source=Assembly.GetExecutingAssembly().GetManifestResourceStream(Path.GetFileName(Target)))
   using(var dest=new FileStream(Stage,FileMode.CreateNew,FileAccess.Write)){
    source.CopyTo(dest);dest.Flush(true);
   }
  }
  public void Apply(){
   existed=File.Exists(Target);
   if(existed)File.Replace(Stage,Target,Backup);else File.Move(Stage,Target);
   applied=true;
  }
  public void Undo(){
   if(!applied)return;
   if(existed)File.Replace(Backup,Target,null);else File.Delete(Target);
  }
 }
 static bool Running(){
  using(var self=Process.GetCurrentProcess()){
   foreach(var name in new[]{"ReplyNest","ReplyNest.Editor"})
    foreach(var p in Process.GetProcessesByName(name))using(p){
     try{if(p.SessionId==self.SessionId)return true;}catch(InvalidOperationException){}
    }
  }
  return false;
 }
 static void RemoveOldFiles(string dir,List<string> warnings){
  // Only installer-owned artifacts in the application directory. Never scan user data.
  foreach(var name in new[]{"ReplyNest.exe","ReplyNest.Editor.exe"}){
   foreach(var path in Directory.GetFiles(dir,name+".*")){
    string file=Path.GetFileName(path);
    if(!file.StartsWith(name+".",StringComparison.OrdinalIgnoreCase)||file.Length!=name.Length+41)continue;
    string suffix=file.Substring(name.Length+1);
    Guid id;
    if(!(suffix.EndsWith(".tmp",StringComparison.OrdinalIgnoreCase)||
         suffix.EndsWith(".bak",StringComparison.OrdinalIgnoreCase)))continue;
    if(Guid.TryParseExact(suffix.Substring(0,suffix.Length-4),"D",out id))Cleanup(path,warnings);
   }
  }
 }
 static void Cleanup(string path,List<string> warnings){
  try{File.Delete(path);}catch(IOException){warnings.Add(path);}catch(UnauthorizedAccessException){warnings.Add(path);}
 }
 internal static List<string> Install(string dir,string programs,Action<string> launch){
  Directory.CreateDirectory(dir);
  Directory.CreateDirectory(programs);
  var app=new Change(Path.Combine(dir,"ReplyNest.exe"));
  var ui=new Change(Path.Combine(dir,"ReplyNest.Editor.exe"));
  var shortcut=new Change(Path.Combine(programs,"ReplyNest 話術窩.lnk"));
  var changes=new[]{ui,app,shortcut};
  var warnings=new List<string>();
  try{
   ui.Extract();app.Extract();
   dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
   dynamic link=shell.CreateShortcut(shortcut.Stage);
   link.TargetPath=app.Target;link.WorkingDirectory=dir;link.IconLocation=app.Target+",0";link.Save();
   foreach(var change in changes)change.Apply();
   launch(app.Target);
  }catch(Exception original){
   var failures=new List<string>();
   for(int i=changes.Length-1;i>=0;i--){
    try{changes[i].Undo();}catch(Exception e){failures.Add(changes[i].Backup+" "+e.Message);}
   }
   if(failures.Count>0)throw new IOException("無法完整回復舊版，請保留備份並聯絡支援。\n"+String.Join("\n",failures),original);
   throw;
  }finally{
   foreach(var change in changes)Cleanup(change.Stage,warnings);
  }
  foreach(var change in changes)Cleanup(change.Backup,warnings);
  try{RemoveOldFiles(dir,warnings);}catch(IOException){warnings.Add(dir);}catch(UnauthorizedAccessException){warnings.Add(dir);}
  return warnings;
 }
 [STAThread]static void Main(string[] args){
  Application.EnableVisualStyles();
  try{
   if(!Environment.Is64BitOperatingSystem)throw new Exception("需要 64 位元 Windows。");
   bool silent=Array.Exists(args,x=>x=="--install");
   var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Programs\ReplyNest");
   bool upgrade=File.Exists(Path.Combine(dir,"ReplyNest.exe"));
   string prompt=upgrade?"更新到 ReplyNest v0.2.0？舊版程式將被替換，保留現有話術和登入設定。":"安裝 ReplyNest v0.2.0？將建立開始功能表捷徑並啟動。";
   if(!silent&&MessageBox.Show(prompt,"ReplyNest 話術窩",MessageBoxButtons.OKCancel)!=DialogResult.OK)return;
   bool created;
   using(var gate=new Mutex(false,@"Local\ReplyNest.Setup",out created)){
    if(!created)throw new Exception("另一個安裝程式正在執行。");
    const string close="請儲存編輯、關閉管理視窗，從右下角系統匣選「結束 ReplyNest」，再按「重試」。";
    while(Running()){
     if(silent)throw new Exception(close);
     if(MessageBox.Show(close,"ReplyNest 正在執行",MessageBoxButtons.RetryCancel)!=DialogResult.Retry)return;
    }
    var warnings=Install(dir,Environment.GetFolderPath(Environment.SpecialFolder.Programs),
     delegate(string target){using(var child=Process.Start(target)){if(child==null||child.WaitForExit(800))throw new Exception("新版未能啟動。");}});
    if(warnings.Count>0)MessageBox.Show("已安裝，以下舊檔或暫存檔未能清理。\n"+String.Join("\n",warnings),"ReplyNest");
   }
  }catch(Exception e){Environment.ExitCode=1;MessageBox.Show(e.Message,"安裝未完成");}
 }
}
