using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input.Platform;
using Avalonia.VisualTree;
using Grpc.Core;
using Grpc.Net.Client;
using Passenger.App.Editors;
using Passenger.App;
using Passenger.App.Aspire;
using Passenger.App.Aspire.Protocol;
using Passenger.App.Debugging;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Aspire's official starters run through the window. The class shares one restored pair of them (<see cref="AspireApp"/>),
/// which already holds what its tests ask of it; what reads what a running starter shows shares one run of it, and a test that
/// changes the app (Hot Reload, Rerun, a restart, a debugged or profiled start) runs its own. A window starts no C# language
/// server unless its test reads C# (the gutter's marks, Edit Configurations' services, Hot Reload).</summary>
[Collection(Alone.Name)]
public sealed class AspireTests : IClassFixture<AspireApp>, IDisposable
{
    private readonly AspireApp project;

    public AspireTests(AspireApp project)
    {
        this.project = project;
        if (project.WhyNot is null)
        {
            project.Reset();
        }
    }

    /// <summary>A real AppHost run through the window as one flow, each step one test's check in an instance of its own: Run
    /// with Hot Reload applying to both quiet sessions with a rude edit restarting only its service, Rerun restarting only the
    /// edited project, copied service choices and a linked configuration surviving a reopening, the official starter's
    /// console, telemetry, commands and restart, a starter's logs read where its orchestrator placed the dashboard, a
    /// single-file AppHost run with its profile's values, and a TypeScript AppHost run by the aspire CLI, its secret set.</summary>
    [AvaloniaFact(Skip = AspireApp.AppHostSkipped, SkipType = typeof(AspireApp), SkipWhen = nameof(AspireApp.IsUnavailable))]
    public void A_real_AppHost_runs_reruns_and_hot_reloads_through_the_window_restarting_only_what_changed()
    {
        Flow.StepApart("run with Hot Reload applies to both quiet sessions and a rude edit restarts only its service", () => new AspireTests(project), t => t.Run_with_Hot_Reload_applies_to_both_quiet_sessions_and_a_rude_edit_restarts_only_its_service());
        Flow.StepApart("copied service choices and a linked configuration survive reopening and single file discovery and the linked pair stops together", () => new AspireTests(project), t => t.Copied_service_choices_and_a_linked_configuration_survive_reopening_and_single_file_discovery_and_the_linked_pair_stops_together());
        project.Reset();
        MainWindow running = OpenRunning();
        try
        {
            Flow.Step("the official starter runs through the window with its console telemetry commands and resource restart",
                () => The_official_starter_runs_through_the_window_with_its_console_telemetry_commands_and_resource_restart(running));
            Flow.Step("rerun keeps unchanged processes and restarts only the edited project",
                () => Rerun_keeps_unchanged_processes_and_restarts_only_the_edited_project(running));
        }
        finally
        {
            running.Close();
            project.Reset();
            Dispose();
        }
        Flow.StepApart("a starter whose profile names no dashboard address has its logs read where its orchestrator placed the dashboard", () => new AspireTests(project), t => t.A_starter_whose_profile_names_no_dashboard_address_has_its_logs_read_where_its_orchestrator_placed_the_dashboard());
        Flow.StepApart("a discovered single file AppHost runs through the window with its profiles number value and one beside a project is refused before starting a process", () => new AspireTests(project), _ => A_discovered_single_file_AppHost_runs_through_the_window_with_its_profiles_number_value_and_one_beside_a_project_is_refused_before_starting_a_process());
        Flow.StepApart("a TypeScript AppHost runs through the aspire CLI in the window the SDK the CLI generates reads its names and a secret its fix sets is the next runs", () => new AspireTests(project), t => t.A_TypeScript_AppHost_runs_through_the_aspire_CLI_in_the_window_the_SDK_the_CLI_generates_reads_its_names_and_a_secret_its_fix_sets_is_the_next_runs());
    }

    /// <summary>A real AppHost's services as one flow, each step one test's check in an instance of its own: the gutter
    /// running or debugging only the project asked, a gutter profile using its AppHost, two services' breakpoints
    /// keeping both sessions alive, attach, run without the debugger and profile acting on the service chosen alone,
    /// the window's DCP endpoint refusing what it must and starting nothing after close, and a start cancelled ending
    /// the pending AppHost and its endpoint.</summary>
    [AvaloniaFact(Skip = AspireApp.AppHostSkipped, SkipType = typeof(AspireApp), SkipWhen = nameof(AspireApp.IsUnavailable))]
    public void A_real_AppHosts_services_are_debugged_attached_and_run_from_the_gutter_its_endpoint_refusing_what_it_must()
    {
        Flow.StepApart("the AppHost gutter runs or debugs only the requested project and refuses a declaration whose source changed", () => new AspireTests(project), t => t.The_AppHost_gutter_runs_or_debugs_only_the_requested_project_and_refuses_a_declaration_whose_source_changed());
        Flow.StepApart("gutter startup profile uses its AppHost not the toolbar and records the first hot turn", () => new AspireTests(project), t => t.Gutter_startup_profile_uses_its_AppHost_not_the_toolbar_and_records_the_first_hot_turn());
        Flow.StepApart("two service breakpoints keep both sessions alive and later breakpoints reach the background session", () => new AspireTests(project), t => t.Two_service_breakpoints_keep_both_sessions_alive_and_later_breakpoints_reach_the_background_session());
        project.Reset();
        MainWindow running = OpenRunning();
        bool closed = false;
        try
        {
            Flow.Step("attach run without debugger and profile target only the selected real service and a native tab takes its selection",
                () => Attach_run_without_debugger_and_profile_target_only_the_selected_real_service_and_a_native_tab_takes_its_selection(running));
            Flow.Step("the running windows Dcp endpoint refuses what it must isolates foreign instances and starts nothing after close", () =>
            {
                The_running_windows_Dcp_endpoint_refuses_what_it_must_isolates_foreign_instances_and_starts_nothing_after_close(running, () => closed = true);
            });
        }
        finally
        {
            if (!closed)
            {
                running.Close();
            }
            project.Reset();
            Dispose();
        }
        Flow.StepApart("canceling a window start ends the pending AppHost and its owned endpoint", () => new AspireTests(project), t => t.Canceling_a_window_start_ends_the_pending_AppHost_and_its_owned_endpoint());
    }

    /// <summary>An AppHost of Aspire 13's SDK, kept while people use 13 (#2345, dropped once 17 overtakes it), its dashboard
    /// and orchestrator from its packages, never the CLI's bundle, and its web service added with AddProject: Run lists the
    /// service running with its console and its answer, and Telemetry reads its dashboard though it keeps no user secrets;
    /// Debug stops at a breakpoint in the service as a request reaches it.</summary>
    [AvaloniaFact(Skip = AspireApp.AppHostSkipped, SkipType = typeof(AspireApp), SkipWhen = nameof(AspireApp.IsUnavailable))]
    public void An_Aspire_13_AppHost_of_its_SDK_runs_and_debugs_the_service_it_adds_with_AddProject()
    {
        string folder = PathNames.Canonical(TestFolders.Create("aspire13-"));
        try
        {
            string host = Ui.AwaitPumped(Waiting.Apart(() => AspireApp.Make13Async(folder)), $"Aspire {AspireApp.Version13}'s AppHost and its service, restored",
                TimeSpan.FromMinutes(5));
            string service = PathNames.Canonical(Path.Combine(folder, AspireApp.Service13, "Program.cs"));
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            int[] owned = [];
            try
            {
                Choose13(window, host);
                Flow.Step("Run lists an Aspire 13 AppHost's AddProject service running, with its console and its answer, and Telemetry reads its dashboard",
                    () => Aspire_13_run_lists_its_service_running_with_its_console_and_its_answer_and_Telemetry_reads_its_dashboard(window, host));
                Flow.Step("Debug of an Aspire 13 AppHost stops at a breakpoint in its AddProject service as a request reaches it",
                    () => owned = Aspire_13_debug_stops_at_a_breakpoint_in_its_service_as_a_request_reaches_it(window, host, service));
            }
            finally
            {
                window.Close();
            }
            Ui.WaitFor(() => owned.All(pid => !Processes.IsRunning(pid)), "closing the window to end the debugged Aspire 13 AppHost and its service");
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    private static void Aspire_13_run_lists_its_service_running_with_its_console_and_its_answer_and_Telemetry_reads_its_dashboard(MainWindow window, string host)
    {
        try
        {
            Ui.Run(window, AppActions.RunProgram);
            AspireResource api = Wait13(window, host);
            Assert.True(window.AspireRuntime.FindService(new(host, api)) is { ProcessId: > 0 }, "The service added with AddProject is no process Passenger started for DCP");
            FindAction(window, "Show Aspire Log");
            Ui.WaitFor(() => window.AspireWindow.Console.Document.Snapshot.ToString() is { } said && said.Contains($"[{AspireApp.Resource13}]", StringComparison.Ordinal)
                && said.Contains(AspireApp.Started13, StringComparison.Ordinal), () => $"the service's console in the Aspire window:\n{window.AspireWindow.Console.Document.Snapshot}");
            using HttpClient http = Client();
            Assert.Equal(AspireApp.Answer13, Ui.Await(http.GetStringAsync(HttpUrl(api)), "the service's answer at its endpoint"));
            Roomy(window, AspireApp.Resource13);
            FindAction(window, "Show Aspire Structured logs");
            Assert.Equal(AspireApp.Answer13, Ui.Await(http.GetStringAsync(HttpUrl(api)), "the service's answer, logged as Telemetry reads its logs"));
            Ui.WaitFor(() => window.AspireWindow.Telemetry.Logs.Any(log => log.Data.GetRawText().Contains(AspireApp.Logged13, StringComparison.Ordinal)),
                () => $"the service's log read from the dashboard of an AppHost keeping no user secrets, which takes Passenger's key only as its second; the page says {window.AspireWindow.Telemetry.LogsStatus}",
                TimeSpan.FromMinutes(1));
            Ui.Run(window, AppActions.MaximizeToolWindow);
            int[] owned = OwnedPids(window);
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => window.AspireRuntime.Apps.Count == 0 && owned.All(pid => !Processes.IsRunning(pid)), "Stop to end the Aspire 13 AppHost and its service");
        }
        catch (TimeoutException error)
        {
            throw new TimeoutException($"{error.Message}\n{TelemetryDiagnostics(window)}", error);
        }
    }

    private static int[] Aspire_13_debug_stops_at_a_breakpoint_in_its_service_as_a_request_reaches_it(MainWindow window, string host, string service)
    {
        int line = BreakAt(window, service, "string answer");
        Ui.Launched(window, window.DebugAsync(), "the Aspire 13 AppHost's debugged start", TimeSpan.FromMinutes(3));
        AspireResource api = Wait13(window, host);
        DebugTab tab = Assert.IsType<DebugTab>(Assert.IsType<AspireResourceRun>(window.AspireRuntime.FindService(new(host, api))).DebugTab);
        using HttpClient http = Client();
        Task<string> request = http.GetStringAsync(HttpUrl(api));
        WaitStopped(tab, service, line);
        Ui.WaitFor(() => window.BottomPanel.Debug.Tree.Rows.Any(row => row.Name == "answer"), "the service's local where it stopped");
        window.Perform(AppActions.Resume);
        Assert.Equal(AspireApp.Answer13, Ui.AwaitPumped(request, "the request the breakpoint held, once resumed"));
        return OwnedPids(window);
    }

    /// <summary>The Aspire 13 AppHost's generated HTTP configuration chosen.</summary>
    private static void Choose13(MainWindow window, string host)
    {
        Ui.WaitFor(() => window.Configurations.Any(configuration => configuration.Aspire && PathNames.Same(configuration.Project, host) && configuration.LaunchProfile == "http"),
            () => $"the Aspire 13 AppHost's HTTP configuration; the window has {string.Join(", ", window.Configurations.Select(c => c.Name))}", TimeSpan.FromMinutes(2));
        Assert.True(window.SelectConfiguration($"Aspire: {AspireApp.Host13}: http"));
    }

    /// <summary>The Aspire 13 AppHost's service, once its resource runs as a process Passenger started for DCP.</summary>
    private static AspireResource Wait13(MainWindow window, string host)
    {
        window.ShowToolWindow(ToolWindowIds.Aspire);
        RefreshUntil(window, () => window.Aspire.ResourceSnapshots.Any(resource => resource.DisplayName == AspireApp.Resource13 && resource.State == AspireStates.Running
            && window.AspireRuntime.FindService(new(host, resource))?.ProcessId is > 0), $"the Aspire 13 AppHost's {AspireApp.Resource13} running");
        return Resource(window, AspireApp.Resource13);
    }

    private void Run_with_Hot_Reload_applies_to_both_quiet_sessions_and_a_rude_edit_restarts_only_its_service()
    {
        MainWindow window = project.OpenHost();
        try
        {
            Choose(window);
            window.ApplySettings(window.Settings with { HotReload = true, RestartOnRudeEdit = true });
            Ui.Run(window, AppActions.RunProgram);
            WaitNativeServices(window);
            Ui.WaitFor(() => window.Debugger.Running.Count == 2, "both quiet native Hot Reload sessions");
            AspireAppRun host = Assert.Single(window.AspireRuntime.Apps);
            int hostPid = host.ProcessId!.Value;
            int apiPid = Service(window, Resource(window, "apiservice")).ProcessId!.Value;
            int webPid = Service(window, Resource(window, "webfrontend")).ProcessId!.Value;
            Assert.Empty(window.Debugger.Tabs);
            Assert.All(host.Services, service => Assert.Null(service.DebugTab));
            Assert.DoesNotContain(Processes.Descendants(hostPid).Select(Processes.Describe),
                command => command.Contains("dotnet watch", StringComparison.OrdinalIgnoreCase)
                    || command.Contains("dotnet-watch", StringComparison.OrdinalIgnoreCase));

            EditSource(window, project.ApiProgram, text => text.Replace("=> 1 + count", "=> 2 + count", StringComparison.Ordinal));
            EditSource(window, project.WebProgram, text => text.Replace("=> 1 + count", "=> 3 + count", StringComparison.Ordinal));
            Ui.Run(window, AppActions.ApplyHotReloadChanges);
            using HttpClient http = Client();
            Assert.Equal("2", Ui.Await(http.GetStringAsync(new Uri(HttpUrl(Resource(window, "apiservice")), "/passenger-edit")), "the API's changed method"));
            Assert.Equal("3", Ui.Await(http.GetStringAsync(new Uri(HttpUrl(Resource(window, "webfrontend")), "/passenger-edit")), "the frontend's changed method"));
            Assert.Equal(apiPid, Service(window, Resource(window, "apiservice")).ProcessId);
            Assert.Equal(webPid, Service(window, Resource(window, "webfrontend")).ProcessId);

            string targets = string.Join("; ", window.Debugger.Running.Select(run =>
            {
                HotReloadStateResponse state = Ui.Await(run.Session.HotReloadStateAsync(), $"the modules loaded by {run.Name}");
                return $"{run.Name}: [{string.Join(", ", state.Modules.Where(module => module.Editable).Select(module => $"{module.Name}, mvid={module.Mvid}, path={module.Path}"))}]";
            }));
            EditSource(window, project.ApiProgram, text => text.Replace("static int count", "static long count", StringComparison.Ordinal));
            Ui.Run(window, AppActions.ApplyHotReloadChanges);
            FindAction(window, "Show Aspire Resources");
            try
            {
                Ui.WaitFor(() => window.Aspire.ResourceSnapshots.FirstOrDefault(resource => resource.DisplayName == "apiservice") is { } api
                    && window.AspireRuntime.FindService(new(project.Host, api))?.ProcessId is int current && current != apiPid,
                    "only the rude-edited API to restart", TimeSpan.FromMinutes(3));
            }
            catch (TimeoutException error)
            {
                window.AspireRuntime.LastAppConsole?.Flush();
                window.BottomPanel.Build.Flush();
                HotReloadOutcome? outcome = window.Debugger.LastApplied;
                string problems = string.Join("; ", outcome?.Problems.Select(problem =>
                    $"{problem.Code}: project={problem.Project}, path={problem.Path}, position={problem.Position}, {problem.Message}") ?? []);
                string quiet = string.Join("; ", window.Debugger.Running.Select(run => $"{run.Name}: {run.Session.State}"));
                string owned = string.Join("; ", window.AspireRuntime.Apps.Select(app =>
                    $"AppHost pid={app.ProcessId}, running={app.Runner.IsRunning}: " + string.Join("; ", app.Services.Select(service =>
                        $"{service.ResourceName}, plan={service.Plan.Name}, pid={service.ProcessId}, running={service.ProcessId is int servicePid && Processes.IsRunning(servicePid)}"))));
                string resources = string.Join("; ", window.Aspire.ResourceSnapshots.Select(resource =>
                    $"{resource.Name}/{resource.DisplayName}: {resource.State}, commands=[{string.Join(", ", resource.Commands.Select(command => $"{command.Name}: enabled={command.Enabled}"))}]"));
                string build = window.BottomPanel.Build.Document.Snapshot.ToString();
                string hostOutput = window.AspireRuntime.LastAppConsole?.Document.Snapshot.ToString() ?? "No AppHost console";
                string diagnostic = $"Status: {window.Status}\nRestartOnRudeEdit: {window.Settings.RestartOnRudeEdit}\n"
                    + $"Outcome: {outcome?.Result}, {outcome?.Said}; restart=[{string.Join(", ", outcome?.Restart ?? [])}]\n"
                    + $"Problems: {problems}\nFiles: {string.Join("; ", outcome?.Files ?? [])}\nModules: {string.Join("; ", outcome?.Modules ?? [])}\n"
                    + $"Targets before rude edit: {targets}\n"
                    + $"Quiet: {quiet}\nOwned: {owned}\nResources: {resources}\n"
                    + $"Build:\n{build[^Math.Min(build.Length, 4096)..]}\nAppHost:\n{hostOutput[^Math.Min(hostOutput.Length, 8192)..]}";
                diagnostic = Passenger.App.Containers.ContainerSecrets.InValue(diagnostic);
                diagnostic = Regex.Replace(diagnostic, @"\b[0-9a-fA-F]{64}\b", Passenger.App.Containers.ContainerSecrets.Masked);
                diagnostic = Regex.Replace(diagnostic, @"(https?://[^\s?]+)\?[^\s]+", "$1?[redacted]", RegexOptions.IgnoreCase);
                throw new TimeoutException($"{error.Message}\n{diagnostic[..Math.Min(diagnostic.Length, 16384)]}", error);
            }
            Ui.WaitFor(() => !Processes.IsRunning(apiPid), "the old API to exit");
            Assert.Equal(hostPid, Assert.Single(window.AspireRuntime.Apps).ProcessId);
            Assert.Equal(webPid, Service(window, Resource(window, "webfrontend")).ProcessId);
            Assert.True(Processes.IsRunning(hostPid) && Processes.IsRunning(webPid));
            Assert.Empty(window.Debugger.Tabs);
            Assert.Equal(2, window.Debugger.Running.Count);
            Assert.Equal("2", Ui.Await(http.GetStringAsync(new Uri(HttpUrl(Resource(window, "apiservice")), "/passenger-edit")), "the restarted API's method"));
        }
        finally
        {
            window.Close();
        }
    }

    private void Rerun_keeps_unchanged_processes_and_restarts_only_the_edited_project(MainWindow window)
    {
        int hostPid = Assert.Single(window.AspireRuntime.Apps).ProcessId!.Value;
        int apiPid = Service(window, Resource(window, "apiservice")).ProcessId!.Value;
        int webPid = Service(window, Resource(window, "webfrontend")).ProcessId!.Value;
        Ui.Run(window, AppActions.Rerun);
        Assert.Equal(hostPid, Assert.Single(window.AspireRuntime.Apps).ProcessId);
        Assert.Equal(apiPid, Service(window, Resource(window, "apiservice")).ProcessId);
        Assert.Equal(webPid, Service(window, Resource(window, "webfrontend")).ProcessId);

        // Written on disk, as another tool would: Rerun reads what changed since the build each service runs began.
        File.WriteAllText(project.ApiProgram, File.ReadAllText(project.ApiProgram).Replace("=> 1 + count", "=> 4 + count", StringComparison.Ordinal));
        Ui.Run(window, AppActions.Rerun);
        Ui.WaitFor(() => window.Aspire.ResourceSnapshots.FirstOrDefault(resource => resource.DisplayName == "apiservice") is { } api
            && window.AspireRuntime.FindService(new(project.Host, api))?.ProcessId is int current && current != apiPid,
            "Rerun to replace the changed API", TimeSpan.FromMinutes(3));
        Ui.WaitFor(() => !Processes.IsRunning(apiPid), "Rerun to end the old API");
        Assert.Equal(hostPid, Assert.Single(window.AspireRuntime.Apps).ProcessId);
        Assert.Equal(webPid, Service(window, Resource(window, "webfrontend")).ProcessId);
        using HttpClient http = Client();
        Assert.Equal("4", Ui.Await(http.GetStringAsync(new Uri(HttpUrl(Resource(window, "apiservice")), "/passenger-edit")), "the rebuilt API's method"));

        File.AppendAllText(Path.Combine(Path.GetDirectoryName(project.Host)!, "AppHost.cs"), "\n// Rerun runs a changed AppHost again.\n");
        Ui.Run(window, AppActions.Rerun);
        Ui.WaitFor(() => window.AspireRuntime.Apps is [{ ProcessId: int again }] && again != hostPid
            && window.Aspire.ResourceSnapshots.Any(resource => resource.DisplayName == "apiservice" && resource.State == AspireStates.Running),
            "Rerun to run the changed AppHost again", TimeSpan.FromMinutes(3));
        Assert.False(Processes.IsRunning(hostPid), "The AppHost that ran before Rerun still runs");
        int[] owned = OwnedPids(window);
        window.Perform(AppActions.Stop);
        Ui.WaitFor(() => window.AspireRuntime.Apps.Count == 0 && owned.All(pid => !Processes.IsRunning(pid)), "Stop to end the AppHost and every service");
    }

    private void Copied_service_choices_and_a_linked_configuration_survive_reopening_and_single_file_discovery_and_the_linked_pair_stops_together()
    {
        string settings = TestFolders.Create("aspire-configurations-");
        string single = PathNames.Canonical(project.PathOf("OtherDiscovered.cs"));
        MainWindow window = Keeping(settings);
        try
        {
            Choose(window);
            RunConfiguration generated = window.Configuration!;
            FindAction(window, "Edit Configurations…");
            RunConfigurationsDialog dialog = Assert.IsType<RunConfigurationsDialog>(window.RunConfigurationsDialog);
            Ui.WaitFor(() => ServiceChoice(dialog, "apiservice") is not null && ServiceChoice(dialog, "webfrontend") is not null,
                "both official project resources on the initially selected AppHost");
            Assert.True(ServiceChoice(dialog, "apiservice")!.IsEnabled);
            Assert.True(ServiceChoice(dialog, "webfrontend")!.IsEnabled);
            Assert.Equal(0, ServiceChoice(dialog, "apiservice")!.SelectedIndex);
            Assert.Equal(0, ServiceChoice(dialog, "webfrontend")!.SelectedIndex);
            Ui.Click(dialog.CopyButton);
            Ui.Click(dialog.NameBox);
            Ui.Press(dialog, Ui.Command("A"));
            dialog.KeyTextInput("API debug, frontend run");
            Ui.Settle();
            ComboBox api = ServiceChoice(dialog, "apiservice")!;
            Assert.True(api.IsEnabled);
            Ui.Click(api);
            Ui.Press(dialog, "DOWN");
            Ui.Press(dialog, "ENTER");
            ComboBox web = ServiceChoice(dialog, "webfrontend")!;
            Ui.Click(web);
            Ui.Press(dialog, "END");
            Ui.Press(dialog, "ENTER");
            Ui.Click(web);
            Ui.Press(dialog, "HOME");
            Ui.Press(dialog, "ENTER");
            Ui.Click(dialog.OkButton);
            RunConfiguration saved = Assert.Single(window.Configurations, configuration => configuration.Name == "API debug, frontend run");
            Assert.Equal(ServiceStart.Debug, saved.ServiceActions["apiservice"]);
            Assert.Equal(ServiceStart.Run, saved.ServiceActions["webfrontend"]);
            Assert.True(PathNames.Same(project.ApiProject, saved.ServiceProjects["apiservice"]));
            Assert.True(PathNames.Same(Path.Combine(Path.GetDirectoryName(project.WebProgram)!, $"{AspireApp.Name}.Web.csproj"), saved.ServiceProjects["webfrontend"]));
            // A configuration of the folder's own running both starters, and a single-file AppHost not to replace it.
            RunConfiguration linked = generated with { Name = "Both starters", Generated = false, LinkedAppHosts = [project.CompanionHost] };
            window.SetConfigurations([.. window.Configurations.Where(configuration => !configuration.Generated), linked], linked.Name);
            File.WriteAllText(single, $"// discovered independently of the project host\n  #:sdk Aspire.AppHost.Sdk@{AspireApp.TemplatesVersion}\nvar builder = DistributedApplication.CreateBuilder(args);\nbuilder.Build().Run();\n");
            window.Close();
            Ui.Settle();

            window = Keeping(settings);
            Ui.WaitFor(() => window.Configurations.Any(configuration => PathNames.Same(configuration.Project, single)), "asynchronous single-file AppHost discovery");
            Assert.Equal(linked.Name, window.Configuration?.Name);
            RunConfiguration restored = Assert.Single(window.Configurations, configuration => configuration.Name == saved.Name);
            Assert.Equal(saved.ServiceActions, restored.ServiceActions);
            Assert.Equal(saved.ServiceProjects, restored.ServiceProjects);
            Assert.True(window.SelectConfiguration(saved.Name));
            FindAction(window, "Edit Configurations…");
            dialog = Assert.IsType<RunConfigurationsDialog>(window.RunConfigurationsDialog);
            Ui.WaitFor(() => ServiceChoice(dialog, "apiservice")?.SelectedIndex == 1
                && ServiceChoice(dialog, "webfrontend")?.SelectedIndex == 0, "the persisted per-resource choices");
            Ui.Press(dialog, "ESCAPE");

            RunConfiguration discovered = window.Configurations.Single(configuration => PathNames.Same(configuration.Project, single));
            Assert.Contains("requires apphost.cs", window.WhyNotHere(discovered)?.English, StringComparison.Ordinal);
            Assert.True(window.SelectConfiguration(discovered.Name));
            Assert.Contains("requires apphost.cs", Ui.Await(window.RunAsync(), "the noncanonical single-file refusal")?.English, StringComparison.Ordinal);
            Assert.Empty(window.AspireRuntime.Apps);
            Assert.True(window.SelectConfiguration(linked.Name));
            Assert.Equal([PathNames.Canonical(project.CompanionHost)], window.Configuration!.LinkedAppHosts);
            Assert.Equal("http", window.Configurations.First(configuration => configuration.Aspire
                && PathNames.Same(configuration.Project, project.CompanionHost)).LaunchProfile);
            Ui.Launched(window, window.RunAsync(), "both linked official starters", TimeSpan.FromMinutes(4));
            Ui.WaitFor(() => window.AspireRuntime.Apps.Count == 2 && window.AspireRuntime.Apps.All(app => app.Services.Count >= 2), "both apps' DCP-owned services");
            Assert.Equal(2, window.AspireWindow.AppSelector.Items.Count);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "Both starters (2 apps running)");
            int[] owned = OwnedPids(window);
            Assert.True(owned.Length >= 6, "Two AppHosts and four services must have real PIDs");
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => window.AspireRuntime.Apps.Count == 0 && owned.All(pid => !Processes.IsRunning(pid)), "the linked group Stop to end every owned process");
        }
        finally
        {
            window.Close();
            if (File.Exists(single))
            {
                File.Delete(single);
            }
            TestFolders.Delete(settings);
        }
    }

    private void The_AppHost_gutter_runs_or_debugs_only_the_requested_project_and_refuses_a_declaration_whose_source_changed()
    {
        MainWindow window = project.OpenHost();
        try
        {
            Choose(window);
            window.ApplySettings(window.Settings with { HotReload = false });
            using HttpClient http = Client();
            foreach (bool debugging in new[] { false, true })
            {
                OpenGutter(window, "apiservice");
                Ui.Choose(Assert.IsType<MenuFlyout>(window.RunMarkMenu), debugging ? "Debug 'apiservice'" : "Run 'apiservice'");
                WaitNativeServices(window);
                AspireResourceRun api = Service(window, Resource(window, "apiservice"));
                AspireResourceRun web = Service(window, Resource(window, "webfrontend"));
                Assert.Equal(debugging, api.DebugTab?.IsLive == true);
                Assert.Null(web.DebugTab);
                Assert.Equal(debugging ? 1 : 0, window.Debugger.Tabs.Count);
                Assert.Equal("5", Ui.Await(http.GetStringAsync(new Uri(HttpUrl(Resource(window, "webfrontend")), "/passenger-test")),
                    "the gutter-started application"));
                int[] owned = OwnedPids(window);
                window.Perform(AppActions.Stop);
                Ui.WaitFor(() => window.AspireRuntime.Apps.Count == 0 && owned.All(pid => !Processes.IsRunning(pid)) && Leftovers().Count == 0,
                    "Stop to end the gutter-started AppHost and every program it ran");
            }

            OpenGutter(window, "apiservice");
            string path = window.EditorArea.Active!.Path;
            string source = File.ReadAllText(path);
            File.WriteAllText(path, source + "\n// Changed while the run menu was open.\n");
            Ui.WaitFor(() => window.EditorArea.CodeEditor.Document.Snapshot.ToString() != source,
                "the editor to observe the changed AppHost source");
            Ui.Choose(Assert.IsType<MenuFlyout>(window.RunMarkMenu), "Run 'apiservice'");
            Assert.Empty(window.AspireRuntime.Apps);
            Assert.False(window.IsRunning);
        }
        finally
        {
            window.Close();
        }
    }

    private void Gutter_startup_profile_uses_its_AppHost_not_the_toolbar_and_records_the_first_hot_turn()
    {
        string source = File.ReadAllText(project.ApiProgram);
        Assert.Contains("var builder = WebApplication.CreateBuilder(args);", source, StringComparison.Ordinal);
        // Written on disk, as an editor elsewhere would, and put back before the next test, the shared server kept.
        File.WriteAllText(project.ApiProgram, source.Replace("var builder = WebApplication.CreateBuilder(args);",
            "PassengerEarly.Hot();\nvar builder = WebApplication.CreateBuilder(args);", StringComparison.Ordinal) + """

            static class PassengerEarly
            {
                [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
                public static void Hot()
                {
                    double total = 0;
                    for (int i = 1; i < 100_000_000; i++)
                    {
                        total += Math.Sqrt(i);
                    }
                    Console.WriteLine($"Passenger first turn {total}");
                }
            }
            """);
        MainWindow window = project.OpenHost();
        try
        {
            Choose(window);
            RunConfiguration companion = window.Configurations.First(configuration => PathNames.Same(configuration.Project, project.CompanionHost)
                && configuration.LaunchProfile == "http");
            Assert.True(window.SelectConfiguration(companion.Name));
            OpenGutter(window, "apiservice");
            Ui.Choose(Assert.IsType<MenuFlyout>(window.RunMarkMenu), "Profile 'apiservice'");
            WaitNativeServices(window);
            AspireAppRun app = Assert.Single(window.AspireRuntime.Apps);
            Assert.True(PathNames.Same(project.Host, app.Configuration.Project));
            Assert.Equal(companion.Name, window.Configuration!.Name);
            int apiPid = Service(window, Resource(window, "apiservice")).ProcessId!.Value;
            int webPid = Service(window, Resource(window, "webfrontend")).ProcessId!.Value;
            Ui.WaitFor(() => window.Profiling?.ProcessId == apiPid, "the requested API's startup recording");
            Ui.WaitFor(() => Service(window, Resource(window, "apiservice")).Console.Document.Snapshot.ToString().Contains("Passenger first turn", StringComparison.Ordinal),
                "the profiled API to complete its first hot turn");
            Passenger.App.Profiling.SnapshotRead read = Ui.Await(window.SnapshotAsync(), "the startup profile snapshot", TimeSpan.FromMinutes(2));
            Assert.NotNull(read.Snapshot);
            Assert.Contains(read.Snapshot.HotSpots, spot => spot.Name.StartsWith("PassengerEarly.Hot", StringComparison.Ordinal));
            Assert.True(Processes.IsRunning(apiPid) && Processes.IsRunning(webPid));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>One run of the starter, read as a person reads it: the window's tabs in a small window, a service's health and
    /// address, the merged console and Find in it, a request's structured log and its trace across both services, a span
    /// chosen kept through the next batch, the API's command and the prompts it asks, and Restart of the API alone.</summary>
    private void The_official_starter_runs_through_the_window_with_its_console_telemetry_commands_and_resource_restart(MainWindow window)
    {
        try
        {
            window.Width = MainWindow.SmallestWidth;
            window.Height = 650;
            Ui.Settle();
            Avalonia.Controls.Primitives.ToggleButton lastTab = window.AspireWindow.GetVisualDescendants()
                .OfType<Avalonia.Controls.Primitives.ToggleButton>().Single(button => Equals(button.Content, "AppHost Log"));
            Point? tabBottom = lastTab.TranslatePoint(new Point(0, lastTab.Bounds.Height), window.AspireWindow);
            Assert.True(lastTab.Bounds.Height > 0 && tabBottom is { } bottom && bottom.Y <= window.AspireWindow.Bounds.Height,
                "The window's tabs must remain reachable in a narrow, short tool window");
            window.Width = 1200;
            window.Height = 800;
            Ui.Settle();
            using HttpClient http = Client();
            AspireResource api = Resource(window, "apiservice");
            AspireResource web = Resource(window, "webfrontend");
            int oldPid = Service(window, api).ProcessId!.Value;
            int webPid = Service(window, web).ProcessId!.Value;
            Assert.True(Processes.IsRunning(oldPid) && Processes.IsRunning(webPid), "The API and frontend must be real Passenger-owned processes");

            FindAction(window, "Show Aspire Resources");
            Ui.WaitFor(() => Resource(window, "apiservice").HealthStatus == "Healthy", "the API's native health update");
            Control apiNode = AspireStandInTests.Row(window, "apiservice");
            Assert.Contains(apiNode.GetVisualDescendants().OfType<TextBlock>(), text => text.Text == "Healthy");
            Uri endpoint = HttpUrl(Resource(window, "apiservice"));
            Button portLink = apiNode.GetVisualDescendants().OfType<Button>().First(button => Equals(ToolTip.GetTip(button), endpoint.AbsoluteUri)
                || Equals(ToolTip.GetTip(button), endpoint.AbsoluteUri.TrimEnd('/')));
            Ui.Click(portLink);
            Assert.Contains(window.Browsed, browsed => browsed == endpoint);

            FindAction(window, "Show Aspire Log");
            Uri request = new(HttpUrl(web), "/passenger-test");
            Assert.Equal("5", Ui.Await(http.GetStringAsync(request), "the frontend's cross-service HTTP response"));
            Ui.WaitFor(() => window.AspireWindow.Console.Document.Snapshot.ToString().Contains("[apiservice]", StringComparison.Ordinal)
                && window.AspireWindow.Console.Document.Snapshot.ToString().Contains("[webfrontend]", StringComparison.Ordinal), "both service prefixes in the merged console");
            Ui.WaitFor(() => window.AspireWindow.Console.Document.Snapshot.ToString().Contains("Passenger request", StringComparison.Ordinal), "the API's live console output");
            FindAction(window, "Find in Aspire Logs");
            window.KeyTextInput("Passenger request");
            Ui.WaitFor(() => window.AspireWindow.Find.IsEffectivelyVisible && window.AspireWindow.Find.CountText.Contains("/", StringComparison.Ordinal)
                && !window.AspireWindow.Find.CountText.StartsWith("0", StringComparison.Ordinal),
                "real Find to select a merged console match");
            Ui.Press(window, "ESCAPE");
            Assert.True(window.IsRunning);

            Roomy(window);
            FindAction(window, "Show Aspire Structured logs");
            RefreshUntil(window, () => window.AspireWindow.Telemetry.Logs
                .Any(log => log.Data.GetRawText().Contains("Passenger request", StringComparison.Ordinal)), "the API's structured request log");
            AspireStructuredLog log = window.AspireWindow.Telemetry.Logs
                .First(item => item.Data.GetRawText().Contains("Passenger request", StringComparison.Ordinal));
            ClickListItem(window, window.AspireWindow.StructuredLogs, log);
            Assert.False(string.IsNullOrWhiteSpace(log.TraceId), "The structured log must retain its trace correlation");
            Assert.False(string.IsNullOrWhiteSpace(log.SpanId), "The structured log must retain its span correlation");
            string[] details = [.. window.AspireWindow.Telemetry.LogDetails.GetVisualDescendants().OfType<TextBlock>()
                .Where(words => words.IsEffectivelyVisible).Select(words => words.Text ?? string.Empty)];
            Assert.True(details.Contains("RequestValue") && details.Contains("42"), $"The chosen log's details show no RequestValue of 42: {string.Join(" | ", details)}");
            FindAction(window, "Show Aspire Traces");
            RefreshUntil(window, () => window.AspireWindow.Telemetry.Traces.Any(trace =>
                trace.TraceId == log.TraceId && trace.Spans.Select(span => span.Source).Distinct().Count() >= 2), "the API and frontend spans in one trace");
            AspireTrace trace = window.AspireWindow.Telemetry.Traces.First(trace => trace.TraceId == log.TraceId);
            ClickListItem(window, window.AspireWindow.TraceList, trace);
            Assert.True(window.AspireWindow.SpanList.Items.Count >= 2, "The native trace hierarchy must show cross-service spans");

            Passenger.App.Telemetry.TelemetryView.SpanRow child = window.AspireWindow.Telemetry.Spans.First(row => row.Depth > 0);
            ClickListItem(window, window.AspireWindow.SpanList, child);
            string[] before = window.AspireWindow.Telemetry.Traces.Select(item => item.TraceId).ToArray();
            Assert.Equal("5", Ui.Await(http.GetStringAsync(request), "the next cross-service trace"));
            Ui.WaitFor(() => window.AspireWindow.Telemetry.Traces.Any(item => !before.Contains(item.TraceId)),
                "the next native telemetry batch");
            Assert.Equal(trace.TraceId, window.AspireWindow.Telemetry.SelectedTrace?.TraceId);
            Assert.Equal(child.Span.SpanId, window.AspireWindow.Telemetry.SelectedSpan?.Span.SpanId);

            File.Delete(project.InteractionAnswer);
            ChooseResource(window, "apiservice");
            Ui.WaitFor(() => window.Aspire.SelectedResource?.Commands.Any(command => command.DisplayName == "Passenger interaction") == true,
                "the real AppHost's advertised command");
            RunCommand(window, "Passenger interaction");
            AspireInteractionDialog confirmation = Prompt(window, "Restart API?");
            Ui.Click(confirmation.Secondary);
            AspireInteractionDialog form = Prompt(window, "API settings");
            TextBox input = Assert.IsType<TextBox>(form.InputControls["value"]);
            Ui.Click(input);
            Ui.Press(form, Ui.Command("A"));
            form.KeyTextInput("typed while connected");
            Ui.Click(form.Primary);
            Ui.WaitFor(() => form.Problem.Text?.Contains("Choose another value", StringComparison.Ordinal) == true,
                "the AppHost's validation update");
            input = Assert.IsType<TextBox>(form.InputControls["value"]);
            Assert.Equal("typed while connected", input.Text);
            Ui.Click(input);
            Ui.Press(form, Ui.Command("A"));
            form.KeyTextInput("latest value");
            Ui.Click(form.Primary);
            Ui.WaitFor(() => File.Exists(project.InteractionAnswer), "the real AppHost's submitted value");
            Assert.Equal("latest value", File.ReadAllText(project.InteractionAnswer));
            // The form alone: the AppHost may say other things meanwhile, as that the development certificate is not trusted.
            Ui.WaitFor(() => !window.OwnedWindows.OfType<AspireInteractionDialog>().Contains(form), "the completed form to close");
            Ui.WaitFor(() => AppHostSaid(window).Contains("passenger-interaction: Succeeded", StringComparison.Ordinal),
                "the command's result in the AppHost's console");

            AspireResourceCommand restart = Assert.Single(Resource(window, "apiservice").Commands, command => command.Name is "restart" or "resource-restart");
            ChooseResource(window, "apiservice");
            Ui.WaitFor(() => window.Aspire.SelectedResource?.Commands.Any(command => command.Name == restart.Name && command.Enabled) == true,
                $"the API's {restart.DisplayName} command");
            RunCommand(window, restart.DisplayName);
            RefreshUntil(window, () => window.Aspire.ResourceSnapshots.Any(resource => resource.DisplayName == "apiservice"
                && window.AspireRuntime.FindService(new(project.Host, resource))?.ProcessId is int pid && pid != oldPid), "the restarted API's new PID");
            Ui.WaitFor(() => !Processes.IsRunning(oldPid), "the old API process to exit");
            Assert.True(Processes.IsRunning(webPid), "Restarting the API must not stop the frontend");
            Assert.Equal("5", Ui.Await(http.GetStringAsync(new Uri(HttpUrl(Resource(window, "webfrontend")), "/passenger-test")), "HTTP after restart"));
        }
        catch (TimeoutException error)
        {
            throw new TimeoutException($"{error.Message}\n{TelemetryDiagnostics(window)}", error);
        }
    }

    /// <summary>The starter whose profile names no address for its dashboard is handed one at port 0, which its orchestrator
    /// places itself: the dashboard's resource says where, and a request's structured log is read there.</summary>
    private void A_starter_whose_profile_names_no_dashboard_address_has_its_logs_read_where_its_orchestrator_placed_the_dashboard()
    {
        string settings = $"First/{AspireApp.Name}.AppHost/Properties/launchSettings.json";
        JsonObject launch = JsonNode.Parse(File.ReadAllText(project.PathOf(settings)))!.AsObject();
        Assert.True(launch["profiles"]!["http"]!.AsObject().Remove("applicationUrl"), "The starter's http profile names no applicationUrl to take away");
        project.Rewrite(settings, launch.ToJsonString());
        MainWindow window = OpenRunning();
        try
        {
            AspireAppRun app = Assert.Single(window.AspireRuntime.Apps);
            Ui.WaitFor(() => app.Telemetry is not null, () => $"the dashboard's resource to say where its orchestrator placed it ({DashboardUrls(window)})");
            Uri placed = app.Telemetry!.Endpoint;
            Assert.True(placed.IsLoopback && placed.Port > 0 && DashboardUrls(window).Contains($":{placed.Port}", StringComparison.Ordinal),
                $"The dashboard is read at {placed}, where its resource says {DashboardUrls(window)}");

            using HttpClient http = Client();
            Assert.Equal("5", Ui.Await(http.GetStringAsync(new Uri(HttpUrl(Resource(window, "webfrontend")), "/passenger-test")), "the frontend's cross-service HTTP response"));
            Roomy(window);
            FindAction(window, "Show Aspire Structured logs");
            RefreshUntil(window, () => window.AspireWindow.Telemetry.Logs.Any(log => log.Data.GetRawText().Contains("Passenger request", StringComparison.Ordinal)),
                "the API's structured request log, read where the dashboard was placed");
            int[] owned = OwnedPids(window);
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => window.AspireRuntime.Apps.Count == 0 && owned.All(pid => !Processes.IsRunning(pid)), "Stop to end the AppHost and every service");
        }
        catch (TimeoutException error)
        {
            throw new TimeoutException($"{error.Message}\n{TelemetryDiagnostics(window)}", error);
        }
        finally
        {
            window.Close();
        }

        static string DashboardUrls(MainWindow window) => string.Join(", ", window.Aspire.ResourceSnapshots
            .Where(resource => resource.DisplayName == DashboardAddress.Resource)
            .SelectMany(resource => JsonMembers.Items(resource.Data, "urls"))
            .Select(url => $"{JsonMembers.Text(url, "name")} {Redacted(JsonMembers.Text(url, "url") ?? "none")}"));
    }

    private static void A_discovered_single_file_AppHost_runs_through_the_window_with_its_profiles_number_value_and_one_beside_a_project_is_refused_before_starting_a_process()
    {
        string folder = PathNames.Canonical(TestFolders.Create("aspire-single-"));
        try
        {
            AspireApp.UseFeed(folder);
            Directory.CreateDirectory(Path.Combine(folder, "Loose"));
            string loose = PathNames.Canonical(Path.Combine(folder, "Loose", "apphost.cs"));
            File.WriteAllText(loose, $"#:sdk Aspire.AppHost.Sdk@{AspireApp.TemplatesVersion}\nvar builder = DistributedApplication.CreateBuilder(args);\nbuilder.Build().Run();\n");
            File.WriteAllText(Path.Combine(folder, "Loose", "Sibling.csproj"), TestProjects.Library());
            string file = PathNames.Canonical(Path.Combine(folder, "apphost.cs"));
            File.WriteAllText(file, $"#:sdk Aspire.AppHost.Sdk@{AspireApp.TemplatesVersion}\nusing Aspire.Hosting;\nusing Microsoft.Extensions.Hosting;\nSystem.Console.WriteLine(\"passenger-profile-port: \" + System.Environment.GetEnvironmentVariable(\"PASSENGER_PROFILE_PORT\"));\nvar builder = DistributedApplication.CreateBuilder(args);\nbuilder.Build().Run();\n");
            File.WriteAllText(Path.Combine(folder, "apphost.run.json"), JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["$schema"] = "https://json.schemastore.org/launchsettings.json",
                ["profiles"] = new Dictionary<string, object>
                {
                    ["unused"] = new
                    {
                        commandName = "Project",
                        environmentVariables = new Dictionary<string, string>
                        {
                            [AspireVariables.ResourceServiceEndpoint] = "not-an-endpoint",
                        },
                    },
                    ["selected-http"] = new
                    {
                        commandName = "Project",
                        dotnetRunMessages = true,
                        launchBrowser = false,
                        applicationUrl = $"http://localhost:{AspireApp.FreePort()}",
                        environmentVariables = new Dictionary<string, object>
                        {
                            // A number, which dotnet run passes as its JSON.
                            ["PASSENGER_PROFILE_PORT"] = 5000,
                            [AspNetCoreVariables.AspNetCoreEnvironment] = "Development",
                            [AspNetCoreVariables.DotnetEnvironment] = "Development",
                            [AspireVariables.DashboardOtlpEndpoint] = $"http://localhost:{AspireApp.FreePort()}",
                            [AspireVariables.ResourceServiceEndpoint] = $"http://localhost:{AspireApp.FreePort()}",
                            [AspireVariables.DashboardResourceServiceKey] = "passenger-single-file-profile-key",
                            [AspireVariables.AllowUnsecuredTransport] = "true",
                            ["ASPIRE_VERSION_CHECK_DISABLED"] = "true",
                            ["ASPIRE_DASHBOARD_DATA_DIRECTORY"] = Path.Combine(folder, "single-file-dashboard"),
                            ["HOME"] = AspireCli.Home,
                        },
                    },
                },
            }));
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            try
            {
                Ui.WaitFor(() => window.Configurations.Any(configuration => PathNames.Same(configuration.Project, loose))
                    && window.Configurations.Any(configuration => PathNames.Same(configuration.Project, file)), "both single-file AppHosts' configurations");

                Assert.True(window.SelectConfiguration(window.Configurations.Single(configuration => PathNames.Same(configuration.Project, loose)).Name));
                string? beside = Ui.Await(window.RunAsync(), "the pinned CLI's sibling-project refusal")?.English;
                Assert.Contains(AspireWords.SingleFileHasSibling(AspireVersions.Supported).English, beside, StringComparison.Ordinal);
                Assert.Empty(window.AspireRuntime.Apps);
                Assert.False(window.IsRunning);

                RunConfiguration generated = window.Configurations.Single(configuration => PathNames.Same(configuration.Project, file));
                RunConfiguration configured = generated with
                {
                    Name = "Single-file Aspire",
                    LaunchProfile = "selected-http",
                    Generated = false,
                    Environment = new Dictionary<string, string>
                    {
                        [AspireVariables.ResourceServiceEndpoint] = $"http://localhost:{AspireApp.FreePort()}",
                        [AspireVariables.AllowUnsecuredTransport] = "true",
                        ["ASPIRE_VERSION_CHECK_DISABLED"] = "true",
                    },
                };
                window.SetConfigurations([configured], configured.Name);
                window.ApplySettings(window.Settings with { HotReload = false });
                string? refused = Ui.Await(window.RunAsync(), "the actual single-file Aspire AppHost", TimeSpan.FromMinutes(3))?.English;
                if (refused is not null)
                {
                    Assert.Fail($"The single-file AppHost did not launch: {refused}{Ui.BuildErrors(window)}\nAppHost output:\n{Redacted(AppHostSaid(window))}");
                }
                window.BottomPanel.Build.Flush();
                string built = window.BottomPanel.Build.Document.Snapshot.ToString();
                Assert.True(built.Contains($"build {file}", StringComparison.Ordinal) && built.Contains("--output", StringComparison.Ordinal),
                    $"The single-file AppHost was not built in the Build window:\n{built}");
                Ui.WaitFor(() => AppHostSaid(window).Contains("passenger-profile-port: 5000", StringComparison.Ordinal),
                    () => $"the single-file AppHost given its profile's number value, which it said as:\n{Redacted(AppHostSaid(window))}");
                FindAction(window, "Show Aspire Resources");
                Ui.WaitFor(() => window.Aspire.ResourceSnapshots.Any(resource => resource.DisplayName == "aspire-dashboard" && resource.State == AspireStates.Running), "the single-file AppHost's native resource stream");
                AspireAppRun app = Assert.Single(window.AspireRuntime.Apps);
                int[] owned = OwnedPids(window);
                Assert.True(app.ProcessId is > 0 && owned.Length > 0);
                window.Perform(AppActions.Stop);
                Ui.WaitFor(() => window.AspireRuntime.Apps.Count == 0 && owned.All(pid => !Processes.IsRunning(pid)), "stopping the single-file AppHost and its CLI");
            }
            finally
            {
                window.Close();
            }
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }

    /// <summary>A TypeScript AppHost as Aspire 17's template makes one (its packages the tests' own, linked), run in the window
    /// by the run's aspire CLI, which generates its SDK, installs and runs it: the Aspire window says what its code help gives,
    /// a name no resource has is warned of by the SDK, a secret parameter with no value is asked for while what takes it waits,
    /// and Stop ends all it ran; the parameter's fix sets it where the CLI keeps its secrets (the CLI's home, never ~/.aspire)
    /// and the next run starts what takes it without asking. Skipped without Node.js and npm, which the CLI runs it with.</summary>
    private void A_TypeScript_AppHost_runs_through_the_aspire_CLI_in_the_window_the_SDK_the_CLI_generates_reads_its_names_and_a_secret_its_fix_sets_is_the_next_runs()
    {
        Assert.SkipWhen(Programs.Node() is not { } node || Passenger.App.Web.Npm.Cli(node) is null,
            "Runs a TypeScript AppHost, which the aspire CLI installs with npm and starts with Node.js: install Node.js with npm");
        string folder = PathNames.Canonical(TestFolders.Create("aspire-ts-"));
        string packages = PathNames.Canonical(Path.Combine(AppContext.BaseDirectory, "node-packages", "node_modules"));
        string Linked(string package) => JsonSerializer.Serialize("file:" + Path.Combine(packages, package).Replace('\\', '/'));
        string appHost = Path.Combine(folder, "apphost.mts");
        TestFolders.WriteAll(folder, [
            ("apphost.mts", """
                import { createBuilder, type ResourceNotificationService } from './.aspire/modules/aspire.mjs';

                const builder = await createBuilder();
                await builder.addExecutable("clock", "sleep", ".", ["600"]);
                const token = await builder.addParameter("token", { secret: true });
                await builder.addExecutable("ticker", "sleep", ".", ["600"]).withEnvironment("TICKER_TOKEN", token);
                await builder.build().run();

                export async function waitForClock(notes: ResourceNotificationService) {
                    await notes.waitForResourceHealthy("clok");
                }
                """),
            ("aspire.config.json", JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["appHost"] = new { path = "apphost.mts", language = "typescript/nodejs" },
                ["sdk"] = new { version = AspireApp.TemplatesVersion },
                ["profiles"] = new Dictionary<string, object>
                {
                    ["http"] = new
                    {
                        applicationUrl = $"http://localhost:{AspireApp.FreePort()}",
                        environmentVariables = new Dictionary<string, string>
                        {
                            [AspireVariables.DashboardOtlpEndpoint] = $"http://localhost:{AspireApp.FreePort()}",
                            [AspireVariables.ResourceServiceEndpoint] = $"http://localhost:{AspireApp.FreePort()}",
                            [AspireVariables.AllowUnsecuredTransport] = "true",
                        },
                    },
                },
                ["packages"] = new Dictionary<string, string>(),
            })),
            ("package.json", $$"""
                { "name": "clock-host", "private": true, "type": "module",
                  "dependencies": { "vscode-jsonrpc": {{Linked("vscode-jsonrpc")}} },
                  "devDependencies": { "@types/node": {{Linked("@types/node")}}, "tsx": {{Linked("tsx")}}, "typescript": {{Linked("typescript5")}} } }
                """),
            ("tsconfig.apphost.json", """
                { "compilerOptions": { "target": "ES2022", "module": "NodeNext", "moduleResolution": "NodeNext", "esModuleInterop": true, "strict": true,
                    "skipLibCheck": true, "outDir": "./dist/apphost", "rootDir": "." },
                  "include": ["apphost.mts", ".aspire/modules/aspire.mts", ".aspire/modules/base.mts", ".aspire/modules/transport.mts"], "exclude": ["node_modules"] }
                """)]);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        int[] owned = [];
        string? secrets = null;
        try
        {
            Ui.Await(window.Session.AspireFiles.Read, "the folder's first read for its AppHosts");
            Ui.WaitFor(() => window.Configurations.Any(configuration => configuration.Aspire && PathNames.Same(configuration.Project, appHost)),
                "the TypeScript AppHost's Aspire configuration, which its aspire.config.json names");
            Assert.True(window.SelectConfiguration(window.Configurations.First(configuration => PathNames.Same(configuration.Project, appHost)).Name));
            Assert.Null(window.OpenFile(appHost));
            window.ApplySettings(window.Settings with { HotReload = false });
            string? refused = Ui.Await(window.RunAsync(), "the TypeScript AppHost through the aspire CLI", TimeSpan.FromMinutes(5))?.English;
            if (refused is not null)
            {
                Assert.Fail($"The TypeScript AppHost did not launch: {refused}\nThe CLI's output:\n{Redacted(AppHostSaid(window))}");
            }
            FindAction(window, "Show Aspire Resources");
            Ui.WaitFor(() => window.Aspire.ResourceSnapshots.Any(resource => resource.DisplayName == "clock" && resource.State == AspireStates.Running),
                () => $"the TypeScript AppHost's executable running in the Aspire window, as the CLI said:\n{Redacted(AppHostSaid(window))}", TimeSpan.FromMinutes(5));
            string helpNote = AspireWords.CodeHelpOfLanguage(string.Empty, "TypeScript").English;
            Ui.WaitFor(() => window.Aspire.Status.English.EndsWith(helpNote, StringComparison.Ordinal),
                () => $"the Aspire window to say what Aspire's code help gives a TypeScript AppHost beside its resources, not \"{window.Aspire.Status.English}\"");
            Assert.True(File.Exists(Path.Combine(folder, ".aspire", "modules", "aspire.mts")), "The aspire CLI generated no SDK beside the TypeScript AppHost");
            Ui.WaitFor(() => window.EditorArea.Documents.First(document => PathNames.Same(document.Path, appHost)).Markers
                    .Any(marker => marker.Message == "No resource of the AppHost is named 'clok'. Did you mean 'clock'?"),
                () => "the name no resource has warned of, as read by the SDK the aspire CLI generated, not only: "
                    + string.Join(" | ", window.EditorArea.Documents.First(document => PathNames.Same(document.Path, appHost)).Markers.Select(marker => marker.Message)));
            Ui.WaitFor(() => window.Aspire.ResourceSnapshots.Any(resource => resource.DisplayName == "token" && resource.State == AspireStates.ValueMissing),
                () => $"the AppHost to ask for the secret it has no value of, not {string.Join(", ", window.Aspire.ResourceSnapshots.Select(r => $"{r.DisplayName} {r.State}"))}");
            Assert.DoesNotContain(window.Aspire.ResourceSnapshots, resource => resource.DisplayName == "ticker" && resource.State == AspireStates.Running);
            owned = OwnedPids(window);
            Assert.NotEmpty(owned);
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => window.AspireRuntime.Apps.Count == 0 && owned.All(pid => !Processes.IsRunning(pid)), "Stop to end the aspire CLI and the TypeScript AppHost it ran");

            // The secret set where this run's CLI keeps the AppHost's secrets, in its own home.
            Environment.SetEnvironmentVariable(AspireSecrets.Variable, Path.Combine(AspireCli.Home, ".aspire", "secrets"));
            secrets = Path.Combine(AspireSecrets.Root, AspireSecrets.IdOf(appHost));
            Ui.WaitFor(() => AspireCodeHelpTests.UnsetParameters(window).SetEquals(["token"]), "the secret parameter with no value marked, as read by the SDK the aspire CLI generated");
            AspireCodeHelpTests.SetParameter(window, "addParameter(\"to", "Set token in the AppHost's Aspire secrets…", secret: true, "t1cker-s3cret");
            Ui.WaitFor(() => File.Exists(Path.Combine(secrets, "Development.json")), "the secret kept where the run's aspire CLI keeps the AppHost's secrets");
            Ui.WaitFor(() => AspireCodeHelpTests.UnsetParameters(window).Count == 0, "the secret parameter's mark to go once it has a value");
            refused = Ui.Await(window.RunAsync(), "the TypeScript AppHost through the aspire CLI again", TimeSpan.FromMinutes(5))?.English;
            if (refused is not null)
            {
                Assert.Fail($"The TypeScript AppHost did not launch again: {refused}\nThe CLI's output:\n{Redacted(AppHostSaid(window))}");
            }
            Ui.WaitFor(() => window.Aspire.ResourceSnapshots.Any(resource => resource.DisplayName == "ticker" && resource.State == AspireStates.Running),
                () => $"what takes the secret to start without the AppHost asking for it, as the CLI said:\n{Redacted(AppHostSaid(window))}", TimeSpan.FromMinutes(5));
            Assert.DoesNotContain(window.Aspire.ResourceSnapshots, resource => resource.DisplayName == "token" && resource.State == AspireStates.ValueMissing);
            owned = OwnedPids(window);
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => window.AspireRuntime.Apps.Count == 0 && owned.All(pid => !Processes.IsRunning(pid)), "Stop to end the aspire CLI and the TypeScript AppHost it ran again");
        }
        finally
        {
            Environment.SetEnvironmentVariable(AspireSecrets.Variable, TestRun.AspireSecrets);
            window.Close();
            Ui.WaitFor(() => owned.All(pid => !Processes.IsRunning(pid)), "closing the window to end the aspire CLI and the TypeScript AppHost it ran");
            TestFolders.Delete(folder);
            if (secrets is not null)
            {
                TestFolders.Delete(secrets);
            }
        }
    }

    private void Two_service_breakpoints_keep_both_sessions_alive_and_later_breakpoints_reach_the_background_session()
    {
        MainWindow window = project.OpenHost(languageServer: false);
        int apiLine = BreakAt(window, project.ApiProgram, "logger.LogInformation");
        int webLine = BreakAt(window, project.WebProgram, "logger.LogInformation");
        Choose(window);
        Ui.Launched(window, window.DebugAsync(), "the starter's distributed debug sessions", TimeSpan.FromMinutes(3));
        WaitServices(window);
        AspireResourceRun api = Service(window, Resource(window, "apiservice"));
        AspireResourceRun web = Service(window, Resource(window, "webfrontend"));
        DebugTab apiDebug = Assert.IsType<DebugTab>(api.DebugTab);
        DebugTab webDebug = Assert.IsType<DebugTab>(web.DebugTab);
        Assert.NotSame(apiDebug, webDebug);
        Assert.NotSame(apiDebug.Console, webDebug.Console);
        using HttpClient http = Client();
        Uri apiUrl = HttpUrl(Resource(window, "apiservice"));
        Uri webUrl = HttpUrl(Resource(window, "webfrontend"));
        Task<string> webRequest = http.GetStringAsync(new Uri(webUrl, "/passenger-test"));
        WaitStopped(webDebug, project.WebProgram, webLine);
        Task<string> apiRequest = http.GetStringAsync(new Uri(apiUrl, "/weatherforecast"));
        WaitStopped(apiDebug, project.ApiProgram, apiLine);
        Assert.Same(apiDebug, window.Debugger.Chosen);
        Assert.True(webDebug.IsLive && apiDebug.IsLive, "A second service stop must not replace the first debugger");
        Ui.WaitFor(() => window.BottomPanel.Debug.Tree.Rows.Any(row => row.Name == "requestValue" && row.Value == "42"), "the API request local");
        Ui.Await(Complete(window.Debugger.ChooseAsync(webDebug)), "choosing the paused frontend tab");
        Assert.Same(webDebug, window.Debugger.Chosen);
        Assert.Same(webDebug.Console, window.BottomPanel.Debug.Console);
        Assert.Equal("42", window.BottomPanel.Debug.Tree.Rows.First(row => row.Name == "requestValue").Value);
        Ui.Await(Complete(window.Aspire.RefreshAsync()), "the resource snapshot while a paused sibling is selected");
        Assert.Same(webDebug, window.Debugger.Chosen);

        int later = BreakAt(window, project.ApiProgram, "return forecast;");
        Assert.Same(webDebug, window.Debugger.Chosen);
        Ui.Await(Complete(window.Debugger.ChooseAsync(apiDebug)), "choosing the paused API tab");
        window.Perform(AppActions.Resume);
        Ui.PumpUntil(() => window.Debugger.Stop?.Top?.Line == later + 1, "the breakpoint added after both service sessions started");
        Assert.Same(apiDebug, window.Debugger.Chosen);
        window.Perform(AppActions.Resume);
        Assert.Contains("temperatureC", Ui.AwaitPumped(apiRequest, "the resumed API HTTP request"), StringComparison.Ordinal);
        Ui.Await(Complete(window.Debugger.ChooseAsync(webDebug)), "choosing the frontend to resume its request");
        window.Perform(AppActions.Resume);
        Ui.PumpUntil(() => webDebug.Session?.State != DebugState.Paused, "the frontend to leave its first stop");
        WaitStopped(apiDebug, project.ApiProgram, apiLine);
        Assert.Same(apiDebug, window.Debugger.Chosen);
        window.Perform(AppActions.Resume);
        Ui.PumpUntil(() => window.Debugger.Stop?.Top?.Line == later + 1, "the later breakpoint on the frontend's API request");
        window.Perform(AppActions.Resume);
        Assert.Equal("5", Ui.AwaitPumped(webRequest, "the resumed cross-service HTTP request"));
        Assert.True(apiDebug.IsLive && webDebug.IsLive);
        int[] owned = OwnedPids(window);
        window.Close();
        Ui.WaitFor(() => owned.All(pid => !Processes.IsRunning(pid)), "closing the window to stop both service debuggers and the AppHost");
    }

    private void Attach_run_without_debugger_and_profile_target_only_the_selected_real_service_and_a_native_tab_takes_its_selection(MainWindow window)
    {
        AspireResource api = Resource(window, "apiservice");
        AspireResource web = Resource(window, "webfrontend");
        int apiPid = Service(window, api).ProcessId!.Value;
        int webPid = Service(window, web).ProcessId!.Value;
        JsonObject changedIdentity = JsonNode.Parse(api.Data.GetRawText())!.AsObject();
        changedIdentity["properties"]!.AsObject()["executable.pid"] = int.MaxValue;
        AspireSelection foreignProcess = new(project.Host, new AspireResource(JsonSerializer.SerializeToElement(changedIdentity)));
        Assert.Null(window.AspireRuntime.FindService(foreignProcess));
        Assert.Throws<RefusedException>(() => window.AspireRuntime.SetDebugMode(foreignProcess, debugging: true));
        ChooseResource(window, "apiservice");
        FindAction(window, "Attach to Service");
        Ui.WaitFor(() => Service(window, api).DebugTab?.IsLive == true, $"Attach to the chosen API ({window.Status})");
        AspireResourceRun service = Service(window, api);
        Assert.Equal(apiPid, service.ProcessId);
        Assert.Null(Service(window, web).DebugTab);
        DebugTab apiTab = Assert.IsType<DebugTab>(service.DebugTab);
        ChooseResource(window, "apiservice");
        Assert.Same(service, window.AspireRuntime.SelectedService);

        LaunchPlan plan = new()
        {
            Name = "Native console",
            Program = Debugging.Helpers.Debuggees.Program("LoopingConsoleApp"),
            Arguments = ["sleep"],
            WorkingDirectory = Path.GetDirectoryName(Debugging.Helpers.Debuggees.Program("LoopingConsoleApp"))!,
        };
        DebugLaunch native = Ui.Await(window.Debugger.StartAdditionalAsync(plan), "the native console beside Aspire");
        Assert.Same(native.Tab, window.Debugger.Chosen);
        Assert.Null(window.AspireRuntime.SelectedService);
        Ui.Await(Complete(window.Aspire.RefreshAsync()), "refreshing Aspire while the native tab is chosen");
        Assert.Null(window.AspireRuntime.SelectedService);
        Assert.Same(native.Tab, window.Debugger.Chosen);
        Ui.Await(Complete(window.Debugger.ChooseAsync(apiTab)), "choosing the Aspire service's native tab again");
        Assert.Same(service, window.AspireRuntime.SelectedService);
        Ui.Await(Complete(window.Debugger.ChooseAsync(native.Tab)), "returning to the ordinary native tab");
        Assert.Null(window.AspireRuntime.SelectedService);
        Assert.True(apiTab.IsLive && native.Tab.IsLive);
        Assert.True(Processes.IsRunning(apiPid));
        Ui.Await(Complete(window.Debugger.ChooseAsync(apiTab)), "choosing the attached API's tab to go on with it");

        ChooseResource(window, "apiservice");
        Button noDebug = window.AspireWindow.Tools[AppActions.ServiceRun];
        Ui.WaitFor(() => noDebug.IsEffectivelyVisible && noDebug.IsEnabled, "the selected resource's Run without debugger action");
        Ui.Click(noDebug);
        RefreshUntil(window, () => window.Aspire.ResourceSnapshots.Any(resource => resource.DisplayName == "apiservice"
            && window.AspireRuntime.FindService(new(project.Host, resource)) is { ProcessId: int pid, DebugTab: null } && pid != apiPid), "the selected API to restart without a debugger");
        Ui.WaitFor(() => !Processes.IsRunning(apiPid), "the attached API process to exit during restart");
        Assert.True(Processes.IsRunning(webPid), "Run without debugger must leave the sibling frontend alive");
        web = Resource(window, "webfrontend");
        ChooseResource(window, "webfrontend");
        FindAction(window, "Profile Service");
        Ui.WaitFor(() => window.Profiling?.ProcessId == webPid, $"Profile to record the chosen frontend ({window.Status})");
        using HttpClient http = Client();
        Assert.Equal("5", Ui.Await(http.GetStringAsync(new Uri(HttpUrl(web), "/passenger-test")), "the profiled frontend's cross-service request"));
        Passenger.App.Profiling.SnapshotRead snapshot = Ui.Await(window.SnapshotAsync(), "the selected frontend's profiling snapshot", TimeSpan.FromMinutes(2));
        Assert.NotNull(snapshot.Snapshot);
        Assert.True(Processes.IsRunning(webPid), "Reading an attached service's snapshot must leave its process alive");
        Ui.WaitFor(() => window.AspireRuntime.Apps.Single().Services.All(running => running.ProcessId is int id && Processes.IsRunning(id)),
            "the starter's services running after attach and profile");
    }

    /// <summary>The IDE's execution endpoint and resource service as the running starter's AppHost reaches them, asked what an
    /// orchestrator or another client might ask: each wrong request refused with the starter's services left running, a
    /// foreign instance kept from the starter's, and a create its client gives up on while the window is held starting no
    /// service once the window closes, which ends every program and the endpoint.</summary>
    private void The_running_windows_Dcp_endpoint_refuses_what_it_must_isolates_foreign_instances_and_starts_nothing_after_close(MainWindow window, Action onClosed)
    {
        AspireAppRun app = Assert.Single(window.AspireRuntime.Apps);
        (int Port, string Token) endpoint = AspireApp.ReadConnectionInfo(app.Configuration.Project);
        Uri root = new($"http://127.0.0.1:{endpoint.Port}");
        using HttpClient http = Client();

        using JsonDocument launchSettings = JsonDocument.Parse(File.ReadAllText(Path.Combine(Path.GetDirectoryName(project.Host)!, "Properties", "launchSettings.json")));
        string resourceEndpoint = launchSettings.RootElement.GetProperty("profiles").GetProperty("http")
            .GetProperty("environmentVariables").GetProperty(AspireVariables.ResourceServiceEndpoint).GetString()!;
        using GrpcChannel resourceChannel = GrpcChannel.ForAddress(resourceEndpoint);
        DashboardService.DashboardServiceClient resourceClient = new(resourceChannel);
        Task<ApplicationInformationResponse> deniedResource = resourceClient.GetApplicationInformationAsync(new ApplicationInformationRequest(),
            new Metadata { { "x-resource-service-api-key", "wrong-resource-key" } }, cancellationToken: TestContext.Current.CancellationToken).ResponseAsync;
        RpcException denied = Assert.Throws<RpcException>(() =>
        {
            Ui.Await(deniedResource, "rejecting the wrong resource-service key");
        });
        Assert.Equal(StatusCode.Unauthenticated, denied.StatusCode);

        AspireResourceRun service = Service(window, Resource(window, "apiservice"));
        int pid = service.ProcessId!.Value;
        using HttpResponseMessage unauthorized = Send(http, root, HttpMethod.Get, "/info", "not-the-token", service.InstanceId);
        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        using HttpResponseMessage missingInstance = Send(http, root, HttpMethod.Get, "/info", endpoint.Token, null);
        Assert.Equal(HttpStatusCode.BadRequest, missingInstance.StatusCode);
        using HttpResponseMessage info = Send(http, root, HttpMethod.Get, "/info", endpoint.Token, service.InstanceId);
        Assert.Equal(HttpStatusCode.OK, info.StatusCode);
        Assert.Contains("2024-03-03", Ui.Await(info.Content.ReadAsStringAsync(), "DCP capabilities"), StringComparison.Ordinal);
        using HttpResponseMessage malformed = Send(http, root, HttpMethod.Put, "/run_session?api-version=2024-03-03", endpoint.Token, service.InstanceId, "{");
        Assert.Equal(HttpStatusCode.BadRequest, malformed.StatusCode);
        using HttpResponseMessage invalid = Send(http, root, HttpMethod.Put, "/run_session?api-version=2024-03-03", endpoint.Token, service.InstanceId, "{\"launch_configurations\":[null]}");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using HttpResponseMessage unsupportedFile = Send(http, root, HttpMethod.Put, "/run_session?api-version=2024-03-03", endpoint.Token, service.InstanceId,
            JsonSerializer.Serialize(new
            {
                launch_configurations = new[] { new { type = "project", project_path = project.FileService, mode = "NoDebug" } },
            }));
        Assert.Equal(HttpStatusCode.BadRequest, unsupportedFile.StatusCode);
        string refusal = Ui.Await(unsupportedFile.Content.ReadAsStringAsync(), "the explicit file-service refusal");
        Assert.Contains("UnsupportedProjectType", refusal, StringComparison.Ordinal);
        Assert.Contains("File-based Aspire services are not supported", refusal, StringComparison.Ordinal);
        Assert.False(File.Exists(project.FileServiceRan));
        Assert.True(Processes.IsRunning(pid));

        const string Foreign = "passenger-tests-abcdefghijkl";
        using (ClientWebSocket socket = Notifications(endpoint, Foreign, "a foreign instance's real notification connection"))
        {
            using HttpResponseMessage foreignDelete = Send(http, root, HttpMethod.Delete, $"/run_session/{service.Id}?api-version=2024-03-03", endpoint.Token, Foreign);
            Assert.Equal(HttpStatusCode.NoContent, foreignDelete.StatusCode);
            Assert.True(Processes.IsRunning(pid), "A foreign DCP instance must not delete the starter's API process");
            Assert.Contains("API service is running", Ui.Await(http.GetStringAsync(HttpUrl(Resource(window, "apiservice"))), "the API after foreign deletion"), StringComparison.Ordinal);
            socket.Abort();
        }

        int services = app.Services.Count;
        using (ClientWebSocket notifications = Notifications(endpoint, "passenger-review-abcdefghijkl", "the failed-launch instance's notification subscription"))
        {
            using HttpClient quick = Client();
            quick.Timeout = TimeSpan.FromSeconds(15).Scaled();
            using HttpResponseMessage failed = Send(quick, root, HttpMethod.Put, "/run_session?api-version=2024-03-03", endpoint.Token, "passenger-review-abcdefghijkl",
                JsonSerializer.Serialize(new
                {
                    launch_configurations = new[] { new { type = "project", project_path = project.ApiProject, mode = "NoDebug", launch_profile = "missing-folder" } },
                }));
            Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
            Assert.Contains("SessionOperationFailed", Ui.Await(failed.Content.ReadAsStringAsync(), "the launch failure"), StringComparison.Ordinal);
            Assert.Equal(services, app.Services.Count);
            Assert.All(app.Services, running => Assert.True(Processes.IsRunning(running.ProcessId!.Value)));

            // A startup hook from a folder another user may write, as one who had the token could ask for, starts nothing.
            string elsewhere = Path.Join(Path.GetPathRoot(Path.GetFullPath(project.ApiProject)), "passenger-elsewhere", "hook.dll");
            using HttpResponseMessage hooked = Send(quick, root, HttpMethod.Put, "/run_session?api-version=2024-03-03", endpoint.Token, "passenger-review-abcdefghijkl",
                JsonSerializer.Serialize(new
                {
                    launch_configurations = new[] { new { type = "project", project_path = project.ApiProject, mode = "NoDebug", disable_launch_profile = true } },
                    env = new[] { new { name = RuntimeVariables.StartupHooks, value = elsewhere } },
                }));
            Assert.Equal(HttpStatusCode.InternalServerError, hooked.StatusCode);
            Assert.Equal(services, app.Services.Count);
            notifications.Abort();
        }

        const string Flooding = "passenger-flood-abcdefghijkl";
        int[] siblings = [.. app.Services.Select(running => running.ProcessId).OfType<int>().Where(Processes.IsRunning)];
        Assert.True(siblings.Length >= 2, "The official starter's API and frontend must be running before queue pressure");
        using (ClientWebSocket unread = Notifications(endpoint, Flooding, "the deliberately unread DCP notification socket"))
        {
            Uri address = new($"http://127.0.0.1:{AspireApp.FreePort()}");
            using HttpResponseMessage created = Send(http, root, HttpMethod.Put, "/run_session?api-version=2024-03-03", endpoint.Token, Flooding,
                JsonSerializer.Serialize(new
                {
                    launch_configurations = new[] { new { type = "project", project_path = project.ApiProject, mode = "NoDebug", disable_launch_profile = true } },
                    env = new[] { new { name = AspNetCoreVariables.Urls, value = address.ToString() }, new { name = AspNetCoreVariables.DotnetEnvironment, value = "Development" } },
                }));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
            Assert.NotNull(created.Headers.Location);
            AspireResourceRun flooding = Assert.Single(app.Services, running => running.InstanceId == Flooding);
            int floodingPid = flooding.ProcessId!.Value;
            Ui.WaitFor(() => flooding.Console.Document.Snapshot.ToString().Contains("Now listening on", StringComparison.Ordinal), "the additional real API listener");
            Assert.Equal("flood completed", Ui.Await(http.GetStringAsync(new Uri(address, "/passenger-flood")), "the API to write beyond the unread notification queue"));
            Assert.True(Processes.IsRunning(floodingPid), "Dropping console notifications must not terminate their service");
            Assert.Contains("API service is running", Ui.Await(http.GetStringAsync(address), "the service after console saturation"), StringComparison.Ordinal);
            unread.Abort();
            Ui.WaitFor(() => !Processes.IsRunning(floodingPid), "disconnecting the foreign instance to stop only its additional service");
            Assert.All(siblings, id => Assert.True(Processes.IsRunning(id), "Disconnecting the foreign DCP instance must leave the starter's services alive"));
        }

        const string Instance = "passenger-cancel-abcdefghijkl";
        string marker = project.PathOf("canceled-dcp-request.pid");
        using ClientWebSocket held = Notifications(endpoint, Instance, "the request-cancellation instance's notification connection");
        HashSet<int> lateProcesses = [];
        window.AspireRuntime.Changed += (_, _) => lateProcesses.UnionWith(app.Services.Where(running =>
            running.InstanceId == Instance && running.ResourceName == "canceled-at-boundary").Select(running => running.ProcessId).OfType<int>());
        using CancellationTokenSource limit = new(TimeSpan.FromSeconds(30).Scaled());
        Uri serviceAddress = new($"http://127.0.0.1:{AspireApp.FreePort()}");
        string canceledBody = JsonSerializer.Serialize(new
        {
            launch_configurations = new[] { new { type = "project", project_path = project.ApiProject, mode = "NoDebug", disable_launch_profile = true } },
            env = new[]
            {
                new { name = OtelVariables.ServiceName, value = "canceled-at-boundary" },
                new { name = AspNetCoreVariables.Urls, value = serviceAddress.ToString() },
                new { name = AspNetCoreVariables.DotnetEnvironment, value = "Development" },
                new { name = "PASSENGER_CANCELED_DCP_PID", value = marker },
            },
        });
        Task disconnect = Waiting.Apart(async () =>
        {
            using TcpClient abandoned = new();
            await abandoned.ConnectAsync(IPAddress.Loopback, endpoint.Port, limit.Token);
            byte[] payload = Encoding.UTF8.GetBytes(canceledBody);
            byte[] headers = Encoding.ASCII.GetBytes($"PUT /run_session?api-version=2024-03-03 HTTP/1.1\r\nHost: 127.0.0.1:{endpoint.Port}\r\nAuthorization: Bearer {endpoint.Token}\r\nMicrosoft-Developer-DCP-Instance-ID: {Instance}\r\nContent-Type: application/json\r\nContent-Length: {payload.Length}\r\n\r\n");
            await abandoned.GetStream().WriteAsync(headers, limit.Token);
            await abandoned.GetStream().WriteAsync(payload, limit.Token);
            using HttpClient control = Client();
            using HttpRequestMessage probe = new(HttpMethod.Get, new Uri(root, "/info"));
            probe.Headers.Authorization = new AuthenticationHeaderValue("Bearer", endpoint.Token);
            probe.Headers.Add("Microsoft-Developer-DCP-Instance-ID", Instance);
            using HttpResponseMessage answered = await control.SendAsync(probe, limit.Token);
            Assert.Equal(HttpStatusCode.OK, answered.StatusCode);
            abandoned.Client.LingerState = new LingerOption(true, 0);
        }, limit.Token);
        // Wait without pumping: no posted service launch may run before the peer has disconnected.
        Ui.Idle(disconnect, "the real HTTP request to send and disconnect while the UI was held", TimeSpan.FromSeconds(30));
        int[] owned = OwnedPids(window);
        // Close before releasing the UI, so socket-abort scheduling cannot race a valid late launch.
        onClosed();
        window.Close();
        Ui.WaitFor(() => owned.All(id => !Processes.IsRunning(id)), "closing with the disconnected request to end every owned process");
        Assert.Empty(lateProcesses);
        Assert.False(File.Exists(marker), "A canceled service launch escaped into window shutdown");
        Task<HttpResponseMessage> closed = http.GetAsync(new Uri(root, "/info"));
        Assert.Throws<HttpRequestException>(() => Ui.AwaitPumped(closed, "the request-owning endpoint to stop listening"));
    }

    private void Canceling_a_window_start_ends_the_pending_AppHost_and_its_owned_endpoint()
    {
        MainWindow window = project.OpenHost(languageServer: false);
        Choose(window);
        using CancellationTokenSource cancel = new();
        HashSet<int> observed = [];
        window.AspireRuntime.Changed += (_, _) => observed.UnionWith(OwnedPids(window));
        Task<Words?> starting = window.Builds.RunAsync(cancellation: cancel.Token);
        Ui.PumpUntil(() => window.AspireRuntime.Apps.FirstOrDefault() is { Runner.IsRunning: true }
            && File.Exists(AspireApp.ConnectionInfoPath(project.Host)), "the real AppHost process to record its inherited connection before startup completes", TimeSpan.FromMinutes(3));
        Assert.Single(window.AspireRuntime.Apps);
        Assert.False(starting.IsCompleted, "Cancellation must happen during startup, not after a successful launch");
        int port = AspireApp.ReadConnectionInfo(project.Host).Port;
        cancel.Cancel();
        Assert.NotNull(Ui.AwaitPumped(starting, "the canceled window launch to finish"));
        Ui.WaitFor(() => window.AspireRuntime.Apps.Count == 0 && observed.All(id => !Processes.IsRunning(id)), "cancellation to clean up the AppHost and every observed service");
        using HttpClient http = Client();
        Task<HttpResponseMessage> request = http.GetAsync($"http://127.0.0.1:{port}/info");
        Assert.Throws<HttpRequestException>(() => Ui.AwaitPumped(request, "the canceled start's listener to refuse HTTP"));
        window.Close();
    }

    private static ComboBox? ServiceChoice(RunConfigurationsDialog dialog, string resource) =>
        dialog.AspireTable.Rows.SingleOrDefault(row => row.Service == resource)?.Action;

    private static void EditSource(MainWindow window, string path, Func<string, string> change)
    {
        Assert.Null(window.OpenFile(path));
        Ui.Settle();
        OpenDocument? document = window.EditorArea.Active;
        Assert.NotNull(document);
        Assert.True(PathNames.Same(path, document.Path), $"Requested {path}, but the active document is {document.Path}");
        Assert.Same(document.Text, window.EditorArea.CodeEditor.Document);
        string before = window.EditorArea.CodeEditor.Document.Snapshot.ToString();
        string after = change(before);
        Assert.NotEqual(before, after);
        Ui.Click(window.EditorArea.CodeEditor);
        Assert.Same(document, window.EditorArea.Active);
        Assert.Same(document.Text, window.EditorArea.CodeEditor.Document);
        Ui.Run(window, Passenger.Editor.EditorActions.SelectAll);
        Ui.Await(Complete(window.Clipboard!.SetTextAsync(after)), "the edited source on the clipboard");
        Assert.Same(document, window.EditorArea.Active);
        Assert.Same(document.Text, window.EditorArea.CodeEditor.Document);
        Ui.Run(window, Passenger.Editor.EditorActions.Paste);
        string expected = LineEndings.In(after, window.EditorArea.CodeEditor.Document.LineEnding);
        Ui.WaitFor(() => window.EditorArea.CodeEditor.Document.Snapshot.ToString() == expected, "the multiline source paste");
        Assert.Same(document, window.EditorArea.Active);
        Assert.True(PathNames.Same(path, document.Path));
        Assert.Same(document.Text, window.EditorArea.CodeEditor.Document);
        Assert.Equal(expected, window.EditorArea.CodeEditor.Document.Snapshot.ToString());
    }

    /// <summary>Chooses a resource in the Aspire window's Resources page by a click on its name, as a person does.</summary>
    private static void ChooseResource(MainWindow window, string name)
    {
        FindAction(window, "Show Aspire Resources");
        Ui.WaitFor(() => window.Aspire.Rows.Any(row => row.Resource.DisplayName == name), $"{name}'s row in the Aspire window");
        Ui.Click(AspireStandInTests.Words(AspireStandInTests.Row(window, name), name));
        Assert.Equal(name, window.Aspire.SelectedResource?.DisplayName);
    }

    /// <summary>Runs the chosen resource's command as a person does: the toolbar's commands button, then its item.</summary>
    private static void RunCommand(MainWindow window, string title)
    {
        Ui.Click(window.AspireWindow.Tools[AppActions.AspireCommand]);
        Ui.Choose(window.GetVisualDescendants().OfType<ContextMenu>().FirstOrDefault(menu => menu.IsOpen), title);
    }

    /// <summary>The AppHost's prompt of that title, shown over the window; one that does not come names what the window said
    /// and shows instead.</summary>
    private static AspireInteractionDialog Prompt(MainWindow window, string title)
    {
        try
        {
            return AspireStandInTests.Interaction(window, title);
        }
        catch (TimeoutException error)
        {
            string shown = string.Join("; ", window.OwnedWindows.Select(owned => $"{owned.GetType().Name} '{owned.Title}'{(owned.IsVisible ? "" : " (hidden)")}"));
            throw new TimeoutException($"{error.Message}\nStatus bar: {window.Status}\nAspire window: {window.Aspire.Status}\nOver the window: {shown}", error);
        }
    }

    private static void FindAction(MainWindow window, string title)
    {
        Ui.Run(window, AppActions.FindAction);
        window.KeyTextInput(title);
        Ui.Settle();
        Passenger.App.Navigation.ActionPopup popup = Assert.IsType<Passenger.App.Navigation.ActionPopup>(window.Popup);
        Assert.Equal(title, popup.Rows[0].Title.English);
        Ui.Press(window, "ENTER");
    }

    private void WaitNativeServices(MainWindow window)
    {
        FindAction(window, "Show Aspire Resources");
        Ui.WaitFor(() => new[] { "apiservice", "webfrontend" }.All(name => window.Aspire.ResourceSnapshots.Any(resource =>
            resource.DisplayName == name && resource.State == AspireStates.Running
                && window.AspireRuntime.FindService(new(project.Host, resource))?.ProcessId is > 0)),
            "the native API and frontend resource stream", TimeSpan.FromMinutes(3));
    }

    private static void OpenGutter(MainWindow window, string resource)
    {
        Passenger.App.Workspace.OpenDocument document = window.EditorArea.Active!;
        int line = Array.FindIndex(document.Text.Snapshot.ToString().Split('\n'), text => text.Contains($"\"{resource}\"", StringComparison.Ordinal)
            && text.Contains("AddDotnetProject", StringComparison.Ordinal));
        Assert.True(line >= 0, $"No AddDotnetProject declaration for {resource}");
        Ui.WaitFor(() => document.RunMarks.Any(mark => mark.Line == line), $"the {resource} run gutter mark");
        Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
        editor.ScrollTo(new Vector(0, Math.Max(0, editor.ScrollOffset.Y + editor.PointOf(document.Text.Snapshot.GetLineStart(line)).Y - editor.Bounds.Height / 3)));
        Ui.WaitFor(() => editor.IsEffectivelyVisible && editor.RunMarks.Any(mark => mark.Line == line)
            && editor.PointOf(document.Text.Snapshot.GetLineStart(line)).Y >= 0
            && editor.PointOf(document.Text.Snapshot.GetLineStart(line)).Y + editor.LineHeight < editor.Bounds.Height,
            $"the visible {resource} run gutter mark");
        double x = Enumerable.Range(0, 400).First(x => editor.IsOnGutterColumn(editor.Gutter!.Marks, new Point(x, 0))) + 3;
        Ui.Click(editor, new Point(x, editor.PointOf(document.Text.Snapshot.GetLineStart(line)).Y + editor.LineHeight / 2));
        Assert.NotNull(window.RunMarkMenu);
    }

    /// <summary>A record's row clicked, as a person chooses it: its item is kept through the snapshots streamed meanwhile
    /// (RunRows.Put), so the click lands on it.</summary>
    private static void ClickListItem(MainWindow window, ListBox list, object record)
    {
        object item = window.AspireWindow.Telemetry.ItemOf(record) ?? throw new InvalidOperationException($"{record} is not listed");
        list.ScrollIntoView(item);
        Ui.Settle();
        Ui.Click(Assert.IsType<ListBoxItem>(list.ContainerFromItem(item)));
        Assert.Same(item, list.SelectedItem);
    }

    /// <summary>The starter run from the toolbar in a window with no C# language server, which nothing here reads, once no
    /// program of an earlier test's is left.</summary>
    private MainWindow OpenRunning()
    {
        // An AppHost an earlier test left running holds the ports this one's would listen on, and its services would answer.
        Assert.True(Waiting.Until(() => Leftovers().Count == 0, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(1)),
            $"An earlier test left its AppHost's programs running:\n{string.Join("\n", Leftovers().Values)}");
        MainWindow window = project.OpenHost(languageServer: false);
        Choose(window);
        Ui.Run(window, AppActions.RunProgram);
        WaitNativeServices(window);
        return window;
    }

    private void Choose(MainWindow window)
    {
        Ui.WaitFor(() => window.Configurations.Any(configuration => configuration.Aspire && PathNames.Same(configuration.Project, project.Host)
            && configuration.LaunchProfile == "http"), "the generated HTTP Aspire configuration");
        Assert.True(window.SelectConfiguration($"Aspire: {AspireApp.Name}.AppHost: http"));
    }

    private void WaitServices(MainWindow window)
    {
        window.ShowToolWindow(ToolWindowIds.Aspire);
        RefreshUntil(window, () => new[] { "apiservice", "webfrontend" }.All(name =>
            window.Aspire.ResourceSnapshots.Any(resource => resource.DisplayName == name && resource.State == AspireStates.Running
                && window.AspireRuntime.FindService(new(project.Host, resource))?.ProcessId is > 0)), "the API and frontend's real DCP-owned processes");
    }

    private static void RefreshUntil(MainWindow window, Func<bool> ready, string what)
    {
        Task refresh = window.Aspire.RefreshAsync();
        try
        {
            Ui.PumpUntil(() =>
            {
                Task done = refresh;
                if (!done.IsCompleted)
                {
                    return false;
                }
                done.GetAwaiter().GetResult();
                if (ready())
                {
                    return true;
                }
                refresh = window.Aspire.RefreshAsync();
                return false;
            }, what, TimeSpan.FromMinutes(2));
        }
        catch (TimeoutException error)
        {
            string resources = string.Join("; ", window.Aspire.ResourceSnapshots.Select(resource =>
            {
                JsonElement process = default;
                string pid = resource.Data.TryGetProperty("properties", out JsonElement properties)
                    && properties.TryGetProperty("executable.pid", out process) ? process.ToString() : "unknown";
                return $"{resource.Name}: {resource.State}, {resource.Source}, pid={pid}";
            }));
            string services = string.Join("; ", window.AspireRuntime.Apps.SelectMany(app => app.Services)
                .Select(service => $"{service.ResourceName}: {service.ProcessId}, {service.Project}"));
            throw new TimeoutException($"{error.Message}\nView: {window.Aspire.Status}\nResources: {resources}\nServices: {services}", error);
        }
        Ui.Settle();
    }

    /// <summary>What a failed wait names of the window: the Aspire window's visible words about telemetry, its logs page's
    /// state, and what the AppHost's console said, its secrets masked.</summary>
    private static string TelemetryDiagnostics(MainWindow window)
    {
        string labels = string.Join("\n", window.AspireWindow.GetVisualDescendants().OfType<TextBlock>()
            .Where(label => label.IsEffectivelyVisible).Select(label => label.Text)
            .Where(text => text is not null && (text.Contains("telemetry", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("Live ·", StringComparison.Ordinal))));
        string diagnostic = Redacted($"Visible Aspire labels:\n{labels}\nStructured logs: {window.AspireWindow.Telemetry.LogsStatus}\nAppHost output:\n{AppHostSaid(window)}");
        return diagnostic.Length > 16384 ? diagnostic[..2048] + "\n[output truncated]\n" + diagnostic[^14336..] : diagnostic;
    }

    /// <summary>The AppHost's console as the Aspire window shows it.</summary>
    private static string AppHostSaid(MainWindow window)
    {
        window.AspireRuntime.LastAppConsole?.Flush();
        return window.AspireRuntime.LastAppConsole?.Document.Snapshot.ToString() ?? "No AppHost output was retained";
    }

    private static string Redacted(string text)
    {
        text = Passenger.App.Containers.ContainerSecrets.InValue(text);
        text = Regex.Replace(text, @"\b[0-9a-fA-F]{64}\b", Passenger.App.Containers.ContainerSecrets.Masked);
        return Regex.Replace(text, @"(https?://[^?\s]+)\?[^\s]+", "$1?[redacted]", RegexOptions.IgnoreCase);
    }

    private MainWindow Keeping(string settings)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, Autosaves = false, WarmServer = project.Server };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(project.Folder);
        Ui.Settle();
        return window;
    }

    private static int BreakAt(MainWindow window, string path, string statement)
    {
        int line = Array.FindIndex(File.ReadAllLines(path), text => text.Contains(statement, StringComparison.Ordinal));
        Assert.True(line >= 0, $"The starter has no {statement} in {path}");
        window.OpenFile(path);
        Ui.Settle();
        window.EditorArea.CodeEditor.GoTo(new TextPosition(line, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        return line;
    }

    private static void WaitStopped(DebugTab tab, string path, int line)
    {
        Ui.WaitFor(() => tab.Session is { State: DebugState.Paused, StoppedThread: not null }, $"the request breakpoint in {path}:{line + 1}");
        DebugSession session = Assert.IsType<DebugSession>(tab.Session);
        IReadOnlyList<DapStackFrame> frames = Ui.Await(session.StackTraceAsync(session.StoppedThread!.Value), "the paused service's own stack");
        DapStackFrame top = Assert.IsType<DapStackFrame>(frames.FirstOrDefault());
        Assert.Equal(line + 1, top.Line);
        Assert.True(PathNames.Same(path, top.Source!.Path!), "The service stop must show its own source file");
    }

    private static AspireResource Resource(MainWindow window, string name) => Assert.Single(window.Aspire.ResourceSnapshots, resource => resource.DisplayName == name);
    private AspireResourceRun Service(MainWindow window, AspireResource resource) => Assert.IsType<AspireResourceRun>(window.AspireRuntime.FindService(new(project.Host, resource)));
    /// <summary>Each program of the fixture's AppHosts now running: a service or AppHost by its folder, the orchestrator by the
    /// run's Aspire home its notification socket is in.</summary>
    private Dictionary<int, string> Leftovers()
    {
        string folder = PathNames.Canonical(project.Folder);
        return Processes.Listed().Where(process => process.Value.Contains(AspireCli.Home, StringComparison.Ordinal)
            || process.Value.Contains(folder, StringComparison.Ordinal) && (process.Value.Contains("dotnet run", StringComparison.Ordinal)
                || process.Value.Contains("/bin/Debug/", StringComparison.Ordinal)))
            .ToDictionary(process => process.Key, process => $"{process.Key}: {process.Value}");
    }

    /// <summary>After each test, its windows closed: one that left its AppHost's programs running fails, naming them, and they
    /// are ended, so the next test's AppHost has its ports and the class goes on.</summary>
    public void Dispose()
    {
        if (project.WhyNot is not null || Waiting.Until(() => Leftovers().Count == 0, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(1)))
        {
            return;
        }
        Dictionary<int, string> left = Leftovers();
        foreach (int id in left.Keys)
        {
            OwnProcess.Of(id).Kill(alone: true);
        }
        Assert.Fail($"The test's AppHost's programs outlived its window, and were ended:\n{string.Join("\n", left.Values)}");
    }

    /// <summary>The Aspire window given the room its lists need, as a person makes it: a resource chosen in it, and the window
    /// maximized (Maximize Tool Window), since its lists share a short bottom panel with their details.</summary>
    private static void Roomy(MainWindow window, string resource = "apiservice")
    {
        ChooseResource(window, resource);
        Ui.Run(window, AppActions.MaximizeToolWindow);
        Ui.WaitFor(() => window.AspireWindow.Bounds.Height > 400, "the Aspire window maximized");
    }

    /// <summary>A notification connection of a DCP instance to the IDE's execution endpoint, open until disposed or aborted.</summary>
    private static ClientWebSocket Notifications((int Port, string Token) endpoint, string instance, string what)
    {
        ClientWebSocket socket = new();
        socket.Options.SetRequestHeader("Authorization", "Bearer " + endpoint.Token);
        socket.Options.SetRequestHeader("Microsoft-Developer-DCP-Instance-ID", instance);
        Ui.Await(Complete(socket.ConnectAsync(new Uri($"ws://127.0.0.1:{endpoint.Port}/run_session/notify?api-version=2024-03-03"),
            TestContext.Current.CancellationToken)), what);
        return socket;
    }

    private static int[] OwnedPids(MainWindow window) => [.. window.AspireRuntime.Apps.SelectMany(app =>
        new[] { app.ProcessId, app.Runner.ProcessId }.Concat(app.Services.Select(service => service.ProcessId))).OfType<int>().Distinct()];
    private static Uri HttpUrl(AspireResource resource) => resource.Data.GetProperty("urls").EnumerateArray()
        .Select(url => new Uri(url.GetProperty("url").GetString()!)).First(url => url.Scheme == "http");
    private static HttpClient Client() => new() { Timeout = TimeSpan.FromMinutes(2).Scaled() };
    private static async Task<bool> Complete(Task task) { await task; return true; }

    private static HttpResponseMessage Send(HttpClient http, Uri root, HttpMethod method, string path, string token, string? instance, string? body = null)
    {
        using HttpRequestMessage request = new(method, new Uri(root, path));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (instance is not null)
        {
            request.Headers.Add("Microsoft-Developer-DCP-Instance-ID", instance);
        }
        if (body is not null)
        {
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }
        return Ui.Await(http.SendAsync(request), "the running AppHost's DCP HTTP response");
    }
}
