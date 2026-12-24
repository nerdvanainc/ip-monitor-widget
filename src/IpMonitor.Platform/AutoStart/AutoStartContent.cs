using System.Diagnostics.CodeAnalysis;
using System.Security;
using System.Text;

namespace IpMonitor.Platform.AutoStart;

/// <summary>자동 실행 파일의 내용 생성. 파일 쓰기와 분리해 어느 OS에서나 시험한다.</summary>
internal static class AutoStartContent
{
    public const string LaunchAgentLabel = "com.nerdvana.ipmonitorwidget";

    /// <summary>제어 문자가 있으면 파일에 다른 줄을 끼워 넣을 수 있으므로 거부한다.</summary>
    public static bool IsUsablePath([NotNullWhen(true)] string? path)
        => !string.IsNullOrEmpty(path) && !path.Any(char.IsControl);

    /// <summary>
    /// Desktop Entry 규격의 Exec 인용. 따옴표 안 특수 문자를 백슬래시로 처리한 뒤,
    /// 문자열 값 자체의 규칙 때문에 백슬래시를 한 번 더 겹친다. %는 필드 코드라 두 번 쓴다.
    /// </summary>
    public static string QuoteExec(string path)
    {
        var quoted = new StringBuilder("\"");
        foreach (var c in path)
        {
            if (c is '"' or '`' or '$' or '\\') quoted.Append('\\');
            quoted.Append(c);
        }
        quoted.Append('"');
        return quoted.ToString().Replace("\\", "\\\\").Replace("%", "%%");
    }

    public static string DesktopEntry(string executable) =>
        "[Desktop Entry]\n" +
        "Type=Application\n" +
        "Name=IP Monitor Widget\n" +
        "Exec=" + QuoteExec(executable) + "\n" +
        "Terminal=false\n" +
        "X-GNOME-Autostart-enabled=true\n";

    public static string LaunchAgentPlist(string executable) =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
        "<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n" +
        "<plist version=\"1.0\">\n" +
        "<dict>\n" +
        "  <key>Label</key>\n" +
        "  <string>" + LaunchAgentLabel + "</string>\n" +
        "  <key>ProgramArguments</key>\n" +
        "  <array>\n" +
        "    <string>" + SecurityElement.Escape(executable) + "</string>\n" +
        "  </array>\n" +
        "  <key>RunAtLoad</key>\n" +
        "  <true/>\n" +
        "</dict>\n" +
        "</plist>\n";
}
