using System.IO;
using System.Text.Json;

namespace DynamicIsland.Core;

public class SettingsService
{
    private readonly string? filePath;
    private readonly bool loadFailed;

    public AppSettings Current { get; private set; } = new();

    public event Action? Changed;

    public SettingsService() : this(App.Checking ? null : Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DynamicIsland.Personal"))
    {
    }

    // Checks use an in-memory instance or a disposable, isolated profile directory.
    internal SettingsService(string? directory)
    {
        if (directory == null) return;
        filePath = Path.Combine(directory, "settings.json");
        try
        {
            using var json = JsonDocument.Parse(File.Exists(filePath) ? File.ReadAllText(filePath) : "{}");
            Current = json.RootElement.Deserialize<AppSettings>() ?? throw new JsonException();
        }
        catch (Exception ex)
        {
            // Never replace an unreadable notebook with a fresh empty one on the next autosave.
            loadFailed = true;
            AppLog.Write($"Cannot load settings ({ex.GetType().Name})");
        }
        Current.Language = SupportedLanguages.Normalize(Current.Language);
    }

    public void Update(Action<AppSettings> mutate)
    {
        mutate(Current);
        Current.Language = SupportedLanguages.Normalize(Current.Language);
        Save();
        Changed?.Invoke();
    }

    public void Save() => TrySave();

    public bool TrySave()
    {
        if (filePath == null) return true;
        if (loadFailed) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
            File.WriteAllText(filePath + ".tmp", JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(filePath + ".tmp", filePath, true);
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Write($"Cannot save settings ({ex.GetType().Name})");
            return false;
        }
    }
}
