using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Threading;
using IpMonitor.App.Demo;
using IpMonitor.App.Services;
using IpMonitor.App.ViewModels;
using IpMonitor.App.Views;
using IpMonitor.Core;
using IpMonitor.Core.History;
using IpMonitor.Core.Scanning;
using IpMonitor.Core.Storage;
using IpMonitor.Core.Text;
using IpMonitor.Core.Vendors;
using IpMonitor.Platform;

namespace IpMonitor.App;

/// <summary>실제 구현 또는 데모 구현을 골라 화면과 연결하고, 끝낼 때 정리한다.</summary>
internal sealed class AppShell
{
    private readonly Avalonia.Application _app;
    private readonly IClassicDesktopStyleApplicationLifetime _lifetime;
    private readonly AppOptions _options;
    private readonly SingleInstance? _instance;
    private readonly List<IDisposable> _owned = new();

    private WidgetViewModel _vm = null!;
    private WidgetWindow _window = null!;
    private PingWindows _pings = null!;
    private IScanFeed _feed = null!;
    private IPinger _pinger = null!;
    private IAutoStart _autoStart = null!;
    private Func<IReadOnlyList<ScanTarget>> _adapters = null!;
    private Func<IReadOnlyList<UnavailableAdapter>> _unavailable = null!;
    private SettingsViewModel? _settingsModel;
    private SettingsViewModel.VendorUpdate _vendorUpdate = null!;
    private IGlobalHotkey? _hotkey;
    private Func<string, bool>? _registerHotkey;
    private SettingsWindow? _settings;
    private NoticeWindow? _notices;
    private HistoryWindow? _historyWindow;
    private HistoryStore? _history;
    private INoticeSound? _sound;
    private TrayIcon? _tray;
    private PosixSignalRegistration? _terminate;
    private bool _exited;

    public AppShell(Avalonia.Application app, IClassicDesktopStyleApplicationLifetime lifetime, AppOptions options,
        SingleInstance? instance)
    {
        _app = app;
        _lifetime = lifetime;
        _options = options;
        _instance = instance;
    }

    private static void Post(Action action) => Dispatcher.UIThread.Post(action);

    public void Start()
    {
        _lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        if (_options.Demo) ComposeDemo();
        else Compose();

        _window = new WidgetWindow(_vm);
        _pings = new PingWindows(_vm, _pinger, TimeProvider.System, Post);
        _vm.PingRequested += mac => _pings.Open(mac);
        _vm.DeviceNotified += ShowNotice;
        _vm.HistoryRequested += mac => OpenHistory(mac);
        _window.SettingsRequested += OpenSettings;
        _lifetime.ShutdownRequested += (_, _) => Cleanup();

        if (_options.ScreenshotFolder is { } folder)
        {
            _feed.Start();
            _window.Show();
            _ = Screenshots.RunAsync(this, folder);
            return;
        }

        CreateTray();
        _window.Show();
        // 화면이 뜬 뒤에 스캔을 시작한다
        Dispatcher.UIThread.Post(StartRuntime, DispatcherPriority.Loaded);
    }

    private void ComposeDemo()
    {
        var time = TimeProvider.System;
        var language = Strings.ResolveLanguage(_options.Language, CultureInfo.CurrentUICulture);
        var data = DemoData.Create(time.GetLocalNow(), _options.Language ?? "auto");
        foreach (var (key, alias) in DemoData.Create(time.GetLocalNow(), language).Aliases) data.Aliases[key] = alias;
        if (_options.ScreenshotFolder is not null) data.Settings.DisconnectedExpanded = true;

        _feed = new DemoFeed(time);
        _pinger = new DemoPinger();
        _autoStart = new DemoAutoStart();
        _adapters = () => DemoData.Adapters;
        _unavailable = () => DemoData.UnavailableAdapters;
        _vendorUpdate = async (current, progress, cancel) =>
        {
            for (var i = 1; i <= 10; i++)
            {
                await Task.Delay(100, cancel);
                progress.Report(i / 10.0);
            }
            return new VendorUpdateResult(true, null, current);
        };
        if (OperatingSystem.IsWindows()) _registerHotkey = _ => true;
        _vm = new WidgetViewModel(data, false, _feed, null,
            VendorDatabase.LoadEmbedded(), time, Post, CultureInfo.CurrentUICulture, services: new DemoServiceProber(), history: DemoData.History(time));
        _vm.Terminal = new DemoTerminal();
    }

    private void Compose()
    {
        var time = TimeProvider.System;
        var directory = AppPaths.DataDirectory;
        var store = new JsonStore(AppPaths.DataFile(directory));
        var data = store.Load();

        var nics = PlatformServices.CreateInterfaces();
        _owned.Add(nics);
        _adapters = nics.GetTargets;
        _unavailable = nics.GetUnavailable;
        nics.Changed += () => Post(() => _settingsModel?.ReloadAdapters()); // 설정을 열어 둔 채 케이블을 꽂을 때
        _pinger = PlatformServices.CreatePinger();
        _autoStart = PlatformServices.CreateAutoStart();

        var http = new HttpClient { Timeout = Timeout.InfiniteTimeSpan }; // 제한 시간은 VendorUpdater가 파일마다 둔다
        _owned.Add(http);
        var updater = new VendorUpdater(http, AppPaths.VendorFile(directory));
        _vendorUpdate = updater.UpdateAsync;

        _history = new HistoryStore(AppPaths.HistoryFile(directory), time);
        _history.Load();
        _history.Append(HistoryEntry.Startup(time.GetLocalNow()));

        WidgetViewModel? vm = null;
        var arp = PlatformServices.CreateArpProber();
        _sound = PlatformServices.CreateNoticeSound();
        var scanner = new NetworkScanner(nics, arp, all => vm!.SelectTargets(all),
            data.Settings.ScanThreads);
        _feed = new ScannerFeed(scanner, new ConnectionMonitor(arp, () => vm!.WatchList()));
        _vm = vm = new WidgetViewModel(data, !store.FileExisted, _feed, store.Save, updater.LoadBest(), time, Post,
            CultureInfo.CurrentUICulture, store.LastLoadRecovered, store.LastLoadFailed,
            PlatformServices.CreateHostNameResolver(), PlatformServices.CreateServiceProber(), _history);
        _vm.Terminal = PlatformServices.CreateTerminalLauncher();

        _hotkey = PlatformServices.CreateHotkey();
        if (_hotkey is not null) _registerHotkey = _hotkey.Register;
    }

    private void StartRuntime()
    {
        if (_exited) return;
        if (_hotkey is not null)
        {
            _hotkey.Pressed += () => Post(ShowWidget);
            _vm.HotkeyFailed = !_hotkey.Register(_vm.Data.Settings.Hotkey);
        }
        _instance?.Listen(command => Post(() =>
        {
            if (command == SingleInstance.Quit) Exit();
            else ShowWidget();
        }));
        try
        {
            _terminate = PosixSignalRegistration.Create(PosixSignal.SIGTERM, context =>
            {
                context.Cancel = true;
                Post(Exit);
            });
        }
        catch (PlatformNotSupportedException) { }
        _feed.Start();
        Program.Started = true;

        if (!_options.Demo && !_vm.LoadFailed && !_vm.Data.Settings.AutoStartAsked) _ = AskAutoStartAsync();
    }

    // 첫 실행 때만 묻는다. 저장 파일을 읽지 못한 상태에서는 답을 남길 수 없으므로 묻지 않는다
    private async Task AskAutoStartAsync()
    {
        var language = _vm.Language;
        _window.BringToFront();
        var yes = await ThemedDialog.AskAsync(_window, Strings.Get("autostart.prompt", language),
            Strings.Get("app.name", language), language);
        if (_exited) return;
        if (yes && !_autoStart.Set(true))
        {
            // 답을 남기지 않아 다음 실행에 다시 묻는다
            _vm.AutoStartFailed = true;
            return;
        }
        _vm.Data.Settings.AutoStartAsked = true;
        _vm.Persist();
    }

    private void CreateTray()
    {
        using var stream = AssetLoader.Open(new Uri("avares://IpMonitorWidget/Assets/icon.ico"));
        var show = new NativeMenuItem();
        var settings = new NativeMenuItem();
        var exit = new NativeMenuItem();
        show.Click += (_, _) => ShowWidget();
        settings.Click += (_, _) => OpenSettings();
        exit.Click += (_, _) => Exit();
        _tray = new TrayIcon
        {
            Icon = new WindowIcon(stream),
            Menu = new NativeMenu { Items = { show, settings, new NativeMenuItemSeparator(), exit } },
        };
        _tray.Clicked += (_, _) => ShowWidget();

        void Apply()
        {
            show.Header = Strings.Get("tray.show", _vm.Language);
            settings.Header = Strings.Get("tray.settings", _vm.Language);
            exit.Header = Strings.Get("tray.exit", _vm.Language);
            _tray.ToolTipText = Strings.Get("app.name", _vm.Language);
        }
        Apply();
        _vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(WidgetViewModel.Language)) Apply();
        };
        TrayIcon.SetIcons(_app, [_tray]);
    }

    private void ShowWidget()
    {
        if (!_exited) _window.BringToFront();
    }

    private void ShowNotice(DeviceNotice notice)
    {
        if (_exited) return;
        if (_notices is null)
        {
            _notices = new NoticeWindow { Title = _vm.Title };
            _notices.Clicked += clicked =>
            {
                ShowWidget(); // 클립보드는 창이 보여야 쓸 수 있다
                _ = _vm.CopyNoticeAsync(clicked);
            };
        }
        _notices.Add(notice);
        if (_vm.Data.Settings.NotifySound) _sound?.Play(notice.Connected);
    }

    internal HistoryWindow OpenHistory(MacAddress mac)
    {
        if (_historyWindow is null)
        {
            _historyWindow = new HistoryWindow(_vm) { Icon = _window.Icon };
            _historyWindow.Closed += (_, _) => _historyWindow = null;
        }
        _historyWindow.Load(mac);
        if (_historyWindow.WindowState == WindowState.Minimized) _historyWindow.WindowState = WindowState.Normal;
        _historyWindow.Topmost = _vm.AlwaysOnTop;
        _historyWindow.Show();
        _historyWindow.Activate();
        return _historyWindow;
    }

    private SettingsWindow CreateSettings()
    {
        var model = _settingsModel = new SettingsViewModel(_vm, _adapters, _unavailable, _autoStart, _registerHotkey, _vendorUpdate);
        var window = new SettingsWindow(model, _options.Demo);
        window.ExitRequested += Exit;
        window.Closed += (_, _) =>
        {
            model.Dispose();
            _settings = null;
            _settingsModel = null;
        };
        return window;
    }

    private void OpenSettings()
    {
        if (_exited) return;
        if (_settings is null) _settings = CreateSettings();
        if (_settings.WindowState == WindowState.Minimized) _settings.WindowState = WindowState.Normal;
        // 위젯이 항상 맨 위면 설정 창이 그 뒤에 가려지지 않게 한다
        _settings.Topmost = _vm.AlwaysOnTop;
        _settings.Show();
        _settings.Activate();
    }

    private void Exit()
    {
        if (_exited) return;
        Cleanup();
        _lifetime.Shutdown();
    }

    private void Cleanup()
    {
        if (_exited) return;
        _exited = true;
        _feed.Dispose(); // 더 들어오는 결과가 없게 한 뒤 저장한다
        _pings.CloseAll();
        _settings?.Close();
        _historyWindow?.Close();
        _notices?.CloseForExit();
        _window.CloseForExit();
        _vm.Flush();
        _history?.Flush(TimeSpan.FromSeconds(3));
        _vm.Dispose();
        _hotkey?.Dispose();
        _tray?.Dispose();
        _terminate?.Dispose();
        foreach (var item in _owned) item.Dispose();
    }

    // ---- 화면 캡처 ----

    internal WidgetWindow Widget => _window;
    internal SettingsWindow CreateScreenshotSettings() => CreateSettings();

    internal PingWindow CreateScreenshotPing()
    {
        var mac = _vm.Connected[0].Mac;
        var model = new PingViewModel(mac, _pinger, () => _vm.AddressOf(mac), () => _vm.NameOf(mac), () => _vm.Language,
            TimeProvider.System, Post);
        var window = new PingWindow(model);
        foreach (var sample in ((DemoPinger)_pinger).History(DateTimeOffset.Now, 48)) model.Record(sample);
        model.Start(); // 실행 중인 모습으로 담는다
        return window;
    }

    internal NoticeWindow CreateScreenshotNotice()
    {
        var window = new NoticeWindow();
        var row = _vm.Connected[0];
        var detail = row.HostName + "\n" + row.MacText + " · " + _vm.Vendors.Find(row.Mac);
        window.Add(new DeviceNotice(row.Mac, false, row.Alias, Strings.Get("notice.disconnected", _vm.Language) + " · " + row.IpText, detail));
        window.Add(new DeviceNotice(row.Mac, true, row.Alias, Strings.Get("notice.connected", _vm.Language) + " · " + row.IpText, detail));
        return window;
    }

    internal void ShowScreenshotConflict() => (_feed as DemoFeed)?.Conflict();

    internal void Finish(int exitCode)
    {
        _exited = true;
        _lifetime.Shutdown(exitCode);
    }
}
