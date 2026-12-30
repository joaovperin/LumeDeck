using System;
using System.Collections.Generic;
using System.Text;
using System.Windows;

namespace LumeDeck {
public partial class Deck {
    static void PutAscii(byte[] buf,int offset,string text) {
        var bytes=Encoding.ASCII.GetBytes(text);
        Buffer.BlockCopy(bytes,0,buf,offset,bytes.Length);
    }
    static byte[] FakeHWiNFO(uint sig,string[] sensors,Tuple<int,uint,string,string,double>[] readings) {
        const int headSize=44,sSize=264,rSize=316;
        int sOff=headSize,rOff=sOff+sensors.Length*sSize;
        var buf=new byte[rOff+readings.Length*rSize];
        Buffer.BlockCopy(BitConverter.GetBytes(sig),0,buf,0,4);
        Buffer.BlockCopy(BitConverter.GetBytes(1u),0,buf,4,4);
        Buffer.BlockCopy(BitConverter.GetBytes((uint)sOff),0,buf,20,4);
        Buffer.BlockCopy(BitConverter.GetBytes((uint)sSize),0,buf,24,4);
        Buffer.BlockCopy(BitConverter.GetBytes((uint)sensors.Length),0,buf,28,4);
        Buffer.BlockCopy(BitConverter.GetBytes((uint)rOff),0,buf,32,4);
        Buffer.BlockCopy(BitConverter.GetBytes((uint)rSize),0,buf,36,4);
        Buffer.BlockCopy(BitConverter.GetBytes((uint)readings.Length),0,buf,40,4);
        for(int i=0;i<sensors.Length;i++) PutAscii(buf,sOff+i*sSize+8,sensors[i]);
        for(int i=0;i<readings.Length;i++) {
            int p=rOff+i*rSize;
            var r=readings[i];
            Buffer.BlockCopy(BitConverter.GetBytes(r.Item1),0,buf,p,4);
            Buffer.BlockCopy(BitConverter.GetBytes(r.Item2),0,buf,p+4,4);
            PutAscii(buf,p+12,r.Item3);
            PutAscii(buf,p+268,r.Item4);
            Buffer.BlockCopy(BitConverter.GetBytes(r.Item5),0,buf,p+284,8);
        }
        return buf;
    }
    void TestMonitor() {
        Check(Monitor.CleanName("  Intel(R)   Core(TM)  i9  ","CPU")=="Intel(R) Core(TM) i9","Normalização de nome de hardware");
        Check(Monitor.CleanName("   ","Processador")=="Processador","Fallback de nome vazio");
        Check(Monitor.FormatRamSpec(34,0,6000)=="DDR5 · 6000 MT/s","Formatação de RAM DDR5");
        Check(Monitor.FormatRamSpec(26,0,0)=="DDR4","Formatação de RAM sem velocidade");
        Check(Monitor.FormatRamSpec(0,0,0)=="Memória do sistema","Fallback de RAM genérica");
        Check(Stats.Temp(54.6)=="55°C" && Stats.Temp(-1)=="" && Stats.Temp(0)=="" && Stats.Temp(200)=="","Formatação e faixa de temperatura");
        Check(Monitor.ExtractLuid("luid_0x00000000_0x0001a963_phys_0")=="0X00000000_0X0001A963" && Monitor.ExtractLuid("invalid")==null,"Extração de LUID de adaptador");
        Check(Stats.Size(15*1048576.0)=="15 MB" && Stats.Size(512*1048576.0)=="512 MB" && Stats.Size(4.5*1073741824.0)==Stats.GiB(4.5*1073741824.0),"Formatação adaptativa MB/GB");

        var hwBuf=FakeHWiNFO(0x53695748,
            new[]{"CPU [#0]: AMD Ryzen 7 9800X3D: Enhanced","DIMM[0] Temperature","DIMM[1] Temperature","GPU [#0]: NVIDIA GeForce RTX 5070 Ti"},
            new[]{
                Tuple.Create(1,0u,"Core #0","C",55.0),
                Tuple.Create(1,0u,"CPU (Tctl/Tdie)","C",63.4),
                Tuple.Create(1,1u,"DIMM[0] Temperature","C",41.2),
                Tuple.Create(1,2u,"DIMM[1] Temperature","C",44.8),
                Tuple.Create(1,3u,"GPU Memory Junction Temperature","C",78.0),
                Tuple.Create(1,3u,"GPU Hot Spot Temperature","C",66.0),
                Tuple.Create(1,3u,"GPU Temperature","C",52.0),
                Tuple.Create(2,0u,"CPU Core Voltage","V",1.25)
            });
        var parsed=Temperatures.ParseHWiNFO(hwBuf);
        Check(Math.Abs(parsed.cpu-63.4)<0.01 && Math.Abs(parsed.ram-44.8)<0.01 && Math.Abs(parsed.gpu-52.0)<0.01,
            "Leitura e classificação HWiNFO (CPU Tctl/Tdie, DIMM mais quente, GPU core sem confundir VRAM com RAM)");

        var gpuOnly=FakeHWiNFO(0x53695748,
            new[]{"GPU [#0]: NVIDIA GeForce RTX 5070 Ti"},
            new[]{Tuple.Create(1,0u,"GPU Memory Junction Temperature","C",80.0),Tuple.Create(1,0u,"GPU Temperature","F",122.0)});
        var parsedF=Temperatures.ParseHWiNFO(gpuOnly);
        Check(parsedF.ram<0 && Math.Abs(parsedF.gpu-50.0)<0.01,"Conversão Fahrenheit e isolamento entre VRAM e RAM");

        var dead=FakeHWiNFO(0x44414544,new[]{"CPU"},new[]{Tuple.Create(1,0u,"CPU Package","C",60.0)});
        var parsedDead=Temperatures.ParseHWiNFO(dead);
        Check(parsedDead.cpu<0 && parsedDead.ram<0 && parsedDead.gpu<0,"Ignora memória compartilhada inativa (DEAD)");

        double zone=Temperatures.SelectThermalZone(new[]{
            new KeyValuePair<string,double>(@"\_TZ.THRM",41.0),
            new KeyValuePair<string,double>(@"\_TZ.CPUZ",59.5),
            new KeyValuePair<string,double>(@"\_TZ.BAD",0.0)
        });
        Check(Math.Abs(zone-59.5)<0.01,"Priorização de zona térmica da CPU");

        var sample=new Stats{
            cpu=0.34,ram=0.48,ramTotal=68719476736,vram=0.72,vramTotal=17179869184,
            gpuLoad="  ·  GPU 41%",
            processor="AMD Ryzen 9 9950X3D 16-Core Processor With Very Long Model Name",
            ramSpec="DDR5 · 6000 MT/s",
            gpu="NVIDIA GeForce RTX 5090 Founders Edition 32GB GDDR7",
            cpuTemp=74.2,ramTemp=42.0,gpuTemp=86.4
        };
        Display(sample);
        Check(meters[0].sub.Text==sample.processor && (string)meters[0].sub.ToolTip==sample.processor &&
            meters[0].sub.TextTrimming==TextTrimming.CharacterEllipsis,"Nome do processador com reticências e tooltip");
        Check(meters[2].sub.Text==sample.gpu && (string)meters[2].sub.ToolTip==sample.gpu &&
            meters[2].sub.TextTrimming==TextTrimming.CharacterEllipsis,"Nome da placa de vídeo com reticências e tooltip");
        Check(meters[0].tempBadge.Visibility==Visibility.Visible && meters[0].tempText.Text=="74°C" &&
            meters[1].tempBadge.Visibility==Visibility.Visible && meters[1].tempText.Text=="42°C" &&
            meters[2].tempBadge.Visibility==Visibility.Visible && meters[2].tempText.Text=="86°C",
            "Badges de temperatura visíveis em CPU, RAM e VRAM");
        Check(meters[2].switcher.Visibility==Visibility.Collapsed,"Seta de GPU oculta com apenas uma placa");

        var root=(FrameworkElement)win.Content;
        Picture("meters-all",root,984,704);
        Picture("meters-narrow",root,744,560);

        sample.gpus=new List<GpuStats>{
            new GpuStats{id="gpu-a",name="NVIDIA GeForce RTX 5090 Founders Edition 32GB GDDR7",vram=0.72,vramTotal=17179869184,temp=86.4,load="  ·  GPU 41%"},
            new GpuStats{id="gpu-b",name="AMD Radeon(TM) Graphics",vram=0.06,vramTotal=536870912,temp=43.0}
        };
        Display(sample);
        Check(meters[2].switcher.Visibility==Visibility.Visible && meters[2].switchText.Text=="1/2" &&
            Convert.ToString(meters[2].switcher.ToolTip).Contains("AMD Radeon(TM) Graphics"),
            "Seta visível com múltiplas GPUs e dica da próxima placa");
        Picture("gpu-1",root,984,704);
        Picture("gpu-narrow",root,744,560);

        meters[2].switcher.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Check(selectedGpu==1 && meters[2].switchText.Text=="2/2" && meters[2].sub.Text=="AMD Radeon(TM) Graphics" &&
            meters[2].tempText.Text=="43°C" && meters[2].note.Text.Contains("512 MB"),
            "Alternância para segunda GPU atualiza nome, VRAM e temperatura");
        Picture("gpu-2",root,984,704);

        meters[2].switcher.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
        Check(selectedGpu==0 && meters[2].switchText.Text=="1/2" && meters[2].sub.Text==sample.gpus[0].name,
            "Alternância cíclica retorna para a primeira GPU");

        sample.gpus.Clear();
        sample.cpuTemp=-1;sample.ramTemp=-1;sample.gpuTemp=-1;
        Display(sample);
        Check(meters[0].tempBadge.Visibility==Visibility.Collapsed &&
            meters[1].tempBadge.Visibility==Visibility.Collapsed &&
            meters[2].tempBadge.Visibility==Visibility.Collapsed,"Oculta badges quando temperatura indisponível");
        Check(Temperatures.IsPhysicalRenderGpu(0x0001) && Temperatures.IsPhysicalRenderGpu(0x0800) &&
            !Temperatures.IsPhysicalRenderGpu(0x0005) && !Temperatures.IsPhysicalRenderGpu(0x0041) &&
            !Temperatures.IsPhysicalRenderGpu(0x0002),"Filtro D3DKMT de GPUs físicas vs software e displays virtuais");
        var cards=VideoApps.HardwareCards();
        Console.WriteLine("GPUs DXGI detectadas: "+cards.Count);
        foreach(var c in cards) {
            uint flags=0; Temperatures.TryReadD3dAdapterType(c.low,c.high,out flags);
            double d3dTemp=Temperatures.ReadD3dGpu(c.low,c.high);
            Console.WriteLine("  - "+c.name+" ["+c.LuidKey+" flags=0x"+flags.ToString("X")+"] ("+Stats.Size(c.capacity)+") WDDM: "+(Temperatures.Valid(d3dTemp)?Stats.Temp(d3dTemp):"indisponível"));
        }
        foreach(var m in meters) {m.history.Clear();m.lastRatio=-1;}
        gpuHistories.Clear();selectedGpu=0;
        last=null;
    }
}
}
