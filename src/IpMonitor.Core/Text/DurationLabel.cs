using System.Globalization;

namespace IpMonitor.Core.Text;

/// <summary>이어진 시간을 큰 단위 둘로 줄여 보여 준다.</summary>
public static class DurationLabel
{
    public static string Format(TimeSpan t, string language)
    {
        var (key, a, b) = t.TotalDays >= 1 ? ("duration.days", (int)t.TotalDays, t.Hours)
            : t.TotalHours >= 1 ? ("duration.hours", t.Hours, t.Minutes)
            : t.TotalMinutes >= 1 ? ("duration.minutes", t.Minutes, t.Seconds)
            : ("duration.seconds", t.Seconds, 0);
        return string.Format(CultureInfo.InvariantCulture, Strings.Get(key, language), a, b);
    }
}
