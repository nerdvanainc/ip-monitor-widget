using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using IpMonitor.Core.Text;

namespace IpMonitor.App.Views;

/// <summary>위젯과 같은 어두운 색의 예/아니오 창. Esc와 닫기 단추는 "아니오"다.</summary>
public sealed class ThemedDialog : Window
{
    private ThemedDialog(string text, string title, string language)
    {
        Title = title;
        Width = 420;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        // 창이 갑자기 떠서 치던 Enter가 "예"가 되지 않도록 기본 단추를 두지 않는다
        var yes = new Button { Content = Strings.Get("dialog.yes", language), MinWidth = 84 };
        yes.Classes.Add("primary");
        var no = new Button { Content = Strings.Get("dialog.no", language), IsCancel = true, MinWidth = 84 };
        yes.HorizontalContentAlignment = no.HorizontalContentAlignment = HorizontalAlignment.Center;
        yes.Click += (_, _) => Close(true);
        no.Click += (_, _) => Close(false);
        Content = new StackPanel
        {
            Margin = new Thickness(20, 18, 20, 16),
            Spacing = 18,
            Children =
            {
                new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
                    Children = { yes, no },
                },
            },
        };
    }

    /// <summary>창은 비동기로 뜨므로 기다리는 동안에도 스캔과 화면 갱신이 계속된다.</summary>
    public static Task<bool> AskAsync(Window owner, string text, string title, string language)
    {
        var dialog = new ThemedDialog(text, title, language)
        {
            Icon = owner.Icon,
            Topmost = owner.Topmost,
            WindowStartupLocation = WindowStartupLocation.CenterScreen,
        };
        return dialog.ShowDialog<bool>(owner);
    }
}
