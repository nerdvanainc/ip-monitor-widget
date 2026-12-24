namespace IpMonitor.Platform.AutoStart;

/// <summary>파일 하나의 존재로 켜고 끄는 방식의 공통 부분.</summary>
internal abstract class FileAutoStart(string folder, string fileName, Func<string?> executable) : IAutoStart
{
    private string FilePath => Path.Combine(folder, fileName);

    protected abstract string Content(string executablePath);

    protected virtual bool IsActive(string content) => true;

    public bool IsEnabled()
    {
        try
        {
            return File.Exists(FilePath) && IsActive(File.ReadAllText(FilePath));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public bool Set(bool enabled)
    {
        try
        {
            if (enabled)
            {
                var exe = executable();
                if (!AutoStartContent.IsUsablePath(exe)) return false;
                Directory.CreateDirectory(folder);
                File.WriteAllText(FilePath, Content(exe)); // BOM 없는 UTF-8
            }
            else if (File.Exists(FilePath))
            {
                File.Delete(FilePath);
            }
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

/// <summary>Linux: ~/.config/autostart의 .desktop 파일.</summary>
internal sealed class DesktopAutoStart(string folder, Func<string?> executable)
    : FileAutoStart(folder, "ipmonitorwidget.desktop", executable)
{
    protected override string Content(string executablePath) => AutoStartContent.DesktopEntry(executablePath);

    // 데스크톱 환경의 시작 프로그램 설정에서 끄면 파일을 지우지 않고 Hidden을 넣기도 한다
    protected override bool IsActive(string content)
        => !content.Split('\n').Any(l => l.Trim() is "Hidden=true" or "X-GNOME-Autostart-enabled=false");
}

/// <summary>macOS: ~/Library/LaunchAgents의 plist. 다음 로그인부터 적용된다.</summary>
internal sealed class LaunchAgentAutoStart(string folder, Func<string?> executable)
    : FileAutoStart(folder, AutoStartContent.LaunchAgentLabel + ".plist", executable)
{
    protected override string Content(string executablePath) => AutoStartContent.LaunchAgentPlist(executablePath);
}
