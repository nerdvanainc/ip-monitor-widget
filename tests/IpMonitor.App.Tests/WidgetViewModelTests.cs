using System.Net;
using IpMonitor.Core;
using IpMonitor.Core.Scanning;
using IpMonitor.Core.Storage;
using static IpMonitor.App.Tests.Harness;

namespace IpMonitor.App.Tests;

public class WidgetViewModelTests
{
    [Fact]
    public void Responses_are_coalesced_before_the_list_changes()
    {
        var h = new Harness();
        h.Feed.See(MacA, "192.0.2.21", h.Now);
        h.Feed.See(MacB, "192.0.2.22", h.Now);
        Assert.Empty(h.Vm.Connected);
        h.Advance(0.11);
        Assert.Equal(2, h.Vm.Connected.Count);
        Assert.Equal("2 online", h.Vm.OnlineText);
    }

    [Fact]
    public void New_device_is_on_top_highlighted_and_expires()
    {
        var h = new Harness();
        h.See(MacA, "192.0.2.21");
        h.Advance(600);
        h.See(MacB, "192.0.2.22");
        Assert.Equal(MacB, h.Vm.Connected[0].Mac);
        Assert.True(h.Vm.Connected[0].IsHighlighted);
        Assert.False(h.Vm.Connected[1].IsHighlighted);
        h.Advance(7 * 60); // 1분 타이머가 하이라이트를 끈다
        Assert.False(h.Vm.Connected[0].IsHighlighted);
        Assert.EndsWith("min ago", h.Vm.Connected[0].Line2);
    }

    [Fact]
    public void Baseline_devices_are_not_highlighted()
    {
        var h = new Harness(firstRun: true);
        h.See(MacA, "192.0.2.21");
        Assert.False(h.Vm.Connected[0].IsHighlighted);
    }

    [Fact]
    public void Unchanged_rows_keep_their_objects_when_another_device_appears()
    {
        var h = new Harness();
        h.See(MacA, "192.0.2.21");
        var row = h.Vm.Connected[0];
        h.Advance(1);
        h.See(MacB, "192.0.2.22");
        Assert.Same(row, h.Vm.Connected[1]);
    }

    [Fact]
    public void Card_texts_show_mac_vendor_and_time()
    {
        var h = new Harness();
        h.See(MacA, "192.0.2.21");
        Assert.Equal("192.0.2.21", h.Vm.Connected[0].IpText);
        Assert.Equal("7C:DF:A1:00:00:01 · Espressif Inc. · just now", h.Vm.Connected[0].Line2);
    }

    [Fact]
    public async Task Host_name_is_looked_up_shown_saved_and_copied()
    {
        var h = new Harness(hostNames: new FakeHostNames("board.local"));
        h.See(MacA, "192.0.2.21");
        h.Advance(2);
        var row = h.Vm.Connected[0];
        Assert.Equal("board.local", row.HostName);
        Assert.True(row.HasHostName);
        await h.Vm.PendingSave;
        Assert.Equal("board.local", h.Saved[^1].Devices.Single().HostName);
        string? copied = null;
        h.Vm.SetClipboard = t => { copied = t; return Task.CompletedTask; };
        await h.Vm.CopyHostNameAsync(row);
        Assert.Equal("board.local", copied);
    }

    [Fact]
    public void Open_services_are_shown_and_can_be_rechecked_or_turned_off()
    {
        var probe = new FakeServices(DeviceServices.Ssh | DeviceServices.Http);
        var h = new Harness(services: probe);
        h.See(MacA, "192.0.2.21");
        h.Advance(1);
        var row = h.Vm.Connected[0];
        Assert.True(row.HasSsh && row.HasHttp);
        Assert.False(row.HasTelnet);
        h.Vm.Recheck(row);
        Assert.Equal(2, probe.Asked);

        h.Vm.SetCheckServices(false);
        Assert.False(row.HasSsh || row.HasHttp);
        h.Vm.Recheck(row);
        h.Advance(3600);
        h.See(MacA, "192.0.2.21");
        Assert.Equal(2, probe.Asked);
    }

    [Fact]
    public void Locally_administered_mac_is_called_random_and_unknown_vendor_is_omitted()
    {
        var h = new Harness(language: "ko");
        h.See(Mac("02:00:00:00:00:01"), "192.0.2.31");
        Assert.Contains("랜덤 MAC", h.Vm.Connected[0].Line2);
        h.Advance(1);
        h.See(Mac("FC:FF:FF:00:00:01"), "192.0.2.32");
        Assert.Equal("FC:FF:FF:00:00:01 · 방금 전", h.Vm.Connected[0].Line2);
    }

    [Fact]
    public void Extra_addresses_are_shown_as_a_count()
    {
        var h = new Harness();
        h.See(MacA, "192.0.2.21");
        h.See(MacA, "192.0.2.22");
        var row = h.Vm.Connected[0];
        Assert.Equal("192.0.2.22", row.IpText);
        Assert.Equal("+1", row.MoreText);
        Assert.Equal("192.0.2.21", row.MoreTip);
    }

    [Fact]
    public void Device_without_address_shows_a_dash_and_disables_ip_actions()
    {
        var h = new Harness();
        h.See(MacA, "192.0.2.21");
        h.See(MacB, "192.0.2.21"); // 같은 IP를 다른 장치가 가져간다
        var row = Assert.Single(h.Vm.Disconnected);
        Assert.Equal("—", row.IpText);
        Assert.False(row.HasIp);
    }

    [Fact]
    public void Alias_edit_is_not_disturbed_by_refresh_and_saves_on_commit()
    {
        var h = new Harness();
        h.See(MacA, "192.0.2.21");
        var row = h.Vm.Connected[0];
        h.Vm.BeginEdit(row);
        row.EditText = "motor board";
        h.Advance(1);
        h.See(MacB, "192.0.2.22");
        Assert.Single(h.Vm.Connected);
        Assert.True(row.IsEditing);
        h.Vm.CommitEdit(row);
        Assert.Equal(2, h.Vm.Connected.Count);
        Assert.Equal("motor board", h.Vm.Connected[1].Alias);
        Assert.Equal("motor board", h.Data.Aliases[MacA.ToString()]);
    }

    [Fact]
    public void Cancel_keeps_the_old_alias()
    {
        var h = new Harness();
        h.See(MacA, "192.0.2.21");
        var row = h.Vm.Connected[0];
        h.Vm.SetAlias(MacA, "old");
        h.Vm.BeginEdit(row);
        row.EditText = "new";
        h.Vm.CancelEdit(row);
        Assert.Equal("old", row.Alias);
        Assert.Equal("old", h.Data.Aliases[MacA.ToString()]);
    }

    [Fact]
    public void Open_menu_defers_the_refresh()
    {
        var h = new Harness();
        h.See(MacA, "192.0.2.21");
        h.Vm.SetMenuOpen(true);
        h.See(MacB, "192.0.2.22");
        Assert.Single(h.Vm.Connected);
        h.Vm.SetMenuOpen(false);
        Assert.Equal(2, h.Vm.Connected.Count);
    }

    [Fact]
    public async Task Copy_gives_feedback_for_a_short_time()
    {
        var h = new Harness();
        var copied = "";
        h.Vm.SetClipboard = text => { copied = text; return Task.CompletedTask; };
        h.See(MacA, "192.0.2.21");
        var row = h.Vm.Connected[0];
        await h.Vm.CopyIpAsync(row);
        Assert.Equal("192.0.2.21", copied);
        Assert.True(row.IsCopied);
        h.Advance(2);
        Assert.False(row.IsCopied);
        await h.Vm.CopyMacAsync(row);
        Assert.Equal(MacA.ToString(), copied);
    }

    [Fact]
    public async Task Browser_opens_the_primary_address()
    {
        var h = new Harness();
        Uri? opened = null;
        h.Vm.OpenUri = u => { opened = u; return Task.FromResult(true); };
        h.See(MacA, "192.0.2.21");
        await h.Vm.OpenBrowserAsync(h.Vm.Connected[0]);
        Assert.Equal(new Uri("http://192.0.2.21/"), opened);
    }

    [Fact]
    public void Forget_removes_only_offline_devices()
    {
        var h = new Harness();
        h.See(MacA, "192.0.2.21");
        h.Vm.Forget(h.Vm.Connected[0]);
        Assert.Single(h.Vm.Connected);
        h.Sweep(4);
        h.Vm.Forget(Assert.Single(h.Vm.Disconnected));
        Assert.Empty(h.Vm.Disconnected);
        Assert.Empty(h.Tracker.Export());
    }

    [Fact]
    public void Status_text_reports_problems_and_keeps_the_list()
    {
        var h = new Harness();
        h.See(MacA, "192.0.2.21");
        h.Feed.Status(new ScanStatus(ScanState.Error, [Lan], false, null, "boom"));
        h.Advance(0.2);
        Assert.Contains("scan failed", h.Vm.StatusText);
        // 다음 바퀴가 시작됐다고 오류 표시가 깜박이지 않는다
        h.Feed.Status(new ScanStatus(ScanState.Scanning, [Lan], true, null, null));
        h.Advance(0.2);
        Assert.Contains("scan failed", h.Vm.StatusText);
        Assert.Contains("/24", h.Vm.StatusText);
        Assert.Equal("192.0.2.0/24", h.Vm.SubnetText);
        h.Feed.Status(new ScanStatus(ScanState.NoNetwork, [], false, null, null));
        h.Advance(0.2);
        Assert.Equal("no network", h.Vm.StatusText);
        Assert.Single(h.Vm.Connected);
    }

    [Fact]
    public void Language_change_updates_cards_and_header()
    {
        var h = new Harness();
        h.See(MacA, "192.0.2.21");
        h.Vm.SetLanguageSetting("ko");
        Assert.Equal("연결 1", h.Vm.OnlineText);
        Assert.EndsWith("방금 전", h.Vm.Connected[0].Line2);
        Assert.Equal("IP 복사", h.Vm.Connected[0].Texts.CopyIp);
    }

    [Fact]
    public void Target_selection_follows_the_settings()
    {
        var h = new Harness();
        Assert.Equal([Lan], h.Vm.SelectTargets([Lan, Wsl]));
        h.Vm.SetInterface("wsl", true);
        h.Vm.SetInterface("eth0", false);
        Assert.Equal([Wsl], h.Vm.SelectTargets([Lan, Wsl]));
        Assert.Equal(2, h.Feed.Rescans);
    }
}
