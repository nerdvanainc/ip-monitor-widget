using IpMonitor.Core.Pinging;

namespace IpMonitor.Core.Tests;

public class PingStatsTests
{
    private static PingSample S(double? ms) => new(DateTimeOffset.UnixEpoch, ms, ms is null ? "timeout" : null);

    [Fact]
    public void Accumulates_loss_and_min_avg_max()
    {
        var p = new PingStats();
        Assert.Equal(0, p.LossPercent);
        Assert.Null(p.Min);
        foreach (var ms in new double?[] { 4, null, 2, 6 }) p.Add(S(ms));
        Assert.Equal(4, p.Sent);
        Assert.Equal(3, p.Received);
        Assert.Equal(25, p.LossPercent);
        Assert.Equal(2, p.Min);
        Assert.Equal(4, p.Avg);
        Assert.Equal(6, p.Max);
        Assert.Equal(6, p.Last);
        p.Add(S(null));
        Assert.Null(p.Last);
    }

    [Fact]
    public void Keeps_only_60_recent_samples_but_counts_all()
    {
        var p = new PingStats();
        for (var i = 1; i <= 70; i++) p.Add(S(i));
        Assert.Equal(60, p.Recent.Count);
        Assert.Equal(11, p.Recent[0].Ms);
        Assert.Equal(70, p.Sent);
        Assert.Equal(1, p.Min);
    }

    [Fact]
    public void Reset_clears_everything()
    {
        var p = new PingStats();
        p.Add(S(1));
        p.Reset();
        Assert.Equal(0, p.Sent);
        Assert.Equal(0, p.Received);
        Assert.Null(p.Avg);
        Assert.Null(p.Last);
        Assert.Empty(p.Recent);
    }
}
