using System.Globalization;

namespace IpMonitor.Core.Tracking;

/// <summary>새 장치 알림을 낼 장치를 거른다.</summary>
public static class NewDeviceFilter
{
    /// <summary>
    /// 쉼표로 나눈 낱말 중 하나라도 제조사 이름의 일부이거나 MAC 앞부분(2~6바이트)이면 true.
    /// 낱말이 없으면 모두 알린다.
    /// </summary>
    public static bool Matches(string filter, MacAddress mac, string? vendor)
    {
        var words = (filter ?? "").Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        return words.Length == 0 || words.Any(w => IsPrefix(w, mac)
            || vendor?.Contains(w, StringComparison.OrdinalIgnoreCase) == true);
    }

    private static bool IsPrefix(string word, MacAddress mac)
    {
        var parts = word.Split(':', '-');
        if (parts.Length is < 2 or > 6) return false;
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].Length != 2
                || !byte.TryParse(parts[i], NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var b)
                || b != (byte)(mac.Value >> (40 - 8 * i))) return false;
        }
        return true;
    }
}
