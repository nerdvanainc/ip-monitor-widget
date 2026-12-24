using System.Globalization;
using IpMonitor.Core.Listing;
using IpMonitor.Core.Text;
using static IpMonitor.Core.Tests.TestData;

namespace IpMonitor.Core.Tests;

public class ListingTests
{
    private sealed class Item(string name) { public string Name { get; } = name; }

    [Fact]
    public void Gate_stays_blocked_until_both_menu_and_edit_end()
    {
        var g = new RebuildGate();
        Assert.True(g.TryEnter());
        g.SetEditing(true);
        g.SetMenuOpen(true);
        Assert.False(g.TryEnter());
        Assert.False(g.SetEditing(false));
        Assert.True(g.SetMenuOpen(false));
        Assert.True(g.TryEnter());
    }

    [Fact]
    public void Tracker_begin_returns_previous_and_end_clears_current_only()
    {
        var t = new EditTracker<Item>();
        var a = new Item("a"); var b = new Item("b");
        Assert.Null(t.Begin(a));
        Assert.Same(a, t.Begin(b));
        Assert.False(t.End(a));
        Assert.True(t.End(b));
        Assert.Null(t.Current);
    }

    [Fact]
    public void Merge_reuses_instances()
    {
        var a = new Item("a"); var b = new Item("b");
        var c = new Item("c");
        var merged = ListMerge.Merge(new[] { a, b }, new[] { new Item("a"), c }, (x, y) => x.Name == y.Name);
        Assert.Same(a, merged[0]);
        Assert.Same(c, merged[1]);
        Assert.False(ListMerge.SameInstances(new[] { a, b }, merged));
        Assert.True(ListMerge.SameInstances(merged, merged));
    }

    private static readonly DateTimeOffset Now = new(2026, 11, 4, 10, 0, 0, TimeSpan.Zero);
    private static DateTimeOffset Parse(string s) => DateTimeOffset.Parse(s + "+00:00", CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("2026-11-04T09:59:30", "방금 전", "just now")]
    [InlineData("2026-11-04T09:48:00", "12분 전", "12 min ago")]
    [InlineData("2026-11-04T08:14:00", "오늘 08:14", "today 08:14")]
    [InlineData("2026-11-03T17:40:00", "어제 17:40", "yesterday 17:40")]
    [InlineData("2026-11-02T12:00:00", "11/02", "11/02")]
    public void TimeLabel_formats(string time, string ko, string en)
    {
        Assert.Equal(ko, TimeLabel.Format(Parse(time), Now, "ko"));
        Assert.Equal(en, TimeLabel.Format(Parse(time), Now, "en"));
    }

    [Fact]
    public void TimeLabel_handles_null_future_and_offsets()
    {
        Assert.Equal("no time", TimeLabel.Format(null, Now, "en"));
        Assert.Equal("방금 전", TimeLabel.Format(Now.AddMinutes(5), Now, "ko"));
        var now = new DateTimeOffset(2026, 11, 4, 10, 0, 0, TimeSpan.FromHours(9));
        Assert.Equal("오늘 08:00", TimeLabel.Format(new DateTimeOffset(2026, 11, 3, 23, 0, 0, TimeSpan.Zero), now, "ko"));
    }

    [Fact]
    public void Strings_have_both_languages_and_resolve()
    {
        Assert.NotEmpty(Strings.Keys);
        foreach (var key in Strings.Keys)
        {
            Assert.False(string.IsNullOrWhiteSpace(Strings.Get(key, "ko")), key);
            Assert.False(string.IsNullOrWhiteSpace(Strings.Get(key, "en")), key);
        }
        Assert.Equal("ko", Strings.ResolveLanguage("auto", new CultureInfo("ko-KR")));
        Assert.Equal("en", Strings.ResolveLanguage("auto", new CultureInfo("ja-JP")));
        Assert.Equal("en", Strings.ResolveLanguage("en", new CultureInfo("ko-KR")));
    }

    [Theory]
    [InlineData("a\r\nb\nc\rd", "a b c d")]
    [InlineData("  x\n", "x")]
    [InlineData(null, "")]
    public void Alias_is_flattened(string? input, string expected)
        => Assert.Equal(expected, AliasText.Normalize(input));

    [Fact]
    public void Alias_is_limited_to_500()
        => Assert.Equal(500, AliasText.Normalize(new string('x', 800)).Length);

    [Fact]
    public void Selection_defaults_to_non_virtual_and_honors_choices()
    {
        var real = Target();
        var vm = Target("198.51.100.1", id: "vm", isVirtual: true);
        var direct = Target("203.0.113.1", id: "direct", gateway: false);
        Assert.Equal(new[] { real, direct }, TargetSelection.Apply([real, vm, direct], new Dictionary<string, bool>()));
        Assert.Equal(new[] { vm, direct }, TargetSelection.Apply([real, vm, direct],
            new Dictionary<string, bool> { ["eth0"] = false, ["vm"] = true }));
    }

    [Fact]
    public void Selection_keeps_the_gateway_adapter_of_an_overlapping_subnet()
    {
        var wired = Target("192.0.2.2", id: "a", gateway: false);
        var wifi = Target("192.0.2.3", id: "b", gateway: true);
        var none = new Dictionary<string, bool>();
        Assert.Equal(new[] { wifi }, TargetSelection.Apply([wired, wifi], none));
        Assert.Equal(new[] { wifi }, TargetSelection.Apply([wifi, wired], none));
        Assert.Equal(new[] { wired }, TargetSelection.Apply([wired, wifi], new Dictionary<string, bool> { ["b"] = false }));
    }
}
