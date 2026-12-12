using System.Security.Cryptography;

namespace Passenger.Core;

/// <summary>An install's archive downloaded as it comes, its SHA-512 counted on the way for the caller to hold to what its
/// publisher gives, given up once no byte comes for <see cref="Stall"/>: Install .NET SDK's and Install Godot's. A
/// <see cref="DownloadFailed"/> says why it did not come, which each install says in its own words.</summary>
public static class CheckedDownload
{
    /// <summary>How long a download may go without a byte before it is given up.</summary>
    public static readonly TimeSpan Stall = TimeSpan.FromSeconds(60);

    /// <summary>How far a download goes between the reports that say it.</summary>
    private const long Megabyte = 1024 * 1024;

    /// <summary>The body at <paramref name="url"/> written to a new file at <paramref name="path"/>, <paramref name="came"/>
    /// told each megabyte how much came and of how much where the server says; its SHA-512 in hex.</summary>
    [VerbatimWords("a download's failure as the log reads it, which each install says in its own words (DownloadFailed's kind)")]
    public static async Task<string> ToFileAsync(HttpClient http, Uri url, string path, Action<long, long?> came, CancellationToken cancel)
    {
        using IncrementalHash sha512 = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        try
        {
            using HttpRequestMessage request = OutboundHttp.Request(HttpMethod.Get, url);
            using HttpResponseMessage response = await Stalling(cancel, token => http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)).ConfigureAwait(false);
            if (response.RequestMessage?.RequestUri is { } landed && !WebAddress.Secure(landed))
            {
                throw new DownloadFailed($"{url} was sent on to {landed}, not over HTTPS") { LandedOn = landed };
            }
            if (!response.IsSuccessStatusCode)
            {
                throw new DownloadFailed($"{url} answered {((int)response.StatusCode).ToString(System.Globalization.CultureInfo.InvariantCulture)} {response.ReasonPhrase}") { Status = (int)response.StatusCode, Reason = response.ReasonPhrase ?? string.Empty };
            }
            long? length = response.Content.Headers.ContentLength;
            await using Stream body = await response.Content.ReadAsStreamAsync(cancel).ConfigureAwait(false);
            await using FileStream file = new(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, useAsync: true);
            byte[] buffer = new byte[81920];
            long done = 0;
            long said = -1;
            while (await Stalling(cancel, token => body.ReadAsync(buffer, token).AsTask()).ConfigureAwait(false) is var read and > 0)
            {
                sha512.AppendData(buffer, 0, read);
                await file.WriteAsync(buffer.AsMemory(0, read), cancel).ConfigureAwait(false);
                done += read;
                if (done / Megabyte != said)
                {
                    said = done / Megabyte;
                    came(done, length is > 0 ? length : null);
                }
            }
        }
        catch (HttpRequestException error)
        {
            throw new DownloadFailed(error.Message, error);
        }
        return Convert.ToHexStringLower(sha512.GetHashAndReset());
    }

    /// <summary>A step of a download, given up when no byte comes for <see cref="Stall"/>.</summary>
    [VerbatimWords("a download's failure as the log reads it, which each install says in its own words (DownloadFailed's kind)")]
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
            throw new DownloadFailed($"nothing came for {Durations.Said(Stall)}") { Stalled = true };
        }
    }
}

/// <summary>Why a <see cref="CheckedDownload"/> did not come: sent on to an address that is not secure
/// (<see cref="LandedOn"/>), refused by the server (<see cref="Status"/>), stalled, or not reached (its inner exception).</summary>
public sealed class DownloadFailed : Exception
{
    public DownloadFailed(string message, Exception? inner = null)
        : base(message, inner)
    {
    }

    /// <summary>The address that is not secure the download was sent on to, or null.</summary>
    public Uri? LandedOn { get; init; }

    /// <summary>The HTTP status the server refused it with, or null.</summary>
    public int? Status { get; init; }

    /// <summary>The words of <see cref="Status"/> ("Not Found").</summary>
    public string Reason { get; init; } = string.Empty;

    /// <summary>Whether no byte came for <see cref="CheckedDownload.Stall"/>.</summary>
    public bool Stalled { get; init; }
}
