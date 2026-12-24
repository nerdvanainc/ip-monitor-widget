using IpMonitor.Core;
using IpMonitor.Core.Text;

namespace IpMonitor.App.ViewModels;

/// <summary>카드에 되풀이되는 문구. 언어마다 하나를 만들어 모든 줄이 함께 쓴다.</summary>
public sealed record RowTexts(string CopyIp, string CopyMac, string OpenBrowser, string EditAlias, string Ping,
    string Forget, string New, string AddAlias, string Copied, string CopyHint, string PingButton)
{
    public static RowTexts For(string language)
    {
        string T(string key) => Strings.Get(key, language);
        return new RowTexts(T("menu.copy_ip"), T("menu.copy_mac"), T("menu.open_browser"), T("menu.edit_alias"),
            T("menu.ping"), T("menu.forget"), T("widget.new"), T("widget.add_alias"), T("widget.copied"),
            T("widget.copy_hint"), T("widget.ping"));
    }
}

/// <summary>목록의 카드 한 장. 장치가 있는 동안 같은 개체를 계속 쓰고 바뀐 값만 알린다.</summary>
public sealed class RowViewModel(MacAddress mac) : ObservableObject
{
    public const string NoAddress = "—";

    private string _ipText = NoAddress, _alias = "", _editText = "", _line2 = "", _moreText = "", _moreTip = "";
    private bool _hasIp, _isOnline, _isHighlighted, _isEditing, _isCopied;
    private RowTexts _texts = RowTexts.For("en");

    public MacAddress Mac { get; } = mac;
    public string MacText { get; } = mac.ToString();

    public string IpText { get => _ipText; set => Set(ref _ipText, value); }
    public bool HasIp { get => _hasIp; set => Set(ref _hasIp, value); }
    public string Line2 { get => _line2; set => Set(ref _line2, value); }
    public string MoreText { get => _moreText; set { if (Set(ref _moreText, value)) Raise(nameof(HasMore)); } }
    public string MoreTip { get => _moreTip; set => Set(ref _moreTip, value); }
    public bool HasMore => _moreText.Length > 0;
    public RowTexts Texts { get => _texts; set => Set(ref _texts, value); }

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
