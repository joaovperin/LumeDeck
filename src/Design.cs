using System;
using System.Linq;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Runtime.InteropServices;

namespace LumeDeck {
public partial class Deck {
    static SolidColorBrush C(string hex) {
        var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); brush.Freeze(); return brush;
    }
    static Thickness Gap(double left,double top=0,double right=0,double bottom=0) {return new Thickness(left,top,right,bottom);}
    T El<T>(string name) where T:class {return (T)win.FindName(name);}
    static TextBlock Text(string value,double size=14,string color="#EDF0FC",bool strong=false) {
        return new TextBlock{Text=value,FontSize=size,Foreground=C(color),FontWeight=strong?FontWeights.SemiBold:FontWeights.Normal,
            VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis};
    }
    static TextBlock Hint(string value) {
        var t=Text(value,13,"#B7BDD1"); t.TextWrapping=TextWrapping.Wrap; t.Margin=Gap(0,6,0,14); return t;
    }
    static Border Box(UIElement inside,string bg="#191D29",int radius=13) {
        return new Border{Background=C(bg),BorderThickness=new Thickness(1),BorderBrush=C("#292E40"),CornerRadius=new CornerRadius(radius),Child=inside};
    }
    Button ButtonFor(string label,Action action,string style=null) {
        var b=new Button{Content=label};
        if(style!=null)b.Style=(Style)win.Resources[style];
        b.Click+=(s,e)=>action();return b;
    }
    static void Fade(UIElement target) {
        if(!SystemParameters.ClientAreaAnimation) return;
        target.BeginAnimation(UIElement.OpacityProperty,new DoubleAnimation(0.35,1,TimeSpan.FromMilliseconds(210)){FillBehavior=FillBehavior.Stop});
    }
    class Meter {
        public TextBlock value,note;
        public Polyline line;
        public FrameworkElement track;
        public Border bar;
        public Queue<double> history=new Queue<double>();
        public void Update(double ratio,string info) {
            value.Text=Stats.Percent(ratio); note.Text=info;
            if(ratio<0) return;
            if(history.Count==0) history.Enqueue(ratio);
            history.Enqueue(ratio);
            if(history.Count>32) history.Dequeue();
            var points=new PointCollection();int i=0;
            foreach(double v in history)points.Add(new Point(i++*84.0/(history.Count-1),33-32*Math.Min(1,v)));
            line.Points=points;
            bar.Width=Math.Max(0,track.ActualWidth*Math.Min(1,ratio));
        }
    }
    readonly List<Meter> meters=new List<Meter>();
    void MakeMeter(string label,string icon,string color) {
        var g=new Grid{Margin=Gap(17,13,17,15),Height=95};
        var head=new StackPanel{Orientation=Orientation.Horizontal,VerticalAlignment=VerticalAlignment.Top};
        var glyph=Text(icon,15,color);glyph.FontFamily=new FontFamily("Segoe MDL2 Assets");glyph.Margin=Gap(0,0,8);
        head.Children.Add(glyph);head.Children.Add(Text(label,13,"#CAD0E0",true));g.Children.Add(head);
        var m=new Meter(); m.value=Text("—",27,"#F3F5FC",true); m.value.Margin=Gap(0,-7); g.Children.Add(m.value);
        m.note=Text("Medindo…",12,"#ADB5CB"); m.note.VerticalAlignment=VerticalAlignment.Bottom;m.note.Margin=Gap(0,0,0,13);g.Children.Add(m.note);
        var plot=new Canvas{Width=86,Height=35,HorizontalAlignment=HorizontalAlignment.Right,VerticalAlignment=VerticalAlignment.Center,Margin=Gap(0,-18,0,0)};
        m.line=new Polyline{Stroke=C(color),StrokeThickness=1.8,StrokeLineJoin=PenLineJoin.Round}; plot.Children.Add(m.line);g.Children.Add(plot);
        m.bar=new Border{Height=4,CornerRadius=new CornerRadius(2),Background=C(color),HorizontalAlignment=HorizontalAlignment.Left,Width=0};
        m.track=new Border{Height=4,CornerRadius=new CornerRadius(2),Background=C("#32374A"),VerticalAlignment=VerticalAlignment.Bottom,Child=m.bar};g.Children.Add(m.track);
        var box=Box(g);box.Margin=Gap(6,0,6);El<System.Windows.Controls.Primitives.UniformGrid>("Meters").Children.Add(box);
        meters.Add(m);
    }
    readonly Dictionary<string,ImageSource> icons=new Dictionary<string,ImageSource>();
    ImageSource AppIcon(Entry e) {
        ImageSource image;
        if(icons.TryGetValue(e.target,out image)) return image;
        if(!e.Web && !e.Store && System.IO.File.Exists(e.PathName)) {
            try {
                using(var native=System.Drawing.Icon.ExtractAssociatedIcon(e.PathName)) {
                    if(native!=null) {
                        image=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(native.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());image.Freeze();
                    }
                }
            } catch(Exception) {}
        }
        icons[e.target]=image;return image;
    }
    UIElement TileIcon(Entry e) {
        var holder=Box(null,"#25293A",12);
        holder.Width=46;holder.Height=46;
        var image=AppIcon(e);
        if(e.group=="Terminal" || e.name=="Ollama" || e.name=="ChatGPT") {
            bool cli=e.group=="Terminal";
            var glyph=Text(cli?"›_":e.name=="ChatGPT"?"\uE8F2":"\uE968",cli?19:22,cli?"#CDBFFF":"#91E6D2",true);
            glyph.FontFamily=new FontFamily(cli?"Consolas":"Segoe MDL2 Assets");
            glyph.HorizontalAlignment=HorizontalAlignment.Center;
            holder.Child=glyph;
            holder.Background=C(cli?"#29243E":"#1C3536");
        }
        else if(image!=null) holder.Child=new Image{Source=image,Width=30,Height=30,Stretch=Stretch.Uniform};
        else {
            bool claude=e.name.StartsWith("Claude");
            var text=Text(claude?"✳":e.name.Substring(0,1).ToUpperInvariant(),23,claude?"#FFAF84":"#C5B3FF",true);
            text.HorizontalAlignment=HorizontalAlignment.Center;
            holder.Background=C(claude?"#412C2A":"#302949");holder.Child=text;
        }
        return holder;
    }
    static void DarkBar(Window window) {
        try {int on=1; DwmSetWindowAttribute(new System.Windows.Interop.WindowInteropHelper(window).Handle,20,ref on,4);}catch(Exception){}
    }
    [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd,int attr,ref int value,int size);
    void ShowSpecs(Stats s) {
        var panel=El<StackPanel>("Details");panel.Children.Clear();
        panel.Children.Add(Text("Hardware",23,"#F3F4FC",true));
        string[][] rows={ new[]{"Processador",s.processor+"  ·  "+Environment.ProcessorCount+" threads"},
            new[]{"Placa de vídeo",s.gpu+(s.vramTotal>0?"  ·  "+Stats.GiB(s.vramTotal)+" de VRAM":"")},
            new[]{"Memória RAM",Stats.GiB(s.ramTotal)+" utilizáveis pelo Windows"},
            new[]{"Sistema","Windows  ·  "+(Environment.Is64BitOperatingSystem?"64":"32")+" bits"} };
        foreach(var row in rows) {
            var dock=new DockPanel{Margin=Gap(18,16,18,16)};
            var key=Text(row[0],14,"#A8AFC6");key.Width=147;dock.Children.Add(key);
            var val=Text(row[1],14,"#F4F6FF",true);val.TextWrapping=TextWrapping.Wrap;dock.Children.Add(val);
            var box=Box(dock);box.Margin=Gap(0,10);panel.Children.Add(box);
        }
        panel.Children.Add(Hint("Métricas a cada 2 segundos com a janela visível. A VRAM usa a primeira GPU NVIDIA via NVML ou o maior uso dedicado entre as GPUs no Windows."));
    }
}
}
