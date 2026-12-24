using System.Net;
using IpMonitor.Core.Launching;
using static IpMonitor.Core.Tests.TestData;

namespace IpMonitor.Core.Tests;

public class TerminalCommandTests
{
    private static Func<string, string?> Has(params string[] names) => n => names.Contains(n) ? "/bin/" + n : null;

    private static IEnumerable<string>? Line(TerminalCommand? c) => c is null ? null : [c.FileName, .. c.Arguments];

    private static IEnumerable<string>? Ssh(TerminalOs os, string? user, params string[] installed)
        => Line(TerminalCommand.Create(os, TerminalProtocol.Ssh, Ip(5), user, "", Has(installed)));

    private static IEnumerable<string>? Telnet(TerminalOs os, params string[] installed)
        => Line(TerminalCommand.Create(os, TerminalProtocol.Telnet, Ip(5), null, "", Has(installed)));

    [Theory]
    [InlineData("root", true)]
    [InlineData("_svc.a-1", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("-oProxyCommand=x", false)]
    [InlineData(".hidden", false)]
    [InlineData("a b", false)]
    [InlineData("a&calc", false)]
    [InlineData("a%PATH%", false)]
    [InlineData("a@b", false)]
    [InlineData("root\n", false)]
    public void User_names_are_restricted(string? name, bool expected)
        => Assert.Equal(expected, TerminalCommand.IsValidUserName(name));

    [Fact]
    public void User_names_stop_at_64_characters()
    {
        Assert.True(TerminalCommand.IsValidUserName(new string('a', 64)));
        Assert.False(TerminalCommand.IsValidUserName(new string('a', 65)));
    }

    [Fact]
    public void Template_is_split_before_substitution()
        => Assert.Equal(["C:\\Program Files\\x.exe", "-title", "board 192.0.2.5", "pi@192.0.2.5", ""],
            Line(TerminalCommand.Create(TerminalOs.Windows, TerminalProtocol.Ssh, Ip(5), "pi",
                "  \"C:\\Program Files\\x.exe\"\t-title \"board {ip}\"  {user}@{ip} \"\"", Has())));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Empty_user_removes_the_at_sign_and_leftover_words(string? user)
        => Assert.Equal(["/bin/putty", "-ssh", "192.0.2.5"],
            Line(TerminalCommand.Create(TerminalOs.Windows, TerminalProtocol.Ssh, Ip(5), user,
                "putty -ssh {user}@{ip} {user}", Has("putty"))));

    [Theory]
    [InlineData("putty \"{ip}")] // 닫히지 않은 따옴표
    [InlineData("\"\" {ip}")]
    public void Broken_template_gives_nothing(string template)
        => Assert.Null(TerminalCommand.Create(TerminalOs.Linux, TerminalProtocol.Ssh, Ip(5), "pi", template, Has("putty")));

    [Fact]
    public void Bad_user_or_address_gives_nothing()
    {
        Assert.Null(Ssh(TerminalOs.Windows, "a&b", "ssh.exe", "cmd.exe"));
        Assert.Null(TerminalCommand.Create(TerminalOs.Linux, TerminalProtocol.Ssh, Ip(5), "-l", "x {user}", Has()));
        Assert.Null(TerminalCommand.Create(TerminalOs.Linux, TerminalProtocol.Ssh, IPAddress.Parse("fe80::1%3"), null,
            "x {ip}", Has()));
    }

    [Fact]
    public void Windows_prefers_windows_terminal()
    {
        Assert.Equal(["/bin/wt.exe", "new-tab", "/bin/ssh.exe", "pi@192.0.2.5"],
            Ssh(TerminalOs.Windows, "pi", "wt.exe", "ssh.exe", "cmd.exe"));
        // cmd는 줄을 다시 해석하므로 경로 대신 정해진 이름만 넘긴다
        Assert.Equal(["/bin/cmd.exe", "/k", "ssh", "192.0.2.5"], Ssh(TerminalOs.Windows, "", "ssh.exe", "cmd.exe"));
        Assert.Null(Ssh(TerminalOs.Windows, "pi", "wt.exe", "cmd.exe"));
        Assert.Null(Ssh(TerminalOs.Windows, "pi", "ssh.exe"));
    }

    [Fact]
    public void Windows_telnet_falls_back_to_putty()
    {
        Assert.Equal(["/bin/wt.exe", "new-tab", "/bin/telnet.exe", "192.0.2.5"],
            Telnet(TerminalOs.Windows, "wt.exe", "telnet.exe", "putty.exe", "cmd.exe"));
        Assert.Equal(["/bin/cmd.exe", "/k", "telnet", "192.0.2.5"], Telnet(TerminalOs.Windows, "telnet.exe", "cmd.exe"));
        Assert.Equal(["/bin/putty.exe", "-telnet", "192.0.2.5"], Telnet(TerminalOs.Windows, "wt.exe", "putty.exe"));
        Assert.Null(Telnet(TerminalOs.Windows, "wt.exe", "cmd.exe"));
    }

    [Theory]
    [InlineData("x-terminal-emulator", "-e")]
    [InlineData("gnome-terminal", "--")]
    [InlineData("konsole", "-e")]
    [InlineData("xfce4-terminal", "-x")]
    [InlineData("xterm", "-e")]
    public void Linux_uses_the_terminal_it_finds(string terminal, string option)
    {
        Assert.Equal([$"/bin/{terminal}", option, "/bin/ssh", "pi@192.0.2.5"], Ssh(TerminalOs.Linux, "pi", terminal, "ssh"));
        Assert.Equal([$"/bin/{terminal}", option, "/bin/telnet", "192.0.2.5"], Telnet(TerminalOs.Linux, terminal, "telnet"));
    }

    [Fact]
    public void Linux_takes_the_first_terminal_and_needs_the_client()
    {
        Assert.Equal("/bin/x-terminal-emulator", Ssh(TerminalOs.Linux, null, "xterm", "x-terminal-emulator", "ssh")!.First());
        Assert.Null(Ssh(TerminalOs.Linux, null, "xterm"));
        Assert.Null(Ssh(TerminalOs.Linux, null, "ssh"));
        Assert.Null(Telnet(TerminalOs.Linux, "xterm", "ssh"));
    }

    [Fact]
    public void Mac_opens_urls()
    {
        Assert.Equal(["/bin/open", "ssh://pi@192.0.2.5"], Ssh(TerminalOs.MacOs, "pi", "open"));
        Assert.Equal(["/bin/open", "ssh://192.0.2.5"], Ssh(TerminalOs.MacOs, "", "open"));
        Assert.Equal(["/bin/open", "telnet://192.0.2.5"], Telnet(TerminalOs.MacOs, "open"));
        Assert.Null(Ssh(TerminalOs.MacOs, "pi"));
    }
}
