using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Styling;
using IpMonitor.App.ViewModels;
using IpMonitor.Core;
using IpMonitor.Core.History;
using IpMonitor.Core.Text;

namespace IpMonitor.App.Views;

/// <summary>장치 하나의 접속 이력. 다른 장치를 고르면 같은 창에 바꿔 보여 준다.</summary>
public sealed class HistoryWindow : Window
{
    private const int MaxRows = 1000;

    private readonly WidgetViewModel _vm;
    private readonly TextBlock _summary = new() { FontWeight = Avalonia.Media.FontWeight.SemiBold };
    private readonly TextBlock _note = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 10) };
    private readonly ListBox _list = new() { Background = Avalonia.Media.Brushes.Transparent, Padding = new Thickness(0) };
    private MacAddress _mac;

    public HistoryWindow(WidgetViewModel vm)
    {
        _vm = vm;
        Width = 540;
        Height = 420;
        MinWidth = 320;
        MinHeight = 200;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        _note.Classes.Add("muted");
        _note.Classes.Add("small");
        _list.Styles.Add(new Style(x => x.OfType<ListBoxItem>())
        {
            Setters = { new Setter(PaddingProperty, new Thickness(4, 3)), new Setter(MinHeightProperty, 0d) },
        });
        _list.ItemTemplate = new FuncDataTemplate<string>((text, _) => new TextBlock { Text = text });
        var panel = new DockPanel { Margin = new Thickness(16) };
        DockPanel.SetDock(_summary, Dock.Top);
        DockPanel.SetDock(_note, Dock.Top);
        panel.Children.AddRange([_summary, _note, _list]);
        Content = panel;
        vm.HistoryChanged += Reload;
        vm.PropertyChanged += OnWidgetChanged;
        Closed += (_, _) =>
        {
            vm.HistoryChanged -= Reload;
            vm.PropertyChanged -= OnWidgetChanged;
        };
    }

    internal string Summary => _summary.Text ?? "";
    internal IReadOnlyList<string> Lines { get; private set; } = [];

    public void Load(MacAddress mac)
    {
        _mac = mac;
        Reload();
    }

    private void OnWidgetChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(WidgetViewModel.Language) or nameof(WidgetViewModel.Data)) Reload();
    }

    private string T(string key, params object[] args) => string.Format(CultureInfo.InvariantCulture, Strings.Get(key, _vm.Language), args);

    private void Reload()
    {
        var history = _vm.HistoryOf(_mac);
        Title = T("history.title", _vm.NameOf(_mac));
        _summary.Text = T("history.summary", history.LastDay, history.LastWeek);
        _note.Text = T("history.note");
        Lines = Describe(history.Rows).Take(MaxRows).ToArray();
        _list.ItemsSource = Lines.Count > 0 ? Lines : [T("history.empty")];
    }

    // 이 장치의 사건 사이에 있는 위젯 시작만, 이어진 것은 하나만 보인다
    private IEnumerable<string> Describe(IReadOnlyList<HistoryRow> rows)
    {
        var last = rows.Count;
        while (last > 0 && rows[last - 1].Entry.Event == HistoryEvent.Started) last--;
        for (var i = 0; i < last; i++)
        {
            var (entry, lasted) = rows[i];
            if (entry.Event == HistoryEvent.Started && rows[i + 1].Entry.Event == HistoryEvent.Started) continue;
            var parts = new[]
            {
                entry.Time.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
                T("history." + entry.Event.ToString().ToLowerInvariant()), entry.Ip,
                lasted is { } t ? T("history.lasted", DurationLabel.Format(t, _vm.Language)) : "",
            };
            yield return string.Join("   ", parts.Where(p => p.Length > 0));
        }
    }
}
