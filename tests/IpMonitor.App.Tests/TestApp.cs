using Avalonia;
using Avalonia.Headless;
using IpMonitor.App.Tests;

[assembly: AvaloniaTestApplication(typeof(TestAppBuilder))]

namespace IpMonitor.App.Tests;

public static class TestAppBuilder
{
    // 데스크톱 수명 주기가 아니므로 App은 테마만 올리고 창이나 스캔을 만들지 않는다
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<IpMonitor.App.App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}
