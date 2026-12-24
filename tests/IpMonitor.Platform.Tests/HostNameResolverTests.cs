using System.Net;
using System.Net.Sockets;
using System.Text;
using IpMonitor.Platform.Naming;

namespace IpMonitor.Platform.Tests;

public class HostNameResolverTests
{
    private static readonly IPAddress Address = IPAddress.Parse("192.0.2.57");

    private static byte[] Answer(ushort id, byte[] question, string name, bool compressed = true)
    {
        var b = new List<byte> { (byte)(id >> 8), (byte)id, 0x84, 0, 0, 1, 0, 1, 0, 0, 0, 0 };
        b.AddRange(question.Skip(12));
        if (compressed) b.AddRange([0xC0, 12]);
        else b.AddRange(question.Skip(12).SkipLast(4));
        var data = name.Split('.').SelectMany(l => new[] { (byte)Encoding.UTF8.GetByteCount(l) }.Concat(Encoding.UTF8.GetBytes(l))).Append((byte)0).ToArray();
        b.AddRange([0, 12, 0, 1, 0, 0, 0, 60, 0, (byte)data.Length]);
        b.AddRange(data);
        return [.. b];
    }

    [Fact]
    public void Query_asks_for_the_reversed_address()
    {
        var q = DnsPtr.BuildQuery(7, Address, unicastReply: false);
        Assert.Equal("\u000257\u00012\u00010\u0003192\u0007in-addr\u0004arpa\0", Encoding.ASCII.GetString(q, 12, q.Length - 16));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Reads_the_name(bool compressed)
    {
        var q = DnsPtr.BuildQuery(7, Address, true);
        Assert.Equal("보드.local", DnsPtr.ParseReply(Answer(7, q, "보드.local", compressed), 7, Address));
    }

    [Fact]
    public void Ignores_replies_to_something_else()
    {
        var q = DnsPtr.BuildQuery(7, Address, true);
        Assert.Null(DnsPtr.ParseReply(Answer(8, q, "x.local"), 7, Address));
        Assert.Null(DnsPtr.ParseReply(Answer(7, q, "x.local"), 7, IPAddress.Parse("192.0.2.58")));
    }

    [Fact]
    public void Malformed_replies_never_throw_or_hang()
    {
        var q = DnsPtr.BuildQuery(7, Address, true);
        var good = Answer(7, q, "board.local");
        for (var n = 0; n < good.Length; n++) Assert.Null(DnsPtr.ParseReply(good.AsSpan(0, n), 7, Address));
        var loop = (byte[])good.Clone();
        loop[12] = 0xC0; loop[13] = 12; // 자기 자신을 가리키는 포인터
        Assert.Null(DnsPtr.ParseReply(loop, 7, Address));
        var random = new Random(1);
        for (var i = 0; i < 5000; i++)
        {
            var bad = (byte[])good.Clone();
            for (var k = 0; k < 4; k++) bad[random.Next(2, bad.Length)] = (byte)random.Next(256);
            DnsPtr.ParseReply(bad, 7, Address);
            NetBios.ParseReply(bad, 7);
        }
    }

    [Fact]
    public void NetBios_takes_the_unique_workstation_name()
    {
        var b = new byte[57];
        b[1] = 7; b[2] = 0x84; b[7] = 1; b[56] = 3;
        byte[] Entry(string name, byte suffix, byte flags) => [.. Encoding.ASCII.GetBytes(name.PadRight(15)), suffix, flags, 0];
        byte[] reply = [.. b, .. Entry("WORKGROUP", 0, 0x80), .. Entry("BENCH-PC", 0x20, 4), .. Entry("BENCH-PC", 0, 4)];
        Assert.Equal("BENCH-PC", NetBios.ParseReply(reply, 7));
        Assert.Null(NetBios.ParseReply(reply, 8));
        Assert.Null(NetBios.ParseReply(reply.AsSpan(0, 60), 7));
    }

    [Theory]
    [InlineData("10.1.2.3", true)]
    [InlineData("172.16.0.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("192.168.0.1", true)]
    [InlineData("8.8.8.8", false)] // 내부 주소를 인터넷의 DNS에 묻지 않는다
    [InlineData("127.0.0.53", false)]
    public void Only_private_dns_servers_are_asked(string server, bool ok)
        => Assert.Equal(ok, HostNameResolver.IsLocalServer(IPAddress.Parse(server)));

    [Fact]
    public async Task Asks_over_udp_and_gives_up_quickly()
    {
        using var server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var port = ((IPEndPoint)server.Client.LocalEndPoint!).Port;
        var ask = HostNameResolver.AskAsync(new IPEndPoint(IPAddress.Loopback, port), DnsPtr.BuildQuery(7, Address, false),
            r => DnsPtr.ParseReply(r, 7, Address), TimeSpan.FromSeconds(5), CancellationToken.None);
        var got = await server.ReceiveAsync();
        await server.SendAsync(new byte[] { 1, 2, 3 }, got.RemoteEndPoint); // 엉뚱한 답은 건너뛴다
        await server.SendAsync(Answer(7, got.Buffer, "board.local"), got.RemoteEndPoint);
        Assert.Equal("board.local", await ask);

        Assert.Null(await HostNameResolver.AskAsync(new IPEndPoint(IPAddress.Loopback, port), [0], _ => null,
            TimeSpan.FromMilliseconds(50), CancellationToken.None));
    }
}
