using System.Text;
using System.Text.Json.Serialization;

namespace DynamicIsland.Core;

public sealed class IslandNote
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Text { get; set; } = "";
    public bool Pinned { get; set; }
    public DateTime Updated { get; set; } = DateTime.Now;
    public DateTime? RemindAt { get; set; }
    public bool Archived { get; set; }

    [JsonIgnore]
    public string Title
    {
        get
        {
            foreach (var raw in Text.AsSpan().EnumerateLines())
            {
                var line = raw.Trim();
                if (!line.IsEmpty) return line.ToString();
            }
            return "Новая заметка";
        }
    }

    [JsonIgnore]
    public string Preview
    {
        get
        {
            const int limit = 240;
            bool skippedTitle = false;
            var result = new StringBuilder();
            foreach (var raw in Text.AsSpan().EnumerateLines())
            {
                var line = raw.Trim();
                if (line.IsEmpty) continue;
                if (!skippedTitle) { skippedTitle = true; continue; }
                if (result.Length >= limit - 1) { result.Append('…'); break; }
                if (result.Length > 0) result.Append(' ');
                int room = limit - result.Length;
                if (line.Length <= room) { result.Append(line); continue; }
                if (char.IsHighSurrogate(line[room - 1])) room--;
                result.Append(line[..room]).Append('…');
                break;
            }
            return result.ToString();
        }
    }
}

internal static class NoteBook
{
    static string Fold(string text) => text.Replace('ё', 'е').Replace('Ё', 'Е');

    internal static IEnumerable<IslandNote> List(AppSettings settings, string query = "", bool archived = false)
    {
        var matches = settings.Notes.Where(n => n.Archived == archived);
        if (!string.IsNullOrWhiteSpace(query))
        {
            var words = Fold(query).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            matches = matches.Where(note =>
            {
                var text = Fold(note.Text);
                return words.All(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
            });
        }
        return matches.OrderByDescending(n => n.Pinned).ThenByDescending(n => n.Updated);
    }

    internal static IslandNote[] Pinned(AppSettings settings, IEnumerable<IslandNote>? active = null) =>
        !settings.ShowPinnedNote ? [] : (active ?? List(settings))
            .Where(n => n.Pinned && !n.Archived && !string.IsNullOrWhiteSpace(n.Text)).ToArray();

    internal static IslandNote[] Due(AppSettings settings, DateTime now)
    {
        var due = settings.Notes.Where(n => !n.Archived && n.RemindAt <= now)
            .OrderBy(n => n.RemindAt).ToArray();
        foreach (var note in due) note.RemindAt = null;
        return due;
    }
}
