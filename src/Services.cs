using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using Json=System.Collections.Generic.Dictionary<string,object>;

namespace LumeDeck {
public partial class Models {
    // Avoid waiting for Windows to time out connections to inactive services.
    internal static HashSet<int> ListeningPorts() {
        try {
            return new HashSet<int>(IPGlobalProperties.GetIPGlobalProperties()
                .GetActiveTcpListeners().Select(addr=>addr.Port));
        } catch(Exception) {return null;}
    }

    static string Identifier(Json row,string field) {
        string value=row[field] as string;
        if(String.IsNullOrWhiteSpace(value) || value.Any(Char.IsControl))throw new IOException();
        return value;
    }

    internal static bool LocalApp(string name,int port) {
        try {
            if(name=="llama.cpp") {
                var props=Local(port,"/props",null);
                return Field(props,"role")=="router" || (props.ContainsKey("model_path") && props.ContainsKey("build_info") &&
                    props.ContainsKey("model_alias") && props.ContainsKey("default_generation_settings") && props.ContainsKey("endpoint_slots"));
            }
            if(name=="Open WebUI") {
                var config=Local(port,"/api/config",null);
                var features=config["features"] as Json;
                return Field(config,"name").IndexOf("Open WebUI",StringComparison.OrdinalIgnoreCase)>=0 &&
                    config.ContainsKey("version") && features!=null && features.ContainsKey("enable_login_form");
            }
            if(name=="InvokeAI") {
                var info=Local(port,"/api/v1/app/version",null);
                return info.ContainsKey("version") && InvokeQueue(Local,port)!=null;
            }
        } catch(Exception) {}
        return false;
    }

    List<Target> StudioInstances(int port) {
        var result=new List<Target>();
        foreach(Json model in (IEnumerable)call(port,"/api/v1/models",null)["models"]) {
            string key=Identifier(model,"key");
            foreach(Json instance in (IEnumerable)model["loaded_instances"]) {
                string id=Identifier(instance,"id");
                result.Add(new Target{engine="LM Studio",port=port,id=id,model=id==key?id:key+" · "+id});
            }
        }
        return result;
    }

    List<Target> RouterModels(int port) {
        if(Field(call(port,"/props",null),"role")!="router")throw new IOException();
        var result=new List<Target>();
        foreach(Json row in (IEnumerable)call(port,"/models",null)["data"]) {
            // The same unload route can pause a download. Only offer loaded weights.
            var status=row["status"] as Json;
            if(status==null || Field(status,"value")!="loaded")continue;
            string id=Identifier(row,"id");
            result.Add(new Target{engine="llama.cpp",port=port,id=id,model=id});
        }
        return result;
    }

    List<Target> DockerModels(int port) {
        var result=new List<Target>();
        var runners=call(port,"/engines/ps",null)["runners"] as object[];
        if(runners==null)throw new IOException();
        foreach(Json row in runners) {
            string id=Identifier(row,"model_name"), backend=Identifier(row,"backend_name");
            if((row.ContainsKey("in_use") && !Equals(row["in_use"],false)) ||
               (row.ContainsKey("loading") && !Equals(row["loading"],false)))
                throw new InvalidOperationException("fila ativa");
            result.Add(new Target{engine="Docker Model Runner",port=port,id=id,backend=backend,model=id+" · "+backend});
        }
        return result.GroupBy(t=>new {t.id,t.backend}).Select(group=>group.First()).ToList();
    }

    static Json InvokeQueue(Request request,int port) {
        var state=request(port,"/api/v1/queue/default/status",null);
        var queue=state["queue"] as Json;
        if(queue==null || !(queue["pending"] is int) || !(queue["in_progress"] is int))throw new IOException();
        return queue;
    }

    List<Target> InvokeCache(int port) {
        var result=new List<Target>();
        var stats=call(port,"/api/v2/models/stats",null);
        var queue=InvokeQueue(call,port);
        if((int)queue["pending"]!=0 || (int)queue["in_progress"]!=0)
            throw new InvalidOperationException("fila ativa");
        if(stats!=null && (int)stats["in_cache"]>0)
            result.Add(new Target{engine="InvokeAI",port=port,id="cache",model="Cache de modelos fora de uso (RAM e VRAM)"});
        return result;
    }

    string ClearInvoke(int port) {
        var response=call(port,"/api/v2/models/empty_model_cache",new {});
        int count=(int)response["models_cleared"];
        string report="Modelos removidos do cache: "+count+".";
        if(Equals(response["vram_release_refused"],true))return report+" A GPU manteve a VRAM reservada.";
        if(!Equals(response["vram_release_refused"],false))throw new IOException();
        return report;
    }
}
}
