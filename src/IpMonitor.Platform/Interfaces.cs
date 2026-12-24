using System.Net;

namespace IpMonitor.Platform;

/// <summary>로그인할 때 자동 실행. 관리자 권한이 필요 없는 사용자 단위 설정만 쓴다.</summary>
public interface IAutoStart
{
    bool IsEnabled();

    /// <summary>등록하거나 해제한다. 실패하면 false.</summary>
    bool Set(bool enabled);
}

/// <summary>전역 단축키 하나. Pressed는 임의의 스레드에서 온다.</summary>
public interface IGlobalHotkey : IDisposable
{
    event Action? Pressed;

    /// <summary>이전 등록을 풀고 새로 등록한다. 해석하지 못하거나 다른 프로그램이 쓰는 중이면 false.</summary>
    bool Register(string hotkey);
}

/// <summary>접속과 끊김을 알리는 소리. 바로 돌아오고 실패해도 예외를 내지 않는다.</summary>
public interface INoticeSound
{
    void Play(bool connected);
}

/// <summary>SSH, TELNET 접속 창을 띄운다. command가 비어 있으면 OS에 맞춰 고른다. 띄우지 못하면 false.</summary>
public interface ITerminalLauncher
{
    bool OpenSsh(IPAddress address, string? user, string command);

    bool OpenTelnet(IPAddress address, string command);
}
