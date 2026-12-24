using System.Text;
using IpMonitor.Platform.Sound;

namespace IpMonitor.Platform.Tests;

public class NoticeSoundTests
{
    [Fact]
    public void Chimes_are_valid_wave_files_and_differ()
    {
        var up = Chime.Create(true);
        var down = Chime.Create(false);
        Assert.Equal("RIFF", Encoding.ASCII.GetString(up, 0, 4));
        Assert.Equal(up.Length - 8, BitConverter.ToInt32(up, 4));
        Assert.Equal(up.Length - 44, BitConverter.ToInt32(up, 40));
        Assert.NotEqual(up, down);
    }

    [Fact]
    public void A_failing_player_is_ignored_and_the_next_sound_still_plays()
    {
        var calls = 0;
        var sound = new NoticeSound(_ =>
        {
            Interlocked.Increment(ref calls);
            throw new InvalidOperationException("no audio device");
        });
        sound.Play(true);
        Assert.True(SpinWait.SpinUntil(() => { sound.Play(false); return Volatile.Read(ref calls) >= 2; }, 5000));
    }
}
