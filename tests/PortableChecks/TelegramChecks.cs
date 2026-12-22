using DynamicIsland.Core;

internal static class TelegramChecks
{
    internal static void Run(Action<bool, string> check)
    {
        var inbox = new TelegramInbox();
        var now = DateTimeOffset.UnixEpoch;
        var item = new TelegramItem(1, "  алёна\tПетрова Ивановна", "Старое", now, false);
        inbox.Add(item);
        inbox.Add(item with { Id = 3, Created = now.AddSeconds(3) });
        inbox.Add(item with { Id = 2, Created = now.AddSeconds(2) });
        check(inbox.Items.Select(x => x.Id).SequenceEqual([3u, 2u, 1u]) && inbox.Unseen == 3,
            "Telegram notifications are newest first even when delivered out of order");
        check(inbox.Items[0].Initials == "АП", "Telegram initials use at most two letters");
        inbox.Add(item with { Created = now.AddSeconds(4), Body = "Новое" });
        check(inbox.Items[0].Body == "Новое" && inbox.Items.Count == 3 && inbox.Unseen == 3,
            "Updating an existing notification does not inflate the unseen count");
        inbox.MarkSeen();
        inbox.Add(item with { Redacted = true });
        var privateItem = inbox.Items.Single(x => x.Id == item.Id);
        check(inbox.Unseen == 0 && privateItem.Title == "Telegram" && privateItem.Body == "Новое сообщение"
            && privateItem.Initials == "TG" && (item with { Redacted = true }).Initials == "TG",
            "Redaction removes the original name, text and initials on a previously seen notification");
        inbox.Clear();
        for (uint id = 1; id <= 25; id++) inbox.Add(item with { Id = id, Created = now.AddSeconds(id) });
        check(inbox.Items.Count == 20 && inbox.Unseen == 20 && inbox.Items[^1].Id == 6,
            "Eviction bounds both the list and the unseen count");
        inbox.Remove(25); inbox.Remove(25);
        check(inbox.Unseen == 19 && inbox.Items.Count == 19, "Removed notifications are no longer counted");
        inbox.Clear();
        check(inbox.Unseen == 0 && inbox.Items.Count == 0, "Clearing Telegram forgets the session");
        inbox.Add(item with { Title = new string('a', 99) + "🙂", Body = new string('b', 599) + "🙂" });
        check(inbox.Items[0].Title.Length == 99 && inbox.Items[0].Body.Length == 599,
            "Length limits preserve complete Unicode characters");
    }
}
