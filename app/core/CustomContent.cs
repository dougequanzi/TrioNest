using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Nest {
    // The caller supplies the same home as Store, including the isolated --test home.
    internal sealed class CustomContent {
        readonly string root;
        internal CustomContent(string home){
            root=Path.Combine(home,"custom");
        }
        static bool Link(string path){
            return (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0;
        }
        byte[] Read(string key,int max){
            try{
                if(!Directory.Exists(root)||Link(root))return null;
                string path=root;
                foreach(string part in key.Split('/')){
                    path=Path.Combine(path,part);
                    if(Link(path))return null;
                }
                using(var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read)){
                    if(input.Length<1||input.Length>max)return null;
                    using(var reader=new BinaryReader(input))return reader.ReadBytes((int)input.Length);
                }
            }catch(IOException){return null;}
            catch(UnauthorizedAccessException){return null;}
            catch(System.Security.SecurityException){return null;}
        }
        internal string Text(string key){
            if(key!="banter.txt"&&key!="cheers.txt"&&key!="skin_manifest.json")return null;
            byte[] data=Read(key,key=="skin_manifest.json"?512*1024:128*1024);
            if(data==null)return null;
            try{return new UTF8Encoding(false,true).GetString(data).TrimStart('\uFEFF').Trim();}
            catch(DecoderFallbackException){return null;}
        }

        // Validate both dimensions before letting GDI+ allocate a decoded image.
        internal byte[] Png(string key,int side){
            if(!Regex.IsMatch(key,@"\A(?:sprites/(?:feilong|feiyu|maomao)|props)/[a-zA-Z0-9_]+\.png\z"))return null;
            byte[] data=Read(key,2*1024*1024);
            if(data==null||data.Length<33)return null;
            byte[] header={137,80,78,71,13,10,26,10,0,0,0,13,73,72,68,82};
            for(int i=0;i<header.Length;i++)if(data[i]!=header[i])return null;
            for(int i=16;i<=20;i+=4)
                if(data[i]!=0||data[i+1]!=0||data[i+2]*256+data[i+3]!=side)return null;
            return data;
        }
    }
}
