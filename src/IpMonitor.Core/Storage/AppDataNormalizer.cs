using System.Net;
using IpMonitor.Core.Launching;
using IpMonitor.Core.Naming;
using IpMonitor.Core.Probing;
using IpMonitor.Core.Text;
using IpMonitor.Core.Tracking;

namespace IpMonitor.Core.Storage;

/// <summary>손으로 고치거나 손상된 값을 쓸 수 있는 범위로 맞춘다. JSON의 null도 여기서 걸러진다.</summary>
internal static class AppDataNormalizer
{
    private const double CoordinateLimit = 100_000;
    private const int MaxTextLength = 300;

    public static AppData Normalize(AppData data)
    {
        var aliases = new Dictionary<string, string>();
        foreach (var (key, value) in data.Aliases ?? new())
        {
            var alias = AliasText.Normalize(value);
            if (alias.Length > 0 && MacAddress.TryParse(key, out var mac)) aliases[mac.ToString()] = alias;
        }
        data.Aliases = aliases;
        data.Notify = (data.Notify ?? new())
            .Select(m => MacAddress.TryParse(m, out var mac) && mac.IsUnicastDevice ? mac.ToString() : null)
            .OfType<string>().Distinct().ToList();

        var users = new Dictionary<string, string>();
        foreach (var (key, value) in data.SshUsers ?? new())
        {
            if (MacAddress.TryParse(key, out var mac) && mac.IsUnicastDevice
                && (value == "" || TerminalCommand.IsValidUserName(value))) users[mac.ToString()] = value;
        }
        data.SshUsers = users;

        var devices = new List<DeviceRecord>();
        foreach (var d in data.Devices ?? new())
        {
            if (d is null || !MacAddress.TryParse(d.Mac, out var mac) || !mac.IsUnicastDevice) continue;
            d.Mac = mac.ToString();
            d.Addresses = (d.Addresses ?? new())
                .Where(a => IPAddress.TryParse(a, out var ip) && ip.ToString() == a)
                .Distinct().ToList();
            d.HostName = HostNameText.Normalize(d.HostName);
            devices.Add(d);
        }
        data.Devices = devices;

        var s = data.Settings ??= new AppSettings();
        var defaults = new AppSettings();
        s.HighlightMinutes = Math.Clamp(s.HighlightMinutes, 1, 120);
        s.ScanThreads = Math.Clamp(s.ScanThreads, 16, 256);
        if (s.Language is not ("auto" or "ko" or "en")) s.Language = defaults.Language;
        if (string.IsNullOrWhiteSpace(s.Hotkey)) s.Hotkey = defaults.Hotkey;
        s.ScanRange = ScanRanges.TryParse(s.ScanRange, out var ranges) && ranges is not null ? s.ScanRange.Trim() : "";
        s.Left = Coordinate(s.Left);
        s.Top = Coordinate(s.Top);
        s.Width = Size(s.Width);
        s.Height = Size(s.Height);
        s.NotifyNewFilter = Text(s.NotifyNewFilter);
        s.SshCommand = Text(s.SshCommand);
        s.TelnetCommand = Text(s.TelnetCommand);
        var ports = s.ExtraPorts?.Trim() ?? "";
        s.ExtraPorts = ports.Length <= MaxTextLength && PortList.TryParse(ports, out _) ? ports : "";
        s.Interfaces ??= new();
        return data;
    }

    private static string Text(string? v)
    {
        var text = v?.Trim() ?? "";
        return text.Length > MaxTextLength ? text[..MaxTextLength] : text;
    }

    private static double? Coordinate(double? v) => v is { } x && Math.Abs(x) <= CoordinateLimit ? x : null;
    private static double? Size(double? v) => Coordinate(v) is > 0 and var x ? x : null;
}
