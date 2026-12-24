using IpMonitor.Core.Probing;
using IpMonitor.Core.Tracking;

namespace IpMonitor.Core.Listing;

/// <summary>목록 검색. 띄어 쓴 낱말이 모두 어딘가에 들어 있어야 한다.</summary>
public static class DeviceSearch
{
    /// <param name="serviceNames">화면에 보이는 서비스 표시. ServiceNames로 만든다.</param>
    public static bool Matches(string query, DeviceView device, string? alias, string? vendor, IEnumerable<string> serviceNames)
    {
        var words = (query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0) return true;

        var texts = device.Addresses.Select(a => a.ToString())
            .Concat(serviceNames).Append(alias).Append(vendor).Append(device.HostName).ToArray();
        var mac = device.Mac.ToString().Replace(":", "");
        return words.All(w => texts.Any(t => t?.Contains(w, StringComparison.OrdinalIgnoreCase) == true)
            || (MacDigits(w) is { } digits && mac.Contains(digits, StringComparison.OrdinalIgnoreCase)));
    }

    public static IEnumerable<string> ServiceNames(IReadOnlyList<int> openPorts, IReadOnlyList<PortEntry> extra)
        => openPorts.Select(p => p switch
        {
            22 => "SSH",
            23 => "TELNET",
            80 => "HTTP",
            _ => extra.FirstOrDefault(e => e.Port == p)?.Label, // 목록에서 뺀 포트는 보이지 않는다
        }).OfType<string>();

    // "10" 같은 숫자가 MAC에 우연히 맞지 않게, 구분자를 썼거나 네 자리 이상일 때만 MAC으로 본다.
    // 점은 구분자로 보지 않는다. IP 조각이 MAC에 맞아 버린다
    private static string? MacDigits(string word)
    {
        var digits = word.Replace(":", "").Replace("-", "");
        if (digits.Length == 0 || !digits.All(char.IsAsciiHexDigit)) return null;
        return digits.Length >= 4 || (digits.Length >= 2 && digits.Length < word.Length) ? digits : null;
    }
}
