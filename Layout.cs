using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
partial class Desk {
 Label shortcutText=new Label();
 public Desk(Library library){
  lib=library;trigger=Trigger.Load(lib.TriggerPath);Text="ReplyNest   •   話術窩";Font=Face(15);
  AutoScaleMode=AutoScaleMode.None;ClientSize=new Size(970,620);StartPosition=FormStartPosition.CenterScreen;FormBorderStyle=FormBorderStyle.FixedSingle;MaximizeBox=false;
  BackColor=Color.White;ForeColor=Ink;DoubleBuffered=true;
  var side=Put(this,new Panel{BackColor=Mist},0,0,344,620,"");
  Put(this,new Panel{BackColor=Line},344,0,1,620,"");
  LabelAt(side,new Label(),"話術庫",19,16,131,42,23,Ink,true);
  Btn(side,"匯入",160,17,66,Mist,Accent).Click+=delegate{ImportRows();};
  var add=Btn(side,"＋ 新增",235,17,89,Accent,Color.White);
  add.Click+=delegate{if(LeaveEdit()){Filter(null);ShowRow(null);key.Focus();}};
  var find=Input(side,search,18,74,306,43,"搜尋話術",false,38);
  find.Paint+=delegate(object o,PaintEventArgs e){using(var pen=new Pen(Muted,1.7f)){e.Graphics.DrawEllipse(pen,14,13,12,12);e.Graphics.DrawLine(pen,24,24,29,29);}};
  search.HandleCreated+=delegate{Hint(search,"搜尋名稱、快捷碼或內容");};
  LabelAt(side,count,"",19,127,140,27,13,Muted,true);
  LabelAt(side,new Label(),"拖曳排序 · 點圖釘置頂",153,127,172,27,12,Muted).TextAlign=ContentAlignment.MiddleRight;
  list.BorderStyle=BorderStyle.None;list.BackColor=Mist;list.IntegralHeight=false;list.DrawMode=DrawMode.OwnerDrawFixed;list.ItemHeight=66;
  list.Format+=delegate(object sender,ListControlConvertEventArgs e){var row=e.ListItem as Phrase;if(row!=null)e.Value=trigger.Display(row.Key)+"    "+row.Title;};
  list.FormattingEnabled=true;
  list.DrawItem+=DrawRow;list.Arrange=Arrange;list.Pinned=lib.IsPinned;list.AccessibleName="話術清單";
  Put(side,list,12,162,320,396,"");
  LabelAt(side,empty,"",20,187,304,40,14,Muted).TextAlign=ContentAlignment.MiddleCenter;empty.BringToFront();
  Put(side,new Panel{BackColor=Line},19,563,305,1,"");
  sidePanel=side;
  LabelAt(this,heading,"編輯話術",375,16,134,42,22,Ink,true);
  Put(this,new Panel{BackColor=Line},345,73,625,1,"");
  Caption(this,"話術名稱",376,95,335);Caption(this,"快捷碼",767,95,164);
  Input(this,title,376,125,372,45,"話術名稱");
  var shortcut=Input(this,key,767,125,171,45,"快捷碼",false,26);
  shortcut.Paint+=delegate(object o,PaintEventArgs e){TextRenderer.DrawText(e.Graphics,trigger.Prefix,Font,new Point(11,11),Accent,TextFormatFlags.NoPrefix);};
  Caption(this,"回覆內容",376,190,220);
  LabelAt(this,characters,"",751,190,186,25,13,Muted).TextAlign=ContentAlignment.MiddleRight;
  Input(this,body,376,220,562,222,"回覆內容",true);
  Btn(this,"刪除",726,17,67,Color.White,Color.FromArgb(164,57,64),remove).Click+=delegate{
   if(MessageBox.Show("刪除「"+current.Title+"」？","確認刪除",MessageBoxButtons.YesNo)==DialogResult.Yes)SaveRow(true);
  };
  LabelAt(this,status,"",519,18,191,38,13,Muted).TextAlign=ContentAlignment.MiddleRight;
  Btn(this,"儲存   Ctrl+S",805,17,133,Accent,Color.White).Click+=delegate{SaveRow(false);};
  Put(this,new Panel{BackColor=Line},376,464,562,1,"");
  Caption(this,"試打",376,481,50,15);
  LabelAt(this,hint,"",426,481,166,25,13,Muted);
  LabelAt(this,shortcutText,"Ctrl + Alt + Space  搜尋",592,481,201,25,13,Muted).TextAlign=ContentAlignment.MiddleRight;
  LabelAt(this,speed,"",793,481,145,25,13,Accent,true).TextAlign=ContentAlignment.MiddleRight;
  Input(this,trial,376,519,562,72,"快捷碼試打",true);
  search.TextChanged+=delegate{Filter(current);};
  list.SelectedIndexChanged+=delegate{if(busy||list.SelectedItem==null)return;if(LeaveEdit())ShowRow((Phrase)list.SelectedItem);else Filter(current);};
  foreach(var t in new[]{key,title,body})t.TextChanged+=delegate{dirty=true;status.Text="尚未儲存";characters.Text=body.TextLength+" 字";};
  KeyPreview=true;KeyDown+=delegate(object o,KeyEventArgs e){
   if(e.KeyData==(Keys.Control|Keys.S)){e.SuppressKeyPress=true;SaveRow(false);}
   if(e.KeyData==(Keys.Control|Keys.N)){e.SuppressKeyPress=true;add.PerformClick();}
   if(e.KeyData==(Keys.Control|Keys.F)){e.SuppressKeyPress=true;search.Focus();search.SelectAll();}
  };
  var first=lib.Rows.FirstOrDefault();Filter(first);ShowRow(first);
  BindTiming();
  Shown+=delegate{InitTray();if(current==null)key.Focus();else trial.Focus();};
 }
 [System.Runtime.InteropServices.DllImport("user32.dll",CharSet=System.Runtime.InteropServices.CharSet.Unicode)]
 static extern IntPtr SendMessage(IntPtr h,int msg,IntPtr w,string text);
 static void Hint(TextBox b,string s){SendMessage(b.Handle,0x1501,(IntPtr)1,s);}
 void DrawRow(object sender,DrawItemEventArgs e){
  if(e.Index<0||e.Index>=list.Items.Count)return;
  var p=(Phrase)list.Items[e.Index];string codeText=trigger.Display(p.Key);var g=e.Graphics;int y=e.Bounds.Top,w=e.Bounds.Width;
  bool selected=(e.State&DrawItemState.Selected)!=0,pinned=lib.IsPinned(p),target=list.Target==e.Index;
  using(var b=new SolidBrush(Mist))g.FillRectangle(b,e.Bounds);
  bool origin=list.Origin==e.Index;
  if(origin){
   using(var pen=new Pen(Accent,1.3f))using(var path=Surface.Shape(new Rectangle(2,y+2,w-5,59),8)){
    pen.DashStyle=System.Drawing.Drawing2D.DashStyle.Dash;g.DrawPath(pen,path);
   }
   TextRenderer.DrawText(g,"移動中   "+codeText,Font,e.Bounds,Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
   return;
  }
  if(target)Surface.Round(g,new Rectangle(1,y+1,w-3,61),8,Accent,Accent);
  else if(selected)Surface.Round(g,new Rectangle(1,y+1,w-3,61),8,Tint,Tint);
  using(var grip=new SolidBrush(Color.FromArgb(148,163,180)))
   for(int i=0;i<6;i++)g.FillEllipse(grip,10+(i%2)*5,y+25+(i/2)*5,2.5f,2.5f);
  var flags=TextFormatFlags.EndEllipsis|TextFormatFlags.NoPrefix|TextFormatFlags.SingleLine|TextFormatFlags.VerticalCenter;
  using(var f=Face(15,true))using(var small=Face(13))using(var code=Face(13,true)){
   int badge=Math.Min(94,TextRenderer.MeasureText(codeText,code,Size.Empty,TextFormatFlags.NoPrefix).Width+10);
   int bx=w-badge-36;
   TextRenderer.DrawText(g,p.Title,f,new Rectangle(26,y+7,bx-31,24),target?Color.White:Ink,flags);
   Surface.Round(g,new Rectangle(bx,y+8,badge,21),5,Color.White,selected?Color.White:Line);
   TextRenderer.DrawText(g,codeText,code,new Rectangle(bx+2,y+8,badge-4,21),Accent,flags|TextFormatFlags.HorizontalCenter);
   TextRenderer.DrawText(g,target?"放開交換    ↔    第 "+(e.Index+1)+" 筆":p.Body.Replace("\r"," ").Replace("\n"," "),small,new Rectangle(26,y+32,w-62,22),target?Color.White:Muted,flags);
   if(!target)DrawPin(g,w-18,y+30,pinned);
  }
 }
 void BindTiming(){
  var watch=new System.Diagnostics.Stopwatch();
  string expected=null;
  var timeout=new Timer{Interval=2000};
  FormClosed+=delegate{timeout.Dispose();};
  timeout.Tick+=delegate{timeout.Stop();expected=null;speed.Text="未偵測到展開，請重試";};
  trial.TextChanged+=delegate{
   string text=trial.Text.Replace("\r\n","\n");
   if(expected!=null&&text==expected){
    timeout.Stop();expected=null;speed.Text=String.Format("已展開   ·   {0:F1} ms",watch.Elapsed.TotalMilliseconds);return;
   }
   var active=trigger;
   int length=0;
   var match=lib.Rows.FirstOrDefault(x=>(length=active.MatchLength(text,x.Key))>0);
   if(match!=null&&running){
    BeginInvoke((Action)delegate{
     if(running&&active==trigger&&trial.Text.Replace("\r\n","\n")==text&&trial.SelectionStart==trial.TextLength){
      trial.Select(trial.TextLength-length,length);
      trial.SelectedText=match.Body.Replace("\r\n","\n").Replace("\n","\r\n");
     }
    });
    watch.Restart();expected=text.Substring(0,text.Length-length)+match.Body.Replace("\r\n","\n");
    timeout.Stop();timeout.Start();speed.Text="正在測試…";
   }else if(expected==null&&text.Length==0&&running)speed.Text="待測試  ·  — ms";
  };
 }
}
