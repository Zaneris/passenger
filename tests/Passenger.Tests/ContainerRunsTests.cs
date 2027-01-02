using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App.Editors;
using Passenger.App;
using Passenger.App.Containers;
using Passenger.App.Run;
using Passenger.App.ToolWindows;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>Container run configurations as a person runs them against a real engine: a Compose solution's .NET services run
/// from Passenger's own build in their image's runtime stage, the browser opened at the published port, Rerun restarting
/// only the service whose build changed, and Stop leaving nothing; images mode's paths linked back to the workspace; a
/// Docker Compose project's configurations; a Dockerfile project, an SDK container project and a Docker launch profile.
/// Each skips, saying why, where no Linux engine runs; what the IDE makes carries the run's state label, removed at its
/// end, and the images it builds go with it. The Compose solution compatible tests share (<see cref="Ready.Shop"/>) is
/// restored and built once, its files outside bin and obj written back between steps, while tests that need an unbuilt
/// or multi-targeted solution take their own from <see cref="Ready.Folders"/>.</summary>
public sealed class ContainerRunsTests(ContainerRunsTests.Ready ready) : IClassFixture<ContainerRunsTests.Ready>, IDisposable
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(5) };

    /// <summary>The restored solutions the test took, which its end removes.</summary>
    private readonly List<string> taken = [];

    public void Dispose() => taken.ForEach(TestFolders.Delete);

    /// <summary>Fast-mode Compose runs sharing one pre-built Shop and window: gutter run icons, builds and plans while
    /// a run is up, Rerun restarting only what changed, and a configuration starting no service.</summary>
    [AvaloniaFact]
    public void A_compose_run_runs_its_dotnet_services_from_Passengers_build_with_run_icons_and_reruns_only_what_changed()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        (string folder, string project) = ready.Shop.Take();
        MainWindow window = Open(folder);
        try
        {
            Flow.Step("a compose files services and a Dockerfiles final FROM have run icons whose menu runs that service", () => A_compose_files_services_and_a_Dockerfiles_final_FROM_have_run_icons_whose_menu_runs_that_service(window, folder, project));
            Flow.Step("with a fast mode run up builds and a configurations plan each finish", () => With_a_fast_mode_run_up_builds_and_a_configurations_plan_each_finish(window, folder, project));
            Flow.Step("a compose solution runs its dotnet services from Passengers build reruns only what changed and Stop leaves nothing", () => A_compose_solution_runs_its_dotnet_services_from_Passengers_build_reruns_only_what_changed_and_Stop_leaves_nothing(window, folder, project));
            Flow.Step("a configuration that starts no service says so and starts nothing", () => A_configuration_that_starts_no_service_says_so_and_starts_nothing(window, project));
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take every container down");
            window.Close();
        }
    }

    /// <summary>Compose configuration editing, Release builds and multi-targeted services running in fast mode.</summary>
    [AvaloniaFact]
    public void A_compose_run_under_release_or_multiple_frameworks_builds_the_chosen_target_and_lists_its_services()
    {
        StepApart("the Compose page lists the services Compose reads and keeps a services project and what Run does with each", t => t.The_Compose_page_lists_the_services_Compose_reads_and_keeps_a_services_project_and_what_Run_does_with_each());
        ready.Folders.Expect(2);
        StepApart("a compose run under release runs its dotnet services from passengers release build", t => t.A_compose_run_under_release_runs_its_dotnet_services_from_passengers_release_build());
        StepApart("a compose service of a multi targeted project runs in fast mode from its first frameworks build", t => t.A_compose_service_of_a_multi_targeted_project_runs_in_fast_mode_from_its_first_frameworks_build());
    }

    /// <summary>Selective service builds, combined multi-service build errors, non-.NET Compose watch and re-following
    /// a run's log after it ends.</summary>
    [AvaloniaFact]
    public void A_compose_run_builds_only_what_it_starts_together_watches_non_dotnet_services_and_follows_its_log_again()
    {
        ready.Folders.Expect(2);
        StepApart("a compose configuration builds only the services it starts and what they depend on", t => t.A_compose_configuration_builds_only_the_services_it_starts_and_what_they_depend_on());
        StepApart("a compose run builds its services in one build says each ones errors and Rerun builds nothing unchanged", t => t.A_compose_run_builds_its_services_in_one_build_says_each_ones_errors_and_Rerun_builds_nothing_unchanged());
        StepApart("a service that is not dotnet and declares a watch has Composes own watch while the run lasts", t => t.A_service_that_is_not_dotnet_and_declares_a_watch_has_Composes_own_watch_while_the_run_lasts());
        StepApart("a runs log that ends while its services run is followed again quietly and Stop still takes them down", t => t.A_runs_log_that_ends_while_its_services_run_is_followed_again_quietly_and_Stop_still_takes_them_down());
    }

    /// <summary>Container run output links: container paths in images mode linking to the workspace, local runs after a
    /// container run linking on this machine, and a service's address linking where it is published.</summary>
    [AvaloniaFact]
    public void A_container_runs_output_links_container_paths_and_published_addresses_and_local_runs_after_it_link_here()
    {
        StepApart("in images mode a container path in the runs output links to the workspace file", t => t.In_images_mode_a_container_path_in_the_runs_output_links_to_the_workspace_file());
        StepApart("after a container run a local programs paths and wildcard addresses link on this machine", t => t.After_a_container_run_a_local_programs_paths_and_wildcard_addresses_link_on_this_machine());
        StepApart("a services own address in the runs output links where its container publishes it", t => t.A_services_own_address_in_the_runs_output_links_where_its_container_publishes_it());
    }

    /// <summary>Dockerfile projects, SDK container projects and Docker launch profiles running in containers from
    /// Passenger's build or as deployed.</summary>
    [AvaloniaFact]
    public void A_Dockerfile_project_an_SDK_container_project_and_a_Docker_launch_profile_run_in_containers_from_build_or_as_deployed()
    {
        StepApart("a Dockerfile project an SDK container project and a Docker launch profile each run their project in a container", t => t.A_Dockerfile_project_an_SDK_container_project_and_a_Docker_launch_profile_each_run_their_project_in_a_container());
        StepApart("an SDK container project as deployed runs the image the SDK makes", t => t.An_SDK_container_project_as_deployed_runs_the_image_the_SDK_makes());
    }

    /// <summary>Ownership of containers across Compose runs: person's containers replaced only when confirmed,
    /// DockerComposeProjectName kept, Detach, Leave Running and another window's containers protected.</summary>
    [AvaloniaFact]
    public void A_compose_run_keeps_its_dcproj_name_and_leaves_or_replaces_other_containers_only_as_the_person_says()
    {
        StepApart("containers of the project Passenger did not make are replaced only once the person says so and an orphan outlives the run", t => t.Containers_of_the_project_Passenger_did_not_make_are_replaced_only_once_the_person_says_so_and_an_orphan_outlives_the_run());
        StepApart("a Docker Compose projects DockerComposeProjectName names the Compose project its run brings up and Stop takes down", t => t.A_Docker_Compose_projects_DockerComposeProjectName_names_the_Compose_project_its_run_brings_up_and_Stop_takes_down());
        StepApart("detach leaves a Docker Compose projects containers running until the window closes", t => t.Detach_leaves_a_Docker_Compose_projects_containers_running_until_the_window_closes());
        StepApart("leave Running leaves the person only the closing windows containers of a Compose project another folder runs too", t => t.Leave_Running_leaves_the_person_only_the_closing_windows_containers_of_a_Compose_project_another_folder_runs_too());
        StepApart("a run asks before replacing another windows container of a Compose project of the same name", t => t.A_run_asks_before_replacing_another_windows_container_of_a_Compose_project_of_the_same_name());
    }

    /// <summary>HTTPS development certificates and per-service user secrets mounted into Compose containers from
    /// Passenger's build and as deployed.</summary>
    [AvaloniaFact]
    public void A_compose_service_serving_HTTPS_mounts_its_development_certificate_and_only_its_own_user_secrets()
    {
        ready.Folders.Expect(2);
        StepApart("a service that serves HTTPS has the development certificate and the projects user secrets mounted", t => t.A_service_that_serves_HTTPS_has_the_development_certificate_and_the_projects_user_secrets_mounted());
        StepApart("a services user secrets reach it in its container from Passengers build and as deployed and only its own are mounted its backing service kept", t => t.A_services_user_secrets_reach_it_in_its_container_from_Passengers_build_and_as_deployed_and_only_its_own_are_mounted_its_backing_service_kept());
    }

    /// <summary>Compose runs over a docker standing in front of the engine as one flow, every step needing a Linux
    /// container engine and off Windows (the stand-ins are shell scripts), each in an instance of its own: Stop during
    /// a restart's up leaving no container though the engine finishes one after Compose ended, a service whose restart
    /// failed restarted by the next Rerun, and a run serving HTTPS with no trusted certificate asking to create and
    /// trust it or run over HTTP.</summary>
    [AvaloniaFact]
    public void A_compose_restart_or_certificate_question_over_a_docker_in_front_of_the_engine_leaves_no_container_behind()
    {
        StepApart("stop during a restarts up leaves no container even one the engine finishes after Compose ended", t => t.Stop_during_a_restarts_up_leaves_no_container_even_one_the_engine_finishes_after_Compose_ended());
        StepApart("a service whose restart failed is restarted by the next Rerun", t => t.A_service_whose_restart_failed_is_restarted_by_the_next_Rerun());
        StepApart("a run that serves HTTPS with no trusted certificate asks to create and trust it or run over HTTP and says an export that fails", t => t.A_run_that_serves_HTTPS_with_no_trusted_certificate_asks_to_create_and_trust_it_or_run_over_HTTP_and_says_an_export_that_fails());
    }

    private void StepApart(string name, Action<ContainerRunsTests> step) =>
        Flow.StepApart(name, () => new ContainerRunsTests(ready), step);

    private static void A_compose_solution_runs_its_dotnet_services_from_Passengers_build_reruns_only_what_changed_and_Stop_leaves_nothing(MainWindow window, string folder, string project)
    {
        const string Name = "Compose: compose.yaml";
        Assert.Contains(Name, window.Configurations.Select(c => c.Name));
        RunConfiguration configuration = window.Configurations.First(c => c.Name == Name);
        Assert.Equal(RunKind.Compose, configuration.Kind);
        Assert.True(window.SelectConfiguration(Name));
        try
        {
            Launched(window, "the Compose application to come up");
            Assert.StartsWith(Up(Name, dotnet: 2, others: 1), window.Status, StringComparison.Ordinal);
            Dictionary<string, string> states = States(project);
            Assert.Equal(["api", "cache", "web"], states.Keys.Order(StringComparer.Ordinal));
            Assert.All(states.Values, state => Assert.Equal("running", state));
            string web = Container(project, "web");
            Assert.Equal("dotnet /passenger/app/Web.dll", Docker.WithoutInit(Docker.Run("inspect", "-f", "{{.Path}} {{join .Args \" \"}}", web)));
            Assert.Equal(ContainerLabels.StateValue, Docker.Run("inspect", "-f", "{{index .Config.Labels \"net.passenger-ide.state\"}}", web));
            Assert.Equal(ContainerLabels.StateValue, Docker.Run("inspect", "-f", "{{index .Config.Labels \"net.passenger-ide.state\"}}", Container(project, "cache")));
            int webPort = Published(project, "web");
            Assert.Equal("web 1", Page(webPort));

            int apiPort = Published(project, "api");
            Ui.WaitFor(() => window.Browsed.Any(u => u.Port == apiPort), $"the browser to open at api's published port {apiPort}", TimeSpan.FromMinutes(1));
            Ui.WaitFor(() => Run(window).Contains("Now listening on", StringComparison.Ordinal), "the services' log in the Run window", TimeSpan.FromMinutes(1));

            string image = Docker.Run("inspect", "-f", "{{.Image}}", web);
            string apiStarted = Started(project, "api");
            string webStarted = Started(project, "web");
            File.WriteAllText(Path.Combine(folder, "Web", "Message.cs"), "public static class Message\n{\n    public const string Text = \"web 2\";\n}\n");
            Assert.True(window.Perform(AppActions.Rerun), "Rerun did not run");
            Ui.WaitFor(() => window.Status?.Contains("restarted web with the new build", StringComparison.Ordinal) == true,
                "Rerun to restart web", TimeSpan.FromMinutes(3));
            Assert.NotEqual(webStarted, Started(project, "web"));
            Assert.Equal(apiStarted, Started(project, "api"));
            Assert.Equal(image, Docker.Run("inspect", "-f", "{{.Image}}", Container(project, "web")));
            // On the port it had, so a browser open there stays right.
            Assert.Equal(webPort, Published(project, "web"));
            Assert.True(Ui.Pumped(() => Answer(webPort) == "web 2", TimeSpan.FromMinutes(1)), $"web did not answer with its new build: {Answer(webPort)}");
            Assert.True(window.IsRunning, "The run's log stopped being followed through the restart");

            // web alone restarted after api's change built: api still runs its old build, so Rerun restarts it.
            File.WriteAllText(Path.Combine(folder, "Api", "Message.cs"), "public static class Message\n{\n    public const string Text = \"api 2\";\n}\n");
            BuildOutcome built = Ui.Await(window.BuildAsync(), "the solution's build", TimeSpan.FromMinutes(3));
            Assert.True(built.Succeeded, built.Message.English);
            apiStarted = Started(project, "api");
            ContainerServicesTests.Act(window, ContainerServicesTests.Shown(window), project, "web", AppActions.ContainerRestart);
            Ui.WaitFor(() => window.Status?.Contains(": restarted web", StringComparison.Ordinal) == true, "web's restart from the Containers window", TimeSpan.FromMinutes(2));
            Assert.Equal(apiStarted, Started(project, "api"));
            Assert.True(window.Perform(AppActions.Rerun), "Rerun did not run");
            Ui.WaitFor(() => window.Status?.Contains("with the new build", StringComparison.Ordinal) == true || window.Status?.Contains("nothing restarted", StringComparison.Ordinal) == true,
                "Rerun to restart what changed", TimeSpan.FromMinutes(3));
            Assert.True(window.Status!.Split(": restarted ")[^1].Split(" with ")[0].Split(", ").Contains("api"),
                $"Rerun did not restart api, whose build changed before web's restart: {window.Status}");
            Assert.True(Ui.Pumped(() => Answer(apiPort) == "api 2", TimeSpan.FromMinutes(1)), $"api did not answer with its new build: {Answer(apiPort)}");
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take every container down");
        }
        Assert.Equal(string.Empty, Docker.Run("network", "ls", "-q", "--filter", $"label=com.docker.compose.project={project}"));
        Ui.WaitFor(() => !window.IsRunning, "the log to stop being followed");
        Assert.Equal($"{Name} stopped: its containers were taken down", window.Status);
    }

    /// <summary>Release chosen, a Compose solution's .NET services run from Passenger's Release build, mounted in their
    /// containers, nothing built as Debug.</summary>
    private void A_compose_run_under_release_runs_its_dotnet_services_from_passengers_release_build()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        (string folder, string project) = Restored("release");
        MainWindow window = Open(folder);
        const string Name = "Compose: compose.yaml";
        try
        {
            Ui.WaitFor(() => BuildConfigurationTests.Offered(window) == "Debug, Release",
                () => $"Debug and Release offered, where the widget offers {BuildConfigurationTests.Offered(window)}");
            BuildConfigurationTests.Choose(window, "Release");
            Assert.True(window.SelectConfiguration(Name));
            Launched(window, "the Compose application to come up under Release");
            string mounted = Docker.Run("inspect", "-f", "{{range .Mounts}}{{.Source}} -> {{.Destination}};{{end}}", Container(project, "web")).Replace('\\', '/');
            Assert.True(mounted.Contains($"/Web/bin/Release/{TestProjects.Framework} -> {ContainerPlans.AppFolder};", StringComparison.Ordinal),
                $"web did not run from Passenger's Release build, its container mounting {mounted}");
            Assert.Equal("web 1", Page(Published(project, "web")));
            Assert.False(Directory.Exists(Path.Combine(folder, "Web", "bin", "Debug")), "The run under Release built web as Debug");
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take every container down");
            window.Close();
        }
    }

    /// <summary>A Rerun whose restart of web fails (the engine refuses Compose's restart once, through a docker over the real
    /// one) says so and leaves web on its old build, and the next Rerun restarts web, whose build has changed since it last
    /// started, rather than finding nothing changed.</summary>
    private void A_service_whose_restart_failed_is_restarted_by_the_next_Rerun()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The docker over the real one is a shell script");
        (string folder, string project) = ready.Shop.Take();
        string engine = TestFolders.Create("ctr-refail-engine-");
        MainWindow window = Open(folder, engine: new ContainerEngine(cli: OverEngine(engine)));
        const string Name = "Compose: compose.yaml";
        Assert.True(window.SelectConfiguration(Name));
        try
        {
            Launched(window, "the Compose application to come up");
            Assert.Equal("web 1", Served(window, project, "web"));
            File.WriteAllText(Path.Combine(folder, "Web", "Message.cs"), "public static class Message\n{\n    public const string Text = \"web 2\";\n}\n");
            File.WriteAllText(Path.Combine(engine, "fail-restart"), string.Empty);
            Assert.Equal($"{Name}'s services did not restart: docker compose restart ended with exit code 1",
                Ui.Await(window.Builds.RerunAsync(), "the Rerun whose restart fails", TimeSpan.FromMinutes(3))?.English);
            Assert.False(File.Exists(Path.Combine(engine, "fail-restart")), "The Rerun did not ask the engine to restart web");
            Assert.Equal("web 1", Served(window, project, "web"));

            string? reran = Ui.Await(window.Builds.RerunAsync(), "the Rerun after the failed restart", TimeSpan.FromMinutes(3))?.English;
            Assert.True(reran?.StartsWith($"{Name}: restarted web with the new build", StringComparison.Ordinal) == true,
                $"The Rerun after web's failed restart did not restart web, which still ran its old build: {reran}");
            int webPort = Published(project, "web");
            Assert.True(Ui.Pumped(() => Answer(webPort) == "web 2", TimeSpan.FromMinutes(1)), $"web did not answer with its new build: {Answer(webPort)}");
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take every container down");
            window.Close();
        }
    }

    /// <summary>Stop while a restart's up is under way (api, left unstarted by the run, started by its Run, its up held by a
    /// docker over the real one until Stop ends it) leaves no container of the run, not even one the engine finishes after
    /// Compose has ended, just after the take-down listed them.</summary>
    private void Stop_during_a_restarts_up_leaves_no_container_even_one_the_engine_finishes_after_Compose_ended()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The docker over the real one is a shell script");
        (string folder, string project) = ready.Shop.Take("restop");
        string engine = TestFolders.Create("ctr-restop-engine-");
        MainWindow window = Open(folder, engine: new ContainerEngine(cli: OverEngine(engine)));
        RunConfiguration later = window.Configurations.First(c => c.Kind == RunKind.Compose).Copied() with
        {
            Name = "Later", ServiceActions = new Dictionary<string, ServiceStart> { ["api"] = ServiceStart.DontStart }, Generated = false,
        };
        window.SetConfigurations([later], later.Name);
        try
        {
            Launched(window, "web and the cache to come up");
            Assert.False(States(project).ContainsKey("api"), "The run started api, which it was to leave unstarted");
            File.WriteAllText(Path.Combine(engine, "hold-up"), string.Empty);
            Task<Words?> starting = window.Builds.RunServiceAsync("api");
            // api's start holds the window's work while its up is held, so the wait runs the window's loop without waiting it out.
            Ui.PumpUntil(() => starting.IsCompleted || File.Exists(Path.Combine(engine, "held")), "api's start to reach its up", TimeSpan.FromMinutes(4));
            Assert.False(starting.IsCompleted, $"api's start ended before its up: {(starting.IsCompleted ? starting.Result : null)}");
            Assert.True(window.Perform(AppActions.Stop), "Stop could not run");
            Assert.Equal("Later's restart was stopped", Ui.Await(starting, "api's start to end with Stop", TimeSpan.FromMinutes(1))?.English);
            Docker.TakenDown(project, "Stop to take every container of the run down, the one the engine finished after Compose ended too");
            Assert.True(File.Exists(Path.Combine(engine, "late")), "No container was made as the take-down listed them, so the test showed nothing");
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take every container down");
            window.Close();
        }
    }

    private static void With_a_fast_mode_run_up_builds_and_a_configurations_plan_each_finish(MainWindow window, string folder, string project)
    {
        RunConfiguration compose = window.Configurations.First(c => c.Kind == RunKind.Compose);
        Assert.True(window.SelectConfiguration(compose.Name));
        try
        {
            Launched(window, "the Compose application to come up");
            // Its services run Passenger's build, mounted read-only: the builds and the project host's answers after it never wait on them.
            for (int turn = 1; turn <= 2; turn++)
            {
                BuildOutcome built = Ui.Await(window.BuildAsync(), $"build {turn} with the run up", TimeSpan.FromMinutes(2));
                Assert.True(built.Succeeded, built.Message.English);
            }
            string webProject = Path.Combine(folder, "Web", "Web.csproj");
            RunConfiguration web = window.Configurations.First(c => c.Kind == RunKind.Project && PathNames.Same(c.Project, webProject));
            (LaunchPlan? plan, Words? problem) = Ui.Await(window.Builds.ResolvePlanAsync(web, null), $"{web.Name}'s plan with the run up", TimeSpan.FromMinutes(1));
            Assert.True(plan is not null, problem?.English);
            Assert.All(States(project).Values, state => Assert.Equal("running", state));
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take every container down");
        }
        Ui.WaitFor(() => !window.IsRunning, "the log to stop being followed");
    }

    /// <summary>A compose service whose project targets two frameworks runs in fast mode from its first framework's build,
    /// as Run runs such a project on this machine, the image's runtime that framework's.</summary>
    private void A_compose_service_of_a_multi_targeted_project_runs_in_fast_mode_from_its_first_frameworks_build()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        (string folder, string project) = Restored("multi");
        TestFolders.Write(folder, "Web/Web.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>")
            .Replace($"<TargetFramework>{TestProjects.Framework}</TargetFramework>", $"<TargetFrameworks>{TestProjects.Framework};net11.0</TargetFrameworks>", StringComparison.Ordinal));
        MainWindow window = Open(folder);
        RunConfiguration web = window.Configurations.First(c => c.Kind == RunKind.Compose).Copied() with { Name = "Web of two frameworks", Services = ["web"], Generated = false };
        window.SetConfigurations([web], web.Name);
        try
        {
            Launched(window, "web, of two frameworks, to come up in fast mode");
            Assert.Equal("web 1", Served(window, project, "web"));
            string built = Docker.Run("inspect", "-f", $"{{{{range .Mounts}}}}{{{{if eq .Destination \"{ContainerPlans.AppFolder}\"}}}}{{{{.Source}}}}{{{{end}}}}{{{{end}}}}", Container(project, "web"));
            Assert.True(PathNames.Same(Path.Combine(folder, "Web", "bin", "Debug", TestProjects.Framework), built.Trim()),
                $"web was to run {TestProjects.Framework}'s build, its first framework's, but {ContainerPlans.AppFolder} is {built}");
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take web down");
            window.Close();
        }
    }

    /// <summary>A compose configuration builds only what it brings up: one naming its backing service alone starts it with no
    /// dotnet build, and one naming web builds Web, which it runs beside the cache it depends on, and not Api, which nothing
    /// it starts needs.</summary>
    private void A_compose_configuration_builds_only_the_services_it_starts_and_what_they_depend_on()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        (string folder, string project) = Restored("only");
        List<string> builds = [];
        EventHandler<ChildStart> started = (_, child) =>
        {
            if (child.Command.Contains(" build ", StringComparison.Ordinal))
            {
                lock (builds)
                {
                    builds.Add(child.Command);
                }
            }
        };
        ChildProcesses.Started += started;
        MainWindow window = Open(folder);
        RunConfiguration compose = window.Configurations.First(c => c.Kind == RunKind.Compose);
        RunConfiguration cache = compose.Copied() with { Name = "Cache alone", Services = ["cache"], Generated = false };
        RunConfiguration web = compose.Copied() with { Name = "Web and its cache", Services = ["web"], Generated = false };
        window.SetConfigurations([cache, web], cache.Name);
        try
        {
            Launched(window, "the cache alone to come up");
            Assert.StartsWith(Up(cache.Name, dotnet: 0, others: 1), window.Status, StringComparison.Ordinal);
            Assert.True(Builds().Length == 0, $"Cache alone, which starts no .NET service, started dotnet builds first:\n{string.Join('\n', Builds())}");
            Assert.Equal(["cache"], States(project).Keys);
            Docker.Stopped(window, project, "Stop to take the cache down");
            Ui.WaitFor(() => !window.IsRunning, "the log to stop being followed");

            Assert.True(window.SelectConfiguration(web.Name));
            Launched(window, "web to come up beside its cache");
            Assert.StartsWith(Up(web.Name, dotnet: 1, others: 1), window.Status, StringComparison.Ordinal);
            Assert.Equal("web 1", Served(window, project, "web"));
            Assert.Equal(["cache", "web"], States(project).Keys.Order(StringComparer.Ordinal));
            Assert.True(Builds().Length == 1, $"Web and its cache was to build once, but started {Builds().Length} dotnet builds:\n{string.Join('\n', Builds())}");
            Assert.True(File.Exists(Path.Combine(folder, "Web", "bin", "Debug", TestProjects.Framework, "Web.dll")), "web ran without Web built");
            Assert.False(Directory.Exists(Path.Combine(folder, "Api", "bin")), "Web and its cache built Api, which nothing it starts runs");
        }
        finally
        {
            ChildProcesses.Started -= started;
            Docker.Stopped(window, project, "Stop to take every container down");
            window.Close();
        }

        string[] Builds()
        {
            lock (builds)
            {
                return [.. builds];
            }
        }
    }

    /// <summary>A compose run builds its .NET services side by side in one dotnet build: with an error in each, it starts
    /// nothing, says the build failed in both, and Problems lists each one's error under its own project; mended, it comes
    /// up from one more build, and Rerun with nothing changed builds nothing, the Build window saying both are up to date.</summary>
    private void A_compose_run_builds_its_services_in_one_build_says_each_ones_errors_and_Rerun_builds_nothing_unchanged()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        (string folder, string project) = Restored("together");
        foreach (string app in (string[])["Web", "Api"])
        {
            TestFolders.Write(folder, $"{app}/Message.cs", "public static class Message\n{\n    public const string Text = \"unbuilt\"\n}\n");
        }
        List<string> builds = [];
        EventHandler<ChildStart> started = (_, child) =>
        {
            if (child.Command.Contains(" build ", StringComparison.Ordinal))
            {
                lock (builds)
                {
                    builds.Add(child.Command);
                }
            }
        };
        ChildProcesses.Started += started;
        MainWindow window = Open(folder);
        try
        {
            Assert.True(window.SelectConfiguration("Compose: compose.yaml"));
            string? refused = Ui.Await(window.RunAsync(), "the run whose services do not build", TimeSpan.FromMinutes(3))?.English;
            Assert.True(refused?.StartsWith("Build failed in Api and Web: 2 errors", StringComparison.Ordinal) == true,
                $"A run whose services both fail to build answered: {refused}");
            string[] built = Builds();
            Assert.True(built.Length == 1 && !built[0].Contains("Web.csproj", StringComparison.Ordinal) && !built[0].Contains("Api.csproj", StringComparison.Ordinal),
                $"The services were not built together in one dotnet build:\n{string.Join('\n', built)}");
            Assert.True(Docker.NoneLeft(project), "A run whose build failed started containers");
            ProblemsModel problems = window.BottomPanel.Problems;
            problems.Shown = ProblemsTab.Build;
            Assert.Equal(["Api", "Message.cs", "Web", "Message.cs"], problems.Rows.Where(r => r.Problem is null).Select(r => r.Label));
            foreach (string app in (string[])["Web", "Api"])
            {
                Problem error = Assert.Single(problems.Problems, p => p.Severity == ProblemSeverity.Error && p.Project == app);
                Assert.Equal(PathNames.Canonical(Path.Combine(folder, app, "Message.cs")), error.Path);
                Assert.Equal("CS1002", error.Code);
            }

            foreach (string app in (string[])["Web", "Api"])
            {
                File.WriteAllText(Path.Combine(folder, app, "Message.cs"), $"public static class Message\n{{\n    public const string Text = \"{app.ToLowerInvariant()} 1\";\n}}\n");
            }
            Launched(window, "the mended services to come up");
            Assert.Equal(2, Builds().Length);
            Assert.Equal("web 1", Served(window, project, "web"));
            Assert.Equal("api 1", Served(window, project, "api"));

            Assert.True(window.Perform(AppActions.Rerun), "Rerun did not run");
            Ui.WaitFor(() => window.Status?.Contains("nothing changed, nothing restarted", StringComparison.Ordinal) == true, "Rerun with nothing changed", TimeSpan.FromMinutes(2));
            window.BottomPanel.Build.Flush();
            string console = window.BottomPanel.Build.Document.Snapshot.ToString();
            Assert.True(Builds().Length == 2 && console.Contains(BuildRunController.UpToDateSaid(["Api", "Web"]).English, StringComparison.Ordinal),
                $"Rerun with nothing changed was to build nothing and say so, but started {Builds().Length - 2} more dotnet builds, the Build window saying:\n{console}");
        }
        finally
        {
            ChildProcesses.Started -= started;
            Docker.Stopped(window, project, "Stop to take every container down");
        }
        window.Close();

        string[] Builds()
        {
            lock (builds)
            {
                return [.. builds];
            }
        }
    }

    private void In_images_mode_a_container_path_in_the_runs_output_links_to_the_workspace_file()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        string folder = TestFolders.Create("ctr-images-");
        string project = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}images";
        TestFolders.Write(folder, "src/Shop/Program.cs", "Console.WriteLine(\"shop\");\n");
        // An image built from the context into /src: what it prints names its own paths, as a stack trace from a build in an image does.
        TestFolders.Write(folder, "Dockerfile", $"FROM {Docker.Image}\nWORKDIR /src\nCOPY . .\nCMD [\"sh\", \"-c\", \"echo '   at Shop.Program.Main() in /src/src/Shop/Program.cs:line 1'; sleep 600\"]\n");
        // The image its files name is the person's own, which Passenger's build (its labels on it) never takes the name of.
        string own = $"{project}own:mine";
        Docker.Run("tag", Docker.Image, own);
        string ownImage = Docker.Run("image", "inspect", "-f", "{{.Id}}", own);
        TestFolders.Write(folder, "compose.yaml", $"name: {project}\nservices:\n  shop:\n    build: .\n    image: {own}\n    init: true\n");
        MainWindow window = Open(folder);
        window.SetConfigurations([window.Configurations.First(c => c.Kind == RunKind.Compose).Copied() with { Name = "Images", Mode = ContainerMode.Images, Generated = false }], "Images");
        try
        {
            Launched(window, "the image to be built and run");
            // The container's own line, its service's prefix before it: Podman's build (Buildah) writes the CMD it builds in too.
            static bool Logged(string l) => l.Contains("at Shop.Program.Main()", StringComparison.Ordinal) && l.Contains("| ", StringComparison.Ordinal);
            Ui.WaitFor(() => Run(window).Split('\n').Any(Logged), "the container's frame in the Run window", TimeSpan.FromMinutes(1));
            string line = Run(window).Split('\n').First(Logged);
            FileLink link = Assert.IsType<FileLink>(Assert.Single(Ui.LinksIn(window.BottomPanel.Run.Links, line)).Target);
            Assert.Equal(PathNames.Canonical(Path.Combine(folder, "src", "Shop", "Program.cs")), link.Path);
            Assert.Equal(0, link.Position.Line);
            Assert.Equal($"{project}-shop:passenger", Docker.Short(Docker.Run("inspect", "-f", "{{.Config.Image}}", Container(project, "shop"))));
            Assert.Equal(ownImage, Docker.Run("image", "inspect", "-f", "{{.Id}}", own));
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take the container down");
            window.Close();
            Docker.Ask(["rmi", own]);
        }
    }

    /// <summary>A program run on this machine after a container run has its output linked as this machine's: a deterministic
    /// build's <c>/_/</c> path under its own project, where the image's map named the image's context; a path the image's
    /// files had no link, as nothing is there here; and where it listens on every interface at localhost, which a click
    /// opens.</summary>
    private void After_a_container_run_a_local_programs_paths_and_wildcard_addresses_link_on_this_machine()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        string folder = PathNames.Canonical(TestFolders.Create("ctr-then-local-"));
        string project = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}thenlocal";
        TestFolders.Write(folder, "Program.cs", "Console.WriteLine(\"shop\");\n");
        TestFolders.Write(folder, "Dockerfile", $"FROM {Docker.Image}\nCOPY . /app\nCMD [\"sh\", \"-c\", \"echo '   at Shop.Program.Main() in /app/Program.cs:line 1'; sleep 600\"]\n");
        string own = $"{project}own:mine";
        Docker.Run("tag", Docker.Image, own);
        TestFolders.Write(folder, "compose.yaml", $"name: {project}\nservices:\n  shop:\n    build: .\n    image: {own}\n    init: true\n");
        TestFolders.Write(folder, "Tool/Tool.csproj", TestProjects.Console());
        TestFolders.Write(folder, "Tool/Program.cs", "System.Console.WriteLine(\"   at Tool.Program.Main() in /_/Program.cs:line 1\");\n"
            + "System.Console.WriteLine(\"   at Shop.Program.Main() in /app/Program.cs:line 1\");\n"
            + "System.Console.WriteLine(\"Now listening on: http://0.0.0.0:5000\");\nSystem.Console.WriteLine(\"Now listening on: http://[::]:5001/health\");\n");
        MainWindow window = Open(folder);
        window.SetConfigurations([window.Configurations.First(c => c.Kind == RunKind.Compose).Copied() with { Name = "Images", Mode = ContainerMode.Images, Generated = false }], "Images");
        try
        {
            Launched(window, "the image to be built and run");
            static bool Logged(string l) => l.Contains("at Shop.Program.Main()", StringComparison.Ordinal) && l.Contains("| ", StringComparison.Ordinal);
            Ui.WaitFor(() => Run(window).Split('\n').Any(Logged), "the container's frame in the Run window", TimeSpan.FromMinutes(1));
            FileLink image = Assert.IsType<FileLink>(Assert.Single(Ui.LinksIn(window.BottomPanel.Run.Links, Run(window).Split('\n').First(Logged))).Target);
            Assert.Equal(Path.Combine(folder, "Program.cs"), image.Path);
            Docker.Stopped(window, project, "Stop to take the container down");

            Ui.WaitFor(() => window.Configurations.Any(c => c.Name == "Tool"), () => $"Tool's configuration, not [{string.Join(", ", window.Configurations.Select(c => c.Name))}]");
            Assert.True(window.SelectConfiguration("Tool"));
            Launched(window, "Tool to build and run");
            Ui.WaitFor(() => !window.IsRunning && Run(window).Contains("http://[::]:5001/health", StringComparison.Ordinal), () => $"Tool's output and end: {Run(window)}", TimeSpan.FromMinutes(1));
            string[] lines = Run(window).Split('\n');
            FileLink built = Assert.IsType<FileLink>(Assert.Single(Ui.LinksIn(window.BottomPanel.Run.Links, lines.First(l => l.Contains("/_/Program.cs", StringComparison.Ordinal)))).Target);
            Assert.Equal(Path.Combine(folder, "Tool", "Program.cs"), built.Path);
            Assert.Empty(Ui.LinksIn(window.BottomPanel.Run.Links, lines.First(l => l.Contains("/app/Program.cs", StringComparison.Ordinal))));
            string anywhere = lines.First(l => l.Contains("http://0.0.0.0:5000", StringComparison.Ordinal));
            Assert.Equal([new Uri("http://localhost:5000/")], Ui.LinksIn(window.BottomPanel.Run.Links, anywhere).Select(l => Assert.IsType<WebLink>(l.Target).Address));
            Assert.Equal([new Uri("http://localhost:5001/health")],
                Ui.LinksIn(window.BottomPanel.Run.Links, lines.First(l => l.Contains("http://[::]:5001", StringComparison.Ordinal))).Select(l => Assert.IsType<WebLink>(l.Target).Address));
            Ui.ClickLink(window.BottomPanel.Run, anywhere, link => link.Target is WebLink);
            Assert.Equal(new Uri("http://localhost:5000/"), window.Browsed[^1]);
            Assert.Equal(BuildRunController.RunEnded("Tool", 0), window.Status);
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take the container down");
            window.Close();
            Docker.Ask(["rmi", own]);
        }
    }

    /// <summary>Where a service's program says it listens in its container (<c>http://[::]:8080</c>, <c>http://0.0.0.0:8080</c>)
    /// links, in the Run window, the address its container's 8080 is published on here, as the Containers window links that
    /// port, and the page answers there; an address on a port it publishes nowhere is no link.</summary>
    private void A_services_own_address_in_the_runs_output_links_where_its_container_publishes_it()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        string folder = TestFolders.Create("ctr-listens-");
        string project = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}listens";
        TestFolders.Write(folder, "compose.yaml", $"name: {project}\nservices:\n  web:\n    image: {Docker.Image}\n    init: true\n    ports: [\"8080\"]\n"
            + "    command: [\"sh\", \"-c\", \"mkdir -p /www && echo web > /www/index.html && echo 'Now listening on: http://[::]:8080' && echo 'Now listening on: http://0.0.0.0:8080/index.html'"
            + " && echo 'Metrics at: http://localhost:9090/metrics' && exec httpd -f -p 8080 -h /www\"]\n");
        MainWindow window = Open(folder);
        Assert.True(window.SelectConfiguration("Compose: compose.yaml"));
        try
        {
            Launched(window, "web to come up");
            Ui.WaitFor(() => Run(window).Contains("Metrics at:", StringComparison.Ordinal), "web's addresses in the Run window", TimeSpan.FromMinutes(1));
            string[] lines = [.. Run(window).Split('\n').Where(l => l.Contains("| ", StringComparison.Ordinal))];
            string anywhere = lines.First(l => l.Contains("http://[::]:8080", StringComparison.Ordinal));
            string page = lines.First(l => l.Contains("http://0.0.0.0:8080/index.html", StringComparison.Ordinal));
            string unpublished = lines.First(l => l.Contains("http://localhost:9090/metrics", StringComparison.Ordinal));
            int published = Published(project, "web");

            Assert.Equal([new Uri($"http://localhost:{published}/")], Ui.LinksIn(window.BottomPanel.Run.Links, anywhere).Select(l => Assert.IsType<WebLink>(l.Target).Address));
            Uri reached = new($"http://localhost:{published}/index.html");
            Assert.Equal([reached], Ui.LinksIn(window.BottomPanel.Run.Links, page).Select(l => Assert.IsType<WebLink>(l.Target).Address));
            Assert.Empty(Ui.LinksIn(window.BottomPanel.Run.Links, unpublished));
            Ui.ClickLink(window.BottomPanel.Run, page, link => link.Target is WebLink);
            Assert.Equal(reached, window.Browsed[^1]);
            Assert.Equal("web", Page(published).Trim());
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take web down");
            window.Close();
        }
    }

    private void A_Dockerfile_project_an_SDK_container_project_and_a_Docker_launch_profile_each_run_their_project_in_a_container()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        (string folder, _) = ready.Shop.Take();
        File.Delete(Path.Combine(folder, "compose.yaml"));
        // No httpPort: a port found free here is bound only after the build, so the engine chooses.
        TestFolders.Write(folder, "Api/Properties/launchSettings.json", """
            {
              "profiles": {
                "Container": { "commandName": "Docker", "launchBrowser": true, "launchUrl": "{Scheme}://{ServiceHost}:{ServicePort}/" }
              }
            }
            """);
        TestFolders.Write(folder, "Tool/Tool.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk.Web\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n"
            + "    <ImplicitUsings>enable</ImplicitUsings>\n    <EnableSdkContainerSupport>true</EnableSdkContainerSupport>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(folder, "Tool/Program.cs", "WebApplication app = WebApplication.Create(args);\napp.MapGet(\"/\", () => \"tool 1\");\napp.Run();\n");
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"Web/Web.csproj\" />\n  <Project Path=\"Api/Api.csproj\" />\n  <Project Path=\"Tool/Tool.csproj\" />\n</Solution>\n");
        MainWindow window = Open(folder);
        Ui.WaitFor(() => window.Configurations.Any(c => c.Name == "Tool: SDK container"), "the SDK container project's configuration");
        Assert.Equal(RunKind.Dockerfile, window.Configurations.Single(c => c.Name == "Web: Dockerfile").Kind);
        Assert.Equal(RunKind.Dockerfile, window.Configurations.Single(c => c.Name == "Api: Container").Kind);
        Assert.DoesNotContain("Api: Dockerfile", window.Configurations.Select(c => c.Name));
        foreach ((string name, string answer) in (ReadOnlySpan<(string, string)>)[("Web: Dockerfile", "web 1"), ("Api: Container", "api 1"), ("Tool: SDK container", "tool 1")])
        {
            Assert.True(window.SelectConfiguration(name));
            string? project = null;
            try
            {
                Launched(window, $"{name} to come up");
                project = window.Builds.Containers!.Plan.ProjectName;
                string service = window.Builds.Containers.Plan.Dotnet.Single().Service;
                int published = Published(project, service);
                Assert.Equal(answer, Page(published));
                Ui.WaitFor(() => window.Browsed.Any(u => u.Port == published), $"{name}'s browser at port {published}", TimeSpan.FromMinutes(1));
            }
            finally
            {
                window.Perform(AppActions.Stop);
                if (project is not null)
                {
                    Docker.TakenDown(project, $"Stop to take {name}'s container down");
                }
                Ui.WaitFor(() => !window.IsRunning, $"{name}'s log to stop being followed");
            }
        }
        window.Close();
    }

    private void An_SDK_container_project_as_deployed_runs_the_image_the_SDK_makes()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        string folder = TestFolders.Create("ctr-sdkimage-");
        TestFolders.Write(folder, "Tool/Tool.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk.Web\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n"
            + "    <ImplicitUsings>enable</ImplicitUsings>\n    <EnableSdkContainerSupport>true</EnableSdkContainerSupport>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(folder, "Tool/Program.cs", "WebApplication app = WebApplication.Create(args);\napp.MapGet(\"/\", () => \"tool as deployed\");\napp.Run();\n");
        MainWindow window = Open(PathNames.Canonical(folder));
        Ui.WaitFor(() => window.Configurations.Any(c => c.Kind == RunKind.SdkContainer), "the SDK container project's configuration");
        RunConfiguration deployed = window.Configurations.First(c => c.Kind == RunKind.SdkContainer).Copied() with { Name = "Tool deployed", Mode = ContainerMode.Images, Generated = false };
        window.SetConfigurations([deployed], deployed.Name);
        string? project = null;
        string? image = null;
        try
        {
            Launched(window, "the SDK's image to be made and run");
            project = window.Builds.Containers!.Plan.ProjectName;
            string container = Container(project, "tool");
            image = Docker.Run("inspect", "-f", "{{.Config.Image}}", container);
            Assert.EndsWith($":{ContainerPlans.SdkImageTag}", image, StringComparison.Ordinal);
            Assert.DoesNotContain("/passenger/app", Docker.Run("inspect", "-f", "{{range .Mounts}}{{.Destination}} {{end}}", container), StringComparison.Ordinal);
            Assert.Equal("tool as deployed", Page(Published(project, "tool")));
        }
        finally
        {
            window.Perform(AppActions.Stop);
            if (project is not null)
            {
                Docker.TakenDown(project, "Stop to take the tool down");
            }
            window.Close();
            if (image is not null)
            {
                // The SDK's image carries no label of the run's to be removed by: this test's own goes now.
                Docker.Run("rmi", "-f", image);
            }
        }
    }

    private void The_Compose_page_lists_the_services_Compose_reads_and_keeps_a_services_project_and_what_Run_does_with_each()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        (string folder, _) = ready.Shop.Take();
        // A service built from a Dockerfile that names no project: its project is the person's to choose.
        TestFolders.Write(folder, "Worker/Dockerfile", $"FROM {Docker.Image}\nCMD [\"sleep\", \"600\"]\n");
        File.AppendAllText(Path.Combine(folder, "compose.yaml"), "  worker:\n    build: { context: ., dockerfile: Worker/Dockerfile }\n");
        MainWindow window = Open(folder);
        RunConfigurationsDialog dialog = DialogButtonsTests.Check(window.ShowRunConfigurations());
        Assert.True(dialog.Choose("Compose: compose.yaml"));
        Press(dialog.CopyButton);
        ComposeServicesTable table = dialog.ServicesTable;
        Ui.WaitFor(() => table.Rows.Count == 4, $"the services read from Compose's model: {table.Said}", TimeSpan.FromMinutes(1));
        Assert.Equal(["api", "cache", "web", "worker"], table.Rows.Select(r => r.Service));
        ComposeServicesTable.Row Row(string service) => table.Rows.Single(r => r.Service == service);
        Assert.Equal("Web", Row("web").Project.SelectedItem);
        Assert.False(Row("cache").Project.IsVisible, "A service that runs an image offers a project");
        string[] Choices(string service) => [.. ((ComposeServicesTable.Choice[])Row(service).Action.ItemsSource!).Select(c => c.Said.English)];
        void Choose(string service, ServiceStart start) => Row(service).Action.SelectedItem = ((ComposeServicesTable.Choice[])Row(service).Action.ItemsSource!).Single(c => c.Start == start);
        Assert.Equal(["Start", "Don't start"], Choices("cache"));
        Assert.False(Row("worker").IsDotnet, "The worker's project was guessed");
        Row("worker").Project.SelectedItem = "Api";
        Ui.Settle();
        Assert.Equal(["Run", "Debug", "Don't start"], Choices("worker"));
        Choose("web", ServiceStart.Debug);
        Choose("cache", ServiceStart.DontStart);
        Ui.Settle();
        Press(dialog.OkButton);
        RunConfiguration made = window.Configurations.Single(c => c.Name == "Compose: compose.yaml (1)");
        Assert.Equal(PathNames.Canonical(Path.Combine(folder, "Api", "Api.csproj")), made.ServiceProjects["worker"]);
        Assert.False(made.ServiceProjects.ContainsKey("web"), "The project web's Dockerfile names was kept as a choice");
        Assert.Equal(ServiceStart.Debug, made.ServiceActions["web"]);
        Assert.Equal(ServiceStart.DontStart, made.ServiceActions["cache"]);
        Assert.False(made.ServiceActions.ContainsKey("api"), "A service left to run was kept as a choice");
        window.Close();
    }

    /// <summary>What the status bar says of a run that came up, by the services Passenger built and the others.</summary>
    private static string Up(string name, int dotnet, int others) =>
        (dotnet == 0 ? LaunchWords.ContainersUpNoDotnet(how: "run", started: LaunchWords.Running(name), count: others)
            : LaunchWords.ContainersUp(how: "run", started: LaunchWords.Running(name), count: dotnet, others: others)).Shown;

    /// <summary>The compose file's <c>services:</c> has a run icon too, whose menu runs its configuration whole.</summary>
    private static void A_compose_files_services_and_a_Dockerfiles_final_FROM_have_run_icons_whose_menu_runs_that_service(MainWindow window, string folder, string project)
    {
        window.OpenFile(Path.Combine(folder, "compose.yaml"));
        Ui.Settle();
        Passenger.App.Workspace.OpenDocument compose = window.EditorArea.Active!;
        string[] lines = compose.Text.Snapshot.ToString().Split('\n');
        int[] services = [.. new[] { "services:", "  web:", "  api:", "  cache:" }.Select(s => Array.IndexOf(lines, s))];
        Ui.WaitFor(() => compose.RunMarks.Select(m => m.Line).Order().SequenceEqual(services.Order()), "the run icons of services: and of each service");
        Passenger.Editor.CodeEditor whole = window.EditorArea.CodeEditor;
        double gutter = Enumerable.Range(0, 400).First(x => whole.IsOnGutterColumn(whole.Gutter!.Marks, new Avalonia.Point(x, 0))) + 3;
        Ui.Click(whole, new Avalonia.Point(gutter, whole.PointOf(compose.Text.Snapshot.GetLineStart(services[0])).Y + (whole.LineHeight / 2)));
        string[] runs = [.. window.Configurations.Where(c => c.Kind == RunKind.Compose && c.ComposeFiles.Any(f => PathNames.Same(f, compose.Path)))
            .SelectMany(c => new[] { $"Run '{c.Name}'", $"Debug '{c.Name}'", $"Profile '{c.Name}'" })];
        Assert.Equal(runs, Assert.IsType<Avalonia.Controls.MenuFlyout>(window.RunMarkMenu).Items.OfType<Avalonia.Controls.MenuItem>().Select(i => (string?)i.Header));
        window.RunMarkMenu!.Hide();
        window.OpenFile(Path.Combine(folder, "Web", "Dockerfile"));
        Ui.Settle();
        Passenger.App.Workspace.OpenDocument dockerfile = window.EditorArea.Active!;
        int final = Array.FindLastIndex(dockerfile.Text.Snapshot.ToString().Split('\n'), l => l.StartsWith("FROM ", StringComparison.Ordinal));
        Ui.WaitFor(() => dockerfile.RunMarks.Select(m => m.Line).SequenceEqual([final]), "the Dockerfile's run icon on its final FROM");

        window.OpenFile(Path.Combine(folder, "compose.yaml"));
        Ui.Settle();
        int cache = Array.IndexOf(lines, "  cache:");
        Passenger.Editor.CodeEditor shown = window.EditorArea.CodeEditor;
        double x = Enumerable.Range(0, 400).First(x => shown.IsOnGutterColumn(shown.Gutter!.Marks, new Avalonia.Point(x, 0))) + 3;
        Ui.Click(shown, new Avalonia.Point(x, shown.PointOf(compose.Text.Snapshot.GetLineStart(cache)).Y + (shown.LineHeight / 2)));
        Avalonia.Controls.MenuItem[] items = [.. Assert.IsType<Avalonia.Controls.MenuFlyout>(window.RunMarkMenu).Items.OfType<Avalonia.Controls.MenuItem>()];
        Assert.Equal(["Run 'cache'", "Debug 'cache'", "Profile 'cache'"], items.Select(i => (string?)i.Header));
        Assert.False(items[1].IsEnabled || items[2].IsEnabled, "Debug or Profile is offered for a cache, which runs no .NET");
        try
        {
            Ui.Click(items[0], settle: false);
            Ui.WaitFor(() => window.Actions.Work.Of(AppActions.RunProgram) is null && window.IsRunning, "cache to come up", TimeSpan.FromMinutes(2));
            Assert.True(window.Builds.Containers is not null, $"cache did not come up: {window.Status}");
            Assert.Equal(["cache"], States(project).Keys);
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take cache down");
        }
        Ui.WaitFor(() => !window.IsRunning, "the log to stop being followed");
    }

    private void A_service_that_is_not_dotnet_and_declares_a_watch_has_Composes_own_watch_while_the_run_lasts()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        string folder = TestFolders.Create("ctr-watch-");
        string project = $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}watch";
        TestFolders.Write(folder, "site/index.html", "first\n");
        TestFolders.Write(folder, "Dockerfile", $"FROM {Docker.Image}\nCOPY site /www\nCMD [\"httpd\", \"-f\", \"-p\", \"8080\", \"-h\", \"/www\"]\n");
        TestFolders.Write(folder, "compose.yaml", $"name: {project}\nservices:\n  site:\n    build: .\n    init: true\n"
            + "    develop:\n      watch:\n        - { action: sync, path: ./site, target: /www }\n");
        MainWindow window = Open(folder);
        Assert.True(window.SelectConfiguration("Compose: compose.yaml"));
        try
        {
            Launched(window, "the site to come up");
            string site = Container(project, "site");
            Assert.Equal("first", Docker.Run("exec", site, "cat", "/www/index.html"));
            Ui.WaitFor(() => Run(window).Contains("Watch enabled", StringComparison.Ordinal) || Run(window).Contains("Compose's watch of site ended", StringComparison.Ordinal),
                "Compose's watch to start in the Run window", TimeSpan.FromMinutes(1));
            Assert.True(Run(window).Contains("Watch enabled", StringComparison.Ordinal), $"Compose's watch did not start: {Run(window)}");
            File.WriteAllText(Path.Combine(folder, "site", "index.html"), "second\n");
            Assert.True(Ui.Pumped(() => Docker.Said("exec", site, "cat", "/www/index.html") == "second", TimeSpan.FromMinutes(1)),
                $"Compose's watch did not sync the change: {Run(window)}");
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take the site down");
            window.Close();
        }
    }

    /// <summary>A run's log that ends while its services run (Compose's <c>logs --follow</c> crashes on Podman's own docker as a
    /// service is made anew; here its process is killed) is followed again from its end: Stop stays, what the service says
    /// next reaches the Run window, and Stop still takes it down. Each follow is told what every docker command is
    /// (<see cref="ContainerEngine.Variables"/>), so Podman's own docker writes no word of its provider into the Run window.
    /// A job its file schedules is left out, said, where up would register it with the engine or refuse the run.</summary>
    private void A_runs_log_that_ends_while_its_services_run_is_followed_again_quietly_and_Stop_still_takes_them_down()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        string folder = TestFolders.Create("ctr-relog-");
        string project = ProjectNamed("relog");
        string ticker = $"name: {project}\nservices:\n  ticker:\n    image: {Docker.Image}\n    init: true\n"
            + "    command: [\"sh\", \"-c\", \"i=0; while true; do i=$$((i+1)); echo tick $$i; sleep 1; done\"]\n";
        // A scheduled job, which up registers with the engine (or refuses, on one without them), where Compose reads jobs (5.6 on).
        string compose = TestFolders.Write(folder, "compose.yaml", ticker + $"jobs:\n  prune:\n    image: {Docker.Image}\n    command: [\"true\"]\n"
            + "    triggers:\n      schedule:\n        - cron: \"0 3 * * *\"\n");
        bool jobs = Docker.Said("compose", "-f", compose, "config", "--quiet") is not null;
        if (!jobs)
        {
            TestFolders.Write(folder, "compose.yaml", ticker);
        }
        List<System.Diagnostics.ProcessStartInfo> follows = [];
        EventHandler<ChildStart> heard = (_, start) =>
        {
            if (start.Start is { } info && info.ArgumentList.Contains("logs") && info.ArgumentList.Contains("--follow"))
            {
                lock (follows)
                {
                    follows.Add(info);
                }
            }
        };
        ChildProcesses.Started += heard;
        MainWindow window = Open(folder);
        Assert.True(window.SelectConfiguration("Compose: compose.yaml"));
        try
        {
            Launched(window, "the ticker to come up");
            if (jobs)
            {
                Assert.Contains(LaunchWords.ScheduledJobsLeftOut("Compose: compose.yaml", "prune").English, window.Status, StringComparison.Ordinal);
            }
            Ui.WaitFor(() => Run(window).Contains("tick 2\n", StringComparison.Ordinal), "the ticker's lines in the Run window", TimeSpan.FromMinutes(1));
            OwnProcess.Of(window.Runner.ProcessId ?? throw new InvalidOperationException("The run follows no log")).Kill();
            Ui.WaitFor(() => Run(window).Contains("services still run: following their log again", StringComparison.Ordinal) || !window.IsRunning,
                "the run's log to be followed again", TimeSpan.FromMinutes(1));
            Assert.True(window.IsRunning, $"The run took its log's end for its own: {window.Status}\n{Run(window)}");
            Assert.Null(window.Actions.WhyNot(AppActions.Stop, window.Actions.Context())?.Shown);
            int followed = Run(window).LastIndexOf("following their log again", StringComparison.Ordinal);
            Ui.WaitFor(() => Run(window)[followed..].Contains("tick ", StringComparison.Ordinal), "the ticker's next lines after the log was followed again",
                TimeSpan.FromMinutes(1));
            Assert.Equal("running", States(project)["ticker"]);
            string[] loud;
            lock (follows)
            {
                Assert.True(follows.Count >= 2, $"The run's first follow and the one after its log ended were not both heard: {follows.Count}");
                loud = [.. follows.Select(f => string.Join(", ", ContainerEngine.Variables.Where(v => !(f.Environment.TryGetValue(v.Key, out string? told) && told == v.Value)).Select(v => v.Key)))
                    .Where(missing => missing.Length > 0)];
            }
            Assert.True(loud.Length == 0, $"A follow of the run's log was not told {string.Join("; ", loud)}, so Podman's own docker writes its provider's word into the Run window");
        }
        finally
        {
            ChildProcesses.Started -= heard;
            Docker.Stopped(window, project, "Stop to take the ticker down");
            window.Close();
        }
    }

    /// <summary>A service that serves HTTPS serves the development certificate exported for it, as PEM with its key and no
    /// password (a certificate made for the test, which dev-certs' stand-in writes, the machine's store never read), with the
    /// project's user secrets mounted; no command line the run started names a password.</summary>
    private void A_service_that_serves_HTTPS_has_the_development_certificate_and_the_projects_user_secrets_mounted()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        // A throwaway certificate for localhost stands in for the machine's, whose store is never read and so asks no one anything.
        using RSA key = RSA.Create(2048);
        CertificateRequest request = new("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        request.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], critical: false));
        SubjectAlternativeNameBuilder names = new();
        names.AddDnsName("localhost");
        request.CertificateExtensions.Add(names.Build());
        using X509Certificate2 throwaway = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
        (string folder, string project) = Restored("https");
        TestFolders.Write(folder, "Web/Web.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk.Web\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n"
            + "    <ImplicitUsings>enable</ImplicitUsings>\n    <UserSecretsId>passenger-test-https</UserSecretsId>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(TestRun.UserSecrets, "passenger-test-https/secrets.json", "{ \"Greeting\": \"https\" }\n");
        File.WriteAllText(Path.Combine(folder, "compose.yaml"), File.ReadAllText(Path.Combine(folder, "compose.yaml"))
            .Replace("    ports: [\"8080\"]\n    depends_on", "    ports: [\"8081\"]\n    environment: { ASPNETCORE_HTTPS_PORTS: \"8081\", ASPNETCORE_HTTP_PORTS: \"\" }\n    depends_on", StringComparison.Ordinal));
        // The dev-certs stand-in answers trusted, and its PEM export writes the test's certificate and key.
        List<string> commands = [];
        MainWindow window = Open(folder, (words, at) =>
        {
            lock (commands)
            {
                commands.Add(string.Join(' ', words));
            }
            if (words is ["dev-certs", "https", "-ep", string file, "--format", "Pem", "--no-password"])
            {
                File.WriteAllText(file, throwaway.ExportCertificatePem());
                File.WriteAllText(Path.ChangeExtension(file, ".key"), key.ExportPkcs8PrivateKeyPem());
            }
            return ChildProcesses.DotnetCommand(["--version"], at);
        });
        EventHandler<ChildStart> started = (_, child) =>
        {
            lock (commands)
            {
                commands.Add(child.Command);
            }
        };
        ChildProcesses.Started += started;
        RunConfiguration web = window.Configurations.First(c => c.Kind == RunKind.Compose).Copied() with { Name = "Web over HTTPS", Services = ["web"], Generated = false };
        window.SetConfigurations([web], web.Name);
        try
        {
            Launched(window, "web to come up over HTTPS");
            string said = Docker.Run("compose", "-p", project, "port", "web", "8081").Split('\n')[0].Trim();
            int port = int.Parse(said[(said.LastIndexOf(':') + 1)..], CultureInfo.InvariantCulture);
            string? served = null;
            using HttpClientHandler handler = new()
            {
                ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
                {
                    served = certificate?.Thumbprint;
                    return true;
                },
            };
            using HttpClient https = new(handler) { Timeout = TimeSpan.FromSeconds(5) };
            string? answer = null;
            Assert.True(Ui.Pumped(() => (answer = Get(https, new Uri($"https://localhost:{port}/"))) is not null, TimeSpan.FromMinutes(1)), $"Nothing answered over HTTPS on {port}");
            Assert.Equal("web 1", answer);
            Assert.Equal(throwaway.Thumbprint, served);
            string mounts = Docker.Run("inspect", "-f", "{{range .Mounts}}{{.Destination}} {{end}}", Container(project, "web"));
            Assert.Contains("/https", mounts, StringComparison.Ordinal);
            // The project's own secrets, from the run's folder of them, never the person's.
            Assert.Contains($"{ContainerPlans.AppData}/Microsoft/UserSecrets/passenger-test-https", mounts, StringComparison.Ordinal);
            NoPasswords(commands, window);
        }
        finally
        {
            ChildProcesses.Started -= started;
            Docker.Stopped(window, project, "Stop to take web down");
            window.Close();
        }

        static string? Get(HttpClient client, Uri address)
        {
            try
            {
                return Ui.AwaitPumped(Waiting.Apart(() => client.GetStringAsync(address)), $"the answer at {address}", client.Timeout + TestFolders.Spare);
            }
            catch (Exception failed) when (failed is HttpRequestException or TaskCanceledException)
            {
                return null;
            }
        }
    }

    /// <summary>Holds what a run started (and asked dev-certs for) to naming no password: the certificate exported as PEM
    /// with none, no program given one, nor the override's file of the run.</summary>
    private static void NoPasswords(List<string> commands, MainWindow window)
    {
        string[] all;
        lock (commands)
        {
            all = [.. commands];
        }
        Assert.Contains(all, c => c.Contains("dev-certs https -ep ", StringComparison.Ordinal) && c.EndsWith("--format Pem --no-password", StringComparison.Ordinal));
        string[] holding = [.. all.Where(c => (c.Contains("dev-certs", StringComparison.Ordinal) && System.Text.RegularExpressions.Regex.IsMatch(c, @"\s(-p|--password)(\s|=|$)"))
            || c.Contains("Password=", StringComparison.OrdinalIgnoreCase) || c.Contains("__Password", StringComparison.Ordinal))];
        Assert.True(holding.Length == 0, $"A command line the run started holds a password:\n{string.Join('\n', holding)}");
        string written = window.Builds.Containers!.Plan.Compose.Single(w => w.EndsWith(".override.yaml", StringComparison.Ordinal));
        Assert.DoesNotContain("password", File.ReadAllText(written), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>A run whose service serves HTTPS with no trusted development certificate asks first, in a window that
    /// lets no agent in (--no-mcp): Run over HTTP serves it over HTTP, its page opened over HTTP; a failed export is said
    /// in the status bar; Create and Trust has dev-certs trust it and export it as PEM with no password, the person's alone
    /// to read, again once dev-certs names another certificate (an earlier Passenger's open folder and .pfx put right); Run
    /// and Profile stopped as dev-certs checks say so and leave nothing. dev-certs is a stand-in.</summary>
    private void A_run_that_serves_HTTPS_with_no_trusted_certificate_asks_to_create_and_trust_it_or_run_over_HTTP_and_says_an_export_that_fails()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in dev-certs is a shell script");
        string standIn = TestFolders.Create("devcerts-");
        (string folder, string project) = Restored("https");
        // Told to serve HTTPS, it serves HTTP on the same port whatever it is given: the stand-in's certificate is none.
        TestFolders.Write(folder, "Web/Program.cs", """
            foreach (string told in (string[])["ASPNETCORE_Kestrel__Certificates__Default__Path", "ASPNETCORE_Kestrel__Certificates__Default__KeyPath", "ASPNETCORE_HTTPS_PORTS"])
            {
                Environment.SetEnvironmentVariable(told, null);
            }
            WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
            builder.WebHost.UseUrls("http://+:8081");
            WebApplication app = builder.Build();
            app.MapGet("/", () => Message.Text);
            app.Run();

            """);
        File.WriteAllText(Path.Combine(folder, "compose.yaml"), File.ReadAllText(Path.Combine(folder, "compose.yaml"))
            .Replace("    ports: [\"8080\"]\n    depends_on", "    ports: [\"8081\"]\n    environment: { ASPNETCORE_HTTPS_PORTS: \"8081\", ASPNETCORE_HTTP_PORTS: \"\" }\n    depends_on", StringComparison.Ordinal));
        MainWindow window = Open(folder, DevCerts.In(standIn), agentsAllowed: false);
        RunConfiguration web = window.Configurations.First(c => c.Kind == RunKind.Compose).Copied() with { Name = "Web over HTTPS", Services = ["web"], Generated = false };
        window.SetConfigurations([web], web.Name);
        List<string> commands = [];
        EventHandler<ChildStart> started = (_, child) =>
        {
            lock (commands)
            {
                commands.Add(child.Command);
            }
        };
        ChildProcesses.Started += started;
        string Asked() => DevCerts.Asked(standIn);
        bool Exported() => Asked().Split('\n').Any(l => l.StartsWith("dev-certs https -ep ", StringComparison.Ordinal));
        string Env() => Docker.Run("inspect", "-f", "{{json .Config.Env}}", Container(project, "web"));
        string Mounts() => Docker.Run("inspect", "-f", "{{range .Mounts}}{{.Destination}} {{end}}", Container(project, "web"));
        try
        {
            File.WriteAllText(Path.Combine(standIn, "check"), "0");
            File.WriteAllText(Path.Combine(standIn, "slow"), string.Empty);
            foreach ((string action, Func<Task<Words?>> start) in (ReadOnlySpan<(string, Func<Task<Words?>>)>)[(AppActions.RunProgram, () => window.RunAsync()),
                (AppActions.Profile, () => window.ProfileAsync())])
            {
                Task<Words?> starting = start();
                Ui.PumpUntil(() => window.Actions.Work.Of(action)?.Stage.Shown.StartsWith("Checking the HTTPS", StringComparison.Ordinal) == true || starting.IsCompleted,
                    $"{action} to check the development certificate", TimeSpan.FromMinutes(5));
                Assert.False(starting.IsCompleted, $"{action} ended before it checked the certificate: {(starting.IsCompleted ? starting.Result : null)}");
                Assert.True(window.Perform(AppActions.Stop), "Stop could not run");
                Assert.Equal("Web over HTTPS was stopped as it started", Ui.Await(starting, $"{action} to end once stopped", TimeSpan.FromMinutes(1))?.English);
            }
            Assert.False(window.ProfilerView.Status.StartsWith("Starting", StringComparison.Ordinal), $"The profiler still says {window.ProfilerView.Status}");
            Assert.Equal(string.Empty, Docker.Run("ps", "-aq", "--filter", $"label=com.docker.compose.project={project}"));
            File.Delete(Path.Combine(standIn, "slow"));
            File.Delete(Path.Combine(standIn, "asked"));

            File.WriteAllText(Path.Combine(standIn, "check"), "7");
            Task<Words?> running = window.RunAsync();
            CertificateQuestionDialog asked = Question(window, running);
            Assert.Equal("The HTTPS development certificate is not trusted", asked.Title);
            Press(asked.HttpButton);
            Launched(window, running, "web to come up over HTTP");
            Assert.Contains("web over HTTP for this run: the development certificate is not trusted", window.Status, StringComparison.Ordinal);
            Assert.Equal("dev-certs https --check --trust\n", Asked());
            Assert.Contains("\"ASPNETCORE_HTTP_PORTS=8081\"", Env(), StringComparison.Ordinal);
            Assert.DoesNotContain("/https", Mounts(), StringComparison.Ordinal);
            Assert.Equal("web 1", Page(Published(project, "web", 8081)));
            // Its HTTPS port serves HTTP this run, so the page opens over HTTP, once web answers there.
            Ui.WaitFor(() => window.Browsed.Any(), "the browser to open at web's port", TimeSpan.FromMinutes(1));
            int served = Published(project, "web", 8081);
            Assert.True(window.Browsed is [{ Scheme: "http" } page] && page.Port == served, $"The browser opened [{string.Join(", ", window.Browsed)}], where web serves HTTP on {served}");
            Stopped(window, project);

            File.WriteAllText(Path.Combine(standIn, "check"), "0");
            File.WriteAllText(Path.Combine(standIn, "fail"), string.Empty);
            File.Delete(Path.Combine(standIn, "asked"));
            Launched(window, window.RunAsync(), "web to come up over HTTP with no certificate exported");
            Assert.Null(window.CertificateQuestion);
            Assert.Contains("web over HTTP for this run: the development certificate could not be exported: dotnet dev-certs https -ep ended with exit code 3: The keychain is locked",
                window.Status, StringComparison.Ordinal);
            Assert.Equal("open the Run window", window.StatusPlace?.Name.English);
            Assert.Contains("web serves HTTP for this run: the development certificate could not be exported", Run(window), StringComparison.Ordinal);
            Assert.Contains("\"ASPNETCORE_HTTP_PORTS=8081\"", Env(), StringComparison.Ordinal);
            Stopped(window, project);

            File.WriteAllText(Path.Combine(standIn, "check"), "6");
            File.Delete(Path.Combine(standIn, "fail"));
            File.Delete(Path.Combine(standIn, "asked"));
            running = window.RunAsync();
            asked = Question(window, running);
            Assert.Equal("No HTTPS development certificate", asked.Title);
            Press(asked.CreateButton);
            Launched(window, running, "web to come up with the certificate made and trusted");
            Assert.Equal(["dev-certs https --check --trust", "dev-certs https --trust"], Asked().Split('\n', StringSplitOptions.RemoveEmptyEntries).Take(2));
            Assert.StartsWith("dev-certs https -ep ", Asked().Split('\n', StringSplitOptions.RemoveEmptyEntries)[2], StringComparison.Ordinal);
            Assert.Contains("/https", Mounts(), StringComparison.Ordinal);
            Assert.Contains("ASPNETCORE_Kestrel__Certificates__Default__Path=/https/aspnetapp.pem", Env(), StringComparison.Ordinal);
            Assert.Contains("ASPNETCORE_Kestrel__Certificates__Default__KeyPath=/https/aspnetapp.key", Env(), StringComparison.Ordinal);
            Assert.DoesNotContain("over HTTP for this run", window.Status, StringComparison.Ordinal);
            NoPasswords(commands, window);
            // The override holds the configuration's environment: no one but its owner reads it.
            string written = window.Builds.Containers!.Plan.Compose.Single(w => w.EndsWith(".override.yaml", StringComparison.Ordinal));
            string https = Path.Combine(window.Builds.Containers!.Plan.State, "https");
            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(written));
                Assert.Equal("drwx------", File.ReadAllText(Path.Combine(standIn, "folder")).Trim());
                OwnersAlone(https, "aspnetapp.pem", "aspnetapp.key");
            }
            Stopped(window, project);

            // The copy kept is not known to be the certificate dev-certs names now: exported again, then kept.
            File.WriteAllText(Path.Combine(standIn, "check"), "0");
            foreach ((string thumbprint, bool again) in (ReadOnlySpan<(string, bool)>)[(new string('A', 40), true), (new string('A', 40), false), (new string('B', 40), true)])
            {
                File.WriteAllText(Path.Combine(standIn, "thumbprint"), thumbprint);
                File.Delete(Path.Combine(standIn, "asked"));
                File.Delete(Path.Combine(standIn, "folder"));
                if (again && !OperatingSystem.IsWindows())
                {
                    // As an earlier Passenger left them: the folder open to others, and the key theirs to read.
                    File.SetUnixFileMode(https, File.GetUnixFileMode(https) | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute);
                    File.SetUnixFileMode(Path.Combine(https, "aspnetapp.key"), File.GetUnixFileMode(Path.Combine(https, "aspnetapp.key")) | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
                }
                // An earlier Passenger's .pfx and its password, which the mounted folder would give the container.
                File.WriteAllText(Path.Combine(https, "aspnetapp.pfx"), "earlier");
                File.WriteAllText(Path.Combine(https, "password"), "earlier");
                Launched(window, window.RunAsync(), "web to come up with the certificate dev-certs names");
                Assert.True(Exported() == again, $"With dev-certs naming {thumbprint[..4]}…, the certificate was {(again ? "not exported again" : "exported again")}: {Asked()}");
                Assert.Contains("ASPNETCORE_Kestrel__Certificates__Default__Path=/https/aspnetapp.pem", Env(), StringComparison.Ordinal);
                Assert.False(File.Exists(Path.Combine(https, "aspnetapp.pfx")) || File.Exists(Path.Combine(https, "password")),
                    "An earlier Passenger's .pfx and password are still in the folder the container mounts");
                if (again && !OperatingSystem.IsWindows())
                {
                    Assert.Equal("drwx------", File.ReadAllText(Path.Combine(standIn, "folder")).Trim());
                    OwnersAlone(https, "aspnetapp.pem", "aspnetapp.key", "thumbprint");
                }
                NoPasswords(commands, window);
                Stopped(window, project);
            }
        }
        finally
        {
            ChildProcesses.Started -= started;
            Docker.Stopped(window, project, "Stop to take web down");
            window.Close();
        }

        static void OwnersAlone(string folder, params string[] files)
        {
            foreach (string file in files)
            {
                Assert.True(File.GetUnixFileMode(Path.Combine(folder, file)) == (UnixFileMode.UserRead | UnixFileMode.UserWrite),
                    $"The certificate's {file} is {File.GetUnixFileMode(Path.Combine(folder, file))}, which others may read");
            }
        }

        static CertificateQuestionDialog Question(MainWindow window, Task<Words?> running)
        {
            Ui.PumpUntil(() => window.CertificateQuestion is not null || running.IsCompleted, "the run to ask about the certificate", TimeSpan.FromMinutes(5));
            Assert.True(window.CertificateQuestion is not null, $"The run asked nothing of its certificate: {(running.IsCompleted ? running.Result : null)}");
            return DialogButtonsTests.Check(window.CertificateQuestion!);
        }

        static void Launched(MainWindow window, Task<Words?> running, string what)
        {
            string? refused = Ui.Await(running, what, TimeSpan.FromMinutes(5))?.English;
            Assert.True(refused is null, $"{refused}{Ui.BuildErrors(window)}\n{Run(window)}");
        }

        static void Stopped(MainWindow window, string project)
        {
            Docker.Stopped(window, project, "Stop to take web down", "com.docker.compose.service=web");
            Ui.WaitFor(() => !window.IsRunning, "the log to stop being followed");
        }
    }

    /// <summary>A service's user secrets reach it in its container, from Passenger's build and as deployed by an image whose
    /// user is its own (on Linux, run as the person, who alone may read them): its project's folder of them alone is
    /// mounted, where .NET finds it whoever the app runs as, and never another project's. The backing service the runs keep
    /// after Stop runs on for the next, until the folder closes.</summary>
    private void A_services_user_secrets_reach_it_in_its_container_from_Passengers_build_and_as_deployed_and_only_its_own_are_mounted_its_backing_service_kept()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        (string folder, string project) = Restored("secrets");
        string id = $"passenger-test-{project}";
        TestFolders.Write(folder, "Web/Web.csproj", $"<Project Sdk=\"Microsoft.NET.Sdk.Web\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n"
            + $"    <ImplicitUsings>enable</ImplicitUsings>\n    <UserSecretsId>{id}</UserSecretsId>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(folder, "Web/Program.cs", "WebApplication app = WebApplication.Create(args);\napp.MapGet(\"/\", () => app.Configuration[\"Greeting\"] ?? \"no secret\");\napp.Run();\n");
        // Kept as dotnet user-secrets keeps them: readable by their owner alone.
        string secrets = Path.Combine(TestRun.UserSecrets, id, "secrets.json");
        TestFolders.Write(TestRun.UserSecrets, $"{id}/secrets.json", "{ \"Greeting\": \"from secrets\" }\n");
        TestFolders.Write(TestRun.UserSecrets, "another-project/secrets.json", "{ \"Greeting\": \"another's\" }\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(secrets, UnixFileMode.UserRead | UnixFileMode.UserWrite);
            File.SetUnixFileMode(Path.GetDirectoryName(secrets)!, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        // As deployed: web published (no static web assets of this machine's to look for) into the runtime's image, run as its own user.
        ChildResult built = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["publish", Path.Combine(folder, "Web", "Web.csproj"), "-c", "Debug",
            "-o", Path.Combine(folder, "deployed"), "--no-restore", "-nologo", "-v:q"], folder), null, TimeSpan.FromMinutes(5).Scaled(), CancellationToken.None)), "web's publish", TimeSpan.FromMinutes(5) + TestFolders.Spare);
        Assert.True(built.Succeeded, $"web did not build: {built.Output}{built.Error}");
        // Its files readable by any user whatever the mode the run made them with: in the image they are root's.
        TestFolders.Write(folder, "Web/Deployed.Dockerfile", $"FROM {SupportedVersions.Images.Containers.DotnetAspnet}\nUSER $APP_UID\nWORKDIR /app\nCOPY --chmod=755 deployed .\nEXPOSE 8080\nENTRYPOINT [\"dotnet\", \"Web.dll\"]\n");
        TestFolders.Write(folder, "deployed.yaml", "services:\n  web:\n    build: { context: ., dockerfile: Web/Deployed.Dockerfile }\n    environment: { ASPNETCORE_ENVIRONMENT: Development }\n");
        MainWindow window = Open(folder);
        RunConfiguration fast = window.Configurations.First(c => c.Kind == RunKind.Compose).Copied() with
        {
            Name = "Web from Passenger's build",
            Services = ["web"],
            KeepBackingServices = true,
            Generated = false,
        };
        RunConfiguration deployed = fast with { Name = "Web as deployed", Mode = ContainerMode.Images, ComposeFiles = [.. fast.ComposeFiles, Path.Combine(folder, "deployed.yaml")] };
        window.SetConfigurations([fast, deployed], fast.Name);
        bool closed = false;
        try
        {
            foreach (RunConfiguration each in (RunConfiguration[])[fast, deployed])
            {
                Assert.True(window.SelectConfiguration(each.Name));
                Launched(window, $"{each.Name} to come up");
                Assert.Equal(["cache", "web"], States(project).Keys.Order(StringComparer.Ordinal));
                Assert.Equal("from secrets", Served(window, project, "web"));
                string[] mounts = Docker.Run("inspect", "-f", "{{range .Mounts}}{{.Destination}}\n{{end}}", Container(project, "web")).Split('\n', StringSplitOptions.RemoveEmptyEntries);
                Assert.Equal([$"{ContainerPlans.AppData}/Microsoft/UserSecrets/{id}"], mounts.Where(m => m.Contains("secrets", StringComparison.OrdinalIgnoreCase)));
                if (OperatingSystem.IsLinux() && each.Mode == ContainerMode.Images)
                {
                    Assert.Contains("web runs as you", window.Status, StringComparison.Ordinal);
                }
                Docker.Stopped(window, project, $"Stop to take {each.Name} down", "com.docker.compose.service=web");
                Assert.Equal("running", States(project)["cache"]);
                if (each == fast)
                {
                    Assert.Equal($"{fast.Name} stopped: its .NET services were taken down, cache kept running", window.Status);
                }
                Ui.WaitFor(() => !window.IsRunning, "the log to stop being followed");
            }
            closed = true;
            window.Close();
            Assert.True(Ui.Pumped(() => Docker.NoneLeft(project), TimeSpan.FromMinutes(2)), "The kept cache outlived its folder");
        }
        finally
        {
            if (!closed)
            {
                window.Perform(AppActions.Stop);
                window.Close();
                Docker.TakenDown(project, "Stop and the folder's end to take every container down");
            }
        }
    }

    /// <summary>Containers of the run's Compose project that Passenger did not make (the person's own docker compose up's), of
    /// a service the run would start, are replaced only once the person says so: Cancel runs nothing and leaves them as they
    /// are; Replace Them runs it in their place, and Stop then takes the run's down. One of a service the run never starts,
    /// an orphan of the project, is no one's to replace: it outlives the run's start and its Stop, only what carries this
    /// process's labels taken down.</summary>
    private void Containers_of_the_project_Passenger_did_not_make_are_replaced_only_once_the_person_says_so_and_an_orphan_outlives_the_run()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        (string folder, string project) = ready.Shop.Take("theirs");
        // The person's own cache, from their own compose up (with the run's label, so the run's end removes it should this test not).
        TestFolders.Write(folder, "theirs.yaml", $"services:\n  cache:\n    labels: [\"{Docker.RunLabel}\"]\n");
        Docker.Run("compose", "-f", Path.Combine(folder, "compose.yaml"), "-f", Path.Combine(folder, "theirs.yaml"), "up", "-d", "cache");
        string theirs = Container(project, "cache");
        // Their own container of a service the compose file does not have.
        string own = $"{project}-own";
        Docker.Run(["run", "-d", .. Docker.AnyPids, "--name", own, "--label", Docker.RunLabel, "--label", $"com.docker.compose.project={project}",
            "--label", "com.docker.compose.service=notes", "--label", "com.docker.compose.oneoff=False", Docker.Image, "sleep", "600"]);
        MainWindow window = Open(folder);
        RunConfiguration cache = window.Configurations.First(c => c.Kind == RunKind.Compose).Copied() with { Name = "Cache", Services = ["cache"], Generated = false };
        window.SetConfigurations([cache], cache.Name);
        try
        {
            Task<Words?> running = window.RunAsync();
            ConfirmDialog asked = Question(window, running);
            string listed = string.Join('\n', asked.GetVisualDescendants().OfType<Avalonia.Controls.TextBlock>().Select(t => t.Text));
            Assert.Contains($"{project}-cache-1", listed, StringComparison.Ordinal);
            Assert.DoesNotContain(own, listed, StringComparison.Ordinal);
            // What it replaces no Undo brings back, so Enter answers Cancel (#3262).
            Ui.Press(asked, "ENTER");
            Assert.Equal($"Cache was not run: {project}-cache-1 of {project}, which Passenger did not make for this folder, were left as they are", Ui.Await(running, "Run to end once Enter answered", TimeSpan.FromMinutes(1))?.English);
            Assert.Equal(theirs, Container(project, "cache"));
            Assert.Equal("running", Docker.State(theirs));

            running = window.RunAsync();
            Ui.ClickButton(Question(window, running), ContainerWords.ReplaceThem.Shown);
            string? refused = Ui.Await(running, "cache to come up in place of the person's", TimeSpan.FromMinutes(5))?.English;
            Assert.True(refused is null, $"{refused}{Ui.BuildErrors(window)}\n{Run(window)}");
            string ours = Container(project, "cache");
            Assert.NotEqual(theirs, ours);
            Assert.Equal(ContainerLabels.ProcessValue, Docker.Run("inspect", "-f", $"{{{{index .Config.Labels \"{ContainerLabels.Process}\"}}}}", ours));
            Assert.Equal("running", Docker.State(own));
            Docker.Stopped(window, project, "Stop to take the run's cache down", "com.docker.compose.service=cache");
            Assert.Equal("running", Docker.State(own));
            Ui.WaitFor(() => !window.IsRunning, "the log to stop being followed");
        }
        finally
        {
            window.Perform(AppActions.Stop);
            foreach (string left in Docker.Run("ps", "-aq", "--filter", $"label=com.docker.compose.project={project}").Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                Docker.Remove(left);
            }
            window.Close();
        }

        static ConfirmDialog Question(MainWindow window, Task<Words?> running)
        {
            Ui.PumpUntil(() => window.ReplaceQuestion is not null || running.IsCompleted, "the run to ask about the containers it would replace", TimeSpan.FromMinutes(2));
            Assert.True(window.ReplaceQuestion is not null, $"The run asked nothing of the person's own container: {(running.IsCompleted ? running.Result : null)}");
            return DialogButtonsTests.Check(window.ReplaceQuestion!);
        }
    }

    /// <summary>A configuration whose every service is marked Don't start runs nothing, saying why, where up given no service
    /// would have started them all.</summary>
    private static void A_configuration_that_starts_no_service_says_so_and_starts_nothing(MainWindow window, string project)
    {
        RunConfiguration none = window.Configurations.First(c => c.Kind == RunKind.Compose).Copied() with
        {
            Name = "None",
            ServiceActions = new Dictionary<string, ServiceStart> { ["web"] = ServiceStart.DontStart, ["api"] = ServiceStart.DontStart, ["cache"] = ServiceStart.DontStart },
            Generated = false,
        };
        window.SetConfigurations([none], none.Name);
        try
        {
            Assert.Equal($"None starts nothing: every service it would start is marked Don't start ({PlacePath.Of("Run", "Edit Configurations").English})",
                Ui.Await(window.RunAsync(), "Run to refuse", TimeSpan.FromMinutes(2))?.English);
            Assert.Equal(string.Empty, Docker.Run("ps", "-aq", "--filter", $"label=com.docker.compose.project={project}"));
        }
        finally
        {
            window.Perform(AppActions.Stop);
        }
    }

    /// <summary>A Docker Compose project (.dcproj) naming its Compose project (DockerComposeProjectName) runs its services under
    /// that name, over the one its compose file gives: Compose lists the project by it, its containers carry it and none the
    /// file's name, and Stop takes them down.</summary>
    private void A_Docker_Compose_projects_DockerComposeProjectName_names_the_Compose_project_its_run_brings_up_and_Stop_takes_down()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        (string folder, string files) = ready.Shop.Take("dcfile");
        string project = ProjectNamed("dcproj");
        TestFolders.Write(folder, "docker-compose.dcproj", $"""
            <Project ToolsVersion="15.0" Sdk="Microsoft.Docker.Sdk">
              <PropertyGroup Label="Globals">
                <DockerComposeProjectName>{project}</DockerComposeProjectName>
                <DockerComposeBaseFilePath>compose</DockerComposeBaseFilePath>
                <DockerServiceName>web</DockerServiceName>
              </PropertyGroup>
            </Project>

            """);
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"Web/Web.csproj\" />\n  <Project Path=\"Api/Api.csproj\" />\n  <Project Path=\"docker-compose.dcproj\" />\n</Solution>\n");
        MainWindow window = Open(folder);
        Assert.True(window.SelectConfiguration("docker-compose"), $"No configuration of the .dcproj: [{string.Join(", ", window.Configurations.Select(c => c.Name))}]");
        try
        {
            Launched(window, "the Docker Compose project to come up");
            Assert.Equal(["api", "cache", "web"], States(project).Keys.Order(StringComparer.Ordinal));
            Assert.All(States(project).Values, state => Assert.Equal("running", state));
            Assert.Contains($"\"Name\":\"{project}\"", Docker.Run("compose", "ls", "--all", "--format", "json"), StringComparison.Ordinal);
            Assert.True(States(files).Count == 0, $"The compose file's own project {files} was brought up beside the .dcproj's {project}");
            Assert.Equal("web 1", Served(window, project, "web"));
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take the Docker Compose project's containers down");
        }
        Ui.WaitFor(() => !window.IsRunning, "the log to stop being followed");
        window.Close();
    }

    /// <summary>Detach lets go of a Docker Compose project's run on a real engine: its containers run on, the run no longer
    /// followed nor Stop's; the close of a window nobody sees asks nothing and takes them down, as it takes all the folder
    /// started.</summary>
    private void Detach_leaves_a_Docker_Compose_projects_containers_running_until_the_window_closes()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        (string folder, string project) = ready.Shop.Take();
        TestFolders.Write(folder, "docker-compose.dcproj", """
            <Project ToolsVersion="15.0" Sdk="Microsoft.Docker.Sdk">
              <PropertyGroup>
                <DockerComposeBaseFilePath>compose</DockerComposeBaseFilePath>
              </PropertyGroup>
            </Project>

            """);
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"Web/Web.csproj\" />\n  <Project Path=\"Api/Api.csproj\" />\n  <Project Path=\"docker-compose.dcproj\" />\n</Solution>\n");
        MainWindow window = Open(folder);
        Assert.True(window.SelectConfiguration("docker-compose"), $"No configuration of the .dcproj: [{string.Join(", ", window.Configurations.Select(c => c.Name))}]");
        try
        {
            Launched(window, "the Docker Compose project to come up");
            Assert.True(window.Perform(AppActions.Detach), "Detach did not run");
            Ui.WaitFor(() => !window.IsRunning, "the run to be let go of");
            Assert.StartsWith("Detached from docker-compose", window.Status, StringComparison.Ordinal);
            Assert.Equal("Nothing is running", window.Actions.WhyNot(AppActions.Stop, window.Actions.Context())?.Shown);
            Assert.Equal(["api", "cache", "web"], States(project).Keys.Order(StringComparer.Ordinal));
            Assert.All(States(project).Values, state => Assert.Equal("running", state));
            Assert.Equal("web 1", Served(window, project, "web"));
        }
        catch
        {
            Docker.Stopped(window, project, "Stop to take every container down");
            throw;
        }
        // A window nobody sees asks nothing: its close takes them down.
        window.Close();
        Docker.TakenDown(project, "the window's close to take down the containers of the run let go of");
    }

    /// <summary>Two windows on folders of one name (a/x and b/x) run one Compose project, each its own service. Detach in one
    /// and close it: the question asks of that window's container alone, and Leave Running leaves only it as the person's,
    /// never the other window's, which stays its run's, so the end of its Passenger would still take it down.</summary>
    private void Leave_Running_leaves_the_person_only_the_closing_windows_containers_of_a_Compose_project_another_folder_runs_too()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        string project = ProjectNamed("letgo");
        (string first, string second) = SameNamed(project, "left", "right");
        MainWindow leaving = Open(first, seen: true);
        MainWindow staying = Open(second);
        try
        {
            foreach (MainWindow window in (MainWindow[])[leaving, staying])
            {
                Assert.True(window.SelectConfiguration("Compose: compose.yaml"), $"No Compose configuration: [{string.Join(", ", window.Configurations.Select(c => c.Name))}]");
                Launched(window, "the folder's Compose run to come up");
            }
            string left = Docker.Run("inspect", "-f", "{{.Id}}", $"{project}-left-1")[..12];
            string right = Docker.Run("inspect", "-f", "{{.Id}}", $"{project}-right-1")[..12];
            Assert.True(leaving.Perform(AppActions.Detach), "Detach did not run");
            Ui.WaitFor(() => !leaving.IsRunning, "the run to be let go of");
            leaving.Close();
            Ui.ClickButton(ContainersTests.AskedOfLetGo(leaving), "Leave Running");
            Ui.WaitFor(() => !leaving.IsVisible, "the window to close once Leave Running was chosen");
            IReadOnlyList<string> persons = ContainerLabels.LeftIn(TestRun.Settings);
            Assert.Contains(left, persons);
            Assert.False(persons.Contains(right), $"Leave Running in {first}'s window left {project}-right-1, the run of {second}'s window, to the person: "
                + "the end of this Passenger and the next one's clean-up would pass it over");
            Assert.Equal("running", Docker.State($"{project}-left-1"));
            Docker.Stopped(staying, project, "the other window's Stop to take its own container down", $"{ComposeLabels.Service}=right");
        }
        finally
        {
            Closed(project, leaving, staying);
        }
    }

    /// <summary>A run of a Compose project another window runs too, from a folder of the same name, asks before taking that
    /// window's container of a service both start, as it asks of the person's own; Cancel leaves it to the run that made it.</summary>
    private void A_run_asks_before_replacing_another_windows_container_of_a_Compose_project_of_the_same_name()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        string project = ProjectNamed("taken");
        (string first, string second) = SameNamed(project, "cache", "cache");
        MainWindow running = Open(first);
        MainWindow taking = Open(second);
        try
        {
            Assert.True(running.SelectConfiguration("Compose: compose.yaml"), $"No Compose configuration: [{string.Join(", ", running.Configurations.Select(c => c.Name))}]");
            Launched(running, "the first folder's Compose run to come up");
            string theirs = Container(project, "cache");
            Assert.True(taking.SelectConfiguration("Compose: compose.yaml"));
            Task<Words?> started = taking.RunAsync();
            Ui.PumpUntil(() => taking.ReplaceQuestion is not null || started.IsCompleted, "the run to ask about the other window's container", TimeSpan.FromMinutes(2));
            Assert.True(taking.ReplaceQuestion is not null,
                $"The run took {project}-cache-1 from the other window's run asking nothing: {(started.IsCompleted ? started.Result : null)}");
            Ui.ClickButton(DialogButtonsTests.Check(taking.ReplaceQuestion!), "Cancel");
            Assert.Equal($"Compose: compose.yaml was not run: {project}-cache-1 of {project}, which Passenger did not make for this folder, were left as they are",
                Ui.Await(started, "Run to end once Cancel was answered", TimeSpan.FromMinutes(1))?.English);
            Assert.Equal(theirs, Container(project, "cache"));
            Assert.Equal("running", Docker.State(theirs));
        }
        finally
        {
            Closed(project, running, taking);
        }
    }

    /// <summary>Two folders of the project's name (a/x and b/x), each a compose.yaml of one sleeping busybox service and no
    /// name of its own, so each run's Compose project is its folder's name, the same for both.</summary>
    private static (string First, string Second) SameNamed(string project, string firstService, string secondService)
    {
        string root = TestFolders.Create($"ctr-{project}-");
        string first = PathNames.Canonical(Directory.CreateDirectory(Path.Combine(root, "a", project)).FullName);
        string second = PathNames.Canonical(Directory.CreateDirectory(Path.Combine(root, "b", project)).FullName);
        TestFolders.Write(first, "compose.yaml", Sleeping(firstService));
        TestFolders.Write(second, "compose.yaml", Sleeping(secondService));
        return (first, second);

        static string Sleeping(string service) =>
            $"services:\n  {service}:\n    image: {Docker.Image}\n    command: [\"sleep\", \"600\"]\n    network_mode: none\n";
    }

    /// <summary>Closes the windows and removes what is left of the project: asked, never run, since the windows' own take-down
    /// may be removing it still.</summary>
    private static void Closed(string project, params MainWindow[] windows)
    {
        foreach (MainWindow window in windows)
        {
            window.Close();
        }
        Docker.Remove([.. Docker.Run("ps", "-aq", "--filter", $"label={ComposeLabels.Project}={project}").Split('\n', StringSplitOptions.RemoveEmptyEntries)]);
    }

    private static void Press(Avalonia.Controls.Button button)
    {
        Ui.Click(button);
    }

    /// <summary>A folder with a solution of two ASP.NET Core projects, each with a Dockerfile of .NET's own stages, and a
    /// compose.yaml running them beside a busybox "cache" they do not need; its Compose project named for the test.</summary>
    internal static (string Folder, string Project) Shop(string name)
    {
        string folder = TestFolders.Create($"ctr-{name}-");
        string project = ProjectNamed(name);
        WriteShop(folder, project);
        return (PathNames.Canonical(folder), project);
    }

    /// <summary><see cref="Shop(string)"/>'s solution, restored with the next few tests' before this one took it, its Compose
    /// project named for the test; the test's end removes it.</summary>
    private (string Folder, string Project) Restored(string name)
    {
        string folder = ready.Folders.Take("ctr-shop-", made =>
        {
            WriteShop(made, ProjectNamed("shop"));
            return Path.Combine(made, "Shop.slnx");
        });
        taken.Add(folder);
        string project = ProjectNamed(name);
        TestFolders.Write(folder, "compose.yaml", Compose(project));
        return (PathNames.Canonical(folder), project);
    }

    /// <summary>The class's shared pre-restored Shop folder and isolated RestoredFolders batch fixture.</summary>
    public sealed class Ready : IAsyncLifetime
    {
        public RestoredFolders Folders { get; } = new();

        public ShopFolder Shop { get; } = new("ctr-shop-", ProjectNamed("shop"), WriteShop);

        public async ValueTask InitializeAsync()
        {
            if (await Docker.WhyNotAsync() is null)
            {
                await Shop.InitializeAsync();
            }
        }

        public async ValueTask DisposeAsync()
        {
            Folders.Dispose();
            await Shop.DisposeAsync();
        }
    }

    /// <summary>One pre-restored Shop folder whose bin and obj stay warm across steps: files outside bin and obj are
    /// written back and added files removed between takes so UpToDate skips unchanged builds.</summary>
    public sealed class ShopFolder(string prefix, string defaultProject, Action<string, string> write) : IAsyncLifetime
    {
        private readonly Dictionary<string, byte[]> written = new(PathNames.Comparer);
        private readonly HashSet<string> folders = new(PathNames.Comparer);
        private string? folder;

        public async ValueTask InitializeAsync()
        {
            string made = PathNames.Canonical(TestFolders.Unowned(prefix));
            await TestFolders.PrepareAsync(async () =>
            {
                write(made, defaultProject);
                await Restore.RunAsync(Path.Combine(made, "Shop.slnx"));
                folders.UnionWith(Directory.EnumerateDirectories(made, "*", SearchOption.AllDirectories).Where(path => Own(made, path)));
                foreach (string file in Directory.EnumerateFiles(made, "*", SearchOption.AllDirectories).Where(path => Own(made, path)))
                {
                    written[file] = File.ReadAllBytes(file);
                }
            }, made);
            folder = made;
        }

        public (string Folder, string Project) Take(string? name = null)
        {
            string root = folder ?? throw new InvalidOperationException("The Shop fixture was not initialized");
            string project = name is null ? defaultProject : ProjectNamed(name);
            WriteBack(root, project);
            return (root, project);
        }

        public ValueTask DisposeAsync()
        {
            if (folder is not null)
            {
                TestFolders.Delete(folder);
            }
            return ValueTask.CompletedTask;
        }

        private void WriteBack(string root, string project)
        {
            foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories).Where(path => Own(root, path) && !written.ContainsKey(path)).ToList())
            {
                File.Delete(file);
            }
            foreach (string dir in Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories).Where(path => Own(root, path) && !folders.Contains(path)).OrderByDescending(d => d.Length).ToList())
            {
                TestFolders.Delete(dir);
            }
            DateTime built = Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
                .Where(path => Made(root, path)).Select(File.GetLastWriteTimeUtc).DefaultIfEmpty(DateTime.MinValue).Max();
            byte[] compose = System.Text.Encoding.UTF8.GetBytes(Compose(project));
            foreach ((string file, byte[] bytes) in written)
            {
                bool isCompose = Path.GetFileName(file).Equals("compose.yaml", StringComparison.Ordinal);
                byte[] expected = isCompose ? compose : bytes;
                if (!File.Exists(file) || !File.ReadAllBytes(file).AsSpan().SequenceEqual(expected))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(file)!);
                    File.WriteAllBytes(file, expected);
                    if (!isCompose && File.GetLastWriteTimeUtc(file) <= built)
                    {
                        File.SetLastWriteTimeUtc(file, built + TimeSpan.FromSeconds(1));
                    }
                }
            }
        }

        private static bool Own(string root, string path) => !Made(root, path);

        private static bool Made(string root, string path) => PathNames.Route(path, root).Split('/').Any(part => part is "bin" or "obj");
    }

    /// <summary>A docker of the test's own over the real one, passing on every command but two, each once a file beside it asks:
    /// Compose's <c>restart</c> fails once <c>fail-restart</c> is there; an <c>up</c> making a service anew once <c>hold-up</c>
    /// is there is held until ended, <c>held</c> naming the service, and the next take-down's list (<c>ps -aq</c>) is the
    /// engine's, a container of that service labelled as the list asked made just after it (<c>late</c>), as the engine
    /// finishes one it was making as Compose ended. The CLI.</summary>
    private static string OverEngine(string folder)
    {
        string cli = Path.Combine(folder, "docker");
        File.WriteAllText(cli, string.Join('\n', (string[])[
            "#!/bin/sh",
            "here=$(dirname \"$0\")",
            $"real='{ContainerEngine.Shared.Cli}'",
            "if [ \"$1\" = compose ]; then",
            "  for word in \"$@\"; do",
            "    if [ \"$word\" = restart ] && [ -f \"$here/fail-restart\" ]; then",
            "      rm -f \"$here/fail-restart\"",
            "      echo 'Error response from daemon: the stand-in refused the restart' >&2",
            "      exit 1",
            "    fi",
            "    if [ \"$word\" = --force-recreate ] && [ -f \"$here/hold-up\" ]; then",
            "      rm -f \"$here/hold-up\"",
            "      eval \"service=\\${$#}\"",
            "      echo \"$service\" > \"$here/held\"",
            "      while true; do sleep 0.2; done",
            "    fi",
            "  done",
            "fi",
            "if [ \"$1 $2\" = 'ps -aq' ] && [ -f \"$here/held\" ] && [ ! -f \"$here/late\" ]; then",
            "  listed=$(\"$real\" \"$@\") || exit $?",
            $"  labels='--label {Docker.RunLabel} --label {ComposeLabels.Service}='$(cat \"$here/held\")",
            "  for word in \"$@\"; do",
            "    case \"$word\" in label=*) labels=\"$labels --label ${word#label=}\" ;; esac",
            "  done",
            $"  \"$real\" run -d {string.Join(' ', Docker.AnyPids)} $labels {Docker.Image} sleep 600 > /dev/null || exit 1",
            "  touch \"$here/late\"",
            "  [ -z \"$listed\" ] || echo \"$listed\"",
            "  exit 0",
            "fi",
            "exec \"$real\" \"$@\"",
            string.Empty]));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(cli, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        return cli;
    }

    /// <summary>A test's Compose project's name: the test run's and the test's own, so whatever it leaves is told apart.</summary>
    internal static string ProjectNamed(string name) => $"ptest{Environment.ProcessId.ToString(CultureInfo.InvariantCulture)}{name}";

    internal static void WriteShop(string folder, string project)
    {
        TestFolders.Write(folder, "Shop.slnx", "<Solution>\n  <Project Path=\"Web/Web.csproj\" />\n  <Project Path=\"Api/Api.csproj\" />\n</Solution>\n");
        foreach (string app in (string[])["Web", "Api"])
        {
            TestFolders.Write(folder, $"{app}/{app}.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>"));
            TestFolders.Write(folder, $"{app}/Program.cs", "WebApplication app = WebApplication.Create(args);\napp.MapGet(\"/\", () => Message.Text);\napp.Run();\n");
            TestFolders.Write(folder, $"{app}/Message.cs", $"public static class Message\n{{\n    public const string Text = \"{app.ToLowerInvariant()} 1\";\n}}\n");
            TestFolders.Write(folder, $"{app}/Dockerfile", $"""
                FROM {SupportedVersions.Images.Containers.DotnetAspnet} AS base
                USER $APP_UID
                WORKDIR /app
                EXPOSE 8080

                FROM {SupportedVersions.Images.Containers.DotnetSdk} AS build
                WORKDIR /src
                COPY . .
                RUN dotnet publish "{app}/{app}.csproj" -c Release -o /app/publish

                FROM base AS final
                WORKDIR /app
                COPY --from=build /app/publish .
                ENTRYPOINT ["dotnet", "{app}.dll"]

                """);
        }
        TestFolders.Write(folder, ".dockerignore", "compose.yaml\n*.yaml\n*.yml\n**/obj\n**/bin\n.passenger\n.git\n");
        TestFolders.Write(folder, "compose.yaml", Compose(project));
    }

    /// <summary>The solution's compose.yaml, its Compose project of this name.</summary>
    internal static string Compose(string project) => $$"""
        name: {{project}}
        services:
          web:
            build: { context: ., dockerfile: Web/Dockerfile }
            ports: ["8080"]
            depends_on: { cache: { condition: service_healthy } }
          api:
            build: { context: ., dockerfile: Api/Dockerfile }
            ports: ["8080"]
          cache:
            image: {{Docker.Image}}
            command: ["sh", "-c", "mkdir -p /www && echo cache > /www/index.html && exec httpd -f -p 6379 -h /www"]
            healthcheck: { test: ["CMD", "wget", "-q", "-O", "-", "http://localhost:6379/"], interval: 200ms, retries: 150 }

        """;

    /// <summary>A window on a Compose solution; with no C# language server unless a test asks it something (Hot Reload),
    /// since a container run, its debugging and its profiling ask it nothing; <paramref name="seen"/> as a person's window,
    /// which asks the person as it closes.</summary>
    internal static MainWindow Open(string folder, DotnetWords? devCertificates = null, bool agentsAllowed = true, bool languageServer = false, ContainerEngine? engine = null,
        bool seen = false, ContainerToolsSource? tools = null)
    {
        MainWindow window = new()
        {
            Width = 1200, Height = 800, DevCertificates = devCertificates, AgentsAllowed = agentsAllowed, StartsLanguageServer = languageServer,
            Engine = engine ?? ContainerEngine.Shared, Unseen = !seen && PassengerApp.ShowsNoWindow, ContainerToolsFrom = tools,
        };
        window.Show();
        window.OpenFolder(folder);
        Ui.Settle();
        return window;
    }

    /// <summary>Each service's container's state, by service, failing the test when docker cannot say.</summary>
    internal static Dictionary<string, string> States(string project) => StatesOf(Docker.Run(StatesAsked(project)));

    /// <inheritdoc cref="States"/>
    internal static async Task<Dictionary<string, string>> StatesAsync(string project) => StatesOf(await Docker.RunAsync(StatesAsked(project)));

    private static string[] StatesAsked(string project) => ["compose", "-p", project, "ps", "--all", "--format", "{{.Service}} {{.State}}"];

    /// <summary>Each service's container's state as a wait looks at them: null while docker cannot say.</summary>
    internal static Dictionary<string, string>? StatesNow(string project) =>
        Docker.Said(StatesAsked(project)) is { } said ? StatesOf(said) : null;

    /// <summary>Compose's lines of services and states; a service with two containers for a moment (one made anew beside the
    /// one it replaces) has both states, joined, which no single state equals.</summary>
    private static Dictionary<string, string> StatesOf(string said) =>
        said.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(l => l.Split(' ')).Where(p => p.Length == 2)
            .GroupBy(p => p[0], StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => string.Join('+', g.Select(p => p[1])), StringComparer.Ordinal);

    internal static string Container(string project, string service) => Docker.Run(ContainerAsked(project, service, all: false));

    /// <inheritdoc cref="Container"/>
    internal static Task<string> ContainerAsync(string project, string service) => Docker.RunAsync(ContainerAsked(project, service, all: false));

    private static string[] ContainerAsked(string project, string service, bool all) =>
        ["ps", all ? "-aq" : "-q", "--filter", $"label=com.docker.compose.project={project}", "--filter", $"label=com.docker.compose.service={service}"];

    /// <summary>When a service's container last started; empty while it has none, stopped or not (a restart between its
    /// stop and its start, a container made anew), which a wait reads as not yet.</summary>
    internal static string Started(string project, string service) =>
        Docker.Ask(ContainerAsked(project, service, all: true)).Trim() is { Length: > 0 } container && !container.Contains('\n', StringComparison.Ordinal)
            ? Docker.Ask(["inspect", "-f", "{{.State.StartedAt}}", container]).Trim()
            : string.Empty;

    /// <inheritdoc cref="Started"/>
    internal static async Task<string> StartedAsync(string project, string service) =>
        (await Docker.AskAsync(ContainerAsked(project, service, all: true))).Trim() is { Length: > 0 } container && !container.Contains('\n', StringComparison.Ordinal)
            ? (await Docker.AskAsync(["inspect", "-f", "{{.State.StartedAt}}", container])).Trim()
            : string.Empty;

    /// <summary>The host's port a service's port inside (8080 unless given) is published on.</summary>
    internal static int Published(string project, string service, int inside = 8080)
    {
        string said = Docker.Run("compose", "-p", project, "port", service, inside.ToString(CultureInfo.InvariantCulture)).Split('\n')[0].Trim();
        return int.Parse(said[(said.LastIndexOf(':') + 1)..], CultureInfo.InvariantCulture);
    }

    /// <summary>The page a port serves, waited for until it answers.</summary>
    private static string Page(int port)
    {
        string? answer = null;
        Assert.True(Ui.Pumped(() => (answer = Answer(port)) is not null, TimeSpan.FromMinutes(1)), $"Nothing answered on port {port}");
        return answer!;
    }

    /// <summary>The page a service serves on the port its 8080 is published on, or the test failed with what its container
    /// and the Run window say of why it serves none.</summary>
    private static string Served(MainWindow window, string project, string service)
    {
        string said = Docker.Ask(["compose", "-p", project, "port", service, "8080"]).Split('\n')[0].Trim();
        string? answer = null;
        // Docker's CLI says 0.0.0.0:port; on Podman's socket ":port", the address left out.
        if (said.LastIndexOf(':') is int colon and >= 0 && int.TryParse(said[(colon + 1)..], NumberStyles.None, CultureInfo.InvariantCulture, out int port)
            && Ui.Pumped(() => (answer = Answer(port)) is not null, TimeSpan.FromMinutes(1)))
        {
            return answer!;
        }
        string container = Docker.Ask(["ps", "-aq", "--filter", $"label=com.docker.compose.project={project}", "--filter", $"label=com.docker.compose.service={service}"]).Trim();
        Assert.Fail($"{service} gave no answer ({said}); its container: {Docker.Ask(["inspect", "-f", "{{.State.Status}} {{.State.ExitCode}} {{.Config.User}}", container])}"
            + $"\nits log's end:\n{Docker.Ask(["logs", "--tail", "40", container])}\nthe Run window:\n{Run(window)}");
        return said;
    }

    internal static string? Answer(int port)
    {
        try
        {
            return Ui.AwaitPumped(Waiting.Apart(() => Http.GetStringAsync(new Uri($"http://localhost:{port}/"))), $"the answer on port {port}", Http.Timeout + TestFolders.Spare);
        }
        catch (Exception failed) when (failed is HttpRequestException or TaskCanceledException)
        {
            return null;
        }
    }

    /// <summary>Runs the chosen configuration, failing with what its services said when it does not come up.</summary>
    private static void Launched(MainWindow window, string what)
    {
        string? refused = Ui.Await(window.RunAsync(), what, TimeSpan.FromMinutes(5))?.English;
        Assert.True(refused is null, $"{refused}{Ui.BuildErrors(window)}\n{Run(window)}");
    }

    internal static string Run(MainWindow window)
    {
        window.BottomPanel.Run.Flush();
        return window.BottomPanel.Run.Document.Snapshot.ToString();
    }
}

/// <summary>What a Compose run's output costs on its way into the Run console, counted off the window's thread: the class
/// runs alone, as whatever a class beside the window tests allocates meanwhile would count as the console's.</summary>
[Collection(ProcessAlone.Name)]
public sealed class ContainerRunsBytesTests
{
    /// <summary>A Compose run's output costs the same small amount for each line however many come: 10,000 lines of its image's
    /// build through the Run console, its secrets masked as they come, and 10,000 of its service's log after it, allocate no
    /// more for each line off the window's thread, where they are read and masked, than <see cref="AspireConsoleBytesTests.PumpBytes"/>
    /// over what 1,000 do.</summary>
    [AvaloniaFact]
    public void A_compose_runs_build_and_log_cost_a_small_constant_for_each_line_however_many_come()
    {
        Assert.SkipWhen(Docker.WhyNot is not null, Docker.WhyNot ?? string.Empty);
        string folder = TestFolders.Create("ctr-lines-");
        string project = ContainerRunsTests.ProjectNamed("lines");
        // 20 steps 0.2 s apart however many lines, so runs last alike; a build clips what it ran past 200 KiB a second.
        TestFolders.Write(folder, "lines.sh", """
            [ "$1" = build ] && { echo 'connecting with DB_PASSWORD=hunter2-not-shown'; echo 'sent Authorization: Bearer abc.def-not-shown'; }
            n=$(cat /lines)
            step=$((n / 20))
            [ "$step" -gt 0 ] || step=1
            i=0
            while [ "$i" -lt "$n" ]; do
                awk -v from="$i" -v n="$n" -v step="$step" 'BEGIN { for (j = from + 1; j <= from + step && j <= n; j++) printf "info: request %06d served in 4 ms by worker %d\n", j, j % 8 }'
                i=$((i + step))
                sleep 0.2
            done
            echo "wrote $n lines"

            """);
        TestFolders.Write(folder, "Dockerfile", $"FROM {Docker.Image}\nCOPY lines lines.sh /\nRUN sh /lines.sh build\n");
        TestFolders.Write(folder, "compose.yaml", $"name: {project}\nservices:\n  lines:\n    build: {{ context: ., no_cache: true }}\n    pull_policy: build\n"
            + "    init: true\n    command: [\"sh\", \"-c\", \"sh /lines.sh; sleep 600\"]\n");
        TestFolders.Write(folder, "lines", "1");
        MainWindow window = ContainerRunsTests.Open(folder);
        Assert.True(window.SelectConfiguration("Compose: compose.yaml"));
        try
        {
            (long, long) Ran(int count)
            {
                File.WriteAllText(Path.Combine(folder, "lines"), count.ToString(CultureInfo.InvariantCulture));
                Task<Words?> running = Task.FromResult<Words?>(null);
                (long, long) allocated = AspireConsoleBytesTests.Streamed(window.BottomPanel.Run, [$"wrote {count} lines\n", $"wrote {count} lines\n"], () => running = window.RunAsync());
                string? refused = Ui.Await(running, "the service to come up", TimeSpan.FromMinutes(5))?.English;
                Assert.True(refused is null, $"{refused}\n{ContainerRunsTests.Run(window)}");
                // The console keeps the last megabyte of what came, which after 10,000 lines of each is past the build's first lines.
                string shown = ContainerRunsTests.Run(window);
                Assert.True((count > 1_000 || (shown.Contains("DB_PASSWORD=" + ContainerSecrets.Masked, StringComparison.Ordinal)
                    && shown.Contains("Authorization: " + ContainerSecrets.Masked, StringComparison.Ordinal))) && !shown.Contains("not-shown", StringComparison.Ordinal),
                    $"The build's secrets were not masked as they came:\n{string.Join('\n', shown.Split('\n').Where(line => line.Contains("DB_PASSWORD", StringComparison.Ordinal) || line.Contains("Authorization", StringComparison.Ordinal)))}");
                Docker.Stopped(window, project, "Stop to take the service down");
                Ui.WaitFor(() => !window.IsRunning, "the log to stop being followed");
                return allocated;
            }
            AspireConsoleBytesTests.LineCost each = AspireConsoleBytesTests.PerLine(Ran, 2);
            TestContext.Current.TestOutputHelper?.WriteLine($"For each line more: {each}");
            Assert.True(each.Pumps < AspireConsoleBytesTests.PumpBytes,
                $"A Compose run's build and log allocated {each.Pumps:N0} bytes off the window's thread for each line of 10,000 more than of 1,000, as if each read or line were copied again to be masked");
        }
        finally
        {
            Docker.Stopped(window, project, "Stop to take the service down");
            window.Close();
        }
    }
}
