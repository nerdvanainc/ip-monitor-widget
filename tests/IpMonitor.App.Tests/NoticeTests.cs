using Avalonia.Headless.XUnit;
using IpMonitor.App.ViewModels;
using IpMonitor.App.Views;
using IpMonitor.Core.Storage;
using static IpMonitor.App.Tests.Harness;

namespace IpMonitor.App.Tests;

public class NoticeTests
{
    private static (Harness H, List<DeviceNotice> Notices) Create(AppData? data = null)
    {
        var h = new Harness(data);
        var notices = new List<DeviceNotice>();
        h.Vm.DeviceNotified += notices.Add;
        return (h, notices);
    }

    [Fact]
    public void Off_by_default()
    {
        var (h, notices) = Create();
        h.See(MacA, "192.0.2.21");
        h.Sweep(4);
        h.See(MacA, "192.0.2.21");
        Assert.False(h.Vm.Connected.Single().IsNotifying);
        Assert.Empty(notices);
    }

    [Fact]
    public void Only_the_chosen_device_is_reported()
    {
        var (h, notices) = Create();
        h.See(MacA, "192.0.2.21");
        h.See(MacB, "192.0.2.22");
        h.Vm.SetAlias(MacA, "Board");
        h.Vm.ToggleNotify(h.Vm.Connected.Single(r => r.Mac == MacA));
        Assert.Empty(notices); // 켜는 순간에는 알리지 않는다

        h.Sweep(4);
        var off = Assert.Single(notices);
        Assert.False(off.Connected);
        Assert.Equal(("Board", "Disconnected · 192.0.2.21"), (off.Name, off.Text));

        h.See(MacA, "192.0.2.21"); // 2분이 안 되어 NEW는 아니지만, 끊김을 알렸으니 접속도 알린다
        h.See(MacB, "192.0.2.22");
        Assert.Equal(2, notices.Count);
        Assert.True(notices[1].Connected);

        h.See(MacA, "192.0.2.77"); // IP가 바뀌었다
        Assert.Equal("Connected · 192.0.2.77", notices[2].Text);
        h.See(MacA, "192.0.2.77");
        Assert.Equal(3, notices.Count);
    }

    [Fact]
    public async Task Choice_is_saved_and_can_be_turned_off()
    {
        var (h, notices) = Create();
        h.See(MacA, "192.0.2.21");
        var row = h.Vm.Connected.Single();
        h.Vm.ToggleNotify(row);
        await h.Vm.PendingSave;
        Assert.Equal([MacA.ToString()], h.Saved[^1].Notify);
        var on = row.NotifyMenuText;
        h.Vm.ToggleNotify(row);
        Assert.NotEqual(on, row.NotifyMenuText);
        h.Sweep(4);
        Assert.Empty(notices);
        await h.Vm.PendingSave;
        Assert.Empty(h.Saved[^1].Notify);
    }

    [Fact]
    public void Starting_the_widget_does_not_report_devices_that_were_already_there()
    {
        var seen = new DateTimeOffset(2026, 3, 2, 8, 0, 0, TimeSpan.Zero);
        var data = new AppData { Notify = [MacA.ToString(), MacB.ToString()] };
        data.Devices.Add(Record(MacA, "192.0.2.21", seen));
        data.Devices.Add(Record(MacB, "192.0.2.22", seen));
        var (h, notices) = Create(data);
        h.See(MacA, "192.0.2.21");
        h.Sweep(4);              // MacB는 꺼져 있었다. 위젯이 켜진 뒤 끊긴 것이 아니다
        h.See(MacA, "192.0.2.21");
        notices.Clear();         // MacA는 한 번 끊겼다 돌아왔으므로 두 번 알렸다
        h.See(MacB, "192.0.2.22");
        Assert.Equal(MacB, Assert.Single(notices).Mac);
    }

    [Fact]
    public void Reports_while_an_alias_is_being_edited()
    {
        var (h, notices) = Create();
        h.See(MacA, "192.0.2.21");
        var row = h.Vm.Connected.Single();
        h.Vm.ToggleNotify(row);
        h.Vm.BeginEdit(row);
        h.Sweep(4);
        Assert.Single(notices);
    }

    [AvaloniaFact]
    public void Window_keeps_the_latest_four_and_does_not_take_focus()
    {
        var window = new NoticeWindow();
        for (var i = 0; i < 6; i++) window.Add(new DeviceNotice(MacA, i % 2 == 0, "Board", "Connected"));
        Assert.Equal(4, window.Count);
        Assert.True(window.IsVisible);
        Assert.False(window.ShowActivated);
        var area = window.Screens.Primary!.WorkingArea; // 오른쪽 아래에 모두 들어온다
        Assert.True(window.Position.X > area.Center.X && window.Position.X + window.ClientSize.Width <= area.Right);
        Assert.True(window.Position.Y > area.Center.Y && window.Position.Y + window.ClientSize.Height <= area.Bottom);
        window.CloseForExit();
    }
}
