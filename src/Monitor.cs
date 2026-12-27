using System;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;

namespace LumeDeck {
public class Stats {
    public double cpu=-1, ram=-1, vram=-1, ramTotal, vramTotal, dedicated=-1;
    public string processor="Processador", gpu="Placa de vídeo";
    public string gpuLoad="";
    public static string GiB(double bytes) {return (bytes/1073741824.0).ToString("0.#")+" GB";}
    public static string Percent(double ratio) {return ratio<0 ? "—" : Math.Min(100,100*ratio).ToString("0")+"%";}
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
    IntPtr gpu;
    bool initialized,ready;
    ulong lastTime,lastIdle;
    string processor,card="GPU indisponível";
    static void Query(string sql,Action<ManagementObject> row) {
        try {using(var search=new ManagementObjectSearcher(sql)) using(var set=search.Get())
            foreach(ManagementObject obj in set) using(obj) row(obj);
        } catch(Exception) {}
    }
    void Init() {
        processor=Convert.ToString(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\HARDWARE\DESCRIPTION\System\CentralProcessor\0","ProcessorNameString","CPU")).Trim();
        try {
            initialized=nvmlInit_v2()==0;
            if(initialized && nvmlDeviceGetHandleByIndex_v2(0,out gpu)==0) {
                var name=new StringBuilder(128);
                if(nvmlDeviceGetName(gpu,name,128)==0) card=name.ToString();
            }
        } catch(Exception) {gpu=IntPtr.Zero;}
        if(gpu==IntPtr.Zero) {
            var names=new System.Collections.Generic.List<string>();
            Query("SELECT Name FROM Win32_VideoController",o=>names.Add(Convert.ToString(o["Name"])));
            if(names.Count>0) card=String.Join(" • ",names);
        }
        ready=true;
    }
    public Stats Read() {
        if(!ready) Init();
        var s=new Stats{processor=processor,gpu=card};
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
        if(gpu!=IntPtr.Zero) try {
            Video v; Load load;
            if(nvmlDeviceGetMemoryInfo(gpu,out v)==0 && v.total>0) {
                s.vramTotal=v.total; s.vram=(double)v.used/v.total;
            }
            if(nvmlDeviceGetUtilizationRates(gpu,out load)==0) s.gpuLoad="  ·  GPU "+load.gpu+"%";
        } catch(EntryPointNotFoundException) {}
        if(s.vram<0) {
            Query("SELECT DedicatedUsage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUAdapterMemory",o=>{
                if(o["DedicatedUsage"]!=null)s.dedicated=Math.Max(s.dedicated,Convert.ToDouble(o["DedicatedUsage"]));
            });
        }
        return s;
    }
    public void Dispose() {if(initialized) nvmlShutdown(); initialized=false;}
}
}
