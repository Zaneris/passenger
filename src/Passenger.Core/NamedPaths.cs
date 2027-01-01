using System.Collections.Concurrent;

namespace Passenger.Core;

/// <summary>The paths that a workspace's own files name: a solution's projects and items, a filter's, a shared project's files. One
/// on this machine is asked of the disk as any, and so is one on the computer that the file naming it is on itself, which is
/// reached already. One on any other computer (<see cref="FoundPaths"/>) stands as it is written, and is said to be elsewhere, not
/// to be missing, until <see cref="Look"/> has asked for it: only where the file naming it is trusted, and off the window's
/// thread, as its computer may be away. Each is asked about with the path it is named by (<c>by</c>), a file or its folder. Any
/// thread.</summary>
public static class NamedPaths
{
    /// <summary>Those on other computers asked about so far, by their paths as written, made whole, and what names them.</summary>
    private static readonly ConcurrentDictionary<(string Path, string By), Place> elsewhere = new();

    /// <summary>A path as its disk names it, once it has been looked for, and whether a file is there.</summary>
    private sealed record Place(string? Canonical, bool IsFile)
    {
        public static Place Unasked { get; } = new(null, false);
    }

    /// <summary>The path as the disk names it, or as written, made whole, where it is not asked of the disk.</summary>
    public static string Canonical(string path, string by) => MayAsk(path, by) ? PathNames.Canonical(path) : Told(path, by)?.Canonical ?? Whole(path);

    /// <summary>Whether a file is there, as far as is known: no for one that was not looked for yet.</summary>
    public static bool IsFile(string path, string by) => MayAsk(path, by) ? File.Exists(path) : Told(path, by)?.IsFile == true;

    /// <summary>Whether a path is on another computer and was not looked for, so whether anything is there is not known.</summary>
    public static bool IsElsewhere(string path, string by) => !MayAsk(path, by) && IsOnAnother(path) && Told(path, by) is not { Canonical: not null };

    /// <summary>Whether a path is one of those on another computer asked about before and not looked for, for what is given the
    /// path alone, as a project's: nothing reads it then.</summary>
    public static bool IsUnasked(string path) => IsOnAnother(path) && !FoundPaths.Askable(path) && Whole(path) is var whole
        && elsewhere.Where(known => known.Key.Path == whole).ToList() is { Count: > 0 } named && !named.Exists(known => known.Value.Canonical is not null && WorkspaceTrust.Trusts(known.Key.By));

    /// <summary>Whether a path may be asked of the disk at once: one on this machine, in a folder the IDE works in, or on the
    /// computer <paramref name="by"/> is on, unless that is known by its name alone. Never a device's.</summary>
    public static bool MayAsk(string path, string by) =>
        FoundPaths.Askable(path) || FoundPaths.ComputerOf(path) is { } computer && string.Equals(computer, FoundPaths.ComputerOf(by), StringComparison.OrdinalIgnoreCase) && !IsUnasked(by);

    /// <summary>Looks for each path on another computer that was asked about, where what names it is trusted: whether any is found
    /// otherwise than was known, so what names them is to be read again. It reaches those computers: never on the window's thread.</summary>
    public static bool Look()
    {
        bool moved = false;
        foreach (((string path, string by), Place known) in elsewhere)
        {
            if (!WorkspaceTrust.Trusts(by))
            {
                continue;
            }
            string canonical = PathNames.Canonical(path);
            Place found = new(canonical, File.Exists(canonical));
            if (found != known)
            {
                moved = true;
                elsewhere[(path, by)] = found;
                // Asked about by the name it was given from then on.
                elsewhere[(canonical, by)] = found;
            }
        }
        return moved;
    }

    private static Place? Told(string path, string by)
    {
        if (!IsOnAnother(path))
        {
            return null;
        }
        (string, string) named = (Whole(path), by);
        if (WorkspaceTrust.Trusts(by))
        {
            return elsewhere.GetOrAdd(named, Place.Unasked);
        }
        // What was known of it as its folder was trusted is known no longer, and looked for again once it is.
        elsewhere[named] = Place.Unasked;
        return null;
    }

    private static bool IsOnAnother(string path) => FoundPaths.WhyNotAsked(path) is FoundPathRefusal.Share or FoundPathRefusal.Automounted;

    private static string Whole(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (Exception unread) when (unread is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return path;
        }
    }
}
