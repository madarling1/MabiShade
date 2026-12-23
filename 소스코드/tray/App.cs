using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Gdi=System.Drawing;
using Microsoft.Win32;
namespace WarningTray {
internal static class Program {
    const string RunKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    const string AppName="MabiShade";
    static string Exe=>Assembly.GetExecutingAssembly().Location;
    static bool Startup(){
        using(var key=Registry.CurrentUser.OpenSubKey(RunKey,false))
            return string.Equals(key?.GetValue(AppName) as string,"\""+Exe+"\"",StringComparison.OrdinalIgnoreCase);
    }
    static void Startup(bool turnOn){
        using(var key=Registry.CurrentUser.CreateSubKey(RunKey)){
            if(turnOn)key.SetValue(AppName,"\""+Exe+"\"",RegistryValueKind.String);
            else if(Startup())key.DeleteValue(AppName,false);
        }
    }
    static void Error(string s)=>MessageBox.Show(s,"MabiShade",MessageBoxButton.OK,MessageBoxImage.Warning);
    internal static System.Diagnostics.ProcessStartInfo LocationCommand(){
        var explorer=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe");
        return new System.Diagnostics.ProcessStartInfo(explorer,"/select,\""+Exe+"\""){UseShellExecute=false};
    }
    static void OpenLocation(){
        try{System.Diagnostics.Process.Start(LocationCommand())?.Dispose();}
        catch(Exception){Error("파일 탐색기에서 트레이 앱 위치를 열지 못했습니다.\n"+Path.GetDirectoryName(Exe));}
    }
    internal static Forms.ContextMenu CreateMenu(Action open,Action location,Action quit){
        var start=new Forms.MenuItem("Windows 시작 시 실행",(s,e)=>{
            try{Startup(!Startup());}catch(Exception){Error("시작 프로그램 설정을 저장하지 못했습니다.");}
        });
        var menu=new Forms.ContextMenu(new[]{
            new Forms.MenuItem("MabiShade 열기",(s,e)=>open()),
            new Forms.MenuItem("트레이 앱 위치 열기",(s,e)=>location()),
            new Forms.MenuItem("-"), start, new Forms.MenuItem("-"),
            new Forms.MenuItem("트레이 앱 종료",(s,e)=>quit())
        });
        menu.Popup+=(s,e)=>{start.Checked=Startup();};
        return menu;
    }
    [STAThread] static int Main(string[] args){
        try {
            bool first;
            using(var one=new Mutex(true,@"Local\MabiWarningTray.Open.13",out first))
            using(var reopen=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\MabiWarningTray.Show.13")) {
                if(!first){reopen.Set();return 0;}
                Forms.Application.EnableVisualStyles();
                var app=new Application {ShutdownMode=ShutdownMode.OnExplicitShutdown};
                var ui=new Panel();
                var wait=ThreadPool.RegisterWaitForSingleObject(reopen,(_,timedOut)=>{
                    if(!app.Dispatcher.HasShutdownStarted)app.Dispatcher.BeginInvoke(new Action(ui.Open));
                },null,-1,false);
                using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Tray.ico"))
                using(var icon=new Gdi.Icon(stream,Forms.SystemInformation.SmallIconSize))
                using(var tray=new Forms.NotifyIcon {Icon=icon,Text="MabiShade"})
                using(var menu=CreateMenu(()=>app.Dispatcher.BeginInvoke(new Action(ui.Open)),OpenLocation,
                    ()=>{if(ui.Flush()){tray.Visible=false;app.Shutdown();}else ui.Open();})){
                    tray.ContextMenu=menu;
                    tray.MouseUp+=(s,e)=>{
                        if(e.Button!=Forms.MouseButtons.Left)return;
                        app.Dispatcher.BeginInvoke(new Action(ui.Open));
                    };
                    using var running=new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\MabiShade.TrayRunning.15");
                    tray.Visible=true;
                    running.Set();
                    if(Array.IndexOf(args,"--show")>=0)app.Dispatcher.BeginInvoke(new Action(ui.Open));
                    try{app.Run();}
                    finally{running.Reset();wait.Unregister(null);tray.Visible=false;ui.Flush();}
                }
                one.ReleaseMutex();
            }
            return 0;
        }catch(Exception ex){
            Error("MabiShade를 열지 못했습니다.\n"+ex.GetBaseException().Message);return 1;
        }
    }
}
}
