using Avalonia.Controls;
using Avalonia.Input.Platform;
using Passenger.App.Explorer;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Workspace;
using E = Passenger.Editor.EditorActions;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>The Explorer's actions: a row's menu is the window's actions run on the row it opened on
/// (<see cref="ActionContext.ExplorerRow"/>), as a tab's menu runs them on its tab, and its keys are the keymap's, run
/// on the row chosen while the Explorer has them. One key runs two actions told apart by where it is pressed, so the
/// editor's own Cut, Copy, Paste, Delete, Undo and Redo act on the Explorer's rows (Rider's $Cut, $Delete and the rest;
/// MainWindow.FileMoves.cs), Rename renames a row (RenameElement), and the editor's Duplicate keys compare files where
/// Rider's Visual Studio keymap gives Compare Files (CompareTwoFiles) the same Ctrl+D (Cmd+D on macOS).</summary>
public partial class MainWindow
{
    private static Words NoRow => ExplorerWords.NothingChosen;

    /// <summary>The Explorer's view the person last switched to in the open folder, which the folder keeps
    /// (<see cref="Workspace.WorkspaceState.ExplorerView"/>) and the Explorer opens it in.</summary>
    private ExplorerViewKind explorerView;

    private void AddExplorerActions()
    {
        Explorer.MenuFor = ExplorerMenu;
        Row(A.NewFile, ActionTitles.NewFile, row => AskName(WindowWords.NewFileTitle(Path.GetFileName(NewGoesIn(row)!)), string.Empty, name => CreateFile(NewGoesIn(row)!, name, string.Empty)), Holds);
        Row(A.NewFolder, ActionTitles.NewFolder, row => AskName(WindowWords.NewFolderTitle(Path.GetFileName(NewGoesIn(row)!)), string.Empty, name => CreateFolderAsync(NewGoesIn(row)!, name)), Holds);
        // Class, Interface, Record, Struct and Enum share this place, chosen in its popup.
        Row(A.NewType, ActionTitles.NewType, row => AskType(NewGoesIn(row)!), Holds);
        AddNewItemAction();
        AddRepositoryFileActions();
        Row(A.NewSolutionFolder, ActionTitles.NewSolutionFolder, row => AskName(WindowWords.NewSolutionFolderTitle, string.Empty, name => AddSolutionFolderAsync(row.SolutionPath, name)),
            row => row.Kind is NodeKind.Solution or NodeKind.SolutionFolder ? null : WindowWords.SolutionFolderGoesInSolution);
        Row(A.AddExistingProject, ActionTitles.AddExistingProject, row => IdeErrors.Observe(AddExistingProjectsAsync(row.SolutionPath)),
            row => row.Kind is NodeKind.Solution or NodeKind.SolutionFolder ? null : WindowWords.ProjectGoesInSolution, _ => WindowWords.ExistingProjectInMenu);
        // The system's panel asks the person, never an agent.
        actions!.Add(new IdeAction(A.AddExistingItem, ActionTitles.AddExistingItem, ActionGroups.Explorer, c => IdeErrors.Observe(AddExistingItemsAsync(RowOf(c)!)))
        {
            WhyNot = c => AskedByAgent(c) ? Refusals.AsksThePerson : RowOf(c) is { } row ? WhyNoExistingItem(row) : NoRow,
            TitleIn = c => RowOf(c) is null ? ActionTitles.AddExistingItem : WindowWords.ExistingItemInMenu,
        });
        Row(A.AddReference, ActionTitles.AddReference, row => ShowAddReference(Referencing(row)!),
            row => row.IsShared ? Refusals.SharedProject(row.Name) : Referencing(row) is not { } project ? WindowWords.TakesNoReference(row.Name) : Refusals.ReadOnlyProject(project),
            row => row.Kind == NodeKind.Project ? WindowWords.ReferenceInMenu : ActionTitles.AddReference);
        Row(A.AddDockerSupport, ActionTitles.AddDockerSupport, row => ShowDockerSupport(row.Path!),
            row => row.IsShared ? Refusals.SharedProject(row.Name)
                : row is { Kind: NodeKind.Project, Path: { } project, IsProgram: false } ? DockerSupportWhyNot(project) : WindowWords.DockerSupportGoesInProject, _ => WindowWords.DockerSupportInMenu);
        Row(A.AddDockerCompose, ActionTitles.AddDockerCompose, _ => ShowDockerCompose(),
            row => row.Kind == NodeKind.Solution ? null : WindowWords.DockerComposeGoesInSolution, _ => WindowWords.DockerComposeInMenu);
        // The solution's, from its row or a solution folder's, and from Find Action wherever a solution is open.
        actions!.Add(new IdeAction(A.AddAspireOrchestration, ActionTitles.AddAspireOrchestration, ActionGroups.Explorer, _ => ShowAddAspireOrchestration())
        {
            WhyNot = c => RowOf(c) is { } row
                ? row.Kind is NodeKind.Solution or NodeKind.SolutionFolder ? null : WindowWords.AspireGoesInSolution
                : Solution is null ? Refusals.NoSolution : null,
            TitleIn = c => c.ExplorerRow is null ? ActionTitles.AddAspireOrchestration : ActionTitles.AddAspireOrchestrationInMenu,
        });
        actions!.Add(new IdeAction(A.ManageNuGet, ActionTitles.ManageNuGet, ActionGroups.Explorer, c => ShowPackagesOf(c, RowOf(c) is { Kind: NodeKind.Project } row ? row.Path : RowOf(c)!.Owner))
        {
            WhyNot = c => RowOf(c) is not { } row ? NoRow : row.IsShared ? Refusals.SharedProject(row.Name)
                : row is { Kind: NodeKind.Project } or { Kind: NodeKind.Dependencies, Owner: not null } ? null : WindowWords.HasNoPackages(row.Name),
        });
        actions.Add(new IdeAction(A.ShowInNuGet, ActionTitles.ShowInNuGet, ActionGroups.Explorer, c => ShowPackagesOf(c, RowOf(c)!.Owner, RowOf(c)!.Name, brought: RowOf(c)!.Through.Count > 0))
        {
            WhyNot = c => RowOf(c) is not { } row ? NoRow : row is { Kind: NodeKind.Package, Owner: not null } ? null : WindowWords.IsNoPackage(row.Name),
        });
        Row(A.UpdatePackage, ActionTitles.UpdatePackage, row => IdeErrors.Observe(UpdatePackageAsync(row.Owner!, row.Name)),
            row => row is not { Kind: NodeKind.Package, Owner: { } owner } ? WindowWords.IsNoPackage(row.Name) : WhyNotChanged(row, owner));
        // The solution's row, and Find Action wherever a solution is open: the NuGet window over every project.
        actions.Add(new IdeAction(A.ManageNuGetForSolution, ActionTitles.ManageNuGetForSolution, ActionGroups.Explorer, c => ShowPackagesOf(c, null))
        {
            WhyNot = c => RowOf(c) is { } row
                ? row.Kind == NodeKind.Solution ? null : WindowWords.SolutionPackagesFromRow
                : Solution is null ? Refusals.NoSolution : null,
        });
        // A shared project's file is its items file, which names its files.
        Row(A.EditProjectFile, ActionTitles.EditProjectFile, row => OpenFile(row.IsShared ? Passenger.Workspace.SharedProjects.ItemsFileOf(row.Path!) : row.Path!),
            row => row is { Kind: NodeKind.Project, Path: not null } ? null : Refusals.NotAProject(row.Name));
        AddProjectProperties();
        // The solution's row, and Find Action wherever a solution is open: its .sln or .slnx, as Edit Project File opens a project's.
        actions!.Add(new IdeAction(A.EditSolutionFile, ActionTitles.EditSolutionFile, ActionGroups.Explorer, _ => OpenFile(Solution!.Path))
        {
            WhyNot = _ => Solution is null ? Refusals.NoSolution : null,
        });
        AddSolutionSteps();
        Row(A.UnloadProject, ActionTitles.UnloadProject, row => SetUnloaded(row.Path!, true),
            row => row is not { Kind: NodeKind.Project, Path: { } project } ? Refusals.NotAProject(row.Name) : row.IsShared ? Refusals.SharedProject(row.Name)
                : Explorer.Tree.Unloaded.Contains(project) ? WindowWords.IsUnloaded(row.Name) : null);
        Row(A.ReloadProject, ActionTitles.ReloadProject, row => SetUnloaded(row.Path!, false),
            row => row is not { Kind: NodeKind.Project, Path: { } project } ? Refusals.NotAProject(row.Name) : row.IsShared ? Refusals.SharedProject(row.Name)
                : Explorer.Tree.Unloaded.Contains(project) ? null : WindowWords.IsLoaded(row.Name));
        // A shared project's file its items file leaves out, or names: the chosen ones taken in, or left out on disk.
        Row(A.IncludeInProject, ActionTitles.IncludeInProject, row => SetShared(SharedRows(row, unlisted: true), include: true),
            row => SharedRows(row, unlisted: true).Count > 0 ? null : Refusals.NotLeftOut(row.Name));
        Row(A.ExcludeFromProject, ActionTitles.ExcludeFromProject, row => SetShared(SharedRows(row, unlisted: false), include: false),
            row => SharedRows(row, unlisted: false).Count > 0 ? null : Refusals.NotSharedFile(row.Name));
        AddRunCustomTool();
        // Compare With... for one file, Compare Files for two chosen together.
        actions!.Add(new IdeAction(A.CompareFiles, ActionTitles.CompareFiles, ActionGroups.Explorer, c => IdeErrors.Observe(CompareAsync(RowOf(c)!)))
        {
            WhyNot = c => RowOf(c) is not { } row ? NoRow : row is { Kind: NodeKind.File, IsSolutionItem: false, Path: not null } ? null : VcsWords.ChooseFileInExplorer,
            TitleIn = c => RowOf(c) is { } row && Explorer.SelectedNodes.Contains(row) && Explorer.SelectedNodes.Count(n => n.IsFile) == 2 ? ActionTitles.CompareFiles : ActionTitles.CompareWith,
            KeysOf = () => AppActions.KeysIn(A.CompareFiles) is var keys && keys != A.CompareFiles ? keys : null,
        });
        // The path of what is chosen in the Explorer, else of the file shown.
        actions.Add(new IdeAction(A.CopyPath, ActionTitles.CopyPath, ActionGroups.Explorer, c => IdeErrors.Observe(CopyAsync(string.Join(Environment.NewLine, PathsOnDisk(c)))))
        {
            WhyNot = c => PathsOnDisk(c).Count > 0 ? null : RowOf(c) is { } row ? WindowWords.InNoFolderOnDisk(row.Name) : c.Files is null ? Refusals.NoFile : Refusals.NoRowChosen,
        });
        OnDisk(A.RevealInFileManager, OperatingSystem.IsMacOS() ? ActionTitles.RevealInFinder : ActionTitles.RevealInFileManager(FileManager.Name), ShowInFileManager, FileManager.Name);
        OnDisk(A.OpenInTerminal, ActionTitles.OpenInTerminal, path => IdeErrors.Observe(OpenTerminalAt(Directory.Exists(path) ? path : Path.GetDirectoryName(path)!)), ActionTitles.OpenInTerminalInMenu);
        OnDisk(A.OpenInBrowser, ActionTitles.OpenInBrowser, path => Browse(new Uri(path)), ActionTitles.OpenInBrowserInMenu,
            path => Languages.Language.ForPath(path) == Languages.Language.Html ? null : WindowWords.NotAnHtmlPage(Path.GetFileName(path)));
        // Rider's RenameElement: what is chosen in the tool window with the keys, or what is at the caret where the code has them.
        actions.Add(new IdeAction(A.Rename, ActionTitles.Rename, ActionGroups.Code, c =>
        {
            if (RenamedIn(c) is { } row)
            {
                row.Run();
            }
            else
            {
                assist.Rename();
            }
        })
        {
            WhyNot = c => RenamedIn(c) is { } row ? row.WhyNot : assist.WhyNotRename(c),
            Menus = [new MenuPlace("Refactor", 1, 0)],
        });

        actions.Add(new IdeAction(A.SelectOpenedFile, ActionTitles.SelectOpenedFile, ActionGroups.Explorer, SelectOpenedFile)
        {
            WhyNot = c => c.File is null ? Refusals.NoFile : Explorer.Tree.Root is null ? Refusals.NoFolder : null,
            Words = ["Locate in Explorer", "Sync with Active Document", "Scroll from Source"],
        });
        actions.Add(new IdeAction(A.SwitchExplorerView, ActionTitles.SwitchExplorerView, ActionGroups.Explorer, SwitchExplorerView)
        {
            WhyNot = _ => Explorer.Tree.Root is null ? Refusals.NoFolder : Explorer.HasSolutionView ? null : Refusals.NoSolutionView,
            Words = ["Solution View", "Files View", "File System View", "Show Files on Disk"],
        });
        ActionButtons.Bind(Explorer.ViewSwitchButton, A.SwitchExplorerView, actions, _ => ShowExplorerViews());

        static Words? Holds(ExplorerNode row) => NewGoesIn(row) is { } into ? row.KeptOutOf(into) : WindowWords.NothingNewGoesIn(row.Name);
        static string? Referencing(ExplorerNode row) => row.Kind == NodeKind.Project && !row.IsProgram ? row.Path
            : row.Kind == NodeKind.Dependencies && row.Owner is { } owner && !Passenger.Host.ProgramFiles.IsProgram(owner) ? owner : null;
    }

    /// <summary>The projects whose Dependencies listed what their source generators make, which a language server started
    /// later lists too.</summary>
    private readonly HashSet<string> generatedListed = new(PathNames.Comparer);

    /// <summary>A source generator's document chosen in the Explorer's Dependencies: copied from the C# language server and
    /// opened read-only, as Go to Declaration opens one, else said why not.</summary>
    private async Task OpenGeneratedAsync(string made)
    {
        if (session.CSharp is not { } csharp)
        {
            Refuse(session.WhyNoCSharp);
            return;
        }
        if (await csharp.Generated.CopyOfAsync(made) is { } copy)
        {
            OpenFile(copy);
        }
        else
        {
            Refuse(Refusals.GeneratedNoLonger(Lsp.DocumentUris.GeneratedName(made) ?? made));
        }
    }

    /// <summary>Select Opened File: the Explorer shown with the file shown chosen in it, the keys on its row unless asked
    /// from its header while they were elsewhere; an agent's shows it behind, the keys left where they are. A file neither
    /// of its views shows is said.</summary>
    private void SelectOpenedFile(ActionContext context)
    {
        string path = context.File!.Path;
        bool keys = !context.ByAgent && (context.ToolWindow?.Id != ToolWindowIds.Explorer || Explorer.IsKeyboardFocusWithin);
        if (context.ByAgent)
        {
            Dock.ShowBehind(ToolWindowIds.Explorer);
        }
        else
        {
            Dock.Show(ToolWindowIds.Explorer);
        }
        // A view just shown is laid out before its row is scrolled to.
        Dock.UpdateLayout();
        if (!Explorer.Locate(path))
        {
            Words said = WindowWords.InNeitherSolutionNorFolder(Path.GetFileName(path));
            status.Text = said;
            ActionWork.Tell(false, said);
            return;
        }
        if (keys)
        {
            Explorer.FocusRows();
        }
    }

    /// <summary>Switch Explorer View: the Explorer shows the solution's projects or the folder's files, whichever it did not,
    /// shown where it was hidden (behind, for an agent). The person's switch is kept as the folder's view; an agent's shows
    /// but is not theirs to keep.</summary>
    private void SwitchExplorerView(ActionContext context)
    {
        ExplorerViewKind next = Explorer.ViewShown == ExplorerViewKind.Solution ? ExplorerViewKind.Files : ExplorerViewKind.Solution;
        if (context.ByAgent)
        {
            Explorer.ShowView(next);
        }
        else
        {
            ChooseExplorerView(next);
        }
        if (!Dock.IsShown(ToolWindowIds.Explorer))
        {
            if (context.ByAgent)
            {
                Dock.ShowBehind(ToolWindowIds.Explorer);
            }
            else
            {
                Dock.Show(ToolWindowIds.Explorer);
            }
        }
        ActionWork.Tell(true, next == ExplorerViewKind.Files ? WindowWords.ExplorerShowsFiles : WindowWords.ExplorerShowsSolution);
    }

    /// <summary>The Explorer shows a view the person chose, kept as the folder's.</summary>
    private void ChooseExplorerView(ExplorerViewKind view)
    {
        Explorer.ShowView(view);
        explorerView = view;
        KeepWorkspace();
    }

    /// <summary>The view's name in the Explorer's header pressed: the two views it shows, the one in force checked.</summary>
    private bool ShowExplorerViews()
    {
        ExplorerViewKind shown = Explorer.ViewShown;
        Open(new ContextMenu
        {
            ItemsSource = (Control[])
            [
                MenuChoice.Of(ExplorerWords.SolutionView, shown == ExplorerViewKind.Solution, () => ChooseExplorerView(ExplorerViewKind.Solution)),
                MenuChoice.Of(ExplorerWords.FilesView, shown == ExplorerViewKind.Files, () => ChooseExplorerView(ExplorerViewKind.Files)),
            ],
        }, Explorer.ViewSwitchButton);
        return true;
    }

    /// <summary>The Explorer's own items atop its header's options: whether it follows the file shown and opens a file on
    /// one click, then its view's.</summary>
    private IReadOnlyList<Control> ExplorerOptions()
    {
        MenuItem follow = ToolWindows.ListMenus.Toggle(WindowWords.AlwaysSelectOpenedFile, settings.AlwaysSelectOpenedFile, on => ApplySettings(settings with { AlwaysSelectOpenedFile = on }));
        MenuItem click = ToolWindows.ListMenus.Toggle(WindowWords.OpenFilesWithSingleClick, settings.OpenFilesWithSingleClick, on => ApplySettings(settings with { OpenFilesWithSingleClick = on }));
        IReadOnlyList<Control> own = Explorer.Options();
        return own.Count == 0 ? [follow, click] : [follow, click, new Separator(), .. own];
    }

    /// <summary>The folder's indexed files by their paths from its root, as its index has them now, and its projects loaded:
    /// the Explorer's filter's.</summary>
    private (string Root, IReadOnlyList<string> Files, IReadOnlyList<ProjectModel> Projects)? IndexedFiles() =>
        session.Index.Root is { } root ? (root, session.Index.Files, session.Projects) : null;

    /// <summary>One of the Explorer's own actions, on its row.</summary>
    private void Row(string id, Words title, Action<ExplorerNode> run, Func<ExplorerNode, Words?> whyNot, Func<ExplorerNode, Words>? titleIn = null) =>
        actions!.Add(new IdeAction(id, title, ActionGroups.Explorer, c => run(RowOf(c)!))
        {
            WhyNot = c => RowOf(c) is { } row ? whyNot(row) : NoRow,
            TitleIn = titleIn is null ? null : c => RowOf(c) is { } row ? titleIn(row) : title,
        });

    /// <summary>An action on what is on disk: the Explorer's row while its menu or keys ask, else the file shown; one that
    /// takes only some files says why not of the others (<paramref name="whyNot"/>).</summary>
    private void OnDisk(string id, Words title, Action<string> run, Words? titleInMenu = null, Func<string, Words?>? whyNot = null) =>
        actions!.Add(new IdeAction(id, title, ActionGroups.Explorer, c => run(PathOnDisk(c)!))
        {
            WhyNot = c => PathOnDisk(c) is { } path ? whyNot?.Invoke(path) : RowOf(c) is { } row ? WindowWords.InNoFolderOnDisk(row.Name) : NoneNamed(c) ?? Refusals.NoFile,
            TitleIn = titleInMenu is null ? null : c => c.InFileMenu ? titleInMenu : title,
            KeysOf = () => AppActions.KeysIn(id) is var keys && keys != id ? keys : null,
        });

    private string? PathOnDisk(ActionContext context) => RowOf(context) is { } row ? PathOf(row) : context.Files is { } named ? named.Count == 1 ? named[0] : null : context.File?.Path;

    /// <summary>The paths of all that is chosen where the keys are, the Explorer's rows or another list's, else the file shown's.</summary>
    private IReadOnlyList<string> PathsOnDisk(ActionContext context) => RowOf(context) is { } row
        ? [.. (Explorer.SelectedNodes.Contains(row) ? Explorer.SelectedNodes : [row]).Select(PathOf).OfType<string>()]
        : context.Files ?? (context.File is { } file ? [file.Path] : []);

    private static string? PathOf(ExplorerNode row) =>
        row.Kind is NodeKind.SolutionFolder or NodeKind.Dependencies or NodeKind.ProjectReference or NodeKind.AssemblyReference ? null : row.Path;

    /// <summary>The Explorer's row an action acts on: the one whose menu it was chosen from, else the one chosen while the
    /// Explorer has the keys (not its search field's).</summary>
    private ExplorerNode? RowOf(ActionContext context) => context.ExplorerRow ?? (ExplorerHasKeys(context) ? Explorer.Selected : null);

    private static bool ExplorerHasKeys(ActionContext context) =>
        context.ExplorerRow is not null || context.ToolWindow?.Id == ToolWindowIds.Explorer && context.Focused is not TextBox;

    /// <summary>Where something new goes from a row: into a folder or a project's folder, beside a file; nothing for what
    /// is the solution's own (made in a solution folder by its own actions) and the dependencies.</summary>
    private static string? NewGoesIn(ExplorerNode row) => row.IsSolutionItem ? null : row.Kind switch
    {
        NodeKind.Folder => row.Path,
        NodeKind.Project or NodeKind.Solution or NodeKind.File when row.Path is not null => Path.GetDirectoryName(row.Path),
        _ => null,
    };

    /// <summary>What Rename does on what is chosen in the tool window with the keys, an Explorer's row also from its own menu;
    /// null where nothing there is renamed.</summary>
    private RowAct? RenamedIn(ActionContext context) =>
        RowOf(context) is { } row ? new RowAct(() => RenameRow(row), row.Kept ?? (row.CanRename ? null : WindowWords.CannotBeRenamed(row.Name)))
        : context.OnCode ? null : context.ToolWindow?.Renames?.Invoke() ?? OnListedSymbol(context, AppActions.Rename);

    /// <summary>Rename on a row: a solution folder's name in the solution, a project's file with what names it, a file
    /// or folder on disk, offering to rename a type named after it.</summary>
    private void RenameRow(ExplorerNode row)
    {
        switch (row)
        {
            case { Kind: NodeKind.SolutionFolder, SolutionPath: { } renaming }:
                AskName(WindowWords.RenameSolutionFolderTitle, row.Name, name => RenameSolutionFolderAsync(renaming, name));
                break;
            case { Kind: NodeKind.Project, Path: { } project }:
                AskName(WindowWords.RenameProjectTitle, Path.GetFileNameWithoutExtension(project), name => RenameProjectAsync(project, name));
                break;
            case { Path: { } path }:
                AskRename(path);
                break;
        }
    }

    /// <summary>Delete on a row: what is the solution's own (a project, a solution folder, a file it lists), a project or
    /// assembly reference and a project's link to a file from elsewhere leave it, their files staying on disk; a file or
    /// folder goes to the Trash, and so does every one chosen with it, asked once, but those inside another, a file with
    /// those nested under it.</summary>
    private async Task DeleteRowAsync(ExplorerNode row)
    {
        if (RowsChosen(row) is { Count: > 1 } rows)
        {
            await DeleteWithNestedAsync(Outermost([.. rows.Where(n => n.IsMovable).Select(n => n.Path).OfType<string>()]));
            return;
        }
        switch (row)
        {
            case { Kind: NodeKind.SolutionFolder, SolutionPath: { } removing }:
                await RemoveSolutionFolderAsync(removing);
                break;
            case { IsSolutionItem: true, SolutionPath: { } holder, Path: { } item }:
                await RemoveSolutionItemAsync(holder, item);
                break;
            case { Kind: NodeKind.ProjectReference, Owner: { } owner, Referenced: { } referenced }:
                await RemoveReferenceAsync(owner, referenced);
                break;
            case { Kind: NodeKind.AssemblyReference, Owner: { } owner }:
                await RemoveAssemblyReferenceAsync(owner, row.Name);
                break;
            case { Kind: NodeKind.Package, Owner: { } owner }:
                await RemovePackageAsync(owner, row.Name);
                break;
            case { Kind: NodeKind.SharedProject, Owner: { } owner, Referenced: { } shared }:
                await RemoveSharedImportAsync(owner, shared);
                break;
            case { Kind: NodeKind.Project, Path: { } project }:
                await RemoveProjectAsync(project);
                break;
            case { LinkedBy: { } project, Path: { } linked }:
                await RemoveLinkAsync(project, linked);
                break;
            case { Path: { } path }:
                await DeleteWithNestedAsync([path]);
                break;
        }
    }

    /// <summary>Files and folders deleted to the Trash with the files nested under each file among them, as those go
    /// where it is moved, the one question saying how many go with them; and with the companions a game engine keeps beside
    /// each (<see cref="CompanionFiles"/>), unasked, as its own editor's Delete takes them.</summary>
    private async Task DeleteWithNestedAsync(IReadOnlyList<string> paths)
    {
        HashSet<string> chosen = new(paths, PathNames.Comparer);
        string[] nested = [.. DependentsOf(paths).Values.SelectMany(d => d).Where(d => !chosen.Contains(d)).Distinct(PathNames.Comparer)];
        if (await ConfirmAsync(VcsWords.DeleteAnswer, DeleteQuestion(paths, nested.Length), VcsWords.DeleteAnswer, null, lasting: false))
        {
            await DeleteAsync([.. paths, .. nested, .. CompanionFiles.Of([.. paths, .. nested], session.CompanionsOf)], asked: true);
        }
    }

    /// <summary>The rows Delete on a row takes: it, or every row chosen with it.</summary>
    private IReadOnlyList<ExplorerNode> RowsChosen(ExplorerNode row) =>
        Explorer.SelectedNodes is { Count: > 1 } chosen && chosen.Contains(row) ? chosen : [row];

    /// <summary>Why a package under Dependencies is not its project's to change: another package brings it, or the project's file
    /// is read-only.</summary>
    private static Words? WhyNotChanged(ExplorerNode package, string project) =>
        package.Through.Count > 0 ? Refusals.PackageBroughtThrough(package.Name, string.Join(" → ", package.Through)) : Refusals.ReadOnlyProject(project);

    /// <summary>Why Delete cannot take the row, or a row chosen with it: a folder the SDK reads, a row nothing deletes, a
    /// reference of a project whose file is read-only, or among several, one that only leaves the solution or its project,
    /// which Remove takes chosen alone, its questions its own.</summary>
    private Words? WhyNotDeleted(ExplorerNode row)
    {
        IReadOnlyList<ExplorerNode> rows = RowsChosen(row);
        foreach (ExplorerNode each in rows)
        {
            if (each.Kept is { } kept)
            {
                return kept;
            }
            if (!each.CanRemove)
            {
                return WindowWords.CannotBeDeleted(each.Name);
            }
            if (each is { Kind: NodeKind.Package, Owner: { } holding } && WhyNotChanged(each, holding) is { } brought)
            {
                return brought;
            }
            if ((each is { Kind: NodeKind.ProjectReference or NodeKind.AssemblyReference or NodeKind.SharedProject, Owner: { } project } ? project : each.LinkedBy) is { } changed
                && Refusals.ReadOnlyProject(changed) is { } readOnly)
            {
                return readOnly;
            }
        }
        return rows.Count > 1 && rows.FirstOrDefault(n => n.LeavesFilesBehind) is { } leaving
            ? (leaving is { Kind: NodeKind.ProjectReference or NodeKind.AssemblyReference or NodeKind.SharedProject or NodeKind.Package, Owner: { } owner } ? owner : leaving.LinkedBy) is { } holder
                ? Refusals.RemovedAlone(leaving.Name, session.ProjectShown(holder))
                : Refusals.RemovedAloneFromSolution(leaving.Name)
            : null;
    }

    /// <summary>A row's menu, its items the window's actions run on the row: Build, Rebuild and Clean, a program's Run and
    /// Debug, unit tests, a project's target framework, packages, file and unloading, Add where things go (New's kinds
    /// first); then the row's everyday acts with their keys where each applies, the clipboard's (Copy Path among them),
    /// Delete or Remove and Rename; then submenus for the rest: Find, Code, Open In, Tools, Local History and Git. What stands
    /// under a project's Dependencies has a short one of its own. None with nothing to do.</summary>
    private IReadOnlyList<Control>? ExplorerMenu(ExplorerNode node)
    {
        bool onDisk = node.Kind is NodeKind.File or NodeKind.Folder or NodeKind.Project;
        bool holds = node.Kind is NodeKind.Folder or NodeKind.Project or NodeKind.Solution or NodeKind.File && !node.IsSolutionItem;
        bool solutionFolder = node.Kind == NodeKind.SolutionFolder;
        bool dependency = node is { Kind: NodeKind.Dependencies or NodeKind.ProjectReference or NodeKind.AssemblyReference or NodeKind.SharedProject or NodeKind.Package, Owner: not null };
        if (!onDisk && !holds && !solutionFolder && !dependency)
        {
            return null;
        }
        MenuEntry separator = new(null);
        if (node.Kind == NodeKind.Dependencies && node.Owner is not null)
        {
            return Made([Item(A.AddReference), Item(A.ManageNuGet)]);
        }
        if (node.Kind is NodeKind.ProjectReference or NodeKind.SharedProject && node.Referenced is not null || node.Kind == NodeKind.AssemblyReference)
        {
            return Made([Item(E.Delete)]);
        }
        if (node.Kind == NodeKind.Package)
        {
            return Made([Item(A.UpdatePackage), Item(A.ShowInNuGet), separator, Item(E.Delete)]);
        }
        List<MenuEntry> entries = [];
        if (node.Kind is NodeKind.Solution or NodeKind.Project or NodeKind.SolutionFolder && !node.IsShared)
        {
            entries.AddRange(node.Kind == NodeKind.Solution
                ? [Item(A.Build), Item(A.RebuildSolution), Item(A.CleanSolution)]
                : [Item(A.BuildSelected), Item(A.RebuildSelected), Item(A.CleanSelected)]);
            if (node.Kind == NodeKind.Project)
            {
                entries.Add(Item(A.Publish));
            }
            entries.Add(separator);
        }
        if (node.Kind == NodeKind.Solution)
        {
            entries.AddRange([Item(A.ManageNuGetForSolution), Item(A.EditSolutionFile), .. MayUpgrade ? [Item(A.UpgradeFramework)] : (MenuEntry[])[], separator]);
        }
        // A Godot project's page, from its project's row, its project.godot's or its folder's.
        if (GodotProjectOfRow(node) is not null)
        {
            // A project's row has Publish already, among its builds.
            entries.AddRange(node.Kind == NodeKind.Project ? [Item(A.GodotProject), separator] : [Item(A.GodotProject), Item(A.Publish), separator]);
        }
        if (node is { Kind: NodeKind.Project, Path: { } runs } && ProgramConfiguration(runs) is not null)
        {
            entries.AddRange([Item(A.RunHere), Item(A.DebugHere), separator]);
        }
        if (TestProjectsOf(node).Any())
        {
            entries.AddRange([.. Testing.TestActs.Actions.Select(Item), separator]);
        }
        if (node is { Kind: NodeKind.File, Path: { } sql } && Passenger.App.Database.SqlConsole.Speaks(Languages.Language.ForPath(sql)))
        {
            entries.AddRange([Item(A.DatabaseRunFile), separator]);
        }
        // A project file the solution doesn't hold is upgraded as well.
        if (node is { Kind: NodeKind.File, Path: { } beside } && WorkspaceModel.IsCSharpProject(beside) && UpgradesOf(beside))
        {
            entries.AddRange([Item(A.UpgradeFramework), separator]);
        }
        if (node.Kind == NodeKind.Project && node.IsShared)
        {
            entries.AddRange([Item(A.EditProjectFile), separator]);
        }
        else if (node.Kind == NodeKind.Project)
        {
            bool unloaded = node.Path is { } project && Explorer.Tree.Unloaded.Contains(project);
            entries.AddRange([new MenuEntry(null, MainMenu.TargetFrameworks), separator]);
            entries.AddRange([Item(A.ManageNuGet), Item(A.ManageUserSecrets), Item(A.EditProjectFile), Item(A.ProjectProperties), .. node.Path is { } own && UpgradesOf(own) ? [Item(A.UpgradeFramework)] : (MenuEntry[])[],
                Item(unloaded ? A.ReloadProject : A.UnloadProject), separator]);
        }
        if (node is { Kind: NodeKind.File, Shared: not null })
        {
            entries.AddRange([Item(node.Unlisted ? A.IncludeInProject : A.ExcludeFromProject), separator]);
        }
        if (node is { Kind: NodeKind.File, Path: { } made } && ToolItems(made).Any())
        {
            entries.AddRange([Item(A.RunCustomTool), separator]);
        }
        if (holds || solutionFolder)
        {
            List<MenuEntry> add = [];
            if (node.Kind is NodeKind.Solution or NodeKind.SolutionFolder)
            {
                add.AddRange([Item(A.NewProject), Item(A.AddAspireOrchestration), Item(A.NewSolutionFolder), Item(A.AddExistingProject)]);
                if (node.Kind == NodeKind.Solution)
                {
                    add.Add(Item(A.AddDockerCompose));
                }
            }
            if (solutionFolder)
            {
                add.Add(Item(A.AddExistingItem));
            }
            if (holds)
            {
                if (add.Count > 0)
                {
                    add.Add(separator);
                }
                add.AddRange([new MenuEntry(null, MainMenu.NewKinds) { Inline = true }, separator, Item(A.NewItem), Item(A.NewFile), Item(A.NewFolder)]);
                // A project's or its folder's, a shared one's greyed saying why.
                if (TakesExistingItems(node))
                {
                    add.Add(Item(A.AddExistingItem));
                }
                add.AddRange([separator, Item(A.NewEditorConfig), Item(A.NewGitIgnore), Item(A.NewGitAttributes)]);
            }
            if (node.Kind == NodeKind.Project && !node.IsShared)
            {
                add.AddRange([separator, Item(A.AddReference), Item(A.AddDockerSupport)]);
            }
            entries.AddRange([Sub("Add", add), separator]);
        }
        // A solution folder is in no folder on disk, so it has no path to copy or show.
        List<MenuEntry> clipboard = node.IsMovable ? [Item(E.Cut), Item(E.Copy)] : node.Place is not null ? [Item(E.Cut)] : [];
        if (!solutionFolder)
        {
            clipboard.Add(Item(A.CopyPath));
        }
        if (node.Into is not null || node.HoldsPlaces)
        {
            clipboard.Add(Item(E.Paste));
        }
        // A folder the SDK reads shows Delete and Rename greyed, saying why.
        bool kept = node.Kept is not null;
        List<MenuEntry> removing = [];
        if (node.CanRemove || kept)
        {
            removing.Add(Item(E.Delete));
        }
        if (node.CanRename || kept)
        {
            removing.Add(Item(A.Rename));
        }
        foreach (List<MenuEntry> group in (List<MenuEntry>[])[clipboard, removing])
        {
            if (group.Count > 0)
            {
                entries.AddRange([.. group, separator]);
            }
        }
        entries.Add(Sub("Find", [Item(A.FindInFiles), Item(A.ReplaceInFiles)]));
        // What is chosen laid out, cleaned up or its usings optimized, every file in it as its own command does it.
        if (holds || solutionFolder || node.IsSolutionItem)
        {
            entries.Add(Sub("Code", [Item(A.Reformat), Item(A.CodeCleanup), Item(A.OptimizeUsings), separator, Item(A.FindClones)]));
        }
        if (!solutionFolder)
        {
            entries.Add(OpenIn(node.Kind == NodeKind.File ? node.Path : null));
        }
        if (node.Kind == NodeKind.File && !node.IsSolutionItem)
        {
            string file = node.Path ?? string.Empty;
            entries.Add(Sub("Tools", Languages.Language.ForPath(file) == Languages.Language.CSharp
                ? [Item(A.CompareFiles), Item(A.ShowDependencyMap), Item(A.ShowInClassDiagram)]
                : DependencyMap.ClassDiagramFile.Is(file) ? [Item(A.CompareFiles), Item(A.ShowInClassDiagram)] : [Item(A.CompareFiles)]));
        }
        else if (node.Kind is NodeKind.Project or NodeKind.Solution && !node.IsShared)
        {
            entries.Add(Sub("Tools", [Item(A.ShowDependencyMap), Item(A.CalculateCodeMetrics)]));
        }
        bool histories = node.Kind is NodeKind.File or NodeKind.Folder or NodeKind.Project or NodeKind.Solution && node.Path is not null && !node.IsSolutionItem;
        if (histories)
        {
            entries.AddRange([separator, LocalHistoryOf()]);
        }
        if (node.Kind is NodeKind.File or NodeKind.Folder or NodeKind.Project or NodeKind.Solution && node.Path is { } versioned
            && GitOf(versioned, node.Kind == NodeKind.File).ToList() is { Count: > 0 } git)
        {
            entries.AddRange([.. histories ? (MenuEntry[])[] : [separator], .. git]);
        }
        return Made(entries);

        IReadOnlyList<Control> Made(IReadOnlyList<MenuEntry> made)
        {
            ActionContext context = new(Editors.Active, Editors.CodeEditor, FocusManager?.GetFocusedElement(), Dock[ToolWindowIds.Explorer],
                session.Debug.IsDebugging ? session.Debug.Session?.State : null)
            {
                ExplorerRow = node,
                InFileMenu = true,
            };
            return [.. made.Select(entry => FlyoutEntry(entry, context))];
        }

        static MenuEntry Item(string action) => new(action);
        static MenuEntry Sub(string title, IReadOnlyList<MenuEntry> entries) => new(null, title, entries);
    }

    /// <summary>What Reformat Code, Code Cleanup and Optimize Imports run over where the Explorer's menu or keys ask: the rows
    /// chosen with the one asked of, each file chosen, every file under a folder, each project's own files (a solution folder's
    /// projects, the solution's every project, a project file's), those a run takes alone (<see cref="CSharp.CodeActions.Takes"/>); null where
    /// they act on the file shown.</summary>
    private CSharp.ChosenFiles? ChosenCode(ActionContext context)
    {
        if (RowOf(context) is not { } row)
        {
            return null;
        }
        IReadOnlyList<ExplorerNode> rows = Explorer.SelectedNodes is { Count: > 1 } chosen && chosen.Contains(row) ? chosen : [row];
        List<string> files = [];
        List<string> folders = [];
        List<ProjectModel> projects = [];
        foreach (ExplorerNode each in rows)
        {
            switch (each)
            {
                case { Kind: NodeKind.Solution }:
                    projects.AddRange(session.Projects);
                    break;
                case { Kind: NodeKind.Project, Path: { } shared } when each.IsShared:
                    folders.Add(Path.GetDirectoryName(shared)!);
                    break;
                case { Kind: NodeKind.Project or NodeKind.SolutionFolder }:
                    projects.AddRange(Explorer.Tree.ProjectsOf(each).Select(p => session.Projects.FirstOrDefault(m => PathNames.Same(m.Path, p))).OfType<ProjectModel>());
                    break;
                case { Kind: NodeKind.Folder, Path: { } folder }:
                    folders.Add(folder);
                    break;
                // A project's file in the Files view stands for its project.
                case { Kind: NodeKind.File, Path: { } file } when session.Projects.FirstOrDefault(p => PathNames.Same(p.Path, file)) is { } owner:
                    projects.Add(owner);
                    break;
                case { Kind: NodeKind.File, Path: { } file }:
                    files.Add(file);
                    break;
            }
        }
        Words of = rows.Count > 1 ? CSharp.AssistWords.OfChosen(rows.Count) : row.Kind == NodeKind.Solution ? CSharp.AssistWords.OfSolution : CSharp.AssistWords.OfNamed(Words.Verbatim(row.Name));
        return new CSharp.ChosenFiles(of, kind => [.. files.Concat(folders.SelectMany(f => FolderWalk.Files(f, built: true)))
                .Concat(projects.SelectMany(p => FolderWalk.ProjectFiles(p)))
                .Select(PathNames.Canonical).Distinct(PathNames.Comparer).Where(f => CSharp.CodeActions.Takes(kind, f)).Order(StringComparer.Ordinal)],
            kind => (files.Count + folders.Count + projects.Count == 0 ? Refusals.NothingToTidy(CSharp.CodeActions.TitleOf(kind), of)
                : folders.Count + projects.Count == 0 && !files.Any(f => CSharp.CodeActions.Takes(kind, f)) ? Refusals.NothingToTidy(CSharp.CodeActions.TitleOf(kind), of)
                : null));
    }

    /// <summary>The editor's keys the Explorer takes while it has them: Cut, Copy, Paste, Delete, Backspace, Undo and
    /// Redo act on its chosen row, and the keys Compare Files shares (Duplicate's in Visual Studio's keymap)
    /// compare files. True once taken.</summary>
    private bool ExplorerTakes(string action)
    {
        ActionContext context = actions!.Context();
        string? taken = ExplorerEdits(action, context) ? action
            : actions[A.CompareFiles]?.KeysOf?.Invoke() == action && RowOf(context) is not null ? A.CompareFiles
            : null;
        if (taken is null)
        {
            return false;
        }
        Request(taken, context);
        return true;
    }
}
