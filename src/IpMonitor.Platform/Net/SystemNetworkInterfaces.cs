using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using IpMonitor.Core;

namespace IpMonitor.Platform.Net;

/// <summary>.NET의 NetworkInterface는 세 OS에서 모두 동작하므로 구현을 하나만 둔다.</summary>
internal sealed class SystemNetworkInterfaces : INetworkInterfaces
{
    private readonly Debouncer _debouncer;
    private int _disposed;

    public event Action? Changed;

    public SystemNetworkInterfaces()
    {
        _debouncer = new Debouncer(TimeSpan.FromSeconds(1), () => Changed?.Invoke(), TimeProvider.System);
        try
        {
            NetworkChange.NetworkAddressChanged += OnAddressChanged;
            NetworkChange.NetworkAvailabilityChanged += OnAvailabilityChanged;
        }
        catch (Exception e) when (e is NetworkInformationException or PlatformNotSupportedException)
        {
            // 알림이 없어도 스캔은 할 수 있다
            System.Diagnostics.Trace.TraceWarning("Network change notification unavailable: {0}", e.Message);
        }
    }

    public IReadOnlyList<ScanTarget> GetTargets() => Read().Targets;

    public IReadOnlyList<UnavailableAdapter> GetUnavailable() => Read().Unavailable;

    private static (List<ScanTarget> Targets, List<UnavailableAdapter> Unavailable) Read()
    {
        var targets = new List<ScanTarget>();
        var unavailable = new List<UnavailableAdapter>();
        NetworkInterface[] all;
        try
        {
            all = NetworkInterface.GetAllNetworkInterfaces();
        }
        catch (NetworkInformationException)
        {
            return (targets, unavailable);
        }

        foreach (var nic in all)
        {
            try
            {
                var properties = nic.GetIPProperties();
                var hasGateway = properties.GatewayAddresses.Any(g =>
                    g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                var isVirtual = AdapterRules.IsVirtual(nic.Name, nic.Description, hasGateway);
                var usable = properties.UnicastAddresses.Where(u => AdapterRules.IsUsableAddress(u.Address))
                    .Select(u => (u.Address, Prefix: AdapterRules.PrefixLength(u.IPv4Mask))).Where(u => u.Prefix != 0).ToList();
                if (AdapterRules.Issue(nic.OperationalStatus, nic.NetworkInterfaceType, usable.Count > 0) is { } issue)
                {
                    if (AdapterRules.IsWorthListing(nic.Name, nic.Description, nic.NetworkInterfaceType))
                        unavailable.Add(new UnavailableAdapter(nic.Id, nic.Name, issue, isVirtual));
                    continue;
                }
                targets.AddRange(usable.Select(u => new ScanTarget(nic.Id, nic.Name, u.Address, u.Prefix, hasGateway, isVirtual)));
            }
            catch (Exception e) when (e is NetworkInformationException or PlatformNotSupportedException)
            {
                // 조회 중에 사라진 어댑터 하나 때문에 나머지를 버리지 않는다
            }
        }
        return (targets, unavailable);
    }

    private void OnAddressChanged(object? sender, EventArgs e) => _debouncer.Signal();

    private void OnAvailabilityChanged(object? sender, NetworkAvailabilityEventArgs e) => _debouncer.Signal();

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        NetworkChange.NetworkAddressChanged -= OnAddressChanged;
        NetworkChange.NetworkAvailabilityChanged -= OnAvailabilityChanged;
        _debouncer.Dispose();
    }
}
