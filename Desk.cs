using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
class Surface:Panel {
 public Color Edge=Color.Transparent,Fill=Color.White;
 public int Radius=7;
 public Surface(){DoubleBuffered=true;}
 public static GraphicsPath Shape(Rectangle r,int radius){
  int d=radius*2;var p=new GraphicsPath();
  p.AddArc(r.X,r.Y,d,d,180,90);p.AddArc(r.Right-d,r.Y,d,d,270,90);
  p.AddArc(r.Right-d,r.Bottom-d,d,d,0,90);p.AddArc(r.X,r.Bottom-d,d,d,90,90);p.CloseFigure();return p;
 }
 public static void Round(Graphics g,Rectangle r,int radius,Color fill,Color border){
  g.SmoothingMode=SmoothingMode.AntiAlias;
  using(var p=Shape(r,radius))using(var b=new SolidBrush(fill))using(var pen=new Pen(border)){
   g.FillPath(b,p);g.DrawPath(pen,p);
  }
 }
 protected override void OnPaint(PaintEventArgs e){
  Round(e.Graphics,new Rectangle(0,0,Width-1,Height-1),Radius,Fill,Edge);
  base.OnPaint(e);
 }
}
class SoftButton:Button {
 bool hot;
 public SoftButton(){FlatStyle=FlatStyle.Flat;FlatAppearance.BorderSize=0;Cursor=Cursors.Hand;DoubleBuffered=true;}
 protected override void OnMouseEnter(EventArgs e){hot=true;Invalidate();base.OnMouseEnter(e);}
 protected override void OnMouseLeave(EventArgs e){hot=false;Invalidate();base.OnMouseLeave(e);}
 protected override void OnPaint(PaintEventArgs e){
  e.Graphics.Clear(Parent.BackColor);
  var fill=!Enabled?Desk.Mist:hot?ControlPaint.Dark(BackColor,.06f):BackColor;
  Surface.Round(e.Graphics,new Rectangle(0,0,Width-1,Height-1),7,fill,Focused?Desk.Accent:fill);
  TextRenderer.DrawText(e.Graphics,Text,Font,ClientRectangle,Enabled?ForeColor:Desk.Muted,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.NoPrefix);
 }
}
partial class Desk:Form {
 Library lib;
 Phrase current;
 TextBox search=new TextBox(),key=new TextBox(),title=new TextBox(),body=new TextBox(),trial=new TextBox();
 PhraseList list=new PhraseList();
 Label status=new Label(),count=new Label(),speed=new Label(),heading=new Label(),characters=new Label();
 SoftButton remove=new SoftButton();
 bool busy,dirty;
 public static Color Accent=Color.FromArgb(30,87,143),Mist=Color.FromArgb(246,248,251),Muted=Color.FromArgb(88,105,122),
 Ink=Color.FromArgb(28,44,59),Line=Color.FromArgb(211,220,228),Tint=Color.FromArgb(226,237,250);
 static Font Face(float size,bool bold=false){return new Font("Microsoft JhengHei UI",size,bold?FontStyle.Bold:FontStyle.Regular,GraphicsUnit.Pixel);}
 static T Put<T>(Control parent,T c,int x,int y,int w,int h,string text) where T:Control{
  c.Bounds=new Rectangle(x,y,w,h);c.Text=text;parent.Controls.Add(c);return c;
 }
 static Label LabelAt(Control parent,Label l,string s,int x,int y,int w,int h,int size,Color color,bool bold=false){
  l.Font=Face(size,bold);l.ForeColor=color;l.AutoEllipsis=true;l.UseMnemonic=false;l.TextAlign=ContentAlignment.MiddleLeft;
  return Put(parent,l,x,y,w,h,s);
 }
 static Label Caption(Control p,string s,int x,int y,int w,int size=14){
  return LabelAt(p,new Label(),s,x,y,w,25,size,Ink,true);
 }
 static SoftButton Btn(Control p,string s,int x,int y,int w,Color bg,Color fg,SoftButton b=null){
  b=b??new SoftButton();b.Font=Face(14,true);b.BackColor=bg;b.ForeColor=fg;return Put(p,b,x,y,w,40,s);
 }
 static Surface Input(Control p,TextBox box,int x,int y,int w,int h,string name,bool multi=false,int pad=12){
  var card=Put(p,new Surface{Edge=Line,BackColor=p.BackColor},x,y,w,h,"");
  box.BorderStyle=BorderStyle.None;box.Multiline=multi;box.AutoSize=false;box.Font=Face(16);box.ForeColor=Ink;box.AccessibleName=name;
  if(multi){box.ScrollBars=ScrollBars.Vertical;box.AcceptsReturn=true;}
  Put(card,box,pad,11,w-pad-10,h-20,"");
  box.Enter+=delegate{card.Edge=Accent;card.Invalidate();};box.Leave+=delegate{card.Edge=Line;card.Invalidate();};card.Click+=delegate{box.Focus();};
  return card;
 }
}
