using System;
using System.Text;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;

internal sealed class ApiError:Exception {
    public readonly int Status;
    public ApiError(int code,string message):base(message){Status=code;}
}

internal sealed class AdminCode {
    readonly byte[] salt, expected;
    readonly Queue<DateTime> failures=new Queue<DateTime>();
    public AdminCode(byte[] blob){
        if(blob==null || blob.Length!=48)throw new FormatException();
        salt=blob.Take(16).ToArray();
        expected=blob.Skip(16).ToArray();
    }
    public static byte[] Derive(string code,byte[] salt){
        using(var kdf=new Rfc2898DeriveBytes(code,salt,150000,HashAlgorithmName.SHA256))return kdf.GetBytes(32);
    }
    public Dictionary<string,object> Authorize(Dictionary<string,object> data){
        object value;
        if(!data.TryGetValue("adminCode",out value) || !Regex.IsMatch(value as string??"",@"\A[0-9]{4}\z"))
            throw new ApiError(422,"Enter the four-digit admin code.");
        lock(failures){
            var now=DateTime.UtcNow;
            while(failures.Count>0 && failures.Peek()<=now.AddMinutes(-15))failures.Dequeue();
            if(failures.Count>=5)throw new ApiError(429,"Too many attempts. Try again in 15 minutes.");
            var hash=Derive((string)value,salt);
            int diff=0;
            for(int i=0;i<32;i++)diff|=hash[i]^expected[i];
            if(diff!=0){
                failures.Enqueue(now);
                throw new ApiError(422,"Incorrect admin code.");
            }
            return data.Where(kv=>kv.Key!="adminCode").ToDictionary(kv=>kv.Key,kv=>kv.Value);
        }
    }
}

internal sealed class Company {
    readonly List<Tuple<uint,uint>> ranges=new List<Tuple<uint,uint>>();
    static uint Address(string s){
        IPAddress ip;
        if(!IPAddress.TryParse(s,out ip)||ip.GetAddressBytes().Length!=4||ip.ToString()!=s)
            throw new FormatException("Expected canonical IPv4.");
        var bytes=ip.GetAddressBytes();
        return ((uint)bytes[0]<<24)|((uint)bytes[1]<<16)|((uint)bytes[2]<<8)|bytes[3];
    }
    public Company(string[] specs){
        foreach(string raw in specs){
            if(String.IsNullOrWhiteSpace(raw))continue;
            var parts=raw.Trim().Split('/');
            int bits=parts.Length==1?32:int.Parse(parts[1]);
            if(bits<8||bits>32||parts.Length>2)throw new FormatException();
            uint address=Address(parts[0]), mask=UInt32.MaxValue<<(32-bits);
            uint end=address|~mask;
            if((address&mask)!=address || !Private(address) || !Private(end))throw new FormatException();
            ranges.Add(Tuple.Create(address,mask));
        }
    }
    static bool Private(uint ip){
        return (ip>>24)==10 || (ip>>20)==0xAC1 || (ip>>16)==0xC0A8;
    }
    public bool Allows(string ip){
        if(ip==Gate.Device)return false;
        var n=Address(ip);
        return ranges.Any(r=>(n&r.Item2)==r.Item1);
    }
}
internal static class Gate {
    public const string Origin=ServerSite.Origin;
    public const string Admin=ServerSite.Admin;
    public const string Device=ServerSite.Device;
    public static bool IsScanner(string ip){return ScannerNetwork.Allows(ip);}
    public static bool Allowed(string ip,string method,string path,Company company=null){
        if(path=="/admin/device/redeem" || path=="/admin/device/report")
            return method=="POST" && IsScanner(ip);
        if(ip!=Admin && (company==null || !company.Allows(ip))) return false;
        if(method=="GET") return path=="/admin/" || path=="/admin/bundle.js" ||
            path=="/admin/api/state" || (ip==Admin && path=="/admin/auth/challenge");
        return method=="POST" && ((ip==Admin && path=="/admin/auth/login") || path=="/admin/auth/link" || path=="/admin/api/issue" ||
            path=="/admin/api/revoke" || path=="/admin/api/publish");
    }
    public static void WriteCheck(string origin,string supplied,string expected){
        if(origin!=Origin || supplied==null || supplied!=expected) throw new ApiError(403,"Request rejected.");
    }
}

internal sealed class Access {
    sealed class Entry {
        public string Value,Ip;
        public DateTime Until;
    }
    readonly Dictionary<string,Entry> grants=new Dictionary<string,Entry>();
    readonly string publicKey;
    public Access(string key){publicKey=key;}
    public static string Hex(byte[] bytes){return BitConverter.ToString(bytes).Replace("-","");}
    static string Token(){
        var bytes=new byte[32];
        using(var rng=RandomNumberGenerator.Create())rng.GetBytes(bytes);
        return Hex(bytes);
    }
    static ApiError Denied(){return new ApiError(401,"Reopen NextGen Admin to sign in.");}
    public static bool Verify(string key,string value,string signature){
        if(signature==null || signature.Length!=512) return false;
        try {
            using(var rsa=new RSACng()){
                rsa.FromXmlString(key);
                return rsa.VerifyData(Encoding.UTF8.GetBytes(value),Convert.FromBase64String(signature),
                    HashAlgorithmName.SHA256,RSASignaturePadding.Pkcs1);
            }
        }catch(FormatException){return false;}
        catch(CryptographicException){return false;}
    }
    public string Challenge(){
        lock(grants){
            foreach(var k in grants.Where(p=>p.Value.Until<=DateTime.UtcNow).Select(p=>p.Key).ToArray())grants.Remove(k);
            if(grants.Count>=64)throw new ApiError(429,"Wait a minute before trying again.");
            var nonce=Token();
            grants.Add(nonce,new Entry{Until=DateTime.UtcNow.AddSeconds(60)});
            return nonce;
        }
    }
    public string Login(string nonce,string signature){
        lock(grants){
            Entry e;
            if(nonce==null || !grants.TryGetValue(nonce,out e) || e.Value!=null) throw Denied();
            grants.Remove(nonce);
            if(e.Until<=DateTime.UtcNow || !Verify(publicKey,"TokinAdmin/v1|"+nonce,signature)) throw Denied();
            return Grant(Gate.Admin);
        }
    }
    string Grant(string ip){
        foreach(var k in grants.Where(p=>p.Value.Until<=DateTime.UtcNow).Select(p=>p.Key).ToArray())grants.Remove(k);
        if(grants.Count>=192)throw new ApiError(429,"Too many sessions.");
        var session=Token();
        grants.Add(session,new Entry{Until=DateTime.UtcNow.AddMinutes(30),Value=Token(),Ip=ip});
        return session;
    }
    public string Link(string secret,string digest,string ip){
        if(digest==null || digest.Length!=64 || !Regex.IsMatch(secret??"",@"\A[A-F0-9]{64}\z"))throw Denied();
        string actual;
        using(var sha=SHA256.Create())actual=Hex(sha.ComputeHash(Encoding.ASCII.GetBytes(secret)));
        int difference=0;
        for(int i=0;i<64;i++)difference|=actual[i]^digest[i];
        if(difference!=0)throw Denied();
        lock(grants)return Grant(ip);
    }
    public string Csrf(string session,string ip=Gate.Admin){
        lock(grants){
            Entry e;
            if(session==null || !grants.TryGetValue(session,out e) || e.Value==null || e.Until<=DateTime.UtcNow || e.Ip!=ip) throw Denied();
            return e.Value;
        }
    }
}
