using System;
using System.IO;
using System.Xml;
using System.Collections.Generic;
using System.Windows.Media;

namespace MabiText{
internal static class Bake {
    [STAThread] static void Main(string[] args){
        Sheet.Face=new GlyphTypeface(new Uri(Path.GetFullPath(args[0])));
        if(Sheet.Face.StyleSimulations!=StyleSimulations.None)throw new InvalidDataException("Regular face required");
        var xml=new XmlDocument();xml.Load(args[1]);
        var nums=new HashSet<int>();
        foreach(XmlElement e in xml.SelectNodes("//*")){
            int size=int.TryParse(e.GetAttribute("FontSize"),out int s)?s:19;
            if(e.GetAttribute("FontWeight")=="Bold")throw new InvalidDataException("Unexpected bold text");
            foreach(string name in new[]{"Text","Content","ToolTip"}){
                string value=e.GetAttribute(name);
                if(value.StartsWith("{")||value.Length==0)continue;
                foreach(string line in value.Replace("\r","").Split('\n'))
                foreach(int level in Sheet.Levels)Sheet.Bake(line,name=="ToolTip"?18:size,level);
            }
            string id=e.GetAttribute("Name");
            if(id.EndsWith("Hex")||id.EndsWith("Text")||id=="ReadHex")nums.Add(size);
        }
        foreach(int level in Sheet.Levels){
            foreach(int size in nums)foreach(char c in "#0123456789ABCDEF%")
                for(int p=0;p<4;p++)Sheet.Letter(c,size,level,p);
            if(nums.Count>0){
                foreach(string name in new[]{"게임 연결 대기","게임 연결됨","ReShade 효과 꺼짐"})Sheet.Bake(name,17,level);
                Sheet.Bake("필터 켜짐",21,level);
            }
        }
        Sheet.Save(args[2]);
    }
}
}
