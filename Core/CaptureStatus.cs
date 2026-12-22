using Microsoft.Win32;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using System.Diagnostics;
using static NAudio.CoreAudioApi.Interfaces.AudioSessionState;

namespace DynamicIsland.Core;

internal sealed record CaptureStatus(string[] Microphones, string[] Cameras, bool Mic, bool Camera,
    string RecentMic, DateTime MicStopped, string RecentCamera, DateTime CameraStopped, bool? ActiveMuted)
{
    internal static readonly CaptureStatus Empty = new([], [], false, false, "", default, "", default, null);
}

internal sealed partial class LiveStatus
{
    // Observe capture session metadata only. Never activate an audio client or open a camera.
    readonly object captureLock = new();
    readonly Dictionary<string, SessionWatch> watches = new();
    readonly List<MMDevice> inputs = new();
    long nextDiscovery;
    volatile bool newSession;
    CaptureStatus previous = CaptureStatus.Empty;
    long lastCapture = -1000;
    bool disposed;

    internal CaptureStatus ReadCapture() => ReadCapture(45);

    CaptureStatus ReadCapture(int cacheMilliseconds)
    {
        lock (captureLock)
        {
            if (disposed) return CaptureStatus.Empty;
            if (Environment.TickCount64 - lastCapture < cacheMilliseconds) return previous;

            var mic = new Usage(previous.RecentMic, previous.MicStopped);
            var camera = new Usage(previous.RecentCamera, previous.CameraStopped);
            bool? muted = ReadSessions(mic);
            int known = mic.Names.Count;
            ReadMarkers("microphone", mic);
            ReadMarkers("webcam", camera);
            // A capture on another device cannot be declared muted on the basis of the default device.
            if (known < mic.Names.Count && muted == true) muted = null;
            mic.Finish(previous.Microphones);
            camera.Finish(previous.Cameras);

            lastCapture = Environment.TickCount64;
            return previous = new([..mic.Names], [..camera.Names], mic.Active, camera.Active,
                mic.Recent, mic.Stopped, camera.Recent, camera.Stopped, muted);
        }
    }

    sealed class Usage(string recent, DateTime stopped)
    {
        public readonly HashSet<string> Names = new(StringComparer.OrdinalIgnoreCase);
        public string Recent = recent;
        public DateTime Stopped = stopped;
        public bool Active;

        public void Add(string name)
        {
            Active = true;
            if (name.Length > 0) Names.Add(name);
        }

        public void End(string name, DateTime time)
        {
            if (name.Length == 0 || time <= Stopped || time > DateTime.Now) return;
            Recent = name;
            Stopped = time;
        }

        public void Finish(string[] prior)
        {
            // Covers a process which has exited before the session callback arrives.
            foreach (var name in prior)
                if (!Names.Contains(name)) End(name, DateTime.Now);
        }
    }

    static string Display(string name)
    {
        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        return name.ToLowerInvariant() switch
        {
            "handy" => "Handy", "chrome" => "Chrome", "msedge" => "Edge", "firefox" => "Firefox",
            "discord" => "Discord", "telegram" => "Telegram", "obs64" => "OBS", "ms-teams" => "Teams",
            "windowscamera" => "Камера", _ => name
        };
    }

    static string ProcessName(AudioSessionControl session)
    {
        try
        {
            uint id = session.GetProcessID;
            if (id == 0) return "";
            using var p = Process.GetProcessById((int)id);
            return Display(p.ProcessName);
        }
        catch (Exception) { return ""; } // The process may already have exited.
    }

    // Some dictation tools keep an idle session between key presses. Retain the state
    // callback so a press and release between two UI samples still produces a stop event.
    sealed class SessionWatch(AudioSessionControl control, string name, bool active) : IAudioSessionEventsHandler
    {
        public readonly AudioSessionControl Control = control;
        public readonly string Name = name;
        int running = active ? 1 : 0;
        long ended;
        public DateTime Stopped => new(Interlocked.Read(ref ended), DateTimeKind.Local);

        public void OnStateChanged(AudioSessionState state)
        {
            bool now = state == AudioSessionStateActive;
            if (Interlocked.Exchange(ref running, now ? 1 : 0) == 1 && !now)
                Interlocked.Exchange(ref ended, DateTime.Now.Ticks);
        }
        public void OnSessionDisconnected(AudioSessionDisconnectReason reason) => OnStateChanged(AudioSessionStateExpired);
        public void OnVolumeChanged(float volume, bool muted) { }
        public void OnDisplayNameChanged(string name) { }
        public void OnIconPathChanged(string path) { }
        public void OnChannelVolumeChanged(uint count, nint volumes, uint channel) { }
        public void OnGroupingParamChanged(ref Guid grouping) { }
    }

    static void Release(AudioSessionControl control)
    {
        try { control.Dispose(); }
        catch (Exception) { GC.SuppressFinalize(control); } // Disconnected endpoint, no valid callback left to remove.
    }

    void DropInputs()
    {
        foreach (var endpoint in inputs)
        {
            try { endpoint.Dispose(); }
            catch (Exception) { GC.SuppressFinalize(endpoint); }
        }
        inputs.Clear();
    }

    // Keep the managers alive between samples. A new session invalidates this snapshot
    // immediately. Regular discovery also picks up unplugged or newly attached inputs.
    void Discover()
    {
        if (!newSession && Environment.TickCount64 < nextDiscovery) return;
        newSession = false;
        DropInputs();
        using var audio = new MMDeviceEnumerator();
        foreach (var endpoint in audio.EnumerateAudioEndPoints(DataFlow.Capture, DeviceState.Active))
        {
            inputs.Add(endpoint);
            try { endpoint.AudioSessionManager.OnSessionCreated += (_, _) => newSession = true; }
            catch (Exception) { }
        }
        nextDiscovery = Environment.TickCount64 + 1500;
    }

    void Observe(AudioSessionControl session, HashSet<string> seen, Usage mic, ref bool live)
    {
        bool held = false;
        try
        {
            var state = session.State;
            if (state == AudioSessionStateExpired) return;
            bool active = state == AudioSessionStateActive;
            live |= active;
            string id = session.GetSessionInstanceIdentifier;
            seen.Add(id);
            if (!watches.TryGetValue(id, out var watch))
            {
                var name = ProcessName(session);
                if (active) mic.Add(name);
                if (name.Length == 0) return;
                watch = new(session, name, active);
                session.RegisterEventClient(watch);
                watches.Add(id, watch);
                held = true;
            }
            if (active) mic.Add(watch.Name);
            mic.End(watch.Name, watch.Stopped);
        }
        catch (Exception) { } // Endpoint or process vanished while enumerating.
        finally { if (!held) Release(session); }
    }

    bool? ReadSessions(Usage mic)
    {
        bool anyUnmuted = false, unknown = false;
        var seen = new HashSet<string>();
        try
        {
            Discover();
            foreach (var endpoint in inputs)
            {
                try
                {
                    bool live = false;
                    var all = endpoint.AudioSessionManager.Sessions;
                    int count = all.Count;
                    for (int i = 0; i < count; ++i)
                        Observe(all[i], seen, mic, ref live);
                    if (!live) continue;
                    mic.Active = true;
                    anyUnmuted |= !endpoint.AudioEndpointVolume.Mute;
                }
                catch (Exception) { unknown = true; nextDiscovery = 0; }
            }
        }
        catch (Exception) { unknown = true; }
        foreach (var pair in watches)
        {
            if (seen.Contains(pair.Key)) continue;
            mic.End(pair.Value.Name, pair.Value.Stopped);
            Release(pair.Value.Control);
            watches.Remove(pair.Key);
        }
        return anyUnmuted ? false : unknown || !mic.Active ? null : true;
    }

    const string Key = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";
    static readonly long Boot = (DateTime.UtcNow.AddMilliseconds(-Environment.TickCount64).AddMinutes(-4)).ToFileTimeUtc();
    public static bool Active(long start, long stop, long boot) => start > 0 && start >= boot && (stop == 0 || start > stop);

    static void ReadMarkers(string device, Usage usage)
    {
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(Key + device, false);
            if (root != null) Scan(root, 3);
        }
        catch (Exception) { } // Missing or access-controlled consent store.

        void Scan(RegistryKey parent, int depth)
        {
            foreach (var key in parent.GetSubKeyNames())
            try
            {
                using var item = parent.OpenSubKey(key, false);
                if (item == null) continue;
                if (item.GetValue("LastUsedTimeStart") is long start && start >= Boot &&
                    item.GetValue("LastUsedTimeStop") is long stop)
                {
                    var file = key[(key.LastIndexOf('#') + 1)..];
                    if (!file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                        file = file.Split('_')[0].Split('.')[^1];
                    if (Active(start, stop, Boot)) usage.Add(Display(file));
                    else if (stop > 0) usage.End(Display(file), DateTime.FromFileTime(stop));
                }
                if (depth > 1 && item.SubKeyCount != 0) Scan(item, depth - 1);
            }
            catch (Exception) { }
        }
    }

    public void Dispose()
    {
        lock (captureLock)
        {
            disposed = true;
            foreach (var watch in watches.Values) Release(watch.Control);
            watches.Clear();
            UnwatchOutput();speakers?.Dispose();communication?.Dispose();
            DropInputs();
        }
    }
}
