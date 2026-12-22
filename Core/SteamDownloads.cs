using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Win32;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace DynamicIsland.Core;

internal sealed record SteamDownload(uint AppId, string Name, double Progress, TimeSpan? Remaining, bool Installing,
    bool Estimated=false, bool Waiting=false);
internal sealed record SteamSnapshot(SteamDownload? Active, string[] Completed)
{
    internal static readonly SteamSnapshot Empty = new(null, []);
}

// SteamPipe writes transfer counters to appmanifest_*.acf and phase changes to
// logs/content_log.txt. Watch both, read-only, on one background polling worker.
// Neither the user's Steam account nor the Steamworks Web API is needed.
internal sealed class SteamDownloads(Func<string?>? locate = null, TimeProvider? clock = null, Func<long?>? readWrites=null)
{
    const uint Installed = 4, Playing = 64, Running = 256, Paused = 512, Uninstalling = 2048,
        Downloading = 1 << 20, Staging = 1 << 21, Committing = 1 << 22, Stopping = 1 << 23;
    const int TailSize = 256 * 1024;
    readonly Dictionary<uint, Transfer> transfers = [];
    readonly Dictionary<uint, (long Done, long Total)> starts = [];
    string? root;
    string[] folders = [];
    DateTimeOffset rescan;
    long offset = -1;
    byte[] checkpoint = [];

    static bool Unavailable(Exception e) => e is IOException or UnauthorizedAccessException
        or System.Security.SecurityException or ArgumentException or NotSupportedException;

    // Sample only the client process's aggregate byte count, never its memory or file contents.
    [StructLayout(LayoutKind.Sequential)]
    struct IoCounts { internal ulong Reads,Writes,Other,ReadBytes,WriteBytes,OtherBytes; }
    [DllImport("kernel32")]
    static extern SafeProcessHandle OpenProcess(uint rights,bool inherit,int id);
    [DllImport("kernel32")]
    static extern bool GetProcessIoCounters(SafeProcessHandle process,out IoCounts counts);
    long? previousWrites,currentWrites;
    int clientPid;
    string? SteamRoot()
    {
        if (!OperatingSystem.IsWindows()) return null;
        using var steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
        using var client = steam?.OpenSubKey("ActiveProcess");
        if (client?.GetValue("pid") is not int pid || pid <= 0) return null;
        try
        {
            using var process = Process.GetProcessById(pid);
            if(!process.ProcessName.Equals("steam", StringComparison.OrdinalIgnoreCase))return null;
            if(clientPid!=pid) {root=null;previousWrites=null;clientPid=pid;}
            using var handle=OpenProcess(0x1000,false,pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if(!handle.IsInvalid && GetProcessIoCounters(handle,out var counters))currentWrites=(long)counters.WriteBytes;
            return steam?.GetValue("SteamPath") as string;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null; // Steam exited or left an old pid behind.
        }
    }

    static FileStream Open(string path) => new(path, FileMode.Open, FileAccess.Read,
        FileShare.ReadWrite | FileShare.Delete);

    // Steam's line-oriented KeyValues pairs. Only read the AppState header,
    // never traverse per-user configuration, depots or individual game files.
    static IEnumerable<(string Key, string Value)> Pairs(string path, bool header)
    {
        using var file = Open(path);
        using var reader = new StreamReader(file);
        int depth = 0;
        while (reader.ReadLine() is { } raw)
        {
            var line = raw.Trim();
            if (line == "{")
            {
                if (++depth > 1 && header) yield break;
                continue;
            }
            if (line == "}") { depth--; continue; }
            if (!line.StartsWith('"') || !line.EndsWith('"')) continue;
            int keyEnd = line.IndexOf('"', 1);
            int valueStart = line.IndexOf('"', keyEnd + 1);
            if (keyEnd < 2 || valueStart <= keyEnd || valueStart >= line.Length - 1) continue;
            yield return (line[1..keyEnd], line[(valueStart + 1)..^1].Replace(@"\\", @"\").Replace("\\\"", "\""));
        }
    }

    static bool Local(string path) => Path.IsPathFullyQualified(path) && !path.StartsWith(@"\\")
        && !path.StartsWith("//", StringComparison.Ordinal) && (!OperatingSystem.IsWindows()
            || new DriveInfo(path).DriveType is DriveType.Fixed or DriveType.Removable);

    static string[] Libraries(string steam)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.Combine(steam, "steamapps") };
        try
        {
            foreach (var (key, value) in Pairs(Path.Combine(steam, "steamapps", "libraryfolders.vdf"), false))
                if (key.Equals("path", StringComparison.OrdinalIgnoreCase) && Local(value))
                    result.Add(Path.Combine(Path.GetFullPath(value), "steamapps"));
        }
        catch (Exception e) when (Unavailable(e)) { }
        return [.. result];
    }

    sealed record Manifest(string Name, uint State, long Done, long Total, long Build, long Target, long Updated, long Result,
        long Staged,long StageTotal,DateTimeOffset Saved)
    {
        public bool Active => (State & (Running | Downloading | Staging | Committing)) != 0
            && (State & (Paused | Uninstalling | Stopping)) == 0 && Total > 0;
        public bool Finished(Manifest previous) => (State & Installed) != 0 && (State & ~(Installed | Playing)) == 0
            && Result == 0 && Updated > previous.Updated && previous.Target > 0 && previous.Target == Build
            && previous.Build != Build;
    }

    static Manifest? Read(string path, uint id)
    {
        try
        {
            var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (key, value) in Pairs(path, true))
                if (key is "appid" or "name" or "StateFlags" or "BytesDownloaded" or "BytesToDownload" or "BytesToStage" or "BytesStaged"
                    or "buildid" or "TargetBuildID" or "LastUpdated" or "UpdateResult") values[key] = value;
            long Number(string key, long fallback = 0) => long.TryParse(values.GetValueOrDefault(key),
                NumberStyles.None, CultureInfo.InvariantCulture, out long n) ? n : fallback;
            if (Number("appid") != id || Number("StateFlags", -1) is < 0 or > uint.MaxValue
                || !values.TryGetValue("name", out string? name) || string.IsNullOrWhiteSpace(name)) return null;
            return new(name.Trim(), (uint)Number("StateFlags"), Number("BytesDownloaded"), Number("BytesToDownload"),
                Number("buildid"), Number("TargetBuildID"), Number("LastUpdated"), Number("UpdateResult", -1),
                Number("BytesStaged"),Number("BytesToStage"),File.GetLastWriteTimeUtc(path));
        }
        catch (Exception e) when (Unavailable(e)) { return null; }
    }

    Manifest? Find(uint id)
    {
        foreach (var folder in folders)
        {
            string path = Path.Combine(folder, $"appmanifest_{id}.acf");
            if (File.Exists(path) && Read(path, id) is { } app) return app;
        }
        return null;
    }

    sealed class Transfer(long done, long total, bool logged)
    {
        public bool Installing;
        public bool Logged = logged;
        public Manifest? Previous;
        DateTimeOffset? sampled;
        double speed,lastBytes;
        long? writeBase;
        long stagedBase,priorConfirmed;
        double missed;
        DateTimeOffset? phaseAt;
        readonly List<(DateTimeOffset Stamp,double Rate)> rates=[];

        public void Phase(DateTimeOffset stamp)
        {
            if(Previous!=null)return;
            phaseAt=stamp;rates.Clear();
        }
        public void Rate(DateTimeOffset stamp,double rate)
        {
            if(Previous==null && phaseAt!=null && stamp>phaseAt)rates.Add((stamp,rate));
        }
        // A restart in the middle of a depot misses earlier process samples. Use only
        // Steam's logged rate intervals newer than both the manifest and phase start.
        double BeforeAttach(Manifest app, DateTimeOffset now)
        {
            if(phaseAt is not {} start || rates.Count==0)return 0;
            if(app.Saved>start)start=app.Saved;
            double bytes=0;
            foreach(var (stamp,rate) in rates)
            {
                if(stamp<=start || stamp>now)continue;
                bytes+=Math.Min(61,(stamp-start).TotalSeconds)*rate;
                start=stamp;
            }
            return bytes;
        }

        public SteamDownload? Measure(uint id, Manifest app, DateTimeOffset now,long? writes,long? before)
        {
            // 1026 = Update Required + Update Started. Steam often omits the Running bit
            // from the file. Its total includes shared depots absent from the parent log entry.
            bool matches=app.Active || Logged && (app.State & 1024)!=0 && app.Total>0;
            if (matches || total == 0) total = app.Total;
            bool first=Previous==null;
            bool resync=writeBase.HasValue && (app.Done!=priorConfirmed || app.Staged!=stagedBase);
            Previous = app;
            if (Installing) return new(id, app.Name, 1, null, true);
            if (total <= 0) return null;
            long confirmed=matches || app.Total==total && app.Done<total ? Math.Max(done,app.Done) : done;
            done=Math.Min(confirmed,total);
            bool staging = done >= total || (app.State & Committing) != 0;
            double bytes=done;
            if(matches && !staging && writes is long current && app.StageTotal>app.Staged)
            {
                // Between ACF checkpoints, estimate the installed fraction using writes
                // since the last checkpoint. ACF counters are authoritative on resync.
                if(writeBase==null || current<writeBase ||
                    app.Staged!=stagedBase || priorConfirmed!=done)
                {
                    missed=first && before==null?BeforeAttach(app,now):0;
                    writeBase=first && app.Staged==0 && done==0 && before is >=0 && before<=current ? before : current;
                    stagedBase=app.Staged;
                    priorConfirmed=done;
                    rates.Clear();
                }
                long delta=current-writeBase.Value;
                if((delta>=65536 || missed>0) && done<total*.99)
                    bytes=Math.Min(.99*total,done+missed+(double)delta/(app.StageTotal-stagedBase)*(total-done));
            }
            else { writeBase=null; }
            if (sampled == null) sampled = now;
            var elapsed = (now - sampled.Value).TotalSeconds;
            // A whole depot can appear in the manifest in one tick. That jump
            // is not a measurement of one tick's actual download speed.
            if(resync || bytes<lastBytes || elapsed>=15){speed=0;sampled=now;}
            else if (bytes > lastBytes && elapsed > 0 && (bytes==done || bytes-lastBytes>=65536))
            {
                var rate = (bytes - lastBytes) / elapsed;
                speed = speed > 0 ? .82 * speed + .18 * rate : rate;
                sampled = now;
            }
            lastBytes=bytes;
            TimeSpan? eta = null;
            if (!staging && speed > 0 && (now - sampled.Value).TotalSeconds < 15
                && (total - bytes) / speed is > 0 and < 8640000)
                eta = TimeSpan.FromSeconds(Math.Ceiling((total - bytes) / speed));
            return new(id, app.Name, staging ? 1 : bytes / total, eta, staging,bytes>done,!staging && bytes==0);
        }
    }

    void Event(string line, List<string>? completed, HashSet<uint>? pending)
    {
        int at = line.IndexOf("] ", StringComparison.Ordinal);
        if (at < 0) return;
        var message = line.AsSpan(at + 2);
        if (message.StartsWith("Client version:")) { transfers.Clear(); starts.Clear(); return; }
        bool Time(out DateTimeOffset stamp)=>DateTimeOffset.TryParseExact(line.AsSpan(1,at-1),"yyyy-MM-dd HH:mm:ss",
            CultureInfo.InvariantCulture,DateTimeStyles.AssumeLocal,out stamp);
        const string speed="Current download rate: ";
        if(at>1 && message.StartsWith(speed) && message.EndsWith(" Mbps") && message.Length>speed.Length+5 &&
            Time(out var measured) && double.TryParse(message[speed.Length..^5],NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,out var mbps) && double.IsFinite(mbps))
        {
            if(transfers.Count==1)transfers.Values.First().Rate(measured,mbps*125000);
            return;
        }
        if (!message.StartsWith("AppID ")) return;
        message = message[6..];
        int space = message.IndexOf(' ');
        if (space < 1 || !uint.TryParse(message[..space], out uint id) || id == 0) return;
        message = message[(space + 1)..];
        const string begin = "update started : download ";
        if (message.StartsWith(begin))
        {
            // This line also appears for shader caches and Steam Workshop.
            // Wait for a matching *App* transfer before showing anything.
            var bytes = message[begin.Length..];
            int slash = bytes.IndexOf('/'), end = bytes.IndexOf(',');
            if (slash > 0 && end > slash && long.TryParse(bytes[..slash], out long done)
                && long.TryParse(bytes[(slash + 1)..end], out long total) && total > 0 && done >= 0 && done <= total)
                starts[id] = (done, total);
            return;
        }
        if (message.StartsWith("finished update,"))
        {
            starts.Remove(id);
            if (transfers.Remove(id, out var transfer) && completed != null && pending?.Remove(id) != false
                && (transfer.Previous ?? Find(id)) is { } app) completed.Add(app.Name);
        }
        else if (message.StartsWith("update canceled") || message.StartsWith("App update changed : None")
            || message.StartsWith("App update changed") && message.Contains(",Stopping,", StringComparison.Ordinal))
        {
            transfers.Remove(id);
            starts.Remove(id);
        }
        else if (message.StartsWith("Workshop update changed") || message.StartsWith("Shader update changed"))
            starts.Remove(id);
        else if (message.StartsWith("App update changed : Running Update,"))
        {
            bool network = message.Contains(",Downloading,", StringComparison.Ordinal);
            bool staging = message.Contains(",Staging,", StringComparison.Ordinal);
            if (!network && !staging && !message.Contains(",Committing,", StringComparison.Ordinal)
                && !(transfers.ContainsKey(id) && message.Contains(",Verifying Staged,",StringComparison.Ordinal))) return;
            if (starts.Remove(id, out var initial)) transfers[id] = new(initial.Done, initial.Total, true);
            // A long download can push the initial event outside the log tail.
            if (!transfers.TryGetValue(id, out var transfer) && (network || staging))
                transfers[id] = transfer = new(0, 0, true);
            if (transfer != null)
            {
                transfer.Logged=true;transfer.Installing=!network;
                if(network && at>1 && Time(out var stamp))transfer.Phase(stamp);
            }
        }
    }

    bool ReadEvents(List<string> completed)
    {
        try
        {
            using var file = Open(Path.Combine(root!, "logs", "content_log.txt"));
            long size = file.Length;
            if (size == offset) return true;
            bool initial = offset < 0;
            bool rotated = offset > size;
            if (!rotated && checkpoint.Length > 0)
            {
                Span<byte> previous = stackalloc byte[checkpoint.Length];
                file.Position = offset - previous.Length;
                file.ReadExactly(previous);
                rotated = !previous.SequenceEqual(checkpoint);
            }
            if (size == 0)
            {
                offset = 0;
                checkpoint = [];
                return true;
            }
            long from = Math.Max(rotated || initial ? 0 : offset, size - TailSize);
            file.Position = from;
            var bytes = new byte[size - from];
            file.ReadExactly(bytes);
            int end = Array.LastIndexOf(bytes, (byte)'\n') + 1;
            if (end == 0) return true;
            // A replacement may include old entries. On rotation only announce
            // a completion for an app we were already tracking.
            var pending = rotated ? transfers.Keys.ToHashSet() : null;
            foreach (var line in Encoding.UTF8.GetString(bytes, 0, end).Split('\n'))
                Event(line.TrimEnd('\r'), initial ? null : completed, pending);
            offset = from + end; // pick up an incomplete final line next time
            checkpoint = bytes[Math.Max(0, end - 48)..end];
            return true;
        }
        catch (Exception e) when (Unavailable(e)) { return false; }
    }

    void Discover()
    {
        // Mid-transfer launch, long/rotated logs or a missing log file.
        foreach (var folder in folders)
        {
            try
            {
                foreach (var file in Directory.EnumerateFiles(folder, "appmanifest_*.acf"))
                    if (uint.TryParse(Path.GetFileNameWithoutExtension(file).AsSpan("appmanifest_".Length), out uint id)
                        && !transfers.ContainsKey(id) && Read(file, id) is { Active: true } app)
                        transfers[id] = new(app.Done, app.Total, false);
            }
            catch (Exception e) when (Unavailable(e)) { }
        }
    }

    internal SteamSnapshot Poll()
    {
        string? path = null;
        currentWrites=readWrites?.Invoke();
        try
        {
            var candidate = locate == null ? SteamRoot() : locate();
            if (candidate != null && Local(candidate)) path = Path.GetFullPath(candidate);
        }
        catch (Exception e) when (Unavailable(e)) { }
        if (path != root)
        {
            previousWrites=null;
            root = path;
            transfers.Clear();
            starts.Clear();
            rescan = default;
            offset = -1;
            checkpoint = [];
        }
        if (root == null) return SteamSnapshot.Empty;
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        bool refresh = now >= rescan;
        if (refresh)
        {
            folders = Libraries(root);
            rescan = now.AddSeconds(30);
        }
        var completed = new List<string>();
        bool attach = offset < 0;
        bool haveLog = ReadEvents(completed);
        if (refresh && (attach || !haveLog)) Discover();
        SteamDownload? active = null;
        bool unique=transfers.Values.Count(t=>!t.Installing)==1;
        foreach (var (id, transfer) in transfers)
        {
            if (Find(id) is not { } app) continue;
            if (transfer.Previous is { } previous && app.Finished(previous))
            {
                completed.Add(app.Name);
                transfers.Remove(id);
                continue;
            }
            if ((app.State & (Paused | Stopping | Uninstalling)) != 0
                || !app.Active && (!transfer.Logged || !haveLog && transfer.Previous?.Active == true))
            {
                transfers.Remove(id);
                continue;
            }
            var download = transfer.Measure(id,app,now,unique?currentWrites:null,previousWrites);
            if (download != null && (active == null || active.Installing && !download.Installing)) active = download;
        }
        previousWrites=currentWrites;
        return new(active, [.. completed]);
    }
}
