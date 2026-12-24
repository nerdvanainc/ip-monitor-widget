using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using IpMonitor.Core.Launching;
using IpMonitor.Platform.Launching;

namespace IpMonitor.Platform.Tests;

// 진짜 터미널은 띄우지 않는다. 시작하려던 내용만 받아 본다
public class TerminalLauncherTests
{
    private static readonly IPAddress Address = IPAddress.Parse("192.0.2.5");
    private readonly List<ProcessStartInfo> _started = new();

    private TerminalLauncher Launcher(TerminalOs os, params string[] installed)
        => new(os, n => installed.Contains(n) ? "/bin/" + n : null, _started.Add);

    [Fact]
    public void Arguments_are_passed_as_a_list()
    {
        Assert.True(Launcher(TerminalOs.Linux, "xterm", "ssh").OpenSsh(Address, "pi", ""));
        var info = Assert.Single(_started);
        Assert.Equal("/bin/xterm", info.FileName);
        Assert.Equal(["-e", "/bin/ssh", "pi@192.0.2.5"], info.ArgumentList);
        Assert.Equal("", info.Arguments);
        Assert.False(info.UseShellExecute);
    }

    // 화면 없는 앱에서 콘솔 프로그램을 띄워도 창이 보여야 한다
    [Fact]
    public void Windows_opens_a_visible_window()
    {
        Assert.True(Launcher(TerminalOs.Windows, "telnet.exe", "cmd.exe").OpenTelnet(Address, ""));
        var info = Assert.Single(_started);
        Assert.True(info.UseShellExecute);
        Assert.False(info.CreateNoWindow);
        Assert.Equal(ProcessWindowStyle.Normal, info.WindowStyle);
        // cmd는 현재 폴더의 실행 파일을 먼저 고른다
        Assert.Equal(Environment.SystemDirectory, info.WorkingDirectory);
    }

    [Fact]
    public void Nothing_to_run_or_a_failed_start_returns_false()
    {
        Assert.False(Launcher(TerminalOs.Linux).OpenTelnet(Address, ""));
        Assert.False(Launcher(TerminalOs.Linux).OpenSsh(Address, "a b", "x {ip}"));
        Assert.Empty(_started);
        var failing = new TerminalLauncher(TerminalOs.Linux, _ => null, _ => throw new Win32Exception(2));
        Assert.False(failing.OpenTelnet(Address, "missing {ip}"));
    }

    [Fact]
    public void Executables_are_found_only_in_absolute_folders()
    {
        var a = Path.GetFullPath("a");
        var b = Path.GetFullPath("b");
        var files = new HashSet<string> { Path.Combine(b, "tool.exe"), Path.Combine("rel", "tool.exe") };
        var path = string.Join(Path.PathSeparator, "rel", "", a, $"\"{b}\"");
        Assert.Equal(Path.Combine(b, "tool.exe"), ExecutableFinder.Find("tool.exe", path, [], files.Contains));
        Assert.Equal(Path.Combine(b, "tool.exe"), ExecutableFinder.Find("tool.exe", "", [b], files.Contains));
        Assert.Null(ExecutableFinder.Find("tool.exe", "rel", [], files.Contains));
        Assert.Null(ExecutableFinder.Find("other", path, [], files.Contains));
        Assert.Equal(Path.Combine(b, "tool.exe"), ExecutableFinder.Find(Path.Combine(b, "tool.exe"), "", [], files.Contains));
    }

    [Fact]
    public void Factory_gives_a_launcher() => Assert.NotNull(PlatformServices.CreateTerminalLauncher());
}
