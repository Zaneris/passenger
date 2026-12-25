using Passenger.App.CSharp;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>Where what the status bar says has more to see: a project's load problem in Problems' Toolset, Environment,
/// the download page of a .NET SDK the folder wants, a solution that does not read where it stops, a build's problems in
/// Problems' Build, Hot Reload's edits in its tab, a binding error stopped at in Bindings, a test run in Unit Tests, an
/// internal error in IDE Internal Errors, a state file set aside in the file manager, the log where the words say it
/// says why, a language server left stopped started again, and a run's service Detach cannot let go restarted. A click on
/// the words, or Enter on them, goes there.</summary>
public partial class MainWindow
{
    /// <summary>Where a click on the status bar's words goes now, null when nowhere.</summary>
    public StatusPlace? StatusPlace => status.Place;

    /// <summary>Says something in the status bar, with where a click on it goes; the same words said again keep the place
    /// they had (a failed build's words, said again as the reason Run or a test run did not start).</summary>
    private void Say(Words said, StatusPlace? more = null) => SayAs(said, more, Urgency.Polite);

    /// <summary>Says why something the person asked for was refused, with the way on, heard at once.</summary>
    private void Refuse(Words why, StatusPlace? more = null)
    {
        lastRefusal = (lastRefusal.Count + 1, why, more);
        SayAs(why, more, Urgency.Assertive);
    }

    /// <summary>The last refusal said, and how many have been.</summary>
    private (int Count, Words? Why, StatusPlace? More) lastRefusal;

    /// <summary>Refuses as <see cref="Refuse"/> does, handing back why, for what answers with it.</summary>
    private Words Refused(Words why)
    {
        Refuse(why);
        return why;
    }

    /// <summary>Observes an action that asks git first: what git could not say refuses it, in the status bar.</summary>
    private void ObserveGit(Task asked)
    {
        IdeErrors.Observe(Told());

        async Task Told()
        {
            try
            {
                await asked;
            }
            catch (Passenger.Vcs.GitUnreadException unread)
            {
                ActionWork.Tell(false, unread.Why);
                Refuse(unread.Why);
            }
        }
    }

    private void SayAs(Words said, StatusPlace? more, Urgency urgency)
    {
        if (more is null || (status.Text == said && status.Place is not null))
        {
            status.Tell(said, urgency);
            return;
        }
        status.Say(said, null, more, urgency);
    }

    /// <summary>A project's load problem in Problems' Toolset, Environment, its row chosen.</summary>
    private StatusPlace LoadProblemPlace(ProjectLoadProblem problem) => StatusPlace.Problems(Dock, Bottom.Problems, ProblemsTab.Toolset,
        p => p.Path is { } path && PathNames.Same(path, problem.Project) && p.Message == problem.Message);

    /// <summary>A failed binding in Problems' Bindings, its row chosen.</summary>
    private StatusPlace BindingPlace(Run.Problem failed) => StatusPlace.Problems(Dock, Bottom.Problems, ProblemsTab.Bindings,
        p => p.Path == failed.Path && p.Position == failed.Position && p.Message == failed.Message);

    /// <summary>IDE Internal Errors, the latest (the one said) chosen, as the status bar's red mark opens them.</summary>
    private StatusPlace ErrorsPlace => new(WindowWords.SeeInErrors, () => ShowErrors());

    /// <summary>A state file set aside, chosen in the file manager.</summary>
    private StatusPlace SetAsidePlace(string kept) =>
        new(WindowWords.ShowInFileManager(Path.GetFileName(kept), FileManager.Name), () => ShowInFileManager(kept));

    /// <summary>A solution that does not read, open in the editor where its reader stopped.</summary>
    private StatusPlace UnreadSolutionPlace(UnreadSolution unread) => new(WindowWords.OpenWhereItStops(Path.GetFileName(unread.Path)), () =>
    {
        if (OpenFile(unread.Path) is null && UnreadPosition(unread) is { } at)
        {
            NavigateTo(unread.Path, at);
        }
    });

    /// <summary>Help, Show Log: the log chosen in the file manager.</summary>
    private StatusPlace LogPlace => new(WindowWords.ShowLogIn(FileManager.Name), ShowLog);

    /// <summary>For a Passenger the system translates that loads none of the system's own SDKs, the Passenger built for this
    /// computer; for an SDK a global.json asks for, that global.json opened, as a build that failed on the SDK it chose
    /// opens it; else none, the words naming what is missing.</summary>
    private StatusPlace? SdkPlace(MissingSdk missing) => missing.ForOtherProcessor || DotnetWant.Lack == DotnetLack.OtherProcessor ? SystemsOwnPlace
        : missing is { Asked: not null, GlobalJson: { } file } ? new(Run.BuildWords.OpenFile(Path.GetFileName(file)), () => NavigateTo(PathNames.Canonical(file), new Text.TextPosition(0, 0)))
        : null;

    /// <summary>The latest release's Passenger for this system's own processor, downloaded in the browser.</summary>
    private StatusPlace SystemsOwnPlace => new(WindowWords.DownloadThisComputers, () => Browse(Updates.Releases.ThisSystemsDownload));

    /// <summary>Restart C# Language Server, run as its menu item runs it.</summary>
    private StatusPlace RestartCSharpPlace => StartAgainPlace(() => Request(AppActions.RestartCSharpServer));

    /// <summary>The way on from an action's refusal, or null: Detach of a run's service Hot Reload changed, which its runtime
    /// lets no debugger go of, restarts it without the debugger (Run Service without Debugger).</summary>
    private StatusPlace? RefusalPlace(string action) =>
        action == AppActions.Detach && session.Debug.Session is { } debugged && session.Debug.HotReloadChanged(debugged)
        && buildRun.ServiceDebuggedBy(debugged) is ({ } run, { } service)
            ? new StatusPlace(WindowWords.RestartWithoutDebugger(service.Name), () => IdeErrors.Observe(buildRun.RunServiceAsync(run, service.Name, service)))
            : null;

    /// <summary>A language server left stopped, started again as <paramref name="again"/> starts it.</summary>
    private static StatusPlace StartAgainPlace(Action again) => new(WindowWords.StartItAgain, again);
}
