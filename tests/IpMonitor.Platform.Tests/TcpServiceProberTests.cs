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
        // 묶기만 하고 받지 않는 포트는 거절한다. 빈 번호를 고르는 것과 달리 다른 프로그램이 끼어들 수 없다
        using var closed = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        closed.Bind(new IPEndPoint(IPAddress.Loopback, 0));
        static int Port(EndPoint? e) => ((IPEndPoint)e!).Port;

        var prober = new TcpServiceProber(TimeSpan.FromSeconds(10), (DeviceServices.Ssh, Port(ssh.LocalEndpoint)),
            (DeviceServices.Telnet, Port(closed.LocalEndPoint)), (DeviceServices.Http, Port(http.LocalEndpoint)));
        Assert.Equal(DeviceServices.Ssh | DeviceServices.Http, await prober.ProbeAsync(IPAddress.Loopback, CancellationToken.None));
    }

    [Fact]
    public async Task Cancel_is_not_mistaken_for_closed_ports()
    {
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => new TcpServiceProber().ProbeAsync(IPAddress.Loopback, cancel.Token));
    }
}
