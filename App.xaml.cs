using System.Windows;
using DynamicIsland.Core;
using DynamicIsland.Presence;
using DynamicIsland.UI;

namespace DynamicIsland;

public partial class App : Application
{
    internal static bool Checking { get; private set; }
    internal static bool Preview { get; private set; }
    private Mutex? _mutex;
    private TopWindow? _top;
    private EventWaitHandle? _activate;
    private RegisteredWaitHandle? _wait;
    private TrayIcon? _tray;
    private SettingsWindow? _settingsWin;
    private bool _servicesStopped;

    public static SettingsService Settings { get; private set; } = null!;
    public static LocalizationService Loc { get; private set; } = null!;
    public static ThemeService Theme { get; private set; } = null!;
    public static MediaService Media { get; private set; } = null!;
    public static AudioVisualizerService Visualizer { get; private set; } = null!;
    public static NotificationService Notifications { get; private set; } = null!;
    public static PresenceManager Presences { get; private set; } = null!;
    public static FileTrayService FileTray { get; private set; } = null!;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, ex) =>
        {
            AppLog.WriteException("Unhandled UI exception", ex.Exception);
            ex.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (_, ex) =>
        {
            if (ex.ExceptionObject is Exception exception)
                AppLog.WriteException("Unhandled process exception", exception);
        };
        TaskScheduler.UnobservedTaskException += (_, ex) =>
        {
            AppLog.WriteException("Unobserved task exception", ex.Exception);
            ex.SetObserved();
        };

        // Share the verification sandbox (memory-only settings, no instance
        // signalling, updates or live services) but keep a visible window.
        Preview = e.Args.Contains("--preview");
        Checking = Preview || e.Args.Length == 2 && e.Args[0] is "--verify" or "--verify-media" or "--verify-toast" or "--verify-motion" or "--verify-handy" or "--verify-fps" or "--verify-winter" or "--verify-drag" or "--verify-notes";
        if (!Checking)
        {
            _mutex = new Mutex(true, @"Local\DynamicIslandPersonal", out var isNew);
            _activate = new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\DynamicIslandPersonal_Show");
            if (!isNew) { _activate.Set(); Shutdown(); return; }
        }
        System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("ru-RU");

        Settings = new SettingsService();
        if (!Checking && Settings.Current.AutoUpdate && UpdateService.TryInstall(automatic: true))
        {
            Shutdown();
            return;
        }
        Loc = new LocalizationService(Settings);
        Theme = new ThemeService(Settings);
        Media = new MediaService();
        Visualizer = new AudioVisualizerService();
        Notifications = new NotificationService();
        Presences = new PresenceManager();
        FileTray = new FileTrayService();

        if (Preview)
        {
            Settings.Current.AnchorX = .5;
            Settings.Current.AnchorY = .25;
            ShutdownMode = System.Windows.ShutdownMode.OnMainWindowClose;
            MainWindow = _top = new TopWindow();
            _top.Show();
            _top.Expand(true, 32);
            return;
        }
        if (Checking)
        {
            int code = await TopWindow.Verify(e.Args[0], e.Args[1]);
            Shutdown(code);
            return;
        }
        if (e.Args.Contains("--original")) new IslandWindow().Show();
        else
        {
            _top = new TopWindow();
            _top.Show();
            if (e.Args.Contains("--expand")) _top.Expand(true);
            _wait = ThreadPool.RegisterWaitForSingleObject(_activate!, (_,_) => Dispatcher.BeginInvoke(() => _top?.Expand(true)), null, Timeout.Infinite, false);
        }

        _tray = new TrayIcon(() => { if (_top == null) OpenSettings(); else _top.Expand(true, 8); }, ExitApp);

        if (_top == null) MemoryTrimmer.Start();
        if (e.Args.Contains("--settings")) OpenSettings();

        await Media.InitAsync();
        if (Settings.Current.ShowNotifications || Settings.Current.TelegramAlerts)
            _ = Notifications.InitAsync();
    }

    internal void OpenSettings()
    {
        if (_settingsWin is { IsLoaded: true })
        {
            _settingsWin.Activate();
            return;
        }
        _settingsWin = new SettingsWindow();
        _settingsWin.Show();
        _settingsWin.Activate();
    }

    internal void ExitApp()
    {
        StopServices();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        StopServices();
        _mutex?.Dispose();
        base.OnExit(e);
    }

    private void StopServices()
    {
        if (_servicesStopped) return;
        _servicesStopped = true;
        _wait?.Unregister(null);
        _activate?.Dispose();
        _top?.Finish();
        MemoryTrimmer.Stop();
        Visualizer?.Dispose();
        Media?.Dispose();
        Notifications?.Dispose();
        _tray?.Dispose();
    }
}
