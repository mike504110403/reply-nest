using System;
using System.IO;
class Tests{
 static void CheckTriggers(){
  string file=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".tmp");
  try{
   Trigger loaded=Trigger.Load(file);
   if(loaded.Prefix!="++"||!loaded.Legacy)throw new Exception("trigger default");
   foreach(string bad in new[]{"\n1","::\n1","++","++\n","++\n0\n\n","++\n0\nextra",";\ny","+++\n1\r","++++\n1","+#\n1","＋\n1","-\n1","_\n0","x\n1"}){
    File.WriteAllText(file,bad);
    loaded=Trigger.Load(file);
    if(loaded.Prefix!="++"||!loaded.Legacy)throw new Exception("trigger fallback");
   }
   File.WriteAllText(file,";;\r\n0\r\n");
   loaded=Trigger.Load(file);
   if(loaded.Prefix!=";;"||loaded.Legacy)throw new Exception("CRLF");
   File.Delete(file);
   foreach(string symbol in new[]{"++","+++",";;",";",":","&&","\\","\u0060","###"}){
    new Trigger(symbol,false).Save(file);
    loaded=Trigger.Load(file);
    if(File.ReadAllBytes(file)[0]!=symbol[0]||loaded.Prefix!=symbol||loaded.Legacy)throw new Exception("trigger persist");
    if(loaded.MatchLength("a"+symbol+"01",":01")!=symbol.Length+2||loaded.MatchLength(symbol[0]+symbol+"01",":01")!=0||
      loaded.MatchLength(":01",":01")!=(symbol==":"?3:0))throw new Exception("exact trigger "+symbol);
   }
   var active=new Trigger("+++");
   if(active.MatchLength(":01",":01")!=3||active.MatchLength("::01",":01")!=0||active.MatchLength("++01",":01")!=0)throw new Exception("alias");
   var empty=new System.Collections.Generic.List<Phrase>();
   var rows=Import.Parse("+++01,a,b\n:02,c,d\n03,e,f\n++04,g,h\n:01,i,j",false,empty,active);
   if(rows.Count!=5||rows[0].Row.Key!=":01"||rows[1].Row.Key!=":02"||rows[2].Row.Key!=":03"||
      rows.GetRange(0,3).Exists(x=>x.Error!=null)||rows[3].Error==null||rows[4].Error==null)throw new Exception("CSV prefix");
   var first=Import.Parse("matches:\n - trigger: '+++01'\n   replace: hello",true,empty,active)[0];
   if(first.Error!=null||first.Row.Key!=":01")throw new Exception("YAML prefix");
   Console.WriteLine("PASS trigger config, exact prefix, legacy alias, CSV and YAML normalization");
  }finally{File.Delete(file);}
 }
 static void Main(string[] args){
  BulkTests.Run();
  CheckTriggers();
  var a=new Phrase{Key=":01",Title="開場問候",Body="您好，很高興為您服務！"};
  if(args.Length>0&&args[0]=="sample"){
   if(File.Exists(Library.Live))throw new Exception("Already exists");
   new Library(Library.Live).Change(null,a);return;
  }
  string path=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".yml");
  var l=new Library(path);l.Change(null,a);
  foreach(string k in new[]{":0",":01",":011",":",":中"}){
   try{l.Change(null,new Phrase{Key=k,Title="a",Body="b"});}catch{continue;}throw new Exception(k);
  }
  var imported=Import.Parse("tk,label,one\nTK,label,two\nTk,label,three\ntk,duplicate,fail\nTK2,prefix,fail",false,l.Rows);
  if(imported.Count!=5||imported.GetRange(0,3).Exists(x=>x.Error!=null)||imported.GetRange(3,2).Exists(x=>x.Error==null))throw new Exception("case conflicts");
  var saved=new Library(path+".case");
  saved.AddMany(imported.GetRange(0,3).ConvertAll(x=>x.Row));
  var loaded=new Library(path+".case").Rows;
  if(loaded.Count!=3||loaded.Find(x=>x.Key==":tk").Body!="one"||loaded.Find(x=>x.Key==":TK").Body!="two"||loaded.Find(x=>x.Key==":Tk").Body!="three")throw new Exception("case reload");
  Console.WriteLine("PASS distinct triggers :tk :TK :Tk and exact collisions");
  var ordering=new Library(path+".case");
  var last=ordering.Rows[2];
  ordering.TogglePin(last);
  var first=ordering.Rows[1];
  try{ordering.Swap(last,first);throw new Exception("cross group");}catch(InvalidOperationException){}
  ordering.Swap(first,ordering.Rows[2]);
  var renamed=new Phrase{Key=":new",Title="edited",Body="new"};
  ordering.Change(last,renamed);
  ordering.Change(null,new Phrase{Key=":99",Title="added",Body="added"});
  ordering=new Library(path+".case");
  if(ordering.PinnedCount!=1||ordering.Rows[0].Key!=":new"||ordering.Rows[1].Key!=":99"||ordering.Rows[2].Key!=":TK")throw new Exception("pin persistence");
  ordering.Change(ordering.Rows[0],null);
  if(new Library(path+".case").PinnedCount!=0)throw new Exception("delete pinned");
  Console.WriteLine("PASS pin, swap, edit, reload, delete");
  var b=new Phrase{Key=":02",Title="中文",Body="a: \"b\" #\r\n您好\\♥"};
  l.Change(a,b);l=new Library(path);if(l.Rows[0].Body!=b.Body)throw new Exception();
  l.Change(l.Rows[0],null);if(new Library(path).Rows.Count!=0)throw new Exception();
  File.AppendAllText(path,"external");
  try{l.Change(null,a);}catch{Console.WriteLine("PASS CRUD, unicode, conflicts, external change");return;}throw new Exception();
 }
}
