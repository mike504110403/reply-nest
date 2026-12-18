using System;
using System.IO;
using System.Text;

// Phrases keep their canonical ':' key. This setting affects only typing and display.
sealed class Trigger {
 public const string Symbols="+;:!#$%&*=?@^~|/\\\u0060";
 public readonly string Prefix;
 public readonly bool Legacy;
 public Trigger(string prefix="++",bool legacy=true){
  if(!Valid(prefix))throw new ArgumentException("無效的觸發符號。");
  Prefix=prefix;Legacy=legacy;
 }
 public static bool Valid(string prefix){
  if(String.IsNullOrEmpty(prefix)||prefix.Length>3||Symbols.IndexOf(prefix[0])<0)return false;
  return prefix==":"||(prefix[0]!=':'&&prefix==new string(prefix[0],prefix.Length));
 }
 public static Trigger Load(string path){
  try{
   string data=new UTF8Encoding(false,true).GetString(File.ReadAllBytes(path));
   var lines=data.Replace("\r\n","\n").Split('\n');
   if((lines.Length==2||(lines.Length==3&&lines[2]==""))&&Valid(lines[0])&&(lines[1]=="1"||lines[1]=="0"))
    return new Trigger(lines[0],lines[1]=="1");
  }catch(IOException){}catch(UnauthorizedAccessException){}catch(DecoderFallbackException){}
  return new Trigger();
 }
 public void Save(string path){
  string tmp=path+"."+Guid.NewGuid()+".tmp";
  try{
   File.WriteAllText(tmp,Prefix+"\n"+(Legacy?"1":"0")+"\n",new UTF8Encoding(false));
   if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
  }finally{if(File.Exists(tmp))File.Delete(tmp);}
 }
 public string Display(string key){return Prefix+key.Substring(1);}
 public string Canonical(string key){
  return key.StartsWith(Prefix,StringComparison.Ordinal)?":"+key.Substring(Prefix.Length):key;
 }
 public bool AliasesColon{get{return Legacy&&Prefix!=":";}}
 static bool ExactSuffix(string text,string key){
  int start=text.Length-key.Length;
  return start>=0&&(start==0||text[start-1]!=key[0])&&text.EndsWith(key,StringComparison.Ordinal);
 }
 public int MatchLength(string text,string key){
  if(AliasesColon&&ExactSuffix(text,key))return key.Length;
  string display=Display(key);
  return ExactSuffix(text,display)?display.Length:0;
 }
}
