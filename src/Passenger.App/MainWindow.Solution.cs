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

    private async Task<IReadOnlyList<string>> PickFilesAsync(Words title, IReadOnlyList<FilePickerFileType>? types, bool several)
    {
        IReadOnlyList<IStorageFile> picked = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title.Shown,
            AllowMultiple = several,
            SuggestedStartLocation = await StorageProvider.TryGetFolderFromPathAsync(Folder ?? BesideLast()),
            FileTypeFilter = types,
        });
        return [.. picked.Select(f => f.TryGetLocalPath()).OfType<string>()];
    }

    /// <summary>New Solution Folder: a folder in a solution folder (by its path in the solution), or at the solution's
    /// top with none. Null once made, else why not.</summary>
    public async Task<string?> AddSolutionFolderAsync(string? parent, string name)
    {
        string? problem = await EditSolutionAsync(file => SolutionEdits.AddFolder(file, parent, name), $"Added solution folder {name}");
        if (problem is null)
        {
            Explorer.RevealSolutionFolder($"{parent ?? "/"}{name}/");
        }
        return problem;
    }

    /// <summary>Renames a solution folder, which stays open if it was.</summary>
    public async Task<string?> RenameSolutionFolderAsync(string path, string name)
    {
        string renamed = $"{path[..(path.TrimEnd('/').LastIndexOf('/') + 1)]}{name}/";
        bool open = Explorer.Tree.Rows.Any(r => r.SolutionPath == path && r.Kind == NodeKind.SolutionFolder && r.IsExpanded);
        string? problem = await EditSolutionAsync(file => SolutionEdits.RenameFolder(file, path, name), $"Renamed solution folder {FolderName(path)} to {name}");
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
        List<string> going = [];
        Name(under.OfType<ProjectModel>(), "project");
        Name(under.OfType<SolutionFolder>(), "solution folder");
        Name(under.OfType<SolutionItem>(), "file");
        string question = going.Count == 0
            ? $"Remove the empty solution folder {removing.Name} from {solution.Name}?"
            : $"Remove the solution folder {removing.Name} from {solution.Name}, and with it {Plural.Listed(going)}? Their files stay on disk.";
        if (!await Confirm("Remove Solution Folder", question, "Remove"))
        {
            return false;
        }
        return await EditSolutionAsync(file => SolutionEdits.RemoveFolder(file, path), $"Removed solution folder {removing.Name} from {solution.Name}",
            [.. under.OfType<ProjectModel>().Select(p => p.Path)], $"Remove Solution Folder {removing.Name}") is null;

        void Name(IEnumerable<SolutionEntry> entries, string kind)
        {
            List<string> names = [.. entries.Select(e => e.Name).Order(StringComparer.OrdinalIgnoreCase)];
            if (names.Count > 0)
            {
                going.Add($"the {Plural.Noun(names.Count, kind)} {Plural.Listed(names)}");
            }
        }
    }

    /// <summary>Takes a file out of the solution folder that lists it; the file stays on disk.</summary>
    public async Task<bool> RemoveSolutionItemAsync(string holder, string path)
    {
        string name = Path.GetFileName(path);
        if (!await Confirm("Remove Item", $"Remove {name} from the solution folder {FolderName(holder)}? The file stays on disk.", "Remove"))
        {
            return false;
        }
        return await EditSolutionAsync(file => SolutionEdits.RemoveFile(file, holder, path), $"Removed {name} from {FolderName(holder)}") is null;
    }

    /// <summary>Add Existing Project: the projects the person picks, put in a solution folder, or at the solution's top
    /// with none, and in the solution filter open, as one command Undo takes back whole.</summary>
    public async Task AddExistingProjectsAsync(string? into)
    {
        IReadOnlyList<string> picked = await PickFiles(into is null ? WindowWords.AddExistingProjectToSolution : WindowWords.AddExistingProjectToFolder(FolderName(into)),
            [new FilePickerFileType(WindowWords.Projects.Shown) { Patterns = ["*.csproj", "*.fsproj", "*.vbproj", "*" + SharedProjects.Extension] }], true);
        if (picked.Count == 0)
        {
            return;
        }
        using CommandHistory.Recording recording = Editors.Commands.RecordWrites($"Add Existing Project {Plural.Listed([.. picked.Select(Path.GetFileNameWithoutExtension).OfType<string>()])}");
        if (await AddEachAsync(picked, (solution, project) => SolutionEdits.AddProject(solution, into, project), Path.GetFileNameWithoutExtension, recording, projects: true) is { } last)
        {
            Reveal(into, last);
        }
    }

    /// <summary>Add Existing Item: the files the person picks, listed in a solution folder.</summary>
    public async Task AddExistingItemsAsync(string into)
    {
        IReadOnlyList<string> picked = await PickFiles(WindowWords.AddExistingItemTo(FolderName(into)), null, true);
        if (await AddEachAsync(picked, (solution, file) => SolutionEdits.AddFile(solution, into, file), Path.GetFileName) is { } last)
        {
            Reveal(into, last);
        }
    }

    /// <summary>Adds each path picked, then, once the solution's file has landed, reads the solution once: the last one
    /// added, or null with none, the status bar saying what was added (and <paramref name="besides"/>, what else was done
    /// with it) or why one was not. Projects go in the solution filter open too; the files it writes are watched first by a
    /// command's recording, for its undo.</summary>
    private async Task<string?> AddEachAsync(IReadOnlyList<string> picked, Func<string, string, string?> add, Func<string, string> named,
        CommandHistory.Recording? recording = null, bool projects = false, string? besides = null)
    {
        if (Solution is not { } solution || picked.Count == 0)
        {
            return null;
        }
        // Reopened, the filter would leave out a project it does not list.
        string? filter = projects ? session.Workspace?.Filter?.Path : null;
        string[] writing = filter is null ? [solution.Path] : [solution.Path, filter];
        List<string> added = [];
        List<string> refused = [];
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
            refused = [$"{solution.Name} could not be changed: {unwritten}"];
        }
        if (added.Count > 0)
        {
            ReloadSolution();
            refused.Insert(0, $"Added {Plural.Listed([.. added.Select(named)])} to {solution.Name}{(besides is null ? string.Empty : $"; {besides}")}");
        }
        status.Text = string.Join("; ", refused);
        return added.LastOrDefault();
    }

    /// <summary>Shows what was just added: in its solution folder, opened, or at the solution's top.</summary>
    private void Reveal(string? into, string added)
    {
        if (into is null)
        {
            Explorer.Reveal(added);
            return;
        }
        Explorer.RevealSolutionFolder(into, child: added);
    }

    /// <summary>Makes one change to the open solution's file and, once it has landed, reads the solution again: null when it
    /// was made, else why not, which the status bar says too. The projects it takes out (<paramref name="leaving"/>) leave
    /// the solution filter open too, both files changed in one command Undo takes back whole, named
    /// <paramref name="command"/>, or in the command given (<paramref name="into"/>).</summary>
    private async Task<string?> EditSolutionAsync(Func<string, string?> edit, string done, IReadOnlyCollection<string>? leaving = null, string? command = null,
        CommandHistory.Recording? into = null)
    {
        if (Solution is not { } solution)
        {
            return Refusals.NoSolution.Shown;
        }
        // Opened again, the filter would name a project the solution no longer has.
        string? filter = leaving is not null && session.Workspace?.Filter is { } open && leaving.Any(open.Projects.Contains) ? open.Path : null;
        string[] writing = filter is null ? [solution.Path] : [solution.Path, filter];
        string? edited = null;
        string? unfiltered = null;
        string? Write()
        {
            edited = Change(() => edit(solution.Path), solution.Name);
            unfiltered = edited is null && filter is not null ? Change(() => SolutionEdits.RemoveFromFilter(filter, leaving!), Path.GetFileName(filter)) : null;
            return edited;
        }
        string? refused = await (command is null ? ChangeFileAsync(writing, Write, into) : ChangeFileAsync(command, writing, Write, into));
        // The edit's own refusal says itself; the disk's is said as the solution's.
        string? problem = refused is null || refused == edited ? refused : $"{solution.Name} could not be changed: {refused}";
        if (problem is null)
        {
            ReloadSolution();
        }
        status.Text = problem ?? (unfiltered is null ? done : $"{done}; {unfiltered}");
        return problem;
    }

    private static string? Change(Func<string?> edit, string solution)
    {
        try
        {
            return edit();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            return $"{solution} could not be changed: {error.Message}";
        }
    }

    /// <summary>Run Unit Tests on projects or solution folders in the Solution view: the tests of the test projects
    /// among them, as found once the run's build has ended.</summary>
    private void RunProjectTests(IReadOnlyList<string> projects, Words what, bool debug, bool cover = false)
    {
        HashSet<string> chosen = new(projects, StringComparer.Ordinal);
        RunTests(() => session.Tests.RunMatchingAsync(Folder!, m => m.ProjectPath is { } project && chosen.Contains(project),
            unfound => unfound is null ? Testing.TestingWords.NoneFoundIn(what) : Testing.TestingWords.NoneFoundInWhy(what, unfound), debug, cover));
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
