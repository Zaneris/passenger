using Avalonia.Platform.Storage;
using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>The Solution view's edits to the solution itself: New Solution Folder, Existing Project and Existing Item
/// into a solution folder (or a folder or project into the solution), a folder's Rename, and Remove of a folder (with
/// all it holds, once asked) or of a file it lists. Each changes the .sln or .slnx through <see cref="SolutionEdits"/>,
/// and the Explorer, Build, Run and the language server read the solution again.</summary>
public partial class MainWindow
{
    /// <summary>Asks the person for files (Open Solution, Open File, Existing Project, Existing Item, Compare With, an
    /// Aspire AppHost's file input), by a title, the types it takes (any file with none) and whether it takes several, in
    /// the system's own dialog, in the open folder or, with none, beside the folder opened last.</summary>
    public Func<Words, IReadOnlyList<FilePickerFileType>?, bool, Task<IReadOnlyList<string>>> PickFiles
    {
        get => pickFiles ?? PickFilesAsync;
        set => pickFiles = value;
    }

    private Func<Words, IReadOnlyList<FilePickerFileType>?, bool, Task<IReadOnlyList<string>>>? pickFiles;

    private Task<IReadOnlyList<string>> PickFilesAsync(Words title, IReadOnlyList<FilePickerFileType>? types, bool several) =>
        Pickers.FilesAsync(this, title, Folder ?? BesideLast(), types, several);

    /// <summary>New Solution Folder: a folder in a solution folder (by its path in the solution), or at the solution's
    /// top with none, one command of Undo. Null once made, else why not.</summary>
    public async Task<Words?> AddSolutionFolderAsync(string? parent, string name)
    {
        Words? problem = await EditSolutionAsync(file => SolutionEdits.AddFolder(file, parent, name), WindowWords.SolutionFolderAdded(name),
            WindowWords.AddSolutionFolderCommand(name));
        if (problem is null)
        {
            Explorer.RevealSolutionFolder($"{parent ?? "/"}{name}/");
        }
        return problem;
    }

    /// <summary>Renames a solution folder, which stays open if it was, one command of Undo.</summary>
    public async Task<Words?> RenameSolutionFolderAsync(string path, string name)
    {
        string renamed = $"{path[..(path.TrimEnd('/').LastIndexOf('/') + 1)]}{name}/";
        bool open = Explorer.Tree.Rows.Any(r => r.SolutionPath == path && r.Kind == NodeKind.SolutionFolder && r.IsExpanded);
        Words? problem = await EditSolutionAsync(file => SolutionEdits.RenameFolder(file, path, name), WindowWords.SolutionFolderRenamed(FolderName(path), name),
            WindowWords.RenameCommand(FolderName(path), name));
        if (problem is null)
        {
            Explorer.RevealSolutionFolder(renamed, open);
        }
        return problem;
    }

    /// <summary>Remove on a solution folder: once the person agrees to what goes with it (its projects, the folders and
    /// files in it), all of it leaves the solution, and its projects the solution filter open, as one command Undo takes
    /// back whole; every file stays on disk.</summary>
    public async Task<bool> RemoveSolutionFolderAsync(string path)
    {
        if (Solution is not { } solution || FindFolder(solution.Entries, path) is not { } removing)
        {
            return false;
        }
        List<SolutionEntry> under = [.. Under(removing)];
        List<Words> going = [];
        Name(under.OfType<ProjectModel>(), "project");
        Name(under.OfType<SolutionFolder>(), "folder");
        Name(under.OfType<SolutionItem>(), "file");
        Words question = going.Count == 0
            ? WindowWords.RemoveEmptySolutionFolderAsked(removing.Name, solution.Name)
            : WindowWords.RemoveSolutionFolderAsked(removing.Name, solution.Name, Plural.Listed(going));
        if (!await ConfirmAsync(WindowWords.RemoveSolutionFolderTitle, question, Passenger.App.Vcs.VcsWords.RemoveAnswer, null, lasting: false))
        {
            return false;
        }
        return await EditSolutionAsync(file => SolutionEdits.RemoveFolder(file, path), WindowWords.SolutionFolderRemoved(removing.Name, solution.Name),
            WindowWords.RemoveSolutionFolderCommand(removing.Name), [.. under.OfType<ProjectModel>().Select(p => p.Path)]) is null;

        void Name(IEnumerable<SolutionEntry> entries, string kind)
        {
            List<string> names = [.. entries.Select(e => e is ProjectModel project ? project.Shown : e.Name).Order(StringComparer.OrdinalIgnoreCase)];
            if (names.Count > 0)
            {
                going.Add(WindowWords.SolutionEntriesNamed(kind, names.Count, Plural.Listed(Words.Names(names))));
            }
        }
    }

    /// <summary>Takes a file out of the solution folder that lists it, one command of Undo; the file stays on disk.</summary>
    public async Task<bool> RemoveSolutionItemAsync(string holder, string path)
    {
        string name = Path.GetFileName(path);
        if (!await ConfirmAsync(WindowWords.RemoveItemTitle, WindowWords.RemoveItemAsked(name, FolderName(holder)), Passenger.App.Vcs.VcsWords.RemoveAnswer, null, lasting: false))
        {
            return false;
        }
        return await EditSolutionAsync(file => SolutionEdits.RemoveFile(file, holder, path), WindowWords.ItemRemoved(name, FolderName(holder)),
            WindowWords.RemoveItemCommand(name)) is null;
    }

    /// <summary>Add Existing Project: the projects the person picks, put in a solution folder, or at the solution's top
    /// with none, and in the solution filter open, as one command Undo takes back whole.</summary>
    public async Task AddExistingProjectsAsync(string? into)
    {
        IReadOnlyList<string> picked = await PickFiles(into is null ? WindowWords.AddExistingProjectToSolution : WindowWords.AddExistingProjectToFolder(FolderName(into)),
            [Pickers.Type(WindowWords.Projects, ["*.csproj", "*.fsproj", "*.vbproj", "*" + DatabaseProjects.Extension, "*" + SharedProjects.Extension])], true);
        if (picked.Count == 0)
        {
            return;
        }
        using CommandHistory.Recording recording = Editors.Commands.RecordWrites(WindowWords.AddExistingProjectCommand(Plural.Listed(Words.Names(picked.Select(Path.GetFileNameWithoutExtension).OfType<string>()))));
        Explorer.RevealAdded(into, await AddEachAsync(picked, (solution, project) => SolutionEdits.AddProject(solution, into, project), Path.GetFileNameWithoutExtension, recording, projects: true));
    }

    /// <summary>On the line of a .slnx that lists a project its build leaves out unsaid, the fix Show Fixes and Refactorings and an
    /// agent's code_fixes find: the solution says that the project is built, one command of Undo.</summary>
    private IReadOnlyList<CSharp.EditorFix> PassedOverFixes(Workspace.OpenDocument file, int offset)
    {
        if (Solution is not { PassedOver.Count: > 0 } solution || !PathNames.Same(solution.Path, file.Path))
        {
            return [];
        }
        int line = file.Text.Snapshot.GetPosition(offset).Line;
        ProjectSession at = session;
        return [.. solution.PassedOver.Where(p => p.At.Line == line).Select(p =>
        {
            string name = Path.GetFileNameWithoutExtension(p.Project);
            return new CSharp.EditorFix(WindowWords.BuildWithSolution(name), ProjectWords.NotBuiltWithSolution(project: name, solution: Path.GetFileName(solution.Path)), new Text.TextRange(offset, 0), string.Empty)
            {
                Elsewhere = async (_, _) => at != session ? CSharp.RefactorOutcome.Refused(Refusals.SolutionClosed)
                    : await EditSolutionAsync(written => SolutionEdits.BuildProject(written, p.Project), WindowWords.BuiltWithSolution(name), WindowWords.BuildWithSolution(name)) is { } refused
                        ? CSharp.RefactorOutcome.Refused(refused) : new CSharp.RefactorOutcome(WindowWords.BuiltWithSolution(name), null, [new CSharp.RefactoredFile(solution.Path, CSharp.RefactoredChange.Changed, [])], []),
            };
        })];
    }

    /// <summary>Add Existing Item: the files the person picks, listed in a solution folder, as one command Undo takes back
    /// whole.</summary>
    public async Task AddExistingItemsAsync(string into)
    {
        IReadOnlyList<string> picked = await PickFiles(WindowWords.AddExistingItemTo(FolderName(into)), null, true);
        if (picked.Count == 0)
        {
            return;
        }
        using CommandHistory.Recording recording = Editors.Commands.RecordWrites(WindowWords.AddExistingItemCommand(Plural.Listed(Words.Names(picked.Select(Path.GetFileName).OfType<string>()))));
        Explorer.RevealAdded(into, await AddEachAsync(picked, (solution, file) => SolutionEdits.AddFile(solution, into, file), Path.GetFileName, recording));
    }

    /// <summary>Adds each path picked, then, once the solution's file has landed, reads the solution once: those added, in
    /// order, the status bar saying what was added (and <paramref name="besides"/>, what else was done with it) or why one
    /// was not. Projects go in the solution filter open too; the files it writes are watched first by a command's recording,
    /// for its undo.</summary>
    private async Task<IReadOnlyList<string>> AddEachAsync(IReadOnlyList<string> picked, Func<string, string, Words?> add, Func<string, string> named,
        CommandHistory.Recording recording, bool projects = false, Words? besides = null)
    {
        if (Solution is not { } solution || picked.Count == 0)
        {
            return [];
        }
        // Reopened, the filter would leave out a project it does not list.
        string? filter = projects ? session.Workspace?.Filter?.Path : null;
        string[] writing = filter is null ? [solution.Path] : [solution.Path, filter];
        List<string> added = [];
        List<Words> refused = [];
        if (await ChangeFileAsync(writing, () =>
        {
            foreach (string path in picked.Select(PathNames.Canonical))
            {
                if (Change(() => add(solution.Path, path), solution.Name) is { } problem)
                {
                    refused.Add(problem);
                    continue;
                }
                added.Add(path);
                if (filter is not null && Change(() => SolutionEdits.AddToFilter(filter, path), Path.GetFileName(filter)) is { } unfiltered)
                {
                    refused.Add(unfiltered);
                }
            }
            return null;
        }, recording) is { } unwritten)
        {
            added.Clear();
            refused = [WindowWords.SolutionNotChanged(solution.Name, unwritten)];
        }
        if (added.Count > 0)
        {
            ReloadSolution();
            Words adding = WindowWords.AddedTo(Plural.Listed(Words.Names(added.Select(named))), solution.Name);
            refused.Insert(0, besides is null ? adding : Clauses.Then(adding, besides));
        }
        status.Text = Joined(refused) ?? string.Empty;
        return added;
    }

    /// <summary>Makes one change to the open solution's file and, once it has landed, reads the solution again: null when it
    /// was made, else why not, which the status bar says too. The projects it takes out (<paramref name="leaving"/>) leave
    /// the solution filter open too, both files changed in one command Undo takes back whole, named
    /// <paramref name="command"/>, or in the command given (<paramref name="into"/>).</summary>
    private async Task<Words?> EditSolutionAsync(Func<string, Words?> edit, Words done, Words command, IReadOnlyCollection<string>? leaving = null,
        CommandHistory.Recording? into = null)
    {
        if (Solution is not { } solution)
        {
            return Refusals.NoSolution;
        }
        // Opened again, the filter would name a project the solution no longer has.
        string? filter = leaving is not null && session.Workspace?.Filter is { } open && leaving.Any(open.Projects.Contains) ? open.Path : null;
        string[] writing = filter is null ? [solution.Path] : [solution.Path, filter];
        Words? edited = null;
        Words? unfiltered = null;
        Words? Write()
        {
            edited = Change(() => edit(solution.Path), solution.Name);
            unfiltered = edited is null && filter is not null ? Change(() => SolutionEdits.RemoveFromFilter(filter, leaving!), Path.GetFileName(filter)) : null;
            return edited;
        }
        Words? refused = await ChangeFileAsync(command, writing, Write, into);
        // The edit's own refusal says itself; the disk's is said as the solution's.
        Words? problem = refused is null || refused == edited ? refused : WindowWords.SolutionNotChanged(solution.Name, refused);
        if (problem is null)
        {
            ReloadSolution();
        }
        status.Text = (problem ?? (unfiltered is null ? done : Clauses.Then(done, unfiltered)));
        return problem;
    }

    private static Words? Change(Func<Words?> edit, string solution)
    {
        try
        {
            return edit();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            return WindowWords.SolutionNotChanged(solution, RefusedException.Of(error));
        }
    }

    /// <summary>Run Unit Tests on projects or solution folders in the Solution view: the tests of the test projects
    /// among them, as found once the run's build has ended.</summary>
    private void RunProjectTests(IReadOnlyList<string> projects, Words what, Testing.TestWay way)
    {
        HashSet<string> chosen = new(projects, StringComparer.Ordinal);
        RunMatching(way, m => m.ProjectPath is { } project && chosen.Contains(project),
            unfound => unfound is null ? Testing.TestingWords.NoneFoundIn(what) : Testing.TestingWords.NoneFoundInWhy(what, unfound));
    }

    private static SolutionFolder? FindFolder(IEnumerable<SolutionEntry> entries, string path)
    {
        foreach (SolutionFolder candidate in entries.OfType<SolutionFolder>())
        {
            if (candidate.Path == path)
            {
                return candidate;
            }
            if (path.StartsWith(candidate.Path, StringComparison.Ordinal) && FindFolder(candidate.Children, path) is { } inside)
            {
                return inside;
            }
        }
        return null;
    }

    private static IEnumerable<SolutionEntry> Under(SolutionFolder parent) =>
        parent.Children.SelectMany(c => c is SolutionFolder inner ? Under(inner).Prepend(c) : [c]);

    /// <summary>A solution folder's own name, from its path in the solution.</summary>
    private static string FolderName(string path) => path.Split('/', StringSplitOptions.RemoveEmptyEntries)[^1];
}
