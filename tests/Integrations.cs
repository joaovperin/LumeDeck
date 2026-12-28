using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Json=System.Collections.Generic.Dictionary<string,object>;

namespace LumeDeck {
public partial class Models {
    internal static bool ReadDockerFixture(int port) {
        var rows=new Models().DockerModels(port);
        return rows.Count==1 && rows[0].backend=="llama.cpp" && rows[0].id=="ai/test";
    }
}
public partial class Deck {
    static bool CheckLocalResponse(string path,string json,Func<int,bool> check) {
        var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        try {
            int port=((IPEndPoint)listener.LocalEndpoint).Port;
            var server=Task.Run(()=>{
                using(var client=listener.AcceptTcpClient()) {
                    client.ReceiveTimeout=client.SendTimeout=3000;
                    using(var stream=client.GetStream()) {
                        var reader=new StreamReader(stream);
                        string request=reader.ReadLine();
                        while(!String.IsNullOrEmpty(reader.ReadLine())){}
                        byte[] bytes=Encoding.UTF8.GetBytes(json);
                        var header=Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: "+
                            bytes.Length+"\r\nConnection: close\r\n\r\n");
                        stream.Write(header,0,header.Length);
                        stream.Write(bytes,0,bytes.Length);
                        return request=="GET "+path+" HTTP/1.1";
                    }
                }
            });
            bool valid=check(port);
            return server.Wait(4000) && server.Result && valid;
        } finally {listener.Stop();}
    }
    void TestCatalog(string file) {
        File.WriteAllText(file,"{\"apps\":[]}");
        var settings=Config.Read(file);
        Check(settings.lmStudioPort==1234 && settings.llamaPort==8080 && settings.dockerModelPort==12434 &&
            settings.invokePort==9090 && settings.openWebUIPort==3000,"Novas portas em perfis antigos");
        settings.lmStudioPort=1235;settings.llamaPort=8091;settings.openWebUIPort=3040;
        settings.dockerModelPort=12435;settings.invokePort=9091;
        settings.Write(file);
        Check(Config.Read(file).Json()==settings.Json(),"Portas personalizadas");
        settings.invokePort=65536;settings.Write(file);
        try {Config.Read(file);throw new Exception("Porta inválida aceita");}catch(FormatException){}
        settings.invokePort=9091;
        var menu=new Dictionary<string,string>{
            {"GPT4All Chat",@"C:\Apps\GPT4All.lnk"},{"Invoke Community Edition",@"C:\Apps\Invoke.lnk"}
        };
        var running=new Dictionary<string,string>{{"StabilityMatrix",@"D:\Tools\StabilityMatrix.exe"}};
        var dirs=new List<string>{@"C:\Tools"};
        var exe=new[]{"LM Studio.exe","llama-server.exe","open-webui.exe","Cherry Studio.exe","copilot.cmd"};
        Func<string,bool> files=f=>exe.Any(e=>f==Path.Combine(dirs[0],e)) ||
            f.EndsWith(@"\Docker\Docker\Docker Desktop.exe") || f.EndsWith(@"\resources\cli-plugins\docker-model.exe");
        var detected=Detector.FindApps(settings,menu,dirs,running,files,(name,port)=>false);
        var expected=new[]{"LM Studio","llama.cpp","Docker Model Runner","GPT4All","Stability Matrix",
            "Cherry Studio","Open WebUI","InvokeAI","GitHub Copilot CLI"};
        Check(detected.Count==9 && expected.All(name=>detected.Count(e=>e.name==name)==1),"Nove atalhos via arquivos, menu, PATH e processos");
        Check(detected.Single(e=>e.name=="Open WebUI").arguments=="serve --host 127.0.0.1 --port 3040" &&
            detected.Single(e=>e.name=="llama.cpp").arguments=="--host 127.0.0.1 --port 8091","Servidores restritos ao loopback");
        var urls=Detector.FindApps(settings,menu,dirs,running,f=>f.EndsWith("Docker Desktop.exe"),(name,port)=>true);
        Check(urls.Count(e=>e.Web)==3 && urls.Any(e=>e.target=="http://127.0.0.1:9091/") &&
            !urls.Any(e=>e.name=="Docker Model Runner"),"Interfaces locais e Docker Desktop sem plugin");
        var native=Detector.FindApps(new Config(),menu,dirs,running,files,(name,port)=>name=="Open WebUI" && port==8080);
        Check(native.Single(e=>e.Web).target=="http://127.0.0.1:8080/","Open WebUI na porta nativa");
    }

    void TestServices() {
        Check(CheckLocalResponse("/engines/ps","[{\"model_name\":\"ai/test\",\"backend_name\":\"llama.cpp\"}]",
            Models.ReadDockerFixture),"HTTP local lê a lista do Docker com flags opcionais");
        Check(CheckLocalResponse("/api/config","{\"name\":\"Open WebUI\",\"version\":\"1\",\"features\":{\"enable_login_form\":true}}",
            port=>Models.LocalApp("Open WebUI",port)),"HTTP local identifica Open WebUI");
        Check(CheckLocalResponse("/props","{\"models\":[]}",port=>!Models.LocalApp("llama.cpp",port)),
            "HTTP local ignora serviço desconhecido");
        var parser=new JavaScriptSerializer();
        Func<object,Json> json=value=>parser.Deserialize<Json>(parser.Serialize(value));
        var settings=new Config{strataPort=4040};
        var posts=new List<string>();
        bool router=true,busy=false,loading=false,pending=false,refused=true,download=false;
        bool dockerDone=false,routerDone=false,studioDone=false,cacheDone=false;
        var service=new Models((port,path,body)=>{
            if(body!=null)posts.Add(port+" "+path+" "+parser.Serialize(body));
            switch(path) {
                case "/api/v1/models":
                    var ids=studioDone?new[]{"one"}:new[]{"one","two"};
                    return json(new {models=new object[]{
                        new {key="model",loaded_instances=ids.Select(id=>new {id}).ToArray()},
                        new {key="offline",loaded_instances=new object[0]}}});
                case "/api/v1/models/unload":
                    studioDone=true;return json(new {instance_id="two"});
                case "/props":return json(new {role=router?"router":"model"});
                case "/models":
                    return json(new {data=new[]{
                        new {id="model.gguf",status=new {value=routerDone?"unloaded":download?"downloading":"loaded"}},
                        new {id="other.gguf",status=new {value="loading"}}}});
                case "/models/unload?wait=1":routerDone=true;return json(new {success=true});
                case "/engines/ps":
                    var backends=dockerDone?new[]{"other"}:new[]{"other","llama.cpp"};
                    return new Json{{"runners",backends.Select(backend=>json(new {
                        model_name="ai/test",backend_name=backend,in_use=busy,loading})).ToArray()}};
                case "/engines/unload":dockerDone=true;return json(new {unloaded_runners=1});
                case "/api/v1/queue/default/status":return json(new {queue=new {pending=pending?1:0,in_progress=busy?1:0}});
                case "/api/v2/models/stats":return cacheDone?null:json(new {in_cache=3});
                case "/api/v2/models/empty_model_cache":
                    cacheDone=!refused;return json(new {models_cleared=2,vram_release_refused=refused});
                default:throw new IOException();
            }
        });
        var targets=service.Inspect(settings).models;
        Check(posts.Count==0 && targets.Count==6,"Consulta sem mutações, apenas modelos carregados");
        var studio=targets.Single(t=>t.id=="two");
        var llama=targets.Single(t=>t.engine=="llama.cpp");
        var docker=targets.Single(t=>t.backend=="llama.cpp");
        var invoke=targets.Single(t=>t.engine=="InvokeAI");
        router=false;service.Release(llama);router=true;
        download=true;service.Release(llama);download=false;
        busy=true;service.Release(docker);service.Release(invoke);busy=false;
        loading=true;service.Release(docker);loading=false;
        pending=true;service.Release(invoke);pending=false;
        Check(posts.Count==0,"Revalidação de modo, download, carga e filas antes do envio");
        Check(service.Release(studio)=="Modelo descarregado." && posts.Last()=="1234 /api/v1/models/unload {\"instance_id\":\"two\"}",
            "LM Studio libera apenas a instância selecionada");
        Check(service.Release(llama)=="Modelo descarregado." && posts.Last()=="8080 /models/unload?wait=1 {\"model\":\"model.gguf\"}",
            "llama.cpp aguarda o router");
        Check(service.Release(docker)=="Modelo descarregado." &&
            posts.Last()=="12434 /engines/unload {\"models\":[\"ai/test\"],\"backend\":\"llama.cpp\",\"all\":false}",
            "Docker usa o backend selecionado e preserva os demais");
        Check(service.Release(invoke).Contains("reservada"),"InvokeAI reporta recusa da GPU");
        refused=false;
        Check(service.Release(invoke).Contains("cache: 2") && posts.Last()=="9090 /api/v2/models/empty_model_cache {}",
            "InvokeAI reporta apenas modelos removidos");
        foreach(var target in new[]{studio,llama,docker,invoke})service.Release(target);
        Check(posts.Count==5 && service.Inspect(settings).models.Count==2,"Seleções antigas não repetem a ação");
    }
}
}
