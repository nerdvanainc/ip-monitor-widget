using System.Globalization;
using System.Net;
using IpMonitor.App.Services;
using IpMonitor.App.ViewModels;
using IpMonitor.Core;
using IpMonitor.Core.History;
using IpMonitor.Core.Scanning;
using IpMonitor.Core.Storage;
using IpMonitor.Core.Tracking;
using IpMonitor.Core.Vendors;
using IpMonitor.Platform;
using Microsoft.Extensions.Time.Testing;

namespace IpMonitor.App.Tests;

/// <summary>스캔 스레드 대신 시험이 직접 사건을 일으킨다.</summary>
internal sealed class FakeFeed : IScanFeed
{
    public event Action<MacAddress, IPAddress, DateTimeOffset>? DeviceSeen;
    public event Action<IReadOnlyList<ScanTarget>, DateTimeOffset>? SweepCompleted;
    public event Action<MacAddress, IPAddress, DateTimeOffset>? DeviceLost;
    public event Action<ScanStatus>? StatusChanged;
    public int Threads { get; set; } = 128;
    public int Rescans { get; private set; }
    public void Start() { }
    public void RequestRescan() => Rescans++;
    public void Dispose() { }
    public void See(MacAddress mac, string ip, DateTimeOffset now) => DeviceSeen?.Invoke(mac, IPAddress.Parse(ip), now);
    public void Sweep(IReadOnlyList<ScanTarget> targets, DateTimeOffset now) => SweepCompleted?.Invoke(targets, now);
    public void Lose(MacAddress mac, string ip, DateTimeOffset since) => DeviceLost?.Invoke(mac, IPAddress.Parse(ip), since);
    public void Status(ScanStatus status) => StatusChanged?.Invoke(status);
}

internal sealed class FakePinger : IPinger
{
    public readonly List<(IPAddress Address, int Timeout, TaskCompletionSource<PingReply> Done)> Calls = new();
    public Task<PingReply> SendAsync(IPAddress address, int timeoutMs, CancellationToken cancel)
    {
        // 동기 연속 실행이어야 시험이 결과를 바로 확인할 수 있다
        var done = new TaskCompletionSource<PingReply>();
        cancel.Register(() => done.TrySetCanceled(cancel));
        Calls.Add((address, timeoutMs, done));
        return done.Task;
    }
    public void Reply(double? ms, string? error = null) => Calls[^1].Done.SetResult(new PingReply(ms, error));
}

internal sealed class FakeHostNames(string? name) : IHostNameResolver
{
    public Task<string?> ResolveAsync(IPAddress address, CancellationToken cancel) => Task.FromResult(name);
}

internal sealed class FakeServices(IReadOnlyList<int>? open) : IServiceProber
{
    public int Asked;
    public Task<IReadOnlyList<int>?> ProbeAsync(IPAddress address, IReadOnlyList<int> ports, CancellationToken cancel)
    {
        Asked++;
        return Task.FromResult(open);
    }
}

internal sealed class FakeAutoStart : IAutoStart
{
    public bool Enabled;
    public bool Fail;
    public bool IsEnabled() => Enabled;
    public bool Set(bool enabled)
    {
        if (Fail) return false;
        Enabled = enabled;
        return true;
    }
}

internal sealed class Harness
{
    public static readonly MacAddress MacA = Mac("7C:DF:A1:00:00:01");
    public static readonly MacAddress MacB = Mac("B8:27:EB:00:00:02");
    public static readonly ScanTarget Lan = new("eth0", "Ethernet", IPAddress.Parse("192.0.2.10"), 24, true, false);
    public static readonly ScanTarget Wsl = new("wsl", "vEthernet (WSL)", IPAddress.Parse("192.0.2.200"), 28, false, true);

    public readonly FakeTimeProvider Time = new(new DateTimeOffset(2026, 3, 2, 12, 0, 0, TimeSpan.Zero));
    public readonly FakeFeed Feed = new();
    public readonly AppData Data;
    public DeviceTracker Tracker => Vm.Tracker;
    public readonly WidgetViewModel Vm;
    public readonly List<AppData> Saved = new();
    public bool SaveFails;
    public readonly HistoryStore History;

    public Harness(AppData? data = null, bool firstRun = false, string language = "en",
        IHostNameResolver? hostNames = null, IServiceProber? services = null)
    {
        History = new HistoryStore(null, Time);
        Data = data ?? new AppData();
        Data.Settings.Language = language;
        Vm = new WidgetViewModel(Data, firstRun, Feed, d => { Saved.Add(d); return !SaveFails; },
            VendorDatabase.LoadEmbedded(), Time, a => a(), CultureInfo.InvariantCulture, hostNames: hostNames, services: services, history: History);
    }

    public DateTimeOffset Now => Time.GetUtcNow();
    public static MacAddress Mac(string text) => MacAddress.TryParse(text, out var m) ? m : throw new FormatException(text);

    public void Advance(double seconds) => Time.Advance(TimeSpan.FromSeconds(seconds));

    /// <summary>응답 하나를 흘리고 화면 갱신 묶음 시간을 넘긴다.</summary>
    public void See(MacAddress mac, string ip)
    {
        Feed.See(mac, ip, Now);
        Advance(0.2);
    }

    public void Sweep(int times = 1)
    {
        for (var i = 0; i < times; i++) Feed.Sweep([Lan], Now);
        Advance(0.2);
    }

    public static DeviceRecord Record(MacAddress mac, string ip, DateTimeOffset seen) => new()
    {
        Mac = mac.ToString(), Addresses = [ip], FirstSeen = seen, LastSeen = seen, ConnectedAt = seen,
    };
}

internal sealed class FakeTerminal : IpMonitor.Platform.ITerminalLauncher
{
    public readonly List<string> Opened = new();
    public bool Fail;
    public bool OpenSsh(IPAddress address, string? user, string command) { Opened.Add($"ssh {user}@{address} {command}"); return !Fail; }
    public bool OpenTelnet(IPAddress address, string command) { Opened.Add($"telnet {address} {command}"); return !Fail; }
}
