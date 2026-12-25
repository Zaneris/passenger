using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.Core;
using Passenger.App.Containers;
using Passenger.App.Debugging;
using Passenger.App.Telemetry;
using Passenger.App.ToolWindows;

namespace Passenger.Tests;

/// <summary>A project run that collects its logs and traces does so however it starts: Debug and Profile tell its program
/// of its dashboard through the same plan Run does, its records beside the program's console (the Debug window's, the Run
/// window's), and Stop takes the dashboard down with the program. Alone, as it
/// debugs and profiles through the window; against a Linux engine that already holds the dashboard's image.</summary>
[Collection(ProcessAlone.Name)]
public sealed class ProjectTelemetryStartsTests
{
    /// <summary>A project debugged, then profiled, as one flow, every step needing a container engine and the
    /// dashboard's image, each in an instance of its own: each start sending its logs to its dashboard and Stop taking
    /// the dashboard down.</summary>
    [AvaloniaFact]
    public void A_project_debugged_and_profiled_sends_its_logs_to_its_dashboard_and_Stop_takes_the_dashboard_down()
    {
        Flow.StepApart<ProjectTelemetryStartsTests>("a project debugged or profiled sends its logs to its dashboard and Stop takes the dashboard down (AppActions.Debug)", t => t.A_project_debugged_or_profiled_sends_its_logs_to_its_dashboard_and_Stop_takes_the_dashboard_down(AppActions.Debug));
        Flow.StepApart<ProjectTelemetryStartsTests>("a project debugged or profiled sends its logs to its dashboard and Stop takes the dashboard down (AppActions.Profile)", t => t.A_project_debugged_or_profiled_sends_its_logs_to_its_dashboard_and_Stop_takes_the_dashboard_down(AppActions.Profile));
    }

    private void A_project_debugged_or_profiled_sends_its_logs_to_its_dashboard_and_Stop_takes_the_dashboard_down(string start)
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        Assert.SkipWhen(!Ui.AwaitPumped(Waiting.Apart(() => ContainerEngine.Shared.RunAsync(["image", "inspect", ContainerTelemetry.Image],
            TimeSpan.FromSeconds(30).Scaled())), $"docker image inspect {ContainerTelemetry.Image}", TimeSpan.FromSeconds(30) + TestFolders.Spare).Succeeded,
            $"The engine lacks the dashboard's image, which no test pulls: pull {ContainerTelemetry.Image} to run it");
        using HeldPort held = new();
        int port = held.Port;
        string folder = ProjectTelemetryTests.Shop(port);
        MainWindow window = ContainerRunsTests.Open(folder);
        ProjectTelemetryTests.Collect(window);
        string? project = null;
        try
        {
            string? refused = Ui.Await(start == AppActions.Debug ? window.DebugAsync() : window.ProfileAsync(), $"{start} to start the project with its dashboard",
                TimeSpan.FromMinutes(5))?.English;
            Assert.True(refused is null, $"{refused}{Ui.BuildErrors(window)}");
            held.LetGo(HeldPort.GateIn(folder));
            RunDashboard dashboard = Assert.Single(window.Session.Dashboards);
            project = dashboard.ProjectName;
            string? answered = null;
            Assert.True(Ui.Pumped(() => (answered = ProjectTelemetryTests.Answer(port)) == "in stock", TimeSpan.FromMinutes(1)), $"web did not answer: {answered}");
            window.ShowToolWindow(ToolWindowIds.Containers);
            ContainersView view = window.ContainersWindow;
            Ui.WaitFor(() => view.Choose(row => row.Key == $"project:{project}"), "the dashboard's project in the Containers window", TimeSpan.FromMinutes(1));
            ToggleButton tab = view.GetVisualDescendants().OfType<ToggleButton>().Single(t => t.Name == "containersTelemetryTab");
            Ui.WaitFor(() => tab.IsVisible, "the Telemetry tab of a run that collects telemetry");
            Ui.Click(tab);
            Ui.WaitFor(() => ProjectTelemetryTests.Logged(view.Telemetry) is not null,
                $"web's log of its order at its dashboard under {start} ({view.Telemetry.LogsStatus})", TimeSpan.FromMinutes(1));
            Assert.StartsWith("shop-web", ProjectTelemetryTests.Logged(view.Telemetry)!.Data.GetProperty("resourceName").GetString(), StringComparison.Ordinal);
            // Beside the program's console too: the Debug window's for its session, the Run window's for Profile's.
            Control beside = start == AppActions.Debug ? window.DebugWindow : window;
            window.ShowToolWindow(start == AppActions.Debug ? ToolWindowIds.Debug : ToolWindowIds.Run);
            Ui.Settle();
            ToggleButton besideTab = beside.GetVisualDescendants().OfType<ToggleButton>().Single(t => t.Name == (start == AppActions.Debug ? "debugTelemetryTab" : "runTelemetryTab"));
            Ui.WaitFor(() => besideTab.IsEffectivelyVisible, $"the Telemetry tab beside the console of the program {start} started");
            Ui.Click(besideTab);
            RunTelemetryTests.CheckNames(beside);
            TelemetryView besideView = start == AppActions.Debug ? window.DebugWindow.Telemetry.View : window.BottomPanel.RunWindow.Telemetry.View;
            Ui.WaitFor(() => ProjectTelemetryTests.Logged(besideView) is not null, $"web's log beside its console under {start} ({besideView.LogsStatus})", TimeSpan.FromMinutes(1));
            if (start == AppActions.Debug)
            {
                Flow.Step("the reported span location captures the next request's caller without a language server",
                    () => CaptureCaller(window, besideView, port));
            }
        }
        finally
        {
            window.Perform(AppActions.Stop);
            if (project is not null)
            {
                Docker.TakenDown(project, $"Stop to take the dashboard down with the program {start} started");
            }
        }
        Assert.Equal(string.Empty, Docker.Run("network", "ls", "-q", "--filter", $"label=com.docker.compose.project={project}"));
        Ui.WaitFor(() => window.Session.Dashboards.Count == 0, "the session to let go of the dashboard");
        Assert.Empty(window.Debugger.Breakpoints.All);
        window.Close();
    }

    private static void CaptureCaller(MainWindow window, TelemetryView pages, int port)
    {
        ProjectTelemetryTests.SelectLog(pages, ProjectTelemetryTests.Logged(pages)!);
        Ui.Click(window.DebugWindow.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "telemetryShowTrace" && button.IsEffectivelyVisible));
        Ui.WaitFor(() => pages.SelectedSpan?.Span.Name == "Place order", () => $"the order's span ({pages.TracesStatus})", TimeSpan.FromMinutes(1));
        // No language server. Only the valid reported location opens a document.
        OpenSpan("Moved file");
        Assert.Null(window.EditorArea.Active);
        OpenSpan("Stale line");
        Assert.Null(window.EditorArea.Active);
        OpenSpan("Place order");
        RunTelemetryTests.AtCall(window, "Report(span, log);");
        string path = window.EditorArea.Active!.Path;
        int line = window.EditorArea.CodeEditor.CaretPosition.Line;
        Assert.True(window.Perform(AppActions.MuteBreakpoints));
        Assert.Equal(TelemetryWords.MutedCapture.English, window.Actions.WhyNot(AppActions.CaptureTelemetry, window.Actions.Context())?.English);
        Assert.False(window.Perform(AppActions.CaptureTelemetry));
        Assert.Empty(window.Debugger.Breakpoints.In(path));
        Assert.True(window.Perform(AppActions.MuteBreakpoints));
        Assert.True(window.Perform(AppActions.CaptureTelemetry), window.Status);
        Ui.WaitFor(() => window.Debugger.Breakpoints.In(path).Any(b => b.Line == line && b.Status == BreakpointStatus.Bound),
            () => $"the capture to bind at {path} line {line + 1} ({window.Status})");
        LineBreakpoint point = Assert.Single(window.Debugger.Breakpoints.In(path));
        Assert.True(point.Temporary);
        Assert.NotNull(point.Snapshot);
        Assert.True(window.Perform(AppActions.CaptureTelemetry), window.Status);
        Ui.Settle();
        Assert.Same(point, Assert.Single(window.Debugger.Breakpoints.In(path)));

        Assert.True(Ui.Pumped(() => ProjectTelemetryTests.Answer(port) == "in stock", TimeSpan.FromMinutes(1)), "The captured request did not finish");
        Ui.WaitFor(() => window.BottomPanel.Debug.Snapshots.Count == 1 && window.Debugger.Breakpoints.In(path).Count == 0,
            "one snapshot and no remaining breakpoint");
        TakenSnapshot snapshot = Assert.Single(window.BottomPanel.Debug.Snapshots);
        Assert.Equal(line + 1, snapshot.Top?.Line);
        Assert.True(window.Perform(AppActions.ShowDebugSnapshots), window.Status);
        Ui.Settle();
        Ui.Click(Ui.Row(window.DebugWindow.SnapshotsList, snapshot));
        Ui.Press(window, "Enter");
        DebugModel debug = window.BottomPanel.Debug;
        Ui.WaitFor(() => debug.ShownSnapshot == snapshot && debug.Frames.Count > 1, "the captured frames");
        TreeList frames = window.DebugWindow.GetVisualDescendants().OfType<TreeList>().Single(list => list.ItemsSource == debug.FrameRows);
        FrameRow caller = debug.FrameRows.First(row => row.Frame is { Source: not null } frame && frame.Id != snapshot.Top!.Id);
        Ui.Click(Ui.Row(frames, caller));
        RunTelemetryTests.AtCall(window, "PlaceOrder(log);");
        Assert.Same(snapshot, window.BottomPanel.Debug.ShownSnapshot);

        // Asked for again and never reached, it goes with the session, and no file of breakpoints has it meanwhile.
        window.ShowToolWindow(ToolWindowIds.Debug);
        Ui.Click(window.DebugWindow.GetVisualDescendants().OfType<ToggleButton>().Single(t => t.Name == "debugTelemetryTab"));
        OpenSpan("Place order");
        RunTelemetryTests.AtCall(window, "Report(span, log);");
        Assert.True(window.Perform(AppActions.CaptureTelemetry), window.Status);
        Ui.WaitFor(() => window.Debugger.Breakpoints.In(path).Any(b => b.Status == BreakpointStatus.Bound), () => $"the second capture to bind ({window.Status})");
        Assert.Empty(window.Debugger.Breakpoints.Capture().Breakpoints);

        void OpenSpan(string name)
        {
            Ui.WaitFor(() => pages.Spans.Any(row => row.Span.Name == name), $"the {name} span");
            object item = pages.ItemOf(pages.Spans.First(row => row.Span.Name == name))!;
            pages.SpanList.ScrollIntoView(item);
            Ui.Settle();
            Ui.Click(Ui.Row(pages.SpanList, item));
            Ui.Press(window, "F4");
        }
    }
}
