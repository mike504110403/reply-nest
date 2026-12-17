using System;
using System.Drawing;
using System.Windows.Forms;
using System.Linq;
partial class Desk {
 bool picking;
 // Native ListBox draws selection changes synchronously, outside a normal Paint event.
 sealed class ResultList:ListBox {
  public ResultList(){
   BorderStyle=BorderStyle.None;ForeColor=Ink;DrawMode=DrawMode.OwnerDrawFixed;
   ItemHeight=63;IntegralHeight=false;SelectionMode=SelectionMode.One;
  }
  protected override void OnDrawItem(DrawItemEventArgs e){
   if(e.Index<0||e.Bounds.Width<=0||e.Bounds.Height<=0)return;
   using(var buffer=BufferedGraphicsManager.Current.Allocate(e.Graphics,e.Bounds)){
    buffer.Graphics.ResetTransform();
    buffer.Graphics.Clear(Color.White);
    base.OnDrawItem(new DrawItemEventArgs(buffer.Graphics,e.Font,new Rectangle(Point.Empty,e.Bounds.Size),e.Index,e.State,e.ForeColor,e.BackColor));
    buffer.Render(e.Graphics);
   }
  }
 }
 sealed class SearchForm:Form {
  public readonly TextBox Query=new TextBox();
  public readonly ResultList Hits=new ResultList();
  public Phrase Picked{get{return Hits.SelectedItem as Phrase;}}
  public void Choose(){if(Picked!=null)DialogResult=DialogResult.OK;}
  protected override void OnShown(EventArgs e){
   base.OnShown(e);Activate();ActiveControl=Query;Query.Focus();
   BeginInvoke((Action)delegate{if(!IsDisposed)Query.Focus();});
  }
  protected override bool ProcessCmdKey(ref Message m,Keys key){
   if(key==Keys.Escape){DialogResult=DialogResult.Cancel;return true;}
   if(key==Keys.Enter){Choose();return true;}
   if(key==Keys.Down||key==Keys.Up){
    int next=Math.Max(0,Math.Min(Hits.Items.Count-1,Hits.SelectedIndex+(key==Keys.Down?1:-1)));
    if(next<Hits.Items.Count&&next!=Hits.SelectedIndex)Hits.SelectedIndex=next;
    if(!Query.Focused)Query.Focus();
    return true;
   }
   return base.ProcessCmdKey(ref m,key);
  }
 }
 static Point PlacePicker(Point anchor,Size size,Rectangle area,int searchCenter){
  const int gap=12;
  int x=anchor.X-size.Width-gap;
  if(x<area.Left&&anchor.X+gap+size.Width<=area.Right)x=anchor.X+gap;
  return new Point(Math.Max(area.Left,Math.Min(x,area.Right-size.Width)),
    Math.Max(area.Top,Math.Min(anchor.Y-searchCenter,area.Bottom-size.Height)));
 }
 void Picker(bool copyOnly=false){
  if(picking)return;
  var anchor=copyOnly?Cursor.Position:Expansion.PickerAnchor();
  var top=Expansion.ActiveWindow();var target=Expansion.ActiveField();
  bool local=top==Handle&&trial.Focused&&!copyOnly;
  if(top==Handle&&!local)copyOnly=true;
  picking=true;
  try{
   using(var f=new SearchForm{Text="ReplyNest   •   搜尋話術",ClientSize=new Size(530,372),StartPosition=FormStartPosition.Manual,BackColor=Color.White,Font=Face(15),TopMost=true,FormBorderStyle=FormBorderStyle.FixedSingle,MaximizeBox=false,MinimizeBox=false,Icon=Icon,ShowInTaskbar=false}){
    var q=f.Query;var hits=f.Hits;
    var card=Input(f,q,16,15,498,46,"搜尋話術",false,40);
    card.Paint+=delegate(object o,PaintEventArgs e){using(var pen=new Pen(Muted,2)){e.Graphics.DrawEllipse(pen,14,14,12,12);e.Graphics.DrawLine(pen,24,25,30,31);}};
    q.HandleCreated+=delegate{Hint(q,"輸入名稱、快捷碼或內容");};
    Put(f,hits,16,73,498,252,"");
    var help=LabelAt(f,new Label(),"",17,331,494,31,13,Muted);
    hits.DrawItem+=delegate(object sender,DrawItemEventArgs e){
     if(e.Index<0)return;
     var row=(Phrase)hits.Items[e.Index];var g=e.Graphics;int y=e.Bounds.Top;int width=e.Bounds.Width;
     if((e.State&DrawItemState.Selected)!=0)Surface.Round(g,new Rectangle(0,y+1,width-2,59),7,Tint,Tint);
     var flags=TextFormatFlags.EndEllipsis|TextFormatFlags.SingleLine|TextFormatFlags.NoPrefix;
     using(var font=Face(15,true))using(var small=Face(13)){
      bool pinned=lib.IsPinned(row);
      if(pinned)DrawPin(g,19,y+19,true);
      TextRenderer.DrawText(g,row.Title,font,new Rectangle(pinned?34:12,y+8,width-(pinned?172:150),22),Ink,flags);
      TextRenderer.DrawText(g,row.Key,font,new Rectangle(width-135,y+8,119,22),Accent,flags|TextFormatFlags.Right);
      TextRenderer.DrawText(g,row.Body.Replace("\r"," ").Replace("\n"," "),small,new Rectangle(12,y+33,width-25,22),Muted,flags);
     }
    };
    Action filter=delegate{
     hits.BeginUpdate();hits.Items.Clear();
     foreach(var row in lib.Rows)if((row+" "+row.Body).IndexOf(q.Text.Trim(),StringComparison.OrdinalIgnoreCase)>=0)hits.Items.Add(row);
     if(hits.Items.Count>0)hits.SelectedIndex=0;
     hits.EndUpdate();
     help.Text=hits.Items.Count==0?"找不到話術，請換個關鍵字。   Esc 關閉":"↑ ↓  選擇      Enter  "+(copyOnly?"複製":"插入")+"      Esc  關閉                         "+hits.Items.Count+" 筆";
    };
    q.TextChanged+=delegate{filter();};filter();
    hits.DoubleClick+=delegate{f.Choose();};
    f.Load+=delegate{
     int offset=f.PointToScreen(new Point(0,card.Top+card.Height/2)).Y-f.Top;
     f.Location=PlacePicker(anchor,f.Size,Screen.FromPoint(anchor).WorkingArea,offset);
    };
    var result=f.ShowDialog();
    if(!copyOnly&&!local&&top!=IntPtr.Zero)SetForegroundWindow(top);
    if(result!=DialogResult.OK)return;
    var p=f.Picked;
    if(local){trial.Focus();trial.SelectedText=p.Body;return;}
    if(copyOnly){try{Clipboard.SetText(p.Body);}catch(Exception){MessageBox.Show("無法複製，請重試。");}return;}
    var delay=new Timer{Interval=65};delay.Tick+=delegate{delay.Dispose();engine.InsertChosen(top,target,p.Body);};delay.Start();
   }
  }finally{picking=false;}
 }
}
