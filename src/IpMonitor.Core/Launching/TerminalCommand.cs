using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace IpMonitor.Core.Launching;

public enum TerminalOs { Windows, Linux, MacOs }

public enum TerminalProtocol { Ssh, Telnet }

/// <summary>SSH, TELNET 접속에 실행할 프로그램과 인자. 셸에 이어 붙이는 문자열은 만들지 않는다.</summary>
public sealed partial record TerminalCommand(string FileName, IReadOnlyList<string> Arguments)
{
    private static readonly (string Name, string Option)[] LinuxTerminals =
        [("x-terminal-emulator", "-e"), ("gnome-terminal", "--"), ("konsole", "-e"), ("xfce4-terminal", "-x"), ("xterm", "-e")];

    // $는 끝의 줄바꿈 앞에서도 맞으므로 \z를 쓴다. 첫 글자에서 '-'를 빼야 옵션으로 읽히지 않는다
    [GeneratedRegex(@"^[A-Za-z0-9_][A-Za-z0-9._-]{0,63}\z")]
    private static partial Regex UserName();

    public static bool IsValidUserName(string? name) => name is not null && UserName().IsMatch(name);

    /// <summary>실행할 것이 없거나 값이 잘못되었으면 null.</summary>
    /// <param name="user">비어 있으면 접속 프로그램의 기본 이름을 쓴다.</param>
    /// <param name="template">사용자가 정한 명령. 비어 있으면 OS에 맞춰 고른다.</param>
    /// <param name="find">실행 파일 이름으로 전체 경로를 찾는다. 없으면 null.</param>
    public static TerminalCommand? Create(TerminalOs os, TerminalProtocol protocol, IPAddress ip, string? user,
        string? template, Func<string, string?> find)
    {
        // 저장 파일에서 온 값도 명령줄에 들어가므로 여기서 다시 거른다. IPv6의 %는 cmd가 해석한다
        if (ip.AddressFamily != AddressFamily.InterNetwork) return null;
        user ??= "";
        if (protocol == TerminalProtocol.Telnet) user = "";
        if (user.Length > 0 && !IsValidUserName(user)) return null;

        var address = ip.ToString();
        if (!string.IsNullOrWhiteSpace(template)) return FromTemplate(template, address, user, find);

        var client = protocol == TerminalProtocol.Ssh ? "ssh" : "telnet";
        var target = user.Length > 0 ? $"{user}@{address}" : address;
        return os switch
        {
            TerminalOs.Windows => Windows(client, target, find),
            TerminalOs.Linux => Linux(client, target, find),
            _ => find("open") is { } open ? new(open, [$"{client}://{target}"]) : null,
        };
    }

    private static TerminalCommand? Windows(string client, string target, Func<string, string?> find)
    {
        if (find(client + ".exe") is { } path)
        {
            if (find("wt.exe") is { } wt) return new(wt, ["new-tab", path, target]);
            // cmd는 받은 줄을 다시 해석한다. 경로의 특수 문자가 섞이지 않게 이름과 검증한 값만 넘긴다
            return find("cmd.exe") is { } cmd ? new(cmd, ["/k", client, target]) : null;
        }
        return client == "telnet" && find("putty.exe") is { } putty ? new(putty, ["-telnet", target]) : null;
    }

    private static TerminalCommand? Linux(string client, string target, Func<string, string?> find)
    {
        if (find(client) is not { } path) return null;
        foreach (var (name, option) in LinuxTerminals)
            if (find(name) is { } terminal) return new(terminal, [option, path, target]);
        return null;
    }

    // 먼저 나누고 나중에 바꿔야 바뀐 값이 인자의 경계를 만들지 못한다
    private static TerminalCommand? FromTemplate(string template, string ip, string user, Func<string, string?> find)
    {
        if (Split(template) is not { } words) return null;
        var result = new List<string>();
        foreach (var word in words)
        {
            var text = user.Length == 0 ? word.Replace("{user}@", "").Replace("{user}", "") : word.Replace("{user}", user);
            text = text.Replace("{ip}", ip);
            // 사용자 이름이 없어 비게 된 낱말은 뺀다. 처음부터 ""로 적은 것은 남긴다
            if (text.Length > 0 || word.Length == 0) result.Add(text);
        }
        if (result.Count == 0 || result[0].Length == 0) return null;
        return new(find(result[0]) ?? result[0], result.Skip(1).ToArray());
    }

    /// <summary>공백으로 나눈다. 큰따옴표 안의 공백은 남긴다. 따옴표가 닫히지 않으면 null.</summary>
    private static List<string>? Split(string template)
    {
        var words = new List<string>();
        var word = new StringBuilder();
        bool quoted = false, started = false;
        foreach (var c in template)
        {
            if (c == '"') (quoted, started) = (!quoted, true);
            else if (!quoted && char.IsWhiteSpace(c))
            {
                if (started) words.Add(word.ToString());
                word.Clear();
                started = false;
            }
            else
            {
                word.Append(c);
                started = true;
            }
        }
        if (quoted) return null;
        if (started) words.Add(word.ToString());
        return words;
    }
}
