using Passenger.App.Editors;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>An index's readings of one project's files (a Godot project's scenes, a Unity project's assets) made one at a
/// time: a reading asked for while another is under way waits it out, so none reads the files while another is still
/// putting them in; with what each reading takes up of the files that changed since the last. Asked on the UI thread.</summary>
public sealed class ReadInTurn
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

    /// <summary>For a test: the next reading held once its files are parsed, until let go, as the rest of a large project's
    /// parse holds it.</summary>
    public CheckHold HoldNextParse() => parsing = new CheckHold();

    private CheckHold? parsing;

    /// <summary>For a test: the next walk of the project held once it has ended, before its files are the project's.</summary>
    public CheckHold HoldNextWalk() => walked = new CheckHold();

    private CheckHold? walked;

    /// <summary>A walk's files, once it has ended.</summary>
    public async Task<HashSet<string>> WalkedAsync(Task<HashSet<string>> walking)
    {
        HashSet<string> files = await walking;
        if (walked is { } hold)
        {
            walked = null;
            await hold.HoldAsync();
        }
        return files;
    }

    /// <summary>A walk's files with what came or went while it ran (<paramref name="during"/>), which it may have passed before, as
    /// the disk has each now: worked out off the window's thread, what is heard meanwhile in another round, a folder that came
    /// put among those to be walked for their own (<paramref name="come"/>); then put in force by <paramref name="land"/>, in
    /// the turn of the window that found nothing more heard.</summary>
    public static async Task<HashSet<string>> LandAsync(HashSet<string> files, HashSet<string> during, Func<string, bool> reads, List<string> come,
        Func<HashSet<string>, HashSet<string>> land)
    {
        while (during.Count > 0)
        {
            string[] heard = [.. during];
            during.Clear();
            (files, List<string> folders) = await BackgroundWork.Run(() => Looked(files, heard, reads));
            come.AddRange(folders);
        }
        return land(files);
    }

    /// <summary>The files with each path heard of looked at on the disk, and the folders among those that came.</summary>
    private static (HashSet<string> Files, List<string> Folders) Looked(HashSet<string> files, IReadOnlyList<string> heard, Func<string, bool> reads)
    {
        HashSet<string> gone = new(PathNames.Comparer);
        List<string> came = [], folders = [];
        foreach (string path in heard)
        {
            if (Directory.Exists(path))
            {
                folders.Add(path);
            }
            else if (!File.Exists(path))
            {
                gone.Add(path);
            }
            else if (reads(path))
            {
                came.Add(path);
            }
        }
        HashSet<string> left = gone.Count == 0 ? new(files, PathNames.Comparer) : Without(files, gone.Contains);
        left.UnionWith(came);
        return (left, folders);
    }

    /// <summary>The files but those gone themselves or under a folder gone, by one pass over them however many went:
    /// <paramref name="gone"/> is asked of each file, and once of each folder above them, by their names alone, as a folder
    /// gone is no longer on the disk for <see cref="FoldersUp"/> to find.</summary>
    public static HashSet<string> Without(IEnumerable<string> files, Func<string, bool> gone)
    {
        Dictionary<string, bool> folders = new(PathNames.Comparer);
        return files.Where(file => !gone(file) && !Under(Path.GetDirectoryName(file))).ToHashSet(PathNames.Comparer);

        bool Under(string? folder)
        {
            if (string.IsNullOrEmpty(folder))
            {
                return false;
            }
            if (!folders.TryGetValue(folder, out bool known))
            {
                folders[folder] = known = gone(folder) || Under(Path.GetDirectoryName(folder));
            }
            return known;
        }
    }

    /// <summary>The files listed parsed off the window's thread and taken in, then what was read of those that went and are not
    /// back (<paramref name="gone"/>) taken out: one deleted and put back, or under a folder renamed and renamed back, was read
    /// with those that came. Whether any of it changed what its index says. <paramref name="paths"/> is the project's as it is
    /// by then, null where it is to be walked again.</summary>
    public async Task<bool> TakeInAsync<T>(IReadOnlyList<(string Path, TextSnapshot? Open)> unread, Func<string, TextSnapshot?, T> parse, Func<T, bool> take,
        HashSet<string> gone, Func<string, bool> takeOut, Func<HashSet<string>?> paths)
    {
        IReadOnlyList<T> parsed = await BackgroundWork.Run(() => (IReadOnlyList<T>)[.. unread.Select(file => parse(file.Path, file.Open))]);
        if (parsing is { } hold)
        {
            parsing = null;
            await hold.HoldAsync();
        }
        HashSet<string>? there = paths();
        bool changed = false;
        for (int i = 0; i < parsed.Count; i++)
        {
            // All of them where changes were lost meanwhile: the project is walked again at the next reading.
            if (there?.Contains(unread[i].Path) != false)
            {
                changed |= take(parsed[i]);
            }
        }
        foreach (string path in gone.Where(path => there?.Contains(path) != true).ToList())
        {
            changed |= takeOut(path);
        }
        gone.Clear();
        return changed;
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
    /// open text is not the one last read (opened, typed in, or closed since), never a walk of every file. Each is marked no
    /// more as it is listed, so one written while it is parsed is marked anew.</summary>
    public static List<(string Path, TextSnapshot? Open)> Unread(HashSet<string> paths, bool primed, IEnumerable<string> known, HashSet<string> gone,
        HashSet<string> dirty, IEnumerable<string> fromOpen, Func<string, TextSnapshot?> readFrom, OpenTexts texts)
    {
        if (!primed)
        {
            gone.UnionWith([.. known.Where(p => !paths.Contains(p))]);
            dirty.Clear();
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
        dirty.ExceptWith(taken);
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
