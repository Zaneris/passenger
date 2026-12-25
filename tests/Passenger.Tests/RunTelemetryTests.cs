using System.Globalization;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Aspire;
using Passenger.App.Containers;
using Passenger.App.Run;
using Passenger.App.Telemetry;
using Passenger.App.ToolWindows;
using Passenger.App.Vcs;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>Run's three telemetry pages against real .NET programs, with and without a dashboard.</summary>
public sealed class RunTelemetryTests
{
    [AvaloniaFact]
    public void Runtime_instruments_need_no_dashboard_and_unconfigured_signals_explain_how_to_collect_them() =>
        Cases.Each([false, true], RuntimeInstruments, hotReload => hotReload ? "the child of dotnet watch" : "a direct start");

    private static void RuntimeInstruments(bool hotReload)
    {
        string folder = ProjectTelemetryTests.Shop(0, Plain);
        MainWindow window = WithoutEngine(folder, languageServer: !hotReload);
        try
        {
            Ui.WaitFor(() => window.SelectConfiguration(ProjectTelemetryTests.Name), "the web project's profile");
            window.ApplySettings(window.Settings with { HotReload = hotReload });
            Assert.True(window.Perform(AppActions.RunProgram));
            RunPane run = window.BottomPanel.RunWindow;
            Ui.WaitFor(() => ContainerRunsTests.Run(window).Contains("Reading orders", StringComparison.Ordinal),
                () => $"the program to write to its console ({window.Status}, {ContainerRunsTests.Run(window)})", TimeSpan.FromMinutes(3));
            Assert.True(run.Console.IsEffectivelyVisible);
            Assert.False(run.Telemetry.HasView);
            Assert.Empty(window.Session.Dashboards);

            Choose(run, "runTelemetryTab");
            MetricsPane charts = Assert.IsType<MetricsPane>(run.Telemetry.Metrics);
            Assert.Equal(TelemetryPage.Metrics, run.Telemetry.View.Shown);
            const string east = "orders.pending  {region=east}";
            const string west = "orders.pending  {region=west}";
            Ui.WaitFor(() => charts.ValueOf(east) == "13" && charts.ValueOf(west) == "7" && charts.Charted.GetValueOrDefault(east) >= 2,
                () => $"two separate regional values ({charts.Said}, {string.Join(", ", charts.Charted.Keys)})", TimeSpan.FromMinutes(1));
            Assert.Null(charts.ValueOf("orders.pending"));
            string rush = Assert.Single(charts.Charted.Keys, name => name.Contains("priority=rush", StringComparison.Ordinal));
            Assert.Contains("region=east", rush, StringComparison.Ordinal);
            Assert.Equal("4", charts.ValueOf(rush));
            Assert.Equal("1", charts.ValueOf($"orders.private  {{{ContainerSecrets.Masked}}}"));
            Assert.DoesNotContain(charts.Charted.Keys, key => key.Contains("sensitive-value", StringComparison.Ordinal));
            Assert.Equal(TelemetryWords.Metrics.English, Tab(run, "telemetryMetrics").Content);
            CheckNames(run);
            if (!hotReload)
            {
                Ui.WaitFor(() => window.CSharpService is { IsReady: true }, "the project's language server", TimeSpan.FromMinutes(2));
                Button metric = Metric(charts, west);
                Ui.RightClick(metric);
                ContextMenu menu = metric.GetVisualAncestors().OfType<Grid>().Select(row => row.ContextMenu).OfType<ContextMenu>().First();
                Assert.True(menu.IsOpen);
                MenuItem capture = Assert.Single(menu.Items.OfType<MenuItem>(), item => Equals(item.Header, TelemetryWords.CaptureNext.English));
                Assert.False(capture.IsEnabled);
                Assert.Equal(TelemetryWords.DebugToCapture.English, ToolTip.GetTip(capture));
                menu.Close();
                Ui.Settle();
                Assert.True(metric.Focus());
                Assert.Equal(TelemetryWords.DebugToCapture.English, window.Actions.WhyNot(AppActions.CaptureTelemetry, window.Actions.Context())?.English);
                Assert.False(window.Perform(AppActions.CaptureTelemetry));
                Ui.Press(window, "F4");
                AtCall(window, "orders.CreateObservableGauge");
                Assert.Empty(window.Debugger.Breakpoints.In(window.EditorArea.Active!.Path));
            }
            Choose(run, "telemetryLogs");
            Assert.Empty(charts.Charted);
            Assert.Equal(TelemetryWords.EnableLogsAndTraces.English, Message(run));
            Choose(run, "telemetryTraces");
            Assert.Equal(TelemetryWords.EnableLogsAndTraces.English, Message(run));
            Choose(run, AppActions.EditConfigurations);
            RunConfigurationsDialog dialog = Assert.Single(window.OwnedWindows.OfType<RunConfigurationsDialog>());
            Assert.False(dialog.TelemetryBox.IsChecked);
            dialog.Close();

            Choose(run, "telemetryMetrics");
            Ui.WaitFor(() => charts.Charted.Count > 0, () => $"runtime metrics again ({charts.Said})", TimeSpan.FromSeconds(30));
            window.ShowToolWindow(ToolWindowIds.Build);
            Ui.WaitFor(() => charts.Charted.Count == 0, "hiding Run to release its metrics session");
            window.ShowToolWindow(ToolWindowIds.Run);
            Ui.Settle();
            Choose(run, "runConsoleTab");
            Assert.Contains("Reading orders", ContainerRunsTests.Run(window), StringComparison.Ordinal);
            Assert.True(run.Console.IsEffectivelyVisible);
        }
        finally
        {
            Stop(window);
        }
    }

    private const string Plain = """
        using System.Diagnostics.Metrics;
        using Meter orders = new("Orders");
        orders.CreateObservableGauge<int>("orders.pending", () => new Measurement<int>[]
        {
            new(13, new KeyValuePair<string, object>("region", "east")),
            new(7, new KeyValuePair<string, object>("region", "west")),
            new(4, new KeyValuePair<string, object>("region", "east"), new KeyValuePair<string, object>("priority", "rush")),
        });
        orders.CreateObservableGauge<int>("orders.private", () => new Measurement<int>(1, new KeyValuePair<string, object>("api_key", "sensitive-value")));
        Console.WriteLine("Reading orders");
        WebApplication app = WebApplication.CreateBuilder(args).Build();
        app.Run();
        """;

    [AvaloniaFact]
    public void A_custom_instrument_opens_its_recording_call_or_offers_a_choice_of_calls()
    {
        const string program = """
            using System.Diagnostics.Metrics;
            using Meter orders = new("Orders");
            orders.CreateObservableGauge("orders.ready", () => 1);
            Histogram<double> sizes = orders.CreateHistogram<double>("orders.size");
            WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
            builder.Services.AddSingleton<Stock>();
            WebApplication app = builder.Build();
            Stock stock = app.Services.GetRequiredService<Stock>();
            _ = Task.Run(() =>
            {
                if (Console.ReadLine() == "reserve")
                {
                    stock.Fulfill(4);
                    Web.Shelf.Look();
                    sizes.Record(13.5, new KeyValuePair<string, object>("store", "東京"));
                    sizes.Record(25, new KeyValuePair<string, object>("store", "東京"));
                }
            });
            app.Run();
            """;
        string folder = ProjectTelemetryTests.Shop(0, program);
        TestFolders.Write(folder, "Web/Stock.cs", """
            using System.Diagnostics.Metrics;
            public sealed class Stock
            {
                private readonly Counter<int> reserved;
                private readonly Counter<int> elsewhere;

                public Stock(IMeterFactory factory)
                {
                    Meter meter = factory.Create("Orders");
                    reserved = meter.CreateCounter<int>("orders.reserved");
                    elsewhere = factory.Create("Another meter").CreateCounter<int>("orders.reserved");
                }

                public void Fulfill(int quantity)
                {
                    Reserve(quantity);
                    elsewhere.Add(quantity, new KeyValuePair<string, object>("supplier", "other"));
                }

                private void Reserve(int quantity)
                {
                    Counter<int> counter = reserved;
                    counter.Add(quantity);
                }
            }
            """);
        TestFolders.Write(folder, "Web/Shelf.razor", """
            <p>Shelf</p>

            @code {
                private static readonly System.Diagnostics.Metrics.Counter<int> Looked = new System.Diagnostics.Metrics.Meter("Orders").CreateCounter<int>("orders.looked");

                public static void Look()
                {
                    Looked.Add(1);
                }
            }
            """);
        MainWindow window = WithoutEngine(folder, languageServer: true);
        try
        {
            Ui.WaitFor(() => window.SelectConfiguration(ProjectTelemetryTests.Name), "the web project's profile");
            Ui.Launched(window, window.RunAsync(), "the instrumented app to start", TimeSpan.FromMinutes(3));
            RunPane run = window.BottomPanel.RunWindow;
            Choose(run, "runTelemetryTab");
            MetricsPane charts = Assert.IsType<MetricsPane>(run.Telemetry.Metrics);
            Ui.WaitFor(() => charts.ValueOf("orders.ready") == "1", () => $"the meter to be read ({charts.Said})", TimeSpan.FromMinutes(1));
            run.Console.Input!.Send("reserve\n");
            Ui.WaitFor(() => charts.ValueOf("orders.reserved") is not null && charts.ValueOf("orders.size  {store=東京}") is not null,
                () => $"the counter and histogram ({charts.Said}, {string.Join(", ", charts.Charted.Keys)})", TimeSpan.FromMinutes(1));
            Ui.WaitFor(() => window.CSharpService is { IsReady: true }, "the project's language server", TimeSpan.FromMinutes(2));
            Flow.Step("the meter leads through a constructor and an alias to Add", () =>
            {
                ClickMetric(charts, "orders.reserved");
                AtCall(window, "counter.Add(quantity)");
                Assert.Equal("Stock.cs", window.EditorArea.Active!.Name);
            });
            Flow.Step("a counter in a Razor component leads to the component's own line", () =>
            {
                Ui.WaitFor(() => charts.ValueOf("orders.looked") is not null, () => $"the component's counter ({charts.Said}, {string.Join(", ", charts.Charted.Keys)})", TimeSpan.FromMinutes(1));
                ClickMetric(charts, "orders.looked");
                AtCall(window, "Looked.Add(1)");
                Assert.Equal("Shelf.razor", window.EditorArea.Active!.Name);
            });
            Flow.Step("the histogram's two recording sites can be chosen or listed in Find", () =>
            {
                ClickMetric(charts, "orders.size  {store=東京}");
                Ui.WaitFor(() => window.Popup is ChoicePopup, () => $"a choice between both Record calls ({window.Status})");
                ChoicePopup choices = Assert.IsType<ChoicePopup>(window.Popup);
                Assert.Equal(2, choices.Rows.Count);
                Assert.Contains("sizes.Record(25", choices.Rows[1].Label.English, StringComparison.Ordinal);
                Ui.Press(window, "DOWN");
                Ui.Press(window, "ENTER");
                AtCall(window, "sizes.Record(25");
                Assert.True(window.Perform(AppActions.FindTelemetrySites), window.Status);
                Ui.WaitFor(() => window.Find.Rows.Count(r => r.Usage is not null) == 2, () => $"both sites in Find ({window.Status})");
            });
        }
        finally
        {
            Stop(window);
        }
    }

    [AvaloniaFact]
    public void Switching_parts_and_restarting_follows_the_selected_runtime_and_keeps_the_parts_own_destinations() =>
        TwoShops(dashboards: false);

    [AvaloniaFact]
    public void Two_copies_with_the_same_service_name_keep_their_logs_traces_and_metrics_apart_across_a_restart()
    {
        ProjectTelemetryTests.NeedsDashboard();
        TwoShops(dashboards: true);
    }

    private static void TwoShops(bool dashboards)
    {
        string folder = ProjectTelemetryTests.Shop(0, Shop);
        string elsewhere = dashboards ? string.Empty : $$"""
            , "{{OtelVariables.LogsEndpoint}}": "http://logs.passenger-test.invalid", "{{OtelVariables.TracesEndpoint}}": "http://traces.passenger-test.invalid"
            """;
        TestFolders.Write(folder, RunsFile.FileName, $$"""
            {
              "passengerRuns": 1,
              "runs": [
                { "name": "Two shops", "parts": [
                  { "project": "Web/Web.csproj", "name": "First",
                    "environment": { "SHOP": "east", "{{OtelVariables.ServiceName}}": "same-shop" } },
                  { "project": "Web/Web.csproj", "name": "Second",
                    "environment": { "SHOP": "west", "{{OtelVariables.ServiceName}}": "same-shop"{{elsewhere}} } }
                ] }
              ]
            }
            """);
        MainWindow window = dashboards ? ContainerRunsTests.Open(folder) : WithoutEngine(folder);
        try
        {
            if (dashboards)
            {
                ProjectTelemetryTests.Collect(window);
            }
            Ui.WaitFor(() => window.SelectConfiguration("Two shops"), "the multipart run");
            Ui.Launched(window, window.RunAsync(), "both copies of the app to start", TimeSpan.FromMinutes(3));
            Assert.Equal(dashboards ? 2 : 0, window.Session.Dashboards.Count);
            Assert.All(window.Session.Dashboards, dashboard => Assert.Equal("same-shop", dashboard.Records));
            RunPane run = window.BottomPanel.RunWindow;
            Assert.Equal(2, run.Parts.Count);
            PartRun first = run.Parts[0];
            PartRun second = run.Parts[1];
            int? firstProcess = first.ProcessId;
            int? oldProcess = second.ProcessId;
            Assert.NotEqual(firstProcess, oldProcess);
            Assert.Same(first, run.ShownPart);
            Choose(run, "runTelemetryTab");
            CheckSignals(run, first, "east", dashboards);
            Choose(run, "runPart2Tab");
            CheckSignals(run, second, "west", dashboards);
            if (!dashboards)
            {
                Choose(run, "telemetryLogs");
                Choose(run, AppActions.EditConfigurations);
                RunConfigurationsDialog dialog = Assert.Single(window.OwnedWindows.OfType<RunConfigurationsDialog>());
                Assert.Equal(ProjectTelemetryTests.Name, dialog.Chosen?.Name);
                Assert.False(dialog.TelemetryBox.IsChecked);
                Ui.Click(dialog.TelemetryBox);
                Ui.Click(dialog.OkButton);
                Ui.WaitFor(() => window.RunConfigurationsDialog is null, "the project's configuration to close");
                Assert.Equal("Two shops", window.Session.Configurations.Chosen?.Name);
                Assert.Same(second, run.ShownPart);
            }
            Choose(run, "runConsoleTab");
            Assert.True(second.Console.IsEffectivelyVisible);
            Assert.False(first.Console.IsEffectivelyVisible);
            Choose(run, AppActions.RunWindowStop);
            Ui.WaitFor(() => !second.IsRunning, "Stop to end the second program");
            Assert.True(first.IsRunning);

            Choose(run, AppActions.RunWindowRerun);
            Ui.WaitFor(() => second.IsRunning && second.ProcessId != oldProcess && second.State == PartState.Running,
                () => $"the second program to restart ({window.Status})", TimeSpan.FromMinutes(2));
            Choose(run, "runTelemetryTab");
            if (!dashboards)
            {
                // The changed configuration asks for a dashboard but the part already sends both signals elsewhere.
                Choose(run, "telemetryLogs");
                Assert.Contains(OtelVariables.LogsEndpoint, Message(run), StringComparison.Ordinal);
                Assert.Contains(OtelVariables.TracesEndpoint, Message(run), StringComparison.Ordinal);
                Assert.Empty(window.Session.Dashboards);
            }
            CheckSignals(run, second, "west", dashboards);
            Choose(run, "runPart1Tab");
            CheckSignals(run, first, "east", dashboards);
            Assert.Equal(firstProcess, first.ProcessId);
            Assert.Equal("Two shops", window.Session.Configurations.Chosen?.Name);
        }
        finally
        {
            Stop(window);
        }
    }

    private static void CheckSignals(RunPane run, PartRun part, string shop, bool dashboard)
    {
        Assert.Same(part, run.ShownPart);
        Assert.True(run.ShowsTelemetry);
        if (dashboard)
        {
            Choose(run, "telemetryLogs");
            TelemetryView pages = run.Telemetry.View;
            string order = string.Create(CultureInfo.InvariantCulture, $"Orders at {shop} from {part.ProcessId}");
            Ui.WaitFor(() => pages.Logs.Any(log => log.ToString().Contains(order, StringComparison.Ordinal)),
                () => $"{order} in Structured logs ({pages.LogsStatus})", TimeSpan.FromMinutes(1));
            AspireStructuredLog log = Assert.Single(pages.Logs, item => item.ToString().Contains("Orders at ", StringComparison.Ordinal));
            ProjectTelemetryTests.FollowLog(run, log);
            Ui.WaitFor(() => pages.SelectedSpan?.Span.SpanId == log.SpanId && pages.SelectedSpan?.Span.Name == "Process order",
                () => $"the selected shop's span in Traces ({pages.TracesStatus})", TimeSpan.FromMinutes(1));
            Assert.Equal(log.TraceId, Assert.Single(pages.Traces).TraceId);
            Assert.StartsWith("same-shop", log.Data.GetProperty("resourceName").GetString(), StringComparison.Ordinal);
        }
        Choose(run, "telemetryMetrics");
        MetricsPane charts = Assert.IsType<MetricsPane>(run.Telemetry.Metrics);
        string expected = string.Create(CultureInfo.InvariantCulture, $"orders.pending  {{shop={shop}-{part.ProcessId}}}");
        Ui.WaitFor(() => charts.Charted.GetValueOrDefault(expected) >= 2,
            () => $"two readings of {expected} ({charts.Said}, {string.Join(", ", charts.Charted.Keys)})", TimeSpan.FromMinutes(1));
        Assert.Equal(expected, Assert.Single(charts.Charted.Keys, name => name.StartsWith("orders.pending", StringComparison.Ordinal)));
    }

    private static readonly string Shop = $$"""
        using System.Diagnostics;
        using System.Diagnostics.Metrics;
        using OpenTelemetry;
        using OpenTelemetry.Trace;
        using ActivitySource activity = new("Orders");
        using Meter meter = new("Orders");
        string shop = Environment.GetEnvironmentVariable("SHOP");
        meter.CreateObservableGauge<int>("orders.pending", () => new Measurement<int>(7,
            new KeyValuePair<string, object>("shop", $"{shop}-{Environment.ProcessId}")));
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
        if (Environment.GetEnvironmentVariable("{{OtelVariables.ExporterEndpoint}}") is not null)
        {
            builder.Services.AddOpenTelemetry()
                .WithTracing(traces => traces.AddSource(activity.Name))
                .WithLogging(configureBuilder: null, configureOptions: logs => logs.IncludeFormattedMessage = true)
                .UseOtlpExporter();
        }
        WebApplication app = builder.Build();
        app.Lifetime.ApplicationStarted.Register(() =>
        {
            using (activity.StartActivity("Process order"))
            {
                app.Logger.LogInformation("Orders at {Shop} from {Process}", shop, Environment.ProcessId);
            }
        });
        app.Run();
        """;

    internal static void Choose(RunPane run, string name)
    {
        Ui.Settle();
        // The pages' tabs, and a run's parts', stand in the window's header.
        Ui.Click(run.GetVisualDescendants().Concat(run.Pages.GetVisualDescendants()).OfType<Button>().Single(button => button.Name == name && button.IsEffectivelyVisible));
    }

    internal static void ClickMetric(MetricsPane charts, string name) => Ui.Click(Metric(charts, name));

    private static Button Metric(MetricsPane charts, string name)
    {
        Button link = charts.GetVisualDescendants().OfType<Button>().Single(button => AutomationProperties.GetName(button) == name);
        link.BringIntoView();
        Ui.Settle();
        return link;
    }

    internal static void AtCall(MainWindow window, string code) =>
        Ui.WaitFor(() => window.EditorArea.Active?.Text.Snapshot.GetLineText(window.EditorArea.CodeEditor.CaretPosition.Line)
            .Contains(code, StringComparison.Ordinal) == true, () => $"the caret on {code} ({window.Status}, {window.EditorArea.Active?.Name}, {window.EditorArea.CodeEditor.CaretPosition})");

    internal static void CheckNames(Control host)
    {
        Assert.Equal(TelemetryWords.StructuredLogs.English, Tab(host, "telemetryLogs").Content);
        Assert.Equal(TelemetryWords.Traces.English, Tab(host, "telemetryTraces").Content);
    }

    private static ToggleButton Tab(Control host, string name) =>
        host.GetVisualDescendants().OfType<ToggleButton>().Single(tab => tab.Name == name && tab.IsEffectivelyVisible);

    internal static string Message(RunPane run) =>
        run.Telemetry.GetVisualDescendants().OfType<EmptyState>().Single(state => state.IsEffectivelyVisible).Text ?? string.Empty;

    private static MainWindow WithoutEngine(string folder, bool languageServer = false) =>
        ContainerRunsTests.Open(folder, languageServer: languageServer, engine: new ContainerEngine(cli: null, search: false));

    private static void Stop(MainWindow window)
    {
        window.Perform(AppActions.Stop);
        Ui.WaitFor(() => !window.IsRunning, "Stop to end the programs", TimeSpan.FromMinutes(1));
        window.Close();
    }
}
