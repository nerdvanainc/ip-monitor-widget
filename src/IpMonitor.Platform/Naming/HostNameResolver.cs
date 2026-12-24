using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using IpMonitor.Core;

namespace IpMonitor.Platform.Naming;

/// <summary>
/// 장치(mDNS, NetBIOS)와 공유기의 DNS에 동시에 이름을 묻는다.
/// OS의 이름 조회(Dns.GetHostEntry)는 이름이 없을 때 10초 가까이 막히고, 내부 주소를 인터넷 DNS에 물을 수 있어 쓰지 않는다.
/// </summary>
internal sealed class HostNameResolver : IHostNameResolver
{
    private const int MdnsPort = 5353, NetBiosPort = 137, DnsPort = 53, MaxServers = 3;
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1.5);
    private static readonly TimeSpan ServerCache = TimeSpan.FromSeconds(30);

    private readonly object gate = new();
    private IPAddress[] servers = [];
    private long? readAt;

    public async Task<string?> ResolveAsync(IPAddress address, CancellationToken cancel)
    {
        var id = (ushort)Random.Shared.Next(1, ushort.MaxValue);
        var mdns = AskAsync(new IPEndPoint(address, MdnsPort), DnsPtr.BuildQuery(id, address, true),
            r => DnsPtr.ParseReply(r, id, address), Timeout, cancel);
        var netBios = AskAsync(new IPEndPoint(address, NetBiosPort), NetBios.BuildQuery(id),
            r => NetBios.ParseReply(r, id), Timeout, cancel);
        var dns = Servers().Select(s => AskAsync(new IPEndPoint(s, DnsPort), DnsPtr.BuildQuery(id, address, false),
            r => DnsPtr.ParseReply(r, id, address), Timeout, cancel)).ToArray();

        // 장치가 스스로 정한 이름을 먼저, 그다음 공유기가 DHCP로 들은 이름을 쓴다
        foreach (var task in (Task<string?>[])[mdns, .. dns, netBios])
            if (await task.ConfigureAwait(false) is { Length: > 0 } name) return name;
        return null;
    }

    /// <summary>제한 시간 안에 온 답 중 parse가 받아들인 첫 값. 답이 없거나 거절당하면 null.</summary>
    internal static async Task<string?> AskAsync(IPEndPoint server, byte[] query, Func<byte[], string?> parse,
        TimeSpan timeout, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(timeout);
        try
        {
            using var udp = new UdpClient(AddressFamily.InterNetwork);
            udp.Connect(server); // 다른 곳에서 온 답은 OS가 버린다
            await udp.SendAsync(query, limit.Token).ConfigureAwait(false);
            while (true)
            {
                var reply = await udp.ReceiveAsync(limit.Token).ConfigureAwait(false);
                if (parse(reply.Buffer) is { } name) return name;
            }
        }
        catch (Exception e) when (e is SocketException or OperationCanceledException)
        {
            cancel.ThrowIfCancellationRequested();
            return null;
        }
    }

    /// <summary>사설 대역의 서버인지. 내부 주소에 대한 질문을 인터넷으로 내보내지 않기 위해서다.</summary>
    internal static bool IsLocalServer(IPAddress a)
    {
        if (a.AddressFamily != AddressFamily.InterNetwork) return false;
        var b = a.GetAddressBytes();
        return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and < 32) || (b[0] == 192 && b[1] == 168);
    }

    private IPAddress[] Servers()
    {
        lock (gate)
        {
            if (readAt is { } at && TimeProvider.System.GetElapsedTime(at) < ServerCache) return servers;
            readAt = TimeProvider.System.GetTimestamp();
            try
            {
                servers = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(n => n.OperationalStatus == OperationalStatus.Up)
                    .Select(n => n.GetIPProperties())
                    .SelectMany(p => p.DnsAddresses.Concat(p.GatewayAddresses.Select(g => g.Address)))
                    .Where(IsLocalServer).Distinct().Take(MaxServers).ToArray();
            }
            catch (Exception e) when (e is NetworkInformationException or PlatformNotSupportedException)
            {
                servers = [];
            }
            return servers;
        }
    }
}
