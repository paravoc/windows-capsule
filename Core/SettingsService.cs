using System.IO;
using System.Text.Json;

namespace DynamicIsland.Core;

public class SettingsService
{
    private static readonly string Dir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DynamicIsland.Personal");
    private static readonly string FilePath = Path.Combine(Dir, "settings.json");
    private readonly bool loadFailed;

    public AppSettings Current { get; private set; } = new();

    public event Action? Changed;

    public SettingsService()
    {
        if (App.Checking) return;
        try
        {
            if (File.Exists(FilePath))
                Current = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? throw new JsonException();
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
        if (App.Checking) return true;
        if (loadFailed) return false;
        try
        {
            Directory.CreateDirectory(Dir);
            File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(FilePath + ".tmp", FilePath, true);
            return true;
        }
        catch (Exception ex)
        {
            AppLog.Write($"Cannot save settings ({ex.GetType().Name})");
            return false;
        }
    }
}
