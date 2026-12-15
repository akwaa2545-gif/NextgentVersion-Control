using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

class Spec {
 static int tests;
 static void Check(bool result){ tests++; if(!result) throw new Exception("Check #"+tests); }
 static void Reject(Action run){try {run();} catch(ApiError){Check(true);return;} throw new Exception("Expected refusal #"+tests);}
 static string Sign(RSA key,string text){
   return Convert.ToBase64String(key.SignData(Encoding.UTF8.GetBytes(text), HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1));
 }
 static void Main(){
   var root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
   Directory.CreateDirectory(root);
   var stage=Directory.CreateDirectory(root+"/stage").FullName;
   var feed=Directory.CreateDirectory(root+"/feed").FullName;
   var key=new RSACng(3072);
   var xml=key.ToXmlString(false);
   var auth=new Access(xml);
   var pin=Guid.NewGuid().ToString("N").GetHashCode().ToString().TrimStart('-').PadLeft(4,'0').Substring(0,4);
   var salt=new byte[16];
   using(var rng=RandomNumberGenerator.Create())rng.GetBytes(salt);
   var secret=salt.Concat(AdminCode.Derive(pin,salt)).ToArray();
   var code=new AdminCode(secret);
   var d=new Dictionary<string,object>{{"adminCode",pin},{"build",5}};
   Check(!code.Authorize(d).ContainsKey("adminCode")&&d.Count==2);
   Reject(()=>code.Authorize(new Dictionary<string,object>()));
   for(int i=0;i<5;i++)Reject(()=>code.Authorize(new Dictionary<string,object>{{"adminCode",pin=="0000"?"9999":"0000"}}));
   Reject(()=>code.Authorize(d));
   var nets=new Company(new[]{"10.20.5.0/24","172.16.1.23"});
   Check(nets.Allows("10.20.5.1") && nets.Allows("172.16.1.23"));
   Check(!nets.Allows("10.20.6.1") && !nets.Allows("172.16.1.24"));
   Check(!nets.Allows(Gate.Device));
   Check(Gate.Allowed("10.20.5.3","POST","/admin/auth/link",nets));
   Check(!Gate.Allowed("10.20.5.3","POST","/admin/auth/login",nets));
   Check(Gate.Allowed("10.20.5.3","POST","/admin/device/report",nets));
   foreach(string ip in new[]{"10.20.4.1","10.20.5.3","10.20.5.255","10.20.6.0","10.20.7.254"}){
       Check(Gate.Allowed(ip,"POST","/admin/device/redeem"));
       Check(Gate.Allowed(ip,"POST","/admin/device/report"));
       Check(!Gate.Allowed(ip,"GET","/admin/"));
       Check(!Gate.Allowed(ip,"GET","/admin/api/state"));
       Check(!Gate.Allowed(ip,"POST","/admin/api/publish"));
       Check(!Gate.Allowed(ip,"POST","/admin/auth/link"));
       Check(!Gate.Allowed(ip,"GET","/admin/device/redeem"));
   }
   foreach(string ip in new[]{"10.20.3.255","10.20.4.0","10.20.7.255","10.20.8.0","127.0.0.1","::1","10.20.6.1:99"}){
       Check(!Gate.Allowed(ip,"POST","/admin/device/redeem"));
       Check(!Gate.Allowed(ip,"POST","/admin/device/report"));
   }
   Check(!Gate.Allowed("10.20.6.3","POST","/admin/auth/link",nets));
   var capability=Access.Hex(SHA256.Create().ComputeHash(Encoding.ASCII.GetBytes(Guid.NewGuid().ToString())));
   var hashKey=Access.Hex(SHA256.Create().ComputeHash(Encoding.ASCII.GetBytes(capability)));
   Reject(()=>auth.Link(new string('A',64),hashKey,Gate.Admin));
   Reject(()=>auth.Link(capability,null,Gate.Admin));
   var bearer=auth.Link(capability,hashKey,"10.20.5.3");
   Check(auth.Csrf(bearer,"10.20.5.3").Length==64);
   Reject(()=>auth.Csrf(bearer,"10.20.5.4"));
   var nonce=auth.Challenge();
   Reject(()=>auth.Login(nonce,Sign(key,"wrong")));
   nonce=auth.Challenge();
   var sig=Sign(key,"TokinAdmin/v1|"+nonce);
   string session=auth.Login(nonce,sig);
   Reject(()=>auth.Login(nonce,sig));
   Reject(()=>auth.Csrf("bogus"));
   var csrf=auth.Csrf(session);
   Check(csrf.Length==64);
   Check(Gate.Allowed("10.20.5.52","GET","/admin/api/state"));
   Check(Gate.Allowed("10.20.5.94","POST","/admin/device/redeem"));
   Check(Gate.Allowed("10.20.5.52","POST","/admin/device/redeem"));
   Check(!Gate.Allowed("10.20.5.94","GET","/admin/"));
   Check(!Gate.Allowed("10.20.5.94","POST","/admin/api/issue"));
   Check(!Gate.Allowed("10.20.5.94","GET","/admin/device/report"));
   Check(!Gate.Allowed("10.20.5.52","GET","/admin/%61pi/state"));
   Check(!Gate.Allowed("10.20.5.52","POST","/admin/api/publish?"));
   Check(!Gate.Allowed("127.0.0.1","GET","/admin/"));
   Reject(()=>Gate.WriteCheck(null,csrf,csrf));
   Reject(()=>Gate.WriteCheck("https://evil.invalid",csrf,csrf));
   Reject(()=>Gate.WriteCheck(Gate.Origin,null,csrf));
   Gate.WriteCheck(Gate.Origin,csrf,csrf);
   File.WriteAllText(feed+"/version.json","{\"tag_name\":\"nextgen-v4\",\"package_name\":\"com.sungsan.thaiscannerv1.nextgen\"}");
   var store=new ReleaseStore(feed,stage,xml);
   Check(store.Current()==4);
   var file=stage+"/Regular-5.apk";
   File.WriteAllText(file,"dummy");
   var hash=Access.Hex(SHA256.Create().ComputeHash(File.ReadAllBytes(file))).ToLowerInvariant();
   Reject(()=>store.Publish(5,hash));
   File.WriteAllText(file+".sig",Sign(key,"TokinRelease/v1|5|5|"+hash));
   Check(store.Staged().Length==1);
   File.WriteAllText(file,"dummy2");
   Check(store.Staged().Length==0);
   Reject(()=>store.Publish(5,hash));
   Check(store.Current()==4);
   File.WriteAllText(file,"dummy");
   Reject(()=>store.Publish(5,new string('f',64)));
   var success=0;
   Parallel.For(0,3,i=>{try{store.Publish(5,hash);Interlocked.Increment(ref success);}catch(ApiError){}});
   Check(success==1);
   Check(store.Current()==5 && store.History().Length==1 && store.Staged().Length==0);
   Check(File.ReadAllText(feed+"/5/Tokin-NextGen.apk")=="dummy");
   Check(File.ReadAllText(feed+"/version.json").Contains("sha256:"+hash));
   Reject(()=>store.Publish(4,hash));
   Console.WriteLine("Passed "+tests+" admin security and release checks.");
 }
}
