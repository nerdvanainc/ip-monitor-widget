using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using IpMonitor.Core.Scanning;
using static IpMonitor.Core.Tests.TestData;

namespace IpMonitor.Core.Tests;

public class NetworkScannerTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan Long = TimeSpan.FromHours(1);

    private sealed class Nics(params ScanTarget[] targets) : INetworkInterfaces
    {
        public ScanTarget[] Targets = targets;
        public int Calls;
        public IReadOnlyList<ScanTarget> GetTargets() { Interlocked.Increment(ref Calls); return Targets; }
        public IReadOnlyList<UnavailableAdapter> GetUnavailable() => [];
        public event Action? Changed;
        public void Raise() => Changed?.Invoke();
        public void Dispose() { }
    }

    private sealed class Prober(Func<ScanTarget, IPAddress, MacAddress?> handler) : IArpProber
    {
        public readonly ConcurrentQueue<IPAddress> Calls = new();
        public MacAddress? Resolve(ScanTarget target, IPAddress address, CancellationToken cancel)
        {
            Calls.Enqueue(address);
            return handler(target, address);
        }
    }

    private static NetworkScanner Scanner(Nics nics, IArpProber arp, int threads = 16, TimeSpan? pause = null)
        => new(nics, arp, all => all, threads, pause ?? Long);

    private static byte Last(IPAddress ip) => ip.GetAddressBytes()[3];

    [Fact]
    public void Probes_in_parallel_and_reports_each_answer_immediately()
    {
        using var release = new ManualResetEventSlim();
        using var allBlocked = new CountdownEvent(15);
        using var seen = new ManualResetEventSlim();
        using var completed = new ManualResetEventSlim();
        // .1 만 바로 답하고 나머지는 풀어 줄 때까지 막힌다
        var arp = new Prober((_, ip) =>
        {
            if (Last(ip) == 1) return Mac(1);
            if (!release.IsSet && allBlocked.CurrentCount > 0) { try { allBlocked.Signal(); } catch (InvalidOperationException) { } }
            release.Wait(Wait);
            return null;
        });
        using var scanner = Scanner(new Nics(Target("192.0.2.200")), arp);
        MacAddress got = default;
        scanner.DeviceSeen += (m, _, _) => { got = m; seen.Set(); };
        scanner.SweepCompleted += (_, _) => completed.Set();
        scanner.Start();

        Assert.True(allBlocked.Wait(Wait), "expected 15 blocked calls at once");
        Assert.True(seen.Wait(Wait));
        Assert.False(completed.IsSet);
        Assert.Equal(Mac(1), got);
        release.Set();
        Assert.True(completed.Wait(Wait));
        Assert.Equal(253, arp.Calls.Count);
    }

    [Fact]
    public void Excludes_every_local_address()
    {
        var arp = new Prober((_, _) => null);
        var nics = new Nics(Target("192.0.2.200"), Target("192.0.2.201", id: "wlan0"));
        using var completed = new ManualResetEventSlim();
        using var scanner = new NetworkScanner(nics, arp, all => [all[0]], 16, Long);
        scanner.SweepCompleted += (_, _) => completed.Set();
        scanner.Start();
        Assert.True(completed.Wait(Wait));
        Assert.DoesNotContain(Ip(200), arp.Calls);
        Assert.DoesNotContain(Ip(201), arp.Calls);
        Assert.Equal(252, arp.Calls.Count);
    }

    [Fact]
    public void Rescan_aborts_the_sweep_and_late_replies_are_ignored()
    {
        using var release = new ManualResetEventSlim();
        using var blocked = new ManualResetEventSlim();
        using var lateReturned = new ManualResetEventSlim();
        using var completed = new SemaphoreSlim(0);
        var first = 0;
        var arp = new Prober((_, ip) =>
        {
            if (Last(ip) == 1 && Interlocked.Exchange(ref first, 1) == 0)
            {
                blocked.Set();
                release.Wait(Wait);
                lateReturned.Set();
                return Mac(99);
            }
            return null;
        });
        using var scanner = Scanner(new Nics(Target("192.0.2.200")), arp);
        var seen = new ConcurrentQueue<MacAddress>();
        var sweeps = 0;
        scanner.DeviceSeen += (m, _, _) => seen.Enqueue(m);
        scanner.SweepCompleted += (_, _) => { Interlocked.Increment(ref sweeps); completed.Release(); };
        scanner.Start();
        Assert.True(blocked.Wait(Wait));

        scanner.RequestRescan(); // 첫 바퀴는 .1 때문에 끝날 수 없다
        Assert.True(completed.Wait(Wait), "new sweep must not wait for the blocked call");
        release.Set();
        Assert.True(lateReturned.Wait(Wait));
        Assert.False(completed.Wait(100));
        Assert.Empty(seen);
        Assert.Equal(1, sweeps);
    }

    [Fact]
    public void Rescan_and_network_change_wake_a_resting_scanner()
    {
        using var completed = new SemaphoreSlim(0);
        var nics = new Nics(Target("192.0.2.200", 29));
        using var scanner = Scanner(nics, new Prober((_, _) => null));
        scanner.SweepCompleted += (_, _) => completed.Release();
        scanner.Start();
        Assert.True(completed.Wait(Wait));
        scanner.RequestRescan();
        Assert.True(completed.Wait(Wait));
        nics.Raise();
        Assert.True(completed.Wait(Wait));
    }

    [Fact]
    public void Repeats_after_the_pause_and_probes_previous_responders_first()
    {
        using var completed = new SemaphoreSlim(0);
        var arp = new Prober((_, ip) => Last(ip) == 5 ? Mac(5) : null);
        using var scanner = new NetworkScanner(new Nics(Target("192.0.2.1", 29)), arp, a => a, 16, TimeSpan.FromMilliseconds(10));
        scanner.SweepCompleted += (_, _) => completed.Release();
        scanner.Start();
        Assert.True(completed.Wait(Wait));
        Assert.True(completed.Wait(Wait));
        // /29: 내 IP를 뺀 5개. 두 번째 바퀴의 작업 목록은 .5 부터
        Assert.Equal(Ip(5), scanner.LastOrder[0]);
    }

    [Fact]
    public void Dispose_does_not_wait_for_blocked_calls_and_silences_events()
    {
        using var release = new ManualResetEventSlim();
        using var blocked = new ManualResetEventSlim();
        using var returned = new ManualResetEventSlim();
        var arp = new Prober((_, ip) =>
        {
            blocked.Set();
            release.Wait(Wait);
            returned.Set();
            return Mac(1);
        });
        var scanner = Scanner(new Nics(Target("192.0.2.200")), arp);
        var seen = 0;
        scanner.DeviceSeen += (_, _, _) => Interlocked.Increment(ref seen);
        scanner.Start();
        Assert.True(blocked.Wait(Wait));
        var sw = Stopwatch.StartNew();
        scanner.Dispose();
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(1));
        Assert.False(returned.IsSet);
        release.Set();
        Assert.True(returned.Wait(Wait));
        Thread.Sleep(50);
        Assert.Equal(0, seen);
        scanner.Dispose(); // 두 번 불러도 된다
        scanner.RequestRescan();
    }

    [Fact]
    public void Subscriber_exceptions_do_not_stop_the_scanner()
    {
        using var completed = new SemaphoreSlim(0);
        using var scanner = Scanner(new Nics(Target("192.0.2.1", 29)), new Prober((_, _) => Mac(1)));
        var seen = 0;
        scanner.DeviceSeen += (_, _, _) => throw new InvalidOperationException("boom");
        scanner.DeviceSeen += (_, _, _) => Interlocked.Increment(ref seen);
        scanner.StatusChanged += _ => throw new InvalidOperationException("boom");
        scanner.SweepCompleted += (_, _) => throw new InvalidOperationException("boom");
        scanner.SweepCompleted += (_, _) => completed.Release();
        scanner.Start();
        Assert.True(completed.Wait(Wait));
        scanner.RequestRescan();
        Assert.True(completed.Wait(Wait));
        Assert.Equal(10, seen);
    }

    [Fact]
    public void A_target_that_throws_is_left_out_of_the_completed_list()
    {
        var bad = Target("198.51.100.1", 29, "bad");
        var good = Target("192.0.2.1", 29);
        var arp = new Prober((t, ip) => t.InterfaceId == "bad" && ip.GetAddressBytes()[3] == 2
            ? throw new IOException("adapter gone") : null);
        using var completed = new ManualResetEventSlim();
        using var idle = new ManualResetEventSlim();
        IReadOnlyList<ScanTarget>? list = null;
        ScanStatus? last = null;
        using var scanner = Scanner(new Nics(bad, good), arp);
        scanner.SweepCompleted += (l, _) => { list = l; completed.Set(); };
        scanner.StatusChanged += s => { if (s.State == ScanState.Idle) { last = s; idle.Set(); } };
        scanner.Start();
        Assert.True(completed.Wait(Wait));
        Assert.True(idle.Wait(Wait));
        Assert.Equal(new[] { good }, list);
        Assert.Equal("adapter gone", last!.Error);
        Assert.NotNull(last.LastSweep);
    }

    [Fact]
    public void Reports_error_when_every_target_fails()
    {
        using var error = new ManualResetEventSlim();
        var sweeps = 0;
        using var scanner = Scanner(new Nics(Target("192.0.2.1", 29)), new Prober((_, _) => throw new IOException("x")));
        scanner.SweepCompleted += (_, _) => Interlocked.Increment(ref sweeps);
        scanner.StatusChanged += s => { if (s.State == ScanState.Error) error.Set(); };
        scanner.Start();
        Assert.True(error.Wait(Wait));
        Assert.Equal(0, sweeps);
    }

    [Fact]
    public void Reports_no_network_then_recovers_on_change()
    {
        using var none = new ManualResetEventSlim();
        using var completed = new ManualResetEventSlim();
        var nics = new Nics();
        using var scanner = Scanner(nics, new Prober((_, _) => null));
        scanner.StatusChanged += s => { if (s.State == ScanState.NoNetwork) none.Set(); };
        scanner.SweepCompleted += (_, _) => completed.Set();
        scanner.Start();
        Assert.True(none.Wait(Wait));
        nics.Targets = [Target("192.0.2.1", 29)];
        nics.Raise();
        Assert.True(completed.Wait(Wait));
    }

    [Fact]
    public void Reports_truncation_and_clamps_and_applies_thread_count()
    {
        using var scanning = new ManualResetEventSlim();
        using var completed = new SemaphoreSlim(0);
        ScanStatus? status = null;
        using var scanner = Scanner(new Nics(Target("10.0.0.1", 16)), new Prober((_, _) => null), threads: 1);
        Assert.Equal(16, scanner.Threads);
        scanner.StatusChanged += s => { if (s.State == ScanState.Scanning) { status = s; scanning.Set(); } };
        scanner.SweepCompleted += (_, _) => completed.Release();
        scanner.Start();
        Assert.True(scanning.Wait(Wait));
        Assert.True(status!.Truncated);
        Assert.True(completed.Wait(Wait));
        scanner.Threads = 9999;
        Assert.Equal(256, scanner.Threads);
        scanner.RequestRescan();
        Assert.True(completed.Wait(Wait));
        scanner.Threads = 20;
        scanner.RequestRescan();
        Assert.True(completed.Wait(Wait));
    }
}
