using System.Globalization;
using Passenger.Core;

namespace Passenger.App.Editors;

/// <summary>A folder a command made whole, kept for its Undo as each file's length and last write time, never its bytes:
/// Undo moves it aside under the state's folder once it is as made, and Redo moves it back from there. What a build or a
/// restore writes (bin, obj) is no part of what Undo checks, but goes with the folder. <see cref="Stamps"/>, <see cref="Unlike"/>
/// and <see cref="Sweep"/> read the disk at length, so they run off the window's thread, as <see cref="MoveAsync"/> does a
/// move that is no rename on one volume.</summary>
public static class MadeFolders
{
    /// <summary>The id the window's work of carrying a folder to another volume is told under, which leaves Undo and Redo
    /// free to queue behind it.</summary>
    public const string Carrying = "edit.carryFolder";

    private const string Undone = "undone";

    private static readonly HashSet<string> Swept = new(PathNames.Comparer);

    private static (Task Until, TaskCompletionSource Reached)? holdNext;

    /// <summary>Each file under a folder by its path from there, with its length and last write time, but what builds
    /// write and the system's own files; a file alone by an empty path.</summary>
    public static Dictionary<string, (long Length, DateTime Written)> Stamps(string folder)
    {
        Dictionary<string, (long Length, DateTime Written)> stamps = new(PathNames.Comparer);
        if (!Directory.Exists(folder))
        {
            if (new FileInfo(folder) is { Exists: true } file)
            {
                stamps[string.Empty] = (file.Length, file.LastWriteTimeUtc);
            }
            return stamps;
        }
        string root = PathNames.Canonical(folder);
        foreach ((_, IReadOnlyList<string> files) in PathNames.FilesUnder(root, OutsideBuilds))
        {
            foreach (string file in files)
            {
                FileInfo info = new(file);
                if (info.Exists)
                {
                    stamps[Path.GetRelativePath(root, file)] = (info.Length, info.LastWriteTimeUtc);
                }
            }
        }
        return stamps;
    }

    /// <summary>Why a folder (or a file) is no longer as it was stamped, naming the first file changed, gone or made in it
    /// since; null when it is.</summary>
    public static Words? Unlike(string folder, IReadOnlyDictionary<string, (long Length, DateTime Written)> made)
    {
        string name = Path.GetFileName(folder);
        if (!Directory.Exists(folder) && !File.Exists(folder))
        {
            return EditorWords.NoLongerThere(name);
        }
        Dictionary<string, (long Length, DateTime Written)> now = Stamps(folder);
        foreach ((string file, (long Length, DateTime Written) stamp) in made)
        {
            if (!now.TryGetValue(file, out (long Length, DateTime Written) found))
            {
                return EditorWords.NoLongerThere(Path.Join(name, file));
            }
            if (found != stamp)
            {
                return EditorWords.ChangedSince(Path.Join(name, file));
            }
        }
        return now.Keys.FirstOrDefault(f => !made.ContainsKey(f)) is { } added ? EditorWords.MadeSince(Path.Join(name, added)) : null;
    }

    /// <summary>Where a folder Undo takes away is set aside: a place of its own under the state's folder, named for this
    /// process so what one that ended left can be told from what a running one keeps.</summary>
    public static string Aside(string state, string folder) =>
        Path.Combine(state, Undone, Environment.ProcessId.ToString(CultureInfo.InvariantCulture), Guid.NewGuid().ToString("N"), Path.GetFileName(folder));

    /// <summary>Moves a folder aside, or back: renamed at once on one volume, else carried whole off the window's thread,
    /// links as links and what builds wrote too (<see cref="FolderMoves.Carry"/>), under the work <paramref name="carrying"/>
    /// begins until it ends, whose Stop puts it back. A move refused leaves the folder where it was and throws, one stopped
    /// an OperationCanceledException.</summary>
    public static async Task MoveAsync(string from, string to, Func<Working?> carrying)
    {
        if (FolderMoves.Renamed(from, to))
        {
            return;
        }
        await ApartAsync(carrying, stop => FolderMoves.Carry(from, to, stop));
    }

    /// <summary>Copies a file, or a folder with all it holds, off the window's thread, under the work <paramref name="copying"/> begins until it
    /// ends. A copy refused or stopped (an OperationCanceledException) leaves what it made by then, for the caller to take away.</summary>
    public static Task CopyAsync(string from, string to, Func<Working?> copying) => ApartAsync(copying, stop =>
    {
        if (Directory.Exists(from))
        {
            CopyFolder(from, to, stop);
        }
        else
        {
            HeldFiles.Copy(from, to);
        }
        stop.ThrowIfCancellationRequested();
    });

    /// <summary>A folder's copy, a link inside it copied as the link it is rather than followed (it may loop); <paramref name="stop"/>
    /// heard before each entry.</summary>
    private static void CopyFolder(string from, string to, CancellationToken stop)
    {
        Directory.CreateDirectory(to);
        foreach (FileSystemInfo entry in new DirectoryInfo(from).EnumerateFileSystemInfos())
        {
            stop.ThrowIfCancellationRequested();
            string target = Path.Combine(to, entry.Name);
            if (entry.LinkTarget is { } link)
            {
                if (entry is DirectoryInfo)
                {
                    Directory.CreateSymbolicLink(target, link);
                }
                else
                {
                    File.CreateSymbolicLink(target, link);
                }
            }
            else if (entry is DirectoryInfo)
            {
                CopyFolder(entry.FullName, target, stop);
            }
            else
            {
                HeldFiles.Copy(entry.FullName, target);
            }
        }
    }

    private static async Task ApartAsync(Func<Working?> begins, Action<CancellationToken> run)
    {
        using Working? held = begins();
        CancellationToken stop = held?.Stopping ?? CancellationToken.None;
        (Task Until, TaskCompletionSource Reached)? hold = holdNext;
        holdNext = null;
        await BackgroundWork.Run(async () =>
        {
            if (hold is { } waiting)
            {
                waiting.Reached.TrySetResult();
                await waiting.Until;
            }
            run(stop);
        });
    }

    /// <summary>The next carry from one volume to another (<see cref="MoveAsync"/>), or copy (<see cref="CopyAsync"/>), waits until <paramref name="until"/> has
    /// ended before it copies, as a large folder keeps it, for a test of what goes on meanwhile: done once it is waiting.</summary>
    public static Task HoldNextCarry(Task until)
    {
        TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        holdNext = (until, reached);
        return reached.Task;
    }

    /// <summary>Lets go of a folder set aside, with the place made for it, off the window's thread.</summary>
    public static void Forget(string aside) =>
        IdeErrors.Observe(BackgroundWork.Run(() => Delete(Path.GetDirectoryName(aside)!)));

    /// <summary>What processes no longer running set aside under a state's folder (one ended before its Undo history let
    /// go), deleted once a process: the first time it keeps a folder there.</summary>
    public static void Sweep(string state)
    {
        lock (Swept)
        {
            if (!Swept.Add(state))
            {
                return;
            }
        }
        string undone = Path.Combine(state, Undone);
        if (!Directory.Exists(undone))
        {
            return;
        }
        foreach (string kept in Directory.EnumerateDirectories(undone))
        {
            if (int.TryParse(Path.GetFileName(kept), NumberStyles.None, CultureInfo.InvariantCulture, out int process) && process != Environment.ProcessId && !DotnetProcesses.Runs(process))
            {
                Delete(kept);
            }
        }
    }

    private static bool OutsideBuilds(string folder) => Path.GetFileName(folder) is not ("bin" or "obj");

    private static void Delete(string folder)
    {
        try
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Under the state's folder alone, where a later process's sweep takes it.
            IdeLog.Write(IdeLog.Ide, $"A folder set aside for Redo could not be deleted, {folder}: {error.Message}");
        }
    }

}
