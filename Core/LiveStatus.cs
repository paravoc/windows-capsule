using NAudio.CoreAudioApi;
using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using Forms = System.Windows.Forms;

namespace DynamicIsland.Core;

internal sealed record Readout(bool Mic, bool Camera, bool Muted, int Volume, bool Silent, string Speakers,
    string Input, double Download, double Upload, int Cpu, int Ram, int Battery, bool Power, string Program,
    string Layout, bool Caps, bool Fullscreen, string[] Drives)
{
    internal static readonly Readout Empty = new(false,false,false,-1,false,"","",0,0,0,0,-1,false,"","",false,false,[]);
    internal uint GamePid { get; init; }
    internal int? ReportedFps { get; init; }
    internal int? ReportedPing { get; init; }
    internal bool Vpn { get; init; }
    internal CaptureStatus Capture { get; init; } = CaptureStatus.Empty;
}

internal sealed partial class LiveStatus : IDisposable
{
    [StructLayout(LayoutKind.Sequential)] struct Mem { public uint Size, Load; public ulong Total, Free, Page, Available, Virt, AvailVirt, Extended; }
    [StructLayout(LayoutKind.Sequential)] struct Box { public int Left,Top,Right,Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct Last { public uint Size, At; }
    [DllImport("kernel32")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
    [DllImport("kernel32")] static extern bool GlobalMemoryStatusEx(ref Mem data);
    [DllImport("user32")] static extern nint GetForegroundWindow();
    [DllImport("user32")] static extern int GetWindowLongW(nint hwnd,int index);
    [DllImport("user32")] static extern bool GetWindowRect(nint h, out Box rect);
    [DllImport("user32")] static extern uint GetWindowThreadProcessId(nint h, out uint pid);
    [DllImport("user32")] static extern nint GetKeyboardLayout(uint tid);
    [DllImport("user32")] static extern bool GetLastInputInfo(ref Last last);
    [DllImport("user32")] static extern short GetKeyState(int key);
    [DllImport("user32",CharSet=CharSet.Unicode)] static extern int GetClassName(nint h, System.Text.StringBuilder value, int capacity);
    private long idle0, total0, last;
    private readonly Dictionary<string,(long rx,long tx)> traffic = new();
    internal static bool Adjust(bool input, int? percent = null)
    {
        try
        {
            using var audio = new MMDeviceEnumerator();
            using var device = audio.GetDefaultAudioEndpoint(input ? DataFlow.Capture : DataFlow.Render,
                input ? Role.Communications : Role.Multimedia);
            var vol = device.AudioEndpointVolume;
            if (percent is int level) vol.MasterVolumeLevelScalar = Math.Clamp(level,0,100)/100f;
            else vol.Mute = !vol.Mute;
            return true;
        }
        catch (Exception) { return false; }
    }
    public static uint ForegroundPid()
    {
        GetWindowThreadProcessId(GetForegroundWindow(),out var pid);
        return pid==Environment.ProcessId?0:pid;
    }
    public static bool HasStoreIsland()
    {
        var items = Process.GetProcessesByName("Island for Windows");
        foreach (var p in items) p.Dispose();
        return items.Length != 0;
    }
    // Resolving FriendlyName opens the device property store. Keep endpoint objects
    // alive while polling their cheap volume controls. Refresh when the route changes.
    MMDevice? speakers,communication;
    internal event Action<int,bool>? OutputChanged;
    void NotifyOutput(AudioVolumeNotificationData data)
    {
        OutputChanged?.Invoke(Math.Clamp((int)Math.Round(data.MasterVolume*100),0,100),data.Muted);
    }
    void UnwatchOutput()
    {
        if(speakers==null)return;
        try { speakers.AudioEndpointVolume.OnVolumeNotification-=NotifyOutput; }
        catch(Exception) { }
    }
    string speakerName="",inputName="";
    long routesAt,adaptersAt;
    NetworkInterface[] adapters=[];
    bool vpn;
    void ReadRoutes(ref string output, ref string input,ref int volume,ref bool quiet,ref bool mute)
    {
        lock(captureLock)
        {
            if(disposed)return;
            var now=Environment.TickCount64;
            if(now>=routesAt)
            {
                routesAt=now+1800;
                try
                {
                    using var audio=new MMDeviceEnumerator();
                    void Refresh(DataFlow flow, Role role,ref MMDevice? device,ref string name)
                    {
                        MMDevice? candidate=null;
                        try
                        {
                            candidate=audio.GetDefaultAudioEndpoint(flow,role);
                            if(device?.ID==candidate.ID)return;
                            name=candidate.FriendlyName;
                            if(flow==DataFlow.Render)
                            {
                                UnwatchOutput();
                                try{candidate.AudioEndpointVolume.OnVolumeNotification+=NotifyOutput;}
                                catch(Exception){ /* Keep the fallback poll. */ }
                            }
                            device?.Dispose();device=candidate;candidate=null;
                        }
                        catch(Exception){if(flow==DataFlow.Render)UnwatchOutput();device?.Dispose();device=null;name="";}
                        finally { candidate?.Dispose(); }
                    }
                    Refresh(DataFlow.Render,Role.Multimedia,ref speakers,ref speakerName);
                    Refresh(DataFlow.Capture,Role.Communications,ref communication,ref inputName);
                }
                catch(Exception){ }
            }
            output=speakerName; input=inputName;
            try
            {
                if(speakers!=null)
                {
                    volume=(int)Math.Round(speakers.AudioEndpointVolume.MasterVolumeLevelScalar*100);
                    quiet=speakers.AudioEndpointVolume.Mute;
                }
            }
            catch(Exception){UnwatchOutput();speakers?.Dispose();speakers=null;routesAt=0;}
            try { if(communication!=null)mute=communication.AudioEndpointVolume.Mute; }
            catch(Exception){communication?.Dispose();communication=null;routesAt=0;}
        }
    }
    readonly GameSelector games=new();
    public Readout Read() => Read(false,false,0);
    public Readout Read(bool metrics,bool detectGame,uint manual,bool readPing=false)
    {
        bool mute=false, quiet=false;
        int volume=-1, cpu=-1;
        string input="", output="", app="", lang="";
        bool full=false,letterbox=false;
        int? reportedFps=null, reportedPing=null;
        uint gamePid=0;
        ReadRoutes(ref output,ref input,ref volume,ref quiet,ref mute);
        if (metrics && GetSystemTimes(out long idle, out long kernel, out long user))
        {
            long sum=kernel+user;
            if (total0>0 && sum>total0) cpu=(int)Math.Round(100d*(1-(idle-idle0)/(double)(sum-total0)));
            idle0=idle; total0=sum;
        }
        else total0=0;
        var mem=new Mem { Size=(uint)Marshal.SizeOf<Mem>() };
        GlobalMemoryStatusEx(ref mem);
        try
        {
            var h=GetForegroundWindow();
            uint thread=GetWindowThreadProcessId(h,out var pid);
            var li=new Last {Size=8};
            if (GetLastInputInfo(ref li) && unchecked((uint)Environment.TickCount-li.At)>180000) app="Перерыв";
            else if (pid>0 && pid!=Environment.ProcessId)
            {
                using var p=Process.GetProcessById((int)pid);
                app=p.ProcessName;
            }
            if (pid != Environment.ProcessId && h!=0 && GetWindowRect(h,out var r))
            {
                var b=Forms.Screen.FromHandle(h).Bounds;
                var type=new System.Text.StringBuilder(100);
                GetClassName(h,type,type.Capacity);
                full=r.Left<=b.Left && r.Top<=b.Top && r.Right>=b.Right && r.Bottom>=b.Bottom &&
                    type.ToString() is not ("WorkerW" or "Progman" or "Shell_TrayWnd");
                const int style=-16,exStyle=-20,caption=0x00C00000,topmost=8;
                if(detectGame && !full && (GetWindowLongW(h,exStyle)&topmost)!=0 && (GetWindowLongW(h,style)&caption)==0)
                    letterbox=GameSelector.Letterboxed(System.Drawing.Rectangle.FromLTRB(r.Left,r.Top,r.Right,r.Bottom),b);
            }
            // The Windows idle timer may not see gamepad input. Keep it separate from game detection.
            if(detectGame && pid!=Environment.ProcessId && pid>0)
            {
                using var process=Process.GetProcessById((int)pid);
                if(games.Match(process,full || letterbox,manual))
                {
                    gamePid=pid;
                    reportedFps=GameSelector.ReportedRate(process);
                    if(readPing)reportedPing=GamePing.FromCaption(process.MainWindowTitle);
                }
            }
            lang=System.Globalization.CultureInfo.GetCultureInfo((int)(GetKeyboardLayout(thread).ToInt64()&65535)).TwoLetterISOLanguageName.ToUpperInvariant();
        }
        catch (Exception) { }
        long now=Environment.TickCount64, rx=0, tx=0;
        double dt=Math.Max(.05,(now-last)/1000d);
        last=now;
        try
        {
            if(now>=adaptersAt)
            {
                adapters=NetworkInterface.GetAllNetworkInterfaces();adaptersAt=now+3500;
                vpn=VpnStatus.HasTunnel(adapters);
            }
            foreach(var nic in adapters)
            {
                if(nic.OperationalStatus!=OperationalStatus.Up || nic.NetworkInterfaceType==NetworkInterfaceType.Loopback) continue;
                var st=nic.GetIPStatistics();
                if (traffic.TryGetValue(nic.Id,out var prior))
                {
                    // A VPN and the physical link may both carry the same download.
                    rx=Math.Max(rx,st.BytesReceived-prior.rx); tx=Math.Max(tx,st.BytesSent-prior.tx);
                }
                traffic[nic.Id]=(st.BytesReceived,st.BytesSent);
            }
        }
        catch (Exception) { adaptersAt=0; vpn=false; }
        var battery=Forms.SystemInformation.PowerStatus;
        int charge=battery.BatteryChargeStatus.HasFlag(Forms.BatteryChargeStatus.NoSystemBattery) ||
            battery.BatteryLifePercent is <0 or >1 ? -1 : (int)Math.Round(battery.BatteryLifePercent*100);
        string[] drives=[];
        try { drives=Environment.GetLogicalDrives(); } catch(IOException) { }
        var capture=ReadCapture(300);
        return new(capture.Mic,capture.Camera,mute,volume,quiet,output,input,rx/dt/1048576d,tx/dt/1048576d,Math.Clamp(cpu,-1,100),
            (int)mem.Load,charge,battery.PowerLineStatus==Forms.PowerLineStatus.Online,app,lang,(GetKeyState(20)&1)!=0,full,drives)
            { Capture=capture, GamePid=gamePid, ReportedFps=reportedFps, ReportedPing=reportedPing, Vpn=vpn };
    }
}
