using System.Net;
using IpMonitor.Core.Listing;
using IpMonitor.Core.Tracking;
using static IpMonitor.Core.Tests.TestData;

namespace IpMonitor.Core.Tests;

public class ScanRangesTests
{
    private static ScanRanges Parse(string text)
    {
        Assert.True(ScanRanges.TryParse(text, out var r));
        return r!;
    }

    private static string[] Hosts(string ranges, ScanTarget target)
        => Subnet.Hosts(target with { Ranges = Parse(ranges) }, out _).Select(a => a.ToString()).ToArray();

    [Theory]
    [InlineData("192.0.2.20", "192.0.2.20")]
    [InlineData("192.0.2.20-22", "192.0.2.20,192.0.2.21,192.0.2.22")]
    [InlineData("192.0.2.20 - 192.0.2.21", "192.0.2.20,192.0.2.21")]
    [InlineData("192.0.2.40/30", "192.0.2.40,192.0.2.41,192.0.2.42,192.0.2.43")]
    [InlineData("192.0.2.22, 192.0.2.20-21; 192.0.2.21", "192.0.2.20,192.0.2.21,192.0.2.22")] // 겹쳐도 한 번만
    [InlineData("192.0.2.254-198.51.100.3", "192.0.2.254", false)]
    [InlineData("192.0.2.0-2", "192.0.2.2")] // 네트워크 주소와 내 PC(.1)는 빠진다
    public void Supported_forms(string text, string expected, bool valid = true)
    {
        if (!valid)
        {
            Assert.False(ScanRanges.TryParse(text, out _)); // 너무 넓다
            return;
        }
        Assert.Equal(expected.Split(','), Hosts(text, Target()));
    }

    [Theory]
    [InlineData("192.0.2")]
    [InlineData("192.0.2.300")]
    [InlineData("192.0.2.50-10")]
    [InlineData("192.0.2.1/33")]
    [InlineData("192.0.2.1-")]
    [InlineData("board")]
    [InlineData("2001:db8::1")]
    [InlineData("10.0.0.0/19")] // 8192개. 한 바퀴가 몇 분씩 걸린다
    public void Rejected(string text) => Assert.False(ScanRanges.TryParse(text, out _));

    [Theory]
    [InlineData("")]
    [InlineData("  , ")]
    public void Empty_means_no_limit(string text)
    {
        Assert.True(ScanRanges.TryParse(text, out var r));
        Assert.Null(r);
    }

    [Fact]
    public void Large_subnets_can_be_scanned_beyond_the_default_24()
    {
        var t = Target("10.1.5.9", 16) with { Ranges = Parse("10.1.200.1-3") };
        Assert.Equal(3, Subnet.Hosts(t, out var truncated).Count);
        Assert.False(truncated);
        Assert.True(Subnet.IsSwept(t, IPAddress.Parse("10.1.200.2")));
        Assert.False(Subnet.IsSwept(t, IPAddress.Parse("10.1.5.20")));
    }

    [Fact]
    public void Selection_keeps_only_adapters_that_can_reach_the_range()
    {
        var lan = Target();
        var other = Target("198.51.100.1", id: "eth1");
        var none = new Dictionary<string, bool>();
        Assert.Equal("eth0", Assert.Single(TargetSelection.Apply([lan, other], none, Parse("192.0.2.5"))).InterfaceId);
        Assert.Empty(TargetSelection.Apply([lan, other], none, Parse("203.0.113.5")));
    }

    [Fact]
    public void Two_adapters_on_one_large_subnet_scan_the_range_once()
    {
        var wired = Target("10.1.5.9", 16);
        var wifi = Target("10.1.77.9", 16, id: "wlan0");
        var none = new Dictionary<string, bool>();
        Assert.Equal(2, TargetSelection.Apply([wired, wifi], none).Count);
        Assert.Single(TargetSelection.Apply([wired, wifi], none, Parse("10.1.200.1-3")));
    }

    [Fact]
    public void Addresses_outside_the_range_are_not_counted_as_missed()
    {
        var t = new DeviceTracker([], false);
        var now = DateTimeOffset.UnixEpoch;
        t.Observe(Mac(1), Ip(5), now);
        t.Observe(Mac(2), Ip(50), now);
        ScanTarget[] swept = [Target() with { Ranges = Parse("192.0.2.1-10") }];
        for (var i = 0; i < 5; i++) t.CompleteSweep(swept, now);
        Assert.False(t.Snapshot().Single(d => d.Mac == Mac(1)).IsOnline);
        Assert.True(t.Snapshot().Single(d => d.Mac == Mac(2)).IsOnline);
    }

    [Fact]
    public void Reachability_needs_every_part_inside_a_subnet()
    {
        Assert.True(Parse("192.0.2.5, 192.0.2.10-20").IsWithin([Target()]));
        Assert.False(Parse("192.0.2.5, 198.51.100.7").IsWithin([Target()]));
    }
}
