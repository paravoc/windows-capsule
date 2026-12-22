using System.Runtime.InteropServices;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Devices.Power;
using Windows.Gaming.Input;
using Windows.Storage.Streams;
using Windows.System.Power;

namespace DynamicIsland.Core;

internal enum PeripheralKind { Other, Headphones, Mouse, Keyboard, Controller, Phone }
internal enum ChargeBand { Empty, Low, Medium, Full }

internal sealed record PowerDevice(string Id, string Name, string Source, PeripheralKind Kind,
    int? Percent = null, ChargeBand? Band = null, bool Charging = false)
{
    public bool Low => !Charging && (Percent <= 20 || Band is ChargeBand.Empty or ChargeBand.Low);
    public string Label => Percent is int level ? $"{level}%" : Band switch
    {
        ChargeBand.Empty => "Разряжен", ChargeBand.Low => "Низкий",
        ChargeBand.Medium => "Средний", ChargeBand.Full => "Полный", _ => "Нет данных"
    };
}

/// <summary>One read-only snapshot. Join PnP nodes by physical device container, never by a partial name.</summary>
internal static class DevicePower
{
    const string Container = "System.Devices.ContainerId";
    const string Association = "System.Devices.Aep.ContainerId";
    const string Online = "System.Devices.Aep.IsConnected";
    const string MajorClass = "System.Devices.Aep.Bluetooth.Cod.Major";
    const string MinorClass = "System.Devices.Aep.Bluetooth.Cod.Minor";
    const string Appearance = "System.Devices.Aep.Bluetooth.Le.Appearance.Category";
    const string Categories = "System.Devices.CategoryIds";
    const string Machine = "System.Devices.LocalMachine";
    const string BatteryLife = "System.Devices.BatteryLife";
    const string ChargingState = "System.Devices.ChargingState";
    const string BatteryKey = "{104ea319-6ee2-4701-bd47-8ddbf425bbe5} 2";
    const string Fault = "System.Devices.DeviceHasProblem";
    const string IsTrue = ":=System.StructuredQueryType.Boolean#True";

    internal static int? BatteryValue(object? value) => value switch
    {
        byte b when b <= 100 => b, int n when n is >= 0 and <= 100 => n,
        uint n when n <= 100 => (int)n, ushort n when n <= 100 => n, _ => null
    };

    internal static int? Ratio(int? remaining, int? full) =>
        full > 0 && remaining >= 0 && remaining <= full
            ? (int)Math.Round(100d * remaining.Value / full.Value) : null;

    internal static PeripheralKind Kind(string[] categories)
    {
        // A phone can also publish Audio for its call profile, in either order.
        bool Has(string id) => categories.Any(c => c.Equals(id, StringComparison.OrdinalIgnoreCase) ||
            c.StartsWith(id + ".", StringComparison.OrdinalIgnoreCase));
        if (Has("Communication.Phone") || Has("Phone")) return PeripheralKind.Phone;
        foreach (var category in categories)
        {
            if (category.StartsWith("Input.Gaming", StringComparison.OrdinalIgnoreCase)) return PeripheralKind.Controller;
            if (category.StartsWith("Input.Mouse", StringComparison.OrdinalIgnoreCase)) return PeripheralKind.Mouse;
            if (category.StartsWith("Input.Keyboard", StringComparison.OrdinalIgnoreCase)) return PeripheralKind.Keyboard;
        }
        if (Has("Audio.Headphone") || Has("Audio.Headphones") || Has("Audio.Headset") || Has("Communication.Headset"))
            return PeripheralKind.Headphones;
        return PeripheralKind.Other;
    }

    internal static PeripheralKind BluetoothKind(PeripheralKind kind, ushort? major, ushort? minor, ushort? appearance)
    {
        if (kind == PeripheralKind.Phone || major == (ushort)BluetoothMajorClass.Phone ||
            (appearance.HasValue && appearance == BluetoothLEAppearanceCategories.Phone))
            return PeripheralKind.Phone;
        if (kind == PeripheralKind.Other && major == (ushort)BluetoothMajorClass.AudioVideo &&
            (minor == (ushort)BluetoothMinorClass.AudioVideoWearableHeadset ||
             minor == (ushort)BluetoothMinorClass.AudioVideoHeadphones))
            return PeripheralKind.Headphones;
        return kind;
    }

    // A provider can disappear when a device sleeps. Keep successful results from the others.
    static async Task ReadProvider(Func<Task> action)
    {
        try { await action(); }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { /* A WinRT provider can also surface a generic HRESULT. */ }
    }

    public static async Task<PowerDevice[]> ReadAsync(CancellationToken token)
    {
        Dictionary<Guid, PowerDevice> devices = [];
        HashSet<Guid> paired = [], connected = [], ble = [];
        List<PowerDevice> extras = [];
        await ReadProvider(async () =>
        {
            var containers = await DeviceInformation.FindAllAsync("System.Devices.Connected" + IsTrue,
                [Machine, Categories, BatteryLife, ChargingState], DeviceInformationKind.DeviceContainer).AsTask(token);
            foreach (var d in containers)
            {
                if (d.Properties[Machine] is not false || !Guid.TryParse(d.Id, out var key)) continue;
                devices[key] = new(key.ToString(), d.Name, "Windows", Kind(d.Properties[Categories] as string[] ?? []),
                    BatteryValue(d.Properties[BatteryLife]), Charging: d.Properties[ChargingState] is (byte)1);
            }
        });
        foreach (bool le in new[] { false, true })
        {
            await ReadProvider(async () =>
            {
                string selector = le ? BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)
                                     : BluetoothDevice.GetDeviceSelectorFromPairingState(true);
                var endpoints = await DeviceInformation.FindAllAsync(selector,
                    [Online, Association, MajorClass, MinorClass, Appearance]).AsTask(token);
                foreach (var d in endpoints)
                {
                    if (d.Properties[Association] is not Guid key || key == Guid.Empty) continue;
                    paired.Add(key);
                    if (d.Properties[Online] is not true) continue;
                    connected.Add(key);
                    if (le) ble.Add(key);
                    var info = devices.GetValueOrDefault(key) ?? new PowerDevice(key.ToString(), "Устройство Bluetooth", "", PeripheralKind.Other);
                    ushort? Code(string property) => d.Properties.TryGetValue(property, out var value) ? value as ushort? : null;
                    devices[key] = info with { Name = string.IsNullOrWhiteSpace(d.Name) ? info.Name : d.Name,
                        Kind = BluetoothKind(info.Kind, Code(MajorClass), Code(MinorClass), Code(Appearance)),
                        Source = le ? "Bluetooth LE" : "Bluetooth" };
                }
            });
        }
        // A paired but disconnected endpoint can retain a valid-looking last reading for weeks.
        foreach (var key in paired.Except(connected)) devices.Remove(key);
        if (devices.Count > 0)
        {
            await ReadProvider(async () =>
            {
                string filter = string.Join(" OR ", devices.Keys.Select(k => $"{Container}:=\"{k:B}\""));
                var nodes = await DeviceInformation.FindAllAsync($"System.Devices.Present{IsTrue} AND ({filter})",
                    [Container, BatteryKey, Fault], DeviceInformationKind.Device).AsTask(token);
                foreach (var d in nodes)
                {
                    if (d.Properties[Container] is Guid key && devices.TryGetValue(key, out var info)
                        && d.Properties[Fault] is not true && BatteryValue(d.Properties[BatteryKey]) is int level)
                        devices[key] = info with { Percent = level };
                }
            });
            await ReadProvider(async () =>
            {
                var batteries = await DeviceInformation.FindAllAsync(Battery.GetDeviceSelector(), [Container]).AsTask(token);
                foreach (var d in batteries)
                {
                    if (d.Properties[Container] is not Guid key || !devices.TryGetValue(key, out var info)) continue;
                    await ReadProvider(async () =>
                    {
                        var battery = await Battery.FromIdAsync(d.Id).AsTask(token);
                        var report = battery?.GetReport();
                        if (report is null || report.Status == BatteryStatus.NotPresent) return;
                        devices[key] = info with
                        {
                            Percent = info.Percent ?? Ratio(report.RemainingCapacityInMilliwattHours, report.FullChargeCapacityInMilliwattHours),
                            Charging = report.Status == BatteryStatus.Charging
                        };
                    });
                }
            });
            if (ble.Any(key => devices[key].Percent is null))
                await ReadProvider(async () =>
                {
                    var selector = GattDeviceService.GetDeviceSelectorFromUuid(GattServiceUuids.Battery);
                    var services = await DeviceInformation.FindAllAsync(selector, [Container]).AsTask(token);
                    foreach (var d in services)
                    {
                        if (d.Properties[Container] is not Guid key || !ble.Contains(key) || devices[key].Percent.HasValue) continue;
                        await ReadProvider(async () =>
                        {
                            // Never initiate pairing, request access or subscribe to any input reports.
                            if (DeviceAccessInformation.CreateFromId(d.Id).CurrentStatus != DeviceAccessStatus.Allowed) return;
                            using var service = await GattDeviceService.FromIdAsync(d.Id, GattSharingMode.SharedReadOnly).AsTask(token);
                            if (service is null) return;
                            var result = await service.GetCharacteristicsForUuidAsync(GattCharacteristicUuids.BatteryLevel).AsTask(token);
                            if (result.Status != GattCommunicationStatus.Success) return;
                            foreach (var characteristic in result.Characteristics)
                            {
                                if (!characteristic.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Read)) continue;
                                var read = await characteristic.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(token);
                                if (read.Status != GattCommunicationStatus.Success || read.Value?.Length != 1) continue;
                                using var reader = DataReader.FromBuffer(read.Value);
                                if (BatteryValue(reader.ReadByte()) is not int level) continue;
                                devices[key] = devices[key] with { Percent = level };
                                break;
                            }
                        });
                    }
                });
        }

        foreach (var (key, device) in devices)
            if ((connected.Contains(key) || device.Percent.HasValue) && !string.IsNullOrWhiteSpace(device.Name))
                extras.Add(device);
        token.ThrowIfCancellationRequested();
        await ReadProvider(async () =>
        {
            const string model="Razer Basilisk V3 X HyperSpeed";
            if(await BasiliskPower.Read(token) is not int level)return;
            extras.RemoveAll(d=>d.Name.Equals(model,StringComparison.OrdinalIgnoreCase));
            extras.Add(new("razer:00b9",model,"HyperSpeed · USB",PeripheralKind.Mouse,level));
        });
        AddGameDevices(extras);
        return extras.OrderByDescending(x => x.Low).ThenBy(x => x.Percent is null && x.Band is null)
            .ThenBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    static void AddGameDevices(List<PowerDevice> found)
    {
        try
        {
            HashSet<string> matched = [];
            foreach (var pad in RawGameController.RawGameControllers)
            {
                var report = pad.TryGetBatteryReport();
                if (report is null || report.Status == BatteryStatus.NotPresent) continue;
                var full = report.FullChargeCapacityInMilliwattHours;
                // Some XInput devices expose only a four-level gauge as capacities 0..3.
                if (full <= 3 || Ratio(report.RemainingCapacityInMilliwattHours, full) is not int percent) continue;
                string name = string.IsNullOrWhiteSpace(pad.DisplayName) ? "Геймпад" : pad.DisplayName;
                int at = found.FindIndex(x => x.Kind == PeripheralKind.Controller && !matched.Contains(x.Id) &&
                    x.Source != "Windows Gaming" && string.Equals(x.Name, name, StringComparison.OrdinalIgnoreCase));
                if (at >= 0)
                {
                    matched.Add(found[at].Id);
                    if (found[at].Percent.HasValue) continue;
                }
                var entry = new PowerDevice("pad:" + pad.NonRoamableId, name, "Windows Gaming", PeripheralKind.Controller,
                    percent, Charging: report.Status == BatteryStatus.Charging);
                if (at >= 0) found[at] = entry; else found.Add(entry);
            }
        }
        catch (Exception) { /* Fall back to XInput if Windows Gaming is unavailable. */ }

        // XInput slots have no device container ID. Only use them as a fallback for gamepads.
        bool havePad = found.Any(x => x.Kind == PeripheralKind.Controller && x.Percent.HasValue);
        try
        {
            for (uint slot = 0; slot < 4; slot++)
            {
                foreach (byte type in new byte[] { 0, 1 }) // gamepad, headset
                {
                    if (type == 0 && havePad) continue;
                    if (XInputGetBatteryInformation(slot, type, out var info) != 0 ||
                        XInputBand(info.Type, info.Level) is not { } band) continue;
                    var kind = type == 0 ? PeripheralKind.Controller : PeripheralKind.Headphones;
                    string name = type == 0 ? "Геймпад" : "Гарнитура";
                    found.Add(new($"x:{slot}:{type}", $"{name} {slot + 1}", "XInput", kind, Band: band));
                }
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { }
    }

    // BatteryLevel is valid only for known wireless battery types, never for wired or unknown devices.
    internal static ChargeBand? XInputBand(byte type, byte level) =>
        type is 2 or 3 && level <= 3 ? (ChargeBand)level : null;

    [StructLayout(LayoutKind.Sequential)]
    struct XInputBattery { public byte Type, Level; }

    [DllImport("xinput1_4.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
    static extern uint XInputGetBatteryInformation(uint userIndex, byte deviceType, out XInputBattery battery);
}
