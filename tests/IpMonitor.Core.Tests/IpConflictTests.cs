using IpMonitor.Core.Tracking;
using static IpMonitor.Core.Tests.TestData;

namespace IpMonitor.Core.Tests;

public class IpConflictTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset At(int s) => T0.AddSeconds(s);
    private static readonly ScanTarget[] Lan = [Target()];

    private static DeviceView View(DeviceTracker t, int n) => t.Snapshot().Single(d => d.Mac == Mac(n));

    /// <summary>Mac 1, 2, 1, 2가 0, 2, 4, 6초에 같은 IP로 답한다. 6초에 충돌이 된다.</summary>
    private static DeviceTracker Conflicted()
    {
        var t = new DeviceTracker([], false);
        for (var i = 0; i < 4; i++) t.Observe(Mac(1 + i % 2), Ip(10), At(i * 2));
        return t;
    }

    [Fact]
    public void Third_hand_over_within_a_minute_is_a_conflict()
    {
        var t = new DeviceTracker([], false);
        t.Observe(Mac(1), Ip(10), At(0));
        t.Observe(Mac(2), Ip(10), At(2));
        t.Observe(Mac(1), Ip(10), At(4));
        Assert.All(t.Snapshot(), d => Assert.Empty(d.ConflictsWith));

        Assert.True(t.Observe(Mac(2), Ip(10), At(6)));

        foreach (var n in new[] { 1, 2 })
        {
            Assert.True(View(t, n).IsOnline);
            Assert.Equal(new[] { Ip(10) }, View(t, n).Addresses);
        }
        Assert.Equal(new[] { Mac(2) }, View(t, 1).ConflictsWith);
        Assert.Equal(new[] { Mac(1) }, View(t, 2).ConflictsWith);
        Assert.Equal(At(4), View(t, 1).ConnectedAt);
        Assert.Equal(At(2), View(t, 2).ConnectedAt);
    }

    // 보드를 바꿔 끼우거나 DHCP가 주소를 다시 나눠 준 경우는 지금처럼 주인만 바뀐다
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void One_or_two_hand_overs_are_not_a_conflict(int handOvers)
    {
        var t = new DeviceTracker([], false);
        for (var i = 0; i <= handOvers; i++) t.Observe(Mac(1 + i % 2), Ip(10), At(i * 2));
        var winner = 1 + handOvers % 2;
        Assert.True(View(t, winner).IsOnline);
        Assert.False(View(t, 3 - winner).IsOnline);
        Assert.Empty(View(t, 3 - winner).Addresses);
        Assert.All(t.Snapshot(), d => Assert.Empty(d.ConflictsWith));
    }

    [Fact]
    public void Slow_hand_overs_are_not_a_conflict()
    {
        var t = new DeviceTracker([], false);
        for (var i = 0; i < 10; i++) t.Observe(Mac(1 + i % 2), Ip(10), At(i * 31));
        Assert.Single(t.Snapshot(), d => d.IsOnline);
        Assert.All(t.Snapshot(), d => Assert.Empty(d.ConflictsWith));
    }

    [Fact]
    public void A_chain_of_different_devices_is_not_a_conflict()
    {
        var t = new DeviceTracker([], false);
        for (var i = 1; i <= 6; i++) t.Observe(Mac(i), Ip(10), At(i));
        Assert.Single(t.Snapshot(), d => d.IsOnline);
    }

    [Fact]
    public void Silent_partner_is_not_counted_as_missed_during_a_conflict()
    {
        var t = Conflicted();
        for (var s = 7; s < 126; s += 7)
        {
            t.Observe(Mac(1), Ip(10), At(s));
            Assert.False(t.CompleteSweep(Lan, At(s)));
            Assert.False(t.Lose(Mac(2), Ip(10), At(s + 1)));
            Assert.False(t.Lose(Mac(1), Ip(10), At(s + 1)));
        }
        Assert.True(View(t, 2).IsOnline);
        Assert.Equal(At(2), View(t, 2).ConnectedAt);
        Assert.NotEmpty(View(t, 2).ConflictsWith);
    }

    [Fact]
    public void Conflict_ends_after_two_minutes_and_the_survivor_takes_the_address()
    {
        var t = Conflicted(); // Mac 2의 마지막 응답은 6초
        t.Observe(Mac(1), Ip(10), At(125));
        Assert.NotEmpty(View(t, 1).ConflictsWith);

        Assert.True(t.Observe(Mac(1), Ip(10), At(126)));

        Assert.Empty(View(t, 1).ConflictsWith);
        Assert.Empty(View(t, 2).ConflictsWith);
        Assert.True(View(t, 1).IsOnline);
        Assert.False(View(t, 2).IsOnline);
        Assert.Empty(View(t, 2).Addresses);
    }

    [Fact]
    public void Conflict_ended_by_a_sweep_leaves_normal_miss_rules()
    {
        var t = Conflicted();
        Assert.True(t.CompleteSweep(Lan, At(200)));
        Assert.All(t.Snapshot(), d => Assert.Empty(d.ConflictsWith));
        Assert.True(View(t, 1).IsOnline);
        for (var i = 1; i <= 3; i++) t.CompleteSweep(Lan, At(200 + i * 7));
        Assert.All(t.Snapshot(), d => Assert.False(d.IsOnline));
    }

    [Fact]
    public void Conflict_expires_even_when_nothing_was_swept()
    {
        var t = Conflicted();
        Assert.True(t.CompleteSweep([], At(200)));
        Assert.All(t.Snapshot(), d => Assert.Empty(d.ConflictsWith));
    }

    [Fact]
    public void More_than_two_devices_on_one_address_all_stay()
    {
        var t = new DeviceTracker([], false);
        for (var i = 0; i < 100; i++)
        {
            t.Observe(Mac(1 + i % 3), Ip(10), At(i * 2));
            if (i % 4 == 0) t.CompleteSweep(Lan, At(i * 2));
        }
        Assert.All(t.Snapshot(), d => Assert.True(d.IsOnline));
        Assert.Equal(new[] { Mac(2), Mac(3) }, View(t, 1).ConflictsWith);
    }

    [Fact]
    public void Devices_joining_a_conflict_do_not_push_the_others_off()
    {
        var t = Conflicted();
        for (var i = 3; i < 200; i++) t.Observe(Mac(i), Ip(10), At(10));
        Assert.All(t.Snapshot(), d => Assert.True(d.IsOnline));
    }

    [Fact]
    public void Hand_over_tracking_is_forgotten()
    {
        var t = new DeviceTracker([], false);
        for (var i = 1; i <= 50; i++)
        {
            t.Observe(Mac(1), Ip(i), At(i));
            t.Observe(Mac(2), Ip(i), At(i));
        }
        Assert.Equal(50, t.TrackedAddresses);
        t.CompleteSweep(Lan, At(500));
        Assert.Equal(0, t.TrackedAddresses);
    }

    [Fact]
    public void A_view_built_without_conflicts_has_an_empty_list()
        => Assert.Empty(new DeviceView(Mac(1), [], At(0), At(0), At(0), true, false).ConflictsWith);

    [Fact]
    public void Watcher_stays_quiet_while_the_conflict_lasts()
    {
        var t = new DeviceTracker([], false);
        var w = new ConnectionWatcher();
        var late = new List<ConnectionChange>();
        for (var s = 0; s <= 300; s++)
        {
            if (s % 2 == 0) t.Observe(Mac(1 + s / 2 % 2), Ip(10), At(s));
            if (s % 7 == 0) t.CompleteSweep(Lan, At(s));
            var changes = w.Update(t.Snapshot());
            if (s > 6) late.AddRange(changes);
        }
        Assert.Empty(late);
    }
}
