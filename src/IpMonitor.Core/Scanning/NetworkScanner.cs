using System.Diagnostics;
using System.Net;

namespace IpMonitor.Core.Scanning;

/// <summary>
/// 조정 스레드 하나와 작업 스레드 여러 개로 대역을 반복해서 훑는다.
/// ARP 호출은 몇 초씩 막히므로 스레드 풀을 쓰지 않고, 종료할 때도 기다리지 않는다.
/// </summary>
public sealed class NetworkScanner : IDisposable
{
    private const int MinThreads = 16, MaxThreads = 256;
    private const int StackSize = 128 * 1024;

    private readonly record struct Job(ScanTarget Target, IPAddress Address);

    private sealed class Sweep(Job[] jobs)
    {
        public readonly Job[] Jobs = jobs;
        public readonly CancellationTokenSource Cancel = new();
        public readonly HashSet<ScanTarget> Failed = new(ReferenceEqualityComparer.Instance);
        public readonly HashSet<(string, IPAddress)> Responded = new();
        public string? Error;
        public int Next;
        public int Remaining = jobs.Length;
        public volatile bool Aborted;
    }

    private readonly INetworkInterfaces nics;
    private readonly IArpProber arp;
    private readonly Func<IReadOnlyList<ScanTarget>, IReadOnlyList<ScanTarget>> select;
    private readonly TimeSpan pause;
    private readonly TimeProvider time;

    // 아래 필드는 모두 gate로 보호한다
    private readonly object gate = new();
    private Sweep? current;
    private bool rescan;
    private bool pauseElapsed;
    private bool started;
    private volatile bool disposed;
    private int threads;
    private int workers;

    // 조정 스레드만 쓴다
    private HashSet<(string, IPAddress)> responders = new();
    private TimeSpan? lastSweep;

    public NetworkScanner(INetworkInterfaces nics, IArpProber arp, Func<IReadOnlyList<ScanTarget>, IReadOnlyList<ScanTarget>> select,
        int threads = 128, TimeSpan? pause = null, TimeProvider? time = null)
    {
        this.nics = nics;
        this.arp = arp;
        this.select = select;
        this.threads = Math.Clamp(threads, MinThreads, MaxThreads);
        this.pause = pause ?? TimeSpan.FromSeconds(1);
        this.time = time ?? TimeProvider.System;
    }

    public event Action<MacAddress, IPAddress, DateTimeOffset>? DeviceSeen;
    public event Action<IReadOnlyList<ScanTarget>, DateTimeOffset>? SweepCompleted;
    public event Action<ScanStatus>? StatusChanged;

    /// <summary>작업 스레드 수. 다음 바퀴부터 적용한다.</summary>
    public int Threads
    {
        get { lock (gate) return threads; }
        set { lock (gate) threads = Math.Clamp(value, MinThreads, MaxThreads); }
    }

    /// <summary>시험용: 마지막 바퀴의 탐색 순서.</summary>
    internal IReadOnlyList<IPAddress> LastOrder { get; private set; } = [];

    public void Start()
    {
        lock (gate)
        {
            if (started || disposed) return;
            started = true;
        }
        nics.Changed += RequestRescan;
        new Thread(Coordinate) { IsBackground = true, Name = "scan-coordinator" }.Start();
    }

    public void RequestRescan()
    {
        Sweep? aborted;
        lock (gate)
        {
            if (disposed) return;
            rescan = true;
            aborted = current;
            if (aborted is not null) aborted.Aborted = true;
            Monitor.PulseAll(gate);
        }
        Cancel(aborted);
    }

    public void Dispose()
    {
        Sweep? aborted;
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            aborted = current;
            if (aborted is not null) aborted.Aborted = true;
            Monitor.PulseAll(gate);
        }
        nics.Changed -= RequestRescan;
        Cancel(aborted);
    }

    // 취소 콜백은 프로버의 코드라서 gate 밖에서 부르고 예외를 삼킨다
    private static void Cancel(Sweep? sweep)
    {
        try { sweep?.Cancel.Cancel(); }
        catch (AggregateException e) { Debug.WriteLine($"Scan cancel callback failed: {e.Message}"); }
    }

    private void Coordinate()
    {
        while (!disposed)
        {
            try
            {
                RunOnce();
            }
            catch (Exception e)
            {
                // 여기서 새는 예외는 프로세스를 죽인다. 상태로 알리고 쉬었다가 다시 한다
                Report(new ScanStatus(ScanState.Error, [], false, lastSweep, e.Message));
                Rest();
            }
        }
    }

    private void RunOnce()
    {
        lock (gate) rescan = false;

        var all = nics.GetTargets();
        var targets = select(all);
        if (targets.Count == 0)
        {
            Report(new ScanStatus(ScanState.NoNetwork, targets, false, lastSweep, null));
            Rest();
            return;
        }

        var jobs = BuildJobs(all, targets, out var truncated);
        LastOrder = jobs.Select(j => j.Address).ToArray();
        Report(new ScanStatus(ScanState.Scanning, targets, truncated, lastSweep, null));

        var sweep = new Sweep(jobs);
        var start = time.GetTimestamp();
        lock (gate)
        {
            // 대상을 읽는 사이에 다시 훑기 요청이 왔으면 처음부터
            if (rescan || disposed) return;
            current = sweep;
            StartWorkers();
            Monitor.PulseAll(gate);
            while (sweep.Remaining > 0 && !sweep.Aborted) Monitor.Wait(gate);
            current = null;
        }

        if (sweep.Aborted)
        {
            lock (gate) responders.UnionWith(sweep.Responded);
            return;
        }

        responders = sweep.Responded;
        lastSweep = time.GetElapsedTime(start);
        var completed = targets.Where(t => !sweep.Failed.Contains(t)).ToArray();
        if (completed.Length > 0) Raise(SweepCompleted, h => h(completed, time.GetLocalNow()));
        Report(new ScanStatus(completed.Length > 0 ? ScanState.Idle : ScanState.Error, targets, truncated, lastSweep, sweep.Error));
        Rest();
    }

    private Job[] BuildJobs(IReadOnlyList<ScanTarget> all, IReadOnlyList<ScanTarget> targets, out bool truncated)
    {
        truncated = false;
        // 선택하지 않은 어댑터의 주소도 내 PC이므로 뺀다
        var own = all.Concat(targets).Select(t => t.LocalAddress).ToHashSet();
        var unique = new HashSet<(string, IPAddress)>();
        var jobs = new List<Job>();
        foreach (var target in targets)
        {
            var hosts = Subnet.Hosts(target, out var cut);
            truncated |= cut;
            foreach (var ip in hosts)
                if (!own.Contains(ip) && unique.Add((target.InterfaceId, ip)))
                    jobs.Add(new Job(target, ip));
        }
        // 지난번에 응답한 주소를 먼저 훑어 화면이 빨리 채워지게 한다
        return jobs.OrderBy(j => responders.Contains((j.Target.InterfaceId, j.Address)) ? 0 : 1).ToArray();
    }

    // 쉬는 시간이 지나거나, 다시 훑기 요청이나 종료가 올 때까지 기다린다
    private void Rest()
    {
        lock (gate) pauseElapsed = false;
        using var timer = time.CreateTimer(_ =>
        {
            lock (gate)
            {
                pauseElapsed = true;
                Monitor.PulseAll(gate);
            }
        }, null, pause, Timeout.InfiniteTimeSpan);
        lock (gate)
        {
            while (!pauseElapsed && !rescan && !disposed) Monitor.Wait(gate);
        }
    }

    // gate를 잡은 상태에서 부른다
    private void StartWorkers()
    {
        while (workers < threads)
        {
            new Thread(Work, StackSize) { IsBackground = true, Name = "scan-worker" }.Start();
            workers++;
        }
    }

    private void Work()
    {
        while (true)
        {
            Sweep sweep;
            Job job;
            lock (gate)
            {
                while (true)
                {
                    if (disposed || workers > threads)
                    {
                        workers--;
                        return;
                    }
                    if (current is { Aborted: false } s && s.Next < s.Jobs.Length)
                    {
                        sweep = s;
                        job = s.Jobs[s.Next++];
                        break;
                    }
                    Monitor.Wait(gate);
                }
            }
            Probe(sweep, job);
        }
    }

    private void Probe(Sweep sweep, Job job)
    {
        MacAddress? mac = null;
        Exception? failure = null;
        try
        {
            mac = arp.Resolve(job.Target, job.Address, sweep.Cancel.Token);
        }
        catch (Exception e)
        {
            failure = e;
        }

        // 끊긴 바퀴의 늦은 응답은 버린다
        if (sweep.Aborted) return;

        if (mac is { } found)
        {
            lock (gate) sweep.Responded.Add((job.Target.InterfaceId, job.Address));
            var now = time.GetLocalNow();
            Raise(DeviceSeen, h => h(found, job.Address, now));
        }

        // 알림을 마친 뒤에 줄여야 SweepCompleted가 모든 DeviceSeen 뒤에 온다
        lock (gate)
        {
            if (failure is not null)
            {
                sweep.Failed.Add(job.Target);
                sweep.Error = failure.Message;
            }
            if (--sweep.Remaining == 0) Monitor.PulseAll(gate);
        }
    }

    private void Report(ScanStatus status) => Raise(StatusChanged, h => h(status));

    // 구독자 하나의 예외가 스레드를 죽이거나 다른 구독자를 건너뛰게 하지 않는다
    private void Raise<T>(T? handlers, Action<T> invoke) where T : Delegate
    {
        if (handlers is null) return;
        foreach (var handler in handlers.GetInvocationList())
        {
            if (disposed) return;
            try { invoke((T)handler); }
            catch (Exception e) { Debug.WriteLine($"Scan subscriber failed: {e.Message}"); }
        }
    }
}
