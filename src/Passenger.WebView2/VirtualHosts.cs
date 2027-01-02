using System.Globalization;
using System.Net.Http.Headers;
using Passenger.WebPages;

namespace Microsoft.Web.WebView2.Core;

/// <summary>Folders a program shows pages of under a name on the web.</summary>
internal sealed class VirtualHosts
{
    private readonly Dictionary<string, (string Folder, CoreWebView2HostResourceAccessKind Kind)> folders = new(StringComparer.OrdinalIgnoreCase);

    public IEnumerable<string> Names => folders.Keys;

    /// <param name="kind">What the pages of other names have of it.</param>
    public void Set(string host, string folder, CoreWebView2HostResourceAccessKind kind) => folders[host] = (Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)), kind);

    public void Remove(string host) => folders.Remove(host);

    public bool Has(Uri address) => folders.ContainsKey(address.Host);

    /// <summary>The file an address under such a name stands for, by its own place in it; null where there is none, and for what leads out of the folder.</summary>
    /// <param name="part">Which bytes of it are asked for (Range), as a sound's and a film's are.</param>
    /// <param name="isOwn">Whether it is asked for by a page of the same name, or is a page gone to.</param>
    public WebAnswer? Answer(Uri address, string? part, bool isOwn)
    {
        try
        {
            return Given(address, part, isOwn);
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            // One nobody may read, that went meanwhile, or whose name no file has: it isn't there for the page.
            return null;
        }
    }

    private WebAnswer? Given(Uri address, string? part, bool isOwn)
    {
        const int Found = 200, InPart = 206;
        (string folder, CoreWebView2HostResourceAccessKind kind) = folders[address.Host];
        string path = Path.GetFullPath(Path.Combine(folder, Uri.UnescapeDataString(address.AbsolutePath).TrimStart('/')));
        if ((kind == CoreWebView2HostResourceAccessKind.Deny && !isOwn) || !path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.Ordinal) || !File.Exists(path))
        {
            return null;
        }
        List<KeyValuePair<string, string>> headers = [new("Content-Type", KindOf(path))];
        if (kind == CoreWebView2HostResourceAccessKind.Allow)
        {
            headers.Add(new("Access-Control-Allow-Origin", "*"));
        }
        FileStream file = new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        headers.Add(new("Accept-Ranges", "bytes"));
        if (!RangeHeaderValue.TryParse(part, out RangeHeaderValue? asked) || asked.Ranges is not { Count: 1 } ranges || ranges.First() is not { From: { } from } range || from >= file.Length)
        {
            return new WebAnswer(Found, "OK", headers, file);
        }
        long last = Math.Min(range.To ?? long.MaxValue, file.Length - 1);
        byte[] bytes = new byte[Math.Min(last - from + 1, MostInPart)];
        file.Position = from;
        int read = file.ReadAtLeast(bytes, bytes.Length, throwOnEndOfStream: false);
        headers.Add(new("Content-Range", string.Create(CultureInfo.InvariantCulture, $"bytes {from}-{from + read - 1}/{file.Length}")));
        file.Dispose();
        return new WebAnswer(InPart, "Partial Content", headers, new MemoryStream(bytes, 0, read));
    }

    /// <summary>No more than so much of a file is given at once: whoever wants more asks for the next.</summary>
    private const int MostInPart = 4 << 20;

    /// <summary>What a file is to a page, by its name: a module, a style sheet and a WebAssembly program are taken by no other word.</summary>
    private static string KindOf(string path) => Path.GetExtension(path).ToUpperInvariant() switch
    {
        ".HTML" or ".HTM" => "text/html",
        ".CSS" => "text/css",
        ".JS" or ".MJS" => "text/javascript",
        ".JSON" or ".MAP" => "application/json",
        ".XML" => "text/xml",
        ".TXT" or ".MD" => "text/plain",
        ".WASM" => "application/wasm",
        ".SVG" => "image/svg+xml",
        ".PNG" => "image/png",
        ".JPG" or ".JPEG" => "image/jpeg",
        ".GIF" => "image/gif",
        ".WEBP" => "image/webp",
        ".AVIF" => "image/avif",
        ".BMP" => "image/bmp",
        ".ICO" => "image/x-icon",
        ".WOFF" => "font/woff",
        ".WOFF2" => "font/woff2",
        ".TTF" => "font/ttf",
        ".OTF" => "font/otf",
        ".MP4" => "video/mp4",
        ".WEBM" => "video/webm",
        ".MP3" => "audio/mpeg",
        ".OGG" => "audio/ogg",
        ".WAV" => "audio/wav",
        ".PDF" => "application/pdf",
        ".VTT" => "text/vtt",
        ".WEBMANIFEST" => "application/manifest+json",
        _ => "application/octet-stream",
    };
}
