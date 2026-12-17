using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
class MakeIcon {
 static byte[] Draw(int n,bool paused){
  using(var bmp=new Bitmap(n,n))using(var g=Graphics.FromImage(bmp))using(var outp=new MemoryStream()){
   g.SmoothingMode=SmoothingMode.AntiAlias;g.ScaleTransform(n/128f,n/128f);
   using(var tile=new GraphicsPath())using(var paint=new LinearGradientBrush(new Point(0,0),new Point(110,128),paused?Color.SlateGray:Color.FromArgb(46,118,174),paused?Color.Gray:Color.FromArgb(23,62,106))){
    tile.AddArc(3,3,58,58,180,90);tile.AddArc(67,3,58,58,270,90);tile.AddArc(67,67,58,58,0,90);tile.AddArc(3,67,58,58,90,90);tile.CloseFigure();
    g.FillPath(paint,tile);
    using(var bubble=new GraphicsPath()){
     bubble.AddArc(21,27,38,38,180,90);bubble.AddArc(69,27,38,38,270,90);bubble.AddArc(69,52,38,38,0,90);
     bubble.AddLine(59,90,35,107);bubble.AddLine(35,107,35,89);bubble.AddArc(21,52,38,38,105,75);bubble.CloseFigure();
     g.FillPath(Brushes.White,bubble);
    }
    if(paused){g.FillRectangle(paint,47,43,12,31);g.FillRectangle(paint,69,43,12,31);}
    else for(int i=0;i<3;i++)g.FillEllipse(paint,36+i*21,52,14,14);
   }
   bmp.Save(outp,ImageFormat.Png);return outp.ToArray();
  }
 }
 static void Main(){
  foreach(bool paused in new[]{false,true})using(var writer=new BinaryWriter(File.Create(paused?"Paused.ico":"ReplyNest.ico"))){
   int[] sizes={16,20,24,32,40,48,64,128,256};var blobs=new byte[sizes.Length][];
   writer.Write((short)0);writer.Write((short)1);writer.Write((short)sizes.Length);int pos=6+16*sizes.Length;
   for(int i=0;i<sizes.Length;i++){
    int n=sizes[i];blobs[i]=Draw(n,paused);
    writer.Write((byte)n);writer.Write((byte)n);writer.Write((short)0);writer.Write((short)1);writer.Write((short)32);
    writer.Write(blobs[i].Length);writer.Write(pos);pos+=blobs[i].Length;
   }
   foreach(var bytes in blobs)writer.Write(bytes);
  }
 }
}
