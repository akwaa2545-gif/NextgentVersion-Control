using System;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Windows.Forms;
using System.Drawing;

public static class PrivateLink {
    const string Prefix=Deployment.Origin+"/admin/#access=";
    static string DirectoryName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TokinNextGen");
    static string FileName=Path.Combine(DirectoryName,"share.v1");
    static string Hex(byte[] bytes){return BitConverter.ToString(bytes).Replace("-","");}
    public static string Read(){
        var bytes=ProtectedData.Unprotect(File.ReadAllBytes(FileName),null,DataProtectionScope.CurrentUser);
        if(bytes.Length!=32)throw new InvalidDataException();
        return Hex(bytes);
    }
    static void Generate(string output){
        Directory.CreateDirectory(DirectoryName);
        if(!File.Exists(FileName)){
            var bytes=new byte[32];
            using(var rng=RandomNumberGenerator.Create())rng.GetBytes(bytes);
            var cipher=ProtectedData.Protect(bytes,null,DataProtectionScope.CurrentUser);
            using(var file=new FileStream(FileName,FileMode.CreateNew,FileAccess.Write,FileShare.None))file.Write(cipher,0,cipher.Length);
        }
        using(var sha=SHA256.Create())
            File.WriteAllText(output,Hex(sha.ComputeHash(Encoding.ASCII.GetBytes(Read()))),Encoding.ASCII);
    }
    [STAThread] public static int Main(string[] args){
        try{
            if(Deployment.CertPin.Length!=64)throw new InvalidDataException();
            if(args.Length==2 && args[0]=="/prepare"){Generate(args[1]);return 0;}
            if(args.Length!=0)return 2;
            Application.EnableVisualStyles();
            var form=new Form{Text="TOKIN | Private dashboard link",Width=490,Height=225,StartPosition=FormStartPosition.CenterScreen,MaximizeBox=false,FormBorderStyle=FormBorderStyle.FixedDialog};
            form.Font=new Font("Segoe UI",10);
            var text=new Label{Text="Share only with approved administrators. The link grants dashboard access. Publishing and QR actions also require your admin code.",Left=20,Top=18,Width=439,Height=84};
            var copy=new Button{Text="Copy private link",Width=196,Height=38,Left=20,Top=112};
            var cancel=new Button{Text="Close",Width=100,Height=38,Left=226,Top=112};
            copy.Click+=(s,e)=>{
                try {Clipboard.SetText(Prefix+Read());copy.Text="Link copied";}
                catch(Exception){MessageBox.Show("Copy failed. Use the paired Windows profile and try again.");}
            };
            cancel.Click+=(s,e)=>form.Close();
            form.Controls.AddRange(new Control[]{text,copy,cancel});
            Application.Run(form);
            return 0;
        }catch(Exception){if(args.Length==0)MessageBox.Show("Unable to open the private link.");return 1;}
    }
}
