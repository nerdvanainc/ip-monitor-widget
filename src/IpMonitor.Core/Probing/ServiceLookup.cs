using System.Net;

namespace IpMonitor.Core.Probing;

/// <summary>
/// 장치의 SSH, TELNET, HTTP 포트가 열렸는지 확인한다. 접속을 하나만 받는 보드의 TELNET을 방해하지 않도록,
/// 부팅하며 서비스가 늦게 뜨는 처음 몇 분만 몇 번 보고 그 뒤로는 30분에 한 번만 본다.
/// </summary>
public sealed class ServiceLookup : IDisposable
{
    private static readonly TimeSpan[] Schedule =
        [TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(30)];

    private readonly SeenScheduler scheduler;

    public ServiceLookup(IServiceProber prober, Action<MacAddress, IPAddress, DeviceServices> found)
        => scheduler = new SeenScheduler(async (mac, ip, cancel) =>
        {
            // null은 절전 등으로 아무 답이 없었다는 뜻이다. 전에 알아낸 것을 지우지 않는다
            if (await prober.ProbeAsync(ip, cancel).ConfigureAwait(false) is { } services && !cancel.IsCancellationRequested)
                found(mac, ip, services);
            return false; // 하나가 열렸어도 나머지가 늦게 뜰 수 있어 언제나 일정대로 다시 본다
        }, Schedule[^1], Schedule);

    public void OnSeen(MacAddress mac, IPAddress ip, bool connected, DateTimeOffset now) => scheduler.OnSeen(mac, ip, connected, now);

    public void Dispose() => scheduler.Dispose();
}
