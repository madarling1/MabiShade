using System;
using System.IO;
using System.Collections.Generic;
using System.Reflection;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Markup;
using Forms=System.Windows.Forms;
using System.Windows.Controls.Primitives;
using System.Globalization;
using System.Runtime.InteropServices;
namespace WarningTray {
internal sealed class Panel {
    public readonly Window Win;
    public T Find<T>(string key) where T:class => (T)Win.FindName(key);
    Button Btn(string k) => Find<Button>(k);
    MabiText.BitmapLabel Txt(string k) => Find<MabiText.BitmapLabel>(k);
    Border Block(string k) => Find<Border>(k);
    Slider Bar(string k) => Find<Slider>(k);
    static Color Rgb(string hex)=>(Color)ColorConverter.ConvertFromString(hex);
    static SolidColorBrush Brush(string hex)=>new SolidColorBrush(Rgb(hex));
    static string Hex(Color c)=>"#"+c.R.ToString("X2")+c.G.ToString("X2")+c.B.ToString("X2");
    public Palette Current {get;private set;}
    Palette initial,draft;
    Wheel wheel;
    bool early,editing,refreshing,dirty,failed,hovering,clicked,invalid;
    const double Radius=90,Center=99;
    Canvas Area=>Find<Canvas>("WheelArea");
    TextBox Code=>Find<TextBox>("HexCode");
    ToggleButton Switch=>Find<ToggleButton>("Toggle");
    readonly List<Button> chips=new List<Button>();
    readonly DispatcherTimer delay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(85)};
    readonly DispatcherTimer statusTimer=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(850)};
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd,IntPtr behind,int x,int y,int width,int height,uint flags);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd,out Bounds rect);
    [StructLayout(LayoutKind.Sequential)] struct Bounds{public int left,top,right,bottom;}
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
    static void DarkTitle(IntPtr hwnd){
        int dark=1,black=0,white=0xffffff;
        DwmSetWindowAttribute(hwnd,20,ref dark,4);
        DwmSetWindowAttribute(hwnd,35,ref black,4);
        DwmSetWindowAttribute(hwnd,36,ref white,4);
    }
    public Panel(){
        var asm=Assembly.GetExecutingAssembly();
        using(var stream=asm.GetManifestResourceStream("Panel.xaml")) Win=MabiText.BitmapLabel.Load(stream);
        using(var stream=asm.GetManifestResourceStream("Tray.ico")) {
            var logo=new IconBitmapDecoder(stream,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            Win.Icon=logo.Frames[5];
        }
        var colors=new[]{"#FFF204","#23B0DB","#54F7F2","#FFFFFF","#ABFA55","#FF92D0","#FF963D"};
        var labels=new[]{"노랑","하늘색","청록","흰색","연두","분홍","주황"};
        for(int i=0;i<colors.Length;i++){
            Color color=Rgb(colors[i]);
            var button=new Button{Tag=color,Width=29,Height=29,Padding=new Thickness(2),Margin=new Thickness(0,0,1,0),
                Background=Brush("#101013"),ToolTip=labels[i]+"  "+colors[i],Content=new Border{
                    Width=21,Height=21,CornerRadius=new CornerRadius(11),Background=new SolidColorBrush(color)}};
            System.Windows.Automation.AutomationProperties.SetName(button,labels[i]);
            button.Click+=(s,e)=>Choose(color);
            chips.Add(button);Find<StackPanel>("Swatches").Children.Add(button);
        }
        Btn("Early").Click+=(s,e)=>Edit(true);
        Btn("Active").Click+=(s,e)=>Edit(false);
        Btn("Undo").Click+=(s,e)=>{Current=initial;Change(true);};
        Btn("Done").Click+=(s,e)=>Hide();
        Btn("Cancel").Click+=(s,e)=>EndEdit(false);
        Btn("Apply").Click+=(s,e)=>EndEdit(true);
        Switch.Checked+=SwitchFilter;
        Switch.Unchecked+=SwitchFilter;
        Bar("Level").ValueChanged+=(s,e)=>Sliders();
        Bar("Strength").ValueChanged+=(s,e)=>Sliders();
        Bar("Value").ValueChanged+=(s,e)=>{
            if(refreshing||!editing)return;
            wheel.Value=Bar("Value").Value/100;Pick();
        };
        Code.TextChanged+=(s,e)=>ReadCode();
        Code.GotKeyboardFocus+=(s,e)=>Code.SelectAll();
        Code.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Enter){EndEdit(true);e.Handled=true;}
        };
        Area.MouseLeftButtonDown+=(s,e)=>{
            var point=e.GetPosition(Area);
            if(!Inside(point))return;
            Area.Focus();Area.CaptureMouse();clicked=true;
            PickAt(point);e.Handled=true;
        };
        Area.MouseMove+=(s,e)=>{
            if(e.LeftButton==MouseButtonState.Pressed&&Area.IsMouseCaptured)PickAt(e.GetPosition(Area));
            else if(!clicked)HoverAt(e.GetPosition(Area));
        };
        Area.MouseLeftButtonUp+=(s,e)=>{
            if(!Area.IsMouseCaptured)return;
            PickAt(e.GetPosition(Area));Area.ReleaseMouseCapture();e.Handled=true;
        };
        Area.MouseLeave+=(s,e)=>{clicked=false;StopHover();};
        Area.KeyDown+=(s,e)=>{
            if(e.Key==Key.Left||e.Key==Key.Right)wheel.Hue=(wheel.Hue+(e.Key==Key.Left?358:2))%360;
            else if(e.Key==Key.Up||e.Key==Key.Down)wheel.Saturation=Math.Max(0,Math.Min(1,wheel.Saturation+(e.Key==Key.Up?.02:-.02)));
            else return;
            Pick();e.Handled=true;
        };
        Win.PreviewKeyDown+=(s,e)=>{
            if(e.Key==Key.Escape){
                if(editing)EndEdit(false);else Hide();
                e.Handled=true;
            }
        };
        Win.SourceInitialized+=(s,e)=>DarkTitle(new WindowInteropHelper(Win).Handle);
        Win.Closing+=(s,e)=>{e.Cancel=true;Hide();};
        delay.Tick+=(s,e)=>Flush();
        statusTimer.Tick+=(s,e)=>Status();
        Win.IsVisibleChanged+=(s,e)=>{if(Win.IsVisible)statusTimer.Start();else statusTimer.Stop();};
        Current=initial=Settings.Read();Refresh();Status();
    }
    void Status(){
        int connection=Settings.Connection();
        Txt("Status").Text=connection==2 ? "게임 연결됨" : connection==1 ? "ReShade 효과 꺼짐" : "게임 연결 대기";
        Find<System.Windows.Shapes.Ellipse>("Dot").Fill=Brush(connection==2?"#69E2A8":connection==1?"#FFCE6D":"#9BAFC3");
    }
    void SwitchFilter(object sender,RoutedEventArgs e){
        if(refreshing)return;
        var p=Current;p.Mode=Switch.IsChecked==true?1:2;
        Current=p;Change(true);
    }
    void Sliders(){
        if(refreshing)return;
        var p=Current;
        p.Level=(int)Math.Round(Bar("Level").Value);
        p.Strength=(int)Math.Round(Bar("Strength").Value);
        if(p.Mode==0)p.Mode=1;
        Current=p;Change(false);
    }
    void Change(bool immediate){
        dirty=true;failed=false;Refresh();delay.Stop();
        if(immediate)Flush();else delay.Start();
    }
    public bool Flush(){
        delay.Stop();if(!dirty)return true;
        try{
            Settings.Write(Current);dirty=false;failed=false;Note();return true;
        }catch(Exception ex) when (ex is IOException || ex is UnauthorizedAccessException){
            failed=true;Note();return false;
        }
    }
    void Note(){
        Txt("Note").Foreground=Brush(failed||invalid?"#FFD373":"#BCC1C9");
        Txt("Note").Text=failed?"저장 실패 · 설정 폴더의 쓰기 권한을 확인해 주세요.":
            invalid?"색상 코드를 6자리로 입력해 주세요. 예시  #FFF204":
            editing && (!Current.Enabled||Current.Strength==0)?"색상 선택 중에는 미리보기에만 필터가 켜져요.":
            editing?"원 위에서 색을 미리 보고 클릭으로 선택한 뒤 적용하세요.":
            dirty?"저장 중…":
            !Current.Enabled?"필터가 꺼져 있어요. 선택한 색과 강도는 유지돼요.":
            Current.Strength==0?"필터 강도가 0%여서 게임의 원래 색이 보여요.":
            "예비 장판이나 본장판을 누르면 색상표가 열려요.";
    }
    void Edit(bool first){
        if(!editing)draft=Current;
        editing=true;early=first;clicked=false;
        var disk=Find<Image>("Disk");
        if(disk.Source==null)disk.Source=Wheel.Disk(450);
        Choose(early?draft.Early:draft.Active);
        Area.Focus();
    }
    void EndEdit(bool apply){
        if(!editing || (apply&&invalid))return;
        if(Area.IsMouseCaptured)Area.ReleaseMouseCapture();
        editing=false;invalid=false;hovering=false;
        if(apply){
            var p=Current;p.Early=draft.Early;p.Active=draft.Active;
            if(p.Mode==0)p.Mode=1;
            Current=p;Change(true);
        }else Refresh();
        Btn(early?"Early":"Active").Focus();
    }
    void Choose(Color color){
        wheel=Wheel.From(color);
        Pick();
    }
    void ReadCode(){
        if(refreshing||!editing)return;
        string code=Code.Text;
        if(code.StartsWith("#"))code=code.Substring(1);
        int value=0;
        invalid=code.Length!=6 || !int.TryParse(code,NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out value);
        if(invalid){Btn("Apply").IsEnabled=false;Note();return;}
        wheel=Wheel.From(Color.FromRgb((byte)(value>>16),(byte)(value>>8),(byte)value));
        Pick(true);
    }
    static bool Inside(Point p){
        double x=p.X-Center,y=p.Y-Center;
        return x*x+y*y<=Radius*Radius;
    }
    internal void PickAt(Point p){
        wheel.Pick((p.X-Center)/Radius,(p.Y-Center)/Radius);
        Pick();
    }
    void Pick(bool keepCode=false){
        hovering=false;invalid=false;
        if(early)draft.Early=wheel.Rgb;else draft.Active=wheel.Rgb;
        Refresh(keepCode);
    }
    internal void HoverAt(Point p){
        if(!editing||invalid||!Inside(p)){StopHover();return;}
        var temp=wheel;temp.Pick((p.X-Center)/Radius,(p.Y-Center)/Radius);
        var sample=draft;
        if(early)sample.Early=temp.Rgb;else sample.Active=temp.Rgb;
        hovering=true;Preview(sample);
    }
    internal void StopHover(){
        if(hovering){hovering=false;Preview(draft);}
    }
    void Preview(Palette p){
        if(editing){
            p.Mode=1;
            if(p.Strength==0)p.Strength=100;
        }
        Find<Image>("View").Source=Sample.Make(p);
    }
    void Refresh(bool keepCode=false){
        refreshing=true;
        try{
            var p=editing?draft:Current;
            Switch.IsChecked=Current.Enabled;
            Find<StackPanel>("Controls").Visibility=editing?Visibility.Collapsed:Visibility.Visible;
            Find<Grid>("Picker").Visibility=editing?Visibility.Visible:Visibility.Collapsed;
            for(int i=0;i<2;i++){
                string key=i==0?"Early":"Active";
                Color color=i==0?p.Early:p.Active;
                bool selected=editing && early==(i==0);
                Block(key+"Chip").Background=new SolidColorBrush(color);
                Txt(key+"Hex").Text=Hex(color);
                Btn(key).BorderBrush=Brush(selected?"#76E5ED":"#373739");
                Btn(key).Background=Brush(selected?"#10252A":"#151516");
            }
            if(editing){
                var focus=early?p.Early:p.Active;
                if(!keepCode)Code.Text=Hex(focus);
                foreach(var chip in chips)chip.BorderBrush=Brush((Color)chip.Tag==focus?"#FFFFFF":"Transparent");
                Bar("Value").Value=Math.Round(wheel.Value*100);
                Txt("ValueText").Text=Bar("Value").Value+"%";
                var point=wheel.Marker(Radius);
                var target=Find<Grid>("Mark");
                Canvas.SetLeft(target,Center+point.X-target.Width/2);
                Canvas.SetTop(target,Center+point.Y-target.Height/2);
                Btn("Apply").IsEnabled=!invalid;
            }
            Bar("Level").Value=p.Level;Bar("Strength").Value=p.Strength;
            Txt("LevelText").Text=p.Level+"%";Txt("StrengthText").Text=p.Strength+"%";
            Btn("Undo").IsEnabled=!Current.Equals(initial);
            Preview(p);Note();
        }finally{refreshing=false;}
    }
    public void Open(){
        if(!Win.IsVisible){
            if(!dirty)Current=Settings.Read();
            initial=Current;Refresh();Status();
            Win.Show();
        }
        if(Win.WindowState==WindowState.Minimized)Win.WindowState=WindowState.Normal;
        if(Win.WindowState==WindowState.Normal){
            var area=Forms.Screen.FromPoint(Forms.Cursor.Position).WorkingArea;
            var handle=new WindowInteropHelper(Win).Handle;
            Bounds r;
            if(GetWindowRect(handle,out r)){
                int w=Math.Min(area.Width,r.right-r.left),h=Math.Min(area.Height,r.bottom-r.top);
                SetWindowPos(handle,IntPtr.Zero,area.Left+(area.Width-w)/2,area.Top+(area.Height-h)/2,w,h,0x14);
            }
        }
        if(Win.ShowActivated)Win.Activate();
    }
    public void Hide(){
        if(editing)EndEdit(false);
        if(Flush()&&Win.IsVisible)Win.Hide();
    }
}
}
