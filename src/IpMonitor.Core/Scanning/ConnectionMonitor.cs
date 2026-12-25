using System.Diagnostics;
using System.Net;

namespace IpMonitor.Core.Scanning;

/// <summary>계속 확인할 주소 하나.</summary>
public readonly record struct WatchItem(ScanTarget Target, IPAddress Address, MacAddress Mac);

/// <summary>
/// 접속된 장치만 짧은 주기로 확인해 끊김을 빨리 찾는다. 새 장치는 NetworkScanner가 찾는다.
/// 응답이 없으면 곧바로 한 번 더 묻고, 두 번 모두 없으면 끊긴 것으로 본다.
/// Windows의 ARP 조회는 한 번에 약 3초 동안 여러 번 묻고 나서 실패하므로 두 번이면 충분하다.
/// 여러 장치가 함께 조용해지면 장치가 아니라 Wi-Fi가 잠시 멈춘 것일 수 있어 더 기다린다.
/// 실측에서 공유기는 계속 답하는데 Wi-Fi 장치들만 5~13초씩 함께 답하지 않는 때가 있었다.
/// </summary>
public sealed class ConnectionMonitor : IDisposable
{
    private const int MissLimit = 2, MaxWorkers = 32;
    private const int StackSize = 128 * 1024;

    private sealed class Entry(WatchItem item)
    {
        public WatchItem Item = item;
        public long Due;
        public int Misses;
        public long FirstMiss;
        public DateTimeOffset FirstMissAt;
        public long Recovered; // 답하지 않다가 다시 답한 때
        public bool Busy;
    }

    private readonly IArpProber arp;
    private readonly Func<IReadOnlyList<WatchItem>> source;
    private readonly TimeSpan interval, tick, patience;
    private readonly object gate = new();
    private readonly Dictionary<(string, IPAddress), Entry> entries = new();
    private readonly Dictionary<string, long> answered = new(); // 어댑터별 마지막 응답
    private readonly Queue<Entry> queue = new();
    private readonly CancellationTokenSource cancel = new();
    private int workers, idle;
    private volatile bool disposed;

    /// <param name="source">지금 확인할 주소. 확인 스레드에서 자주 부른다.</param>
    /// <param name="patience">여러 장치가 함께 조용할 때 끊긴 것으로 보기까지 기다리는 시간. 기본 30초.</param>
    public ConnectionMonitor(IArpProber arp, Func<IReadOnlyList<WatchItem>> source, TimeSpan? interval = null,
        TimeSpan? patience = null)
    {
        this.arp = arp;
        this.source = source;
        this.interval = interval ?? TimeSpan.FromSeconds(2);
        tick = this.interval / 8;
        this.patience = patience ?? TimeSpan.FromSeconds(30);
    }

    public event Action<MacAddress, IPAddress, DateTimeOffset>? DeviceSeen;
    /// <summary>끊긴 장치. 시각은 처음 응답하지 않은 확인을 시작한 때다.</summary>
    public event Action<MacAddress, IPAddress, DateTimeOffset>? DeviceLost;

    public void Start() => new Thread(Coordinate) { IsBackground = true, Name = "watch-coordinator" }.Start();

    private void Coordinate()
    {
        while (!cancel.Token.WaitHandle.WaitOne(tick))
        {
            try { Schedule(source()); }
            catch (Exception e) { Debug.WriteLine($"Watch list failed: {e.Message}"); }
        }
    }

    private void Schedule(IReadOnlyList<WatchItem> items)
    {
        lock (gate)
        {
            var wanted = new HashSet<(string, IPAddress)>();
            foreach (var item in items)
            {
                var key = (item.Target.InterfaceId, item.Address);
                if (!wanted.Add(key)) continue;
                if (!entries.TryGetValue(key, out var entry) || entry.Item.Mac != item.Mac) entries[key] = entry = new Entry(item);
                entry.Item = item;
                if (entry.Busy || Stopwatch.GetTimestamp() < entry.Due) continue;
                entry.Busy = true;
                queue.Enqueue(entry);
            }
            foreach (var key in entries.Keys.Where(k => !wanted.Contains(k)).ToList()) entries.Remove(key);

            // ARP 조회는 몇 초씩 막히므로 스레드 풀을 쓰지 않고, 모자랄 때만 늘린다
            for (var need = queue.Count - idle; need > 0 && workers < MaxWorkers; need--, workers++)
                new Thread(Work, StackSize) { IsBackground = true, Name = "watch-worker" }.Start();
            Monitor.PulseAll(gate);
        }
    }

    private void Work()
    {
        while (true)
        {
            Entry entry;
            lock (gate)
            {
                idle++;
                while (queue.Count == 0 && !disposed) Monitor.Wait(gate);
                idle--;
                if (disposed) return;
                entry = queue.Dequeue();
            }
            Check(entry);
        }
    }

    private void Check(Entry entry)
    {
        var item = entry.Item;
        var started = Stopwatch.GetTimestamp();
        var startedAt = TimeProvider.System.GetLocalNow();
        MacAddress? mac = null;
        var failed = false;
        try { mac = arp.Resolve(item.Target, item.Address, cancel.Token); }
        catch (Exception e)
        {
            // 어댑터 쪽 문제다. 장치가 끊긴 것으로 세지 않는다
            failed = true;
            Debug.WriteLine($"Watch probe failed: {e.Message}");
        }
        if (disposed) return;

        DateTimeOffset? lostSince = null;
        lock (gate)
        {
            entry.Busy = false;
            entry.Due = Stopwatch.GetTimestamp() + (long)(interval.TotalSeconds * Stopwatch.Frequency);
            if (mac is not null || failed)
            {
                if (entry.Misses > 0) entry.Recovered = Stopwatch.GetTimestamp();
                entry.Misses = 0;
                if (mac is not null) answered[item.Target.InterfaceId] = Stopwatch.GetTimestamp();
            }
            else
            {
                if (entry.Misses++ == 0) (entry.FirstMiss, entry.FirstMissAt) = (started, startedAt);
                if (entry.Misses < MissLimit) entry.Due = 0;
                // 그사이 같은 어댑터에서 답한 장치가 하나도 없으면 내 PC의 연결 문제일 수 있다. 전체 스캔의 판정에 맡긴다
                else if (answered.TryGetValue(item.Target.InterfaceId, out var at) && at > entry.FirstMiss
                    && (Stopwatch.GetElapsedTime(entry.FirstMiss) >= patience || !SilentTogether(entry, started)))
                    lostSince = entry.FirstMissAt;
            }
        }
        if (mac is { } found) Raise(DeviceSeen, found, item.Address, TimeProvider.System.GetLocalNow());
        else if (lostSince is { } since) Raise(DeviceLost, item.Mac, item.Address, since);
    }

    // 같은 어댑터의 다른 장치도 비슷한 때 조용해졌으면 true.
    // 그 장치가 다시 답했더라도 이번 확인을 시작한 뒤라면, 이번 실패는 함께 조용하던 때의 것일 수 있다
    private bool SilentTogether(Entry entry, long started)
    {
        foreach (var other in entries.Values)
        {
            // 주소가 여러 개인 장치 하나를 여러 장치로 세지 않는다
            if (other.Item.Mac == entry.Item.Mac || other.Item.Target.InterfaceId != entry.Item.Target.InterfaceId) continue;
            if (other.Misses == 0 && other.Recovered <= started) continue;
            if (Stopwatch.GetElapsedTime(other.FirstMiss, entry.FirstMiss).Duration() <= interval * 2) return true;
        }
        return false;
    }

    private static void Raise(Action<MacAddress, IPAddress, DateTimeOffset>? handler, MacAddress mac, IPAddress ip, DateTimeOffset at)
    {
        try { handler?.Invoke(mac, ip, at); }
        catch (Exception e) { Debug.WriteLine($"Watch subscriber failed: {e.Message}"); }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            Monitor.PulseAll(gate);
        }
        cancel.Cancel();
    }
}
