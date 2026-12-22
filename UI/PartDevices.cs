using System.Security.Cryptography;
using System.Text;
using System.Windows.Media;
using DynamicIsland.Core;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    const string PowerPrefix = "power:";
    readonly Dictionary<string, PowerDevice> powerIndex = new(StringComparer.Ordinal);
    PowerDevice[]? indexedReadings;

    // Keep positions attached to the same physical device across reorderings.
    // A settings key contains neither a Windows device path nor a display name.
    static string PowerPartId(PowerDevice d)
    {
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(d.Id));
        return PowerPrefix + Convert.ToHexString(digest.AsSpan(0, 16));
    }

    static bool IsPowerPart(string id) =>
        id.Length == PowerPrefix.Length + 32 && id.StartsWith(PowerPrefix, StringComparison.Ordinal) &&
        !id.AsSpan(PowerPrefix.Length).ContainsAnyExcept("0123456789ABCDEF".AsSpan());

    static bool ReportsPower(PowerDevice d) =>
        !string.IsNullOrEmpty(d.Id) && (d.Percent.HasValue || d.Band.HasValue);

    // PollDevices publishes an immutable snapshot. The mini-windows refresh
    // much more often, so only rebuild the index on a new snapshot.
    Dictionary<string, PowerDevice> PowerIndex()
    {
        if (indexedReadings == deviceReadings) return powerIndex;
        indexedReadings = deviceReadings;
        powerIndex.Clear();
        if (deviceReadings != null)
            foreach (var d in deviceReadings)
                if (ReportsPower(d)) powerIndex.TryAdd(PowerPartId(d), d);
        return powerIndex;
    }

    string[] PowerParts()
    {
        var devices = PowerIndex();
        return S.PeripheralPower && devices.Count > 0 ? devices.Keys.ToArray() : [ChargePart];
    }

    string PowerPartTitle(string id) => PowerIndex().TryGetValue(id, out var d)
        ? d.Name : "Заряд устройства";

    (string glyph, string label, SolidColorBrush ink) ReadPowerPart(string id)
    {
        if (!S.PeripheralPower) return ("\uEBA0", "Выкл", Gray);
        if (!PowerIndex().TryGetValue(id, out var d)) return ("\uEBA0", "—", Gray);
        return (DeviceGlyph(d.Kind, d.Source), d.Label, d.Low ? Amber : d.Charging ? Blue : Mint);
    }
}
