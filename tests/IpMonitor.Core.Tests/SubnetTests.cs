using System.Net;
using static IpMonitor.Core.Tests.TestData;

namespace IpMonitor.Core.Tests;

public class SubnetTests
{
    [Fact]
    public void Hosts_of_24_excludes_network_broadcast_and_self()
    {
        var hosts = Subnet.Hosts(Target("192.0.2.10"), out var truncated);
        Assert.False(truncated);
        Assert.Equal(253, hosts.Count);
        Assert.Equal(Ip(1), hosts[0]);
        Assert.Equal(Ip(254), hosts[^1]);
        Assert.DoesNotContain(Ip(10), hosts);
    }

    [Fact]
    public void Hosts_of_22_is_not_truncated()
    {
        var hosts = Subnet.Hosts(Target("10.1.5.9", 22), out var truncated);
        Assert.False(truncated);
        Assert.Equal(1021, hosts.Count);
        Assert.Equal(IPAddress.Parse("10.1.4.1"), hosts[0]);
        Assert.Equal(IPAddress.Parse("10.1.7.254"), hosts[^1]);
    }

    [Theory]
    [InlineData(21)]
    [InlineData(16)]
    [InlineData(0)]
    public void Hosts_larger_than_22_scans_own_24_only(int prefix)
    {
        var hosts = Subnet.Hosts(Target("10.1.5.9", prefix), out var truncated);
        Assert.True(truncated);
        Assert.Equal(253, hosts.Count);
        Assert.Equal(IPAddress.Parse("10.1.5.1"), hosts[0]);
    }

    [Fact]
    public void Hosts_of_31_is_the_peer_and_32_is_empty()
    {
        Assert.Equal(new[] { Ip(5) }, Subnet.Hosts(Target("192.0.2.4", 31), out var t1));
        Assert.Empty(Subnet.Hosts(Target("192.0.2.4", 32), out var t2));
        Assert.False(t1);
        Assert.False(t2);
    }

    [Fact]
    public void Hosts_of_ipv6_is_empty()
        => Assert.Empty(Subnet.Hosts(Target("2001:db8::1", 64), out _));

    [Fact]
    public void Contains_uses_the_prefix()
    {
        var t = Target("192.0.2.10", 25);
        Assert.True(Subnet.Contains(t, Ip(100)));
        Assert.False(Subnet.Contains(t, Ip(200)));
        Assert.False(Subnet.Contains(t, IPAddress.Parse("2001:db8::1")));
    }

    [Fact]
    public void Cidr_shows_the_network_address()
    {
        Assert.Equal("192.0.2.0/24", Subnet.Cidr(Target("192.0.2.77")));
        Assert.Equal("192.0.2.64/26", Subnet.Cidr(Target("192.0.2.77", 26)));
    }
}
