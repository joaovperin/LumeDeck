using System;
using System.Collections.Generic;
using System.Linq;
using System.Web.Script.Serialization;

namespace LumeDeck {
public partial class Deck {
    void TestBasalt() {
        var json=new JavaScriptSerializer();
        var config=new Config{strataPort=4141};
        bool active=false,loaded=true,conflict=false,stale=false,wrong=false,validPost=false;
        int posts=0;
        var client=new Models((port,path,body)=>{
            if(port!=18321)throw new System.IO.IOException();
            if(body!=null) {
                posts++;
                validPost=path=="/v1/unload" && json.Serialize(body)==@"{""model"":""qwen4""}";
                if(conflict)throw new InvalidOperationException("fila ativa");
                if(!stale && validPost)loaded=false;
                return new Dictionary<string,object>{{"status","unloaded"}};
            }
            if(path!="/v1/status")throw new Exception("Rota inesperada");
            var data=new {
                service=wrong?"outro":"basalt", loading=false,activity=new {in_flight=active?1:0},
                models=new[]{
                    new {id="qwen4",owned_by="basalt",asleep=false,status=new {value=loaded?"loaded":"unloaded"}},
                    new {id="sleep",owned_by="basalt",asleep=true,status=new {value="loaded"}},
                    new {id="pending",owned_by="basalt",asleep=false,status=new {value="loading"}},
                    new {id="other",owned_by="other",asleep=false,status=new {value="loaded"}}
                }
            };
            return json.Deserialize<Dictionary<string,object>>(json.Serialize(data));
        },()=>18321);
        var target=client.Inspect(config).models.Single();
        Check(posts==0 && target.engine=="Basalt" && target.id=="qwen4" && target.port==18321,"Basalt apenas modelos residentes");
        wrong=true;client.Release(target);wrong=false;
        Check(posts==0,"Basalt rejeita outro serviço");
        active=true;client.Release(target);
        Check(posts==0 && client.Inspect(config).status.Exists(s=>s.name=="Basalt" && s.state=="Ocupado"),"Basalt bloqueia solicitação em curso");
        active=false;conflict=true;
        Check(client.Release(target).Contains("Fila ativa") && posts==1 && loaded,"Basalt ocupado depois da revisão");
        conflict=false;stale=true;
        Check(client.Release(target).StartsWith("Ainda carregado") && posts==2,"Basalt reconfere o estado");
        stale=false;
        Check(client.Release(target)=="Modelo descarregado." && posts==3 && validPost,"Basalt descarrega apenas o alias escolhido");
        client.Release(target);
        Check(posts==3,"Basalt ignora modelo já descarregado");
    }
}
}
