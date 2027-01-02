using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>A project, or a shared project's items file, keeps an empty folder of its own, as Visual Studio does, by a
/// Folder item: New Folder there writes one, and the Explorer's changes that put a file or folder into a folder so kept (a
/// new file, class or item, a paste, a move) or that take the folder away (a delete, a move out of its project) take it out,
/// within the command that made the change, so one Undo takes back both; a rename or move within its project takes it along
/// with its folder (<see cref="FollowMoved"/>), the files it holds coming with it, not into it (<see cref="KeptFoldersMoved"/>).
/// What any other hand puts there or takes away (the terminal, an agent's write, a code action) lets the item go too, in a
/// command of its own (<see cref="FollowFolderItems"/>).</summary>
public partial class MainWindow
{
    /// <summary>The project a folder made at a path is kept by: the one owning it but a file-based program's, the path under
    /// its folder and in none of it never shown for having nothing in it (<see cref="ProjectFiles.LeftOut"/>), nor in its
    /// Godot folder, whose every folder on disk its row shows; null for none.</summary>
    private ProjectModel? KeepingFolder(string path) =>
        ProjectOf(path) is { IsProgram: false } project && Below(path, project.Folder) && !(project.GodotFolder is { } game && PathNames.IsUnder(path, game)) ? project : null;

    /// <summary>Whether a path lies under a project's folder and in none of it never shown (<see cref="ProjectFiles.LeftOut"/>).</summary>
    private static bool Below(string path, string folder) =>
        PathNames.Relative(path, folder) is { } below && below != "." && !below.Split('/').Any(ProjectFiles.LeftOut);

    /// <summary>Whether a change would change a project's file keeping its folders (<see cref="KeepFolders"/>), as its text
    /// stands now: what makes a change that writes nothing else one command of Undo.</summary>
    private bool KeepsFolders(IReadOnlyCollection<string> made, IReadOnlyCollection<string> came, IReadOnlyCollection<string> went) =>
        Keeping(made, came, went).Any(k => Editors.TextOf(k.Project)?.ToString() is { } text && ProjectEdits.WithFoldersKept(text, k.Project, k.Keep, k.LetGo) is not null);

    /// <summary>The projects' files keeping their folders through a change, as part of the command recording it: each folder
    /// <paramref name="made"/> by New Folder kept, and let go of, each folder something <paramref name="came"/> into (or that
    /// came, moved out of its project) and each that <paramref name="went"/>, or lay in one that went. Null once written, else
    /// why not.</summary>
    private Words? KeepFolders(IReadOnlyCollection<string> made, IReadOnlyCollection<string> came, IReadOnlyCollection<string> went, CommandHistory.Recording recording)
    {
        foreach ((string project, IReadOnlyCollection<string> keep, Func<string, bool> letGo) in Keeping(made, came, went))
        {
            try
            {
                if (!File.Exists(project) || Editors.TextOf(project)?.ToString() is not { } text || ProjectEdits.WithFoldersKept(text, project, keep, letGo) is null)
                {
                    continue;
                }
                recording.Watch(project);
                if (SaveBeforeWriting([project]) is { } unsaved)
                {
                    return WindowWords.FoldersNotFollowed(Path.GetFileName(project), unsaved);
                }
                if (ProjectEdits.KeepFolders(project, keep, letGo))
                {
                    // Open, it takes the text now, inside the command, so the command's undo takes it back too.
                    FollowWritten([project]);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                return WindowWords.FoldersNotFollowed(Path.GetFileName(project), RefusedException.Of(error));
            }
        }
        return null;
    }

    /// <summary>Each project a change reaches (one whose folder holds a path of it), with the folders made it keeps and which
    /// of its kept folders the change lets go of.</summary>
    private IEnumerable<(string Project, IReadOnlyCollection<string> Keep, Func<string, bool> LetGo)> Keeping(IReadOnlyCollection<string> made,
        IReadOnlyCollection<string> came, IReadOnlyCollection<string> went)
    {
        List<string> reached = [.. made, .. came, .. went];
        foreach (ProjectModel project in session.Workspace?.Projects ?? [])
        {
            if (project.IsProgram || !reached.Any(p => PathNames.IsUnder(p, project.Folder)))
            {
                continue;
            }
            string own = project.Folder;
            List<string> keep = [.. made.Where(m => KeepingFolder(m)?.Path == project.Path)];
            yield return (project.Path, keep, LetsGo(own, filled: DatabaseProjects.Is(project.Path)));
        }
        foreach (string items in reached.Select(SharedItemsOf).OfType<string>().Distinct(PathNames.Comparer))
        {
            string own = Path.GetDirectoryName(items)!;
            List<string> keep = [.. made.Where(m => SharedItemsOf(m) is { } of && PathNames.Same(of, items) && Below(m, own))];
            yield return (items, keep, LetsGo(own));
        }

        // A database project names every folder of its own, as SQL Server Data Tools writes one, with files in it or none.
        Func<string, bool> LetsGo(string own, bool filled = false) => folder => went.Any(w => PathNames.Within(folder, w)) || !filled && came.Any(c => PathNames.IsUnder(c, folder))
            || !PathNames.IsUnder(folder, own) && came.Any(c => PathNames.Within(folder, c));
    }

    /// <summary>Files and folders come or gone by any hand, not yet followed: those a command being made brought wait for its end.</summary>
    private readonly HashSet<string> cameUnfollowed = new(PathNames.Comparer);

    /// <summary>Whether the end of each command follows what came meanwhile.</summary>
    private bool followsCommands;

    /// <summary>Files and folders come or gone by any hand, followed once no command is being made, taken back or made again,
    /// as they stand then: a kept folder a file came into, or that went, lets its item go in a command of its own, where the
    /// Explorer's own change has not taken it out in its command already.</summary>
    private void FollowFolderItems(ProjectSession following, IReadOnlyCollection<string> paths)
    {
        if (!followsCommands)
        {
            followsCommands = true;
            Editors.Commands.Ended += FollowCameAtCommandEnd;
        }
        // A build's output, a repository's own files and the like are in no folder a project keeps.
        cameUnfollowed.UnionWith(paths.Where(p => following.Folder is { } root && Below(p, root)));
        UiThread.Post(() => FollowCame(following), Avalonia.Threading.DispatcherPriority.Background);
    }

    /// <summary>A command's end follows what came meanwhile in the session open then. A method, so its handler holds the window
    /// alone: a lambda in <see cref="FollowFolderItems"/> would share that method's closure, and the window's undo would keep
    /// the first session to follow a file for good.</summary>
    private void FollowCameAtCommandEnd(object? sender, EventArgs e) =>
        UiThread.Post(() => FollowCame(session), Avalonia.Threading.DispatcherPriority.Background);

    /// <summary>Whether a folder holds a file come into it, at any depth, the system's own aside.</summary>
    private bool HoldsFileCome(string folder) => PathNames.FilesUnder(folder, _ => true).Any(f => f.Files.Any(Came));

    /// <summary>Whether a file heard come came into its folder, not with it as the IDE moved a kept folder holding it.</summary>
    private bool Came(string file) => !(movedAlong.TryGetValue(file, out Deadline until) && !until.Passed);

    /// <summary>The files kept folders held as the IDE moved them (a rename or move, its Undo or Redo), by their paths after,
    /// each while the system's word of it may yet come (<see cref="FolderWatcher.OwnEchoes"/>).</summary>
    private readonly Dictionary<string, Deadline> movedAlong = new(PathNames.Comparer);

    /// <summary>A folder the IDE moved: each folder a project keeps in it (named at its place before the move or after it,
    /// as an Undo puts the project's text back) holds files that came with it, which the folder watcher hears come later.</summary>
    private void KeptFoldersMoved(FileMove move)
    {
        string to = PathNames.Canonical(move.To);
        if (!Directory.Exists(to))
        {
            return;
        }
        foreach (string passed in movedAlong.Where(m => m.Value.Passed).Select(m => m.Key).ToList())
        {
            movedAlong.Remove(passed);
        }
        IEnumerable<string> keeping = [.. (session.Workspace?.Projects ?? []).Where(p => !p.IsProgram).Select(p => p.Path),
            .. (session.Workspace?.SharedProjects ?? []).Select(SharedProjects.ItemsFileOf)];
        foreach (string project in keeping)
        {
            // A project moved with the folder is read where it is now, one holding it or held by it alone.
            string file = PathNames.Moved(project, move.From, to);
            string folder = Path.GetDirectoryName(file)!;
            if ((!PathNames.Within(to, folder) && !PathNames.Within(folder, to)) || Editors.TextOf(file)?.ToString() is not { } text)
            {
                continue;
            }
            foreach (string kept in ProjectEdits.FoldersKept(text, file))
            {
                string now = PathNames.Moved(kept, move.From, to);
                if (!PathNames.Within(now, to) || !Directory.Exists(now))
                {
                    continue;
                }
                foreach ((string _, IReadOnlyList<string> files) in PathNames.FilesUnder(now, _ => true))
                {
                    foreach (string held in files)
                    {
                        movedAlong[held] = Deadline.In(FolderWatcher.OwnEchoes);
                    }
                }
            }
        }
    }

    private void FollowCame(ProjectSession following)
    {
        if (session != following || following.IsEnded)
        {
            cameUnfollowed.Clear();
            return;
        }
        if (cameUnfollowed.Count == 0 || Editors.Commands.IsMaking)
        {
            return;
        }
        if (!RemoteVolume.Reaches(following.Folder!))
        {
            // All is read again once the share is back.
            cameUnfollowed.Clear();
            return;
        }
        string[] paths = [.. cameUnfollowed];
        cameUnfollowed.Clear();
        // A folder come empty puts nothing of the project's into a kept folder, as only its files do.
        List<string> came = [.. paths.Where(p => File.Exists(p) ? Came(p) : Directory.Exists(p) && HoldsFileCome(p))];
        List<string> went = [.. paths.Where(p => !File.Exists(p) && !Directory.Exists(p))];
        foreach (string gone in movedAlong.Keys.Where(m => went.Any(w => PathNames.Within(m, w))).ToList())
        {
            movedAlong.Remove(gone);
        }
        if (!KeepsFolders([], came, went))
        {
            return;
        }
        using CommandHistory.Recording recording = Editors.Commands.Record(WindowWords.FolderItemsFollowed);
        if (KeepFolders([], came, went, recording) is { } unkept)
        {
            status.Text = unkept;
        }
    }
}
