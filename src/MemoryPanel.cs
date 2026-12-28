using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;

namespace LumeDeck {
public partial class Deck {
    static void DetailRow(StackPanel list,string label,string value,string color) {
        var row=new DockPanel{Margin=Gap(14,8,14,8)};
        var right=Text(value,13,color,true);
        DockPanel.SetDock(right,Dock.Right);row.Children.Add(right);
        row.Children.Add(Text(label,13,"#E4E7F5"));
        if(list.Children.Count>0)list.Children.Add(new Border{Height=1,Background=C("#292E40"),Margin=Gap(14,0,14)});
        list.Children.Add(row);
    }
    static Border PortsList(Config c) {
        var list=new StackPanel();
        Action<string,string> add=(name,port)=>DetailRow(list,name,port,"#C3B5FF");
        add("Basalt","Automática · Manager");
        add("ComfyUI",c.comfyPort.ToString());
        add("Docker Model Runner",c.dockerModelPort.ToString());
        add("InvokeAI",c.invokePort.ToString());
        add("llama.cpp",c.llamaPort.ToString());
        add("LM Studio",c.lmStudioPort.ToString());
        add("Ollama",c.ollamaPort.ToString());
        add("Open WebUI",c.openWebUIPort.ToString());
        add("Strata",c.strataPort==0?"Automática":c.strataPort.ToString());
        var box=Box(list);box.Margin=Gap(0,10,0,8);return box;
    }
    static Border CheckList(Scan scan) {
        var list=new StackPanel();
        foreach(var item in scan.status)DetailRow(list,item.name,item.state,
            item.state=="Disponível"?"#74E3C1":item.state=="Ocupado"?"#F5C37E":"#A6ADC4");
        var box=Box(list);box.Margin=Gap(0,8);return box;
    }
    StackPanel MemoryPanel(Scan scan,VideoApps usage,List<CheckBox> chosen) {
        var panel=new StackPanel{Margin=Gap(0,14)};
        if(usage.heavy.Count>0) {
            panel.Children.Add(Text("Alto uso de VRAM",15,"#FFD498",true));
            foreach(var item in usage.heavy) {
                var body=new StackPanel{Margin=Gap(14,11,14,11)};
                var row=new DockPanel();
                var percentage=Text((item.Ratio*100).ToString("0.#")+"%",16,"#FFD498",true);
                DockPanel.SetDock(percentage,Dock.Right);row.Children.Add(percentage);
                var app=Text(item.app,15,"#FCF4E8",true);app.ToolTip=item.app;row.Children.Add(app);
                body.Children.Add(row);
                var amount=Text(Stats.GiB(item.bytes)+" de "+Stats.GiB(item.card.capacity)+"  ·  "+item.card.name,13,"#D5C7BE");
                amount.Margin=Gap(0,4);amount.TextWrapping=TextWrapping.Wrap;
                body.Children.Add(amount);
                var box=Box(body,"#29242A");box.BorderBrush=C("#493932");box.Margin=Gap(0,8);
                panel.Children.Add(box);
            }
            panel.Children.Add(Hint("Uso estimado de memória local por aplicativo e placa. Esta lista é apenas informativa."));
        } else if(!usage.available) {
            panel.Children.Add(Hint("O Windows não informou o uso de VRAM por aplicativo."));
        }
        if(usage.invalidUsage)
            panel.Children.Add(Hint("Algumas leituras excederam a capacidade da placa e foram descartadas."));
        if(scan.models.Count==0) {
            var note=new StackPanel{Margin=Gap(16,14,16,14)};
            note.Children.Add(Text("Nenhum modelo para descarregar",15,"#E9E7FC",true));
            var detail=Hint("Se esperava ver um modelo aqui, confira se o servidor está ativo e se a porta em Configurações está correta.");
            detail.Margin=Gap(0,5);note.Children.Add(detail);
            panel.Children.Add(Box(note,"#1E2030"));
        } else {
            panel.Children.Add(Text("Modelos e caches",15,"#E9E7FC",true));
            panel.Children.Add(Hint("Selecione o que deseja liberar. Os aplicativos ficam abertos e podem recarregar os modelos depois."));
            foreach(var target in scan.models) {
                var label=new StackPanel{MaxWidth=343};
                label.Children.Add(Text(target.engine,14,"#C8B8FF",true));
                var model=Text(target.model,13,"#E5E8F4");model.TextWrapping=TextWrapping.Wrap;model.Margin=Gap(0,3);
                label.Children.Add(model);
                var check=new CheckBox{Tag=target,IsChecked=false,Content=label,Padding=Gap(10,0),Margin=Gap(14,10,14,10)};
                System.Windows.Automation.AutomationProperties.SetName(check,target.engine+" "+target.model);
                var box=Box(check);box.Margin=Gap(0,0,0,7);
                check.Checked+=(s,e)=>box.BorderBrush=C("#BDA9FF");
                check.Unchecked+=(s,e)=>box.BorderBrush=C("#292E40");
                chosen.Add(check);panel.Children.Add(box);
            }
        }
        var checks=CheckList(scan);
        checks.Visibility=Visibility.Collapsed;
        string count=" ("+scan.status.Count+")";
        var toggle=new Button{Content="Ver serviços consultados"+count,HorizontalAlignment=HorizontalAlignment.Left,
            Margin=Gap(0,14,0,0),Padding=Gap(12,8,12,8)};
        toggle.Click+=(s,e)=>{
            bool show=checks.Visibility!=Visibility.Visible;
            checks.Visibility=show?Visibility.Visible:Visibility.Collapsed;
            toggle.Content=show?"Ocultar verificações":"Ver serviços consultados"+count;
            if(show)Fade(checks);
        };
        panel.Children.Add(toggle);panel.Children.Add(checks);
        return panel;
    }
}
}
