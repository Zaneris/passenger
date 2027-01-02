using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Enumeration;
using System.Runtime.InteropServices;

namespace Passenger.WindowsForms;

/// <summary>The names in folders, for one written in another letter case than it has. A folder that takes any letter case has found it
/// by then, so it is not read. On Linux any other is read once, and what changes in it is told (<see cref="FolderWatches"/>). Where
/// that isn't to be had, its names are kept while the folder says it was last changed when it did, and that was well before it was
/// read, as a change soon after another may be said alike; one that changed just now is looked through for the one name.</summary>
[DebuggerNonUserCode]
public sealed partial class FolderNames
{
    /// <summary>Longer than the coarsest of the clocks file systems keep a change by.</summary>
    private static readonly TimeSpan Settled = TimeSpan.FromSeconds(3);

    /// <summary>The most folders kept: an app looks in few, and one that walks a disk must not keep it all.</summary>
    private const int Most = 64;

    private sealed record Kept(DateTime Changed, AlikeNames Names);

    private readonly ConcurrentDictionary<string, Kept> folders = new(StringComparer.Ordinal);

    /// <summary>Made at the first name not found as it is written, which most apps never have.</summary>
    private readonly Lazy<FolderWatches?> watches;

    public FolderNames() => watches = new Lazy<FolderWatches?>(() => OperatingSystem.IsLinux() ? new FolderWatches(Read) : null);

    /// <summary>How many times a folder was read.</summary>
    public int Reads { get; private set; }

    /// <summary>The name in <paramref name="folder"/> that is <paramref name="name"/> but for its letters' case, of several the first by
    /// ordinal; null for none, or for a folder that can't be read.</summary>
    public string? Alike(string folder, string name)
    {
        if (TakesAnyCase(folder))
        {
            return null;
        }
        // Relative to the folder worked in, which may be another the next time.
        string whole = Path.GetFullPath(folder);
        try
        {
            if (watches.Value?.TryAlike(whole, name, out string? told) == true)
            {
                return told;
            }
            DateTime changed = Directory.GetLastWriteTimeUtc(whole);
            if (folders.TryGetValue(whole, out Kept? kept) && kept.Changed == changed)
            {
                return kept.Names.Alike(name);
            }
            folders.TryRemove(whole, out _);
            if (DateTime.UtcNow - changed <= Settled)
            {
                return First(whole, name);
            }
            kept = new Kept(changed, Read(whole));
            if (Directory.GetLastWriteTimeUtc(whole) == changed)
            {
                if (folders.Count >= Most)
                {
                    folders.Clear();
                }
                folders[whole] = kept;
            }
            return kept.Names.Alike(name);
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private AlikeNames Read(string folder)
    {
        Reads++;
        AlikeNames names = new();
        foreach (string name in new FileSystemEnumerable<string>(folder, (ref FileSystemEntry entry) => entry.FileName.ToString(), Everything))
        {
            names.Add(name);
        }
        return names;
    }

    /// <summary>What <see cref="Read"/> would answer for one name, making nothing of the others.</summary>
    private string? First(string folder, string name)
    {
        Reads++;
        FileSystemEnumerable<string> alike = new(folder, (ref FileSystemEntry entry) => entry.FileName.ToString(), Everything)
        {
            ShouldIncludePredicate = (ref FileSystemEntry entry) => entry.FileName.Equals(name, StringComparison.OrdinalIgnoreCase),
        };
        return alike.Min(StringComparer.Ordinal);
    }

    /// <summary>Hidden files too, which .NET's own default passes over; a folder that can't be read is said.</summary>
    private static readonly EnumerationOptions Everything = new() { AttributesToSkip = 0, IgnoreInaccessible = false };

    /// <summary>Whether the folder's volume finds a name in any letter case, as Windows' does, and a Mac's unless it was made otherwise.</summary>
    private static bool TakesAnyCase(string folder)
    {
        const int CaseSensitive = 11;
        return OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() && PathConf(folder, CaseSensitive) == 0;
    }

    [LibraryImport("libc", EntryPoint = "pathconf", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint PathConf(string path, int name);
}
