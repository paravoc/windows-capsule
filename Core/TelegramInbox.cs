using System.Text;

namespace DynamicIsland.Core;

internal sealed record TelegramItem(uint Id, string Title, string Body, DateTimeOffset Created, bool Redacted)
{
    internal string Initials
    {
        get
        {
            if (Redacted) return "TG";
            var result = new StringBuilder(4);
            bool start = true;
            int count = 0;
            foreach (var rune in Title.EnumerateRunes())
            {
                if (!Rune.IsLetter(rune)) { start = true; continue; }
                if (!start) continue;
                result.Append(Rune.ToUpperInvariant(rune).ToString());
                if (++count == 2) break;
                start = false;
            }
            return count == 0 ? "TG" : result.ToString();
        }
    }
}

// Only the notifications delivered during this session are kept in memory.
internal sealed class TelegramInbox
{
    const int Capacity = 20;
    readonly List<TelegramItem> items = new(Capacity);
    readonly HashSet<uint> unseen = new();
    internal IReadOnlyList<TelegramItem> Items { get; }
    internal int Unseen => unseen.Count;

    internal TelegramInbox() => Items = items.AsReadOnly();

    static string Preview(string value, int limit)
    {
        if (string.IsNullOrWhiteSpace(value)) return "";
        var result = new StringBuilder(Math.Min(value.Length, limit));
        foreach (var rune in value.EnumerateRunes())
        {
            if (result.Length + rune.Utf16SequenceLength > limit) break;
            if (Rune.IsControl(rune) || Rune.IsWhiteSpace(rune))
            {
                if (result.Length > 0 && result[^1] != ' ') result.Append(' ');
            }
            else result.Append(rune.ToString());
        }
        return result.ToString().TrimEnd();
    }

    internal void Add(TelegramItem item)
    {
        var safe = item.Redacted
            ? item with { Title = "Telegram", Body = "Новое сообщение" }
            : item with { Title = Preview(item.Title, 100), Body = Preview(item.Body, 600) };
        int old = items.FindIndex(m => m.Id == safe.Id);
        if (old >= 0) items.RemoveAt(old);
        else unseen.Add(safe.Id);
        int index = items.FindIndex(m => m.Created <= safe.Created);
        items.Insert(index < 0 ? items.Count : index, safe);
        if (items.Count > Capacity) Remove(items[^1].Id);
    }

    internal void MarkSeen() => unseen.Clear();
    internal void RemoveSeen() => items.RemoveAll(item => !unseen.Contains(item.Id));
    internal void Clear() { items.Clear(); unseen.Clear(); }
    internal void Remove(uint id)
    {
        items.RemoveAll(m => m.Id == id);
        unseen.Remove(id);
    }
}
