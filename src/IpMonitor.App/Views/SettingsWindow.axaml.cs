using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using IpMonitor.Core.Storage;
using IpMonitor.App.ViewModels;
using IpMonitor.Core.Text;

namespace IpMonitor.App.Views;

/// <summary>설정 창. 값은 바꾸는 즉시 적용된다. 규칙은 SettingsViewModel에 있다.</summary>
public partial class SettingsWindow : Window
{
    private static readonly string[] LanguageSettings = ["auto", "ko", "en"];

    private readonly SettingsViewModel _sv;
    private readonly bool _demo;
    private bool _loading;

    /// <summary>XAML 도구용. 실행에는 쓰지 않는다.</summary>
    public SettingsWindow() => throw new NotSupportedException();

    public SettingsWindow(SettingsViewModel sv, bool demo = false)
    {
        _sv = sv;
        _demo = demo;
        InitializeComponent();
        DataContext = sv;
        foreach (var box in new[] { HighlightBox, ThreadsBox, RangeBox, HotkeyBox, FilterBox, PortsBox, SshBox, TelnetBox })
        {
            box.LostFocus += (_, _) => Commit(box);
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) Commit(box);
            };
        }
        sv.PropertyChanged += OnChanged;
        Closing += (_, _) => CommitInputs();
        Closed += (_, _) => sv.PropertyChanged -= OnChanged;
        Deactivated += (_, _) => CommitInputs();
        Activated += (_, _) => Reload();
        ApplyStrings();
        Reload();
    }

    /// <summary>창 안의 [프로그램 종료]. 트레이가 없는 환경에서도 끝낼 수 있어야 한다.</summary>
    public event Action? ExitRequested;

    private string T(string key) => Strings.Get(key, _sv.Widget.Language);

    private void ApplyStrings()
    {
        _loading = true;
        Title = T("settings.title");
        AlwaysOnTopBox.Content = T("settings.always_on_top");
        ServicesBox.Content = T("settings.check_services");
        SoundBox.Content = T("settings.notify_sound");
        AutoStartBox.Content = T("settings.autostart");
        NoticesLabel.Text = T("settings.notices");
        ConflictBox.Content = T("settings.notify_conflict");
        NewDeviceBox.Content = T("settings.notify_new");
        FilterLabel.Text = T("settings.notify_filter");
        FilterHint.Text = T("settings.notify_filter_hint");
        ServicesLabel.Text = T("settings.services");
        PortsLabel.Text = T("settings.ports");
        PortsHint.Text = T("settings.ports_hint");
        SshLabel.Text = T("settings.ssh_command");
        SshHint.Text = T("settings.command_hint");
        TelnetLabel.Text = T("settings.telnet_command");
        ExportButton.Content = T("settings.export");
        ImportButton.Content = T("settings.import");
        HighlightLabel.Text = T("settings.highlight");
        LanguageLabel.Text = T("settings.language");
        HotkeyLabel.Text = T("settings.hotkey");
        ThreadsLabel.Text = T("settings.threads");
        RangeLabel.Text = T("settings.range");
        RangeHint.Text = T("settings.range_hint");
        AdaptersLabel.Text = T("settings.adapters");
        AdaptersEmpty.Text = T("settings.adapters_empty");
        VendorsLabel.Text = T("settings.vendors");
        VendorUpdateButton.Content = T("settings.vendors_update");
        VendorCancelButton.Content = T("settings.vendors_cancel");
        VendorsNote.Text = T("settings.vendors_note");
        AliasesLabel.Text = T("settings.aliases");
        AliasesEmpty.Text = T("settings.aliases_empty");
        AboutLabel.Text = T("settings.about");
        VersionText.Text = "IP Monitor Widget " + typeof(SettingsWindow).Assembly.GetName().Version?.ToString(3);
        MakerText.Text = T("settings.maker");
        CompanyLink.Content = T("settings.link_company");
        PageLink.Content = T("settings.link_page");
        var site = new Uri(_sv.Widget.Language == "ko" ? "https://nerdvana.co.kr/" : "https://nerdvana.co.kr/en/");
        CompanyLink.NavigateUri = site;
        PageLink.NavigateUri = new Uri(site, "ip-monitor-widget/");
        ExitButton.Content = T("settings.exit");
        DemoNote.Text = _demo ? T("settings.demo_note") : "";
        DemoNote.IsVisible = _demo;
        LanguageBox.ItemsSource = LanguageSettings.Select(s => T("settings.language." + s)).ToArray();
        LanguageBox.SelectedIndex = Math.Max(0, Array.IndexOf(LanguageSettings, _sv.Widget.Data.Settings.Language));
        _loading = false;
    }

    // 열 때와 다시 활성화될 때 바깥에서 바뀔 수 있는 값을 읽어 온다
    private void Reload()
    {
        _sv.ReloadAutoStart();
        _sv.ReloadAdapters();
        _sv.ReloadAliases();
        AlwaysOnTopBox.IsChecked = _sv.Widget.AlwaysOnTop;
        ServicesBox.IsChecked = _sv.Widget.Data.Settings.CheckServices;
        SoundBox.IsChecked = _sv.Widget.Data.Settings.NotifySound;
        ConflictBox.IsChecked = _sv.Widget.Data.Settings.NotifyConflict;
        NewDeviceBox.IsChecked = _sv.Widget.Data.Settings.NotifyNew;
        AutoStartBox.IsChecked = _sv.AutoStartEnabled;
        if (!FilterBox.IsFocused) FilterBox.Text = _sv.Widget.Data.Settings.NotifyNewFilter;
        if (!SshBox.IsFocused) SshBox.Text = _sv.Widget.Data.Settings.SshCommand;
        if (!TelnetBox.IsFocused) TelnetBox.Text = _sv.Widget.Data.Settings.TelnetCommand;
        if (!PortsBox.IsFocused) PortsBox.Text = _sv.PortsText;
        // 입력 중인 칸은 덮어쓰지 않는다
        if (!HighlightBox.IsFocused) HighlightBox.Text = _sv.HighlightText;
        if (!ThreadsBox.IsFocused) ThreadsBox.Text = _sv.ThreadsText;
        if (!RangeBox.IsFocused) RangeBox.Text = _sv.RangeText;
        if (!HotkeyBox.IsFocused) HotkeyBox.Text = _sv.HotkeyText;
    }

    private void OnChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case "": ApplyStrings(); break;
            case nameof(SettingsViewModel.HighlightText): HighlightBox.Text = _sv.HighlightText; break;
            case nameof(SettingsViewModel.ThreadsText): ThreadsBox.Text = _sv.ThreadsText; break;
            case nameof(SettingsViewModel.RangeText): RangeBox.Text = _sv.RangeText; break;
            case nameof(SettingsViewModel.PortsText): PortsBox.Text = _sv.PortsText; break;
            case nameof(SettingsViewModel.HotkeyText): HotkeyBox.Text = _sv.HotkeyText; break;
            case nameof(SettingsViewModel.AutoStartEnabled): AutoStartBox.IsChecked = _sv.AutoStartEnabled; break;
        }
    }

    private void Commit(TextBox box)
    {
        if (box == HighlightBox) _sv.CommitHighlight(box.Text);
        else if (box == ThreadsBox) _sv.CommitThreads(box.Text);
        else if (box == RangeBox) _sv.CommitRange(box.Text);
        else if (box == PortsBox) _sv.CommitPorts(box.Text);
        else if (box == FilterBox || box == SshBox || box == TelnetBox) CommitTexts();
        // 고치지 않았으면 다시 검사하지 않는다. 포커스 이동만으로 오류 표시가 지워지지 않게 한다
        else if ((box.Text ?? "").Trim() != _sv.HotkeyText || _sv.Widget.HotkeyFailed) _sv.CommitHotkey(box.Text);
    }

    private void CommitTexts() => _sv.Widget.SetTexts((FilterBox.Text ?? "").Trim(), (SshBox.Text ?? "").Trim(), (TelnetBox.Text ?? "").Trim());

    private void CommitInputs()
    {
        CommitTexts();
        Commit(PortsBox);
        Commit(HighlightBox);
        Commit(ThreadsBox);
        Commit(RangeBox);
        if ((HotkeyBox.Text ?? "").Trim() != _sv.HotkeyText) Commit(HotkeyBox);
    }

    private void Services_Click(object? sender, RoutedEventArgs e)
        => _sv.Widget.SetCheckServices(ServicesBox.IsChecked == true);

    private void Sound_Click(object? sender, RoutedEventArgs e)
        => _sv.Widget.SetNotifySound(SoundBox.IsChecked == true);

    private void Conflict_Click(object? sender, RoutedEventArgs e)
        => _sv.Widget.SetNotifyConflict(ConflictBox.IsChecked == true);

    private void NewDevice_Click(object? sender, RoutedEventArgs e)
        => _sv.Widget.SetNotifyNew(NewDeviceBox.IsChecked == true);

    private static readonly FilePickerFileType Csv = new("CSV") { Patterns = ["*.csv"], MimeTypes = ["text/csv"], AppleUniformTypeIdentifiers = ["public.comma-separated-values-text"] };

    private async void Export_Click(object? sender, RoutedEventArgs e)
    {
        try
        {
            using var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                SuggestedFileName = "ip-monitor-aliases.csv", DefaultExtension = "csv", FileTypeChoices = [Csv],
            });
            if (file is null) return;
            await using (var stream = await file.OpenWriteAsync())
            {
                if (stream.CanSeek) stream.SetLength(0); // 더 긴 옛 파일의 끝이 남지 않게 한다
                await stream.WriteAsync(_sv.ExportAliases());
            }
            _sv.ReportExport(true);
        }
        catch (Exception x)
        {
            System.Diagnostics.Trace.TraceWarning("Alias export failed: {0}", x.Message);
            _sv.ReportExport(false);
        }
    }

    private async void Import_Click(object? sender, RoutedEventArgs e)
    {
        byte[]? data = null;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { FileTypeFilter = [Csv, FilePickerFileTypes.All] });
            if (files.Count == 0) return;
            using var file = files[0];
            await using var stream = await file.OpenReadAsync();
            // 한도를 한 바이트 넘기면 형식 검사에서 거절된다. 큰 파일을 통째로 읽지 않는다
            var buffer = new byte[AliasCsv.MaxBytes + 1];
            data = buffer[..await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false)];
        }
        catch (Exception x)
        {
            System.Diagnostics.Trace.TraceWarning("Alias import failed: {0}", x.Message);
        }
        await _sv.ImportAliasesAsync(data, async count => await ThemedDialog.ChooseAsync(this,
            string.Format(T("settings.import_conflict"), count), T("settings.import"),
            T("settings.import_replace"), T("settings.import_keep"), T("dialog.cancel")) switch { 0 => true, 1 => false, _ => null });
    }

    private void AlwaysOnTop_Click(object? sender, RoutedEventArgs e)
        => _sv.Widget.SetAlwaysOnTop(AlwaysOnTopBox.IsChecked == true);

    private void AutoStart_Click(object? sender, RoutedEventArgs e)
    {
        _sv.SetAutoStart(AutoStartBox.IsChecked == true);
        AutoStartBox.IsChecked = _sv.AutoStartEnabled;
    }

    private void Language_Changed(object? sender, SelectionChangedEventArgs e)
    {
        if (_loading || LanguageBox.SelectedIndex < 0) return;
        var setting = LanguageSettings[LanguageBox.SelectedIndex];
        // 선택 처리 중에 항목 목록을 다시 만들면 안 되므로 뒤로 미룬다
        Avalonia.Threading.Dispatcher.UIThread.Post(() => _sv.Widget.SetLanguageSetting(setting));
    }

    private async void VendorUpdate_Click(object? sender, RoutedEventArgs e) => await _sv.UpdateVendorsAsync();
    private void VendorCancel_Click(object? sender, RoutedEventArgs e) => _sv.CancelVendorUpdate();

    private void DeleteAlias_Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: AliasItem item }) _sv.DeleteAlias(item);
    }

    private void Exit_Click(object? sender, RoutedEventArgs e) => ExitRequested?.Invoke();
}
