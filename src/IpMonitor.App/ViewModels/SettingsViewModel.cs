using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Text;
using IpMonitor.Core;
using IpMonitor.Core.Storage;
using IpMonitor.Core.Text;
using IpMonitor.Core.Vendors;
using IpMonitor.Platform;

namespace IpMonitor.App.ViewModels;

public sealed class AdapterItem(string id, string name, string detail, bool isChecked, Action<string, bool>? changed) : ObservableObject
{
    private bool _isChecked = isChecked;

    public string Id { get; } = id;
    public string Name { get; } = name;
    /// <summary>지금 스캔할 수 있는지. 아니면 흐리게 보이고 고를 수 없다.</summary>
    public bool IsAvailable => changed is not null;
    /// <summary>대역이나 스캔할 수 없는 이유, 가상 표시.</summary>
    public string Detail { get; } = detail;

    public bool IsChecked
    {
        get => _isChecked;
        set { if (Set(ref _isChecked, value)) changed?.Invoke(Id, value); }
    }
}

public sealed record AliasItem(MacAddress Mac, string Alias, string DeleteText)
{
    public string MacText => Mac.ToString();
}

/// <summary>설정 창의 상태와 규칙. 바꾼 값은 바로 위젯에 적용된다.</summary>
public sealed class SettingsViewModel : ObservableObject, IDisposable
{
    private const int MinHighlight = 1, MaxHighlight = 120, MinThreads = 16, MaxThreads = 256;

    public delegate Task<VendorUpdateResult> VendorUpdate(VendorDatabase current, IProgress<double> progress, CancellationToken cancel);

    private readonly WidgetViewModel _vm;
    private readonly Func<IReadOnlyList<ScanTarget>> _adapterSource;
    private readonly Func<IReadOnlyList<UnavailableAdapter>> _unavailableSource;
    private readonly IAutoStart _autoStart;
    private readonly Func<string, bool>? _registerHotkey;
    private readonly VendorUpdate _update;
    private CancellationTokenSource? _cancel;
    private string? _rangeErrorKey;
    private string _rangeText, _highlightText, _threadsText, _hotkeyText;
    private string _portsText, _aliasMessage = "";
    private string? _portsErrorKey;
    private string? _hotkeyErrorKey, _autoStartErrorKey, _vendorMessageKey;
    private bool _autoStartEnabled, _isUpdating;
    private double _vendorProgress;

    /// <param name="registerHotkey">null이면 이 OS는 전역 단축키가 없어 설정에서 숨긴다.</param>
    public SettingsViewModel(WidgetViewModel vm, Func<IReadOnlyList<ScanTarget>> adapters,
        Func<IReadOnlyList<UnavailableAdapter>> unavailable, IAutoStart autoStart, Func<string, bool>? registerHotkey, VendorUpdate update)
    {
        _vm = vm;
        _adapterSource = adapters;
        _unavailableSource = unavailable;
        _autoStart = autoStart;
        _registerHotkey = registerHotkey;
        _update = update;
        _highlightText = Number(vm.Data.Settings.HighlightMinutes);
        _threadsText = Number(vm.Data.Settings.ScanThreads);
        _rangeText = vm.Data.Settings.ScanRange;
        _portsText = vm.Data.Settings.ExtraPorts;
        _hotkeyText = vm.Data.Settings.Hotkey;
        if (vm.HotkeyFailed && registerHotkey is not null) _hotkeyErrorKey = "settings.hotkey_conflict";
        ReloadAutoStart();
        ReloadAdapters();
        ReloadAliases();
        vm.PropertyChanged += OnWidgetChanged;
    }

    private static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
    private string T(string key) => Strings.Get(key, _vm.Language);
    private string Optional(string? key) => key is null ? "" : T(key);

    public WidgetViewModel Widget => _vm;
    public ObservableCollection<AdapterItem> Adapters { get; } = new();
    public ObservableCollection<AliasItem> Aliases { get; } = new();

    public string HighlightText => _highlightText;
    public string ThreadsText => _threadsText;
    public string RangeText => _rangeText;
    public string PortsText => _portsText;
    public string PortsError => Optional(_portsErrorKey);
    public string AliasMessage => _aliasMessage;
    public string RangeError => Optional(_rangeErrorKey);
    public string HotkeyText => _hotkeyText;
    public bool HotkeyAvailable => _registerHotkey is not null;
    public string HotkeyError => Optional(_hotkeyErrorKey);
    public bool AutoStartEnabled => _autoStartEnabled;
    public string AutoStartError => Optional(_autoStartErrorKey);

    public bool IsUpdating => _isUpdating;
    /// <summary>0~100.</summary>
    public double VendorProgress => _vendorProgress;
    public string VendorMessage => Optional(_vendorMessageKey);
    public string VendorInfo => string.Format(CultureInfo.InvariantCulture, T("settings.vendors_info"),
        _vm.Vendors.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), _vm.Vendors.Count);

    private void OnWidgetChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(WidgetViewModel.Language):
                ReloadAdapters();
                ReloadAliases();
                Raise(""); // 창의 모든 문구를 다시 읽게 한다
                break;
            case nameof(WidgetViewModel.Data):
                ReloadAliases();
                break;
        }
    }

    public void CommitHighlight(string? text)
    {
        if (int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
            _vm.SetHighlightMinutes(Math.Clamp(n, MinHighlight, MaxHighlight));
        _highlightText = Number(_vm.Data.Settings.HighlightMinutes);
        // 값이 그대로여도 입력칸을 확정된 값으로 되돌린다
        Raise(nameof(HighlightText));
    }

    public void CommitThreads(string? text)
    {
        if (int.TryParse(text?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n))
            _vm.SetScanThreads(Math.Clamp(n, MinThreads, MaxThreads));
        _threadsText = Number(_vm.Data.Settings.ScanThreads);
        Raise(nameof(ThreadsText));
    }

    /// <summary>형식이 틀리면 적용하지 않고, 고칠 수 있게 입력은 그대로 둔다.</summary>
    public void CommitRange(string? text)
    {
        _rangeText = (text ?? "").Trim();
        if (!_vm.SetScanRange(_rangeText)) _rangeErrorKey = "settings.range_invalid";
        else CheckRange();
        Raise(nameof(RangeText));
        Raise(nameof(RangeError));
    }

    /// <summary>형식이 틀리면 적용하지 않고, 고칠 수 있게 입력은 그대로 둔다.</summary>
    public void CommitPorts(string? text)
    {
        _portsText = (text ?? "").Trim();
        _portsErrorKey = _vm.SetExtraPorts(_portsText) ? null : "settings.ports_invalid";
        Raise(nameof(PortsText));
        Raise(nameof(PortsError));
    }

    // ---- 별명 파일 ----

    public byte[] ExportAliases() => AliasCsv.Export(_vm.Data.Aliases, _vm.Data.SshUsers);

    public void ReportExport(bool ok) => SetAliasMessage(T(ok ? "settings.export_done" : "settings.export_failed"));

    /// <param name="data">읽지 못했으면 null.</param>
    /// <param name="replace">다른 값이 있는 장치 수를 받아 바꿀지 묻는다. 취소하면 null.</param>
    public async Task ImportAliasesAsync(byte[]? data, Func<int, Task<bool?>> replace)
    {
        if (data is null || AliasCsv.Parse(data, KoreanExcel()) is not { } file)
        {
            SetAliasMessage(T("settings.import_invalid"));
            return;
        }
        var conflicts = AliasCsv.Merge(_vm.Data.Aliases, _vm.Data.SshUsers, file.Entries, false).Conflicts;
        var overwrite = false;
        if (conflicts > 0)
        {
            if (await replace(conflicts) is not { } answer) return;
            overwrite = answer;
        }
        var result = _vm.ImportAliases(file.Entries, overwrite);
        SetAliasMessage(string.Format(CultureInfo.InvariantCulture, T("settings.import_done"), result.Added, result.Changed, file.Skipped));
    }

    // 한국어 엑셀의 "CSV(쉼표로 분리)"는 UTF-8이 아니라 cp949로 저장한다
    private static Encoding KoreanExcel()
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
        return Encoding.GetEncoding(949);
    }

    private void SetAliasMessage(string text)
    {
        _aliasMessage = text;
        Raise(nameof(AliasMessage));
    }

    private void CheckRange()
    {
        // 잘못 적어 둔 입력에 대한 안내는 고칠 때까지 남긴다
        if (_rangeErrorKey == "settings.range_invalid" && !ScanRanges.TryParse(_rangeText, out _)) return;
        _rangeErrorKey = _vm.IsRangeOutside(_adapterSource()) ? "settings.range_outside" : null;
        Raise(nameof(RangeError));
    }

    /// <summary>형식이 틀리거나 등록에 실패하면 이전 단축키를 유지하고 다시 등록한다.</summary>
    public void CommitHotkey(string? text)
    {
        if (_registerHotkey is null) return;
        var wanted = (text ?? "").Trim();
        var old = _vm.Data.Settings.Hotkey;
        if (wanted == old && !_vm.HotkeyFailed)
        {
            _hotkeyText = old;
        }
        else if (!HotkeyParser.TryParse(wanted, out _, out _))
        {
            _hotkeyText = old;
            _hotkeyErrorKey = "settings.hotkey_invalid";
        }
        else if (_registerHotkey(wanted))
        {
            _vm.Data.Settings.Hotkey = _hotkeyText = wanted;
            _hotkeyErrorKey = null;
            _vm.HotkeyFailed = false;
            _vm.Persist();
        }
        else
        {
            _hotkeyText = old;
            var restored = wanted != old && _registerHotkey(old);
            _vm.HotkeyFailed = !restored;
            _hotkeyErrorKey = restored || wanted == old ? "settings.hotkey_conflict" : "settings.hotkey_restore_failed";
        }
        Raise(nameof(HotkeyText));
        Raise(nameof(HotkeyError));
    }

    public void ReloadAutoStart()
    {
        _autoStartEnabled = ReadAutoStart();
        Raise(nameof(AutoStartEnabled));
    }

    private bool ReadAutoStart()
    {
        try { return _autoStart.IsEnabled(); }
        catch (Exception) { return false; }
    }

    public void SetAutoStart(bool enabled)
    {
        bool ok;
        try { ok = _autoStart.Set(enabled); }
        catch (Exception) { ok = false; }
        _autoStartErrorKey = ok ? null : "settings.autostart_error";
        if (ok) _vm.AutoStartFailed = false;
        _autoStartEnabled = ok ? enabled : ReadAutoStart();
        Raise(nameof(AutoStartEnabled));
        Raise(nameof(AutoStartError));
    }

    /// <summary>어댑터 하나에 주소가 여럿이면 한 줄로 묶는다.</summary>
    public void ReloadAdapters()
    {
        CheckRange();
        var choices = _vm.Data.Settings.Interfaces;
        var wanted = new List<AdapterItem>();
        foreach (var group in _adapterSource().GroupBy(t => t.InterfaceId))
        {
            var first = group.First();
            var detail = string.Join(", ", group.Select(Subnet.Cidr).Distinct());
            if (first.IsVirtual) detail += " · " + T("settings.virtual");
            var on = choices.TryGetValue(group.Key, out var chosen) ? chosen : !first.IsVirtual;
            wanted.Add(new AdapterItem(group.Key, first.Name, detail, on, (id, enabled) =>
            {
                _vm.SetInterface(id, enabled);
                CheckRange(); // 범위에 닿는지는 고른 어댑터에 달려 있다
            }));
        }
        // 저장한 선택은 그대로 두고 표시만 해제한다. 연결되면 원래 선택으로 돌아온다
        wanted.AddRange(_unavailableSource().OrderBy(a => a.IsVirtual).ThenBy(a => a.Issue)
            .Where(a => wanted.All(w => w.Id != a.InterfaceId)).ToList()
            .Select(a => new AdapterItem(a.InterfaceId, a.Name,
                T("settings.adapter." + a.Issue) + (a.IsVirtual ? " · " + T("settings.virtual") : ""), false, null)));
        // 바뀐 것이 없으면 그대로 둔다. 창을 누르는 순간 다시 채우면 첫 클릭이 사라진다
        if (wanted.Select(a => (a.Id, a.Name, a.Detail, a.IsChecked, a.IsAvailable))
            .SequenceEqual(Adapters.Select(a => (a.Id, a.Name, a.Detail, a.IsChecked, a.IsAvailable)))) return;
        Adapters.Clear();
        foreach (var item in wanted) Adapters.Add(item);
        Raise(nameof(HasNoAdapters));
    }

    public bool HasNoAdapters => !Adapters.Any(a => a.IsAvailable);

    public void ReloadAliases()
    {
        var delete = T("settings.delete");
        var wanted = new List<AliasItem>();
        foreach (var (key, alias) in _vm.Data.Aliases.OrderBy(p => p.Value, StringComparer.CurrentCulture))
            if (MacAddress.TryParse(key, out var mac)) wanted.Add(new AliasItem(mac, alias, delete));
        // 바뀐 것이 없으면 그대로 둔다. 다시 채우면 누르려던 버튼이 사라진다
        if (wanted.SequenceEqual(Aliases)) return;
        Aliases.Clear();
        foreach (var item in wanted) Aliases.Add(item);
        Raise(nameof(HasNoAliases));
    }

    public bool HasNoAliases => Aliases.Count == 0;

    public void DeleteAlias(AliasItem item)
    {
        _vm.DeleteAlias(item.Mac);
        ReloadAliases();
    }

    public async Task UpdateVendorsAsync()
    {
        if (_isUpdating) return;
        using var cancel = new CancellationTokenSource();
        _cancel = cancel;
        _isUpdating = true;
        _vendorProgress = 0;
        _vendorMessageKey = null;
        RaiseVendor();
        try
        {
            var result = await _update(_vm.Vendors, new UiProgress(this), cancel.Token);
            if (result is { Ok: true, Database: { } database })
            {
                _vm.Vendors = database;
                _vendorMessageKey = "settings.vendors_done";
            }
            else
            {
                var code = result.ErrorCode is "timeout" or "rejected" or "invalid" or "save" ? result.ErrorCode : "network";
                _vendorMessageKey = "settings.vendors_error." + code;
            }
        }
        catch (OperationCanceledException)
        {
            _vendorMessageKey = "settings.vendors_cancelled";
        }
        catch (Exception e)
        {
            System.Diagnostics.Trace.TraceError("Vendor update failed: {0}", e);
            _vendorMessageKey = "settings.vendors_error.invalid";
        }
        finally
        {
            _cancel = null;
            _isUpdating = false;
            RaiseVendor();
        }
    }

    public void CancelVendorUpdate() => _cancel?.Cancel();

    private void RaiseVendor()
    {
        Raise(nameof(IsUpdating));
        Raise(nameof(VendorProgress));
        Raise(nameof(VendorMessage));
        Raise(nameof(VendorInfo));
    }

    private sealed class UiProgress(SettingsViewModel owner) : IProgress<double>
    {
        public void Report(double value) => owner._vm.Post(() =>
        {
            owner._vendorProgress = value * 100;
            owner.Raise(nameof(VendorProgress));
        });
    }

    public void Dispose()
    {
        CancelVendorUpdate();
        _vm.PropertyChanged -= OnWidgetChanged;
    }
}
