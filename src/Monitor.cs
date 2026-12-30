using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace LumeDeck {
public class GpuStats {
    public string id="";
    public string name="Placa de vídeo";
    public double vram=-1, vramTotal, dedicated=-1, temp=-1;
    public string load="";
}
public class Stats {
    public double cpu=-1, ram=-1, vram=-1, ramTotal, vramTotal, dedicated=-1;
    public double cpuTemp=-1, ramTemp=-1, gpuTemp=-1;
    public string processor="Processador", gpu="Placa de vídeo", ramSpec="Memória do sistema";
    public string gpuLoad="";
    public List<GpuStats> gpus=new List<GpuStats>();
    public static string GiB(double bytes) {return (bytes/1073741824.0).ToString("0.#")+" GB";}
    public static string Size(double bytes) {
        if(bytes>0 && bytes<1073741824.0) return Math.Max(1,Math.Round(bytes/1048576.0)).ToString("0")+" MB";
        return GiB(bytes);
    }
    public static string Percent(double ratio) {return ratio<0 ? "—" : Math.Min(100,100*ratio).ToString("0")+"%";}
    public static string Temp(double celsius) {return Temperatures.Valid(celsius) ? Math.Round(celsius).ToString("0")+"°C" : "";}
}
public sealed class Monitor : IDisposable {
    [StructLayout(LayoutKind.Sequential)] struct Memory {
        public uint size,load;
        public ulong total,free,page,pageFree,virt,virtFree,extended;
    }
    [StructLayout(LayoutKind.Sequential)] struct Video {public ulong total, free, used;}
    [StructLayout(LayoutKind.Sequential)] struct Load {public uint gpu, memory;}
    [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out ulong idle,out ulong kernel,out ulong user);
    [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Memory mem);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlInit_v2();
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlShutdown();
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetCount_v2(out uint count);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index,out IntPtr device);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetName(IntPtr device,StringBuilder name,uint capacity);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetMemoryInfo(IntPtr device,out Video mem);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr device,out Load load);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr device,uint sensorType,out uint temp);

    class Adapter {
        public string id,name,luidKey;
        public ulong capacity,shared;
        public uint low,high;
        public IntPtr nvml;
    }
    struct AdapterMem { public double dedicated,shared; }
    static readonly Regex AdapterLuid=new Regex(@"luid_(0x[0-9a-f]{8}_0x[0-9a-f]{8})_phys_\d+",RegexOptions.IgnoreCase);

    readonly Temperatures temperatures=new Temperatures();
    readonly List<Adapter> adapters=new List<Adapter>();
    bool initialized,ready;
    ulong lastTime,lastIdle;
    string processor="Processador",ramSpec="Memória do sistema";

    static void Query(string sql,Action<ManagementObject> row) {
        try {using(var search=new ManagementObjectSearcher(sql)) using(var set=search.Get())
            foreach(ManagementObject obj in set) using(obj) row(obj);
        } catch(Exception) {}
    }
    internal static string CleanName(string raw,string fallback) {
        if(String.IsNullOrWhiteSpace(raw)) return fallback;
        return Regex.Replace(raw.Trim(),@"\s+"," ");
    }
    internal static string FormatRamSpec(int smbiosType,int memoryType,int speed) {
        int code=smbiosType>0?smbiosType:memoryType;
        string kind=null;
        switch(code) {
            case 20: kind="DDR"; break;
            case 21: kind="DDR2"; break;
            case 24: kind="DDR3"; break;
            case 26: kind="DDR4"; break;
            case 27: kind="LPDDR"; break;
            case 28: kind="LPDDR2"; break;
            case 29: kind="LPDDR3"; break;
            case 30: kind="LPDDR4"; break;
            case 34: kind="DDR5"; break;
            case 35: kind="LPDDR5"; break;
        }
        if(kind!=null && speed>0) return kind+" · "+speed+" MT/s";
        if(kind!=null) return kind;
        if(speed>0) return speed+" MT/s";
        return "Memória do sistema";
    }
    internal static string ExtractLuid(string instanceName) {
        if(String.IsNullOrEmpty(instanceName)) return null;
        var m=AdapterLuid.Match(instanceName);
        return m.Success?m.Groups[1].Value.ToUpperInvariant():null;
    }
    void Init() {
        processor=CleanName(Convert.ToString(Microsoft.Win32.Registry.GetValue(
            @"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString","")),"Processador");
        int smbios=0,memType=0,speed=0;
        Query("SELECT SMBIOSMemoryType, MemoryType, ConfiguredClockSpeed, Speed FROM Win32_PhysicalMemory",o=>{
            if(o["SMBIOSMemoryType"]!=null) smbios=Math.Max(smbios,Convert.ToInt32(o["SMBIOSMemoryType"]));
            if(o["MemoryType"]!=null) memType=Math.Max(memType,Convert.ToInt32(o["MemoryType"]));
            if(o["ConfiguredClockSpeed"]!=null) speed=Math.Max(speed,Convert.ToInt32(o["ConfiguredClockSpeed"]));
            if(speed==0 && o["Speed"]!=null) speed=Math.Max(speed,Convert.ToInt32(o["Speed"]));
        });
        ramSpec=FormatRamSpec(smbios,memType,speed);

        var nvmlDevices=new List<KeyValuePair<string,IntPtr>>();
        try {
            initialized=nvmlInit_v2()==0;
            uint count=0;
            if(initialized) {
                if(nvmlDeviceGetCount_v2(out count)!=0) count=1;
                for(uint i=0;i<count;i++) {
                    IntPtr handle;
                    if(nvmlDeviceGetHandleByIndex_v2(i,out handle)!=0) continue;
                    var name=new StringBuilder(128);
                    string n=nvmlDeviceGetName(handle,name,128)==0?CleanName(name.ToString(),"NVIDIA GPU"):"NVIDIA GPU";
                    nvmlDevices.Add(new KeyValuePair<string,IntPtr>(n,handle));
                }
            }
        } catch(Exception) {}

        var usedNvml=new HashSet<int>();
        var hwCards=VideoApps.HardwareCards();
        foreach(var card in hwCards) {
            string name=CleanName(card.name,"Placa de vídeo");
            IntPtr handle=IntPtr.Zero;
            if(card.vendor==0x10DE && nvmlDevices.Count>0) {
                int match=-1;
                for(int i=0;i<nvmlDevices.Count;i++) {
                    if(usedNvml.Contains(i)) continue;
                    if(String.Equals(nvmlDevices[i].Key,name,StringComparison.OrdinalIgnoreCase)) {match=i; break;}
                }
                if(match<0) {
                    for(int i=0;i<nvmlDevices.Count;i++) if(!usedNvml.Contains(i)) {match=i; break;}
                }
                if(match>=0) {
                    usedNvml.Add(match);
                    handle=nvmlDevices[match].Value;
                    name=nvmlDevices[match].Key;
                }
            }
            adapters.Add(new Adapter{
                id=card.LuidKey,luidKey=card.LuidKey,name=name,
                capacity=card.capacity,shared=card.shared,low=card.low,high=card.high,nvml=handle
            });
        }
        for(int i=0;i<nvmlDevices.Count;i++) {
            if(usedNvml.Contains(i)) continue;
            adapters.Insert(0,new Adapter{id="nvml-"+i,name=nvmlDevices[i].Key,nvml=nvmlDevices[i].Value});
        }
        if(adapters.Count==0) {
            var names=new List<string>();
            Query("SELECT Name FROM Win32_VideoController",o=>{
                string n=CleanName(Convert.ToString(o["Name"]),"");
                if(n.Length>0) names.Add(n);
            });
            adapters.Add(new Adapter{id="gpu-0",name=names.Count>0?String.Join(" • ",names):"GPU indisponível"});
        }
        ready=true;
    }
    Dictionary<string,AdapterMem> ReadAdapterMemory() {
        var map=new Dictionary<string,AdapterMem>(StringComparer.OrdinalIgnoreCase);
        Query("SELECT Name, DedicatedUsage, SharedUsage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUAdapterMemory",o=>{
            string luid=ExtractLuid(Convert.ToString(o["Name"]));
            double ded=o["DedicatedUsage"]!=null?Convert.ToDouble(o["DedicatedUsage"]):-1;
            double sh=o["SharedUsage"]!=null?Convert.ToDouble(o["SharedUsage"]):-1;
            if(luid==null) {
                AdapterMem cur;
                map.TryGetValue("*",out cur);
                cur.dedicated=Math.Max(cur.dedicated,ded);
                cur.shared=Math.Max(cur.shared,sh);
                map["*"]=cur;
                return;
            }
            AdapterMem prev;
            if(map.TryGetValue(luid,out prev)) {
                prev.dedicated=Math.Max(prev.dedicated,ded);
                prev.shared=Math.Max(prev.shared,sh);
                map[luid]=prev;
            } else map[luid]=new AdapterMem{dedicated=ded,shared=sh};
        });
        return map;
    }
    public Stats Read() {
        if(!ready) Init();
        var s=new Stats{processor=processor,ramSpec=ramSpec};
        ulong idle,kernel,user;
        if(GetSystemTimes(out idle,out kernel,out user)) {
            var time=kernel+user;
            if(lastTime!=0 && time>lastTime && idle>=lastIdle)
                s.cpu=Math.Max(0,1.0-(double)(idle-lastIdle)/(time-lastTime));
            lastTime=time; lastIdle=idle;
        }
        var mem=new Memory{size=(uint)Marshal.SizeOf(typeof(Memory))};
        if(GlobalMemoryStatusEx(ref mem) && mem.total>0) {
            s.ramTotal=mem.total; s.ram=1.0-(double)mem.free/mem.total;
        }

        Dictionary<string,AdapterMem> winMem=null;
        bool needWinMem=adapters.Any(a=>a.nvml==IntPtr.Zero);
        if(needWinMem) winMem=ReadAdapterMemory();

        double primaryNvmlTemp=-1;
        uint primaryLow=0,primaryHigh=0;
        for(int i=0;i<adapters.Count;i++) {
            var a=adapters[i];
            var g=new GpuStats{id=a.id,name=a.name,vramTotal=a.capacity};
            double nvmlTemp=-1;
            if(a.nvml!=IntPtr.Zero) try {
                Video v; Load load; uint temp;
                if(nvmlDeviceGetMemoryInfo(a.nvml,out v)==0 && v.total>0) {
                    g.vramTotal=v.total; g.vram=(double)v.used/v.total;
                }
                if(nvmlDeviceGetUtilizationRates(a.nvml,out load)==0) g.load="  ·  GPU "+load.gpu+"%";
                if(nvmlDeviceGetTemperature(a.nvml,0,out temp)==0) nvmlTemp=temp;
            } catch(EntryPointNotFoundException) {}

            if(g.vram<0 && winMem!=null) {
                AdapterMem am;
                if(a.luidKey!=null && winMem.TryGetValue(a.luidKey,out am)) {
                    if(a.capacity>0 && am.dedicated>=0) {
                        if(am.dedicated<=a.capacity) {g.vramTotal=a.capacity; g.vram=am.dedicated/a.capacity;}
                        else {g.vramTotal=a.capacity; g.dedicated=am.dedicated;}
                    } else if(a.shared>0 && am.shared>=0) {
                        g.vramTotal=a.shared; g.vram=Math.Min(1.0,am.shared/a.shared); g.load="  ·  Compartilhada";
                    } else if(am.dedicated>=0) g.dedicated=am.dedicated;
                } else if(winMem.TryGetValue("*",out am) && am.dedicated>=0) {
                    g.dedicated=am.dedicated;
                }
            }

            if(Temperatures.Valid(nvmlTemp)) g.temp=nvmlTemp;
            else if(a.low!=0 || a.high!=0) g.temp=Temperatures.ReadD3dGpu(a.low,a.high);

            if(i==0) {primaryNvmlTemp=g.temp; primaryLow=a.low; primaryHigh=a.high;}
            s.gpus.Add(g);
        }

        var temps=temperatures.Read(primaryNvmlTemp,primaryLow,primaryHigh);
        s.cpuTemp=temps.cpu; s.ramTemp=temps.ram;
        if(s.gpus.Count>0) {
            if(s.gpus[0].temp<0 && Temperatures.Valid(temps.gpu)) s.gpus[0].temp=temps.gpu;
            var primary=s.gpus[0];
            s.gpu=primary.name;
            s.vram=primary.vram;
            s.vramTotal=primary.vramTotal;
            s.dedicated=primary.dedicated;
            s.gpuTemp=primary.temp;
            s.gpuLoad=primary.load;
        }
        return s;
    }
    public void Dispose() {if(initialized) nvmlShutdown(); initialized=false;}
}
}
