using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Markup;
using System.Windows.Automation.Peers;
namespace MabiText {
public sealed class BitmapLabel : Control {
    public static Window Load(Stream resource){
        using(var reader=new StreamReader(resource)){
            string markup=reader.ReadToEnd().Replace("__APP__",typeof(BitmapLabel).Assembly.GetName().Name);
            return (Window)XamlReader.Parse(markup);
        }
    }
    const FrameworkPropertyMetadataOptions Redraw=FrameworkPropertyMetadataOptions.AffectsMeasure|FrameworkPropertyMetadataOptions.AffectsRender;
    public static readonly DependencyProperty TextProperty=DependencyProperty.Register("Text",typeof(string),typeof(BitmapLabel),new FrameworkPropertyMetadata("",Redraw));
    public string Text{get=>(string)GetValue(TextProperty)??"";set=>SetValue(TextProperty,value);}
    public TextWrapping TextWrapping{get;set;}
    public TextTrimming TextTrimming{get;set;}
    public double LineHeight{get;set;}
    readonly List<Stamp> lines=new List<Stamp>();
    readonly List<BitmapSource> tinted=new List<BitmapSource>();
    Color color;
    double scale=1,step;
    internal int Level{get;private set;}
    internal int PixelWidth{get;private set;}
    internal bool Baked=>Sheet.IsBaked((int)FontSize,Level,Text);
    public BitmapLabel(){
        Focusable=false;IsTabStop=false;
        SnapsToDevicePixels=true;
        RenderOptions.SetBitmapScalingMode(this,BitmapScalingMode.HighQuality);
    }
    protected override void OnDpiChanged(DpiScale oldDpi,DpiScale newDpi){
        base.OnDpiChanged(oldDpi,newDpi);InvalidateMeasure();InvalidateVisual();
    }
    IEnumerable<string> Split(string input,int size,double max){
        foreach(string raw in input.Replace("\r","").Split('\n')){
            string s=raw;
            while(s.Length!=0&&(TextWrapping!=TextWrapping.NoWrap||TextTrimming!=TextTrimming.None)){
                int n=0;double width=0;
                while(n<s.Length&&width+Sheet.Width(s[n],size)<=max){
                    width+=Sheet.Width(s[n],size);n++;
                }
                if(n>=s.Length)break;
                if(TextTrimming!=TextTrimming.None){
                    while(n>0&&width+Sheet.Width('…',size)>max)width-=Sheet.Width(s[--n],size);
                    s=s.Substring(0,n)+"…";break;
                }
                int k=n>1?s.LastIndexOf(' ',n-1):-1;
                int slash=n>1?s.LastIndexOf('\\',n-1):-1;
                if(slash>2)k=slash+1;
                int take=k>0?k:Math.Max(1,n);
                yield return s.Substring(0,take);
                s=s.Substring(take).TrimStart();
            }
            if(s.Length!=0)yield return s;
        }
    }
    protected override Size MeasureOverride(Size constraint){
        lines.Clear();tinted.Clear();PixelWidth=0;
        Level=Sheet.Level(VisualTreeHelper.GetDpi(this).DpiScaleX);
        scale=Level/100.0;
        int size=(int)Math.Round(FontSize);
        if(Text.Length==0)return new Size(0,0);
        foreach(string s in Split(Text,size,constraint.Width-2/scale)){
            var run=Sheet.Line(s,size,Level);
            lines.Add(run);PixelWidth=Math.Max(PixelWidth,run.W);
        }
        step=LineHeight>0?LineHeight:size;
        return new Size(Math.Ceiling(PixelWidth/scale),lines.Count*step);
    }
    protected override void OnRender(DrawingContext dc){
        var ink=(Foreground as SolidColorBrush)?.Color??Colors.White;
        if(color!=ink){color=ink;tinted.Clear();}
        double device=VisualTreeHelper.GetDpi(this).DpiScaleX;
        for(int j=0;j<lines.Count;j++){
            var run=lines[j];if(tinted.Count<=j)tinted.Add(run.Tint(ink));
            double h=run.H/scale;
            double top=Math.Round((step*j+(step-h)*.5)*device)/device;
            dc.DrawImage(tinted[j],new Rect(0,top,run.W/scale,h));
        }
    }
    protected override AutomationPeer OnCreateAutomationPeer()=>new LabelPeer(this);
    sealed class LabelPeer:FrameworkElementAutomationPeer{
        public LabelPeer(BitmapLabel label):base(label){}
        protected override string GetNameCore()=>((BitmapLabel)Owner).Text;
        protected override string GetClassNameCore()=>"TextBlock";
        protected override AutomationControlType GetAutomationControlTypeCore()=>AutomationControlType.Text;
    }
}
}
