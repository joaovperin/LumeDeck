using System;
using System.IO;
using System.Reflection;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Diagnostics;
using System.Linq;

namespace LumeDeck {
public class ReleaseFile {
    public string name,digest,browser_download_url,state;
    public long size;
}
public class Channel {
    public string tag_name;
    public bool? draft,prerelease;
    public ReleaseFile[] assets;
}
public static partial class Updates {
    public const string Repo="joaovperin/LumeDeck", Asset="LumeDeck-windows-x64.exe";
    public static readonly string Self=Assembly.GetExecutingAssembly().Location;
    public static readonly string Folder=Path.GetDirectoryName(Self);
    public static readonly Version Current=Version.Parse(Assembly.GetExecutingAssembly().GetName().Version.ToString(3));
    public static string Digest(byte[] bytes) {
        using(var sha=SHA256.Create())return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").ToLowerInvariant();
    }
    public static bool Allowed(Uri u) {
        return u.Scheme=="https" && u.IsDefaultPort && String.IsNullOrEmpty(u.UserInfo)
            && new[]{"api.github.com","github.com","release-assets.githubusercontent.com","objects.githubusercontent.com"}.Contains(u.Host);
    }
    static byte[] Fetch(string url,int limit) {
        // The entry assembly targets .NET Framework 4.8. Windows selects TLS.
        var uri=new Uri(url);var time=Stopwatch.StartNew();
        for(int i=0;i<4;i++) {
            if(!Allowed(uri) || time.ElapsedMilliseconds>30000)throw new IOException();
            var req=(HttpWebRequest)WebRequest.Create(uri);
            req.UserAgent="LumeDeck/"+Current;req.AllowAutoRedirect=false;
            req.Timeout=15000;req.ReadWriteTimeout=10000;
            using(var res=(HttpWebResponse)req.GetResponse()) {
                int code=(int)res.StatusCode;
                if(code>=300 && code<400 && uri.Host!="api.github.com") {
                    uri=new Uri(uri,res.Headers["Location"]);continue;
                }
                if(code!=200 || res.ContentLength>limit)throw new IOException();
                using(var src=res.GetResponseStream())using(var dst=new MemoryStream()){
                    var buf=new byte[32768];int n;
                    while((n=src.Read(buf,0,buf.Length))>0) {
                        if(dst.Length+n>limit || time.ElapsedMilliseconds>35000)throw new IOException();
                        dst.Write(buf,0,n);
                    }
                    return dst.ToArray();
                }
            }
        }
        throw new IOException();
    }
    public static ReleaseFile Choose(Channel r,Version current) {
        Version v;
        if(r==null || r.draft!=false || r.prerelease!=false || r.assets==null ||
            !Regex.IsMatch(r.tag_name??"",@"^v(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$") ||
            !Version.TryParse(r.tag_name.Substring(1),out v) || v<=current)return null;
        string expected="https://github.com/"+Repo+"/releases/download/"+r.tag_name+"/"+Asset;
        return r.assets.SingleOrDefault(a=>a.name==Asset && a.state=="uploaded" && a.size>=16384 && a.size<=16777216 &&
            a.browser_download_url==expected && Regex.IsMatch(a.digest??"","^sha256:[a-f0-9]{64}$"));
    }
    public static bool Matches(byte[] raw,ReleaseFile asset) {
        return raw.LongLength==asset.size && "sha256:"+Digest(raw)==asset.digest;
    }
    public static bool Valid(string path,Version version) {
        var a=AssemblyName.GetAssemblyName(path);
        return a.Name=="LumeDeck" && a.ProcessorArchitecture==ProcessorArchitecture.Amd64 &&
            a.Version.ToString(3)==version.ToString(3) && a.Version.Revision==0;
    }
    public class Package {public string helper,token,hash;public Version version;}
    static Channel ReadLatest(Func<string,int,byte[]> fetch) {
        if(fetch==null)fetch=Fetch;
        var raw=fetch("https://api.github.com/repos/"+Repo+"/releases/latest",1024*1024);
        var r=new JavaScriptSerializer().Deserialize<Channel>(Encoding.UTF8.GetString(raw));
        if(r==null || String.IsNullOrEmpty(r.tag_name))throw new InvalidDataException();
        return r;
    }
    public static Channel CheckLatest(Func<string,int,byte[]> fetch=null) {
        var r=ReadLatest(fetch);
        if(Choose(r,Current)==null || (File.Exists(Self+".failed") && File.ReadAllText(Self+".failed")==r.tag_name))return null;
        return r;
    }
    // Run in the release process before single-instance handling. Metadata only.
    internal static int VerifyUpdateCheck(string expectedTag,Func<string,int,byte[]> fetch=null) {
        if(AppDomain.CurrentDomain.SetupInformation.TargetFrameworkName!=".NETFramework,Version=v4.8")return 11;
        try {
            var r=ReadLatest(fetch);
            if(r.tag_name!=expectedTag)return 12;
            return Choose(r,new Version(0,0,0))!=null?0:13;
        } catch(Exception) {return 14;}
    }
    internal static string CheckError(Exception error) {
        var web=error as WebException;
        if(web!=null) {
            var response=web.Response as HttpWebResponse;
            if(response!=null) {
                using(response) {
                    if((int)response.StatusCode==429 || response.Headers["X-RateLimit-Remaining"]=="0")
                        return "Limite de consultas do GitHub atingido. Tente novamente mais tarde.";
                    return "O GitHub respondeu com HTTP "+(int)response.StatusCode+". Tente novamente mais tarde.";
                }
            }
            if(web.Status==WebExceptionStatus.Timeout)return "O GitHub demorou para responder. Tente novamente.";
            if(web.Status==WebExceptionStatus.SecureChannelFailure || web.Status==WebExceptionStatus.TrustFailure)
                return "Falha na conexão segura (TLS) com o GitHub. Confira a data e os certificados do Windows.";
            return "Não foi possível acessar o GitHub. Confira a conexão e tente novamente.";
        }
        var argument=error.GetBaseException() as ArgumentException;
        if(argument!=null && argument.ParamName=="sslProtocolType")
            return "Falha de configuração TLS do aplicativo. Baixe a versão mais recente pelo GitHub Releases.";
        if(error is InvalidDataException)return "O GitHub retornou dados de versão inválidos.";
        return "Não foi possível verificar a atualização. Tente novamente.";
    }
    public static Package Download(Channel r,Func<string,int,byte[]> fetch=null) {
        var file=Choose(r,Current);
        if(file==null)throw new InvalidDataException();
        if(fetch==null)fetch=Fetch;
        var exe=fetch(file.browser_download_url,(int)file.size);
        if(!Matches(exe,file))throw new InvalidDataException();
        var p=new Package {token=Guid.NewGuid().ToString("N"),hash=file.digest.Substring(7),version=Version.Parse(r.tag_name.Substring(1))};
        p.helper=Path.Combine(Folder,".lumedeck-"+p.token+".exe");
        var output=new FileStream(p.helper,FileMode.CreateNew,FileAccess.Write,FileShare.None);
        try {
            using(output)output.Write(exe,0,exe.Length);
            if(!Valid(p.helper,p.version))throw new InvalidDataException();
        } catch {File.Delete(p.helper);throw;}
        return p;
    }
}
}
