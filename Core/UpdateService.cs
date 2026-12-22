using Microsoft.Win32;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;

namespace DynamicIsland.Core;

internal sealed class UpdateService
{
    internal static readonly Version Current = new(typeof(App).Assembly.GetName().Version!.ToString(3));
    static readonly HttpClient Http = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false
    });
    static readonly UpdateFeed Feed = new(Http, Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DynamicIsland.Personal", "Updates"));
    internal static bool Installed
    {
        get
        {
            try
            {
                var app = Registry.GetValue(@"HKEY_CURRENT_USER\Software\paravoc\WindowsCapsule", "AcceptedInstall", null) as string;
                return !string.IsNullOrEmpty(app) && string.Equals(Path.Combine(app, "DynamicIsland.exe"),
                    Environment.ProcessPath, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }
    }

    static bool CanApplyAutomatically(UpdateManifest release)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Terms.txt");
        return Installed && File.Exists(path) && release.SameTerms(File.ReadAllText(path));
    }

    internal bool Busy { get; private set; }
    internal bool Prepared { get; private set; }
    internal bool Review { get; private set; }
    internal string Status { get; private set; } = "Проверка обновлений на GitHub";
    CancellationTokenSource? active;

    internal void Cancel() => active?.Cancel();

    internal async Task Check(bool automatic)
    {
        if (Busy || App.Checking || (automatic && !Installed)) return;
        Busy = true;
        using var request = new CancellationTokenSource(TimeSpan.FromMinutes(15));
        active = request;
        try
        {
            Status = "Ищу новую версию…";
            var data = await Feed.Fetch(request.Token);
            var release = UpdateManifest.Read(data);
            if (!release.IsNewerThan(Current))
            {
                Status = "Установлена последняя версия";
                return;
            }
            var progress = new Progress<int>(p => {
                if (active == request) Status = $"Загружаю {release.Version} · {p}%";
            });
            await Feed.Stage(data, Current, progress, request.Token);
            request.Token.ThrowIfCancellationRequested();
            Review = !CanApplyAutomatically(release);
            Prepared = true;
            Status = Review ? $"Версия {release.Version} · открой установщик" : $"Версия {release.Version} готова";
        }
        catch (OperationCanceledException) { Status = request.IsCancellationRequested ? "Проверка остановлена" : "Нет ответа от GitHub"; }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound) { Status = "Обновление пока не опубликовано"; }
        catch (HttpRequestException) { Status = "Не удалось связаться с GitHub"; }
        catch (Exception ex)
        {
            AppLog.Write($"Update check failed ({ex.GetType().Name})");
            Status = "Обновление не прошло проверку";
        }
        finally { Busy = false; active = null; }
    }

    // Called at the next normal launch, or explicitly from the settings page.
    // Re-read the signed record and keep the installer locked through launch.
    internal static bool TryInstall(bool automatic)
    {
        if (App.Checking || (automatic && !Installed)) return false;
        try
        {
            var release = Feed.Ready(Current);
            if (release == null)
            {
                File.Delete(Feed.Pending);
                File.Delete(Feed.Setup);
                return false;
            }
            bool unattended = CanApplyAutomatically(release);
            if (automatic && !unattended) return false;
            using var stream = File.OpenRead(Feed.Setup);
            release.CheckFile(stream);
            var info = new ProcessStartInfo(Feed.Setup)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(Feed.Setup)!
            };
            if (unattended)
                info.Arguments = "/SILENT /NORESTART /NOCLOSEAPPLICATIONS /CAPSULEUPDATE=1";
            // Consume the request once, so a failed update cannot loop at login.
            File.Delete(Feed.Pending);
            using var child = Process.Start(info);
            return child != null;
        }
        catch (Exception ex)
        {
            if (ex is InvalidDataException or CryptographicException or System.Text.Json.JsonException or FormatException)
                try { File.Delete(Feed.Pending); } catch { }
            if (ex is not DirectoryNotFoundException)
                AppLog.Write($"Update launch failed ({ex.GetType().Name})");
            return false;
        }
    }

    internal void InstallNow()
    {
        if (!Prepared || Busy || App.Checking) return;
        if (!App.Settings.TrySave())
        {
            Status = "Не удалось сохранить заметки";
            return;
        }
        if (TryInstall(false)) ((App)System.Windows.Application.Current).ExitApp();
        else { Prepared = false; Status = "Проверь обновления ещё раз"; }
    }
}
