using System.Globalization;

namespace IpMonitor.Core.Probing;

/// <summary>추가로 확인할 포트 하나. 이름이 없으면 빈 문자열이다.</summary>
public sealed record PortEntry(int Port, string Name)
{
    /// <summary>화면에 보일 글자.</summary>
    public string Label => Name.Length > 0 ? Name : Port.ToString(CultureInfo.InvariantCulture);
}

/// <summary>"502 Modbus, 1883 MQTT, 5000" 형식의 추가 포트.</summary>
public static class PortList
{
    public const int MaxCount = 8;
    public const int MaxNameLength = 12;

    /// <summary>언제나 확인하는 SSH, TELNET, HTTP.</summary>
    public static IReadOnlyList<int> Basic { get; } = Array.AsReadOnly([22, 23, 80]);

    /// <summary>하나라도 잘못되면 false이고 목록은 비어 있다.</summary>
    public static bool TryParse(string? text, out IReadOnlyList<PortEntry> ports)
    {
        ports = [];
        var result = new List<PortEntry>();
        foreach (var item in (text ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var end = item.TakeWhile(c => !char.IsWhiteSpace(c)).Count();
            var name = item[end..].Trim();
            if (!int.TryParse(item[..end], NumberStyles.None, CultureInfo.InvariantCulture, out var port)
                || port is < 1 or > 65535 || Basic.Contains(port) || result.Any(p => p.Port == port)
                || name.Length > MaxNameLength || name.Any(char.IsControl) || result.Count == MaxCount) return false;
            result.Add(new PortEntry(port, name));
        }
        ports = result;
        return true;
    }
}
