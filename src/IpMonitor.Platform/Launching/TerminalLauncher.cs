using System.ComponentModel;
using System.Diagnostics;
using System.Net;
using IpMonitor.Core.Launching;

namespace IpMonitor.Platform.Launching;

/// <summary>PATH에서 실행 파일을 찾는다.</summary>
internal static class ExecutableFinder
{
    public static string? Find(string name, string path, IEnumerable<string> extraFolders, Func<string, bool> exists)
    {
        if (Path.IsPathRooted(name)) return exists(name) ? name : null;
        // 상대 경로 폴더는 현재 폴더에 놓인 파일을 실행하게 되므로 건너뛴다
        return path.Split(Path.PathSeparator)
            .Select(f => f.Trim().Trim('"'))
            .Concat(extraFolders)
            .Where(Path.IsPathFullyQualified)
            .Select(f => Path.Combine(f, name))
            .FirstOrDefault(exists);
    }

    public static string? FindOnThisPc(string name)
    {
        string[] extra = [];
        if (OperatingSystem.IsWindows())
        {
            if (!Path.HasExtension(name)) name += ".exe";
            // PuTTY 설치 프로그램은 PATH를 넣지 않을 수 있다
            if (name.Equals("putty.exe", StringComparison.OrdinalIgnoreCase))
                extra = new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86 }
                    .Select(Environment.GetFolderPath)
                    .Where(f => f.Length > 0)
                    .Select(f => Path.Combine(f, "PuTTY"))
                    .ToArray();
        }
        return Find(name, Environment.GetEnvironmentVariable("PATH") ?? "", extra, File.Exists);
    }
}

/// <summary>터미널 창을 띄운다. 비밀번호와 호스트 키 확인은 접속 프로그램에 맡긴다.</summary>
internal sealed class TerminalLauncher(TerminalOs os, Func<string, string?> find, Action<ProcessStartInfo> start)
    : ITerminalLauncher
{
    public static TerminalLauncher ForThisOS() => new(
        OperatingSystem.IsWindows() ? TerminalOs.Windows : OperatingSystem.IsMacOS() ? TerminalOs.MacOs : TerminalOs.Linux,
        ExecutableFinder.FindOnThisPc,
        info => Process.Start(info)?.Dispose());

    public bool OpenSsh(IPAddress address, string? user, string command) => Open(TerminalProtocol.Ssh, address, user, command);

    public bool OpenTelnet(IPAddress address, string command) => Open(TerminalProtocol.Telnet, address, null, command);

    private bool Open(TerminalProtocol protocol, IPAddress address, string? user, string template)
    {
        if (TerminalCommand.Create(os, protocol, address, user, template, find) is not { } command) return false;
        var windows = os == TerminalOs.Windows;
        var info = new ProcessStartInfo(command.FileName, command.Arguments)
        {
            // 셸 실행은 콘솔 프로그램에 새 창을 준다. 부모의 콘솔을 함께 쓰거나 숨겨지지 않는다
            UseShellExecute = windows,
            // cmd는 현재 폴더의 ssh를 먼저 고르므로 사용자가 파일을 놓기 어려운 곳에서 시작한다
            WorkingDirectory = windows ? Environment.SystemDirectory : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
        };
        try
        {
            start(info);
            return true;
        }
        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Terminal launch failed: {0}", e.Message);
            return false;
        }
    }
}
