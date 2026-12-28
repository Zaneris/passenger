using System.Globalization;
using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>The window's Find in Files and Replace in Files, over the folder's index and the open files' own text, in
/// the scope and under the file mask chosen last: the solution, a project, a directory or a named scope. The scope is
/// kept with the folder and the mask for every folder.</summary>
public partial class MainWindow
{
    internal const string RecentlyViewedScope = "Recently Viewed Files";
    internal const string OpenFilesScope = "Open Files";
    internal const string CurrentFileScope = "Current File";

    /// <summary>Find in Files' mask and whether a directory's subdirectories are searched, every folder's.</summary>
    private FindSettingsState findSettings = new();

    private (Task Until, TaskCompletionSource Reached)? holdFindEvery;
    private (Task Until, TaskCompletionSource Reached)? holdEverywhere;

    /// <summary>Find in Files (Ctrl+Shift+F) or, with replace, Replace in Files (Ctrl+Shift+H), opened on the text given
    /// (Search Everywhere's query), else on what <see cref="FindStart"/> says, in the scope given (from the Solution view),
    /// else the one chosen last; while either is open and no scope is given, the one open turned to the other, keeping what it
    /// was asked, its scope and its matches.</summary>
    public Navigation.FindInFilesPopup? ShowFindInFiles(bool replace, SearchScope? on = null, string? text = null)
    {
        if (Folder is null)
        {
            return null;
        }
        // A scope asked for from the Explorer's window is searched in, never the open popup's in its place.
        if (on is null && popups.Open is Navigation.FindInFilesPopup open)
        {
            AgentAsks.Popup();
            open.Replacing = replace;
            open.TakeKeys();
            return open;
        }
        Navigation.FindChoices choices = new(on ?? KeptScope(), SearchedProjects, session.FindScope.RecentDirectories, ScopeNames(), findSettings.RecentFileMasks, ScopeWords, Folder);
        SearchQuery start = text is null ? FindStart() : new SearchQuery(text);
        Navigation.FindInFilesPopup popup = new((query, scope, came, cancellation) => SearchFiles(query, scope, cancellation, FileSearch.MostMatches, came: came), Editors.TextOf, path => Editors.ParseOptions(path), replace, start, choices, settings.Ligatures)
        {
            ProjectNameOf = Editors.ProjectNameOf,
        };
        TakeEditorSettings(popup.Preview, EditorSettingsTaken.Guides);
        popup.ScopeChanged += (_, scope) => KeepFindScope(scope);
        ProjectSession searched = session;
        // However it closes: a match chosen, Escape, a click outside; the folder left under it keeps nothing in the next.
        popup.DetachedFromVisualTree += (_, _) => WhileBound(searched, () => KeepFindScope(popup.Scope, popup.Query));
        popup.ReplaceRequested += (_, asked) => IdeErrors.Observe(ReplaceAllAsync(popup, asked));
        popup.FindWindowRequested += (_, asked) =>
        {
            popups.Close();
            KeepMatches(asked.Text, asked.Found, withKeys: true);
        };
        popups.Show(popup, match =>
        {
            if (match is not null)
            {
                if (settings.FindResultsIn() == FindResults.FindWindow)
                {
                    KeepMatches(popup.Text, popup.Found, withKeys: false);
                }
                navigator.GoToMatch(match);
            }
        });
        return popup;
    }

    /// <summary>What Find in Files opens on: what a search in the text shown starts from (<see cref="FindBar.Seeding"/>), looked
    /// for as it is written, else what was looked for last in the folder, with the choices it was looked for with.</summary>
    private SearchQuery FindStart() =>
        CaretShown is { } editor && FindBar.Seeding(editor) is { } at ? new SearchQuery(editor.Document.Snapshot.GetText(at))
            : session.FindScope.Query ?? new SearchQuery(string.Empty);

    /// <summary>A search's matches in a tab of the Find window, to go back to, as the popup lists them: a row a line, its
    /// matches marked, counted with the "+" of a search that stopped short and what it said of where; with the keys where
    /// asked for there, else shown behind the match gone to.</summary>
    private void KeepMatches(string text, FilesFound found, bool withKeys)
    {
        Find.ShowMatches(WindowWords.OccurrencesOf(text), [.. SearchLine.Of(found.Matches).Select(line =>
            new ToolWindows.Usage(line.Path, line.Line, line.First.Column, line.First.Length, line.LineText, Passenger.Languages.CSharp.UsageKind.Other, ProjectNameOf(line.Path))
            {
                Places = line.Places,
            })], found.CutShort || found.Stopped.Count > 0 ? found.Said(Path.GetFileName) : null, found.InPart);
        if (withKeys)
        {
            Dock.Activate(ToolWindowIds.Find);
        }
        else
        {
            Dock.Show(ToolWindowIds.Find);
        }
        status.Text = WindowWords.OccurrencesKept(text, found.Counted);
    }

    /// <summary>The scope Search Everywhere searches the text in: the whole solution, with no file mask, which Find in Files
    /// opens on as its query is carried there.</summary>
    private SearchScope EverywhereScope => KeptScope() with { Kind = SearchScopeKind.Solution, Mask = null };

    /// <summary>The scope Find in Files takes on rows of the Solution view: the solution's, a project's, a folder's as
    /// a directory, and anything else (a file, a solution folder, several rows) a scope of its own named for them
    /// ("Program.cs", "Program.cs and 2 more item(s)"); the rest as kept. Null for rows with no files (a project's
    /// dependencies), which leave the scope kept.</summary>
    public SearchScope? ScopeOf(IReadOnlyList<ExplorerNode> rows)
    {
        rows = [.. rows.Where(r => r.Path is not null && r.Kind is NodeKind.File or NodeKind.Folder or NodeKind.Project or NodeKind.Solution
            || r.Kind == NodeKind.SolutionFolder)];
        SearchScope kept = KeptScope();
        switch (rows)
        {
            case []:
                return null;
            case [{ Kind: NodeKind.Solution }]:
                return kept with { Kind = SearchScopeKind.Solution };
            case [{ Kind: NodeKind.Project, Path: { } project }]:
                return kept with { Kind = SearchScopeKind.Project, Project = project };
            case [{ Kind: NodeKind.Folder, Path: { } directory }]:
                return kept with { Kind = SearchScopeKind.Directory, Directory = directory };
        }
        List<string> files = [];
        List<string> folders = [];
        List<string> projects = [];
        foreach (ExplorerNode row in rows)
        {
            switch (row)
            {
                case { Kind: NodeKind.File, Path: { } file }:
                    files.Add(file);
                    break;
                case { Kind: NodeKind.Folder, Path: { } directory }:
                    folders.Add(directory);
                    break;
                case { Kind: NodeKind.Project, Path: { } project }:
                    projects.Add(project);
                    break;
                case { Kind: NodeKind.SolutionFolder }:
                    projects.AddRange(row.Projects);
                    files.AddRange(row.Loose.OfType<SolutionItem>().Select(item => item.Path));
                    folders.AddRange(row.Loose.OfType<WebSite>().Select(site => site.Folder));
                    break;
                case { Kind: NodeKind.Solution }:
                    return kept with { Kind = SearchScopeKind.Solution };
            }
        }
        string name = rows.Count == 1 ? rows[0].Name : string.Create(CultureInfo.InvariantCulture, $"{rows[0].Name} +{rows.Count - 1}");
        session.ChosenScope = (name, rows.Count == 1 ? Words.Verbatim(rows[0].Name) : Navigation.NavigationWords.ScopeChosenRows(rows[0].Name, rows.Count - 1), files, folders, projects);
        return kept with { Kind = SearchScopeKind.Scope, Named = name };
    }

    /// <summary>The scope kept, which the popup opens on: the project and directory chosen last when that is the scope, the
    /// project though the folder has it no more, else the active file's, ready for a switch to them.</summary>
    private SearchScope KeptScope()
    {
        string? active = Editors.Active?.FilePath;
        FindScopeState last = session.FindScope;
        string? project = last.Scope == SearchScopeKind.Project && last.Project is not null ? last.Project
            : (active is null ? null : ProjectOf(active)?.Path) ?? last.Project;
        string? directory = last.Scope == SearchScopeKind.Directory && last.Directory is not null ? last.Directory
            : (active is null ? null : Path.GetDirectoryName(active)) ?? last.Directory ?? Folder;
        string named = last.Named is { } kept && ScopeNames().Contains(kept) ? kept : OpenFilesScope;
        return new SearchScope(last.Scope, project, directory, findSettings.Recursive, named, findSettings.FileMask);
    }

    /// <summary>The named scopes, in their order, the Solution view's rows Find in Files was opened on last at the
    /// end.</summary>
    private IReadOnlyList<string> ScopeNames() =>
        [RecentlyViewedScope, OpenFilesScope, CurrentFileScope, .. session.ChosenScope is { } chosen ? [chosen.Name] : Array.Empty<string>()];

    /// <summary>A named scope's words in the Scope drop-down, its key what the state keeps and an agent names.</summary>
    private Words ScopeWords(string key) => key switch
    {
        RecentlyViewedScope => Navigation.NavigationWords.ScopeRecentlyViewed,
        OpenFilesScope => Navigation.NavigationWords.ScopeOpenFiles,
        CurrentFileScope => Navigation.NavigationWords.ScopeCurrentFile,
        _ when session.ChosenScope is { } chosen && chosen.Name == key => chosen.Shown,
        _ => Words.Verbatim(key),
    };

    /// <summary>Keeps what the popup shows (with the folder, and the mask for every folder, while the window keeps
    /// state); as it closes, what it looked for (<paramref name="closed"/>, null while it is open) is the folder's last,
    /// unless it was nothing, and its directory and mask go to the top of those used lately.</summary>
    private void KeepFindScope(SearchScope scope, SearchQuery? closed = null)
    {
        bool closing = closed is not null;
        string? directory = string.IsNullOrWhiteSpace(scope.Directory) ? null : scope.Directory.Trim();
        FindScopeState last = session.FindScope;
        session.FindScope = last with
        {
            Scope = scope.Kind,
            Project = scope.Project ?? last.Project,
            Directory = directory ?? last.Directory,
            Named = scope.Named ?? last.Named,
            Query = closed is { Text.Length: > 0 } ? closed : last.Query,
        };
        findSettings = findSettings with { FileMask = string.IsNullOrWhiteSpace(scope.Mask) ? null : scope.Mask.Trim(), Recursive = scope.Recursive };
        if (closing && scope.Kind == SearchScopeKind.Directory && directory is not null)
        {
            session.FindScope = session.FindScope with { RecentDirectories = [.. session.FindScope.RecentDirectories.Where(d => d != directory).Prepend(directory).Take(FindScopeState.RecentLimit)] };
        }
        if (closing && findSettings.FileMask is { } mask)
        {
            findSettings = findSettings with { RecentFileMasks = [.. findSettings.RecentFileMasks.Where(m => m != mask).Prepend(mask).Take(FindSettingsState.RecentLimit)] };
        }
        if (keepsWorkspace)
        {
            session.State?.KeepFindScope(session.FindScope);
            state?.Find.Set(findSettings);
        }
    }

    /// <summary>The projects Find in Files' Project scope offers, each the Explorer shows a row of: the folder's, the unloaded
    /// by their folders, then those MSBuild loads none of, the solution's shared and Docker Compose projects.</summary>
    internal IReadOnlyList<SearchedProject> SearchedProjects => session.Workspace is not { } workspace ? [] :
    [
        .. workspace.Projects.Select(p => new SearchedProject(p, session.Unloaded.Contains(p.Path) ? ProjectCover.Folder : ProjectCover.Whole)),
        .. workspace.Solution?.Projects.Where(p => IsReadAsText(p.Path)).Select(p => new SearchedProject(p, ProjectCover.Whole)) ?? [],
    ];

    /// <summary>Whether a project is none MSBuild loads, its own text naming its files: a shared or a Docker Compose project.</summary>
    private static bool IsReadAsText(string project) => SharedProjects.Is(project) || Containers.ContainerConfigurations.IsComposeProject(project);

    /// <summary>A project's files as Find in Files searches them: its own, one nested in its folder left to itself, and those it
    /// holds from elsewhere, which of one unloaded are not known; one read as text's (<see cref="IsReadAsText"/>) those it
    /// names. None for one the folder has no more.</summary>
    private IEnumerable<string> FilesOf(string path) =>
        IsReadAsText(path) ? NamedIn(path)
        : session.Workspace?.Projects.FirstOrDefault(p => p.Path == path) is not { } project ? []
        : session.Unloaded.Contains(path) ? FolderWalk.ProjectFiles(project)
        : FolderWalk.ProjectFiles(project).Concat(FolderWalk.HeldBeside([project], project.Folder, built: true));

    /// <summary>The files a shared project's items file, or a Docker Compose project, names, read as the search reads them.</summary>
    private static IEnumerable<string> NamedIn(string project)
    {
        foreach (Passenger.Host.EvaluatedItem item in SharedProjects.Is(project) ? SharedProjects.ItemsOf(SharedProjects.ItemsFileOf(project)) : Containers.ContainerConfigurations.ItemsOf(project))
        {
            if (File.Exists(item.Path))
            {
                yield return item.Path;
            }
        }
    }

    /// <summary>The files a scope searches: the project's (<see cref="FilesOf"/>), the directory's, a named scope's, or every
    /// file of the folder, with those its projects hold that the walk passes over (<see cref="FolderWalk.HeldBeside"/>: a
    /// linked file from elsewhere, a package's); each passing the mask.</summary>
    private SearchPlace Place(SearchScope scope)
    {
        FileMask? mask = FileMask.Parse(scope.Mask);
        SearchPlace Named(IEnumerable<string> files) => new(false, [], true, [], files, mask);
        switch (scope.Kind)
        {
            case SearchScopeKind.Project:
                return Named(scope.Project is { } project ? FilesOf(project) : []);
            case SearchScopeKind.Directory when !string.IsNullOrWhiteSpace(scope.Directory):
                string directory = PathNames.Canonical(Path.IsPathRooted(scope.Directory) ? scope.Directory : Path.Combine(Folder!, scope.Directory));
                return new SearchPlace(false, [directory], scope.Recursive, [], [], mask);
            case SearchScopeKind.Directory:
                return Named([]);
            case SearchScopeKind.Scope:
                return scope.Named switch
                {
                    RecentlyViewedScope => Named([.. session.RecentFiles]),
                    OpenFilesScope => Named([.. Editors.Documents.Select(d => d.Path)]),
                    CurrentFileScope => Named(Editors.Active?.FilePath is { } shown ? [shown] : []),
                    { } named when session.ChosenScope is { } chosen && chosen.Name == named =>
                        new SearchPlace(false, chosen.Folders, true, [], chosen.Files.Concat(chosen.Projects.Select(FilesOf).ToList().SelectMany(f => f)), mask),
                    _ => Named([]),
                };
            default:
                return SearchPlace.Everything(mask, FolderWalk.HeldBeside(Projects, session.Index.Root ?? Folder!));
        }
    }

    /// <summary>The popup's Replace All, once confirmed: every match in its scope replaced, those past the list's limit
    /// found first, but in a file it leaves (<see cref="FilesFound.Unreplaceable"/>), said in the status bar, and the
    /// popup's search run again over what is left.</summary>
    private async Task ReplaceAllAsync(Navigation.FindInFilesPopup popup, (SearchQuery Query, string Replacement, FilesFound Found) asked)
    {
        FilesFound found = asked.Found;
        ProjectSession searched = session;
        if (found.Matches.Count >= FileSearch.MostMatches)
        {
            (FilesFound? every, Words? why) = await FindEveryMatchAsync(asked.Query, popup.Scope, CancellationToken.None);
            if (every is null)
            {
                status.Text = why;
                return;
            }
            found = every;
        }
        List<(string Path, Words Why)> readOnly = ReadOnlyIn(found);
        Words? left = FilesReplaced.Listed([.. found.Unreplaceable, .. readOnly], Path.GetFileName);
        List<SearchMatch> replacing = [.. found.Replaceable.Where(m => !readOnly.Any(r => r.Path == m.Path))];
        if (replacing.Count == 0)
        {
            status.Text = WindowWords.NothingReplacedLeft(left ?? Words.Verbatim(string.Empty));
            return;
        }
        Words what = FilesReplaced.Said(replacing);
        bool deletes = asked.Replacement.Length == 0;
        Words question = (deletes, left) switch
        {
            (true, null) => WindowWords.DeleteMatchesAsked(what),
            (true, _) => WindowWords.DeleteMatchesAskedLeaving(what, left),
            (false, null) => WindowWords.ReplaceAsked(what, asked.Replacement),
            (false, _) => WindowWords.ReplaceAskedLeaving(what, asked.Replacement, left),
        };
        if (await ConfirmAsync(ActionTitles.ReplaceInFiles.TrimmedEnd('…'), question, deletes ? Passenger.App.Vcs.VcsWords.DeleteAnswer : Navigation.NavigationWords.ReplaceAll, null, lasting: false)
            // Answered once another folder is open, it was asked of files that are no more this window's.
            && session == searched)
        {
            FilesReplaced done = await ReplaceInFilesAsync(asked.Query, asked.Replacement, found);
            IReadOnlyList<SearchMatch> replaced = done.Replaced(found.Matches);
            Words? refused = done.NotReplaced(Path.GetFileName);
            status.Text = ((IEnumerable<Words>)[replaced.Count > 0 ? WindowWords.Replaced(FilesReplaced.Said(replaced)) : WindowWords.NothingReplaced, .. done.Converted,
                .. refused is null ? [] : new[] { refused }]).Aggregate(Clauses.Then);
            await popup.SearchAsync();
        }
    }

    /// <summary>Replaces a query's matches where Find in Files found them, as one command of Undo and one change set of Local
    /// History named for it: an open file's matches alone, so its carets and folds stay put; a closed one written off the
    /// window's thread in its encoding (UTF-8 when that cannot hold the replacement, said), answered for once it has landed.
    /// A file refused (read-only on disk, by where it lies or in the editor, access denied, held past the save's wait), one a
    /// regex ran too long in, or one edited while it was searched is left as it was and named with why; the rest are replaced.</summary>
    public async Task<FilesReplaced> ReplaceInFilesAsync(SearchQuery query, string replacement, FilesFound found)
    {
        SearchPattern pattern = SearchPattern.For(query, TextSearch.Apart);
        List<(string Path, TextSnapshot? Open)> files = [];
        List<(string Path, Words Why)> readOnly = ReadOnlyIn(found);
        List<(string Path, Words Why)> refused = [.. found.Unreplaceable, .. readOnly];
        foreach (string path in found.Replaceable.Select(m => m.Path).Distinct())
        {
            OpenDocument? open = Editors.Find(path);
            // A preview's or a workbook's tab holds no text of the file's to replace in, and its bytes are no text.
            if (open is not { HoldsText: false } && !readOnly.Any(r => r.Path == path))
            {
                files.Add((path, open?.Text.Snapshot));
            }
        }
        // Over what another program holds (Godot's editor's unsaved scene) only as the person lets it, asked before any file changes.
        if (files.Count > 0 && await Editors.ClearAsync([.. files.Select(f => f.Path)]) is { } held)
        {
            return new FilesReplaced([], [.. refused, .. files.Select(f => (f.Path, held))]);
        }
        List<FileSearch.Replacing> planned = await BackgroundWork.Run(() => files.Select(f => FileSearch.Plan(f.Path, f.Open, pattern, replacement)).ToList());
        List<(string Path, Words? Note)> written = [];
        Words name = FilesReplaced.Title(query, replacement);
        using History.LocalHistory.Activity? activity = session.LocalHistory?.During(name.English);
        IReadOnlyList<(string Path, Exception Refused)> unlanded;
        using (CommandHistory.Recording recording = Editors.Commands.Record(name))
        {
            List<FileSearch.Replacing> closed = [];
            foreach (FileSearch.Replacing plan in planned)
            {
                if (plan.Why is { } why)
                {
                    refused.Add((plan.Path, why));
                }
                else if (plan.Searched is { } searched)
                {
                    if (Editors.Find(plan.Path) is not { HoldsText: true } open || !ReferenceEquals(open.Text.Snapshot, searched))
                    {
                        refused.Add((plan.Path, FileSearch.ChangedWhy));
                    }
                    else if (plan.Edits.Count > 0)
                    {
                        open.Text.BreakUndoGroup();
                        open.Text.Edit(plan.Edits, open.Selections, TextEditing.MapThrough(open.Selections, plan.Edits));
                        open.Text.BreakUndoGroup();
                    }
                }
                else if (plan is { Closed: not null, After: not null })
                {
                    closed.Add(plan);
                }
            }
            recording.TakeOpen();
            // From here Local History names only the replace's own writes, not what is saved meanwhile.
            activity?.Dispose();
            List<FileSearch.Written> writes = closed.Count == 0 ? [] : await Editors.Commands.InTurnAsync(name, [.. closed.Select(c => c.Path)], wrote =>
            {
                using IDisposable? own = activity?.Own();
                List<FileSearch.Written> made = [];
                foreach (FileSearch.Replacing plan in closed)
                {
                    if (FileSearch.Write(plan) is { } write)
                    {
                        made.Add(write);
                    }
                    wrote(plan.Path);
                }
                return made;
            });
            foreach (FileSearch.Written write in writes)
            {
                if (write.Refused is { } why)
                {
                    refused.Add((write.Path, why));
                }
                else if (write is { Before: { } before, After: { } after })
                {
                    recording.Wrote(write.Path, before, after);
                    written.Add((write.Path, write.Converted));
                }
            }
            unlanded = await EditorArea.LandedAsync(written.Select(w => w.Path), waiting => status.Text = waiting);
            foreach ((string path, _) in unlanded)
            {
                recording.Unwritten(path);
            }
        }
        refused.AddRange(unlanded.Select(u => (u.Path, FileSearch.Refusal(u.Refused))));
        return new FilesReplaced([.. written.Where(w => !unlanded.Any(u => u.Path == w.Path)).Select(w => w.Note).OfType<Words>()], refused) { Named = activity };
    }

    /// <summary>The files of a search's matches to replace that Replace in Files leaves as they are whatever the replacement,
    /// each with why: read-only by where it lies, open or not, a package's naming the package (<see cref="ReadOnlyFiles.Why"/>),
    /// or in its tab. A tab holding no text of its file is passed over.</summary>
    private List<(string Path, Words Why)> ReadOnlyIn(FilesFound found)
    {
        List<(string Path, Words Why)> left = [];
        foreach (string path in found.Replaceable.Select(m => m.Path).Distinct())
        {
            OpenDocument? open = Editors.Find(path);
            if (open is not { HoldsText: false } && (ReadOnlyFiles.Why(path) ?? (open is { IsReadOnly: true } ? FileSearch.ReadOnlyWhy : null)) is { } why)
            {
                left.Add((path, why));
            }
        }
        return left;
    }

    /// <summary>Recent Files (Ctrl+,): the files opened last, the latest first, narrowed as a name is typed, a query
    /// console's by its connection's name too, which it shows in its folder's place; a file opens where its caret was
    /// left. Its Show edited only lists the files edited, the latest first, which is what Recently Changed Files opens it on.</summary>
    public Navigation.SymbolPopup ShowRecentFiles(bool editedOnly = false)
    {
        string root = Folder ?? string.Empty;
        bool edited = editedOnly;
        Navigation.SymbolPopup popup = new(ActionTitles.RecentFiles, WindowWords.RecentFilesPlaceholder, (query, _) =>
        {
            IEnumerable<string> listed = edited ? session.Navigation.EditedFiles.Where(p => p != Editors.Active?.FilePath) : session.RecentFiles.Skip(Editors.ActiveFile is null ? 0 : 1);
            if (query.Trim().Length > 0)
            {
                listed = listed.Where(p => FuzzyMatch.Score(query.Trim(), Path.GetFileName(p)) is not null
                    || ConnectionOfConsole(p) is { } connection && FuzzyMatch.Score(query.Trim(), connection) is not null);
            }
            return Task.FromResult<IReadOnlyList<Navigation.SymbolRow>>([.. listed.Select(p =>
                Navigation.SymbolRow.OfFile(p, ConnectionOfConsole(p) ?? Path.GetDirectoryName(PathNames.Shown(p, root)), new TextPosition(0, 0)))]);
        }, option: (WindowWords.ShowEditedOnly, editedOnly), nothingYet: () =>
        {
            string shown = Editors.Active is null ? "none" : "shown";
            return edited ? WindowWords.NoRecentEdit(shown) : WindowWords.NoRecentFile(shown);
        });
        popup.OptionChanged += (_, on) => edited = on;
        popups.Show(popup, row =>
        {
            if (row is not null)
            {
                OpenFile(row.Path, Navigation.OpenedAs.Whole);
            }
        });
        return popup;
    }

    /// <summary>The name of the connection a query console runs against, told apart from another of its name; null for any other file.</summary>
    private string? ConnectionOfConsole(string path) =>
        database?.ConsoleOf(path)?.Connection is { } id ? database.Find(id)?.Named.Shown : null;

    /// <summary>Find in Files for an agent: a query's matches in a scope under its mask, as the popup searches them, at most
    /// the list's limit.</summary>
    public Task<FilesFound> FindInFilesAsync(SearchQuery query, SearchScope scope, CancellationToken cancellation) =>
        SearchFiles(query, scope, cancellation, FileSearch.MostMatches);

    /// <summary>Every match of a query in a scope, past the list's limit, as Replace All and an agent's replace_in_files
    /// replace them, each kept without its line's text: found off the window's thread while the window's work says so,
    /// which Stop ends as <paramref name="cancel"/> does. Null with why when Stop ended it or another such find is under way.</summary>
    public async Task<(FilesFound? Found, Words? Why)> FindEveryMatchAsync(SearchQuery query, SearchScope scope, CancellationToken cancel)
    {
        if (work.Begin(AppActions.ReplaceInFiles, WindowWords.FindingEveryMatch) is not { } finding)
        {
            return (null, work.Busy(AppActions.ReplaceInFiles));
        }
        using (finding)
        {
            using CancellationTokenSource stopping = CancellationTokenSource.CreateLinkedTokenSource(cancel, finding.Stopping);
            try
            {
                if (holdFindEvery is { } hold)
                {
                    holdFindEvery = null;
                    hold.Reached.TrySetResult();
                    await hold.Until.WaitAsync(stopping.Token);
                }
                return (await SearchFiles(query, scope, stopping.Token, int.MaxValue, lines: false), null);
            }
            catch (OperationCanceledException) when (finding.IsStopped)
            {
                return (null, WindowWords.FindingEveryMatchStopped);
            }
        }
    }

    /// <summary>The next find of every match (<see cref="FindEveryMatchAsync"/>) waits until <paramref name="until"/> has
    /// ended, or it is stopped, before it searches, as a large folder keeps it, for a test of what goes on meanwhile: done
    /// once it is waiting.</summary>
    public Task HoldNextFindEvery(Task until)
    {
        TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        holdFindEvery = (until, reached);
        return reached.Task;
    }

    /// <summary>The solution's text as Search Everywhere searches it, stopping at <paramref name="most"/> matches.</summary>
    private async Task<FilesFound> SearchEverywhereAsync(SearchQuery query, int most, CancellationToken cancellation)
    {
        if (holdEverywhere is { } hold)
        {
            holdEverywhere = null;
            hold.Reached.TrySetResult();
            await hold.Until.WaitAsync(cancellation);
        }
        return await SearchFiles(query, EverywhereScope, cancellation, most);
    }

    /// <summary>Search Everywhere's next search of the text waits until <paramref name="until"/> has ended, or a key gives it
    /// up, before it reads a file, as a large folder keeps it, for a test of what its popup says meanwhile: done once it is
    /// waiting.</summary>
    public Task HoldNextEverywhereSearch(Task until)
    {
        TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        holdEverywhere = (until, reached);
        return reached.Task;
    }

    private Task<FilesFound> SearchFiles(SearchQuery query, SearchScope scope, CancellationToken cancellation, int most, bool lines = true,
        Action<IReadOnlyList<SearchMatch>>? came = null)
    {
        return FileSearch.FindAsync(session.Index.Root ?? Folder!, session.Index.Files, Place(scope), query, Editors.Texts(), cancellation, most, lines, came);
    }
}
