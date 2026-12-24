using System.Net;

namespace IpMonitor.Core;

/// <summary>스캔할 수 있는 네트워크 어댑터의 IPv4 주소 하나.</summary>
public sealed record ScanTarget(
    string InterfaceId, string Name, IPAddress LocalAddress, int PrefixLength, bool HasGateway, bool IsVirtual)
{
    /// <summary>사용자가 정한 범위. null이면 대역 전체다.</summary>
    public ScanRanges? Ranges { get; init; }
}

/// <summary>어댑터를 스캔할 수 없는 이유. 설정에는 이 순서로 보인다.</summary>
public enum AdapterIssue { NoAddress, Disconnected, Unsupported }

/// <summary>PC에 있지만 지금은 스캔할 수 없는 어댑터.</summary>
public sealed record UnavailableAdapter(string InterfaceId, string Name, AdapterIssue Issue, bool IsVirtual);

/// <summary>어댑터 조회와 변경 알림. Changed는 임의의 스레드에서 올 수 있다.</summary>
public interface INetworkInterfaces : IDisposable
{
    IReadOnlyList<ScanTarget> GetTargets();
    IReadOnlyList<UnavailableAdapter> GetUnavailable();
    event Action? Changed;
}

/// <summary>
/// IP의 MAC을 알아낸다. 여러 스레드가 동시에 부르며, 응답이 없으면 몇 초 막힐 수 있다.
/// 응답이 없으면 null. 스캔 자체가 불가능한 오류(어댑터 소실 등)는 예외로 알린다.
/// </summary>
public interface IArpProber
{
    MacAddress? Resolve(ScanTarget target, IPAddress address, CancellationToken cancel);
}

/// <summary>PING 한 번의 결과. 실패면 RoundtripMs는 null이고 Error에 짧은 이유 코드가 들어간다.</summary>
public sealed record PingReply(double? RoundtripMs, string? Error);

public interface IPinger
{
    Task<PingReply> SendAsync(IPAddress address, int timeoutMs, CancellationToken cancel);
}

/// <summary>장치가 스스로 알리거나 공유기가 아는 이름을 찾는다. 모르면 null.</summary>
public interface IHostNameResolver
{
    Task<string?> ResolveAsync(IPAddress address, CancellationToken cancel);
}

/// <summary>접속을 받는 포트. 포트가 열렸다는 뜻이며 로그인이 되는지는 확인하지 않는다.</summary>
[Flags]
public enum DeviceServices { None = 0, Ssh = 1, Telnet = 2, Http = 4 }

/// <summary>열린 포트를 확인한다. 장치가 아무 반응도 하지 않아 알 수 없으면 null.</summary>
public interface IServiceProber
{
    Task<DeviceServices?> ProbeAsync(IPAddress address, CancellationToken cancel);
}
