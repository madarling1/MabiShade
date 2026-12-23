using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Reflection;
using System.Diagnostics;
using Microsoft.Win32;
using static System.IO.Path;

namespace MWSetup {
internal static class Files {
    internal const string GameExe="MabinogiMobile.exe";
    internal static readonly StringComparison CI=StringComparison.OrdinalIgnoreCase;
    internal static readonly Encoding Utf8=new UTF8Encoding(false,true);
    internal static string SHA(byte[] data){
        if(data==null)return "-";
        using(var hash=SHA256.Create())return BitConverter.ToString(hash.ComputeHash(data)).Replace("-","");
    }
    internal static byte[] Resource(string key){
        using(var input=Assembly.GetExecutingAssembly().GetManifestResourceStream(key))
        using(var buf=new MemoryStream()){input.CopyTo(buf);return buf.ToArray();}
    }
    internal static string PathOf(string dir,string name){
        string path=GetFullPath(Combine(dir,name));
        if(!path.StartsWith(GetFullPath(dir).TrimEnd('\\')+"\\",CI) || path.IndexOf(':',2)>=0 || path.StartsWith(@"\\"))
            throw new IOException("게임 폴더 밖의 경로를 변경할 수 없습니다. 설정을 확인해 주세요.");
        Guard(path);
        return path;
    }
    internal static void Guard(string path){
        for(var p=path;!string.IsNullOrEmpty(p);p=GetDirectoryName(p)){
            try{
                if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)
                    throw new IOException("연결된 파일이나 폴더입니다. 실제 설치 경로를 선택해 주세요.\n"+p);
            }catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
        }
    }
    internal static byte[] Read(string path){
        Guard(path);
        if(Directory.Exists(path))throw new IOException("파일 위치에 같은 이름의 폴더가 있습니다.\n"+path);
        if(!File.Exists(path))return null;
        if(new FileInfo(path).Length>32L*1024*1024)throw new IOException("예상보다 큰 파일을 발견했습니다. 원본을 유지합니다.\n"+path);
        return File.ReadAllBytes(path);
    }
    internal static string Text(byte[] data)=>data==null?"":Utf8.GetString(data);
    internal static string TextAt(string file)=>Text(Read(file)).TrimStart('\uFEFF').Trim();
    internal static void Write(string path,byte[] data){
        Guard(path);
        if(data==null){if(File.Exists(path))File.Delete(path);return;}
        Directory.CreateDirectory(GetDirectoryName(path));
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                output.Write(data,0,data.Length);output.Flush(true);
            }
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    internal static bool IsGame(string dir){
        try{
            if(string.IsNullOrWhiteSpace(dir)||!IsPathRooted(dir)||dir.StartsWith(@"\\")||!Directory.Exists(dir))return false;
            var file=Combine(dir,GameExe);
            if(!File.Exists(file)||!Directory.Exists(Combine(dir,"MabinogiMobile_Data"))||!File.Exists(Combine(dir,"UnityPlayer.dll")))return false;
            using(var input=new BinaryReader(File.Open(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))){
                if(input.ReadUInt16()!=0x5a4d)return false;
                input.BaseStream.Position=0x3c;int offset=input.ReadInt32();
                if(offset<64 || offset>input.BaseStream.Length-6)return false;
                input.BaseStream.Position=offset;return input.ReadUInt32()==0x4550&&input.ReadUInt16()==0x8664;
            }
        }catch(Exception){return false;}
    }
    internal static string Discover(string remembered){
        if(IsGame(remembered))return remembered;
        foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})
        foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32}){
            try{
                using(var root=RegistryKey.OpenBaseKey(hive,view)){
                    string exe=root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\"+GameExe)?.GetValue("") as string;
                    if(!string.IsNullOrEmpty(exe)&&IsGame(GetDirectoryName(exe.Trim('"'))))return GetDirectoryName(exe.Trim('"'));
                    using(var keys=root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall")){
                        if(keys==null)continue;
                        foreach(string name in keys.GetSubKeyNames()){
                            using(var key=keys.OpenSubKey(name)){
                                var display=(key?.GetValue("DisplayName") as string??"").Replace(" ","");
                                if(!display.Equals("마비노기모바일",CI)&&!display.Equals("MabinogiMobile",CI))continue;
                                var loc=(key.GetValue("InstallLocation") as string??"").Trim().Trim('"');
                                if(IsGame(loc))return GetFullPath(loc);
                                var icon=(key.GetValue("DisplayIcon") as string??"").Split(',')[0].Trim().Trim('"');
                                if(!string.IsNullOrEmpty(icon)&&IsGame(GetDirectoryName(icon)))return GetDirectoryName(icon);
                            }
                        }
                    }
                }
            }catch(Exception){}
        }
        foreach(var drive in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed)){
            foreach(string sub in new[]{@"Games\MabinogiMobile",@"Nexon\MabinogiMobile",@"Nexon\Library\MabinogiMobile",@"Program Files\Nexon\MabinogiMobile","MabinogiMobile"}){
                var p=Combine(drive.RootDirectory.FullName,sub);
                if(IsGame(p))return p;
            }
        }
        return "";
    }
    internal static string Val(string raw,string wanted,string key){
        string section="";
        foreach(var s in raw.TrimStart('\uFEFF').Split('\n')){
            string t=s.Trim();
            if(t.StartsWith("[")&&t.EndsWith("]"))section=t.Substring(1,t.Length-2);
            else if(section.Equals(wanted,CI)&&t.IndexOf('=')>0&&t.Split('=')[0].Trim().Equals(key,CI))
                return t.Substring(t.IndexOf('=')+1).Trim().Trim('"');
        }
        return "";
    }
    internal const string Token="MabiWarning@MabiWarning.fx";
    internal static bool OwnToken(string s)=>s.Trim().Equals(Token,CI)||s.Trim().Equals("MabiWarning",CI);
    internal static byte[] Preset(byte[] original,bool add){
        string raw=Text(original),bom=raw.StartsWith("\uFEFF",StringComparison.Ordinal)?"\uFEFF":"";
        raw=raw.Substring(bom.Length);
        string eol=raw.Contains("\n")&&!raw.Contains("\r\n")?"\n":"\r\n";
        var section=Regex.Match(raw,@"(?m)^[ \t]*\[");
        string head=section.Success?raw.Substring(0,section.Index):raw;
        var m=Regex.Match(head,@"(?im)^([ \t]*Techniques[ \t]*=[ \t]*)([^\r\n]*)");
        if(!m.Success)return add?Utf8.GetBytes(bom+"Techniques="+Token+eol+raw):original;
        var list=m.Groups[2].Value.Split(',').ToList();
        if(list.Any(OwnToken)==add)return original;
        if(add)list.Add(Token);else list.RemoveAll(OwnToken);
        var next=string.Join(",",list.Where(s=>s.Trim().Length>0));
        return Utf8.GetBytes(bom+raw.Remove(m.Index,m.Length).Insert(m.Index,m.Groups[1].Value+next));
    }
}
}
