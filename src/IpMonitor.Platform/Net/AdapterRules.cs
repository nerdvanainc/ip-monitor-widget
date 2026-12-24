using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Numerics;
using System.Text.RegularExpressions;
using IpMonitor.Core;

namespace IpMonitor.Platform.Net;

/// <summary>어댑터를 거르고 가상 여부를 판정하는 규칙. OS 호출이 없어 그대로 시험한다.</summary>
internal static partial class AdapterRules
{
    // Linux/macOS 인터페이스 이름. vEthernet(Windows)이 veth로 잡히지 않게 제외한다
    [GeneratedRegex(@"^(veth(?!ernet)|docker|br-|virbr|utun|tun\d|tap\d|vmnet|vboxnet|wg\d|tailscale|zt[a-z0-9]{8}$|cni|flannel|bridge1\d\d)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VirtualName();

    // Windows의 이름/설명에 나타나는 제품 표시
    [GeneratedRegex(@"virtual|wsl|vmware|virtualbox|\btap-|wireguard|wintun|tailscale|zerotier|openvpn|\bvpn\b",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex VirtualProduct();

    // OS나 컨테이너가 내부에서 쓰는 인터페이스. Windows에서 "* 9"로 끝나는 것은 Wi-Fi Direct, "-0000"으로 끝나는 것은 필터 드라이버다
    [GeneratedRegex(@"^(veth(?!ernet)|vswitch |br-|cni|flannel|utun|awdl|llw|anpi|ap\d|gif\d|stf\d|sit\d|p2p)|\* ?\d+$|-\d{4}$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex InternalName();

    /// <summary>스캔할 수 없을 때 설정에 이유를 보여줄 만한 어댑터인지. 사용자가 알아볼 수 없는 것은 숨긴다.</summary>
    public static bool IsWorthListing(string name, string description, NetworkInterfaceType type)
        => type is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel)
            && !InternalName().IsMatch(name)
            && !description.Contains("Kernel Debug", StringComparison.OrdinalIgnoreCase);

    /// <summary>스캔할 수 없는 이유. 스캔할 수 있으면 null.</summary>
    public static AdapterIssue? Issue(OperationalStatus status, NetworkInterfaceType type, bool hasUsableAddress)
        => status != OperationalStatus.Up ? AdapterIssue.Disconnected
            : !IsScannableType(type) ? AdapterIssue.Unsupported
            : !hasUsableAddress ? AdapterIssue.NoAddress
            : null;

    public static bool IsVirtual(string name, string description, bool hasGateway)
    {
        // 외부 가상 스위치를 만들면 실제 LAN의 주소와 게이트웨이가 Hyper-V vEthernet으로 옮겨 간다.
        // 이 어댑터를 가상으로 빼면 기본 선택이 비게 된다. WSL과 Default Switch에는 게이트웨이가 없다.
        if (hasGateway && description.StartsWith("Hyper-V Virtual Ethernet", StringComparison.OrdinalIgnoreCase))
            return false;
        return VirtualName().IsMatch(name) || VirtualProduct().IsMatch(name) || VirtualProduct().IsMatch(description);
    }

    /// <summary>ARP가 있는 이더넷/Wi-Fi만 훑는다.</summary>
    public static bool IsScannableType(NetworkInterfaceType type) => type is
        NetworkInterfaceType.Ethernet or NetworkInterfaceType.Ethernet3Megabit or NetworkInterfaceType.GigabitEthernet
        or NetworkInterfaceType.FastEthernetT or NetworkInterfaceType.FastEthernetFx or NetworkInterfaceType.Wireless80211;

    /// <summary>IPv4이고 루프백, 0.0.0.0, DHCP 실패 주소(169.254)가 아니어야 한다.</summary>
    public static bool IsUsableAddress(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork || IPAddress.IsLoopback(address)
            || address.Equals(IPAddress.Any)) return false;
        var b = address.GetAddressBytes();
        return !(b[0] == 169 && b[1] == 254);
    }

    public static int PrefixLength(IPAddress mask)
    {
        var total = 0;
        foreach (var b in mask.GetAddressBytes()) total += BitOperations.PopCount(b);
        return total;
    }
}
