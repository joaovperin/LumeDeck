using System;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace LumeDeck {
public class Stats {
    public double cpu=-1, ram=-1, vram=-1, ramTotal, vramTotal, dedicated=-1;
    public double cpuTemp=-1, ramTemp=-1, gpuTemp=-1;
    public string processor="Processador", gpu="Placa de vídeo", ramSpec="Memória do sistema";
    public string gpuLoad="";
    public static string GiB(double bytes) {return (bytes/1073741824.0).ToString("0.#")+" GB";}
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
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint index,out IntPtr device);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetName(IntPtr device,StringBuilder name,uint capacity);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetMemoryInfo(IntPtr device,out Video mem);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr device,out Load load);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr device,uint sensorType,out uint temp);

    readonly Temperatures temperatures=new Temperatures();
    IntPtr gpu;
    uint gpuLow,gpuHigh;
    bool initialized,ready;
    ulong lastTime,lastIdle;
    string processor="Processador",card="GPU indisponível",ramSpec="Memória do sistema";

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

        var primary=VideoApps.PrimaryCard();
        if(primary!=null) {gpuLow=primary.low; gpuHigh=primary.high;}
        try {
            initialized=nvmlInit_v2()==0;
            if(initialized && nvmlDeviceGetHandleByIndex_v2(0,out gpu)==0) {
                var name=new StringBuilder(128);
                if(nvmlDeviceGetName(gpu,name,128)==0) card=CleanName(name.ToString(),card);
            }
        } catch(Exception) {gpu=IntPtr.Zero;}
        if(gpu==IntPtr.Zero) {
            if(primary!=null && !String.IsNullOrWhiteSpace(primary.name)) card=CleanName(primary.name,card);
            else {
                var names=new System.Collections.Generic.List<string>();
                Query("SELECT Name FROM Win32_VideoController",o=>{
                    string n=CleanName(Convert.ToString(o["Name"]),"");
                    if(n.Length>0) names.Add(n);
                });
                if(names.Count>0) card=String.Join(" • ",names);
            }
        }
        ready=true;
    }
    public Stats Read() {
        if(!ready) Init();
        var s=new Stats{processor=processor,gpu=card,ramSpec=ramSpec};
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
        double nvmlTemp=-1;
        if(gpu!=IntPtr.Zero) try {
            Video v; Load load; uint temp;
            if(nvmlDeviceGetMemoryInfo(gpu,out v)==0 && v.total>0) {
                s.vramTotal=v.total; s.vram=(double)v.used/v.total;
            }
            if(nvmlDeviceGetUtilizationRates(gpu,out load)==0) s.gpuLoad="  ·  GPU "+load.gpu+"%";
            if(nvmlDeviceGetTemperature(gpu,0,out temp)==0) nvmlTemp=temp;
        } catch(EntryPointNotFoundException) {}
        if(s.vram<0) {
            Query("SELECT DedicatedUsage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUAdapterMemory",o=>{
                if(o["DedicatedUsage"]!=null)s.dedicated=Math.Max(s.dedicated,Convert.ToDouble(o["DedicatedUsage"]));
            });
        }
        var temps=temperatures.Read(nvmlTemp,gpuLow,gpuHigh);
        s.cpuTemp=temps.cpu; s.ramTemp=temps.ram; s.gpuTemp=temps.gpu;
        return s;
    }
    public void Dispose() {if(initialized) nvmlShutdown(); initialized=false;}
}
}
