using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;
using static System.IO.Path;
using static MWSetup.Files;

namespace MWSetup {
internal sealed class Install {
    internal readonly string Home,Menu,Desktop,Receipt;
    internal string Installed=>File.Exists(Receipt)?File.ReadLines(Receipt).FirstOrDefault()??"":"";
    const string TrayName="MabiShade.exe",LinkName="MabiShade.lnk",Notices="MabiShade-LICENSE.txt";
    const string PreviousTray="MabiWarningTray.exe",PreviousLink="장판 색상 (MabiWarning).lnk";
    const string FolderMarker="TrayFolder|";
    internal readonly string TrayFolder; // Preserve the installed 1.5.6 location on upgrade.
    internal string Tray=>PathOf(TrayFolder,TrayName);
    internal static string CheckTrayFolder(string path){
        if(string.IsNullOrWhiteSpace(path)||path.Length<3||!char.IsLetter(path[0])||path[1]!=':'||path[2]!='\\'||
            path.IndexOfAny(new[]{'|','\r','\n','"','*','?'})>=0||path.IndexOf(':',2)>=0)
            throw new IOException("트레이 앱은 이 PC의 폴더를 선택해 주세요.");
        string folder=GetFullPath(path);
        if(folder.Length>3)folder=folder.TrimEnd('\\');
        if(File.Exists(folder))throw new IOException("트레이 앱을 설치할 폴더를 선택해 주세요.");
        Guard(folder);
        return folder;
    }
    string SavedFolder(string[] lines){
        if(lines.Length<2||!lines[1].StartsWith(FolderMarker,StringComparison.Ordinal))return Home;
        return CheckTrayFolder(lines[1].Substring(FolderMarker.Length));
    }
    internal const string OldAddon="A463D47992178440A13C9AB0243BFCF68A8F0C71F5B77B63EDBDC0967FE3A384";
    internal const string OldEffect="16D6F31CD891DADA980B6F58056015FEF91878F758C6AF667823040216910C9D";
    const string Addon="MabiWarning.addon64", Effect="MabiWarning.fx";
    internal Install(string home,string menu,string desktop){
        Home=home;Menu=menu;Desktop=desktop;Receipt=PathOf(home,"install.txt");
        TrayFolder=File.Exists(Receipt)?SavedFolder(File.ReadAllLines(Receipt)):Home;
    }
    internal static string Profile(string root){
        string home=Combine(root,"MabiShade"),old=Combine(root,"MabiWarning");
        if(File.Exists(Combine(home,"install.txt")))return home;
        if(File.Exists(Combine(old,"install.txt")))return old;
        if(!File.Exists(Combine(home,"장판색상.txt")) && File.Exists(Combine(old,"장판색상.txt")))return old;
        return home;
    }
    internal static Install Current()=>new Install(
        Profile(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)),
        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
    sealed class Item {
        internal string Id,Rel,Path,Original,Last;
        internal byte[] Before,Data;
        internal string Line=>string.Join("|",Id,Rel,Original,Last);
    }
    string Target(string game,string id,string rel){
        if(rel.Length==0 || IsPathRooted(rel)||rel.Split('\\','/').Any(s=>s==".."||s==""))throw new IOException("설치 위치가 올바르지 않습니다.");
        switch(id){
            case "Tray":if(rel==TrayName)return PathOf(TrayFolder,rel);if(rel==PreviousTray)return PathOf(Home,rel);break;
            case "Link":if(rel==LinkName||rel==PreviousLink)return PathOf(Menu,rel);break;
            case "Notices":if(rel==Notices)return PathOf(TrayFolder,rel);break;
            case "Desktop":
                if(string.IsNullOrWhiteSpace(Desktop))throw new IOException("Windows 바탕화면 위치를 확인할 수 없습니다.");
                if(rel==LinkName)return PathOf(Desktop,rel);
                break;
            case "Pointer":if(rel=="preset.txt")return PathOf(Home,rel);break;
            case "Runtime":if(rel=="dxgi.dll"||rel=="d3d11.dll")return PathOf(game,rel);break;
            case "Config":if(rel=="ReShade.ini")return PathOf(game,rel);break;
            case "Addon":if(GetFileName(rel)==Addon)return PathOf(game,rel);break;
            case "Effect":if(GetFileName(rel)==Effect)return PathOf(game,rel);break;
            case "Preset":if(rel.EndsWith(".ini",CI)&&!GetFileName(rel).Equals("ReShade.ini",CI))return PathOf(game,rel);break;
        }
        throw new IOException("지원하지 않는 설치 기록입니다. 기존 파일을 유지합니다.");
    }
    string Backup(Item item)=>PathOf(Home,@"backup\"+item.Id+"-"+item.Original+".bak");
    Dictionary<string,Item> Load(string game){
        var old=new Dictionary<string,Item>();
        if(!File.Exists(Receipt))return old;
        var lines=File.ReadAllLines(Receipt);
        if(lines.Length<2||!game.Equals(lines[0],CI))throw new IOException("다른 경로의 설치 기록이 있습니다. 기존 설치를 먼저 제거해 주세요.");
        if(!TrayFolder.Equals(SavedFolder(lines),CI))throw new IOException("설치 위치가 변경되었습니다. 설치 창을 다시 열어 주세요.");
        int first=lines[1].StartsWith(FolderMarker,StringComparison.Ordinal)?2:1;
        if(lines.Length<=first)throw new IOException("설치 기록이 손상되었습니다.");
        foreach(string line in lines.Skip(first)){
            var cols=line.Split('|');
            if(cols.Length!=4 || !System.Text.RegularExpressions.Regex.IsMatch(cols[2],@"^(?:[0-9A-F]{64}|-)$"))
                throw new IOException("설치 기록이 손상되었습니다.");
            var it=new Item{Id=cols[0],Rel=cols[1],Original=cols[2],Last=cols[3],Path=Target(game,cols[0],cols[1])};
            old.Add(it.Id,it);
        }
        return old;
    }
    byte[] Original(Item it){
        if(it.Original=="-")return null;
        var data=Read(Backup(it));
        if(SHA(data)!=it.Original)throw new IOException("원본 백업이 손상되었습니다. 설치를 중단합니다.\n"+it.Rel);
        return data;
    }
    internal static void Validate(string game){
        if(!IsGame(game))throw new IOException("마비노기 모바일 PC판의 MabinogiMobile.exe를 선택해 주세요.");
        Guard(game);
        var procs=Process.GetProcessesByName("MabinogiMobile");
        foreach(var p in procs)p.Dispose();
        if(procs.Length!=0)throw new IOException("게임을 완전히 종료한 뒤 다시 눌러 주세요.");
    }
    static string Subdir(string game,string raw){
        var folder=raw.Trim().Trim('"').Replace('/','\\').TrimEnd('\\');
        while(folder.EndsWith(@"\**"))folder=folder.Substring(0,folder.Length-3);
        string p=GetFullPath(Combine(game,folder)).TrimEnd('\\');
        if(p.Equals(game,CI))return "";
        return p.StartsWith(game+"\\",CI)?p.Substring(game.Length+1):null;
    }
    static string PresetLocation(string game,string details){
        string file=Val(details,"GENERAL","StartupPresetPath");
        if(file=="")file=Val(details,"GENERAL","PresetPath");
        if(file=="")return "ReShadePreset.ini";
        string full=PathOf(game,file);
        string rel=full.Substring(game.Length+1);
        if(!rel.EndsWith(".ini",CI)||GetFileName(rel).Equals("ReShade.ini",CI))
            throw new IOException("게임 폴더 안의 ReShade .ini 프리셋만 지원합니다.");
        return rel;
    }
    byte[] Shortcut(){
        var temp=PathOf(Home,Guid.NewGuid().ToString("N")+".lnk");
        object shell=null,shortcut=null;
        try{
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell",true));
            dynamic link=((dynamic)shell).CreateShortcut(temp);
            shortcut=link;link.TargetPath=Tray;link.WorkingDirectory=TrayFolder;link.Arguments="--show";
            link.Description="MabiShade";link.Save();
            return Read(temp)??throw new IOException("시작 메뉴 바로가기를 만들 수 없습니다.");
        }finally{
            if(shortcut!=null)Marshal.FinalReleaseComObject(shortcut);
            if(shell!=null)Marshal.FinalReleaseComObject(shell);
            if(File.Exists(temp))File.Delete(temp);
        }
    }
    internal void Put(string path,Action<string> report,bool desktopShortcut){
        var game=GetFullPath(path).TrimEnd('\\');Validate(game);
        Runtime.Check(game);
        var old=Load(game);
        var retired=new List<Item>();
        // Restore only files still owned by the previous installer, in the same transaction.
        void Retire(string id,string name){
            if(!old.TryGetValue(id,out var prior)||prior.Rel!=name)return;
            prior.Before=Read(prior.Path);
            if(prior.Before!=null && SHA(prior.Before)!=prior.Last)
                throw new IOException("기존 파일이 변경되어 그대로 두었습니다. 파일을 확인해 주세요.\n"+name);
            prior.Data=Original(prior);
            retired.Add(prior);
            old.Remove(id);
        }
        Retire("Tray",PreviousTray);
        Retire("Link",PreviousLink);
        var list=new List<Item>();
        void Plan(string id,string rel,byte[] data,string allowed=null){
            var it=new Item{Id=id,Rel=rel,Path=Target(game,id,rel),Data=data,Last=SHA(data)};
            it.Before=Read(it.Path);var prior=SHA(it.Before);
            if(old.TryGetValue(id,out var orig)){
                if(!orig.Rel.Equals(rel,CI))throw new IOException("기존 설치 위치가 바뀌었습니다. 먼저 장판 필터를 제거한 뒤 다시 설치하세요.\n"+rel);
                it.Original=orig.Original;
                Original(orig);
                // Only restore a whole preset when the user has not edited it since setup.
                if(id=="Preset"&&prior!=orig.Last&&prior!="-")it.Last="edited";
                if(id!="Preset"&&prior!="-"&&prior!=orig.Last&&prior!=it.Last&&prior!=allowed)
                    throw new IOException("설치 후 변경된 파일이 있습니다. 덮어쓰지 않습니다.\n"+rel);
            }else{
                if(it.Before!=null&&id!="Preset"&&prior!=allowed&&prior!=it.Last)
                    throw new IOException("같은 이름의 기존 파일을 유지했습니다. 내용을 확인해 주세요.\n"+rel);
                it.Original=prior;
            }
            list.Add(it);
        }
        report("설치 경로와 기존 그래픽 설정을 확인하고 있어요.");
        var conf=Read(PathOf(game,"ReShade.ini"));
        string cfg=Text(conf);
        string addonDir=Subdir(game,Val(cfg,"ADDON","AddonPath"));
        if(addonDir==null)throw new IOException("게임 폴더 밖의 애드온 경로가 지정되어 있습니다. ReShade 경로 설정을 확인해 주세요.");
        string disabled=Val(cfg,"ADDON","DisabledAddons");
        if(disabled.IndexOf("MabiWarning",CI)>=0||disabled.IndexOf("MabiShade",CI)>=0)
            throw new IOException("기존 ReShade 설정에서 MabiShade를 차단하고 있습니다. Add-ons에서 상태를 확인해 주세요.");
        string paths=Val(cfg,"GENERAL","EffectSearchPaths");
        string fxDir=conf!=null&&paths.Length==0?"":@"reshade-shaders\Shaders";
        if(paths.Length!=0){
            var folders=paths.Split(',').Select(x=>Subdir(game,x)).Where(x=>x!=null && !x.Contains("*")).ToList();
            if(folders.Count==0)throw new IOException("게임 폴더 안에 있는 효과 검색 경로가 필요합니다.");
            fxDir=folders.FirstOrDefault(x=>File.Exists(Combine(game,x,Effect)))??folders.FirstOrDefault(x=>x.Equals(fxDir,CI))??folders[0];
        }
        string preset=PresetLocation(game,cfg);
        string file=Target(game,"Preset",preset);
        var presetBytes=Read(file);
        if(presetBytes!=null&&presetBytes.Length>0&&Val(Text(presetBytes),"","Techniques")==""&&
            !Text(presetBytes).Contains("Techniques=")&&!GetFileName(preset).Equals("ReShadePreset.ini",CI))
            throw new IOException("선택된 설정 파일이 ReShade 프리셋인지 확인해 주세요.\n"+preset);
        var enabled=Preset(presetBytes,true);
        Plan("Addon",Combine(addonDir,Addon),Resource(Addon),OldAddon);
        Plan("Effect",Combine(fxDir,Effect),Resource(Effect),OldEffect);
        Plan("Preset",preset,enabled);
        if(SHA(list.Last().Before)!=SHA(presetBytes))throw new IOException("프리셋이 변경되었습니다. 다시 시도하세요.");
        Plan("Pointer","preset.txt",Utf8.GetBytes(file));
        Plan("Tray",TrayName,Resource(TrayName));
        Plan("Notices",Notices,Utf8.GetBytes("MabiShade\r\n\r\n이서윤체 (LeeSeoyun)\r\n"+
            "Copyright (c) 2021 by Heungkuk Life Insurance Co., Ltd. All rights reserved.\r\n\r\n"+
            "ReShade SDK  ·  https://reshade.me/\r\n"+Text(Resource("ReShadeLicense"))));
        var dll=Runtime.Module(game);var prev=SHA(Read(dll));
        Directory.CreateDirectory(Home);
        if(prev!=Runtime.Full){
            var payload=Runtime.Prepare(game,Home,report);
            if(SHA(Read(dll))!=prev||SHA(Read(PathOf(game,"ReShade.ini")))!=SHA(conf))
                throw new IOException("설치 중 그래픽 설정이 변경되었습니다. 다시 시도하세요.");
            Plan("Runtime",GetFileName(dll),payload.Dll,Runtime.Basic);
            if(conf==null)Plan("Config","ReShade.ini",Utf8.GetBytes(Text(payload.Config).Replace(@"\**\**",@"\**")));
        }else if(old.ContainsKey("Runtime")){
            Plan("Runtime",GetFileName(dll),Read(dll));
        }
        if(old.TryGetValue("Config",out var configRecord)&&conf!=null)
            list.Add(new Item{Id="Config",Path=configRecord.Path,Rel=configRecord.Rel,Original=configRecord.Original,
                Last=configRecord.Last,Data=conf,Before=conf});
        if(conf==null&&prev==Runtime.Full){
            Plan("Config","ReShade.ini",Utf8.GetBytes("[GENERAL]\r\nEffectSearchPaths=.\\reshade-shaders\\Shaders\\**\r\nPresetPath=.\\ReShadePreset.ini\r\n"));
        }
        var current=Read(Target(game,"Link",LinkName));
        Plan("Link",LinkName,old.ContainsKey("Link")&&current!=null?current:Shortcut());
        if(desktopShortcut){
            var pathOnDesktop=Target(game,"Desktop",LinkName);
            var existing=Read(pathOnDesktop);
            if(existing!=null && (!old.TryGetValue("Desktop",out var item)||SHA(existing)!=item.Last))
                throw new IOException("바탕화면의 MabiShade.lnk를 보호했습니다. 다른 이름으로 옮기거나 바로가기 선택을 해제해 주세요.");
            Plan("Desktop",LinkName,existing??Shortcut());
        }else if(old.TryGetValue("Desktop",out var prior)){
            // Leave shortcuts created or edited by the user untouched.
            prior.Before=Read(prior.Path);
            if(prior.Before!=null && SHA(prior.Before)==prior.Last){
                prior.Data=Original(prior);retired.Add(prior);
            }
        }
        Validate(game);
        report("원본을 백업하고 장판 색상 필터를 적용하고 있어요.");
        foreach(var it in list){
            if(!old.ContainsKey(it.Id)&&it.Before!=null){
                var backup=Backup(it);
                if(!File.Exists(backup))Write(backup,it.Before);
                Original(it);
            }
        }
        var header=new List<string>{game};
        if(!TrayFolder.Equals(Home,CI))header.Add(FolderMarker+TrayFolder);
        var records=Utf8.GetBytes(string.Join("\r\n",header.Concat(list.Select(x=>x.Line)))+"\r\n");
        list.AddRange(retired);
        Commit(list,records,retired.FirstOrDefault(x=>x.Id=="Tray")?.Path,Tray);

    }
    internal string Remove(Action<string> report){
        var game=Installed;Validate(game);
        var items=Load(game);var list=new List<Item>();
        var kept=new List<string>();
        report("이 설치 프로그램이 변경한 파일을 확인하고 있어요.");
        foreach(var it in items.Values){
            it.Before=Read(it.Path);
            var prior=Original(it);
            if(it.Id=="Preset"&&SHA(it.Before)!=it.Last){
                string oldTech=Val(Text(prior),"","Techniques");
                it.Data=it.Before==null?prior:oldTech.Split(',').Any(OwnToken)?it.Before:Preset(it.Before,false);
            }else if(it.Before==null||SHA(it.Before)==it.Last)it.Data=prior;
            else{
                if(it.Id!="Config"&&it.Id!="Link"&&it.Id!="Desktop")throw new IOException("설치 후 수정된 파일입니다. 원본을 덮어쓰지 않았습니다.\n"+it.Rel);
                kept.Add(it.Rel);continue;
            }
            list.Add(it);
        }
        Commit(list,null,items.TryGetValue("Tray",out var tray)?tray.Path:null,null);
        return kept.Count==0?"색상 설정과 원본 백업은 유지했어요.":"설치 후 바뀐 파일은 유지했어요. "+string.Join(", ",kept);
    }
    void Commit(List<Item> items,byte[] records,string beforeTray,string afterTray){
        var done=new Stack<Item>();
        using var startup=beforeTray==null?null:Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run",true);
        string oldKey=GetFileNameWithoutExtension(beforeTray),key=GetFileNameWithoutExtension(TrayName);
        string oldValue="\""+beforeTray+"\"",value="\""+afterTray+"\"";
        bool enabled=startup!=null&&string.Equals(startup.GetValue(oldKey) as string,oldValue,CI);
        bool rename=enabled && oldKey!=key && afterTray!=null;
        if(rename && startup.GetValue(key)!=null && !string.Equals(startup.GetValue(key) as string,value,CI))
            throw new IOException("MabiShade 이름으로 등록된 다른 시작 프로그램을 확인해 주세요.");
        bool registered=false,restorePrevious=false;
        try{
            foreach(var it in items){
                if(SHA(Read(it.Path))!=SHA(it.Before))throw new IOException("파일이 사용 중이거나 내용이 바뀌었습니다.\n"+it.Rel);
                if(SHA(it.Before)==SHA(it.Data))continue;
                Write(it.Path,it.Data);done.Push(it);
                if(SHA(Read(it.Path))!=SHA(it.Data))throw new IOException("저장한 파일이 원본과 일치하지 않습니다.\n"+it.Rel);
            }
            if(enabled){
                if(afterTray!=null && (!rename||startup.GetValue(key)==null)){
                    startup.SetValue(key,value,RegistryValueKind.String);
                    if(rename)registered=true;else restorePrevious=true;
                }
                if(afterTray==null||rename){startup.DeleteValue(oldKey,false);restorePrevious=true;}
            }
            Write(Receipt,records);
        }catch{
            var problems=new List<string>();
            try{
                if(restorePrevious)startup.SetValue(oldKey,oldValue,RegistryValueKind.String);
                if(registered)startup.DeleteValue(key,false);
            }catch(Exception){problems.Add("Windows 시작 시 실행");}
            foreach(var it in done){
                try{Write(it.Path,it.Before);}
                catch(Exception){problems.Add(it.Rel);}
            }
            if(problems.Count>0)throw new IOException("복원이 필요한 파일이 있습니다. "+string.Join(", ",problems)+"\n백업 폴더 "+Home);
            throw;
        }
    }
}
}
