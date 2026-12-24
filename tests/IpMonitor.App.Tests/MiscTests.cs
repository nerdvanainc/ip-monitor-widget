using Avalonia;
using IpMonitor.App.Services;

namespace IpMonitor.App.Tests;

public class MiscTests
{
    private static readonly ScreenArea Primary = new(new PixelRect(0, 0, 1920, 1040), 1.0);

    [Fact]
    public void First_start_goes_to_the_top_right()
    {
        var b = WindowPlacement.Resolve(null, null, null, null, [Primary]);
        Assert.Equal(new PixelPoint(1920 - 380 - 16, 16), b.Position);
        Assert.Equal((380d, 420d), (b.Width, b.Height));
    }

    [Fact]
    public void Saved_position_is_kept_when_visible_and_pulled_back_when_not()
    {
        Assert.Equal(new PixelPoint(100, 200), WindowPlacement.Resolve(100, 200, 400, 500, [Primary]).Position);
        var lost = WindowPlacement.Resolve(5000, 3000, 400, 500, [Primary]).Position;
        Assert.Equal(new PixelPoint(1920 - 400, 1040 - 500), lost);
    }

    [Fact]
    public void Options_are_validated()
    {
        Assert.True(AppOptions.TryParse(["--demo", "--screenshot", "out", "--lang", "ko"], out var o));
        Assert.Equal(("ko", "out", true), (o.Language, o.ScreenshotFolder, o.Demo));
        Assert.False(AppOptions.TryParse(["--screenshot", "out"], out _));
        Assert.False(AppOptions.TryParse(["--demo", "--lang", "fr"], out _));
        Assert.True(AppOptions.TryParse(["--quit"], out var q));
        Assert.True(q.Quit);
    }

    [Fact]
    public void Data_folder_can_be_redirected()
    {
        Assert.Equal("x", AppPaths.Resolve("x", "base"));
        Assert.Equal(Path.Combine("base", "IpMonitorWidget"), AppPaths.Resolve("", "base"));
    }

    [Fact]
    public void Crash_log_is_appended()
    {
        var path = Path.Combine(Path.GetTempPath(), "ipm-crash-" + Guid.NewGuid().ToString("N"), "crash.log");
        try
        {
            Assert.True(CrashLog.Write(path, "test", new InvalidOperationException("boom"), DateTimeOffset.UnixEpoch));
            Assert.Contains("boom", File.ReadAllText(path));
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, true);
        }
    }
}
