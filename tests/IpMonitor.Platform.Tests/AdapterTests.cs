using System.Net;
using System.Net.NetworkInformation;
using IpMonitor.Core;
using IpMonitor.Platform.Net;

namespace IpMonitor.Platform.Tests;

public class AdapterTests
{
    [Theory]
    [InlineData("vEthernet (WSL (Hyper-V firewall))", "Hyper-V Virtual Ethernet Adapter")]
    [InlineData("vEthernet (Default Switch)", "Hyper-V Virtual Ethernet Adapter #2")]
    [InlineData("Ethernet 3", "VMware Virtual Ethernet Adapter for VMnet8")]
    [InlineData("Ethernet 4", "VirtualBox Host-Only Ethernet Adapter")]
    [InlineData("Local Area Connection", "TAP-Windows Adapter V9")]
    [InlineData("wg0", "wg0")]
    [InlineData("Tailscale", "Tailscale Tunnel")]
    [InlineData("docker0", "docker0")]
    [InlineData("veth1a2b3c", "veth1a2b3c")]
    [InlineData("br-0123456789ab", "br-0123456789ab")]
    [InlineData("virbr0", "virbr0")]
    [InlineData("utun3", "utun3")]
    [InlineData("tun0", "tun0")]
    [InlineData("vmnet1", "vmnet1")]
    [InlineData("vboxnet0", "vboxnet0")]
    [InlineData("bridge100", "bridge100")]
    public void Virtual_adapters(string name, string description)
        => Assert.True(AdapterRules.IsVirtual(name, description, hasGateway: false));

    [Theory]
    [InlineData("Ethernet", "Intel(R) Ethernet Controller I225-V")]
    [InlineData("Wi-Fi", "Intel(R) Wi-Fi 6E AX211 160MHz")]
    [InlineData("Ethernet", "Microsoft Hyper-V Network Adapter")] // 가상 머신 안의 유일한 랜카드
    [InlineData("eth0", "eth0")]
    [InlineData("enp3s0", "enp3s0")]
    [InlineData("br0", "br0")]
    [InlineData("en0", "en0")]
    [InlineData("bridge0", "bridge0")]
    public void Physical_adapters(string name, string description)
        => Assert.False(AdapterRules.IsVirtual(name, description, hasGateway: false));

    [Fact]
    public void HyperV_adapter_with_gateway_is_the_real_lan()
    {
        // 외부 가상 스위치를 쓰면 실제 LAN 주소가 vEthernet에 붙는다
        Assert.False(AdapterRules.IsVirtual("vEthernet (External)", "Hyper-V Virtual Ethernet Adapter", hasGateway: true));
        Assert.True(AdapterRules.IsVirtual("Tailscale", "Tailscale Tunnel", hasGateway: true));
    }

    [Theory]
    [InlineData(NetworkInterfaceType.Ethernet, true)]
    [InlineData(NetworkInterfaceType.Wireless80211, true)]
    [InlineData(NetworkInterfaceType.GigabitEthernet, true)]
    [InlineData(NetworkInterfaceType.Loopback, false)]
    [InlineData(NetworkInterfaceType.Tunnel, false)]
    [InlineData(NetworkInterfaceType.Ppp, false)]
    [InlineData(NetworkInterfaceType.Unknown, false)]
    public void Interface_types(NetworkInterfaceType type, bool scannable)
        => Assert.Equal(scannable, AdapterRules.IsScannableType(type));

    [Theory]
    [InlineData(OperationalStatus.Up, NetworkInterfaceType.Ethernet, true, null)]
    [InlineData(OperationalStatus.Up, NetworkInterfaceType.Ethernet, false, AdapterIssue.NoAddress)]
    [InlineData(OperationalStatus.Down, NetworkInterfaceType.Ethernet, true, AdapterIssue.Disconnected)]
    [InlineData(OperationalStatus.Down, (NetworkInterfaceType)53, false, AdapterIssue.Disconnected)]
    [InlineData(OperationalStatus.Up, (NetworkInterfaceType)53, true, AdapterIssue.Unsupported)]
    public void Reason_an_adapter_cannot_be_scanned(OperationalStatus status, NetworkInterfaceType type, bool address, AdapterIssue? issue)
        => Assert.Equal(issue, AdapterRules.Issue(status, type, address));

    [Theory]
    [InlineData("Ethernet 2", "Realtek USB 2.5GbE", NetworkInterfaceType.Ethernet, true)]
    [InlineData("vEthernet (Default Switch)", "Hyper-V Virtual Ethernet Adapter", NetworkInterfaceType.Ethernet, true)]
    [InlineData("OpenVPN", "OpenVPN Data Channel Offload", (NetworkInterfaceType)53, true)]
    [InlineData("eth0", "eth0", NetworkInterfaceType.Ethernet, true)]
    [InlineData("Loopback Pseudo-Interface 1", "Software Loopback Interface 1", NetworkInterfaceType.Loopback, false)]
    [InlineData("Local Area Connection* 9", "Microsoft Wi-Fi Direct Virtual Adapter", NetworkInterfaceType.Wireless80211, false)]
    [InlineData("Wi-Fi-QoS Packet Scheduler-0000", "RZ616 Wi-Fi 6E 160MHz-QoS Packet Scheduler-0000", NetworkInterfaceType.Wireless80211, false)]
    [InlineData("vSwitch (WSL (Hyper-V firewall))", "Hyper-V Virtual Switch Extension Adapter", NetworkInterfaceType.Ethernet, false)]
    [InlineData("Ethernet (Kernel Debugger)", "Microsoft Kernel Debug Network Adapter", NetworkInterfaceType.Ethernet, false)]
    [InlineData("veth1a2b3c", "veth1a2b3c", NetworkInterfaceType.Ethernet, false)]
    [InlineData("awdl0", "awdl0", NetworkInterfaceType.Ethernet, false)]
    public void Internal_interfaces_are_not_listed(string name, string description, NetworkInterfaceType type, bool listed)
        => Assert.Equal(listed, AdapterRules.IsWorthListing(name, description, type));

    [Theory]
    [InlineData("192.0.2.5", true)]
    [InlineData("169.254.10.1", false)]
    [InlineData("127.0.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("2001:db8::1", false)]
    public void Usable_addresses(string address, bool usable)
        => Assert.Equal(usable, AdapterRules.IsUsableAddress(IPAddress.Parse(address)));

    [Theory]
    [InlineData("255.255.255.0", 24)]
    [InlineData("255.255.240.0", 20)]
    [InlineData("255.255.255.255", 32)]
    [InlineData("0.0.0.0", 0)]
    public void Prefix_from_mask(string mask, int prefix)
        => Assert.Equal(prefix, AdapterRules.PrefixLength(IPAddress.Parse(mask)));

    [Fact]
    public void Burst_of_changes_is_reported_once_after_one_second()
    {
        var time = new ManualTimeProvider();
        var fired = 0;
        using var d = new Debouncer(TimeSpan.FromSeconds(1), () => fired++, time);
        d.Signal();
        time.Advance(TimeSpan.FromMilliseconds(600));
        d.Signal();
        time.Advance(TimeSpan.FromMilliseconds(300));
        Assert.Equal(0, fired);
        time.Advance(TimeSpan.FromMilliseconds(100));
        Assert.Equal(1, fired);
        d.Signal();
        time.Advance(TimeSpan.FromSeconds(1));
        Assert.Equal(2, fired);
    }

    [Fact]
    public void Disposed_debouncer_and_throwing_subscriber_are_harmless()
    {
        var time = new ManualTimeProvider();
        var fired = 0;
        var d = new Debouncer(TimeSpan.FromSeconds(1), () => { fired++; throw new InvalidOperationException(); }, time);
        d.Signal();
        time.Advance(TimeSpan.FromSeconds(1));
        d.Signal();
        d.Dispose();
        d.Signal();
        time.Advance(TimeSpan.FromSeconds(5));
        Assert.Equal(1, fired);
    }
}

/// <summary>타이머 하나를 손으로 돌리는 시계.</summary>
internal sealed class ManualTimeProvider : TimeProvider
{
    private readonly List<ManualTimer> _timers = [];
    private TimeSpan _now;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var t = new ManualTimer(this, callback, state);
        _timers.Add(t);
        t.Change(dueTime, period);
        return t;
    }

    public void Advance(TimeSpan by)
    {
        _now += by;
        foreach (var t in _timers.ToArray()) t.FireIfDue();
    }

    private sealed class ManualTimer(ManualTimeProvider owner, TimerCallback callback, object? state) : ITimer
    {
        private TimeSpan? _due;
        private bool _disposed;

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            if (_disposed) return false;
            _due = dueTime == Timeout.InfiniteTimeSpan ? null : owner._now + dueTime;
            return true;
        }

        public void FireIfDue()
        {
            if (_disposed || _due is null || _due > owner._now) return;
            _due = null;
            callback(state);
        }

        public void Dispose() => _disposed = true;
        public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
    }
}
