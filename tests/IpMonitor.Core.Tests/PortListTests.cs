using IpMonitor.Core.Probing;

namespace IpMonitor.Core.Tests;

public class PortListTests
{
    [Fact]
    public void Ports_with_optional_names_are_read_in_order()
    {
        Assert.True(PortList.TryParse(" 502 Modbus, 1883\tMQTT ,5000, ", out var ports));
        Assert.Equal([new PortEntry(502, "Modbus"), new PortEntry(1883, "MQTT"), new PortEntry(5000, "")], ports);
        Assert.Equal(["Modbus", "MQTT", "5000"], ports.Select(p => p.Label));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" , ")]
    public void Empty_text_means_no_ports(string? text)
    {
        Assert.True(PortList.TryParse(text, out var ports));
        Assert.Empty(ports);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("65536")]
    [InlineData("-1")]
    [InlineData("abc")]
    [InlineData("502Modbus")]
    [InlineData("22")]
    [InlineData("23 x")]
    [InlineData("80")]
    [InlineData("502, 502 again")]
    [InlineData("502 abcdefghijklm")]
    [InlineData("1,2,3,4,5,6,7,8,9")]
    public void Invalid_lists_are_rejected(string text)
    {
        Assert.False(PortList.TryParse(text, out var ports));
        Assert.Empty(ports);
    }

    [Fact]
    public void Limits_are_inclusive()
        => Assert.True(PortList.TryParse("1,2,3,4,5,6,7,65535 abcdefghijkl", out _));
}
