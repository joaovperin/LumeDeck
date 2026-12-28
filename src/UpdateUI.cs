using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace LumeDeck {
public partial class Deck {
    readonly DispatcherTimer poll=new DispatcherTimer{Interval=TimeSpan.FromHours(6)};
    bool checking,portable;
    Updates.Package pending;
    string updateMessage="Atualizações desativadas nesta compilação local.";
    public static bool CanRestart(bool busy,bool dialog,bool modified) {return !busy && !dialog && !modified;}
    bool Busy() {
        return !CanRestart(scanning||managing||blocked||exiting,Application.Current.Windows.Count>1 || !win.IsEnabled,
            File.GetLastWriteTimeUtc(configPath)!=lastWrite);
    }
    void ConfigureUpdates(string[] args) {
        portable=args.Contains("--portable");
        win.Title="LumeDeck  ·  "+Updates.Current;
        El<Button>("ConfigBtn").ToolTip="Configurações  ·  v"+Updates.Current;
#if RELEASE
        if(args.Length>=2 && args[0]=="--updated" && !blocked) {
            string token=args[1];
            using(var ready=Updates.Event(token,"started"))ready.Set();
            SetStatus("LumeDeck atualizado para "+Updates.Current);
            Task.Run(()=>{for(int i=0;i<8;i++)try {
                Thread.Sleep(800);File.Delete(Path.Combine(Updates.Folder,".lumedeck-"+token+".exe"));break;
            } catch(IOException){}catch(UnauthorizedAccessException){}});
        }
        poll.Tick+=(s,e)=>CheckUpdate();poll.Start();
        CheckUpdate();
#endif
    }
    async void CheckUpdate() {
        if(checking||exiting||test)return;
        checking=true;
        try {
            updateMessage="Procurando uma nova versão…";
            if(pending==null)pending=await Task.Run(()=>Updates.Download());
            if(pending==null){updateMessage="Nenhuma atualização aplicável. Verificação a cada 6 horas.";return;}
            updateMessage="Atualização "+pending.version+" disponível. Aguardando o app ficar livre.";
            while(!exiting && Busy())await Task.Delay(2500);
            if(exiting)return;
            string note="Atualizando para "+pending.version+". O LumeDeck será reaberto.";
            SetStatus(note);tray.ShowBalloonTip(4000,"LumeDeck",note,System.Windows.Forms.ToolTipIcon.Info);
            await Task.Delay(4500);
            while(!exiting && Busy())await Task.Delay(2500);
            if(exiting)return;
            if(Updates.StartHelper(pending,!win.IsVisible,portable)){poll.Stop();Quit();}
            else throw new IOException();
        } catch(Exception) {
            updateMessage="Atualização indisponível. Nova tentativa em até 6 horas.";
            if(pending!=null && !exiting)SetStatus(updateMessage);
        } finally {checking=false;}
    }
}
}
