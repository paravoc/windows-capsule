using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace DynamicIsland.Core;

// An active tunnel isn't a claim about a particular route, IP, or service.
internal static class VpnStatus
{
    static readonly string[] Drivers = ["WireGuard", "Wintun", "TAP-Windows", "OpenVPN", "Tailscale",
        "Amnezia", "NordLynx", "Fortinet SSL", "Fortinet Virtual", "AnyConnect", "Cisco Secure Client",
        "ProtonVPN", "Mullvad", "sing-box", "tun2socks", "GlobalProtect", "Cloudflare WARP", "Lightway"];

    internal static bool Tunnel(OperationalStatus status, string description, string name, bool assigned) =>
        status == OperationalStatus.Up && assigned &&
        Drivers.Any(d => description.Contains(d,StringComparison.OrdinalIgnoreCase) ||
                         name.Contains(d,StringComparison.OrdinalIgnoreCase));

    internal static bool HasTunnel(NetworkInterface[] adapters)
    {
        foreach (var adapter in adapters)
        {
            try
            {
                if (!Tunnel(adapter.OperationalStatus, adapter.Description, adapter.Name, true)) continue;
                if (adapter.GetIPProperties().UnicastAddresses.Any(a => Routable(a.Address))) return true;
            }
            catch (Exception) { /* Disconnected during enumeration. */ }
        }
        try { return OperatingSystem.IsWindows() && WindowsVpn(); }
        catch (Exception) { return false; }
    }

    internal static bool Routable(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)) return false;
        if (ip.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6) return !ip.IsIPv6LinkLocal;
        var bytes = ip.GetAddressBytes();
        return bytes[0] != 169 || bytes[1] != 254;
    }

    // RASCONNW, ras.h (4-byte packing), Windows Vista and later.
    [StructLayout(LayoutKind.Sequential, Pack=4, CharSet=CharSet.Unicode)]
    struct RasConnection
    {
        internal int Size;
        internal nint Handle;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=257)] internal string Entry;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=17)] internal string DeviceType;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=129)] internal string Device;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=260)] internal string Phonebook;
        internal int SubEntry;
        internal Guid Id;
        internal int Flags;
        internal long Luid;
        internal Guid Correlation;
    }

    [DllImport("rasapi32.dll", ExactSpelling=true)]
    static extern uint RasEnumConnectionsW(nint data, ref int bytes, out int count);

    static bool WindowsVpn()
    {
        var size = Marshal.SizeOf<RasConnection>();
        int bytes = size;
        for (int attempt=0; attempt<2; attempt++)
        {
            int allocated = bytes;
            var data = Marshal.AllocHGlobal(allocated);
            try
            {
                Marshal.WriteInt32(data, size);
                var result = RasEnumConnectionsW(data, ref bytes, out int count);
                if (result == 603 && bytes > allocated) continue;
                if (result != 0 || count > allocated / size) return false;
                for (int i=0; i<count; i++)
                    if (string.Equals(Marshal.PtrToStructure<RasConnection>(data+i*size).DeviceType,
                        "vpn",StringComparison.OrdinalIgnoreCase)) return true;
                return false;
            }
            finally { Marshal.FreeHGlobal(data); }
        }
        return false;
    }
}
