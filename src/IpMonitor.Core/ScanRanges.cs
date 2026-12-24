using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace IpMonitor.Core;

/// <summary>사용자가 정한 스캔 범위. 겹치는 부분은 합쳐 둔다.</summary>
public sealed partial class ScanRanges
{
    /// <summary>기본 스레드 수로 한 바퀴에 약 100초 걸리는 크기. 이보다 크면 새 장치를 찾는 용도로 쓸 수 없다.</summary>
    public const int MaxAddresses = 4096;

    private readonly (uint First, uint Last)[] _ranges;

    private ScanRanges((uint, uint)[] ranges) => _ranges = ranges;

    internal IReadOnlyList<(uint First, uint Last)> Items => _ranges;

    [GeneratedRegex(@"\s*-\s*")]
    private static partial Regex Dash();

    /// <summary>
    /// "192.0.2.0/24", "192.0.2.10-192.0.2.50", "192.0.2.10-50", "192.0.2.7"을 쉼표나 공백으로 이어 쓴다.
    /// 비어 있으면 제한이 없다는 뜻으로 true와 null을 돌려준다.
    /// </summary>
    public static bool TryParse(string? text, out ScanRanges? ranges)
    {
        ranges = null;
        var parts = Dash().Replace(text ?? "", "-").Split([',', ';', ' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        var found = new List<(uint First, uint Last)>();
        foreach (var part in parts)
        {
            if (!TryParsePart(part, out var range)) return false;
            found.Add(range);
        }
        if (found.Count == 0) return true;

        var merged = new List<(uint First, uint Last)>();
        foreach (var r in found.Order())
        {
            if (merged.Count > 0 && r.First <= merged[^1].Last) merged[^1] = (merged[^1].First, Math.Max(merged[^1].Last, r.Last));
            else merged.Add(r);
        }
        if (merged.Sum(r => (long)r.Last - r.First + 1) > MaxAddresses) return false;
        ranges = new ScanRanges([.. merged]);
        return true;
    }

    private static bool TryParsePart(string part, out (uint First, uint Last) range)
    {
        range = default;
        if (part.Split('/') is [var network, var bits])
        {
            if (!TryAddress(network, out var address) || !int.TryParse(bits, NumberStyles.None, CultureInfo.InvariantCulture, out var prefix)
                || prefix > 32) return false;
            var mask = Subnet.Mask(prefix);
            range = (address & mask, address | ~mask);
            return true;
        }
        var ends = part.Split('-');
        if (ends.Length > 2 || !TryAddress(ends[0], out var first)) return false;
        var last = first;
        if (ends.Length == 2)
        {
            // "-50"처럼 끝자리만 적을 수 있다
            if (byte.TryParse(ends[1], NumberStyles.None, CultureInfo.InvariantCulture, out var octet)) last = (first & 0xFFFFFF00) | octet;
            else if (!TryAddress(ends[1], out last)) return false;
        }
        range = (first, last);
        return first <= last;
    }

    // IPAddress.TryParse는 "10"이나 "192.0.2"도 주소로 받아들이므로 네 자리를 직접 확인한다
    private static bool TryAddress(string text, out uint address)
    {
        address = 0;
        var octets = text.Split('.');
        if (octets.Length != 4) return false;
        foreach (var o in octets)
        {
            if (!byte.TryParse(o, NumberStyles.None, CultureInfo.InvariantCulture, out var b)) return false;
            address = (address << 8) | b;
        }
        return true;
    }

    public bool Contains(IPAddress address)
        => Subnet.TryToUInt(address, out var v) && _ranges.Any(r => v >= r.First && v <= r.Last);

    /// <summary>모든 부분이 어느 한 어댑터의 대역 안에 있는지. ARP는 대역 밖에 닿지 않는다.</summary>
    public bool IsWithin(IReadOnlyList<ScanTarget> targets)
        => _ranges.All(r => targets.Any(t => Subnet.Contains(t, Subnet.FromUInt(r.First)) && Subnet.Contains(t, Subnet.FromUInt(r.Last))));
}
