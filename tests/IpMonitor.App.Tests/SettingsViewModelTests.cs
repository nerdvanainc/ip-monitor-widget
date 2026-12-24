using IpMonitor.App.ViewModels;
using IpMonitor.Core;
using IpMonitor.Core.Vendors;
using static IpMonitor.App.Tests.Harness;

namespace IpMonitor.App.Tests;

public class SettingsViewModelTests
{
    private readonly Harness h = new();
    private readonly FakeAutoStart autoStart = new();
    private Func<VendorDatabase, IProgress<double>, CancellationToken, Task<VendorUpdateResult>> update =
        (_, _, _) => Task.FromResult(new VendorUpdateResult(false, "network", null));

    private UnavailableAdapter[] unavailable = [];

    private SettingsViewModel Create(Func<string, bool>? hotkey = null)
        => new(h.Vm, () => [Lan, Wsl], () => unavailable, autoStart, hotkey, (db, p, c) => update(db, p, c));

    [Fact]
    public void Numbers_are_clamped()
    {
        using var s = Create();
        s.CommitHighlight("500");
        s.CommitThreads("1");
        Assert.Equal("120", s.HighlightText);
        Assert.Equal("16", s.ThreadsText);
        Assert.Equal(16, h.Feed.Threads);
        s.CommitThreads("abc");
        Assert.Equal("16", s.ThreadsText);
    }

    [Fact]
    public void Scan_range_applies_at_once_and_bad_input_changes_nothing()
    {
        using var s = Create();
        h.See(MacA, "192.0.2.21");
        h.See(MacB, "192.0.2.90");
        s.CommitRange(" 192.0.2.20-30 ");
        Assert.Equal("", s.RangeError);
        Assert.Equal(1, h.Feed.Rescans);
        Assert.Equal(MacA, Assert.Single(h.Vm.Connected).Mac); // 범위 밖은 숨긴다
        Assert.Equal(11, Subnet.Hosts(h.Vm.SelectTargets([Lan, Wsl]).Single(), out _).Count);

        s.CommitRange("192.0.2.30-20");
        Assert.NotEqual("", s.RangeError);
        Assert.Equal("192.0.2.30-20", s.RangeText); // 고칠 수 있게 남긴다
        Assert.Equal("192.0.2.20-30", h.Vm.Data.Settings.ScanRange);

        s.CommitRange("198.51.100.5");
        Assert.Contains("outside", s.RangeError);
        Assert.Empty(h.Vm.SelectTargets([Lan, Wsl]));

        s.CommitRange("192.0.2.20-30");
        Assert.Equal("", s.RangeError);
        foreach (var a in s.Adapters.ToList()) a.IsChecked = false; // 닿는 어댑터가 없어지면 바로 알린다
        Assert.Contains("outside", s.RangeError);

        s.CommitRange("");
        Assert.Equal("", s.RangeError);
        Assert.Equal(2, h.Vm.Connected.Count);
    }

    [Fact]
    public void Adapters_show_cidr_and_virtual_mark_and_apply_at_once()
    {
        using var s = Create();
        Assert.Equal(2, s.Adapters.Count);
        Assert.True(s.Adapters[0].IsChecked);
        Assert.Equal("192.0.2.0/24", s.Adapters[0].Detail);
        Assert.False(s.Adapters[1].IsChecked);
        Assert.Contains("virtual", s.Adapters[1].Detail);
        s.Adapters[1].IsChecked = true;
        Assert.True(h.Data.Settings.Interfaces["wsl"]);
        Assert.Equal(1, h.Feed.Rescans);
    }

    [Fact]
    public void Unavailable_adapters_are_listed_last_with_the_reason_and_keep_the_saved_choice()
    {
        h.Data.Settings.Interfaces["usb"] = true;
        unavailable = [new("vpn", "VPN", AdapterIssue.Unsupported, true), new("eth", "Ethernet", AdapterIssue.Disconnected, false),
            new("usb", "Ethernet 2", AdapterIssue.NoAddress, false)];
        using var s = Create();
        Assert.Equal(["Ethernet 2", "Ethernet", "VPN"], s.Adapters.Skip(2).Select(a => a.Name));
        Assert.Equal("No IP address assigned", s.Adapters[2].Detail);
        Assert.Equal("Not connected", s.Adapters[3].Detail);
        Assert.Contains("virtual", s.Adapters[4].Detail);
        Assert.All(s.Adapters.Skip(2), a => Assert.False(a.IsAvailable || a.IsChecked));
        Assert.True(h.Data.Settings.Interfaces["usb"]);
        Assert.False(s.HasNoAdapters);

        unavailable = []; // 연결되면 다시 읽을 때 빠진다
        s.ReloadAdapters();
        Assert.Equal(2, s.Adapters.Count);
    }

    [Fact]
    public void Auto_start_failure_keeps_the_real_state()
    {
        using var s = Create();
        autoStart.Fail = true;
        s.SetAutoStart(true);
        Assert.False(s.AutoStartEnabled);
        Assert.NotEqual("", s.AutoStartError);
    }

    [Fact]
    public void Hotkey_is_hidden_when_not_supported_and_conflicts_keep_the_old_one()
    {
        using var none = Create();
        Assert.False(none.HotkeyAvailable);
        using var s = Create(text => text == "Ctrl+Alt+Shift+I");
        Assert.True(s.HotkeyAvailable);
        s.CommitHotkey("Ctrl+Alt+Q");
        Assert.Equal("Ctrl+Alt+Shift+I", s.HotkeyText);
        Assert.NotEqual("", s.HotkeyError);
        s.CommitHotkey("nonsense");
        Assert.Equal("Ctrl+Alt+Shift+I", h.Data.Settings.Hotkey);
    }

    [Theory]
    [InlineData("network", "network error")]
    [InlineData("timeout", "too long")]
    [InlineData("rejected", "rejected")]
    [InlineData("invalid", "not valid")]
    [InlineData("save", "Could not save")]
    public async Task Vendor_update_errors_are_explained(string code, string expected)
    {
        update = (_, _, _) => Task.FromResult(new VendorUpdateResult(false, code, null));
        using var s = Create();
        await s.UpdateVendorsAsync();
        Assert.Contains(expected, s.VendorMessage);
        Assert.False(s.IsUpdating);
    }

    [Fact]
    public async Task Vendor_update_shows_progress_and_changes_the_cards_at_once()
    {
        h.See(Mac("FC:FF:FF:00:00:01"), "192.0.2.21");
        var done = new TaskCompletionSource<VendorUpdateResult>();
        update = (_, progress, _) => { progress.Report(0.5); return done.Task; };
        using var s = Create();
        var running = s.UpdateVendorsAsync();
        Assert.True(s.IsUpdating);
        Assert.Equal(50, s.VendorProgress);
        var csv = "Registry,Assignment,Organization Name,Organization Address\n";
        var database = VendorDatabase.FromIeeeCsv(new StringReader(csv + "MA-L,FCFFFF,Test Vendor,x\n"),
            new StringReader(csv), new StringReader(csv), new DateOnly(2026, 3, 1));
        done.SetResult(new VendorUpdateResult(true, null, database));
        await running;
        Assert.Contains("Test Vendor", h.Vm.Connected[0].Line2);
        Assert.Contains("2026-03-01", s.VendorInfo);
    }

    [Fact]
    public async Task Vendor_update_can_be_cancelled()
    {
        update = async (_, _, cancel) =>
        {
            var never = new TaskCompletionSource<VendorUpdateResult>();
            using var _r = cancel.Register(() => never.TrySetCanceled(cancel));
            return await never.Task;
        };
        using var s = Create();
        var running = s.UpdateVendorsAsync();
        s.CancelVendorUpdate();
        await running;
        Assert.False(s.IsUpdating);
        Assert.Contains("cancelled", s.VendorMessage);
    }

    [Fact]
    public void Saved_aliases_can_be_deleted()
    {
        h.Vm.SetAlias(MacA, "board");
        using var s = Create();
        var item = Assert.Single(s.Aliases);
        s.DeleteAlias(item);
        Assert.Empty(s.Aliases);
        Assert.Empty(h.Data.Aliases);
    }
}
