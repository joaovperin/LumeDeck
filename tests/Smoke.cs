using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Web.Script.Serialization;

namespace LumeDeck {
public partial class Deck {
    void Check(bool valid,string label) { if(!valid)throw new Exception("Falha: "+label);Console.WriteLine("OK: "+label); }
    void Picture(string name,FrameworkElement root,int w,int h) {
        root.Measure(new Size(w,h));root.Arrange(new Rect(0,0,w,h));root.UpdateLayout();
        var bitmap=new RenderTargetBitmap(w,h,96,96,PixelFormats.Pbgra32);
        bitmap.Render(root);
        var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(bitmap));
        using(var file=File.Create(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,name+".png")))png.Save(file);
    }
    void TestMenu() {
        var cards=El<System.Windows.Controls.Primitives.UniformGrid>("Cards");
        var trigger=((Grid)cards.Children[0]).Children.OfType<Button>().Last();
        var menu=MenuContent(config.apps[0],()=>{});
        // Reproduce the font inheritance from the popup's placement target.
        var host=new ContentControl{FontFamily=trigger.FontFamily,FontSize=trigger.FontSize,Content=menu};
        host.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
        Picture("menu",host,(int)Math.Ceiling(host.DesiredSize.Width),(int)Math.Ceiling(host.DesiredSize.Height));
        var options=((StackPanel)menu.Child).Children.OfType<Button>().ToArray();
        Check(options.Length==5 && options.All(b=>b.FontFamily.Equals(win.FontFamily) && b.FontSize==win.FontSize),
              "Fonte dos textos do menu de contexto");
        foreach(var b in options) {
            var title=(string)b.Content;
            GlyphTypeface face;
            var font=new Typeface(b.FontFamily,b.FontStyle,b.FontWeight,b.FontStretch);
            var text=new FormattedText(title,System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                                       font,b.FontSize,b.Foreground,VisualTreeHelper.GetDpi(b).PixelsPerDip);
            double available=b.ActualWidth-b.Padding.Left-b.Padding.Right-b.BorderThickness.Left-b.BorderThickness.Right;
            Check(font.TryGetGlyphTypeface(out face) && title.All(ch=>face.CharacterToGlyphMap.ContainsKey(ch)) &&
                  text.Width<=available,"Rótulo completo: "+title);
        }
    }
    int Smoke() {
        string file=Path.Combine(Path.GetTempPath(),"LumeDeck-"+Guid.NewGuid().ToString("N")+".json");
        try {
            TestUpdates();
            TestBasalt();
            TestCatalog(file);
            TestServices();
            TestStartup();
            TestMemory();
            TestMonitor();
            var running=RunningApp.Merge(new[]{
                new RunningApp{Name="Editor",Path=@"C:\Editor.exe"},
                new RunningApp{Name="Editor",Path=@"C:\EDITOR.exe",Windowed=true},
                new RunningApp{Name="Servidor",Path=@"C:\Servidor.exe"}
            });
            Check(running.Count==2 && running[0].Windowed,"Um item por caminho, priorizando a janela");
            Check(running.Count(a=>a.Matches("",null))==2 && running.Count(a=>a.Matches(" edit ",true))==1 &&
                running.Count(a=>a.Matches("SERV",false))==1 && running.All(a=>!a.Matches("edit",false)),"Filtros de apps em execução");
            Check(RunningApp.Snapshot().All(a=>!String.IsNullOrWhiteSpace(a.Path)),"Lista de processos locais");
            var picker=RunningPicker(running,app=>{});
            Picture("running",(FrameworkElement)picker.Content,488,585);
            Check(LoginArguments(false)=="--tray" && LoginArguments(true)=="--tray --portable","Inicialização na bandeja");
            LoadingModels("Consultando…");
            Check(!El<Button>("FreeBtn").IsEnabled && El<StackPanel>("FreeBusy").Visibility==Visibility.Visible,"Loader durante consulta");
            LoadingModels(null);
            Check(El<Button>("FreeBtn").IsEnabled && !El<ProgressBar>("FreeProgress").IsIndeterminate,"Fim do loader");
            config.apps=Detector.Detect();
            Console.WriteLine("Detectados: "+String.Join(", ",config.apps.Select(e=>e.name)));
            if(config.apps.Count==0)config.apps.Add(new Entry("Demo","https://example.org","Web"));
            config.Write(file);
            var parsed=Config.Read(file);
            Check(parsed.apps.Count==config.apps.Count,"JSON");
            var first=parsed.apps[0];parsed.Move(0,parsed.apps.Count-1);parsed.Write(file);
            Check(Config.Read(file).apps.Last().name==first.name && File.Exists(file+".bak"),"Ordem e backup");
            Check(new Entry("x","javascript:alert(1)","Link").Problem(false)!=null,"Esquemas inválidos bloqueados");
            Check(new Entry("x","https://example.org/","Link").StartInfo().UseShellExecute,"URL");
            Check(new Entry("x","store:Example_abc!App","Store").StartInfo().Arguments.EndsWith("!App"),"Store");
            File.WriteAllText(file,"{}");
            try{Config.Read(file);throw new Exception("aceitou JSON incompleto");}catch(FormatException){}
            foreach(var e in config.apps)Check(e.StartInfo()!=null,"Atalho "+e.name);
            var scan=new Models().Inspect(config);
            Console.WriteLine("Serviços locais (apenas GET): "+String.Join(", ",scan.status));
            var parser=new JavaScriptSerializer();
            int posts=0;bool busy=false;var unloaded=new HashSet<int>();
            var fake=new Models((port,path,body)=>{
                string data="{}";
                if(body!=null){posts++;unloaded.Add(port);
                    if(path=="/api/generate" && !parser.Serialize(body).Contains("\"keep_alive\":0"))throw new Exception("keep_alive");
                    if(port==4141 && path!="/api/native/instances/id-1/unload") throw new Exception("URL Strata");
                    if(path=="/free" && !parser.Serialize(body).Contains("\"unload_models\":true"))throw new Exception("unload_models");
                } else if(path=="/queue")data=busy?@"{""queue_running"":[1],""queue_pending"":[]}":@"{""queue_running"":[],""queue_pending"":[]}";
                else if(path=="/system_stats")data=@"{""devices"":[]}";
                else if(path=="/api/native")data=unloaded.Contains(port)?@"{""instances"":[]}":@"{""instances"":[{""id"":""id-1"",""label"":""teste"",""status"":""ready""}]}";
                else if(path=="/api/ps")data=unloaded.Contains(port)?@"{""models"":[]}":@"{""models"":[{""name"":""demo""}]}";
                return parser.Deserialize<Dictionary<string,object>>(data);
            });
            var testConfig=new Config{strataPort=4141};
            var choices=fake.Inspect(testConfig).models;
            Check(posts==0 && choices.Count==3,"Descoberta sem ações");
            busy=true;fake.Release(choices.Last());Check(posts==0,"Bloqueio com fila em andamento");busy=false;
            foreach(var target in choices)Console.WriteLine(fake.Release(target));
            Check(posts==3,"Descarregamento dos 3 serviços simulados");
            fake.Release(choices.First());Check(posts==3,"Modelo ausente não é recarregado");
            monitor.Read();Thread.Sleep(350);
            Render();var root=(FrameworkElement)win.Content; Picture("layout",root,984,704);
            TestMenu();
            for(int i=0;i<10;i++){Thread.Sleep(90);Display(monitor.Read());}
            Console.WriteLine(last.processor+" | "+last.ramSpec+" | "+last.gpu+" | "+Stats.GiB(last.vramTotal)+
                " | Temps CPU:"+Stats.Temp(last.cpuTemp)+" RAM:"+Stats.Temp(last.ramTemp)+" GPU:"+Stats.Temp(last.gpuTemp));
            Check(last.ram>0 && last.cpu>=0,"RAM e CPU");
            Picture("layout",root,984,704);
            Select(true);Picture("hardware",root,744,540);
            Select(false);
            var p=new StackPanel();p.Children.Add(Hint("Confirmação"));Field(p,"Nome","Demo");
            var dialog=Popup("Teste",p,"Salvar",()=>true);
            Picture("dialog",(FrameworkElement)dialog.Content,484,380);
            Check(!timer.IsEnabled,"Timer inicial pausado");
            return 0;
        } finally {File.Delete(file);File.Delete(file+".bak");monitor.Dispose();}
    }
}
}
