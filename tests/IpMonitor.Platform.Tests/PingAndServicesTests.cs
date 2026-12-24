using System.Net;
using System.Net.NetworkInformation;
using IpMonitor.Platform.Hotkey;
using IpMonitor.Platform.Ping;

namespace IpMonitor.Platform.Tests;

public class PingAndServicesTests
{
    [Theory]
    [InlineData(IPStatus.TimedOut, "timeout")]
    [InlineData(IPStatus.DestinationHostUnreachable, "unreachable")]
    [InlineData(IPStatus.DestinationNetworkUnreachable, "unreachable")]
    [InlineData(IPStatus.TtlExpired, "ttl")]
    [InlineData(IPStatus.BadRoute, "failed")]
    public void Status_codes(IPStatus status, string code)
        => Assert.Equal(code, SystemPinger.ErrorCode(status));

    [Fact]
    public async Task Loopback_answers()
    {
        var reply = await PlatformServices.CreatePinger().SendAsync(IPAddress.Loopback, 1000, default);
        Assert.Null(reply.Error);
        Assert.NotNull(reply.RoundtripMs);
    }

    [Fact]
    public async Task Cancelled_ping_throws()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => PlatformServices.CreatePinger().SendAsync(IPAddress.Loopback, 1000, cts.Token));
    }

    [Fact]
    public void Factories_work_on_this_os()
    {
        using var nics = PlatformServices.CreateInterfaces();
        var usable = nics.GetTargets().Select(t => t.InterfaceId);
        Assert.Empty(nics.GetUnavailable().Select(a => a.InterfaceId).Intersect(usable));
        Assert.NotNull(PlatformServices.CreateArpProber());
        Assert.NotNull(PlatformServices.CreateAutoStart()); // 만들기만 한다. 실제 설정은 읽지도 쓰지도 않는다
        using var hotkey = PlatformServices.CreateHotkey();
        Assert.Equal(OperatingSystem.IsWindows(), hotkey is not null);
    }

    [Fact]
    public void Hotkey_registers_raises_and_releases()
    {
        if (!OperatingSystem.IsWindows()) return;
        const string key = "Ctrl+Alt+Shift+F23";
        using var pressed = new ManualResetEventSlim();
        var first = new WindowsHotkey();
        using var second = new WindowsHotkey();
        first.Pressed += () => pressed.Set();
        Assert.False(first.Register("not a hotkey"));
        Assert.True(first.Register(key));
        Assert.True(first.Register(key));    // 다시 등록해도 자기 자신과 충돌하지 않는다
        Assert.False(second.Register(key));  // 이미 쓰는 중
        first.SimulatePress();
        Assert.True(pressed.Wait(TimeSpan.FromSeconds(5)));
        first.Dispose();
        first.Dispose();
        Assert.False(first.Register(key));
        Assert.True(second.Register(key));
    }
}
