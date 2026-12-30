using System;
using System.IO;
using System.Linq;
using Icon=System.Drawing.Icon;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Forms=System.Windows.Forms;
using Button=System.Windows.Controls.Button;
using Image=System.Windows.Controls.Image;
using FontFamily=System.Windows.Media.FontFamily;
using Color=System.Windows.Media.Color;
using Point=System.Windows.Point;

namespace LumeDeck {
public partial class Deck {
    readonly Window win;
    readonly Forms.NotifyIcon tray;
    readonly DispatcherTimer timer;
    readonly Monitor monitor=new Monitor();
    readonly string configPath;
    bool exiting,reading,scanning,managing,blocked,showingSpecs;
    Stats last;
    int selectedGpu;
    readonly System.Collections.Generic.Dictionary<string,System.Collections.Generic.Queue<double>> gpuHistories=
        new System.Collections.Generic.Dictionary<string,System.Collections.Generic.Queue<double>>(StringComparer.OrdinalIgnoreCase);
    Config config=new Config();
    DateTime lastWrite;
    readonly bool test;
    public Deck(string path,bool smoke) {
        test=smoke;
        configPath=path;
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Main.xaml")) win=(Window)XamlReader.Load(stream);
        win.SourceInitialized+=(s,e)=>DarkBar(win);
        using(var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("Logo.png")) {
            win.Icon=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
            El<Image>("Logo").Source=win.Icon;
        }
        MakeMeter("CPU","\uE950","#B7A0FF");
        MakeMeter("RAM","\uE964","#72BFFD");
        MakeMeter("VRAM","\uE7F4","#5FDFBC");
        meters[2].switcher.Click+=(s,e)=>NextGpu();
        El<Button>("AppsTab").Click+=(s,e)=>Select(false);
        El<Button>("SpecsTab").Click+=(s,e)=>Select(true);
        El<Button>("AddBtn").Click+=(s,e)=>Edit();
        El<Button>("ScanBtn").Click+=(s,e)=>Discover(false);
        El<Button>("FreeBtn").Click+=(s,e)=>Manage();
        El<Button>("ConfigBtn").Click+=(s,e)=>Settings();
        El<Button>("HideBtn").Click+=(s,e)=>win.Hide();
        El<ScrollViewer>("Scroller").SizeChanged+=(s,e)=>Resize();
        timer=new DispatcherTimer{Interval=TimeSpan.FromSeconds(2)};
        timer.Tick+=(s,e)=>Sample();
        win.StateChanged+=(s,e)=>{if(win.WindowState==WindowState.Minimized)win.Hide();};
        win.IsVisibleChanged+=(s,e)=>{
            if(test)return;
            El<ProgressBar>("FreeProgress").IsIndeterminate=win.IsVisible && El<StackPanel>("FreeBusy").Visibility==Visibility.Visible;
            if(win.IsVisible) {timer.Start();Sample();} else timer.Stop();
        };
        win.Closing+=(s,e)=>{if(!exiting){e.Cancel=true;win.Hide();}};
        if(!smoke) {
            tray=new Forms.NotifyIcon{Icon=Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location),Text="LumeDeck v"+Updates.Current,Visible=true};
            tray.MouseClick+=(s,e)=>{if(e.Button==Forms.MouseButtons.Left)Restore();};
        }
        Select(false);
    }
    void Resize(){
        double w=El<ScrollViewer>("Scroller").ActualWidth;
        El<UniformGrid>("Cards").Columns=Math.Max(2,Math.Min(6,(int)(w/275)));
    }
    void Select(bool specs){
        showingSpecs=specs;
        El<Grid>("Library").Visibility=specs?Visibility.Collapsed:Visibility.Visible;
        El<ScrollViewer>("Specs").Visibility=specs?Visibility.Visible:Visibility.Collapsed;
        foreach(string name in new[]{"AppsTab","SpecsTab"}){
            var b=El<Button>(name);bool active=(name=="SpecsTab")==specs;
            b.Background=C(active?"#2D2846":"#00131620"); b.Foreground=C(active?"#D1BFFF":"#ADB3C8");
        }
        if(specs && last!=null)ShowSpecs(last);
        if(win.IsVisible)Fade(El<Grid>("Body"));
    }
    void RecordGpuHistory(GpuStats g) {
        if(g==null || g.vram<0) return;
        string key=String.IsNullOrEmpty(g.id)?g.name:g.id;
        System.Collections.Generic.Queue<double> q;
        if(!gpuHistories.TryGetValue(key,out q)) {q=new System.Collections.Generic.Queue<double>(); gpuHistories[key]=q;}
        if(q.Count==0) q.Enqueue(g.vram);
        q.Enqueue(g.vram);
        if(q.Count>32) q.Dequeue();
    }
    void RenderGpu(Stats s,bool animate) {
        var gpus=s.gpus!=null && s.gpus.Count>0
            ? s.gpus
            : new System.Collections.Generic.List<GpuStats>{new GpuStats{
                id="gpu-0",name=s.gpu,vram=s.vram,vramTotal=s.vramTotal,dedicated=s.dedicated,temp=s.gpuTemp,load=s.gpuLoad
            }};
        if(selectedGpu<0 || selectedGpu>=gpus.Count) selectedGpu=0;
        var g=gpus[selectedGpu];
        string key=String.IsNullOrEmpty(g.id)?g.name:g.id;
        System.Collections.Generic.Queue<double> hist;
        gpuHistories.TryGetValue(key,out hist);
        string note=g.vram<0?"Contador indisponível":Stats.Size(g.vram*g.vramTotal)+" / "+Stats.Size(g.vramTotal)+g.load;
        meters[2].Update(g.vram,note,g.name,g.temp,"placa de vídeo",hist);
        if(g.vram<0 && g.dedicated>=0) {
            meters[2].value.Text=Stats.Size(g.dedicated);
            meters[2].note.Text=g.vramTotal>0?"Uso dedicado · "+Stats.Size(g.vramTotal)+" de VRAM":"Maior uso dedicado · Windows";
            meters[2].note.ToolTip=meters[2].note.Text;
        }
        if(gpus.Count>1) {
            var next=gpus[(selectedGpu+1)%gpus.Count];
            meters[2].SetSwitcher(selectedGpu+1,gpus.Count,next.name);
        } else meters[2].SetSwitcher(0,0,null);
        if(animate) meters[2].AnimateSwitch();
    }
    void NextGpu() {
        if(last==null || last.gpus==null || last.gpus.Count<=1) return;
        selectedGpu=(selectedGpu+1)%last.gpus.Count;
        RenderGpu(last,true);
    }
    void Display(Stats s) {
        bool first=last==null;last=s;
        meters[0].Update(s.cpu,Environment.ProcessorCount+" processadores lógicos",s.processor,s.cpuTemp,"processador");
        meters[1].Update(s.ram,s.ram<0?"Indisponível":Stats.GiB(s.ram*s.ramTotal)+" / "+Stats.GiB(s.ramTotal),s.ramSpec,s.ramTemp,"memória RAM");
        if(s.gpus!=null && s.gpus.Count>0) {
            foreach(var g in s.gpus) RecordGpuHistory(g);
        } else {
            RecordGpuHistory(new GpuStats{id="gpu-0",name=s.gpu,vram=s.vram});
        }
        RenderGpu(s,false);
        if(first && showingSpecs)ShowSpecs(s);
    }
    async void Sample() {
        if(reading || !win.IsVisible || exiting)return;
        reading=true;
        try {
            var s=await Task.Run(()=>monitor.Read());
            if(win.IsVisible && !exiting)Display(s);
        } catch(Exception ex) {SetStatus("Monitor indisponível: "+ex.Message);}
        finally {reading=false;}
    }
    void SetStatus(string value){El<TextBlock>("Status").Text=value;El<TextBlock>("Status").ToolTip=value;}
    void Restore(){
        if(!win.IsVisible)win.Show();
        if(win.WindowState==WindowState.Minimized)win.WindowState=WindowState.Normal;
        win.Activate();
    }
    void Quit(){
        if(exiting)return;
        exiting=true;timer.Stop();
        if(tray!=null){tray.Visible=false;tray.Dispose();}
        if(!reading)monitor.Dispose();
        win.Close(); Application.Current.Shutdown();
    }
    bool Reload(){
        try{config=Config.Read(configPath);lastWrite=File.GetLastWriteTimeUtc(configPath);blocked=false;return true;}
        catch(Exception ex){blocked=true;SetStatus("JSON inválido. Corrija em Configurações.");if(!test)Info("Revise o arquivo JSON",ex.Message+"\n\nO arquivo foi preservado.");return false;}
    }
    bool Change(Action<Config> edit) {
        if(blocked || lastWrite!=File.GetLastWriteTimeUtc(configPath)) {
            Info("Recarregue o JSON","O arquivo mudou ou contém erros. Abra Configurações e use Recarregar.");return false;
        }
        var old=config.apps.ToList();
        try { edit(config);config.Write(configPath);lastWrite=File.GetLastWriteTimeUtc(configPath); }
        catch(Exception ex){config.apps=old;Info("Não foi possível salvar",ex.Message);return false;}
        Render();return true;
    }
    void Launch(Entry app) {
        try { Process.Start(app.StartInfo());SetStatus("Abertura solicitada · "+app.name); }
        catch(Exception ex){Restore();Info("Não foi possível abrir "+app.name,ex.Message+"\n\nUse ••• para revisar o atalho.");}
    }
    void TrayMenu() {
        if(tray==null)return;
        var previous=tray.ContextMenuStrip;
        var menu=new Forms.ContextMenuStrip{ShowImageMargin=false};
        menu.Items.Add("LumeDeck  ·  v"+Updates.Current).Enabled=false;
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("Abrir LumeDeck",null,(s,e)=>Restore());
        var shortcuts=new Forms.ToolStripMenuItem("Aplicativos");
        foreach(var item in config.apps)shortcuts.DropDownItems.Add(item.name.Replace("&","&&"),null,(s,e)=>Launch(item));
        shortcuts.Enabled=shortcuts.DropDownItems.Count>0;menu.Items.Add(shortcuts);
        menu.Items.Add("Liberar VRAM…",null,(s,e)=>win.Dispatcher.BeginInvoke(new Action(Manage)));
        menu.Items.Add(available==null?"Verificar atualizações…":"Atualização "+available.tag_name+" disponível…",null,
            (s,e)=>win.Dispatcher.BeginInvoke(new Action(()=>{if(!win.IsEnabled)return;Restore();Settings(true);})));
        menu.Items.Add(new Forms.ToolStripSeparator());menu.Items.Add("Sair",null,(s,e)=>Quit());
        tray.ContextMenuStrip=menu;if(previous!=null)previous.Dispose();
    }
    void Menu(Button owner,Entry item) {
        var popup=new Popup{PlacementTarget=owner,Placement=PlacementMode.Bottom,StaysOpen=false,AllowsTransparency=true};
        popup.Child=MenuContent(item,()=>popup.IsOpen=false);
        popup.IsOpen=true;Fade(popup.Child);
    }
    Border MenuContent(Entry item,Action close) {
        int index=config.apps.IndexOf(item);
        var stack=new StackPanel{Width=181,Margin=new Thickness(5)};
        Action<string,Action,bool> option=(title,action,enabled)=>{
            var b=ButtonFor(title,()=>{close();action();},"Nav");b.IsEnabled=enabled;
            b.FontFamily=win.FontFamily;b.FontSize=win.FontSize;
            b.HorizontalContentAlignment=HorizontalAlignment.Left;b.Foreground=C(title=="Remover"?"#FFA59F":"#E6E9F8");stack.Children.Add(b);
        };
        option("Editar",()=>Edit(item),true);
        option("Mover para o início",()=>Change(c=>c.Move(index,0)),index>0);
        option("Mover antes",()=>Change(c=>c.Move(index,index-1)),index>0);
        option("Mover depois",()=>Change(c=>c.Move(index,index+1)),index<config.apps.Count-1);
        option("Remover",()=>{if(Confirm("Remover atalho?","Somente o atalho de "+item.name+" sairá da biblioteca. O programa continuará instalado.","Remover")) Change(c=>c.apps.Remove(item));},true);
        return Box(stack,"#222636",10);
    }
    void Render() {
        var list=El<UniformGrid>("Cards");list.Children.Clear();
        foreach(var item in config.apps){
            var grid=new Grid{Height=88,Margin=Gap(6,5,6,5)};
            var launch=ButtonFor("",()=>Launch(item));launch.HorizontalContentAlignment=HorizontalAlignment.Stretch;
            launch.Background=C("#191D29");launch.BorderBrush=C("#292E40");launch.Padding=Gap(15,11,46,11);
            var row=new DockPanel();var icon=TileIcon(item);row.Children.Add(icon);
            var desc=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Margin=Gap(13)};
            var label=Text(item.name,16,"#F2F3FA",true);desc.Children.Add(label);
            var sub=Text(item.group,12,"#A3ABC2");sub.Margin=Gap(0,3);desc.Children.Add(sub);row.Children.Add(desc);
            launch.Content=row;launch.ToolTip="Abrir "+item.name+"\n"+item.target;
            System.Windows.Automation.AutomationProperties.SetName(launch,"Abrir "+item.name);
            grid.Children.Add(launch);
            var dots=new TextBlock{Text="\uE712",FontFamily=new FontFamily("Segoe MDL2 Assets"),FontSize=16};
            var more=new Button{Content=dots,Style=(Style)win.Resources["Nav"],Padding=Gap(8,10,8,10),
                HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,Margin=Gap(0,0,9),ToolTip="Editar, reordenar ou remover"};
            more.Click+=(s,e)=>Menu(more,item);
            System.Windows.Automation.AutomationProperties.SetName(more,"Opções de "+item.name);
            grid.Children.Add(more);list.Children.Add(grid);
        }
        El<TextBlock>("Count").Text=config.apps.Count.ToString();
        El<TextBlock>("Empty").Visibility=config.apps.Count==0?Visibility.Visible:Visibility.Collapsed;
        SetStatus("Use ••• para editar ou reordenar os atalhos.");TrayMenu();Resize();
        if(win.IsVisible) Fade(list);
    }
    void Start(bool hidden) {
        bool first=!File.Exists(configPath);
        if(first) {
            try{config.Write(configPath);lastWrite=File.GetLastWriteTimeUtc(configPath);}
            catch(Exception ex){blocked=true;Info("Erro de configuração",ex.Message);}
        } else Reload();
        Render();if(!hidden)Restore();
        if(first && !blocked)Discover(true);
    }
    static EventWaitHandle signal;
    [STAThread] public static int Main(string[] args) {
        #if TEST
        bool smoke=true;
#else
        bool smoke=false;
#endif
#if RELEASE
        if(args.Length>0 && args[0]=="--verify-update-check")
            return args.Length==2?Updates.VerifyUpdateCheck(args[1]):10;
#endif
        if(args.Length>0 && args[0]=="--apply")return Updates.Apply(args);
        bool portable=args.Contains("--portable");
        string root=portable ? Path.Combine(Updates.Folder,"profile") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"LumeDeck");
        string identity=portable?"."+Updates.Digest(System.Text.Encoding.UTF8.GetBytes(root.ToUpperInvariant())).Substring(0,16):"";
        string path=Path.Combine(root,"apps.json");
        bool unique;
        using(var mutex=new Mutex(true,smoke?null:@"Local\LumeDeck.Window"+identity,out unique)) {
            if(!smoke) {
                signal=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\LumeDeck.Restore"+identity);
                if(!unique){signal.Set();return 0;}
            }
            try {
                var app=new Application{ShutdownMode=ShutdownMode.OnExplicitShutdown};
                var deck=new Deck(path,smoke);
                #if TEST
                return deck.Smoke();
#else
                ThreadPool.RegisterWaitForSingleObject(signal,(state,timed)=>deck.win.Dispatcher.BeginInvoke(new Action(deck.Restore)),null,Timeout.Infinite,false);
                app.Startup+=(s,e)=>{
                    deck.Start(args.Contains("--tray"));
                    deck.win.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,new Action(()=>deck.ConfigureUpdates(args)));
                };
                app.Run();return 0;
#endif
            } catch(Exception ex) {
                if(smoke)File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"smoke-error.txt"),ex.ToString());
                else if(!args.Contains("--updated"))MessageBox.Show(ex.Message,"LumeDeck",MessageBoxButton.OK,MessageBoxImage.Error);
                return 1;
            }
        }
    }
}
}
