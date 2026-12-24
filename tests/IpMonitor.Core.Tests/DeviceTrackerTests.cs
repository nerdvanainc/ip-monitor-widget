using System.Net;
using IpMonitor.Core.Tracking;
using static IpMonitor.Core.Tests.TestData;

namespace IpMonitor.Core.Tests;

public class DeviceTrackerTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset At(int s) => T0.AddSeconds(s);
    private static readonly ScanTarget[] Lan = [Target()];

    private static DeviceView View(DeviceTracker t, int n) => t.Snapshot().Single(d => d.Mac == Mac(n));

    private static DeviceRecord Saved(int n, params int[] ips) => new()
    {
        Mac = Mac(n).ToString(),
        Addresses = ips.Select(i => Ip(i).ToString()).ToList(),
        FirstSeen = At(-1000), LastSeen = At(-500), ConnectedAt = At(-800),
    };

    [Fact]
    public void First_run_first_sweep_is_baseline_and_later_devices_are_not()
    {
        var t = new DeviceTracker([], firstRun: true);
        Assert.True(t.Observe(Mac(1), Ip(10), At(0)));
        t.CompleteSweep(Lan, At(7));
        Assert.True(t.Observe(Mac(2), Ip(11), At(8)));
        Assert.True(View(t, 1).IsBaseline);
        Assert.False(View(t, 2).IsBaseline);
        Assert.Equal(At(8), View(t, 2).ConnectedAt);
    }

    [Fact]
    public void Baseline_device_with_two_addresses_stays_baseline()
    {
        var t = new DeviceTracker([], firstRun: true);
        t.Observe(Mac(1), Ip(10), At(0));
        t.Observe(Mac(1), Ip(20), At(1));
        Assert.True(View(t, 1).IsBaseline);
        Assert.Equal(At(0), View(t, 1).ConnectedAt);
        Assert.Equal(2, View(t, 1).Addresses.Count);
    }

    [Fact]
    public void Not_first_run_new_device_is_not_baseline()
    {
        var t = new DeviceTracker([], firstRun: false);
        t.Observe(Mac(1), Ip(10), At(0));
        Assert.False(View(t, 1).IsBaseline);
        Assert.True(View(t, 1).IsOnline);
    }

    [Fact]
    public void Saved_device_is_offline_until_it_answers_and_keeps_ConnectedAt()
    {
        var t = new DeviceTracker([Saved(1, 10)], firstRun: false);
        Assert.False(View(t, 1).IsOnline);
        Assert.True(t.Observe(Mac(1), Ip(10), At(0)));
        Assert.True(View(t, 1).IsOnline);
        Assert.Equal(At(-800), View(t, 1).ConnectedAt);
        Assert.Equal(At(0), View(t, 1).LastSeen);
    }

    [Fact]
    public void Saved_device_answering_on_new_address_gets_new_ConnectedAt()
    {
        var t = new DeviceTracker([Saved(1, 10)], firstRun: false);
        t.Observe(Mac(1), Ip(30), At(0));
        Assert.Equal(At(0), View(t, 1).ConnectedAt);
        Assert.Equal(Ip(30), View(t, 1).Addresses[0]);
    }

    [Fact]
    public void Saved_device_silent_for_three_sweeps_is_treated_as_reconnected_later()
    {
        var t = new DeviceTracker([Saved(1, 10)], firstRun: false);
        for (var i = 1; i <= 3; i++) t.CompleteSweep(Lan, At(i));
        t.Observe(Mac(1), Ip(10), At(60));
        Assert.Equal(At(60), View(t, 1).ConnectedAt);
    }

    [Fact]
    public void Three_missed_sweeps_disconnect()
    {
        var t = new DeviceTracker([], false);
        t.Observe(Mac(1), Ip(10), At(0));
        Assert.False(t.CompleteSweep(Lan, At(1))); // 응답한 바퀴
        Assert.False(t.CompleteSweep(Lan, At(2)));
        Assert.False(t.CompleteSweep(Lan, At(3)));
        Assert.True(View(t, 1).IsOnline);
        Assert.True(t.CompleteSweep(Lan, At(4)));
        Assert.False(View(t, 1).IsOnline);
        Assert.Equal(new[] { Ip(10) }, View(t, 1).Addresses); // 마지막 IP는 남는다
    }

    [Fact]
    public void An_answer_resets_the_miss_count()
    {
        var t = new DeviceTracker([], false);
        t.Observe(Mac(1), Ip(10), At(0));
        t.CompleteSweep(Lan, At(1));
        t.CompleteSweep(Lan, At(2));
        t.CompleteSweep(Lan, At(3));
        Assert.False(t.Observe(Mac(1), Ip(10), At(4)));
        t.CompleteSweep(Lan, At(5));
        t.CompleteSweep(Lan, At(6));
        t.CompleteSweep(Lan, At(7));
        Assert.True(View(t, 1).IsOnline);
    }

    [Fact]
    public void Reconnect_updates_ConnectedAt_and_clears_baseline()
    {
        var t = new DeviceTracker([], true);
        t.Observe(Mac(1), Ip(10), At(0));
        for (var i = 1; i <= 4; i++) t.CompleteSweep(Lan, At(i));
        Assert.True(t.Observe(Mac(1), Ip(10), At(300)));
        var d = View(t, 1);
        Assert.True(d.IsOnline);
        Assert.False(d.IsBaseline);
        Assert.Equal(At(300), d.ConnectedAt);
        Assert.Equal(At(0), d.FirstSeen);
    }

    // 절전하는 장치는 몇 바퀴씩 응답을 거른다. 그때마다 NEW가 되면 새로 켠 보드가 묻힌다
    [Theory]
    [InlineData(119, false, false)] // 같은 IP로 곧 돌아옴: 원래 자리
    [InlineData(120, false, true)]  // 오래 꺼져 있었음: 새 접속
    [InlineData(30, true, true)]    // 금방 돌아왔어도 IP가 다르면 알려야 한다
    public void Brief_absence_on_the_same_address_is_not_a_new_connection(int returnsAt, bool newIp, bool isNew)
    {
        var t = new DeviceTracker([], firstRun: false);
        t.Observe(Mac(1), Ip(10), At(-600));
        t.CompleteSweep(Lan, At(-599));
        t.Observe(Mac(1), Ip(10), At(0)); // 마지막 응답
        for (var i = 0; i < 4; i++) t.CompleteSweep(Lan, At(1 + i * 7));
        Assert.False(View(t, 1).IsOnline);

        Assert.True(t.Observe(Mac(1), Ip(newIp ? 11 : 10), At(returnsAt)));

        Assert.True(View(t, 1).IsOnline);
        Assert.Equal(isNew ? At(returnsAt) : At(-600), View(t, 1).ConnectedAt);
    }

    [Fact]
    public void Dhcp_change_promotes_new_address_and_drops_old_after_three_misses()
    {
        var t = new DeviceTracker([], false);
        t.Observe(Mac(1), Ip(10), At(0));
        t.CompleteSweep(Lan, At(1));
        Assert.True(t.Observe(Mac(1), Ip(20), At(2)));
        Assert.Equal(new[] { Ip(20), Ip(10) }, View(t, 1).Addresses);
        Assert.Equal(At(2), View(t, 1).ConnectedAt);
        t.CompleteSweep(Lan, At(3));
        for (var i = 0; i < 1; i++) // 옛 IP의 두 번째 실패
        {
            t.Observe(Mac(1), Ip(20), At(4 + i));
            Assert.False(t.CompleteSweep(Lan, At(4 + i)));
        }
        t.Observe(Mac(1), Ip(20), At(10));
        Assert.True(t.CompleteSweep(Lan, At(10)));
        Assert.Equal(new[] { Ip(20) }, View(t, 1).Addresses);
        Assert.True(View(t, 1).IsOnline);
        Assert.Equal(At(2), View(t, 1).ConnectedAt);
    }

    [Fact]
    public void Two_answering_addresses_do_not_become_new_every_sweep()
    {
        var t = new DeviceTracker([], false);
        t.Observe(Mac(1), Ip(10), At(0));
        t.Observe(Mac(1), Ip(20), At(1));
        t.CompleteSweep(Lan, At(2));
        for (var i = 0; i < 5; i++)
        {
            Assert.False(t.Observe(Mac(1), Ip(10), At(10 + i)));
            Assert.False(t.Observe(Mac(1), Ip(20), At(10 + i)));
            Assert.False(t.CompleteSweep(Lan, At(10 + i)));
        }
        Assert.Equal(At(1), View(t, 1).ConnectedAt);
        Assert.Equal(new[] { Ip(20), Ip(10) }, View(t, 1).Addresses);
    }

    [Fact]
    public void Address_taken_by_another_mac_is_removed_from_the_old_one_at_once()
    {
        var t = new DeviceTracker([], false);
        t.Observe(Mac(1), Ip(10), At(0));
        t.Observe(Mac(1), Ip(11), At(0));
        t.Observe(Mac(2), Ip(11), At(5));
        Assert.Equal(new[] { Ip(10) }, View(t, 1).Addresses);
        t.Observe(Mac(3), Ip(10), At(6));
        Assert.Empty(View(t, 1).Addresses);
        Assert.False(View(t, 1).IsOnline);
    }

    [Fact]
    public void Sweeps_that_did_not_cover_the_address_are_not_misses()
    {
        var t = new DeviceTracker([], false);
        t.Observe(Mac(1), Ip(10), At(0));
        t.CompleteSweep(Lan, At(1));
        ScanTarget[] other = [Target("198.51.100.1")];
        for (var i = 0; i < 10; i++) Assert.False(t.CompleteSweep(other, At(i)));
        for (var i = 0; i < 10; i++) Assert.False(t.CompleteSweep([], At(i)));
        Assert.True(View(t, 1).IsOnline);
    }

    [Fact]
    public void Truncated_subnet_only_counts_misses_inside_the_scanned_24()
    {
        var t = new DeviceTracker([], false);
        t.Observe(Mac(1), IPAddress.Parse("10.1.9.9"), At(0));
        ScanTarget[] wide = [Target("10.1.5.1", 16)];
        for (var i = 0; i < 5; i++) t.CompleteSweep(wide, At(i));
        Assert.True(View(t, 1).IsOnline);
    }

    [Fact]
    public void Non_unicast_macs_are_ignored()
    {
        var t = new DeviceTracker([], false);
        Assert.False(t.Observe(new MacAddress(0), Ip(10), At(0)));
        Assert.False(t.Observe(new MacAddress(0xFFFFFFFFFFFF), Ip(11), At(0)));
        Assert.False(t.Observe(new MacAddress(0x01005E000001), Ip(12), At(0)));
        Assert.Empty(t.Snapshot());
    }

    [Fact]
    public void Remove_only_disconnected_devices()
    {
        var t = new DeviceTracker([], false);
        t.Observe(Mac(1), Ip(10), At(0));
        Assert.False(t.Remove(Mac(1)));
        Assert.False(t.Remove(Mac(9)));
        for (var i = 0; i < 4; i++) t.CompleteSweep(Lan, At(i));
        Assert.True(t.Remove(Mac(1)));
        Assert.Empty(t.Snapshot());
    }

    [Fact]
    public void Snapshot_is_sorted_by_ConnectedAt_descending()
    {
        var t = new DeviceTracker([], false);
        t.Observe(Mac(1), Ip(10), At(0));
        t.Observe(Mac(2), Ip(11), At(9));
        t.Observe(Mac(3), Ip(12), At(5));
        Assert.Equal(new[] { Mac(2), Mac(3), Mac(1) }, t.Snapshot().Select(d => d.Mac));
    }

    [Fact]
    public void Export_round_trips_and_skips_bad_entries()
    {
        var bad = new DeviceRecord { Mac = "zz", Addresses = ["192.0.2.5"] };
        var mixed = Saved(2, 11);
        mixed.Addresses.Add("not-an-ip");
        var t = new DeviceTracker([Saved(1, 10), bad, mixed], false);
        t.Observe(Mac(3), Ip(12), At(0));
        var records = t.Export();
        Assert.Equal(3, records.Count);
        Assert.Equal(new[] { "192.0.2.11" }, records.Single(r => r.Mac == Mac(2).ToString()).Addresses);
        var back = new DeviceTracker(records, false);
        Assert.Equal(At(0), View(back, 3).ConnectedAt);
    }

    [Fact]
    public void Concurrent_use_does_not_throw()
    {
        var t = new DeviceTracker([], false);
        // 교대가 촘촘하면 충돌이 되어 주소를 함께 쓰므로 시간을 벌린다
        Parallel.For(0, 2000, i =>
        {
            t.Observe(Mac(i % 20), Ip(i % 30 + 1), At(i * 100));
            if (i % 7 == 0) t.CompleteSweep(Lan, At(i * 100));
            if (i % 11 == 0) { t.Snapshot(); t.Export(); t.Remove(Mac(i % 20)); }
        });
        var addresses = t.Snapshot().SelectMany(d => d.Addresses).ToList();
        Assert.Equal(addresses.Count, addresses.Distinct().Count());
    }
}
