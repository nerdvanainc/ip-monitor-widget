using System.Net;
using System.Text;
using IpMonitor.Core.Vendors;
using static IpMonitor.Core.Tests.VendorDatabaseTests;

namespace IpMonitor.Core.Tests;

public class VendorUpdaterTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ipm-test-" + Guid.NewGuid().ToString("N"));
    private string FilePath => Path.Combine(_dir, "vendors.txt.gz");
    public VendorUpdaterTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> f) : HttpMessageHandler
    {
        public readonly List<string> Agents = new();
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            lock (Agents) Agents.Add(request.Headers.UserAgent.ToString());
            return f(request, cancellationToken);
        }
    }

    private static HttpResponseMessage Ok(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private static Handler Serve(string mal = Mal, string mam = Mam, string mas = Mas) => new((r, _) =>
    {
        var url = r.RequestUri!.AbsoluteUri;
        return Task.FromResult(Ok(url.EndsWith("oui.csv") ? mal : url.EndsWith("mam.csv") ? mam : mas));
    });

    private static VendorDatabase Current()
        => VendorDatabase.FromIeeeCsv(new StringReader(Mal), new StringReader(Mam), new StringReader(Mas), new DateOnly(2000, 1, 1));

    private Task<VendorUpdateResult> Run(HttpMessageHandler h, VendorDatabase? current = null, CancellationToken cancel = default)
        => new VendorUpdater(new HttpClient(h), FilePath).UpdateAsync(current ?? Current(), null, cancel);

    private sealed class Sink : IProgress<double>
    {
        public readonly List<double> Values = new();
        public void Report(double value) { lock (Values) Values.Add(value); }
    }

    [Fact]
    public async Task Success_saves_file_reports_progress_and_sends_user_agent()
    {
        var handler = Serve();
        var sink = new Sink();
        var result = await new VendorUpdater(new HttpClient(handler), FilePath).UpdateAsync(Current(), sink, default);
        Assert.True(result.Ok);
        Assert.Null(result.ErrorCode);
        Assert.Equal(5, result.Database!.Count);
        Assert.Equal(DateOnly.FromDateTime(DateTime.Now), result.Database.Date);
        using (var fs = File.OpenRead(FilePath)) Assert.Equal(5, VendorDatabase.Load(fs).Count);
        Assert.Equal(new[] { FilePath }, Directory.GetFiles(_dir));
        Assert.Equal(3, handler.Agents.Count);
        Assert.All(handler.Agents, a => Assert.StartsWith("IpMonitorWidget/", a));
        Assert.Equal(1.0, sink.Values[^1]);
        Assert.Equal(sink.Values.Order(), sink.Values);
    }

    [Fact]
    public async Task Html_page_is_rejected_and_old_file_kept()
    {
        File.WriteAllText(FilePath, "old");
        var result = await Run(Serve(mam: "<!DOCTYPE html><html>Request Rejected</html>"));
        Assert.False(result.Ok);
        Assert.Equal("rejected", result.ErrorCode);
        Assert.Null(result.Database);
        Assert.Equal("old", File.ReadAllText(FilePath));
    }

    [Theory]
    [InlineData("just,some,text\r\n")]
    [InlineData(Header)] // 항목이 현재의 80% 미만
    public async Task Bad_content_is_invalid(string mas)
    {
        var result = await Run(Serve(mas: mas));
        Assert.Equal("invalid", result.ErrorCode);
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public async Task Http_error_status_is_rejected()
        => Assert.Equal("rejected", (await Run(new Handler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Forbidden))))).ErrorCode);

    [Fact]
    public async Task Connection_failure_is_network()
        => Assert.Equal("network", (await Run(new Handler((_, _) => throw new HttpRequestException("down")))).ErrorCode);

    [Fact]
    public async Task Timeout_is_reported()
    {
        var handler = new Handler(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return Ok(""); });
        var updater = new VendorUpdater(new HttpClient(handler), FilePath) { FileTimeout = TimeSpan.FromMilliseconds(50) };
        Assert.Equal("timeout", (await updater.UpdateAsync(Current(), null, default)).ErrorCode);
    }

    [Fact]
    public async Task Oversized_response_is_invalid()
    {
        var updater = new VendorUpdater(new HttpClient(Serve()), FilePath) { MaxBytes = 10 };
        Assert.Equal("invalid", (await updater.UpdateAsync(Current(), null, default)).ErrorCode);
    }

    [Fact]
    public async Task Cancel_throws()
    {
        using var cts = new CancellationTokenSource();
        var handler = new Handler(async (_, ct) => { await Task.Delay(Timeout.Infinite, ct); return Ok(""); });
        var task = Run(handler, cancel: cts.Token);
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => task);
        Assert.False(File.Exists(FilePath));
    }

    [Fact]
    public async Task Unwritable_target_is_save_error()
    {
        Directory.CreateDirectory(FilePath);
        Assert.Equal("save", (await Run(Serve())).ErrorCode);
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Fact]
    public void LoadBest_picks_the_newer_list_and_falls_back_when_broken()
    {
        var updater = new VendorUpdater(new HttpClient(), FilePath);
        var embedded = VendorDatabase.LoadEmbedded();
        Assert.Equal(embedded.Count, updater.LoadBest().Count);

        void Write(DateOnly date)
        {
            using var fs = File.Create(FilePath);
            VendorDatabase.FromIeeeCsv(new StringReader(Mal), new StringReader(Mam), new StringReader(Mas), date).Save(fs);
        }
        Write(new DateOnly(2000, 1, 1));
        Assert.Equal(embedded.Count, updater.LoadBest().Count);
        Write(embedded.Date);
        Assert.Equal(5, updater.LoadBest().Count);
        Write(embedded.Date.AddDays(1));
        Assert.Equal(5, updater.LoadBest().Count);
        File.WriteAllText(FilePath, "garbage");
        Assert.Equal(embedded.Count, updater.LoadBest().Count);
    }
}
