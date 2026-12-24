using System.Net;
using IpMonitor.Core;
using IpMonitor.Core.Scanning;

namespace IpMonitor.App.Services;

/// <summary>화면 쪽이 보는 스캐너. 데모와 시험이 네트워크 없이 같은 사건을 낼 수 있게 한다.</summary>
public interface IScanFeed : IDisposable
{
    event Action<MacAddress, IPAddress, DateTimeOffset>? DeviceSeen;
    event Action<IReadOnlyList<ScanTarget>, DateTimeOffset>? SweepCompleted;
    /// <summary>접속해 있던 장치가 응답하지 않는다. 시각은 처음 응답하지 않은 때다.</summary>
    event Action<MacAddress, IPAddress, DateTimeOffset>? DeviceLost;
    event Action<ScanStatus>? StatusChanged;
    int Threads { get; set; }
    void Start();
    void RequestRescan();
}

internal sealed class ScannerFeed(NetworkScanner scanner, ConnectionMonitor monitor) : IScanFeed
{
    public event Action<MacAddress, IPAddress, DateTimeOffset>? DeviceLost
    {
        add => monitor.DeviceLost += value;
        remove => monitor.DeviceLost -= value;
    }

    public event Action<MacAddress, IPAddress, DateTimeOffset>? DeviceSeen
    {
        add { scanner.DeviceSeen += value; monitor.DeviceSeen += value; }
        remove { scanner.DeviceSeen -= value; monitor.DeviceSeen -= value; }
    }

    public event Action<IReadOnlyList<ScanTarget>, DateTimeOffset>? SweepCompleted
    {
        add => scanner.SweepCompleted += value;
        remove => scanner.SweepCompleted -= value;
    }

    public event Action<ScanStatus>? StatusChanged
    {
        add => scanner.StatusChanged += value;
        remove => scanner.StatusChanged -= value;
    }

    public int Threads { get => scanner.Threads; set => scanner.Threads = value; }
    public void Start()
    {
        scanner.Start();
        monitor.Start();
    }

    public void RequestRescan() => scanner.RequestRescan();

    public void Dispose()
    {
        monitor.Dispose();
        scanner.Dispose();
    }
}
