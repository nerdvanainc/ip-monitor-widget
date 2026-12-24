namespace IpMonitor.Core.History;

/// <summary>이력 창의 한 줄. Lasted는 끊김 앞의 접속이 이어진 시간이며 알 수 없으면 null이다.</summary>
public sealed record HistoryRow(HistoryEntry Entry, TimeSpan? Lasted);

/// <summary>한 장치의 이력 요약. Rows는 받은 순서(최근 것부터) 그대로다.</summary>
public sealed record HistorySummary(int LastDay, int LastWeek, IReadOnlyList<HistoryRow> Rows)
{
    /// <param name="newestFirst">HistoryStore.For의 결과.</param>
    public static HistorySummary Of(IReadOnlyList<HistoryEntry> newestFirst, DateTimeOffset now)
    {
        var rows = new HistoryRow[newestFirst.Count];
        int day = 0, week = 0;
        DateTimeOffset? since = null;
        for (var i = newestFirst.Count - 1; i >= 0; i--)
        {
            var e = newestFirst[i];
            TimeSpan? lasted = null;
            switch (e.Event)
            {
                case HistoryEvent.Connected:
                    since = e.Time;
                    break;
                case HistoryEvent.Started:
                    // 위젯이 꺼진 사이에 끊겼다 붙었을 수 있다
                    since = null;
                    break;
                case HistoryEvent.Disconnected:
                    if (e.Time - since is { } span && span >= TimeSpan.Zero) lasted = span;
                    since = null;
                    if (now - e.Time <= TimeSpan.FromDays(1)) day++;
                    if (now - e.Time <= TimeSpan.FromDays(7)) week++;
                    break;
            }
            rows[i] = new HistoryRow(e, lasted);
        }
        return new HistorySummary(day, week, rows);
    }
}
