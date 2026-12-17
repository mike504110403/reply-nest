using System;
using System.Drawing;
using System.Windows.Forms;

// A non-activating preview keeps keyboard focus and mouse capture on the list.
sealed class DragCard:Form {
 readonly Label title=new Label(),destination=new Label();
 public DragCard(){
  FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
  ShowInTaskbar=false;AutoScaleMode=AutoScaleMode.None;DoubleBuffered=true;
  Size=new Size(244,65);BackColor=Desk.Ink;
  using(var path=Surface.Shape(new Rectangle(0,0,Width,Height),10))Region=new Region(path);
  title.SetBounds(12,8,220,24);destination.SetBounds(12,33,220,23);
  title.Font=new Font("Microsoft JhengHei UI",14,FontStyle.Bold,GraphicsUnit.Pixel);
  destination.Font=new Font("Microsoft JhengHei UI",13,GraphicsUnit.Pixel);
  title.ForeColor=Color.White;destination.ForeColor=Color.FromArgb(170,219,255);
  foreach(var label in new[]{title,destination}){
   label.AutoEllipsis=true;label.UseMnemonic=false;label.TextAlign=ContentAlignment.MiddleLeft;Controls.Add(label);
  }
 }
 protected override bool ShowWithoutActivation{get{return true;}}
 protected override CreateParams CreateParams{
  get{var p=base.CreateParams;p.ExStyle|=0x08000000|0x80|0x20;return p;}
 }
 public void Follow(Control host,Point pos,Phrase source,string action){
  var cursor=host.PointToScreen(pos);
  var bounds=Screen.FromPoint(cursor).WorkingArea;
  int x=cursor.X+18;
  if(x+Width>bounds.Right)x=cursor.X-Width-18;
  int y=cursor.Y+36;
  if(y+Height>bounds.Bottom)y=cursor.Y-Height-36;
  Location=new Point(Math.Max(bounds.Left,x),Math.Max(bounds.Top,y));
  if(!Visible){title.Text=source.Key+"   "+source.Title;destination.Text=action;Show(host.FindForm());}
  else if(destination.Text!=action)destination.Text=action;
 }
}
// Delay selection until mouse-up so sorting never discards an editor draft.
sealed class PhraseList:ListBox {
 public Action<Phrase,Phrase> Arrange;
 public Func<Phrase,bool> Pinned;
 public int Target=-1;
 int source=-1;
 DragCard card;
 public int Origin{get{return dragging?source:-1;}}
 public bool PreviewVisible{get{return card!=null&&card.Visible;}}
 void RefreshRow(int i){if(i>=0&&i<Items.Count)Invalidate(GetItemRectangle(i));}
 bool pin,dragging;
 Point start;
 readonly ToolTip tip=new ToolTip();
 readonly Timer scroll=new Timer{Interval=85};
 public PhraseList(){
  scroll.Tick+=delegate{
   Point p=PointToClient(MousePosition);
   if(!dragging||!ClientRectangle.Contains(p))return;
   if(p.Y<24&&TopIndex>0)TopIndex--;
   else if(p.Y>ClientSize.Height-24&&TopIndex+ClientSize.Height/ItemHeight<Items.Count)TopIndex++;
   else return;
   UpdateTarget(p);
  };
 }
 protected override void Dispose(bool disposing){if(disposing){scroll.Dispose();tip.Dispose();if(card!=null)card.Dispose();}base.Dispose(disposing);}
 void Cancel(){
  int old=source,previous=Target;
  source=Target=-1;dragging=false;scroll.Stop();
  if(card!=null)card.Hide();
  Capture=false;Cursor=Cursors.Default;RefreshRow(old);RefreshRow(previous);
 }
 protected override void OnMouseCaptureChanged(EventArgs e){
  if(!Capture&&source>=0)Cancel();
  base.OnMouseCaptureChanged(e);
 }
 protected override bool ProcessCmdKey(ref Message msg,Keys key){
  if(source>=0){if(key==Keys.Escape)Cancel();return true;}
  return base.ProcessCmdKey(ref msg,key);
 }
 protected override void OnKeyDown(KeyEventArgs e){
  if(e.KeyCode==Keys.Escape&&source>=0){Cancel();e.Handled=true;return;}
  if(e.Control&&e.KeyCode==Keys.P&&SelectedItem!=null){Arrange((Phrase)SelectedItem,null);e.SuppressKeyPress=true;return;}
  base.OnKeyDown(e);
 }
 int Row(Point pt){return ClientRectangle.Contains(pt)?IndexFromPoint(pt):-1;}
 bool PinArea(Point pt){return pt.X>=ClientSize.Width-35;}
 void UpdateTarget(Point p){
  int i=Row(p);
  if(source<0||source>=Items.Count){Cancel();return;}
  bool same=i==source;
  if(same)i=-1;
  bool allowed=i>=0&&Pinned((Phrase)Items[i])==Pinned((Phrase)Items[source]);
  Cursor=allowed||same?Cursors.SizeAll:Cursors.No;
  int next=allowed?i:-1;
  if(Target!=next){int previous=Target;Target=next;RefreshRow(previous);RefreshRow(next);}
  if(card==null)card=new DragCard();
  string action=allowed?"↔  第 "+(i+1)+" 筆  ·  "+((Phrase)Items[i]).Title:
   i>=0?"置頂與一般話術分開排序":same?"拖到另一筆話術交換位置":"放開取消";
  card.Follow(this,p,(Phrase)Items[source],action);
 }
 protected override void WndProc(ref Message m){
  const int Down=0x201,Up=0x202,Double=0x203,Move=0x200;
  if(m.Msg==Down||m.Msg==Double||m.Msg==Move||m.Msg==Up){
   int xy=unchecked((int)m.LParam.ToInt64());
   Point pt=new Point((short)xy,(short)(xy>>16));
   int i=Row(pt);
   if((m.Msg==Down||m.Msg==Double)&&i>=0){
    Focus();source=i;start=pt;pin=PinArea(pt);Capture=true;tip.Hide(this);return;
   }
   if(m.Msg==Move&&source<0){
    string text="";
    if(i>=0)text=PinArea(pt)?(Pinned((Phrase)Items[i])?"取消置頂":"置頂"):"拖曳交換位置";
    if(tip.GetToolTip(this)!=text)tip.SetToolTip(this,text);
    Cursor=i<0?Cursors.Default:pt.X<26?Cursors.SizeAll:Cursors.Hand;
   }
   if(m.Msg==Move&&source>=0){
    if(!dragging&&!pin&&(Math.Abs(pt.Y-start.Y)>4||Math.Abs(pt.X-start.X)>4)){dragging=true;RefreshRow(source);scroll.Start();}
    if(dragging)UpdateTarget(pt);
    return;
   }
   if(m.Msg==Up&&source>=0){
    int from=source;bool moved=dragging,onPin=pin;Cancel();
    if(i<0||from>=Items.Count)return;
    var item=(Phrase)Items[from];
    if(onPin){if(from==i&&PinArea(pt))Arrange(item,null);}
    else if(moved&&from!=i){
     var dest=(Phrase)Items[i];
     if(Pinned(item)==Pinned(dest))Arrange(item,dest);
     else tip.Show("置頂與一般話術分開排序",this,pt,1800);
    }else if(from==i)SelectedIndex=i;
    return;
   }
  }
  base.WndProc(ref m);
 }
}
partial class Desk {
 Label empty=new Label(),hint=new Label();
 void Arrange(Phrase row,Phrase other){
  try{
   int top=list.TopIndex;
   if(other==null)lib.TogglePin(row);else lib.Swap(row,other);
   Filter(current);
   if(top>=0&&top<list.Items.Count)list.TopIndex=top;
   int index=list.Items.IndexOf(row);
   if(index>=0&&(index<list.TopIndex||index>=list.TopIndex+list.ClientSize.Height/list.ItemHeight))list.TopIndex=index;
  }catch(Exception e){MessageBox.Show(e.Message,"無法更新排序");}
 }
 static void DrawPin(Graphics g,int x,int y,bool pinned){
  var path=new[]{new Point(x-4,y-7),new Point(x+4,y-7),new Point(x+3,y-5),new Point(x+3,y),new Point(x+6,y+3),new Point(x-6,y+3),new Point(x-3,y),new Point(x-3,y-5)};
  g.SmoothingMode=System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
  using(var pen=new Pen(pinned?Accent:Color.FromArgb(137,153,170),1.5f)){
   if(pinned)using(var b=new SolidBrush(Accent))g.FillPolygon(b,path);
   g.DrawPolygon(pen,path);g.DrawLine(pen,x,y+3,x,y+9);
  }
 }
}
