using Passenger.App.State;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>The target framework chosen for each multi-targeted project of the folder, one choice per project: the one its
/// code is read in (<see cref="Of"/>: the language server's answers for its C#, its XAML's checks, solution-wide analysis),
/// the one it runs where this machine runs it and its run names none (<see cref="ProjectModel.RunFramework"/>), and where it
/// is .NET's, what its XAML preview draws too (<see cref="DotnetOf"/>). <see cref="ProjectModel.DefaultFramework"/> is chosen
/// until another is, and a choice is kept with the folder (<see cref="WorkspaceState.TargetFrameworks"/>) while the window
/// keeps state. A UI-thread object.</summary>
public sealed class TargetFrameworkChoices
{
    private readonly Dictionary<string, string> chosen = new(PathNames.Comparer);
    private StateDocument<WorkspaceState>? kept;

    /// <summary>A project's choice changed, by its path; null for every project's at once (the folder's kept choices taken).</summary>
    public event EventHandler<string?>? Changed;

    /// <summary>The frameworks a project's code can be read in, as it names them: all a multi-targeted project targets, .NET
    /// Framework's too, in the project's order; none for a project of one framework.</summary>
    public static IReadOnlyList<string> Offered(ProjectModel project) => project.TargetFrameworks.Count < 2 ? [] : project.TargetFrameworks;

    /// <summary>The framework chosen for a project, by its path, whether or not it targets it still; null while none has been.</summary>
    public string? Named(string project) => chosen.GetValueOrDefault(project);

    /// <summary>The framework a project's code is read in: the one chosen while the project still targets it, else
    /// <see cref="ProjectModel.DefaultFramework"/>; null for a project of one framework.</summary>
    public string? Of(ProjectModel project)
    {
        IReadOnlyList<string> offered = Offered(project);
        if (offered.Count == 0)
        {
            return null;
        }
        return chosen.TryGetValue(project.Path, out string? named) && offered.FirstOrDefault(f => f.Equals(named, StringComparison.OrdinalIgnoreCase)) is { } still
            ? still
            : project.DefaultFramework;
    }

    /// <summary>The framework a project is built for to preview its XAML (<see cref="ProjectModel.PreviewedFor"/>); null for a
    /// project of one framework.</summary>
    public string? PreviewedOf(ProjectModel project) => project.PreviewedFor(Of(project));

    /// <summary>The framework of .NET's a project is built for where a tool of .NET's alone takes it, Godot's editor: the one
    /// chosen where that is .NET's (<see cref="ProjectModel.DotnetFor"/>); null for a project of one framework.</summary>
    public string? DotnetOf(ProjectModel project) => project.DotnetFor(Of(project));

    /// <summary>Chooses a framework for a project, kept with the folder; nothing changes where it was chosen already.</summary>
    public void Choose(ProjectModel project, string framework)
    {
        UiThread.Check();
        if (string.Equals(Of(project), framework, StringComparison.OrdinalIgnoreCase)
            || !Offered(project).Contains(framework, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }
        chosen[project.Path] = framework;
        if (kept is { } document)
        {
            document.Set(document.Value with { TargetFrameworks = Kept });
        }
        Changed?.Invoke(this, project.Path);
    }

    /// <summary>Carries the choices of the projects a move of a file or folder took along to where they are now.</summary>
    public void Moved(string from, string to)
    {
        UiThread.Check();
        if (PathNames.MoveKeys(chosen, from, to) && kept is { } document)
        {
            document.Set(document.Value with { TargetFrameworks = Kept });
        }
    }

    /// <summary>The choices made, by project, as the folder keeps them.</summary>
    public Dictionary<string, string> Kept => new(chosen, StringComparer.Ordinal);

    /// <summary>The folder's documents from now on: the choices it kept taken first, each project following its own.</summary>
    public void Keep(StateDocument<WorkspaceState> document)
    {
        UiThread.Check();
        kept = document;
        foreach ((string project, string framework) in document.Value.TargetFrameworks)
        {
            chosen[project] = framework;
        }
        if (document.Value.TargetFrameworks.Count > 0)
        {
            Changed?.Invoke(this, null);
        }
    }
}
