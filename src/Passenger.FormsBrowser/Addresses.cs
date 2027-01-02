using Passenger.Win32;

namespace Passenger.FormsBrowser;

/// <summary>Where an address goes that a program gives its browser, often as a person typed it, read as Internet Explorer reads one: a drive's path is a file's, and a word
/// with no blank in it is a machine's on the web, so "example.org/page" is, and "page.html" too. What Internet Explorer would look for by a search is no address here.</summary>
internal static class Addresses
{
    private const string File = "file:", Web = "http:";

    private static readonly char[] Signs = ['?', '#'];

    private static readonly string[] Scripts = ["javascript:", "vbscript:"];

    /// <summary>A script in an address's place, its language in small letters; null for an address that is none.</summary>
    public static string? ScriptOf(string address) => Array.Find(Scripts, each => address.StartsWith(each, StringComparison.OrdinalIgnoreCase)) is { } language ? language + address[language.Length..] : null;

    /// <summary>What a page can run of one; null for a script of another language than its own.</summary>
    public static string? Runs(string address) => address.StartsWith(Scripts[0], StringComparison.Ordinal) ? Uri.UnescapeDataString(address[Scripts[0].Length..]) : null;

    /// <summary>The address, with no blank around it; null for what is none.</summary>
    public static Uri? Of(string address)
    {
        if (address.StartsWith(File, StringComparison.OrdinalIgnoreCase))
        {
            string path = address[File.Length..].TrimStart('/', '\\');
            // A path begins with a slash here, so an address made of "file:///" and one has a slash more than on Windows, and .NET takes the first folder for a server.
            return OfFile(IsPath(path) ? path : "/" + path, Uri.UnescapeDataString);
        }
        if (IsPath(address))
        {
            return OfFile(address, path => path);
        }
        if (address.StartsWith(Web + @"\\", StringComparison.OrdinalIgnoreCase))
        {
            address = address.Replace('\\', '/');
        }
        string bare = address.StartsWith("//", StringComparison.Ordinal) ? address[2..] : address;
        string whole = IsHost(bare) ? $"{Web}//{bare}" : address;
        return Uri.TryCreate(whole, UriKind.Absolute, out Uri? to) ? to : null;
    }

    /// <summary>An address as the program is told of it: a file's by its path, but for one with more behind it.</summary>
    public static string Shown(Uri address) => address.IsFile && address.Query.Length + address.Fragment.Length == 0 ? Answers.PathShown(address.LocalPath) : Whole(address);

    /// <summary>An address whole, a file's by where the program has it.</summary>
    public static string Whole(Uri address) => address.IsFile ? new Uri(Answers.PathShown(address.LocalPath)).AbsoluteUri + address.Query + address.Fragment : address.AbsoluteUri;

    private static bool IsPath(string text) => text is [var letter, ':', '/' or '\\', ..] ? char.IsAsciiLetter(letter) : text is ['\\', ..] or ['/', not '/', ..] or "/";

    /// <summary>A file's address, with what may stand after it: something for the page's scripts behind a question mark, and a place in the page. A name may have either sign in it here, so
    /// that begins only where a file is there before it; what is said to a page that isn't there goes with it.</summary>
    private static Uri? OfFile(string path, Func<string, string> read)
    {
        int place = IsThere(path) ? -1 : path.LastIndexOfAny(Signs);
        for (; place > 0 && !IsThere(path[..place]); place = path.LastIndexOfAny(Signs, place - 1))
        {
        }
        if (place < 0 && !IsThere(path) && path.IndexOf('?') is > 0 and var asks)
        {
            path = path[..asks];
        }
        string at = Path.GetFullPath(Answers.PathAt(read(place < 0 ? path : path[..place])));
        return Uri.TryCreate(at, UriKind.Absolute, out Uri? file) ? place < 0 ? file : new Uri(file.AbsoluteUri + (path[place..] is ['?'] or ['?', '#', ..] ? path[(place + 1)..] : path[place..])) : null;

        bool IsThere(string of) => Path.Exists(Answers.PathAt(read(of)));
    }

    /// <summary>Whether it begins with a machine, by its name or number and its port if it has one, and has no blank: a name and a port are no scheme, as they are for .NET.</summary>
    private static bool IsHost(string text)
    {
        int end = text.IndexOfAny(['/', '\\', '?', '#']);
        string host = end < 0 ? text : text[..end];
        int port = host.LastIndexOf(':') is var colon && colon > host.LastIndexOf(']') ? colon : host.Length;
        return port > 0 && host[0] != '.' && !text.Any(char.IsWhiteSpace) && (port == host.Length || (port < host.Length - 1 && host.AsSpan(port + 1).IndexOfAnyExceptInRange('0', '9') < 0));
    }
}
