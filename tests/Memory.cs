using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;

namespace LumeDeck {
public partial class Deck {
    void TestStartup() {
        string folder=Path.Combine(Path.GetTempPath(),"LumeDeck-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,"LumeDeck.lnk");
        string other=Path.Combine(folder,"older.exe");
        try {
            Shortcut(path,other);
            string seen=Shortcut(path);
            Check(!OwnShortcut(seen) && seen==other,"Identifica atalho de outra instalação");
            try {ChangeStartup(path,seen,false,false);throw new Exception("Exclusão indevida");}catch(IOException){}
            try {ChangeStartup(path,null,true,false);throw new Exception("Substituição sem revisão");}catch(IOException){}
            Check(Shortcut(path)==other,"Preserva atalho externo e rejeita mudança concorrente");
            ChangeStartup(path,seen,true,true);
            Check(OwnShortcut(Shortcut(path)),"Substituição de atalho em pasta temporária");
            ChangeStartup(path,Updates.Self,false,true);
            Check(!File.Exists(path),"Desativação do próprio atalho");
        } finally {File.Delete(path);Directory.Delete(folder);}
    }
    void TestMemory() {
        const ulong gb=1073741824;
        var cards=new Dictionary<string,VideoApps.Card>(StringComparer.OrdinalIgnoreCase){
            {"0x00000000_0x000012AB",new VideoApps.Card{name="GPU dedicada",capacity=16*gb}},
            {"0x00000000_0x000012CD",new VideoApps.Card{name="Segunda GPU",capacity=8*gb}}
        };
        var usage=VideoApps.Analyze(cards,new Dictionary<string,ulong>{
            {"pid_101_luid_0x00000000_0x000012AB_phys_0",7*gb},
            {"pid_102_luid_0x00000000_0x000012ab_phys_0",3*gb},
            {"pid_103_luid_0x00000000_0x000012CD_phys_0",4*gb},
            {"pid_103_luid_0x00000000_0x000012AB_phys_0",6*gb},
            {"pid_104_luid_0x00000000_0x0000ABCD_phys_0",24*gb}
        },pid=>pid<103?@"C:\Demo\Game.exe":@"D:\Demo\Game.exe");
        Check(usage.available && usage.heavy.Count==1 && usage.heavy[0].Ratio==0.625 && usage.heavy[0].app=="Game.exe",
            "VRAM acima de 50% por placa e aplicativo, sem somar placas ou caminhos diferentes");
        var inconsistent=VideoApps.Analyze(cards,new Dictionary<string,ulong>{
            {"pid_11_luid_0x00000000_0x000012AB_phys_0",110471565312UL},
            {"pid_12_luid_0x00000000_0x000012AB_phys_0",13113282560UL},
            {"pid_13_luid_0x00000000_0x000012CD_phys_0",5*gb},
            {"pid_14_luid_0x00000000_0x000012CD_phys_0",4*gb}
        },pid=>pid==11?"firefox.exe":pid==12?"basalt.exe":"game.exe");
        Check(inconsistent.invalidUsage && inconsistent.heavy.Count==1 &&
            inconsistent.heavy[0].app=="basalt.exe" && inconsistent.heavy[0].bytes==13113282560UL,
            "Ignora leituras individuais e somas impossíveis sem perder o Basalt");
        var full=VideoApps.Analyze(cards,new Dictionary<string,ulong>{
            {"pid_21_luid_0x00000000_0x000012AB_phys_0",16*gb},
            {"pid_22_luid_0x00000000_0x000012CD_phys_0",8*gb+1}
        },pid=>"full.exe");
        Check(full.invalidUsage && full.heavy.Count==1 && full.heavy[0].Ratio==1 &&
            full.heavy[0].card.capacity==16*gb,"Aceita 100% reais e rejeita um byte acima do limite por placa");
        var actual=VideoApps.Read();
        Check(actual.heavy.TrueForAll(item=>item.Ratio>0.5 && item.Ratio<=1),"Alertas reais dentro da capacidade da GPU");
        Console.WriteLine("Contadores de VRAM por aplicativo: "+(actual.available?"disponíveis":"sem dados"));
        var scan=new Scan();
        foreach(string name in new[]{"Ollama","Strata","Basalt","ComfyUI","LM Studio","llama.cpp","Docker Model Runner","InvokeAI"})
            scan.status.Add(new ServiceCheck(name,name=="Basalt"?"Disponível":"Indisponível"));
        scan.models.Add(new Target{engine="Basalt",model="Qwen4 35B A3B"});
        var chosen=new List<CheckBox>();
        var panel=MemoryPanel(scan,usage,chosen);
        Check(chosen.Count==1 && chosen[0].Tag==scan.models[0] && chosen[0].IsChecked==false,"Alerta de VRAM sem ação e seleção inicial vazia");
        var button=(Button)panel.Children[panel.Children.Count-2];
        var details=panel.Children[panel.Children.Count-1];
        Check(details.Visibility==Visibility.Collapsed,"Serviços recolhidos");
        var screen=Popup("Liberar VRAM",panel,"Revisar",()=>true);
        Picture("memory",(FrameworkElement)screen.Content,488,504);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Check(details.Visibility==Visibility.Visible,"Botão revela verificações");
        Picture("services",CheckList(scan),420,304);
        Picture("ports",PortsList(new Config()),420,346);
        scan.models.Clear();
        scan.status[2]=new ServiceCheck("Basalt","Indisponível");
        var empty=MemoryPanel(scan,new VideoApps{available=true},new List<CheckBox>());
        var dialog=Popup("Liberar VRAM",empty,null,null);
        Picture("empty",(FrameworkElement)dialog.Content,488,302);
    }
}
}
