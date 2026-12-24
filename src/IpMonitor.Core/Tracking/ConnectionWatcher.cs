using System.Net;

namespace IpMonitor.Core.Tracking;

/// <summary>장치 하나의 접속 또는 끊김.</summary>
public sealed record ConnectionChange(DeviceView Device, bool Connected)
{
    /// <summary>접속해 있던 장치의 IP만 바뀌었다.</summary>
    public bool Moved { get; init; }
    /// <summary>최초 실행 때 원래 접속해 있던 장치다.</summary>
    public bool AtStartup { get; init; }
    /// <summary>기록에 없던 장치가 처음 접속했다.</summary>
    public bool First { get; init; }
}

/// <summary>
/// 이어지는 두 상태를 견주어 접속과 끊김을 찾는다. 목록의 NEW와 달리 잠깐 끊겼다 돌아온 것도 접속으로 본다.
/// 끊김을 알렸으면 돌아온 것도 알려야 하기 때문이다.
/// </summary>
public sealed class ConnectionWatcher
{
    // Online이 null이면 저장된 기록만 있고 아직 확인하지 못한 장치다
    private Dictionary<MacAddress, (bool? Online, IReadOnlyList<IPAddress> Addresses)> last = new();

    public IReadOnlyList<ConnectionChange> Update(IReadOnlyList<DeviceView> devices)
    {
        var changes = new List<ConnectionChange>();
        var next = new Dictionary<MacAddress, (bool? Online, IReadOnlyList<IPAddress> Addresses)>();
        foreach (var d in devices)
        {
            next[d.Mac] = (d.IsRestored ? null : d.IsOnline, d.Addresses);
            if (d.IsRestored) continue;
            if (!last.TryGetValue(d.Mac, out var before))
            {
                if (d.IsOnline) changes.Add(new ConnectionChange(d, true) { AtStartup = d.IsBaseline, First = !d.IsBaseline });
                continue;
            }
            var moved = d.IsOnline && d.Addresses.Count > 0 && !before.Addresses.Contains(d.Addresses[0]);
            // 위젯을 켰을 때 원래 접속해 있던 장치는 알리지 않는다
            if (moved || (before.Online is { } online && online != d.IsOnline))
                changes.Add(new ConnectionChange(d, d.IsOnline) { Moved = moved && before.Online == true });
        }
        last = next;
        return changes;
    }
}
