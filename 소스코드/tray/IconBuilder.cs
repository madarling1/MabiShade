using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
class IconBuilder {
 static byte[] Render(int n) {
  using(var b=new Bitmap(n,n,PixelFormat.Format32bppArgb))
  using(var g=Graphics.FromImage(b))
  using(var m=new MemoryStream()) {
    g.SmoothingMode=SmoothingMode.AntiAlias;
    g.ScaleTransform(n/64f,n/64f);
    using(var back=new SolidBrush(Color.FromArgb(20,35,48)))
    using(var rim=new Pen(Color.FromArgb(84,227,240),6.5f))
    using(var marker=new SolidBrush(Color.FromArgb(255,224,81)))
    using(var tail=new SolidBrush(Color.FromArgb(78,229,240))){
     g.FillEllipse(back,1,1,62,62);
     rim.StartCap=rim.EndCap=LineCap.Round;
     g.DrawArc(rim,6,6,52,52,-32,244);
     g.FillPie(marker,5,4,54,57,218,104);
     g.FillEllipse(tail,26,38,12,12);
    }
    b.Save(m,ImageFormat.Png);return m.ToArray();
  }
 }
 static void Main(){
 int[] sizes={16,20,24,32,40,48,64,128,256};
 using(var w=new BinaryWriter(File.Create("Tray.ico"))){
  w.Write((ushort)0);w.Write((ushort)1);w.Write((ushort)sizes.Length);
  int pos=6+16*sizes.Length;var frames=Array.ConvertAll(sizes,Render);
  for(int i=0;i<sizes.Length;i++){
   w.Write((byte)sizes[i]);w.Write((byte)sizes[i]);w.Write((ushort)0);
   w.Write((ushort)1);w.Write((ushort)32);w.Write(frames[i].Length);w.Write(pos);
   pos+=frames[i].Length;
  }
  foreach(var x in frames)w.Write(x);
 }
 }
}
