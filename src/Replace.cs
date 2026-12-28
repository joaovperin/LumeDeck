using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Reflection;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace LumeDeck {
public static partial class Updates {
    public static EventWaitHandle Event(string token,string label) {
        if(!Regex.IsMatch(token,@"\A[a-f0-9]{32}\z"))throw new ArgumentException();
        return new EventWaitHandle(false,EventResetMode.ManualReset,@"Local\LumeDeck."+label+"."+token);
    }
    static Process Run(string path,string args) {
        return Process.Start(new ProcessStartInfo(path,args){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)});
    }
    public static bool StartHelper(Package pkg,bool hidden,bool portable) {
        if(Digest(File.ReadAllBytes(pkg.helper))!=pkg.hash || !Valid(pkg.helper,pkg.version))return false;
        using(var prepared=Event(pkg.token,"prepared"))
        using(var proc=Run(pkg.helper,"--apply "+Process.GetCurrentProcess().Id+" "+pkg.token+" "+pkg.hash+
            (hidden?" --tray":"")+(portable?" --portable":""))) {
            return prepared.WaitOne(5000) && !proc.HasExited;
        }
    }
    public static void RestoreBackup(string target,string backup) {
        if(File.Exists(backup))File.Replace(backup,target,null);
    }
    public static int Apply(string[] args) {
        string target=null,backup=null,mode="";
        bool swapped=false,closed=false;
        Process child=null;
        try {
            string token=args[2], expected=args[3];
            if(Path.GetFileName(Self)!=".lumedeck-"+token+".exe" || Digest(File.ReadAllBytes(Self))!=expected)return 2;
            mode=(args.Contains("--tray")?" --tray":"")+(args.Contains("--portable")?" --portable":"");
            using(var parent=Process.GetProcessById(int.Parse(args[1]))) {
                target=parent.MainModule.FileName;
                if(!String.Equals(Path.GetDirectoryName(target),Folder,StringComparison.OrdinalIgnoreCase) ||
                    !String.Equals(Path.GetExtension(target),".exe",StringComparison.OrdinalIgnoreCase))return 3;
                var old=AssemblyName.GetAssemblyName(target);
                if(old.Name!="LumeDeck" || Version.Parse(old.Version.ToString(3))>=Current)return 4;
                backup=target+".bak";
                string fresh=Self+".incoming";
                File.Copy(Self,fresh,false);
                if(Digest(File.ReadAllBytes(fresh))!=expected || !Valid(fresh,Current))return 5;
                using(var ready=Event(token,"prepared"))ready.Set();
                if(!parent.WaitForExit(30000)){File.Delete(fresh);return 6;}
                closed=true;
                for(int i=0;;i++)try{File.Replace(fresh,target,backup);swapped=true;break;}
                    catch(IOException){if(i>=14)throw;Thread.Sleep(200);}
            }
            using(var started=Event(token,"started")) {
                child=Run(target,"--updated "+token+mode);
                for(int i=0;i<200;i++) {
                    if(started.WaitOne(150))return 0;
                    if(child.HasExited)break;
                }
                if(!child.HasExited)return 7;
            }
        } catch(Exception) { if(!closed)return 8; }
        try {
            if(child!=null && !child.HasExited)return 7;
            if(swapped)RestoreBackup(target,backup);
            File.WriteAllText(target+".failed","v"+Current);
            Run(target,mode.Trim());
        } catch(Exception) {return 9;}
        return 10;
    }
}
}
