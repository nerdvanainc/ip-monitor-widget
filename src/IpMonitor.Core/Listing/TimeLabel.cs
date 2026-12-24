using System.Globalization;
using IpMonitor.Core.Text;

namespace IpMonitor.Core.Listing;

/// <summary>목록 아랫줄에 쓰는 시간 문구.</summary>
public static class TimeLabel
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>방금 전 / N분 전 / 오늘 HH:mm / 어제 HH:mm / MM/dd 순으로 바뀐다. 미래 시각은 방금 전이다.</summary>
    public static string Format(DateTimeOffset? time, DateTimeOffset now, string language)
    {
        if (time is null)
            return Strings.Get("time.unknown", language);

        var local = time.Value.ToOffset(now.Offset); // 날짜 비교는 now의 오프셋 기준
        var diff = now - local;
        if (diff < TimeSpan.FromMinutes(1))
            return Strings.Get("time.just_now", language);
        if (diff < TimeSpan.FromHours(1))
            return string.Format(Inv, Strings.Get("time.minutes_ago", language), (int)diff.TotalMinutes);

        var today = now.Date;
        if (local.Date == today)
            return string.Format(Inv, Strings.Get("time.today", language), local.ToString("HH:mm", Inv));
        if (local.Date == today.AddDays(-1))
            return string.Format(Inv, Strings.Get("time.yesterday", language), local.ToString("HH:mm", Inv));
        return local.ToString("MM/dd", Inv);
    }
}
