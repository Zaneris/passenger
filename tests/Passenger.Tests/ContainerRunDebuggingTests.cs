using System.Globalization;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Containers;
using Passenger.App.Debugging;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>Debug of a container run configuration as a person uses it, against a real engine: a Compose solution's two
/// ASP.NET Core services held at their start, a session each in its own Debug tab (the adapter in each container over
/// docker exec), each stopping at a breakpoint in Main and in a request, stepped and evaluated, its tab's console its
/// container's log, and the Containers window's Restart, Stop and Remove going through the run; Hot Reload applied to a
/// paused service; Run with Hot Reload applying an edit through the debugger and restarting a service for one it cannot
/// apply; Detach, Attach and Run Service without Debugger of a service Hot Reload changed, and Attach of one debugged
/// already; the gutter's Debug of one service; and images mode stopping through the path map. Each skips, saying why,
/// where no Linux engine runs; the tools are published for the engine's processor where a dev build finds them, and what
/// the runs make carries the run's labels.</summary>
[Collection(ProcessAlone.Name)]
public sealed partial class ContainerRunDebuggingTests(ContainerRunDebuggingTests.Ready ready) : IClassFixture<ContainerRunDebuggingTests.Ready>
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(2) };

    /// <summary>Each service's Program.cs: Main's breakpoint on its second line, the request's inside its handler.</summary>
    private const string Program = """
        WebApplication app = WebApplication.Create(args);
        string name = app.Environment.ApplicationName;
        app.MapGet("/", () =>
        {
            string said = Message.Text;
            return said;
        });
        app.MapGet("/end", () => Environment.Exit(3));
        app.Run();

        """;

    private const int InMain = 1;
    private const int InRequest = 4;

    /// <summary>Multi-service container debugging, multi-part Compose runs and snapshot points, each step in an instance
    /// of its own.</summary>
    [AvaloniaFact]
    public void Container_services_are_debugged_at_once_with_snapshot_points_and_multi_part_compose_runs()
    {
        StepApart("two services debugged at once stop in Main and in a request and the Containers windows Restart Stop and Remove go through the run", t => t.Two_services_debugged_at_once_stop_in_Main_and_in_a_request_and_the_Containers_windows_Restart_Stop_and_Remove_go_through_the_run());
        StepApart("a debugged service its restart policy starts again after each crash is attached to again and counted", t => t.A_debugged_service_its_restart_policy_starts_again_after_each_crash_is_attached_to_again_and_counted());
        StepApart("a service whose image runs as its app user is held and debugged where a umask of 077 makes every file the persons alone", t => t.A_service_whose_image_runs_as_its_app_user_is_held_and_debugged_where_a_umask_of_077_makes_every_file_the_persons_alone());
        StepApart("a runs Compose part debugs its dotnet service to a breakpoint under the runs Debug and Stop takes it down", t => t.A_runs_Compose_part_debugs_its_dotnet_service_to_a_breakpoint_under_the_runs_Debug_and_Stop_takes_it_down());
        StepApart("a snapshot point in a services handler captures a request it answers without a stop its frame in the workspaces file", t => t.A_snapshot_point_in_a_services_handler_captures_a_request_it_answers_without_a_stop_its_frame_in_the_workspaces_file());
    }

    /// <summary>Hot Reload on paused container services, rude-edit restarts and edits made while Run with Hot Reload
    /// brings its services up.</summary>
    [AvaloniaFact]
    public void Hot_Reload_reaches_paused_and_starting_container_services_and_restarts_for_rude_edits()
    {
        StepApart("hot Reload reaches a paused service and Run with Hot Reload applies an edit and restarts a service for a rude one", t => t.Hot_Reload_reaches_a_paused_service_and_Run_with_Hot_Reload_applies_an_edit_and_restarts_a_service_for_a_rude_one());
        StepApart("an edit made while Run with Hot Reload brings its services up is applied once they run", t => t.An_edit_made_while_Run_with_Hot_Reload_brings_its_services_up_is_applied_once_they_run());
    }

    /// <summary>Hot Reload edits made while Rerun or Hot Reload restarts are held after their build, or before a Restart
    /// without a build, applied once the services run again.</summary>
    [AvaloniaFact]
    public void Hot_Reload_edits_across_container_restarts_are_applied_once_services_run_again()
    {
        StepApart("an edit made while Rerun or Hot Reloads restart is held after its build is applied once the services run again", t => t.An_edit_made_while_Rerun_or_Hot_Reloads_restart_is_held_after_its_build_is_applied_once_the_services_run_again());
        StepApart("an edit applied before a Restart without a build is applied again once the service runs", t => t.An_edit_applied_before_a_Restart_without_a_build_is_applied_again_once_the_service_runs());
    }

    /// <summary>Attach and Detach of container services under Debug and Run with Hot Reload: Detach refused after Hot
    /// Reload edits, Attach reusing a Hot Reload session, and Attach showing an existing Debug tab.</summary>
    [AvaloniaFact]
    public void A_container_services_attach_and_detach_follow_its_debug_or_Hot_Reload_session()
    {
        StepApart("detach of a service Hot Reload changed is refused saying why and Run Service without Debugger restarts it", t => t.Detach_of_a_service_Hot_Reload_changed_is_refused_saying_why_and_Run_Service_without_Debugger_restarts_it());
        StepApart("attach under Run with Hot Reload debugs by its session never stopping the service and Run Service without Debugger restarts it", t => t.Attach_under_Run_with_Hot_Reload_debugs_by_its_session_never_stopping_the_service_and_Run_Service_without_Debugger_restarts_it());
        StepApart("attach to a service its Debug tab debugs shows that tab and never stops it", t => t.Attach_to_a_service_its_Debug_tab_debugs_shows_that_tab_and_never_stops_it());
    }

    /// <summary>Images-mode container debugging and Hot Reload: edits made while images build applied once running,
    /// breakpoints binding through the path map, Release builds noted, and diagnostics-off services left running.</summary>
    [AvaloniaFact]
    public void In_images_mode_container_services_hot_reload_and_stop_through_the_path_map()
    {
        StepApart("in images mode an edit made while the start or a restart builds the images is applied once the service runs", t => t.In_images_mode_an_edit_made_while_the_start_or_a_restart_builds_the_images_is_applied_once_the_service_runs());
        StepApart("in images mode a service stops through the path map a Release build is said and one with diagnostics off runs on saying why", t => t.In_images_mode_a_service_stops_through_the_path_map_a_Release_build_is_said_and_one_with_diagnostics_off_runs_on_saying_why());
    }

    /// <summary>Taken published ports chosen again before up, and services whose compose or Dockerfile environment turns
    /// the debugger off never held under Debug or Profile.</summary>
    [AvaloniaFact]
    public void Container_ports_are_rechosen_when_taken_and_services_with_debugger_off_are_never_held()
    {
        StepApart("a port Passenger chose that is taken before up is chosen again and the service comes up debugged on another", t => t.A_port_Passenger_chose_that_is_taken_before_up_is_chosen_again_and_the_service_comes_up_debugged_on_another());
        StepApart("a service whose environment turns its debugger off is never held and serves under Debug and Profile saying why (\"compose\")", t => t.A_service_whose_environment_turns_its_debugger_off_is_never_held_and_serves_under_Debug_and_Profile_saying_why("compose"));
        StepApart("a service whose environment turns its debugger off is never held and serves under Debug and Profile saying why (\"Dockerfile\")", t => t.A_service_whose_environment_turns_its_debugger_off_is_never_held_and_serves_under_Debug_and_Profile_saying_why("Dockerfile"));
    }

    private void StepApart(string name, Action<ContainerRunDebuggingTests> step) =>
        Flow.StepApart(name, () => new ContainerRunDebuggingTests(ready), step);

    /// <summary>A snapshot point in web's handler, its services debugged in their containers, captures a request as web answers
    /// it with no stop: the folder's snapshots list it, its top frame placed in the workspace's own Program.cs (the container's
    /// path crossing back) at the point's line, and the handler's local as it was there.</summary>
    private void A_snapshot_point_in_a_services_handler_captures_a_request_it_answers_without_a_stop_its_frame_in_the_workspaces_file()
    {
        Assert.SkipWhen(ready.WhyNot is not null, ready.WhyNot ?? string.Empty);
        (string folder, string project) = SharedShop();
        MainWindow window = OpenShared(languageServer: false);
        window.Debugger.Breakpoints.ToggleSnapshot(Source(folder, "Web"), InRequest + 1);
        Assert.True(window.SelectConfiguration("Compose: compose.yaml"));
        try
        {
            Debugged(window, "the services to come up debugged");
            DebugTab web = Tab(window, "web");
            Ui.WaitFor(() => window.Debugger.Breakpoints.In(Source(folder, "Web")).Single().Status == BreakpointStatus.Bound, "the snapshot point to bind in web");
            Assert.Equal("web 1", Ui.Await(Get(ContainerRunsTests.Published(project, "web")), "web's answer", TimeSpan.FromMinutes(1)));
            Ui.WaitFor(() => window.BottomPanel.Debug.Snapshots.Count == 1, "web's request to be captured");
            TakenSnapshot taken = window.BottomPanel.Debug.Snapshots[0];
            Passenger.Dap.DapStackFrame top = taken.Top!;
            Assert.True(top.Source?.Path == Source(folder, "Web") && top.Line == InRequest + 2 && taken.LocalsOf(top).Any(v => v.Name == "said" && v.Value == "\"web 1\""),
                $"web's snapshot has its top frame at {top.Source?.Path}:{top.Line} with [{string.Join(", ", taken.LocalsOf(top).Select(v => $"{v.Name} = {v.Value}"))}], "
                + $"where it stands at {Source(folder, "Web")}:{InRequest + 2} with said = \"web 1\"");
            Assert.NotEqual(DebugState.Paused, web.Session!.State);
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take the services down");
            window.Close();
        }
    }

    /// <summary>Two services debugged at once, each stopping in Main and in a request, web's address in its console linked; then the
    /// Containers window's actions on the run go through it: the project's Restart attaches to the debugged ones again, a service's Stop
    /// and Remove end its session first (an adapter losing it would be the IDE's error, which fails the test), a stopped one's Start, its
    /// own, its project's or the first after every service was stopped, attaches again, as it waits at its start (#4251), and the
    /// project's Stop is the run's.</summary>
    private void Two_services_debugged_at_once_stop_in_Main_and_in_a_request_and_the_Containers_windows_Restart_Stop_and_Remove_go_through_the_run()
    {
        Assert.SkipWhen(ready.WhyNot is not null, ready.WhyNot ?? string.Empty);
        (string folder, string project) = SharedShop();
        MainWindow window = OpenShared(languageServer: false);
        foreach (string app in (string[])["Web", "Api"])
        {
            window.Debugger.Breakpoints.Toggle(Source(folder, app), InMain);
            window.Debugger.Breakpoints.Toggle(Source(folder, app), InRequest);
        }
        Assert.True(window.SelectConfiguration("Compose: compose.yaml"));
        try
        {
            Debugged(window, "web and api to come up under the debugger");
            DebugTab web = Tab(window, "web");
            DebugTab api = Tab(window, "api");
            Assert.False(web.Session!.IsLocal, "A service's program was taken for one of this machine's");
            Assert.Equal(["api", "cache", "web"], ContainerRunsTests.States(project).Keys.Order(StringComparer.Ordinal));

            // The attach let each go from its start, so each stops at Main's breakpoint.
            StoppedAt(window, web, Source(folder, "Web"), InMain, "web to stop in Main");
            StoppedAt(window, api, Source(folder, "Api"), InMain, "api to stop in Main");
            Assert.Equal("\"Development\"", Evaluate(web.Session, "app.Environment.EnvironmentName"));
            Chosen(window, web);
            Ui.Run(window, AppActions.StepOver);
            StoppedAt(window, web, Source(folder, "Web"), InMain + 1, "the step over in web");
            Assert.Equal("\"Web\"", Evaluate(web.Session, "name"));
            Assert.Equal("\"Api\"", Evaluate(api.Session!, "app.Environment.ApplicationName"));
            Resume(window, web);
            Resume(window, api);

            foreach ((DebugTab tab, string service, string app) in (ReadOnlySpan<(DebugTab, string, string)>)[(web, "web", "Web"), (api, "api", "Api")])
            {
                Task<string> answer = Get(ContainerRunsTests.Published(project, service));
                StoppedAt(window, tab, Source(folder, app), InRequest, $"{service}'s request to stop in its handler");
                Assert.Equal($"\"{service} 1\"", Evaluate(tab.Session!, "Message.Text"));
                Resume(window, tab);
                Assert.Equal($"{service} 1", Ui.Await(answer, $"{service}'s answer", TimeSpan.FromMinutes(1)));
            }
            // Each tab's console is its container's log, which an attach gets none of through the debugger.
            Ui.WaitFor(() => window.Debugger.Output(web.Session).ToString().Contains("Now listening on", StringComparison.Ordinal), "web's log in its console");
            // Where web says it listens in its container links where that container's 8080 is published here.
            string listening = window.Debugger.Output(web.Session).ToString().Split('\n').First(l => l.Contains("Now listening on", StringComparison.Ordinal));
            Assert.Equal([new Uri($"http://localhost:{ContainerRunsTests.Published(project, "web")}/")],
                Ui.LinksIn(web.Console.Links, listening).Select(l => Assert.IsType<WebLink>(l.Target).Address));
            Assert.DoesNotContain(DebugController.AttachedConsole.English, window.Debugger.Output(api.Session).ToString(), StringComparison.Ordinal);

            foreach (string app in (string[])["Web", "Api"])
            {
                window.Debugger.Breakpoints.Toggle(Source(folder, app), InMain);
                window.Debugger.Breakpoints.Toggle(Source(folder, app), InRequest);
            }
            // The engine starts api again by itself: it is attached to again, as a restart of the run's would, and answers.
            DebugSession apiBefore = api.Session!;
            Docker.Run("restart", "--time", "1", ContainerRunsTests.Container(project, "api"));
            Ui.WaitFor(() => Tab(window, "api").Session is { State: DebugState.Running } again && again != apiBefore,
                () => $"api, started again by the engine, to run under the debugger again ({window.Status}; {ContainerRunsTests.Run(window)})", TimeSpan.FromMinutes(2));
            Assert.Equal("api 1", Ui.Await(Get(ContainerRunsTests.Published(project, "api")), "api's answer once its engine started it again", TimeSpan.FromMinutes(1)));
            Assert.True(web.IsLive, "The engine's restart of api ended web's session");
            api = Tab(window, "api");

            ContainersView view = ContainerServicesTests.Shown(window);
            string cacheStarted = ContainerRunsTests.Started(project, "cache");
            DebugSession webBefore = web.Session!;
            Ui.WaitFor(() => view.Choose(r => r.Kind == ContainerRowKind.Project && r.Project?.Name == project), $"{project}'s row");
            Assert.True(window.Perform(AppActions.ContainerRestart), $"Restart could not run on {project}: {window.Status}");
            Ui.WaitFor(() => window.Actions.Work.Of(AppActions.ContainerRestart) is null, $"{project}'s restart", TimeSpan.FromMinutes(3));
            Assert.Equal("Compose: compose.yaml: restarted its services", window.Status);
            Assert.NotEqual(cacheStarted, ContainerRunsTests.Started(project, "cache"));
            web = Tab(window, "web");
            api = Tab(window, "api");
            Ui.WaitFor(() => web.Session is { State: DebugState.Running } && web.Session != webBefore && api.Session is { State: DebugState.Running },
                "web and api to run under the debugger again");

            ContainerServicesTests.Act(window, view, project, "api", AppActions.ContainerStop);
            Ui.WaitFor(() => !api.IsLive && ContainerRunsTests.StatesNow(project)?.GetValueOrDefault("api") == "exited", "api's session to end and its container to stop",
                TimeSpan.FromMinutes(2));
            Assert.True(web.IsLive, "Stop of api ended web's session");
            AnswersStarted(window, view, project, project + "/api", r => r.Kind == ContainerRowKind.Service && r.Service == "api");
            Assert.True(web.IsLive, "Start of api ended web's session");
            ContainerServicesTests.Act(window, view, project, "api", AppActions.ContainerStop);
            AnswersStarted(window, view, project, "the project", r => r.Kind == ContainerRowKind.Project);
            Assert.True(web.IsLive, "Start of the project, web running, ended web's session");
            ContainerServicesTests.Act(window, view, project, "web", AppActions.ContainerRemove);
            Ui.Settle();
            Ui.ClickButton(window.Asked!, ContainerWords.Remove.Shown);
            Ui.WaitFor(() => !web.IsLive && ContainerRunsTests.StatesNow(project) is { } states && !states.ContainsKey("web"), "web's session to end and its container to go", TimeSpan.FromMinutes(2));
            Assert.Equal("running", ContainerRunsTests.States(project)["cache"]);

            ContainerServicesTests.Act(window, view, project, "cache", AppActions.ContainerStop);
            Ui.WaitFor(() => window.Actions.Work.Of(AppActions.ContainerStop) is null, "cache to stop", TimeSpan.FromMinutes(1));
            ContainerServicesTests.Act(window, view, project, "api", AppActions.ContainerStop);
            Ui.WaitFor(() => !window.IsRunning, "the run's log to end with the last of its services", TimeSpan.FromMinutes(1));
            AnswersStarted(window, view, project, "api, every service stopped,", r => r.Kind == ContainerRowKind.Service && r.Service == "api");
            Assert.True(window.IsRunning, "The run, a service of it started again, is not under way");

            Ui.WaitFor(() => view.Choose(r => r.Kind == ContainerRowKind.Project && r.Project?.Name == project), $"{project}'s row");
            Assert.True(window.Perform(AppActions.ContainerStop), $"Stop could not run on {project}: {window.Status}");
            Docker.TakenDown(project, "the project's Stop to take the run down");
            Ui.WaitFor(() => !window.IsRunning, "the run's log to stop being followed");
            Assert.Null(window.Builds.Containers);
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take every container down");
        }
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "both sessions to end with the run");
        window.Close();
    }

    /// <summary>Start of the row chosen once api is stopped, api then debugged again and answering.</summary>
    private static void AnswersStarted(MainWindow window, ContainersView view, string project, string started, Func<ContainerRow, bool> row)
    {
        Ui.WaitFor(() => view.Rows.Any(r => r.Kind == ContainerRowKind.Service && r.Project?.Name == project && r.Service == "api" && r.Containers.All(c => !c.IsRunning)),
            "api's row to show it stopped", TimeSpan.FromMinutes(2));
        Ui.WaitFor(() => view.Choose(r => r.Project?.Name == project && row(r)), $"{started}'s row");
        Assert.True(window.Perform(AppActions.ContainerStart), $"Start could not run on {started}: {window.Status}");
        Ui.WaitFor(() => window.Actions.Work.Of(AppActions.ContainerStart) is null, $"Start of {started}", TimeSpan.FromMinutes(3));
        Assert.True(Ui.Pumped(() => window.Debugger.Tabs.Any(t => t.Name == "api" && t.IsLive && t.Session is { State: DebugState.Running }), TimeSpan.FromMinutes(1)),
            $"api, started again by Start of {started}, waits at its start with no debugger: {window.Status}\n{ContainerRunsTests.Run(window)}");
        Assert.Equal("api 1", Ui.Await(Get(ContainerRunsTests.Published(project, "api")), $"api's answer after Start of {started}", TimeSpan.FromMinutes(1)));
    }

    /// <summary>A debugged service with <c>restart: on-failure</c> that ends with an error, twice: each time its engine starts it again,
    /// it is attached to again and answers; the console says so the first time, then how often (#4348). The second time neither
    /// the engine's events nor the debugger's <c>docker exec</c>, which stays as it was, tell of it: the run sees the start in the
    /// container's state, and ends the session whose program has gone.</summary>
    private void A_debugged_service_its_restart_policy_starts_again_after_each_crash_is_attached_to_again_and_counted()
    {
        Assert.SkipWhen(ready.WhyNot is not null, ready.WhyNot ?? string.Empty);
        (string folder, string project) = ready.Scratch.Take("dbgpolicy");
        string compose = File.ReadAllText(Path.Combine(folder, "compose.yaml"));
        TestFolders.Write(folder, "compose.yaml", compose.Replace("  api:\n", "  api:\n    restart: on-failure\n", StringComparison.Ordinal));
        string programs = TestFolders.Create("dbgpolicy-engine-");
        string deaf = Path.Combine(programs, "deaf");
        // A shell's script is no program on Windows, where the second start is heard as the first.
        ContainerEngine? engine = OperatingSystem.IsWindows() ? null : new ContainerEngine(cli: StandInProgram.Write(Path.Combine(programs, "docker"), $"""
            #!/bin/sh
            case "$*" in
              events*) '{ContainerEngine.Shared.Cli}' "$@" | while IFS= read -r line; do [ -e '{deaf}' ] || printf '%s\n' "$line"; done ;;
              exec*{Passenger.Dap.AdapterFlags.Interpreter}*) '{ContainerEngine.Shared.Cli}' "$@"; while [ -e '{deaf}' ]; do sleep 1; done ;;
              *) exec '{ContainerEngine.Shared.Cli}' "$@" ;;
            esac

            """));
        MainWindow window = ContainerRunsTests.Open(folder, engine: engine);
        Assert.True(window.SelectConfiguration("Compose: compose.yaml"));
        try
        {
            Debugged(window, "the services to come up debugged");
            DebugSession? before = Tab(window, "api").Session;
            // Up before it listens, its port takes a request and drops it, which would pass for the crash asked for.
            Assert.Equal("api 1", Ui.Await(Get(ContainerRunsTests.Published(project, "api")), "api's answer before it is ended", TimeSpan.FromMinutes(1)));
            foreach (int crash in (int[])[1, 2])
            {
                if (crash == 2)
                {
                    File.WriteAllText(deaf, string.Empty);
                }
                int port = ContainerRunsTests.Published(project, "api");
                Task ended = Waiting.Apart(async () =>
                {
                    try
                    {
                        await Http.GetAsync(new Uri($"http://localhost:{port}/end"));
                    }
                    catch (HttpRequestException)
                    {
                        // It ended before it answered.
                    }
                });
                Ui.WaitFor(() => window.Debugger.Tabs.Any(t => t is { Name: "api", IsLive: true, Session: { State: DebugState.Running } now } && now != before),
                    () => $"api to run under the debugger again after crash {crash} ({window.Status}; {ContainerRunsTests.Run(window)})", TimeSpan.FromMinutes(2));
                Ui.Await(ended, $"the request that ended api, crash {crash}");
                Assert.True(before!.State == DebugState.Ended, $"The session of the program that crash {crash} ended is still {before.State}");
                before = window.Debugger.Tabs.Single(t => t is { Name: "api", IsLive: true }).Session;
                Assert.Equal("api 1", Ui.Await(Get(ContainerRunsTests.Published(project, "api")), $"api's answer after crash {crash}", TimeSpan.FromMinutes(1)));
            }
            string said = ContainerRunsTests.Run(window);
            Assert.Equal(2, said.Split(LaunchWords.AttachingAfterEngineRestart.English).Length);
            Assert.Equal(2, said.Split(LaunchWords.AttachedAfterEngineRestarts(2).English).Length);
        }
        finally
        {
            File.Delete(deaf);
            Docker.Stopped(window, project, "Stop to take the services down");
            window.Close();
        }
    }

    /// <summary>Under a umask of 077 on Linux, whose engine keeps a mount's owners and modes, web's image says USER app, which
    /// could read neither the build, the hold's folder nor its files: web runs as the person instead, is held at its start for a breakpoint
    /// in Main, and is reached through tools cached under that umask. Those run in a container that stays its image's user too, where docker cp keeps
    /// their owner and modes.</summary>
    private void A_service_whose_image_runs_as_its_app_user_is_held_and_debugged_where_a_umask_of_077_makes_every_file_the_persons_alone()
    {
        Assert.SkipWhen(ready.WhyNot is not null, ready.WhyNot ?? string.Empty);
        if (!OperatingSystem.IsLinux())
        {
            return;
        }
        (string folder, string project) = ready.Scratch.Take("dbgumask");
        uint umask = Umask(0x3F);
        try
        {
            string tools = TestFolders.Create("dbgumask-tools-");
            foreach (string made in ContainerToolsSource.Default(Passenger.App.Updates.ReleaseFeed.Default).Local.Where(Directory.Exists).SelectMany(Directory.EnumerateDirectories))
            {
                WebLanguagesTests.CopyFolder(made, Path.Combine(tools, Path.GetFileName(made)));
            }
            PersonsAlone(tools);
            PersonsAlone(folder);
            ContainerToolsSource source = new([tools], Passenger.App.Updates.ReleaseFeed.Default, Path.Combine(tools, "cache"));
            string deployed = Docker.Run(["run", "-d", "--label", Docker.RunLabel, "--user", "1654", "--entrypoint", "sleep", SupportedVersions.Images.Containers.DotnetAspnet, "600"]).Trim();
            try
            {
                ContainerReach reach = Ui.Await(ContainerTools.ReachAsync(ContainerEngine.Shared, deployed, source, null, TestContext.Current.CancellationToken),
                    "the tools to run in a container as its image's own user", TimeSpan.FromMinutes(2));
                Assert.Equal(deployed, reach.Container);
            }
            finally
            {
                Docker.Run(["rm", "-f", deployed]);
            }
            MainWindow window = ContainerRunsTests.Open(folder, tools: source);
            Assert.True(window.SelectConfiguration("Compose: compose.yaml"));
            try
            {
                window.Debugger.Breakpoints.Toggle(Source(folder, "Web"), InMain);
                Debugged(window, "the services to come up debugged");
                DebugTab web = Tab(window, "web");
                StoppedAt(window, web, Source(folder, "Web"), InMain, "web held at its start and stopped in Main");
                string container = ContainerRunsTests.Container(project, "web");
                string image = Docker.Run("inspect", "-f", "{{.Image}}", container).Trim();
                string hold = Docker.Run("inspect", "-f", "{{range .Mounts}}{{if eq .Destination \"/passenger/hold\"}}{{.Source}}{{end}}{{end}}", container).Trim();
                Assert.NotEqual(string.Empty, Docker.Run("image", "inspect", "-f", "{{.Config.User}}", image).Trim());
                Assert.Equal(DotnetProcesses.UserAndGroup, Docker.Run("inspect", "-f", "{{.Config.User}}", container).Trim());
                Assert.True(File.GetUnixFileMode(Path.Combine(hold, "web")) == (UnixFileMode.UserRead | UnixFileMode.UserWrite), $"The hold's file was made {File.GetUnixFileMode(Path.Combine(hold, "web"))}, so this shows nothing of the umask");
                Resume(window, web);
                Assert.Equal("web 1", Ui.Await(Get(ContainerRunsTests.Published(project, "web")), "web's answer", TimeSpan.FromMinutes(1)));
            }
            finally
            {
                Docker.Stopped(window, project, "Stop to take the services down");
                window.Close();
            }
        }
        finally
        {
            Umask(umask);
        }

        static void PersonsAlone(string top)
        {
            foreach (string path in Directory.EnumerateFileSystemEntries(top, "*", SearchOption.AllDirectories).Prepend(top))
            {
                File.SetUnixFileMode(path, File.GetUnixFileMode(path) & (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute));
            }
        }
    }

    [System.Runtime.InteropServices.LibraryImport("libc", EntryPoint = "umask")]
    private static partial uint Umask(uint mask);

    /// <summary>A run of several parts in the folder's passenger-runs.json, a Compose part bringing up web (and cache, which it
    /// depends on), then a command: Debug of the run debugs web as compose.yaml's own configuration's Debug does, in a Debug
    /// tab of its own stopping at Main's breakpoint, the part's Run window tab following the containers' log and the command
    /// after it run once they are up; Stop ends web's session and takes the containers down.</summary>
    private void A_runs_Compose_part_debugs_its_dotnet_service_to_a_breakpoint_under_the_runs_Debug_and_Stop_takes_it_down()
    {
        Assert.SkipWhen(ready.WhyNot is not null, ready.WhyNot ?? string.Empty);
        (string folder, string project) = ready.Scratch.Take("dbgparts");
        string host = Dotnet.Host().Replace("\\", "/", StringComparison.Ordinal);
        TestFolders.Write(folder, Passenger.Workspace.RunsFile.FileName, $$"""
            { "passengerRuns": 1, "runs": [ { "name": "Stack", "parts": [
              { "compose": ["compose.yaml"], "services": ["web"] },
              { "command": "\"{{host}}\" --version", "name": "after" }
            ] } ] }
            """);
        MainWindow window = ContainerRunsTests.Open(folder);
        window.Debugger.Breakpoints.Toggle(Source(folder, "Web"), InMain);
        try
        {
            Ui.WaitFor(() => window.SelectConfiguration("Stack"), () => $"the folder's run to be listed ({string.Join(", ", window.Configurations.Select(c => c.Name))})");
            Debugged(window, "the run's Compose part to come up with web under the debugger");
            DebugTab web = Tab(window, "web");
            StoppedAt(window, web, Source(folder, "Web"), InMain, "web to stop in Main under the run's Debug");
            Assert.False(web.Session!.IsLocal, "web's program was taken for one of this machine's");
            Assert.DoesNotContain(window.Debugger.Tabs, t => t.Name == "api");
            Assert.Contains("web", window.Builds.ProjectsOf("Stack").Debugged);
            Ui.WaitFor(() => window.RunParts.Select(p => p.Name).SequenceEqual(["compose: web", "after"])
                    && window.RunParts[1] is { State: PartState.Ended } after && after.Runner.Shown().ToString().Contains("Process finished with exit code 0", StringComparison.Ordinal),
                () => $"the Compose part's tab and the command after it, run once its services were up ({string.Join("; ", window.RunParts.Select(p => $"{p.Name} {p.Said}"))}; {window.Status})");
            Assert.True(window.RunParts[0].IsRunning && window.RunParts[0].Console == window.BottomPanel.Run,
                $"The Compose part's tab is not the Run window's console following its log: {window.RunParts[0].Said}");
            Resume(window, web);
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take the run's containers down");
        }
        Ui.WaitFor(() => !window.Debugger.IsDebugging && !window.IsRunning, "web's session to end with the run");
        window.Close();
    }

    private void Hot_Reload_reaches_a_paused_service_and_Run_with_Hot_Reload_applies_an_edit_and_restarts_a_service_for_a_rude_one()
    {
        Assert.SkipWhen(ready.WhyNot is not null, ready.WhyNot ?? string.Empty);
        (string folder, string project) = SharedShop();
        MainWindow window = OpenShared(languageServer: true);
        string message = Path.Combine(folder, "Web", "Message.cs");
        try
        {
            window.OpenFile(Path.Combine(folder, "compose.yaml"));
            Ui.Settle();
            Passenger.App.Workspace.OpenDocument compose = window.EditorArea.Active!;
            RunTarget target = window.RunTargets(compose).Single(t => t.Service == "web");
            window.Debugger.Breakpoints.Toggle(Source(folder, "Web"), InRequest);
            Assert.Null(Ui.Await(window.RunTarget(target, RunStart.Debug), "web to come up under the debugger", TimeSpan.FromMinutes(5)));
            DebugTab web = Tab(window, "web");
            Assert.DoesNotContain(window.Debugger.Tabs, t => t.Name == "api");

            Task<string> answer = Get(ContainerRunsTests.Published(project, "web"));
            StoppedAt(window, web, Source(folder, "Web"), InRequest, "web's request to stop in its handler");
            window.OpenFile(message);
            Ui.Settle();
            Typing.Replace(window, "\"web 1\"", "\"web 2\"");
            Assert.NotNull(window.Debugger.HotReload);
            Resume(window, web);
            Assert.Equal("web 2", Ui.Await(answer, "web's answer after the edit", TimeSpan.FromMinutes(1)));
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging && Docker.NoneLeft(project),
                "Stop to end web's session and take it down", TimeSpan.FromMinutes(2));
            window.Debugger.Breakpoints.Toggle(Source(folder, "Web"), InRequest);

            Assert.True(window.SelectConfiguration("Compose: compose.yaml"));
            Assert.Null(Ui.Await(window.Builds.RunAsync(hotReload: true), "the services to come up with Hot Reload", TimeSpan.FromMinutes(5)));
            Ui.WaitFor(() => window.Debugger.Running.Count == 2, "web and api to be attached to for Hot Reload");
            Assert.False(window.Debugger.IsDebugging, "Run with Hot Reload debugged its services");
            int port = ContainerRunsTests.Published(project, "web");
            Assert.Equal("web 2", Ui.Await(Get(port), "web's answer", TimeSpan.FromMinutes(1)));

            // Another program debugged meanwhile, with Hot Reload of its own, takes nothing from them.
            string looping = Debugging.Helpers.Debuggees.Program("LoopingConsoleApp");
            LaunchPlan other = new() { Name = "Looping", Program = looping, Arguments = ["sleep"], WorkingDirectory = Path.GetDirectoryName(looping)! };
            Assert.Null(Ui.Await(window.Debugger.StartAsync(other), "another program to be debugged beside the run"));
            Assert.NotNull(window.Debugger.HotReload);
            window.OpenFile(message);
            Ui.Settle();
            Typing.Replace(window, "\"web 2\"", "\"web 3\"");
            Ui.Run(window, AppActions.ApplyHotReloadChanges);
            Assert.Equal("web 3", Ui.Await(Get(port), "web's answer after Apply with another program debugged", TimeSpan.FromMinutes(1)));
            Typing.Replace(window, "\"web 3\"", "\"web 5\"");
            Assert.True(window.Perform(AppActions.Save), $"Save could not run: {window.Status}");
            Ui.Settle();
            Assert.Equal("web 5", Ui.Await(Get(port), "web's answer after a save with another program debugged", TimeSpan.FromMinutes(1)));
            _ = window.Debugger.StopAsync("Looping");
            Ui.WaitFor(() => !window.Debugger.IsDebugging, "the other program to end with Stop");

            // A field's type the runtime cannot change, so web is built again and restarted.
            Typing.Replace(window, "public static int Count;", "public static long Count;");
            Typing.Replace(window, "\"web 5\"", "\"web 4\"");
            Ui.Run(window, AppActions.ApplyHotReloadChanges);
            Ui.WaitFor(() => window.Status?.Contains("restarted web to apply changes", StringComparison.Ordinal) == true, $"web to be restarted for the edit: {window.Status}",
                TimeSpan.FromMinutes(3));
            Assert.Equal(HotReloadResult.RestartNeeded, window.Debugger.LastApplied?.Result);
            Assert.Equal("web 4", Ui.Await(Get(ContainerRunsTests.Published(project, "web")), "web's answer after its restart", TimeSpan.FromMinutes(1)));
            Ui.WaitFor(() => window.Debugger.Running.Count == 2, "web to be attached to again after its restart");
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take every container down");
        }
        Ui.WaitFor(() => window.Debugger.Running.Count == 0, "the Hot Reload sessions to end with Stop");
        window.Close();
    }

    /// <summary>An edit typed while Run with Hot Reload brings its services up, held after their build and before they are
    /// attached to, is one Apply Hot Reload Changes applies once they run: web then answers as the edited code does.</summary>
    private void An_edit_made_while_Run_with_Hot_Reload_brings_its_services_up_is_applied_once_they_run()
    {
        Assert.SkipWhen(ready.WhyNot is not null, ready.WhyNot ?? string.Empty);
        (string folder, string project) = SharedShop();
        MainWindow window = OpenShared(languageServer: true);
        TaskCompletionSource edited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            Assert.True(window.SelectConfiguration("Compose: compose.yaml"));
            Task held = window.Builds.HoldNextUp(edited.Task);
            Task<Words?> running = window.Builds.RunAsync(hotReload: true);
            Ui.PumpUntil(() => held.IsCompleted || running.IsCompleted, "Run with Hot Reload to build and come to its up", TimeSpan.FromMinutes(5));
            Assert.False(running.IsCompleted, $"Run with Hot Reload ended before its up: {(running.IsCompleted ? running.Result : null)}");
            // Not settled: the start holds the window's background work until its services are up.
            window.OpenFile(Path.Combine(folder, "Web", "Message.cs"));
            Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
            editor.Focus();
            editor.Select(new Passenger.Text.TextRange(editor.Document.Snapshot.ToString().IndexOf("web 1", StringComparison.Ordinal), "web 1".Length));
            window.KeyTextInput("web 2");
            Assert.Contains("\"web 2\"", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

            edited.SetResult();
            string? refused = Ui.Await(running, "the services to come up with Hot Reload", TimeSpan.FromMinutes(5))?.English;
            Assert.True(refused is null, $"{refused}{Ui.BuildErrors(window)}\n{ContainerRunsTests.Run(window)}");
            Ui.WaitFor(() => window.Debugger.Running.Count == 2, "web and api to be attached to for Hot Reload");
            int port = ContainerRunsTests.Published(project, "web");
            Assert.Equal("web 1", Ui.Await(Get(port), "web's answer as it was built", TimeSpan.FromMinutes(1)));
            Ui.Run(window, AppActions.ApplyHotReloadChanges);
            Assert.True(window.Debugger.LastApplied?.Result == HotReloadResult.Applied,
                $"The edit made while the services came up was not applied: {window.Debugger.LastApplied?.Said}");
            Assert.Equal("web 2", Ui.Await(Get(port), "web's answer after Apply", TimeSpan.FromMinutes(1)));
        }
        finally
        {
            edited.TrySetResult();
            Docker.Stopped(window, project, "Stop to take every container down");
        }
        Ui.WaitFor(() => window.Debugger.Running.Count == 0, "the Hot Reload sessions to end with Stop");
        window.Close();
    }

    /// <summary>Under Run with Hot Reload, an edit typed while Rerun's restart of web, and then Hot Reload's restart of both
    /// services for edits it cannot apply, is held after their build is one Apply Hot Reload Changes applies once they run
    /// again: each restarted session follows the edits from its build's save, not from its attach.</summary>
    private void An_edit_made_while_Rerun_or_Hot_Reloads_restart_is_held_after_its_build_is_applied_once_the_services_run_again()
    {
        Assert.SkipWhen(ready.WhyNot is not null, ready.WhyNot ?? string.Empty);
        (string folder, string project) = SharedShop();
        MainWindow window = OpenShared(languageServer: true);
        TaskCompletionSource rerunEdited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource restartEdited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            Assert.True(window.SelectConfiguration("Compose: compose.yaml"));
            HotReloadRun(window);
            int port = ContainerRunsTests.Published(project, "web");

            window.OpenFile(Path.Combine(folder, "Web", "Message.cs"));
            Ui.Settle();
            Typing.Replace(window, "\"web 1\"", "\"web 2\"");
            // Saved, so the save's apply has ended before Rerun builds the edit.
            Assert.True(window.Perform(AppActions.Save), $"Save could not run: {window.Status}");
            Ui.Settle();
            Task rerunHeld = window.Builds.HoldNextUp(rerunEdited.Task);
            Task<Words?> rerunning = window.Builds.RerunAsync();
            Ui.PumpUntil(() => rerunHeld.IsCompleted || rerunning.IsCompleted, "Rerun to build web and come to its restart", TimeSpan.FromMinutes(5));
            Assert.False(rerunning.IsCompleted, $"Rerun ended before its restart: {(rerunning.IsCompleted ? rerunning.Result : null)}");
            Typed(window, "web 2", "web 3");
            rerunEdited.SetResult();
            string? reran = Ui.Await(rerunning, "Rerun to restart web", TimeSpan.FromMinutes(5))?.English;
            Assert.True(reran?.Contains("restarted web with the new build", StringComparison.Ordinal) == true, $"{reran}{Ui.BuildErrors(window)}\n{ContainerRunsTests.Run(window)}");
            Ui.WaitFor(() => window.Debugger.Running.Count == 2, "web to be attached to again after Rerun");
            Assert.Equal("web 2", Ui.Await(Get(port), "web's answer as Rerun built it", TimeSpan.FromMinutes(1)));
            Applied(window, "The edit made while Rerun's restart was held");
            Assert.Equal("web 3", Ui.Await(Get(port), "web's answer after Apply", TimeSpan.FromMinutes(1)));

            // A field's type the runtime cannot change, in each service, so both are built again and restarted.
            window.OpenFile(Path.Combine(folder, "Api", "Message.cs"));
            Ui.Settle();
            Typing.Replace(window, "public static int Count;", "public static long Count;");
            window.OpenFile(Path.Combine(folder, "Web", "Message.cs"));
            Ui.Settle();
            Typing.Replace(window, "public static int Count;", "public static long Count;");
            Typing.Replace(window, "\"web 3\"", "\"web 4\"");
            Task restartHeld = window.Builds.HoldNextUp(restartEdited.Task);
            Ui.Run(window, AppActions.ApplyHotReloadChanges, settle: false);
            Ui.PumpUntil(() => restartHeld.IsCompleted, "Hot Reload's restart to build and come to its restart", TimeSpan.FromMinutes(5));
            Typed(window, "web 4", "web 5");
            restartEdited.SetResult();
            Ui.WaitFor(() => window.Status?.Contains("to apply changes", StringComparison.Ordinal) == true && window.Debugger.Running.Count == 2,
                $"web and api to be restarted for the edits and attached to again: {window.Status}", TimeSpan.FromMinutes(3));
            Assert.Equal(HotReloadResult.RestartNeeded, window.Debugger.LastApplied?.Result);
            Assert.Equal("web 4", Ui.Await(Get(ContainerRunsTests.Published(project, "web")), "web's answer as its restart built it", TimeSpan.FromMinutes(1)));
            Applied(window, "The edit made while Hot Reload's restart was held");
            Assert.Equal("web 5", Ui.Await(Get(ContainerRunsTests.Published(project, "web")), "web's answer after Apply", TimeSpan.FromMinutes(1)));
        }
        finally
        {
            rerunEdited.TrySetResult();
            restartEdited.TrySetResult();
            Docker.Stopped(window, project, "Stop to take every container down");
        }
        Ui.WaitFor(() => window.Debugger.Running.Count == 0, "the Hot Reload sessions to end with Stop");
        window.Close();
    }

    /// <summary>Under Run with Hot Reload, an edit applied to web and then the Containers window's Restart of web, which runs
    /// it again on its build without the edit: Apply Hot Reload Changes applies the edit again, the restarted session taking
    /// the ended one's edits since the build as still to apply.</summary>
    private void An_edit_applied_before_a_Restart_without_a_build_is_applied_again_once_the_service_runs()
    {
        Assert.SkipWhen(ready.WhyNot is not null, ready.WhyNot ?? string.Empty);
        (string folder, string project) = SharedShop();
        MainWindow window = OpenShared(languageServer: true);
        try
        {
            Assert.True(window.SelectConfiguration("Compose: compose.yaml"));
            HotReloadRun(window);
            int port = ContainerRunsTests.Published(project, "web");
            window.OpenFile(Path.Combine(folder, "Web", "Message.cs"));
            Ui.Settle();
            Typing.Replace(window, "\"web 1\"", "\"web 2\"");
            Applied(window, "The edit before the restart");
            Assert.Equal("web 2", Ui.Await(Get(port), "web's answer after Apply", TimeSpan.FromMinutes(1)));

            ContainersView view = ContainerServicesTests.Shown(window);
            Ui.WaitFor(() => view.Choose(r => r.Kind == ContainerRowKind.Service && r.Project?.Name == project && r.Service == "web"), "web's row");
            Assert.True(window.Perform(AppActions.ContainerRestart), $"Restart could not run on web: {window.Status}");
            Ui.WaitFor(() => window.Actions.Work.Of(AppActions.ContainerRestart) is null, "web's restart", TimeSpan.FromMinutes(3));
            Assert.Equal("Compose: compose.yaml: restarted web", window.Status);
            Ui.WaitFor(() => window.Debugger.Running.Count == 2, "web to be attached to again after its restart");
            port = ContainerRunsTests.Published(project, "web");
            Assert.Equal("web 1", Ui.Await(Get(port), "web's answer as built, restarted without a build", TimeSpan.FromMinutes(1)));
            Applied(window, "The edit applied before the restart");
            Assert.Equal("web 2", Ui.Await(Get(port), "web's answer after Apply", TimeSpan.FromMinutes(1)));
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take every container down");
        }
        Ui.WaitFor(() => window.Debugger.Running.Count == 0, "the Hot Reload sessions to end with Stop");
        window.Close();
    }

    /// <summary>Images as deployed under Run with Hot Reload, each image carrying the build made here of the files as saved:
    /// an edit typed while the start is held after it saved the files for the images' build, and one typed while the
    /// Containers window's Restart of web is held after its own save, is one Apply Hot Reload Changes applies once web runs
    /// again, each session following the edits from its images' save, not from its attach.</summary>
    private void In_images_mode_an_edit_made_while_the_start_or_a_restart_builds_the_images_is_applied_once_the_service_runs()
    {
        Assert.SkipWhen(ready.WhyNot is not null, ready.WhyNot ?? string.Empty);
        (string folder, string project) = SharedShop();
        BuildImages(folder, [("Web", "Debug"), ("Api", "Debug")], mapPaths: false);
        MainWindow window = OpenShared(languageServer: true);
        RunConfiguration images = window.Configurations.First(c => c.Kind == RunKind.Compose).Copied() with
        {
            Name = "Shop as deployed",
            Mode = ContainerMode.Images,
            Generated = false,
        };
        window.SetConfigurations([images], images.Name);
        TaskCompletionSource startEdited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource restartEdited = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            window.OpenFile(Path.Combine(folder, "Web", "Message.cs"));
            Ui.Settle();
            Task startHeld = window.Builds.HoldNextUp(startEdited.Task);
            Task<Words?> running = window.Builds.RunAsync(hotReload: true);
            Ui.PumpUntil(() => startHeld.IsCompleted || running.IsCompleted, "Run with Hot Reload to save the files for its images and come to its up", TimeSpan.FromMinutes(5));
            Assert.False(running.IsCompleted, $"Run with Hot Reload ended before its up: {(running.IsCompleted ? running.Result : null)}");
            Typed(window, "web 1", "web 2");
            startEdited.SetResult();
            string? refused = Ui.Await(running, "the images to be built and come up with Hot Reload", TimeSpan.FromMinutes(5))?.English;
            Assert.True(refused is null, $"{refused}\n{ContainerRunsTests.Run(window)}");
            Ui.WaitFor(() => window.Debugger.Running.Count == 2, "web and api to be attached to for Hot Reload");
            int port = ContainerRunsTests.Published(project, "web");
            Assert.Equal("web 1", Ui.Await(Get(port), "web's answer as its image carries it", TimeSpan.FromMinutes(1)));
            Applied(window, "The edit made while the start's images were held after its save");
            Assert.Equal("web 2", Ui.Await(Get(port), "web's answer after Apply", TimeSpan.FromMinutes(1)));

            // Back as built, so the restart's save leaves the files as the images carry them.
            Typed(window, "web 2", "web 1");
            Applied(window, "The edit back to the text built");
            ContainersView view = ContainerServicesTests.Shown(window);
            Ui.WaitFor(() => view.Choose(r => r.Kind == ContainerRowKind.Service && r.Project?.Name == project && r.Service == "web"), "web's row");
            Task restartHeld = window.Builds.HoldNextUp(restartEdited.Task);
            Assert.True(window.Perform(AppActions.ContainerRestart), $"Restart could not run on web: {window.Status}");
            Ui.PumpUntil(() => restartHeld.IsCompleted, "web's restart to save the files for its image and come to its up", TimeSpan.FromMinutes(3));
            Typed(window, "web 1", "web 3");
            restartEdited.SetResult();
            Ui.WaitFor(() => window.Actions.Work.Of(AppActions.ContainerRestart) is null, "web's restart", TimeSpan.FromMinutes(3));
            Assert.Equal("Shop as deployed: restarted web", window.Status);
            Ui.WaitFor(() => window.Debugger.Running.Count == 2, "web to be attached to again after its restart");
            port = ContainerRunsTests.Published(project, "web");
            Assert.Equal("web 1", Ui.Await(Get(port), "web's answer as its image carries it, restarted", TimeSpan.FromMinutes(1)));
            Applied(window, "The edit made while the restart's image was held after its save");
            Assert.Equal("web 3", Ui.Await(Get(port), "web's answer after Apply", TimeSpan.FromMinutes(1)));
        }
        finally
        {
            startEdited.TrySetResult();
            restartEdited.TrySetResult();
            Docker.Stopped(window, project, "Stop to take every container down");
        }
        Ui.WaitFor(() => window.Debugger.Running.Count == 0, "the Hot Reload sessions to end with Stop");
        window.Close();
    }

    /// <summary>Under Debug, an edit applied to web, whose runtime lets no debugger go once Hot Reload has changed its code:
    /// the Debug window's Detach greys, its tip saying why, Find Action's Detach is refused saying so, web answering with the
    /// edit still, and the status bar's way on, Run Service without Debugger, restarts web, which answers as built and takes
    /// the debugger again.</summary>
    private void Detach_of_a_service_Hot_Reload_changed_is_refused_saying_why_and_Run_Service_without_Debugger_restarts_it()
    {
        Assert.SkipWhen(ready.WhyNot is not null, ready.WhyNot ?? string.Empty);
        (string folder, string project) = SharedShop();
        MainWindow window = OpenShared(languageServer: true);
        List<string> said = [];
        using IDisposable following = Ui.FollowStatus(window, said);
        try
        {
            Assert.True(window.SelectConfiguration("Compose: compose.yaml"));
            Debugged(window, "web and api to come up under the debugger");
            DebugTab web = Tab(window, "web");
            Ui.WaitFor(() => web.Session is { State: DebugState.Running }, "web to run under the debugger");
            Chosen(window, web);
            int port = ContainerRunsTests.Published(project, "web");
            window.OpenFile(Path.Combine(folder, "Web", "Message.cs"));
            Ui.Settle();
            Typing.Replace(window, "\"web 1\"", "\"web 2\"");
            Applied(window, "The edit before Detach");
            Assert.Equal("web 2", Ui.Await(Get(port), "web's answer after Apply", TimeSpan.FromMinutes(1)));

            Chosen(window, web);
            window.ShowToolWindow(ToolWindowIds.Debug);
            Ui.Settle();
            string why = DebugController.LetsNoDebuggerGo("web").Shown;
            Avalonia.Controls.Button detach = window.DebugWindow.GetVisualDescendants().OfType<Avalonia.Controls.Button>().Single(b => ActionTips.ActionOf(b) == AppActions.Detach);
            Assert.True(!detach.IsEnabled && Avalonia.Controls.ToolTip.GetTip(detach) is string tip && tip.EndsWith(why, StringComparison.Ordinal),
                $"The Debug window's Detach is {(detach.IsEnabled ? "enabled" : "greyed")} saying {Avalonia.Controls.ToolTip.GetTip(detach) ?? "nothing"}, where it greys saying {why}");
            // Find Action, the keys' way to Detach, says why in the status bar with the way on.
            Ui.Run(window, AppActions.FindAction);
            window.KeyTextInput(ActionTitles.Detach.Shown);
            Ui.Settle();
            Assert.Equal(AppActions.Detach, Assert.IsType<Passenger.App.Navigation.ActionPopup>(window.Popup).Rows[0].Id);
            Ui.Press(window, "ENTER");
            Assert.Equal(why, window.Status);
            Assert.Equal("restart web without the debugger", window.StatusPlace?.Name.English);
            Assert.True(web.IsLive, "Detach, refused, ended web's session");
            Assert.Equal("web 2", Ui.Await(Get(port), "web's answer after Detach was refused, which a held program never gives", TimeSpan.FromMinutes(1)));

            Ui.Click(window.GetVisualDescendants().OfType<Avalonia.Controls.Button>().Single(b => b.Name == "StatusMessage"), settle: false);
            Ui.WaitFor(() => window.Actions.Work.Of(AppActions.ServiceRun) is null && !web.IsLive, "Run Service without Debugger to restart web", TimeSpan.FromMinutes(3));
            Assert.Contains("web of Compose: compose.yaml restarted without the debugger, as its runtime lets no debugger go once Hot Reload has changed its code", said);
            port = ContainerRunsTests.Published(project, "web");
            Assert.Equal("web 1", Ui.Await(Get(port), "web's answer as built, restarted without the debugger", TimeSpan.FromMinutes(1)));
            Assert.DoesNotContain(window.Debugger.Tabs, t => t.Name == "web" && t.IsLive);

            string? attached = Ui.Await(window.Builds.AttachServiceAsync("web"), "Attach to web, restarted", TimeSpan.FromMinutes(2))?.English;
            Assert.True(attached is null, $"Attach to web, restarted without the changes, was refused: {attached}");
            Assert.Contains(window.Debugger.Tabs, t => t.Name == "web" && t.IsLive);
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take every container down");
        }
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the sessions to end with Stop");
        window.Close();
    }

    /// <summary>Under Run with Hot Reload, an edit applied to web: Attach to web debugs it by its Hot Reload session, which its
    /// runtime keeps as its one debugger once its code has changed, its container running on and a request stopping at a
    /// breakpoint in the edited code; Attach to api, which no edit changed, lets its Hot Reload session go and attaches
    /// anew; and Run Service without Debugger restarts web, which then answers as built.</summary>
    private void Attach_under_Run_with_Hot_Reload_debugs_by_its_session_never_stopping_the_service_and_Run_Service_without_Debugger_restarts_it()
    {
        Assert.SkipWhen(ready.WhyNot is not null, ready.WhyNot ?? string.Empty);
        (string folder, string project) = SharedShop();
        MainWindow window = OpenShared(languageServer: true);
        try
        {
            Assert.True(window.SelectConfiguration("Compose: compose.yaml"));
            HotReloadRun(window);
            int port = ContainerRunsTests.Published(project, "web");
            window.OpenFile(Path.Combine(folder, "Web", "Message.cs"));
            Ui.Settle();
            Typing.Replace(window, "\"web 1\"", "\"web 2\"");
            Applied(window, "The edit before Attach");
            Assert.Equal("web 2", Ui.Await(Get(port), "web's answer after Apply", TimeSpan.FromMinutes(1)));

            window.Debugger.Breakpoints.Toggle(Source(folder, "Web"), InRequest);
            string? attached = Ui.Await(window.Builds.AttachServiceAsync("web"), "Attach to web under Run with Hot Reload", TimeSpan.FromMinutes(2))?.English;
            Assert.True(attached is null, $"Attach to web was refused: {attached}\n{ContainerRunsTests.Run(window)}");
            DebugTab web = Tab(window, "web");
            Assert.True(web.IsLive, "web's session ended with Attach");
            Assert.Equal("api", Assert.Single(window.Debugger.Running).Name);
            Assert.Equal("running", ContainerRunsTests.States(project)["web"]);
            Task<string> answer = Get(port);
            StoppedAt(window, web, Source(folder, "Web"), InRequest, "web's request to stop in its handler");
            Assert.Equal("\"web 2\"", Evaluate(web.Session!, "Message.Text"));
            Resume(window, web);
            Assert.Equal("web 2", Ui.Await(answer, "web's answer, debugged by its Hot Reload session", TimeSpan.FromMinutes(1)));
            window.Debugger.Breakpoints.Toggle(Source(folder, "Web"), InRequest);

            attached = Ui.Await(window.Builds.AttachServiceAsync("api"), "Attach to api under Run with Hot Reload", TimeSpan.FromMinutes(2))?.English;
            Assert.True(attached is null, $"Attach to api was refused: {attached}\n{ContainerRunsTests.Run(window)}");
            DebugTab api = Tab(window, "api");
            Ui.WaitFor(() => api.Session is { State: DebugState.Running }, "api to run under the debugger");
            Assert.Empty(window.Debugger.Running);
            Assert.Equal("running", ContainerRunsTests.States(project)["api"]);
            Assert.Equal("api 1", Ui.Await(Get(ContainerRunsTests.Published(project, "api")), "api's answer, attached to", TimeSpan.FromMinutes(1)));

            string? restarted = Ui.Await(window.Builds.RunServiceAsync("web"), "Run Service without Debugger to restart web", TimeSpan.FromMinutes(3))?.English;
            Assert.True(restarted is null, $"Run Service without Debugger was refused: {restarted}\n{ContainerRunsTests.Run(window)}");
            Assert.Contains("restarted without the debugger", window.Status, StringComparison.Ordinal);
            Ui.WaitFor(() => !web.IsLive, "web's session to end with its restart");
            port = ContainerRunsTests.Published(project, "web");
            Assert.Equal("web 1", Ui.Await(Get(port), "web's answer as built, restarted without the debugger", TimeSpan.FromMinutes(1)));
            Assert.True(api.IsLive, "Run Service without Debugger of web ended api's session");
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take every container down");
        }
        Ui.WaitFor(() => !window.Debugger.IsDebugging && window.Debugger.Running.Count == 0, "the sessions to end with Stop");
        window.Close();
    }

    /// <summary>Under Debug, Attach to web, which its Debug tab debugs already, with api's tab chosen and the Debug window
    /// hidden: web's tab is chosen and the window shown, its session the same and running, its container never restarted
    /// and answering, where Attach ended that session with Stop before, its program with it.</summary>
    private void Attach_to_a_service_its_Debug_tab_debugs_shows_that_tab_and_never_stops_it()
    {
        Assert.SkipWhen(ready.WhyNot is not null, ready.WhyNot ?? string.Empty);
        (string folder, string project) = SharedShop();
        MainWindow window = OpenShared(languageServer: false);
        try
        {
            Assert.True(window.SelectConfiguration("Compose: compose.yaml"));
            Debugged(window, "web and api to come up under the debugger");
            DebugTab web = Tab(window, "web");
            DebugTab api = Tab(window, "api");
            Ui.WaitFor(() => web.Session is { State: DebugState.Running } && api.Session is { State: DebugState.Running }, "web and api to run under the debugger");
            DebugSession debugged = web.Session!;
            string started = ContainerRunsTests.Started(project, "web");
            Chosen(window, api);
            window.DockHost.Hide(ToolWindowIds.Debug);

            string? attached = Ui.Await(window.Builds.AttachServiceAsync("web"), "Attach to web, which its tab debugs", TimeSpan.FromMinutes(1))?.English;
            Assert.True(attached is null, $"Attach to web was refused: {attached}\n{ContainerRunsTests.Run(window)}");
            Assert.Equal("web of Compose: compose.yaml is debugged already, in the Debug tab shown", window.Status);
            Assert.Same(web, window.Debugger.Chosen);
            Assert.True(window.DockHost.IsShown(ToolWindowIds.Debug), "Attach left the Debug window hidden");
            Assert.Same(debugged, web.Session);
            Assert.Equal(DebugState.Running, debugged.State);
            Assert.Equal("running", ContainerRunsTests.States(project)["web"]);
            Assert.Equal(started, ContainerRunsTests.Started(project, "web"));
            Assert.Equal("web 1", Ui.Await(Get(ContainerRunsTests.Published(project, "web")), "web's answer, debugged still", TimeSpan.FromMinutes(1)));
            Assert.True(api.IsLive, "Attach to web ended api's session");
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take every container down");
        }
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "both sessions to end with the run");
        window.Close();
    }

    /// <summary>Runs the chosen configuration with Hot Reload, waiting for web and api to be attached to for it.</summary>
    private static void HotReloadRun(MainWindow window)
    {
        string? refused = Ui.Await(window.Builds.RunAsync(hotReload: true), "the services to come up with Hot Reload", TimeSpan.FromMinutes(5))?.English;
        Assert.True(refused is null, $"{refused}{Ui.BuildErrors(window)}\n{ContainerRunsTests.Run(window)}");
        Ui.WaitFor(() => window.Debugger.Running.Count == 2, "web and api to be attached to for Hot Reload");
    }

    /// <summary>Apply Hot Reload Changes, which applies <paramref name="what"/>.</summary>
    private static void Applied(MainWindow window, string what)
    {
        Ui.Run(window, AppActions.ApplyHotReloadChanges);
        Assert.True(window.Debugger.LastApplied?.Result == HotReloadResult.Applied, $"{what} was not applied: {window.Debugger.LastApplied?.Said}");
    }

    /// <summary>Types over text in the editor shown while a start or restart holds the window's background work, so unsettled.</summary>
    private static void Typed(MainWindow window, string old, string typed)
    {
        Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Focus();
        editor.Select(new Passenger.Text.TextRange(editor.Document.Snapshot.ToString().IndexOf(old, StringComparison.Ordinal), old.Length));
        window.KeyTextInput(typed);
        Assert.Contains(typed, editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
    }

    /// <summary>Images as deployed, of builds made here naming the images' own paths (/src, where each Dockerfile copies the
    /// context), so only the path map puts web's stop in the workspace's file, with no SDK image needed; api is a Release
    /// build, which is said, and a third service of api's image with its runtime's diagnostics off runs on undebugged, saying
    /// why. Detach says which service would wait should its engine start it again (#4348).</summary>
    private void In_images_mode_a_service_stops_through_the_path_map_a_Release_build_is_said_and_one_with_diagnostics_off_runs_on_saying_why()
    {
        Assert.SkipWhen(ready.WhyNot is not null, ready.WhyNot ?? string.Empty);
        (string folder, string project) = ready.Scratch.Take("dbgimages");
        BuildImages(folder, [("Web", "Debug"), ("Api", "Release")], mapPaths: true);
        string compose = File.ReadAllText(Path.Combine(folder, "compose.yaml"));
        TestFolders.Write(folder, "compose.yaml", compose.Replace("  web:\n", "  web:\n    restart: unless-stopped\n", StringComparison.Ordinal));
        File.AppendAllText(Path.Combine(folder, "compose.yaml"), "  quiet:\n    build: { context: ., dockerfile: Api/Dockerfile }\n"
            + "    environment: { DOTNET_EnableDiagnostics: \"0\" }\n");
        MainWindow window = ContainerRunsTests.Open(folder);
        RunConfiguration images = window.Configurations.First(c => c.Kind == RunKind.Compose).Copied() with
        {
            Name = "Shop as deployed",
            Mode = ContainerMode.Images,
            Generated = false,
        };
        window.SetConfigurations([images], images.Name);
        window.Debugger.Breakpoints.Toggle(Source(folder, "Web"), InRequest);
        try
        {
            Debugged(window, "the images to be built and debugged");
            Assert.Contains("api: " + ContainerWords.ReleaseBuild.English, window.Status, StringComparison.Ordinal);
            Assert.Contains("quiet runs without the debugger: Its runtime was started with DOTNET_EnableDiagnostics=0", window.Status, StringComparison.Ordinal);
            Assert.DoesNotContain(window.Debugger.Tabs, t => t.Name == "quiet");
            Assert.Equal("running", ContainerRunsTests.States(project)["quiet"]);
            DebugTab web = Tab(window, "web");
            Task<string> answer = Get(ContainerRunsTests.Published(project, "web"));
            StoppedAt(window, web, Source(folder, "Web"), InRequest, "web, built with its image's paths, to stop through the path map");
            Assert.Equal("\"web 1\"", Evaluate(web.Session!, "Message.Text"));
            Resume(window, web);
            Assert.Equal("web 1", Ui.Await(answer, "web's answer", TimeSpan.FromMinutes(1)));

            // Held by .NET's own hold, as its image has it, web alone would wait should its engine start it again: Detach says so.
            window.ShowToolWindow(ToolWindowIds.Run);
            // A service's debug tab chosen, Detach lets go of it alone; with none left, of the run whole.
            while (window.Debugger.Tabs.Count(t => t.IsLive) is > 0 and int live)
            {
                Assert.True(window.Perform(AppActions.Detach), $"Detach did not run on a service: {window.Status}");
                Ui.WaitFor(() => window.Debugger.Tabs.Count(t => t.IsLive) < live, "a service's session to be let go of");
            }
            Assert.True(!window.IsRunning || window.Perform(AppActions.Detach), $"Detach did not run on the run: {window.Status}");
            Ui.WaitFor(() => !window.IsRunning, "the run to be let go of whole");
            Assert.Contains(LaunchWords.WaitsWhenRestarted(engine: "Docker", services: Plural.Listed(Words.Names(["web"])), count: 1).English, ContainerRunsTests.Run(window), StringComparison.Ordinal);
        }
        catch
        {
            Docker.Stopped(window, project, "Stop to take the services down");
            window.Close();
            throw;
        }
        window.Close();
        Docker.TakenDown(project, "the window's close to take down the containers of the run let go of");
    }

    /// <summary>A service whose runtime's debugger is turned off, its diagnostic port left on (which would take a hold, with no
    /// debugger coming to let it go), by its compose environment or by its Dockerfile's ENV (its image's own, which Compose's
    /// model never shows), is never held: under Debug and under Profile it comes up and serves, the run's console saying why
    /// neither reaches it, Debug's status too, and Profile's refusal naming it and why.</summary>
    private void A_service_whose_environment_turns_its_debugger_off_is_never_held_and_serves_under_Debug_and_Profile_saying_why(string offBy)
    {
        Assert.SkipWhen(ready.WhyNot is not null, ready.WhyNot ?? string.Empty);
        (string folder, string project) = ready.Scratch.Take($"dbgoff{offBy.ToLowerInvariant()[..3]}");
        if (offBy == "compose")
        {
            string compose = File.ReadAllText(Path.Combine(folder, "compose.yaml"));
            TestFolders.Write(folder, "compose.yaml", compose.Replace("    depends_on:", "    environment: { DOTNET_EnableDiagnostics_Debugger: \"0\" }\n    depends_on:",
                StringComparison.Ordinal));
        }
        else
        {
            // Fast mode runs the runtime stage, base, whose ENV is the image's environment.
            string dockerfile = File.ReadAllText(Path.Combine(folder, "Web", "Dockerfile"));
            TestFolders.Write(folder, "Web/Dockerfile", dockerfile.Replace("EXPOSE 8080\n", "EXPOSE 8080\nENV DOTNET_EnableDiagnostics_Debugger=0\n", StringComparison.Ordinal));
        }
        MainWindow window = ContainerRunsTests.Open(folder);
        RunConfiguration marked = window.Configurations.First(c => c.Kind == RunKind.Compose).Copied() with
        {
            Name = "Shop, web debugged",
            ServiceActions = new Dictionary<string, ServiceStart> { ["web"] = ServiceStart.Debug, ["api"] = ServiceStart.Run },
            Generated = false,
        };
        window.SetConfigurations([marked], marked.Name);
        try
        {
            const string Why = "Its runtime was started with DOTNET_EnableDiagnostics_Debugger=0, which turns its debugger off: nothing can attach to it";
            foreach ((string by, Func<Task<Words?>> start) in (ReadOnlySpan<(string, Func<Task<Words?>>)>)[("debugger", () => window.DebugAsync()),
                ("profiler", () => window.ProfileAsync())])
            {
                string? refused = Ui.Await(start(), $"the run to come up under the {by}", TimeSpan.FromMinutes(5))?.English;
                if (by == "debugger")
                {
                    Assert.True(refused is null, $"{refused}{Ui.BuildErrors(window)}\n{ContainerRunsTests.Run(window)}");
                    Assert.Contains($"web runs without the debugger: {Why}", window.Status, StringComparison.Ordinal);
                }
                else
                {
                    Assert.Equal($"Shop, web debugged started no .NET service the profiler can reach (web: {Why})", refused);
                }
                Assert.Contains($"web: {Why}", ContainerRunsTests.Run(window), StringComparison.Ordinal);
                int port = ContainerRunsTests.Published(project, "web");
                Assert.True(Ui.Pumped(() => ContainerRunsTests.Answer(port) == "web 1", TimeSpan.FromMinutes(1)),
                    $"web, under the {by}, did not answer: it was held at its start with nothing to let it go");
                Assert.DoesNotContain(window.Debugger.Tabs, t => t.Name == "web" && t.IsLive);
                Assert.Null(window.Profiling);
                Docker.Stopped(window, project, $"Stop to take the services down after the {by}'s run");
                Ui.WaitFor(() => !window.IsRunning, "the run's log to stop being followed");
            }
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take the services down");
            window.Close();
        }
    }

    /// <summary>A port Passenger chose for a service that something else on the machine takes before the engine publishes it
    /// (a listener the test opens there on IPv6's and IPv4's every address, while Debug's up is held) is chosen again: it comes up
    /// published on another port, held and attached there (a request to it stops at a breakpoint), the browser opened at it,
    /// and the run's console says which port was taken. Without the choice made again, the run fails with the engine's
    /// "address already in use".</summary>
    private void A_port_Passenger_chose_that_is_taken_before_up_is_chosen_again_and_the_service_comes_up_debugged_on_another()
    {
        Assert.SkipWhen(ready.WhyNot is not null, ready.WhyNot ?? string.Empty);
        (string folder, string project) = SharedShop();
        MainWindow window = OpenShared(languageServer: false);
        window.Debugger.Breakpoints.Toggle(Source(folder, "Api"), InRequest);
        Assert.True(window.SelectConfiguration("Compose: compose.yaml"));
        TaskCompletionSource taken = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task held = window.Builds.HoldNextUp(taken.Task);
        System.Net.Sockets.TcpListener? holder = null;
        try
        {
            Task<Words?> debugging = window.DebugAsync();
            Ui.PumpUntil(() => held.IsCompleted || debugging.IsCompleted, "Debug to choose its ports and come to its up", TimeSpan.FromMinutes(5));
            Assert.False(debugging.IsCompleted, $"Debug ended before its up: {(debugging.IsCompleted ? debugging.Result : null)}");
            // api is the configuration's browser's: the port chosen for it, taken at [::] too, where Docker Desktop binds it.
            int chosen = window.Builds.Containers!.Plan.Ports!.Of("api").Single();
            holder = System.Net.Sockets.TcpListener.Create(chosen);
            holder.Start();
            taken.SetResult();
            string? refused = Ui.Await(debugging, "Debug to come up with api on another port", TimeSpan.FromMinutes(5))?.English;
            Assert.True(refused is null, $"{refused}{Ui.BuildErrors(window)}\n{ContainerRunsTests.Run(window)}");
            int now = ContainerRunsTests.Published(project, "api");
            Assert.NotEqual(chosen, now);
            Assert.Equal([now], window.Builds.Containers!.Plan.Ports!.Of("api"));
            Assert.Contains($"api's port {chosen} was taken before the engine could publish it: published on {now} instead", ContainerRunsTests.Run(window),
                StringComparison.Ordinal);
            Ui.WaitFor(() => window.Browsed.Any(u => u.Port == now), $"the browser to open at api's new port {now}", TimeSpan.FromMinutes(1));

            DebugTab api = Tab(window, "api");
            Task<string> answer = Get(now);
            StoppedAt(window, api, Source(folder, "Api"), InRequest, "api's request on its new port to stop in its handler");
            Resume(window, api);
            Assert.Equal("api 1", Ui.Await(answer, "api's answer on its new port", TimeSpan.FromMinutes(1)));
        }
        finally
        {
            taken.TrySetResult();
            holder?.Dispose();
            Docker.Stopped(window, project, "Stop to take the services down");
            window.Close();
        }
    }

    /// <summary>Writes ContainerRunsTests' Compose solution with these tests' Program.cs and Message.cs.</summary>
    private static void WriteShop(string folder, string project)
    {
        ContainerRunsTests.WriteShop(folder, project);
        foreach (string app in (string[])["Web", "Api"])
        {
            TestFolders.Write(folder, $"{app}/Program.cs", Program);
            TestFolders.Write(folder, $"{app}/Message.cs",
                $"public static class Message\n{{\n    public static int Count;\n\n    public static string Text => \"{app.ToLowerInvariant()} 1\";\n}}\n");
        }
    }

    private (string Folder, string Project) SharedShop()
    {
        ready.Shop.Reset();
        return (PathNames.Canonical(ready.Shop.Folder), ready.Shop.Project);
    }

    private MainWindow OpenShared(bool languageServer) => ready.Shop.Open(null, languageServer: languageServer);

    /// <summary>Writes each service's image Dockerfile and builds Web and Api in parallel into their out folders.</summary>
    private static void BuildImages(string folder, (string App, string Configuration)[] apps, bool mapPaths)
    {
        foreach ((string app, _) in apps)
        {
            TestFolders.Write(folder, $"{app}/Dockerfile", $"FROM {SupportedVersions.Images.Containers.DotnetAspnet}\nWORKDIR /src\nCOPY . .\nEXPOSE 8080\n"
                + $"ENTRYPOINT [\"dotnet\", \"/src/{app}/out/{app}.dll\"]\n");
        }
        ChildResult[] results = Ui.Await(Waiting.Apart(() => Task.WhenAll(apps.Select(entry =>
        {
            List<string> words = ["build", Path.Combine(folder, entry.App, $"{entry.App}.csproj"), "-c", entry.Configuration,
                "-o", Path.Combine(folder, entry.App, "out"), "--no-restore", "-nologo", "-v:q"];
            if (mapPaths)
            {
                words.Add($"-p:PathMap={folder}{Path.DirectorySeparatorChar}=/src/");
            }
            return ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(words, folder), null, TimeSpan.FromMinutes(5).Scaled(), CancellationToken.None);
        }))), "Web and Api builds", TimeSpan.FromMinutes(5) + TestFolders.Spare);
        for (int i = 0; i < apps.Length; i++)
        {
            Assert.True(results[i].Succeeded, $"{apps[i].App} did not build: {results[i].Output}{results[i].Error}");
        }
    }

    private static string Source(string folder, string app) => Path.Combine(folder, app, "Program.cs");

    /// <summary>Debugs the chosen configuration, failing with what its services said when it does not come up.</summary>
    private static void Debugged(MainWindow window, string what)
    {
        string? refused = Ui.Await(window.DebugAsync(), what, TimeSpan.FromMinutes(5))?.English;
        Assert.True(refused is null, $"{refused}{Ui.BuildErrors(window)}\n{ContainerRunsTests.Run(window)}");
    }

    /// <summary>A service's Debug tab, once its session has begun.</summary>
    internal static DebugTab Tab(MainWindow window, string service)
    {
        Ui.WaitFor(() => window.Debugger.Tabs.Any(t => t.Name == service && t.Session is not null), $"{service}'s Debug tab");
        return window.Debugger.Tabs.Single(t => t.Name == service);
    }

    /// <summary>Waits for a tab's program to stop at a file's line (from zero), failing with where its frames say it is, and
    /// for the window to have shown the stop (the editor at its line), which a person acts after.</summary>
    internal static void StoppedAt(MainWindow window, DebugTab tab, string path, int line, string what)
    {
        (string? Path, int Line)? at = null;
        try
        {
            Ui.WaitFor(() =>
            {
                if (tab.Session is not { State: DebugState.Paused, StoppedThread: int thread } session)
                {
                    return false;
                }
                Passenger.Dap.DapStackFrame top = Ui.Await(session.StackTraceAsync(thread), "the stop's frames").First(f => f.Source?.Path is not null);
                at = (top.Source!.Path, top.Line - 1);
                return true;
            }, what, TimeSpan.FromMinutes(2));
        }
        catch (TimeoutException)
        {
            tab.Console.Flush();
            Assert.Fail($"Waited for {what}: {tab.Name}'s session is {tab.Session?.State}; its breakpoints: "
                + string.Join(", ", window.Debugger.Breakpoints.In(path).Select(b => $"{b.Line} {b.Status} {b.Message}")) + $"; its console:\n{tab.Console.Document.Snapshot}");
        }
        Assert.True(at is { } stop && stop.Path == path && stop.Line == line, $"{what}: it stopped at {at?.Path}:{at?.Line}");
        // Showing it is the window's background work.
        Ui.Settle();
    }

    internal static string Evaluate(DebugSession session, string expression)
    {
        IReadOnlyList<Passenger.App.Debugging.LiveFrame> frames = Ui.Await(session.StackTraceAsync(session.StoppedThread ?? 0), "the stop's frames");
        return Ui.Await(session.EvaluateAsync(expression, frames[0], Dap.EvaluateContexts.Watch), $"{expression} to be evaluated").Result;
    }

    /// <summary>Resumes a tab's program as Resume does with its tab chosen, waiting for it to run.</summary>
    internal static void Resume(MainWindow window, DebugTab tab)
    {
        Chosen(window, tab);
        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => tab.Session?.State != DebugState.Paused, $"{tab.Name} to go on");
    }

    private static void Chosen(MainWindow window, DebugTab tab)
    {
        Task chosen = window.Debugger.ChooseAsync(tab);
        Ui.WaitFor(() => chosen.IsCompleted, $"{tab.Name}'s tab to be chosen");
    }

    /// <summary>A request to a port, answered once the program goes on (one paused at a breakpoint is waited for); asked
    /// again while nothing listens there yet (the program let go of a moment ago, or restarting). It never fails: a request
    /// that gets no answer within a minute of refusals, or at all, gives back why, so no failure of it outlives its test.</summary>
    internal static Task<string> Get(int port) => Waiting.Apart(async () =>
    {
        Uri address = new($"http://localhost:{port.ToString(CultureInfo.InvariantCulture)}/");
        Deadline until = Deadline.In(TimeSpan.FromMinutes(1).Scaled());
        while (true)
        {
            try
            {
                return await Http.GetStringAsync(address);
            }
            catch (HttpRequestException) when (!until.Passed)
            {
                await Waiting.UntilAsync(() => false, TimeSpan.FromMilliseconds(200));
            }
            catch (Exception failed) when (failed is HttpRequestException or OperationCanceledException or IOException)
            {
                return $"(no answer from port {port.ToString(CultureInfo.InvariantCulture)}: {failed.GetType().Name}: {failed.Message})";
            }
        }
    });

    /// <summary>Publishes the container tools and restores the shared Shop and Scratch solutions in parallel.</summary>
    public sealed class Ready : IAsyncLifetime
    {
        public string? WhyNot { get; private set; }

        public ShopProject Shop { get; } = new();

        public ContainerRunsTests.ShopFolder Scratch { get; } = new("ctr-dbgscratch-", ContainerRunsTests.ProjectNamed("dbgscratch"), WriteShop);

        public async ValueTask InitializeAsync()
        {
            WhyNot = await Docker.WhyNotAsync();
            if (WhyNot is null)
            {
                string rid = $"linux-{await ContainerPrograms.ProcessorAsync()}";
                await Task.WhenAll(
                    ContainerPrograms.PublishAsync(rid),
                    Shop.InitializeAsync().AsTask(),
                    Scratch.InitializeAsync().AsTask());
            }
        }

        public async ValueTask DisposeAsync() => await Task.WhenAll(Shop.DisposeAsync().AsTask(), Scratch.DisposeAsync().AsTask());
    }

    /// <summary>Shared Compose Shop solution restored once with a warm C# language server across fast-mode steps.</summary>
    public sealed class ShopProject : SharedProject
    {
        public ShopProject()
            : base("ctr-dbgshop-")
        {
            Project = ContainerRunsTests.ProjectNamed("dbgshop");
            WriteShop(Folder, Project);
            // The first build makes bin, which a reset would take for a folder the test added: made now, the folder stays as reset.
            Directory.CreateDirectory(PathOf(Path.Combine("Web", "bin")));
            Directory.CreateDirectory(PathOf(Path.Combine("Api", "bin")));
        }

        public string Project { get; }

        public override ValueTask InitializeAsync() => new(PrepareAsync(byRealPath: true));
    }

    /// <summary>Passenger's container tools for the engine's processor, published where a dev build finds them.</summary>
    public sealed class Tools : IAsyncLifetime
    {
        public async ValueTask InitializeAsync()
        {
            WhyNot = await Docker.WhyNotAsync();
            if (WhyNot is null)
            {
                await ContainerPrograms.PublishAsync($"linux-{await ContainerPrograms.ProcessorAsync()}");
            }
        }

        /// <summary>Why no container runs here, or null.</summary>
        public string? WhyNot { get; private set; }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
