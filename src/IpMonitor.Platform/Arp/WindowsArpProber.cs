using System.ComponentModel;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using IpMonitor.Core;

namespace IpMonitor.Platform.Arp;

/// <summary>
/// SendARP로 MAC을 알아낸다. 응답 없는 주소는 약 3초 막히고 도중에 끊을 수 없지만,
/// 호출자가 전용 스레드를 쓰므로 그대로 둔다.
/// </summary>
internal sealed partial class WindowsArpProber : IArpProber
{
    private const int NoError = 0;
    private const int ErrorNotSupported = 50;
    private const int ErrorInvalidParameter = 87;
    private const int ErrorNotEnoughMemory = 8;
    private const int ErrorNotFound = 1168;
    private const int ErrorNetworkUnreachable = 1231;

    [SupportedOSPlatform("windows")]
    public WindowsArpProber()
    {
    }

    public MacAddress? Resolve(ScanTarget target, IPAddress address, CancellationToken cancel)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        cancel.ThrowIfCancellationRequested();
        if (address.AddressFamily != AddressFamily.InterNetwork) return null;

        Span<byte> mac = stackalloc byte[8];
        uint length = (uint)mac.Length;
        int code = SendARP(ToIpAddr(address), ToIpAddr(target.LocalAddress), ref MemoryMarshal.GetReference(mac), ref length);
        cancel.ThrowIfCancellationRequested();

        if (code == NoError)
            return length == 6 ? MacAddress.FromBytes(mac[..6]) : null;
        if (IsInterfaceFailure(code))
            throw new Win32Exception(code, $"SendARP failed with error {code}");
        return null;
    }

    /// <summary>
    /// 주소에 장치가 없는 것과 스캔 자체가 안 되는 것을 가른다. 응답 없음은 67(구형은 31)이다.
    /// 1168은 문서상 원본 IP가 이 PC의 어댑터에 없다는 뜻이라, 장치의 실패로 세면 안 된다.
    /// 문서에 없는 코드는 주소별 사정으로 보고 응답 없음으로 친다.
    /// </summary>
    internal static bool IsInterfaceFailure(int code) => code is
        ErrorNotFound or ErrorNetworkUnreachable or ErrorNotSupported or ErrorInvalidParameter or ErrorNotEnoughMemory;

    // IPAddr은 네트워크 바이트 순서가 메모리에 그대로 놓인 32비트 값이다
    private static uint ToIpAddr(IPAddress address) => BitConverter.ToUInt32(address.GetAddressBytes());

    [LibraryImport("iphlpapi.dll")]
    private static partial int SendARP(uint destIp, uint srcIp, ref byte macAddr, ref uint physicalAddrLen);
}
