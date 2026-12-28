using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Runtime.InteropServices;

namespace LumeDeck {
public partial class Deck {
    static string StartupFile {
        get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup),"LumeDeck.lnk"); }
    }
    public static string LoginArguments(bool isolated) { return isolated?"--tray --portable":"--tray"; }
    static bool OwnShortcut(dynamic shortcut) {
        return String.Equals((string)shortcut.TargetPath,Updates.Self,StringComparison.OrdinalIgnoreCase);
    }
    static bool StartupSetting(bool? requested, bool isolated) {
        string path=StartupFile;
        if(!File.Exists(path) && requested!=true)return false;
        dynamic shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        try {
            dynamic shortcut=shell.CreateShortcut(path);
            try {
                if(File.Exists(path) && !OwnShortcut(shortcut))
                    throw new IOException("Já existe um atalho de inicialização para outra instalação do LumeDeck.");
                if(requested==true) {
                    shortcut.TargetPath=Updates.Self;
                    shortcut.Arguments=LoginArguments(isolated);
                    shortcut.WorkingDirectory=Updates.Folder;
                    shortcut.Description="LumeDeck na bandeja";
                    shortcut.Save();
                }
                if(requested==false && File.Exists(path))File.Delete(path);
                return File.Exists(path) && OwnShortcut(shortcut);
            } finally { Marshal.FinalReleaseComObject(shortcut); }
        } finally { Marshal.FinalReleaseComObject(shell); }
    }
    void StartupOption(StackPanel panel) {
        var option=new CheckBox{Content="Iniciar com o Windows",Margin=Gap(0,6)};
        panel.Children.Add(option);
        var description=Hint("Abrir na bandeja quando você entrar no Windows. Apenas para este usuário.");
        panel.Children.Add(description);
        try {option.IsChecked=StartupSetting(null,portable);}
        catch(Exception ex){option.IsEnabled=false;description.Text=ex.Message;}
        option.Click+=(sender,e)=>{
            bool value=option.IsChecked==true;
            try {
                option.IsChecked=StartupSetting(value,portable);
                description.Text=value?"O LumeDeck vai iniciar na bandeja ao entrar no Windows.":"Inicialização automática desativada.";
            } catch(Exception ex) {option.IsChecked=!value;description.Text=ex.Message;}
        };
    }
}
}
