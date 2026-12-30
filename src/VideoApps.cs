using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace LumeDeck {
internal sealed class VideoApps {
    internal class Card {
        public string name;
        public ulong capacity,shared;
        public uint vendor,low,high;
        public string LuidKey { get {return "0x"+high.ToString("X8")+"_0x"+low.ToString("X8");} }
    }
    internal class Usage {
        public string app;
        public Card card;
        public double bytes;
        public double Ratio { get {return bytes/card.capacity;} }
    }
    public List<Usage> heavy=new List<Usage>();
    public bool available,invalidUsage;

    // DXGI_ADAPTER_DESC1. The adapter LUID is shared with the Windows GPU counters.
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Desc {
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=128)] public string name;
        public uint vendor,device,subsys,revision;
        public UIntPtr video,system,shared;
        public uint low,high,flags;
    }
    [DllImport("dxgi.dll",ExactSpelling=true)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern int CreateDXGIFactory1(ref Guid iid,out IntPtr factory);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int EnumAdapters1(IntPtr factory,uint index,out IntPtr adapter);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int GetDesc1(IntPtr adapter,out Desc description);
    static T Method<T>(IntPtr instance,int slot) where T:class {
        var pointer=Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance),slot*IntPtr.Size);
        return (T)(object)Marshal.GetDelegateForFunctionPointer(pointer,typeof(T));
    }
    static Dictionary<string,Card> Cards() {
        var cards=new Dictionary<string,Card>(StringComparer.OrdinalIgnoreCase);
        var iid=new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); // IDXGIFactory1
        IntPtr factory;
        if(CreateDXGIFactory1(ref iid,out factory)<0)return cards;
        try {
            var next=Method<EnumAdapters1>(factory,12);
            for(uint i=0;;i++) {
                IntPtr adapter;
                if(next(factory,i,out adapter)<0)break;
                try {
                    Desc d;
                    if(Method<GetDesc1>(adapter,10)(adapter,out d)<0 || (d.flags&2)!=0 || d.video==UIntPtr.Zero)continue;
                    cards["0x"+d.high.ToString("X8")+"_0x"+d.low.ToString("X8")]=
                        new Card{name=d.name,capacity=d.video.ToUInt64(),low=d.low,high=d.high};
                } finally {Marshal.Release(adapter);}
            }
        } finally {Marshal.Release(factory);}
        return cards;
    }
    internal static List<Card> HardwareCards() {
        var list=new List<Card>();
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var iid=new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
        IntPtr factory;
        try {
            if(CreateDXGIFactory1(ref iid,out factory)<0) return list;
            try {
                var next=Method<EnumAdapters1>(factory,12);
                for(uint i=0;;i++) {
                    IntPtr adapter;
                    if(next(factory,i,out adapter)<0) break;
                    try {
                        Desc d;
                        if(Method<GetDesc1>(adapter,10)(adapter,out d)<0 || (d.flags&2)!=0) continue;
                        uint adapterType;
                        if(Temperatures.TryReadD3dAdapterType(d.low,d.high,out adapterType) && !Temperatures.IsPhysicalRenderGpu(adapterType)) continue;
                        var card=new Card{
                            name=(d.name??"").Trim(),
                            capacity=d.video.ToUInt64(),
                            shared=d.shared.ToUInt64(),
                            vendor=d.vendor,
                            low=d.low,
                            high=d.high
                        };
                        if(seen.Add(card.LuidKey)) list.Add(card);
                    } finally {Marshal.Release(adapter);}
                }
            } finally {Marshal.Release(factory);}
        } catch(Exception) {}
        return list.OrderByDescending(c=>c.capacity).ThenByDescending(c=>c.shared).ToList();
    }
    internal static Card PrimaryCard() {
        var cards=HardwareCards();
        return cards.Count>0?cards[0]:null;
    }

    static string AppPath(int pid) {
        try {
            using(var p=Process.GetProcessById(pid)) {
                try {return p.MainModule.FileName;}
                catch(System.ComponentModel.Win32Exception) {return p.ProcessName+".exe";}
            }
        } catch(Exception) {return "PID "+pid;}
    }
    static readonly Regex Counter=new Regex(@"^pid_(\d+)_luid_(0x[0-9a-f]{8}_0x[0-9a-f]{8})_phys_(\d+)$",RegexOptions.IgnoreCase);
    internal static VideoApps Analyze(Dictionary<string,Card> cards,Dictionary<string,ulong> counters,Func<int,string> identify) {
        var result=new VideoApps();
        var totals=new Dictionary<Card,Dictionary<string,Usage>>();
        var apps=new Dictionary<int,string>();
        foreach(var row in counters) {
            var match=Counter.Match(row.Key);
            int pid;Card card;
            if(!match.Success || !Int32.TryParse(match.Groups[1].Value,out pid) ||
                !cards.TryGetValue(match.Groups[2].Value,out card) || card.capacity==0)continue;
            result.available=true;
            if(row.Value==0 || pid==0)continue;
            if(!apps.ContainsKey(pid))apps[pid]=identify(pid);
            string key=apps[pid];
            if(!totals.ContainsKey(card))totals[card]=new Dictionary<string,Usage>(StringComparer.OrdinalIgnoreCase);
            var byPath=totals[card];
            if(!byPath.ContainsKey(key))byPath[key]=new Usage{app=System.IO.Path.GetFileName(key),card=card};
            byPath[key].bytes+=row.Value;
        }
        // Check the whole app after grouping. Never turn a broken counter into a 100% alert.
        foreach(var app in totals.Values.SelectMany(t=>t.Values)) {
            if(app.bytes>app.card.capacity)result.invalidUsage=true;
            else if(app.Ratio>0.5)result.heavy.Add(app);
        }
        result.heavy=result.heavy.OrderByDescending(t=>t.Ratio).ToList();
        return result;
    }
    public static VideoApps Read() {
        try {
            var cards=Cards();
            var counters=new Dictionary<string,ulong>(StringComparer.OrdinalIgnoreCase);
            // DedicatedUsage can grow well past physical VRAM (KB 4490156).
            // Only use local segments, never the shared/non-local memory counters.
            using(var search=new ManagementObjectSearcher("SELECT Name,LocalUsage FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUProcessMemory"))
            using(var rows=search.Get())foreach(ManagementObject row in rows)using(row) {
                if(row["LocalUsage"]!=null)counters[Convert.ToString(row["Name"])]=Convert.ToUInt64(row["LocalUsage"]);
            }
            return Analyze(cards,counters,AppPath);
        } catch(Exception) {return new VideoApps();}
    }
}
}
