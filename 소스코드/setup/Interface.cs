using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Interop;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Reflection;
using Microsoft.Win32;
using static MWSetup.Files;
[assembly:AssemblyTitle("MabiShade 설치")]
[assembly:AssemblyProduct("MabiShade Setup")]
[assembly:AssemblyVersion("1.5.8.0")]
[assembly:AssemblyFileVersion("1.5.8.0")]
namespace MWSetup{
internal sealed class SetupWindow {
    CheckBox DesktopShortcut=>Elem<CheckBox>("DesktopShortcut");
    internal readonly Window Win;
    readonly Install install;
    string game="";
    bool busy,finished;
    internal T Elem<T>(string id) where T:class => (T)Win.FindName(id);
    MabiText.BitmapLabel TextOf(string key)=>Elem<MabiText.BitmapLabel>(key);
    Button ButtonOf(string key)=>Elem<Button>(key);
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h,int key,ref int x,int size);
    internal SetupWindow(Install app){
        install=app;
        using(var input=new MemoryStream(Resource("Setup.xaml")))Win=MabiText.BitmapLabel.Load(input);
        using(var input=new MemoryStream(Resource("Tray.ico"))){
            var logo=new IconBitmapDecoder(input,BitmapCreateOptions.PreservePixelFormat,BitmapCacheOption.OnLoad);
            Win.Icon=logo.Frames[5];Elem<Image>("Logo").Source=Win.Icon;
        }
        Elem<ScrollViewer>("Box").MaxHeight=Math.Max(300,SystemParameters.WorkArea.Height-65);
        Win.SourceInitialized+=(s,e)=>{
            var h=new WindowInteropHelper(Win).Handle;int dark=1,black=0x0B0908;
            DwmSetWindowAttribute(h,20,ref dark,4);DwmSetWindowAttribute(h,35,ref black,4);
        };
        Win.Closing+=(s,e)=>{if(busy)e.Cancel=true;};
        ButtonOf("Browse").Click+=(s,e)=>Browse();
        ButtonOf("Go").Click+=async(s,e)=>{
            if(finished){Win.Close();return;}
            if(!IsGame(game)){Browse();return;}
            await Run(false);
        };
        ButtonOf("Remove").Click+=async(s,e)=>{
            if(MessageBox.Show(Win,"장판 필터와 설정 앱을 제거할까요?\n이 설치 프로그램이 추가한 ReShade는 원래 상태로 돌립니다. 저장한 색상은 유지됩니다.","MabiShade 제거",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)==MessageBoxResult.Yes)
                await Run(true);
        };
    }
    void Message(string text,bool error=false){
        TextOf("Status").Text=text;TextOf("Status").Foreground=new SolidColorBrush(error?Color.FromRgb(255,205,130):Color.FromRgb(207,219,228));
    }
    internal void Select(string folder,bool auto){
        game=folder??"";
        bool valid=IsGame(game);var installed=install.Installed;
        bool known=installed.Length!=0&&installed.Equals(game,CI);
        TextOf("Folder").Text=valid?game:"MabinogiMobile.exe를 선택하세요";
        TextOf("Folder").ToolTip=game;
        TextOf("PathMark").Text=valid?(auto?"자동으로 찾음":"직접 선택"):"경로 확인 필요";
        ButtonOf("Go").Content=known?"다시 설치":valid?"설치":"게임 실행 파일 찾기";
        ButtonOf("Go").IsEnabled=true;
        ButtonOf("Remove").Visibility=known?Visibility.Visible:Visibility.Collapsed;
        Elem<ColumnDefinition>("ExtraCol").Width=new GridLength(known?118:0);
        try{
            TextOf("Plan").Text=Runtime.Description;
            if(valid)Runtime.Check(game);
            if(known)Message("설정 앱과 게임을 닫은 뒤 원하는 작업을 선택하세요.");
            else if(valid)Message("게임을 종료한 뒤 설치를 눌러 주세요.");
            else Message("실행 파일을 찾지 못했어요. ‘찾기’로 위치를 지정하세요.",true);
        }catch(Exception ex){
            TextOf("Plan").Text="기존 그래픽 구성 확인 필요";ButtonOf("Go").IsEnabled=false;Message(ex.Message,true);
        }
    }
    bool Browse(){
        var dlg=new OpenFileDialog{FileName=GameExe,Filter="마비노기 모바일|MabinogiMobile.exe",CheckFileExists=true,Multiselect=false,Title="마비노기 모바일 게임 실행 파일 열기"};
        if(dlg.ShowDialog(Win)!=true)return false;
        if(!Path.GetFileName(dlg.FileName).Equals(GameExe,CI)){Message("MabinogiMobile.exe를 선택하세요.",true);return false;}
        Select(Path.GetDirectoryName(dlg.FileName),false);
        return IsGame(game)&&ButtonOf("Go").IsEnabled;
    }
    internal async Task Run(bool remove){
        if(busy)return;
        busy=true;bool done=false;
        bool desktop=DesktopShortcut.IsChecked==true;
        DesktopShortcut.IsEnabled=false;
        ButtonOf("Browse").IsEnabled=ButtonOf("Go").IsEnabled=ButtonOf("Remove").IsEnabled=false;
        ButtonOf("Go").Content=remove?"제거 중…":"설치 중…";
        var bar=Elem<Border>("Progress");bar.Width=35;
        void Update(string msg){Win.Dispatcher.Invoke(()=>{Message(msg);bar.Width=Math.Min(408,bar.Width+90);});}
        try{
            var info=await Task.Run(()=>{
                Install.Validate(game);
                foreach(var name in new[]{"MabiShade","MabiWarningTray"}){
                    var active=Process.GetProcessesByName(name);
                    foreach(var process in active)process.Dispose();
                    if(active.Length!=0)throw new IOException("시계 옆 아이콘을 우클릭해 ‘트레이 앱 종료’를 선택한 뒤 다시 눌러 주세요.");
                }
                if(remove)return install.Remove(Update);
                install.Put(game,Update,desktop);
                return "설정 앱이 준비됐어요. 시스템 트레이를 확인해주세요.\n이 창은 닫아도 됩니다.";
            });
            done=true;bar.Width=450;finished=true;
            if(remove)DesktopShortcut.IsChecked=false;
            TextOf("PathMark").Text=remove?"제거 완료":"설치 완료";
            TextOf("Plan").Text=remove?"MabiShade를 제거했어요.":"설치를 마쳤어요. 게임을 실행해 보세요.";
            TextOf("Info").Text=remove?"기존 설정을 유지했어요. 다시 설치하려면 설치 파일을 열어 주세요.":"트레이 앱을 종료하면 필터도 꺼집니다.\n시작 메뉴에서 ‘MabiShade’를 열면 이전 상태로 돌아옵니다.";
            if(!remove){
                try{
                    using(var p=Process.Start(new ProcessStartInfo(install.Tray){UseShellExecute=false,WorkingDirectory=install.TrayFolder,WindowStyle=ProcessWindowStyle.Hidden})){
                        await Task.Delay(850);
                        if(p.HasExited)throw new IOException();
                    }
                }catch(Exception){info="설치는 완료됐어요. 시작 메뉴에서 ‘MabiShade’를 직접 열어 주세요.";}
            }
            Message(info);
        }catch(Exception ex){
            bar.Width=0;
            string msg=ex is UnauthorizedAccessException?"설치할 폴더와 바탕화면에 쓸 권한이 있는지 확인해 주세요.":ex.Message;
            Message(msg,true);
        }finally{
            busy=false;
            ButtonOf("Go").Content=done?"완료":"다시 시도";
            ButtonOf("Go").IsEnabled=true;
            DesktopShortcut.IsEnabled=!done;
            ButtonOf("Browse").IsEnabled=ButtonOf("Remove").IsEnabled=!done;
            if(done){ButtonOf("Remove").Visibility=Visibility.Collapsed;Elem<ColumnDefinition>("ExtraCol").Width=new GridLength(0);}
        }
    }
    [STAThread] public static int Main(){
        try{
            using(var gate=new Mutex(true,@"Local\MabiWarning.Setup.15",out bool first)){
                if(!first){MessageBox.Show("이미 설치 창이 열려 있습니다.","MabiShade");return 0;}
                var app=new Application();
                var target=Install.Current();
                var screen=new SetupWindow(target);
                screen.Select(Discover(target.Installed),true);
                app.Run(screen.Win);
                return 0;
            }
        }catch(Exception ex){MessageBox.Show(ex.GetBaseException().Message,"MabiShade 설치");return 1;}
    }
}
}
