using IpMonitor.Core.History;
using IpMonitor.Core.Tracking;
using static IpMonitor.Core.Tests.TestData;

namespace IpMonitor.Core.Tests;

public sealed class HistoryTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 6, 1, 12, 0, 0, TimeSpan.FromHours(9));
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    private sealed class Clock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now.ToUniversalTime();
    }

    private readonly string dir = Directory.CreateTempSubdirectory("ipm-history").FullName;
    private string FilePath => Path.Combine(dir, "history.csv");

    public void Dispose() => Directory.Delete(dir, true);

    private static HistoryStore Open(string? path)
    {
        var s = new HistoryStore(path, new Clock());
        s.Load();
        return s;
    }

    private static HistoryEntry Entry(int minutesAgo, HistoryEvent e, int? mac = 1)
        => new(Now.AddMinutes(-minutesAgo), mac is { } n ? Mac(n) : null, e, mac is null ? "" : "192.0.2.10");

    private static string Line(int daysAgo) => $"{Now.AddDays(-daysAgo):O},02:00:00:00:00:01,connected,192.0.2.10";

    [Fact]
    public void Appended_entries_survive_a_restart_in_order()
    {
        var s = Open(FilePath);
        s.Append(Entry(3, HistoryEvent.Started, null));
        s.Append(Entry(2, HistoryEvent.Connected));
        s.Append(Entry(2, HistoryEvent.Connected, 2));
        s.Append(Entry(1, HistoryEvent.Address));
        s.Append(Entry(0, HistoryEvent.Disconnected));
        Assert.True(s.Flush(Wait));

        HistoryEntry[] expected =
        [
            Entry(0, HistoryEvent.Disconnected), Entry(1, HistoryEvent.Address),
            Entry(2, HistoryEvent.Connected), Entry(3, HistoryEvent.Started, null),
        ];
        Assert.Equal(expected, s.For(Mac(1)));
        Assert.Equal(expected, Open(FilePath).For(Mac(1)));
        Assert.Equal($"{Now.AddMinutes(-3):O},,started,", File.ReadLines(FilePath).First());
    }

    [Fact]
    public void Demo_mode_keeps_entries_in_memory()
    {
        var s = Open(null);
        s.Append(Entry(0, HistoryEvent.Connected));
        Assert.True(s.Flush(Wait));
        Assert.Single(s.For(Mac(1)));
    }

    [Fact]
    public void Broken_lines_are_skipped_without_rewriting()
    {
        var text = $"garbage\n{Line(1)}\n,,,\n{Now:O},zz,connected,\n{Now:O},,connected,\n{Now:O},02:00:00:00:00:01,7,\n{Now:O},02:0";
        File.WriteAllText(FilePath, text);
        Assert.Single(Open(FilePath).For(Mac(1)));
        Assert.Equal(text, File.ReadAllText(FilePath));
    }

    [Fact]
    public void Append_after_a_half_written_line_starts_a_new_line()
    {
        File.WriteAllText(FilePath, $"{Line(1)}\n2026-0");
        var s = Open(FilePath);
        s.Append(Entry(0, HistoryEvent.Disconnected));
        Assert.True(s.Flush(Wait));
        Assert.Equal(2, Open(FilePath).For(Mac(1)).Count);
    }

    [Fact]
    public void Load_drops_entries_older_than_ninety_days()
    {
        File.WriteAllLines(FilePath, [Line(91), Line(89), Line(1)]);
        Assert.Equal(2, Open(FilePath).For(Mac(1)).Count);
        Assert.Equal([Line(89), Line(1)], File.ReadAllLines(FilePath));
        Assert.Equal([FilePath], Directory.GetFiles(dir));
    }

    [Fact]
    public void Load_keeps_the_newest_twenty_thousand_lines()
    {
        File.WriteAllLines(FilePath, Enumerable.Repeat(Line(2), 5).Concat(Enumerable.Repeat(Line(1), 20_000)));
        var s = Open(FilePath);
        Assert.Equal(20_000, s.For(Mac(1)).Count);
        Assert.Equal(20_000, File.ReadLines(FilePath).Count());
        Assert.Equal(Line(1), File.ReadLines(FilePath).First());
    }

    [Fact]
    public void Memory_is_capped_while_running()
    {
        var s = Open(null);
        for (var i = 0; i < 20_010; i++) s.Append(Entry(20_010 - i, HistoryEvent.Connected));
        var all = s.For(Mac(1));
        Assert.Equal(20_000, all.Count);
        Assert.Equal(Now.AddMinutes(-1), all[0].Time);
    }

    [Fact]
    public void Unreadable_file_is_left_alone()
    {
        File.WriteAllLines(FilePath, [Line(91), Line(1)]);
        var before = File.ReadAllBytes(FilePath);
        using (new FileStream(FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            // 잠금이 강제되지 않는 OS에서는 읽히므로 Windows에서만 뜻이 있다
            if (!OperatingSystem.IsWindows()) return;
            Assert.Empty(Open(FilePath).For(Mac(1)));
        }
        Assert.Equal(before, File.ReadAllBytes(FilePath));
    }

    [Fact]
    public void Write_errors_keep_the_entry_and_are_retried()
    {
        // 폴더 자리에 파일이 있으면 만들 수 없다
        var blocker = Path.Combine(dir, "blocked");
        File.WriteAllText(blocker, "");
        var path = Path.Combine(blocker, "history.csv");
        var s = Open(path);
        s.Append(Entry(1, HistoryEvent.Connected));
        Assert.False(s.Flush(Wait));
        Assert.Single(s.For(Mac(1)));

        File.Delete(blocker);
        s.Append(Entry(0, HistoryEvent.Disconnected));
        Assert.True(s.Flush(Wait));
        Assert.Equal(2, Open(path).For(Mac(1)).Count);
    }

    [Fact]
    public void Concurrent_appends_are_all_written()
    {
        var s = Open(FilePath);
        Parallel.For(0, 500, i => { s.Append(Entry(i, HistoryEvent.Connected)); if (i % 50 == 0) s.For(Mac(1)); });
        Assert.True(s.Flush(Wait));
        Assert.Equal(500, File.ReadLines(FilePath).Count());
    }

    [Fact]
    public void Summary_counts_disconnects_and_measures_each_connection()
    {
        HistoryEntry[] newestFirst =
        [
            Entry(10, HistoryEvent.Disconnected),
            Entry(20, HistoryEvent.Address),
            Entry(40, HistoryEvent.Connected),
            Entry(2000, HistoryEvent.Disconnected),     // 24시간 밖. 앞에 위젯 시작이 있다
            Entry(2100, HistoryEvent.Started, null),
            Entry(2200, HistoryEvent.Connected),
            Entry(20_000, HistoryEvent.Disconnected),   // 7일 밖. 시작을 모른다
        ];
        var summary = HistorySummary.Of(newestFirst, Now);
        Assert.Equal(1, summary.LastDay);
        Assert.Equal(2, summary.LastWeek);
        Assert.Equal(newestFirst, summary.Rows.Select(r => r.Entry));
        Assert.Equal([TimeSpan.FromMinutes(30), null, null, null, null, null, null], summary.Rows.Select(r => r.Lasted));
    }

    [Fact]
    public void Watcher_changes_become_history_events()
    {
        var t = new DeviceTracker([], firstRun: true);
        var w = new ConnectionWatcher();
        HistoryEntry?[] Step() => w.Update(t.Snapshot()).Select(c => HistoryEntry.FromChange(c, Now)).ToArray();

        t.Observe(Mac(1), Ip(10), Now);
        Assert.Null(Assert.Single(Step())); // 최초 실행 때 원래 있던 장치
        t.CompleteSweep([Target()], Now);

        t.Observe(Mac(2), Ip(11), Now);
        Assert.Equal(new HistoryEntry(Now, Mac(2), HistoryEvent.Connected, "192.0.2.11"), Assert.Single(Step()));

        t.Observe(Mac(1), Ip(20), Now);
        Assert.Equal(new HistoryEntry(Now, Mac(1), HistoryEvent.Address, "192.0.2.20"), Assert.Single(Step()));

        t.Lose(Mac(2), Ip(11), Now.AddSeconds(1));
        Assert.Equal(new HistoryEntry(Now, Mac(2), HistoryEvent.Disconnected, "192.0.2.11"), Assert.Single(Step()));

        t.Observe(Mac(2), Ip(12), Now.AddSeconds(2));
        Assert.Equal(new HistoryEntry(Now, Mac(2), HistoryEvent.Connected, "192.0.2.12"), Assert.Single(Step()));
    }
}
