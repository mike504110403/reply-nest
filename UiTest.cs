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
  var area=new Rectangle(-1600,40,1600,900);
  var size=new Size(540,400);
  Check(PlacePicker(new Point(-400,340),size,area,70)==new Point(-952,270),"left of caret on secondary monitor");
  Check(PlacePicker(new Point(-1580,55),size,area,70)==new Point(-1568,40),"right fallback and top clamp");
  Check(PlacePicker(new Point(-10,930),size,area,70)==new Point(-562,540),"bottom clamp");
  var lib=new Library(Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".yml"));
  var p=new Phrase{Key=":01",Title="開場問候",Body="您好，很高興為您服務！"};
  lib.Rows.Add(p);lib.Rows.Add(new Phrase{Key=":Tk",Title="查詢進度",Body="請稍候，我們正在查詢。"});
  lib.Rows.Add(new Phrase{Key=":tk",Title="lower",Body="lowercase"});
  lib.Rows.Add(new Phrase{Key=":TK",Title="upper",Body="uppercase"});
  using(var f=new Desk(lib)){
   f.Show();Application.DoEvents();
   var header=f.sidePanel.Controls.Cast<Control>().Where(x=>x.Top<60).OrderBy(x=>x.Left).ToArray();
   Check(header.Length==3&&header[0].Right<header[1].Left&&header[1].Right<header[2].Left&&f.heading.Right<f.status.Left,"header spacing");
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
   var menu=f.tray.ContextMenuStrip;
   menu.Show(f,200,100);Application.DoEvents();
   Check(menu.Width<=230&&menu.Items.Count==8,"compact menu");
   Check(menu.Items[5].Text=="設定"&&((ToolStripMenuItem)menu.Items[5]).DropDownItems.Count==2,"settings");
   using(var img=new Bitmap(menu.Width,menu.Height)){
    menu.DrawToBitmap(img,new Rectangle(0,0,menu.Width,menu.Height));
    img.Save("menu.tmp",System.Drawing.Imaging.ImageFormat.Png);
   }
   menu.Close();
   f.toggleMenu.PerformClick();
   Check(!f.toggle.Checked&&!f.toggleMenu.Checked&&!f.engine.Running,"menu pause");f.trial.AppendText(p.Key);Application.DoEvents();
   Check(f.trial.Text.EndsWith(p.Key),"pause");f.trial.Clear();
   f.toggleMenu.PerformClick();
   Check(f.toggle.Checked&&f.toggleMenu.Checked&&f.engine.Running,"resume");
   f.body.Text="draft";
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
   for(int round=0;round<2;round++){
    using(var box=new SearchForm()){
     box.ClientSize=new Size(530,372);
     box.Hits.SetBounds(16,73,498,252);
     box.Controls.Add(box.Query);box.Controls.Add(box.Hits);
     var drawn=new System.Collections.Generic.HashSet<int>();
     box.Hits.DrawItem+=delegate(object sender,DrawItemEventArgs e){
      drawn.Add(e.Index);
      if((e.State&DrawItemState.Selected)!=0)e.Graphics.FillRectangle(Brushes.Blue,e.Bounds);
     };
     box.Hits.Items.AddRange(lib.Rows.ToArray());box.Hits.SelectedIndex=0;
     for(int i=4;i<9;i++)box.Hits.Items.Add(new Phrase{Key=":"+i});
     box.Show();Application.DoEvents();drawn.Clear();
     Check(box.ActiveControl==box.Query,"focus");
     Message down=Message.Create(box.Query.Handle,256,(IntPtr)40,IntPtr.Zero);
     box.Query.PreProcessMessage(ref down);
     Application.DoEvents();
     Check(drawn.SetEquals(new[]{0,1}),"redraw only previous and current rows");
     Check(box.Picked==lib.Rows[1]&&box.Hits.SelectedIndices.Count==1,"down");
     Message up=Message.Create(box.Query.Handle,256,(IntPtr)38,IntPtr.Zero);
     box.Query.PreProcessMessage(ref up);
     Check(box.Picked==lib.Rows[0]&&box.Hits.SelectedIndices.Count==1,"up");
     for(int i=0;i<40;i++){
      int expected=i%20<10?Math.Min(8,i%20+1):Math.Max(0,17-i%20);
      var arrow=Message.Create(box.Query.Handle,256,(IntPtr)(i%20<10?40:38),IntPtr.Zero);
      box.Query.PreProcessMessage(ref arrow);Application.DoEvents();
      var hits=box.Hits;
      if(hits.SelectedIndex!=expected||hits.SelectedIndices.Count!=1||hits.TopIndex>expected||hits.TopIndex+4<=expected||box.ActiveControl!=box.Query)
       throw new Exception("selection/scroll "+i);
     }
     Console.WriteLine("PASS 40 arrows across viewport");
     Message key=Message.Create(box.Query.Handle,256,(IntPtr)(round==0?13:27),IntPtr.Zero);
     box.Query.PreProcessMessage(ref key);
     Check(box.DialogResult==(round==0?DialogResult.OK:DialogResult.Cancel),round==0?"enter":"esc");
    }
   }
   f.exiting=true;f.Close();
  }
 }
}
class UiTest{[STAThread]static void Main(){Desk.TestEntry();}}
