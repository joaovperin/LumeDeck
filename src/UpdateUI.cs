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
    Channel available;
    string notified;
    event Action updateChanged=delegate{};
    bool updatesEnabled=false;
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
        updatesEnabled=true;
        poll.Tick+=(s,e)=>CheckUpdate();poll.Start();
        CheckUpdate();
#endif
    }
    async void CheckUpdate() {
        if(!updatesEnabled||checking||exiting||test)return;
        checking=true;
        try {
            updateMessage="Procurando uma nova versão…";
            updateChanged();
            available=await Task.Run(()=>Updates.CheckLatest());
            if(exiting)return;
            TrayMenu();
            if(available==null){updateMessage="Nenhuma atualização aplicável. Verificação a cada 6 horas.";return;}
            updateMessage="Versão "+available.tag_name+" disponível. Você escolhe quando baixar e reiniciar.";
            if(notified!=available.tag_name) {
                notified=available.tag_name;
                SetStatus("Versão "+notified+" disponível em Configurações.");
                tray.ShowBalloonTip(5000,"LumeDeck "+notified,"Abra Configurações para atualizar quando quiser.",System.Windows.Forms.ToolTipIcon.Info);
            }
        } catch(Exception) {
            updateMessage="Não foi possível consultar o GitHub. Tente novamente.";
            if(available!=null)updateMessage+=" Última versão encontrada: "+available.tag_name+".";
        } finally {checking=false;updateChanged();}
    }
    async void InstallUpdate() {
        if(!updatesEnabled||checking||exiting||test||available==null)return;
        if(Busy()){Info("Atualização adiada","Termine as operações e confira o JSON antes de tentar novamente.");return;}
        var release=available;
        Updates.Package pkg=null;
        checking=true;
        try {
            updateMessage="Baixando e verificando "+release.tag_name+"…";
            SetStatus(updateMessage);updateChanged();
            pkg=await Task.Run(()=>Updates.Download(release));
            if(exiting)return;
            if(Busy()){
                updateMessage="Atualização adiada. Conclua as operações e tente novamente.";
                SetStatus(updateMessage);return;
            }
            if(!Updates.StartHelper(pkg,!win.IsVisible,portable))throw new IOException();
            pkg=null;
            poll.Stop();Quit();
        } catch(Exception) {
            updateMessage="Falha ao atualizar para "+release.tag_name+". Tente novamente em Configurações.";
            if(!exiting)SetStatus(updateMessage);
        } finally {
            if(pkg!=null)try{File.Delete(pkg.helper);}catch(IOException){}catch(UnauthorizedAccessException){}
            checking=false;updateChanged();
        }
    }
}
}
