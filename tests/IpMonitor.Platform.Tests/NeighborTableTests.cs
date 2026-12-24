using System.Net;
using IpMonitor.Platform.Arp;

namespace IpMonitor.Platform.Tests;

public class NeighborTableTests
{
    private const string Proc =
        "IP address       HW type     Flags       HW address            Mask     Device\n" +
        "192.0.2.1        0x1         0x2         02:00:00:00:00:01     *        eth0\n" +
        "192.0.2.2        0x1         0x0         00:00:00:00:00:00     *        eth0\n" +
        "192.0.2.3        0x1         0x6         02:00:00:00:00:03     *        wlan0\n" +
        "192.0.2.4        0x1         0x0         02:00:00:00:00:04     *        eth0\n" +
        "garbage line\n" +
        "192.0.2.5        0x1         0x2         00:00:00:00:00:00     *        eth0\n";

    [Fact]
    public void Proc_keeps_only_completed_entries()
    {
        var entries = NeighborTableParser.ParseProcNetArp(Proc);
        Assert.Equal(2, entries.Count);
        Assert.Equal(IPAddress.Parse("192.0.2.1"), entries[0].Address);
        Assert.Equal("02:00:00:00:00:01", entries[0].Mac.ToString());
        Assert.Equal("eth0", entries[0].Device);
        Assert.Equal("wlan0", entries[1].Device);
    }

    [Fact]
    public void ArpAn_reads_short_octets_and_skips_incomplete_and_broadcast()
    {
        const string text =
            "? (192.0.2.1) at 2:0:0:a:b:c on en0 ifscope [ethernet]\n" +
            "? (192.0.2.7) at (incomplete) on en0 ifscope [ethernet]\n" +
            "? (192.0.2.255) at ff:ff:ff:ff:ff:ff on en0 ifscope [ethernet]\n" +
            "? (224.0.0.251) at 1:0:5e:0:0:fb on en0 ifscope permanent [ethernet]\r\n" +
            "? (192.0.2.9) at 02:00:00:00:00:09 on en5 ifscope permanent [ethernet]\n" +
            "nonsense\n";
        var entries = NeighborTableParser.ParseArpAn(text);
        Assert.Equal(2, entries.Count);
        Assert.Equal("02:00:00:0A:0B:0C", entries[0].Mac.ToString());
        Assert.Equal("en0", entries[0].Device);
        Assert.Equal("en5", entries[1].Device);
    }

    [Fact]
    public void Empty_text_gives_empty_list()
    {
        Assert.Empty(NeighborTableParser.ParseProcNetArp(""));
        Assert.Empty(NeighborTableParser.ParseArpAn(""));
    }
}
