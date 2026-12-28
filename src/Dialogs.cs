using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;

namespace LumeDeck {
public partial class Deck {
    Window Popup(string title,StackPanel fields,string accept,Func<bool> validate) {
        var d=new Window{Title="LumeDeck",Width=505,MaxHeight=Math.Min(740,SystemParameters.WorkArea.Height-30),
            SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,ShowInTaskbar=false,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,Background=C("#151823"),Foreground=C("#EDF0FC"),FontFamily=win.FontFamily,FontSize=14};
        if(win.IsVisible)d.Owner=win;
        else d.WindowStartupLocation=WindowStartupLocation.CenterScreen;
        d.Resources=win.Resources;
        var root=new DockPanel{Margin=new Thickness(24)};d.Content=root;
        var h=Text(title,22,"#F3F5FF",true);DockPanel.SetDock(h,Dock.Top);root.Children.Add(h);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Margin=Gap(0,20)};
        var cancel=ButtonFor(accept==null?"Fechar":"Cancelar",()=>d.DialogResult=false,"Nav");cancel.IsCancel=true;
        actions.Children.Add(cancel);
        if(accept!=null) {
            var ok=ButtonFor(accept,()=>{if(validate())d.DialogResult=true;},"Primary");
            ok.Margin=Gap(8);actions.Children.Add(ok);
        }
        DockPanel.SetDock(actions,Dock.Bottom);root.Children.Add(actions);
        var scroll=new ScrollViewer{Content=fields,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,MaxHeight=Math.Max(200,d.MaxHeight-210)};
        root.Children.Add(scroll);
        d.SourceInitialized+=(s,e)=>DarkBar(d);d.Loaded+=(s,e)=>Fade(fields);
        return d;
    }
    TextBox Field(StackPanel panel,string name,string initial) {
        var label=Text(name,13,"#BCC2D6",true);label.Margin=Gap(0,12,0,5);panel.Children.Add(label);
        var input=new TextBox{Text=initial??""};panel.Children.Add(input);return input;
    }
    void Info(string title,string message) {
        var p=new StackPanel();p.Children.Add(Hint(message));Popup(title,p,null,null).ShowDialog();
    }
    bool Confirm(string title,string details,string action) {
        var p=new StackPanel();p.Children.Add(Hint(details));return Popup(title,p,action,()=>true).ShowDialog()==true;
    }
    void Edit(Entry original=null) {
        bool add=original==null;
        var item=original??new Entry();var panel=new StackPanel();
        var name=Field(panel,"Nome",item.name);
        var group=Field(panel,"Categoria",item.group);
        var target=Field(panel,"Aplicativo, atalho ou URL",item.target);
        var pick=ButtonFor("Procurar arquivo…",()=>{
            var dialog=new Microsoft.Win32.OpenFileDialog{Filter="Aplicativos e atalhos|*.exe;*.lnk;*.cmd;*.bat",DereferenceLinks=false};
            if(dialog.ShowDialog()==true) {
                target.Text=dialog.FileName;
                if(String.IsNullOrWhiteSpace(name.Text))name.Text=Path.GetFileNameWithoutExtension(target.Text);
            }
        });
        var sources=new StackPanel{Orientation=Orientation.Horizontal,Margin=Gap(0,6)};
        sources.Children.Add(pick);panel.Children.Add(sources);
        var args=Field(panel,"Argumentos opcionais",item.arguments);
        var folder=Field(panel,"Pasta de trabalho opcional",item.folder);
        var warning=Hint("");warning.Foreground=C("#F4A397");panel.Children.Add(warning);
        var d=Popup(add?"Adicionar aplicativo":"Editar aplicativo",panel,"Salvar",()=>{
            var candidate=new Entry(name.Text.Trim(),target.Text.Trim().Trim('"'),group.Text.Trim()){arguments=args.Text.Trim(),folder=folder.Text.Trim().Trim('"')};
            var error=candidate.Problem(true);
            if(error!=null){warning.Text=error;return false;}
            if(config.apps.Any(x=>x!=original && String.Equals(x.name,candidate.name,StringComparison.OrdinalIgnoreCase))) {
                warning.Text="Já existe um app com esse nome.";return false;
            }
            return Change(c=>{if(add)c.apps.Add(candidate);else c.apps[c.apps.IndexOf(original)]=candidate;});
        });
        var running=ButtonFor("Apps em execução…",()=>{
            var chosen=PickRunning(d);
            if(chosen==null)return;
            target.Text=chosen.Path;
            if(String.IsNullOrWhiteSpace(name.Text))name.Text=chosen.Name;
        });
        running.Margin=Gap(8);sources.Children.Add(running);
        d.Loaded+=(s,e)=>name.Focus();d.ShowDialog();
    }
    void Settings(bool checkNow=false) {
        var panel=new StackPanel();
        panel.Children.Add(Text("LumeDeck  ·  v"+Updates.Current,16,"#BDA9FF",true));
        var message=Hint(updateMessage);panel.Children.Add(message);
        var controls=new WrapPanel{Margin=Gap(0,0,0,12)};
        var check=ButtonFor("Verificar atualizações",CheckUpdate);
        var install=new Button{Content="Atualizar e reiniciar",Style=(Style)win.Resources["Primary"],Margin=Gap(8)};
        controls.Children.Add(check);controls.Children.Add(install);panel.Children.Add(controls);
        Action refresh=()=>{
            message.Text=updateMessage;
            check.IsEnabled=updatesEnabled && !checking;
            install.Visibility=available==null?Visibility.Collapsed:Visibility.Visible;
            install.IsEnabled=!checking;
        };
        StartupOption(panel);
        panel.Children.Add(Hint("O arquivo é local e contém seus atalhos e preferências. Altere o JSON e clique em Recarregar para aplicar."));
        var pathBox=new TextBox{Text=configPath,IsReadOnly=true,TextWrapping=TextWrapping.Wrap};panel.Children.Add(pathBox);
        var row=new StackPanel{Orientation=Orientation.Horizontal,Margin=Gap(0,12,0,16)};
        var edit=ButtonFor("Editar JSON",()=>{try{Process.Start(Path.Combine(Environment.SystemDirectory,"notepad.exe"),"\""+configPath+"\"");}catch(Exception ex){Info("Editor indisponível",ex.Message);}});
        row.Children.Add(edit);panel.Children.Add(row);
        var reload=ButtonFor("Recarregar",()=>{if(Reload()){Render();SetStatus("Configuração recarregada.");}},"Primary");reload.Margin=Gap(10);
        row.Children.Add(reload);
        panel.Children.Add(Text("Portas locais",16,"#E3E7F5",true));
        panel.Children.Add(Hint("Ollama  "+config.ollamaPort+"     ·     ComfyUI  "+config.comfyPort+
            "\nStrata  "+(config.strataPort==0?"automática":config.strataPort.ToString())+"     ·     Basalt  automática via Manager"+
            "\nLM Studio  "+config.lmStudioPort+"     ·     llama.cpp  "+config.llamaPort+
            "\nDocker Model Runner  "+config.dockerModelPort+"     ·     InvokeAI  "+config.invokePort+
            "\nOpen WebUI  "+config.openWebUIPort));
        panel.Children.Add(Hint("Minimizar ou fechar envia o LumeDeck para a bandeja e pausa a coleta. Para encerrar, use Sair no ícone da bandeja."));
        var quit=ButtonFor("Sair do LumeDeck",()=>{win.Dispatcher.BeginInvoke(new Action(Quit));});
        panel.Children.Add(quit);
        var dialog=Popup("Configurações",panel,null,null);
        quit.Click+=(s,e)=>dialog.Close();
        bool requested=false;
        install.Click+=(s,e)=>{requested=true;dialog.Close();};
        updateChanged+=refresh;
        try {
            refresh();
            if(checkNow && available==null)CheckUpdate();
            dialog.ShowDialog();
        } finally {updateChanged-=refresh;}
        if(requested)InstallUpdate();
    }
    async void Discover(bool initial) {
        if(scanning) return;
        scanning=true;var button=El<Button>("ScanBtn"); button.IsEnabled=false;
        SetStatus("Procurando aplicativos instalados…");
        try {
            var detected=await Task.Run(()=>Detector.Detect(config));
            if(exiting)return;
            var found=detected.Where(a=>!config.Has(a) && !config.apps.Any(x=>x.name==a.name)).ToList();
            if(found.Count==0) {SetStatus("Nenhum aplicativo novo encontrado.");return;}
            if(!initial) {
                var panel=new StackPanel();
                panel.Children.Add(Hint("Selecione os atalhos que deseja incluir. Nenhum programa será aberto."));
                var checks=new List<CheckBox>();
                foreach(var a in found) {
                    var check=new CheckBox{Content=a.name+"   ·   "+a.group,ToolTip=a.target,IsChecked=true,Margin=Gap(0,7,0,7)};
                    checks.Add(check);panel.Children.Add(check);
                }
                if(Popup("Aplicativos encontrados",panel,"Adicionar",()=>true).ShowDialog()!=true){SetStatus("Busca cancelada.");return;}
                found=found.Where((a,i)=>checks[i].IsChecked==true).ToList();
            }
            if(Change(c=>c.apps.AddRange(found)))SetStatus(found.Count+" atalhos adicionados. Use ••• para editar ou reordenar.");
        } catch(Exception ex) {SetStatus("Falha na busca: "+ex.Message);}
        finally {scanning=false; button.IsEnabled=true;}
    }
    void LoadingModels(string caption) {
        bool busy=caption!=null;
        El<Button>("FreeBtn").IsEnabled=!busy;
        El<StackPanel>("FreeIdle").Visibility=busy?Visibility.Collapsed:Visibility.Visible;
        El<StackPanel>("FreeBusy").Visibility=busy?Visibility.Visible:Visibility.Collapsed;
        El<TextBlock>("FreeLabel").Text=caption??"";
        El<ProgressBar>("FreeProgress").IsIndeterminate=busy && win.IsVisible;
    }
    async void Manage() {
        if(managing)return;
        Restore();managing=true;
        LoadingModels("Consultando…");
        SetStatus("Consultando modelos locais…");
        try {
            var scan=await Task.Run(()=>new Models().Inspect(config));
            LoadingModels(null);
            if(exiting)return;
            SetStatus(String.Join("   ·   ",scan.status));
            if(!win.IsVisible)return;
            var panel=new StackPanel();
            panel.Children.Add(Hint("A VRAM liberada depende dos modelos selecionados. Os aplicativos continuam abertos. Uma nova solicitação pode recarregar os pesos."));
            var chosen=new List<CheckBox>();
            foreach(var target in scan.models) {
                var label=Text(target.engine+"   ·   "+target.model);
                label.TextWrapping=TextWrapping.Wrap;label.MaxWidth=385;
                var check=new CheckBox{Tag=target,IsChecked=false,Content=label,Margin=Gap(0,9,0,9),ToolTip=target.model};
                chosen.Add(check);panel.Children.Add(check);
            }
            if(chosen.Count==0)panel.Children.Add(Text("Nenhum modelo disponível para descarregar.",14,"#F1D49E"));
            panel.Children.Add(Hint(String.Join("  •  ",scan.status)));
            var error=Hint("");error.Foreground=C("#FFBA96");panel.Children.Add(error);
            var dlg=Popup("Liberar VRAM",panel,chosen.Count==0?null:"Revisar",()=>{
                if(chosen.Any(x=>x.IsChecked==true))return true;
                error.Text="Marque pelo menos uma opção.";return false;
            });
            if(dlg.ShowDialog()!=true)return;
            var targets=chosen.Where(x=>x.IsChecked==true).Select(x=>(Target)x.Tag).ToList();
            string list=String.Join("\n",targets.Select(t=>"• "+t.engine+" — "+t.model));
            if(!Confirm("Confirmar descarregamento",list+"\n\nUma geração em curso pode ser interrompida. A próxima solicitação pode exigir uma recarga. Os arquivos serão preservados.","Descarregar"))return;
            SetStatus("Enviando solicitações aos serviços locais…");
            LoadingModels("Liberando…");
            var reports=await Task.Run(()=>targets.Select(t=>t.engine+" · "+t.model+"\n"+new Models().Release(t)).ToArray());
            LoadingModels(null);
            if(exiting)return;
            SetStatus("Solicitações concluídas. Confira o uso de VRAM.");
            if(win.IsVisible)Info("Resultado",String.Join("\n\n",reports));
        } catch(Exception ex) {SetStatus("Falha na consulta: "+ex.Message);}
        finally{LoadingModels(null);managing=false;}
    }
}
}
