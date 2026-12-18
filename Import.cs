using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Microsoft.VisualBasic.FileIO;
using YamlDotNet.Core;
using YamlDotNet.Core.Events;
using YamlDotNet.RepresentationModel;
class Item {
 public Phrase Row;
 public string Error;
 public Item(Phrase row,string error=null){Row=row;Error=error;}
}
class Import {
 public static List<Item> Parse(string data,bool yaml,List<Phrase> existing,Trigger trigger=null){
  if(data.Length>1000000)throw new Exception("檔案過大，請拆成 1 MB 以下。");
  var rows=yaml?Yaml(data):Table(data);
  trigger=trigger??new Trigger(":");
  if(rows.Count>2000)throw new Exception("每次最多 2,000 筆。");
  var all=new List<Phrase>(existing);
  foreach(var it in rows){
   if(it.Error!=null)continue;
   if(it.Row.Key!=null){
    var k=trigger.Canonical(it.Row.Key);
    it.Row.Key=yaml||k.StartsWith(":",StringComparison.Ordinal)?k:":"+k;
   }
   try{Library.Validate(all,it.Row);all.Add(it.Row);}
   catch(ArgumentException e){it.Error=e.Message;}
  }
  return rows;
 }
 static List<Item> Table(string data){
  var results=new List<Item>();
  using(var reader=new TextFieldParser(new StringReader(data))){
   bool quoted=false;
   string delimiter=",";
   foreach(char c in data){
    if(c=='"')quoted=!quoted;
    if(!quoted&&(c==','||c=='\t')){delimiter=c.ToString();break;}
   }
   reader.SetDelimiters(delimiter);
   reader.TrimWhiteSpace=false;
   bool first=true;
   while(!reader.EndOfData){
    var a=reader.ReadFields();if(a==null)break;
    if(first&&a.Length==3){
     var names=a.Select(x=>x.Trim().ToLowerInvariant()).ToArray();
     if((names[0]=="trigger"&&names[1]=="label"&&names[2]=="replace")||
        (names[0]=="快捷碼"&&(names[1]=="名稱"||names[1]=="話術名稱")&&(names[2]=="內容"||names[2]=="回覆內容"))){
      first=false;continue;
     }
    }
    first=false;
    if(a.Length!=3){results.Add(new Item(new Phrase{Key=a[0]},"需要三欄"));continue;}
    var k=a[0].Trim();
    results.Add(new Item(new Phrase{Key=k,Title=a[1].Trim(),Body=a[2]}));
   }
  }
  return results;
 }
 static List<Item> Yaml(string data){
  var parser=new Parser(new StringReader(data));int depth=0;
  while(parser.MoveNext()){
   depth+=parser.Current.NestingIncrease;
   if(depth>16||parser.Current is AnchorAlias)throw new Exception("不支援 YAML 別名或過深的巢狀資料。");
  }
  var stream=new YamlStream();stream.Load(new StringReader(data));
  var root=stream.Documents.Count==1?stream.Documents[0].RootNode as YamlMappingNode:null;
  YamlNode seq;
  if(root==null||!root.Children.TryGetValue("matches",out seq)||!(seq is YamlSequenceNode))throw new Exception("請選含有 matches 的 Espanso 話術檔。");
  var rows=new List<Item>();
  foreach(var n in (YamlSequenceNode)seq){
   var map=n as YamlMappingNode;var values=new Dictionary<string,string>();bool ok=map!=null;
   if(ok)foreach(var entry in map.Children){
    var name=entry.Key as YamlScalarNode;var v=entry.Value as YamlScalarNode;
    if(name==null||v==null||!new[]{"trigger","label","replace","force_mode"}.Contains(name.Value)){ok=false;break;}
    values[name.Value]=v.Value??"";
   }
   string key,label,body;
   values.TryGetValue("trigger",out key);values.TryGetValue("label",out label);values.TryGetValue("replace",out body);
   rows.Add(new Item(new Phrase{Key=key,Title=label??key,Body=body},ok?null:"只支援純文字 trigger / label / replace"));
  }
  return rows;
 }
}
