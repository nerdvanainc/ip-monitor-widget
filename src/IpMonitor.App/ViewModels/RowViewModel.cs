using IpMonitor.Core;
using IpMonitor.Core.Text;

namespace IpMonitor.App.ViewModels;

/// <summary>카드에 되풀이되는 문구. 언어마다 하나를 만들어 모든 줄이 함께 쓴다.</summary>
public sealed record RowTexts(string CopyIp, string CopyMac, string CopyHost, string Recheck, string SshTip, string TelnetTip, string HttpTip, string OpenBrowser, string EditAlias, string Ping,
    string Forget, string New, string AddAlias, string Copied, string CopyHint, string PingButton,
    string NotifyOn, string NotifyOff, string NotifyTip, string Ssh, string Telnet, string SshUser, string History, string Conflict)
{
    public static RowTexts For(string language)
    {
        string T(string key) => Strings.Get(key, language);
        return new RowTexts(T("menu.copy_ip"), T("menu.copy_mac"), T("menu.copy_host"), T("menu.recheck"), T("service.ssh_tip"),
            T("service.telnet_tip"), T("service.http_tip"), T("menu.open_browser"), T("menu.edit_alias"),
            T("menu.ping"), T("menu.forget"), T("widget.new"), T("widget.add_alias"), T("widget.copied"),
            T("widget.copy_hint"), T("widget.ping"), T("menu.notify_on"), T("menu.notify_off"), T("widget.notify_tip"),
            T("menu.ssh"), T("menu.telnet"), T("menu.ssh_user"), T("menu.history"), T("widget.conflict"));
    }
}

/// <summary>카드에 보이는 추가 포트.</summary>
public sealed record PortMark(string Label, string Tip);

/// <summary>목록의 카드 한 장. 장치가 있는 동안 같은 개체를 계속 쓰고 바뀐 값만 알린다.</summary>
public sealed class RowViewModel(MacAddress mac) : ObservableObject
{
    public const string NoAddress = "—";

    private string _ipText = NoAddress, _alias = "", _editText = "", _line2 = "", _moreText = "", _moreTip = "", _hostName = "";
    private IReadOnlyList<int> _openPorts = [];
    private bool _hasIp, _isOnline, _isHighlighted, _isEditing, _isCopied, _isNotifying;
    private RowTexts _texts = RowTexts.For("en");

    public MacAddress Mac { get; } = mac;
    public string MacText { get; } = mac.ToString();

    public string IpText { get => _ipText; set => Set(ref _ipText, value); }
    public bool HasIp { get => _hasIp; set => Set(ref _hasIp, value); }
    public string Line2 { get => _line2; set => Set(ref _line2, value); }
    public string HostName { get => _hostName; set { if (Set(ref _hostName, value)) { Raise(nameof(HasHostName)); Raise(nameof(Line2Span)); } } }
    public bool HasHostName => _hostName.Length > 0;
    public IReadOnlyList<int> OpenPorts
    {
        get => _openPorts;
        set
        {
            if (_openPorts.SequenceEqual(value)) return;
            _openPorts = value;
            Raise(nameof(OpenPorts));
            Raise(nameof(HasSsh));
            Raise(nameof(HasTelnet));
            Raise(nameof(HasHttp));
        }
    }
    public bool HasSsh => _openPorts.Contains(22);
    public bool HasTelnet => _openPorts.Contains(23);
    public bool HasHttp => _openPorts.Contains(80);
    private IReadOnlyList<PortMark> _extraPorts = [];
    public IReadOnlyList<PortMark> ExtraPorts
    {
        get => _extraPorts;
        set
        {
            if (_extraPorts.SequenceEqual(value)) return;
            _extraPorts = value;
            Raise();
            Raise(nameof(HasExtraPorts));
        }
    }
    public bool HasExtraPorts => _extraPorts.Count > 0;

    private string _conflictTip = "";
    /// <summary>같은 IP를 쓰는 다른 장치의 안내. 충돌이 아니면 비어 있다.</summary>
    public string ConflictTip { get => _conflictTip; set { if (Set(ref _conflictTip, value)) Raise(nameof(HasConflict)); } }
    public bool HasConflict => _conflictTip.Length > 0;

    /// <summary>이름이 없으면 서비스 표시가 아랫줄로 내려오므로 그 자리를 비운다.</summary>
    public int Line2Span => HasHostName ? 2 : 1;
    public string MoreText { get => _moreText; set { if (Set(ref _moreText, value)) Raise(nameof(HasMore)); } }
    public string MoreTip { get => _moreTip; set => Set(ref _moreTip, value); }
    public bool HasMore => _moreText.Length > 0;
    public RowTexts Texts { get => _texts; set { if (Set(ref _texts, value)) Raise(nameof(NotifyMenuText)); } }

    public bool IsNotifying { get => _isNotifying; set { if (Set(ref _isNotifying, value)) Raise(nameof(NotifyMenuText)); } }
    public string NotifyMenuText => _isNotifying ? _texts.NotifyOff : _texts.NotifyOn;

    public bool IsOnline
    {
        get => _isOnline;
        set { if (Set(ref _isOnline, value)) Raise(nameof(IsOffline)); }
    }

    public bool IsOffline => !_isOnline;
    public bool IsHighlighted { get => _isHighlighted; set => Set(ref _isHighlighted, value); }
    public bool IsCopied { get => _isCopied; set => Set(ref _isCopied, value); }

    public string Alias
    {
        get => _alias;
        set { if (Set(ref _alias, value)) RaiseAliasState(); }
    }

    public bool IsEditing
    {
        get => _isEditing;
        set { if (Set(ref _isEditing, value)) RaiseAliasState(); }
    }

    public string EditText { get => _editText; set => Set(ref _editText, value ?? ""); }
    public bool ShowAlias => !_isEditing && _alias.Length > 0;
    public bool ShowAddAlias => !_isEditing && _alias.Length == 0;

    private void RaiseAliasState()
    {
        Raise(nameof(ShowAlias));
        Raise(nameof(ShowAddAlias));
    }
}
