using System.Collections.Concurrent;
using System.Net;
using IpMonitor.Core.Scanning;
using static IpMonitor.Core.Tests.TestData;

namespace IpMonitor.Core.Tests;

public class ConnectionMonitorTests
{
    private sealed class Prober : IArpProber
    {
        public readonly ConcurrentDictionary<IPAddress, bool> Down = new();
        public volatile bool AdapterGone;
        public MacAddress? Resolve(ScanTarget target, IPAddress address, CancellationToken cancel)
        {
            Thread.Sleep(2);
            if (AdapterGone) throw new IOException("adapter gone");
            if (!Down.ContainsKey(address)) return Mac(address.GetAddressBytes()[3]);
            Thread.Sleep(60); // 실제 조회처럼 실패는 확인 주기보다 오래 걸린다
            return null;
        }
    }

    private sealed class Rig : IDisposable
    {
        public readonly Prober Arp = new();
        public readonly ConcurrentQueue<IPAddress> Lost = new();
        public readonly ConcurrentQueue<IPAddress> Seen = new();
        public volatile WatchItem[] Items = [Item(5), Item(6)];
        private readonly ConnectionMonitor monitor;
        public Rig(int patienceMs = 60_000)
        {
            monitor = new ConnectionMonitor(Arp, () => Items, TimeSpan.FromMilliseconds(40), TimeSpan.FromMilliseconds(patienceMs));
            monitor.DeviceLost += (_, ip, _) => Lost.Enqueue(ip);
            monitor.DeviceSeen += (_, ip, _) => Seen.Enqueue(ip);
            monitor.Start();
        }
        public static WatchItem Item(byte n) => new(Target(), Ip(n), Mac(n));
        public bool WaitLost(params byte[] hosts) => SpinWait.SpinUntil(() => hosts.All(n => Lost.Contains(Ip(n))), 5000);
        /// <summary>감시를 멈췄다가 한꺼번에 끊어, 확인하는 순서와 상관없게 한다.</summary>
        public void DropTogether(WatchItem[] items, params byte[] hosts)
        {
            Items = [];
            Thread.Sleep(100);
            foreach (var n in hosts) Arp.Down[Ip(n)] = true;
            Items = items;
        }
        public void WaitSeen(int count) => Assert.True(SpinWait.SpinUntil(() => Seen.Count >= count, 5000));
        public void Dispose() => monitor.Dispose();
    }

    [Fact]
    public void Reports_only_the_device_that_stopped_answering()
    {
        using var r = new Rig();
        r.WaitSeen(6);
        Assert.Empty(r.Lost);
        r.Arp.Down[Ip(5)] = true;
        Assert.True(SpinWait.SpinUntil(() => !r.Lost.IsEmpty, 5000));
        Assert.All(r.Lost, ip => Assert.Equal(Ip(5), ip));
    }

    [Fact]
    public void Everything_silent_at_once_is_left_to_the_full_scan()
    {
        using var r = new Rig();
        r.WaitSeen(4);
        // 확인하는 순서와 상관없도록 한꺼번에 끊는다
        r.Items = [];
        Thread.Sleep(100);
        r.Arp.Down[Ip(5)] = r.Arp.Down[Ip(6)] = true;
        r.Items = [Rig.Item(5), Rig.Item(6)];
        Thread.Sleep(400);
        Assert.Empty(r.Lost);
    }

    [Fact]
    public void Adapter_errors_do_not_count_as_a_lost_device()
    {
        using var r = new Rig();
        r.WaitSeen(4);
        r.Arp.AdapterGone = true;
        Thread.Sleep(400);
        Assert.Empty(r.Lost);
    }

    [Fact]
    public void Devices_silent_together_are_not_reported_when_they_come_back()
    {
        using var r = new Rig();
        r.DropTogether([Rig.Item(1), Rig.Item(5), Rig.Item(6)], 5, 6); // 1은 계속 답하는 공유기
        Thread.Sleep(500);
        Assert.Empty(r.Lost);
        r.Arp.Down.Clear();
        Thread.Sleep(300);
        Assert.Empty(r.Lost);
    }

    [Fact]
    public void Device_still_silent_after_the_others_return_is_reported()
    {
        using var r = new Rig();
        r.DropTogether([Rig.Item(1), Rig.Item(5), Rig.Item(6)], 5, 6);
        Thread.Sleep(400);
        Assert.Empty(r.Lost);
        r.Arp.Down.TryRemove(Ip(6), out _);
        Assert.True(r.WaitLost(5));
        Assert.DoesNotContain(Ip(6), r.Lost);
    }

    [Fact]
    public void Devices_silent_together_are_reported_after_the_patience()
    {
        using var r = new Rig(patienceMs: 500);
        r.DropTogether([Rig.Item(1), Rig.Item(5), Rig.Item(6)], 5, 6);
        Thread.Sleep(250);
        Assert.Empty(r.Lost);
        Assert.True(r.WaitLost(5, 6));
        Assert.DoesNotContain(Ip(1), r.Lost);
    }

    [Fact]
    public void Two_addresses_of_one_device_are_not_a_group()
    {
        using var r = new Rig();
        r.DropTogether([Rig.Item(1), Rig.Item(5), new WatchItem(Target(), Ip(6), Mac(5))], 5, 6);
        Assert.True(r.WaitLost(5, 6));
    }

    [Fact]
    public void Devices_that_stop_at_different_times_are_reported_without_waiting()
    {
        using var r = new Rig();
        r.Items = [Rig.Item(1), Rig.Item(5), Rig.Item(6)];
        r.WaitSeen(6);
        r.Arp.Down[Ip(5)] = true;
        Assert.True(r.WaitLost(5));
        Thread.Sleep(200);
        r.Arp.Down[Ip(6)] = true;
        Assert.True(r.WaitLost(6));
    }
}
