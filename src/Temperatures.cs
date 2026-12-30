using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;

namespace LumeDeck {
internal struct TempReadings {
    public double cpu,ram,gpu;
    public static TempReadings Empty() {return new TempReadings{cpu=-1,ram=-1,gpu=-1};}
}
internal sealed class Temperatures {
    [StructLayout(LayoutKind.Sequential)] struct Luid {public uint low; public int high;}
    [StructLayout(LayoutKind.Sequential)] struct OpenAdapter {public Luid luid; public uint handle;}
    [StructLayout(LayoutKind.Sequential)] struct CloseAdapter {public uint handle;}
    [StructLayout(LayoutKind.Sequential)] struct QueryAdapter {public uint handle; public int type; public IntPtr data; public uint size;}
    [StructLayout(LayoutKind.Sequential)] struct PerfData {
        public uint index;
        public ulong memFreq,maxMemFreq,maxMemFreqOc,memBw,pcieBw;
        public uint fanRpm,power,temperature;
        public byte powerStateOverride;
    }
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("gdi32.dll")] static extern int D3DKMTOpenAdapterFromLuid(ref OpenAdapter arg);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref QueryAdapter arg);
    [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref CloseAdapter arg);

    const int KmtAdapterType=15;
    const int KmtAdapterPerfData=62;
    const uint HwinfoSignature=0x53695748; // 'HWiS'
    const int HwinfoTempType=1;
    static readonly TimeSpan RetryDelay=TimeSpan.FromSeconds(30);

    bool acpiChecked,acpiAvailable,perfZoneChecked,perfZoneAvailable,probeChecked,probeAvailable;
    DateTime nextHwinfo=DateTime.MinValue,nextLhm=DateTime.MinValue,nextOhm=DateTime.MinValue;
    bool lhmAvailable,ohmAvailable;

    public static bool Valid(double celsius) {return !double.IsNaN(celsius) && !double.IsInfinity(celsius) && celsius>=1.0 && celsius<=125.0;}

    public static bool TryReadD3dAdapterType(uint low,uint high,out uint flags) {
        flags=0;
        if(low==0 && high==0) return false;
        var open=new OpenAdapter{luid=new Luid{low=low,high=unchecked((int)high)}};
        try {
            if(D3DKMTOpenAdapterFromLuid(ref open)!=0 || open.handle==0) return false;
            try {
                IntPtr ptr=Marshal.AllocHGlobal(4);
                try {
                    Marshal.WriteInt32(ptr,0);
                    var query=new QueryAdapter{handle=open.handle,type=KmtAdapterType,data=ptr,size=4};
                    if(D3DKMTQueryAdapterInfo(ref query)!=0) return false;
                    flags=unchecked((uint)Marshal.ReadInt32(ptr));
                    return true;
                } finally {Marshal.FreeHGlobal(ptr);}
            } finally {
                var close=new CloseAdapter{handle=open.handle};
                D3DKMTCloseAdapter(ref close);
            }
        } catch(Exception) {return false;}
    }

    public static bool IsPhysicalRenderGpu(uint flags) {
        // D3DKMT_ADAPTERTYPE: bit 0 RenderSupported, bit 2 SoftwareDevice, bit 6 IndirectDisplayDevice, bit 11 ComputeOnly
        if((flags & 0x04)!=0) return false;
        if((flags & 0x40)!=0) return false;
        return (flags & 0x0801)!=0;
    }

    public static double ReadD3dGpu(uint low,uint high) {
        if(low==0 && high==0) return -1;
        var open=new OpenAdapter{luid=new Luid{low=low,high=unchecked((int)high)}};
        try {
            if(D3DKMTOpenAdapterFromLuid(ref open)!=0 || open.handle==0) return -1;
            try {
                int size=Marshal.SizeOf(typeof(PerfData));
                IntPtr ptr=Marshal.AllocHGlobal(size);
                try {
                    for(int i=0;i<size;i++) Marshal.WriteByte(ptr,i,0);
                    var query=new QueryAdapter{handle=open.handle,type=KmtAdapterPerfData,data=ptr,size=(uint)size};
                    if(D3DKMTQueryAdapterInfo(ref query)!=0) return -1;
                    var perf=(PerfData)Marshal.PtrToStructure(ptr,typeof(PerfData));
                    if(perf.temperature==0) return -1;
                    double c=perf.temperature/10.0;
                    return Valid(c)?c:-1;
                } finally {Marshal.FreeHGlobal(ptr);}
            } finally {
                var close=new CloseAdapter{handle=open.handle};
                D3DKMTCloseAdapter(ref close);
            }
        } catch(Exception) {return -1;}
    }

    static string ReadZString(byte[] data,int offset,int maxLen) {
        int end=offset,limit=Math.Min(data.Length,offset+maxLen);
        while(end<limit && data[end]!=0) end++;
        if(end<=offset) return "";
        return Encoding.Default.GetString(data,offset,end-offset).Trim();
    }

    internal static TempReadings ParseHWiNFO(byte[] data) {
        var result=TempReadings.Empty();
        if(data==null || data.Length<44) return result;
        if(BitConverter.ToUInt32(data,0)!=HwinfoSignature) return result;
        uint sensorOff=BitConverter.ToUInt32(data,20);
        uint sensorSize=BitConverter.ToUInt32(data,24);
        uint sensorCount=BitConverter.ToUInt32(data,28);
        uint readOff=BitConverter.ToUInt32(data,32);
        uint readSize=BitConverter.ToUInt32(data,36);
        uint readCount=BitConverter.ToUInt32(data,40);
        if(sensorSize<264 || readSize<316 || sensorCount>1024 || readCount>16384) return result;
        if((long)sensorOff+(long)sensorSize*sensorCount>data.Length) return result;
        if((long)readOff+(long)readSize*readCount>data.Length) return result;

        var sensors=new string[sensorCount];
        for(uint i=0;i<sensorCount;i++) {
            int pos=(int)(sensorOff+i*sensorSize);
            sensors[i]=ReadZString(data,pos+8,128);
        }
        int cpuBest=0,ramBest=0,gpuBest=0;
        for(uint i=0;i<readCount;i++) {
            int pos=(int)(readOff+i*readSize);
            if(BitConverter.ToInt32(data,pos)!=HwinfoTempType) continue;
            uint sIdx=BitConverter.ToUInt32(data,pos+4);
            if(sIdx>=sensorCount) continue;
            string label=ReadZString(data,pos+12,128);
            string unit=ReadZString(data,pos+268,16);
            double val=BitConverter.ToDouble(data,pos+284);
            if(unit.IndexOf('F')>=0 && unit.IndexOf('C')<0) val=(val-32.0)*5.0/9.0;
            if(!Valid(val)) continue;
            Classify(sensors[sIdx],label,val,ref result.cpu,ref cpuBest,ref result.ram,ref ramBest,ref result.gpu,ref gpuBest);
        }
        return result;
    }

    static bool HasAny(string text,params string[] tokens) {
        foreach(string t in tokens) if(text.IndexOf(t,StringComparison.Ordinal)>=0) return true;
        return false;
    }

    internal static void Classify(string parent,string label,double val,
        ref double cpu,ref int cpuBest,ref double ram,ref int ramBest,ref double gpu,ref int gpuBest) {
        if(!Valid(val)) return;
        string p=(parent??"").ToLowerInvariant();
        string l=(label??"").ToLowerInvariant();
        string both=p+" "+l;

        // GPU
        int gs=0;
        if(HasAny(p,"gpu","nvidia","geforce","radeon","arc","atigpu","nvidiagpu","gpu-nvidia","gpu-amd","gpu-intel") || l.StartsWith("gpu")) {
            if(!HasAny(l,"vrm","vr ","power","ambient","limit","throttle","hotspot","hot spot","memory","junction","vram")) {
                if(l=="gpu temperature" || l=="gpu core" || l=="gpu thermal diode" || l=="gpu") gs=100;
                else if(HasAny(l,"core","edge","die","temp")) gs=85;
                else gs=70;
            } else if(HasAny(l,"hot spot","hotspot")) gs=40;
        }
        if(gs>gpuBest || (gs>0 && gs==gpuBest && val>gpu)) {gpuBest=gs; gpu=val;}

        // RAM / DIMM (exclude GPU memory/VRAM and storage/VRM)
        int rs=0;
        bool isGpuSensor=HasAny(both,"gpu","vram","gddr","hbm","nvidia","geforce","radeon");
        if(!isGpuSensor && !HasAny(both,"nvme","ssd","hdd","drive","vrm","vr ","cpu")) {
            if(HasAny(p,"/ram","/memory","dimm","ddr","spd") || HasAny(l,"dimm","spd","dram","ddr","ram temp","memory temp")) {
                if(HasAny(l,"dimm","spd","dram","ddr","memory","ram")) rs=100;
                else rs=80;
            }
        }
        if(rs>ramBest || (rs>0 && rs==ramBest && val>ram)) {ramBest=rs; ram=val;}

        // CPU
        int cs=0;
        if(!isGpuSensor && !HasAny(both,"dimm","spd","dram","nvme","ssd","hdd","drive","pch","chipset","vrm","mos","ambient","water","liquid","aux","systin")) {
            bool cpuCtx=HasAny(p,"cpu","ryzen","intel","amd","processor","enhanced","/intelcpu","/amdcpu") || HasAny(l,"cpu","tctl","tdie","package","ccd");
            if(cpuCtx) {
                if(HasAny(l,"tctl/tdie","cpu package","core package")) cs=100;
                else if(l=="package" || HasAny(l,"tdie","tctl")) cs=90;
                else if(l=="cpu" || l=="cpu temperature" || l=="core average" || l=="core max" || l=="core (tctl/tdie)") cs=85;
                else if(HasAny(l,"ccd1","ccd","cpu core","core #0","core 0")) cs=70;
                else if(HasAny(l,"cpu") && !HasAny(l,"socket","fan","peci")) cs=60;
                else if(HasAny(l,"socket","peci","core")) cs=45;
            }
        }
        if(cs>cpuBest || (cs>0 && cs==cpuBest && val>cpu)) {cpuBest=cs; cpu=val;}
    }

    TempReadings ReadHWiNFO() {
        var now=DateTime.UtcNow;
        if(now<nextHwinfo) return TempReadings.Empty();
        try {
            using(var mmf=MemoryMappedFile.OpenExisting(@"Global\HWiNFO_SENS_SM2",MemoryMappedFileRights.Read))
            using(var view=mmf.CreateViewAccessor(0,0,MemoryMappedFileAccess.Read)) {
                var head=new byte[44];
                view.ReadArray(0,head,0,44);
                if(BitConverter.ToUInt32(head,0)!=HwinfoSignature) {nextHwinfo=now+RetryDelay; return TempReadings.Empty();}
                long sEnd=(long)BitConverter.ToUInt32(head,20)+(long)BitConverter.ToUInt32(head,24)*BitConverter.ToUInt32(head,28);
                long rEnd=(long)BitConverter.ToUInt32(head,32)+(long)BitConverter.ToUInt32(head,36)*BitConverter.ToUInt32(head,40);
                long total=Math.Max(sEnd,rEnd);
                if(total<44 || total>4*1024*1024) {nextHwinfo=now+RetryDelay; return TempReadings.Empty();}
                var buf=new byte[total];
                view.ReadArray(0,buf,0,(int)total);
                return ParseHWiNFO(buf);
            }
        } catch(Exception) {
            nextHwinfo=now+RetryDelay;
            return TempReadings.Empty();
        }
    }

    TempReadings ReadHardwareMonitorWmi(string ns,ref DateTime nextTry,ref bool available) {
        var now=DateTime.UtcNow;
        if(!available && now<nextTry) return TempReadings.Empty();
        var result=TempReadings.Empty();
        int cpuBest=0,ramBest=0,gpuBest=0;
        try {
            using(var search=new ManagementObjectSearcher(ns,"SELECT Name, Parent, Value FROM Sensor WHERE SensorType='Temperature'"))
            using(var set=search.Get()) {
                bool any=false;
                foreach(ManagementObject obj in set) using(obj) {
                    any=true;
                    if(obj["Value"]==null) continue;
                    double val=Convert.ToDouble(obj["Value"]);
                    Classify(Convert.ToString(obj["Parent"]),Convert.ToString(obj["Name"]),val,
                        ref result.cpu,ref cpuBest,ref result.ram,ref ramBest,ref result.gpu,ref gpuBest);
                }
                available=any;
                if(!any) nextTry=now+RetryDelay;
            }
        } catch(Exception) {
            available=false;
            nextTry=now+RetryDelay;
        }
        return result;
    }

    internal static double SelectThermalZone(IEnumerable<KeyValuePair<string,double>> zones) {
        double best=-1; int bestScore=0;
        foreach(var z in zones) {
            if(!Valid(z.Value)) continue;
            string name=(z.Key??"").ToLowerInvariant();
            int score=10;
            if(HasAny(name,"cpu","proc","pkg","tcpu")) score=100;
            else if(HasAny(name,"tz0","tz00","thrm","thm0")) score=50;
            if(score>bestScore || (score==bestScore && z.Value>best)) {bestScore=score; best=z.Value;}
        }
        return best;
    }

    double ReadPerfThermalZone() {
        if(perfZoneChecked && !perfZoneAvailable) return -1;
        perfZoneChecked=true;
        var list=new List<KeyValuePair<string,double>>();
        try {
            using(var search=new ManagementObjectSearcher("SELECT Name, HighPrecisionTemperature, Temperature FROM Win32_PerfFormattedData_Counters_ThermalZoneInformation"))
            using(var set=search.Get()) foreach(ManagementObject obj in set) using(obj) {
                double c=-1;
                if(obj["HighPrecisionTemperature"]!=null) {
                    double hp=Convert.ToDouble(obj["HighPrecisionTemperature"]);
                    if(hp>2731) c=hp/10.0-273.15;
                }
                if(!Valid(c) && obj["Temperature"]!=null) {
                    double k=Convert.ToDouble(obj["Temperature"]);
                    if(k>273) c=k-273.15;
                }
                if(Valid(c)) list.Add(new KeyValuePair<string,double>(Convert.ToString(obj["Name"]),c));
            }
        } catch(Exception) {}
        perfZoneAvailable=list.Count>0;
        return SelectThermalZone(list);
    }

    double ReadAcpiThermalZone() {
        if(acpiChecked && !acpiAvailable) return -1;
        acpiChecked=true;
        var list=new List<KeyValuePair<string,double>>();
        try {
            using(var search=new ManagementObjectSearcher(@"root\WMI","SELECT InstanceName, CurrentTemperature FROM MSAcpi_ThermalZoneTemperature"))
            using(var set=search.Get()) foreach(ManagementObject obj in set) using(obj) {
                if(obj["CurrentTemperature"]==null) continue;
                double c=Convert.ToDouble(obj["CurrentTemperature"])/10.0-273.15;
                if(Valid(c)) list.Add(new KeyValuePair<string,double>(Convert.ToString(obj["InstanceName"]),c));
            }
        } catch(Exception) {}
        acpiAvailable=list.Count>0;
        return SelectThermalZone(list);
    }

    void ReadTemperatureProbes(ref TempReadings target) {
        if(probeChecked && !probeAvailable) return;
        probeChecked=true;
        bool any=false;
        int cpuBest=target.cpu>=0?100:0,ramBest=target.ram>=0?100:0,gpuBest=target.gpu>=0?100:0;
        try {
            using(var search=new ManagementObjectSearcher("SELECT Name, Description, CurrentReading FROM Win32_TemperatureProbe"))
            using(var set=search.Get()) foreach(ManagementObject obj in set) using(obj) {
                if(obj["CurrentReading"]==null) continue;
                double c=Convert.ToDouble(obj["CurrentReading"])/10.0;
                if(!Valid(c)) continue;
                any=true;
                Classify(Convert.ToString(obj["Description"]),Convert.ToString(obj["Name"]),c,
                    ref target.cpu,ref cpuBest,ref target.ram,ref ramBest,ref target.gpu,ref gpuBest);
            }
        } catch(Exception) {}
        probeAvailable=any;
    }

    static void Merge(ref TempReadings dst,TempReadings src) {
        if(dst.cpu<0 && Valid(src.cpu)) dst.cpu=src.cpu;
        if(dst.ram<0 && Valid(src.ram)) dst.ram=src.ram;
        if(dst.gpu<0 && Valid(src.gpu)) dst.gpu=src.gpu;
    }

    public TempReadings Read(double nvmlGpuTemp,uint gpuLow,uint gpuHigh) {
        var r=TempReadings.Empty();
        if(Valid(nvmlGpuTemp)) r.gpu=nvmlGpuTemp;
        if(r.gpu<0) r.gpu=ReadD3dGpu(gpuLow,gpuHigh);

        Merge(ref r,ReadHWiNFO());
        if(r.cpu<0 || r.ram<0 || r.gpu<0)
            Merge(ref r,ReadHardwareMonitorWmi(@"root\LibreHardwareMonitor",ref nextLhm,ref lhmAvailable));
        if(r.cpu<0 || r.ram<0 || r.gpu<0)
            Merge(ref r,ReadHardwareMonitorWmi(@"root\OpenHardwareMonitor",ref nextOhm,ref ohmAvailable));

        if(r.cpu<0) r.cpu=ReadPerfThermalZone();
        if(r.cpu<0) r.cpu=ReadAcpiThermalZone();
        if(r.cpu<0 || r.ram<0) ReadTemperatureProbes(ref r);
        return r;
    }
}
}
