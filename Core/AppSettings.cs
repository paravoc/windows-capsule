using System.Text.Json.Serialization;

namespace DynamicIsland.Core;

public class AppSettings : IJsonOnDeserialized
{
    public string Language { get; set; } = "ru";
    public bool AutoUpdate { get; set; } = true;
    public bool OpenSound { get; set; } = true;
    public string Theme { get; set; } = "floating"; // floating | attached | glass
    public bool ShowVisualizer { get; set; } = false;
    public bool ShowNotifications { get; set; } = false;
    public bool TelegramAlerts { get; set; }
    public bool TelegramPrivate { get; set; } = true;
    public bool TelegramSound { get; set; }
    public bool TelegramRemind { get; set; } = true;
    public bool TelegramDirect { get; set; }
    public HashSet<long> TelegramSelected { get; set; } = new();
    public bool VerticalDock { get; set; } = true;
    public bool Private { get; set; } = true;
    public string Filter { get; set; } = "";
    public string Note { get; set; } = ""; // Single note in versions up to 1.6.
    public List<IslandNote> Notes { get; set; } = [];
    public bool ShowPinnedNote { get; set; } = true;
    public string ReminderText { get; set; } = "";
    public DateTime? Reminder { get; set; }
    public bool TrackUsage { get; set; } = true;
    public bool FullScreen { get; set; } = true;
    public bool ShowChanges { get; set; } = true;
    public bool Snow { get; set; } = true;
    public bool Glass { get; set; } = true;
    public bool GlassInGames { get; set; } = true;
    public int GlassLevel { get; set; } = 1;
    public int Atmosphere { get; set; } // SkyLandscape.Compose, or a legacy scene (0–8)
    public int SkyStrength { get; set; } = 1;
    public bool SkyLightning { get; set; } = true;
    public bool SkySparkles { get; set; } = true;
    public bool IdleDim { get; set; } = true;
    public bool Animate { get; set; } = true;
    public bool ShowClipboard { get; set; } = true;
    public bool PrivateClipboard { get; set; }
    public bool ShowNames { get; set; } = true;
    public bool Tint { get; set; } = true;
    public int MicColor { get; set; }
    public int MicSymbol { get; set; }
    public bool Magnetic { get; set; } = true;
    public double AnchorX { get; set; } = -1;
    public double AnchorY { get; set; } = -1;
    public bool Locked { get; set; }
    public bool Bottom { get; set; }
    public bool MusicAlerts { get; set; } = true;
    public bool MonitorDownloads { get; set; }
    public bool ShowGameFps { get; set; } = true;
    public bool ShowGamePing { get; set; } = true;
    public Dictionary<string, double[]> PingAreas { get; set; } = new();
    public Dictionary<string, double[]> Satellites { get; set; } = new();
    public bool SteamProgress { get; set; } = true;
    public bool TorrentProgress { get; set; } = true;
    public bool PeripheralPower { get; set; } = true;
    public bool VpnIndicator { get; set; } = true;
    public bool LiquidVolume { get; set; } = true;
    public bool CoverColors { get; set; } = true;
    public bool SplitActivities { get; set; } = true;
    public bool WeatherScene { get; set; } = true;
    public bool WeatherLocation { get; set; }
    public string WeatherCity { get; set; } = "";
    public double? CityLatitude { get; set; }
    public double? CityLongitude { get; set; }
    public int Position { get; set; } = 1;
    public int Scale { get; set; } = 1;
    public int Monitor { get; set; }
    public int Look { get; set; }
    public int Minutes { get; set; } = 25; // Fallback for settings from 1.3 and earlier.
    public int? TimerSeconds { get; set; }
    public int PauseMilliseconds { get; set; }
    public string Photo { get; set; } = "";
    public string Day { get; set; } = "";
    public Dictionary<string,int> Usage { get; set; } = new();
    public List<string> Programs { get; set; } = new();
    public List<string> Likes { get; set; } = new();
    public DateTime QuietUntil { get; set; }
    public int TimerCount { get; set; }
    public int Tracks { get; set; }
    public DateTime? TimerUntil { get; set; }
    public bool ShowMediaIcon { get; set; } = true;
    public bool ShowBattery { get; set; } = true;

    // Tabs in the expanded panel (Media is always enabled).
    public bool ShowViewCalendar { get; set; } = true;
    public bool ShowViewTray { get; set; } = true;
    public bool ShowViewBt { get; set; } = true;

    void IJsonOnDeserialized.OnDeserialized()
    {
        PingAreas ??= new();
        Satellites ??= new();
        MigrateNotes();
    }

    internal void MigrateNotes()
    {
        Notes ??= [];
        Notes.RemoveAll(n => n is null);
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var note in Notes)
        {
            note.Text ??= "";
            if (string.IsNullOrWhiteSpace(note.Id) || !ids.Add(note.Id))
            {
                note.Id = Guid.NewGuid().ToString("N");
                ids.Add(note.Id);
            }
        }
        if (!string.IsNullOrWhiteSpace(Note) && !Notes.Any(n => n.Text == Note))
            Notes.Add(new IslandNote { Text = Note });
        Note = "";
    }
}
