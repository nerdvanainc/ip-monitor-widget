using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using IpMonitor.App.Services;
using IpMonitor.App.ViewModels;

namespace IpMonitor.App.Views;

public partial class WidgetWindow : Window
{
    private readonly WidgetViewModel _vm;
    private readonly DispatcherTimer _boundsTimer;
    private bool _allowClose;

    /// <summary>XAML 도구용. 실행에는 쓰지 않는다.</summary>
    public WidgetWindow() => throw new NotSupportedException();

    public WidgetWindow(WidgetViewModel vm)
    {
        _vm = vm;
        InitializeComponent();
        DataContext = vm;
        Topmost = vm.AlwaysOnTop;
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WidgetViewModel.AlwaysOnTop)) Topmost = vm.AlwaysOnTop;
        };
        vm.SetClipboard = text => Clipboard is { } clipboard
            ? clipboard.SetTextAsync(text)
            : Task.FromException(new InvalidOperationException("No clipboard"));
        vm.OpenUri = uri => Launcher.LaunchUriAsync(uri);
        vm.AskSshUser = (name, current) => ThemedDialog.AskSshUserAsync(this, name, current, vm.Language);
        ApplyBounds();

        // 창을 옮기거나 키울 때마다 저장하지 않고 잠시 모았다가 저장한다
        _boundsTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        _boundsTimer.Tick += (_, _) => { _boundsTimer.Stop(); SaveBounds(); };
        PositionChanged += (_, _) => RestartBoundsTimer();
        SizeChanged += (_, _) => RestartBoundsTimer();

        // 글자나 빈 곳을 눌러도 포커스가 옮겨 가지 않을 수 있어 편집 확정을 직접 한다
        AddHandler(PointerPressedEvent, OnAnyPointerPressed, RoutingStrategies.Tunnel);
        Deactivated += (_, _) => OnDeactivated();
    }

    public event Action? SettingsRequested;

    // ---- 위치와 크기 ----

    private void ApplyBounds()
    {
        var screens = Screens.All.OrderByDescending(s => s.IsPrimary)
            .Select(s => new ScreenArea(s.WorkingArea, s.Scaling)).ToList();
        var s = _vm.Data.Settings;
        var bounds = WindowPlacement.Resolve(s.Left, s.Top, s.Width, s.Height, screens);
        Width = bounds.Width;
        Height = bounds.Height;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Position = bounds.Position;
    }

    private void RestartBoundsTimer()
    {
        _boundsTimer.Stop();
        _boundsTimer.Start();
    }

    private void SaveBounds()
    {
        // 숨김이나 최소화 상태의 좌표는 저장하지 않는다
        if (!IsVisible || WindowState != WindowState.Normal) return;
        _vm.SaveBounds(Position.X, Position.Y, ClientSize.Width, ClientSize.Height);
    }

    // ---- 앞으로 부르기, 숨기기, 닫기 ----

    public void BringToFront()
    {
        if (!IsVisible) Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        // 항상 맨 위가 꺼져 있어도 한 번 올렸다가 내려 다른 창 앞에 놓는다
        Topmost = true;
        Topmost = _vm.AlwaysOnTop;
        Activate();
    }

    private void HideWidget()
    {
        _vm.CommitPendingEdit();
        SaveBounds();
        Hide();
    }

    public void CloseForExit()
    {
        _vm.CommitPendingEdit();
        SaveBounds();
        _boundsTimer.Stop();
        _allowClose = true;
        Close();
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        // 사용자가 닫는 것은 숨기기다. OS 종료는 막지 않는다
        if (!_allowClose && e.CloseReason is not (WindowCloseReason.OSShutdown or WindowCloseReason.ApplicationShutdown))
        {
            e.Cancel = true;
            HideWidget();
        }
        base.OnClosing(e);
    }

    private void Settings_Click(object? sender, RoutedEventArgs e) => SettingsRequested?.Invoke();
    private void Hide_Click(object? sender, RoutedEventArgs e) => HideWidget();
    private void Disconnected_Click(object? sender, RoutedEventArgs e) => _vm.DisconnectedExpanded = !_vm.DisconnectedExpanded;

    private void Header_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e);
    }

    private void Grip_PointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is Control { Tag: string tag } && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
            && Enum.TryParse<WindowEdge>(tag, out var edge))
        {
            BeginResizeDrag(edge, e);
            e.Handled = true;
        }
    }

    // ---- 카드 ----

    private static RowViewModel? Row(object? sender) => (sender as StyledElement)?.DataContext as RowViewModel;

    private async void CopyIp_Click(object? sender, RoutedEventArgs e)
    {
        if (Row(sender) is { } row) await _vm.CopyIpAsync(row);
    }

    private async void CopyHost_Click(object? sender, RoutedEventArgs e)
    {
        if (Row(sender) is { } row) await _vm.CopyHostNameAsync(row);
    }

    private async void CopyMac_Click(object? sender, RoutedEventArgs e)
    {
        if (Row(sender) is { } row) await _vm.CopyMacAsync(row);
    }

    private async void Browser_Click(object? sender, RoutedEventArgs e)
    {
        if (Row(sender) is { } row) await _vm.OpenBrowserAsync(row);
    }

    private void EditAlias_Click(object? sender, RoutedEventArgs e)
    {
        if (Row(sender) is not { } row) return;
        // 메뉴가 닫히며 포커스를 되돌리면 편집이 바로 끝나므로 그 뒤에 시작한다
        Dispatcher.UIThread.Post(() => _vm.BeginEdit(row), DispatcherPriority.Background);
    }

    private async void Ssh_Click(object? sender, RoutedEventArgs e)
    {
        if (Row(sender) is { } row) await _vm.OpenSshAsync(row);
    }

    private async void SshUser_Click(object? sender, RoutedEventArgs e)
    {
        if (Row(sender) is { } row) await _vm.ChangeSshUserAsync(row);
    }

    private void Telnet_Click(object? sender, RoutedEventArgs e)
    {
        if (Row(sender) is { } row) _vm.OpenTelnet(row);
    }

    private void History_Click(object? sender, RoutedEventArgs e)
    {
        if (Row(sender) is { } row) _vm.RequestHistory(row);
    }

    private void Search_Click(object? sender, RoutedEventArgs e) => _vm.IsSearching = !_vm.IsSearching;

    private void SearchBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape) return;
        _vm.IsSearching = false;
        e.Handled = true;
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        // macOS에서는 Cmd+F다
        if (e.Key == Key.F && e.KeyModifiers is KeyModifiers.Control or KeyModifiers.Meta)
        {
            if (_vm.IsSearching) SearchBox.Focus();
            _vm.IsSearching = true;
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    private void Recheck_Click(object? sender, RoutedEventArgs e)
    {
        if (Row(sender) is { } row) _vm.Recheck(row);
    }

    private void Notify_Click(object? sender, RoutedEventArgs e)
    {
        if (Row(sender) is { } row) _vm.ToggleNotify(row);
    }

    private void Ping_Click(object? sender, RoutedEventArgs e)
    {
        if (Row(sender) is { } row) _vm.RequestPing(row);
    }

    private void Forget_Click(object? sender, RoutedEventArgs e)
    {
        if (Row(sender) is { } row) _vm.Forget(row);
    }

    private void Menu_Opened(object? sender, RoutedEventArgs e) => _vm.SetMenuOpen(true);
    private void Menu_Closed(object? sender, RoutedEventArgs e) => _vm.SetMenuOpen(false);

    // ---- 별명 편집 ----

    private void Alias_PointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left || Row(sender) is not { IsEditing: false } row) return;
        _vm.BeginEdit(row);
        e.Handled = true;
    }

    private void AliasBox_PropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != IsVisibleProperty || sender is not TextBox { IsVisible: true } box) return;
        // 보이게 된 직후에는 아직 배치 전이라 포커스를 받지 못한다
        Dispatcher.UIThread.Post(() =>
        {
            box.Focus();
            box.SelectAll();
        }, DispatcherPriority.Input);
    }

    private void AliasBox_KeyDown(object? sender, KeyEventArgs e)
    {
        if (Row(sender) is not { } row) return;
        if (e.Key == Key.Enter) _vm.CommitEdit(row);
        else if (e.Key == Key.Escape) _vm.CancelEdit(row);
        else return;
        e.Handled = true;
    }

    private void AliasBox_LostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox box || Row(box) is not { } row) return;
        // 입력칸 자체의 우클릭 메뉴(붙여넣기 등)로 옮겨 간 것은 편집 끝이 아니다
        if (box.ContextFlyout is { IsOpen: true } || box.ContextMenu is { IsOpen: true }) return;
        _vm.CommitEdit(row);
    }

    private void OnAnyPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is Visual source && source.GetSelfAndVisualAncestors().OfType<TextBox>().Any()) return;
        _vm.CommitPendingEdit();
    }

    private void OnDeactivated()
    {
        var box = this.GetVisualDescendants().OfType<TextBox>().FirstOrDefault(b => b is { Name: "AliasBox", IsVisible: true });
        if (box?.ContextFlyout is { IsOpen: true }) return;
        _vm.CommitPendingEdit();
    }
}
