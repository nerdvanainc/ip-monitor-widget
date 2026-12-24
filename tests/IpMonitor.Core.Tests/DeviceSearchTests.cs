using IpMonitor.Core.Listing;
using IpMonitor.Core.Probing;
using IpMonitor.Core.Tracking;
using static IpMonitor.Core.Tests.TestData;

namespace IpMonitor.Core.Tests;

public class DeviceSearchTests
{
    private static readonly DeviceView Device = new(new MacAddress(0x0280E11000AB), [Ip(5), Ip(77)], default, default,
        default, true, false, "board.local");

    private static bool Find(string query) => DeviceSearch.Matches(query, Device, "시험 Board", "Acme Devices", ["SSH", "Modbus"]);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("시험")]
    [InlineData("board")]
    [InlineData("2.5")]
    [InlineData(".77")]
    [InlineData("BOARD.LOCAL")]
    [InlineData("acme")]
    [InlineData("ssh modbus")]
    [InlineData("80:E1")]
    [InlineData("80-e1-10")]
    [InlineData("80e1")]
    [InlineData("00ab")]
    [InlineData("acme  시험 .5")]
    public void All_words_match_somewhere(string query) => Assert.True(Find(query));

    [Theory]
    [InlineData("telnet")]
    [InlineData("acme telnet")]
    [InlineData("10")]      // 숫자 두 자리가 MAC에 우연히 맞으면 안 된다
    [InlineData("ab")]
    [InlineData("80e")]
    [InlineData("e1:ff")]
    [InlineData("0.28")]    // IP 조각이 MAC에 맞으면 안 된다
    public void Unrelated_words_do_not_match(string query) => Assert.False(Find(query));

    [Fact]
    public void Missing_values_are_allowed()
        => Assert.True(DeviceSearch.Matches("192", Device with { HostName = null }, null, null, []));

    [Fact]
    public void Service_names_follow_the_open_ports()
        => Assert.Equal(["SSH", "TELNET", "HTTP", "Modbus", "5000"],
            DeviceSearch.ServiceNames([22, 23, 80, 502, 5000, 6000], [new PortEntry(502, "Modbus"), new PortEntry(5000, "")]));
}
