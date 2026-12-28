using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace LumeDeck {
internal class RunningApp {
    public string Name,Path;
    public bool Windowed;
    public static List<RunningApp> Snapshot() {
        var apps=new List<RunningApp>();
        using(var self=Process.GetCurrentProcess()) {
            int session=self.SessionId;
            foreach(var proc in Process.GetProcesses())using(proc) {
                try {
                    if(proc.Id==self.Id || proc.SessionId!=session)continue;
                    var module=proc.MainModule;
                    if(module==null)continue;
                    string path=module.FileName;
                    if(!System.IO.Path.IsPathRooted(path) || !path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))continue;
                    apps.Add(new RunningApp{Name=System.IO.Path.GetFileNameWithoutExtension(path),Path=path,
                        Windowed=proc.MainWindowHandle!=IntPtr.Zero});
                } catch(System.ComponentModel.Win32Exception){} // Access denied or process exited.
                  catch(InvalidOperationException){}
                  catch(NotSupportedException){}
            }
        }
        return Merge(apps);
    }
    public static List<RunningApp> Merge(IEnumerable<RunningApp> rows) {
        return rows.GroupBy(a=>a.Path,StringComparer.OrdinalIgnoreCase)
            .Select(group=>group.FirstOrDefault(a=>a.Windowed)??group.First())
            .OrderByDescending(a=>a.Windowed).ThenBy(a=>a.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
    }
    public bool Matches(string query,bool? windowed) {
        return (!windowed.HasValue || Windowed==windowed.Value) &&
            Name.IndexOf(query.Trim(),StringComparison.CurrentCultureIgnoreCase)>=0;
    }
}

public partial class Deck {
    RunningApp PickRunning(Window owner) {
        RunningApp choice=null;
        var d=RunningPicker(new List<RunningApp>(),app=>choice=app);
        d.Owner=owner;
        return d.ShowDialog()==true?choice:null;
    }
    Window RunningPicker(List<RunningApp> rows,Action<RunningApp> choose) {
        var panel=new StackPanel();
        var query=Field(panel,"Buscar por nome","");
        var filters=new StackPanel{Orientation=Orientation.Horizontal,Margin=Gap(0,10)};
        panel.Children.Add(filters);
        var summary=new DockPanel{Margin=Gap(0,4,0,4)};
        var reload=new Button{Content="Atualizar lista",Style=(Style)win.Resources["Nav"],Padding=Gap(8,6,8,6)};
        DockPanel.SetDock(reload,Dock.Right);summary.Children.Add(reload);
        var note=Hint("Lendo aplicativos…");note.Margin=Gap(0);summary.Children.Add(note);
        panel.Children.Add(summary);
        var list=new ListBox{Height=260,Background=C("#121520"),BorderBrush=C("#303549"),
            HorizontalContentAlignment=HorizontalAlignment.Stretch};
        ScrollViewer.SetHorizontalScrollBarVisibility(list,ScrollBarVisibility.Disabled);
        panel.Children.Add(list);
        var d=Popup("Apps em execução",panel,"Usar aplicativo",()=>{
            var row=list.SelectedItem as ListBoxItem;
            if(row==null){note.Text="Selecione um aplicativo da lista.";return false;}
            choose((RunningApp)row.Tag);
            return true;
        });
        bool? windowed=null;
        bool loading=false;
        Action render=()=>{
            list.Items.Clear();
            foreach(Button btn in filters.Children) {
                bool active=Object.Equals(btn.Tag,windowed);
                btn.Background=C(active?"#37304F":"#191D29");
                btn.Foreground=C(active?"#DDCCFF":"#B9C0D6");
            }
            if(loading)return;
            foreach(var app in rows.Where(a=>a.Matches(query.Text,windowed))){
                var line=new StackPanel{Margin=Gap(6,4,6,4)};
                var head=new DockPanel();
                var badge=Text(app.Windowed?"Com janela":"Segundo plano",12,app.Windowed?"#77E3C2":"#B6ADC9");
                DockPanel.SetDock(badge,Dock.Right);head.Children.Add(badge);
                head.Children.Add(Text(app.Name,14,"#F1F3FF",true));line.Children.Add(head);
                line.Children.Add(Text(app.Path,12,"#ACB4CC"));
                var item=new ListBoxItem{Content=line,Tag=app,ToolTip=app.Path,Style=(Style)win.Resources["RunningRow"]};
                System.Windows.Automation.AutomationProperties.SetName(item,app.Name+" · "+badge.Text);
                list.Items.Add(item);
            }
            note.Text=list.Items.Count==0?"Nenhum aplicativo encontrado.":list.Items.Count+" na lista. Selecione um aplicativo.";
        };
        Action<string,bool?> filter=(label,value)=>{
            var button=ButtonFor(label,()=>{windowed=value;render();},"Nav");
            button.Tag=value;button.Margin=Gap(0,0,6);button.Padding=Gap(12,8,12,8);filters.Children.Add(button);
        };
        filter("Todos",null);filter("Com janela",true);filter("Segundo plano",false);
        query.TextChanged+=(s,e)=>render();
        Func<Task> refresh=async ()=>{
            if(loading)return;
            loading=true;reload.IsEnabled=false;note.Text="Lendo aplicativos…";render();
            try {
                rows=await Task.Run(()=>RunningApp.Snapshot());
                loading=false;
                if(d.IsVisible)render();
            } catch(Exception){note.Text="Falha ao ler os processos. Tente atualizar a lista.";}
            finally {loading=false;reload.IsEnabled=true;}
        };
        reload.Click+=async(s,e)=>await refresh();
        d.Loaded+=async(s,e)=>{query.Focus();await refresh();};
        render();
        return d;
    }
}
}
