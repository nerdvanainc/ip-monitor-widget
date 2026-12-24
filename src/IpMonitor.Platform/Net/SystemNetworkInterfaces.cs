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

    public IReadOnlyList<ScanTarget> GetTargets()
    {
        var result = new List<ScanTarget>();
        NetworkInterface[] all;
        try
        {
            all = NetworkInterface.GetAllNetworkInterfaces();
        }
        catch (NetworkInformationException)
        {
            return result;
        }

        foreach (var nic in all)
        {
            try
            {
                if (nic.OperationalStatus != OperationalStatus.Up || !AdapterRules.IsScannableType(nic.NetworkInterfaceType))
                    continue;
                var properties = nic.GetIPProperties();
                var hasGateway = properties.GatewayAddresses.Any(g =>
                    g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
                var isVirtual = AdapterRules.IsVirtual(nic.Name, nic.Description, hasGateway);
                foreach (var unicast in properties.UnicastAddresses)
                {
                    if (!AdapterRules.IsUsableAddress(unicast.Address)) continue;
                    var prefix = AdapterRules.PrefixLength(unicast.IPv4Mask);
                    if (prefix == 0) continue;
                    result.Add(new ScanTarget(nic.Id, nic.Name, unicast.Address, prefix, hasGateway, isVirtual));
                }
            }
            catch (Exception e) when (e is NetworkInformationException or PlatformNotSupportedException)
            {
                // 조회 중에 사라진 어댑터 하나 때문에 나머지를 버리지 않는다
            }
        }
        return result;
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
