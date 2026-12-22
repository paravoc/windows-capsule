using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;

namespace DynamicIsland.Core;

// Only values cross the thread boundary. Each Core Audio operation opens and
// releases its devices and sessions on the same thread.
internal static class AudioMixer
{
    internal sealed record Output(string Id, string Name);
    internal sealed record Channel(string Key, string Name, int Level, bool Muted);
    internal sealed record Snapshot(Output[] Outputs, string Selected, Channel? Master, Channel[] Apps)
    {
        public static readonly Snapshot Empty = new([], "", null, []);
    }
    internal readonly record struct Change(string Device, string Key, int? Level, bool? Muted);

    static int Percent(float level) => Math.Clamp((int)Math.Round(level * 100), 0, 100);

    static string AppName(AudioSessionControl session)
    {
        if (session.IsSystemSoundsSession) return "Звуки Windows";
        try
        {
            using var p = Process.GetProcessById((int)session.GetProcessID);
            return p.ProcessName.ToLowerInvariant() switch
            {
                "chrome" => "Chrome", "msedge" => "Edge", "firefox" => "Firefox",
                "telegram" => "Telegram", "spotify" => "Spotify", "dynamicisland" => "Прилив",
                _ => p.ProcessName
            };
        }
        catch (Exception) { return $"Приложение {session.GetProcessID}"; }
    }

    static void Visit(MMDevice device, Action<AudioSessionControl, string> use)
    {
        var sessions = device.AudioSessionManager.Sessions;
        int n = sessions.Count;
        for (int i = 0; i < n; i++)
        {
            try
            {
                using var session = sessions[i];
                if (session.State == AudioSessionState.AudioSessionStateExpired || session.SimpleAudioVolume == null) continue;
                // Windows assigns the same session identifier to instances of
                // the same app. Never use a translated label or list index to write.
                string key = session.GetSessionIdentifier;
                if (!string.IsNullOrEmpty(key)) use(session, key);
            }
            catch (Exception) { } // A single session can disappear mid-enumeration.
        }
    }

    internal static Channel[] Group(IEnumerable<Channel> channels) =>
        channels.GroupBy(c => c.Key)
            .Select(g => g.First() with { Level = g.Max(c => c.Level), Muted = g.All(c => c.Muted) })
            .OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(c => c.Key, StringComparer.Ordinal).ToArray();

    internal static Snapshot Read()
    {
        var outputs = new List<Output>();
        var apps = new List<Channel>();
        Channel? master = null;
        string selected = "";
        try
        {
            using var audio = new MMDeviceEnumerator();
            foreach (var endpoint in audio.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                using (endpoint)
                    try { outputs.Add(new(endpoint.ID, endpoint.FriendlyName)); }
                    catch (Exception) { }
            }
            if (outputs.Count == 0) return Snapshot.Empty;
            using var device = audio.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            selected = device.ID;
            var volume = device.AudioEndpointVolume;
            master = new("", "Общая", Percent(volume.MasterVolumeLevelScalar), volume.Mute);
            Visit(device, (session, key) =>
            {
                var control = session.SimpleAudioVolume;
                apps.Add(new(key, AppName(session), Percent(control.Volume), control.Mute));
            });
        }
        catch (Exception) { } // Display the available controls during a hot-plug.
        return new([..outputs], selected, master, Group(apps));
    }

    internal static bool Apply(Change edit)
    {
        try
        {
            using var audio = new MMDeviceEnumerator();
            using var device = audio.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            if (device.ID != edit.Device) return false; // Never redirect a stale drag.
            float scalar = Math.Clamp(edit.Level ?? 0, 0, 100) / 100f;
            if (edit.Key == "")
            {
                var volume = device.AudioEndpointVolume;
                if (edit.Level != null) volume.MasterVolumeLevelScalar = scalar;
                if (edit.Muted is bool quiet) volume.Mute = quiet;
                return true;
            }
            bool applied = false;
            Visit(device, (session, key) =>
            {
                if (key != edit.Key) return;
                var control = session.SimpleAudioVolume;
                if (edit.Level != null) control.Volume = scalar;
                if (edit.Muted is bool mute) control.Mute = mute;
                applied = true;
            });
            return applied;
        }
        catch (Exception) { return false; }
    }

    // Windows exposes the default-route setter through the undocumented
    // PolicyConfig COM interface. Keep its only invocation behind explicit
    // device selection. If unavailable, the UI links to Windows sound settings.
    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")]
    sealed class PolicyClient { }

    [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("F8679F50-850A-41CF-9C72-430F290290C8")]
    interface IPolicyConfig
    {
        // Reserved slots preceding SetDefaultEndpoint in this interface version.
        void Unused01(); void Unused02(); void Unused03(); void Unused04(); void Unused05();
        void Unused06(); void Unused07(); void Unused08(); void Unused09(); void Unused10();
        void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string endpointId, Role role);
    }

    internal static bool Select(string id)
    {
        try
        {
            using var audio = new MMDeviceEnumerator();
            using var target = audio.GetDevice(id);
            if (target.DataFlow != DataFlow.Render || target.State != DeviceState.Active) return false;
            var policy = (IPolicyConfig)(object)new PolicyClient();
            try
            {
                policy.SetDefaultEndpoint(id, Role.Console);
                policy.SetDefaultEndpoint(id, Role.Multimedia);
            }
            finally { Marshal.ReleaseComObject(policy); }
            using var current = audio.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            return current.ID == id;
        }
        catch (Exception) { return false; }
    }
}
