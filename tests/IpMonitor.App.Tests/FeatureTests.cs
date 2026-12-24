using System.Text;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using IpMonitor.App.ViewModels;
using IpMonitor.App.Views;
using IpMonitor.Core;
using IpMonitor.Core.Scanning;
using IpMonitor.Core.Storage;
using IpMonitor.Core.Vendors;
using static IpMonitor.App.Tests.Harness;

namespace IpMonitor.App.Tests;

public class FeatureTests
{
    private static readonly MacAddress Random = Mac("02:00:00:00:00:09");

    private static List<DeviceNotice> Watch(Harness h)
    {
        var notices = new List<DeviceNotice>();
        h.Vm.DeviceNotified += notices.Add;
        return notices;
    }

    // ---- 새 장치 알림 ----

    [Fact]
    public void New_device_notice_is_off_by_default_and_fires_once()
    {
        var h = new Harness();
        var notices = Watch(h);
        h.See(MacA, "192.0.2.21");
        Assert.Empty(notices);

        h.Vm.SetNotifyNew(true);
        h.See(MacB, "192.0.2.22");
        var n = Assert.Single(notices);
        Assert.Contains("New device", n.Text);
        Assert.Equal("192.0.2.22", n.CopyIp);
        h.Sweep(4); // 끊겼다가 돌아오면 이미 아는 장치다
        h.See(MacB, "192.0.2.22");
        Assert.Single(notices);
    }

    [Fact]
    public void First_run_devices_and_filtered_vendors_are_not_reported()
    {
        var data = new AppData();
        data.Settings.NotifyNew = true;
        data.Settings.NotifyNewFilter = "espressif, random";
        var h = new Harness(data, firstRun: true);
        var notices = Watch(h);
        h.See(MacA, "192.0.2.21");
        h.Sweep();
        Assert.Empty(notices);
        h.See(MacB, "192.0.2.22"); // Raspberry Pi
        Assert.Empty(notices);
        h.See(Random, "192.0.2.23");
        h.See(Mac("7C:DF:A1:00:00:07"), "192.0.2.24"); // Espressif
        Assert.Equal(2, notices.Count);
    }

    [Fact]
    public void Device_with_its_own_notice_is_reported_only_once()
    {
        var data = new AppData();
        data.Settings.NotifyNew = true;
        data.Notify.Add(MacA.ToString());
        var h = new Harness(data);
        var notices = Watch(h);
        h.See(MacA, "192.0.2.21");
        Assert.Single(notices);
    }

    [Fact]
    public async Task Clicking_a_connect_notice_copies_its_ip()
    {
        var h = new Harness();
        var copied = new List<string>();
        h.Vm.SetClipboard = t => { copied.Add(t); return Task.CompletedTask; };
        h.Vm.SetNotifyNew(true);
        var notices = Watch(h);
        h.See(MacA, "192.0.2.21");
        await h.Vm.CopyNoticeAsync(notices[0]);
        await h.Vm.CopyNoticeAsync(notices[0] with { CopyIp = "" });
        Assert.Equal(["192.0.2.21"], copied);
    }

    // ---- IP 충돌 ----

    [Fact]
    public void Conflict_marks_both_cards_and_is_reported_once()
    {
        var h = new Harness();
        var notices = Watch(h);
        for (var i = 0; i < 20; i++)
        {
            h.See(i % 2 == 0 ? MacA : MacB, "192.0.2.50");
            h.Advance(2);
        }
        var n = Assert.Single(notices);
        Assert.True(n.Warning);
        Assert.Contains("192.0.2.50", n.Name);
        Assert.Equal(2, h.Vm.Connected.Count);
        Assert.All(h.Vm.Connected, r => Assert.True(r.HasConflict));
        Assert.Contains(MacB.ToString(), h.Vm.Connected.Single(r => r.Mac == MacA).ConflictTip);

        for (var i = 0; i < 70; i++) { h.See(MacA, "192.0.2.50"); h.Advance(2); }
        Assert.All(h.Vm.Connected, r => Assert.False(r.HasConflict));
    }

    [Fact]
    public void Conflict_notice_can_be_turned_off()
    {
        var h = new Harness();
        h.Vm.SetNotifyConflict(false);
        var notices = Watch(h);
        for (var i = 0; i < 10; i++) h.See(i % 2 == 0 ? MacA : MacB, "192.0.2.50");
        Assert.Empty(notices);
        Assert.All(h.Vm.Connected, r => Assert.True(r.HasConflict));
    }

    // ---- SSH, TELNET ----

    [Fact]
    public async Task Ssh_asks_the_user_name_once_per_device()
    {
        var h = new Harness();
        h.See(MacA, "192.0.2.21");
        var row = h.Vm.Connected[0];
        var terminal = new FakeTerminal();
        h.Vm.Terminal = terminal;
        var asked = 0;
        string? answer = null;
        h.Vm.AskSshUser = (_, _) => { asked++; return Task.FromResult(answer); };

        await h.Vm.OpenSshAsync(row); // 취소하면 접속하지도 기억하지도 않는다
        Assert.Empty(terminal.Opened);
        Assert.Empty(h.Data.SshUsers);

        answer = "root";
        h.Vm.SetTexts("", "putty {user}@{ip}", "");
        await h.Vm.OpenSshAsync(row);
        await h.Vm.OpenSshAsync(row);
        Assert.Equal(2, asked);
        Assert.Equal(["ssh root@192.0.2.21 putty {user}@{ip}", "ssh root@192.0.2.21 putty {user}@{ip}"], terminal.Opened);

        answer = "-oProxyCommand=x";
        Assert.False(await h.Vm.ChangeSshUserAsync(row));
        Assert.Equal("root", h.Data.SshUsers[MacA.ToString()]);
    }

    [Fact]
    public void Failed_terminal_is_shown_in_the_status_line()
    {
        var h = new Harness();
        h.See(MacA, "192.0.2.21");
        h.Vm.Terminal = new FakeTerminal { Fail = true };
        h.Vm.OpenTelnet(h.Vm.Connected[0]);
        Assert.Contains("terminal", h.Vm.StatusText);
    }

    // ---- 포트 ----

    [Fact]
    public void Extra_ports_are_labelled_and_rechecked_at_once()
    {
        var services = new FakeServices([22, 502, 5000]);
        var h = new Harness(services: services);
        h.See(MacA, "192.0.2.21");
        var row = h.Vm.Connected[0];
        Assert.True(row.HasSsh);
        Assert.False(row.HasExtraPorts);
        var before = services.Asked;

        Assert.False(h.Vm.SetExtraPorts("70000"));
        Assert.True(h.Vm.SetExtraPorts("502 Modbus, 5000"));
        h.See(MacA, "192.0.2.21");
        Assert.Equal(before + 1, services.Asked);
        Assert.Equal(["Modbus", "5000"], row.ExtraPorts.Select(p => p.Label));
        Assert.Contains("502", row.ExtraPorts[0].Tip);
        h.Vm.SetExtraPorts("");
        Assert.False(row.HasExtraPorts);
    }

    // ---- 검색 ----

    [Fact]
    public void Search_filters_both_lists_and_shows_the_count()
    {
        var h = new Harness();
        h.See(MacA, "192.0.2.21");
        h.See(MacB, "192.0.2.22");
        h.Vm.SetAlias(MacB, "Build server");
        h.Vm.IsSearching = true;
        h.Vm.SearchText = "build";
        Assert.Equal(MacB, Assert.Single(h.Vm.Connected).Mac);
        Assert.Contains("1/2", h.Vm.OnlineText);
        h.Vm.SearchText = "espressif 2.21";
        Assert.Equal(MacA, Assert.Single(h.Vm.Connected).Mac);
        h.Vm.SearchText = "nothing";
        Assert.True(h.Vm.IsEmpty);
        Assert.Contains("No matching", h.Vm.EmptyText);
        h.Vm.IsSearching = false;
        Assert.Equal("", h.Vm.SearchText);
        Assert.Equal(2, h.Vm.Connected.Count);
        Assert.DoesNotContain("/", h.Vm.OnlineText);
    }

    // ---- 이력 ----

    [AvaloniaFact]
    public void History_window_lists_events_of_one_device()
    {
        var h = new Harness();
        var window = new HistoryWindow(h.Vm);
        window.Load(MacA);
        window.Show();
        Assert.Empty(window.Lines);
        h.See(MacA, "192.0.2.21");
        h.See(MacB, "192.0.2.22");
        h.Advance(3600);
        h.Sweep(4); // 첫 바퀴는 응답한 바퀴다
        h.See(MacA, "192.0.2.30");
        Assert.Equal(3, window.Lines.Count);
        Assert.Contains("Connected", window.Lines[0]);
        Assert.Contains("192.0.2.30", window.Lines[0]);
        Assert.Contains("connected for 1 h 0 min", window.Lines[1]);
        Assert.Contains("1 in the last 24 hours", window.Summary);
        window.Close();
    }

    // ---- 별명 파일 ----

    private static SettingsViewModel Settings(Harness h) => new(h.Vm, () => [Lan], () => [], new FakeAutoStart(), null,
        (_, _, _) => Task.FromResult(new VendorUpdateResult(false, "network", null)));

    [Fact]
    public async Task Aliases_survive_export_and_import()
    {
        var h = new Harness();
        h.Vm.SetAlias(MacA, "모터, 보드");
        h.Data.SshUsers[MacA.ToString()] = "root";
        using var s = Settings(h);
        var bytes = s.ExportAliases();

        var other = new Harness();
        other.Vm.SetAlias(MacB, "mine");
        using var t = Settings(other);
        await t.ImportAliasesAsync(bytes, _ => throw new InvalidOperationException("no conflict expected"));
        Assert.Equal("모터, 보드", other.Data.Aliases[MacA.ToString()]);
        Assert.Equal("mine", other.Data.Aliases[MacB.ToString()]);
        Assert.Equal("root", other.Data.SshUsers[MacA.ToString()]);
        Assert.Contains("1 added", t.AliasMessage);
        await other.Vm.PendingSave;
        Assert.Equal("모터, 보드", other.Saved[^1].Aliases[MacA.ToString()]);
    }

    [Fact]
    public async Task Import_asks_before_replacing_and_rejects_other_files()
    {
        var h = new Harness();
        h.Vm.SetAlias(MacA, "mine");
        using var s = Settings(h);
        var file = Encoding.UTF8.GetBytes($"mac,alias\n{MacA},theirs\n");
        await s.ImportAliasesAsync(file, n => { Assert.Equal(1, n); return Task.FromResult<bool?>(null); });
        Assert.Equal("mine", h.Data.Aliases[MacA.ToString()]);
        await s.ImportAliasesAsync(file, _ => Task.FromResult<bool?>(false));
        Assert.Equal("mine", h.Data.Aliases[MacA.ToString()]);
        await s.ImportAliasesAsync(file, _ => Task.FromResult<bool?>(true));
        Assert.Equal("theirs", h.Data.Aliases[MacA.ToString()]);

        await s.ImportAliasesAsync(Encoding.UTF8.GetBytes("hello"), _ => Task.FromResult<bool?>(true));
        Assert.Contains("Nothing was changed", s.AliasMessage);
        await s.ImportAliasesAsync(null, _ => Task.FromResult<bool?>(true));
        Assert.Equal("theirs", h.Data.Aliases[MacA.ToString()]);
    }

    [Fact]
    public async Task Korean_excel_file_is_read()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        var h = new Harness();
        using var s = Settings(h);
        await s.ImportAliasesAsync(Encoding.GetEncoding(949).GetBytes($"mac,alias,ssh_user\r\n{MacA},센서 보드,\r\n"), _ => Task.FromResult<bool?>(true));
        Assert.Equal("센서 보드", h.Data.Aliases[MacA.ToString()]);
    }

    [AvaloniaFact]
    public void Settings_window_applies_the_new_fields()
    {
        var h = new Harness();
        using var s = Settings(h);
        var window = new SettingsWindow(s);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.FindControl<TextBox>("PortsBox")!.Text = "502 Modbus";
        window.FindControl<TextBox>("SshBox")!.Text = " putty {user}@{ip} ";
        window.FindControl<TextBox>("FilterBox")!.Text = "Espressif";
        window.Close();
        Assert.Equal("502 Modbus", h.Data.Settings.ExtraPorts);
        Assert.Equal("putty {user}@{ip}", h.Data.Settings.SshCommand);
        Assert.Equal("Espressif", h.Data.Settings.NotifyNewFilter);
    }
}
