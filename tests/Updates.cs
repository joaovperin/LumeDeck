using System;
using System.IO;
using System.Net;

namespace LumeDeck {
public partial class Deck {
    void TestUpdates() {
        Check(AppDomain.CurrentDomain.SetupInformation.TargetFrameworkName==".NETFramework,Version=v4.8" &&
            ServicePointManager.SecurityProtocol==SecurityProtocolType.SystemDefault,"Processo .NET 4.8 usa TLS do Windows");
        Check(Updates.CheckError(new ArgumentException("test","sslProtocolType")).Contains("TLS") &&
            Updates.CheckError(new WebException("test",WebExceptionStatus.SecureChannelFailure)).Contains("TLS") &&
            Updates.CheckError(new WebException("test",WebExceptionStatus.Timeout)).Contains("demorou"),
            "Diagnóstico de TLS e tempo limite");
        var version=new Version("1.0.9");
        var asset=new ReleaseFile{name=Updates.Asset,state="uploaded",digest="sha256:"+new string('1',64),size=99000};
        var r=new Channel{draft=false,prerelease=false,assets=new[]{asset}};
        Func<string,bool> select=v=>{
            r.tag_name="v"+v;
            asset.browser_download_url="https://github.com/"+Updates.Repo+"/releases/download/"+r.tag_name+"/"+Updates.Asset;
            return Updates.Choose(r,version)!=null;
        };
        Check(select("1.0.10")&&!select("1.0.9")&&!select("1.0.8")&&!select("1.2.0-beta"),"Ordem de versões");
        r.draft=true;Check(!select("1.0.10"),"Rascunho");r.draft=false;
        r.prerelease=true;Check(!select("2.1.0"),"Prévia");r.prerelease=false;
        asset.name="wrong";Check(!select("2.0.0"),"Artefato incorreto");asset.name=Updates.Asset;
        asset.digest=null;Check(!select("2.0.0"),"Digest ausente");
        var data=new byte[20000];asset.size=data.Length;asset.digest="sha256:"+Updates.Digest(data);
        Check(Updates.Matches(data,asset),"Integridade");data[5]=1;
        Check(!Updates.Matches(data,asset),"Hash divergente");
        Check(!Updates.Allowed(new Uri("https://github.com.example.org/"))&&!Updates.Allowed(new Uri("http://github.com")),"Origem inválida");
        Check(!CanRestart(true,false,false)&&!CanRestart(false,true,false)&&!CanRestart(false,false,true)&&CanRestart(false,false,false),"Adiar reinício");
        select("99.0.0");
        var metadata=System.Text.Encoding.UTF8.GetBytes(new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(r));
        int requests=0;
        Func<string,int,byte[]> fetch=(url,n)=>{
            requests++;
            if(url.EndsWith("/releases/latest"))return metadata;
            if(url==asset.browser_download_url)return data;
            throw new Exception("URL inesperada");
        };
        var offer=Updates.CheckLatest(fetch);
        Check(requests==1 && offer.tag_name=="v99.0.0","Verificação sem baixar executável");
        try {Updates.Download(offer,fetch);throw new Exception("Hash aceito");}
        catch(InvalidDataException){Check(requests==2,"Download explícito recusa arquivo adulterado");}
        Check(Updates.VerifyUpdateCheck("v99.0.0",fetch)==0 && requests==3 &&
            Updates.VerifyUpdateCheck("v98.0.0",fetch)==12 && requests==4,
            "Diagnóstico confere a tag sem baixar o executável");
        Check(Updates.VerifyUpdateCheck("v99.0.0",(url,n)=>{throw new WebException();})==14 &&
            Updates.VerifyUpdateCheck("v99.0.0",(url,n)=>System.Text.Encoding.UTF8.GetBytes("{\"tag_name\":\"v99.0.0\"}"))==13,
            "Diagnóstico recusa falha de rede e release sem artefato");
        try {Updates.CheckLatest((url,n)=>{throw new WebException();});throw new Exception("Rede");}
        catch(WebException){Check(true,"Falha de rede");}
        string path=Path.GetTempFileName();
        try {File.WriteAllText(path,"novo");File.WriteAllText(path+".bak","antigo");Updates.RestoreBackup(path,path+".bak");Check(File.ReadAllText(path)=="antigo","Reversão");}
        finally {File.Delete(path);File.Delete(path+".bak");}
    }
}
}
