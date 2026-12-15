using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Web.Script.Serialization;

internal sealed class ReleaseStore {
    const string Package="com.sungsan.thaiscannerv1.nextgen";
    const string Apk="Tokin-NextGen.apk";
    readonly string feed,stage,key,manifest;
    readonly object gate=new object();
    public ReleaseStore(string folder,string upload,string publicKey){
        feed=folder;stage=upload;key=publicKey;manifest=Path.Combine(folder,"version.json");
    }
    static bool Link(FileSystemInfo info){return (info.Attributes & FileAttributes.ReparsePoint)!=0;}
    static string Digest(Stream stream){
        using(var sha=SHA256.Create())return Access.Hex(sha.ComputeHash(stream)).ToLowerInvariant();
    }
    static string Hash(string file){
        using(var stream=File.OpenRead(file))return Digest(stream);
    }
    public int Current(){
        var meta=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(manifest));
        var match=Regex.Match((string)meta["tag_name"],@"\Anextgen-v([1-9][0-9]{0,9})\z");
        if((string)meta["package_name"]!=Package || !match.Success)throw new InvalidDataException();
        int build=int.Parse(match.Groups[1].Value);
        if(build<4 || build>2100000000)throw new InvalidDataException();
        return build;
    }
    public object[] History(){
        int top=Current();
        var results=new List<object>();
        foreach(var folder in new DirectoryInfo(feed).GetDirectories().OrderByDescending(d=>d.Name.Length).ThenByDescending(d=>d.Name)){
            int build;
            if(Link(folder)||!int.TryParse(folder.Name,out build)||build<4||build>top||build.ToString()!=folder.Name)continue;
            var file=new FileInfo(Path.Combine(folder.FullName,Apk));
            if(!file.Exists||Link(file))continue;
            results.Add(new { build,size=file.Length,sha256=Hash(file.FullName),published=file.LastWriteTimeUtc.ToString("yyyy-MM-ddTHH:mm:ssZ",System.Globalization.CultureInfo.InvariantCulture) });
            if(results.Count==20)break;
        }
        return results.ToArray();
    }
    static ApiError Mismatch(){return new ApiError(409,"Release changed or unverified. Refresh the dashboard.");}
    string Source(int n){return Path.Combine(stage,"Regular-"+n+".apk");}
    object Verify(int build,string expected,string output){
        var apk=new FileInfo(Source(build));
        var sig=new FileInfo(apk.FullName+".sig");
        if(!apk.Exists||!sig.Exists||Link(apk)||Link(sig)||sig.Length!=512)throw Mismatch();
        string signature;
        using(var s=sig.OpenRead()){
            if(s.Length!=512)throw Mismatch();
            using(var reader=new StreamReader(s,Encoding.ASCII))signature=reader.ReadToEnd();
        }
        using(var source=apk.OpenRead()){
            var size=source.Length;
            if(size<1 || size>100*1024*1024)throw Mismatch();
            string hash=Digest(source);
            if((expected!=null && !hash.Equals(expected,StringComparison.OrdinalIgnoreCase)) ||
                !Access.Verify(key,"TokinRelease/v1|"+build+"|"+size+"|"+hash,signature))throw Mismatch();
            if(output!=null){
                source.Position=0;
                using(var dest=new FileStream(output,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                    source.CopyTo(dest);
                    dest.Flush(true);
                }
                if(Hash(output)!=hash)throw Mismatch();
            }
            return new {build,sha256=hash,size};
        }
    }
    public object[] Staged(){
        var rows=new List<object>();
        int current=Current();
        foreach(var entry in Directory.EnumerateFiles(stage,"Regular-*.apk.sig").Take(256)){
            var m=Regex.Match(Path.GetFileName(entry),@"\ARegular-([1-9][0-9]{0,9})\.apk\.sig\z");
            int n;
            if(!m.Success||!int.TryParse(m.Groups[1].Value,out n)||n<=current||n>2100000000)continue;
            try{rows.Add(Verify(n,null,null));}
            catch(ApiError){continue;}
            catch(IOException){continue;}
            catch(UnauthorizedAccessException){continue;}
            if(rows.Count>=8)break;
        }
        return rows.ToArray();
    }
    static string Meta(int build,string sha,long size){
        return new JavaScriptSerializer().Serialize(new {
            package_name=Package,usb_only=false,tag_name="nextgen-v"+build,draft=false,prerelease=false,
            assets=new[]{new {name=Apk,state="uploaded",size,digest="sha256:"+sha.ToLowerInvariant()}}
        });
    }
    public void Publish(int build,string sha256){
        lock(gate){
            if(build<=Current()||build>2100000000||!Regex.IsMatch(sha256??"",@"\A[0-9A-Fa-f]{64}\z"))throw Mismatch();
            var dir=Directory.CreateDirectory(Path.Combine(feed,build.ToString()));
            if(Link(dir))throw Mismatch();
            string final=Path.Combine(dir.FullName,Apk);
            string tmp=Path.Combine(dir.FullName,Guid.NewGuid().ToString("N")+".part");
            string json=Path.Combine(feed,Guid.NewGuid().ToString("N")+".tmp");
            try{
                Verify(build,sha256,tmp);
                if(!File.Exists(final))File.Move(tmp,final);
                if(Link(new FileInfo(final))||!Hash(final).Equals(sha256,StringComparison.OrdinalIgnoreCase))throw Mismatch();
                File.WriteAllText(json,Meta(build,sha256,new FileInfo(final).Length),Encoding.ASCII);
                if(build<=Current())throw Mismatch();
                File.Replace(json,manifest,null);
            }finally{
                if(File.Exists(tmp))File.Delete(tmp);
                if(File.Exists(json))File.Delete(json);
            }
        }
    }
}
