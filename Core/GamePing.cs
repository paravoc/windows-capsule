using System.Text.RegularExpressions;

namespace DynamicIsland.Core;

// Only explicitly labelled network values count in a window title. In the
// user-selected HUD rectangle we also accept a single isolated number.
internal static partial class GamePing
{
    const RegexOptions Options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
    const string Label = @"(?:ping|пинг|rtt|network latency|задержка сети)";
    const string Unit = @"(?:ms|мс|mс|мs)";
    [GeneratedRegex(@"\b" + Label + @"\s*[:=]?\s*([0-9]{1,4})\s*" + Unit + @"\b(?!\s*/)", Options)]
    private static partial Regex Caption();
    [GeneratedRegex(@"^\s*(?:" + Label + @"\s*[:=]?\s*)?([0-9]{1,4})\s*(?:" + Unit + @")?\s*$", Options)]
    private static partial Regex Single();

    static int? Value(Match match) => match.Success && int.TryParse(match.Groups[1].Value, out int ms)
        && ms is >0 and <=9999 ? ms : null;
    internal static int? FromCaption(string title) => Value(Caption().Match(title));
    internal static int? FromRegion(string text) => Value(Single().Match(text));

    internal static bool Valid(double[]? a) => a is [>=0 and <1, >=0 and <1, >0 and <=1, >0 and <=1]
        && a[0]+a[2]<=1.000001 && a[1]+a[3]<=1.000001;
    internal static bool Fits(int w, int h) => w is >=8 and <=480 && h is >=7 and <=144;
}
