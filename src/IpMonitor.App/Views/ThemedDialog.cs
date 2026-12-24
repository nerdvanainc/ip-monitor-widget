using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using IpMonitor.Core.Launching;
using IpMonitor.Core.Text;

namespace IpMonitor.App.Views;

/// <summary>위젯과 같은 어두운 색의 작은 창. Esc와 닫기 단추는 마지막 단추(아니오, 취소)와 같다.</summary>
public sealed class ThemedDialog : Window
{
    private int _answer = -1;

    private ThemedDialog(string text, string title, Control? input, params string[] buttons)
    {
        Title = title;
        Width = 420;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        for (var i = 0; i < buttons.Length; i++)
        {
            var index = i;
            // 창이 갑자기 떠서 치던 Enter가 "예"가 되지 않도록 기본 단추를 두지 않는다
            var button = new Button
            {
                Content = buttons[i], MinWidth = 84, IsCancel = i == buttons.Length - 1, HorizontalContentAlignment = HorizontalAlignment.Center,
            };
            if (i == 0) button.Classes.Add("primary");
            button.Click += (_, _) => Finish(index);
            row.Children.Add(button);
        }
        var body = new StackPanel { Margin = new Thickness(20, 18, 20, 16), Spacing = 18, Children = { new TextBlock { Text = text, TextWrapping = Avalonia.Media.TextWrapping.Wrap } } };
        if (input is not null) body.Children.Add(input);
        body.Children.Add(row);
        Content = body;
    }

    /// <summary>false를 돌려주면 창을 닫지 않는다.</summary>
    private Func<int, bool>? CanFinish { get; init; }

    private void Finish(int index)
    {
        if (CanFinish?.Invoke(index) == false) return;
        _answer = index;
        Close();
    }

    // 창은 비동기로 뜨므로 기다리는 동안에도 스캔과 화면 갱신이 계속된다
    private async Task<int> RunAsync(Window owner)
    {
        Icon = owner.Icon;
        Topmost = owner.Topmost;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        await ShowDialog(owner);
        return _answer;
    }

    public static async Task<bool> AskAsync(Window owner, string text, string title, string language)
        => await ChooseAsync(owner, text, title, Strings.Get("dialog.yes", language), Strings.Get("dialog.no", language)) == 0;

    /// <summary>누른 단추의 순서. 그냥 닫으면 -1이다.</summary>
    public static Task<int> ChooseAsync(Window owner, string text, string title, params string[] buttons)
        => new ThemedDialog(text, title, null, buttons).RunAsync(owner);

    /// <summary>취소하면 null.</summary>
    public static async Task<string?> AskSshUserAsync(Window owner, string device, string current, string language)
    {
        var box = new TextBox { Text = current, MaxLength = 64 };
        var error = new TextBlock { Text = Strings.Get("ssh.user_invalid", language), IsVisible = false, Margin = new Thickness(0, 4, 0, 0) };
        error.Classes.Add("error");
        string Value() => (box.Text ?? "").Trim();
        var dialog = new ThemedDialog(string.Format(Strings.Get("ssh.user_prompt", language), device), "SSH",
            new StackPanel { Children = { box, error } }, Strings.Get("dialog.ok", language), Strings.Get("dialog.cancel", language))
        {
            CanFinish = index => index != 0 || !(error.IsVisible = Value().Length > 0 && !TerminalCommand.IsValidUserName(Value())),
        };
        // 사용자가 직접 연 창이므로 입력칸의 Enter는 확인이다
        box.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) dialog.Finish(0); };
        dialog.Opened += (_, _) => { box.Focus(); box.SelectAll(); };
        return await dialog.RunAsync(owner) == 0 ? Value() : null;
    }
}
