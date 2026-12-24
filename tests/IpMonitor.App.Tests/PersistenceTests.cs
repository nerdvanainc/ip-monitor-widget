using IpMonitor.App.Services;
using IpMonitor.Core.Storage;
using Microsoft.Extensions.Time.Testing;
using static IpMonitor.App.Tests.Harness;

namespace IpMonitor.App.Tests;

public class PersistenceTests
{
    [Fact]
    public async Task A_new_device_is_saved_once_after_a_second()
    {
        var h = new Harness();
        h.See(MacA, "192.0.2.21");
        h.See(MacB, "192.0.2.22");
        Assert.Empty(h.Saved);
        h.Advance(1);
        await h.Vm.PendingSave;
        Assert.Equal(2, Assert.Single(h.Saved).Devices.Count);
    }

    [Fact]
    public async Task Only_last_seen_moving_does_not_write()
    {
        var h = new Harness();
        h.See(MacA, "192.0.2.21");
        h.Advance(2);
        await h.Vm.PendingSave;
        h.Advance(5);
        h.See(MacA, "192.0.2.21");
        h.Advance(2);
        await h.Vm.PendingSave;
        Assert.Single(h.Saved);
    }

    [Fact]
    public async Task Exit_saves_the_latest_last_seen()
    {
        var h = new Harness();
        h.See(MacA, "192.0.2.21");
        h.Advance(2);
        await h.Vm.PendingSave;
        h.Advance(100);
        h.See(MacA, "192.0.2.21");
        Assert.True(h.Vm.Flush());
        Assert.Equal(2, h.Saved.Count);
        Assert.True(h.Saved[1].Devices[0].LastSeen > h.Saved[0].Devices[0].LastSeen);
    }

    [Fact]
    public async Task Failed_save_is_reported_and_cleared_by_the_next_success()
    {
        var h = new Harness { SaveFails = true };
        h.Vm.SetAlias(MacA, "x");
        await h.Vm.PendingSave;
        Assert.Contains("not saved", h.Vm.StatusText);
        h.SaveFails = false;
        h.Vm.SetAlias(MacA, "y");
        await h.Vm.PendingSave;
        Assert.Equal("", h.Vm.StatusText);
    }

    // 저장본을 새로 만들 때 빠뜨리면 다음 저장에서 지워진다
    [Fact]
    public void Ssh_user_names_survive_a_save()
    {
        var data = new AppData();
        data.SshUsers[MacA.ToString()] = "pi";
        var h = new Harness(data);
        h.See(MacA, "192.0.2.21");
        Assert.True(h.Vm.Flush());
        Assert.Equal("pi", h.Saved[^1].SshUsers[MacA.ToString()]);
    }

    [Fact]
    public void Old_unnamed_records_are_pruned_at_start()
    {
        var data = new AppData();
        var old = new DateTimeOffset(2025, 1, 1, 0, 0, 0, TimeSpan.Zero);
        data.Devices.Add(Record(MacA, "192.0.2.21", old));
        data.Devices.Add(Record(MacB, "192.0.2.22", old));
        data.Aliases[MacB.ToString()] = "keep";
        var h = new Harness(data);
        Assert.Equal(MacB, Assert.Single(h.Vm.Disconnected).Mac);
    }

    [Fact]
    public async Task Saves_never_run_concurrently()
    {
        var time = new FakeTimeProvider();
        using var gate = new ManualResetEventSlim();
        var running = 0;
        var most = 0;
        var count = 0;
        var saver = new DeviceSaver(() => new AppData(), _ =>
        {
            var now = Interlocked.Increment(ref running);
            most = Math.Max(most, now);
            gate.Wait(TimeSpan.FromSeconds(5));
            Interlocked.Decrement(ref running);
            Interlocked.Increment(ref count);
            return true;
        }, _ => { }, time, a => a());
        saver.SaveNow();
        saver.SaveNow();
        saver.MarkDirty();
        time.Advance(TimeSpan.FromSeconds(1));
        gate.Set();
        await saver.Pending;
        Assert.Equal(1, most);
        Assert.Equal(3, count);
    }
}
