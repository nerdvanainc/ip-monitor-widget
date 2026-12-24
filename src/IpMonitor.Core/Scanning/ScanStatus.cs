namespace IpMonitor.Core.Scanning;

public enum ScanState { Idle, Scanning, NoNetwork, Error }

/// <summary>LastSweep은 마지막으로 끝까지 돈 바퀴의 소요 시간이다.</summary>
public sealed record ScanStatus(ScanState State, IReadOnlyList<ScanTarget> Targets, bool Truncated, TimeSpan? LastSweep, string? Error);
