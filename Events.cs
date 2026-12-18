using System;
using System.Windows.Forms;
partial class Desk {
 bool LeaveEdit(){return !dirty||MessageBox.Show("放棄尚未儲存的修改？", "話術庫",MessageBoxButtons.YesNo)==DialogResult.Yes;}
 void Filter(Phrase target){
  busy=true;list.BeginUpdate();list.Items.Clear();
  string term=search.Text.Trim();
  foreach(var p in lib.Rows){
   string label=trigger.Display(p.Key)+"    "+p.Title+" "+p.Body;
   if(label.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0||
      p.Key.IndexOf(term,StringComparison.OrdinalIgnoreCase)>=0)list.Items.Add(p);
  }
  count.Text=search.Text.Trim().Length==0?"所有話術  "+list.Items.Count:"搜尋結果  "+list.Items.Count;
  empty.Visible=list.Items.Count==0;
  empty.Text=lib.Rows.Count==0?"按「新增」建立第一筆話術":"找不到符合的話術";
  if(target!=null&&list.Items.Contains(target))list.SelectedItem=target;list.EndUpdate();busy=false;list.Invalidate();
 }
 void ShowRow(Phrase p){
  current=p;remove.Enabled=p!=null;key.Text=p==null?String.Empty:p.Key.Substring(1);title.Text=p==null?String.Empty:p.Title;body.Text=p==null?String.Empty:p.Body;
  heading.Text=p==null?"新增話術":"編輯話術";
  characters.Text=body.TextLength+" 字";
  dirty=false;status.Text="";
  UpdatePrefix();
 }
 void SaveRow(bool delete){
  try{
   Phrase p=delete?null:new Phrase{Key=":"+trigger.Canonical(key.Text.Trim()).TrimStart(':'),Title=title.Text.Trim(),Body=body.Text};
   lib.Change(current,p);search.Clear();Filter(p);ShowRow(p);
   status.Text=delete?"已刪除":"已儲存";
  }catch(Exception e){MessageBox.Show(e.Message,"無法儲存");}
 }
 [STAThread]static void Main(){
  Application.EnableVisualStyles();
  AppDomain.CurrentDomain.AssemblyResolve+=delegate(object o,ResolveEventArgs a){
   if(!a.Name.StartsWith("YamlDotNet,"))return null;
   using(var src=typeof(Desk).Assembly.GetManifestResourceStream("YamlDotNet.dll"))
   using(var ms=new System.IO.MemoryStream()){src.CopyTo(ms);return System.Reflection.Assembly.Load(ms.ToArray());}
  };
  if(Array.IndexOf(Environment.GetCommandLineArgs(),"--startup")>=0){
   try{ConfigureStartup();}catch(Exception e){MessageBox.Show(e.Message,"登入時啟動");}return;
  }
  if(Core==IntPtr.Zero){MessageBox.Show("請從 ReplyNest.exe 開啟話術窩。");return;}
  bool created;using(var mutex=new System.Threading.Mutex(true,"Local\\ReplyNestEditor2",out created)){
   if(!created){PostMessage(new IntPtr(65535),Restore,(IntPtr)(Array.IndexOf(Environment.GetCommandLineArgs(),"--trigger")>=0?8:0),IntPtr.Zero);return;}
   try{var library=Library.Open();Application.Run(new Desk(library));}catch(Exception e){MessageBox.Show(e.Message,"無法開啟話術庫");}
  }
 }
}
