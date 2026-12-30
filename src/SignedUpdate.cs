using System;
using System.IO;
using System.Net;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Security.Cryptography;
using System.Web.Script.Serialization;
using Microsoft.Win32;
namespace Flux {
sealed class ReleaseInfo {
    public string channel{get;set;}
    public string version{get;set;}
    public string hash{get;set;}
    public long size{get;set;}
    public int rollout{get;set;}
    public bool paused{get;set;}
    public long issued{get;set;}
}
static class SignedUpdate {
    const string Key="<RSAKeyValue><Modulus>4O2l4Sn7mlztZEL/rDTfkA2914zwj5W6VOdmrJQxinUPmIPk8/r9q50nbvT6JoB8QzSM2BxFJkH7Jt9M+Wfaly8p/5Npy2eBtu5EO8x/yEouOwE/VkeZ2AmoqQPkAbaHiGEjhpzU3yX4ZcxNQovr+IuI4a1aC3hY7egTdrB1S8x38D6reStvwzIxEDqQ+IVWE3O8nCt2PvfHu7jvh6vzGi6o6u5k4lZTssqlM59p6pwg84rfZFZqJN+VmeT3SBtSOM12PxJVL+07jOtW0zttkNIySzd2N9R+4CX2Bn5b/vjFLPqT9omX689nA9jifxyociUTI+vRAoO/tocpAp30BpkGpCVzDFC27nKyxLbraWZTzDl0Cc1H8wqriEP9Pia+FjVxtBMsdfGrkl6W4OXSdQCPe3kCsxpkZUCRsu5CPgadp5QAVR1+Mhb1GQMMtgEinjl9+NVORJhsapSzeKxowUT7If+GTIDzNE35hk2u0D9oiUfWjuYCmEjdhe7s1NiF</Modulus><Exponent>AQAB</Exponent></RSAKeyValue>";
    const string Repo="jie781104-ai/Flux";
    const string Reg=@"Software\Microsoft\Windows\CurrentVersion\Uninstall\FluxDesktop";
    internal static ReleaseInfo Verify(string json){
        var serializer=new JavaScriptSerializer{MaxJsonLength=8192};
        var row=serializer.Deserialize<System.Collections.Generic.Dictionary<string,string>>(json);
        byte[] bytes=Convert.FromBase64String(row["payload"]);
        using(var rsa=new RSACryptoServiceProvider(new CspParameters(24){Flags=CspProviderFlags.CreateEphemeralKey})){
            rsa.FromXmlString(Key);
            if(!rsa.VerifyData(bytes,"SHA256",Convert.FromBase64String(row["signature"])))throw new InvalidDataException();
        }
        var m=serializer.Deserialize<ReleaseInfo>(Encoding.UTF8.GetString(bytes));
        long now=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if(m==null||m.channel!=Repo||!Regex.IsMatch(m.version,@"\A\d{1,4}\.\d{1,4}\.\d{1,4}\z")||
           !Regex.IsMatch(m.hash,@"\A[A-F0-9]{64}\z")||m.size<100000||m.size>67108864||
           m.rollout<0||m.rollout>100||m.issued>now+86400||m.issued<now-15552000)throw new InvalidDataException();
        return m;
    }
    internal static bool Offer(ReleaseInfo m,int bucket,string current){
        return !m.paused&&bucket>=0&&bucket<m.rollout&&new Version(m.version)>new Version(current);
    }
    public static bool Installed(){
        using(var k=Registry.CurrentUser.OpenSubKey(Reg))return !Session.Admin&&k!=null&&
            String.Equals(k.GetValue("DisplayIcon") as string,typeof(SignedUpdate).Assembly.Location,StringComparison.OrdinalIgnoreCase);
    }
    static HttpWebResponse Fetch(string url){
        if((int)ServicePointManager.SecurityProtocol!=0)ServicePointManager.SecurityProtocol|=SecurityProtocolType.Tls12;
        for(int i=0;i<4;i++){
            var uri=new Uri(url);
            if(uri.Scheme!="https"||!uri.IsDefaultPort||uri.UserInfo!=""||
              (uri.Host!="github.com"&&uri.Host!="raw.githubusercontent.com"&&uri.Host!="release-assets.githubusercontent.com"&&uri.Host!="objects.githubusercontent.com"))throw new InvalidDataException();
            var r=(HttpWebRequest)WebRequest.Create(uri);
            r.UserAgent="Flux/"+Updater.CurrentVersion;r.Timeout=r.ReadWriteTimeout=12000;
            r.AllowAutoRedirect=false;r.CachePolicy=new System.Net.Cache.RequestCachePolicy(System.Net.Cache.RequestCacheLevel.NoCacheNoStore);
            var resp=(HttpWebResponse)r.GetResponse();
            if(resp.StatusCode==HttpStatusCode.OK)return resp;
            using(resp){url=new Uri(uri,resp.Headers["Location"]).AbsoluteUri;}
        }
        throw new IOException();
    }
    public static ReleaseInfo Check(){
        if(Updater.GetRepo()!=Repo)throw new InvalidOperationException();
        ReleaseInfo m;
        using(var r=Fetch("https://raw.githubusercontent.com/"+Repo+"/main/docs/stable.json"))
        using(var reader=new StreamReader(r.GetResponseStream())){
            char[] buf=new char[8193];int count=reader.ReadBlock(buf,0,buf.Length);
            if(count>=buf.Length)throw new InvalidDataException();
            m=Verify(new string(buf,0,count));
        }
        using(var k=Registry.CurrentUser.CreateSubKey(@"Software\FluxDesktop\Updates")){
            if(m.issued<Convert.ToInt64(k.GetValue("LastManifest",0)))throw new InvalidDataException();
            k.SetValue("LastManifest",m.issued,RegistryValueKind.QWord);
            int bucket=Convert.ToInt32(k.GetValue("Group",-1));
            if(bucket<0||bucket>=100){bucket=new Random(Guid.NewGuid().GetHashCode()).Next(100);k.SetValue("Group",bucket);}
            return Offer(m,bucket,Updater.CurrentVersion)?m:null;
        }
    }
    public static void Validate(Stream input,ReleaseInfo m){
        using(var sha=SHA256.Create())
            if(input.Length!=m.size||BitConverter.ToString(sha.ComputeHash(input)).Replace("-","")!=m.hash)throw new InvalidDataException();
    }
    public static string Download(ReleaseInfo m,Action<int> progress,Func<bool> cancel){
        string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"FluxDesktop","Updates",Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string file=Path.Combine(folder,"Flux-Setup.exe");
        using(var r=Fetch("https://github.com/"+Repo+"/releases/download/v"+m.version+"/Flux-Setup.exe"))
        using(var input=r.GetResponseStream())
        using(var stream=new FileStream(file,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
            byte[] block=new byte[65536];int n,last=-1;
            while((n=input.Read(block,0,block.Length))>0){
                if(cancel())throw new OperationCanceledException();
                if(stream.Position+n>m.size)throw new InvalidDataException();
                stream.Write(block,0,n);
                int pct=(int)(stream.Position*100/m.size);
                if(pct/5!=last){last=pct/5;progress(pct);}
            }
            stream.Position=0;Validate(stream,m);
        }
        var fresh=Check();
        if(fresh==null||fresh.hash!=m.hash||fresh.version!=m.version)throw new InvalidDataException();
        return file;
    }
}
}
