using System.Net;
using System.Net.Sockets;
using IpMonitor.Core;
using IpMonitor.Platform.Probing;

namespace IpMonitor.Platform.Tests;

public class TcpServiceProberTests
{
    [Fact]
    public async Task Reports_only_ports_that_accept()
    {
        using var ssh = new TcpListener(IPAddress.Loopback, 0);
        using var http = new TcpListener(IPAddress.Loopback, 0);
        ssh.Start();
        http.Start();
        // 묶기만 하고 받지 않는 포트는 열린 것이 아니다. 빈 번호를 고르는 것과 달리 다른 프로그램이 끼어들 수 없다
        using var closed = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        closed.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        static int Port(EndPoint? e) => ((IPEndPoint)e!).Port;

        var prober = new TcpServiceProber(TimeSpan.FromSeconds(10));
        int[] ports = [Port(http.LocalEndpoint), Port(closed.LocalEndPoint), Port(ssh.LocalEndpoint)];
        Assert.Equal(new[] { Port(ssh.LocalEndpoint), Port(http.LocalEndpoint) }.Order(),
            await prober.ProbeAsync(IPAddress.Loopback, ports, CancellationToken.None));
        // 모두 거절해도 반응은 있었으므로 null이 아니다. macOS는 묶기만 한 포트의 요청을 거절하지 않고 버리므로 소켓을 닫고 확인한다
        var refused = Port(closed.LocalEndPoint);
        closed.Dispose();
        var none = await prober.ProbeAsync(IPAddress.Loopback, [refused], CancellationToken.None);
        Assert.NotNull(none);
        Assert.Empty(none);
    }

    [Fact]
    public async Task Cancel_is_not_mistaken_for_closed_ports()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new TcpServiceProber().ProbeAsync(IPAddress.Loopback, [22], cancel.Token));
    }
}
