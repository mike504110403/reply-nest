using System;
using System.IO;
using System.Linq;
using System.Reflection;

class SetupTests {
 static void Check(bool ok,string name){
  if(!ok)throw new Exception(name);
  Console.WriteLine("PASS "+name);
 }
 static bool Embedded(string path){
  using(var source=Assembly.GetExecutingAssembly().GetManifestResourceStream(Path.GetFileName(path)))
  using(var data=new MemoryStream()){
   source.CopyTo(data);return File.ReadAllBytes(path).SequenceEqual(data.ToArray());
  }
 }
 [STAThread]static void Main(){
  var root=Path.Combine(Path.GetTempPath(),"ReplyNest-Test-"+Guid.NewGuid());
  var dir=Path.Combine(root,"Programs","ReplyNest");
  var programs=Path.Combine(root,"Start Menu");
  var exe=Path.Combine(dir,"ReplyNest.exe");
  var ui=Path.Combine(dir,"ReplyNest.Editor.exe");
  var shortcut=Path.Combine(programs,"ReplyNest 話術窩.lnk");
  var library=Path.Combine(root,"Roaming","ReplyNest");
  Directory.CreateDirectory(library);
  Environment.SetEnvironmentVariable("APPDATA",Path.GetDirectoryName(library));
  var data=Path.Combine(library,"phrases.yml");
  var trigger=Path.Combine(library,"trigger.txt");
  string expected="# ReplyNest v1 pinned=1\nmatches:\n  - trigger: \":Tk\"\n    label: \"測試\"\n    replace: \"您好！\"\n    force_mode: clipboard\n";
  Action<string> launch=delegate(string target){
   Check(target==exe&&Embedded(exe)&&Embedded(ui),"exact packaged executable pair");
   dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
   dynamic link=shell.CreateShortcut(shortcut);
   Check(String.Equals(link.TargetPath,exe,StringComparison.OrdinalIgnoreCase)&&link.Arguments=="","start menu");
  };
  var stale=exe+"."+Guid.NewGuid()+".tmp";
  var keep=exe+".personal.tmp";
  try{
   Setup.Install(dir,programs,launch);
   Check(!File.Exists(data),"clean first install");
   File.WriteAllText(trigger,"+++\n0\n");
   File.WriteAllText(data,expected);File.WriteAllText(data+".bak","previous");
   File.WriteAllText(exe,"v1");File.Delete(ui);
   var oldLink=File.ReadAllBytes(shortcut);
   File.WriteAllText(stale,"old installer");File.WriteAllText(keep,"keep");
   File.WriteAllText(Path.Combine(dir,"phrases.yml"),"user copy");
   try{
    Setup.Install(dir,programs,delegate{throw new IOException("launch failed");});
    throw new Exception("launch should fail");
   }catch(IOException e){Check(e.Message=="launch failed","injected failure");}
   Check(File.ReadAllText(exe)=="v1"&&!File.Exists(ui)&&File.ReadAllBytes(shortcut).SequenceEqual(oldLink)&&File.Exists(stale),"restore v1 on launch failure");
   Check(Setup.Install(dir,programs,launch).Count==0&&!File.Exists(stale)&&File.Exists(keep)&&
     File.ReadAllText(Path.Combine(dir,"phrases.yml"))=="user copy","upgrade removes only owned remnants");
   File.WriteAllText(ui,"old manager");
   File.WriteAllText(exe,"old engine");
   var oldPairLink=File.ReadAllBytes(shortcut);
   try{
    Setup.Install(dir,programs,delegate{throw new IOException("pair launch failed");});
    throw new Exception("pair launch should fail");
   }catch(IOException e){Check(e.Message=="pair launch failed","injected paired upgrade failure");}
   Check(File.ReadAllText(exe)=="old engine"&&File.ReadAllText(ui)=="old manager"&&
    File.ReadAllBytes(shortcut).SequenceEqual(oldPairLink),"restore v0.2 engine, manager and shortcut");
   using(var locked=File.OpenRead(exe)){
    try{Setup.Install(dir,programs,launch);throw new Exception("locked upgrade should fail");}
    catch(IOException){Check(File.ReadAllText(ui)=="old manager","locked engine restores manager");}
   }
   Setup.Install(dir,programs,launch);
   Check(File.ReadAllText(trigger)=="+++\n0\n","preserve custom trigger");
   Check(File.ReadAllText(data)==expected&&File.ReadAllText(data+".bak")=="previous","preserve phrases, pins and backup");
   Check(Directory.GetFiles(dir).Length==4&&Directory.GetFiles(programs).Length==1,"no installer leftovers");
  }finally{
   // Only clean this test's known files. Never recursively remove a profile.
   foreach(var path in new[]{exe,ui,shortcut,data,trigger,data+".bak",keep,stale,Path.Combine(dir,"phrases.yml")})
    if(File.Exists(path))File.Delete(path);
   foreach(var path in new[]{dir,programs,library,Path.GetDirectoryName(dir),Path.GetDirectoryName(library),root})
    if(Directory.Exists(path)&&Directory.GetFileSystemEntries(path).Length==0)Directory.Delete(path);
  }
 }
}
