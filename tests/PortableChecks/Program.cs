using DynamicIsland.UI;

int passed = 0;
try
{
    TopWindow.VerifyNoteStorage((ok, description) =>
    {
        if (!ok) throw new InvalidOperationException(description);
        Console.WriteLine($"OK {description}");
        passed++;
    });
    Console.WriteLine($"{passed} portable checks passed.");
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine($"FAIL {error}");
    return 1;
}
