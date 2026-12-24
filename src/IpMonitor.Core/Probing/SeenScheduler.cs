using System.Diagnostics;
using System.Net;

namespace IpMonitor.Core.Probing;

/// <summary>
/// 응답한 장치에 추가로 물을 때를 정한다. OnSeen은 바퀴마다 작업 스레드에서 불리므로 바로 돌아온다.
/// ask가 true를 돌려주면 refresh 뒤에, 아니면 retry에 적힌 간격으로 다시 묻는다(마지막 간격을 되풀이한다).
/// </summary>
public sealed class SeenScheduler(Func<MacAddress, IPAddress, CancellationToken, Task<bool>> ask,
    TimeSpan refresh, IReadOnlyList<TimeSpan> retry) : IDisposable
{
    private sealed class Entry
    {
        public DateTimeOffset Due;
        public int Misses;
        public bool Busy;
        public bool Again;
    }

    private readonly Dictionary<(MacAddress, IPAddress), Entry> entries = new();
    private readonly SemaphoreSlim slots = new(8); // 시작할 때 모든 장치에 한꺼번에 묻지 않는다
    private readonly CancellationTokenSource stop = new();

    /// <param name="connected">새로 접속했거나 주소가 바뀌었으면 true. 기다리던 시간을 무시하고 바로 묻는다.</param>
    public void OnSeen(MacAddress mac, IPAddress ip, bool connected, DateTimeOffset now)
    {
        Entry entry;
        lock (entries)
        {
            if (!entries.TryGetValue((mac, ip), out entry!)) entries[(mac, ip)] = entry = new Entry { Due = now };
            if (connected) (entry.Due, entry.Misses) = (now, 0);
            if (entry.Busy || now < entry.Due || stop.IsCancellationRequested) return;
            entry.Busy = true;
        }
        _ = AskAsync(mac, ip, entry, now);
    }

    /// <summary>모든 항목이 다음 OnSeen에서 바로 묻게 한다. 묻는 중인 것은 끝난 뒤 한 번 더 묻는다.</summary>
    public void Reset()
    {
        lock (entries)
        {
            foreach (var entry in entries.Values)
            {
                (entry.Due, entry.Misses) = (DateTimeOffset.MinValue, 0);
                entry.Again = entry.Busy;
            }
        }
    }

    private async Task AskAsync(MacAddress mac, IPAddress ip, Entry entry, DateTimeOffset now)
    {
        var done = false;
        try
        {
            await slots.WaitAsync(stop.Token).ConfigureAwait(false);
            try { done = await ask(mac, ip, stop.Token).ConfigureAwait(false); }
            finally { slots.Release(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            Debug.WriteLine($"Device lookup failed: {e.Message}");
        }

        lock (entries)
        {
            entry.Busy = false;
            if (entry.Again) (entry.Again, entry.Due, entry.Misses) = (false, now, 0);
            else if (done) (entry.Due, entry.Misses) = (now + refresh, 0);
            else entry.Due = now + retry[Math.Min(entry.Misses++, retry.Count - 1)];
        }
    }

    public void Dispose() => stop.Cancel();
}
