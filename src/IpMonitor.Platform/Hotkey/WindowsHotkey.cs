using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using IpMonitor.Core.Text;

namespace IpMonitor.Platform.Hotkey;

/// <summary>
/// RegisterHotKey를 창 없이(NULL 창) 쓴다. WM_HOTKEY는 등록한 스레드의 메시지 큐로 오므로
/// 전용 스레드에서 등록, 해제, 수신을 모두 한다. UI 프레임워크에 기대지 않기 위해서다.
/// </summary>
internal sealed partial class WindowsHotkey : IGlobalHotkey
{
    private const uint WM_QUIT = 0x0012;
    private const uint WM_HOTKEY = 0x0312;
    private const uint WM_RUN = 0x8000; // WM_APP: 대기 중인 작업 실행
    private const uint MOD_NOREPEAT = 0x4000;
    private const int HotkeyId = 0x4950;
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    private readonly ConcurrentQueue<Action> _work = new();
    private readonly ManualResetEventSlim _ready = new();
    private readonly Thread _thread;
    private uint _threadId;
    private bool _registered; // 메시지 스레드에서만 만진다
    private volatile bool _disposed;

    public event Action? Pressed;

    [SupportedOSPlatform("windows")]
    public WindowsHotkey()
    {
        _thread = new Thread(Loop) { IsBackground = true, Name = "GlobalHotkey" };
        _thread.Start();
        _ready.Wait(Wait);
    }

    public bool Register(string hotkey)
    {
        if (_disposed) return false;
        // 핸들러 안에서 부르면 자기 자신을 기다리게 되므로 바로 실행한다
        if (Thread.CurrentThread == _thread) return RegisterOnThread(hotkey);

        var done = new TaskCompletionSource<bool>();
        _work.Enqueue(() => done.SetResult(RegisterOnThread(hotkey)));
        return PostThreadMessageW(_threadId, WM_RUN, 0, 0) && done.Task.Wait(Wait) && done.Task.Result;
    }

    /// <summary>시험용: 실제 키 입력 없이 눌림 메시지를 보낸다.</summary>
    internal void SimulatePress() => PostThreadMessageW(_threadId, WM_HOTKEY, HotkeyId, 0);

    private bool RegisterOnThread(string hotkey)
    {
        Unregister();
        if (!HotkeyParser.TryParse(hotkey, out var modifiers, out var key)) return false;
        return _registered = RegisterHotKey(0, HotkeyId, modifiers | MOD_NOREPEAT, key);
    }

    private void Unregister()
    {
        if (_registered) UnregisterHotKey(0, HotkeyId);
        _registered = false;
    }

    private void Loop()
    {
        // 큐가 생기기 전에 보낸 메시지는 사라지므로 먼저 만든다
        PeekMessageW(out _, 0, 0, 0, 0);
        _threadId = GetCurrentThreadId();
        _ready.Set();

        while (GetMessageW(out var message, 0, 0, 0) > 0)
        {
            if (message.Id == WM_RUN)
            {
                while (_work.TryDequeue(out var work)) work();
            }
            else if (message.Id == WM_HOTKEY && message.WParam == HotkeyId)
            {
                try
                {
                    Pressed?.Invoke();
                }
                catch (Exception e)
                {
                    System.Diagnostics.Trace.TraceError("Hotkey handler failed: {0}", e);
                }
            }
        }
        Unregister();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        PostThreadMessageW(_threadId, WM_QUIT, 0, 0);
        // 해제가 끝나야 곧바로 다시 등록할 수 있다
        if (Thread.CurrentThread != _thread) _thread.Join(Wait);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Message
    {
        public nint Window;
        public uint Id;
        public nint WParam;
        public nint LParam;
        public uint Time;
        public int X;
        public int Y;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint window, int id, uint modifiers, uint key);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint window, int id);

    [LibraryImport("user32.dll")]
    private static partial int GetMessageW(out Message message, nint window, uint min, uint max);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PeekMessageW(out Message message, nint window, uint min, uint max, uint remove);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostThreadMessageW(uint threadId, uint message, nint wParam, nint lParam);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();
}
