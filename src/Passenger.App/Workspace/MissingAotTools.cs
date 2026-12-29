using Passenger.App.Packages;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Host;
using Passenger.Workspace;

namespace Passenger.App.Workspace;

/// <summary>What of the system's the .NET SDK needs to publish a project with native AOT and this machine lacks: what it is, and
/// the programs or the processor that go with it.</summary>
public sealed record MissingAotTool(string Project, AotTool Tool, IReadOnlyList<string> Names)
{
    /// <summary>What a person or an agent is told of it.</summary>
    public Words Said => Tool switch
    {
        AotTool.Linker => PackagesWords.AotLinkerMissing(programs: Plural.Either(Words.Names(Names))),
        AotTool.SymbolStripper => PackagesWords.AotStripperMissing(programs: Plural.Either(Words.Names(Names))),
        AotTool.XcodeTools => PackagesWords.AotXcodeToolsMissing,
        _ => PackagesWords.AotVisualStudioToolsMissing(package: Words.Verbatim(AotLinkerPackage.Id), processor: Words.Verbatim(string.Concat(Names))),
    };
}

/// <summary>What the folder's apps for native AOT can't be published here for want of, asked of the SDK as an app is
/// evaluated and again, where something was missing, as the window comes back in front. A folder with no such app costs a look at its projects' properties.</summary>
public sealed class MissingAotTools(Func<(string? Folder, WorkspaceModel? Workspace, IReadOnlyList<ProjectModel> Projects)> open, string state) : LookedAgain<MissingAotTool>
{
    /// <summary>What each app lacks, null for nothing, with the evaluation it was asked of.</summary>
    private Dictionary<string, (ProjectModel Of, MissingAotTool? Missing)> known = new(PathNames.Comparer);

    /// <summary>The person may have put in what was missing: the next look asks of it again.</summary>
    public void Back() => known = known.Where(k => k.Value.Missing is null).ToDictionary(PathNames.Comparer);

    protected override async Task<IReadOnlyList<MissingAotTool>> FindAsync()
    {
        (string? folder, WorkspaceModel? workspace, IReadOnlyList<ProjectModel> projects) = open();
        if (folder is null || projects.Count == 0)
        {
            return [];
        }
        Dictionary<string, (ProjectModel Of, MissingAotTool? Missing)> before = known;
        Dictionary<string, (ProjectModel Of, MissingAotTool? Missing)> now = await BackgroundWork.Run(() => EachAsync(folder, workspace, projects, before));
        if (before == known)
        {
            known = now;
        }
        return [.. now.Values.Select(k => k.Missing).OfType<MissingAotTool>()];
    }

    private async Task<Dictionary<string, (ProjectModel Of, MissingAotTool? Missing)>> EachAsync(string folder, WorkspaceModel? workspace, IReadOnlyList<ProjectModel> projects,
        Dictionary<string, (ProjectModel Of, MissingAotTool? Missing)> before)
    {
        Dictionary<string, (ProjectModel, MissingAotTool?)> now = new(PathNames.Comparer);
        foreach (ProjectModel app in projects.Where(p => p.Exists && string.Equals(p.Property(MSBuildNames.PublishAot), "true", StringComparison.OrdinalIgnoreCase)))
        {
            if (before.TryGetValue(app.Path, out (ProjectModel Of, MissingAotTool? Missing) last) && ReferenceEquals(last.Of, app))
            {
                now[app.Path] = last;
            }
            else if (WorkspaceTrust.Trusts(folder) && await AskAsync(folder, workspace, app).ConfigureAwait(false) is { } answer)
            {
                now[app.Path] = (app, answer.Missing is { } tool ? new MissingAotTool(app.Path, tool, answer.Names) : null);
            }
        }
        return now;
    }

    /// <summary>The SDK's answer for one app; null where it has none, and the next look asks again.</summary>
    private async Task<AotToolsAnswer?> AskAsync(string folder, WorkspaceModel? workspace, ProjectModel app)
    {
        string own = Path.Combine(UserTemporary.OfThisProcess(UserTemporary.Own(UserTemporary.Of(state, UserTemporary.AotLooks))), "tools-" + FileNames.Hash(app.Path, 16)), why;
        try
        {
            ProjectHost host = await ProjectHosts.ForAsync(folder, CancellationToken.None).ConfigureAwait(false);
            AotToolsAnswer answer = await host.AotToolsAsync(new AotToolsParams(app.Path, ProjectModels.Properties(workspace, app), app.TargetFrameworks.Count > 1 ? app.RunFramework : null, own)).ConfigureAwait(false);
            if (answer.Problem is not { } problem)
            {
                return answer;
            }
            why = problem;
        }
        catch (Exception failed) when (failed is ProjectHostFailed or IOException or UnauthorizedAccessException || ChildFailures.Of(failed))
        {
            why = failed is ProjectHostFailed host ? host.Why.English : failed.Message;
        }
        IdeErrors.Write($"Whether {app.Name} can be published with native AOT here is not known: {why}");
        return null;
    }

    protected override bool Same(IReadOnlyList<MissingAotTool> one, IReadOnlyList<MissingAotTool> other) =>
        one.Select(m => (m.Project, m.Tool, string.Join('\n', m.Names))).SequenceEqual(other.Select(m => (m.Project, m.Tool, string.Join('\n', m.Names))));
}
