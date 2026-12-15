using System;
using System.IO;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using JsonMap=System.Collections.Generic.Dictionary<string,object>;

// The download shortcut follows only the published regular feed. No staging or pilot paths.
internal sealed class Published {
    internal readonly int Build;
    internal readonly int Size;
    internal readonly string Hash;
    readonly string path;
    Published(string file,int build,int size,string digest){
        path=file;Build=build;Size=size;Hash=digest;
    }
    static object Value(JsonMap map,string name){
        object result;
        return map!=null && map.TryGetValue(name,out result)?result:null;
    }
    internal static Published Read(string root){
        try {
            var dir=Path.Combine(root,"regular");
            var serializer=new JavaScriptSerializer{MaxJsonLength=8192,RecursionLimit=8};
            string text;
            using(var s=File.Open(Path.Combine(dir,"version.json"),FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)){
                if(s.Length>8192)return null;
                using(var r=new StreamReader(s))text=r.ReadToEnd();
            }
            var meta=serializer.DeserializeObject(text) as JsonMap;
            if(Value(meta,"package_name") as string!="com.sungsan.thaiscannerv1.nextgen" ||
                !false.Equals(Value(meta,"draft")) || !false.Equals(Value(meta,"prerelease")) ||
                !false.Equals(Value(meta,"usb_only")))return null;
            var tag=Regex.Match(Value(meta,"tag_name") as string??"",@"\Anextgen-v([1-9][0-9]{0,9})\z");
            int code;
            if(!tag.Success || !Int32.TryParse(tag.Groups[1].Value,out code) || code<5 || code>2100000000)return null;
            var assets=Value(meta,"assets") as object[];
            if(assets==null || assets.Length!=1)return null;
            var file=assets[0] as JsonMap;
            string digest=Value(file,"digest") as string;
            int size=Value(file,"size") as int? ?? 0;
            if(size<1 || size>104857600 || !Regex.IsMatch(digest??"",@"\Asha256:[a-fA-F0-9]{64}\z") ||
               Value(file,"name") as string!="Tokin-NextGen.apk" || Value(file,"state") as string!="uploaded")return null;
            var path=Path.Combine(dir,tag.Groups[1].Value,"Tokin-NextGen.apk");
            if(!File.Exists(path) || new FileInfo(path).Length!=size)return null;
            return new Published(path,code,size,digest.Substring(7).ToLowerInvariant());
        }catch(ArgumentException){return null;}
        catch(InvalidOperationException){return null;}
        catch(IOException){return null;}
    }
    internal FileStream OpenVerified(){
        var file=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        try{
            using(var sha=SHA256.Create()){
                var hash=BitConverter.ToString(sha.ComputeHash(file)).Replace("-","").ToLowerInvariant();
                if(file.Length!=Size || Hash!=hash){file.Dispose();return null;}
                file.Position=0;
                return file;
            }
        }catch{file.Dispose();throw;}
    }
}
