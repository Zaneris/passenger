using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>The one answer to which project an action means that takes a project from where the person is: Build Selected
/// Projects and its kin, Publish, Publish Again and Manage User Secrets. What has the keys says it: the rows chosen in the
/// Explorer where it has them, else the file shown.</summary>
public partial class MainWindow
{
    /// <summary>The projects an action means: <paramref name="Projects"/>, none with <paramref name="Why"/>; where
    /// <paramref name="Unsaid"/>, only as nothing there names a project, so an action may know of one by itself.</summary>
    private sealed record MeantProjects(IReadOnlyList<ProjectModel> Projects, Words? Why, bool Unsaid = false)
    {
        /// <summary>The one meant; null for none or several.</summary>
        public ProjectModel? One => Projects is [{ } only] ? only : null;
    }

    /// <summary>The projects meant now, by their files, as Build Selected Projects takes them.</summary>
    public IReadOnlyList<string> SelectedProjects() => [.. ProjectsMeant(actions!.Context()).Projects.Select(p => p.Path)];

    private MeantProjects ProjectsMeant(ActionContext context)
    {
        if (Folder is null || session.Workspace is not { } workspace)
        {
            return new([], Refusals.NoFolder);
        }
        if (RowOf(context) is { } row)
        {
            string[] chosen = [.. RowsChosen(row).SelectMany(OfRow).Distinct(PathNames.Comparer)];
            return chosen.Length == 0 ? new([], WindowWords.NoProjectChosen, Unsaid: true) : Loaded([.. chosen.Select(ProjectAt).OfType<ProjectModel>()], chosen[0]);
        }
        return context.File is not { } file ? new([], WindowWords.NoProjectChosen, Unsaid: true)
            : ProjectModel.Owning(workspace.Projects, file.Path) is not { } owner ? new([], WindowWords.InNoProject(file.Name), Unsaid: true)
            : Loaded([owner], owner.Path);

        // A file's or folder's row, or one under Dependencies, stands for the project it is of.
        IEnumerable<string> OfRow(ExplorerNode node) => node.Kind is NodeKind.File or NodeKind.Folder && node.Path is { } path
            ? ProjectModel.Owning(workspace.Projects, path) is { } owning ? [owning.Path] : []
            : node.Owner is { } of && node.Kind != NodeKind.Project ? [of] : Explorer.Tree.ProjectsOf(node);

        // One unloaded is meant alone by no action; beside others it is passed over, as a build of the solution does.
        MeantProjects Loaded(IReadOnlyList<ProjectModel> meant, string first) =>
            meant.Where(p => !session.Unloaded.Contains(p.Path)).ToArray() is { Length: > 0 } loaded ? new(loaded, null) : new([], session.WhyNotLoaded(first));
    }

    /// <summary>An action's title with the one project it means named, but in that project's own menu, where it is plain.</summary>
    private static Words Naming(ActionContext context, ProjectModel? meant, Words plain, Func<string, Words> named) =>
        context.ExplorerRow is not null || meant is null ? plain : named(meant.Shown);
}
