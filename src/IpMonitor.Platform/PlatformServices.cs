using IpMonitor.Core;
using IpMonitor.Platform.Arp;
using IpMonitor.Platform.AutoStart;
using IpMonitor.Platform.Hotkey;
using IpMonitor.Platform.Launching;
using IpMonitor.Platform.Naming;
using IpMonitor.Platform.Net;
using IpMonitor.Platform.Ping;
using IpMonitor.Platform.Probing;
using IpMonitor.Platform.Sound;

namespace IpMonitor.Platform;

/// <summary>
/// OS별 구현을 실행 시점에 고른다. 어셈블리 하나를 세 OS에 그대로 배포하기 위해 컴파일 조건을 쓰지 않는다.
/// </summary>
public static class PlatformServices
{
    private const string AppName = "IpMonitorWidget";

    public static INetworkInterfaces CreateInterfaces() => new SystemNetworkInterfaces();

    public static IHostNameResolver CreateHostNameResolver() => new HostNameResolver();

    public static IServiceProber CreateServiceProber() => new TcpServiceProber();

    public static ITerminalLauncher CreateTerminalLauncher() => TerminalLauncher.ForThisOS();

    public static INoticeSound CreateNoticeSound() => NoticeSound.ForThisOS();

    public static IPinger CreatePinger() => new SystemPinger();

    public static IArpProber CreateArpProber()
    {
        if (OperatingSystem.IsWindows()) return new WindowsArpProber();
        if (OperatingSystem.IsLinux()) return TableArpProber.ForLinux();
        if (OperatingSystem.IsMacOS()) return TableArpProber.ForMacOS();
        throw new PlatformNotSupportedException("ARP lookup is not supported on this OS");
    }

    public static IAutoStart CreateAutoStart()
    {
        Func<string?> exe = () => Environment.ProcessPath;
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (OperatingSystem.IsWindows())
            return new RegistryAutoStart(@"Software\Microsoft\Windows\CurrentVersion\Run", exe);
        if (OperatingSystem.IsLinux())
        {
            // XDG 규격: 상대 경로인 XDG_CONFIG_HOME은 무시한다
            var config = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
            if (string.IsNullOrEmpty(config) || !Path.IsPathRooted(config)) config = Path.Combine(home, ".config");
            return new DesktopAutoStart(Path.Combine(config, "autostart"), exe);
        }
        if (OperatingSystem.IsMacOS())
            return new LaunchAgentAutoStart(Path.Combine(home, "Library", "LaunchAgents"), exe);
        throw new PlatformNotSupportedException($"{AppName} auto start is not supported on this OS");
    }

    /// <summary>전역 단축키는 Windows만 지원한다. 다른 OS에서는 null.</summary>
    public static IGlobalHotkey? CreateHotkey() => OperatingSystem.IsWindows() ? new WindowsHotkey() : null;
}
