using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text;
using IpMonitor.Core.Storage;
using IpMonitor.Core.Tracking;

namespace IpMonitor.Core.History;

public enum HistoryEvent
{
    Connected,
    Disconnected,
    Address,
    Started,
}

/// <summary>이력 한 줄. Started는 위젯을 켠 표시라 Mac이 없고 Ip가 비어 있다.</summary>
public sealed record HistoryEntry(DateTimeOffset Time, MacAddress? Mac, HistoryEvent Event, string Ip)
{
    public static HistoryEntry Startup(DateTimeOffset time) => new(time, null, HistoryEvent.Started, "");

    /// <summary>적을 것이 없으면 null. 위젯을 켤 때 이미 접속해 있던 장치는 사건이 아니다.</summary>
    public static HistoryEntry? FromChange(ConnectionChange change, DateTimeOffset time)
        => change.AtStartup ? null : new(time, change.Device.Mac,
            change.Moved ? HistoryEvent.Address : change.Connected ? HistoryEvent.Connected : HistoryEvent.Disconnected,
            change.Device.Addresses.Count > 0 ? change.Device.Addresses[0].ToString() : "");
}

/// <summary>
/// 접속 이력을 CSV(time,mac,event,ip)에 덧붙인다. 쓰기는 화면 스레드를 막지 않게 뒤에서 한다.
/// 여러 스레드에서 불러도 된다. 경로가 null이면 메모리에만 둔다.
/// </summary>
public sealed class HistoryStore(string? path, TimeProvider time)
{
    private const int Capacity = 20_000;
    private static readonly TimeSpan Retention = TimeSpan.FromDays(90);
    private static readonly string[] EventNames = ["connected", "disconnected", "address", "started"];
    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly object gate = new();  // 목록과 대기열
    private readonly object file = new();  // 파일 접근. gate보다 먼저 잡는다
    private readonly Queue<HistoryEntry> entries = new();
    private readonly Queue<HistoryEntry> pending = new();
    private Task writer = Task.CompletedTask;
    private bool writing;

    /// <summary>파일을 읽고 오래된 줄을 지운다. 읽지 못하면 파일을 건드리지 않는다.</summary>
    public void Load()
    {
        if (path is null) return;
        lock (file)
        {
            var kept = new Queue<HistoryEntry>();
            var trimmed = false;
            var cutoff = time.GetUtcNow() - Retention;
            try
            {
                if (!File.Exists(path)) return;
                foreach (var line in File.ReadLines(path))
                {
                    if (Parse(line) is not { } entry) continue;
                    if (entry.Time < cutoff) trimmed = true;
                    else trimmed |= Keep(kept, entry);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
            {
                Debug.WriteLine($"History read failed: {e.Message}");
                return;
            }

            if (trimmed) Rewrite(path, kept);
            lock (gate)
            {
                entries.Clear();
                foreach (var entry in kept.Concat(pending)) Keep(entries, entry);
            }
        }
    }

    public void Append(HistoryEntry entry)
    {
        lock (gate)
        {
            Keep(entries, entry);
            if (path is null) return;
            Keep(pending, entry);
            StartWriter();
        }
    }

    /// <summary>그 장치의 사건과 위젯 시작 표시. 최근 것부터.</summary>
    public IReadOnlyList<HistoryEntry> For(MacAddress mac)
    {
        lock (gate) return entries.Where(e => e.Event == HistoryEvent.Started || e.Mac == mac).Reverse().ToArray();
    }

    /// <summary>쓰기를 기다린다. 시간 안에 모두 쓰면 true. 실패해 남은 것은 다시 써 본다.</summary>
    public bool Flush(TimeSpan timeout)
    {
        Task current;
        lock (gate)
        {
            if (pending.Count > 0) StartWriter();
            current = writer;
        }
        if (!current.Wait(timeout)) return false;
        lock (gate) return pending.Count == 0;
    }

    // 넘친 오래된 것을 버렸으면 true
    private static bool Keep(Queue<HistoryEntry> queue, HistoryEntry entry)
    {
        queue.Enqueue(entry);
        if (queue.Count <= Capacity) return false;
        queue.Dequeue();
        return true;
    }

    // gate를 잡고 부른다
    private void StartWriter()
    {
        if (writing) return;
        writing = true;
        writer = Task.Run(Drain);
    }

    private void Drain()
    {
        while (true)
        {
            lock (file)
            {
                HistoryEntry[] batch;
                lock (gate)
                {
                    if (pending.Count == 0)
                    {
                        writing = false;
                        return;
                    }
                    batch = pending.ToArray();
                }

                try { Write(path!, batch); }
                catch (Exception e)
                {
                    // 대기열에 남겨 두고 다음에 다시 쓴다
                    Debug.WriteLine($"History write failed: {e.Message}");
                    lock (gate) writing = false;
                    return;
                }

                lock (gate)
                {
                    // 쓰는 동안 넘쳐서 이미 버린 것은 건너뛴다
                    foreach (var entry in batch)
                        if (pending.TryPeek(out var head) && ReferenceEquals(head, entry)) pending.Dequeue();
                }
            }
        }
    }

    private static void Write(string path, IEnumerable<HistoryEntry> batch)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var stream = new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
        var text = new StringBuilder();
        // 쓰다 만 줄 뒤에 이어 붙이면 새 줄까지 깨진다
        if (stream.Length > 0)
        {
            stream.Seek(-1, SeekOrigin.End);
            if (stream.ReadByte() != '\n') text.Append('\n');
        }
        stream.Seek(0, SeekOrigin.End);
        foreach (var entry in batch) text.Append(Format(entry)).Append('\n');
        stream.Write(Utf8.GetBytes(text.ToString()));
    }

    private static void Rewrite(string path, IEnumerable<HistoryEntry> kept)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Write(temp, kept);
            FileUtil.ReplaceAtomic(temp, path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // 정리하지 못해도 원본은 그대로다. 다음에 켤 때 다시 한다
            Debug.WriteLine($"History trim failed: {e.Message}");
            try { File.Delete(temp); }
            catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
        }
    }

    private static string Format(HistoryEntry e)
        => string.Create(CultureInfo.InvariantCulture, $"{e.Time:O},{e.Mac},{EventNames[(int)e.Event]},{e.Ip}");

    private static HistoryEntry? Parse(string line)
    {
        var f = line.Split(',');
        if (f.Length != 4 || !DateTimeOffset.TryParseExact(f[0], "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var at))
            return null;
        var kind = (HistoryEvent)Array.IndexOf(EventNames, f[2]);
        if (kind == HistoryEvent.Started) return HistoryEntry.Startup(at);
        if (!Enum.IsDefined(kind) || !MacAddress.TryParse(f[1], out var mac) || (f[3].Length > 0 && !IPAddress.TryParse(f[3], out _)))
            return null;
        return new HistoryEntry(at, mac, kind, f[3]);
    }
}
