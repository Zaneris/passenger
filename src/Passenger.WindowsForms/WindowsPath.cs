using System.Diagnostics;

namespace Passenger.WindowsForms;

/// <summary>A path as Windows reads its text, whichever system reads it: parted at a backslash or a slash, with a drive or without
/// one. Text in, text out: nothing here asks a disk. Each answers as Path's member of its name does on Windows, but that a
/// text is given back as it was written, its separators its own.</summary>
[DebuggerNonUserCode]
public static class WindowsPath
{
    public const char Separator = '\\';

    private const char Other = '/', DriveMark = ':';

    /// <summary>What Windows takes in no file's name, which an app takes out of a name it makes one of.</summary>
    public static readonly char[] InvalidInNames = [.. "\"<>|\0", .. Enumerable.Range(1, 31).Select(each => (char)each), .. ":*?\\/"];

    public static readonly char[] InvalidInPaths = ['|', '\0', .. Enumerable.Range(1, 31).Select(each => (char)each)];

    public static bool IsSeparator(char each) => each is Separator or Other;

    /// <summary>Whether the text begins with a drive: <c>C:</c>.</summary>
    public static bool HasDrive(ReadOnlySpan<char> path) => path.Length >= 2 && path[1] == DriveMark && char.IsAsciiLetter(path[0]);

    /// <summary>Whether the text reads otherwise here than on Windows: it names a drive or parts folders by a backslash.</summary>
    public static bool IsWritten(ReadOnlySpan<char> path) => HasDrive(path) || path.Contains(Separator);

    /// <summary>How much of the text is its root: <c>C:\</c>, <c>C:</c>, <c>\</c>, <c>/</c>, <c>\\server\share</c>, or a device's,
    /// <c>\\?\C:\</c>; 0 for none.</summary>
    public static int RootOf(ReadOnlySpan<char> path)
    {
        if (HasDrive(path))
        {
            return path.Length > 2 && IsSeparator(path[2]) ? 3 : 2;
        }
        if (path.Length == 0 || !IsSeparator(path[0]))
        {
            return 0;
        }
        // Two slashes are this system's own root.
        if (path.Length < 2 || path[0] != Separator || path[1] != Separator)
        {
            return 1;
        }
        const int Device = 4, DeviceServer = 8;
        bool isDevice = path.Length >= Device && path[2] is '.' or '?' && IsSeparator(path[3]);
        if (isDevice && !(path.Length >= DeviceServer && path[Device..].StartsWith("UNC", StringComparison.Ordinal) && IsSeparator(path[DeviceServer - 1])))
        {
            int name = Past(path, Device, separators: 1);
            return name > Device && name < path.Length ? name + 1 : name;
        }
        return Past(path, isDevice ? DeviceServer : 2, separators: 2);

        // Where the last of so many separators is, or the text's end.
        static int Past(ReadOnlySpan<char> path, int at, int separators)
        {
            while (at < path.Length && (!IsSeparator(path[at]) || --separators > 0))
            {
                at++;
            }
            return at;
        }
    }

    public static bool IsPathRooted(ReadOnlySpan<char> path) => HasDrive(path) || path.Length > 0 && IsSeparator(path[0]);

    public static string? GetPathRoot(string? path) => string.IsNullOrEmpty(path) ? null : path[..RootOf(path)];

    /// <summary>Where the last part of the text begins, after its last separator and its root.</summary>
    private static int LastPart(ReadOnlySpan<char> path) => Math.Max(path.LastIndexOfAny(Separator, Other) + 1, RootOf(path));

    /// <summary>Where the last dot after every separator is; -1 for none.</summary>
    private static int Dot(ReadOnlySpan<char> path) => path.LastIndexOf('.') is var dot && dot > path.LastIndexOfAny(Separator, Other) ? dot : -1;

    public static ReadOnlySpan<char> GetFileName(ReadOnlySpan<char> path) => path[LastPart(path)..];

    public static ReadOnlySpan<char> GetFileNameWithoutExtension(ReadOnlySpan<char> path)
    {
        ReadOnlySpan<char> name = GetFileName(path);
        int dot = name.LastIndexOf('.');
        return dot < 0 ? name : name[..dot];
    }

    public static ReadOnlySpan<char> GetExtension(ReadOnlySpan<char> path)
    {
        int dot = Dot(path);
        return dot < 0 || dot == path.Length - 1 ? [] : path[dot..];
    }

    public static string? ChangeExtension(string? path, string? extension)
    {
        if (string.IsNullOrEmpty(path))
        {
            return path;
        }
        int dot = Dot(path);
        string kept = dot < 0 ? path : path[..dot];
        return extension is null ? kept : extension.StartsWith('.') ? kept + extension : $"{kept}.{extension}";
    }

    /// <summary>The folder the text names its last part in; null for a root or nothing, empty for a name alone.</summary>
    public static string? GetDirectoryName(string? path)
    {
        if (string.IsNullOrEmpty(path) || RootOf(path) is var root && path.Length <= root)
        {
            return null;
        }
        int end = Math.Max(LastPart(path), root);
        while (end > root && IsSeparator(path[end - 1]))
        {
            end--;
        }
        return path[..end];
    }

    /// <summary>Parts put one after another, one with a root of its own in place of those before it where
    /// <paramref name="takesRoots"/>, as Combine does and Join does not; by the separator the text before is written with.</summary>
    public static string Joined(IEnumerable<string?> parts, bool takesRoots)
    {
        string joined = string.Empty;
        foreach (string? part in parts)
        {
            if (string.IsNullOrEmpty(part))
            {
                continue;
            }
            joined = joined.Length == 0 || takesRoots && IsPathRooted(part) ? part
                : IsSeparator(joined[^1]) || !takesRoots && IsSeparator(part[0]) ? joined + part
                : joined + (IsWritten(joined) ? Separator : Other) + part;
        }
        return joined;
    }

    /// <summary>A path from a drive's root, by one on a drive that it is given from: from that drive's root where it has no drive, and from the folder where it names the same one.</summary>
    public static string From(string path, string folder) => RootOf(path) switch
    {
        3 => path,
        2 => char.ToUpperInvariant(path[0]) == char.ToUpperInvariant(folder[0]) ? Joined([folder, path[2..]], takesRoots: false) : path[..2] + Separator + path[2..],
        1 => folder[..2] + path,
        _ => Joined([folder, path], takesRoots: false),
    };

    /// <summary>How a whole path is reached from a folder's, folders being the same in any letter case; the path itself where it has another root.</summary>
    public static string Relative(string folder, string path)
    {
        (int root, int other) = (RootOf(folder), RootOf(path));
        if (!folder.AsSpan(0, root).TrimEnd([Separator, Other]).Equals(path.AsSpan(0, other).TrimEnd([Separator, Other]), StringComparison.OrdinalIgnoreCase))
        {
            return path;
        }
        (string[] from, string[] to) = (Parts(folder, root), Parts(path, other));
        int shared = from.Zip(to).TakeWhile(each => each.First.Equals(each.Second, StringComparison.OrdinalIgnoreCase)).Count();
        string[] steps = [.. Enumerable.Repeat("..", from.Length - shared), .. to[shared..]];
        return steps.Length == 0 ? "." : string.Join(Separator, steps) + (to.Length > shared && IsSeparator(path[^1]) ? Separator : string.Empty);

        static string[] Parts(string path, int root) => path[root..].Split([Separator, Other], StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>A path from a drive's root with each <c>.</c> and <c>..</c> taken as said, never above its root: <c>C:\Data\a</c>.
    /// One from a root with no drive is on <c>C:</c>.</summary>
    public static string FromRoot(string path)
    {
        char drive = HasDrive(path) ? char.ToUpperInvariant(path[0]) : 'C';
        List<string> kept = [];
        foreach (string part in path[RootOf(path)..].Split([Separator, Other], StringSplitOptions.RemoveEmptyEntries))
        {
            if (part == "..")
            {
                kept.RemoveRange(Math.Max(0, kept.Count - 1), Math.Min(1, kept.Count));
            }
            else if (part != ".")
            {
                kept.Add(part);
            }
        }
        return $"{drive}{DriveMark}{Separator}{string.Join(Separator, kept)}{(kept.Count > 0 && IsSeparator(path[^1]) ? Separator : string.Empty)}";
    }
}
