using System;
using System.IO;
using System.Text;
using System.Net;
using System.ServiceProcess;
using System.Collections.Generic;
using System.Threading;
using System.Web.Script.Serialization;

internal sealed class Host:ServiceBase {
    const string Address=ServerSite.Address;
    const string Prefix=Gate.Origin+"/admin/";
    readonly HttpListener server=new HttpListener();
    readonly SemaphoreSlim pool=new SemaphoreSlim(8);
    readonly string root=AppDomain.CurrentDomain.BaseDirectory;
    readonly Dictionary<string,Queue<DateTime>> hits=new Dictionary<string,Queue<DateTime>>();
    Access auth;
    AdminCode code;
    Company network;
    string linkHash;
    Core registry;
    ReleaseStore store;
    public Host(){ServiceName="TokinAdmin";}
    static JavaScriptSerializer Json(){return new JavaScriptSerializer{MaxJsonLength=1048576,RecursionLimit=12};}
    static ApiError Invalid(){return new ApiError(400,"Invalid request.");}
    static Dictionary<string,object> Body(HttpListenerRequest req){
        if(req.ContentLength64<2 || req.ContentLength64>4096 ||
           !String.Equals((req.ContentType??"").Split(';')[0].Trim(),"application/json",StringComparison.OrdinalIgnoreCase))
            throw Invalid();
        try{
            var bytes=new byte[(int)req.ContentLength64];
            using(var stream=new BinaryReader(req.InputStream)){
                int offset=0;
                while(offset<bytes.Length){
                    int n=stream.Read(bytes,offset,bytes.Length-offset);
                    if(n==0)throw Invalid();
                    offset+=n;
                }
            }
            var data=Json().DeserializeObject(new UTF8Encoding(false,true).GetString(bytes)) as Dictionary<string,object>;
            if(data==null)throw Invalid();
            return data;
        }catch(ArgumentException){throw Invalid();}
        catch(InvalidOperationException){throw Invalid();}
    }
    void Limit(string route,int maximum){
        lock(hits){
            if(!hits.ContainsKey(route))hits.Add(route,new Queue<DateTime>());
            var times=hits[route];
            DateTime now=DateTime.UtcNow;
            while(times.Count>0 && times.Peek()<now.AddMinutes(-1))times.Dequeue();
            if(times.Count>=maximum)throw new ApiError(429,"Wait a minute and try again.");
            times.Enqueue(now);
        }
    }
    internal object Dispatch(HttpListenerRequest r){
        string ip=r.RemoteEndPoint.Address.ToString();
        if(!r.IsSecureConnection || r.LocalEndPoint.Address.ToString()!=Address ||
            r.Headers["Host"]!=Address+":8443" || !Gate.Allowed(ip,r.HttpMethod,r.RawUrl,network))
            throw new ApiError(403,"Access denied.");
        string route=r.RawUrl.Substring("/admin/".Length);
        bool device=route=="device/redeem" || route=="device/report";
        if(device){
            Limit(route+"@"+ip,route=="device/redeem"?10:60);
            Limit(route,route=="device/redeem"?120:1200);
        }else Limit(route,route.StartsWith("auth/")?20:120);
        if(r.HttpMethod=="GET" && r.HasEntityBody)throw Invalid();
        if(route=="auth/challenge")return new {nonce=auth.Challenge()};
        if(route=="auth/link"){
            if(r.Headers["Origin"]!=Gate.Origin)throw new ApiError(403,"Wrong origin.");
            var data=Body(r);
            if(data.Count!=1 || !data.ContainsKey("access"))throw Invalid();
            return new {session=auth.Link(data["access"] as string,linkHash,ip)};
        }
        if(route=="auth/login"){
            var data=Body(r);
            if(data.Count!=2 || !data.ContainsKey("nonce") || !data.ContainsKey("signature"))throw Invalid();
            return new {session=auth.Login(data["nonce"] as string,data["signature"] as string)};
        }
        if(device)return registry.Post(route,Body(r),ip,store);
        if(route=="" || route=="bundle.js")return File.ReadAllBytes(Path.Combine(root,route==""?"index.html":"bundle.js"));
        string session=r.Headers["X-Tokin-Session"];
        if(route=="api/state" && session==null && ip==Gate.Admin)return registry.Viewer(store);
        string csrf=auth.Csrf(session,ip);
        if(route=="api/state")return registry.State("NextGen Admin",csrf,store);
        Gate.WriteCheck(r.Headers["Origin"],r.Headers["X-Tokin-CSRF"],csrf);
        return registry.Post(route,code.Authorize(Body(r)),ip,store);
    }
    void Respond(HttpListenerContext c){
        var res=c.Response;
        res.KeepAlive=false;
        res.Headers["Cache-Control"]="no-store";
        res.Headers["X-Content-Type-Options"]="nosniff";
        res.Headers["X-Frame-Options"]="DENY";
        res.Headers["Referrer-Policy"]="no-referrer";
        res.Headers["Content-Security-Policy"]="default-src 'none'; script-src 'self'; style-src 'unsafe-inline'; img-src data:; connect-src 'self'; base-uri 'none'; form-action 'none'; frame-ancestors 'none'";
        res.ContentType="application/json; charset=utf-8";
        byte[] output;
        try{
            object result=Dispatch(c.Request);
            output=result as byte[];
            if(output!=null)res.ContentType=c.Request.RawUrl.EndsWith(".js")?"application/javascript; charset=utf-8":"text/html; charset=utf-8";
            else output=Encoding.UTF8.GetBytes(Json().Serialize(result));
        }catch(ApiError e){
            res.StatusCode=e.Status;
            output=Encoding.UTF8.GetBytes(Json().Serialize(new {error=e.Message}));
        }catch(Exception e){
            res.StatusCode=500;
            output=Encoding.ASCII.GetBytes("{\"error\":\"Service error. Refresh before retrying.\"}");
            try{EventLog.WriteEntry("Operation failed: "+e.GetType().Name,System.Diagnostics.EventLogEntryType.Error);}
            catch(Exception logError){System.Diagnostics.Trace.TraceError(logError.GetType().Name);}
        }
        res.ContentLength64=output.Length;
        try{res.OutputStream.Write(output,0,output.Length);}
        finally{Array.Clear(output,0,output.Length);}
    }
    void Serve(HttpListenerContext c){
        try{Respond(c);c.Response.Close();}
        catch(HttpListenerException){c.Response.Abort();}
        catch(IOException){c.Response.Abort();}
        catch(ObjectDisposedException){}
        finally{pool.Release();}
    }
    void Loop(){
        while(server.IsListening){
            try{
                var c=server.GetContext();
                if(pool.Wait(0))ThreadPool.QueueUserWorkItem(_=>Serve(c));
                else{c.Response.StatusCode=503;c.Response.Close();}
            }catch(ObjectDisposedException){return;}
            catch(HttpListenerException){if(server.IsListening)Thread.Sleep(50);}
        }
    }
    protected override void OnStart(string[] args){
        var pub=File.ReadAllText(Path.Combine(root,"admin.public.xml"));
        auth=new Access(pub);
        byte[] blob=System.Security.Cryptography.ProtectedData.Unprotect(File.ReadAllBytes(Path.Combine(root,"actions.bin")),
            null,System.Security.Cryptography.DataProtectionScope.LocalMachine);
        code=new AdminCode(blob);
        Array.Clear(blob,0,blob.Length);
        string ranges=Path.Combine(root,"clients.txt");
        string link=Path.Combine(root,"link.sha256");
        network=new Company(File.Exists(ranges)?File.ReadAllLines(ranges):new string[0]);
        linkHash=File.Exists(link)?File.ReadAllText(link).Trim():null;
        registry=new Core(Path.Combine(root,"state"),Path.Combine(root,"profile.bin"));
        var feed=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),@"TokinNextGenOTA\public\regular");
        store=new ReleaseStore(feed,ServerSite.Approved,pub);
        store.Current();
        server.Prefixes.Add(Prefix);
        server.Start();
        new Thread(Loop){IsBackground=true}.Start();
    }
    protected override void OnStop(){server.Close();}
    static void Main(){Run(new Host());}
}
