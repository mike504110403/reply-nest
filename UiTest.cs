using System;
using System.Windows.Forms;
using System.Drawing;
using System.IO;
using System.Linq;
partial class Desk {
 static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
 [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="SendMessageW")]
 static extern IntPtr MouseMessage(IntPtr h,int msg,IntPtr flags,IntPtr point);
 static void Drag(PhraseList view,int from,int to,bool pin=false){
  int x=pin?view.ClientSize.Width-18:14;
  IntPtr a=(IntPtr)(((from*66+30)<<16)+x),b=(IntPtr)(((to*66+30)<<16)+x);
  MouseMessage(view.Handle,513,(IntPtr)1,a);
  MouseMessage(view.Handle,512,(IntPtr)1,b);
  if(!pin&&from!=to){
   Check(view.PreviewVisible&&view.Origin==from&&view.Target==to&&view.Capture,"drag preview + capture");
   Application.DoEvents();
   using(var bmp=new Bitmap(view.Width,view.Height)){
    view.DrawToBitmap(bmp,view.ClientRectangle);
    bmp.Save("drag.tmp",System.Drawing.Imaging.ImageFormat.Png);
   }
  }
  MouseMessage(view.Handle,514,IntPtr.Zero,b);
  Check(!view.PreviewVisible&&view.Target==-1&&!view.Capture,"drop cleanup");
  Application.DoEvents();
 }
 public static void TestEntry(){
  Application.EnableVisualStyles();
  var dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString()));
  var lib=new Library(Path.Combine(dir.FullName,"phrases.yml"));
  var p=new Phrase{Key=":01",Title="開場問候",Body="您好，很高興為您服務！"};
  lib.Rows.Add(p);lib.Rows.Add(new Phrase{Key=":Tk",Title="查詢進度",Body="請稍候，我們正在查詢。"});
  lib.Rows.Add(new Phrase{Key=":tk",Title="lower",Body="lowercase"});
  lib.Rows.Add(new Phrase{Key=":TK",Title="upper",Body="uppercase"});
  using(var f=new Desk(lib)){
   f.Show();Application.DoEvents();
   var header=f.sidePanel.Controls.Cast<Control>().Where(x=>x.Top<60).OrderBy(x=>x.Left).ToArray();
   Check(header.Length==3&&header[0].Right<header[1].Left&&header[1].Right<header[2].Left&&f.heading.Right<f.status.Left,"header spacing");
   var more=f.sidePanel.Controls.OfType<SoftButton>().Single(b=>b.Text.StartsWith("選單"));
   for(int pass=0;pass<3;pass++){
    more.PerformClick();Application.DoEvents();
    var menu=f.editorMenu;
    Check(menu.Visible&&menu.AutoClose&&menu.SourceControl==more,"editor owns menu");
    if(pass==0){
     var escMenu=Message.Create(menu.Handle,256,(IntPtr)27,IntPtr.Zero);
     menu.PreProcessMessage(ref escMenu);
    }else if(pass==1){
     f.OnDeactivate(EventArgs.Empty);
    }else{
     menu.Items[0].Select();
     var enter=Message.Create(menu.Handle,256,(IntPtr)13,IntPtr.Zero);
     menu.PreProcessMessage(ref enter);
    }
    Application.DoEvents();
    Check(!menu.Visible,"dismiss "+new[]{"Escape","deactivate","select"}[pass]);
   }
   var importButton=header[1];
   importButton.Focus();Application.DoEvents();
   MouseMessage(importButton.Handle,512,IntPtr.Zero,(IntPtr)((18<<16)+20));
   using(var image=new Bitmap(f.sidePanel.Width,f.sidePanel.Height)){
    f.sidePanel.DrawToBitmap(image,f.sidePanel.ClientRectangle);
    using(var crop=image.Clone(new Rectangle(0,0,image.Width,70),image.PixelFormat))
     crop.Save("header.tmp",System.Drawing.Imaging.ImageFormat.Png);
   }
   f.trial.Focus();
   f.trial.AppendText(p.Key);Application.DoEvents();Application.DoEvents();
   Check(f.speed.Text.StartsWith("已展開")&&f.trial.Text==p.Body,"trial punctuation");
   f.trial.AppendText(p.Key);Application.DoEvents();Application.DoEvents();
   Check(f.trial.Text==p.Body+p.Body,"repeat");
   foreach(var k in new[]{":tk",":TK",":Tk",":tK"}){
    f.trial.Clear();f.trial.AppendText(k);Application.DoEvents();Application.DoEvents();
    var match=lib.Rows.SingleOrDefault(x=>x.Key==k);
    Check(f.trial.Text==(match==null?k:match.Body),"case "+k);
   }
   f.DisplayState(false,true);f.trial.AppendText(p.Key);Application.DoEvents();
   Check(f.trial.Text.EndsWith(p.Key),"pause");f.trial.Clear();
   f.DisplayState(true,true);Check(f.toggle.Checked&&f.running,"resume");
   f.body.Text="draft";
   Check(f.hint.Text.Contains("++01")&&f.list.GetItemText(p).StartsWith("++01"),"default prefix");
   bool previewOk=false,invalidBlocked=false;
   f.BeginInvoke((Action)delegate{
    var dialog=f.OwnedForms.Single();
    var combo=dialog.Controls.OfType<ComboBox>().Single();
    var legacy=dialog.Controls.OfType<CheckBox>().Single();
    var save=(Button)dialog.AcceptButton;
    combo.Text="++++";invalidBlocked=!save.Enabled;
    combo.SelectedIndex=combo.Items.IndexOf("+++");legacy.Checked=false;
    previewOk=save.Enabled&&dialog.Controls.OfType<Label>().Any(label=>label.Text.Contains("+++01")&&!label.Text.Contains(":01"));
    if(previewOk)save.PerformClick();else dialog.Close();
   });
   f.ConfigureTrigger();
   Check(invalidBlocked&&previewOk&&Trigger.Load(lib.TriggerPath).Prefix=="+++","trigger dialog validation, preview and save");
   Check(f.dirty&&f.current==p&&f.body.Text=="draft"&&p.Key==":01"&&!File.Exists(Path.Combine(dir.FullName,"phrases.yml")),"preserve draft and library");
   Check(f.hint.Text.Contains("+++01")&&f.list.GetItemText(p).StartsWith("+++01"),"refresh prefix");
   foreach(var query in new[]{"+++01",":01"}){
    f.search.Text=query;Check(f.list.Items.Count==1&&f.list.Items[0]==p,"search "+query);
   }
   f.search.Clear();
   foreach(var sample in new[]{":01","++01","++++01","+++01"}){
    f.trial.Clear();f.trial.AppendText("test"+sample);Application.DoEvents();Application.DoEvents();
    Check(f.trial.Text=="test"+(sample=="+++01"?p.Body:sample),"exact trial "+sample);
   }
   f.ApplyTrigger(new Trigger("&&",true));
   Check(f.hint.Text.Contains("&&01")&&f.list.GetItemText(p).StartsWith("&&01"),"ampersand");
   f.ApplyTrigger(new Trigger());f.trial.Clear();
   MouseMessage(f.list.Handle,513,(IntPtr)1,(IntPtr)((30<<16)+14));
   MouseMessage(f.list.Handle,512,(IntPtr)1,(IntPtr)((96<<16)+14));
   var esc=Message.Create(f.list.Handle,256,(IntPtr)27,IntPtr.Zero);
   f.list.PreProcessMessage(ref esc);
   Check(!f.list.PreviewVisible&&f.list.Target==-1&&lib.Rows[0]==p,"cancel drag");
   Drag(f.list,0,2);
   Check(lib.Rows[2]==p&&lib.Rows[0].Key==":tk"&&f.current==p&&f.body.Text=="draft"&&f.dirty,"drag swaps and keeps draft");
   Drag(f.list,1,1,true);
   Check(lib.Rows[0].Key==":Tk"&&lib.PinnedCount==1&&f.dirty,"pin click");
   f.search.Text="upper";Drag(f.list,0,0,true);f.search.Clear();
   Check(lib.Rows[0].Key==":TK"&&lib.PinnedCount==2,"pin while filtered");
   Drag(f.list,0,1);Check(lib.Rows[0].Key==":Tk","pinned swap");
   Drag(f.list,1,1,true);Check(lib.PinnedCount==1&&lib.Rows[1].Key==":TK","unpin");
   f.ShowRow(p);
   using(var bmp=new Bitmap(f.Width,f.Height)){f.DrawToBitmap(bmp,new Rectangle(0,0,f.Width,f.Height));bmp.Save("preview.tmp",System.Drawing.Imaging.ImageFormat.Png);}
   f.dirty=false;f.Close();
  }
 }
}
class UiTest{[STAThread]static void Main(){Desk.TestEntry();}}
