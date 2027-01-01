using System.Globalization;
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using ModelContextProtocol.Client;
using Passenger.App;
using Passenger.App.Aspire;
using Passenger.App.Containers;
using Passenger.App.Mcp;
using Passenger.App.Run;
using Passenger.App.Telemetry;
using Passenger.App.ToolWindows;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>A project run's logs and traces: a configuration that collects them (chosen in Edit Configurations, off until
/// then) has Aspire's dashboard brought up in a container while its program runs, which the program is told to send
/// OpenTelemetry to, its launch profile's own variables kept; the Containers window's Telemetry tab and an agent's
/// <c>telemetry</c> read them, and Stop leaves nothing of the dashboard. Against a Linux engine, only where it already holds
/// the dashboard's image, which no test pulls; with none, the run says why and runs as it would. The app restores from the
/// package cache alone.</summary>
public sealed class ProjectTelemetryTests : McpRig
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };

    /// <summary>A project run's telemetry through a dashboard container as one flow, every step needing a container
    /// engine and the dashboard's image, each in an instance of its own: its logs and traces shown in the Telemetry tab
    /// and reaching an agent with Stop leaving nothing of the dashboard, a run ending in an error keeping its last log
    /// and trace until Stop, and an agent's run with telemetry turning it on for its configuration.</summary>
    [AvaloniaFact]
    public void A_project_runs_telemetry_shows_in_its_dashboard_and_reaches_an_agent_Stop_leaving_nothing_of_the_dashboard()
    {
        Flow.StepApart<ProjectTelemetryTests>("a project runs logs and traces show in its dashboards Telemetry tab and reach an agent and Stop leaves nothing of the dashboard", t => t.A_project_runs_logs_and_traces_show_in_its_dashboards_Telemetry_tab_and_reach_an_agent_and_Stop_leaves_nothing_of_the_dashboard());
        Flow.StepApart<ProjectTelemetryTests>("a project run that ends with an error keeps its last log and trace in the Run windows Telemetry until Stop takes its dashboard down", t => t.A_project_run_that_ends_with_an_error_keeps_its_last_log_and_trace_in_the_Run_windows_Telemetry_until_Stop_takes_its_dashboard_down());
        Flow.StepApart<ProjectTelemetryTests>("an agents run with telemetry turns on its configurations logs and traces and the run collects them", t => t.An_agents_run_with_telemetry_turns_on_its_configurations_logs_and_traces_and_the_run_collects_them());
    }

    /// <summary>A project run that collects no telemetry as one flow, each step one test's check in an instance of its
    /// own: one with no container engine saying why and running as it would, and one inheriting an OTLP endpoint or
    /// given one by its appsettings left to it, starting no dashboard.</summary>
    [AvaloniaFact]
    public void A_project_run_that_cannot_or_need_not_collect_its_telemetry_runs_as_it_would_saying_why()
    {
        Flow.StepApart<ProjectTelemetryTests>("a project run that collects its logs and traces with no container engine says why and runs as it would", t => t.A_project_run_that_collects_its_logs_and_traces_with_no_container_engine_says_why_and_runs_as_it_would());
        Flow.StepApart<ProjectTelemetryTests>("a project run that inherits an OTLP endpoint is left to it and starts no dashboard", t => t.A_project_run_that_inherits_an_OTLP_endpoint_is_left_to_it_and_starts_no_dashboard());
        Flow.StepApart<ProjectTelemetryTests>("a project run whose environments appsettings name an OTLP endpoint is left to it naming the setting and its file", t => t.A_project_run_whose_environments_appsettings_name_an_OTLP_endpoint_is_left_to_it_naming_the_setting_and_its_file());
    }

    internal static void NeedsDashboard()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        Assert.SkipWhen(!Ui.AwaitPumped(Waiting.Apart(() => ContainerEngine.Shared.RunAsync(["image", "inspect", ContainerTelemetry.Image], TimeSpan.FromSeconds(30).Scaled())),
            $"docker image inspect {ContainerTelemetry.Image}", TimeSpan.FromSeconds(30) + TestFolders.Spare).Succeeded,
            $"The engine lacks the dashboard's image, which no test pulls: pull {ContainerTelemetry.Image} to run it");
    }

    private void A_project_runs_logs_and_traces_show_in_its_dashboards_Telemetry_tab_and_reach_an_agent_and_Stop_leaves_nothing_of_the_dashboard()
    {
        NeedsDashboard();
        using HeldPort held = new();
        int port = held.Port;
        string folder = Shop(port, sharedSignals: true);
        MainWindow window = ContainerRunsTests.Open(folder, languageServer: true);
        Collect(window);
        McpClient? client = null;
        string? project = null;
        try
        {
            string? refused = Ui.Await(window.RunAsync(), "the project to run with its dashboard", TimeSpan.FromMinutes(5))?.English;
            Assert.True(refused is null, $"{refused}{Ui.BuildErrors(window)}\n{ContainerRunsTests.Run(window)}");
            held.LetGo(HeldPort.GateIn(folder));
            RunDashboard dashboard = Assert.Single(window.Session.Dashboards);
            project = dashboard.ProjectName;
            string container = ContainerRunsTests.Container(project, ContainerTelemetry.Service);
            Assert.Equal(ContainerLabels.StateValue, Docker.Run("inspect", "-f", "{{index .Config.Labels \"net.passenger-ide.state\"}}", container));
            Assert.Equal(ContainerLabels.FolderValue(folder), Docker.Run("inspect", "-f", "{{index .Config.Labels \"net.passenger-ide.folder\"}}", container));
            // Its API and OTLP endpoints are this machine's loopback's alone.
            foreach (string inside in (string[])["18888", "18889", "18890"])
            {
                Assert.Equal("127.0.0.1", Docker.Run("port", container, inside).Split('\n')[0].Split(':')[0]);
            }
            string? answered = null;
            Assert.True(Ui.Pumped(() => (answered = Answer(port)) == "in stock", TimeSpan.FromMinutes(1)), $"web did not answer: {answered}\n{ContainerRunsTests.Run(window)}");
            string said = ContainerRunsTests.Run(window);
            Assert.Contains($"{Name}'s logs and traces go to Aspire's dashboard ({project})", said, StringComparison.Ordinal);
            Assert.Contains($"{Name} keeps its own {OtelVariables.ServiceName}, as its environment sets", said, StringComparison.Ordinal);

            RunPane run = window.BottomPanel.RunWindow;
            int? process = window.Session.Runner.ProcessId;
            RunTelemetryTests.Choose(run, "runTelemetryTab");
            TelemetryView pages = run.Telemetry.View;
            Ui.WaitFor(() => Logged(pages) is not null, () => $"the order's log beside the program's console ({pages.LogsStatus})", TimeSpan.FromMinutes(1));
            AspireStructuredLog order = Logged(pages)!;
            Ui.WaitFor(() => window.CSharpService is { IsReady: true }, "the project's language server", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => pages.Logs.Any(item => item.Message == "Reserved 4 items"), "the generated log message");
            SelectLog(pages, pages.Logs.First(item => item.Message == "Reserved 4 items"));
            Ui.Press(window, "F4");
            RunTelemetryTests.AtCall(window, "OrderSignals.Reserved(log, 4)");
            SelectLog(pages, order);
            Ui.Press(window, "F4");
            RunTelemetryTests.AtCall(window, "log.LogInformation(\"Passenger order {Order} placed\"");
            RunTelemetryTests.Choose(run, "telemetryShowTrace");
            Ui.WaitFor(() => pages.Shown == TelemetryPage.Traces && pages.SelectedTrace?.TraceId == order.TraceId
                && pages.SelectedSpan is { Depth: > 0, Span.Name: "Place order" } child && child.Span.SpanId == order.SpanId,
                () => $"the order's child span in Traces ({pages.TracesStatus})", TimeSpan.FromMinutes(1));
            RunTelemetryTests.Choose(run, "telemetryShowLogs");
            Ui.WaitFor(() => pages.SelectedLog is { } again && !ReferenceEquals(again, order) && again.SpanId == order.SpanId,
                () => $"the span's log still selected after Structured logs reconnects ({pages.LogsStatus})", TimeSpan.FromMinutes(1));
            RunTelemetryTests.Choose(run, "telemetryMetrics");
            MetricsPane metrics = Assert.IsType<MetricsPane>(run.Telemetry.Metrics);
            Ui.WaitFor(() => metrics.ValueOf("orders.pending  {region=east}") == "42" && metrics.ValueOf("orders.pending  {region=west}") == "7",
                () => $"both regional order series in Metrics ({metrics.Said}, {string.Join(", ", metrics.Charted.Keys)})", TimeSpan.FromMinutes(1));
            RunTelemetryTests.ClickMetric(metrics, "orders.pending  {region=east}");
            RunTelemetryTests.AtCall(window, "meter.CreateObservableGauge");
            Assert.True(Ui.Pumped(() => Answer(port) == "in stock", TimeSpan.FromMinutes(1)), "web did not answer the next order");
            Ui.WaitFor(() => metrics.ValueOf("orders.placed") is not null, "the order counter after a request with Metrics open", TimeSpan.FromMinutes(1));
            RunTelemetryTests.ClickMetric(metrics, "orders.placed");
            RunTelemetryTests.AtCall(window, "OrderSignals.Placed.Add(1)");
            Assert.Equal(process, window.Session.Runner.ProcessId);
            Assert.Same(dashboard, run.Dashboard);
            Assert.Equal(Name, window.Session.Configurations.Chosen?.Name);

            window.ShowToolWindow(ToolWindowIds.Containers);
            ContainersView view = window.ContainersWindow;
            Ui.WaitFor(() => view.Choose(row => row.Key == $"project:{project}"), "the dashboard's project in the Containers window", TimeSpan.FromMinutes(1));
            ToggleButton tab = view.GetVisualDescendants().OfType<ToggleButton>().Single(t => t.Name == "containersTelemetryTab");
            Ui.WaitFor(() => tab.IsVisible, "the Telemetry tab of a run that collects telemetry");
            Ui.Click(tab);
            RunTelemetryTests.CheckNames(view);
            Ui.WaitFor(() => Logged(view.Telemetry) is not null, $"web's log in the Telemetry tab ({view.Telemetry.LogsStatus})", TimeSpan.FromMinutes(1));
            AspireStructuredLog log = Logged(view.Telemetry)!;
            // Its records go by the name its launch profile gives, kept over Passenger's.
            Assert.StartsWith("shop-web", log.Data.GetProperty("resourceName").GetString(), StringComparison.Ordinal);
            Assert.False(string.IsNullOrEmpty(log.TraceId), "web's log has no trace, though it was written handling a request");
            view.Telemetry.StructuredLogs.ScrollIntoView(view.Telemetry.ItemOf(log)!);
            Ui.Settle();
            Ui.Click(Assert.IsType<ListBoxItem>(view.Telemetry.StructuredLogs.ContainerFromItem(view.Telemetry.ItemOf(log)!)));
            Ui.Click(view.GetVisualDescendants().OfType<Button>().Single(b => b.Name == AppActions.ContainersShowTrace && b.IsEffectivelyVisible));
            Ui.WaitFor(() => view.Telemetry.Shown == TelemetryPage.Traces && view.Telemetry.SelectedTrace is { Spans.Count: >= 3 } chosen
                && chosen.TraceId == log.TraceId && view.Telemetry.SelectedSpan?.Span.SpanId == log.SpanId,
                $"the request's trace, with web's request to itself, its log's span chosen ({view.Telemetry.TracesStatus})", TimeSpan.FromMinutes(1));

            client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
            Task<JsonElement> logs = Waiting.Apart(() => Call(client, McpTools.RunTelemetry, new() { ["limit"] = 50 }));
            Press(Admission(window, "the window to ask whether the agent may work there"), McpWords.Allow.English);
            JsonElement read = Await(logs, "the agent's telemetry of the project run, the only run there is");
            Assert.Contains(read.GetProperty("logs").EnumerateArray(), item => item.GetProperty("message").GetString()?.Contains("Passenger order 42", StringComparison.Ordinal) == true);
            JsonElement named = Await(Waiting.Apart(() => Call(client, McpTools.RunTelemetry, new() { ["resource"] = "shop-web", ["kind"] = "traces", ["traceId"] = log.TraceId })),
                "the agent's telemetry of the request's trace, by the name its records go by");
            Assert.True(Assert.Single(named.GetProperty("traces").EnumerateArray()).GetProperty("spans").GetArrayLength() >= 3, named.ToString());
        }
        finally
        {
            if (client is not null)
            {
                Gone(client);
            }
            window.Perform(AppActions.Stop);
            if (project is not null)
            {
                Docker.TakenDown(project, "Stop to take the run's dashboard down with its program");
            }
        }
        Assert.Equal(string.Empty, Docker.Run("ps", "-aq", "--filter", $"label=com.docker.compose.project={project}"));
        Assert.Equal(string.Empty, Docker.Run("network", "ls", "-q", "--filter", $"label=com.docker.compose.project={project}"));
        Ui.WaitFor(() => window.Session.Dashboards.Count == 0, "the session to let go of the dashboard");
        Ui.WaitFor(() => !window.ContainersWindow.GetVisualDescendants().OfType<ToggleButton>().Any(t => t.Name == "containersTelemetryTab" && t.IsVisible),
            "the Telemetry tab to go with the run");
        window.Close();
    }

    private void A_project_run_that_collects_its_logs_and_traces_with_no_container_engine_says_why_and_runs_as_it_would()
    {
        using HeldPort held = new();
        int port = held.Port;
        string folder = Shop(port);
        MainWindow window = ContainerRunsTests.Open(folder, engine: new ContainerEngine(cli: null, search: false));
        Collect(window);
        try
        {
            string? refused = Ui.Await(window.RunAsync(), "the project to run without a dashboard", TimeSpan.FromMinutes(5))?.English;
            Assert.True(refused is null, $"{refused}{Ui.BuildErrors(window)}\n{ContainerRunsTests.Run(window)}");
            held.LetGo(HeldPort.GateIn(folder));
            string? answered = null;
            Assert.True(Ui.Pumped(() => (answered = Answer(port)) == "in stock", TimeSpan.FromMinutes(1)), $"web did not answer: {answered}\n{ContainerRunsTests.Run(window)}");
            string said = ContainerRunsTests.Run(window);
            const string Without = $"{Name} runs without its logs and traces collected: No docker command was found";
            Assert.True(said.Split(Without).Length == 2, $"The run did not say once why its logs and traces are not collected:\n{said}");
            Assert.Empty(window.Session.Dashboards);
            RunPane run = window.BottomPanel.RunWindow;
            RunTelemetryTests.Choose(run, "runTelemetryTab");
            RunTelemetryTests.Choose(run, "telemetryLogs");
            Assert.Contains(Without, RunTelemetryTests.Message(run), StringComparison.Ordinal);
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.IsRunning, "Stop to end the project's run");
        }
        window.Close();
    }

    /// <summary>A run inherits Passenger's environment: an endpoint named there sends its records where it says, so they are
    /// left to go there and no dashboard is started for it.</summary>
    private void A_project_run_that_inherits_an_OTLP_endpoint_is_left_to_it_and_starts_no_dashboard()
    {
        string? had = Environment.GetEnvironmentVariable(OtelVariables.ExporterEndpoint);
        OwnEnvironment.Set(OtelVariables.ExporterEndpoint, "http://collector.passenger-test.invalid:4318");
        try
        {
            LeftToItsEndpoint(_ => { }, OtelVariables.ExporterEndpoint);
        }
        finally
        {
            OwnEnvironment.Set(OtelVariables.ExporterEndpoint, had);
        }
    }

    /// <summary>OpenTelemetry for .NET reads an endpoint from the app's configuration too: one the appsettings file of the
    /// environment its launch profile runs it in names sends its records there, so they are left to go there, the run
    /// naming the setting and its file, and no dashboard is started for it.</summary>
    private void A_project_run_whose_environments_appsettings_name_an_OTLP_endpoint_is_left_to_it_naming_the_setting_and_its_file() =>
        LeftToItsEndpoint(folder => TestFolders.Write(folder, "Web/appsettings.Development.json",
            $"{{\n  \"{OtelVariables.ExporterEndpoint}\": \"http://collector.passenger-test.invalid:4317\"\n}}\n"), $"{OtelVariables.ExporterEndpoint} in appsettings.Development.json");

    /// <summary>web run collecting its logs and traces with no container engine, its folder given what <paramref name="write"/>
    /// writes: its records left to go where its own <paramref name="setting"/> says, the run saying so, and no dashboard started.</summary>
    private static void LeftToItsEndpoint(Action<string> write, string setting)
    {
        using HeldPort held = new();
        int port = held.Port;
        string folder = Shop(port);
        write(folder);
        MainWindow window = ContainerRunsTests.Open(folder, engine: new ContainerEngine(cli: null, search: false));
        Collect(window);
        try
        {
            string? refused = Ui.Await(window.RunAsync(), "the project to run on its own endpoint", TimeSpan.FromMinutes(5))?.English;
            Assert.True(refused is null, $"{refused}{Ui.BuildErrors(window)}\n{ContainerRunsTests.Run(window)}");
            held.LetGo(HeldPort.GateIn(folder));
            string? answered = null;
            Assert.True(Ui.Pumped(() => (answered = Answer(port)) == "in stock", TimeSpan.FromMinutes(1)), $"web did not answer: {answered}\n{ContainerRunsTests.Run(window)}");
            string said = ContainerRunsTests.Run(window);
            Assert.Contains($"{Name} sends its logs and traces where its own {setting} says, so Passenger's dashboard is not started for it", said, StringComparison.Ordinal);
            Assert.Empty(window.Session.Dashboards);
            RunPane run = window.BottomPanel.RunWindow;
            RunTelemetryTests.Choose(run, "runTelemetryTab");
            Assert.Contains(OtelVariables.ExporterEndpoint, RunTelemetryTests.Message(run), StringComparison.Ordinal);
            RunTelemetryTests.Choose(run, "telemetryMetrics");
            MetricsPane metrics = Assert.IsType<MetricsPane>(run.Telemetry.Metrics);
            Ui.WaitFor(() => metrics.ValueOf("orders.pending  {region=east}") == "42",
                () => $"runtime metrics with a separate exporter ({metrics.Said})", TimeSpan.FromMinutes(1));
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.IsRunning, "Stop to end the project's run");
        }
        window.Close();
    }

    private void A_project_run_that_ends_with_an_error_keeps_its_last_log_and_trace_in_the_Run_windows_Telemetry_until_Stop_takes_its_dashboard_down()
    {
        NeedsDashboard();
        using HeldPort held = new();
        int port = held.Port;
        string folder = Shop(port, Failing);
        MainWindow window = ContainerRunsTests.Open(folder);
        Collect(window);
        string? project = null;
        try
        {
            string? refused = Ui.Await(window.RunAsync(), "the project to run with its dashboard", TimeSpan.FromMinutes(5))?.English;
            Assert.True(refused is null, $"{refused}{Ui.BuildErrors(window)}\n{ContainerRunsTests.Run(window)}");
            held.LetGo(HeldPort.GateIn(folder));
            project = Assert.Single(window.Session.Dashboards).ProjectName;
            RunPane run = window.BottomPanel.RunWindow;
            // In the Run window's header, beside its title.
            ToggleButton tab = window.GetVisualDescendants().OfType<ToggleButton>().Single(t => t.Name == "runTelemetryTab");
            Assert.True(tab.IsEffectivelyVisible, "The Run window offers no Telemetry tab for a run that collects logs and traces");
            Ui.Pumped(() => Answer(port) is not null, TimeSpan.FromMinutes(1));
            Ui.WaitFor(() => !window.IsRunning, $"web to end with its error\n{ContainerRunsTests.Run(window)}", TimeSpan.FromMinutes(1));
            string said = ContainerRunsTests.Run(window);
            Assert.Contains($"{Name}'s logs and traces stay in its Telemetry tab until Stop or its next run", said, StringComparison.Ordinal);
            Assert.True(window.Actions.WhyNot(AppActions.Stop, window.Actions.Context())?.Shown is null, "Stop is greyed while a run that ended keeps its dashboard");

            // Read once the program has gone: its dashboard kept them.
            Ui.Click(tab);
            TelemetryView view = run.Telemetry.View;
            Ui.WaitFor(() => Failed(view) is not null, $"web's last log in the Run window's Telemetry after it ended ({view.LogsStatus})", TimeSpan.FromMinutes(1));
            AspireStructuredLog log = Failed(view)!;
            Assert.False(string.IsNullOrEmpty(log.TraceId), "web's last log has no trace, though it was written handling a request");
            FollowLog(run, log);
            Ui.WaitFor(() => view.Shown == TelemetryPage.Traces && view.SelectedTrace is { Spans.Count: >= 3 } chosen && chosen.TraceId == log.TraceId,
                $"the failed request's trace, with web's request to itself ({view.TracesStatus})", TimeSpan.FromMinutes(1));
            RunTelemetryTests.Choose(run, "telemetryMetrics");
            MetricsPane metrics = Assert.IsType<MetricsPane>(run.Telemetry.Metrics);
            Assert.Empty(metrics.Charted);
            Assert.Equal(TelemetryWords.NoProgram(Words.Verbatim(Name)).English, metrics.Said);
            Assert.NotEqual(string.Empty, Docker.Run("ps", "-q", "--filter", $"label=com.docker.compose.project={project}"));
        }
        finally
        {
            window.Perform(AppActions.Stop);
            if (project is not null)
            {
                Docker.TakenDown(project, "Stop to take down the dashboard the ended run kept");
            }
        }
        Assert.Equal(string.Empty, Docker.Run("network", "ls", "-q", "--filter", $"label=com.docker.compose.project={project}"));
        Ui.WaitFor(() => window.Session.Dashboards.Count == 0, "the session to let go of the dashboard");
        Ui.WaitFor(() => !window.GetVisualDescendants().OfType<ToggleButton>().Any(t => t.Name == "runTelemetryTab" && t.IsEffectivelyVisible),
            "the Run window's Telemetry tab to go with the dashboard");
        Assert.Empty(window.BottomPanel.RunWindow.Telemetry.Metrics!.Charted);
        window.Close();
    }

    /// <summary>web's program that fails: its one request logs the order's failure, asks web itself for its stock, and ends the
    /// app, which exits with code 3.</summary>
    private const string Failing = """
        using OpenTelemetry;
        using OpenTelemetry.Trace;

        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
        builder.Services.AddOpenTelemetry()
            .WithTracing(tracing => tracing.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation())
            .WithLogging(configureBuilder: null, configureOptions: logging => logging.IncludeFormattedMessage = true)
            .UseOtlpExporter();
        builder.Services.AddHttpClient();
        using WebApplication app = builder.Build();
        app.MapGet("/", async (HttpContext context, ILogger<Program> log, IHttpClientFactory clients, IHostApplicationLifetime lifetime) =>
        {
            string stock = await clients.CreateClient().GetStringAsync($"{context.Request.Scheme}://{context.Request.Host}/stock");
            log.LogError("Passenger order {Order} failed: {Stock}", 42, stock);
            lifetime.StopApplication();
            return stock;
        });
        app.MapGet("/stock", () => "out of stock");
        app.Run();
        return 3;

        """;

    /// <summary>web's last log, of the order that failed, once the view lists it.</summary>
    private static AspireStructuredLog? Failed(TelemetryView telemetry) =>
        telemetry.Logs.FirstOrDefault(log => log.ToString().Contains("Passenger order 42 failed", StringComparison.Ordinal));

    /// <summary>An agent turns a project run's logs and traces on as it runs it (run's telemetry), kept for its configuration
    /// as Edit Configurations' box keeps it, and the run collects them into a dashboard of its own, which Stop takes down.</summary>
    private void An_agents_run_with_telemetry_turns_on_its_configurations_logs_and_traces_and_the_run_collects_them()
    {
        NeedsDashboard();
        // Never asked: it takes a port of the system's choosing.
        string folder = Shop(0);
        MainWindow window = ContainerRunsTests.Open(folder);
        Ui.WaitFor(() => window.Configurations.Any(c => c.Name == Name), "the launch profile's configuration");
        Assert.False(window.Configurations.Single(c => c.Name == Name).Telemetry, "A project run collects telemetry unasked");
        Assert.True(window.SelectConfiguration(Name));
        McpClient? client = null;
        string? project = null;
        try
        {
            client = Await(Waiting.Apart(() => Start(["--mcp-attach", ProcessId])), "the agent attaching");
            Task<JsonElement> looked = Waiting.Apart(() => Call(client, McpTools.IdeWorkspace));
            Press(Admission(window, "the window to ask whether the agent may work there"), McpWords.Allow.English);
            Await(looked, "the agent's look at the workspace");
            JsonElement ran = Asked(window, client, McpTools.RunStart, new() { ["telemetry"] = true, ["waitSeconds"] = 120 });
            Assert.True(ran.GetProperty("stillRunning").GetBoolean(), $"The agent's run with telemetry answered: {ran}");
            Assert.True(window.Configurations.Single(c => c.Name == Name).Telemetry,
                "An agent's run with telemetry left its configuration collecting nothing, so its next run and telemetry have no logs");
            RunDashboard dashboard = Assert.Single(window.Session.Dashboards);
            project = dashboard.ProjectName;
        }
        finally
        {
            if (client is not null)
            {
                Gone(client);
            }
            window.Perform(AppActions.Stop);
            if (project is not null)
            {
                Docker.TakenDown(project, "Stop to take the run's dashboard down with its program");
            }
        }
    }

    internal const string Name = "Web: http";

    /// <summary>Its configuration's Collect logs and traces turned on in Edit Configurations, off until then, and it chosen.</summary>
    internal static void Collect(MainWindow window)
    {
        Ui.WaitFor(() => window.Configurations.Any(c => c.Name == Name), "the launch profile's configuration");
        // Off until chosen in Edit Configurations, since its image is pulled the first time.
        Assert.False(window.Configurations.Single(c => c.Name == Name).Telemetry, "A project run collects telemetry unasked");
        RunConfigurationsDialog dialog = DialogButtonsTests.Check(window.ShowRunConfigurations());
        Assert.True(dialog.Choose(Name));
        Assert.True(dialog.TelemetryBox.IsEffectivelyVisible, "A project's page offers no choice to collect logs and traces");
        Assert.Equal(RunConfigurationsDialog.TelemetryTip(containers: false).English, ToolTip.GetTip(dialog.TelemetryBox));
        Ui.Click(dialog.TelemetryBox);
        Ui.Click(dialog.OkButton);
        Assert.True(window.Configurations.Single(c => c.Name == Name).Telemetry, "Edit Configurations' choice to collect logs and traces was not kept");
        Assert.True(window.SelectConfiguration(Name));
    }

    internal static void FollowLog(RunPane run, AspireStructuredLog log)
    {
        SelectLog(run.Telemetry.View, log);
        Ui.Click(run.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "telemetryShowTrace" && b.IsEffectivelyVisible));
    }

    internal static void SelectLog(TelemetryView view, AspireStructuredLog log)
    {
        view.StructuredLogs.ScrollIntoView(view.ItemOf(log)!);
        Ui.Settle();
        Ui.Click(Assert.IsType<ListBoxItem>(view.StructuredLogs.ContainerFromItem(view.ItemOf(log)!)));
    }

    /// <summary>web's program: each request logs an order and asks web itself for its stock.</summary>
    private const string Serving = """
            using System.Diagnostics;
            using System.Diagnostics.Metrics;
            using System.Runtime.CompilerServices;
            using OpenTelemetry;
            using OpenTelemetry.Trace;

            using ActivitySource orders = new("Orders");
            using Meter meter = new("Orders");
            meter.CreateObservableGauge<int>("orders.pending", () => new Measurement<int>[]
            {
                new(42, new KeyValuePair<string, object>("region", "east")),
                new(7, new KeyValuePair<string, object>("region", "west")),
            });
            WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
            builder.Services.AddOpenTelemetry()
                .WithTracing(tracing => tracing.AddSource(orders.Name).AddAspNetCoreInstrumentation().AddHttpClientInstrumentation())
                .WithLogging(configureBuilder: null, configureOptions: logging => logging.IncludeFormattedMessage = true)
                .UseOtlpExporter();
            builder.Services.AddHttpClient();
            WebApplication app = builder.Build();
            app.MapGet("/", async (HttpContext context, ILogger<Program> log, IHttpClientFactory clients) =>
            {
                PlaceOrder(log);
                return await clients.CreateClient().GetStringAsync($"{context.Request.Scheme}://{context.Request.Host}/stock");
            });
            app.MapGet("/stock", () => "in stock");
            app.Run();

            void PlaceOrder(ILogger log)
            {
                using Activity span = orders.StartActivity("Place order");
                Report(span, log);
                OrderSignals.Placed.Add(1);
                using (Activity moved = orders.StartActivity("Moved file"))
                {
                    moved?.SetTag("code.file.path", "Elsewhere/Program.cs")?.SetTag("code.line.number", 1);
                }
                using (Activity stale = orders.StartActivity("Stale line"))
                {
                    stale?.SetTag("code.file.path", "Program.cs")?.SetTag("code.line.number", 99999);
                }
            }

            static void Report(Activity span, ILogger log, [CallerFilePath] string path = "", [CallerLineNumber] int line = 0)
            {
                span?.SetTag("code.file.path", path);
                span?.SetTag("code.line.number", line);
                log.LogInformation("Passenger order {Order} placed", 42);
                if (log.IsEnabled(LogLevel.Information))
                {
                    OrderSignals.Reserved(log, 4);
                }
                else
                {
                    log.LogWarning("Reserved {Count} items", 4);
                }
            }

            """;

    private const string Signals = """
            using Microsoft.Extensions.Logging;
            using System.Diagnostics.Metrics;

            public static partial class OrderSignals
            {
                private static readonly Meter Orders = new("Orders");
                public static Counter<int> Placed { get; } = Orders.CreateCounter<int>("orders.placed");

                [LoggerMessage(12, LogLevel.Information, "Reserved {Count} items")]
                public static partial void Reserved(ILogger logger, int count);
            }

            """;

    /// <summary>web's log of the order it placed, once the Telemetry tab lists it.</summary>
    internal static AspireStructuredLog? Logged(TelemetryView telemetry) =>
        telemetry.Logs.FirstOrDefault(log => log.ToString().Contains("Passenger order 42", StringComparison.Ordinal));

    internal static string? Answer(int port)
    {
        try
        {
            return Ui.AwaitPumped(Waiting.Apart(() => Http.GetStringAsync(new Uri($"http://127.0.0.1:{port.ToString(CultureInfo.InvariantCulture)}/"))),
                $"the answer on port {port}", Http.Timeout + TestFolders.Spare);
        }
        catch (Exception unanswered) when (unanswered is HttpRequestException or TaskCanceledException)
        {
            return null;
        }
    }

    /// <summary>One ASP.NET Core project that sends OpenTelemetry where it is told (OTLP, as an Aspire service's defaults do),
    /// its launch profile naming the port given, which it listens at once past its gate (<see cref="HeldPort"/>), or given 0
    /// one of the system's choosing at once, and the name its records go by, its packages the package cache's (the run's local
    /// feed its only source).</summary>
    internal static string Shop(int port, string? program = null, bool sharedSignals = false)
    {
        string folder = TestFolders.Create("prj-telemetry-");
        string variables = port == 0 ? string.Empty : $", {HeldPort.GateMember(HeldPort.GateIn(folder))}";
        string version = AvaloniaApp.Metadata("OpenTelemetryVersion");
        string projects = "  <Project Path=\"Web/Web.csproj\" />\n";
        string web = TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>").With($"""
              <ItemGroup>
                <PackageReference Include="OpenTelemetry.Extensions.Hosting" Version="{version}" />
                <PackageReference Include="OpenTelemetry.Exporter.OpenTelemetryProtocol" Version="{version}" />
                <PackageReference Include="OpenTelemetry.Instrumentation.AspNetCore" Version="{version}" />
                <PackageReference Include="OpenTelemetry.Instrumentation.Http" Version="{version}" />
              </ItemGroup>

            """);
        if (sharedSignals)
        {
            // The library owns the meter and log template. The application calls both.
            projects += "  <Project Path=\"Signals/Signals.csproj\" />\n";
            web = web.With("  <ItemGroup>\n    <ProjectReference Include=\"../Signals/Signals.csproj\" />\n  </ItemGroup>\n");
            TestFolders.Write(folder, "Signals/Signals.csproj", TestProjects.Library().With(
                "  <ItemGroup>\n    <FrameworkReference Include=\"Microsoft.AspNetCore.App\" />\n  </ItemGroup>\n"));
        }
        if (program is null)
        {
            TestFolders.Write(folder, sharedSignals ? "Signals/OrderSignals.cs" : "Web/OrderSignals.cs", Signals);
        }
        TestFolders.Write(folder, "Shop.slnx", $"<Solution>\n{projects}</Solution>\n");
        TestFolders.Write(folder, "Web/Web.csproj", web);
        TestFolders.Write(folder, "Web/Properties/launchSettings.json", $$"""
            {
              "profiles": {
                "http": {
                  "commandName": "Project",
                  "applicationUrl": "http://127.0.0.1:{{port.ToString(CultureInfo.InvariantCulture)}}",
                  "environmentVariables": { "ASPNETCORE_ENVIRONMENT": "Development", "{{OtelVariables.ServiceName}}": "shop-web"{{variables}} }
                }
              }
            }

            """);
        TestFolders.Write(folder, "Web/Program.cs", HeldPort.Gated(program ?? Serving));
        AvaloniaApp.UseFeed(folder);
        return PathNames.Canonical(folder);
    }
}
