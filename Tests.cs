using System;
using System.IO;
class Tests{
 static void Main(string[] args){
  BulkTests.Run();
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
