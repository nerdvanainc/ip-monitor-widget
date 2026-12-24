using System.Net;
using IpMonitor.Core.Naming;
using IpMonitor.Core.Probing;
using IpMonitor.Core.Tracking;
using static IpMonitor.Core.Tests.TestData;

namespace IpMonitor.Core.Tests;

public class HostNameTests
{
    private static readonly DateTimeOffset T0 = new(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);

    private sealed class FakeResolver : IHostNameResolver
    {
        public readonly List<IPAddress> Asked = new();
        public string? Answer;
        public Exception? Failure;
        public TaskCompletionSource? Hold;

        public async Task<string?> ResolveAsync(IPAddress address, CancellationToken cancel)
        {
            lock (Asked) Asked.Add(address);
            if (Hold is { } hold) await hold.Task;
            return Failure is null ? Answer : throw Failure;
        }
    }

    [Theory]
    [InlineData("board.local", "board.local")]
    [InlineData(" board.local. ", "board.local")]
    [InlineData("a\nb\u202Ec", "abc")] // 줄바꿈과 방향 바꿈 문자로 화면을 속이지 못하게
    [InlineData("192.0.2.5", null)]
    [InlineData(" \t", null)]
    [InlineData(null, null)]
    public void Names_from_the_network_are_cleaned(string? raw, string? expected)
        => Assert.Equal(expected, HostNameText.Normalize(raw));

    [Fact]
    public void Very_long_names_are_cut() => Assert.Equal(253, HostNameText.Normalize(new string('a', 5000))!.Length);

    [Fact]
    public void Found_name_is_reported_once_and_refreshed_after_30_minutes()
    {
        var r = new FakeResolver { Answer = "board.local" };
        var found = new List<string>();
        using var l = new HostNameLookup(r, (_, _, n) => found.Add(n));
        l.OnSeen(Mac(1), Ip(5), false, T0);
        l.OnSeen(Mac(1), Ip(5), false, T0.AddMinutes(29));
        Assert.Equal(["board.local"], found);
        l.OnSeen(Mac(1), Ip(5), false, T0.AddMinutes(30));
        Assert.Equal(2, r.Asked.Count);
    }

    // 보드는 IP를 받은 뒤에야 mDNS를 켜므로 처음 몇 번은 답이 없는 것이 보통이다
    [Fact]
    public void Missing_name_is_retried_quickly_then_rarely()
    {
        var r = new FakeResolver();
        using var l = new HostNameLookup(r, (_, _, _) => Assert.Fail("no name"));
        var asked = new List<int>();
        for (var s = 0; s <= 1000; s += 5)
        {
            var before = r.Asked.Count;
            l.OnSeen(Mac(1), Ip(5), false, T0.AddSeconds(s));
            if (r.Asked.Count > before) asked.Add(s);
        }
        Assert.Equal([0, 10, 40, 160, 760], asked);
    }

    [Fact]
    public void A_new_connection_asks_again_at_once()
    {
        var r = new FakeResolver { Answer = "a" };
        using var l = new HostNameLookup(r, (_, _, _) => { });
        l.OnSeen(Mac(1), Ip(5), false, T0);
        l.OnSeen(Mac(1), Ip(5), true, T0.AddSeconds(5));
        Assert.Equal(2, r.Asked.Count);
    }

    [Fact]
    public void Failures_and_overlap_are_harmless()
    {
        var r = new FakeResolver { Failure = new InvalidOperationException("x") };
        using var l = new HostNameLookup(r, (_, _, _) => { });
        l.OnSeen(Mac(1), Ip(5), false, T0);
        r.Failure = null;
        r.Hold = new TaskCompletionSource();
        l.OnSeen(Mac(1), Ip(5), true, T0.AddSeconds(1));
        l.OnSeen(Mac(1), Ip(5), true, T0.AddSeconds(2)); // 앞의 조회가 아직 끝나지 않았다
        Assert.Equal(2, r.Asked.Count);
        r.Hold.SetResult();
    }

    private sealed class FakeProber : IServiceProber
    {
        public int Asked;
        public IReadOnlyList<int>? Answer;
        public IReadOnlyList<int> Ports = [];
        public Task<IReadOnlyList<int>?> ProbeAsync(IPAddress address, IReadOnlyList<int> ports, CancellationToken cancel)
        {
            Asked++;
            Ports = ports;
            return Task.FromResult(Answer);
        }
    }

    // 접속을 하나만 받는 보드의 TELNET을 자꾸 두드리면 디버깅을 방해한다
    [Fact]
    public void Services_are_probed_a_few_times_after_connecting_then_every_30_minutes()
    {
        var p = new FakeProber { Answer = [23] };
        using var l = new ServiceLookup(p, () => [], (_, _, s) => Assert.Equal([23], s));
        var asked = new List<int>();
        for (var s = 0; s <= 4000; s += 5)
        {
            var before = p.Asked;
            l.OnSeen(Mac(1), Ip(5), false, T0.AddSeconds(s));
            if (p.Asked > before) asked.Add(s);
        }
        Assert.Equal([0, 10, 40, 160, 1960, 3760], asked);
    }

    [Fact]
    public void A_silent_device_does_not_report_closed_services()
    {
        using var l = new ServiceLookup(new FakeProber(), () => [], (_, _, _) => Assert.Fail("unknown is not closed"));
        l.OnSeen(Mac(1), Ip(5), false, T0);
    }

    [Fact]
    public void The_basic_ports_and_at_most_eight_extra_ones_are_probed()
    {
        var p = new FakeProber();
        IReadOnlyList<int> extra = [5000, 80, 502, 502];
        using var l = new ServiceLookup(p, () => extra, (_, _, _) => { });
        l.OnSeen(Mac(1), Ip(5), false, T0);
        Assert.Equal([22, 23, 80, 502, 5000], p.Ports);

        extra = Enumerable.Range(1000, 20).ToArray();
        l.OnSeen(Mac(1), Ip(5), true, T0.AddSeconds(1));
        Assert.Equal([22, 23, 80, .. Enumerable.Range(1000, 8)], p.Ports);
    }

    [Fact]
    public void Recheck_probes_again_without_waiting()
    {
        var p = new FakeProber();
        using var l = new ServiceLookup(p, () => [], (_, _, _) => { });
        l.OnSeen(Mac(1), Ip(5), false, T0);
        l.OnSeen(Mac(1), Ip(5), false, T0.AddSeconds(1));
        Assert.Equal(1, p.Asked);
        l.Recheck();
        l.OnSeen(Mac(1), Ip(5), false, T0.AddSeconds(2));
        Assert.Equal(2, p.Asked);
    }

    [Fact]
    public void Tracker_keeps_services_per_address()
    {
        var t = new DeviceTracker([], false);
        t.Observe(Mac(1), Ip(5), T0);
        Assert.Empty(t.Snapshot().Single().OpenPorts);
        Assert.True(t.SetOpenPorts(Mac(1), Ip(5), [22]));
        Assert.False(t.SetOpenPorts(Mac(1), Ip(5), new List<int> { 22 })); // 내용이 같으면 바뀐 것이 아니다
        Assert.Equal([22], t.Snapshot().Single().OpenPorts);
        t.Observe(Mac(1), Ip(6), T0.AddSeconds(1)); // 새 주소가 대표가 되면 아직 모르는 상태다
        Assert.Empty(t.Snapshot().Single().OpenPorts);
        Assert.False(t.SetOpenPorts(Mac(1), Ip(9), [22]));
    }

    [Fact]
        public void Tracker_keeps_the_name_only_while_the_device_owns_the_address()
    {
        var t = new DeviceTracker([], false);
        t.Observe(Mac(1), Ip(5), T0);
        Assert.True(t.SetHostName(Mac(1), Ip(5), "board.local"));
        Assert.False(t.SetHostName(Mac(1), Ip(5), "board.local"));
        Assert.False(t.SetHostName(Mac(1), Ip(6), "late.local")); // 그새 주소가 바뀐 뒤 온 답
        Assert.False(t.SetHostName(Mac(2), Ip(5), "other"));
        Assert.Equal("board.local", t.Snapshot().Single().HostName);
        Assert.Equal("board.local", new DeviceTracker(t.Export(), false).Snapshot().Single().HostName);
    }
}
