using IpMonitor.Core.Tracking;

namespace IpMonitor.Core.Tests;

public class NewDeviceFilterTests
{
    private static readonly MacAddress Board = new(0x0280E1000005);

    [Theory]
    [InlineData("", "Acme Devices", true)]
    [InlineData("  , ,", null, true)]
    [InlineData("acme", "Acme Devices", true)]
    [InlineData("other, DEVICES", "Acme Devices", true)]
    [InlineData("other", "Acme Devices", false)]
    [InlineData("acme", null, false)]
    [InlineData("02:80:E1", null, true)]
    [InlineData("02-80-e1", null, true)]
    [InlineData("02:80", null, true)]
    [InlineData("02:80:e1:00:00:05", null, true)]
    [InlineData("02:80:E2", null, false)]
    [InlineData("80:E1", null, false)]                  // MAC은 앞부분만 본다
    [InlineData("02:80:e1:00:00:05:00", null, false)]
    [InlineData("acme, 02:80:E1", "Other", true)]
    public void Any_word_may_match_the_vendor_or_the_mac_prefix(string filter, string? vendor, bool expected)
        => Assert.Equal(expected, NewDeviceFilter.Matches(filter, Board, vendor));
}
