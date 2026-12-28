using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Linq;
using System.Net;
using System.Text;
using System.IO;
using System.Management;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;

namespace LumeDeck {
public class Target {
    public string engine,model,id,backend;
    public int port;
    public bool Matches(Target other) {
        return engine==other.engine && port==other.port && id==other.id && backend==other.backend;
    }
}
public class ServiceCheck {
    public readonly string name,state;
    public ServiceCheck(string name,string state){this.name=name;this.state=state;}
    public override string ToString(){return name+" "+state;}
}
public class Scan {
    public List<Target> models=new List<Target>();
    public List<ServiceCheck> status=new List<ServiceCheck>();
}
public partial class Models {
    [DllImport("iphlpapi.dll")] static extern uint GetExtendedTcpTable(IntPtr table, ref int size,bool sort,int family,int type,uint reserved);
    public static IEnumerable<int> StrataPorts(int configured) {
        if(configured!=0) return new[]{configured};
        var ports=new List<int>();
        try {
            var pids=new HashSet<int>();
            using(var search=new ManagementObjectSearcher("SELECT ProcessId,ExecutablePath,CommandLine FROM Win32_Process WHERE Name='node.exe'"))
            using(var entries=search.Get()) foreach(ManagementObject item in entries) using(item) {
                if(Convert.ToString(item["ExecutablePath"]).EndsWith(@"\Strata\node\node.exe",StringComparison.OrdinalIgnoreCase)
                 && Convert.ToString(item["CommandLine"]).IndexOf(@"\host\server\index.mjs",StringComparison.OrdinalIgnoreCase)>=0)
                    pids.Add(Convert.ToInt32(item["ProcessId"]));
            }
            foreach(var listener in LoopbackListeners())
                if(pids.Contains(listener.Value)) ports.Add(listener.Key);
        } catch(Exception) {}
        return ports.Distinct();
    }
    // IPv4 TCP_TABLE_OWNER_PID_LISTENER, restricted to 127.0.0.1.
    static IEnumerable<KeyValuePair<int,int>> LoopbackListeners() {
        int size=0;
        GetExtendedTcpTable(IntPtr.Zero,ref size,false,2,3,0);
        if(size<4)yield break;
        var ptr=Marshal.AllocHGlobal(size);
        try {
            if(GetExtendedTcpTable(ptr,ref size,false,2,3,0)==0) {
                int count=Marshal.ReadInt32(ptr);
                for(int i=0;i<count && 4+(i+1)*24<=size;i++) {
                    int pos=4+i*24;
                    if(Marshal.ReadInt32(ptr,pos+4)==0x0100007f)
                        yield return new KeyValuePair<int,int>(256*Marshal.ReadByte(ptr,pos+8)+Marshal.ReadByte(ptr,pos+9),Marshal.ReadInt32(ptr,pos+20));
                }
            }
        } finally {Marshal.FreeHGlobal(ptr);}
    }
    public delegate Dictionary<string,object> Request(int port,string path,object body);
    readonly Request call;
    readonly Request basalt;
    readonly Func<int> basaltPort;
    public Models(Request transport=null) : this(transport,null) {}
    internal Models(Request transport,Func<int> mockBasaltPort) {
        call=transport??Local;
        basalt=transport??BasaltRequest;
        basaltPort=transport==null ? (Func<int>)ManagerPort : mockBasaltPort;
    }
    static Dictionary<string,object> Local(int port,string path,object body) {
        return Send(port,path,body,null);
    }
    static Dictionary<string,object> Send(int port,string path,object body,string key) {
        var parser=new JavaScriptSerializer {MaxJsonLength=16777216};
        var req=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:"+port+path);
        req.Proxy=null; req.AllowAutoRedirect=false; req.KeepAlive=false;
        req.Timeout=req.ReadWriteTimeout=body==null?2400:30000;
        if(key!=null)req.Headers[HttpRequestHeader.Authorization]="Bearer "+key;
        else req.Headers["x-strata-client"]="LumeDeck";
        if(body!=null) {
            byte[] content=Encoding.UTF8.GetBytes(parser.Serialize(body));
            req.Method="POST"; req.ContentType="application/json"; req.ContentLength=content.Length;
            using(var stream=req.GetRequestStream()) stream.Write(content,0,content.Length);
        }
        using(var response=(HttpWebResponse)req.GetResponse()) {
            if((int)response.StatusCode>=300) throw new IOException("Resposta inesperada");
            using(var reader=new StreamReader(response.GetResponseStream())) {
                var buffer=new char[8192];
                var data=new StringBuilder();
                int count;
                while((count=reader.Read(buffer,0,buffer.Length))>0) {
                    if(data.Length+count>parser.MaxJsonLength)throw new IOException("Resposta muito grande");
                    data.Append(buffer,0,count);
                }
                string json=data.ToString();
                if(body!=null && String.IsNullOrWhiteSpace(json))return new Dictionary<string,object>();
                if(path=="/engines/ps")return new Dictionary<string,object>{{"runners",parser.Deserialize<object[]>(json)}};
                return parser.Deserialize<Dictionary<string,object>>(json);
            }
        }
    }
    static string Field(Dictionary<string,object> d,string key) {return d.ContainsKey(key)?Convert.ToString(d[key]):"";}
    List<Target> List(string engine,int port) {
        if(engine=="Basalt")return BasaltModels(port);
        if(engine=="LM Studio")return StudioInstances(port);
        if(engine=="llama.cpp")return RouterModels(port);
        if(engine=="Docker Model Runner")return DockerModels(port);
        if(engine=="InvokeAI")return InvokeCache(port);
        var rows=new List<Target>();
        if(engine=="ComfyUI") {
            var q=call(port,"/queue",null);
            if(((System.Collections.ICollection)q["queue_running"]).Count!=0 || ((System.Collections.ICollection)q["queue_pending"]).Count!=0)
                throw new InvalidOperationException("fila ativa");
            if(!call(port,"/system_stats",null).ContainsKey("devices")) throw new IOException();
            rows.Add(new Target{engine=engine,port=port,model="Cache de modelos • fila vazia",id="cache"});
        } else if(engine=="Strata" || engine=="Ollama") {
            bool strata=engine=="Strata";
            var obj=call(port,strata?"/api/native":"/api/ps",null);
            foreach(Dictionary<string,object> row in (System.Collections.IEnumerable)obj[strata?"instances":"models"]) {
                string id=Field(row,strata?"id":"name");
                if(String.IsNullOrEmpty(id)) continue;
                if(strata && (Field(row,"status")!="ready" || !Regex.IsMatch(id,@"^[a-z0-9-]+$"))) continue;
                rows.Add(new Target {engine=engine,port=port,id=id,model=strata?Field(row,"label"):id});
            }
        }
        return rows;
    }
    void Probe(Scan scan,string engine,IEnumerable<int> ports) {
        foreach(int port in ports) try {
            var list=List(engine,port);
            scan.models.AddRange(list);
            scan.status.Add(new ServiceCheck(engine,list.Count==0?"Inativo":"Disponível"));return;
        } catch(InvalidOperationException ex) { if(ex.Message=="fila ativa") {scan.status.Add(new ServiceCheck(engine,"Ocupado")); return;} }
          catch(Exception) {}
        scan.status.Add(new ServiceCheck(engine,"Indisponível"));
    }
    public Scan Inspect(Config config) {
        var scan=new Scan();
        var ports=call==Local?ListeningPorts():null;
        Action<string,int> check=(engine,port)=>Probe(scan,engine,ports==null || ports.Contains(port)?new[]{port}:new int[0]);
        check("Ollama",config.ollamaPort);
        Probe(scan,"Strata",StrataPorts(config.strataPort));
        if(basaltPort!=null) {
            int port=basaltPort();
            if(port>0)Probe(scan,"Basalt",new[]{port});
            else scan.status.Add(new ServiceCheck("Basalt","Indisponível"));
        }
        check("ComfyUI",config.comfyPort);
        check("LM Studio",config.lmStudioPort);
        check("llama.cpp",config.llamaPort);
        check("Docker Model Runner",config.dockerModelPort);
        check("InvokeAI",config.invokePort);
        return scan;
    }
    public string Release(Target target) {
        try {
            if(!List(target.engine,target.port).Any(target.Matches)) return "Estado alterado. Atualize a lista.";
            switch(target.engine) {
                case "LM Studio":
                    if(Field(call(target.port,"/api/v1/models/unload",new {instance_id=target.id}),"instance_id")!=target.id)
                        return "O LM Studio não confirmou a instância.";
                    break;
                case "llama.cpp":
                    if(!Equals(call(target.port,"/models/unload?wait=1",new {model=target.id})["success"],true))
                        return "O router não confirmou o descarregamento.";
                    break;
                case "Docker Model Runner":
                    var result=call(target.port,"/engines/unload",new {models=new[]{target.id},backend=target.backend,all=false});
                    if(!Equals(result["unloaded_runners"],1))return "Confira a lista de modelos no Docker.";
                    break;
                case "InvokeAI": return ClearInvoke(target.port);
                case "Ollama": call(target.port,"/api/generate",new {model=target.id,keep_alive=0,stream=false});break;
                case "Strata": call(target.port,"/api/native/instances/"+target.id+"/unload",new {});break;
                case "Basalt":
                    var reply=basalt(target.port,"/v1/unload",new {model=target.id});
                    if(Field(reply,"status")=="busy")return "Basalt ocupado. Tente após a geração.";
                    if(Field(reply,"status")!="unloaded")return "Basalt não confirmou o descarregamento.";
                    break;
                case "ComfyUI": call(target.port,"/free",new {unload_models=true,free_memory=true});return "Limpeza solicitada ao ComfyUI.";
                default: return "Serviço desconhecido.";
            }
            if(List(target.engine,target.port).Any(target.Matches))return "Ainda carregado. Verifique o serviço.";
            return "Modelo descarregado.";
        } catch(InvalidOperationException ex) {if(ex.Message=="fila ativa")return "Fila ativa. Operação cancelada."; return "Serviço indisponível.";}
          catch(Exception) {return "Não foi possível confirmar. Confira o serviço e as tarefas ativas.";}
    }
}
}
