using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Security;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

internal sealed class Request {
    public readonly string Url, Csrf;
    public readonly byte[] Body;
    public Request(string url, byte[] body = null, string csrf = null) { Url=url; Body=body; Csrf=csrf; }
}

internal sealed class Reply {
    public readonly int Status;
    public readonly string Mime, Policy;
    public readonly byte[] Body;
    public Reply(int status,string mime,byte[] body,string policy) {
        Status=status; Mime=mime; Body=body; Policy=policy;
    }
    public void RequireSuccess() {
        if(Status!=200 || !Mime.StartsWith("application/json",StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Unexpected response.");
    }
}

internal sealed class Transport {
    public const string Origin=Deployment.Origin;
    public const string Root=Origin+"/admin/";
    const string KeyName="TokinAdmin-v1";
    const string CertPin=Deployment.CertPin;
    readonly string session;
    private Transport(string authenticatedSession) { session=authenticatedSession; }

    public static bool Allowed(string url,string method) {
        if(method=="GET")return url==Root || url==Root+"bundle.js" || url==Root+"api/state";
        if(method=="POST")return url==Root+"api/issue" || url==Root+"api/publish" || url==Root+"api/revoke";
        return false;
    }
    public static bool Hex(string value) {
        return value!=null && Regex.IsMatch(value,@"\A[0-9A-F]{64}\z");
    }
    internal static bool ValidPin(byte[] bytes,string expected) {
        if(!Hex(expected))return false;
        using(var sha=SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","")==expected;
    }
    public static bool ValidCertificate(X509Certificate cert,SslPolicyErrors errors) {
        if(cert==null || (errors & ~SslPolicyErrors.RemoteCertificateChainErrors)!=0)return false;
        using(var c=new X509Certificate2(cert)){
            var now=DateTime.UtcNow;
            return c.NotBefore.ToUniversalTime()<=now && now<c.NotAfter.ToUniversalTime()
                && ValidPin(c.RawData,CertPin);
        }
    }
    public static byte[] Read(Stream source,int limit) {
        if(source==null)throw new InvalidDataException();
        using(var buffer=new MemoryStream()) {
            byte[] part=new byte[8192];
            int len;
            while((len=source.Read(part,0,part.Length))>0) {
                if(buffer.Length+len>limit)throw new InvalidDataException();
                buffer.Write(part,0,len);
            }
            return buffer.ToArray();
        }
    }
    private static Dictionary<string,object> Json(byte[] body) {
        var parser=new JavaScriptSerializer{ RecursionLimit=16,MaxJsonLength=2097152 };
        var map=parser.Deserialize<Dictionary<string,object>>(new UTF8Encoding(false,true).GetString(body));
        if(map==null)throw new InvalidDataException();
        return map;
    }
    public static string ParseToken(byte[] body,string name) {
        object value;
        if(!Json(body).TryGetValue(name,out value) || !Hex(value as string))throw new InvalidDataException();
        return (string)value;
    }
    public static string Summary(byte[] body) {
        var map=Json(body);
        object build,ready;
        if(!map.TryGetValue("build",out build) || !(build is int)
            || !map.TryGetValue("profileReady",out ready) || !(ready is bool))throw new InvalidDataException();
        return String.Format("Authenticated. Build {0}. Profile ready: {1}",build,ready);
    }
    public static byte[] Challenge(string nonce) {
        if(!Hex(nonce))throw new InvalidDataException();
        return Encoding.UTF8.GetBytes("TokinAdmin/v1|"+nonce);
    }
    private static string Sign(string nonce) {
        using(var key=CngKey.Open(KeyName,CngProvider.MicrosoftSoftwareKeyStorageProvider,CngKeyOpenOptions.UserKey)) {
            if(key.IsMachineKey || key.KeySize!=3072 || key.ExportPolicy!=CngExportPolicies.None)
                throw new CryptographicException();
            using(var rsa=new RSACng(key))
                return Convert.ToBase64String(rsa.SignData(Challenge(nonce),HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1));
        }
    }
    public static Transport Login() {
        if(!Hex(CertPin))throw new InvalidDataException();
        var challenge=Send(new Request(Root+"auth/challenge"),null);
        challenge.RequireSuccess();
        string nonce=ParseToken(challenge.Body,"nonce");
        var message=new JavaScriptSerializer().Serialize(new { nonce=nonce,signature=Sign(nonce) });
        var login=Send(new Request(Root+"auth/login",Encoding.UTF8.GetBytes(message)),null);
        login.RequireSuccess();
        return new Transport(ParseToken(login.Body,"session"));
    }
    public Task<Reply> Fetch(Request request) {
        if(!Allowed(request.Url,request.Body==null ? "GET":"POST"))throw new InvalidDataException();
        if(request.Body!=null && (!Hex(request.Csrf) || request.Body.Length>4096))throw new InvalidDataException();
        return Task.Run(()=>Send(request,session));
    }
    private static Reply Send(Request request,string auth) {
        var web=(HttpWebRequest)WebRequest.Create(request.Url);
        web.AllowAutoRedirect=false;
        web.Proxy=null;
        web.UseDefaultCredentials=false;
        web.Timeout=18000;
        web.ReadWriteTimeout=15000;
        web.KeepAlive=false;
        web.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
        web.ServerCertificateValidationCallback=(sender,cert,chain,errors)=>ValidCertificate(cert,errors);
        if(auth!=null)web.Headers["X-Tokin-Session"]=auth;
        if(request.Body!=null) {
            web.Method="POST";
            web.Headers["Origin"]=Origin;
            if(request.Csrf!=null)web.Headers["X-Tokin-CSRF"]=request.Csrf;
            web.ContentType="application/json";
            web.ContentLength=request.Body.Length;
            using(var output=web.GetRequestStream())output.Write(request.Body,0,request.Body.Length);
        }
        HttpWebResponse response;
        try {response=(HttpWebResponse)web.GetResponse();}
        catch(WebException error) {
            response=error.Response as HttpWebResponse;
            if(response==null)throw;
        }
        using(response)
        using(var stream=response.GetResponseStream()) {
            int status=(int)response.StatusCode;
            if(status>=300 && status<400)throw new InvalidDataException();
            return new Reply(status,response.ContentType??"application/octet-stream",
                Read(stream,auth==null ? 4096:4194304),response.Headers["Content-Security-Policy"]);
        }
    }
}
