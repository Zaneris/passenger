using Passenger.App.CSharp;
using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Workspace;
using E = Passenger.Editor.EditorActions;

namespace Passenger.App;

/// <summary>The Explorer's Cut, Copy and Paste, and its drags: files and folders cut or copied are pasted into a folder
/// or a project's (a cut once, dimmed until then), or dragged onto one to move them (copied with the platform's copy
/// key held). A copy into its own folder asks the copy's name, and a name already taken there asks whether to replace
/// what has it. A move carries its open files' tabs, undo and carets, saved first, and what knows a file by its path
/// follows it, its project's items too. A file's dependents, nested under it in the Solution view, go where it
/// goes. Each paste or drop is one command of Undo.</summary>
public partial class MainWindow
{
    /// <summary>What Cut or Copy last put on the clipboard, whose text is their paths: a Paste finds them only while the
    /// clipboard still holds that text, so text copied since is never taken for them. Parts of a solution are that one's alone.</summary>
    private (IReadOnlyList<string> Paths, bool Cut, string Text, (string Solution, IReadOnlyList<SolutionPlace> Moved, Words Names)? Places)? held;

    private static Words NothingHeld => WindowWords.NothingToPaste;

    /// <summary>The rows Cut or Copy on a row takes: it, or every file and folder chosen with it.</summary>
    private IEnumerable<ExplorerNode> RowsHeld(ExplorerNode node)
    {
        IReadOnlyList<ExplorerNode> chosen = Explorer.SelectedNodes;
        return (chosen.Contains(node) ? chosen : [node]).Where(n => n.IsMovable);
    }

    /// <summary>Cut of parts of the solution (<see cref="ExplorerNode.Place"/>), to paste in another of its folders.</summary>
    private Task HoldPlacesAsync(ExplorerNode node)
    {
        IReadOnlyList<ExplorerNode> rows = Outermost(Explorer.SelectedNodes.Contains(node) ? Explorer.SelectedNodes : [node]);
        Words names = Plural.Listed(Words.Names(rows.Select(r => r.Name)));
        return HeldAsync([.. rows.Select(r => r.Path ?? r.SolutionPath!)], cut: true, (Solution!.Path, [.. rows.Select(r => r.Place!)], names), names);
    }

    /// <summary>Those of some rows that are parts of the solution, but those under a solution folder among them.</summary>
    private IReadOnlyList<ExplorerNode> Outermost(IReadOnlyList<ExplorerNode> rows)
    {
        HashSet<ExplorerNode> chosen = [.. rows.Where(r => r.Place is not null)];
        return [.. chosen.Where(row =>
        {
            ExplorerNode? holder = Explorer.Tree.Rows.Holder(row);
            while (holder is not null && !chosen.Contains(holder))
            {
                holder = Explorer.Tree.Rows.Holder(holder);
            }
            return holder is null;
        })];
    }

    /// <summary>Moves parts of the solution into one of its folders, by its path in the solution, or to its top with none, their files
    /// staying where they are, as one command of Undo. Null once moved, else why not, which the status bar says.</summary>
    public async Task<Words?> MoveInSolutionAsync(IReadOnlyList<SolutionPlace> places, Words names, string? into)
    {
        if (Solution is not { } solution)
        {
            return Refusals.NoSolution;
        }
        string folder = into is null ? solution.Name : FolderName(into);
        Words? problem = await EditSolutionAsync(file => SolutionEdits.MoveInto(file, into, places), WindowWords.SolutionPlacesMoved(names: names, folder: folder),
            WindowWords.MoveCommand(names: names, folder: folder));
        if (problem is null)
        {
            Explorer.RevealMoved(into, places);
        }
        return problem;
    }

    /// <summary>Cut or Copy on a row: it, or every file and folder chosen with it, but those inside another of them.</summary>
    private async Task HoldAsync(ExplorerNode node, bool cut)
    {
        IReadOnlyList<string> paths = Outermost([.. RowsHeld(node).Select(n => n.Path!)]);
        if (paths.Count == 0)
        {
            return;
        }
        await HeldAsync(paths, cut, null, Plural.Listed(Words.Names(paths.Select(Path.GetFileName).OfType<string>())));
    }

    private async Task HeldAsync(IReadOnlyList<string> paths, bool cut, (string Solution, IReadOnlyList<SolutionPlace> Moved, Words Names)? places, Words names)
    {
        string text = string.Join(Environment.NewLine, paths);
        held = (paths, cut, text, places);
        // What is nested under a file cut goes with it, so it dims with it.
        Explorer.Tree.SetCut(cut ? [.. paths, .. DependentsOf(paths).Values.SelectMany(d => d)] : []);
        await ClipboardText.CopyAsync(this, text);
        status.Text = (cut ? WindowWords.FilesCut(names) : WindowWords.FilesCopied(names));
    }

    /// <summary>Paste on a row: what was cut or copied goes into the folder the row stands for (<see cref="ExplorerNode.Into"/>).</summary>
    private async Task PasteAsync(ExplorerNode node)
    {
        if (node.Into is null && !node.HoldsPlaces)
        {
            return;
        }
        string? text = await ClipboardText.ReadAsync(this);
        if (held is not { } what || text != what.Text)
        {
            Forget();
            status.Text = NothingHeld;
            return;
        }
        if (what.Cut)
        {
            // A cut is pasted once.
            Forget();
        }
        if (what.Places is { } places)
        {
            await MoveInSolutionAsync(places.Moved, places.Names, node.SolutionPath);
        }
        else if (node.Into is { } into)
        {
            await PutAsync(what.Paths, into, copy: !what.Cut);
        }
    }

    private void Forget()
    {
        held = null;
        Explorer.Tree.SetCut([]);
    }

    private Task DropAsync(ExplorerDrop drop)
    {
        if (Outermost(drop.Items) is { Count: > 0 } parts)
        {
            return MoveInSolutionAsync([.. parts.Select(p => p.Place!)], Plural.Listed(Words.Names(parts.Select(p => p.Name))), drop.Target.SolutionPath);
        }
        return drop.Target.Into is { } into ? PutAsync(Outermost([.. drop.Items.Select(i => i.Path!)]), into, drop.Copy) : Task.CompletedTask;
    }

    /// <summary>The paths, each once (two rows of the Solution view may show one file), but those inside a folder among
    /// them, found by each one's folders rather than by every other path: thousands chosen at once would otherwise be
    /// compared in pairs.</summary>
    private static IReadOnlyList<string> Outermost(IReadOnlyList<string> paths)
    {
        HashSet<string> chosen = new(paths, PathNames.Comparer);
        return [.. paths.Where(path => !Above(path).Any(chosen.Contains)).Distinct(PathNames.Comparer)];

        static IEnumerable<string> Above(string path)
        {
            for (string? folder = Path.GetDirectoryName(path); folder is not null; folder = Path.GetDirectoryName(folder))
            {
                yield return folder;
            }
        }
    }

    /// <summary>Moves or copies files and folders into a folder: what is there already stays put, a folder never goes inside
    /// itself nor replaces one holding it, two of one name never go at all, a copy into its own folder is named by the person,
    /// and a name taken there is replaced (to the Trash) only once they agree. A move or a copy, with what follows it and what
    /// it replaced, is one command, which Undo takes back whole. The status bar says what went where and what could not; the
    /// last one put is chosen in the Explorer. Answers with where each went.</summary>
    public async Task<IReadOnlyList<string>> PutAsync(IReadOnlyList<string> paths, string into, bool copy)
    {
        (IReadOnlyList<string> put, Words? said, _) = await PutWithinAsync(paths, into, copy, null);
        status.Text = said ?? string.Empty;
        return put;
    }

    /// <summary>As <see cref="PutAsync"/>, in the command given (Add Existing Item's copies), else in one of its own: where
    /// each went, what the status bar is to say of it, and the files changed to follow Razor components moved.</summary>
    private async Task<(IReadOnlyList<string> Put, Words? Said, IReadOnlyList<string> Followed)> PutWithinAsync(IReadOnlyList<string> paths, string into, bool copy, CommandHistory.Recording? within)
    {
        into = PathNames.Canonical(into);
        // A companion copied with its file (a Godot .uid, a Unity .meta) is made for its copy as its engine's duplicate makes one.
        HashSet<string> chosen = new(paths, PathNames.Comparer);
        paths = copy ? [.. paths.Where(p => session.CompanionsOf(p)?.BesideOf(p) is not { } file || !chosen.Contains(file))] : paths;
        // A file's dependents go with it, renamed as a copy's name asks; one chosen with its parent goes as the parent's.
        IReadOnlyDictionary<string, IReadOnlyList<string>> following = DependentsOf(paths);
        HashSet<string> dependents = [.. following.Values.SelectMany(d => d)];
        // One whose name there is a folder holding it would go to the Trash with what it replaced: it stays, said, unasked.
        string[] holding = [.. paths.Where(p => !dependents.Contains(p) && PathNames.IsUnder(p, Path.Combine(into, Path.GetFileName(p))))];
        List<Words> unput = [.. holding.Select(p => Refusals.ReplacesItsFolder(Path.GetFileName(p)))];
        if (holding.Length > 0)
        {
            HashSet<string> staying = new([.. holding, .. holding.SelectMany(p => following[p])], PathNames.Comparer);
            paths = [.. paths.Where(p => !staying.Contains(p))];
            if (paths.All(dependents.Contains))
            {
                return ([], Joined(unput), []);
            }
        }
        // Two going where one name can be would leave the first replaced by the second, which no Undo could bring back.
        StringComparer names = PathNames.NamesIn(into);
        List<(string Source, string Name)> claims = [.. paths.Where(p => !dependents.Contains(p))
            .SelectMany(p => following[p].Prepend(p).Select(f => (Source: f, Name: Path.GetFileName(f))))];
        if (claims.GroupBy(c => c.Name, names).FirstOrDefault(g => g.Count() > 1) is { } clash)
        {
            Words clashing = Plural.Listed([.. clash.Select(c => WindowWords.NameFrom(c.Name, Path.GetFileName(Path.GetDirectoryName(c.Source)) ?? string.Empty))]);
            return ([], WindowWords.NothingPutClash(copy ? "copy" : "move", clashing, clash.Key, Path.GetFileName(into)), []);
        }
        HashSet<string> claimed = new(claims.Select(c => c.Name), names);
        // The folders moving elsewhere, whose projects' design-time builds a move waits for.
        List<string> elsewhere = [.. paths.Where(p => Directory.Exists(p) && !PathNames.Within(into, p) && !PathNames.Same(Path.Combine(into, Path.GetFileName(p)), p))];
        using IDisposable? releasing = copy ? null : await LetGoAsync(elsewhere,
            WindowWords.WaitingToMove(elsewhere.Count, Plural.Listed(Words.Names(elsewhere.Select(Path.GetFileName).OfType<string>()))));
        Words putting = Plural.Listed(Words.Names(paths.Where(p => !dependents.Contains(p)).Select(Path.GetFileName).OfType<string>()));
        using CommandHistory.Recording? own = within is null
            ? Editors.Commands.RecordWrites(copy ? WindowWords.CopyCommand(putting, Path.GetFileName(into)) : WindowWords.MoveCommand(putting, Path.GetFileName(into)))
            : null;
        CommandHistory.Recording recording = within ?? own!;
        // Asked while they are where they were, as what uses a component is found by where it is.
        CSharp.ComponentsPlan? components = await assist.Languages.CSharp.ComponentsMovingAsync([.. paths.Where(p => !dependents.Contains(p) && Path.Exists(p))
            .SelectMany(p => following[p].Prepend(p)).Select(p => (p, Path.Combine(into, Path.GetFileName(p)))).Where(m => !PathNames.Same(m.Item1, m.Item2))], copy);
        List<string> put = [];
        List<(string From, string To)> moved = [];
        List<(string From, string To)> copied = [];
        // The ends of the moves, followed with the copies once all are put.
        List<string> came = [];
        List<Words> refused = unput;
        List<string> kept = [];
        bool stopped = false;
        foreach (string source in paths.Where(p => !dependents.Contains(p)))
        {
            if (stopped)
            {
                break;
            }
            string name = Path.GetFileName(source);
            if (!File.Exists(source) && !Directory.Exists(source))
            {
                refused.Add(WindowWords.NoLongerThere(name));
                continue;
            }
            if (Directory.Exists(source) && PathNames.Within(into, source))
            {
                refused.Add(WindowWords.CannotGoInsideItself(name));
                continue;
            }
            string target = Path.Combine(into, name);
            if (PathNames.Same(target, source))
            {
                string other = name;
                if (!copy || await AskNameAsync(WindowWords.DuplicateTitle(name), name, typed => WhyNotNamed(typed, out other) ?? Taken(into, other)
                    ?? (claimed.Contains(other) ? WindowWords.NameOfAnotherGoing(other) : null), BeforeExtension(source)) is null)
                {
                    continue;
                }
                target = Path.Combine(into, other);
            }
            List<(string From, string To)> going = [(source, target), .. following[source]
                .Select(d => (d, Path.Combine(Path.GetDirectoryName(target)!, FileNesting.Renamed(d, name, Path.GetFileName(target)))))
                .Where(d => !PathNames.Same(d.Item1, d.Item2))];
            foreach ((string from, string to) in going)
            {
                (Words? problem, stopped) = await PutOneAsync(from, to, into, copy, recording, came, kept);
                if (problem is not null)
                {
                    if (!problem.IsEmpty)
                    {
                        refused.Add(problem);
                    }
                    if (from == source || stopped)
                    {
                        break;
                    }
                    continue;
                }
                put.Add(PathNames.Canonical(to));
                (copy ? copied : moved).Add((from, PathNames.Canonical(to)));
            }
        }
        // What comes into a project that names its files is given its items in the command that put it there, Undo taking back both.
        List<string> files = await BackgroundWork.Run(() => put.SelectMany(FilesAt).ToList());
        Words? unfollowed = !copy ? FollowMoved(moved, recording) ?? await FollowEnginesAsync(moved, recording, kept) ?? IntoListing(files, recording)
            : IntoProjects(files, recording);
        IReadOnlyList<string> followed = [];
        if (unfollowed is null && components is not null && (copy ? copied : moved) is { Count: > 0 } gone)
        {
            CSharp.ComponentsFollowed told = await assist.Languages.CSharp.ComponentsFollowAsync(components, gone, recording);
            followed = told.Changed;
            refused.AddRange(told.Said);
            WarnOfMoved(told.Warned);
        }
        // After what follows components, which takes each file as it was before the move.
        unfollowed ??= copy ? null : await FollowScriptsAsync(moved, recording, kept);
        // A folder a project kept empty lets its item go once something came into it, as does one moved out of its project.
        unfollowed ??= put.Count > 0 ? KeepFolders([], put, [.. moved.Select(m => m.From)], recording) : null;
        if (unfollowed is not null)
        {
            refused.Add(unfollowed);
        }
        else if (await recording.LandedAsync(waiting => status.Text = waiting) is [(string unwritten, Exception notLanded), ..])
        {
            refused.Add(copy ? WindowWords.CouldNotFollowCopied(Path.GetFileName(unwritten), RefusedException.Of(notLanded)) : WindowWords.CouldNotFollowMoved(Path.GetFileName(unwritten), RefusedException.Of(notLanded)));
        }
        if (came.Count > 0 || put.Count > 0)
        {
            CameOrWent([.. came, .. put]);
        }
        if (put.Count > 0)
        {
            Explorer.Reveal(put[^1]);
            // The keys go with the choice to the row revealed, for the next Paste.
            Explorer.FocusRows();
            Words went = Plural.Listed(Words.Names(put.Select(Path.GetFileName).OfType<string>()));
            // The command given says what it came to itself.
            if (within is null)
            {
                refused.Insert(0, copy ? WindowWords.CopiedTo(went, Path.GetFileName(into)) : WindowWords.MovedTo(went, Path.GetFileName(into)));
            }
        }
        return (put, Joined([.. refused, .. Words.Names(kept)]), followed);
    }

    /// <summary>Moves or copies one file or folder to where it goes within the paste's command (<paramref name="recording"/>),
    /// replacing what has its name there once the person agrees (to the Trash, in the same command, whose Undo brings it
    /// back), a move's ends gathered into <paramref name="came"/> and a copy kept for Undo to take to the Trash, one failing
    /// partway taken back, what of a copy keeps its original's uid said into <paramref name="kept"/>; null once it is there,
    /// else why not ("" when they would not replace), and whether the person stopped it, and the rest of the paste with it.</summary>
    private async Task<(Words? Problem, bool Stopped)> PutOneAsync(string source, string target, string into, bool copy, CommandHistory.Recording recording, List<string> came,
        List<string> kept)
    {
        string name = Path.GetFileName(source);
        bool replaced = false;
        if (!copy && Unmovable.Why(source) is { } held)
        {
            return (await NotMovedAsync(held), false);
        }
        if (!PathNames.Same(target, source) && (File.Exists(target) || Directory.Exists(target)))
        {
            if (!await ConfirmAsync(WindowWords.FilesAlreadyExistTitle, WindowWords.FileAlreadyExistsAsked(Path.GetFileName(target), Path.GetFileName(into)), WindowWords.ReplaceAnswer, null, lasting: false)
                || !await DeleteAsync(target, asked: true, within: recording))
            {
                return (Words.Verbatim(string.Empty), false);
            }
            replaced = true;
        }
        if (!copy)
        {
            if (Gathering(came, () => recording.Move(source, target)) is not { } unmoved)
            {
                return (null, false);
            }
            List<Words> said = [await NotMovedAsync(unmoved)];
            await PutReplacedBackAsync(said);
            return (Joined(said), false);
        }
        IReadOnlyList<string> over = CommandHistory.NotThere(Path.GetDirectoryName(target)!);
        try
        {
            if (await CopyOnDiskAsync(source, target, WindowWords.CopyingTo(name, Path.GetFileName(into))) is { } uncopied)
            {
                return (await UncopiedAsync(WindowWords.NotCopied(name, uncopied), [target]), false);
            }
        }
        catch (OperationCanceledException)
        {
            return (await UncopiedAsync(WindowWords.StoppedCopying(name), [target]), true);
        }
        (IReadOnlyList<string> made, string? unfit, IReadOnlyList<string> unchanged) = await assist.Languages.CSharp.CompanionsCopiedAsync(source, target);
        if (unfit is not null)
        {
            return (await UncopiedAsync(WindowWords.NotCopiedAsGodot(name, unfit), [target, .. made]), false);
        }
        kept.AddRange(unchanged);
        recording.Over(over);
        await recording.CopiedAsync(target);
        foreach (string beside in made)
        {
            await recording.CopiedAsync(beside);
            came.Add(beside);
        }
        return (null, false);

        async Task<Words> NotMovedAsync(Words why) =>
            await HeldByAsync(source) is { } holders ? WindowWords.MessageHeld(WindowWords.NotMoved(name, why), holders) : WindowWords.NotMoved(name, why);

        // What it was to replace, back where it was; where it can't be, it is said to be in the Trash.
        async Task PutReplacedBackAsync(List<Words> said)
        {
            if (!replaced)
            {
                return;
            }
            came.Add(target);
            if (await recording.PutBackAsync(target) is { } kept)
            {
                said.Add(kept);
            }
        }

        // A copy that failed partway is taken back, and what it replaced put back; what could not be is left to the command's Undo.
        async Task<Words> UncopiedAsync(Words why, IReadOnlyList<string> copies)
        {
            List<Words> said = [why];
            foreach (string copied in copies)
            {
                if (await BackgroundWork.Run(() => Unmade(copied)) is { } left)
                {
                    await recording.CopiedAsync(copied);
                    said.Add(WindowWords.CopyLeft(Path.GetFileName(copied), left));
                }
            }
            LandedFiles.TakeAwayEmpty(over);
            came.Add(target);
            await PutReplacedBackAsync(said);
            return Joined(said)!;
        }
    }

    /// <summary>Deletes a copy the paste made a moment before, a folder with all it holds, its links as links: null once gone,
    /// else why not.</summary>
    private static string? Unmade(string copy)
    {
        try
        {
            if (Directory.Exists(copy) && new DirectoryInfo(copy).LinkTarget is null)
            {
                Directory.Delete(copy, recursive: true);
            }
            else if (File.Exists(copy) || new FileInfo(copy).LinkTarget is not null)
            {
                File.Delete(copy);
            }
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return error.Message;
        }
    }

    /// <summary>The files nested under one in the Solution view, by its project's DependentUpon and, while nesting by
    /// name is on, by the nesting rules: what goes where it goes. None for a file in no project.</summary>
    private IReadOnlyList<string> DependentsOf(string path) => DependentsOf([path]).GetValueOrDefault(path) ?? [];

    /// <summary>The files nested under each of several, by the path given (none for one in no project), each folder read once.</summary>
    private IReadOnlyDictionary<string, IReadOnlyList<string>> DependentsOf(IReadOnlyList<string> paths)
    {
        Dictionary<string, string> canonical = new(StringComparer.Ordinal);
        List<(string Path, ProjectModel? Project)> owned = [];
        foreach (string path in paths)
        {
            string at = PathNames.Canonical(path);
            if (canonical.TryAdd(path, at) && File.Exists(at) && ProjectOf(at) is { } project)
            {
                owned.Add((at, project));
            }
        }
        IReadOnlyDictionary<string, IReadOnlyList<string>> found = FileNesting.DependentsOf(owned, settings.NestFiles);
        return canonical.ToDictionary(p => p.Key, p => found.GetValueOrDefault(p.Value) ?? [], StringComparer.Ordinal);
    }

    /// <summary>What names the files moved follows them, each file watched first by the command recording, for its undo: the solution, its filter
    /// and launch profiles, every project's paths naming one (an item, an Import or a HintPath, a reference), where what left a project's folder
    /// leaves its items (<see cref="SharedProjects.Leave"/>), every shared project's (<see cref="SharedProjects.Follow"/>), every program's
    /// directives, and the person's run configurations. A project or program moved is read again at its new path. Null once they follow, else
    /// why one could not.</summary>
    private Words? FollowMoved(IReadOnlyList<(string From, string To)> moved, CommandHistory.Recording? recording)
    {
        string Now(string path) => PathNames.AfterMoves(path, moved);
        RunConfigurations runs = session.Configurations;
        foreach (string name in runs.Follow(moved))
        {
            recording?.Also(new CommandHistory.Part(LaunchWords.TheRunConfiguration(name), _ => null, redo =>
            {
                runs.Follow(redo ? moved : [.. moved.Reverse().Select(m => (m.To, m.From))], name);
                return Task.FromResult<Words?>(null);
            }));
        }
        // A file naming one moved names it, or the folder it was in, by name: those that cannot are never read further.
        bool Names(string path) => Editors.TextOf(path)?.ToString() is { } text
            && moved.Any(m => text.Contains(Path.GetFileName(m.From), StringComparison.OrdinalIgnoreCase));
        // The solution, then every project at its path now, those moved themselves among them (read again once followed).
        List<(string Path, bool Moved, Func<string, bool> Follow)> naming = [];
        if (Solution is { } solution)
        {
            naming.Add((Now(solution.Path), false, path => SolutionEdits.Move(path, moved)));
        }
        if (session.Workspace?.Filter is { } filter)
        {
            // Opened again, the filter would leave out a project it names where it was.
            string now = Now(filter.Path);
            naming.Add((now, now != filter.Path, path => SolutionEdits.MoveInFilter(path, moved)));
        }
        if (Solution is { } launched)
        {
            // Its launch profiles, the team's and the person's, name projects from the solution's folder.
            string before = Path.GetDirectoryName(launched.Path)!;
            string after = Path.GetDirectoryName(Now(launched.Path))!;
            foreach (string launches in (string[])[SolutionLaunch.SharedFile(launched.Path), SolutionLaunch.UserFile(launched.Path)])
            {
                naming.Add((Now(launches), false, path => SolutionLaunch.Move(path, before, after, moved)));
            }
        }
        if (Folder is { } top)
        {
            // The folder's runs name their parts' projects, packages and folders from its top, which stays.
            naming.Add((State.TeamFiles.Of(top, RunsFile.FileName), false, path => RunsFile.Move(path, moved)));
        }
        foreach (ProjectModel project in session.Workspace?.Projects ?? [])
        {
            string now = Now(project.Path);
            // What left its folder leaves it, as what its wildcards took does; one it linked from elsewhere is followed.
            List<string> left = [.. moved.Where(m => PathNames.IsUnder(m.From, project.Folder) && !PathNames.IsUnder(m.To, Path.GetDirectoryName(now)!) && ProjectOf(m.From) == project).Select(m => m.To)];
            naming.Add((now, now != project.Path, project.IsProgram ? path => ProgramEdits.MoveDirectives(path, moved)
                : path => ProjectEdits.MoveItems(path, moved) | SharedProjects.Leave(path, left, FilesAt)));
        }
        // A shared project names its items file, which names its files, those come into its folder from elsewhere too.
        foreach (string shared in session.Workspace?.SharedProjects ?? [])
        {
            string now = Now(shared);
            naming.Add((now, now != shared, path => ProjectEdits.MoveItems(path, moved)));
            naming.Add((SharedProjects.ItemsFileOf(now), false, path => SharedProjects.Follow(path, moved, FilesAt)));
        }
        bool reread = naming.Any(n => n.Moved);
        foreach ((string path, bool itself, Func<string, bool> follow) in naming)
        {
            try
            {
                if (!File.Exists(path) || !itself && !Names(path) && !SharedProjects.IsItemsFile(path))
                {
                    continue;
                }
                recording?.Watch(path);
                if (SaveBeforeWriting([path]) is { } unsaved)
                {
                    return WindowWords.CouldNotFollowMoved(Path.GetFileName(path), unsaved);
                }
                if (follow(path))
                {
                    // Open, it takes the text now, inside the command, so the command's undo takes it back too.
                    FollowWritten([path]);
                    reread |= WorkspaceModel.IsSolution(path);
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Xml.XmlException)
            {
                return WindowWords.CouldNotFollowMoved(Path.GetFileName(path), RefusedException.Of(error));
            }
        }
        if (reread)
        {
            // At once, not when the folder watcher hears of it, so the Solution view shows a project renamed under its new name.
            session.CameOrWent([.. moved.Select(m => m.To)], readAgain: true);
        }
        return null;
    }

    /// <summary>The game engines' projects follow files and folders of theirs moved within the move's command, their
    /// companions going with them (<see cref="CSharpAssist.MovesFollowAsync"/>). Null once they follow, else why one could
    /// not; what Passenger cannot rewrite said into <paramref name="left"/>.</summary>
    private async Task<Words?> FollowEnginesAsync(IReadOnlyList<(string From, string To)> moved, CommandHistory.Recording recording, List<string> left) =>
        await assist.Languages.CSharp.MovesFollowAsync(moved, recording, left);

    /// <summary>The C# and Razor that gives a script moved by its path following it, within the command
    /// (<see cref="CSharp.CSharpAssist.ScriptsFollowAsync"/>).</summary>
    private async Task<Words?> FollowScriptsAsync(IReadOnlyList<(string From, string To)> moved, CommandHistory.Recording recording, List<string> left) =>
        await assist.Languages.CSharp.ScriptsFollowAsync(moved, recording, left);

    private static Words? Taken(string into, string name) =>
        File.Exists(Path.Combine(into, name)) || Directory.Exists(Path.Combine(into, name)) ? WindowWords.AlreadyThere(name) : null;

    /// <summary>Copies a file or a folder with all it holds off the window's thread, as work saying <paramref name="copying"/>, whose Stop
    /// an OperationCanceledException tells; the open files among them are saved first, so the copy is what the editor
    /// shows; the folders over its place are made where they are not there. Null once copied, else why not, what was copied by then left to the caller to take away.</summary>
    private async Task<Words?> CopyOnDiskAsync(string source, string target, Words copying)
    {
        foreach (OpenDocument document in Editors.Documents.Where(d => d.IsModified && PathNames.Within(d.Path, source)))
        {
            if (!Editors.Save(document))
            {
                return WindowWords.NotSavedBeforeCopy(document.Name);
            }
        }
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            await MadeFolders.CopyAsync(source, target, () => work.Begin(MadeFolders.Carrying, copying));
            return null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return RefusedException.Of(error);
        }
    }

    /// <summary>Whether the editor's Cut, Copy, Paste, Delete (Backspace too), Undo or Redo is the Explorer's here: its
    /// row's menu asked, or its rows have the keys (the Edit menu of the Mac's menu bar runs them where the keys
    /// are); Undo and Redo the window's commands too while the Commit window has the keys outside its message, so a stage
    /// or a stash dropped there is taken back there.</summary>
    private bool ExplorerEdits(string action, ActionContext context) =>
        action is E.Undo or E.Redo ? ExplorerHasKeys(context) || context.ToolWindow?.Id == ToolWindowIds.Commit && context.Focused is not Avalonia.Controls.TextBox
        : action is E.Cut or E.Copy or E.Paste or E.Delete or E.Backspace && RowOf(context) is not null;

    /// <summary>Why one of the editor's actions cannot run on the Explorer's row; null when it can.</summary>
    private Words? WhyNotOnRow(string action, ActionContext context) => RowOf(context) is not { } row ? null : action switch
    {
        E.Cut when row.Place is not null => null,
        E.Cut or E.Copy when !row.IsMovable => WindowWords.CannotBeMoved(row.Name),
        E.Cut when RowsHeld(row).FirstOrDefault(n => n.Kept is not null) is { Kept: { } kept } => kept,
        E.Paste when (row.HoldsPlaces ? held is { Places: null } : row.Into is null || held is { Places: not null }) => WindowWords.NothingPastedInto(row.Name),
        E.Paste when row.Into is { } into && row.KeptOutOf(into) is { } kept => kept,
        E.Paste when held is null || held is { Places: { } places } && places.Solution != Solution?.Path => NothingHeld,
        E.Delete or E.Backspace => WhyNotDeleted(row),
        _ => null,
    };

    /// <summary>The editor's Delete as the Explorer's menu names it: Remove for what only leaves the solution, chosen
    /// alone.</summary>
    private Words? DeleteTitle(ActionContext context) =>
        ExplorerEdits(E.Delete, context) && RowOf(context) is { } row ? RowsChosen(row) is [{ LeavesFilesBehind: true }] ? ActionTitles.RemoveRow : ActionTitles.DeleteRow : null;

    /// <summary>The editor's Cut, Copy, Paste or Delete run on the Explorer's row; its Undo and Redo on the last command
    /// that renamed or moved files.</summary>
    private void ExplorerEdit(string action, ActionContext context)
    {
        if (action is E.Undo or E.Redo)
        {
            UndoCommand(action == E.Redo, null);
            return;
        }
        if (RowOf(context) is not { } row)
        {
            return;
        }
        IdeErrors.Observe(action switch
        {
            E.Cut => row.Place is null ? HoldAsync(row, cut: true) : HoldPlacesAsync(row),
            E.Copy => HoldAsync(row, cut: false),
            E.Paste => PasteAsync(row),
            _ => DeleteRowAsync(row),
        });
    }

    /// <summary>Undo or Redo that reaches a command of several files or a move (<see cref="CommandThere"/>) takes all of it
    /// back or makes it again, once the person agrees (but in a form's design, <paramref name="asks"/>), said done once its
    /// writes landed; pressed while another is under way or a command it would take is being made, it waits for it and
    /// takes what it reaches then. False when Undo there is the file's own, but where the file has none and the command
    /// can't be taken back, which the status bar says.</summary>
    private bool UndoCommand(bool redo, OpenDocument? document, bool asks = true)
    {
        if (undoing.IsCompleted && MakingThere(document, asks) is null)
        {
            if (CommandThere(redo, document, asks) is not { } command)
            {
                return asks && document is not null && SayUnreached(redo, document);
            }
            undoing = UndoCommandAsync(command, redo, asks, LeftBy(command, document));
        }
        else
        {
            undoing = UndoInTurnAsync(undoing, redo, document, asks);
        }
        if (ActionWork.Heard is not null)
        {
            undoing = HeardAsync(undoing, work.Unseen(redo ? EditorActions.Redo : EditorActions.Undo));
        }
        IdeErrors.Observe(undoing);
        return true;
    }

    /// <summary>An Undo or Redo an agent asked for, whose answer waits until it has ended.</summary>
    private static async Task HeardAsync(Task undoing, Working heard)
    {
        using (heard)
        {
            await undoing;
        }
    }

    /// <summary>The Undo or Redo of a command under way, its question and its writes, which the next waits for.</summary>
    private Task undoing = Task.CompletedTask;

    /// <summary>Undo or Redo pressed while another was under way (<paramref name="before"/>) or while a command it would take
    /// was being made: once those have ended, the command it reaches then, else the file's own step.</summary>
    private async Task UndoInTurnAsync(Task before, bool redo, OpenDocument? document, bool asks)
    {
        if (!before.IsCompleted)
        {
            status.Text = (redo ? EditorWords.RedoWaits : EditorWords.UndoWaits);
            await Task.WhenAny(before);
        }
        while (MakingThere(document, asks) is { } making)
        {
            status.Text = (redo ? EditorWords.RedoWaitsFor(making.Name) : EditorWords.UndoWaitsFor(making.Name));
            await making.Ended;
        }
        if (document is not null && !Editors.Documents.Contains(document))
        {
            return;
        }
        if (CommandThere(redo, document, asks) is { } command)
        {
            await UndoCommandAsync(command, redo, asks, LeftBy(command, document));
        }
        else if (document is not null && !(asks && SayUnreached(redo, document)))
        {
            Editors.Step(document, redo);
        }
    }

    /// <summary>The command Undo (Redo, given true) takes there: in a file's editor that asks first, the latest where nothing
    /// of the file's own is newer (<see cref="CommandHistory.Reaching"/>), else the one that is its file's next step, as a
    /// form's design takes it; in the Solution view, the latest.</summary>
    private CommandHistory.Command? CommandThere(bool redo, OpenDocument? document, bool asks) =>
        asks && document is not null ? Editors.Commands.Reaching(document, redo)
        : redo ? Editors.Commands.ToRedo(document) : Editors.Commands.ToUndo(document);

    /// <summary>The command being made that Undo or Redo there waits for, as <see cref="CommandThere"/> would reach it.</summary>
    private CommandHistory.Recording? MakingThere(OpenDocument? document, bool asks) =>
        asks && document is not null ? Editors.Commands.MakingOver(document) : Editors.Commands.Making(document);

    /// <summary>The file's editor Undo or Redo reached a command from that the command left; null where it changed that
    /// file or was reached from no file's editor.</summary>
    private static OpenDocument? LeftBy(CommandHistory.Command command, OpenDocument? document) =>
        document is not null && !command.Texts.Any(t => t.Document == document) ? document : null;

    /// <summary>Undo (Redo, given true) in an editor whose file has none of its own to take, where the latest command can't
    /// be taken back from there: the status bar says why (<see cref="Cannot"/>); false where there is no such command.</summary>
    private bool SayUnreached(bool redo, OpenDocument document)
    {
        if ((redo ? document.Text.CanRedo : document.Text.CanUndo)
            || (redo ? Editors.Commands.ToRedo(null) : Editors.Commands.ToUndo(null)) is not { } latest
            || (latest.PassedOver ?? Editors.Commands.HeldBack(latest, redo)) is not { } why)
        {
            return false;
        }
        status.Text = Cannot(latest, redo, why);
        return true;
    }

    /// <summary>Takes a command back (or makes it again), asked first unless <paramref name="asks"/> is false. Reached from
    /// an editor of a file it left (<paramref name="left"/>): declined, that editor takes its file's own step at once and
    /// passes the command over from then on (<see cref="CommandHistory.Decline"/>); refused, every such editor passes it
    /// over (<see cref="CommandHistory.PassOver"/>), so a file's own steps stay its own to take.</summary>
    private async Task UndoCommandAsync(CommandHistory.Command command, bool redo, bool asks, OpenDocument? left)
    {
        Words verb = redo ? EditorWords.Redo : EditorWords.Undo;
        if (await Editors.Commands.BlockedAsync(command, redo) is { } changed)
        {
            Refused(changed);
            return;
        }
        // Named as they are now: after the command's moves for an undo, before them for a redo.
        Words question = UndoQuestion.Of(command.Name, redo, [.. command.Texts.Select(t => t.Document?.Path ?? (redo ? t.Path : command.Moved(t.Path)))],
            [.. command.Moves.Select(m => redo ? (m.From, m.To) : (m.To, m.From))],
            [.. (redo ? command.Created.Select(c => c.Path) : command.Deleted.Select(d => d.Path))],
            [.. (redo ? command.Deleted.Select(d => d.Path) : command.Created.Select(c => c.Path))], [.. command.Parts.Select(p => p.Name)],
            [.. command.Copied.Select(c => c.Path)]);
        Words? leaves = (redo ? null : command.Leaves) ?? command.Parts.Select(p => p.Leaves?.Invoke(redo)).OfType<Words>().FirstOrDefault();
        question = leaves is null ? question : Clauses.Apart(question, leaves);
        if (asks && !await ConfirmAsync(verb, question, verb, null, lasting: false))
        {
            if (left is not null)
            {
                CommandHistory.Decline(command, left);
                if (Editors.Documents.Contains(left))
                {
                    Editors.Step(left, redo);
                }
            }
            return;
        }
        // What may come or go, with the folders over it, as they stand before: a part may make or take away a folder.
        Dictionary<string, bool> stood = Standing(command.Moves.SelectMany(m => new[] { m.From, m.To }).Concat(command.Created.Select(c => c.Path))
            .Concat(command.Deleted.Select(d => d.Path)).Concat(command.Copied.Select(c => c.Path)));
        List<string> moved = [];
        IReadOnlyList<string> written = Editors.Commands.Writes(command, redo);
        bool rereads = command.Texts.Any(t => WorkspaceModel.IsSolution(t.Path))
            || command.Moves.Any(m => (session.Workspace?.Projects ?? []).Any(p => PathNames.Within(p.Path, m.From) || PathNames.Within(p.Path, m.To)));
        // Asked again, as a file may have changed while the question was open; its moves followed with the rest once it is done.
        (Words? failed, bool began) = await Editors.Commands.PutAsync(command, redo, change => Gathering(moved, change));
        if (failed is null && await EditorArea.LandedAsync(written, waiting => status.Text = waiting) is [(string path, Exception why), ..])
        {
            failed = EditorWords.CouldNotBeWritten(Path.GetFileName(path), RefusedException.Of(why));
        }
        if (began)
        {
            // Once its moves and writes have both landed: a solution it changed, or that holds a project it moved, is read as they left it.
            Followed(stood, moved, [.. command.Texts.Select(t => t.Document?.Path ?? (redo ? command.Moved(t.Path) : t.Path))], readAgain: rereads);
        }
        if (failed is null)
        {
            Words put = redo ? EditorWords.Redone(command.Name) : EditorWords.Undone(command.Name);
            Told(true, leaves is null ? put : SharedWords.Sentences(put, leaves.WithoutFullStop()));
            return;
        }
        Refused(failed);

        void Refused(Words why)
        {
            if (left is not null)
            {
                CommandHistory.PassOver(command, why);
            }
            Told(false, Cannot(command, redo, why));
        }

        // The person in the status bar, and an agent that asked for it in its answer.
        void Told(bool done, Words said)
        {
            status.Text = said;
            ActionWork.Tell(done, said);
        }
    }

    /// <summary>Why Undo or Redo of a command did not take it back or make it again.</summary>
    private static Words Cannot(CommandHistory.Command command, bool redo, Words why) =>
        redo ? EditorWords.CannotRedo(command.Name, why) : EditorWords.CannotUndo(command.Name, why);
}
