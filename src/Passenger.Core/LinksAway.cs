using System.Buffers;
using System.Collections.Concurrent;
using System.IO.Enumeration;
using System.Text;

namespace Passenger.Core;

/// <summary>A link that leads to another computer: its path, the address it names there (a share, <c>\\server\share</c>, or
/// a host's folder under an automount root), fit to be shown, and the computer, by which one is told from another.</summary>
public sealed record LinkAway(string Link, string Address, string Computer);

/// <summary>The links of a folder that lead to another computer (<see cref="FoundPaths"/>' shares and automount roots), told
/// with none of them followed, as following one reaches it: every name under the folder is listed, no link entered, and of
/// each link only what is written in it is read. On macOS and Linux .NET's own listing follows every link it meets, so a
/// plain listing already reaches the other computer. There a name is bytes, and one that is no UTF-8 is followed as any
/// other (<see cref="PathOf"/>), made readable only where it is told. Looked for before anything of a folder not trusted is read. Any thread
/// but the window's.</summary>
public static class LinksAway
{
    /// <summary>The links followed from one before they are taken for links that go round.</summary>
    private const int MostFollowed = FileLinks.MostFollowed;

    /// <summary>How many threads list folders at once, and the fewest folders waiting that are worth more than one.</summary>
    private const int Threads = 4, WorthThreads = 32;

    /// <summary>How Windows names a volume of this machine's by its id, which a link may.</summary>
    private const string Volume = @"\\?\Volume{";

    /// <summary>The longest address shown.</summary>
    internal const int LongestAddress = 80;

    private static readonly EnumerationOptions Listing = new() { AttributesToSkip = 0, IgnoreInaccessible = true, RecurseSubdirectories = false };

    /// <summary>The first link to each other computer, by their paths' order, in the folder trusting <paramref name="folder"/>
    /// trusts, and each <c>.git</c> above it that git would find; none to the computer the folder itself is on. A folder that
    /// can't be read holds none. A canonical path.</summary>
    public static IReadOnlyList<LinkAway> Under(string folder, CancellationToken cancel)
    {
        string top = WorkspaceTrust.FolderToTrust(folder);
        ConcurrentDictionary<string, LinkAway> found = new(StringComparer.OrdinalIgnoreCase);
        ConcurrentDictionary<string, string?> targets = new(StringComparer.Ordinal);
        foreach (string above in FoldersUp.From(folder))
        {
            Take(Path.Join(above, ".git"), found, targets);
        }
        if (OperatingSystem.IsWindows())
        {
            Walk(top, ListOnWindows, Judge, cancel);
        }
        else
        {
            Walk(Encoding.UTF8.GetBytes(top), Libc.FoldersAndLinks,
                (link, target) => Judge(PathOf(link), PathOf(target)), cancel);
        }
        string? own = AddressIn(top)?.Computer;
        return [.. found.Values.Where(link => !string.Equals(link.Computer, own, StringComparison.OrdinalIgnoreCase)).OrderBy(link => link.Link, StringComparer.Ordinal)];

        void Judge(string link, string target) => Keep(link, Away(Path.GetDirectoryName(link)!, target, targets), found);
    }

    /// <summary>Whether a path is a link that leads to another computer, itself or through the links it leads to: false for
    /// one that is no link, or is not there.</summary>
    public static bool Is(string path) => TargetOf(path) is { } target && Path.GetDirectoryName(Path.GetFullPath(path)) is { } folder
        && Away(folder, target, new ConcurrentDictionary<string, string?>(StringComparer.Ordinal)) is not null;

    private static void Take(string path, ConcurrentDictionary<string, LinkAway> found, ConcurrentDictionary<string, string?> targets)
    {
        if (TargetOf(path) is { } target)
        {
            Keep(path, Away(Path.GetDirectoryName(path)!, target, targets), found);
        }
    }

    private static void Keep(string link, (string Address, string Computer)? away, ConcurrentDictionary<string, LinkAway> found)
    {
        if (away is { } to)
        {
            LinkAway one = new(Readable(link), Readable(to.Address), Readable(to.Computer));
            found.AddOrUpdate(to.Computer, one, (_, other) => string.CompareOrdinal(one.Link, other.Link) < 0 ? one : other);
        }
    }

    /// <summary>What lists a folder: the folders in it, and its links with the target written in each.</summary>
    private delegate void Lists<T>(T folder, List<T> folders, List<(T Path, T Target)> links);

    /// <summary>Every link under a folder told to <paramref name="link"/>, a level of folders at a time, on several threads
    /// where a level holds many.</summary>
    private static void Walk<T>(T top, Lists<T> lists, Action<T, T> link, CancellationToken cancel)
    {
        ApartScheduler? threads = null;
        try
        {
            for (List<T> level = [top]; level.Count > 0;)
            {
                List<T> below = [];
                if (level.Count < WorthThreads)
                {
                    foreach (T folder in level)
                    {
                        cancel.ThrowIfCancellationRequested();
                        List(folder, below);
                    }
                }
                else
                {
                    threads ??= new ApartScheduler("Passenger links", Threads);
                    threads.ForEach(level, Threads, cancel, folder => List(folder, below));
                }
                level = below;
            }
        }
        finally
        {
            threads?.Dispose();
        }

        void List(T folder, List<T> below)
        {
            List<T> folders = [];
            List<(T Path, T Target)> links = [];
            lists(folder, folders, links);
            foreach ((T path, T target) in links)
            {
                link(path, target);
            }
            if (folders.Count > 0)
            {
                lock (below)
                {
                    below.AddRange(folders);
                }
            }
        }
    }

    /// <summary>A folder on Windows, whose listing says of each name whether it is a link: one that is another kind of
    /// reparse point (a volume mounted there) is neither read nor entered.</summary>
    private static void ListOnWindows(string folder, List<string> folders, List<(string Path, string Target)> links)
    {
        try
        {
            FileSystemEnumerable<(string Path, bool Link)> names = new(folder,
                (ref FileSystemEntry entry) => (entry.ToFullPath(), FileLinks.Is(ref entry)), Listing)
            {
                ShouldIncludePredicate = (ref FileSystemEntry entry) => entry.IsDirectory || FileLinks.Is(ref entry),
            };
            foreach ((string path, bool link) in names)
            {
                if (!link)
                {
                    folders.Add(path);
                }
                else if (TargetOf(path) is { } target)
                {
                    links.Add((path, target));
                }
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Gone or shut meanwhile: nothing of it is read later either.
        }
    }

    /// <summary>What is written in a link; null for what is none, is not there or can't be read.</summary>
    private static string? TargetOf(string path)
    {
        try
        {
            return OperatingSystem.IsWindows() ? new FileInfo(path).LinkTarget : Libc.TargetOf(BytesOf(path)) is { } target ? PathOf(target) : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>What a byte of a name that is no UTF-8 stands as in a path: itself above this, a surrogate alone, which no text
    /// of a name's own holds.</summary>
    private const int Undecoded = 0xDC00;

    /// <summary>A path's bytes as text that gives each of them back (<see cref="BytesOf"/>), where UTF-8's own reading makes one
    /// name of all it can't read, and so of a link there a name that isn't.</summary>
    internal static string PathOf(ReadOnlySpan<byte> bytes)
    {
        StringBuilder path = new(bytes.Length);
        while (bytes.Length > 0)
        {
            bool read = Rune.DecodeFromUtf8(bytes, out Rune one, out int length) == OperationStatus.Done;
            if (read)
            {
                path.Append(one);
            }
            else
            {
                foreach (byte unread in bytes[..length])
                {
                    path.Append((char)(Undecoded + unread));
                }
            }
            bytes = bytes[length..];
        }
        return path.ToString();
    }

    /// <summary>The bytes of a path as the disk is asked of it.</summary>
    internal static byte[] BytesOf(string path)
    {
        List<byte> bytes = new(path.Length);
        Span<byte> written = stackalloc byte[4];
        for (ReadOnlySpan<char> left = path; left.Length > 0;)
        {
            bool read = Rune.DecodeFromUtf16(left, out Rune one, out int length) == OperationStatus.Done;
            if (!read && left[0] is >= (char)(Undecoded + 0x80) and <= (char)(Undecoded + 0xFF) and var undecoded)
            {
                bytes.Add((byte)(undecoded - Undecoded));
            }
            else
            {
                bytes.AddRange(written[..one.EncodeToUtf8(written)]);
            }
            left = left[length..];
        }
        return [.. bytes];
    }

    /// <summary>A path, or a part of one, as a person reads it and a file keeps it.</summary>
    private static string Readable(string path) => OperatingSystem.IsWindows() ? path : Encoding.UTF8.GetString(BytesOf(path));

    /// <summary>The other computer a link in <paramref name="folder"/> (which no link leads through) leads to, a name at a time
    /// as the system follows it, each path asked of the disk only once known to be this machine's; null where it leads to
    /// none. <paramref name="targets"/> keeps what each folder on the way was found to be.</summary>
    private static (string Address, string Computer)? Away(string folder, string target, ConcurrentDictionary<string, string?> targets)
    {
        string at = folder;
        Stack<string> names = new();
        string? leads = target;
        for (int followed = 0; ;)
        {
            if (leads is not null)
            {
                if (++followed > MostFollowed)
                {
                    return null;
                }
                leads = Plain(leads);
                if (leads.StartsWith(Volume, StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }
                if (OperatingSystem.IsWindows() && AddressIn(leads) is { } named)
                {
                    return named;
                }
                if (Path.IsPathRooted(leads))
                {
                    string root = Path.GetPathRoot(leads)!;
                    leads = leads[root.Length..];
                    // Windows' \run is its own drive's, and C:run is taken from the drive's root.
                    at = root.Length > 1 || !OperatingSystem.IsWindows() ? Path.TrimEndingDirectorySeparator(root) : Path.GetPathRoot(at)!;
                }
                foreach (string name in leads.Split(OperatingSystem.IsWindows() ? ['\\', '/'] : ['/'], StringSplitOptions.RemoveEmptyEntries).Reverse())
                {
                    names.Push(name);
                }
                leads = null;
            }
            if (!names.TryPop(out string? next))
            {
                return null;
            }
            if (next == ".")
            {
                continue;
            }
            if (next == "..")
            {
                at = Path.GetDirectoryName(at) ?? at;
                continue;
            }
            string there = Path.Join(at, next);
            if (AddressIn(there) is not null)
            {
                return AddressIn(names.Aggregate(there, Path.Join));
            }
            leads = names.Count == 0 ? TargetOf(there) : targets.GetOrAdd(there, TargetOf);
            at = leads is null ? there : at;
        }
    }

    /// <summary>A target as Windows takes it: one in the device namespace that names a share or a drive (<c>\\?\UNC\server</c>,
    /// <c>\??\C:\</c>) as that share or drive; any other as it is written.</summary>
    private static string Plain(string target)
    {
        if (!OperatingSystem.IsWindows() || target.Length < 4 || !(target.StartsWith(@"\\?\", StringComparison.Ordinal) || target.StartsWith(@"\??\", StringComparison.Ordinal)))
        {
            return target;
        }
        string rest = target[4..];
        return rest.StartsWith(@"UNC\", StringComparison.OrdinalIgnoreCase) ? @"\\" + rest[4..] : rest is [_, ':', ..] ? rest : target;
    }

    /// <summary>The address and the computer a path is on where that is another's, by its text alone
    /// (<see cref="FoundPaths.WhyNotAsked"/>); null for a path of this machine's, one in a folder the IDE works in already
    /// (<see cref="FoundPaths.Reach"/>) among them.</summary>
    private static (string Address, string Computer)? AddressIn(string path)
    {
        if (FoundPaths.Askable(path) || FoundPaths.WhyNotAsked(path) is FoundPathRefusal.Malformed)
        {
            return null;
        }
        string[] names = path.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries);
        if (OperatingSystem.IsWindows() && path is ['\\' or '/', '\\' or '/', ..])
        {
            return (Shown(@"\\" + string.Join('\\', names.Take(2))), names.FirstOrDefault() ?? path);
        }
        // Under an automount root (/net, a test's stand-in), whose folders are the hosts.
        int root = FoundPaths.StandInShare is { } standIn && PathNames.Within(path, standIn) ? standIn.Split(['\\', '/'], StringSplitOptions.RemoveEmptyEntries).Length : 1;
        string host = names.ElementAtOrDefault(root) ?? names[^1];
        return (Shown((path[0] == '/' ? "/" : string.Empty) + string.Join(Path.DirectorySeparatorChar, names.Take(root + 1))), host);
    }

    /// <summary>An address a stranger's link names, fit for a sentence: on one line, nothing in it unseen, and cut where it
    /// is long.</summary>
    private static string Shown(string address) =>
        TextCuts.To(string.Concat(address.Select(c => char.IsControl(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format ? '\uFFFD' : c)), LongestAddress);
}
