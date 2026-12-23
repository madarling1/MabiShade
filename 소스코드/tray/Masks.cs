using System;
using System.IO;
using System.IO.Compression;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MabiText {
// A full label or one quarter-pixel phase of a glyph. Coverage is shared by all colors.
internal sealed class Stamp {
    internal readonly byte[] Alpha;
    internal readonly int W,H;
    internal readonly double Advance;
    internal Stamp(int w,int h,double advance,byte[] alpha=null){
        W=w;H=h;Advance=advance;Alpha=alpha??new byte[w*h];
    }
    internal BitmapSource Tint(Color ink){
        byte[] pixels=new byte[Alpha.Length*4];
        for(int i=0;i<Alpha.Length;i++){
            int a=Alpha[i]*ink.A/255;
            pixels[i*4]=(byte)((ink.B*a+127)/255);
            pixels[i*4+1]=(byte)((ink.G*a+127)/255);
            pixels[i*4+2]=(byte)((ink.R*a+127)/255);
            pixels[i*4+3]=(byte)a;
        }
        var img=BitmapSource.Create(W,H,96,96,PixelFormats.Pbgra32,null,pixels,W*4);
        img.Freeze();return img;
    }
}
internal static class Sheet {
    internal static readonly int[] Levels={100,125,150,175,200};
    internal static int Level(double dpi){
        int best=Levels[0];foreach(int n in Levels)if(Math.Abs(dpi*100-n)<Math.Abs(dpi*100-best))best=n;
        return best;
    }
    internal static GlyphTypeface Face;
    static readonly Dictionary<string,Stamp> tiles=new Dictionary<string,Stamp>(StringComparer.Ordinal);
    internal static string Key(int size,int level,int phase,string text)=>level+"/"+size+"/"+phase+"/"+text;
    internal static bool IsBaked(int size,int level,string text)=>tiles.ContainsKey(Key(size,level,4,text));
#if BAKE
    internal static void Save(string path){
        using(var file=File.Create(path))
        using(var zip=new DeflateStream(file,CompressionLevel.Optimal))
        using(var w=new BinaryWriter(zip)){
            w.Write(tiles.Count);
            foreach(var kv in tiles){
                var t=kv.Value;
                w.Write(kv.Key);w.Write(t.W);w.Write(t.H);w.Write(t.Advance);w.Write(t.Alpha);
            }
        }
        Console.WriteLine("Baked "+tiles.Count+" regular labels / glyph phases");
    }
    internal static void Bake(string s,int size,int level){
        if(s.Length==0)return;
        var key=Key(size,level,4,s);
        if(!tiles.ContainsKey(key))tiles.Add(key,Line(s,size,level));
    }
#else
    static Sheet(){
        Face=new GlyphTypeface(new Uri("pack://application:,,,/fonts/lee_seoyun.ttf",UriKind.Absolute));
        using(var file=Assembly.GetExecutingAssembly().GetManifestResourceStream("TextMasks.bin"))
        using(var zip=new DeflateStream(file,CompressionMode.Decompress))
        using(var r=new BinaryReader(zip)){
            for(int n=r.ReadInt32();n>0;n--){
                string k=r.ReadString();int w=r.ReadInt32(),h=r.ReadInt32();double advance=r.ReadDouble();
                tiles.Add(k,new Stamp(w,h,advance,r.ReadBytes(checked(w*h))));
            }
        }
    }
#endif
    static ushort Index(char c){
        return Face.CharacterToGlyphMap.TryGetValue(c,out var i)?i:Face.CharacterToGlyphMap['?'];
    }
    internal static double Width(char c,int size)=>Face.AdvanceWidths[Index(c)]*size;
    // Rasterize the unmodified outline at 4x. A single alpha channel avoids RGB edges.
    internal static Stamp Letter(char c,int size,int level,int phase){
        string key=Key(size,level,phase,c.ToString());
        if(tiles.TryGetValue(key,out var stamp))return stamp;
        const int S=4;
        double px=size*level/100d;var idx=Index(c);
        double adv=Face.AdvanceWidths[idx]*px;
        int w=(int)Math.Ceiling(adv)+4,h=(int)Math.Round(px,MidpointRounding.AwayFromZero);
        var result=new Stamp(w,h,adv);
        if(!char.IsWhiteSpace(c)){
            var v=new DrawingVisual();
            using(var dc=v.RenderOpen()){
                dc.PushTransform(new TranslateTransform(2*S+phase,Math.Round(px*Face.Baseline*S)));
                dc.DrawGeometry(Brushes.White,null,Face.GetGlyphOutline(idx,px*S,px*S));
                dc.Pop();
            }
            var rt=new RenderTargetBitmap(w*S,h*S,96,96,PixelFormats.Pbgra32);
            rt.Render(v);
            byte[] buf=new byte[w*S*h*S*4];rt.CopyPixels(buf,w*S*4,0);
            for(int y=0;y<h;y++)for(int x=0;x<w;x++){
                int a=0;
                for(int j=0;j<S;j++)for(int i=0;i<S;i++)
                    a+=buf[((y*S+j)*w*S+x*S+i)*4+3];
                result.Alpha[y*w+x]=(byte)((a+8)/16);
            }
        }
        tiles.Add(key,result);
        return result;
    }
    internal static Stamp Line(string text,int size,int level){
        if(IsBaked(size,level,text))return tiles[Key(size,level,4,text)];
        double advance=0;foreach(char c in text)advance+=Width(c,size)*level/100.0;
        int h=(int)Math.Round(size*level/100d,MidpointRounding.AwayFromZero);
        var line=new Stamp((int)Math.Ceiling(advance)+2,h,advance);
        double pen=0;
        foreach(var c in text){
            int px=(int)pen;
            var t=Letter(c,size,level,(int)((pen-px)*4));
            int start=px-1;
            for(int y=0;y<h;y++)for(int x=0;x<t.W;x++){
                if(start+x<0||start+x>=line.W)continue;
                int a=t.Alpha[y*t.W+x];
                int i=y*line.W+start+x;
                line.Alpha[i]=(byte)(a+(line.Alpha[i]*(255-a)+127)/255);
            }
            pen+=t.Advance;
        }
        return line;
    }
}
}
