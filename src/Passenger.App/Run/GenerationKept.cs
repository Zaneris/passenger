using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>What making the run configurations keeps for the next time a batch of evaluations makes them
/// (<see cref="RunConfiguration.Generate"/>): by the model each was found as, the projects making none, each program's
/// configurations and the programs making no container's; and the configurations of the compose files, by the projects and
/// Docker Compose projects they were found for, with every file they were read from (<see cref="Read"/>). Never a Godot
/// project's, whose project.godot may come. Let go of whole once a file they read may have changed (<see cref="Forget"/>).
/// The window's thread.</summary>
public sealed class GenerationKept
{
    /// <summary>The models found making none, by the models themselves: a landing asks it of every project.</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ProjectModel, object> none = new();

    private (IReadOnlyList<ProjectModel> Projects, IReadOnlyList<Passenger.Host.Stamp> Read, IReadOnlyList<string> ComposeProjects, string Folder, IReadOnlyList<RunConfiguration> Made)? composed;

    /// <summary>Each program's configurations, before they are named apart, with the package drawing for a terminal it reached.</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ProjectModel, MadeConfigurations> made = new();

    /// <summary>The programs making no container's configuration.</summary>
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<ProjectModel, object> noContainer = new();

    /// <summary>What a program, as this very model of it, made last; null for none kept.</summary>
    public MadeConfigurations? MadeBy(ProjectModel project) => made.TryGetValue(project, out MadeConfigurations? was) ? was : null;

    /// <summary>Notes what a program, as this model, made with the package drawing for a terminal it reached.</summary>
    public void Made(ProjectModel project, string? drawing, IReadOnlyList<RunConfiguration> configurations)
    {
        if (project.GodotFolder is null)
        {
            made.AddOrUpdate(project, new MadeConfigurations(drawing, configurations));
        }
    }

    /// <summary>Whether a program, as this model, was found making no container's configuration.</summary>
    public bool MakesNoContainer(ProjectModel project) => noContainer.TryGetValue(project, out _);

    /// <summary>Notes that a program, as this model, makes no container's configuration.</summary>
    public void MadeNoContainer(ProjectModel project) => noContainer.AddOrUpdate(project, project);

    /// <summary>Whether a project, as this very model of it, was found making no configuration of its own.</summary>
    public bool MakesNone(ProjectModel project) => none.TryGetValue(project, out _);

    /// <summary>Notes that a project, as this model, makes no configuration of its own; never one naming a Godot folder,
    /// whose project.godot may come.</summary>
    public void MadeNone(ProjectModel project)
    {
        if (project.GodotFolder is null)
        {
            none.AddOrUpdate(project, project);
        }
    }

    /// <summary>The compose configurations found for a workspace of the same folder and Docker Compose projects (asked of its
    /// solution only where it was read again), with the same projects by path; null where they were found for others, or never.</summary>
    public IReadOnlyList<RunConfiguration>? ComposeOf(WorkspaceModel workspace, IReadOnlyList<ProjectModel> projects)
    {
        if (composed is not { } kept || !PathNames.Same(kept.Folder, workspace.Folder) || !ProjectModel.SamePaths(kept.Projects, projects))
        {
            return null;
        }
        if (!ReferenceEquals(kept.Read, workspace.ReadFrom))
        {
            if (!kept.ComposeProjects.SequenceEqual(workspace.ComposeProjects, StringComparer.Ordinal))
            {
                return null;
            }
            composed = kept with { Read = workspace.ReadFrom };
        }
        return kept.Made;
    }

    /// <summary>Keeps the compose configurations found for a workspace's projects.</summary>
    public void Composed(WorkspaceModel workspace, IReadOnlyList<ProjectModel> projects, IReadOnlyList<RunConfiguration> made) =>
        composed = (projects, workspace.ReadFrom, workspace.ComposeProjects, workspace.Folder, made);

    /// <summary>Every file the configurations kept were read from, and what each answered: a list made again from what is
    /// kept asks none of them, so only asking these again tells that one changed.</summary>
    public FileLook Read { get; } = FileLook.Unbegun();

    /// <summary>How many times it let go of all it kept: a file found changed by a look begun before the last tells nothing
    /// of what is kept now, which was read since.</summary>
    public int Forgotten { get; private set; }

    /// <summary>Lets go of all it kept: a launch profile or a compose file may have come, gone or changed.</summary>
    public void Forget()
    {
        Forgotten++;
        Read.Clear();
        none.Clear();
        made.Clear();
        noContainer.Clear();
        composed = null;
    }
}

/// <summary>What a program made (<see cref="GenerationKept.MadeBy"/>): its configurations and the package drawing for a
/// terminal it reached as it made them.</summary>
public sealed record MadeConfigurations(string? Drawing, IReadOnlyList<RunConfiguration> Configurations);
