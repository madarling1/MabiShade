using System;
using System.IO;
using System.Diagnostics;
using System.Net;
using System.Linq;
using System.Collections.Generic;
using static System.IO.Path;
using static MWSetup.Files;

[assembly:System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8")]
namespace MWSetup {
internal static class Runtime {
    internal const string Download="https://reshade.me/downloads/ReShade_Setup_6.9.1_Addon.exe";
    internal const string SetupSHA="BBC176D567B1C4F68B91F1362FB24F3F607104A494F431D99427C2D819551F5A";
    internal const string Full="DF86E94E6ED75C8CC19866A33064CA6467E6122F8BCDB595F8D234241540852B";
    internal const string Basic="6A8C5EEF0E68EDC7CBC97D5BB215A765345BF02D945D2FD16D7807F77CC4A5A5";
    internal static string Module(string game){
        var present=new[]{"dxgi.dll","d3d11.dll"}.Where(x=>File.Exists(Combine(game,x))).ToArray();
        if(present.Length>1)throw new IOException("dxgi.dll과 d3d11.dll이 모두 있습니다. 기존 그래픽 구성을 확인해 주세요.");
        foreach(var alt in new[]{"d3d12.dll","d3d10.dll","d3d9.dll","opengl32.dll"}){
            var location=Combine(game,alt);
            if(File.Exists(location)&&FileVersionInfo.GetVersionInfo(location).ProductName=="ReShade")
                throw new IOException("기존 ReShade의 그래픽 방식이 다릅니다. DirectX 11 설치 상태를 확인해 주세요.");
        }
        return PathOf(game,present.FirstOrDefault()??"dxgi.dll");
    }
    internal const string Description="ReShade 6.9.1 Full Addon 사용.";
    internal static void Check(string game){
        var sha=SHA(Read(Module(game)));
        if(sha==Full||sha==Basic||sha=="-")return;
        throw new IOException("기존 그래픽 DLL을 확인할 수 없습니다. 파일을 덮어쓰지 않았습니다. ReShade 6.9.1 애드온 지원판이 필요합니다.");
    }
    internal static byte[] Fetch(){
        var local=Combine(AppDomain.CurrentDomain.BaseDirectory,GetFileName(Download));
        if(File.Exists(local)){
            var copy=Read(local);
            if(SHA(copy)==SetupSHA)return copy;
        }
        ServicePointManager.SecurityProtocol=SecurityProtocolType.Tls12;
        var req=(HttpWebRequest)WebRequest.Create(Download);
        req.AllowAutoRedirect=false;req.Timeout=30000;req.ReadWriteTimeout=30000;
        req.UserAgent="MabiShadeSetup/1.5.8";
        using(var res=(HttpWebResponse)req.GetResponse()){
            if(res.StatusCode!=HttpStatusCode.OK)throw new IOException("공식 다운로드 주소를 확인할 수 없습니다.");
            using(var src=res.GetResponseStream())
            using(var dst=new MemoryStream()){
                var buf=new byte[65536];int n;
                while((n=src.Read(buf,0,buf.Length))>0){
                    if(dst.Length+n>8000000)throw new IOException("다운로드 파일 크기가 예상과 다릅니다.");
                    dst.Write(buf,0,n);
                }
                return dst.ToArray();
            }
        }
    }
    internal class Payload {internal byte[] Dll,Config;}
    internal static Payload Prepare(string game,string home,Action<string> report){
        report("공식 ReShade 6.9.1 설치 파일을 확인하고 있어요.");
        byte[] setup;
        try{setup=Fetch();}
        catch(WebException network){throw new IOException("공식 사이트에 연결할 수 없습니다. 인터넷을 확인하거나 공식 ReShade_Setup_6.9.1_Addon.exe를 이 설치 파일 옆에 두세요.",network);}
        if(SHA(setup)!=SetupSHA)throw new IOException("공식 설치 파일의 SHA-256이 일치하지 않아 실행하지 않았습니다.");
        string stage=PathOf(home,"stage-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stage);
        var installer=Combine(stage,GetFileName(Download));
        var exe=Combine(stage,GameExe);
        try{
            // The official installer inspects PE metadata. Only its verified output is deployed.
            Write(installer,setup);
            File.Copy(PathOf(game,GameExe),exe);
            File.SetAttributes(exe,FileAttributes.Normal);
            report("공식 설치 프로그램으로 DirectX 11 구성을 준비하고 있어요.");
            using(var locked=File.Open(installer,FileMode.Open,FileAccess.Read,FileShare.Read)){
                using(var h=System.Security.Cryptography.SHA256.Create()){
                    if(BitConverter.ToString(h.ComputeHash(locked)).Replace("-","")!=SetupSHA)throw new IOException("설치 원본이 변경되었습니다.");
                }
                using(var child=Process.Start(new ProcessStartInfo(installer,"--headless --api dxgi \""+exe+"\""){
                    WorkingDirectory=stage,UseShellExecute=false,CreateNoWindow=true,WindowStyle=ProcessWindowStyle.Hidden
                })){
                    if(!child.WaitForExit(100000))throw new IOException("공식 설치 프로그램의 응답이 지연되고 있습니다. 잠시 후 다시 시도하세요.");
                    if(child.ExitCode!=0)throw new IOException("공식 ReShade 설치 프로그램이 작업을 완료하지 못했습니다. 인터넷 연결과 폴더 권한을 확인하세요.");
                }
            }
            var payload=new Payload{Dll=Read(Combine(stage,"dxgi.dll")),Config=Read(Combine(stage,"ReShade.ini"))};
            if(SHA(payload.Dll)!=Full||payload.Config==null||Text(payload.Config).Contains(stage))
                throw new IOException("ReShade 구성 검증에 실패했습니다. 기존 환경을 유지합니다.");
            return payload;
        }finally{
            foreach(string f in new[]{installer,exe,Combine(stage,"dxgi.dll"),Combine(stage,"ReShade.ini"),Combine(stage,"ReShade.log"),Combine(stage,"ReShadePreset.ini")}){
                try{if(File.Exists(f))File.Delete(f);}catch(IOException){}catch(UnauthorizedAccessException){}
            }
            try{Directory.Delete(stage,false);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}
}
