using System.Net;
using IpMonitor.App.Services;
using IpMonitor.Core;
using IpMonitor.Core.History;
using IpMonitor.Core.Pinging;
using IpMonitor.Core.Scanning;
using IpMonitor.Core.Storage;
using IpMonitor.Core.Tracking;
using IpMonitor.Platform;

namespace IpMonitor.App.Demo;

/// <summary>--demo용 가짜 자료. 주소는 문서용 대역, MAC은 실제 접두사에 지어낸 뒷자리다.</summary>
internal static class DemoData
{
    public static readonly ScanTarget[] Adapters =
    [
        new("demo-eth", "Ethernet", IPAddress.Parse("192.0.2.10"), 24, true, false),
        new("demo-wsl", "vEthernet (WSL)", IPAddress.Parse("192.0.2.241"), 28, false, true),
    ];

    public static readonly UnavailableAdapter[] UnavailableAdapters =
    [
        new("demo-usb", "Ethernet 2", AdapterIssue.NoAddress, false),
        new("demo-wifi", "Wi-Fi", AdapterIssue.Disconnected, false),
        new("demo-vpn", "VPN", AdapterIssue.Unsupported, true),
    ];

    /// <summary>센서 노드 #2의 주소.</summary>
    public const string ConflictAddress = "192.0.2.44";

    private sealed record Sample(string Mac, string[] Addresses, string Ko, string En, TimeSpan Connected, bool Online,
        string? HostName = null);

    private static readonly Sample[] Samples =
    [
        new("7C:DF:A1:4B:20:9C", ["192.0.2.57"], "모터 제어 보드", "Motor controller", TimeSpan.FromSeconds(20), true, "motor-ctrl.local"),
        new("00:08:DC:31:7A:02", ["192.0.2.83"], "W5500 게이트웨이", "W5500 gateway", TimeSpan.FromMinutes(2), true),
        new("B8:27:EB:5D:11:E4", ["192.0.2.20", "192.0.2.120"], "빌드 서버", "Build server", TimeSpan.FromHours(3), true, "raspberrypi.local"),
        new("00:80:E1:6F:C3:18", ["192.0.2.44"], "센서 노드 #2", "Sensor node #2", TimeSpan.FromHours(26), true),
        new("24:6F:28:90:AB:CD", ["192.0.2.61"], "온습도 센서", "Humidity sensor", TimeSpan.FromHours(5), false, "esp32-A490CD"),
        new("02:1A:2B:3C:4D:5E", ["192.0.2.99"], "", "", TimeSpan.FromDays(3), false),
    ];

    public static AppData Create(DateTimeOffset now, string language)
    {
        var data = new AppData();
        data.Settings.Language = language;
        data.Settings.AutoStartAsked = true;
        foreach (var s in Samples)
        {
            var seen = s.Online ? now : now - s.Connected + TimeSpan.FromMinutes(40);
            data.Devices.Add(new DeviceRecord
            {
                Mac = s.Mac, Addresses = [.. s.Addresses], FirstSeen = now - s.Connected,
                ConnectedAt = now - s.Connected, LastSeen = seen, HostName = s.HostName,
            });
            var alias = language == "ko" ? s.Ko : s.En;
            if (alias.Length > 0) data.Aliases[s.Mac] = alias;
        }
        data.Notify.Add(Samples[0].Mac);
        data.Settings.ExtraPorts = "502 Modbus, 1883 MQTT";
        return data;
    }

    /// <summary>첫 장치가 몇 번 재부팅한 것처럼 보이는 이력. 파일에는 쓰지 않는다.</summary>
    public static HistoryStore History(TimeProvider time)
    {
        var store = new HistoryStore(null, time);
        var now = time.GetLocalNow();
        if (!MacAddress.TryParse(Samples[0].Mac, out var mac)) return store;
        void Add(double hours, HistoryEvent e) => store.Append(new HistoryEntry(now - TimeSpan.FromHours(hours),
            e == HistoryEvent.Started ? null : mac, e, e == HistoryEvent.Started ? "" : Samples[0].Addresses[0]));
        Add(50, HistoryEvent.Connected);
        Add(41.3, HistoryEvent.Disconnected);
        Add(26, HistoryEvent.Started);
        Add(25.9, HistoryEvent.Connected);
        Add(9.2, HistoryEvent.Disconnected);
        Add(9.19, HistoryEvent.Connected);
        Add(2.5, HistoryEvent.Disconnected);
        Add(0.005, HistoryEvent.Connected);
        return store;
    }

    public static IEnumerable<(MacAddress Mac, IPAddress Ip)> Online()
    {
        foreach (var s in Samples.Where(s => s.Online))
        {
            if (!MacAddress.TryParse(s.Mac, out var mac)) continue;
            foreach (var ip in s.Addresses) yield return (mac, IPAddress.Parse(ip));
        }
    }
}

internal sealed class DemoFeed(TimeProvider time) : IScanFeed
{
    public event Action<MacAddress, IPAddress, DateTimeOffset>? DeviceSeen;
    public event Action<IReadOnlyList<ScanTarget>, DateTimeOffset>? SweepCompleted { add { } remove { } }
    public event Action<MacAddress, IPAddress, DateTimeOffset>? DeviceLost { add { } remove { } }
    public event Action<ScanStatus>? StatusChanged;
    public int Threads { get; set; } = 128;

    public void Start() => RequestRescan();

    public void RequestRescan()
    {
        foreach (var (mac, ip) in DemoData.Online()) DeviceSeen?.Invoke(mac, ip, time.GetLocalNow());
        StatusChanged?.Invoke(new ScanStatus(ScanState.Idle, [DemoData.Adapters[0]], false, TimeSpan.FromSeconds(6), null));
    }

    /// <summary>화면 캡처용으로 두 장치가 한 IP로 번갈아 답하게 한다.</summary>
    public void Conflict()
    {
        var ip = IPAddress.Parse(DemoData.ConflictAddress);
        for (var i = 0; i < 8; i++)
            if (MacAddress.TryParse(i % 2 == 0 ? "00:80:E1:6F:C3:19" : "00:80:E1:6F:C3:18", out var mac))
                DeviceSeen?.Invoke(mac, ip, time.GetLocalNow());
    }

    public void Dispose() { }
}

/// <summary>응답 시간이 들쭉날쭉하고 가끔 놓치는 가짜 PING.</summary>
internal sealed class DemoPinger : IPinger
{
    private readonly Random random = new(7);

    public PingReply Next()
    {
        lock (random)
        {
            return random.Next(10) == 0
                ? new PingReply(null, "timeout")
                : new PingReply(random.Next(2, 9) + (random.Next(8) == 0 ? random.Next(10, 25) : 0), null);
        }
    }

    public async Task<PingReply> SendAsync(IPAddress address, int timeoutMs, CancellationToken cancel)
    {
        var reply = Next();
        await Task.Delay(TimeSpan.FromMilliseconds(reply.RoundtripMs ?? 200), cancel).ConfigureAwait(false);
        return reply;
    }

    /// <summary>화면 캡처용으로 지난 응답을 채운다.</summary>
    public IEnumerable<PingSample> History(DateTimeOffset now, int count)
    {
        for (var i = count; i > 0; i--)
        {
            var reply = Next();
            yield return new PingSample(now - TimeSpan.FromSeconds(i), reply.RoundtripMs, reply.Error);
        }
    }
}

internal sealed class DemoServiceProber : IServiceProber
{
    public Task<IReadOnlyList<int>?> ProbeAsync(IPAddress address, IReadOnlyList<int> ports, CancellationToken cancel)
        => Task.FromResult<IReadOnlyList<int>?>(address.ToString() switch
        {
            "192.0.2.57" => [23, 80, 502],
            "192.0.2.83" => [80],
            "192.0.2.20" or "192.0.2.120" => [22, 80, 1883],
            _ => [],
        });
}

/// <summary>데모는 실제 프로그램을 띄우지 않는다.</summary>
internal sealed class DemoTerminal : ITerminalLauncher
{
    public bool OpenSsh(IPAddress address, string? user, string command) => true;
    public bool OpenTelnet(IPAddress address, string command) => true;
}

/// <summary>데모는 실제 로그인 설정을 읽거나 쓰지 않는다.</summary>
internal sealed class DemoAutoStart : IAutoStart
{
    private bool enabled;
    public bool IsEnabled() => enabled;

    public bool Set(bool value)
    {
        enabled = value;
        return true;
    }
}
