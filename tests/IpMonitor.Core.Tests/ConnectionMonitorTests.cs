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
            return Down.ContainsKey(address) ? null : Mac(address.GetAddressBytes()[3]);
        }
    }

    private sealed class Rig : IDisposable
    {
        public readonly Prober Arp = new();
        public readonly ConcurrentQueue<IPAddress> Lost = new();
        public readonly ConcurrentQueue<IPAddress> Seen = new();
        public volatile WatchItem[] Items = [Item(5), Item(6)];
        private readonly ConnectionMonitor monitor;
        public Rig()
        {
            monitor = new ConnectionMonitor(Arp, () => Items, TimeSpan.FromMilliseconds(40));
            monitor.DeviceLost += (_, ip, _) => Lost.Enqueue(ip);
            monitor.DeviceSeen += (_, ip, _) => Seen.Enqueue(ip);
            monitor.Start();
        }
        public static WatchItem Item(byte n) => new(Target(), Ip(n), Mac(n));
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
}
