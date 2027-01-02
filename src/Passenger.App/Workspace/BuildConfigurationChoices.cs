using System.Runtime.InteropServices;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>The build configuration and platform chosen for the folder, one choice for every build, run, test, publish and
/// evaluation of it: of those its solution declares (as MSBuild reads the solution), or with none, those its projects
/// declare (<see cref="BuildConfigurations.Declared"/>). The one MSBuild takes given none is chosen until another is, and a
/// choice is kept with the folder (<see cref="WorkspaceState.Build"/>), with what the solution maps each project to under
/// it, so the folder opens building as it last did: the default's too where it maps a project otherwise than a build of it
/// given nothing builds it. None is offered where Unity compiles every project itself, each then read in the configuration
/// Unity last compiled it in. A UI-thread object.</summary>
public sealed class BuildConfigurationChoices
{
    private StateDocument<WorkspaceState>? kept;
    private BuildChoice? choice;
    private int reads;

    /// <summary>The choice changed: what every build is given from now on (<see cref="Choice"/>).</summary>
    public event EventHandler? Changed;

    /// <summary>The choices offered changed, as the solution or the projects were read again.</summary>
    public event EventHandler? Listed;

    /// <summary>The configurations offered, in the solution's or the projects' order; none until read.</summary>
    public IReadOnlyList<BuildConfiguration> Offered { get; private set; } = [];

    /// <summary>The one MSBuild takes given none; null until read.</summary>
    public BuildConfiguration? Default { get; private set; }

    /// <summary>Whether those offered are the solution's configurations, else its projects'.</summary>
    public bool OfSolution { get; private set; }

    /// <summary>Why the solution's configurations could not be read, the last time they were asked; null when they were.</summary>
    public Words? Problem { get; private set; }

    /// <summary>What builds are given: null for the one MSBuild takes given none, where it maps each project as a build of it
    /// given nothing builds it.</summary>
    public BuildChoice? Choice => choice;

    /// <summary>The one chosen: <see cref="Choice"/>'s, else the default.</summary>
    public BuildConfiguration? Chosen => choice?.Chosen ?? Default;

    /// <summary>The choice as the folder keeps it: null for the one MSBuild takes given none.</summary>
    public KeptBuildChoice? Kept => choice is { } chosen
        ? new KeptBuildChoice(chosen.Chosen.Configuration, chosen.Chosen.Platform, chosen.OfSolution) { Mapped = [.. chosen.Mapped] }
        : null;

    /// <summary>The choice the folder kept, taken as it opens, before anything is read.</summary>
    public void Take(WorkspaceState state)
    {
        UiThread.Check();
        choice = OfKept(state.Build);
    }

    /// <summary>What builds are given for a choice a folder kept: null for the one MSBuild takes given none.</summary>
    public static BuildChoice? OfKept(KeptBuildChoice? kept) => kept is { Configuration.Length: > 0, Platform.Length: > 0 }
        ? new BuildChoice(new BuildConfiguration(kept.Configuration, kept.Platform), kept.OfSolution) { Mapped = kept.Mapped }
        : null;

    /// <summary>The folder opens on this read of it, before anything of it is evaluated or built: one whose projects Unity
    /// compiles itself takes the configuration Unity compiled them in (<see cref="AsUnityCompiles"/>), whatever was kept; one
    /// that kept none the choice the opening begun ahead of the window made as this would (<paramref name="ahead"/>,
    /// <see cref="HeadStart.Choice"/>), so what that opening evaluated and built is taken as made under it.</summary>
    public void Opens(WorkspaceModel opening, BuildChoice? ahead)
    {
        UiThread.Check();
        if (opening.UnityCompilesAll)
        {
            choice = AsUnityCompiles(opening);
        }
        else
        {
            choice ??= ahead;
        }
    }

    /// <summary>The folder's document from now on, which a choice is kept in.</summary>
    public void Keep(StateDocument<WorkspaceState> document)
    {
        UiThread.Check();
        kept = document;
    }

    /// <summary>Reads what the workspace offers again (the solution's configurations through the folder's project host, else
    /// the projects' as evaluated), and the chosen one's mapping: a choice no longer offered falls back to the default, but a
    /// project's only once the workspace has projects and each one's evaluation is in, as a folder opening has none until its
    /// walk for them lands, and a project not yet evaluated says nothing of what it declares.</summary>
    public async Task ReadAsync(string folder, WorkspaceModel workspace)
    {
        UiThread.Check();
        int mine = ++reads;
        BuildConfiguration? wanted = Chosen;
        if (workspace.UnityCompilesAll)
        {
            // Unity compiles the code itself, as its own configurations say: none is Passenger's to give.
            Take([], null, ofSolution: false, problem: null);
            Set(AsUnityCompiles(workspace));
            return;
        }
        if (workspace.Solution is not { } solution)
        {
            // Nothing is offered before a project's evaluation says what it declares, nor for a folder of none.
            List<ProjectModel> evaluatedProjects = [.. workspace.Projects.Where(p => p.IsEvaluated)];
            IReadOnlyList<BuildConfiguration> declared = evaluatedProjects.Count == 0 ? []
                : BuildConfigurations.Declared(evaluatedProjects.Select(p => (p.Property(CarriedProperties.Configurations), p.Property(CarriedProperties.Platforms))));
            Take(declared, BuildConfigurations.DefaultOf(declared, RuntimeInformation.OSArchitecture), ofSolution: false, problem: null);
            List<ProjectModel> standing = [.. workspace.Projects.Where(p => p.Exists)];
            bool evaluated = standing.Count > 0 && standing.All(p => p.Evaluated is { Complete: true });
            if (evaluated || wanted is null || declared.Any(d => d.Is(wanted)))
            {
                Apply(BuildConfigurations.Chosen(Offered, Default, wanted?.Key), []);
            }
            return;
        }
        (SolutionBuild? read, Words? problem) = await AskAsync(folder, solution.Path, wanted);
        if (mine != reads)
        {
            return;
        }
        if (read is null)
        {
            Problem = problem;
            Listed?.Invoke(this, EventArgs.Empty);
            return;
        }
        (List<BuildConfiguration> declaredBySolution, BuildConfiguration? solutionDefault) = OfferedBy(read);
        Take(declaredBySolution, solutionDefault, ofSolution: true, problem: null);
        BuildConfiguration? chosen = BuildConfigurations.Chosen(Offered, Default, wanted?.Key);
        if (chosen is not null && !Answers(read, chosen))
        {
            // The one kept is gone: the default's mapping is the one to give.
            (read, _) = await AskAsync(folder, solution.Path, chosen);
            if (mine != reads || read is null)
            {
                return;
            }
        }
        Apply(chosen, read.Mapped);
    }

    /// <summary>Chooses one of those offered, its mapping asked of the solution first: nothing changes where it is chosen
    /// already; the folder keeps it. Why not, where the solution could not say.</summary>
    public async Task<Words?> ChooseAsync(string folder, WorkspaceModel workspace, BuildConfiguration configuration)
    {
        UiThread.Check();
        if (Offered.FirstOrDefault(o => o.Is(configuration)) is not { } offered)
        {
            return WorkspaceWords.ConfigurationNotOffered(configuration.Key);
        }
        if (Chosen is { } now && now.Is(offered))
        {
            return null;
        }
        int mine = ++reads;
        IReadOnlyList<SolutionBuilt> mapped = [];
        if (OfSolution && workspace.Solution is { } solution)
        {
            (SolutionBuild? read, Words? problem) = await AskAsync(folder, solution.Path, offered);
            if (read is null)
            {
                return problem;
            }
            if (mine != reads)
            {
                return null;
            }
            mapped = read.Mapped;
        }
        Apply(offered, mapped);
        return null;
    }

    /// <summary>What a run naming a build configuration of its own by its key builds as, in place of the folder's choice: the
    /// folder's choice where it names the one chosen, else the one named with what the solution maps each project to under
    /// it, asked of the solution, nothing for the one MSBuild takes given none where that changes nothing
    /// (<see cref="Of"/>); why not where it is not offered, or the solution could not say.</summary>
    public async Task<(BuildChoice? Choice, Words? Problem)> ForRunAsync(string folder, WorkspaceModel workspace, string named)
    {
        UiThread.Check();
        if (BuildConfiguration.Of(named) is not { } wanted || (Chosen is { } now && now.Is(wanted)))
        {
            return (choice, null);
        }
        // Before what is offered is read, the one named is given as named.
        BuildConfiguration? offered = Offered.Count == 0 ? wanted : Offered.FirstOrDefault(o => o.Is(wanted));
        if (offered is null)
        {
            return (null, OfSolution ? WorkspaceWords.ConfigurationNotInSolution(wanted.Key) : WorkspaceWords.ConfigurationNotInProjects(wanted.Key));
        }
        if (workspace.Solution is not { } solution)
        {
            return (Of(offered, ofSolution: false, []), null);
        }
        (SolutionBuild? read, Words? problem) = await AskAsync(folder, solution.Path, offered);
        return read is null ? (null, problem) : (Of(offered, ofSolution: true, read.Mapped), null);
    }

    /// <summary>What builds are given for one offered and what the solution maps each project to under it (<see cref="Of(BuildConfiguration?, BuildConfiguration, bool, IReadOnlyList{SolutionBuilt})"/>).</summary>
    private BuildChoice? Of(BuildConfiguration offered, bool ofSolution, IReadOnlyList<SolutionBuilt> mapped) => Of(Default, offered, ofSolution, mapped);

    /// <summary>What builds are given for one offered and what the solution maps each project to under it, given the default
    /// (<paramref name="fallback"/>): nothing for the default where it maps each as a build of it given nothing builds it
    /// (<see cref="BuildConfigurations.MapsAsGivenNone"/>), or with no solution where it is that build (Debug|AnyCPU); a
    /// default of one processor's (a WinUI app's) is given.</summary>
    public static BuildChoice? Of(BuildConfiguration? fallback, BuildConfiguration offered, bool ofSolution, IReadOnlyList<SolutionBuilt> mapped) =>
        fallback is not null && offered.Is(fallback) && (ofSolution ? BuildConfigurations.MapsAsGivenNone(mapped) : offered.Is(BuildConfigurations.GivenNone)) ? null
        : new BuildChoice(offered, ofSolution) { Mapped = mapped };

    /// <summary>The configurations a solution declares, in its order, and the one a build given none takes, this machine's
    /// processor's where the solution offers it as one processor's (<see cref="BuildConfigurations.Here"/>).</summary>
    public static (List<BuildConfiguration> Declared, BuildConfiguration? Default) OfferedBy(SolutionBuild read)
    {
        List<BuildConfiguration> declared = [.. read.Declared.Select(c => new BuildConfiguration(c.Configuration, c.Platform))];
        return (declared, BuildConfigurations.Here(declared, read.Default is { } fallback ? new BuildConfiguration(fallback.Configuration, fallback.Platform) : null,
            RuntimeInformation.OSArchitecture));
    }

    /// <summary>Whether a solution's answer maps its projects for <paramref name="chosen"/>, the one it was asked of.</summary>
    public static bool Answers(SolutionBuild read, BuildConfiguration chosen) =>
        read.Taken is not { } taken || chosen.Is(new BuildConfiguration(taken.Configuration, taken.Platform));

    private static async Task<(SolutionBuild? Read, Words? Problem)> AskAsync(string folder, string solution, BuildConfiguration? chosen)
    {
        try
        {
            SolutionBuild read = await BackgroundWork.Run(async () => await (await ProjectHosts.ForAsync(folder)).SolutionBuildAsync(solution, CancellationToken.None,
                chosen is null ? null : new SolutionConfiguration(chosen.Configuration, chosen.Platform)));
            return read.Problem is { } problem ? (null, WorkspaceWords.SolutionUnread(Path.GetFileName(solution), Words.Verbatim(problem))) : (read, null);
        }
        catch (ProjectHostFailed failed)
        {
            return (null, WorkspaceWords.SolutionUnread(Path.GetFileName(solution), failed.Why));
        }
        catch (Exception unread) when (unread is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return (null, WorkspaceWords.SolutionUnread(Path.GetFileName(solution), RefusedException.Of(unread)));
        }
    }

    private void Take(IReadOnlyList<BuildConfiguration> offered, BuildConfiguration? fallback, bool ofSolution, Words? problem)
    {
        bool same = offered.Count == Offered.Count && offered.Zip(Offered).All(p => p.First.Is(p.Second) && p.First.Key == p.Second.Key)
            && (fallback?.Key == Default?.Key) && ofSolution == OfSolution;
        Offered = offered;
        Default = fallback;
        OfSolution = ofSolution;
        Problem = problem;
        if (!same)
        {
            Listed?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>The one chosen and its mapping given from now on, kept with the folder: nothing for the default where nothing
    /// changes what it builds (<see cref="Of"/>).</summary>
    private void Apply(BuildConfiguration? chosen, IReadOnlyList<SolutionBuilt> mapped) =>
        Set(chosen is null || Default is null ? null : Of(chosen, OfSolution, mapped));

    /// <summary>What a folder whose projects Unity compiles itself (<see cref="WorkspaceModel.UnityCompilesAll"/>) is read
    /// as, ahead of its window too: the configuration Unity last compiled the editor's code in, as the folder's read found it
    /// (<see cref="WorkspaceModel.UnityCompiledAs"/>), so its projects find the outputs they reference one another by; null
    /// for Debug, what MSBuild takes given none, where Unity has compiled nothing yet, or for any other folder.</summary>
    public static BuildChoice? AsUnityCompiles(WorkspaceModel workspace) =>
        workspace is { UnityCompilesAll: true, UnityCompiledAs: { } compiled }
            && !compiled.Equals(BuildConfigurations.GivenNone.Configuration, StringComparison.OrdinalIgnoreCase)
            ? new BuildChoice(new BuildConfiguration(compiled, BuildConfigurations.AnyCpu), OfSolution: false) : null;

    /// <summary>What builds are given from now on, kept with the folder; Changed where it differs.</summary>
    private void Set(BuildChoice? next)
    {
        bool same = next is null ? choice is null
            : choice is not null && choice.Chosen.Key == next.Chosen.Key && choice.OfSolution == next.OfSolution
              && choice.Mapped.SequenceEqual(next.Mapped);
        choice = next;
        if (kept is { } document)
        {
            KeptBuildChoice? keeping = Kept;
            if (document.Value.Build != keeping && !(document.Value.Build is { } was && keeping is not null && was.Same(keeping)))
            {
                document.Set(document.Value with { Build = keeping });
            }
        }
        if (!same)
        {
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}

/// <summary>A folder's build configuration chosen, as kept: the configuration and platform, whether they are its solution's,
/// and what the solution mapped each project to under them as last read.</summary>
public sealed record KeptBuildChoice(string Configuration, string Platform, bool OfSolution)
{
    [KeptPath(As = typeof(KeptMapping))]
    public List<SolutionBuilt> Mapped { get; init; } = [];

    /// <summary>Whether another is the same choice with the same mapping.</summary>
    public bool Same(KeptBuildChoice other) =>
        Configuration == other.Configuration && Platform == other.Platform && OfSolution == other.OfSolution && Mapped.SequenceEqual(other.Mapped);
}

/// <summary>A <see cref="SolutionBuilt"/> as a folder keeps it, its project a path: the project host's own record bears no mark.</summary>
internal sealed record KeptMapping([property: KeptPath] string Project, string Configuration, string Platform);
