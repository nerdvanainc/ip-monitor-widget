using System.ComponentModel;
using Avalonia.Controls;
using IpMonitor.App.ViewModels;
using IpMonitor.Core;

namespace IpMonitor.App.Views;

/// <summary>장치(MAC)마다 PING 창 하나. 다시 열면 있는 창을 앞으로 가져온다.</summary>
public sealed class PingWindows
{
    private readonly WidgetViewModel _widget;
    private readonly IPinger _pinger;
    private readonly TimeProvider _time;
    private readonly Action<Action> _post;
    private readonly Dictionary<MacAddress, PingWindow> _open = new();

    public PingWindows(WidgetViewModel widget, IPinger pinger, TimeProvider time, Action<Action> post)
    {
        _widget = widget;
        _pinger = pinger;
        _time = time;
        _post = post;
        widget.PropertyChanged += OnWidgetChanged;
    }

    public PingWindow Open(MacAddress mac)
    {
        if (_open.TryGetValue(mac, out var existing))
        {
            if (existing.WindowState == WindowState.Minimized) existing.WindowState = WindowState.Normal;
            existing.Activate();
            return existing;
        }
        var vm = new PingViewModel(mac, _pinger, () => _widget.AddressOf(mac), () => _widget.NameOf(mac),
            () => _widget.Language, _time, _post);
        // 위젯이 항상 맨 위면 그 뒤에 가려지지 않게 같은 설정을 따른다
        var window = new PingWindow(vm) { Topmost = _widget.AlwaysOnTop };
        // 여러 창이 정확히 겹치지 않게 조금씩 옮긴다
        window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
        window.Opened += (_, _) => window.Position += new Avalonia.PixelVector(_open.Count % 8 * 28, _open.Count % 8 * 28);
        window.Closed += (_, _) => _open.Remove(mac);
        _open[mac] = window;
        window.Show();
        vm.Start();
        return window;
    }

    public void CloseAll()
    {
        foreach (var window in _open.Values.ToList()) window.Close();
    }

    private void OnWidgetChanged(object? sender, PropertyChangedEventArgs e)
    {
        foreach (var window in _open.Values)
        {
            if (e.PropertyName == nameof(WidgetViewModel.Language)) window.ViewModel.ApplyLanguage();
            else if (e.PropertyName == nameof(WidgetViewModel.AlwaysOnTop)) window.Topmost = _widget.AlwaysOnTop;
        }
    }
}
