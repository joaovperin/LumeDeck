using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Runtime.InteropServices;

namespace LumeDeck {
public partial class Deck {
    static string StartupFile {
        get {return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"LumeDeck.lnk");}
    }
    public static string LoginArguments(bool isolated) {return isolated?"--tray --portable":"--tray";}
    static string Shortcut(string path,string target=null,bool isolated=false) {
        if(target==null && !File.Exists(path))return null;
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        try {
            dynamic link=shell.CreateShortcut(path);
            try {
                if(target!=null) {
                    link.TargetPath=target;
                    link.Arguments=LoginArguments(isolated);
                    link.WorkingDirectory=Path.GetDirectoryName(target);
                    link.Description="LumeDeck na bandeja";
                    link.Save();
                }
                return (string)link.TargetPath??"";
            } finally {Marshal.FinalReleaseComObject(link);}
        } finally {Marshal.FinalReleaseComObject(shell);}
    }
    static bool OwnShortcut(string target) {
        return String.Equals(target,Updates.Self,StringComparison.OrdinalIgnoreCase);
    }
    static void ChangeStartup(string path,string expected,bool enable,bool isolated) {
        if(!enable && !OwnShortcut(expected))throw new IOException("Este atalho pertence a outra instalação.");
        string temp=Path.Combine(Path.GetDirectoryName(path),"LumeDeck-"+Guid.NewGuid().ToString("N")+".lnk");
        try {
            if(enable) {
                Shortcut(temp,Updates.Self,isolated);
                if(!OwnShortcut(Shortcut(temp)))throw new IOException("Não foi possível verificar o atalho.");
            }
            if(!String.Equals(Shortcut(path),expected,StringComparison.OrdinalIgnoreCase))
                throw new IOException("O atalho mudou. Reabra as configurações e confira o destino.");
            if(!enable)File.Delete(path);
            else if(expected==null)File.Move(temp,path);
            else File.Replace(temp,path,null);
        } finally {if(File.Exists(temp))File.Delete(temp);}
    }
    void StartupOption(StackPanel panel) {
        var option=new CheckBox{Content="Iniciar com o Windows",Margin=Gap(0,6)};
        var description=Hint("");
        var replace=new Button{Content="Substituir atalho"};
        replace.HorizontalAlignment=HorizontalAlignment.Left;
        replace.Margin=Gap(0,0,0,12);
        panel.Children.Add(option);panel.Children.Add(description);panel.Children.Add(replace);
        string current=null;
        Action refresh=()=>{
            current=Shortcut(StartupFile);
            bool conflict=current!=null && !OwnShortcut(current);
            option.IsChecked=OwnShortcut(current);
            option.IsEnabled=!conflict;
            replace.Visibility=conflict?Visibility.Visible:Visibility.Collapsed;
            description.Text=conflict?"Outra instalação está configurada para iniciar com o Windows.\n"+current:
                "Abrir na bandeja ao entrar no Windows. A opção vale apenas para este usuário.";
        };
        Action<bool> save=enabled=>{
            try {ChangeStartup(StartupFile,current,enabled,portable);refresh();}
            catch(Exception ex){option.IsChecked=OwnShortcut(current);description.Text=ex.Message;}
        };
        try {refresh();}
        catch(Exception ex){option.IsEnabled=false;replace.Visibility=Visibility.Collapsed;description.Text=ex.Message;}
        option.Click+=(s,e)=>save(option.IsChecked==true);
        replace.Click+=(s,e)=>{
            var prompt=new StackPanel();
            prompt.Children.Add(Hint("Somente o atalho de inicialização deste usuário será substituído. Os programas e perfis serão preservados."));
            prompt.Children.Add(Text("Destino atual",13,"#BDA9FF",true));
            prompt.Children.Add(Hint(current));
            prompt.Children.Add(Text("Novo destino",13,"#BDA9FF",true));
            prompt.Children.Add(Hint(Updates.Self+" "+LoginArguments(portable)));
            var dialog=Popup("Substituir atalho?",prompt,"Substituir",()=>true);
            dialog.Owner=Window.GetWindow(panel);
            if(dialog.ShowDialog()==true)save(true);
        };
    }
}
}
