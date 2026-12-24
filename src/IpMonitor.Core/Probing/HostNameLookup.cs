using System.Net;
using IpMonitor.Core.Naming;

namespace IpMonitor.Core.Probing;

/// <summary>장치의 이름을 묻는다. 알아낸 이름은 30분마다 다시 확인한다.</summary>
public sealed class HostNameLookup : IDisposable
{
    // 보드는 IP를 받고 몇 초 뒤에야 이름을 알리기 시작한다. 처음엔 자주, 계속 없으면 드물게 묻는다
    private static readonly TimeSpan[] Retry =
        [TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(10)];

    private readonly SeenScheduler scheduler;

    public HostNameLookup(IHostNameResolver resolver, Action<MacAddress, IPAddress, string> found)
        => scheduler = new SeenScheduler(async (mac, ip, cancel) =>
        {
            var name = HostNameText.Normalize(await resolver.ResolveAsync(ip, cancel).ConfigureAwait(false));
            if (name is null) return false;
            if (!cancel.IsCancellationRequested) found(mac, ip, name);
            return true;
        }, TimeSpan.FromMinutes(30), Retry);

    public void OnSeen(MacAddress mac, IPAddress ip, bool connected, DateTimeOffset now) => scheduler.OnSeen(mac, ip, connected, now);

    public void Dispose() => scheduler.Dispose();
}
