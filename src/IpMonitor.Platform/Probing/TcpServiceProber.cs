using System.Net;
using System.Net.Sockets;
using IpMonitor.Core;

namespace IpMonitor.Platform.Probing;

/// <summary>TCP 접속이 되는지만 보고 바로 끊는다. 아무 자료도 보내지 않는다.</summary>
internal sealed class TcpServiceProber(TimeSpan timeout) : IServiceProber
{
    public TcpServiceProber() : this(TimeSpan.FromSeconds(1.5)) { }

    public async Task<IReadOnlyList<int>?> ProbeAsync(IPAddress address, IReadOnlyList<int> ports, CancellationToken cancel)
    {
        var results = await Task.WhenAll(ports.Select(p => ConnectAsync(address, p, cancel))).ConfigureAwait(false);
        if (results.All(r => r is null)) return null;
        return ports.Where((_, i) => results[i] == true).Order().ToArray();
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
