using System.Text.Json;
using DynamicIsland.Core;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    internal static void VerifyNoteStorage(Action<bool,string> check)
    {
        static AppSettings Reload(object data) => JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(data))!;
        var now = new DateTime(2026, 12, 21, 14, 30, 0, DateTimeKind.Local);
        const string text = " \r\n  Ёлка  \r\n\r\n Подарки \n  Ленты  ";
        var book = Reload(new { Note = text, Reminder = now, ReminderText = "Перерыв" });
        var first = book.Notes.Single();
        book.MigrateNotes();
        check(book.Note == "" && book.Notes.Single() == first && first.Text == text && !first.Pinned,
            "Legacy note migrated once with all spaces and line endings");
        check(first.Title == "Ёлка" && first.Preview == "Подарки Ленты" && NoteBook.Pinned(book).Length == 0,
            "First meaningful line and hidden unpinned note");
        first.Pinned = true; first.Updated = now.AddDays(-1); first.RemindAt = now;
        var recent = new IslandNote { Text = "Список", Updated = now, RemindAt = now.AddMinutes(1) };
        var archived = new IslandNote { Text = "Ёлка", Archived = true, Pinned = true, RemindAt = now };
        book.Notes.AddRange([recent, archived]);
        check(NoteBook.Pinned(book).Single() == first && NoteBook.List(book).SequenceEqual([first, recent])
            && NoteBook.List(book, archived:true).Single() == archived, "Pinned ordering and archive separation");
        check(NoteBook.List(book, "ЛЕНТЫ  елка").Single() == first && !NoteBook.List(book, "ёлка книга").Any(),
            "All Russian search terms match across lines, ignoring case and ё/е");
        var copy = Reload(book);
        check(copy.Notes.Count == 3 && NoteBook.Pinned(copy).Single().Id == first.Id && copy.Notes[0].Text == text
            && copy.Notes[2].Archived, "Notes, IDs and flags survive JSON roundtrip");
        check(NoteBook.Due(copy, now).Single().Id == first.Id && NoteBook.Due(copy, now).Length == 0
            && NoteBook.Due(copy, now.AddMinutes(1)).Single().Id == recent.Id && copy.Notes[2].RemindAt == now
            && copy.Reminder == now && copy.ReminderText == "Перерыв", "Independent one-shot reminders and generic reminder");
        var repaired = Reload(new { Note = " \n ", Notes = new object?[] { null, new { Id = "a", Text = (string?)null }, new { Id = "a" } } });
        check(repaired.Notes.Count == 2 && repaired.Notes[0].Id != repaired.Notes[1].Id && repaired.Notes[0].Text == "",
            "Blank legacy text and malformed note entries");
        var duplicate = Reload(new { Note = text, Notes = new[] { first } });
        check(duplicate.Notes.Single().Id == first.Id && duplicate.Note == "",
            "Mixed old and new storage does not duplicate an existing note");
        var missing = Reload(new { Note = text, Notes = (IslandNote[]?)null });
        check(missing.Notes.Single().Text == text && !missing.Notes[0].Pinned,
            "Null list is repaired before legacy text is migrated");
        var prefix = new string('я', 239);
        var longNote = new IslandNote { Text = $"Заголовок\n{prefix}😊" };
        check(longNote.Preview == prefix + "…", "Clipped preview does not split a surrogate pair");
        var emptyPin = new IslandNote { Pinned = true, Text = " \t\n" };
        recent.Pinned = true;
        book.Notes.Add(emptyPin);
        check(NoteBook.Pinned(book).SequenceEqual([recent, first]),
            "Only nonblank active pins enter the carousel in newest-first order");
        book.ShowPinnedNote = false;
        var hidden = Reload(book);
        check(NoteBook.Pinned(hidden).Length == 0 && hidden.Notes[0].Pinned && hidden.Notes[1].Pinned,
            "Hiding the carousel preserves pins across a settings roundtrip");
        recent.RemindAt = now.AddMinutes(-2);
        check(NoteBook.Due(book, now).SequenceEqual([recent, first]) && !NoteBook.Due(book, now).Any()
            && archived.RemindAt == now, "Overdue reminders fire once in due-time order and skip archived notes");
    }
}
