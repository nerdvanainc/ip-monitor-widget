using System.Diagnostics;
using System.Runtime.InteropServices;

namespace IpMonitor.Platform.Sound;

/// <summary>접속이면 올라가는 두 음, 끊김이면 내려가는 두 음. USB 연결음과 헷갈리지 않게 OS 효과음을 쓰지 않는다.</summary>
internal static class Chime
{
    private const int Rate = 22050;

    public static byte[] Create(bool connected)
    {
        double[] notes = connected ? [659.3, 987.8] : [659.3, 440.0];
        var perNote = Rate * 16 / 100;
        var samples = new short[perNote * notes.Length + Rate / 20]; // 끝을 비워 마지막 음이 잘리지 않게 한다
        for (var n = 0; n < notes.Length; n++)
        {
            for (var i = 0; i < perNote; i++)
            {
                var t = (double)i / Rate;
                var volume = Math.Min(1, t / 0.005) * Math.Exp(-t * 14) * Math.Min(1, (perNote - i) / (Rate * 0.01));
                samples[n * perNote + i] = (short)(Math.Sin(2 * Math.PI * notes[n] * t) * volume * 9000);
            }
        }

        using var stream = new MemoryStream();
        using var w = new BinaryWriter(stream);
        var size = samples.Length * 2;
        w.Write("RIFF"u8); w.Write(36 + size); w.Write("WAVEfmt "u8);
        w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(size);
        foreach (var s in samples) w.Write(s);
        return stream.ToArray();
    }
}

/// <summary>소리를 못 내도 알림은 떠야 하므로 어떤 실패도 밖으로 내보내지 않는다.</summary>
internal sealed partial class NoticeSound : INoticeSound
{
    private const uint SndMemory = 0x4, SndNoDefault = 0x2;
    private readonly Action<byte[]> play;
    private int busy;

    public NoticeSound(Action<byte[]> play) => this.play = play;

    public static NoticeSound ForThisOS()
    {
        if (OperatingSystem.IsWindows()) return new NoticeSound(PlayWindows);
        string[][] players = OperatingSystem.IsMacOS()
            ? [["/usr/bin/afplay"]]
            : [["pw-play"], ["paplay"], ["aplay", "-q"]];
        return new NoticeSound(wav => PlayWith(players, wav));
    }

    /// <summary>바로 돌아온다. 여러 장치가 한꺼번에 바뀌면 처음 것만 울린다.</summary>
    public void Play(bool connected)
    {
        if (Interlocked.Exchange(ref busy, 1) != 0) return;
        _ = Task.Run(() =>
        {
            try { play(Chime.Create(connected)); }
            catch (Exception e) { Trace.TraceWarning("Notice sound failed: {0}", e.Message); }
            finally { Interlocked.Exchange(ref busy, 0); }
        });
    }

    // 끝날 때까지 막는다. 그동안 배열이 살아 있어야 한다
    private static void PlayWindows(byte[] wav)
    {
        if (!PlaySound(wav, 0, SndMemory | SndNoDefault)) Trace.TraceWarning("PlaySound failed");
    }

    private static void PlayWith(string[][] players, byte[] wav)
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllBytes(file, wav);
            foreach (var player in players)
            {
                try
                {
                    var info = new ProcessStartInfo(player[0], [.. player[1..], file])
                    {
                        UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true,
                    };
                    using var process = Process.Start(info);
                    if (process is null) continue;
                    if (!process.WaitForExit(5000)) process.Kill();
                    else if (process.ExitCode == 0) return;
                }
                catch (System.ComponentModel.Win32Exception) { } // 설치되지 않은 재생기
            }
        }
        finally { File.Delete(file); }
    }

    [LibraryImport("winmm.dll", EntryPoint = "PlaySoundW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PlaySound(byte[] sound, nint module, uint flags);
}
