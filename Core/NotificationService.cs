using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace DynamicIsland.Core;

public class ToastInfo
{
    public string App = "";
    public string Title = "";
    public string Body = "";
    public bool Telegram;
    public bool Redacted;
    public uint NotificationId;
    public DateTimeOffset Created;
}

/// <summary>Reads native Windows toasts on the UI dispatcher. Only an explicit user
/// action may request permission. No message content is retained by the listener.</summary>
public class NotificationService : IDisposable
{
    // Each activation owns its timer, snapshot and in-flight work. The WinRT singleton
    // can outlive a subscription, so its identity alone cannot reject late results.
    private sealed class Watch(UserNotificationListener listener)
    {
        internal readonly UserNotificationListener Listener = listener;
        internal readonly System.Windows.Threading.DispatcherTimer Timer = new()
        {
            Interval = TimeSpan.FromMilliseconds(550)
        };
        internal readonly Dictionary<uint, DateTimeOffset> Seen = new();
        internal Task? Starting;
        internal DateTimeOffset? StartedAt;
        internal bool Polling;
    }

    private Watch? _watch;
    public bool Available { get; private set; }
    public event Action<ToastInfo>? Toast;

    public Task InitAsync(bool requestAccess = false)
    {
        if (_watch is { } current)
        {
            if (current.Starting is { IsCompleted: false } pending) return pending;
            if (!requestAccess || HasAccess(current)) return PollAsync(current);
            Dispose();
        }

        try
        {
            var watch = new Watch(UserNotificationListener.Current);
            _watch = watch;
            watch.Timer.Tick += async (_, _) => await PollAsync(watch);
            return watch.Starting = StartAsync(watch, requestAccess);
        }
        catch
        {
            Dispose();
            return Task.CompletedTask;
        }
    }

    private async Task StartAsync(Watch watch, bool requestAccess)
    {
        if (requestAccess && !App.Checking && !HasAccess(watch))
        {
            try { await watch.Listener.RequestAccessAsync(); }
            catch { /* Windows may refuse requests from an unpackaged app. */ }
        }
        if (_watch != watch) return;
        // An existing opt-in can recover if the user later grants access in Settings.
        watch.Timer.Start();
        await PollAsync(watch);
    }

    private static bool HasAccess(Watch watch)
    {
        try { return watch.Listener.GetAccessStatus() == UserNotificationListenerAccessStatus.Allowed; }
        catch { return false; }
    }

    private bool CanPoll(Watch watch)
    {
        if (_watch != watch) return false;
        Available = HasAccess(watch);
        var cfg = App.Settings.Current;
        if (Available && (cfg.ShowNotifications || cfg.TelegramAlerts)) return true;
        watch.StartedAt = null;
        watch.Seen.Clear();
        return false;
    }

    internal static bool IsTelegram(string displayName, string appId, string packageFamily)
    {
        // Telegram Desktop uses a hexadecimal instance suffix for portable installs.
        // Store builds expose the package family and the Store app ID.
        const string desktop = "Telegram.TelegramDesktop";
        const string store = "TelegramMessengerLLP.TelegramDesktop_";
        const StringComparison ci = StringComparison.OrdinalIgnoreCase;
        if (packageFamily.StartsWith(store, ci) ||
            appId.StartsWith(store, ci) && appId.EndsWith("!" + desktop + ".Store", ci)) return true;
        if (appId.Equals(desktop, ci) || appId.Equals(desktop + ".Store", ci)) return true;
        if (appId.StartsWith(desktop + ".", ci) && appId.Length == desktop.Length + 33 &&
            appId.AsSpan(desktop.Length + 1).IndexOfAnyExcept("0123456789abcdefABCDEF") < 0) return true;

        // Only fall back to an exact display name if Windows exposes no identity.
        // Never classify based on user-supplied title/body text or partial names.
        if (appId.Length != 0 || packageFamily.Length != 0) return false;
        string name = displayName.Trim();
        return name.Equals("Telegram", ci) || name.Equals("Telegram Desktop", ci);
    }

    internal static bool ShouldNotify(AppSettings cfg, string app, bool isTelegram,
        out bool telegram, out bool redacted)
    {
        telegram = cfg.TelegramAlerts && isTelegram && !cfg.TelegramDirect;
        redacted = telegram ? cfg.TelegramPrivate || (cfg.ShowNotifications && cfg.Private) : cfg.Private;
        if (isTelegram && cfg.TelegramDirect) return false;
        if (telegram) return true;
        if (!cfg.ShowNotifications) return false;
        return string.IsNullOrWhiteSpace(cfg.Filter) ||
            cfg.Filter.Split([',', ';'], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Any(x => app.Contains(x, StringComparison.OrdinalIgnoreCase));
    }

    private async Task PollAsync(Watch watch)
    {
        if (watch.Polling || !CanPoll(watch)) return;
        watch.Polling = true;
        var started = watch.StartedAt ??= DateTimeOffset.UtcNow;
        try
        {
            var notifications = await watch.Listener.GetNotificationsAsync(NotificationKinds.Toast);
            if (!CanPoll(watch)) return;

            // Replaced toasts can reuse an ID. Keep only the newest version per ID
            // in this snapshot. No title, body or sender is used as a deduplication key.
            var latest = new Dictionary<uint, (DateTimeOffset Created, UserNotification Item)>();
            foreach (var item in notifications)
            {
                try
                {
                    uint id = item.Id;
                    var created = item.CreationTime;
                    if (!latest.TryGetValue(id, out var previous) || created >= previous.Created)
                        latest[id] = (created, item);
                }
                catch { /* An app may have dismissed the toast during enumeration. */ }
            }
            foreach (var (id, version) in latest.OrderBy(x => x.Value.Created))
            {
                if (_watch != watch) return;
                if (watch.Seen.TryGetValue(id, out var seen) && seen >= version.Created) continue;
                watch.Seen[id] = version.Created;
                // Skip older history, while keeping notifications published during the first query.
                if (version.Created < started) continue;
                var info = ReadToast(version.Item, id, version.Created);
                if (info != null) Toast?.Invoke(info);
            }
            if (watch.Seen.Count > 512)
                foreach (var id in watch.Seen.Keys.Where(id => !latest.ContainsKey(id)).ToArray())
                    watch.Seen.Remove(id);
        }
        catch
        {
            // Access can be revoked while a request is pending. Recheck even if
            // Windows reported the change as an exception rather than an empty list.
            if (_watch == watch) CanPoll(watch);
        }
        finally { watch.Polling = false; }
    }

    private static ToastInfo? ReadToast(UserNotification item, uint id, DateTimeOffset created)
    {
        var cfg = App.Settings.Current;
        string name = "", appId = "", family = "";
        try { name = item.AppInfo?.DisplayInfo?.DisplayName ?? ""; } catch { }
        if (cfg.TelegramAlerts || cfg.TelegramDirect)
        {
            try { appId = item.AppInfo?.AppUserModelId ?? ""; } catch { }
            try { family = item.AppInfo?.PackageFamilyName ?? ""; } catch { }
        }
        if (!ShouldNotify(cfg, name, (cfg.TelegramAlerts || cfg.TelegramDirect) && IsTelegram(name, appId, family),
                out var telegram, out var redacted)) return null;

        var info = new ToastInfo
        {
            App = string.IsNullOrWhiteSpace(name) ? (telegram ? "Telegram" : "Приложение Windows") : name,
            Telegram = telegram,
            Redacted = redacted,
            NotificationId = id,
            Created = created
        };
        if (redacted)
        {
            info.Title = telegram ? "Новое сообщение" : "Новое уведомление";
            info.Body = "Содержимое скрыто";
            return info;
        }

        // The text binding is never accessed for redacted or excluded notifications.
        try
        {
            var texts = item.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric)?.GetTextElements();
            if (texts is { Count: > 0 }) info.Title = texts[0].Text ?? "";
            if (texts is { Count: > 1 })
                info.Body = string.Join(" · ", texts.Skip(1).Select(t => t.Text).Where(t => !string.IsNullOrWhiteSpace(t)));
        }
        catch { }
        if (info.Title.Length == 0 && info.Body.Length == 0)
        {
            if (!telegram) return null;
            info.Title = "Новое сообщение";
        }
        return info;
    }

    public void Dispose()
    {
        var watch = _watch;
        _watch = null;
        Available = false;
        watch?.Timer.Stop();
        watch?.Seen.Clear();
    }
}
