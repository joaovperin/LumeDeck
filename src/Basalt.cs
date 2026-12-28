using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Net;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace LumeDeck {
public partial class Models {
    static readonly string Manager=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Basalt\Manager");

    static int ManagerPort() {
        try {
            var path=Path.Combine(Manager,"manager.json");
            if(!File.Exists(path) || !File.Exists(Path.Combine(Manager,"engine.key")))return 0;
            var settings=new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(File.ReadAllText(path));
            int port;
            return Int32.TryParse(Field(settings,"engine_port"),out port) && port>0 && port<=65535 ? port : 0;
        } catch(Exception) {return 0;}
    }

    // The Manager starts basalt.exe, which may run the HTTP listener through a Python venv.
    static bool BasaltListener(int port) {
        var endpoints=LoopbackListeners().Where(pair=>pair.Key==port).ToArray();
        if(endpoints.Length!=1)return false;
        int pid=endpoints[0].Value;
        string root=Path.Combine(Manager,"engines")+Path.DirectorySeparatorChar;
        for(int depth=0;pid>0 && depth<4;depth++) {
            using(var search=new ManagementObjectSearcher("SELECT ExecutablePath,ParentProcessId FROM Win32_Process WHERE ProcessId="+pid))
            using(var processes=search.Get()) {
                if(processes.Count!=1)return false;
                foreach(ManagementObject proc in processes)using(proc) {
                    var path=Convert.ToString(proc["ExecutablePath"]);
                    if(String.IsNullOrWhiteSpace(path))return false;
                    if(path.StartsWith(root,StringComparison.OrdinalIgnoreCase) &&
                       path.EndsWith(@"\bin\basalt.exe",StringComparison.OrdinalIgnoreCase))return true;
                    if(!Regex.IsMatch(Path.GetFileName(path),@"^python(?:\d+(?:\.\d+)?)?\.exe$",RegexOptions.IgnoreCase))return false;
                    pid=Convert.ToInt32(proc["ParentProcessId"]);
                }
            }
        }
        return false;
    }

    static Dictionary<string,object> BasaltRequest(int port,string path,object body) {
        if(path!=(body==null?"/v1/status":"/v1/unload") || port<=0 || port!=ManagerPort() || !BasaltListener(port))
            throw new IOException("Servidor local do Basalt não identificado.");
        string key=File.ReadAllText(Path.Combine(Manager,"engine.key")).Trim();
        if(String.IsNullOrEmpty(key) || key.Any(Char.IsControl))throw new IOException();
        try {return Send(port,path,body,key);}
        catch(WebException ex) {
            using(var response=ex.Response as HttpWebResponse) {
                if(response!=null && response.StatusCode==HttpStatusCode.Conflict)
                    throw new InvalidOperationException("fila ativa");
            }
            throw;
        }
    }

    List<Target> BasaltModels(int port) {
        var info=basalt(port,"/v1/status",null);
        if(Field(info,"service")!="basalt")throw new IOException();
        var activity=info["activity"] as Dictionary<string,object>;
        if(activity==null || Field(activity,"in_flight")!="0" || Object.Equals(info["loading"],true))
            throw new InvalidOperationException("fila ativa");
        var result=new List<Target>();
        foreach(Dictionary<string,object> row in (System.Collections.IEnumerable)info["models"]) {
            if(Field(row,"owned_by")!="basalt")continue;
            var status=row["status"] as Dictionary<string,object>;
            if(status==null || Field(status,"value")!="loaded" || !Object.Equals(row["asleep"],false))continue;
            string id=Field(row,"id");
            if(String.IsNullOrWhiteSpace(id) || id.Any(Char.IsControl))continue;
            result.Add(new Target{engine="Basalt",port=port,id=id,model=id});
        }
        return result;
    }
}
}
