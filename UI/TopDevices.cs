using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using DynamicIsland.Core;

namespace DynamicIsland.UI;

public partial class TopWindow
{
    PowerDevice[]? deviceReadings;
    CancellationTokenSource? deviceScan;
    readonly HashSet<string> reportedLow = [];
    long lastDeviceScan;
    DateTime deviceReadingTime;

    void StopDevices() => deviceScan?.Cancel();

    async void PollDevices(bool force = false)
    {
        bool viewing = form == Form.Open && tab == 28;
        if (closed || App.Checking || deviceScan != null || (!viewing && !S.PeripheralPower)) return;
        if (!force && lastDeviceScan != 0)
        {
            long elapsed = Environment.TickCount64 - lastDeviceScan;
            if (elapsed < 15_000 || elapsed < 60_000 && !viewing &&
                !S.Satellites.Keys.Any(group => Members(group).Any(IsPowerPart))) return;
        }
        using var scan = new CancellationTokenSource();
        deviceScan = scan;
        try
        {
            var next = await Task.Run(() => DevicePower.ReadAsync(scan.Token), scan.Token);
            if (closed) return;
            if (deviceReadings is null || !next.SequenceEqual(deviceReadings)) deviceReadings = next;
            deviceReadingTime = DateTime.Now;
            if (S.PeripheralPower && S.ShowChanges && !Quiet && !hidden && !Miniature && currentBanner is null)
            {
                var low = NewLowDevices(next, reportedLow);
                if (low.Length != 0 && !(form == Form.Open && tab == 28))
                    Toast("Заряд устройств", low.Length == 1 ? low[0].Name : $"Низкий заряд у {low.Length} устройств",
                        low.Length == 1 ? "Низкий заряд  ·  " + low[0].Label :
                        string.Join("   ·   ", low.Select(x => $"{x.Name} {x.Label}")), "\uEBA0", 4000);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception) { deviceReadings = null; }
        finally
        {
            deviceScan = null;
            lastDeviceScan = Environment.TickCount64;
            if (!closed) ShowDeviceSummary();
            if (!closed && form == Form.Open && tab == 28) UpdatePage();
        }
    }

    static PowerDevice[] NewLowDevices(PowerDevice[] devices, HashSet<string> warned)
    {
        // A brief disconnect, an unknown level or a 20/21% oscillation should not replay a warning.
        foreach (var d in devices)
            if (d.Percent > 25 || d.Band is ChargeBand.Medium or ChargeBand.Full) warned.Remove(d.Id);
        return devices.Where(d => d.Low && warned.Add(d.Id)).ToArray();
    }

    void BuildDevices(StackPanel page)
    {
        var title = T("Заряд устройств", 17, true);
        PullFrom(title, ChargePart);
        var time = T("", 11, false, Gray);
        var reload = Icon("\uE72C", "Обновить заряд устройств", () => { PollDevices(true); UpdatePage(); }, 30, 14);
        reload.Foreground = S.Tint ? Blue : Gray;
        var header = Pair(title, Row(time, reload));
        header.Height = 33; header.Margin = new(6, 0, 0, 3);
        page.Children.Add(header);
        var cards = new StackPanel();
        page.Children.Add(cards);
        page.Children.Add(Row(B("Звук", () => Page(10), 104), B("Настройки Bluetooth", () => Launch("ms-settings:bluetooth"), 173)));
        PowerDevice[]? shown = null;
        bool? busy = null;
        refresh = () =>
        {
            bool readingNow = deviceScan != null;
            reload.IsEnabled = !readingNow;
            time.Text = readingNow ? "Обновляю…" : deviceReadings is null ? "" : deviceReadingTime.ToString("HH:mm");
            // Removing a captured row during a poll would cancel its drag.
            if (cards.IsMouseCaptureWithin || shown == deviceReadings && (shown is { Length: > 0 } || busy == readingNow)) return;
            busy = readingNow;
            shown = deviceReadings;
            cards.Children.Clear();
            if (shown is { Length: > 0 })
            {
                foreach (var device in shown) cards.Children.Add(DeviceCard(device));
                return;
            }
            var bt = T("\uE702", 27, false, S.Tint ? Blue : Gray);
            bt.FontFamily = Symbols;
            string text = readingNow ? "Ищу устройства…" : shown is null
                ? "Не удалось получить заряд" : "Пока нет данных о заряде";
            var empty = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            empty.Children.Add(Row(bt));
            var message = Row(T(text, 14, true));
            message.Margin = new(0, 10, 0, 4);
            empty.Children.Add(message);
            empty.Children.Add(Row(T("Подключи наушники, мышь или геймпад.", 12, false, Gray)));
            empty.Children.Add(Row(T("Некоторые модели не передают заряд в Windows.", 12, false, Gray)));
            cards.Children.Add(Box(empty, 164));
        };
        PollDevices(true);
    }

    void ShowDeviceSummary()
    {
        var readings=PowerIndex().Values;
        if(!S.PeripheralPower || steamNow!=null || torrentNow!=null || readings.Count==0)
        {
            ChargeLink.Visibility=Visibility.Collapsed;ChargeLink.Content=null;ChargeLink.ToolTip=null;
            return;
        }
        var items=Row();
        foreach(var d in readings.Take(2))
        {
            Brush ink=!S.Tint?Brushes.White:d.Low?Amber:d.Charging?Blue:Mint;
            var group=Row(Symbol(DeviceGlyph(d.Kind,d.Source),12,ink),T(" "+(d.Percent.HasValue?d.Label:d.Low?"↓":"•"),10.5,true,ink));
            group.Margin=new(4,0,4,0);
            items.Children.Add(group);
        }
        if(readings.Count>2)items.Children.Add(T("+"+(readings.Count-2),10.5,true,Gray));
        ChargeLink.Content=items;
        ChargeLink.ToolTip=string.Join("\n",readings.Select(d=>d.Name+" · "+d.Label))+"\nПотяни за край островка, чтобы отделить";
        ChargeLink.Visibility=Visibility.Visible;
    }

    static string DeviceGlyph(PeripheralKind kind,string source)=>kind switch
        {
            PeripheralKind.Mouse => "\uE962", PeripheralKind.Keyboard => "\uE92E",
            PeripheralKind.Headphones => "\uE7F6", PeripheralKind.Controller => "\uE7FC",
            PeripheralKind.Phone => "\uE8EA",
            _ => source.StartsWith("Bluetooth") ? "\uE702" : "\uE945"
        };
    Border DeviceCard(PowerDevice d)
    {
        string glyph=DeviceGlyph(d.Kind,d.Source);
        Brush color = !S.Tint ? Brushes.White : d.Low ? Amber : d.Charging ? Blue :
            d.Percent.HasValue || d.Band.HasValue ? Mint : Gray;
        var dial = new Grid { Width = 35, Height = 35, VerticalAlignment = VerticalAlignment.Center, Margin = new(0, 0, 9, 0) };
        var symbol = T(glyph, 15, false, color);
        symbol.FontFamily = Symbols;
        symbol.HorizontalAlignment = HorizontalAlignment.Center;
        dial.Children.Add(new System.Windows.Shapes.Path { Data = Ring(100), Stroke = Paint("#37373B"), StrokeThickness = 2 });
        if (d.Percent is > 0)
            dial.Children.Add(new System.Windows.Shapes.Path { Data = Ring(d.Percent.Value), Stroke = color,
                StrokeThickness = 2.4, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
        dial.Children.Add(symbol);
        var name = T(d.Name, 13, true);
        name.ToolTip = d.Name;
        var details = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        details.Children.Add(name);
        string source = d.Kind == PeripheralKind.Phone ? "Телефон   ·   " + d.Source : d.Source;
        details.Children.Add(T(source + (d.Charging ? "   ·   Заряжается" : d.Low ? "   ·   Пора зарядить" : ""), 11, false, Gray));
        var level = T(d.Label, d.Percent.HasValue ? 16 : 12, true, color);
        level.Margin = new(8, 0, 4, 0);
        if (!d.Percent.HasValue)
            level.ToolTip = d.Band.HasValue ? "Геймпад передаёт только уровень заряда" : "Windows не сообщает заряд устройства";
        var body = new DockPanel();
        DockPanel.SetDock(dial, Dock.Left);
        body.Children.Add(dial);
        body.Children.Add(Pair(details, level));
        var card = Box(body, 44, 9);
        if (S.PeripheralPower && ReportsPower(d)) PullFrom(card, PowerPartId(d));
        return card;
    }

    void DeviceChecks(Action<bool, string> check, Action<string> snap)
    {
        check(DevicePower.Kind(["Communication.Phone","Audio"]) == PeripheralKind.Phone &&
            DevicePower.Kind(["Audio","Communication.Phone"]) == PeripheralKind.Phone &&
            DevicePower.BluetoothKind(PeripheralKind.Headphones, 2, 3, null) == PeripheralKind.Phone &&
            DevicePower.BluetoothKind(PeripheralKind.Other, null, null, 1) == PeripheralKind.Phone,
            "Phone metadata takes priority over audio profiles on classic Bluetooth and LE");
        check(DevicePower.Kind(["Audio"]) == PeripheralKind.Other &&
            DevicePower.BluetoothKind(PeripheralKind.Other, 4, 5, null) == PeripheralKind.Other &&
            DevicePower.Kind(["Audio.Headphone"]) == PeripheralKind.Headphones &&
            DevicePower.BluetoothKind(PeripheralKind.Other, 4, 1, null) == PeripheralKind.Headphones &&
            DevicePower.BluetoothKind(PeripheralKind.Other, 4, 6, null) == PeripheralKind.Headphones,
            "Only explicit headphones or headsets get a headphones icon");
        var response=new byte[91];
        new byte[]{0,2,31,0,0,0,2,7,128,0,230}.CopyTo(response,0);
        response[89]=99;
        check(BasiliskPower.Decode(response)==90,"Basilisk V3 X battery response converts 230/255 to 90 percent");
        response[1]=4;
        check(BasiliskPower.Decode(response)==null,"Unreachable mouse has no reading");
        response[1]=2;response[10]=203;
        check(BasiliskPower.Decode(response)==null,"Discard corrupted or unrelated battery report");
        check(DevicePower.BatteryValue((byte)0) == 0 && DevicePower.BatteryValue(100u) == 100 &&
            DevicePower.BatteryValue((byte)255) == null && DevicePower.BatteryValue(-1) == null &&
            DevicePower.Ratio(500, 1000) == 50 && DevicePower.Ratio(150, 100) == null &&
            DevicePower.Ratio(0, 0) == null, "Reject unknown device levels and invalid battery capacities");
        check(DevicePower.XInputBand(1, 0) == null && DevicePower.XInputBand(255, 0) == null &&
            DevicePower.XInputBand(3, 1) == ChargeBand.Low && DevicePower.XInputBand(2, 4) == null,
            "XInput shows bands only for known wireless battery types");
        var mouse = new PowerDevice("1", "Мышь", "Bluetooth LE", PeripheralKind.Mouse, 16);
        var headset = new PowerDevice("2", "Наушники", "Bluetooth", PeripheralKind.Headphones, 79);
        var pad = new PowerDevice("3", "Геймпад 1", "XInput", PeripheralKind.Controller, Band: ChargeBand.Medium);
        var keyboard = new PowerDevice("4", "Клавиатура", "Bluetooth LE", PeripheralKind.Keyboard, 20, Charging: true);
        HashSet<string> warned = [];
        PowerDevice[] sample = [mouse, headset, pad, keyboard];
        check(NewLowDevices(sample, warned).SequenceEqual([mouse]) && NewLowDevices(sample, warned).Length == 0 &&
            NewLowDevices([mouse with { Percent = 65 }], warned).Length == 0 &&
            NewLowDevices([mouse, pad with { Band = ChargeBand.Low }], warned).Length == 2,
            "One grouped warning per low-charge cycle, excluding charging devices");
        check(!pad.Label.Contains('%') && (mouse with { Percent = null }).Label == "Нет данных",
            "Unreported battery percentages are never inferred");
        deviceReadings = sample;
        var keys = PowerParts();
        check(keys.Length == 4 && keys.All(IsPowerPart) && !IsPowerPart(ChargePart) && !IsPowerPart("power:bad")
            && keys.Distinct().Count() == 4, "One stable key for each live device, including XInput bands");
        check(ReadPowerPart(keys[0]).label == "16%" && ReadPowerPart(keys[2]).label == "Средний" &&
            ReadPowerPart(keys[3]).ink == Blue, "Mouse, gamepad and charging keyboard preserve their levels");
        deviceReadings = [headset with { Kind = PeripheralKind.Phone }];
        check(ReadPowerPart(keys[1]).glyph == "\uE8EA" && ReadPowerPart(keys[1]).label == "79%",
            "Detached phone battery keeps its key and charge when changing the device icon");
        deviceReadings = [pad, mouse with { Percent = 62 }, headset with { Percent = null }];
        check(PowerParts().SequenceEqual([keys[2], keys[0]]) && ReadPowerPart(keys[0]).label == "62%"
            && ReadPowerPart(keys[1]).label == "—" && PowerPartTitle(keys[2]) == pad.Name,
            "Reordering, charge changes and disconnects cannot swap detached readings");
        deviceReadings = sample;
        deviceReadingTime = DateTime.Today.AddHours(16).AddMinutes(15);
        Page(28); UpdateLayout();
        check(Pages.Content is ScrollViewer { ScrollableHeight: < 1 }, "Four device readings and Bluetooth controls fit without scrolling");
        snap("devices");
        deviceReadings = [];
        check(PowerParts().SequenceEqual([ChargePart]), "No peripherals falls back to system power");
        UpdatePage(); UpdateLayout();
        snap("devices-empty");
        deviceReadings = null;
        Page(0);
    }
}
