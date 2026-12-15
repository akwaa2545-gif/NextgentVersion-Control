using System;
using System.Text;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Drawing;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

internal sealed class Dashboard : Form {
    readonly WebView2 view=new WebView2{ Dock=DockStyle.Fill };
    readonly Label status=new Label{ Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleCenter,Text="Signing in to NextGen Admin..." };
    readonly Timer timeout=new Timer{Interval=30*60*1000};
    Func<Request,Task<Reply>> fetch;
    public Dashboard(Func<Request,Task<Reply>> source=null) {
        Text="TOKIN | NextGen Admin";
        ClientSize=new Size(1360,850);
        MinimumSize=new Size(700,540);
        StartPosition=FormStartPosition.CenterScreen;
        Controls.Add(view); Controls.Add(status);
        status.BringToFront();
        fetch=source;
        Shown+=Start;
        timeout.Tick+=(s,e)=>EndSession();
        FormClosed+=(s,e)=>{timeout.Dispose();fetch=null;};
    }
    private void Failed(string message) {
        if(IsDisposed)return;
        timeout.Stop();fetch=null;
        status.Text=message;
        status.Visible=true;
        status.BringToFront();
        view.Visible=false;
    }
    private void EndSession() { Failed("Session expired. Close and reopen NextGen Admin to sign in."); }
    private async void Start(object sender,EventArgs e) {
        try {
            if(fetch==null) {
                var transport=await Task.Run(()=>Transport.Login());
                fetch=transport.Fetch;
            }
            if(IsDisposed)return;
            timeout.Start();
            status.Text="Opening dashboard...";
            var profile=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TokinNextGen","AdminWebView");
            var env=await CoreWebView2Environment.CreateAsync(null,profile);
            if(IsDisposed)return;
            var options=env.CreateCoreWebView2ControllerOptions();
            options.IsInPrivateModeEnabled=true;
            await view.EnsureCoreWebView2Async(env,options);
            if(IsDisposed)return;
            Setup(view.CoreWebView2);
            view.CoreWebView2.Navigate(Transport.Root);
        } catch(Exception error) { Failed(Program.SafeError(error)+" Close and reopen NextGen Admin."); }
    }
    private void Setup(CoreWebView2 web) {
        web.Settings.AreDevToolsEnabled=false;
        web.Settings.AreDefaultContextMenusEnabled=false;
        web.Settings.AreHostObjectsAllowed=false;
        web.Settings.AreBrowserAcceleratorKeysEnabled=false;
        web.Settings.IsWebMessageEnabled=false;
        web.Settings.IsPasswordAutosaveEnabled=false;
        web.Settings.IsGeneralAutofillEnabled=false;
        web.Settings.AreDefaultScriptDialogsEnabled=false;
        web.NavigationStarting+=(s,e)=>{if(e.Uri!=Transport.Root)e.Cancel=true;};
        web.FrameNavigationStarting+=(s,e)=>{e.Cancel=true;};
        web.NewWindowRequested+=(s,e)=>{e.Handled=true;};
        web.DownloadStarting+=(s,e)=>{e.Cancel=true;};
        web.PermissionRequested+=(s,e)=>{e.State=CoreWebView2PermissionState.Deny;};
        web.ServerCertificateErrorDetected+=(s,e)=>{e.Action=CoreWebView2ServerCertificateErrorAction.Cancel;};
        web.NavigationCompleted+=(s,e)=>{
            if(fetch==null)return;
            if(e.IsSuccess && e.HttpStatusCode==200)status.Visible=false;
            else Failed("Cannot load the dashboard. Close and reopen NextGen Admin.");
        };
        web.AddWebResourceRequestedFilter("*",CoreWebView2WebResourceContext.All,CoreWebView2WebResourceRequestSourceKinds.All);
        web.WebResourceRequested+=Forward;
    }
    private static Request Parse(CoreWebView2WebResourceRequest request) {
        if(!Transport.Allowed(request.Uri,request.Method))throw new InvalidDataException();
        if(request.Method=="GET")return new Request(request.Uri);
        var headers=request.Headers;
        var csrf=headers.GetHeader("X-Tokin-CSRF");
        if(!Transport.Hex(csrf) || headers.GetHeader("Origin")!=Transport.Origin
            || headers.GetHeader("Content-Type").Split(';')[0]!="application/json")
            throw new InvalidDataException();
        using(var body=request.Content) return new Request(request.Uri,Transport.Read(body,4096),csrf);
    }
    private static CoreWebView2WebResourceResponse Render(CoreWebView2Environment env,Reply response) {
        string headers="Content-Type: "+response.Mime+"\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nReferrer-Policy: no-referrer\r\n";
        if(!String.IsNullOrEmpty(response.Policy)) headers+="Content-Security-Policy: "+response.Policy+"\r\n";
        return env.CreateWebResourceResponse(new MemoryStream(response.Body,false),response.Status,response.Status==200?"OK":"Error",headers);
    }
    private async void Forward(object sender,CoreWebView2WebResourceRequestedEventArgs e) {
        using(var pending=e.GetDeferral()){
            if(IsDisposed)return;
            var env=view.CoreWebView2.Environment;
            e.Response=env.CreateWebResourceResponse(null,403,"Blocked","Cache-Control: no-store");
            try {
                if(fetch==null)return;
                var response=await fetch(Parse(e.Request));
                if(IsDisposed || fetch==null)return;
                e.Response=Render(env,response);
                if(response.Status==401)EndSession();
            } catch(InvalidDataException){ /* The request retains the default denial. */ }
            catch(Exception error) {
                if(IsDisposed)return;
                var message=new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(new { error=Program.SafeError(error) });
                e.Response=Render(env,new Reply(503,"application/json",Encoding.UTF8.GetBytes(message),null));
            }
        }
    }
}

internal static class Program {
    [DllImport("user32.dll")] static extern bool SetProcessDPIAware();
    public static string SafeError(Exception error) {
        if(error is System.Security.Cryptography.CryptographicException)return "Windows signing key unavailable for this user.";
        if(error is System.Net.WebException)return "Cannot verify or reach the private server.";
        if(error is InvalidDataException)return "Sign-in failed or the server response was invalid.";
        return "Dashboard unavailable ("+error.GetType().Name+").";
    }
    [STAThread] public static int Main(string[] args) {
        System.Net.ServicePointManager.SecurityProtocol=System.Net.SecurityProtocolType.Tls12;
        if(args.Length!=0) {
            if(args.Length!=1 || args[0]!="/check")return 2;
            try {
                var response=Transport.Login().Fetch(new Request(Transport.Root+"api/state")).GetAwaiter().GetResult();
                response.RequireSuccess();
                Console.WriteLine(Transport.Summary(response.Body));
                return 0;
            }catch(Exception error){Console.WriteLine(SafeError(error));return 1;}
        }
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.Run(new Dashboard());
        return 0;
    }
}
