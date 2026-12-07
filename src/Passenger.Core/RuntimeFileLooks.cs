namespace Passenger.Core;

/// <summary>Which of the processes the system lists have their runtime's files (<see cref="RuntimeFiles"/>), looked at again
/// and again (each second, by <see cref="Lifeline"/>): a process is asked its start and the temporary folder of its own it
/// may keep them in at the first look that lists it, and its files at that look and the next few, while its runtime,
/// starting, may not have made them yet, then no more until it goes, so a look costs the listing alone, however many
/// processes the machine runs, but a question of the image of each that may run a lineage's program yet: one whose
/// environment showed the lineage, or was not read (a wrapper's that macOS withholds, one partway through an exec), is
/// asked all of that again once it runs another program, as a wrapper execs one. Not thread-safe: its caller holds a lock.</summary>
internal sealed class RuntimeFileLooks(Func<int, long?> startOf, Func<int, long?> imageOf, Func<int, long, string, string?, bool> holdsFiles,
    Func<int, (long Image, string? Folder)?> ownFolder)
{
    /// <summary>How many looks a process is asked for its files at, from the first that lists it, until it has them.</summary>
    internal const int Asked = 10;

    private readonly Dictionary<int, Known> known = [];
    private long look;

    /// <summary>A process as last looked at: its start, the image followed (null for one of no lineage, or whose image cannot
    /// be told), the temporary folder of its own (null for none), whether its environment was read, how many looks asked for
    /// its files, whether it has them, and the last look that listed it.</summary>
    private readonly record struct Known(long Started, long? Image, string? Folder, bool Read, int Asked, bool Files, long Listed);

    /// <summary>Looks at the processes <paramref name="listed"/> (as the system lists them now; any id 0 or below passed
    /// over), adding each with its runtime's files, in <paramref name="temporary"/> or a folder of its own, by its id and
    /// start, to <paramref name="found"/>; those no longer listed are forgotten.</summary>
    public void Look(ReadOnlySpan<int> listed, string temporary, List<(int Id, long Started)> found)
    {
        look++;
        foreach (int id in listed)
        {
            if (id <= 0)
            {
                continue;
            }
            if (!known.TryGetValue(id, out Known process))
            {
                if (startOf(id) is not long started)
                {
                    continue;
                }
                process = Read(id, started, 0);
            }
            else if (!process.Files && process.Image is long image && imageOf(id) is long now && now != image)
            {
                // Another program runs in it now, as a wrapper execs one: asked all again as that program.
                process = Read(id, process.Started, 0);
            }
            else if (!process.Files && !process.Read && process.Asked < Asked)
            {
                process = Read(id, process.Started, process.Asked);
            }
            if (!process.Files && process.Asked < Asked)
            {
                process = process with { Asked = process.Asked + 1, Files = holdsFiles(id, process.Started, temporary, process.Folder) };
            }
            known[id] = process with { Listed = look };
            if (process.Files)
            {
                found.Add((id, process.Started));
            }
        }
        foreach ((int id, Known process) in known)
        {
            if (process.Listed != look)
            {
                // A dictionary's enumeration survives a removal (since .NET Core 3.0).
                known.Remove(id);
            }
        }
    }

    /// <summary>A process as the program it runs now shows it, asked <paramref name="asked"/> times for its files: its image
    /// followed where it is of a lineage, or where its environment was not read, as the image before that read, so an exec
    /// under way meanwhile is seen once it ends.</summary>
    private Known Read(int id, long started, int asked)
    {
        long? image = imageOf(id);
        return ownFolder(id) is { } read
            ? new Known(started, read.Folder is null ? null : read.Image, read.Folder, true, asked, false, 0)
            : new Known(started, image, null, false, asked, false, 0);
    }
}
