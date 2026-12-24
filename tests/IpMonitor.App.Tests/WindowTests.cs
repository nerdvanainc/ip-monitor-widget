using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using IpMonitor.App.ViewModels;
using IpMonitor.App.Views;
using IpMonitor.Core.Vendors;
using static IpMonitor.App.Tests.Harness;

namespace IpMonitor.App.Tests;

public class WindowTests
{
    private static T Find<T>(Visual root, string name) where T : Control
        => root.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

    private static (Harness, WidgetWindow) Show()
    {
        var h = new Harness();
        var window = new WidgetWindow(h.Vm);
        window.Show();
        h.See(MacA, "192.0.2.21");
        Dispatcher.UIThread.RunJobs();
        return (h, window);
    }

    private static void Click(Window window, Control target)
    {
        var point = target.TranslatePoint(new Point(target.Bounds.Width / 2, target.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Press(Window window, PhysicalKey key)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        Dispatcher.UIThread.RunJobs();
    }

    [AvaloniaFact]
    public void Alias_typed_in_the_card_survives_a_refresh_and_enter_saves_it()
    {
        var (h, window) = Show();
        Click(window, Find<Control>(window, "AliasArea"));
        var box = Find<TextBox>(window, "AliasBox");
        Assert.True(box.IsFocused);
        window.KeyTextInput("bench");
        h.Advance(1);
        h.See(MacB, "192.0.2.22");
        Dispatcher.UIThread.RunJobs();
        Assert.Same(box, Find<TextBox>(window, "AliasBox"));
        Assert.Equal("bench", box.Text);
        Press(window, PhysicalKey.Enter);
        Assert.Equal("bench", h.Data.Aliases[MacA.ToString()]);
        Assert.Equal(2, h.Vm.Connected.Count);
        window.CloseForExit();
    }

    [AvaloniaFact]
    public void Escape_cancels_and_focus_loss_saves()
    {
        var (h, window) = Show();
        Click(window, Find<Control>(window, "AliasArea"));
        window.KeyTextInput("zzz");
        Press(window, PhysicalKey.Escape);
        Assert.Empty(h.Data.Aliases);
        Click(window, Find<Control>(window, "AliasArea"));
        window.KeyTextInput("kept");
        Click(window, Find<Control>(window, "HeaderName"));
        Assert.Equal("kept", h.Data.Aliases[MacA.ToString()]);
        window.CloseForExit();
    }

    [AvaloniaFact]
    public async Task Clicking_the_ip_copies_it()
    {
        var (h, window) = Show();
        Click(window, Find<Button>(window, "IpButton"));
        Assert.Equal("192.0.2.21", await window.Clipboard!.TryGetTextAsync());
        Assert.True(h.Vm.Connected[0].IsCopied);
        window.CloseForExit();
    }

    [AvaloniaFact]
    public void Context_menu_defers_the_refresh_until_it_closes()
    {
        var (h, window) = Show();
        var card = Find<Border>(window, "Card");
        card.ContextMenu!.Open(card);
        Dispatcher.UIThread.RunJobs();
        h.See(MacB, "192.0.2.22");
        Assert.Single(h.Vm.Connected);
        card.ContextMenu.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(2, h.Vm.Connected.Count);
        window.CloseForExit();
    }

    [AvaloniaFact]
    public void Close_hides_the_widget_instead_of_closing_it()
    {
        var (_, window) = Show();
        window.Close();
        Assert.False(window.IsVisible);
        window.BringToFront();
        Assert.True(window.IsVisible);
        window.CloseForExit();
    }

    [AvaloniaFact]
    public void Ping_windows_are_one_per_device_and_stop_on_close()
    {
        var h = new Harness();
        h.See(MacA, "192.0.2.21");
        h.See(MacB, "192.0.2.22");
        var pinger = new FakePinger();
        var windows = new PingWindows(h.Vm, pinger, h.Time, a => a());
        var a = windows.Open(MacA);
        Assert.Same(a, windows.Open(MacA));
        var b = windows.Open(MacB);
        Assert.NotSame(a, b);
        Assert.Equal(2, pinger.Calls.Count);
        pinger.Reply(4);
        Dispatcher.UIThread.RunJobs();
        var toggle = Find<Button>(b, "ToggleButton");
        Click(b, toggle);
        Assert.False(b.ViewModel.IsRunning);
        Click(b, toggle);
        Assert.True(b.ViewModel.IsRunning);
        a.Close();
        Dispatcher.UIThread.RunJobs();
        Assert.False(a.ViewModel.IsRunning);
        Assert.True(pinger.Calls[0].Done.Task.IsCanceled);
        Assert.NotSame(a, windows.Open(MacA));
        windows.CloseAll();
    }

    [AvaloniaFact]
    public void Vendor_update_error_is_shown_in_the_settings_window()
    {
        var h = new Harness();
        using var s = new SettingsViewModel(h.Vm, () => [Lan], () => [], new FakeAutoStart(), null,
            (_, _, _) => Task.FromResult(new VendorUpdateResult(false, "rejected", null)));
        var window = new SettingsWindow(s);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("Nerdvana", Find<TextBlock>(window, "MakerText").Text);
        Assert.Equal("https://nerdvana.co.kr/en/ip-monitor-widget/", Find<HyperlinkButton>(window, "PageLink").NavigateUri?.ToString());
        var button = Find<Button>(window, "VendorUpdateButton");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.Contains("rejected", Find<TextBlock>(window, "VendorMessage").Text);
        window.Close();
    }
}
