using System.Globalization;
using System.Net;

namespace IpMonitor.Core.Naming;

/// <summary>네트워크에서 받은 이름은 누구나 지어낼 수 있으므로 화면에 쓰기 전에 다듬는다.</summary>
public static class HostNameText
{
    private const int MaxLength = 253; // DNS 이름의 상한

    public static string? Normalize(string? raw)
    {
        if (raw is null) return null;
        var text = new string(raw.Where(c => !char.IsControl(c)
            && CharUnicodeInfo.GetUnicodeCategory(c) is not (UnicodeCategory.Format or UnicodeCategory.LineSeparator
                or UnicodeCategory.ParagraphSeparator or UnicodeCategory.Surrogate)).Take(MaxLength).ToArray()).Trim().TrimEnd('.');
        // 이름이 없을 때 주소를 그대로 돌려주는 서버가 있다
        return text.Length == 0 || IPAddress.TryParse(text, out _) ? null : text;
    }
}
