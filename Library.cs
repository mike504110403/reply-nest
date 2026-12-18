using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Web.Script.Serialization;
class Phrase {
 public string Key, Title, Body;
 public override string ToString(){return Key+"    "+Title;}
}
class Library {
 public static string Live=Path.Combine(Environment.GetEnvironmentVariable("APPDATA"),@"ReplyNest\phrases.yml");
 readonly string path;
 public string TriggerPath{get{return Path.Combine(Path.GetDirectoryName(path),"trigger.txt");}}
 public bool IsLive{get{return path==Live;}}
 public event Action Saved;
 string original;
 public List<Phrase> Rows=new List<Phrase>();
 static JavaScriptSerializer json=new JavaScriptSerializer();
 const string header="# ReplyNest v1\n";
 public int PinnedCount{get;private set;}
 public bool IsPinned(Phrase item){int i=Rows.IndexOf(item);return i>=0&&i<PinnedCount;}
 static string Encode(List<Phrase> rows,int pins,bool legacy=false){
  string prefix=pins==0?header:"# ReplyNest v1 pinned="+pins+"\n";
  if(rows.Count==0)return prefix+"matches: []\n";
  return prefix+"matches:\n"+String.Concat(rows.Select(p=>"  - trigger: "+json.Serialize(p.Key)+"\n    label: "+json.Serialize(p.Title)+"\n    replace: "+json.Serialize(p.Body)+(legacy?"\n":"\n    force_mode: clipboard\n")));
 }
 string Read(){return File.Exists(path)?File.ReadAllText(path,new UTF8Encoding(false,true)):null;}
 public Library(string file){
  path=file; original=Read();
  if(original==null)return;
  var lines=original.Split('\n');
  var match=Regex.Match(lines[0],@"^# ReplyNest v1 pinned=([0-9]+)$");
  if(match.Success)PinnedCount=int.Parse(match.Groups[1].Value);
  bool legacy=!original.Contains("\n    force_mode: clipboard\n");
  for(int i=2;i+2<lines.Length;i+=legacy?3:4){
   Rows.Add(new Phrase{Key=json.Deserialize<string>(lines[i].Substring(13)),Title=json.Deserialize<string>(lines[i+1].Substring(11)),Body=json.Deserialize<string>(lines[i+2].Substring(13))});
  }
  if(PinnedCount>Rows.Count||Encode(Rows,PinnedCount,legacy)!=original)throw new Exception("檔案格式已變更，為保護資料已停止讀寫。");
 }
 public static Library Open(){
  Directory.CreateDirectory(Path.GetDirectoryName(Live));
  var lib=new Library(Live);
  var legacy=Path.Combine(Environment.GetEnvironmentVariable("APPDATA"),@"espanso\match\replynest.yml");
  if(!File.Exists(Live)&&File.Exists(legacy))lib.AddMany(new Library(legacy).Rows);
  return lib;
 }
 public void Upgrade(){if(original!=null&&Encode(Rows,PinnedCount)!=original)Write(Rows,PinnedCount);}
 public static void Validate(List<Phrase> copy,Phrase next){
   if(String.IsNullOrEmpty(next.Key)||!Regex.IsMatch(next.Key,@"\A:[a-zA-Z0-9_-]{1,32}\z"))throw new ArgumentException("快捷碼請使用 1～32 個英文字母、數字、- 或 _。");
   if(String.IsNullOrWhiteSpace(next.Title)||String.IsNullOrWhiteSpace(next.Body))throw new ArgumentException("請填寫名稱和回覆內容。");
   if(next.Body.Contains("{{")||next.Body.Contains("$|$")||Regex.IsMatch(next.Body,@"[\x00-\x08\x0b\x0c\x0e-\x1f]"))throw new ArgumentException("僅支援純文字，請移除控制字元、{{ 或 $|$。");
   var keys=copy.Select(x=>x.Key);
   foreach(var k in keys)if(k.StartsWith(next.Key,StringComparison.Ordinal)||next.Key.StartsWith(k,StringComparison.Ordinal))throw new ArgumentException("與 "+k+" 重複或互為前綴，請換一組快捷碼。");
 }
 public void AddMany(List<Phrase> batch){
  var copy=new List<Phrase>(Rows);
  foreach(var p in batch){Validate(copy,p);copy.Add(p);}
  Write(copy,PinnedCount);
 }
 public void Change(Phrase old,Phrase next){
  var copy=new List<Phrase>(Rows);
  if(old!=null&&!copy.Remove(old))throw new Exception("找不到原話術。");
  if(next!=null){
   Validate(copy,next);
   copy.Insert(old==null?PinnedCount:Rows.IndexOf(old),next);
  }
  Write(copy,PinnedCount-(next==null&&IsPinned(old)?1:0));
 }
 public void TogglePin(Phrase row){
  var copy=new List<Phrase>(Rows);
  if(!copy.Remove(row))throw new InvalidOperationException("找不到話術");
  bool pinned=IsPinned(row);
  copy.Insert(pinned?PinnedCount-1:0,row);
  Write(copy,PinnedCount+(pinned?-1:1));
 }
 public void Swap(Phrase first,Phrase second){
  int a=Rows.IndexOf(first),b=Rows.IndexOf(second);
  if(a<0||b<0||IsPinned(first)!=IsPinned(second))throw new InvalidOperationException("請在同一區內拖曳，或按圖釘變更置頂狀態。");
  if(a==b)return;
  var copy=new List<Phrase>(Rows);
  copy[a]=second;copy[b]=first;
  Write(copy,PinnedCount);
 }
 void Write(List<Phrase> copy,int pins){
  var tmp=path+"."+Guid.NewGuid()+".tmp";
  if(Read()!=original)throw new Exception("檔案已由其他程式變更，請重新開啟。");
  string data=Encode(copy,pins);
  File.WriteAllText(tmp,data,new UTF8Encoding(false));
  if(original==null)File.Move(tmp,path);else File.Replace(tmp,path,path+".bak");
  original=data; Rows=copy; PinnedCount=pins;
  if(Saved!=null)Saved();
 }
}
