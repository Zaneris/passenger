using System.Globalization;

namespace Passenger.Core;

/// <summary>What a .NET program's runtime makes in its temporary folder on macOS and Linux and takes away only as it ends of
/// itself: its diagnostic port's socket and its debugger's two pipes, each named for its id and its start
/// (<c>dotnet-diagnostic-ID-START-socket</c>, <c>clr-debug-pipe-ID-START-in</c> and <c>-out</c>). One killed, or ended by its
/// debugger, leaves them, and the folder, which every diagnostics client lists, fills. Taken while the program runs, by its
/// id, as the image it runs then (<see cref="Image"/>) names them, read again once it runs another (<see cref="Outdated"/>),
/// as a wrapper execs the program, and removed once it has gone by those names alone, never by a pattern, which would take
/// another program's.</summary>
public sealed record RuntimeFiles(int Id, long Started, long Image, IReadOnlyList<string> Paths)
{
    /// <summary>The files of process <paramref name="id"/>'s runtime, in the temporary folder the environment of the image it
    /// runs now names, else <paramref name="temporary"/>, the one its starter gave it, where that environment cannot be read:
    /// null on Windows, whose pipes go with their process, for one gone, and for one unreadable given none.</summary>
    public static RuntimeFiles? Of(int id, string? temporary = null)
    {
        if (StartOf(id) is not long started)
        {
            return null;
        }
        (long Image, string Folder)? named = DotnetProcesses.TemporaryFolderOf(id);
        if (named is null && temporary is null)
        {
            return null;
        }
        (long image, string folder) = named ?? (DotnetProcesses.ImageOf(id) ?? 0, temporary!);
        string Named(string prefix, string suffix) => Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"{prefix}-{id}-{started}-{suffix}"));
        return new RuntimeFiles(id, started, image, [Named("dotnet-diagnostic", "socket"), Named("clr-debug-pipe", "in"), Named("clr-debug-pipe", "out")]);
    }

    /// <summary>The start a process's runtime names its files for, by which one of its id that ran before is told from it:
    /// null for one gone, a zombie or unreadable, and on Windows.</summary>
    public static long? StartOf(int id) => DotnetProcesses.StartKey(id);

    /// <summary>Whether its process runs another image than the one that named them, having exec'd since: its files are then
    /// those the image it runs now names (<see cref="Of"/>). Asked of each process followed at every look, making nothing.</summary>
    public bool Outdated => DotnetProcesses.ImageOf(Id) is long now && now != Image;

    /// <summary>How often <see cref="RemoveOnceGoneAsync"/> looks again whether a process has gone.</summary>
    private static readonly TimeSpan LookEvery = TimeSpan.FromMilliseconds(5);

    /// <summary>The diagnostic port's socket, where its runtime makes it (<see cref="DiagnosticPorts"/>).</summary>
    public string Socket => Paths[0];

    /// <summary>Removes each of <paramref name="left"/> as soon as its process has gone, for <paramref name="within"/> at
    /// most: those of a process still running then are kept.</summary>
    public static async Task RemoveOnceGoneAsync(IReadOnlyList<RuntimeFiles> left, TimeSpan within)
    {
        List<RuntimeFiles> waiting = [.. left];
        Deadline until = Deadline.In(within);
        while (true)
        {
            waiting.RemoveAll(files => files.Remove());
            if (waiting.Count == 0 || until.Passed)
            {
                return;
            }
            await Task.Delay(LookEvery).ConfigureAwait(false);
        }
    }

    /// <summary>Removes those still there once their process has gone: whether it has (its id and start no longer one
    /// running process's), so they are taken now; false while it runs, nothing taken.</summary>
    public bool Remove()
    {
        if (DotnetProcesses.StartKey(Id) == Started && DotnetProcesses.Runs(Id))
        {
            return false;
        }
        foreach (string path in Paths)
        {
            try
            {
                if (File.Exists(path) || new FileInfo(path).LinkTarget is not null)
                {
                    File.Delete(path);
                }
            }
            catch (Exception refused) when (refused is IOException or UnauthorizedAccessException)
            {
                // Another's, or gone meanwhile: nothing of this process's to take.
            }
        }
        return true;
    }
}
