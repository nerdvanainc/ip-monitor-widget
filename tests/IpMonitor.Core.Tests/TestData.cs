using System.Net;

namespace IpMonitor.Core.Tests;

// 저장소에는 문서용 주소(192.0.2.0/24 등)와 가짜 MAC만 쓴다
internal static class TestData
{
    public static IPAddress Ip(int last) => IPAddress.Parse($"192.0.2.{last}");
    public static MacAddress Mac(int n) => new(0x020000000000UL + (ulong)n);

    public static ScanTarget Target(string local = "192.0.2.1", int prefix = 24, string id = "eth0",
        bool gateway = true, bool isVirtual = false)
        => new(id, id, IPAddress.Parse(local), prefix, gateway, isVirtual);
}
