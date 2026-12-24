using System.Globalization;

namespace IpMonitor.Core.Text;

/// <summary>화면 문구 표. 언어는 "ko" 또는 "en"이다.</summary>
public static class Strings
{
    private static readonly Dictionary<string, (string Ko, string En)> Table = new()
    {
        ["time.just_now"] = ("방금 전", "just now"),
        ["time.minutes_ago"] = ("{0}분 전", "{0} min ago"),
        ["time.today"] = ("오늘 {0}", "today {0}"),
        ["time.yesterday"] = ("어제 {0}", "yesterday {0}"),
        ["time.unknown"] = ("시간 없음", "no time"),
    };

    /// <summary>화면 언어를 정한다. "ko"/"en" 명시값이 우선이고, 그 외("auto" 포함)는 UI 문화권을 따른다.</summary>
    public static string ResolveLanguage(string? setting, CultureInfo ui)
    {
        if (setting is "ko" or "en") return setting;
        return ui.TwoLetterISOLanguageName == "ko" ? "ko" : "en";
    }

    public static IReadOnlyCollection<string> Keys => Table.Keys;

    /// <summary>키에 해당하는 문구. "en"이 아니면 한국어를 돌려준다. 없는 키는 예외이다.</summary>
    public static string Get(string key, string language)
    {
        var (ko, en) = Table[key];
        return language == "en" ? en : ko;
    }
}
