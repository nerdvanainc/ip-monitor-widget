using System.Net;
using System.Net.Sockets;
using IpMonitor.Core;

namespace IpMonitor.Platform.Arp;

/// <summary>
/// Linux/macOS용. UDP 1바이트를 보내 커널이 ARP를 하게 만들고 이웃 표에서 결과를 읽는다.
/// 관리자 권한이 필요 없는 방법이 이것뿐이다. 수백 개 스레드가 동시에 부르므로 표 읽기는 하나를 나눠 쓴다.
/// </summary>
internal sealed class TableArpProber : IArpProber
{
    private const int DiscardPort = 9;
    private static readonly TimeSpan DefaultInterval = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromMilliseconds(1500);

    private readonly Func<IReadOnlyList<NeighborEntry>> _read;
    private readonly Action<ScanTarget, IPAddress> _send;
    private readonly TimeSpan _interval;
    private readonly TimeSpan _timeout;

    private readonly object _gate = new();
    private IReadOnlyList<NeighborEntry> _entries = [];
    private Exception? _failure;
    private long? _readAt;

    public TableArpProber(Func<IReadOnlyList<NeighborEntry>> read, Action<ScanTarget, IPAddress> send,
        TimeSpan interval, TimeSpan timeout)
    {
        _read = read;
        _send = send;
        _interval = interval;
        _timeout = timeout;
    }

    public static TableArpProber ForLinux()
        => new(NeighborTableReaders.Linux, SendDatagram, DefaultInterval, DefaultTimeout);

    public static TableArpProber ForMacOS()
        => new(NeighborTableReaders.MacOS, SendDatagram, DefaultInterval, DefaultTimeout);

    public MacAddress? Resolve(ScanTarget target, IPAddress address, CancellationToken cancel)
    {
        cancel.ThrowIfCancellationRequested();
        var start = TimeProvider.System.GetTimestamp();
        _send(target, address);
        while (true)
        {
            if (cancel.WaitHandle.WaitOne(_interval)) throw new OperationCanceledException(cancel);
            foreach (var e in Snapshot())
            {
                // Linux의 InterfaceId는 장치 이름(eth0)이다. 같은 IP가 다른 어댑터(docker 등)에도 있을 수 있다
                if (e.Device == target.InterfaceId && e.Address.Equals(address)) return e.Mac;
            }
            if (TimeProvider.System.GetElapsedTime(start) >= _timeout) return null;
        }
    }

    /// <summary>
    /// interval보다 새로운 표가 있으면 그대로, 아니면 한 스레드만 읽고 나머지는 기다렸다가 그 결과를 쓴다.
    /// 실패도 같은 시간 동안 기억해, 스레드 수만큼 프로세스를 잇달아 띄우지 않는다.
    /// </summary>
    private IReadOnlyList<NeighborEntry> Snapshot()
    {
        lock (_gate)
        {
            if (_readAt is not { } at || TimeProvider.System.GetElapsedTime(at) >= _interval)
            {
                try
                {
                    _entries = _read();
                    _failure = null;
                }
                catch (Exception e)
                {
                    _failure = e;
                }
                _readAt = TimeProvider.System.GetTimestamp();
            }
            if (_failure is not null) throw new IOException("Cannot read the neighbor table", _failure);
            return _entries;
        }
    }

    /// <summary>어댑터가 사라졌거나 내려간 오류만 올린다. 상대가 없어서 나는 오류는 응답 없음으로 둔다.</summary>
    internal static bool IsInterfaceFailure(SocketError error) => error is
        SocketError.NetworkDown or SocketError.NetworkUnreachable or SocketError.AddressNotAvailable;

    private static void SendDatagram(ScanTarget target, IPAddress address)
    {
        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            // 원본 주소를 고정해 두면 어댑터가 사라졌을 때 오류로 드러난다
            socket.Bind(new IPEndPoint(target.LocalAddress, 0));
            socket.SendTo(new byte[1], new IPEndPoint(address, DiscardPort));
        }
        catch (SocketException e) when (!IsInterfaceFailure(e.SocketErrorCode))
        {
        }
    }
}
