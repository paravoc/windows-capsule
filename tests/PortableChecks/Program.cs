using DynamicIsland.UI;
using DynamicIsland.Core;

int passed = 0;
try
{
    void Check(bool ok, string description)
    {
        if (!ok) throw new InvalidOperationException(description);
        Console.WriteLine($"OK {description}");
        passed++;
    }
    TopWindow.VerifyNoteStorage(Check);
    TelegramChecks.Run(Check);
    SteamChecks.Run(Check);
    UTorrentChecks.Run(Check);
    Check(GamePing.FromCaption("Example | 100 FPS | Ping: 42 ms")==42 && GamePing.FromCaption("Игра · Пинг 93 мс")==93,
        "Only explicit ping in a game title");
    Check(GamePing.FromCaption("VODKA 30 fps 33.3 ms/frame")==null && GamePing.FromCaption("RTT 18 ms/frame")==null
        && GamePing.FromCaption("Frame latency: 21 ms")==null,"Frame times cannot masquerade as ping");
    Check(GamePing.FromRegion(" 27 мс ")==27 && GamePing.FromRegion("Ping: 135 ms")==135 && GamePing.FromRegion("42")==42,
        "Read one selected latency in the game HUD");
    Check(GamePing.FromRegion("60 FPS 47 ms")==null && GamePing.FromRegion("0 ms")==null && GamePing.FromRegion("16.7 ms")==null,
        "Reject ambiguous, missing or frame data");
    Check(!GamePing.Valid([0,0,1.1,1]) && !GamePing.Valid(null) && !GamePing.Fits(1000,800) && GamePing.Valid([.92,.1,.08,.04]),
        "HUD region must fit in the active game");
    WidgetChecks.Run(Check);
    await UpdateChecks.Run(Check);
    if (args is ["--signed-update", var manifest, var installer, var terms])
        await UpdateChecks.Signed(Check, manifest, installer, terms);
    else if (args.Length != 0)
        throw new ArgumentException("Expected --signed-update <manifest> <installer> <terms>");
    Console.WriteLine($"{passed} portable checks passed.");
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine($"FAIL {error}");
    return 1;
}
