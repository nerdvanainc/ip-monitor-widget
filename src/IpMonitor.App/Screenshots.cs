using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using IpMonitor.App.Views;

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

                var asking = ThemedDialog.AskSshUserAsync(shell.Widget, model.Connected[0].Alias, "pi", suffix);
                await Settle();
                var dialog = shell.Widget.OwnedWindows.OfType<ThemedDialog>().Single();
                Save(dialog, Path.Combine(folder, $"ssh-{suffix}.png"));
                dialog.Close();
                await asking;
            }

            var settings = shell.CreateScreenshotSettings();
            settings.Show();
            settings.NewDeviceBox.IsChecked = true; // 거르기 입력칸도 보이게
            await SaveSections(settings, folder, suffix);
            settings.Close();

            // 충돌은 목록을 바꾸므로 마지막에 만든다
            if (shell.Widget.DataContext is ViewModels.WidgetViewModel widget)
            {
                shell.ShowScreenshotConflict();
                widget.IsSearching = true;
                widget.SearchText = Demo.DemoData.ConflictAddress;
                await Settle();
                Save(shell.Widget, Path.Combine(folder, $"conflict-{suffix}.png"));
            }
            shell.Finish(0);
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("Screenshot failed: " + e);
            shell.Finish(1);
        }
    }

    // 설정은 한 화면에 들어가지 않으므로 제목을 기준으로 나눠 담는다
    private static async Task SaveSections(SettingsWindow settings, string folder, string suffix)
    {
        const double Gap = 12;
        var scroll = (ScrollViewer)settings.Content!;
        var panel = (Control)scroll.Content!;
        scroll.VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden;
        await Settle();
        double Top(Control c) => c.TranslatePoint(default, panel)!.Value.Y + panel.Margin.Top - Gap;
        double[] edges = [0, Top(settings.HighlightLabel), Top(settings.AdaptersLabel), Top(settings.AliasesLabel), scroll.Extent.Height];
        string[] names = ["notices", "scan", "network", "aliases"];
        for (var i = 0; i < names.Length; i++)
        {
            settings.MinHeight = 0;
            settings.Height = edges[i + 1] - edges[i];
            await Settle();
            scroll.Offset = new Vector(0, edges[i]);
            await Settle();
            Save(settings, Path.Combine(folder, $"settings-{names[i]}-{suffix}.png"));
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
