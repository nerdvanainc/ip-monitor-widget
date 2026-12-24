using IpMonitor.Core.Tracking;

namespace IpMonitor.Core.Storage;

/// <summary>위젯 설정. System.Text.Json은 필드를 무시하므로 속성으로 둔다.</summary>
public sealed class AppSettings
{
    public int HighlightMinutes { get; set; } = 5;
    public bool AlwaysOnTop { get; set; }
    public string Language { get; set; } = "auto";
    public bool AutoStartAsked { get; set; }
    public string Hotkey { get; set; } = "Ctrl+Alt+Shift+I";
    public double? Left { get; set; }
    public double? Top { get; set; }
    public double? Width { get; set; }
    public double? Height { get; set; }
    public bool DisconnectedExpanded { get; set; }
    /// <summary>스캔 범위(ScanRanges 형식). 비어 있으면 어댑터의 대역 전체다.</summary>
    public string ScanRange { get; set; } = "";
    /// <summary>SSH, TELNET, HTTP 포트가 열렸는지 확인한다.</summary>
    public bool CheckServices { get; set; } = true;
    /// <summary>접속/끊김 알림에 소리를 함께 낸다.</summary>
    public bool NotifySound { get; set; } = true;
    public int ScanThreads { get; set; } = 128;
    /// <summary>처음 보는 장치가 접속하면 알린다.</summary>
    public bool NotifyNew { get; set; }
    /// <summary>알릴 새 장치를 거르는 낱말(NewDeviceFilter 형식). 비어 있으면 모두 알린다.</summary>
    public string NotifyNewFilter { get; set; } = "";
    /// <summary>IP 충돌이 시작되면 알린다.</summary>
    public bool NotifyConflict { get; set; } = true;
    /// <summary>SSH 접속 명령. 비어 있으면 OS에 맞춰 고른다.</summary>
    public string SshCommand { get; set; } = "";
    /// <summary>TELNET 접속 명령. 비어 있으면 OS에 맞춰 고른다.</summary>
    public string TelnetCommand { get; set; } = "";
    /// <summary>추가로 확인할 포트(PortList 형식).</summary>
    public string ExtraPorts { get; set; } = "";
    /// <summary>어댑터 ID별 선택. 없는 어댑터는 기본 규칙을 따른다.</summary>
    public Dictionary<string, bool> Interfaces { get; set; } = new();
}

/// <summary>저장 파일 한 개의 내용.</summary>
public sealed class AppData
{
    private static readonly TimeSpan KeepUnnamed = TimeSpan.FromDays(90);

    public int Version { get; set; } = 1;
    /// <summary>키는 MacAddress.ToString() 표기다.</summary>
    public Dictionary<string, string> Aliases { get; set; } = new();
    /// <summary>접속과 끊김을 알릴 장치의 MAC. 기본은 비어 있다.</summary>
    public List<string> Notify { get; set; } = new();
    /// <summary>MAC별 SSH 사용자 이름. 빈 문자열은 기본 이름을 쓰기로 했다는 뜻이라 다시 묻지 않는다.</summary>
    public Dictionary<string, string> SshUsers { get; set; } = new();
    public List<DeviceRecord> Devices { get; set; } = new();
    public AppSettings Settings { get; set; } = new();

    /// <summary>90일 넘게 보이지 않았고 별명, 알림, SSH 사용자 이름이 모두 없는 기록을 지운다.</summary>
    public void Prune(DateTimeOffset now)
        => Devices.RemoveAll(d => now - d.LastSeen > KeepUnnamed && !Aliases.ContainsKey(d.Mac) && !Notify.Contains(d.Mac)
            && !SshUsers.ContainsKey(d.Mac));
}
