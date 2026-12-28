using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Management;
using System.Diagnostics;
using System.Collections.Generic;
using System.Web.Script.Serialization;
using System.Text.RegularExpressions;

namespace LumeDeck {
public class Entry {
    public string name { get; set; }
    public string target { get; set; }
    public string arguments { get; set; }
    public string group { get; set; }
    public string folder { get; set; }

    public Entry() { group = "Aplicativo"; arguments = folder = ""; }
    public Entry(string title, string path, string type) : this() { name=title; target=path; group=type; }
    public string PathName { get { return Environment.ExpandEnvironmentVariables(target ?? ""); } }
    public bool Store { get { return Regex.IsMatch(target ?? "", @"^store:[\w.\-]+![\w.\-]+$"); } }
    public bool Web { get { Uri u; return Uri.TryCreate(target, UriKind.Absolute, out u) && (u.Scheme=="http" || u.Scheme=="https"); } }
    public string Problem(bool exists) {
        if (String.IsNullOrWhiteSpace(name) || String.IsNullOrWhiteSpace(target)) return "Informe nome e destino.";
        if (String.IsNullOrWhiteSpace(group)) group="Aplicativo";
        if (Web || Store) return String.IsNullOrEmpty(arguments) ? null : "Links e apps da Store não aceitam argumentos.";
        if (!Regex.IsMatch(PathName, @"^[a-zA-Z]:\\.+\.(exe|cmd|bat|lnk)$", RegexOptions.IgnoreCase))
            return "Escolha um arquivo local .exe, .lnk, .cmd, .bat ou um link http(s).";
        if (exists && !File.Exists(PathName)) return "Arquivo não encontrado. Confira o caminho.";
        if (!String.IsNullOrEmpty(folder) && exists && !Directory.Exists(Environment.ExpandEnvironmentVariables(folder)))
            return "A pasta de trabalho não existe.";
        return null;
    }
    public ProcessStartInfo StartInfo() {
        var issue=Problem(true);
        if(issue!=null) throw new ArgumentException(issue);
        var info=new ProcessStartInfo { UseShellExecute=true };
        if(Store) { info.FileName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"); info.Arguments=@"shell:AppsFolder\"+target.Substring(6); }
        else if(Web) info.FileName=target;
        else {
            info.FileName=PathName;
            info.Arguments=arguments ?? "";
            if(!String.IsNullOrWhiteSpace(folder)) info.WorkingDirectory=Environment.ExpandEnvironmentVariables(folder);
            else if(group=="Terminal") info.WorkingDirectory=Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            else info.WorkingDirectory=Path.GetDirectoryName(PathName);
        }
        return info;
    }
    public string AsJson() {
        return new JavaScriptSerializer().Serialize(new {name, target, group, arguments=arguments??"", folder=folder??""});
    }
}
public class Config {
    public List<Entry> apps {get;set;}
    public int ollamaPort {get;set;}
    public int comfyPort {get;set;}
    public int strataPort {get;set;}
    public Config() { apps=new List<Entry>(); ollamaPort=11434; comfyPort=8188; strataPort=0; }
    public static Config Read(string path) {
        string text=File.ReadAllText(path);
        var parser=new JavaScriptSerializer();
        var obj=parser.Deserialize<Dictionary<string,object>>(text);
        if (obj==null || !obj.ContainsKey("apps")) throw new FormatException("Falta a lista apps.");
        var value=parser.Deserialize<Config>(text);
        if(value.apps==null || value.ollamaPort<1 || value.ollamaPort>65535 || value.comfyPort<1 || value.comfyPort>65535 || value.strataPort<0 || value.strataPort>65535)
            throw new FormatException("Revise as portas e a lista de apps.");
        foreach(Entry e in value.apps) {
            if(e==null) throw new FormatException("Entrada vazia.");
            var issue=e.Problem(false);
            if(issue!=null) throw new FormatException(e.name+" · "+issue);
        }
        return value;
    }
    public string Json() {
        return "{\r\n  \"ollamaPort\": "+ollamaPort+",\r\n  \"comfyPort\": "+comfyPort+",\r\n  \"strataPort\": "+strataPort+",\r\n  \"apps\": [\r\n    "+
            String.Join(",\r\n    ", apps.Select(a=>a.AsJson()))+"\r\n  ]\r\n}\r\n";
    }
    public void Write(string path) {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            File.WriteAllText(tmp,Json(),new UTF8Encoding(false));
            if(File.Exists(path)) File.Replace(tmp,path,path+".bak"); else File.Move(tmp,path);
        } finally { if(File.Exists(tmp)) File.Delete(tmp); }
    }
    public bool Has(Entry candidate) {
        return apps.Any(a=>String.Equals(a.PathName,candidate.PathName,StringComparison.OrdinalIgnoreCase) &&
            (a.arguments??"")==(candidate.arguments??"") && (a.folder??"")==(candidate.folder??""));
    }
    public void Move(int from,int to) {var e=apps[from]; apps.RemoveAt(from); apps.Insert(to,e);}
}

public static class Detector {
    static readonly string[][] Catalog = {
        new[]{ "Orca","Agente",@"%LOCALAPPDATA%\Programs\orca\Orca.exe" },
        new[]{ "Ollama","Modelos",@"%LOCALAPPDATA%\Programs\Ollama\ollama app.exe" },
        new[]{ "ComfyUI","Imagem",@"%ProgramFiles%\Comfy Desktop\Comfy Desktop.exe",@"%LOCALAPPDATA%\Programs\ComfyUI\ComfyUI.exe" },
        new[]{ "Strata","Modelos",@"%LOCALAPPDATA%\Programs\Strata\strata-desktop.exe" },
        new[]{ "Basalt","Modelos",@"%LOCALAPPDATA%\BasaltDesktop\current\basalt-desktop.exe",@"%LOCALAPPDATA%\BasaltDesktop\Basalt.exe" },
        new[]{ "ChatGPT","Assistente",@"%LOCALAPPDATA%\Programs\ChatGPT\ChatGPT.exe" },
        new[]{ "Antigravity","Editor",@"%LOCALAPPDATA%\Programs\antigravity\Antigravity.exe" },
        new[]{ "OpenCode","Agente",@"%LOCALAPPDATA%\Programs\ai.opencode.desktop\opencode-desktop.exe" },
        new[]{ "Claude","Assistente",@"%LOCALAPPDATA%\AnthropicClaude\Claude.exe",@"%LOCALAPPDATA%\Programs\Claude\Claude.exe" },
        new[]{ "Codex","Agente",@"%LOCALAPPDATA%\Programs\Codex\Codex.exe" },
        new[]{ "LM Studio","Modelos",@"%LOCALAPPDATA%\Programs\LM Studio\LM Studio.exe" },
        new[]{ "Cursor","Editor",@"%LOCALAPPDATA%\Programs\cursor\Cursor.exe" },
        new[]{ "Windsurf","Editor",@"%LOCALAPPDATA%\Programs\Windsurf\Windsurf.exe" },
        new[]{ "Jan","Modelos",@"%LOCALAPPDATA%\Programs\jan\Jan.exe" },
        new[]{ "AnythingLLM","Assistente",@"%LOCALAPPDATA%\Programs\AnythingLLM\AnythingLLM.exe" },
        new[]{ "Claude Code","Terminal","claude.exe","claude.cmd",@"%USERPROFILE%\.local\bin\claude.exe" },
        new[]{ "Codex CLI","Terminal","codex.exe","codex.cmd" },
        new[]{ "OpenCode CLI","Terminal","opencode.exe","opencode.cmd" },
        new[]{ "Gemini CLI","Terminal","gemini.exe","gemini.cmd" },
        new[]{ "Aider","Terminal","aider.exe","aider.cmd" },
        new[]{ "Ollama CLI","Terminal","ollama.exe" }
    };
    public static List<Entry> Detect() {
        var result=new List<Entry>();
        var menu=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
        try {
            dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
            foreach(dynamic item in shell.NameSpace("shell:AppsFolder").Items()) {
                string title=item.Name, path=item.Path;
                if(String.IsNullOrWhiteSpace(title) || String.IsNullOrEmpty(path)) continue;
                if(path.Contains("!")) menu[title]="store:"+path;
                else if(File.Exists(path)) menu[title]=path;
            }
        } catch(Exception) { /* Machines without an interactive shell still have PATH. */ }
        var dirs=(Environment.GetEnvironmentVariable("PATH")??"").Split(';').Select(d=>d.Trim().Trim('"')).Where(d=>Regex.IsMatch(d,@"^[A-Za-z]:\\")).ToList();
        foreach(var kind in new[]{Environment.SpecialFolder.Programs,Environment.SpecialFolder.CommonPrograms}) {
            try {
                foreach(var file in Directory.EnumerateFiles(Environment.GetFolderPath(kind),"*.lnk",SearchOption.AllDirectories)) {
                    var title=Path.GetFileNameWithoutExtension(file);
                    if(!menu.ContainsKey(title)) menu[title]=file;
                }
            } catch(IOException) {} catch(UnauthorizedAccessException) {}
        }
        foreach(var spec in Catalog) {
            string found=null;
            foreach(var path in spec.Skip(2)) {
                var expanded=Environment.ExpandEnvironmentVariables(path);
                if(Path.IsPathRooted(expanded)) { if(File.Exists(expanded)) found=expanded; }
                else foreach(var d in dirs) {
                    try { string file=Path.Combine(d,path); if(File.Exists(file)) {found=file;break;} } catch(ArgumentException) {}
                }
                if(found!=null) break;
            }
            if(found==null) menu.TryGetValue(spec[0],out found);
            if(found==null && spec[0]=="ComfyUI") menu.TryGetValue("Comfy",out found);
            if(found==null && spec[0]=="Basalt") menu.TryGetValue("Basalt Desktop",out found);
            if(found==null || (spec[0]=="Ollama CLI" && result.Any(a=>a.name=="Ollama"))) continue;
            var e=new Entry(spec[0],found,spec[1]);
            if(spec[0]=="Ollama CLI") e.arguments="list";
            if(e.Problem(false)==null && !result.Any(a=>String.Equals(a.target,e.target,StringComparison.OrdinalIgnoreCase))) result.Add(e);
        }
        return result;
    }
}
}
