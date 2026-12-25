using System.Diagnostics;
using Passenger.App.Aspire;
using Passenger.App.ToolWindows;
using Passenger.Core;
using A = Passenger.App.AppActions;

namespace Passenger.App;

public partial class MainWindow
{
    private void AddAspireActions()
    {
        Add(A.AspireDiscover, ActionTitles.AspireDiscover, ActionGroups.Aspire, context =>
        {
            ShowToolWindow(ToolWindowIds.Aspire);
            IdeErrors.Observe(WorkingAsync(A.AspireDiscover, AspireWords.DiscoveringAppHosts, async () =>
            {
                await Aspire.RefreshAppsAsync();
                return (true, Aspire.Status);
            }));
        }, NeedsAspire);
        Add(A.AspireRefresh, ActionTitles.AspireRefresh, ActionGroups.Aspire, context =>
        {
            ShowToolWindow(ToolWindowIds.Aspire);
            IdeErrors.Observe(WorkingAsync(A.AspireRefresh, AspireWords.RefreshingResources, async () =>
            {
                await Aspire.RequestRefreshAsync();
                return (true, Aspire.Status);
            }));
        },
            c => NeedsAspire(c) ?? (Aspire.SelectedApp is null ? AspireWords.NoAppHostSelected : null));
        // The AppHost whose log the window shows stopped, its services with it, as its log's Stop does.
        Add(A.AspireStopAppHost, ActionTitles.AspireStopAppHost, ActionGroups.Aspire, _ =>
        {
            if (ShownAppHost() is { } app)
            {
                BackgroundWork.Track(session.Aspire.StopGroupAsync(app.Group));
            }
        }, c => NeedsAspire(c) ?? (ShownAppHost() is null ? Refusals.NothingRunning : null));
        // A resource's Debug, Attach, Run without Debugger and Profile are every run of services' (AddServiceActions).
        Add(A.AspireCommand, ActionTitles.AspireCommand, ActionGroups.Aspire, context =>
        {
            if (Aspire.TakePendingCommand() is { } command)
            {
                if (Aspire.Selection is { } chosen && session.Aspire.EndNow(chosen, command))
                {
                    return;
                }
                IdeErrors.Observe(WorkingAsync(A.AspireCommand, AspireWords.RunningCommand, async () =>
                {
                    await Aspire.ExecuteSelectedCommandAsync(command);
                    return (true, Aspire.Status);
                }, takesAgain: () => Aspire.Selection is { } asked && session.Aspire.EndsNow(asked, "stop")));
            }
            else
            {
                ShownAspire().ShowCommandChoices();
            }
        }, NeedsAspireResource);
        Add(A.AspireLogFind, ActionTitles.AspireLogFind, ActionGroups.Aspire, _ => { ShowToolWindow(ToolWindowIds.Aspire); Aspire.ShowPage(RunWindows.LogTab); AspireWindow.OpenFind(); }, NeedsAspire);
        Add(A.AspireShowTrace, ActionTitles.AspireShowTrace, ActionGroups.Aspire, _ => { ShowToolWindow(ToolWindowIds.Aspire); AspireWindow.ShowSelectedTrace(); },
            c => NeedsAspire(c) ?? (aspireView?.Telemetry.SelectedLog is { TraceId.Length: > 0 } ? null : Telemetry.TelemetryWords.NoLogWithTrace));
        Add(A.AspireShowRelatedLogs, ActionTitles.AspireShowRelatedLogs, ActionGroups.Aspire, _ => { ShowToolWindow(ToolWindowIds.Aspire); AspireWindow.ShowRelatedLogs(); },
            c => NeedsAspire(c) ?? (aspireView?.Telemetry is { SelectedTrace: not null, SelectedSpan: not null } ? null : Telemetry.TelemetryWords.NoTraceSpan));
        foreach (string page in AspireModel.Pages)
        {
            // Details is the chosen resource's, beside every resource listed; each found by its tab's former name too, Stats by what it charts.
            string id = AspireModel.PageAction(page);
            Words title = id switch
            {
                A.AspireResources => ActionTitles.AspireResources,
                A.AspireConsole => ActionTitles.AspireConsole,
                A.AspireStats => ActionTitles.AspireStats,
                A.AspireGraph => ActionTitles.AspireGraph,
                A.AspireTelemetry => ActionTitles.AspireTelemetry,
                A.AspireAppHostConsole => ActionTitles.AspireAppHostConsole,
                _ => throw new UnreachableException($"No title for the Aspire window's {page} page"),
            };
            Add(id, title, ActionGroups.Aspire, _ =>
            {
                ShowToolWindow(ToolWindowIds.Aspire);
                Aspire.ShowPage(page);
            }, NeedsAspire, words: id switch
            {
                A.AspireResources => ["Show Aspire Details"],
                A.AspireConsole => ["Show Aspire Console"],
                A.AspireAppHostConsole => ["Show Aspire AppHost console"],
                A.AspireStats => ["Show Aspire Metrics"],
                A.AspireGraph => ["Show Aspire Resource Graph", "Aspire Dependencies"],
                _ => null,
            });
        }
        foreach ((string id, Words title, Passenger.App.Telemetry.TelemetryPage page) in (ReadOnlySpan<(string, Words, Passenger.App.Telemetry.TelemetryPage)>)[
            (A.AspireLogs, ActionTitles.AspireLogs, Passenger.App.Telemetry.TelemetryPage.Logs), (A.AspireTraces, ActionTitles.AspireTraces, Passenger.App.Telemetry.TelemetryPage.Traces)])
        {
            Add(id, title, ActionGroups.Aspire, _ =>
            {
                ShowToolWindow(ToolWindowIds.Aspire);
                AspireWindow.ShowTelemetry(page);
            }, NeedsAspire);
        }
        // The graph as drawn, for a document: Mermaid's flowchart, which renders where Markdown does.
        Add(A.AspireGraphMermaid, ActionTitles.AspireGraphMermaid, ActionGroups.Aspire, _ =>
        {
            if (aspireView?.Graph.Mermaid() is { } flowchart)
            {
                IdeErrors.Observe(CopyAsync(flowchart, AspireWords.CopiedGraph(aspireView.Graph.Nodes.Count)));
            }
        }, c => NeedsAspire(c) ?? (aspireView?.Graph.Nodes.Count is > 0 ? null : AspireWords.GraphShowsNone), words: ["Export Aspire Graph as Mermaid"]);
        Add(A.AspireOpenLink, ActionTitles.AspireOpenLink, ActionGroups.Aspire, _ =>
        {
            if (Aspire.TakePendingLink() is { Scheme: "http" or "https" } link)
            {
                BrowsePage(link);
            }
            else
            {
                ShownAspire().ShowEndpointChoices();
            }
        }, c => NeedsAspire(c) ?? (Aspire.HasPendingLink ? null : Aspire.SelectedResource is not { } resource ? AspireWords.NoResourceSelected
            : AspireModel.Links(resource).Count == 0 ? AspireWords.NoAddress(resource.DisplayName) : null));
        Add(A.AspireDashboard, ActionTitles.AspireDashboard, ActionGroups.Aspire, _ =>
        {
            if (ChosenDashboard() is { } app)
            {
                OpenDashboard(app);
            }
        }, c => NeedsAspire(c) ?? (ChosenDashboard() is null ? AspireWords.NoDashboard : null));
        Add(A.AspireSource, ActionTitles.AspireSource, ActionGroups.Aspire, _ =>
        {
            if (Aspire.SelectedResource?.Source is { } source && Path.IsPathFullyQualified(source))
            {
                GoToAspireSource(new FileLink(source, new Passenger.Text.TextPosition(0, 0)));
            }
        },
            c => NeedsAspire(c) ?? (Aspire.SelectedResource?.Source is { } source && Path.IsPathFullyQualified(source) ? null : AspireWords.NoSourceSelected));
        Add(A.AspireContainer, ActionTitles.AspireContainer, ActionGroups.Aspire, _ =>
        {
            if (Aspire.SelectedContainerId is { } id)
            {
                Aspire.SelectContainer?.Invoke(id);
            }
        }, c => NeedsAspire(c) ?? (Aspire.SelectedContainerId is null ? AspireWords.NoContainerSelected
            : Aspire.SelectContainer is null ? AspireWords.ContainerSelectionUnavailable : null));
    }

    /// <summary>The AppHost the Aspire window shows, where Passenger runs it and knows where its dashboard opens.</summary>
    private AspireAppRun? ChosenDashboard() => Aspire.SelectedApp is { } chosen
        && session.Aspire.FindApp(chosen.AppHostPath) is { Stopping: false, Dashboard: not null } app ? app : null;

    /// <summary>The AppHost whose log the Aspire window shows, while it runs.</summary>
    private AspireAppRun? ShownAppHost() => session.Aspire.Apps.FirstOrDefault(app => app.Console == Aspire.AppHostConsole && app.Runner.IsRunning);

    private Words? NeedsAspireResource(ActionContext context) => NeedsAspire(context) ?? (Aspire.Selection is null ? AspireWords.NoResourceSelected : null);

    /// <summary>Why an action of the Aspire window cannot run: the window serves nothing in the open folder.</summary>
    private Words? NeedsAspire(ActionContext _) => Unserved(ToolWindowIds.Aspire);

    /// <summary>The Aspire window's view, shown first when it is hidden: a menu of the chosen resource's hangs from its toolbar.</summary>
    private AspireView ShownAspire()
    {
        if (!Dock.IsShown(ToolWindowIds.Aspire))
        {
            ShowToolWindow(ToolWindowIds.Aspire);
        }
        return AspireWindow;
    }
}
