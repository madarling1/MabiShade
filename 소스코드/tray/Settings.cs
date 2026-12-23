using System;
using System.IO;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using System.Linq;
using System.Reflection;
[assembly: AssemblyTitle("MabiShade")]
[assembly: AssemblyProduct("MabiShade")]
[assembly: AssemblyVersion("1.5.8.0")]
[assembly: AssemblyFileVersion("1.5.8.0")]
namespace WarningTray {
internal struct Palette {
    public int Mode, Level, Strength;
    public Color Early, Active;
    public bool Enabled => Mode!=2;
    public static Palette Defaults => new Palette {
        Mode=0, Early=Color.FromRgb(255,240,5), Active=Color.FromRgb(255,242,4), Level=60, Strength=100
    };
    public string Packet() {
        return string.Format(CultureInfo.InvariantCulture, "MW13 {0} {1} {2} {3} {4} {5} {6} {7} {8}\r\n",
            Mode, Early.R, Early.G, Early.B, Active.R, Active.G, Active.B, Level, Strength);
    }
}
internal static class Settings {
    static string DataFolder(){
        string root=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string home=Path.Combine(root,"MabiShade"),old=Path.Combine(root,"MabiWarning");
        return !File.Exists(Path.Combine(home,"install.txt")) && File.Exists(Path.Combine(old,"install.txt"))?old:home;
    }
    public static readonly string Folder=DataFolder();
    const string StatusName=@"Local\MabiWarning15.Ready";
    public static readonly string FilePath=Path.Combine(Folder,"장판색상.txt");
    static string Preset => File.ReadAllText(Path.Combine(Folder,"preset.txt"),Encoding.UTF8).Trim();
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] static extern IntPtr OpenEvent(uint access,bool inherit,string name);
    [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr obj,uint ms);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    // 0: not running, 1: ReShade has the technique disabled, 2: enabled.
    public static int Connection() {
        var h=OpenEvent(0x00100000,false,StatusName);
        if(h==IntPtr.Zero)return 0;
        try{return WaitForSingleObject(h,0)==0?2:1;}finally{CloseHandle(h);}
    }
    static int Scale(string text,int m,int low=0){
        double x=double.Parse(text, CultureInfo.InvariantCulture);
        if(double.IsNaN(x)||double.IsInfinity(x))throw new FormatException();
        return Math.Min(m,Math.Max(low,(int)Math.Round(x*m,MidpointRounding.AwayFromZero)));
    }
    static Color Decode(string s){
        string[] a=s.Split(',');
        if(a.Length<3)throw new FormatException();
        return Color.FromRgb((byte)Scale(a[0],255),(byte)Scale(a[1],255),(byte)Scale(a[2],255));
    }
    public static Palette Original(){
        var p=Palette.Defaults;
        try {
            using(var file=new FileStream(Preset,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))
            using(var reader=new StreamReader(file, Encoding.UTF8,true)){
                bool section=false;
                for(string l; (l=reader.ReadLine())!=null;){
                    l=l.Trim();
                    if(l.StartsWith("[")){section=l.Equals("[MabiWarning.fx]",StringComparison.OrdinalIgnoreCase);continue;}
                    if(!section)continue;
                    int eq=l.IndexOf('='); if(eq<1)continue;
                    string val=l.Substring(eq+1);
                    switch(l.Substring(0,eq).Trim()){
                        case "MW_Early":p.Early=Decode(val);break;
                        case "MW_Full":p.Active=Decode(val);break;
                        case "MW_Level":p.Level=Scale(val,100,18);break;
                        case "MW_Strength":p.Strength=Scale(val,100);break;
                    }
                }
            }
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(FormatException){}catch(OverflowException){}catch(ArgumentException){}catch(NotSupportedException){}
        return p;
    }
    public static Palette Read(){
        try{
            if(!File.Exists(FilePath) || new FileInfo(FilePath).Length>128)return Original();
            var a=File.ReadAllText(FilePath,Encoding.ASCII).Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
            if(a.Length!=10 || a[0]!="MW13" || a[1]=="0")return Original();
            var n=a.Skip(1).Select(v=>byte.Parse(v,NumberStyles.None,CultureInfo.InvariantCulture)).ToArray();
            if(n[0]<1||n[0]>2||n[7]<18||n[7]>100||n[8]>100)return Original();
            return new Palette {Mode=n[0],Early=Color.FromRgb(n[1],n[2],n[3]),Active=Color.FromRgb(n[4],n[5],n[6]),Level=n[7],Strength=n[8]};
        }catch(IOException){}catch(UnauthorizedAccessException){}catch(FormatException){}catch(OverflowException){}catch(ArgumentException){}catch(NotSupportedException){}
        return Original();
    }
    public static void Write(Palette p){
        Directory.CreateDirectory(Folder);
        string tmp=Path.Combine(Folder,".mw-"+Guid.NewGuid().ToString("N")+".tmp");
        try{
            File.WriteAllText(tmp,p.Packet(),Encoding.ASCII);
            if(File.Exists(FilePath))File.Replace(tmp,FilePath,null);
            else File.Move(tmp,FilePath);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
}
}
