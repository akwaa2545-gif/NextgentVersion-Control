using System;
using System.Text;
using System.Linq;
using System.IO;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

internal static class ClientTests {
    private static int count;
    private static readonly string nonce = new string('D',64);
    private static bool loaded, posted, qr;
    private static readonly string Base=AppDomain.CurrentDomain.BaseDirectory;
    private static readonly string expires=DateTime.UtcNow.AddMinutes(5).ToString("o");
    private static void Check(bool ok) {
        count++;
        if (!ok) throw new Exception("Failed test " + count);
    }
    private static void Denied(Action action) {
        try { action(); } catch (InvalidDataException) { Check(true);return; }
        Check(false);
    }
    private static void VerifyRoutes() {
        foreach (string path in new[]{"","bundle.js","api/state"}) Check(Transport.Allowed(Transport.Root+path,"GET"));
        foreach (string path in new[]{"api/issue","api/revoke","api/publish"}) Check(Transport.Allowed(Transport.Root+path,"POST"));
        foreach (string suffix in new[]{"auth/login","auth/challenge","api/issue?foo","api/revoke#test","api/publish/","api/%69ssue","../admin/","device/report","api/state ","//example.org"})
            foreach(string m in new[]{"POST","GET"})Check(!Transport.Allowed(Transport.Root+suffix,m));
        Check(!Transport.Allowed(Transport.Root+"api/state","POST"));
        Check(!Transport.Allowed("https://example.org/admin/","GET"));
        Check(!Transport.Allowed(Transport.Root.Replace("https:","http:"),"GET"));
        Check(!Transport.Allowed(Transport.Root.Replace(":8443",":8443@evil.example.org"),"GET"));
        Check(!Transport.Allowed(Transport.Root,"OPTIONS"));
    }
    private static void VerifySecurity() {
        Check(Transport.Hex(nonce));
        foreach(string s in new[]{null,"x",new string('a',64),nonce+"\n",nonce.Substring(1)}) Check(!Transport.Hex(s));
        Check(Transport.ValidCertificate(null,SslPolicyErrors.None)==false);
        var fixture=Encoding.ASCII.GetBytes("certificate fixture");
        string fixturePin;
        using(var sha=System.Security.Cryptography.SHA256.Create())
            fixturePin=BitConverter.ToString(sha.ComputeHash(fixture)).Replace("-","");
        Check(Transport.ValidPin(fixture,fixturePin));
        Check(!Transport.ValidPin(fixture,""));
        fixture[0]^=1;
        Check(!Transport.ValidPin(fixture,fixturePin));
        using(var cert=new X509Certificate2()){
            Check(!Transport.ValidCertificate(cert,SslPolicyErrors.RemoteCertificateNameMismatch));
            Check(!Transport.ValidCertificate(cert,SslPolicyErrors.RemoteCertificateNotAvailable));
        }
        Check(Transport.Read(new MemoryStream(new byte[25]),25).Length==25);
        Denied(()=>Transport.Read(new MemoryStream(new byte[26]),25));
        Denied(()=>Transport.Read(null,25));
        Check(Transport.ParseToken(Encoding.UTF8.GetBytes("{\"nonce\":\""+nonce+"\"}"),"nonce")==nonce);
        Denied(()=>Transport.ParseToken(Encoding.UTF8.GetBytes("{\"session\":\"test\"}"),"session"));
        Check(Encoding.UTF8.GetString(Transport.Challenge(nonce))=="TokinAdmin/v1|"+nonce);
        Denied(()=>Transport.Challenge("oops"));
        Check(Transport.Summary(Encoding.UTF8.GetBytes("{\"build\":5,\"profileReady\":true,\"csrf\":\"sensitive\"}"))=="Authenticated. Build 5. Profile ready: True");
        Denied(()=>Transport.Summary(Encoding.UTF8.GetBytes("{\"build\":\"secret\",\"profileReady\":false}")));
    }
    private static Task<Reply> Fake(Request req) {
        string body;
        string mime="application/json";
        if(req.Url==Transport.Root) {
            mime="text/html";
            body=File.ReadAllText(Path.Combine(Base,@"..\..\ui\index.html"));
        } else if(req.Url==Transport.Root+"bundle.js") {
            mime="application/javascript";
            body=File.ReadAllText(Path.Combine(Base,@"..\..\ui\bundle.js"));
        } else if(req.Url==Transport.Root+"api/state") {
            loaded=true;
            string pending=posted ? "[{\"ticketId\":\""+nonce.Substring(0,32)+"\",\"name\":\"BT-A500-01\",\"ip\":\"10.20.4.0/22\",\"expires\":\""+expires+"\"}]" : "[]";
            body="{\"csrf\":\""+nonce+"\",\"requireCode\":true,\"user\":\"Fixture\",\"build\":4,\"profileReady\":true,\"devices\":[],\"events\":[],\"staged\":[],\"pending\":"+pending+",\"releases\":[]}";
        } else {
            posted=req.Url==Transport.Root+"api/issue" && req.Csrf==nonce && Encoding.UTF8.GetString(req.Body).Contains("BT-A500-01") && Encoding.UTF8.GetString(req.Body).Contains("adminCode");
            body="{\"ticketId\":\""+nonce.Substring(0,32)+"\",\"token\":\"TNG1"+nonce+"\",\"seconds\":300,\"expires\":\""+expires+"\"}";
        }
        return Task.FromResult(new Reply(200,mime+"; charset=utf-8",Encoding.UTF8.GetBytes(body),"default-src 'none'; img-src data:; style-src 'unsafe-inline'; script-src 'self'; connect-src 'self'; frame-ancestors 'none'"));
    }
    [STAThread] public static int Main() {
        try { return Run(); } catch(Exception e) { Console.Error.WriteLine(e.Message); return 1; }
    }
    private static int Run() {
        VerifyRoutes(); VerifySecurity();
        Environment.SetEnvironmentVariable("WEBVIEW2_USER_DATA_FOLDER",Path.Combine(Path.GetTempPath(),"TokinWebViewTests"));
        var form=new Dashboard(Fake){ShowInTaskbar=false,Opacity=0.0};
        var timer=new Timer { Interval=120 };
        var until=DateTime.UtcNow.AddSeconds(20);
        var web=form.Controls.OfType<Microsoft.Web.WebView2.WinForms.WebView2>().Single();
        bool clicked=false;
        timer.Tick+=async(s,e)=>{
            timer.Stop();
            if(loaded && !clicked)
                clicked=await web.ExecuteScriptAsync("(()=>{const b=document.querySelector('[data-action=activate]');if(!b)return false;b.click();document.querySelector('[data-action=generate]').click();const p=document.querySelector('dialog[open] input[type=password]');p.value='0000';p.closest('dialog').querySelector('button.primary').click();return true})()")=="true";
            if(posted) qr=await web.ExecuteScriptAsync("!!document.querySelector('dialog[open] #countdown')")=="true";
            if(!qr && DateTime.UtcNow>until){
                Console.Error.WriteLine("Offline fixture loaded={0}, clicked={1}, posted={2}",loaded,clicked,posted);
                Console.Error.WriteLine(await web.ExecuteScriptAsync("Array.from(document.querySelectorAll('dialog[open] h2,.errorText')).map(el=>el.textContent)"));
                form.Close();
            }
            else if(qr)form.Close();
            else timer.Start();
        };
        timer.Start();
        Application.Run(form);
        if(!loaded)Console.WriteLine(form.Controls.OfType<Label>().First().Text);
        Check(loaded);
        Check(posted);
        Check(qr);
        Console.WriteLine("PASS {0} checks including offline WebView2 GET + POST",count);
        return 0;
    }
}
