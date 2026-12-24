using System.Text;
using IpMonitor.Core.Storage;

namespace IpMonitor.Core.Vendors;

/// <summary>ErrorCode는 "network", "timeout", "rejected", "invalid", "save" 중 하나이고 성공이면 null이다.</summary>
public sealed record VendorUpdateResult(bool Ok, string? ErrorCode, VendorDatabase? Database);

/// <summary>IEEE 원본 세 파일을 받아 제조사 목록을 바꾼다. 사용자가 요청할 때만 부른다.</summary>
public sealed class VendorUpdater
{
    private static readonly string[] Urls =
    [
        "https://standards-oui.ieee.org/oui/oui.csv",
        "https://standards-oui.ieee.org/oui28/mam.csv",
        "https://standards-oui.ieee.org/oui36/oui36.csv",
    ];

    private static readonly string UserAgent =
        "IpMonitorWidget/" + (typeof(VendorUpdater).Assembly.GetName().Version?.ToString(3) ?? "0");

    private readonly HttpClient http;
    private readonly string path;

    public VendorUpdater(HttpClient http, string path)
    {
        this.http = http;
        this.path = path;
    }

    // 시험에서 줄여 쓴다
    internal TimeSpan FileTimeout { get; init; } = TimeSpan.FromSeconds(120);
    internal int MaxBytes { get; init; } = 30 * 1024 * 1024;

    private sealed class UpdateException(string code, Exception? inner = null) : Exception(code, inner)
    {
        public string Code { get; } = code;
    }

    public VendorDatabase LoadBest()
    {
        var embedded = VendorDatabase.LoadEmbedded();
        try
        {
            if (!File.Exists(path)) return embedded;
            using var stream = File.OpenRead(path);
            var saved = VendorDatabase.Load(stream);
            // 날짜가 같으면 받은 쪽이 최신이다(내장 목록을 만든 날에 업데이트한 경우)
            return saved.Date >= embedded.Date ? saved : embedded;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return embedded;
        }
    }

    public async Task<VendorUpdateResult> UpdateAsync(VendorDatabase current, IProgress<double>? progress, CancellationToken cancel)
    {
        try
        {
            var texts = await DownloadAllAsync(progress, cancel).ConfigureAwait(false);
            var database = await Task.Run(() => Build(texts, current), cancel).ConfigureAwait(false);
            cancel.ThrowIfCancellationRequested();
            Store(database);
            progress?.Report(1);
            return new VendorUpdateResult(true, null, database);
        }
        catch (UpdateException e)
        {
            cancel.ThrowIfCancellationRequested();
            return new VendorUpdateResult(false, e.Code, null);
        }
    }

    private async Task<string[]> DownloadAllAsync(IProgress<double>? progress, CancellationToken cancel)
    {
        // 하나라도 실패하면 전부 쓸 수 없으므로 나머지도 바로 멈춘다
        using var abort = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        var fractions = new double[Urls.Length];
        var reported = 0.0;

        void Report(int index, double fraction)
        {
            lock (fractions)
            {
                fractions[index] = Math.Max(fractions[index], Math.Min(fraction, 1));
                var total = fractions.Average();
                if (total <= reported || total >= 1) return; // 1.0은 저장까지 끝난 뒤에 알린다
                reported = total;
                progress?.Report(total);
            }
        }

        UpdateException? first = null;
        async Task<string> Guarded(int index)
        {
            try
            {
                return await DownloadAsync(Urls[index], f => Report(index, f), abort.Token).ConfigureAwait(false);
            }
            catch (UpdateException e)
            {
                Interlocked.CompareExchange(ref first, e, null);
                abort.Cancel();
                throw;
            }
        }

        var tasks = Enumerable.Range(0, Urls.Length).Select(Guarded).ToArray();
        try
        {
            return await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch (Exception e) when (e is UpdateException or OperationCanceledException)
        {
            cancel.ThrowIfCancellationRequested();
            // 뒤따라 취소된 작업이 아니라 처음 실패한 이유를 알린다
            throw first ?? new UpdateException("network", e);
        }
    }

    private async Task<string> DownloadAsync(string url, Action<double> progress, CancellationToken cancel)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(FileTimeout);
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("User-Agent", UserAgent);
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) throw new UpdateException("rejected");

            var length = response.Content.Headers.ContentLength;
            if (length > MaxBytes) throw new UpdateException("invalid");

            using var body = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            var buffer = new MemoryStream();
            var chunk = new byte[64 * 1024];
            int read;
            while ((read = await body.ReadAsync(chunk, timeout.Token).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + read > MaxBytes) throw new UpdateException("invalid");
                buffer.Write(chunk, 0, read);
                if (length > 0) progress((double)buffer.Length / length.Value);
            }
            progress(1);

            var text = Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
            // 거부 안내 페이지는 200으로 올 수 있다
            if (text.AsSpan().TrimStart('\uFEFF').TrimStart().StartsWith("<")) throw new UpdateException("rejected");
            return text;
        }
        catch (OperationCanceledException e) when (!cancel.IsCancellationRequested)
        {
            // 파일 제한 시간이나 HttpClient 자체 제한 시간
            throw new UpdateException("timeout", e);
        }
        catch (Exception e) when (e is HttpRequestException or IOException)
        {
            cancel.ThrowIfCancellationRequested();
            throw new UpdateException("network", e);
        }
    }

    private static VendorDatabase Build(string[] texts, VendorDatabase current)
    {
        VendorDatabase database;
        try
        {
            database = VendorDatabase.FromIeeeCsv(new StringReader(texts[0]), new StringReader(texts[1]),
                new StringReader(texts[2]), DateOnly.FromDateTime(DateTime.Now));
        }
        catch (InvalidDataException e)
        {
            throw new UpdateException("invalid", e);
        }

        // 등록부가 크게 줄었다면 중간에 잘렸거나 다른 내용이다
        foreach (var bits in new[] { 24, 28, 36 })
            if (database.CountOf(bits) == 0 || database.CountOf(bits) * 5L < current.CountOf(bits) * 4L)
                throw new UpdateException("invalid");
        return database;
    }

    private void Store(VendorDatabase database)
    {
        string? temp = null;
        try
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
            Directory.CreateDirectory(directory);
            temp = Path.Combine(directory, Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N") + ".tmp");
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                database.Save(stream);
                stream.Flush(true);
            }
            FileUtil.ReplaceAtomic(temp, path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
            if (temp is not null)
            {
                try { File.Delete(temp); }
                catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
            }
            throw new UpdateException("save", e);
        }
    }
}
