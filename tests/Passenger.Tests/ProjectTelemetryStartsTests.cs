using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.Core;
using Passenger.App.Containers;
using Passenger.App.Telemetry;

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
            TelemetryView besideView = start == AppActions.Debug ? window.DebugWindow.Telemetry.View : window.BottomPanel.RunWindow.Telemetry.View;
            Ui.WaitFor(() => ProjectTelemetryTests.Logged(besideView) is not null, $"web's log beside its console under {start} ({besideView.LogsStatus})", TimeSpan.FromMinutes(1));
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
        window.Close();
    }
}
