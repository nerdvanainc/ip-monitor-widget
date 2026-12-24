using System.Globalization;

namespace IpMonitor.Core.Text;

/// <summary>화면 문구 표. 언어는 "ko" 또는 "en"이다.</summary>
public static class Strings
{
    private static readonly Dictionary<string, (string Ko, string En)> Table = new()
    {
        ["time.just_now"] = ("방금 전", "just now"),
        ["time.minutes_ago"] = ("{0}분 전", "{0} min ago"),
        ["time.today"] = ("오늘 {0}", "today {0}"),
        ["time.yesterday"] = ("어제 {0}", "yesterday {0}"),
        ["time.unknown"] = ("시간 없음", "no time"),
        ["app.name"] = ("IP 모니터", "IP Monitor"),
        ["widget.online"] = ("연결 {0}", "{0} online"),
        ["widget.empty"] = ("아직 발견한 장치가 없습니다", "No devices found yet"),
        ["widget.disconnected"] = ("연결 안 됨 ({0})", "Not connected ({0})"),
        ["widget.new"] = ("NEW", "NEW"),
        ["widget.add_alias"] = ("별명 추가", "add alias"),
        ["widget.copied"] = ("복사됨", "copied"),
        ["widget.copy_hint"] = ("클릭하면 IP를 복사합니다", "Click to copy the IP"),
        ["widget.ping"] = ("PING", "PING"),
        ["widget.random_mac"] = ("랜덤 MAC", "random MAC"),
        ["widget.settings"] = ("설정", "Settings"),
        ["widget.hide"] = ("숨기기", "Hide"),
        ["widget.resize"] = ("크기 조절", "Resize"),
        ["widget.status.no_network"] = ("네트워크 없음", "no network"),
        ["widget.status.scan_failed"] = ("스캔 실패", "scan failed"),
        ["widget.status.range_unreachable"] = ("스캔 범위에 맞는 네트워크가 없습니다", "no network matches the scan range"),
        ["widget.status.truncated"] = ("큰 대역은 /24만 스캔", "large subnet: scanning /24 only"),
        ["widget.status.save_failed"] = ("저장하지 못함", "not saved"),
        ["widget.status.recovered"] = ("손상된 파일을 복구함", "damaged file recovered"),
        ["widget.status.load_failed"] = ("저장 파일을 읽지 못함", "data file unreadable"),
        ["widget.status.hotkey_failed"] = ("단축키를 쓸 수 없음", "hotkey unavailable"),
        ["widget.status.autostart_failed"] = ("자동 시작 등록 실패", "auto-start failed"),
        ["widget.status.browser_failed"] = ("브라우저를 열지 못함", "could not open browser"),
        ["widget.status.copy_failed"] = ("복사하지 못함", "copy failed"),
        ["menu.copy_ip"] = ("IP 복사", "Copy IP"),
        ["menu.copy_mac"] = ("MAC 복사", "Copy MAC"),
        ["menu.recheck"] = ("이름과 서비스 다시 확인", "Check name and services again"),
        ["service.ssh_tip"] = ("SSH 포트(22)가 열려 있습니다", "SSH port (22) is open"),
        ["service.telnet_tip"] = ("TELNET 포트(23)가 열려 있습니다", "Telnet port (23) is open"),
        ["service.http_tip"] = ("HTTP 포트(80)가 열려 있습니다. 클릭하면 브라우저로 엽니다", "HTTP port (80) is open. Click to open it in the browser"),
        ["settings.notify_sound"] = ("접속/끊김 알림에 소리 내기", "Play a sound with connection notifications"),
        ["settings.check_services"] = ("SSH, TELNET, HTTP 포트 확인", "Check SSH, Telnet and HTTP ports"),
        ["menu.copy_host"] = ("호스트 이름 복사", "Copy hostname"),
        ["menu.open_browser"] = ("브라우저로 열기 (http)", "Open in browser (http)"),
        ["menu.edit_alias"] = ("별명 편집", "Edit alias"),
        ["menu.notify_on"] = ("접속/끊김 알림 켜기", "Notify me when it connects or disconnects"),
        ["menu.notify_off"] = ("접속/끊김 알림 끄기", "Stop connection notifications"),
        ["widget.notify_tip"] = ("접속하거나 끊기면 알립니다", "You'll be notified when this device connects or disconnects"),
        ["notice.connected"] = ("접속했습니다", "Connected"),
        ["notice.disconnected"] = ("연결이 끊겼습니다", "Disconnected"),
        ["menu.ping"] = ("PING", "PING"),
        ["menu.forget"] = ("기록에서 삭제", "Forget device"),
        ["tray.show"] = ("위젯 보이기", "Show widget"),
        ["tray.settings"] = ("설정", "Settings"),
        ["tray.exit"] = ("종료", "Exit"),
        ["dialog.yes"] = ("예", "Yes"),
        ["dialog.no"] = ("아니오", "No"),
        ["autostart.prompt"] = ("로그인할 때 IP 모니터를 자동으로 시작할까요?\n설정에서 언제든 바꿀 수 있습니다.", "Start IP Monitor automatically when you sign in?\nYou can change this later in Settings."),
        ["ping.title"] = ("PING - {0}", "PING - {0}"),
        ["ping.start"] = ("시작", "Start"),
        ["ping.stop"] = ("중지", "Stop"),
        ["ping.reset"] = ("초기화", "Reset"),
        ["ping.sent"] = ("보냄", "Sent"),
        ["ping.received"] = ("받음", "Received"),
        ["ping.loss"] = ("손실", "Loss"),
        ["ping.min"] = ("최소", "Min"),
        ["ping.avg"] = ("평균", "Avg"),
        ["ping.max"] = ("최대", "Max"),
        ["ping.recent"] = ("최근 60회 (X 표시는 실패)", "Last 60 (crossed bars are failures)"),
        ["ping.note"] = ("ICMP를 막은 장치는 손실 100%여도 목록에는 연결됨으로 보일 수 있습니다.", "A device that blocks ICMP can show 100% loss and still be listed as online."),
        ["ping.ip_changed"] = ("IP 변경: {0} → {1}", "IP changed: {0} → {1}"),
        ["ping.no_ip"] = ("IP 주소 없음", "no IP address"),
        ["ping.error.timeout"] = ("시간 초과", "timed out"),
        ["ping.error.unreachable"] = ("도달할 수 없음", "unreachable"),
        ["ping.error.ttl"] = ("TTL 만료", "TTL expired"),
        ["ping.error.failed"] = ("실패", "failed"),
        ["ping.error.error"] = ("오류", "error"),
        ["settings.title"] = ("설정", "Settings"),
        ["settings.always_on_top"] = ("항상 맨 위", "Always on top"),
        ["settings.highlight"] = ("새 접속 강조 시간 (분, 1~120)", "Highlight new connections for (minutes, 1-120)"),
        ["settings.language"] = ("언어", "Language"),
        ["settings.language.auto"] = ("자동", "Automatic"),
        ["settings.language.ko"] = ("한국어", "한국어"),
        ["settings.language.en"] = ("English", "English"),
        ["settings.autostart"] = ("로그인할 때 자동 시작", "Start when I sign in"),
        ["settings.autostart_error"] = ("자동 시작 설정을 바꾸지 못했습니다.", "Could not change the auto-start setting."),
        ["settings.hotkey"] = ("위젯 부르기 단축키", "Hotkey to show the widget"),
        ["settings.hotkey_invalid"] = ("형식이 올바르지 않습니다. 예: Ctrl+Alt+Shift+I", "Invalid hotkey. Example: Ctrl+Alt+Shift+I"),
        ["settings.hotkey_conflict"] = ("다른 프로그램이 쓰고 있는 단축키입니다.", "Another program is using this hotkey."),
        ["settings.hotkey_restore_failed"] = ("이전 단축키도 다시 등록하지 못했습니다.", "The previous hotkey could not be restored either."),
        ["settings.range"] = ("스캔 범위 (비워 두면 전체)", "Scan range (leave empty to scan everything)"),
        ["settings.range_hint"] = ("예: 192.0.2.10-50, 192.0.2.128/25", "Example: 192.0.2.10-50, 192.0.2.128/25"),
        ["settings.range_invalid"] = ("범위를 읽을 수 없거나 주소가 4096개를 넘습니다. 적용하지 않았습니다.", "This range can't be read or has more than 4096 addresses. It was not applied."),
        ["settings.range_outside"] = ("일부 범위는 선택한 어댑터의 대역 밖이라 스캔할 수 없습니다.", "Part of this range is outside the selected adapters' subnets and can't be scanned."),
        ["settings.threads"] = ("스캔 스레드 수 (16~256)", "Scan threads (16-256)"),
        ["settings.adapters"] = ("스캔할 네트워크 어댑터", "Network adapters to scan"),
        ["settings.adapters_empty"] = ("사용할 수 있는 어댑터가 없습니다", "No usable adapter"),
        ["settings.virtual"] = ("가상", "virtual"),
        ["settings.vendors"] = ("제조사 목록", "Vendor list"),
        ["settings.vendors_info"] = ("{0} 기준 · {1:N0}개 항목", "Dated {0} · {1:N0} entries"),
        ["settings.vendors_update"] = ("업데이트", "Update"),
        ["settings.vendors_cancel"] = ("취소", "Cancel"),
        ["settings.vendors_note"] = ("누를 때만 IEEE 등록부를 내려받습니다. 장치 정보는 보내지 않습니다.", "Downloads the IEEE registry only when you click. No device information is sent."),
        ["settings.vendors_done"] = ("목록을 업데이트했습니다.", "Vendor list updated."),
        ["settings.vendors_cancelled"] = ("업데이트를 취소했습니다.", "Update cancelled."),
        ["settings.vendors_error.network"] = ("네트워크 오류로 받지 못했습니다. 인터넷 연결을 확인하세요.", "Download failed: network error. Check your internet connection."),
        ["settings.vendors_error.timeout"] = ("응답 시간이 초과되었습니다. 잠시 뒤 다시 시도하세요.", "The server took too long to answer. Try again later."),
        ["settings.vendors_error.rejected"] = ("IEEE 서버가 요청을 거부했습니다.", "The IEEE server rejected the request."),
        ["settings.vendors_error.invalid"] = ("받은 파일의 내용이 올바르지 않아 기존 목록을 유지합니다.", "The downloaded data is not valid. The current list is kept."),
        ["settings.vendors_error.save"] = ("새 목록을 저장하지 못했습니다.", "Could not save the new list."),
        ["settings.aliases"] = ("저장한 별명", "Saved aliases"),
        ["settings.aliases_empty"] = ("저장한 별명이 없습니다", "No saved aliases"),
        ["settings.delete"] = ("삭제", "Delete"),
        ["settings.exit"] = ("프로그램 종료", "Quit program"),
        ["settings.demo_note"] = ("데모 모드: 아무것도 저장하지 않습니다.", "Demo mode: nothing is saved."),
    };

    /// <summary>화면 언어를 정한다. "ko"/"en" 명시값이 우선이고, 그 외("auto" 포함)는 UI 문화권을 따른다.</summary>
    public static string ResolveLanguage(string? setting, CultureInfo ui)
    {
        if (setting is "ko" or "en") return setting;
        return ui.TwoLetterISOLanguageName == "ko" ? "ko" : "en";
    }

    public static IReadOnlyCollection<string> Keys => Table.Keys;

    /// <summary>키에 해당하는 문구. "en"이 아니면 한국어를 돌려준다. 없는 키는 예외이다.</summary>
    public static string Get(string key, string language)
    {
        var (ko, en) = Table[key];
        return language == "en" ? en : ko;
    }
}
