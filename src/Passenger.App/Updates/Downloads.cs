using System.Security.Cryptography;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.App.Updates;

/// <summary>A release's files as an update downloads them: over HTTPS (http only to a loopback address), each a GET as
/// <see cref="OutboundHttp"/> makes it, each file's SHA-256 taken as it comes.</summary>
public static partial class Releases
{
    /// <summary>How long a download may go without a byte before it is given up: a connection that stalled, not one that
    /// is slow.</summary>
    public static readonly TimeSpan Stall = TimeSpan.FromSeconds(60);

    /// <summary>The most a text file of the release (SHA256SUMS, an update feed) may be: some hundred bytes a line.</summary>
    private const int TextLimit = 1024 * 1024;

    /// <summary>A small text file of the release, whole. Throws <see cref="UpdateFailedException"/> when it does not come and
    /// <see cref="UpdateRefusedException"/> when it would not come over HTTPS or is far larger than such a file is.</summary>
    public static async Task<string> ReadTextAsync(ReleaseFile file, CancellationToken cancel)
    {
        using MemoryStream text = new();
        await DownloadAsync(file, text, TextLimit, progress: null, cancel).ConfigureAwait(false);
        return FileText.Decoded(text.GetBuffer().AsSpan(0, (int)text.Length));
    }

    /// <summary>A file of the release whole in memory, with its SHA-256 in lowercase hex, held to <paramref name="most"/> bytes;
    /// throws as <see cref="ReadTextAsync"/> does.</summary>
    public static async Task<(byte[] Bytes, string Sha256)> ReadBytesAsync(ReleaseFile file, long most, CancellationToken cancel)
    {
        using MemoryStream bytes = new();
        string sha256 = await DownloadAsync(file, bytes, most, progress: null, cancel).ConfigureAwait(false);
        return (bytes.ToArray(), sha256);
    }

    /// <summary>Downloads a release's file to a path, telling its size once it is known and then the percent done, and gives its
    /// SHA-256 in lowercase hex. The file is the caller's to remove when this throws.</summary>
    public static async Task<string> DownloadAsync(ReleaseFile file, string path, Action<int>? progress, CancellationToken cancel, long most = long.MaxValue, Action<long>? sized = null)
    {
        await using FileStream into = new(path, FileMode.Create, FileAccess.Write, FileShare.None, 81920, useAsync: true);
        return await DownloadAsync(file, into, most, progress, cancel, sized).ConfigureAwait(false);
    }

    /// <summary>A release's file on disk, downloaded before, its SHA-256 given as <see cref="DownloadAsync(ReleaseFile, string, Action{int}?, CancellationToken, long, Action{long}?)"/>
    /// gives one.</summary>
    public static async Task<string> Sha256Async(string path, CancellationToken cancel)
    {
        await using FileStream file = File.OpenRead(path);
        return Hex(await SHA256.HashDataAsync(file, cancel).ConfigureAwait(false));
    }

    private static string Hex(byte[] sha256) => Convert.ToHexStringLower(sha256);

    private static async Task<string> DownloadAsync(ReleaseFile file, Stream into, long limit, Action<int>? progress, CancellationToken cancel, Action<long>? sized = null)
    {
        if (!WebAddress.Secure(file.Url))
        {
            throw new UpdateRefusedException(UpdatesWords.NotHttps(Words.Verbatim(file.Name), Words.Verbatim(file.Url.Scheme), Words.Verbatim(file.Url.ToString())));
        }
        using IncrementalHash sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        try
        {
            using HttpRequestMessage request = OutboundHttp.Request(HttpMethod.Get, file.Url);
            using HttpResponseMessage response = await Stalling(cancel,
                token => Http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)).ConfigureAwait(false);
            // A redirect GitHub gives is followed, but never from HTTPS to http, which the handler refuses.
            if (!WebAddress.Secure(response.RequestMessage?.RequestUri ?? file.Url))
            {
                throw new UpdateRefusedException(UpdatesWords.SentOn(Words.Verbatim(file.Name), Words.Verbatim(response.RequestMessage?.RequestUri?.ToString() ?? string.Empty)));
            }
            if (!response.IsSuccessStatusCode)
            {
                throw new UpdateFailedException(UpdatesWords.Answered(Words.Verbatim(file.Name), Words.Verbatim(file.Url.ToString()),
                    Words.Verbatim(((int)response.StatusCode).ToString(System.Globalization.CultureInfo.InvariantCulture)), Words.Verbatim(response.ReasonPhrase ?? string.Empty)));
            }
            long length = response.Content.Headers.ContentLength ?? file.Size;
            if (length > limit)
            {
                throw new UpdateRefusedException(UpdatesWords.TooLarge(Words.Verbatim(file.Name), length));
            }
            if (length > 0)
            {
                sized?.Invoke(length);
            }
            await using Stream body = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
            byte[] buffer = new byte[81920];
            long done = 0;
            int shown = -1;
            while (true)
            {
                int read = await Stalling(cancel, token => body.ReadAsync(buffer, token).AsTask()).ConfigureAwait(false);
                if (read == 0)
                {
                    break;
                }
                done += read;
                if (done > limit)
                {
                    throw new UpdateRefusedException(UpdatesWords.GoesOnPast(Words.Verbatim(file.Name), limit));
                }
                sha256.AppendData(buffer, 0, read);
                await into.WriteAsync(buffer.AsMemory(0, read), cancel).ConfigureAwait(false);
                int percent = length > 0 ? (int)Math.Min(99, done * 100 / length) : 0;
                if (percent != shown)
                {
                    shown = percent;
                    progress?.Invoke(percent);
                }
            }
        }
        catch (HttpRequestException error)
        {
            throw new UpdateFailedException(UpdatesWords.FileFailed(Words.Verbatim(file.Name), RefusedException.Of(error)), error);
        }
        catch (IOException error)
        {
            throw new UpdateFailedException(UpdatesWords.FileFailed(Words.Verbatim(file.Name), RefusedException.Of(error)), error);
        }
        progress?.Invoke(100);
        return Hex(sha256.GetHashAndReset());
    }

    /// <summary>A step of a download, given up when no byte comes for <see cref="Stall"/>.</summary>
    private static async Task<T> Stalling<T>(CancellationToken cancel, Func<CancellationToken, Task<T>> step)
    {
        using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(Stall);
        try
        {
            return await step(limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            throw new UpdateFailedException(UpdatesWords.NothingCame(Durations.Words(Stall)));
        }
    }
}

/// <summary>An update not installed because what came is not what the release says it is: the person is told why in a
/// line, and the log has the detail (the two checksums, what a tool said).</summary>
public sealed class UpdateRefusedException(Words reason, string? detail = null) : Exception(reason.English), IWordedFailure
{
    public Words Why { get; } = reason;

    /// <summary>What the log says beside why, as a program or a file said it.</summary>
    public string? Detail { get; } = detail;
}

/// <summary>An update that could not be downloaded or made ready: no network, an error, a full disk.</summary>
public sealed class UpdateFailedException : Exception, IWordedFailure
{
    public UpdateFailedException(Words reason)
        : base(reason.English)
    {
        Why = reason;
    }

    public UpdateFailedException(Words reason, Exception inner)
        : base(reason.English, inner)
    {
        Why = reason;
    }

    public Words Why { get; }
}
