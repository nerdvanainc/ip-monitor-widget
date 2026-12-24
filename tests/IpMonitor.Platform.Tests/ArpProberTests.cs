using System.Net;
using System.Net.Sockets;
using IpMonitor.Core;
using IpMonitor.Platform.Arp;

namespace IpMonitor.Platform.Tests;

public class ArpProberTests
{
    private static readonly IPAddress Peer = IPAddress.Parse("192.0.2.20");
    private static readonly MacAddress Mac = new(0x020000000020);
    private static readonly ScanTarget Eth =
        new("eth0", "eth0", IPAddress.Parse("192.0.2.10"), 24, true, false);

    private static TableArpProber Prober(Func<IReadOnlyList<NeighborEntry>> read, int timeoutMs = 2000,
        Action<ScanTarget, IPAddress>? send = null)
        => new(read, send ?? ((_, _) => { }), TimeSpan.FromMilliseconds(10), TimeSpan.FromMilliseconds(timeoutMs));

    [Fact]
    public void Returns_mac_once_the_entry_appears()
    {
        var reads = 0;
        var sent = new List<IPAddress>();
        var p = Prober(() => ++reads < 3 ? [] : [new NeighborEntry(Peer, Mac, "eth0")], send: (_, a) => sent.Add(a));
        Assert.Equal(Mac, p.Resolve(Eth, Peer, default));
        Assert.Equal([Peer], sent);
    }

    [Fact]
    public void Entry_on_another_device_is_ignored_and_times_out()
    {
        var p = Prober(() => [new NeighborEntry(Peer, Mac, "docker0")], timeoutMs: 60);
        Assert.Null(p.Resolve(Eth, Peer, default));
    }

    [Fact]
    public void Many_threads_share_one_reader_without_overlap()
    {
        int running = 0, overlap = 0, reads = 0;
        var p = Prober(() =>
        {
            if (Interlocked.Increment(ref running) > 1) Interlocked.Increment(ref overlap);
            Interlocked.Increment(ref reads);
            Thread.Sleep(5);
            Interlocked.Decrement(ref running);
            return [];
        }, timeoutMs: 100);
        var threads = Enumerable.Range(0, 32).Select(_ => new Thread(() => p.Resolve(Eth, Peer, default))).ToList();
        threads.ForEach(t => t.Start());
        threads.ForEach(t => t.Join());
        Assert.Equal(0, overlap);
        Assert.InRange(reads, 1, 40); // 공유하지 않으면 스레드마다 여러 번씩 읽는다
    }

    [Fact]
    public void Read_failure_is_reported_as_exception()
    {
        var p = Prober(() => throw new IOException("boom"));
        Assert.Throws<IOException>(() => p.Resolve(Eth, Peer, default));
    }

    [Fact]
    public void Cancel_stops_waiting()
    {
        using var cts = new CancellationTokenSource();
        var p = Prober(() => { cts.Cancel(); return []; });
        Assert.ThrowsAny<OperationCanceledException>(() => p.Resolve(Eth, Peer, cts.Token));
    }

    [Theory]
    [InlineData(SocketError.NetworkDown, true)]
    [InlineData(SocketError.NetworkUnreachable, true)]
    [InlineData(SocketError.AddressNotAvailable, true)]
    [InlineData(SocketError.HostUnreachable, false)]
    [InlineData(SocketError.HostDown, false)]
    [InlineData(SocketError.NoBufferSpaceAvailable, false)]
    public void Classifies_send_errors(SocketError error, bool fatal)
        => Assert.Equal(fatal, TableArpProber.IsInterfaceFailure(error));

    [Theory]
    [InlineData(67)]    // 응답 없음 (Vista 이후)
    [InlineData(31)]    // 응답 없음 (구형)
    [InlineData(1232)]  // 호스트에 도달할 수 없음
    public void SendArp_no_answer_codes(int code) => Assert.False(WindowsArpProber.IsInterfaceFailure(code));

    [Theory]
    [InlineData(1168)]  // 원본 IP가 내 어댑터의 것이 아님
    [InlineData(1231)]
    [InlineData(50)]
    [InlineData(87)]
    public void SendArp_interface_codes(int code) => Assert.True(WindowsArpProber.IsInterfaceFailure(code));
}
