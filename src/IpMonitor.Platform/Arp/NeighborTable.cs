using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using IpMonitor.Core;

namespace IpMonitor.Platform.Arp;

/// <summary>OS 이웃 표의 완료된 항목 하나.</summary>
internal sealed record NeighborEntry(IPAddress Address, MacAddress Mac, string Device);

/// <summary>표 내용 해석. 파일이나 프로세스 없이 어느 OS에서나 시험할 수 있게 읽기와 분리한다.</summary>
internal static class NeighborTableParser
{
    private const int CompleteFlag = 0x2; // ATF_COM

    /// <summary>/proc/net/arp. 열은 IP, HW type, Flags, MAC, Mask, Device.</summary>
    public static IReadOnlyList<NeighborEntry> ParseProcNetArp(string text)
    {
        var result = new List<NeighborEntry>();
        foreach (var line in text.Split('\n'))
        {
            var f = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (f.Length < 6 || !f[2].StartsWith("0x", StringComparison.Ordinal)) continue;
            if (!int.TryParse(f[2].AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var flags)
                || (flags & CompleteFlag) == 0) continue;
            Add(result, f[0], f[3], f[5]);
        }
        return result;
    }

    /// <summary>macOS "arp -an": "? (192.0.2.1) at 0:1b:2:3:4:5 on en0 ifscope [ethernet]".</summary>
    public static IReadOnlyList<NeighborEntry> ParseArpAn(string text)
    {
        var result = new List<NeighborEntry>();
        foreach (var line in text.Split('\n'))
        {
            var f = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            // 미완료 항목은 MAC 자리가 "(incomplete)"라 MAC 해석에서 걸러진다
            if (f.Length < 6 || f[2] != "at" || f[4] != "on") continue;
            Add(result, f[1].Trim('(', ')'), f[3], f[5]);
        }
        return result;
    }

    private static void Add(List<NeighborEntry> list, string ip, string mac, string device)
    {
        if (IPAddress.TryParse(ip, out var address) && address.AddressFamily == AddressFamily.InterNetwork
            && MacAddress.TryParse(mac, out var parsed) && parsed.IsUnicastDevice)
            list.Add(new NeighborEntry(address, parsed, device));
    }
}

/// <summary>실제 표를 읽는 부분.</summary>
internal static class NeighborTableReaders
{
    private static readonly TimeSpan ArpTimeout = TimeSpan.FromSeconds(5);

    public static IReadOnlyList<NeighborEntry> Linux()
        => NeighborTableParser.ParseProcNetArp(File.ReadAllText("/proc/net/arp"));

    public static IReadOnlyList<NeighborEntry> MacOS()
    {
        var info = new ProcessStartInfo("/usr/sbin/arp", "-an")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var process = Process.Start(info) ?? throw new IOException("Cannot start arp");
        // 두 출력을 함께 비워야 파이프가 차서 멈추지 않는다
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(ArpTimeout))
        {
            process.Kill();
            throw new IOException("arp timed out");
        }
        var text = output.GetAwaiter().GetResult();
        var message = error.GetAwaiter().GetResult();
        if (process.ExitCode != 0)
            throw new IOException($"arp exited with code {process.ExitCode}: {message.Trim()}");
        return NeighborTableParser.ParseArpAn(text);
    }
}
