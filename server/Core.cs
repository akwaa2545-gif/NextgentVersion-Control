using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string,object>;

// HTTP authentication, source address checks, CSRF and rate limits run before this class.
// The caller supplies the actual peer address, never a client-provided forwarding header.
internal sealed class Core {
    static readonly string ScannerScope = ScannerNetwork.Range;
    const int MaxFleet = 256;
    const int MaxEvents = 250;
    const int Lifetime = 300;
    readonly string file, profile;
    readonly Func<DateTime> clock;
    static readonly object RegistryGate = new object();
    static readonly object PublicationGate = new object();

    public Core(string stateDir, string profilePath) : this(stateDir,profilePath,()=>DateTime.UtcNow) {}
    internal Core(string stateDir,string profilePath,Func<DateTime> utcNow) {
        file = Path.Combine(stateDir,"fleet.v1.json");
        profile = profilePath;
        clock = utcNow;
    }

    public sealed class Ticket {
        public string name,ip,expires,digest,profileDigest,ticketId;
    }
    public sealed class Unit {
        public string name,ip,deviceId,area,lastSeen,keyDigest,priorDigest;
        public int build;
    }
    public sealed class Entry {
        public string time,action,detail,ip,deviceId;
    }
    public sealed class Publication {
        public int build;
        public string ip,time;
    }
    public sealed class Registry {
        public int schema = 1;
        public List<Ticket> tickets = new List<Ticket>();
        public List<Unit> waiting = new List<Unit>();
        public List<Unit> devices = new List<Unit>();
        public List<Entry> events = new List<Entry>();
        public Publication publishing;
    }
    sealed class Settings {
        public string digest;
        public Map values;
    }

    static JavaScriptSerializer Json() {
        return new JavaScriptSerializer { MaxJsonLength=1048576, RecursionLimit=10 };
    }
    static string Stamp(DateTime now) {
        return now.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture);
    }
    static string Hex(byte[] bytes) { return BitConverter.ToString(bytes).Replace("-",""); }
    static string Digest(byte[] data) {
        using(var hash=SHA256.Create()) return Hex(hash.ComputeHash(data));
    }
    static string Hash(string value) { return Digest(Encoding.ASCII.GetBytes(value)); }
    static bool Same(string left,string right) {
        if(left==null || right==null || left.Length!=right.Length) return false;
        int difference=0;
        for(int i=0;i<left.Length;i++) difference |= left[i]^right[i];
        return difference==0;
    }
    static string RandomKey() {
        byte[] bytes=new byte[32];
        using(var rng=RandomNumberGenerator.Create()) rng.GetBytes(bytes);
        return Hex(bytes);
    }

    // Each transaction owns an isolated copy. Only a complete, flushed replacement
    // becomes visible. In particular, no database profile leaves before redemption commits.
    Registry Read(DateTime now) {
        Registry r;
        try {
            r=Json().Deserialize<Registry>(File.ReadAllText(file,Encoding.UTF8));
        } catch(FileNotFoundException) {
            return new Registry();
        }
        if(r==null || r.schema!=1 || r.tickets==null || r.waiting==null || r.devices==null ||
           r.events==null || r.devices.Count>MaxFleet || r.waiting.Count>MaxFleet ||
           r.events.Count>MaxEvents || r.tickets.Count>1) throw new InvalidDataException("Invalid registry");
        // A ticket scoped to the former single scanner must never gain a wider audience.
        r.tickets=r.tickets.Where(t=>t.ip==ScannerScope && !String.IsNullOrEmpty(t.ticketId) && String.CompareOrdinal(t.expires,Stamp(now))>0 &&
            String.CompareOrdinal(t.expires,Stamp(now.AddSeconds(Lifetime)))<=0).ToList();
        return r;
    }
    void Save(Registry r) {
        string temp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        byte[] bytes=Encoding.UTF8.GetBytes(Json().Serialize(r));
        try {
            using(var stream=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                stream.Write(bytes,0,bytes.Length);
                stream.Flush(true);
            }
            if(File.Exists(file)) File.Replace(temp,file,null);
            else File.Move(temp,file);
        } finally {
            if(File.Exists(temp)) File.Delete(temp);
        }
    }

    Settings LoadProfile() {
        try {
            if(!File.Exists(profile) || new FileInfo(profile).Length>65536) return null;
            byte[] cipher=File.ReadAllBytes(profile);
            byte[] raw=ProtectedData.Unprotect(cipher,null,DataProtectionScope.LocalMachine);
            try {
                var values=Json().Deserialize<Map>(new UTF8Encoding(false,true).GetString(raw));
                if(values==null || values.Count!=5) return null;
                foreach(var field in new[]{"host","production","warehouse","username","password"}) {
                    object obj;
                    if(!values.TryGetValue(field,out obj)) return null;
                    var value=obj as string;
                    if(String.IsNullOrWhiteSpace(value) || value.Length>1024 ||
                        value.Contains(";") || value.Contains("\0")) return null;
                }
                string host=(string)values["host"];
                if(host.Contains("..") || !Regex.IsMatch(host,@"\A[a-zA-Z0-9](?:[a-zA-Z0-9.-]{0,251}[a-zA-Z0-9])?\z") ||
                   Uri.CheckHostName(host)==UriHostNameType.Unknown) return null;
                return new Settings { digest=Digest(cipher), values=values };
            } finally { Array.Clear(raw,0,raw.Length); }
        } catch(CryptographicException) { return null; }
          catch(IOException) { return null; }
          catch(UnauthorizedAccessException) { return null; }
          catch(ArgumentException) { return null; }
          catch(InvalidOperationException) { return null; }
    }

    // Project only the status information needed by a browser with the ordinary link.
    // No profile decryption, check-in identifiers, activation details or staged files.
    public object Viewer(ReleaseStore releases) {
        var now=clock();
        Registry r;
        lock(RegistryGate) { r=Read(now); }
        lock(PublicationGate) {
            return new {
                user="Viewer",csrf="",canManage=false,serverTime=Stamp(now),
                build=releases.Current(),profileReady=File.Exists(profile),
                devices=r.devices.Select(d=>new { d.name,d.build,d.area,d.lastSeen,ip="-" }).ToArray(),
                releases=releases.History(),
                events=r.events.Where(e=>!e.action.StartsWith("QR ",StringComparison.Ordinal))
                    .Select(e=>new {e.time,e.action,e.detail}).ToArray(),
                pending=new object[0],staged=new object[0]
            };
        }
    }
    public object State(string user,string csrf,ReleaseStore releases) {
        lock(PublicationGate) {
            int build=releases.Current();
            var history=releases.History();
            var staged=releases.Staged();
            var now=clock();
            Registry r;
            lock(RegistryGate) {
                r=Read(now);
                if(Reconcile(r,build)) Save(r);
            }
            var config=LoadProfile();
            return new {
                user, csrf, canManage=true, requireCode=true, serverTime=Stamp(now), build, profileReady=config!=null,
                devices=r.devices.Select(d=>new { d.name,d.deviceId,d.build,d.area,d.lastSeen,d.ip }).ToArray(),
                releases=history, events=r.events.ToArray(),
                pending=r.tickets.Where(t=>config!=null && Same(t.profileDigest,config.digest))
                    .Select(t=>new { t.name,t.ip,t.expires,t.ticketId }).ToArray(),
                staged
            };
        }
    }

    static ApiError Invalid() { return new ApiError(400,"Invalid request."); }
    static ApiError Denied() { return new ApiError(403,"Activation expired or access denied."); }
    static void Count(Map m,int expected) { if(m==null || m.Count!=expected) throw Invalid(); }
    static string Field(Map m,string key,string pattern) {
        object value;
        if(!m.TryGetValue(key,out value) || !(value is string)) throw Invalid();
        string text=(string)value;
        if(text.Length>128 || !Regex.IsMatch(text,@"\A(?:"+pattern+@")\z")) throw Invalid();
        return text;
    }
    static int Build(Map m) {
        object v;
        if(!m.TryGetValue("build",out v) || !(v is int) || (int)v<5 || (int)v>2100000000) throw Invalid();
        return (int)v;
    }
    static void Audit(Registry r,DateTime now,string action,string detail,string ip,string id=null) {
        var log=new Entry { time=Stamp(now),action=action,detail=detail,ip=ip,deviceId=id };
        r.events=new[]{log}.Concat(r.events).Take(MaxEvents).ToList();
    }

    public object Post(string route,Map data,string ip,ReleaseStore releases) {
        if(route=="api/publish") return Publish(data,ip,releases);
        lock(RegistryGate) {
            DateTime now=clock();
            var r=Read(now);
            object result=new { ok=true };
            switch(route) {
                case "api/issue": result=Issue(r,data,ip,now); break;
                case "api/revoke": Revoke(r,data,ip,now); break;
                case "device/redeem": result=Redeem(r,data,ip,now); break;
                case "device/report": Report(r,data,ip,now); break;
                default: throw new ApiError(404,"Unknown operation.");
            }
            Save(r);
            return result;
        }
    }

    // The release manifest and registry have separate atomic commits. Persist an intent
    // first and reconcile against the live build after interrupted publication.
    static bool Reconcile(Registry r,int current) {
        var pending=r.publishing;
        if(pending==null) return false;
        string action=current==pending.build ? "Build published" : "Publish failed";
        string detail="Build "+pending.build.ToString(CultureInfo.InvariantCulture);
        Audit(r,DateTime.ParseExact(pending.time,"yyyy-MM-dd'T'HH:mm:ss'Z'",CultureInfo.InvariantCulture),
            action,detail,pending.ip);
        r.publishing=null;
        return true;
    }
    object Publish(Map data,string ip,ReleaseStore releases) {
        Count(data,2);
        int build=Build(data);
        string hash=Field(data,"sha256","[a-fA-F0-9]{64}");
        lock(PublicationGate) {
            int current=releases.Current();
            if(build<=current) throw new ApiError(409,"Build is no longer newer.");
            lock(RegistryGate) {
                DateTime now=clock();
                var r=Read(now);
                Reconcile(r,current);
                r.publishing=new Publication {build=build,ip=ip,time=Stamp(now)};
                Save(r);
            }
            releases.Publish(build,hash);
            const string notice="Build published. Refresh to finish recording the activity.";
            try {
                lock(RegistryGate) {
                    var r=Read(clock());
                    Reconcile(r,build);
                    Save(r);
                }
            } catch(IOException) { return new {ok=true,warning=notice}; }
              catch(UnauthorizedAccessException) { return new {ok=true,warning=notice}; }
            return new {ok=true};
        }
    }

    object Issue(Registry r,Map data,string sourceIp,DateTime now) {
        Count(data,3);
        string name=Field(data,"name",@"[\p{L}\p{M}\p{Nd} ._-]{1,48}").Trim();
        if(!Regex.IsMatch(name,@"[\p{L}\p{Nd}]")) throw Invalid();
        string ip=Field(data,"ip",Regex.Escape(ScannerScope));
        var config=LoadProfile();
        if(config==null) throw new ApiError(409,"Configure the database profile on the server first.");
        var existing=r.tickets.SingleOrDefault(t=>t.ip==ip && Same(t.profileDigest,config.digest));
        string expected=Field(data,"ticketId","[A-F0-9]{32}|");
        if(expected!=(existing==null ? "" : existing.ticketId))
            throw new ApiError(409,"The active QR changed. Refresh the dashboard.");
        string ticketId=RandomKey().Substring(0,32);
        string token="TNG1"+RandomKey();
        string expires=Stamp(now.AddSeconds(Lifetime));
        var ticket=new Ticket { name=name,ip=ip,expires=expires,digest=Hash(token),profileDigest=config.digest,ticketId=ticketId };
        r.tickets=new List<Ticket>{ticket};
        Audit(r,now,"QR issued",name,sourceIp);
        return new { token,expires,seconds=Lifetime,ticketId };
    }
    static void Revoke(Registry r,Map data,string sourceIp,DateTime now) {
        Count(data,2);
        string ip=Field(data,"ip",Regex.Escape(ScannerScope));
        string expected=Field(data,"ticketId","[A-F0-9]{32}");
        var ticket=r.tickets.SingleOrDefault(t=>t.ip==ip && t.ticketId==expected);
        if(ticket==null) throw new ApiError(409,"This QR is no longer active.");
        r.tickets=r.tickets.Where(t=>t.ip!=ip).ToList();
        Audit(r,now,"QR revoked",ticket.name,sourceIp);
    }
    static string Replacing(Registry r,string id,Map data) {
        var current=r.devices.SingleOrDefault(d=>d.deviceId==id);
        if(current==null) {
            Count(data,3);
            return null;
        }
        // An IP lease or a new QR alone cannot authorize replacement of a live device.
        if(!data.ContainsKey("deviceKey")) throw Denied();
        Count(data,4);
        if(!Same(current.keyDigest,Hash(Field(data,"deviceKey","[A-F0-9]{64}")))) throw Denied();
        return current.keyDigest;
    }
    object Redeem(Registry r,Map data,string ip,DateTime now) {
        if(!Gate.IsScanner(ip)) throw Denied();
        if(data==null || (data.Count!=3 && data.Count!=4)) throw Invalid();
        string id=Field(data,"deviceId","[0-9a-f]{32}");
        int build=Build(data);
        string digest=Hash(Field(data,"token","TNG1[A-F0-9]{64}"));
        var ticket=r.tickets.SingleOrDefault(t=>t.ip==ScannerScope && Same(t.digest,digest));
        if(ticket==null) throw Denied();
        string prior=Replacing(r,id,data);
        var config=LoadProfile();
        if(config==null || !Same(config.digest,ticket.profileDigest)) throw Denied();
        // Retry a failed setup by name or ID even when DHCP changed the address.
        r.waiting=r.waiting.Where(d=>d.deviceId!=id &&
            !String.Equals(d.name,ticket.name,StringComparison.OrdinalIgnoreCase)).ToList();
        if(r.devices.Any(d=>d.deviceId!=id &&
            String.Equals(d.name,ticket.name,StringComparison.OrdinalIgnoreCase)))
            throw new ApiError(409,"This device name is in use.");
        if(r.devices.Concat(r.waiting).Select(d=>d.deviceId).Distinct().Count()>=MaxFleet &&
           !r.devices.Concat(r.waiting).Any(d=>d.deviceId==id))
            throw new ApiError(409,"Device limit reached.");
        string key=RandomKey();
        var unit=new Unit { name=ticket.name,ip=ip,deviceId=id,build=build,lastSeen=Stamp(now),keyDigest=Hash(key),priorDigest=prior };
        r.waiting=r.waiting.Concat(new[]{unit}).ToList();
        r.tickets=new List<Ticket>();
        Audit(r,now,"QR redeemed",ticket.name,ip,id);
        var v=config.values;
        return new { host=v["host"],production=v["production"],warehouse=v["warehouse"],
            username=v["username"],password=v["password"],deviceKey=key };
    }

    static void Report(Registry r,Map data,string ip,DateTime now) {
        Count(data,4);
        if(!Gate.IsScanner(ip)) throw Denied();
        string id=Field(data,"deviceId","[0-9a-f]{32}");
        string digest=Hash(Field(data,"deviceKey","[A-F0-9]{64}"));
        int build=Build(data);
        string area=Field(data,"area","Production|QA|W/H|");
        Func<Unit,bool> matches=d=>d.deviceId==id && Same(d.keyDigest,digest);
        var pending=r.waiting.SingleOrDefault(matches);
        var old=r.devices.SingleOrDefault(matches);
        var unit=pending ?? old;
        if(unit==null) throw Denied();
        if(pending!=null) {
            var currentDevice=r.devices.SingleOrDefault(d=>d.deviceId==id);
            if(currentDevice!=null && !Same(currentDevice.keyDigest,pending.priorDigest)) throw Denied();
            r.waiting=r.waiting.Where(d=>d.deviceId!=id).ToList();
            Audit(r,now,"Device activated",unit.name,ip,id);
        } else if(old.build!=build) {
            Audit(r,now,"Build updated",unit.name+" - Build "+build.ToString(CultureInfo.InvariantCulture),ip,id);
        }
        var current=new Unit { name=unit.name,ip=ip,deviceId=id,build=build,area=area,
            lastSeen=Stamp(now),keyDigest=digest };
        r.devices=new[]{current}.Concat(r.devices.Where(d=>d.deviceId!=id)).ToList();
    }
}
