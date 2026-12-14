using System.Globalization;
using System.Net;
using System.Net.Sockets;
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
            Assert.True(Toggle(run, "metricsRuntime").IsChecked);
            Ui.WaitFor(() => charts.ValueOf("orders.pending") == "13", () => $"the process's own instrument ({charts.Said})", TimeSpan.FromMinutes(1));
            if (!hotReload)
            {
                Ui.WaitFor(() => window.CSharpService is { IsReady: true }, "the project's language server", TimeSpan.FromMinutes(2));
                ClickMetric(charts, "orders.pending");
                AtCall(window, "orders.CreateObservableGauge");
                Assert.Contains(window.EditorArea.Active!.ShownAnnotations, a => a.Text.English == "orders.pending · 13");
                Assert.True(window.Perform(AppActions.MuteBreakpoints));
                Assert.True(window.Perform(AppActions.CaptureTelemetry), window.Status);
                Ui.Settle();
                Assert.Empty(window.Debugger.Breakpoints.In(window.EditorArea.Active.Path));
                Assert.True(window.Perform(AppActions.MuteBreakpoints));
            }
            Choose(run, "metricsExported");
            Assert.Empty(charts.Charted);
            Assert.Equal(TelemetryWords.EnableMetrics.English, Message(run));
            Choose(run, "telemetryLogs");
            Assert.Equal(TelemetryWords.EnableLogsAndTraces.English, Message(run));
            Choose(run, "telemetryTraces");
            Assert.Equal(TelemetryWords.EnableLogsAndTraces.English, Message(run));
            Choose(run, AppActions.EditConfigurations);
            RunConfigurationsDialog dialog = Assert.Single(window.OwnedWindows.OfType<RunConfigurationsDialog>());
            Assert.False(dialog.TelemetryBox.IsChecked);
            Assert.False(dialog.OtlpMetricsBox.IsChecked);
            Assert.True(dialog.OtlpMetricsBox.IsEffectivelyVisible);
            dialog.ConsoleBox.BringIntoView();
            Ui.Settle();
            Ui.Click(dialog.ConsoleBox);
            Assert.False(dialog.OtlpMetricsBox.IsEffectivelyVisible);
            dialog.Close();

            Choose(run, "telemetryMetrics");
            Choose(run, "metricsRuntime");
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
        orders.CreateObservableGauge("orders.pending", () => 13);
        Console.WriteLine("Reading orders");
        WebApplication app = WebApplication.CreateBuilder(args).Build();
        app.Run();
        """;

    [AvaloniaFact]
    public void App_Metrics_reads_only_the_selected_programs_exports_and_bounds_the_history_of_each_start()
    {
        Flow.Step("compressed OTLP preserves attribute types and charts sums and histogram sample counts", Compressed);
        Flow.Step("only the run's key permits exports and a hidden page retains bounded history", Bounded);
        Flow.Step("switching and restarting parts follows only their own exports", () => TwoShops(dashboards: false));
    }

    private static void Compressed()
    {
        const string program = """
            using System.Diagnostics.Metrics;
            using OpenTelemetry;
            using OpenTelemetry.Exporter;
            using OpenTelemetry.Metrics;
            using Meter orders = new("Orders");
            Counter<long> sold = orders.CreateCounter<long>("orders.sold");
            Histogram<double> sizes = orders.CreateHistogram<double>("orders.size");
            WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
            builder.Services.AddSingleton<Stock>();
            builder.Services.AddOpenTelemetry().WithMetrics(metrics => metrics.AddMeter(orders.Name)).UseOtlpExporter();
            builder.Services.ConfigureAll<OtlpExporterOptions>(options => options.Compression = OtlpExportCompression.GZip);
            WebApplication app = builder.Build();
            app.Lifetime.ApplicationStarted.Register(() =>
            {
                sold.Add(3, new KeyValuePair<string, object>("bin", 1L));
                sold.Add(6, new KeyValuePair<string, object>("bin", 1.0));
                sold.Add(9, new KeyValuePair<string, object>("bin", "1"));
                sizes.Record(13.5, new KeyValuePair<string, object>("store", "東京"));
                sizes.Record(25, new KeyValuePair<string, object>("store", "東京"));
                Stock stock = app.Services.GetRequiredService<Stock>();
                stock.Fulfill(4);
                _ = Task.Run(() =>
                {
                    if (Console.ReadLine() == "reserve")
                    {
                        stock.Fulfill(3);
                    }
                });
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
                    elsewhere.Add(quantity);
                }

                private void Reserve(int quantity)
                {
                    Counter<int> counter = reserved;
                    counter.Add(quantity);
                }
            }
            """);
        MainWindow window = WithoutEngine(folder, languageServer: true);
        try
        {
            ProjectTelemetryTests.Collect(window, metrics: true, dashboard: false);
            Ui.Launched(window, window.RunAsync(), "the instrumented app to start", TimeSpan.FromMinutes(3));
            RunPane run = window.BottomPanel.RunWindow;
            Choose(run, "runTelemetryTab");
            MetricsPane charts = Assert.IsType<MetricsPane>(run.Telemetry.Metrics);
            Ui.WaitFor(() => charts.Charted.Count >= 5, () => $"the five metric series ({charts.Said}, {string.Join(", ", charts.Charted.Keys)})");
            Assert.Equal("3", charts.ValueOf("orders.sold  {bin=1}"));
            Assert.Equal("6", charts.ValueOf("orders.sold  {bin=1.0}"));
            Assert.Equal("9", charts.ValueOf("orders.sold  {bin=\"1\"}"));
            Assert.Equal(TelemetryWords.SampleCount(Words.Verbatim("2")).English, charts.ValueOf("orders.size  {store=\"東京\"}"));
            Flow.Step("the histogram's two recording sites can be chosen or listed in Find", () =>
            {
                Ui.WaitFor(() => window.CSharpService is { IsReady: true }, "the project's language server", TimeSpan.FromMinutes(2));
                ClickMetric(charts, "orders.size  {store=\"東京\"}");
                Ui.WaitFor(() => window.Popup is ChoicePopup, () => $"a choice between both Record calls ({window.Status})");
                ChoicePopup choices = Assert.IsType<ChoicePopup>(window.Popup);
                Assert.Equal(2, choices.Rows.Count);
                Assert.Contains("sizes.Record(25", choices.Rows[1].Label.English, StringComparison.Ordinal);
                Ui.Press(window, "DOWN");
                Ui.Press(window, "ENTER");
                AtCall(window, "sizes.Record(25");
                Assert.Contains(window.EditorArea.Active!.ShownAnnotations, a => a.Text.English == "Whole series · orders.size  {store=\"東京\"} · Samples · 2");
                Assert.True(window.Perform(AppActions.FindTelemetrySites), window.Status);
                Ui.WaitFor(() => window.Find.Rows.Count(r => r.Usage is not null) == 2, () => $"both sites in Find ({window.Status})");
                Assert.DoesNotContain(window.EditorArea.Active!.ShownAnnotations, a => a.Text.English.Contains("orders.size", StringComparison.Ordinal));
            });
            Flow.Step("a named meter leads through a constructor and an alias to Add and its caller", () =>
            {
                window.ShowToolWindow(ToolWindowIds.Run);
                Ui.WaitFor(() => charts.ValueOf("orders.reserved") == "4", () => $"the reservation counter ({charts.Said})");
                ClickMetric(charts, "orders.reserved");
                AtCall(window, "counter.Add(quantity)");
                Assert.Equal("Stock.cs", window.EditorArea.Active!.Name);
                Assert.Contains(window.EditorArea.Active.ShownAnnotations, a => a.Line == window.EditorArea.CodeEditor.CaretPosition.Line
                    && a.Text.English == "orders.reserved · 4");
                run.Console.Input!.Send("reserve\n");
                Ui.WaitFor(() => window.EditorArea.Active!.ShownAnnotations.Any(a => a.Text.English == "orders.reserved · 7"),
                    () => $"the next emission to update the reading in the editor ({charts.ValueOf("orders.reserved")})");
                Assert.True(window.Perform(AppActions.TelemetryCallHierarchy), window.Status);
                Ui.WaitFor(() => window.Hierarchy.Rows.Any(r => r.Depth == 1 && r.Node.Item.Name.Contains("Fulfill", StringComparison.Ordinal)),
                    () => $"Fulfill among the callers of Reserve ({window.Status})");
            });
        }
        finally
        {
            Stop(window);
        }
    }

    [AvaloniaFact]
    public void A_projects_own_OTLP_destinations_and_protocol_take_precedence_over_both_collection_options() =>
        Cases.All(
            ("own metrics endpoint", () => Own(OtelVariables.MetricsEndpoint, "http://collector.passenger-test.invalid:4318/v1/metrics")),
            ("own metrics protocol", () => Own(OtelVariables.MetricsProtocol, "grpc")));

    private static void Own(string setting, string value)
    {
        Dictionary<string, string> own = new()
        {
            [OtelVariables.LogsEndpoint] = "http://logs.passenger-test.invalid:4318/v1/logs",
            [OtelVariables.TracesEndpoint] = "http://traces.passenger-test.invalid:4318/v1/traces",
            [setting] = value,
        };
        string program = $$"""
            Console.WriteLine("My setting " + Environment.GetEnvironmentVariable("{{setting}}"));
            Console.WriteLine("Local headers " + (Environment.GetEnvironmentVariable("{{OtelVariables.MetricsHeaders}}") is not null));
            WebApplication app = WebApplication.CreateBuilder(args).Build();
            app.Run();
            """;
        MainWindow window = WithoutEngine(ProjectTelemetryTests.Shop(0, program, own));
        try
        {
            ProjectTelemetryTests.Collect(window, metrics: true);
            Ui.Launched(window, window.RunAsync(), "the project to keep its own exporter", TimeSpan.FromMinutes(3));
            Ui.WaitFor(() => ContainerRunsTests.Run(window).Contains("Local headers False", StringComparison.Ordinal),
                () => $"the unmodified environment ({ContainerRunsTests.Run(window)})");
            Assert.Contains($"My setting {value}", ContainerRunsTests.Run(window), StringComparison.Ordinal);
            Assert.Empty(window.Session.Dashboards);
            RunPane run = window.BottomPanel.RunWindow;
            Choose(run, "runTelemetryTab");
            Assert.Contains(OtelVariables.LogsEndpoint, Message(run), StringComparison.Ordinal);
            Assert.Contains(OtelVariables.TracesEndpoint, Message(run), StringComparison.Ordinal);
            Choose(run, "telemetryMetrics");
            Assert.Contains(setting, Message(run), StringComparison.Ordinal);
        }
        finally
        {
            Stop(window);
        }
    }

    /// <summary>An uninvited writer leaves the receiver waiting. The app's own unreadable export is reported, and
    /// subsequent valid exports recover. Even while the console is shown the next page sees a bounded history.</summary>
    private static void Bounded()
    {
        MainWindow window = WithoutEngine(ProjectTelemetryTests.Shop(0, Many));
        try
        {
            ProjectTelemetryTests.Collect(window, metrics: true, dashboard: false);
            Ui.Launched(window, window.RunAsync(), "the exporter to start", TimeSpan.FromMinutes(3));
            RunPane run = window.BottomPanel.RunWindow;
            Ui.WaitFor(() => ContainerRunsTests.Run(window).Contains("Unauthorized", StringComparison.Ordinal),
                () => $"the receiver to reject a request without this run's key ({ContainerRunsTests.Run(window)})");
            Choose(run, "runTelemetryTab");
            MetricsPane charts = Assert.IsType<MetricsPane>(run.Telemetry.Metrics);
            Assert.Equal(TelemetryWords.WaitingForExport.English, charts.Said);
            run.Console.Input!.Send("invalid\n");
            Ui.WaitFor(() => charts.Said == TelemetryWords.ExportFailed.English, () => $"a failed export reported ({charts.Said})");
            Assert.Empty(charts.Charted);
            Choose(run, "runConsoleTab");
            run.Console.Input!.Send("export\n");
            Ui.WaitFor(() => ContainerRunsTests.Run(window).Contains("Sent orders", StringComparison.Ordinal),
                () => $"the test app to finish exporting ({ContainerRunsTests.Run(window)})", TimeSpan.FromMinutes(1));
            Assert.Empty(charts.Charted);
            Choose(run, "runTelemetryTab");
            Assert.Equal(TelemetryWords.SeriesLimit(128).English, charts.Said);
            Assert.Equal(128, charts.Charted.Count);
            Assert.All(charts.Charted, chart => Assert.Equal(120, chart.Value));
            Assert.DoesNotContain(charts.Charted.Keys, key => key.Contains("sensitive-value", StringComparison.Ordinal));
            // No language server. Only the valid, project-relative source can open a file.
            ClickMetric(charts, charts.Charted.Keys.Single(key => key.Contains("../Web/Program.cs", StringComparison.Ordinal)));
            Ui.Settle();
            Assert.Null(window.EditorArea.Active);
            ClickMetric(charts, charts.Charted.Keys.Single(key => key.Contains("number=99999", StringComparison.Ordinal)));
            Ui.Settle();
            Assert.Null(window.EditorArea.Active);
            ClickMetric(charts, charts.Charted.Keys.Single(key => key.Contains("path=\"Program.cs\"", StringComparison.Ordinal)));
            AtCall(window, "i < 3 ? Located(i)");
            Choose(run, "runConsoleTab");
            Assert.DoesNotContain(window.EditorArea.Active!.ShownAnnotations, a => a.Text.English.Contains("orders.pending", StringComparison.Ordinal));
        }
        finally
        {
            Stop(window);
        }
    }

    private static readonly string Many = $$"""
        using System.Diagnostics.Metrics;
        using System.Runtime.CompilerServices;
        using OpenTelemetry;
        using OpenTelemetry.Metrics;
        string destination = Environment.GetEnvironmentVariable("{{OtelVariables.MetricsEndpoint}}");
        using HttpClient client = new();
        using ByteArrayContent invalid = new([255]);
        invalid.Headers.ContentType = new("application/x-protobuf");
        Console.WriteLine((await client.PostAsync(destination, invalid)).StatusCode);
        Console.ReadLine();
        foreach (string pair in Environment.GetEnvironmentVariable("{{OtelVariables.MetricsHeaders}}").Split(','))
        {
            string[] header = pair.Split('=', 2);
            client.DefaultRequestHeaders.Add(header[0], header[1]);
        }
        Console.WriteLine((await client.PostAsync(destination, invalid)).StatusCode);
        Console.ReadLine();
        using Meter meter = new("Orders");
        static Measurement<int> Located(int value, [CallerLineNumber] int line = 0) => new(value,
            new KeyValuePair<string, object>("code.file.path", value switch { 0 => "Program.cs", 1 => "../Web/Program.cs", _ => "/_/Web/Program.cs" }),
            new KeyValuePair<string, object>("code.line.number", value == 2 ? 99999 : line));
        meter.CreateObservableGauge("orders.pending", () => Enumerable.Range(0, 150).Select(i => i < 3 ? Located(i) : new Measurement<int>(i,
            new KeyValuePair<string, object>("order", i), new KeyValuePair<string, object>("password", "sensitive-value"))));
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
        builder.Services.AddOpenTelemetry().WithMetrics(metrics => metrics.AddMeter(meter.Name)).UseOtlpExporter();
        WebApplication app = builder.Build();
        app.Lifetime.ApplicationStarted.Register(() =>
        {
            MeterProvider provider = app.Services.GetRequiredService<MeterProvider>();
            for (int i = 0; i < 122; i++)
            {
                if (!provider.ForceFlush())
                {
                    throw new InvalidOperationException("Export failed");
                }
            }
            Console.WriteLine("Sent orders");
        });
        app.Run();
        """;

    [AvaloniaFact]
    public void Two_copies_with_the_same_service_name_keep_their_logs_traces_and_metrics_apart_across_a_restart()
    {
        ProjectTelemetryTests.NeedsDashboard();
        TwoShops(dashboards: true);
    }

    private static void TwoShops(bool dashboards)
    {
        string folder = ProjectTelemetryTests.Shop(0, Exporting);
        TestFolders.Write(folder, RunsFile.FileName, $$"""
            {
              "passengerRuns": 1,
              "runs": [
                { "name": "Two shops", "parts": [
                  { "project": "Web/Web.csproj", "name": "First",
                    "environment": { "SHOP": "east", "{{OtelVariables.MetricsHeaders}}": "tenant=east", "{{OtelVariables.MetricsInterval}}": "500" } },
                  { "project": "Web/Web.csproj", "name": "Second",
                    "environment": { "SHOP": "west", "{{OtelVariables.MetricsHeaders}}": "tenant=west", "{{OtelVariables.MetricsInterval}}": "500" } }
                ] }
              ]
            }
            """);
        MainWindow window = dashboards ? ContainerRunsTests.Open(folder) : WithoutEngine(folder);
        int firstPort = 0;
        try
        {
            ProjectTelemetryTests.Collect(window, metrics: true, dashboard: dashboards);
            Assert.True(window.SelectConfiguration("Two shops"));
            Ui.Launched(window, window.RunAsync(), "both copies of the app to start", TimeSpan.FromMinutes(3));
            Assert.Equal(dashboards ? 2 : 0, window.Session.Dashboards.Count);
            RunPane run = window.BottomPanel.RunWindow;
            Assert.Equal(2, run.Parts.Count);
            PartRun first = run.Parts[0];
            PartRun second = run.Parts[1];
            int? firstProcess = first.ProcessId;
            int? oldProcess = second.ProcessId;
            Assert.NotEqual(firstProcess, oldProcess);
            Assert.Same(first, run.ShownPart);
            Choose(run, "runTelemetryTab");
            firstPort = CheckSignals(run, first, "east", dashboards);
            Choose(run, "runPart2Tab");
            int oldPort = CheckSignals(run, second, "west", dashboards);
            Assert.NotEqual(firstPort, oldPort);
            if (!dashboards)
            {
                Choose(run, "telemetryLogs");
                ToggleExports(enabled: false);
                Choose(run, "telemetryMetrics");
            }
            Choose(run, "runConsoleTab");
            Assert.True(second.Console.IsEffectivelyVisible);
            Assert.False(first.Console.IsEffectivelyVisible);
            Choose(run, AppActions.RunWindowStop);
            Ui.WaitFor(() => !second.IsRunning && !Open(oldPort), "Stop to end the second program and release only its listener");
            Assert.True(first.IsRunning && Open(firstPort));

            RestartSecond();
            if (!dashboards)
            {
                Assert.True(Toggle(run, "metricsRuntime").IsChecked);
                Choose(run, "metricsExported");
                Assert.Equal(TelemetryWords.EnableMetrics.English, Message(run));
                ToggleExports(enabled: true);
                Choose(run, "runConsoleTab");
                RestartSecond();
            }
            CheckSignals(run, second, "west", dashboards);
            Choose(run, "runPart1Tab");
            Assert.Equal(firstPort, CheckSignals(run, first, "east", dashboards));
            Assert.Equal(firstProcess, first.ProcessId);
            Assert.Equal("Two shops", window.Session.Configurations.Chosen?.Name);

            void ToggleExports(bool enabled)
            {
                Choose(run, AppActions.EditConfigurations);
                RunConfigurationsDialog dialog = Assert.Single(window.OwnedWindows.OfType<RunConfigurationsDialog>());
                Assert.Equal(ProjectTelemetryTests.Name, dialog.Chosen?.Name);
                Assert.Equal(!enabled, dialog.OtlpMetricsBox.IsChecked);
                Ui.Click(dialog.OtlpMetricsBox);
                Ui.Click(dialog.OkButton);
                Ui.WaitFor(() => window.RunConfigurationsDialog is null, "the project's configuration to close");
                Assert.Equal("Two shops", window.Session.Configurations.Chosen?.Name);
                Assert.Same(second, run.ShownPart);
            }

            void RestartSecond()
            {
                Choose(run, AppActions.RunWindowRerun);
                Ui.WaitFor(() => second.IsRunning && second.ProcessId != oldProcess && second.State == PartState.Running,
                    () => $"the second program to restart ({window.Status})", TimeSpan.FromMinutes(2));
                oldProcess = second.ProcessId;
                Choose(run, "runTelemetryTab");
            }
        }
        finally
        {
            Stop(window);
        }
        Assert.False(Open(firstPort));
    }

    private static int CheckSignals(RunPane run, PartRun part, string shop, bool dashboard)
    {
        Assert.Same(part, run.ShownPart);
        Assert.True(run.ShowsTelemetry);
        if (dashboard)
        {
            Choose(run, "telemetryLogs");
            TelemetryView pages = run.Telemetry.View;
            string order = string.Create(CultureInfo.InvariantCulture, $"Orders at {shop} from {part.ProcessId}");
            Ui.WaitFor(() => pages.Logs.Any(log => log.ToString().Contains(order, StringComparison.Ordinal)),
                () => $"{order} in App Logs ({pages.LogsStatus})", TimeSpan.FromMinutes(1));
            AspireStructuredLog log = Assert.Single(pages.Logs, item => item.ToString().Contains("Orders at ", StringComparison.Ordinal));
            ProjectTelemetryTests.FollowLog(run, log);
            Ui.WaitFor(() => pages.SelectedSpan?.Span.SpanId == log.SpanId && pages.SelectedSpan?.Span.Name == "Process order",
                () => $"the selected shop's span in App Traces ({pages.TracesStatus})", TimeSpan.FromMinutes(1));
            Assert.Equal(log.TraceId, Assert.Single(pages.Traces).TraceId);
            Choose(run, "telemetryMetrics");
        }
        Assert.True(Toggle(run, "metricsExported").IsChecked);
        MetricsPane charts = Assert.IsType<MetricsPane>(run.Telemetry.Metrics);
        string expected = string.Create(CultureInfo.InvariantCulture, $"orders.pending  {{process={part.ProcessId}, shop=\"{shop}\"}}");
        Ui.WaitFor(() => charts.Charted.GetValueOrDefault(expected) >= 2,
            () => $"two exports of {expected} ({charts.Said}, {string.Join(", ", charts.Charted.Keys)})", TimeSpan.FromMinutes(1));
        Assert.Equal(expected, Assert.Single(charts.Charted).Key);
        return CollectorPort(part.Console);
    }

    internal static int CollectorPort(OutputView console)
    {
        console.Flush();
        string endpoint = console.Document.Snapshot.ToString().Split('\n').Single(line => line.StartsWith("Collecting at ", StringComparison.Ordinal));
        Uri address = new(endpoint["Collecting at ".Length..].Trim());
        Assert.Equal("127.0.0.1", address.Host);
        Assert.Equal("/v1/metrics", address.AbsolutePath);
        return address.Port;
    }

    internal static bool Open(int port)
    {
        using TcpClient client = new();
        try
        {
            client.Connect(IPAddress.Loopback, port);
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }

    private static readonly string Exporting = $$"""
        using System.Diagnostics;
        using System.Diagnostics.Metrics;
        using OpenTelemetry;
        using OpenTelemetry.Metrics;
        using OpenTelemetry.Trace;
        using ActivitySource activity = new("Orders");
        using Meter meter = new("Orders");
        string shop = Environment.GetEnvironmentVariable("SHOP");
        if (!Environment.GetEnvironmentVariable("{{OtelVariables.MetricsHeaders}}").Split(',').Contains("tenant=" + shop)
            || Environment.GetEnvironmentVariable("{{OtelVariables.MetricsInterval}}") != "500")
        {
            throw new InvalidOperationException("The part's exporter settings were replaced");
        }
        meter.CreateObservableGauge<int>("orders.pending", () => new Measurement<int>(7,
            new KeyValuePair<string, object>("shop", shop),
            new KeyValuePair<string, object>("process", Environment.ProcessId)));
        WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
        OpenTelemetryBuilder telemetry = builder.Services.AddOpenTelemetry().WithMetrics(metrics => metrics.AddMeter(meter.Name));
        if (Environment.GetEnvironmentVariable("{{OtelVariables.ExporterEndpoint}}") is not null)
        {
            telemetry.WithTracing(traces => traces.AddSource(activity.Name))
                .WithLogging(configureBuilder: null, configureOptions: logs => logs.IncludeFormattedMessage = true);
        }
        if (Environment.GetEnvironmentVariable("{{OtelVariables.MetricsEndpoint}}") is { } endpoint)
        {
            telemetry.UseOtlpExporter();
            Console.WriteLine("Collecting at " + endpoint);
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
        Ui.Click(run.GetVisualDescendants().OfType<Button>().Single(button => button.Name == name && button.IsEffectivelyVisible));
    }

    internal static void ClickMetric(MetricsPane charts, string name)
    {
        Button link = charts.GetVisualDescendants().OfType<Button>().Single(button => button.Content as string == name);
        link.BringIntoView();
        Ui.Settle();
        Ui.Click(link);
    }

    internal static void AtCall(MainWindow window, string code) =>
        Ui.WaitFor(() => window.EditorArea.Active?.Text.Snapshot.GetLineText(window.EditorArea.CodeEditor.CaretPosition.Line)
            .Contains(code, StringComparison.Ordinal) == true, () => $"the caret on {code} ({window.Status}, {window.EditorArea.Active?.Name}, {window.EditorArea.CodeEditor.CaretPosition})");

    private static ToggleButton Toggle(RunPane run, string name) =>
        run.GetVisualDescendants().OfType<ToggleButton>().Single(tab => tab.Name == name && tab.IsEffectivelyVisible);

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
