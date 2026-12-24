using System.Net;
using System.Net.Sockets;
using IpMonitor.Core;

namespace IpMonitor.Platform.Probing;

/// <summary>TCP 접속이 되는지만 보고 바로 끊는다. 아무 자료도 보내지 않는다.</summary>
internal sealed class TcpServiceProber(TimeSpan timeout, params (DeviceServices Service, int Port)[] ports) : IServiceProber
{
    public TcpServiceProber() : this(TimeSpan.FromSeconds(1.5),
        (DeviceServices.Ssh, 22), (DeviceServices.Telnet, 23), (DeviceServices.Http, 80)) { }

    public async Task<DeviceServices?> ProbeAsync(IPAddress address, CancellationToken cancel)
    {
        var results = await Task.WhenAll(ports.Select(p => ConnectAsync(address, p.Port, cancel))).ConfigureAwait(false);
        if (results.All(r => r is null)) return null;
        var open = DeviceServices.None;
        for (var i = 0; i < ports.Length; i++)
            if (results[i] == true) open |= ports[i].Service;
        return open;
    }

    // true: 열림, false: 장치가 거절함, null: 답이 없음(절전, 방화벽)
    private async Task<bool?> ConnectAsync(IPAddress address, int port, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(timeout);
        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            await socket.ConnectAsync(new IPEndPoint(address, port), limit.Token).ConfigureAwait(false);
            return true;
        }
        catch (SocketException e)
        {
            return e.SocketErrorCode == SocketError.ConnectionRefused ? false : null;
        }
        catch (OperationCanceledException)
        {
            cancel.ThrowIfCancellationRequested();
            return null;
        }
    }
}
