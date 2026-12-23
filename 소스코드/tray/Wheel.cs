using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace WarningTray {
internal struct Wheel {
    public double Hue, Saturation, Value;
    public Color Rgb {
        get {
            double h=Hue/60, m=Value*(1-Saturation);
            double x=(Value-m)*(1-Math.Abs(h%2-1))+m;
            byte B(double v)=>(byte)Math.Round(v*255);
            byte hi=B(Value),lo=B(m),mid=B(x);
            switch((int)h){
                case 0:return Color.FromRgb(hi,mid,lo);
                case 1:return Color.FromRgb(mid,hi,lo);
                case 2:return Color.FromRgb(lo,hi,mid);
                case 3:return Color.FromRgb(lo,mid,hi);
                case 4:return Color.FromRgb(mid,lo,hi);
                default:return Color.FromRgb(hi,lo,mid);
            }
        }
    }
    public static Wheel From(Color c){
        double r=c.R,g=c.G,b=c.B,hi=Math.Max(r,Math.Max(g,b)),d=hi-Math.Min(r,Math.Min(g,b));
        double hue=d==0?0:60*(hi==r?(g-b)/d:hi==g?2+(b-r)/d:4+(r-g)/d);
        return new Wheel{Hue=(hue+360)%360,Saturation=hi==0?0:d/hi,Value=hi/255};
    }
    // Normalized coordinates relative to the center of the disk.
    public void Pick(double x,double y){
        Saturation=Math.Min(1,Math.Sqrt(x*x+y*y));
        if(Saturation>0)Hue=(Math.Atan2(y,x)*180/Math.PI+360)%360;
    }
    public Point Marker(double radius){
        double angle=Hue*Math.PI/180;
        return new Point(radius*Saturation*Math.Cos(angle),radius*Saturation*Math.Sin(angle));
    }
    public static BitmapSource Disk(int n){
        byte[] data=new byte[n*n*4];
        var p=new Wheel{Value=1};
        double radius=n/2.0;
        for(int y=0;y<n;y++)for(int x=0;x<n;x++){
            double u=x+.5-radius,v=y+.5-radius;
            double alpha=Math.Min(1,radius+.5-Math.Sqrt(u*u+v*v));
            if(alpha<=0)continue;
            p.Pick(u/radius,v/radius);
            var c=p.Rgb;int i=4*(y*n+x);
            data[i]=c.B;data[i+1]=c.G;data[i+2]=c.R;data[i+3]=(byte)(alpha*255);
        }
        var result=BitmapSource.Create(n,n,96,96,PixelFormats.Bgra32,null,data,n*4);
        result.Freeze();return result;
    }
}
}
