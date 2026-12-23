using System;
using System.Windows;
using System.Windows.Media;
namespace WarningTray {
internal static class Sample {
    static Color Rgb(byte r,byte g,byte b) => Color.FromRgb(r,g,b);
    static SolidColorBrush Brush(Color c) => new SolidColorBrush(c);
    static Color Paint(Color chosen,double level,double amount) {
        double Blend(double v,double baseVal) => Math.Sqrt((1-amount)*baseVal*baseVal+amount*v*v*level*level);
        return Rgb((byte)Blend(chosen.R,255),(byte)Blend(chosen.G,96),(byte)Blend(chosen.B,115));
    }
    public static DrawingImage Make(Palette p) {
        double strength=p.Enabled?p.Strength/100.0:0;
        Color low=Paint(p.Early,p.Level/100.0,strength), high=Paint(p.Active,1,strength);
        var d=new DrawingGroup();
        using(var c=d.Open()) {
            var rect=new Rect(0,0,342,109);
            c.PushClip(new RectangleGeometry(rect,11,11));
            c.DrawRectangle(new LinearGradientBrush(Rgb(45,65,84),Rgb(31,47,67),90),null,rect);
            var grid=new Pen(Brush(Color.FromArgb(29,151,190,225)),.8);
            for(int j=-6;j<15;j++){
                c.DrawLine(grid,new Point(j*42,0),new Point(j*42+135,109));
                c.DrawLine(grid,new Point(j*42,0),new Point(j*42-135,109));
            }
            var a=Brush(low);var b=Brush(high);
            var left=new Point(87,55);
            c.PushClip(new EllipseGeometry(left,68,39));
            c.DrawRectangle(a,null,new Rect(10,9,154,96));
            c.DrawEllipse(b,null,left,43,25);
            c.Pop();
            c.DrawEllipse(Brush(Color.FromArgb(30,255,255,255)),null,left,11,6);
            Geometry fan=Geometry.Parse("M250,94 L173,52 A89,51 0 0 1 327,52 Z");
            c.PushClip(fan);
            c.DrawRectangle(Brush(Color.FromArgb(54,low.R,low.G,low.B)),null,new Rect(166,0,172,105));
            var lower=Geometry.Parse("M250,94 L173,52 A89,51 0 0 1 267,28 Z");
            c.DrawGeometry(Brush(Color.FromArgb(75,high.R,high.G,high.B)),null,lower);
            for(int row=0;row<21;row++)for(int col=0;col<22;col++){
                double x=171+col*8+(row%2)*4, y=6+row*4.6;
                c.DrawEllipse(x<=250+(94-y)*.258?b:a,null,new Point(x,y),2.6,1.75);
            }
            c.Pop();
            c.Pop();
        }
        var image=new DrawingImage(d);image.Freeze();return image;
    }
}
}
