using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;

namespace IpMonitor.Core;

/// <summary>IPv4 대역 계산. IPv6 주소는 대역에 속하지 않는 것으로 본다.</summary>
public static class Subnet
{
    // 이보다 큰 대역은 한 바퀴가 너무 길어져서 내 주소의 /24만 훑는다
    private const int WidestScannedPrefix = 22;

    public static IReadOnlyList<IPAddress> Hosts(ScanTarget t, out bool truncated)
    {
        truncated = false;
        if (t.LocalAddress.AddressFamily != AddressFamily.InterNetwork) return [];
        var prefix = ScannedPrefix(t);
        truncated = prefix != Math.Clamp(t.PrefixLength, 0, 32);

        var local = ToUInt(t.LocalAddress);
        var first = local & Mask(prefix);
        var last = first | ~Mask(prefix);
        // /31, /32는 네트워크와 브로드캐스트 주소가 따로 없다
        if (prefix < 31)
        {
            first++;
            last--;
        }

        if (t.Ranges is { } ranges)
        {
            var chosen = new List<IPAddress>();
            foreach (var r in ranges.Items)
                for (ulong a = Math.Max(first, r.First); a <= Math.Min(last, r.Last); a++)
                    if (a != local) chosen.Add(FromUInt((uint)a));
            return chosen;
        }

        var hosts = new List<IPAddress>((int)(last - first) + 1);
        for (ulong a = first; a <= last; a++)
            if (a != local) hosts.Add(FromUInt((uint)a));
        return hosts;
    }

    public static bool Contains(ScanTarget t, IPAddress address) => Contains(t, address, Math.Clamp(t.PrefixLength, 0, 32));

    public static string Cidr(ScanTarget t)
    {
        if (t.LocalAddress.AddressFamily != AddressFamily.InterNetwork) return $"{t.LocalAddress}/{t.PrefixLength}";
        var prefix = Math.Clamp(t.PrefixLength, 0, 32);
        return $"{FromUInt(ToUInt(t.LocalAddress) & Mask(prefix))}/{prefix}";
    }

    /// <summary>실제로 훑는 범위 안인지. 잘린 대역은 /24만, 범위를 정했으면 그 안만 해당한다.</summary>
    internal static bool IsSwept(ScanTarget t, IPAddress address)
        => Contains(t, address, ScannedPrefix(t)) && t.Ranges?.Contains(address) != false;

    internal static string SweptRange(ScanTarget t)
    {
        if (t.LocalAddress.AddressFamily != AddressFamily.InterNetwork) return Cidr(t);
        var prefix = ScannedPrefix(t);
        return $"{FromUInt(ToUInt(t.LocalAddress) & Mask(prefix))}/{prefix}";
    }

    private static int ScannedPrefix(ScanTarget t)
    {
        var prefix = Math.Clamp(t.PrefixLength, 0, 32);
        // 범위를 정했으면 크기가 이미 제한되어 있어 줄일 필요가 없다
        return prefix < WidestScannedPrefix && t.Ranges is null ? 24 : prefix;
    }

    private static bool Contains(ScanTarget t, IPAddress address, int prefix)
        => t.LocalAddress.AddressFamily == AddressFamily.InterNetwork
           && address.AddressFamily == AddressFamily.InterNetwork
           && (ToUInt(address) & Mask(prefix)) == (ToUInt(t.LocalAddress) & Mask(prefix));

    internal static uint Mask(int prefix) => prefix == 0 ? 0 : uint.MaxValue << (32 - prefix);

    internal static bool TryToUInt(IPAddress a, out uint value)
    {
        var ok = a.AddressFamily == AddressFamily.InterNetwork;
        value = ok ? ToUInt(a) : 0;
        return ok;
    }

    private static uint ToUInt(IPAddress a) => BinaryPrimitives.ReadUInt32BigEndian(a.GetAddressBytes());

    internal static IPAddress FromUInt(uint v)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, v);
        return new IPAddress(bytes);
    }
}
