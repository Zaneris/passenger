using System.Globalization;
using System.Net;
using System.Text.Json;

namespace Microsoft.Web.WebView2.Core;

/// <summary>The cookies of the pages a program answers for itself: the system's web view keeps those of http and https alone. Those with an end are kept from one start of the program to the
/// next, in a file only the person reads, and are one for all copies of the program that run; the others go as it ends. Asked by the program's thread and by the web view's.</summary>
internal sealed class OwnCookies
{
    private const UnixFileMode Own = UnixFileMode.UserRead | UnixFileMode.UserWrite;

    private readonly Lock gate = new();
    private readonly List<Cookie> all = [];
    private readonly string? file;

    /// <param name="Host">Whose it is; that of its subdomains too, unless it is for the host alone.</param>
    /// <param name="IsHidden">Whether it is kept from the page's scripts (HttpOnly).</param>
    private sealed record Cookie(string Name, string Value, string Host, bool IsForHostAlone, string Path, DateTimeOffset? Ends, bool IsHidden, bool IsSecure);

    /// <summary>The file as it was last read or written here; none where there was none.</summary>
    private (DateTime At, long Length)? seen;

    private readonly Action<string>? tells;

    /// <param name="file">Where those with an end are kept; null to keep none.</param>
    /// <param name="tells">Hears why they can't be read or kept.</param>
    public OwnCookies(string? file, Action<string>? tells = null) => (this.file, this.tells) = (file, tells);

    /// <summary>What goes with a request to an address, or what a script there reads, the one of the nearest path first; empty for none.</summary>
    public string Of(Uri address, bool forScript)
    {
        lock (gate)
        {
            Read();
            DateTimeOffset now = DateTimeOffset.UtcNow;
            return string.Join("; ", all.Where(each => IsFor(each, address) && !(each.Ends <= now) && !(forScript && each.IsHidden))
                .OrderByDescending(each => each.Path.Length).Select(each => each.Name.Length == 0 ? each.Value : $"{each.Name}={each.Value}"));
        }
    }

    private static bool IsFor(Cookie cookie, Uri address) =>
        (cookie.IsForHostAlone ? address.IdnHost == cookie.Host : IsIn(address.IdnHost, cookie.Host)) && (!cookie.IsSecure || address.Scheme == Uri.UriSchemeHttps)
        && (address.AbsolutePath == cookie.Path || address.AbsolutePath.StartsWith(cookie.Path.EndsWith('/') ? cookie.Path : cookie.Path + "/", StringComparison.Ordinal));

    private static bool IsIn(string host, string domain) => host == domain || (host.EndsWith("." + domain, StringComparison.Ordinal) && !IPAddress.TryParse(host, out _));

    /// <summary>Takes one as an answer sets it (Set-Cookie), or a script (document.cookie), which neither sets nor replaces one that is kept from it. One that isn't the address's to set is none.</summary>
    public void Set(Uri address, string line, bool byScript)
    {
        string[] parts = line.Split(';', StringSplitOptions.TrimEntries);
        (string name, string value) = parts[0].Split('=', 2, StringSplitOptions.TrimEntries) is [var first, var second] ? (first, second) : (string.Empty, parts[0]);
        ILookup<string, string> says = parts.Skip(1).Select(part => part.Split('=', 2, StringSplitOptions.TrimEntries)).ToLookup(part => part[0].ToUpperInvariant(), part => part.ElementAtOrDefault(1) ?? string.Empty);
        string domain = (says["DOMAIN"].LastOrDefault() ?? string.Empty).TrimStart('.').ToLowerInvariant(), host = address.IdnHost;
        bool isHidden = says.Contains("HTTPONLY");
        if ((name.Length == 0 && value.Length == 0) || (byScript && isHidden) || (domain.Length > 0 && domain != host && !(domain.Contains('.') && IsIn(host, domain))))
        {
            return;
        }
        string path = says["PATH"].LastOrDefault() is ['/', ..] told ? told : address.AbsolutePath[..Math.Max(1, address.AbsolutePath.LastIndexOf('/'))];
        Cookie made = new(name, value, domain.Length > 0 ? domain : host, domain.Length == 0, path, EndOf(says), isHidden, says.Contains("SECURE"));
        lock (gate)
        {
            // Another copy of the program may keep one meanwhile: what is in the file is read, changed and written by one at a time.
            using FileStream? alone = Alone();
            Read();
            int at = all.FindIndex(each => each.Name == name && each.Host == made.Host && each.Path == path);
            if (at >= 0 && byScript && all[at].IsHidden)
            {
                return;
            }
            bool isKept = made.Ends is not null || (at >= 0 && all[at].Ends is not null);
            if (made.Ends <= DateTimeOffset.UtcNow)
            {
                all.RemoveAll(each => each.Name == name && each.Host == made.Host && each.Path == path);
            }
            else if (at >= 0)
            {
                all[at] = made;
            }
            else
            {
                all.Add(made);
            }
            if (isKept)
            {
                Write();
            }
        }
    }

    /// <summary>When it ends: so many seconds from now before any date, null as the program does.</summary>
    private static DateTimeOffset? EndOf(ILookup<string, string> says)
    {
        const long Longest = 400L * 24 * 60 * 60;
        return long.TryParse(says["MAX-AGE"].LastOrDefault(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long seconds) ? DateTimeOffset.UtcNow.AddSeconds(Math.Clamp(seconds, -1, Longest))
            : DateTimeOffset.TryParse(says["EXPIRES"].LastOrDefault(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset at) ? at : null;
    }

    /// <summary>What is kept as another copy of the program left it, where one wrote it since: those it took out go here too, and one it set takes the place of this one's of its name.</summary>
    private void Read()
    {
        // Two writes one after the other may carry one time, by how fine the system tells it.
        TimeSpan fine = TimeSpan.FromMilliseconds(50);
        if (file is null || Stands() is not var (at, length) || (seen == (at, length) && DateTime.UtcNow - at > fine))
        {
            return;
        }
        try
        {
            Cookie[] kept = JsonSerializer.Deserialize<Cookie[]>(File.ReadAllText(file)) ?? [];
            seen = (at, length);
            all.RemoveAll(each => each.Ends is not null || kept.Any(other => (other.Name, other.Host, other.Path) == (each.Name, each.Host, each.Path)));
            all.AddRange(kept);
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException or JsonException)
        {
            tells?.Invoke($"the cookies kept of the program's own web pages can't be read: {failed.Message}");
        }
    }

    private (DateTime, long)? Stands() => new FileInfo(file!) is { Exists: true } there ? (there.LastWriteTimeUtc, there.Length) : null;

    /// <summary>The file this copy's alone until it is let go of; null where none is kept, or where it can't be had.</summary>
    private FileStream? Alone()
    {
        const int Tries = 200, Between = 10;
        for (int tries = 0; file is not null; tries++)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                return new FileStream(file + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (tries < Tries)
            {
                Thread.Sleep(Between);
            }
            catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
            {
                tells?.Invoke($"the cookies kept of the program's own web pages can't be held for this copy alone: {failed.Message}");
                break;
            }
        }
        return null;
    }

    private void Write()
    {
        if (file is null)
        {
            return;
        }
        string beside = $"{file}.{Guid.NewGuid():N}";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            FileStreamOptions how = new() { Mode = FileMode.CreateNew, Access = FileAccess.Write };
            if (!OperatingSystem.IsWindows())
            {
                how.UnixCreateMode = Own;
            }
            using (FileStream into = new(beside, how))
            {
                DateTimeOffset now = DateTimeOffset.UtcNow;
                JsonSerializer.Serialize(into, all.Where(each => each.Ends > now).ToArray());
            }
            File.Move(beside, file, overwrite: true);
            seen = Stands();
        }
        catch (Exception failed) when (failed is IOException or UnauthorizedAccessException)
        {
            tells?.Invoke($"the cookies of the program's own web pages can't be kept: {failed.Message}");
            File.Delete(beside);
        }
    }
}
