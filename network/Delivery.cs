using System;
using System.IO;
using System.Net;
using System.Text;
using System.ServiceProcess;
using System.Text.RegularExpressions;
using System.Threading;


public sealed class Delivery : ServiceBase {
    const string Address = ServerSite.Address;
    const string Prefix = ServerSite.Origin + "/nextgen/";
    readonly HttpListener server = new HttpListener();
    readonly SemaphoreSlim slots = new SemaphoreSlim(8);
    readonly string root = Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"public");
    public static bool Client(string ip) {
        return ip == ServerSite.Admin || ip == ServerSite.Device;
    }
    public static bool Allowed(string ip,string method,string raw) {
        string file=Route(method,raw);
        if(file==null)return false;
        if(Client(ip))return true;
        return ScannerNetwork.Allows(ip) && (file=="install" || file=="download"
            || file.StartsWith("regular"+Path.DirectorySeparatorChar,StringComparison.Ordinal));
    }
    public static string Route(string method, string raw) {
        if (method != "GET" && method != "HEAD") return null;
        if (raw == "/nextgen/install" || raw == "/nextgen/install/") return "install";
        if (raw == "/nextgen/install/Tokin-NextGen.apk") return "download";
        if (raw == "/nextgen/health") return "health";
        if (raw == "/nextgen/version.json") return "version.json";
        if (raw == "/nextgen/regular/version.json") return Path.Combine("regular","version.json");
        Match reg = Regex.Match(raw ?? "", @"\A/nextgen/regular/([1-9][0-9]{0,9})/Tokin-NextGen\.apk\z");
        if (reg.Success) {
            int code;
            if (!Int32.TryParse(reg.Groups[1].Value,out code) || code<4 || code>2100000000) return null;
            return Path.Combine("regular",reg.Groups[1].Value,"Tokin-NextGen.apk");
        }
        Match m = Regex.Match(raw ?? "", @"\A/nextgen/([1-9][0-9]{0,9})/Tokin-NextGen\.apk\z");
        int n;
        if (!m.Success || !Int32.TryParse(m.Groups[1].Value,out n) || n>2100000000) return null;
        return Path.Combine(m.Groups[1].Value,"Tokin-NextGen.apk");
    }
    static void Send(HttpListenerContext c, Stream file, string mime) {
        c.Response.ContentType = mime;
        c.Response.ContentLength64 = file.Length;
        if (c.Request.HttpMethod=="GET") file.CopyTo(c.Response.OutputStream);
    }
    void Handle(HttpListenerContext c) {
        var req=c.Request;
        var res=c.Response;
        res.KeepAlive=false;
        res.Headers["Cache-Control"]="no-store";
        res.Headers["X-Content-Type-Options"]="nosniff";
        if (!req.IsSecureConnection || req.Headers["Host"]!=Address+":8443"
            || req.LocalEndPoint.Address.ToString()!=Address || req.HasEntityBody) {
            res.StatusCode=403; return;
        }
        var route=Route(req.HttpMethod,req.RawUrl);
        if (route==null) { res.StatusCode=404; return; }
        if(!Allowed(req.RemoteEndPoint.Address.ToString(),req.HttpMethod,req.RawUrl)){
            res.StatusCode=403; return;
        }
        if(route=="install" || route=="download"){
            Install(c,route=="download");
            return;
        }
        if (route=="health") {
            using (var body=new MemoryStream(Encoding.ASCII.GetBytes("Tokin NextGen OTA OK")))
                Send(c,body,"text/plain");
            return;
        }
        string path=Path.Combine(root, route);
        if(!File.Exists(path)) { res.StatusCode=404; return; }
        using(var f=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read|FileShare.Delete)) {
            Send(c,f,Path.GetFileName(route)=="version.json" ? "application/json" : "application/vnd.android.package-archive");
        }
    }
    void Install(HttpListenerContext c,bool download) {
        var res=c.Response;
        var release=Published.Read(root);
        if(release==null){res.StatusCode=503;return;}
        if(!download){
            res.Headers["Content-Security-Policy"]="default-src 'none'; style-src 'unsafe-inline'; img-src data:; base-uri 'none'; frame-ancestors 'none'; form-action 'none'";
            res.Headers["Referrer-Policy"]="no-referrer";
            string file=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"Install.html");
            var page=File.ReadAllText(file,Encoding.UTF8).Replace("{{BUILD}}",release.Build.ToString())
                .Replace("{{MB}}",(release.Size/1048576.0).ToString("0.0",System.Globalization.CultureInfo.InvariantCulture))
                .Replace("{{HASH}}",release.Hash);
            using(var body=new MemoryStream(Encoding.UTF8.GetBytes(page)))Send(c,body,"text/html; charset=utf-8");
            return;
        }
        using(var apk=release.OpenVerified()){
            if(apk==null){res.StatusCode=503;return;}
            res.Headers["Content-Disposition"]="attachment; filename=\"Tokin-NextGen-"+release.Build+".apk\"";
            Send(c,apk,"application/vnd.android.package-archive");
        }
    }
    void Serve(HttpListenerContext c) {
        try { Handle(c); c.Response.Close(); }
        catch(HttpListenerException) { c.Response.Abort(); }
        catch(IOException) { c.Response.Abort(); }
        catch(ObjectDisposedException) { }
        catch(Exception ex) {
            c.Response.Abort();
            try { EventLog.WriteEntry("Request failed: "+ex.GetType().Name,System.Diagnostics.EventLogEntryType.Error); }
            catch(Exception logError) { System.Diagnostics.Trace.TraceError(logError.GetType().Name); }
        }
        finally { slots.Release(); }
    }
    void Listen() {
        try {
            while(server.IsListening) {
                var c=server.GetContext();
                if(slots.Wait(0)) ThreadPool.QueueUserWorkItem(_=>Serve(c));
                else {
                    try { c.Response.StatusCode=503; c.Response.Close(); }
                    catch(HttpListenerException) { c.Response.Abort(); }
                    catch(ObjectDisposedException) { }
                }
            }
        } catch(ObjectDisposedException) { }
        catch(HttpListenerException) { if(server.IsListening) throw; }
    }
    protected override void OnStart(string[] args) {
        server.Prefixes.Add(Prefix);
        server.Start();
        var thread = new Thread(Listen) { IsBackground=true };
        thread.Start();
    }
    protected override void OnStop() { server.Close(); }
    public Delivery() { ServiceName="TokinNextGenOTA"; }
    public static void Main() { Run(new Delivery()); }
}
