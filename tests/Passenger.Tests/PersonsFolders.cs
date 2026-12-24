namespace Passenger.Tests;

/// <summary>Folders of the person's own that no test run writes. What is under them is noted as the run begins and looked at again after
/// each test (<see cref="TestsLeaveNothingBehindAttribute"/>) and as the run ends, and a change fails the test it came in, or the run
/// after its last test, naming each file and folder added, changed or removed.</summary>
internal sealed class PersonsFolders(Func<IEnumerable<string>> folders, string what, string by, string mend)
{
    private static readonly PersonsFolders[] All = [PersonsGodot.Held, PersonsFormsApps.Held];

    public static void BeginAll() => Array.ForEach(All, each => each.Begin());

    /// <summary>Why the run fails where any of them changed since the last look; null where none did.</summary>
    public static string? AnyWritten(string when) => All.Select(each => each.Written(when)).ToArray().OfType<string>().FirstOrDefault();

    /// <summary>The most changes a failure names, the rest counted.</summary>
    private const int Named = 20;

    private readonly Lock gate = new();

    /// <summary>Each file and folder as the last look found it.</summary>
    private Dictionary<string, Entry> seen = [];

    /// <summary>Notes what is under the folders as the run begins.</summary>
    private void Begin()
    {
        Dictionary<string, Entry> now = Read() ?? [];
        lock (gate)
        {
            seen = now;
        }
    }

    /// <summary>Why the run fails where the folders changed since the last look (each change named, <paramref name="when"/>
    /// saying when it came); null where none did. What it found is the next look's start.</summary>
    private string? Written(string when)
    {
        if (Read() is not { } now)
        {
            return null;
        }
        List<string> changes;
        lock (gate)
        {
            HashSet<string> added = [.. now.Keys.Except(seen.Keys)];
            HashSet<string> removed = [.. seen.Keys.Except(now.Keys)];
            // A folder an entry came to or went from is named by that entry.
            HashSet<string> holding = [.. added.Concat(removed).Select(Path.GetDirectoryName).OfType<string>()];
            changes = [.. Whole(added, "added"),
                .. now.Where(e => seen.TryGetValue(e.Key, out Entry was) && was != e.Value && !(e.Value.Length < 0 && holding.Contains(e.Key)))
                    .Select(e => e.Key).Order(StringComparer.Ordinal).Select(path => now[path].Length < 0 ? $"wrote into {path}" : $"changed {path}"),
                .. Whole(removed, "removed")];
            seen = now;
        }
        if (changes.Count == 0)
        {
            return null;
        }
        string named = string.Join("; ", changes.Take(Named)) + (changes.Count > Named ? $"; and {changes.Count - Named} more" : string.Empty);
        return $"{what} were written {when} ({by}): {named}. {mend}";
    }

    /// <summary>Paths added or removed, a folder added or removed whole named alone with how much it held.</summary>
    private static IEnumerable<string> Whole(HashSet<string> paths, string verb) => paths
        .Where(path => Path.GetDirectoryName(path) is not { } parent || !paths.Contains(parent))
        .Order(StringComparer.Ordinal)
        .Select(path => paths.Count(p => p.StartsWith(path + Path.DirectorySeparatorChar, StringComparison.Ordinal)) is var under and > 0
            ? $"{verb} {path} and {under} under it" : $"{verb} {path}");

    /// <summary>Every file and folder under the folders, the folders themselves among them; null where one could not be read
    /// whole (a folder removed as it was read) three times running, which this look then passes over.</summary>
    private Dictionary<string, Entry>? Read()
    {
        for (int tries = 0; tries < 3; tries++)
        {
            try
            {
                Dictionary<string, Entry> found = new(StringComparer.Ordinal);
                foreach (DirectoryInfo folder in folders().Select(f => new DirectoryInfo(f)).Where(f => f.Exists))
                {
                    found[folder.FullName] = new(-1, folder.LastWriteTimeUtc);
                    foreach (FileSystemInfo entry in folder.EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 }))
                    {
                        found[entry.FullName] = new(entry is FileInfo file ? file.Length : -1, entry.LastWriteTimeUtc);
                    }
                }
                return found;
            }
            catch (Exception unread) when (unread is IOException or UnauthorizedAccessException)
            {
                // Read again: something wrote there as it was read, which the next look names.
            }
        }
        return null;
    }

    /// <summary>A file's length (-1 for a folder) and last write.</summary>
    private readonly record struct Entry(long Length, DateTime Written);
}
