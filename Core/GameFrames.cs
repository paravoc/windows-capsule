using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace DynamicIsland.Core;

// Intel PresentMon 2.5.1, frame query API. Only the time of each Present and
// the swap-chain identifier are requested, never pixels or an ETL recording.
internal sealed class GameFrames : IDisposable
{
    const string Library = "PresentMonAPI2.dll";
    const string IntelPipe = @"\\.\pipe\pm2_igs";
    const uint Batch = 1024;
    [StructLayout(LayoutKind.Sequential)]
    struct Element
    {
        public int Metric, Statistic;
        public uint Device, Index;
        public ulong Offset, Size;
    }
    [DllImport(Library)] static extern int pmOpenSessionWithPipe(out nint handle,string name);
    [DllImport(Library)] static extern int pmCloseSession(nint handle);
    [DllImport(Library)] static extern int pmStartTrackingProcess(nint handle,uint pid);
    [DllImport(Library)] static extern int pmStopTrackingProcess(nint handle,uint pid);
    [DllImport(Library)] static extern int pmRegisterFrameQuery(nint session,out nint query,[In,Out]Element[] fields,ulong count,out uint bytes);
    [DllImport(Library)] static extern int pmFreeFrameQuery(nint query);
    [DllImport(Library)] static extern int pmConsumeFrames(nint query,uint pid,[Out]byte[] blob,ref uint count);
    static nint native;
    static readonly object libraryLock=new();
    static void LoadClient()
    {
        lock(libraryLock)
        {
            if(native!=0)return;
            // Intel Graphics Software bundles a matching SDK build with its service.
            // Use an app-local copy of that SDK client, leaving the installed package intact.
            var exe=(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Services\IntelGraphicsSoftwareService",
                "ImagePath",null) as string)?.Trim().Trim('"');
            if(string.IsNullOrEmpty(exe) || !Path.IsPathFullyQualified(exe))throw new FileNotFoundException();
            var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"WindowsApps","AppUp.IntelArcSoftware_");
            var source=Path.GetFullPath(Path.Combine(Path.GetDirectoryName(exe)!,Library));
            if(!source.StartsWith(root,StringComparison.OrdinalIgnoreCase) || !File.Exists(source))throw new FileNotFoundException();
            var version=FileVersionInfo.GetVersionInfo(source);
            if(version.FileMajorPart!=2 || version.FileMinorPart<5)throw new NotSupportedException();
            using var input=File.OpenRead(source);
            var fingerprint=SHA256.HashData(input);
            var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "DynamicIsland.Personal","PresentMon",Convert.ToHexString(fingerprint));
            Directory.CreateDirectory(dir);
            var notice = Path.Combine(AppContext.BaseDirectory, "PresentMon-LICENSE.txt");
            var cachedNotice = Path.Combine(dir, "PresentMon-LICENSE.txt");
            if (File.Exists(notice) && !File.Exists(cachedNotice)) File.Copy(notice, cachedNotice);
            var client=Path.Combine(dir,Library);
            if(!File.Exists(client))
            {
                string staged=client+"."+Guid.NewGuid().ToString("N")+".tmp";
                input.Position=0;
                using(var output=File.Open(staged,FileMode.CreateNew,FileAccess.Write,FileShare.None))input.CopyTo(output);
                try { File.Move(staged,client); }
                catch(IOException) when(File.Exists(client)){File.Delete(staged);}
            }
            using var matched=File.OpenRead(client);
            if(!SHA256.HashData(matched).SequenceEqual(fingerprint))throw new InvalidDataException();
            var assembly=typeof(GameFrames).Assembly;
            var module=NativeLibrary.Load(client,assembly,DllImportSearchPath.System32);
            NativeLibrary.SetDllImportResolver(assembly,(name,asm,flags)=>name==Library?module:0);
            native=module;
        }
    }

    sealed class Track : Queue<long>{internal long LastStamp;}
    readonly Dictionary<ulong,Track> byChain=new();
    readonly object gate=new();
    readonly byte[] data=new byte[Batch*16];
    nint session,query;
    uint target;
    long retryAt;
    bool closed;
    public string Problem { get; private set; }="";
    void Start(uint pid)
    {
        LoadClient();
        if(pmOpenSessionWithPipe(out var s,IntelPipe)!=0)throw new InvalidOperationException();
        session=s;
        if(pmStartTrackingProcess(session,pid)!=0)throw new InvalidOperationException();
        target=pid;
        // PM_METRIC_PRESENT_START_QPC, PM_METRIC_SWAP_CHAIN_ADDRESS
        Element[] fields=[new(){Metric=77},new(){Metric=1}];
        if(pmRegisterFrameQuery(session,out var q,fields,2,out uint bytes)!=0)throw new InvalidOperationException();
        query=q;
        if(bytes!=16 || fields[0].Offset!=0 || fields[1].Offset!=8 || fields.Any(f=>f.Size!=8))
            throw new NotSupportedException();
        Problem="";
    }
    internal int? Sample(Readout current)
    {
        if(current.GamePid!=0 && current.ReportedFps is >0)
        {
            // VODKA's output surface can present twice per emulated frame.
            Sample(0);
            return current.ReportedFps;
        }
        return Sample(current.GamePid);
    }
    internal int? Sample(uint pid)
    {
        lock(gate)
        {
            if(closed)return null;
            if(target!=pid && target!=0)Stop();
            if(pid==0)return null;
            if(Environment.TickCount64<retryAt)return null;
            try
            {
                if(target==0)Start(pid);
                uint count;
                do
                {
                    count=Batch;
                    if(pmConsumeFrames(query,target,data,ref count)!=0 || count>Batch)throw new InvalidOperationException();
                    for(int i=0;i<count;i++)
                        Add(BitConverter.ToUInt64(data,16*i+8),BitConverter.ToInt64(data,16*i));
                }while(count==Batch);
                return Rate(Stopwatch.GetTimestamp());
            }
            catch(Exception)
            {
                Stop();retryAt=Environment.TickCount64+10000;
                Problem="PresentMon недоступен";
                return null;
            }
        }
    }
    internal void Add(ulong chain,long stamp)
    {
        if(stamp<=0)return;
        if(!byChain.TryGetValue(chain,out var times))byChain[chain]=times=new();
        if(stamp<=times.LastStamp)return;
        times.LastStamp=stamp;
        times.Enqueue(stamp);
        while(times.Count>1 && stamp-times.Peek()>Stopwatch.Frequency)times.Dequeue();
    }
    internal int? Rate(long now)
    {
        // ETW can deliver an entire second in one batch. Use the actual frame
        // timestamps and one busy swap chain. Never add different chains' rates.
        int? best=null;
        foreach(var (chain,times) in byChain)
        {
            long end=times.LastStamp;
            if(now-end>3*Stopwatch.Frequency){byChain.Remove(chain);continue;}
            long span=end-times.Peek();
            if(times.Count<3 || span<Stopwatch.Frequency/4)continue;
            double value=(times.Count-1)*((double)Stopwatch.Frequency/span);
            if(value is >=1 and <10000)best=Math.Max(best??0,(int)Math.Round(value));
        }
        return best;
    }
    void Stop()
    {
        try{if(query!=0)pmFreeFrameQuery(query);}catch(Exception){}
        try{if(session!=0 && target!=0)pmStopTrackingProcess(session,target);}catch(Exception){}
        try{if(session!=0)pmCloseSession(session);}catch(Exception){}
        query=session=0;target=0;byChain.Clear();
    }
    public void Dispose(){lock(gate){closed=true;Stop();}}
}

internal sealed class GameSelector
{
    static readonly HashSet<string> OtherApps=new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer","dwm","ApplicationFrameHost","ShellExperienceHost","SearchHost","RuntimeBroker","TextInputHost",
        "chrome","msedge","firefox","opera","opera_gx","browser","brave","vivaldi","zen","msedgewebview2",
        "vlc","mpv","wmplayer","Video.UI","Media.Player","Spotify","Telegram","Discord","steam","steamwebhelper",
        "EpicGamesLauncher","Battle.net","RiotClientUx","EADesktop","UbisoftConnect","obs64","devenv","Code",
        "WindowsTerminal","powershell","pwsh","cmd","ChatGPT","Codex","DynamicIsland","Island for Windows",
        "WINWORD","POWERPNT","EXCEL","Photos","Microsoft.Photos","notepad","mstsc","Zoom","ms-teams"
    };
    uint previous;
    bool known;
    static bool IsInstalledGame(Process process)
    {
        try
        {
            var path=process.MainModule?.FileName;
            if(path==null)return false;
            if(new[]{@"\steamapps\common\",@"\Epic Games\",@"\XboxGames\",@"\GOG Galaxy\Games\",@"\Riot Games\",@"\EA Games\"}
                .Any(folder=>path.Contains(folder,StringComparison.OrdinalIgnoreCase)))return true;
            using var games=Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children");
            if(games==null)return false;
            foreach(var key in games.GetSubKeyNames())
            {
                using var item=games.OpenSubKey(key);
                if(item?.GetValue("MatchedExeFullPath") is string file && file.Equals(path,StringComparison.OrdinalIgnoreCase))return true;
            }
        }
        catch(Exception){}
        return false;
    }
    internal static bool Letterboxed(System.Drawing.Rectangle window,System.Drawing.Rectangle screen)
    {
        // A wide game on a 16:10 screen may leave matching bars at top and bottom.
        // Also allow pillarboxing and a couple of pixels of DPI rounding.
        static bool Covers(int a,int b,int start,int end)=>Math.Abs(a-start)<=2 && Math.Abs(b-end)<=2;
        static bool Inset(int a,int b,int start,int end)=>a>=start && b<=end &&
            b-a>=(end-start)*.60 && Math.Abs((a-start)-(end-b))<=3;
        return Covers(window.Left,window.Right,screen.Left,screen.Right) && Inset(window.Top,window.Bottom,screen.Top,screen.Bottom)
            || Covers(window.Top,window.Bottom,screen.Top,screen.Bottom) && Inset(window.Left,window.Right,screen.Left,screen.Right);
    }
    internal static int? ParseVodkaFps(string title)
    {
        var match=System.Text.RegularExpressions.Regex.Match(title,
            @"\bVODKA\s+([0-9]{1,4})\s+fps\s+[0-9]+(?:[.,][0-9]+)?\s+ms/frame\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        return match.Success && int.TryParse(match.Groups[1].Value,out int rate) && rate>0?rate:null;
    }
    internal static int? ReportedRate(Process process)
    {
        if(!process.ProcessName.Equals("vodka",StringComparison.OrdinalIgnoreCase))return null;
        return ParseVodkaFps(process.MainWindowTitle);
    }
    public bool Match(Process process,bool full,uint manual)
    {
        uint id=(uint)process.Id;
        if(manual==id)return true;
        if(OtherApps.Contains(process.ProcessName))return false;
        if(full || process.ProcessName.Equals("vodka",StringComparison.OrdinalIgnoreCase))return true;
        if(id!=previous){previous=id;known=IsInstalledGame(process);}
        return known;
    }
}
