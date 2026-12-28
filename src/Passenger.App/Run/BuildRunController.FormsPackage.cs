using Passenger.App.Packages;
using Passenger.Core;
using Passenger.Workspace;
using Passenger.Workspace.WinForms;

namespace Passenger.App.Run;

/// <summary>A Windows Forms app started on macOS or Linux whose project lacks the package it runs with there: given it as any
/// package is put in, one step of Undo, once the person agrees.</summary>
public sealed partial class BuildRunController
{
    /// <summary>Null where the project a configuration runs has all it needs, or has been given it; else why not, for one the
    /// person said no to nothing more than that it lacks it.</summary>
    private async Task<Words?> GiveFormsPackageAsync(RunConfiguration chosen, CancellationToken stop)
    {
        if (chosen.Program.Length > 0 || chosen.IsContainer || Lacking() is not { } project)
        {
            return null;
        }
        Words lacks = LaunchWords.CannotRunHere(chosen.Name, ProjectWords.FormsLacksPackage(FormsPackage.Id));
        // An agent puts it in by its own tool, its answer naming the package.
        if (Mcp.AgentCall.Current is not null || parts.AsksNoOne || parts.AskFormsPackage is not { } ask || !await AskedAsync())
        {
            return lacks;
        }
        PackageOutcome given = await session.Packages.InstallAsync(project, FormsPackage.Id, FormsPackage.Version);
        if (given.Failure(PackagesWords.NotAdded(Words.Verbatim(FormsPackage.Id), Words.Verbatim(project.Shown))) is { } failed)
        {
            return failed;
        }
        await session.ProjectsAsWrittenAsync(null, stop);
        return null;

        ProjectModel? Lacking() => session.Projects.FirstOrDefault(p => PathNames.Same(p.Path, chosen.Project)) is { IsRunnable: true } own && own.LacksFormsPackage(chosen.Framework) ? own : null;

        async Task<bool> AskedAsync()
        {
            // The person's answer takes as long as it takes: the start's hold on what is drawn is let go meanwhile.
            BackgroundWork.End();
            try
            {
                return await ask(project.Shown, stop);
            }
            finally
            {
                BackgroundWork.Begin();
            }
        }
    }
}
