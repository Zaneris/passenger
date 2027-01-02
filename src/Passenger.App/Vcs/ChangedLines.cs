using System.Collections.Concurrent;
using Passenger.Core;
using Passenger.Text;
using Passenger.Vcs;

namespace Passenger.App.Vcs;

/// <summary>How many lines the changed files of a repository add and remove, for every list that says so: each asks for its
/// files (<see cref="Want"/>), shows its rows at once and is told as the numbers land. One asking is counted at a time, off
/// the window's thread, each file once for the contents it has (<see cref="Git.CountLinesAsync"/>), and a file being typed
/// in is counted by the comparison its change bars take (<see cref="Edit"/>), no other file with it.</summary>
public sealed class ChangedLines(VcsController vcs)
{
    /// <summary>The most files whose numbers are kept once no list asks for them.</summary>
    private const int MostKept = 20_000;

    private readonly Dictionary<object, (IReadOnlyList<FileVersions> Files, Action Landed)> wanted = [];
    private ConcurrentDictionary<FileVersions, LinesCounted> known = [];

    /// <summary>The changed files of the working tree as last asked for, by their paths.</summary>
    private Dictionary<string, FileVersions> working = new(PathNames.Comparer);
    private Git? of;
    private bool counting;

    /// <summary>How many askings have been counted, a measure of what a change costs.</summary>
    public int Passes { get; private set; }

    /// <summary>What a file's lines were last counted as; null while they never were.</summary>
    public LinesCounted? Of(FileVersions file) => of == vcs.Repository ? known.GetValueOrDefault(file) : null;

    /// <summary>A file of the working tree counted again as its open text was edited.</summary>
    public event EventHandler<FileVersions>? Edited;

    /// <summary>Counts these files' lines, <paramref name="asker"/>'s last asking not begun yet let go of;
    /// <paramref name="landed"/> is told on the window's thread as some land, and once all have.</summary>
    public void Want(object asker, IReadOnlyList<FileVersions> files, Action landed)
    {
        UiThread.Check();
        wanted.Remove(asker);
        if (files.Count == 0)
        {
            return;
        }
        wanted[asker] = (files, landed);
        if (!counting)
        {
            IdeErrors.Observe(CountAsync());
        }
    }

    private async Task CountAsync()
    {
        counting = true;
        try
        {
            while (wanted.Count > 0)
            {
                object asker = wanted.Keys.First();
                wanted.Remove(asker, out (IReadOnlyList<FileVersions> Files, Action Landed) asked);
                if (vcs.Repository is not { } repository)
                {
                    continue;
                }
                if (repository != of || known.Count > MostKept + asked.Files.Count)
                {
                    known = [];
                    of = repository;
                }
                ConcurrentDictionary<FileVersions, LinesCounted> into = known;
                Dictionary<string, OpenText> open = vcs.OpenTexts();
                Passes++;
                if (asked.Files.Any(IsWorking))
                {
                    working = await BackgroundWork.Run(() => WorkingOf(asked.Files));
                }
                try
                {
                    await repository.CountLinesAsync(vcs.HeadCommit, asked.Files, into, open, () => UiThread.Post(asked.Landed), vcs.Leaving);
                }
                catch (GitUnreadException unread)
                {
                    // The names stand without their numbers, asked for again with the next read of the status.
                    IdeErrors.Write($"The lines of the changed files were not counted: {unread.Message}");
                }
                catch (OperationCanceledException) when (vcs.Leaving.IsCancellationRequested)
                {
                    return;
                }
                asked.Landed();
                vcs.CompareEdited(open);
            }
        }
        finally
        {
            counting = false;
        }
    }

    private static bool IsWorking(FileVersions file) => file is { Before: FileVersions.Head or null, After: FileVersions.WorkingTree };

    private static Dictionary<string, FileVersions> WorkingOf(IReadOnlyList<FileVersions> files)
    {
        Dictionary<string, FileVersions> found = new(PathNames.Comparer);
        foreach (FileVersions file in files)
        {
            if (IsWorking(file))
            {
                found[file.Path] = file;
            }
        }
        return found;
    }

    /// <summary>An open file's text compared with the last commit's, or a new file's (<paramref name="diff"/> null): its
    /// number is this comparison's where a list asked for the file and it has lines at all.</summary>
    public void Edit(string path, TextSnapshot text, FileDiff? diff)
    {
        if (!working.TryGetValue(path, out FileVersions file) || Of(file) is not { Lines: { } before } last || last.IsOf(text) || diff is null && !last.IsNew)
        {
            return;
        }
        LinesChanged now = diff is not null ? LinesChanged.Of(diff.Hunks) : new(text.Length == 0 ? 0 : text.LineCount - (text[text.Length - 1] == '\n' ? 1 : 0), 0);
        known[file] = last.Edited(now, text);
        if (now != before)
        {
            Edited?.Invoke(this, file);
        }
    }
}
