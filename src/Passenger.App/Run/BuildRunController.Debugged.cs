using Passenger.App.ToolWindows;
using Passenger.Core;

namespace Passenger.App.Run;

/// <summary>The Debug window's own Rerun and Stop (#3809), of the program whose tab it shows, whatever the toolbar's
/// configuration is: the others debugged, and what Run runs, go on.</summary>
public sealed partial class BuildRunController
{
    /// <summary>Why the Debug window's Rerun can't start the program of a tab again: the folder's trust, or that Debug started
    /// it for no configuration (a test run's, a game its editor plays).</summary>
    public Words? WhyNotRerunDebugged(DebugTab shown)
    {
        DebugTab tab = shown.Companion ?? shown;
        return Untrusted() ?? (!tab.StartedElsewhere && (ServiceDebugged(tab) is not null || profileTabs.ContainsKey(tab.Name) || debugged.ContainsKey(tab.Name)) ? null : Refusals.NothingToRerun(tab.Name));
    }

    /// <summary>The Debug window's Rerun: the program of its tab ended where it runs, built again and debugged again as its
    /// configuration stands now; a service of a run or one of several programs alone, the others debugged on. Null once its
    /// session is open, else why not, said.</summary>
    public async Task<Words?> RerunDebuggedAsync(DebugTab shown)
    {
        UiThread.Check();
        DebugTab tab = shown.Companion ?? shown;
        if (WhyNotRerunDebugged(tab) is { } refused)
        {
            return Said(refused);
        }
        if (ServiceDebugged(tab) is ({ } run, { } service))
        {
            return await DebugServiceAsync(run, service.Name, service);
        }
        if (profileTabs.TryGetValue(tab.Name, out (RunConfiguration Profile, RunConfiguration Project, int Place) member))
        {
            return Answered(await RestartProfileTabAsync(tab.Name, member.Profile, member.Project, member.Place));
        }
        (RunConfiguration last, string? arguments) = debugged[tab.Name];
        RunConfiguration configuration = session.Configurations.All.FirstOrDefault(c => c.Name == last.Name) ?? last;
        IReadOnlyList<(DebugTab Tab, int Copy)> copies = session.Debug.CopiesOf(configuration.Name);
        if (copies.Count > 1 && copies.FirstOrDefault(c => c.Tab == tab) is { Tab: not null } own)
        {
            return Answered(await RestartDebuggedCopyAsync(configuration, arguments, tab, own.Copy));
        }
        if (awaited.FindLast(a => a.Start == AppActions.Debug && a.Name == configuration.Name && GoesOn(a)) is { } waiting)
        {
            // Asked again while it shuts down, it is ended at once.
            waiting.EndNow();
            return null;
        }
        LeaveStepsOut(configuration.Name);
        bool goesOn = !tab.IsLive || await RestartsAsync(configuration.Name, AppActions.Debug, says => session.Debug.StopAsync(tab, now: false, says));
        return session.IsEnded ? Refusals.SolutionClosed : goesOn ? await DebugAsync(configuration, arguments) : Said(StoppedRestarting(configuration.Name));

        Words? Answered(Words? why) => why is null ? null : Said(why);
    }

    /// <summary>The Debug window's Stop: the program of its tab ended alone, a start of it under way given up.</summary>
    public void StopDebugged(DebugTab shown)
    {
        UiThread.Check();
        DebugTab tab = shown.Companion ?? shown;
        string configuration = profileTabs.TryGetValue(tab.Name, out (RunConfiguration Profile, RunConfiguration Project, int Place) member) ? member.Profile.Name : tab.Name;
        GiveUp(a => a.Name == configuration);
        SayStopped(configuration);
        if (tab.State == Debugging.DebugState.Starting)
        {
            foreach ((string _, Working work) in starts.FindAll(s => s.Configuration == configuration && !s.Work.HasEnded))
            {
                work.Cancel();
            }
        }
        IdeErrors.Observe(session.Debug.StopAsync(tab));
    }

    /// <summary>The service of one of the folder's runs of services a tab debugs, with its run; null for any other.</summary>
    private (ServiceRun Run, IRunService Service)? ServiceDebugged(DebugTab tab) =>
        session.ServiceRuns.SelectMany(run => run.Services.Where(service => run.SessionName(service) == tab.Name).Select(service => ((ServiceRun, IRunService)?)(run, service))).FirstOrDefault();
}
