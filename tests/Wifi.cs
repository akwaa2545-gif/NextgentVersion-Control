using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
class Wifi {
    static int n;
    static void Check(bool ok){if(!ok)throw new Exception("Check failed: "+n);n++;}
    static void Main(){
        foreach(var ip in new[]{"10.20.4.1","10.20.5.1","10.20.5.255","10.20.6.0","10.20.7.254"}){
            foreach(var route in new[]{"regular/version.json","regular/5/Tokin-NextGen.apk","install/","install","install/Tokin-NextGen.apk"}){
                Check(Delivery.Allowed(ip,"GET","/nextgen/"+route));
                Check(Delivery.Allowed(ip,"HEAD","/nextgen/"+route));
                Check(!Delivery.Allowed(ip,"POST","/nextgen/"+route));
            }
            foreach(var route in new[]{"version.json","12/Tokin-NextGen.apk","regular/../version.json","regular/05/Tokin-NextGen.apk","install/index.html?debug","install/%2e%2e/version.json","health","regular/3/Tokin-NextGen.apk"})
                Check(!Delivery.Allowed(ip,"GET","/nextgen/"+route));
        }
        foreach(var ip in new[]{"10.20.5.52","10.20.5.94"}){
            Check(Delivery.Allowed(ip,"GET","/nextgen/health"));
            Check(Delivery.Allowed(ip,"GET","/nextgen/version.json"));
            Check(Delivery.Allowed(ip,"GET","/nextgen/12/Tokin-NextGen.apk"));
        }
        for(int i=3;i<=8;i++)for(int j=0;j<=255;j++){
            string ip="10.20."+i+"."+j;
            bool permitted=(i>4||i==4&&j>0)&&(i<7||i==7&&j<255);
            Check(Delivery.Allowed(ip,"GET","/nextgen/install/")==permitted);
            Check(Delivery.Allowed(ip,"GET","/nextgen/regular/version.json")==permitted);
        }
        Check(ScannerNetwork.Range=="10.20.4.0/22");
        var dir=Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"))).FullName;
        string root=Directory.CreateDirectory(Path.Combine(dir,"regular")).FullName;
        string path=Path.Combine(Directory.CreateDirectory(Path.Combine(root,"5")).FullName,"Tokin-NextGen.apk");
        File.WriteAllText(path,"verified");
        string hash;
        using(var sha=SHA256.Create())hash=BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-","").ToLowerInvariant();
        string meta="{\"package_name\":\"com.sungsan.thaiscannerv1.nextgen\",\"tag_name\":\"nextgen-v5\",\"draft\":false,\"prerelease\":false,\"usb_only\":false,\"assets\":[{\"name\":\"Tokin-NextGen.apk\",\"size\":8,\"state\":\"uploaded\",\"digest\":\"sha256:"+hash+"\"}]}";
        string json=Path.Combine(root,"version.json");
        File.WriteAllText(json,meta);
        var release=Published.Read(dir);
        Check(release!=null && release.Build==5);
        using(var stream=release.OpenVerified()){Check(stream.Position==0 && stream.Length==8);}
        File.WriteAllText(path,"modified");
        Check(release.OpenVerified()==null);
        foreach(var invalid in new[]{meta.Replace("nextgen-v5","nextgen-v4"),meta.Replace("nextgen-v5","nextgen-v05"),meta.Replace("false","true"),meta.Replace(".nextgen\"",".otalab\""),"{}","broken"}){
            File.WriteAllText(json,invalid);Check(Published.Read(dir)==null);
        }
        Console.WriteLine("PASS "+n+" network, delivery and install checks");
    }
}
