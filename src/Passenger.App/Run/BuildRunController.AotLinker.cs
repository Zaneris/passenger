using Passenger.App.Packages;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App.Run;

/// <summary>An app published with native AOT on Windows: offered the package that links it there, on every machine alike. Whether Visual
/// Studio's C++ tools are here is never looked for to decide it.</summary>
public sealed partial class BuildRunController
{
    /// <summary>The publish as it goes on, its project given the package or left as it is, as the person says; or why it doesn't, null for one they
    /// called off. "Without it" is kept for the project. An agent isn't asked: its publish goes on as the project stands, told of the package.</summary>
    private async Task<(PublishRequest? Request, Words? Why)> OfferAotLinkerAsync(ProjectModel project, PublishRequest request, CancellationToken stop)
    {
        if (!OperatingSystem.IsWindows() || request.AotFor is not { } runtime || !AotLinkerPackage.Links(request.Framework ?? project.RunFramework ?? string.Empty, runtime) || AotLinkerPackage.IsIn(project)
            || session.Publishing.GoesWithoutAotLinker(project.Path))
        {
            return (request, null);
        }
        if (Mcp.AgentCall.Current is not null || parts.AsksNoOne || parts.AskAotLinker is not { } ask)
        {
            return (request with { Told = [LaunchWords.AotLinkerTold(AotLinkerPackage.Id)] }, null);
        }
        switch (await ask(project.Shown, stop))
        {
            case AotLinkerAnswer.Without:
                session.Publishing.GoWithoutAotLinker(project.Path, true);
                return (request, null);
            case AotLinkerAnswer.Add:
                using (BackgroundWork.Scope())
                {
                    return await AddedAsync();
                }
            default:
                return (null, null);
        }

        async Task<(PublishRequest?, Words?)> AddedAsync()
        {
            PackageOutcome given = await session.Packages.InstallAsync(project, AotLinkerPackage.Id, AotLinkerPackage.Version);
            if (given.Failure(PackagesWords.NotAdded(Words.Verbatim(AotLinkerPackage.Id), Words.Verbatim(project.Shown))) is { } failed)
            {
                return (null, failed);
            }
            await session.ProjectsAsWrittenAsync(null, stop);
            return (request, null);
        }
    }
}

/// <summary>What a person says to a publish that offers the package: put it into the project and publish, publish without it, or not at all.</summary>
public enum AotLinkerAnswer
{
    Cancel,
    Add,
    Without,
}
