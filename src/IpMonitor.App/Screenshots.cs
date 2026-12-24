using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;

namespace IpMonitor.App;

/// <summary>--demo --screenshot: 창들을 PNG로 그리고 끝낸다.</summary>
internal static class Screenshots
{
    private const double Scale = 1.5;

    public static async Task RunAsync(AppShell shell, string folder)
    {
        try
        {
            Directory.CreateDirectory(folder);
            await Settle();
            var suffix = shell.Widget.DataContext is ViewModels.WidgetViewModel vm ? vm.Language : "en";
            Save(shell.Widget, Path.Combine(folder, $"widget-{suffix}.png"));

            var ping = shell.CreateScreenshotPing();
            ping.Show();
            await Settle();
            Save(ping, Path.Combine(folder, $"ping-{suffix}.png"));
            ping.Close();

            var notice = shell.CreateScreenshotNotice();
            await Settle();
            Save(notice, Path.Combine(folder, $"notice-{suffix}.png"));
            notice.CloseForExit();

            if (shell.Widget.DataContext is ViewModels.WidgetViewModel { Connected.Count: > 0 } model)
            {
                var history = shell.OpenHistory(model.Connected[0].Mac);
                await Settle();
                Save(history, Path.Combine(folder, $"history-{suffix}.png"));
                history.Close();
                model.SearchText = "";
                model.IsSearching = true;
                model.SearchText = "esp";
                await Settle();
                Save(shell.Widget, Path.Combine(folder, $"search-{suffix}.png"));
                model.IsSearching = false;
            }

            var settings = shell.CreateScreenshotSettings();
            settings.Height = 1720; // 스크롤 없이 전부 담는다
            settings.Show();
            await Settle();
            Save(settings, Path.Combine(folder, $"settings-{suffix}.png"));
            settings.Close();
            shell.Finish(0);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("Screenshot failed: " + e);
            shell.Finish(1);
        }
    }

    // 묶음 갱신과 배치, 첫 그리기가 끝날 시간을 준다
    private static async Task Settle()
    {
        await Task.Delay(600);
        await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
    }

    private static void Save(Window window, string path)
    {
        var size = window.ClientSize;
        using var bitmap = new RenderTargetBitmap(
            new PixelSize((int)(size.Width * Scale), (int)(size.Height * Scale)), new Vector(96 * Scale, 96 * Scale));
        bitmap.Render(window);
        bitmap.Save(path, new PngBitmapEncoderOptions());
        Console.WriteLine("Saved " + path);
    }
}
