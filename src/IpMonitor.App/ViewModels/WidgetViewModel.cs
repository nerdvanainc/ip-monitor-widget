using System.Collections.ObjectModel;
using System.Globalization;
using System.Net;
using System.Text.Json;
using IpMonitor.Core.History;
using IpMonitor.Platform;
using IpMonitor.App.Services;
using IpMonitor.Core;
using IpMonitor.Core.Launching;
using IpMonitor.Core.Listing;
using IpMonitor.Core.Probing;
using IpMonitor.Core.Scanning;
using IpMonitor.Core.Storage;
using IpMonitor.Core.Text;
using IpMonitor.Core.Tracking;
using IpMonitor.Core.Vendors;

namespace IpMonitor.App.ViewModels;

/// <summary>화면에 띄울 접속 또는 끊김 알림. 문구는 이미 화면 언어로 되어 있다.</summary>
public sealed record DeviceNotice(MacAddress Mac, bool Connected, string Name, string Text, string Detail)
{
    /// <summary>누르면 복사할 IP. 복사할 것이 없으면 비어 있다.</summary>
    public string CopyIp { get; init; } = "";
    public bool Warning { get; init; }
}

/// <summary>
/// 위젯 화면의 상태. 스캐너 사건은 작업 스레드에서 받아 추적기에 넣고, 화면은 잠깐 모았다가 화면 스레드에서 고친다.
/// 사건 처리를 뺀 공개 멤버는 화면 스레드에서만 부른다.
/// </summary>
public sealed class WidgetViewModel : ObservableObject, IDisposable
{
    private static readonly TimeSpan Coalesce = TimeSpan.FromMilliseconds(100);
    private static readonly TimeSpan CopiedFor = TimeSpan.FromSeconds(1.2);
    private static readonly TimeSpan NoticeFor = TimeSpan.FromSeconds(5);

    private readonly DeviceTracker _tracker;
    private readonly IScanFeed _feed;
    private readonly DeviceSaver? _saver;
    private readonly HostNameLookup? _names;
    private readonly ServiceLookup? _services;
    private volatile bool _checkServices;
    private readonly TimeProvider _time;
    private readonly CultureInfo _culture;
    private readonly Dictionary<MacAddress, RowViewModel> _rows = new();
    private readonly ConnectionWatcher _watcher = new();
    private readonly HistoryStore? _history;
    private HashSet<string> _conflicts = new(); // 이미 알린 충돌
    private volatile IReadOnlyList<PortEntry> _extraPorts = []; // 확인 작업도 읽는다
    private string _searchText = "";
    private bool _isSearching;
    private int _onlineTotal;
    private readonly RebuildGate _gate = new();
    private readonly EditTracker<RowViewModel> _edit = new();
    private readonly ITimer _refreshTimer, _minuteTimer, _copiedTimer, _noticeTimer;
    private int _refreshPending;
    private volatile bool _disposed;
    // 조정 스레드가 읽으므로 고치지 않고 통째로 바꾼다
    private volatile IReadOnlyDictionary<string, bool> _choices;
    private volatile HashSet<string> _notify; // 확인 스레드도 읽는다. Data.Notify의 사본이다
    private volatile ScanRanges? _ranges;
    private volatile ScanStatus? _latestStatus;
    private volatile bool _scanFailed;

    private VendorDatabase _vendors;
    private string _language;
    private RowTexts _texts;
    private bool _saveFailed, _hotkeyFailed, _autoStartFailed;
    private readonly bool _recovered, _loadFailed;
    private string? _noticeKey;
    private RowViewModel? _copiedRow;
    private string _onlineText = "", _subnetText = "", _statusText = "", _disconnectedText = "";
    private bool _hasDisconnected;

    /// <param name="firstRun">저장 파일이 없던 최초 실행. 첫 바퀴의 장치에는 NEW를 붙이지 않는다.</param>
    /// <param name="save">null이면 저장하지 않는다(--demo).</param>
    /// <param name="post">화면 스레드로 넘기는 방법.</param>
    public WidgetViewModel(AppData data, bool firstRun, IScanFeed feed, Func<AppData, bool>? save,
        VendorDatabase vendors, TimeProvider time, Action<Action> post, CultureInfo culture,
        bool dataRecovered = false, bool loadFailed = false,
        IHostNameResolver? hostNames = null, IServiceProber? services = null, HistoryStore? history = null)
    {
        _history = history;
        if (PortList.TryParse(data.Settings.ExtraPorts, out var ports)) _extraPorts = ports;
        Data = data;
        // 오래된 기록을 지운 뒤에 추적기를 만들어야 지운 것이 되살아나지 않는다
        Data.Prune(time.GetLocalNow());
        _tracker = new DeviceTracker(Data.Devices, firstRun);
        _feed = feed;
        _vendors = vendors;
        _time = time;
        Post = post;
        _culture = culture;
        _recovered = dataRecovered;
        _loadFailed = loadFailed;
        _choices = new Dictionary<string, bool>(Data.Settings.Interfaces);
        _notify = [.. Data.Notify];
        if (ScanRanges.TryParse(Data.Settings.ScanRange, out var ranges)) _ranges = ranges;
        _language = Strings.ResolveLanguage(Data.Settings.Language, culture);
        _texts = RowTexts.For(_language);
        if (save is not null)
            _saver = new DeviceSaver(CreateSnapshot, save, OnSaved, time, post);

        if (hostNames is not null) _names = new HostNameLookup(hostNames, OnHostNameFound);
        if (services is not null) _services = new ServiceLookup(services, () => _extraPorts.Select(p => p.Port).ToArray(), OnServicesFound);
        _checkServices = Data.Settings.CheckServices;

        _refreshTimer = Timer(() => { Interlocked.Exchange(ref _refreshPending, 0); Rebuild(); });
        _copiedTimer = Timer(ClearCopied);
        _noticeTimer = Timer(() => { _noticeKey = null; UpdateStatus(); });
        _minuteTimer = Timer(Rebuild);
        _minuteTimer.Change(TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));

        feed.Threads = Data.Settings.ScanThreads;
        feed.DeviceSeen += OnDeviceSeen;
        feed.DeviceLost += OnDeviceLost;
        feed.SweepCompleted += OnSweepCompleted;
        feed.StatusChanged += OnStatusChanged;
        Rebuild();
    }

    public AppData Data { get; }
    internal DeviceTracker Tracker => _tracker;
    public Action<Action> Post { get; }
    public string Language => _language;
    public ObservableCollection<RowViewModel> Connected { get; } = new();
    public ObservableCollection<RowViewModel> Disconnected { get; } = new();

    /// <summary>창이 채워 주는 클립보드와 브라우저 호출.</summary>
    public Func<string, Task>? SetClipboard { get; set; }
    public Func<Uri, Task<bool>>? OpenUri { get; set; }

    /// <summary>SSH 사용자 이름을 묻는다. 인자는 장치 이름과 지금 값이고, 취소하면 null이다.</summary>
    public Func<string, string, Task<string?>>? AskSshUser { get; set; }
    public ITerminalLauncher? Terminal { get; set; }

    public event Action<MacAddress>? PingRequested;
    public event Action<MacAddress>? HistoryRequested;
    /// <summary>접속 이력에 줄이 늘었다.</summary>
    public event Action? HistoryChanged;
    public event Action<DeviceNotice>? DeviceNotified;

    public string Title => Strings.Get("app.name", _language);
    public string SettingsText => Strings.Get("widget.settings", _language);
    public string HideText => Strings.Get("widget.hide", _language);
    public string ResizeText => Strings.Get("widget.resize", _language);
    public string EmptyText => Strings.Get(_isSearching && _onlineTotal > 0 ? "widget.search_empty" : "widget.empty", _language);
    public string SearchTip => Strings.Get("widget.search", _language);
    public string SearchHint => Strings.Get("widget.search_hint", _language);

    /// <summary>검색 줄이 열려 있는지. 닫으면 검색어도 지운다.</summary>
    public bool IsSearching
    {
        get => _isSearching;
        set
        {
            if (!Set(ref _isSearching, value)) return;
            SearchText = "";
            Raise(nameof(ShowDisconnectedList));
            Raise(nameof(EmptyText));
        }
    }

    public string SearchText
    {
        get => _searchText;
        set { if (Set(ref _searchText, value ?? "")) Rebuild(); }
    }
    public string OnlineText { get => _onlineText; private set => Set(ref _onlineText, value); }
    public string SubnetText { get => _subnetText; private set => Set(ref _subnetText, value); }
    public string StatusText
    {
        get => _statusText;
        private set { if (Set(ref _statusText, value)) Raise(nameof(HasStatus)); }
    }
    public bool HasStatus => _statusText.Length > 0;
    public bool HasConnected => Connected.Count > 0;
    public bool IsEmpty => Connected.Count == 0;
    public string DisconnectedText { get => _disconnectedText; private set => Set(ref _disconnectedText, value); }
    public bool HasDisconnected
    {
        get => _hasDisconnected;
        private set { if (Set(ref _hasDisconnected, value)) Raise(nameof(ShowDisconnectedList)); }
    }
    public bool ShowDisconnectedList => HasDisconnected && (DisconnectedExpanded || _isSearching);
    public string Arrow => DisconnectedExpanded ? "▾" : "▸";

    public bool DisconnectedExpanded
    {
        get => Data.Settings.DisconnectedExpanded;
        set
        {
            if (Data.Settings.DisconnectedExpanded == value) return;
            Data.Settings.DisconnectedExpanded = value;
            Raise();
            Raise(nameof(Arrow));
            Raise(nameof(ShowDisconnectedList));
            Persist();
        }
    }

    public bool LoadFailed => _loadFailed;

    public bool HotkeyFailed
    {
        get => _hotkeyFailed;
        set { _hotkeyFailed = value; UpdateStatus(); }
    }

    public bool AutoStartFailed
    {
        get => _autoStartFailed;
        set { _autoStartFailed = value; UpdateStatus(); }
    }

    public VendorDatabase Vendors
    {
        get => _vendors;
        set { _vendors = value; Raise(); Rebuild(); }
    }

    // ---- 스캐너 사건 (작업 스레드) ----

    private void OnDeviceSeen(MacAddress mac, IPAddress ip, DateTimeOffset now)
    {
        // LastSeen만 바뀌면 false다. 화면의 시각은 1분 타이머가 고치고 파일은 쓰지 않는다
        var changed = _tracker.Observe(mac, ip, now);
        _names?.OnSeen(mac, ip, changed, now);
        if (_checkServices) _services?.OnSeen(mac, ip, changed, now);
        if (!changed) return;
        _saver?.MarkDirty();
        ScheduleRefresh();
    }

    // 저장하지 않는다. 다시 켰을 때는 새로 확인해야 맞다
    private void OnServicesFound(MacAddress mac, IPAddress ip, IReadOnlyList<int> openPorts)
    {
        if (_tracker.SetOpenPorts(mac, ip, openPorts)) ScheduleRefresh();
    }

    private void OnHostNameFound(MacAddress mac, IPAddress ip, string name)
    {
        if (!_tracker.SetHostName(mac, ip, name)) return;
        _saver?.MarkDirty();
        ScheduleRefresh();
    }

    private void OnSweepCompleted(IReadOnlyList<ScanTarget> completed, DateTimeOffset now)
    {
        if (!_tracker.CompleteSweep(completed, now)) return;
        _saver?.MarkDirty();
        ScheduleRefresh();
    }

    private void OnDeviceLost(MacAddress mac, IPAddress ip, DateTimeOffset since)
    {
        if (!_tracker.Lose(mac, ip, since)) return;
        _saver?.MarkDirty();
        ScheduleRefresh();
    }

    /// <summary>
    /// 짧은 주기로 확인할 주소. 아무 스레드에서나 부른다. 랜덤 MAC은 대개 절전하며 응답을 거르는
    /// 스마트폰이라, 사용자가 알림을 켠 것이 아니면 빼고 전체 스캔의 느긋한 판정에 맡긴다.
    /// </summary>
    public IReadOnlyList<WatchItem> WatchList()
    {
        if (_latestStatus?.Targets is not { Count: > 0 } targets) return [];
        var notify = _notify;
        var items = new List<WatchItem>();
        foreach (var d in _tracker.Snapshot())
        {
            if (!d.IsOnline || (d.Mac.IsLocallyAdministered && !notify.Contains(d.Mac.ToString()))) continue;
            foreach (var ip in d.Addresses)
                if (targets.FirstOrDefault(t => Subnet.IsSwept(t, ip)) is { } target) items.Add(new WatchItem(target, ip, d.Mac));
        }
        return items;
    }

    private void OnStatusChanged(ScanStatus status)
    {
        // 실패 표시는 한 바퀴가 성공할 때까지 둔다. 다음 바퀴가 시작됐다고 지우면 깜박인다
        if (status.State == ScanState.Error) _scanFailed = true;
        else if (status.State != ScanState.Scanning) _scanFailed = false;
        _latestStatus = status;
        ScheduleRefresh();
    }

    private void ScheduleRefresh()
    {
        if (_disposed || Interlocked.Exchange(ref _refreshPending, 1) != 0) return;
        _refreshTimer.Change(Coalesce, Timeout.InfiniteTimeSpan);
    }

    private ITimer Timer(Action onUi)
        => _time.CreateTimer(_ => { if (!_disposed) Post(() => { if (!_disposed) onUi(); }); },
            null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);

    public IReadOnlyList<ScanTarget> SelectTargets(IReadOnlyList<ScanTarget> all) => TargetSelection.Apply(all, _choices, _ranges);

    // ---- 목록 ----

    /// <summary>
    /// 추적기의 지금 상태로 화면을 고친다. 편집 중이거나 메뉴가 열려 있으면 목록은 그대로 두고
    /// 풀릴 때 다시 한다. 상태 줄은 언제나 고친다.
    /// </summary>
    public void Rebuild()
    {
        UpdateStatus();
        var devices = _tracker.Snapshot();
        NotifyChanges(devices); // 별명을 편집하는 중에도 알린다
        NotifyConflicts(devices);
        if (!_gate.TryEnter()) return;

        var now = _time.GetLocalNow();
        var window = TimeSpan.FromMinutes(Data.Settings.HighlightMinutes);
        var connected = new List<RowViewModel>();
        var disconnected = new List<RowViewModel>();
        var alive = new HashSet<MacAddress>();
        var online = 0;
        foreach (var view in devices)
        {
            // 범위 밖은 더 확인하지 않아 상태가 낡으므로 보이지 않게 한다. 기록은 남아 범위를 풀면 돌아온다
            if (_ranges is { } ranges && view.Addresses.Count > 0 && !view.Addresses.Any(ranges.Contains)) continue;
            alive.Add(view.Mac);
            if (!_rows.TryGetValue(view.Mac, out var row)) _rows[view.Mac] = row = new RowViewModel(view.Mac);
            Fill(row, view, now, window);
            if (view.IsOnline) online++;
            if (!DeviceSearch.Matches(_searchText, view, StoredAlias(view.Mac), VendorOf(view.Mac),
                    DeviceSearch.ServiceNames(row.OpenPorts, _extraPorts))) continue;
            (view.IsOnline ? connected : disconnected).Add(row);
        }
        foreach (var gone in _rows.Keys.Where(k => !alive.Contains(k)).ToList()) _rows.Remove(gone);

        Sync(Connected, connected);
        Sync(Disconnected, disconnected);
        _onlineTotal = online;
        UpdateCounts();
    }

    private void NotifyChanges(IReadOnlyList<DeviceView> devices)
    {
        foreach (var change in _watcher.Update(devices))
        {
            var (device, connected) = change;
            if (_history is not null && HistoryEntry.FromChange(change, _time.GetLocalNow()) is { } entry)
            {
                _history.Append(entry);
                HistoryChanged?.Invoke();
            }
            var mac = device.Mac.ToString();
            var isNew = change.First && Data.Settings.NotifyNew
                && NewDeviceFilter.Matches(Data.Settings.NotifyNewFilter, device.Mac, FilterVendor(device.Mac));
            if (!isNew && !Data.Notify.Contains(mac)) continue;
            var name = StoredAlias(device.Mac) is { Length: > 0 } alias ? alias : device.HostName ?? mac;
            // 제목에 이미 쓴 것은 되풀이하지 않는다
            var ids = string.Join(" · ", new[] { mac == name ? null : mac, VendorOf(device.Mac) }.Where(p => !string.IsNullOrWhiteSpace(p)));
            var detail = string.Join("\n", new[] { device.HostName == name ? null : device.HostName, ids }.Where(p => !string.IsNullOrEmpty(p)));
            var text = Strings.Get(isNew ? "notice.new" : connected ? "notice.connected" : "notice.disconnected", _language);
            var ip = device.Addresses.Count > 0 ? device.Addresses[0].ToString() : "";
            if (ip.Length > 0) text += " · " + ip;
            DeviceNotified?.Invoke(new DeviceNotice(device.Mac, connected, name, text, detail) { CopyIp = connected ? ip : "" });
        }
    }

    // 화면 언어와 상관없이 같은 거르기가 통하게 한다
    private string? FilterVendor(MacAddress mac)
        => mac.IsLocallyAdministered ? Strings.Get("widget.random_mac", "ko") + " " + Strings.Get("widget.random_mac", "en") : _vendors.Find(mac);

    // 충돌이 이어지는 동안에는 되풀이해 알리지 않는다
    private void NotifyConflicts(IReadOnlyList<DeviceView> devices)
    {
        var now = new HashSet<string>();
        foreach (var d in devices.Where(d => d.ConflictsWith.Count > 0))
        {
            var parties = devices.Where(o => o.Mac == d.Mac || d.ConflictsWith.Contains(o.Mac)).OrderBy(o => o.Mac.Value).ToList();
            foreach (var ip in d.Addresses.Where(a => parties.Count(p => p.Addresses.Contains(a)) > 1))
            {
                // 셋째 장치가 끼어들어도 같은 충돌이다
                if (!now.Add(ip.ToString()) || _conflicts.Contains(ip.ToString()) || !Data.Settings.NotifyConflict) continue;
                DeviceNotified?.Invoke(new DeviceNotice(d.Mac, false, Strings.Get("widget.conflict", _language) + " · " + ip,
                    string.Join(" / ", parties.Select(p => NameOf(p.Mac))), string.Join("\n", parties.Select(p =>
                        string.Join(" · ", new[] { p.Mac.ToString(), VendorOf(p.Mac) }.Where(x => !string.IsNullOrWhiteSpace(x)))))) { Warning = true });
            }
        }
        _conflicts = now;
    }

    /// <summary>이 장치의 접속/끊김 알림을 켜거나 끈다.</summary>
    public void ToggleNotify(RowViewModel row)
    {
        if (!Data.Notify.Remove(row.MacText)) Data.Notify.Add(row.MacText);
        _notify = [.. Data.Notify];
        row.IsNotifying = Data.Notify.Contains(row.MacText);
        Persist();
    }

    private string? VendorOf(MacAddress mac)
        => mac.IsLocallyAdministered ? Strings.Get("widget.random_mac", _language) : _vendors.Find(mac);

    private void Fill(RowViewModel row, DeviceView view, DateTimeOffset now, TimeSpan window)
    {
        row.Texts = _texts;
        row.HasIp = view.Addresses.Count > 0;
        row.IpText = row.HasIp ? view.Addresses[0].ToString() : RowViewModel.NoAddress;
        row.MoreText = view.Addresses.Count > 1 ? "+" + (view.Addresses.Count - 1).ToString(CultureInfo.InvariantCulture) : "";
        row.MoreTip = string.Join("\n", view.Addresses.Skip(1));
        row.HostName = view.HostName ?? "";
        row.IsNotifying = Data.Notify.Contains(row.MacText);
        row.OpenPorts = view.IsOnline && _checkServices ? view.OpenPorts : [];
        row.ExtraPorts = _extraPorts.Where(p => row.OpenPorts.Contains(p.Port))
            .Select(p => new PortMark(p.Label, string.Format(CultureInfo.InvariantCulture, Strings.Get("widget.port_tip", _language), p.Port))).ToArray();
        row.ConflictTip = view.ConflictsWith.Count == 0 ? "" : Strings.Get("widget.conflict_tip", _language) + "\n"
            + string.Join("\n", view.ConflictsWith.Select(m => StoredAlias(m) is { Length: > 0 } a ? $"{a} ({m})" : m.ToString()));
        row.IsOnline = view.IsOnline;
        row.IsHighlighted = view.IsOnline && !view.IsBaseline && now - view.ConnectedAt < window;
        if (!row.IsEditing) row.Alias = StoredAlias(view.Mac);

        var time = TimeLabel.Format(view.IsOnline ? view.ConnectedAt : view.LastSeen, now, _language);
        row.Line2 = string.Join(" · ", new[] { row.MacText, VendorOf(view.Mac), time }.Where(p => !string.IsNullOrWhiteSpace(p)));
    }

    // 그대로 있는 줄은 같은 화면 요소를 유지하도록 옮기거나 끼워 넣기만 한다
    private static void Sync(ObservableCollection<RowViewModel> target, List<RowViewModel> wanted)
    {
        if (ListMerge.SameInstances(target, wanted)) return;
        for (var i = target.Count - 1; i >= 0; i--)
            if (!wanted.Contains(target[i])) target.RemoveAt(i);
        for (var i = 0; i < wanted.Count; i++)
        {
            if (i < target.Count && ReferenceEquals(target[i], wanted[i])) continue;
            var at = target.IndexOf(wanted[i]);
            if (at < 0) target.Insert(i, wanted[i]);
            else target.Move(at, i);
        }
    }

    private void UpdateCounts()
    {
        OnlineText = string.Format(CultureInfo.InvariantCulture, Strings.Get("widget.online", _language),
            _searchText.Length > 0 ? $"{Connected.Count}/{_onlineTotal}" : _onlineTotal);
        DisconnectedText = string.Format(CultureInfo.InvariantCulture, Strings.Get("widget.disconnected", _language), Disconnected.Count);
        HasDisconnected = Disconnected.Count > 0;
        Raise(nameof(HasConnected));
        Raise(nameof(IsEmpty));
        Raise(nameof(EmptyText));
    }

    private void UpdateStatus()
    {
        var status = _latestStatus;
        SubnetText = status is null ? "" : _ranges is not null ? Data.Settings.ScanRange : string.Join(", ", status.Targets.Select(Subnet.Cidr).Distinct());

        var keys = new List<string>();
        if (status?.State == ScanState.NoNetwork) keys.Add(_ranges is null ? "widget.status.no_network" : "widget.status.range_unreachable");
        else if (_scanFailed) keys.Add("widget.status.scan_failed");
        if (status?.Truncated == true) keys.Add("widget.status.truncated");
        if (_loadFailed) keys.Add("widget.status.load_failed");
        else if (_saveFailed) keys.Add("widget.status.save_failed");
        if (_recovered) keys.Add("widget.status.recovered");
        if (_hotkeyFailed) keys.Add("widget.status.hotkey_failed");
        if (_autoStartFailed) keys.Add("widget.status.autostart_failed");
        if (_noticeKey is not null) keys.Add(_noticeKey);
        StatusText = string.Join(" · ", keys.Select(k => Strings.Get(k, _language)));
    }

    // ---- 조회 ----

    public IPAddress? AddressOf(MacAddress mac)
        => _tracker.Snapshot().FirstOrDefault(d => d.Mac == mac)?.Addresses.FirstOrDefault();

    public string NameOf(MacAddress mac) => StoredAlias(mac) is { Length: > 0 } alias ? alias : mac.ToString();

    private string StoredAlias(MacAddress mac) => Data.Aliases.TryGetValue(mac.ToString(), out var a) ? a : "";

    // ---- 별명 편집 ----

    /// <summary>우클릭 메뉴가 열려 있는 동안 목록 갱신을 미룬다.</summary>
    public void SetMenuOpen(bool open)
    {
        if (_gate.SetMenuOpen(open)) Rebuild();
    }

    public void BeginEdit(RowViewModel row)
    {
        if (row.IsEditing) return;
        var previous = _edit.Begin(row);
        _gate.SetEditing(true);
        if (previous is { IsEditing: true })
        {
            previous.IsEditing = false;
            SetAlias(previous.Mac, previous.EditText);
        }
        row.EditText = StoredAlias(row.Mac);
        row.IsEditing = true;
    }

    public void CommitEdit(RowViewModel row)
    {
        if (!row.IsEditing) return;
        row.IsEditing = false;
        var released = _edit.End(row) && _gate.SetEditing(false);
        SetAlias(row.Mac, row.EditText);
        if (released) Rebuild();
    }

    public void CancelEdit(RowViewModel row)
    {
        if (!row.IsEditing) return;
        row.IsEditing = false;
        if (_edit.End(row) && _gate.SetEditing(false)) Rebuild();
    }

    /// <summary>창을 숨기거나 끝내기 전에 편집 중인 글을 저장한다.</summary>
    public void CommitPendingEdit()
    {
        if (_edit.Current is { } row) CommitEdit(row);
    }

    public void SetAlias(MacAddress mac, string text)
    {
        var alias = AliasText.Normalize(text);
        if (alias == StoredAlias(mac)) return;
        if (alias.Length == 0) Data.Aliases.Remove(mac.ToString());
        else Data.Aliases[mac.ToString()] = alias;
        if (_rows.TryGetValue(mac, out var row)) row.Alias = alias;
        Persist();
        Raise(nameof(Data));
        Rebuild();
    }

    public void DeleteAlias(MacAddress mac)
    {
        // 편집 중인 줄을 그대로 두면 확정할 때 지운 별명이 되살아난다
        if (_edit.Current is { } row && row.Mac == mac) CancelEdit(row);
        SetAlias(mac, "");
    }

    // ---- 카드 동작 ----

    public Task CopyIpAsync(RowViewModel row) => row.HasIp ? CopyAsync(row, row.IpText) : Task.CompletedTask;
    public Task CopyMacAsync(RowViewModel row) => CopyAsync(row, row.MacText);

    public Task CopyHostNameAsync(RowViewModel row) => row.HasHostName ? CopyAsync(row, row.HostName) : Task.CompletedTask;

    private async Task CopyAsync(RowViewModel row, string text)
    {
        if (SetClipboard is null) return;
        try
        {
            await SetClipboard(text);
        }
        catch (Exception e)
        {
            // 클립보드는 다른 프로그램이 잡고 있으면 실패한다
            System.Diagnostics.Trace.TraceWarning("Clipboard failed: {0}", e.Message);
            Notice("widget.status.copy_failed");
            return;
        }
        ClearCopied();
        _copiedRow = row;
        row.IsCopied = true;
        _copiedTimer.Change(CopiedFor, Timeout.InfiniteTimeSpan);
    }

    private void ClearCopied()
    {
        if (_copiedRow is { } row) row.IsCopied = false;
        _copiedRow = null;
    }

    public async Task OpenBrowserAsync(RowViewModel row)
    {
        if (!row.HasIp || OpenUri is null) return;
        var ok = false;
        try { ok = await OpenUri(new Uri("http://" + row.IpText + "/")); }
        catch (Exception e) { System.Diagnostics.Trace.TraceWarning("Browser launch failed: {0}", e.Message); }
        if (!ok) Notice("widget.status.browser_failed");
    }

    private void Notice(string key)
    {
        _noticeKey = key;
        _noticeTimer.Change(NoticeFor, Timeout.InfiniteTimeSpan);
        UpdateStatus();
    }

    /// <summary>알림을 눌렀을 때 그 장치의 IP를 복사한다.</summary>
    public async Task CopyNoticeAsync(DeviceNotice notice)
    {
        if (notice.CopyIp.Length == 0) return;
        if (_rows.TryGetValue(notice.Mac, out var row)) await CopyAsync(row, notice.CopyIp);
        else if (SetClipboard is not null)
        {
            try { await SetClipboard(notice.CopyIp); }
            catch (Exception) { Notice("widget.status.copy_failed"); }
        }
    }

    /// <summary>처음에는 사용자 이름을 묻고, 정한 이름은 장치별로 기억한다.</summary>
    public async Task OpenSshAsync(RowViewModel row)
    {
        if (!row.HasIp || Terminal is null) return;
        if (!Data.SshUsers.ContainsKey(row.MacText) && !await ChangeSshUserAsync(row)) return;
        // 묻는 사이에 IP가 바뀌었을 수 있다
        if (AddressOf(row.Mac) is not { } ip) return;
        if (!Terminal.OpenSsh(ip, Data.SshUsers.GetValueOrDefault(row.MacText), Data.Settings.SshCommand)) Notice("widget.status.terminal_failed");
    }

    public void OpenTelnet(RowViewModel row)
    {
        if (Terminal is null || AddressOf(row.Mac) is not { } ip) return;
        if (!Terminal.OpenTelnet(ip, Data.Settings.TelnetCommand)) Notice("widget.status.terminal_failed");
    }

    /// <summary>취소하면 false.</summary>
    public async Task<bool> ChangeSshUserAsync(RowViewModel row)
    {
        if (AskSshUser is null) return false;
        var user = await AskSshUser(NameOf(row.Mac), Data.SshUsers.GetValueOrDefault(row.MacText, ""));
        if (user is null || (user.Length > 0 && !TerminalCommand.IsValidUserName(user))) return false;
        Data.SshUsers[row.MacText] = user;
        Persist();
        return true;
    }

    public void RequestHistory(RowViewModel row) => HistoryRequested?.Invoke(row.Mac);

    public HistorySummary HistoryOf(MacAddress mac) => HistorySummary.Of(_history?.For(mac) ?? [], _time.GetLocalNow());

    public void RequestPing(RowViewModel row)
    {
        if (row.HasIp) PingRequested?.Invoke(row.Mac);
    }

    /// <summary>정해진 때를 기다리지 않고 이름과 서비스를 다시 묻는다.</summary>
    public void Recheck(RowViewModel row)
    {
        if (!row.IsOnline || AddressOf(row.Mac) is not { } ip) return;
        var now = _time.GetLocalNow();
        _names?.OnSeen(row.Mac, ip, true, now);
        if (_checkServices) _services?.OnSeen(row.Mac, ip, true, now);
    }

    public void Forget(RowViewModel row)
    {
        if (!_tracker.Remove(row.Mac)) return;
        Persist();
        Rebuild();
    }

    // ---- 설정 ----

    public void SetLanguageSetting(string setting)
    {
        if (setting is not ("ko" or "en")) setting = "auto";
        Data.Settings.Language = setting;
        Persist();
        var language = Strings.ResolveLanguage(setting, _culture);
        if (language == _language) return;
        _language = language;
        _texts = RowTexts.For(language);
        foreach (var row in _rows.Values) row.Texts = _texts;
        Raise(nameof(Title));
        Raise(nameof(SettingsText));
        Raise(nameof(HideText));
        Raise(nameof(ResizeText));
        Raise(nameof(EmptyText));
        Raise(nameof(SearchTip));
        Raise(nameof(SearchHint));
        Rebuild();
        UpdateCounts();
        Raise(nameof(Language));
    }

    public void SetHighlightMinutes(int minutes)
    {
        if (Data.Settings.HighlightMinutes == minutes) return;
        Data.Settings.HighlightMinutes = minutes;
        Persist();
        Rebuild();
    }

    public void SetCheckServices(bool value)
    {
        if (Data.Settings.CheckServices == value) return;
        Data.Settings.CheckServices = _checkServices = value;
        Persist();
        Rebuild();
    }

    public void SetNotifySound(bool value)
    {
        if (Data.Settings.NotifySound == value) return;
        Data.Settings.NotifySound = value;
        Persist();
    }

    public void SetNotifyNew(bool value)
    {
        if (Data.Settings.NotifyNew == value) return;
        Data.Settings.NotifyNew = value;
        Persist();
    }

    public void SetNotifyConflict(bool value)
    {
        if (Data.Settings.NotifyConflict == value) return;
        Data.Settings.NotifyConflict = value;
        Persist();
    }

    public void SetTexts(string notifyFilter, string sshCommand, string telnetCommand)
    {
        var s = Data.Settings;
        if ((s.NotifyNewFilter, s.SshCommand, s.TelnetCommand) == (notifyFilter, sshCommand, telnetCommand)) return;
        (s.NotifyNewFilter, s.SshCommand, s.TelnetCommand) = (notifyFilter, sshCommand, telnetCommand);
        Persist();
    }

    /// <summary>추가로 확인할 포트를 바꾼다. 형식이 틀리면 그대로 두고 false.</summary>
    public bool SetExtraPorts(string text)
    {
        if (!PortList.TryParse(text, out var ports)) return false;
        if (Data.Settings.ExtraPorts == text) return true;
        Data.Settings.ExtraPorts = text;
        _extraPorts = ports;
        _services?.Recheck();
        Persist();
        Rebuild();
        return true;
    }

    /// <summary>가져온 별명을 합친다.</summary>
    public AliasMergeResult ImportAliases(IReadOnlyList<AliasEntry> entries, bool overwrite)
    {
        CommitPendingEdit();
        var result = AliasCsv.Merge(Data.Aliases, Data.SshUsers, entries, overwrite);
        (Data.Aliases, Data.SshUsers) = (result.Aliases, result.SshUsers);
        Persist();
        Raise(nameof(Data));
        Rebuild();
        return result;
    }

    public void SetAlwaysOnTop(bool value)
    {
        if (Data.Settings.AlwaysOnTop == value) return;
        Data.Settings.AlwaysOnTop = value;
        Persist();
        Raise(nameof(AlwaysOnTop));
    }

    public bool AlwaysOnTop => Data.Settings.AlwaysOnTop;

    public void SetScanThreads(int threads)
    {
        _feed.Threads = threads;
        if (Data.Settings.ScanThreads == threads) return;
        Data.Settings.ScanThreads = threads;
        Persist();
    }

    public void SetInterface(string id, bool enabled)
    {
        Data.Settings.Interfaces[id] = enabled;
        _choices = new Dictionary<string, bool>(Data.Settings.Interfaces);
        Persist();
        _feed.RequestRescan();
    }

    /// <summary>스캔 범위를 바꾼다. 형식이 틀리면 그대로 두고 false.</summary>
    public bool SetScanRange(string text)
    {
        if (!ScanRanges.TryParse(text, out var ranges)) return false;
        text = ranges is null ? "" : text.Trim();
        if (Data.Settings.ScanRange == text) return true;
        Data.Settings.ScanRange = text;
        _ranges = ranges;
        Persist();
        Rebuild();
        _feed.RequestRescan();
        return true;
    }

    /// <summary>범위의 일부가 선택한 어댑터로는 닿지 않는 곳인지.</summary>
    public bool IsRangeOutside(IReadOnlyList<ScanTarget> adapters)
        => _ranges is { } ranges && !ranges.IsWithin(TargetSelection.Apply(adapters, _choices));

    public void SaveBounds(double left, double top, double width, double height)
    {
        // NaN이 하나라도 들어가면 저장 전체가 실패한다
        if (!double.IsFinite(left) || !double.IsFinite(top) || !double.IsFinite(width) || !double.IsFinite(height)) return;
        var s = Data.Settings;
        if (s.Left == left && s.Top == top && s.Width == width && s.Height == height) return;
        (s.Left, s.Top, s.Width, s.Height) = (left, top, width, height);
        Persist();
    }

    // ---- 저장 ----

    /// <summary>사용자가 바꾼 것은 기다리지 않고 저장 줄에 넣는다.</summary>
    public void Persist() => _saver?.SaveNow();

    public Task PendingSave => _saver?.Pending ?? Task.CompletedTask;

    /// <summary>종료할 때 마지막 상태를 저장한다.</summary>
    public bool Flush() => _saver?.Flush() ?? true;

    private AppData CreateSnapshot() => new()
    {
        Version = Data.Version,
        Aliases = new Dictionary<string, string>(Data.Aliases),
        Notify = [.. Data.Notify],
        SshUsers = new Dictionary<string, string>(Data.SshUsers),
        Devices = _tracker.Export(),
        // 속성이 늘어도 빠지지 않도록 통째로 복사한다
        Settings = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.SerializeToUtf8Bytes(Data.Settings))!,
    };

    private void OnSaved(bool ok)
    {
        if (_saveFailed == !ok) return;
        _saveFailed = !ok;
        UpdateStatus();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _names?.Dispose();
        _services?.Dispose();
        _feed.DeviceSeen -= OnDeviceSeen;
        _feed.DeviceLost -= OnDeviceLost;
        _feed.SweepCompleted -= OnSweepCompleted;
        _feed.StatusChanged -= OnStatusChanged;
        _refreshTimer.Dispose();
        _minuteTimer.Dispose();
        _copiedTimer.Dispose();
        _noticeTimer.Dispose();
    }
}
