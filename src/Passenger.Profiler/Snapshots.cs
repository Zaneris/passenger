namespace Passenger.Profiler;

/// <summary>A snapshot kept on disk: its file, named for its program and when it ran, and its size.</summary>
public sealed record SnapshotFile(string Path, string Name, DateTime Written, long Bytes);

/// <summary>A folder of snapshots: the newest first, and only the newest <see cref="Kept"/> runs, nor more than
/// <see cref="KeptBytes"/> of them together, kept. Past either, the oldest go first, those the person named after the rest;
/// the newest stays whatever its size.</summary>
public static class Snapshots
{
    public const int Kept = 10;

    /// <summary>The ending of a trace .NET's own runtime wrote, and of the recording of a program on .NET Framework, which
    /// writes none (<see cref="HeldTraceWords"/>).</summary>
    public const string TraceExtension = ".nettrace";

    public const string HeldExtension = ".heldtrace";

    /// <summary>Whether a file is a snapshot, by its name.</summary>
    public static bool Is(string path) => IsHeld(path) || path.EndsWith(TraceExtension, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether it is the recording of a program on .NET Framework.</summary>
    public static bool IsHeld(string path) => path.EndsWith(HeldExtension, StringComparison.OrdinalIgnoreCase);

    public const long KeptBytes = 2L * 1024 * 1024 * 1024;

    /// <summary>The folder's snapshots, the newest first; none when it is not there or cannot be read.</summary>
    public static IReadOnlyList<SnapshotFile> List(string folder)
    {
        try
        {
            DirectoryInfo found = new(folder);
            return !found.Exists ? [] : [.. found.EnumerateFiles().Where(f => Is(f.Name))
                .Select(f => new SnapshotFile(f.FullName, System.IO.Path.GetFileNameWithoutExtension(f.Name), f.LastWriteTimeUtc, f.Length))
                .OrderByDescending(f => f.Written)
                .ThenByDescending(f => f.Name, StringComparer.Ordinal)];
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Removes the oldest snapshots past the cap, and says which went. One another program holds open (a viewer's,
    /// on Windows) stays until the next time.</summary>
    /// <param name="named">The names of the files the person gave a name of their own.</param>
    public static IReadOnlyList<SnapshotFile> Trim(string folder, IReadOnlySet<string> named)
    {
        List<SnapshotFile> removed = [];
        int kept = 0;
        long bytes = 0;
        bool full = false;
        IReadOnlyList<SnapshotFile> listed = List(folder);
        foreach (SnapshotFile file in listed.Take(1).Concat(listed.Skip(1).OrderByDescending(f => named.Contains(f.Name))))
        {
            full |= kept > 0 && (kept == Kept || bytes + file.Bytes > KeptBytes);
            if (!full)
            {
                kept++;
                bytes += file.Bytes;
                continue;
            }
            try
            {
                File.Delete(file.Path);
                removed.Add(file);
                // A game's frames, kept beside its trace, go with it.
                File.Delete(GameProfile.PathOf(file.Path));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
            }
        }
        return removed;
    }
}
