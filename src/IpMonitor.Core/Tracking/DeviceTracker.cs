using System.Net;
using System.Net.Sockets;

namespace IpMonitor.Core.Tracking;

/// <summary>ARP 응답과 완료된 바퀴로 장치의 연결 상태를 정한다. 여러 스레드에서 불러도 된다.</summary>
public sealed class DeviceTracker
{
    private const int MissLimit = 3;

    // 절전하는 장치는 실측에서 4바퀴(약 30초)까지 응답을 걸렀다. 이보다 짧게 끊긴 것은 새 접속으로 보지 않는다
    private static readonly TimeSpan BriefAbsence = TimeSpan.FromMinutes(2);

    private enum State
    {
        Restored,     // 저장 파일에서 읽었고 아직 응답이 없다. 같은 IP로 답하면 접속 시각을 유지한다
        Online,
        Disconnected,
    }

    private sealed class Address(IPAddress ip)
    {
        public IPAddress Ip { get; } = ip;
        public int Misses;
        public bool Seen;
        public IReadOnlyList<int> OpenPorts = [];
    }

    private sealed class Device
    {
        public State State;
        public List<Address> Addresses = new();
        public DateTimeOffset FirstSeen, LastSeen, ConnectedAt;
        public bool IsBaseline;
        public string? HostName;
    }

    private readonly object gate = new();
    private readonly Dictionary<MacAddress, Device> devices = new();
    private bool baseline;

    public DeviceTracker(IEnumerable<DeviceRecord> known, bool firstRun)
    {
        baseline = firstRun;
        foreach (var r in known)
        {
            if (!MacAddress.TryParse(r.Mac, out var mac) || !mac.IsUnicastDevice) continue;
            var d = new Device
            {
                State = State.Restored,
                FirstSeen = r.FirstSeen,
                LastSeen = r.LastSeen,
                ConnectedAt = r.ConnectedAt,
                IsBaseline = r.IsBaseline,
                HostName = r.HostName,
            };
            foreach (var text in r.Addresses)
            {
                if (IPAddress.TryParse(text, out var ip) && ip.AddressFamily == AddressFamily.InterNetwork
                    && d.Addresses.All(a => !a.Ip.Equals(ip)))
                    d.Addresses.Add(new Address(ip));
            }
            devices[mac] = d;
        }
    }

    public bool Observe(MacAddress mac, IPAddress ip, DateTimeOffset now)
    {
        if (!mac.IsUnicastDevice || ip.AddressFamily != AddressFamily.InterNetwork) return false;
        lock (gate)
        {
            var changed = TakeAddressFromOthers(mac, ip);

            if (!devices.TryGetValue(mac, out var d))
            {
                d = new Device
                {
                    State = State.Online, FirstSeen = now, LastSeen = now, ConnectedAt = now, IsBaseline = baseline,
                };
                d.Addresses.Add(new Address(ip) { Seen = true });
                devices[mac] = d;
                return true;
            }

            var address = d.Addresses.Find(a => a.Ip.Equals(ip));
            var reconnected = d.State == State.Disconnected;
            // 최초 실행 첫 바퀴에서 한 장치의 두 번째 IP가 보이는 것은 새 접속이 아니다
            var newAddress = address is null && !(baseline && d.IsBaseline && d.State == State.Online);

            // 끊겼던 장치가 다른 IP로 돌아오면 옛 IP는 이미 쓸모가 없다
            if (reconnected && address is null) d.Addresses.Clear();

            if (address is null)
            {
                address = new Address(ip);
                d.Addresses.Insert(0, address);
                changed = true;
            }
            else if (reconnected)
            {
                d.Addresses.Remove(address);
                d.Addresses.Insert(0, address);
            }

            var brief = now - d.LastSeen < BriefAbsence;
            if ((reconnected && !brief) || newAddress)
            {
                d.ConnectedAt = now;
                d.IsBaseline = false;
                changed = true;
            }

            if (d.State != State.Online)
            {
                d.State = State.Online;
                changed = true;
            }

            address.Misses = 0;
            address.Seen = true;
            d.LastSeen = now;
            return changed;
        }
    }

    // 주소 하나는 한 장치만 쓴다. DHCP가 다시 나눠 준 주소가 옛 장치에 남지 않게 한다
    private bool TakeAddressFromOthers(MacAddress mac, IPAddress ip)
    {
        var changed = false;
        foreach (var (other, d) in devices)
        {
            if (other == mac || d.Addresses.RemoveAll(a => a.Ip.Equals(ip)) == 0) continue;
            if (d.Addresses.Count == 0) d.State = State.Disconnected;
            changed = true;
        }
        return changed;
    }

    /// <summary>
    /// 계속 확인하던 주소가 응답하지 않는다. since 뒤에 다른 길로 응답이 왔으면 버린다. 바뀌었으면 true.
    /// </summary>
    public bool Lose(MacAddress mac, IPAddress ip, DateTimeOffset since)
    {
        lock (gate)
        {
            if (!devices.TryGetValue(mac, out var d) || d.State != State.Online || d.LastSeen >= since
                || d.Addresses.Find(a => a.Ip.Equals(ip)) is not { } address) return false;
            address.Misses = MissLimit;
            if (d.Addresses.All(a => a.Misses >= MissLimit)) d.State = State.Disconnected; // 마지막 IP는 남긴다
            else d.Addresses.Remove(address);
            return true;
        }
    }

    public bool CompleteSweep(IReadOnlyList<ScanTarget> completed, DateTimeOffset now)
    {
        if (completed.Count == 0) return false;
        lock (gate)
        {
            baseline = false;
            var changed = false;
            foreach (var d in devices.Values)
            {
                if (d.State == State.Disconnected) continue;
                foreach (var a in d.Addresses)
                {
                    // 훑지 않은 대역(어댑터 해제 등)의 주소는 실패로 세지 않는다
                    if (!a.Seen && completed.Any(t => Subnet.IsSwept(t, a.Ip)))
                        a.Misses = Math.Min(a.Misses + 1, MissLimit);
                    a.Seen = false;
                }

                if (d.Addresses.Count > 0 && d.Addresses.All(a => a.Misses >= MissLimit))
                {
                    // 마지막 IP는 남겨 둔다. 복원 상태의 장치는 화면상 이미 끊긴 상태라 바뀌는 것이 없다
                    changed |= d.State == State.Online;
                    d.State = State.Disconnected;
                }
                else if (d.State == State.Online)
                {
                    changed |= d.Addresses.RemoveAll(a => a.Misses >= MissLimit) > 0;
                }
            }
            return changed;
        }
    }

    /// <summary>접속 시각이 늦은 것부터.</summary>
    public IReadOnlyList<DeviceView> Snapshot()
    {
        lock (gate)
        {
            return devices
                .OrderByDescending(p => p.Value.ConnectedAt).ThenBy(p => p.Key.Value)
                .Select(p => new DeviceView(p.Key, p.Value.Addresses.Select(a => a.Ip).ToArray(), p.Value.FirstSeen,
                    p.Value.LastSeen, p.Value.ConnectedAt, p.Value.State == State.Online, p.Value.IsBaseline,
                    p.Value.HostName, p.Value.Addresses.FirstOrDefault()?.OpenPorts,
                    p.Value.State == State.Restored))
                .ToArray();
        }
    }

    /// <summary>이름을 바꾼다. 묻는 사이에 주소가 다른 장치로 넘어갔으면 버린다. 바뀌었으면 true.</summary>
    public bool SetHostName(MacAddress mac, IPAddress ip, string name)
    {
        lock (gate)
        {
            if (!devices.TryGetValue(mac, out var d) || d.HostName == name || d.Addresses.All(a => !a.Ip.Equals(ip))) return false;
            d.HostName = name;
            return true;
        }
    }

    /// <summary>그 주소에서 열린 포트를 기록한다. 바뀌었으면 true.</summary>
    public bool SetOpenPorts(MacAddress mac, IPAddress ip, IReadOnlyList<int> ports)
    {
        lock (gate)
        {
            if (!devices.TryGetValue(mac, out var d) || d.Addresses.Find(a => a.Ip.Equals(ip)) is not { } address
                || address.OpenPorts.SequenceEqual(ports)) return false;
            address.OpenPorts = ports.ToArray();
            return true;
        }
    }

    public bool Remove(MacAddress mac)
    {
        lock (gate)
        {
            return devices.TryGetValue(mac, out var d) && d.State != State.Online && devices.Remove(mac);
        }
    }

    public List<DeviceRecord> Export()
    {
        lock (gate)
        {
            return devices.Select(p => new DeviceRecord
            {
                Mac = p.Key.ToString(),
                Addresses = p.Value.Addresses.Select(a => a.Ip.ToString()).ToList(),
                FirstSeen = p.Value.FirstSeen,
                LastSeen = p.Value.LastSeen,
                ConnectedAt = p.Value.ConnectedAt,
                IsBaseline = p.Value.IsBaseline,
                HostName = p.Value.HostName,
            }).ToList();
        }
    }
}
