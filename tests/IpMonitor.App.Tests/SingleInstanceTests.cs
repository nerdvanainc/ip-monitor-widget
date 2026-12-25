using System.IO.Pipes;
using IpMonitor.App.Services;

namespace IpMonitor.App.Tests;

public sealed class SingleInstanceTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "ipm-test-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
    }

    [Fact]
    public void Second_instance_is_refused_and_can_signal_the_first()
    {
        using var first = SingleInstance.TryAcquire(dir);
        Assert.NotNull(first);
        var received = new System.Collections.Concurrent.BlockingCollection<string>();
        first.Listen(received.Add);
        Assert.Null(SingleInstance.TryAcquire(dir));

        foreach (var command in new[] { SingleInstance.Show, SingleInstance.Show, SingleInstance.Quit })
        {
            Assert.True(SingleInstance.Send(dir, command, TimeSpan.FromSeconds(3)));
            Assert.True(received.TryTake(out var got, TimeSpan.FromSeconds(3)));
            Assert.Equal(command, got);
        }
    }

    [Fact]
    public void Messages_sent_back_to_back_are_not_lost()
    {
        // Unix에서는 수신 소켓을 닫았다 다시 여는 틈에 들어온 연결이 버려질 수 있다
        using var first = SingleInstance.TryAcquire(dir)!;
        var received = new System.Collections.Concurrent.BlockingCollection<string>();
        first.Listen(received.Add);
        for (var i = 0; i < 300; i++)
        {
            Assert.True(SingleInstance.Send(dir, SingleInstance.Show, TimeSpan.FromSeconds(3)));
            Assert.True(received.TryTake(out _, TimeSpan.FromSeconds(3)), $"message {i} was lost");
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // 답을 기다리지 않고 닫는 이전 버전
    public async Task Message_waiting_behind_a_silent_client_does_not_stop_the_listener(bool oldClient)
    {
        // 받는 쪽이 다른 연결에 묶여 늦게 수락하는 동안 보낸 쪽이 먼저 닫는 상황
        using var first = SingleInstance.TryAcquire(dir)!;
        var received = new System.Collections.Concurrent.BlockingCollection<string>();
        first.Listen(received.Add);
        NamedPipeClientStream Connect()
        {
            var c = new NamedPipeClientStream(".", SingleInstance.PipeName(dir), PipeDirection.Out, PipeOptions.CurrentUserOnly);
            c.Connect(5000);
            return c;
        }
        var silent = Connect();
        var sending = Task.Run(() =>
        {
            if (!oldClient) return SingleInstance.Send(dir, SingleInstance.Show, TimeSpan.FromSeconds(5));
            using var c = Connect();
            c.Write("show"u8);
            return true;
        });
        await Task.Delay(300);
        silent.Dispose();
        Assert.True(await sending);
        // 이전 버전의 말은 macOS에서 버려질 수 있지만, 그 뒤에도 계속 받아야 한다
        if (!oldClient) Assert.True(received.TryTake(out _, TimeSpan.FromSeconds(5)));
        Assert.True(SingleInstance.Send(dir, SingleInstance.Quit, TimeSpan.FromSeconds(5)));
        string? got;
        do Assert.True(received.TryTake(out got, TimeSpan.FromSeconds(5))); while (got != SingleInstance.Quit);
    }

    [Fact]
    public void Leftover_lock_file_from_a_crash_is_not_a_problem()
    {
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, SingleInstance.LockFileName), "stale");
        using var instance = SingleInstance.TryAcquire(dir);
        Assert.NotNull(instance);
    }

    [Fact]
    public void Lock_is_free_again_after_dispose()
    {
        SingleInstance.TryAcquire(dir)!.Dispose();
        using var again = SingleInstance.TryAcquire(dir);
        Assert.NotNull(again);
    }

    [Fact]
    public void Sending_without_a_listener_fails_quickly()
        => Assert.False(SingleInstance.Send(dir, SingleInstance.Show, TimeSpan.FromMilliseconds(100)));
}
