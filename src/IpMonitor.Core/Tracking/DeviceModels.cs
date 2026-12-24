using System.Net;

namespace IpMonitor.Core.Tracking;

/// <summary>저장 파일에 남기는 장치 한 개.</summary>
public sealed class DeviceRecord
{
    public string Mac { get; set; } = "";
    /// <summary>첫 항목이 대표 IP다.</summary>
    public List<string> Addresses { get; set; } = new();
    public DateTimeOffset FirstSeen { get; set; }
    public DateTimeOffset LastSeen { get; set; }
    public DateTimeOffset ConnectedAt { get; set; }
    public bool IsBaseline { get; set; }
    public string? HostName { get; set; }
}

/// <summary>화면에 보여 줄 시점의 장치 상태. IsRestored는 저장된 기록만 있고 아직 확인하지 못했다는 뜻이다. Addresses는 다른 장치에 IP를 모두 빼앗기면 비어 있을 수 있다.</summary>
public sealed record DeviceView(MacAddress Mac, IReadOnlyList<IPAddress> Addresses, DateTimeOffset FirstSeen,
    DateTimeOffset LastSeen, DateTimeOffset ConnectedAt, bool IsOnline, bool IsBaseline,
    string? HostName = null, IReadOnlyList<int>? OpenPorts = null,
    bool IsRestored = false, IReadOnlyList<MacAddress>? ConflictsWith = null)
{
    /// <summary>대표 IP에서 열린 포트. 오름차순이며 모르면 비어 있다.</summary>
    public IReadOnlyList<int> OpenPorts { get; init; } = OpenPorts ?? [];
    /// <summary>같은 IP를 다투는 다른 장치들. 충돌이 아니면 비어 있다.</summary>
    public IReadOnlyList<MacAddress> ConflictsWith { get; init; } = ConflictsWith ?? [];
}
