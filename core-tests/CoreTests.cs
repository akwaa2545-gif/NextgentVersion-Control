using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Map = System.Collections.Generic.Dictionary<string,object>;

internal sealed class ReleaseStore {
    int build=4;
    public Action AfterPublish;
    public bool RejectNext;
    public int Current() { return build; }
    public object Staged() { return new object[0]; }
    public object History() { return new object[0]; }
    public void Publish(int code, string hash) {
        if(code<=build || RejectNext) throw new ApiError(409,"Invalid build");
        build=code;
        if(AfterPublish!=null) AfterPublish();
    }
}

internal static class CoreTests {
    const string Address="10.20.5.94", Admin="10.20.5.52";
    const string Scope="10.20.4.0/22", First="10.20.4.1", Last="10.20.7.254";
    const string Id="1234567890abcdef1234567890abcdef";
    static string root = Path.Combine(Path.GetTempPath(), "CoreTests-" + Guid.NewGuid().ToString("N"));
    static string profile = Path.Combine(root,"profile.bin");
    static string state = Path.Combine(root,"state");
    static ReleaseStore releases = new ReleaseStore();
    static Core server;
    static string currentKey;
    static DateTime now = new DateTime(2026,12,15,5,0,0,DateTimeKind.Utc);
    static int passed;
    static object Post(string path, Map args, string ip=Admin) {
        return server.Post(path,args,ip,releases);
    }
    static Map MapOf(object item) {
        var js = new JavaScriptSerializer();
        return js.Deserialize<Map>(js.Serialize(item));
    }
    static Map State() { return MapOf(server.State("operator","csrf",releases)); }
    static object[] Get(string key) { return ((System.Collections.ArrayList)State()[key]).ToArray(); }
    static void Check(bool ok, string reason) {
        if (!ok) throw new InvalidOperationException(reason);
        Interlocked.Increment(ref passed);
    }
    static void Reject(Action action, int status=0) {
        try { action(); }
        catch (ApiError ex) {
            Check(status==0 || ex.Status==status,"Unexpected error " + ex.Status);
            return;
        }
        throw new InvalidOperationException("Expected rejection");
    }
    static void WriteProfile(string pass) {
        var dummy=new {host="db.example.invalid",production="dummyP",warehouse="dummyW",username="dummyUser",password=pass};
        var text=Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(dummy));
        File.WriteAllBytes(profile,ProtectedData.Protect(text,null,DataProtectionScope.LocalMachine));
    }
    static Map Issue(string name="BT-A500 01",string ip=Scope,string ticketId=null) {
        if(ticketId==null) {
            object[] active=Get("pending");
            ticketId=active.Length==0 ? "" : (string)((Map)active.Single())["ticketId"];
        }
        return MapOf(Post("api/issue", new Map {{"name",name},{"ip",ip},{"ticketId",ticketId}}));
    }
    static string Code() { return (string)Issue()["token"]; }
    static Map Redeem(string code, string ip=Address, object build=null) {
        return MapOf(Post("device/redeem",new Map {{"deviceId",Id},{"build",build ?? 5},{"token",code}},ip));
    }
    static string Rekey(string code,string key,string ip=Address) {
        return (string)MapOf(Post("device/redeem",new Map {{"deviceId",Id},{"build",5},{"token",code},{"deviceKey",key}},ip))["deviceKey"];
    }
    static void Report(string key,string area="Production",int build=5,string ip=Address) {
        Post("device/report",new Map {{"deviceId",Id},{"build",build},{"deviceKey",key},{"area",area}},ip);
    }
    static void Restart() { server = new Core(state,profile,()=>now); }
    static void Signup() {
        Check(!(bool)State()["profileReady"],"Absent profile");
        Reject(()=>Issue());
        File.WriteAllBytes(profile,new byte[10]);
        Check(!(bool)State()["profileReady"],"Invalid DPAPI profile");
        WriteProfile("invalid;password");
        Reject(()=>Issue());
        WriteProfile("dummy-secret");
        Check((bool)State()["profileReady"],"Profile readiness");
        Reject(()=>Issue("<name>"));
        Reject(()=>Issue(" "));
        Reject(()=>Issue("test",Admin));
        Reject(()=>Issue("test",Address),400);
        Reject(()=>Issue("test",Scope+"\n"),400);
        Reject(()=>Post("api/issue",new Map {{"name","one"},{"ip",Scope},{"extra",0}}));
        Reject(()=>Post("api/other",new Map()));
        Reject(()=>Report(new string('0',64)));
        var a=Issue();
        string code=(string)a["token"];
        Check((int)a["seconds"]==300 && (string)a["expires"]=="2026-12-15T05:05:00Z","TTL");
        Check(Regex.IsMatch(code,"^TNG1[A-F0-9]{64}$") && Get("pending").Length==1,"Code format");
        Check((string)((Map)Get("pending").Single())["ip"]==Scope,"Ticket network");
        Check((string)((Map)Get("events")[0])["ip"]==Admin,"Issue audit source");
        Check((bool)State()["requireCode"] && (bool)State()["canManage"],"Management controls");
        var viewer=MapOf(server.Viewer(releases));
        Check(!(bool)viewer["canManage"] && ((System.Collections.ArrayList)viewer["pending"]).Count==0,"Viewer ticket isolation");
        foreach(var outside in new[]{"10.20.4.0","10.20.7.255","10.20.3.255","10.20.8.0","192.168.1.1"})
            Reject(()=>Redeem(code,outside),403);
        Reject(()=>Redeem(code,Address,4));
        Reject(()=>Redeem(code,Address,"5"));
        Reject(()=>Redeem(code+"0"));
        string first=(string)a["ticketId"];
        Check(Regex.IsMatch(first,"^[A-F0-9]{32}$"),"QR ticket ID");
        Reject(()=>Issue(ticketId:""),409);
        var next=Issue(ticketId:first);
        var newer=(string)next["token"];
        Reject(()=>Issue(ticketId:first),409);
        Reject(()=>Redeem(code));
        Reject(()=>Post("api/revoke",new Map {{"ip",Scope},{"ticketId",first}}),409);
        Reject(()=>Post("api/revoke",new Map {{"ip",Scope}}),400);
        Reject(()=>Post("api/revoke",new Map {{"ip",Address},{"ticketId",next["ticketId"]}}),400);
        Post("api/revoke",new Map {{"ip",Scope},{"ticketId",next["ticketId"]}});
        Check(Get("pending").Length==0,"Revocation");
        Reject(()=>Redeem(newer));
        var expiring=Code();
        now=now.AddSeconds(300);
        Reject(()=>Redeem(expiring));
        Check(Get("pending").Length==0,"Expired");
        string changed=Code();
        WriteProfile("dummy-secret");
        Reject(()=>Redeem(changed));
    }
    static void LegacyTicket() {
        string token=Code();
        var js=new JavaScriptSerializer();
        var saved=Directory.GetFiles(state,"*.json").Single();
        var before=js.Deserialize<Core.Registry>(File.ReadAllText(saved));
        before.tickets.Single().ip=Address;
        File.WriteAllText(saved,js.Serialize(before));
        Restart();
        Check(Get("pending").Length==0,"Legacy ticket visible");
        Reject(()=>Redeem(token),403);
        Reject(()=>Redeem(token,Last),403);
    }
    static void Enrollment() {
        var token=Code();
        Restart();
        var response=Redeem(token,First);
        var key=(string)response["deviceKey"];
        Check((string)response["password"]=="dummy-secret" && response.Count==6 && Regex.IsMatch(key,"^[A-F0-9]{64}$"),"Redeem contract");
        Reject(()=>Redeem(token));
        Restart();
        Reject(()=>Redeem(token));
        Check(Get("devices").Length==0, "Before first report");
        Reject(()=>Report(key,"<x>"));
        Reject(()=>Report(key,ip:"10.20.7.255"),403);
        Reject(()=>Report(new string('A',64)));
        Check((string)((Map)Get("events")[0])["ip"]==First,"Redemption source");
        string old=key;
        key=(string)Redeem(Code(),Admin)["deviceKey"];
        Reject(()=>Report(old,ip:First),403);
        Report(key,"",ip:Last);
        Check(Get("devices").Length==1, "Enrolled");
        Check((string)((Map)Get("events")[0])["ip"]==Last,"First report source");
        Check((string)((Map)Get("devices")[0])["ip"]==Last,"First report roaming");
        Report(key,"QA",6,Admin);
        Check((string)((Map)Get("events")[0])["ip"]==Admin,"Update audit source");
        string pendingReplacement=Code();
        Reject(()=>Redeem(pendingReplacement,Last),403);
        Reject(()=>Redeem(pendingReplacement,Admin),403);
        Reject(()=>Rekey(pendingReplacement,old),403);
        Reject(()=>Report(new string('0',64),ip:Address),403);
        Check((string)((Map)Get("devices")[0])["ip"]==Admin,"Forged report changed IP");
        Report(key,"W/H",6);
        Restart();
        var first=(Map)Get("devices")[0];
        Check((string)first["area"]=="W/H" && (int)first["build"]==6 && (string)first["ip"]==Address, "Report persisted");
        string dashboard=new JavaScriptSerializer().Serialize(State());
        string onDisk=String.Concat(Directory.GetFiles(state).Select(p=>File.ReadAllText(p)));
        foreach(string secret in new[]{token,key,"dummy-secret","dummyUser","db.example.invalid"})
            Check(!dashboard.Contains(secret) && !onDisk.Contains(secret),"Secret exposed");
        string replacement=Rekey(pendingReplacement,key,Last);
        // A legacy unconfirmed replacement could exist without proof of possession.
        var js=new JavaScriptSerializer();
        var saved=Directory.GetFiles(state,"*.json").Single();
        var before=js.Deserialize<Core.Registry>(File.ReadAllText(saved));
        before.waiting.Single().priorDigest=null;
        File.WriteAllText(saved,js.Serialize(before));
        Restart();
        Reject(()=>Report(replacement,ip:First),403);
        replacement=Rekey(Code(),key,First);
        Report(key);
        Report(replacement,ip:First);
        Reject(()=>Report(key));
        Report(replacement,ip:Address);
        currentKey=replacement;
        Check(Get("devices").Length==1,"Re-enrolled");
        Restart();
        LegacyTicket();
        Report(replacement,ip:Last);
        Check((string)((Map)Get("devices")[0])["ip"]==Last,"Existing device can roam after migration");
        Report(replacement,ip:Address);
    }
    static void Race() {
        string token=(string)Issue(name:"Race test")["token"];
        int winners=0;
        Parallel.For(0,12,i=>{
            try {
                Post("device/redeem",new Map {{"deviceId",i.ToString("x32")},{"build",5},{"token",token}},"10.20.6."+(i+1));
                Interlocked.Increment(ref winners);
            }
            catch(ApiError) { }
        });
        Check(winners==1,"Concurrent replay");
        Check(Get("pending").Length==0,"Consumed network QR");
        Reject(()=>Redeem(token,Admin),403);
    }
    static void AtomicFailure() {
        var token=Code();
        var saved=Directory.GetFiles(state,"*.json").Single();
        string snapshot=File.ReadAllText(saved);
        Check(!snapshot.Contains(token),"Pending token leaked");
        using(var held=new FileStream(saved,FileMode.Open,FileAccess.Read,FileShare.Read)) {
            try { Rekey(token,currentKey); throw new InvalidOperationException("Read-only state yielded credentials"); }
            catch(IOException) { Check(true,"Failed closed"); }
        }
        Restart();
        Check(File.ReadAllText(saved)==snapshot,"Corruption after failed write");
        var key=Rekey(token,currentKey);
        Reject(()=>Redeem(token));
        now=now.AddMinutes(15);
        Report(key);
        Check(Get("devices").Length==1,"Delayed first report");
        string retry=Code();
        Reject(()=>Post("device/redeem",new Map {{"deviceId",new string('a',32)},{"token",retry},{"build",5}},Address),409);
        currentKey=Rekey(retry,key);
        Report(currentKey);
        Reject(()=>Post("api/revoke",new Map{{"ip",Scope},{"ticketId",new string('A',32)}}),409);
        const string second="aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
        string failed=Rekey((string)Issue(name:"New device")["token"],currentKey);
        var recover=Post("device/redeem",new Map {{"deviceId",second},{"token",Issue(name:"New device")["token"]},{"build",5}},Address);
        Reject(()=>Report(failed));
        Post("device/report",new Map {{"deviceId",second},{"deviceKey",MapOf(recover)["deviceKey"]},{"build",5},{"area",""}},Address);
        Check(Get("devices").Length==2,"Pre-report activation replaced");
        Reject(()=>Report((string)MapOf(recover)["deviceKey"],ip:First),403);
        Report(currentKey,ip:First);
        Check(Get("devices").Length==2,"Second scanner did not displace first");
    }
    static void Boundaries() {
        Reject(()=>Issue("----"));
        Reject(()=>Issue(new string('a',49)));
        Reject(()=>Issue("name","10.20.5.94\n"));
        Reject(()=>Post("api/issue",null));
        Reject(()=>Post("api/issue",new Map {{"name",null},{"ip",Scope},{"ticketId",""}}));
        Reject(()=>Post("api/publish",new Map {{"build",2100000001},{"sha256",new string('a',64)}}));
        var code=Code();
        Reject(()=>Redeem(code,Address,5.0));
        Reject(()=>Post("device/redeem",new Map {{"deviceId","bad-id"},{"token",code},{"build",5}},Address));
        Reject(()=>Post("device/report",new Map {{"deviceId",Id},{"deviceKey",new string('0',64)},{"build",5},{"area","QA\n"}},Address));
        Report(Rekey(code,currentKey));
        Check((string)State()["serverTime"]=="2026-12-15T05:20:00Z","Server time");
    }
    static void Publish() {
        Reject(()=>Post("api/publish",new Map {{"build",5},{"sha256","invalid"}}));
        var publish=new Map {{"build",5},{"sha256",new string('a',64)}};
        Post("api/publish",publish);
        Check((int)State()["build"]==5,"Published");
        Reject(()=>Post("api/publish",publish));
        Check((string)((Map)Get("events")[0])["action"]=="Build published","Audit");
        var six=new Map {{"build",6},{"sha256",new string('b',64)}};
        releases.RejectNext=true;
        Reject(()=>Post("api/publish",six));
        Restart();
        Check((string)((Map)Get("events")[0])["action"]=="Publish failed","Aborted publication");
        releases.RejectNext=false;
        string saved=Directory.GetFiles(state,"*.json").Single();
        FileStream held=null;
        releases.AfterPublish=()=>held=new FileStream(saved,FileMode.Open,FileAccess.Read,FileShare.Read);
        try {
            Map result=MapOf(Post("api/publish",six));
            Check((bool)result["ok"] && result["warning"] is string,"Published with delayed audit");
        } finally { if(held!=null) held.Dispose(); }
        Restart();
        Check((int)State()["build"]==6,"Published after restart");
        Check((string)((Map)Get("events")[0])["action"]=="Build published","Audit reconciled");
        Check(Get("events").Cast<Map>().Count(e=>(string)e["action"]=="Build published")==2,"No duplicate audit");
    }
    public static void Main() {
        Directory.CreateDirectory(state);
        Restart();
        Signup();
        LegacyTicket();
        Enrollment();
        Race();
        AtomicFailure();
        Boundaries();
        Publish();
        Console.WriteLine("Core tests passed ("+passed+" assertions)");
    }
}
