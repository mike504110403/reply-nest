using System;
using System.Drawing;
using System.Windows.Forms;
class MenuPaint:ToolStripProfessionalRenderer{
 public MenuPaint(){RoundedEdges=false;}
 protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e){e.Graphics.Clear(Color.White);}
 protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e){
  using(var pen=new Pen(Desk.Line))e.Graphics.DrawRectangle(pen,0,0,e.ToolStrip.Width-1,e.ToolStrip.Height-1);
 }
 protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e){
  if(e.Item.Selected&&e.Item.Enabled)Surface.Round(e.Graphics,new Rectangle(5,1,e.Item.Width-11,e.Item.Height-3),6,Desk.Mist,Desk.Mist);
 }
 protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e){
  using(var pen=new Pen(Desk.Line))e.Graphics.DrawLine(pen,14,4,e.Item.Width-14,4);
 }
 protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e){
  var rect=e.TextRectangle;
  e.TextRectangle=new Rectangle(rect.X,0,rect.Width,e.Item.Height);
  e.TextFormat|=TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine;
  e.TextColor=e.Item.ForeColor;base.OnRenderItemText(e);
 }
}
static class SwitchPaint {
 public static void Draw(Graphics g,int left,int middle,bool on){
  Color fill=on?Desk.Accent:Color.FromArgb(130,144,159);
  Surface.Round(g,new Rectangle(left,middle-10,36,20),10,fill,fill);
  g.FillEllipse(Brushes.White,left+(on?19:3),middle-7,14,14);
 }
}
sealed class SwitchItem:ToolStripMenuItem {
 public SwitchItem(string label):base(label){AccessibleRole=AccessibleRole.CheckButton;}
 protected override void OnPaint(PaintEventArgs e){
  base.OnPaint(e);
  SwitchPaint.Draw(e.Graphics,Width-50,Height/2,Checked);
 }
}
sealed class SwitchButton:CheckBox {
 public SwitchButton(){
  AutoCheck=false;Cursor=Cursors.Hand;DoubleBuffered=true;Text="自動展開";
  AccessibleName=Text;
 }
 protected override void OnPaint(PaintEventArgs e){
  var g=e.Graphics;g.Clear(BackColor);
  TextRenderer.DrawText(g,Text,Font,new Rectangle(0,0,Width-45,Height),ForeColor,TextFormatFlags.Left|TextFormatFlags.VerticalCenter);
  SwitchPaint.Draw(g,Width-39,Height/2,Checked);
  if(Focused&&ShowFocusCues)ControlPaint.DrawFocusRectangle(g,ClientRectangle);
 }
}
partial class Desk{
 ToolStripMenuItem lookup;
 static void StyleMenu(ToolStripDropDownMenu menu,int width){
  menu.Renderer=new MenuPaint();menu.Padding=new Padding(3,5,3,5);menu.BackColor=Color.White;
  menu.ShowImageMargin=false;menu.ShowCheckMargin=false;menu.AutoSize=false;
  int height=menu.Padding.Vertical;
  foreach(ToolStripItem item in menu.Items){
   item.AutoSize=false;item.Width=width-6;
   item.Height=item is ToolStripSeparator?9:35;
   item.Margin=Padding.Empty;
   item.Padding=new Padding(10,0,10,0);item.ForeColor=Ink;
   item.Font=Face(14);
   height+=item.Height;
  }
  menu.Size=new Size(width,height);
 }
}
