using Passenger.App.Editors;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>An index's readings of one project's files (a Godot project's scenes, a Unity project's assets) made one at a
/// time: a reading asked for while another is under way waits it out, so none reads the files while another is still
/// putting them in; with what each reading takes up of the files that changed since the last. Asked on the UI thread.</summary>
internal sealed class ReadInTurn
{
    private Task? reading;

    /// <summary>A reading made once those under way have ended, its answer.</summary>
    public async Task<T> RunAsync<T>(Func<Task<T>> read)
    {
        while (reading is { IsCompleted: false } under)
        {
            await under;
        }
        TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        reading = done.Task;
        try
        {
            return await read();
        }
        finally
        {
            done.SetResult();
        }
    }

    /// <summary>The files of a folder walked since a project was walked, which <paramref name="reads"/> takes, put into its
    /// <paramref name="paths"/> and read again (<paramref name="dirty"/>), off the window's thread.</summary>
    public static async Task CameAsync(List<string> come, Func<string, bool> reads, HashSet<string> paths, HashSet<string> dirty)
    {
        if (come.Count == 0)
        {
            return;
        }
        List<string> folders = [.. come];
        come.Clear();
        foreach (string file in await BackgroundWork.Run(() => folders.Where(Directory.Exists).SelectMany(f => FolderWalk.Files(f, built: true)).Where(reads).ToList()))
        {
            paths.Add(file);
            dirty.Add(file);
        }
    }

    /// <summary>The files of a project to read again: every one the first time (<paramref name="primed"/> false; those read
    /// before that are no longer there put into <paramref name="gone"/>), then those written, come or gone, and those whose
    /// open text is not the one last read (opened, typed in, or closed since), never a walk of every file.</summary>
    public static List<(string Path, TextSnapshot? Open)> Unread(HashSet<string> paths, bool primed, IEnumerable<string> known, HashSet<string> gone,
        HashSet<string> dirty, IEnumerable<string> fromOpen, Func<string, TextSnapshot?> readFrom, OpenTexts texts)
    {
        if (!primed)
        {
            gone.UnionWith([.. known.Where(p => !paths.Contains(p))]);
            return [.. paths.Select(path => (path, texts.Open(path)))];
        }
        List<(string Path, TextSnapshot? Open)> unread = [];
        HashSet<string> taken = new(PathNames.Comparer);
        foreach (string path in dirty.Where(p => paths.Contains(p) && taken.Add(p)))
        {
            unread.Add((path, texts.Open(path)));
        }
        foreach (string path in texts.Paths.Concat(fromOpen))
        {
            TextSnapshot? open = texts.Open(path);
            if (paths.Contains(path) && !ReferenceEquals(readFrom(path), open) && taken.Add(path))
            {
                unread.Add((path, open));
            }
        }
        return unread;
    }

    /// <summary>A folder of a project come or gone (<paramref name="path"/>): the files known under it gone, and one come walked
    /// for its own as the project is next read; whether the path was such a folder.</summary>
    public static bool FolderCameOrWent(string path, HashSet<string> known, HashSet<string> gone, List<string> come)
    {
        bool there = Directory.Exists(path);
        if (!there && !known.Any(k => PathNames.IsUnder(k, path)))
        {
            return false;
        }
        foreach (string under in known.Where(k => PathNames.IsUnder(k, path)).ToList())
        {
            known.Remove(under);
            gone.Add(under);
        }
        if (there)
        {
            come.Add(path);
        }
        return true;
    }
}
