using System;
using System.IO;
using System.Linq;
class BulkTests {
 static void Check(bool ok){if(!ok)throw new Exception("Import test failed");}
 public static void Run(){
  string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".yml");
  string legacy="# ReplyNest v1\nmatches:\n  - trigger: \":01\"\n    label: \"問候\"\n    replace: \"您好，請稍候。\"\n";
  File.WriteAllText(path,legacy);
  var lib=new Library(path);lib.Upgrade();
  Check(File.ReadAllText(path+".bak")==legacy);
  Check(new Library(path).Rows.Single().Body=="您好，請稍候。");
  var rows=Import.Parse("快捷碼,名稱,內容\n02,ok,\"hello,\r\nworld\"\n01,conflict,x\n023,prefix,y\n04,ok,z",false,lib.Rows);
  Check(rows.Count==4&&rows[0].Row.Body.Contains("world")&&rows[1].Error!=null&&rows[2].Error!=null);
  Check(Import.Parse("trigger,label,Hello",false,lib.Rows).Single().Row.Body=="Hello");
  Check(Import.Parse("03,ok,\"hello\tthere\"",false,lib.Rows).Single().Row.Body=="hello\tthere");
  var paste=Import.Parse("05\t名稱\t回覆\n06\t名稱二\t測試",false,lib.Rows);
  Check(paste.Count==2&&paste.All(x=>x.Error==null));
  var y=Import.Parse("matches:\n - trigger: ':test'\n   replace: |-\n     第一行，\n     第二行。\n - trigger: ':xx'\n   vars: []\n   replace: abc\n - trigger: ':bad'\n   replace: '{{value}}'",true,lib.Rows);
  Check(y.Count==3&&y[0].Error==null&&y[0].Row.Body=="第一行，\n第二行。"&&y[1].Error!=null&&y[2].Error!=null);
  var old=File.ReadAllText(path);
  try{lib.AddMany(rows.Select(x=>x.Row).ToList());throw new Exception();}catch(ArgumentException){}
  Check(File.ReadAllText(path)==old);
  lib.AddMany(rows.Where(x=>x.Error==null).Select(x=>x.Row).ToList());
  Check(new Library(path).Rows.Count==3);
  Check(Import.Parse(File.ReadAllText(path),true,new System.Collections.Generic.List<Phrase>()).All(x=>x.Error==null));
  Console.WriteLine("PASS legacy backup, atomic batch, TSV, CSV, YAML, conflicts, punctuation");
 }
}
