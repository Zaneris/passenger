using Passenger.App.State;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Migrations;

/// <summary>What was chosen in the Migrations window, as the folder keeps it: the project, the startup project of each
/// project and the context of each, all by path.</summary>
public sealed record KeptMigrationChoices
{
    [KeptPath]
    public string? Project { get; init; }

    [KeptPath(Values = true)]
    public Dictionary<string, string> Startups { get; init; } = [];

    [KeptPath]
    public Dictionary<string, string> Contexts { get; init; } = [];

    /// <summary>The choices without those that name nothing.</summary>
    public KeptMigrationChoices Clamped() => new()
    {
        Project = Project is { Length: > 0 } ? Project : null,
        Startups = Named(Startups),
        Contexts = Named(Contexts),
    };

    private static Dictionary<string, string> Named(Dictionary<string, string>? kept) =>
        (kept ?? []).Where(p => p.Key is { Length: > 0 } && p.Value is { Length: > 0 }).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
}

/// <summary>The project, startup projects and contexts chosen in the Migrations window, kept with the folder
/// (<see cref="WorkspaceState.MigrationChoices"/>) while the window keeps state, so Update Database changes the database it
/// did before a restart. A UI-thread object.</summary>
public sealed class EfChoices
{
    private readonly Dictionary<string, string> startups = new(PathNames.Comparer);
    private readonly Dictionary<string, string> contexts = new(PathNames.Comparer);
    private StateDocument<WorkspaceState>? kept;

    /// <summary>The folder's kept choices were taken.</summary>
    public event EventHandler? Taken;

    /// <summary>The path of the project chosen; null where none is.</summary>
    public string? Project { get; private set; }

    /// <summary>The path of the startup project chosen for a project; null where none is.</summary>
    public string? StartupOf(ProjectModel project) => startups.GetValueOrDefault(project.Path);

    /// <summary>The context chosen in a project; null where none is.</summary>
    public string? ContextOf(ProjectModel project) => contexts.GetValueOrDefault(project.Path);

    public void Choose(ProjectModel project)
    {
        UiThread.Check();
        Project = project.Path;
        Keep();
    }

    public void ChooseStartup(ProjectModel project, ProjectModel startup)
    {
        UiThread.Check();
        startups[project.Path] = startup.Path;
        Keep();
    }

    public void ChooseContext(ProjectModel project, string context)
    {
        UiThread.Check();
        contexts[project.Path] = context;
        Keep();
    }

    /// <summary>Carries the choices of the projects a move of a file or folder took along to where they are now.</summary>
    public void Moved(string from, string to)
    {
        UiThread.Check();
        if (!startups.Concat(contexts).Select(c => c.Key).Concat(startups.Values).Append(Project ?? string.Empty).Any(p => PathNames.Within(p, from)))
        {
            return;
        }
        Project = Project is { } project ? PathNames.Moved(project, from, to) : null;
        PathNames.MoveKeys(contexts, from, to);
        PathNames.MoveKeys(startups, from, to);
        foreach ((string starting, string startup) in startups.ToList())
        {
            startups[starting] = PathNames.Moved(startup, from, to);
        }
        Keep();
    }

    /// <summary>The choices made, as the folder keeps them.</summary>
    public KeptMigrationChoices Kept => new()
    {
        Project = Project,
        Startups = new(startups, StringComparer.Ordinal),
        Contexts = new(contexts, StringComparer.Ordinal),
    };

    /// <summary>The folder's documents from now on, the choices it kept taken first.</summary>
    public void Keep(StateDocument<WorkspaceState> document)
    {
        UiThread.Check();
        kept = document;
        KeptMigrationChoices had = document.Value.MigrationChoices;
        Project ??= had.Project;
        foreach ((string project, string startup) in had.Startups)
        {
            startups.TryAdd(project, startup);
        }
        foreach ((string project, string context) in had.Contexts)
        {
            contexts.TryAdd(project, context);
        }
        if (Project is not null || startups.Count + contexts.Count > 0)
        {
            Taken?.Invoke(this, EventArgs.Empty);
        }
    }

    private void Keep()
    {
        if (kept is { } document)
        {
            document.Set(document.Value with { MigrationChoices = Kept });
        }
    }
}
