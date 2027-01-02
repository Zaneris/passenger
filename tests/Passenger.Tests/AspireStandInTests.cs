using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Aspire;
using Passenger.App.Aspire.Protocol;
using Passenger.App.Run;
using Passenger.App.Telemetry;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>The Aspire window over an AppHost's resource service, a stand-in the test drives (<see cref="AspireInteractionHost"/>),
/// which a stand-in AppHost names in its launch profile (<see cref="StandInAppHost"/>): the window runs that AppHost as a person
/// runs theirs and speaks to the stand-in with the key it gave it. No Aspire package, dashboard, orchestrator or CLI is needed,
/// so these run on every system.</summary>
public sealed class AspireStandInTests(StandInAppHost project) : IClassFixture<StandInAppHost>
{
    /// <summary>Runs a step on a fresh <see cref="AspireStandInTests"/> instance sharing the stand-in AppHost fixture.</summary>
    private void StepApart(string name, Action<AspireStandInTests> step) =>
        Flow.StepApart(name, () => new AspireStandInTests(project), step);

    /// <summary>AppHosts found and run: single-file AppHosts found and followed, Rerun of one whose code changed, a
    /// release run, and Running and Rerun following the configuration chosen while an AppHost runs.</summary>
    [AvaloniaFact]
    public void An_AppHost_is_found_run_and_rerun_as_its_configuration_says_ending_with_its_own_programs()
    {
        project.Reset();
        string sdk = $"#:sdk Aspire.AppHost.Sdk@{AspireApp.TemplatesVersion}\nvar builder = DistributedApplication.CreateBuilder(args);\nbuilder.Build().Run();\n";
        TestFolders.Write(project.Folder, "Loose/apphost.cs", sdk);
        TestFolders.Write(project.Folder, ".hidden/apphost.cs", sdk);
        TestFolders.Write(project.Folder, "Later/Notes.cs", "System.Console.WriteLine(\"Not an AppHost yet\");\n");
        MainWindow discovery = project.Open(null, languageServer: false);
        try
        {
            Flow.Step("single file AppHosts are found as the folder opens and followed as files come change and go",
                () => Single_file_AppHosts_are_found_as_the_folder_opens_and_followed_as_files_come_change_and_go(discovery, sdk));
            Flow.Step("a single file AppHost that came with its folder is read only once the folder has stood still",
                () => A_single_file_AppHost_that_came_with_its_folder_is_read_only_once_the_folder_has_stood_still(discovery, sdk));
        }
        finally
        {
            discovery.Close();
        }
        StepApart("rerun runs an AppHost whose own code changed again once stopped and leaves one unchanged running", t => t.Rerun_runs_an_AppHost_whose_own_code_changed_again_once_stopped_and_leaves_one_unchanged_running());
        StepApart("run under release runs the AppHosts release build whose console names its files from the open folder", t => t.Run_under_release_runs_the_AppHosts_release_build_whose_console_names_its_files_from_the_open_folder());
        StepApart("running and Rerun follow the configuration chosen while an AppHost runs", t => t.Running_and_Rerun_follow_the_configuration_chosen_while_an_AppHost_runs());
    }

    /// <summary>Restarting a running configuration, retrying a taken resource service port on another port, reading logs
    /// from an orchestrator-placed dashboard, and opening the dashboard signed in via browser and Aspire link.</summary>
    [AvaloniaFact]
    public void An_AppHost_restarts_its_run_or_port_and_opens_its_dashboard_signed_in()
    {
        StepApart("run or Debug of a configuration that runs starts it again and only the Run consoles own is said running", t => t.Run_or_Debug_of_a_configuration_that_runs_starts_it_again_and_only_the_Run_consoles_own_is_said_running());
        StepApart("an AppHost whose chosen resource service port was taken as it started is started again on another saying so", t => t.An_AppHost_whose_chosen_resource_service_port_was_taken_as_it_started_is_started_again_on_another_saying_so());
        StepApart("an AppHost given no dashboard address has its logs read where its orchestrator placed the dashboard", t => t.An_AppHost_given_no_dashboard_address_has_its_logs_read_where_its_orchestrator_placed_the_dashboard());
        StepApart("an AppHost that opens the browser opens its dashboard signed in and the Aspire window links to it", t => t.An_AppHost_that_opens_the_browser_opens_its_dashboard_signed_in_and_the_Aspire_window_links_to_it());
    }

    /// <summary>A run ending with its own AppHosts while another runs on, an older kept AppHost opening with its Aspire
    /// configuration, and a service added by path lent trust only beside the open folder.</summary>
    [AvaloniaFact]
    public void An_AppHost_ends_with_its_own_programs_keeps_legacy_configurations_and_lends_trust_beside_the_folder()
    {
        StepApart("a run of an AppHost ends with its own AppHosts while another configurations runs on", t => t.A_run_of_an_AppHost_ends_with_its_own_AppHosts_while_another_configurations_runs_on());
        StepApart("an AppHost an older Passenger kept as a plain project opens with its Aspire configuration", t => t.An_AppHost_an_older_Passenger_kept_as_a_plain_project_opens_with_its_Aspire_configuration());
        StepApart("a service an AppHost adds by path beside the open folder starts lent its trust and one above it is refused saying why", t => t.A_service_an_AppHost_adds_by_path_beside_the_open_folder_starts_lent_its_trust_and_one_above_it_is_refused_saying_why());
    }

    /// <summary>The Aspire window: a JavaScript resource's folder and restart, a sensitive argument as dots, a database
    /// connection while running, the graph's edges and DCP output lines, a resource's row, details, commands and merged
    /// console, log landing cost, and log and span details tables.</summary>
    [AvaloniaFact]
    public void The_Aspire_window_shows_each_resources_row_console_telemetry_and_graph_its_secrets_as_dots()
    {
        project.Reset();
        project.BuildApi();
        string app = PathNames.Canonical(Directory.CreateDirectory(project.PathOf("frontend")).FullName);
        File.WriteAllText(Path.Combine(app, "package.json"), "{ \"name\": \"frontend\", \"scripts\": { \"dev\": \"vite\" } }\n");
        File.Delete(project.KeyFile);
        AspireInteractionHost groupA = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        MainWindow windowA = OpenRunning(groupA);
        try
        {
            Flow.Step("a javascript app resource goes to its folder and restarts from its row", () => A_javascript_app_resource_goes_to_its_folder_and_restarts_from_its_row(groupA, windowA, app));
            Flow.Step("an argument the AppHost marks sensitive shows as dots in the log the console and the list of programs", () => An_argument_the_AppHost_marks_sensitive_shows_as_dots_in_the_log_the_console_and_the_list_of_programs(groupA, windowA));
            Flow.Step("a database an AppHost runs is a connection while it runs its string never shown", () => A_database_an_AppHost_runs_is_a_connection_while_it_runs_its_string_never_shown(groupA, windowA));
        }
        finally
        {
            windowA.Close();
            Ui.Await(Complete(groupA.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }

        project.Reset();
        project.BuildApi();
        project.ServiceLogs.Clear();
        AspireInteractionHost groupB = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        groupB.PushResource(new Resource
        {
            Name = "web", DisplayName = "web", Uid = "web", ResourceType = "Project", State = "Waiting",
            Relationships = { new ResourceRelationship { ResourceName = "api", Type = "WaitFor" }, new ResourceRelationship { ResourceName = "cache", Type = "Reference" } },
        });
        groupB.PushResource(new Resource
        {
            Name = "api", DisplayName = "api", Uid = "api", ResourceType = "Project", State = "Waiting",
            Relationships = { new ResourceRelationship { ResourceName = "cache", Type = "WaitFor" }, new ResourceRelationship { ResourceName = "db", Type = "WaitFor" } },
        });
        groupB.PushResource(new Resource { Name = "cache", DisplayName = "cache", Uid = "cache", ResourceType = "Container", State = "Running" });
        groupB.PushResource(new Resource { Name = "db", DisplayName = "db", Uid = "db", ResourceType = "Container", State = "Starting" });
        MainWindow windowB = OpenRunning(groupB);
        try
        {
            Flow.Step("the apphosts graph has an edge for each wait and a node chooses its row", () => The_apphosts_graph_has_an_edge_for_each_wait_and_a_node_chooses_its_row(groupB, windowB));
            Flow.Step("a services output reaches DCP a line at a time each without its line end", () => A_services_output_reaches_DCP_a_line_at_a_time_each_without_its_line_end());
        }
        finally
        {
            windowB.Close();
            Ui.Await(Complete(groupB.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }

        project.Reset();
        AspireInteractionHost groupD = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        AspireDashboardHost dashboardD = Ui.Await(AspireDashboardHost.StartAsync(), "the stand-in dashboard");
        dashboardD.Streams = true;
        Resource detailsService = new()
        {
            Name = "apiservice", DisplayName = "apiservice", Uid = "api", ResourceType = "Project", State = "Running",
            HealthReports = { new HealthReport { Key = "ready", Status = HealthStatus.Healthy, Description = "It answers" } },
            Urls = { new Url { EndpointName = "http", FullUrl = "http://localhost:5310/" } },
            Environment =
            {
                new Passenger.App.Aspire.Protocol.EnvironmentVariable { Name = "GREETING", Value = "hello-shown" },
                new Passenger.App.Aspire.Protocol.EnvironmentVariable { Name = "API_KEY", Value = "key-never-shown" },
                new Passenger.App.Aspire.Protocol.EnvironmentVariable { Name = "DATABASE_URL", Value = "postgres://app:pass-never-shown@db/shop" },
            },
            Properties = { new ResourceProperty { Name = "project.path", Value = Google.Protobuf.WellKnownTypes.Value.ForString(project.ProjectFile) } },
            Commands = { new ResourceCommand { Name = "resource-restart", DisplayName = "Restart", State = ResourceCommandState.Enabled } },
        };
        // As the AppHost sends arguments one of which it marks sensitive: both lists marked sensitive, the marks numbers.
        groupD.PushResource(WithArguments(detailsService, ["--api-key", "arg-never-shown", "--port", "5310", "positional-never-shown"], [0, 0, 0, 0, 1], marked: true));
        groupD.PushResource(new Resource { Name = "cache", DisplayName = "cache", Uid = "cache", ResourceType = "Container", ResourceTypeDisplayName = "Redis Insight", State = "Starting" });
        MainWindow windowD = OpenRunning(groupD, dashboardD.Endpoint);
        try
        {
            Flow.Step("the window shows a resources row details commands and merged console as Containers shows a services", () =>
            {
                The_window_shows_a_resources_row_details_commands_and_merged_console_as_Containers_shows_a_services(groupD, windowD, detailsService);
                windowD.Width = 1200;
                Ui.Press(windowD, "ESCAPE");
                Ui.Settle();
            });
            Flow.Step("a log landing costs the UI thread what it adds however many are kept",
                () => A_log_landing_costs_the_UI_thread_what_it_adds_however_many_are_kept(groupD, dashboardD, windowD));
        }
        finally
        {
            windowD.Close();
            Ui.Await(Complete(dashboardD.DisposeAsync().AsTask()), "the stand-in dashboard to stop");
            Ui.Await(Complete(groupD.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
        StepApart("a logs and a spans details read as tables of their fields their code and frames linked", t => t.A_logs_and_a_spans_details_read_as_tables_of_their_fields_their_code_and_frames_linked());
    }

    /// <summary>The Aspire window streaming consoles across generations, charting web request durations on Stats, reading
    /// only a restarted resource's console, marking Don't start services and waiting links, and tracking WSL containers.</summary>
    [AvaloniaFact]
    public void The_Aspire_window_streams_consoles_charts_stats_and_tracks_restarts_waits_and_wsl_containers()
    {
        project.Reset();
        string web = project.WriteWebApp();
        AspireInteractionHost groupC = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        groupC.PushResource(new Resource { Name = "apiservice", DisplayName = "apiservice", Uid = "first", ResourceType = "Project", State = "Running" });
        MainWindow windowC = OpenRunning(groupC);
        try
        {
            Flow.Step("the console drops overlapping lines follows a new generation links its lines and ends its streams when hidden", () => The_console_drops_overlapping_lines_follows_a_new_generation_links_its_lines_and_ends_its_streams_when_hidden(groupC, windowC));
            Flow.Step("a web services request duration is charted on its Stats tab while the tab is shown", () => A_web_services_request_duration_is_charted_on_its_Stats_tab_while_the_tab_is_shown(groupC, windowC, web));
        }
        finally
        {
            windowC.Close();
            Ui.Await(Complete(groupC.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }

        StepApart("a resources restart reads only its own console again", t => t.A_resources_restart_reads_only_its_own_console_again());
        StepApart("a service marked Dont start reads Not started in its row and Details", t => t.A_service_marked_Dont_start_reads_Not_started_in_its_row_and_Details());
        StepApart("a resource waiting for another says what for in its details with links both ways", t => t.A_resource_waiting_for_another_says_what_for_in_its_details_with_links_both_ways());
        StepApart("an AppHost told WSL Containers has its session container found listed followed and taken down through wslc", t => t.An_AppHost_told_WSL_Containers_has_its_session_container_found_listed_followed_and_taken_down_through_wslc());
    }

    /// <summary>Aspire services as one flow, each step one test's check in an instance of its own: a service started
    /// with arguments where the AppHost says no resource's, Profile asking which service and Stop reading the profile
    /// before the program goes, a failed restart said in words, Rerun restarting only a service whose scoped CSS
    /// changed, each replica restarted and acted on as its own program, Profile giving up past its time however late
    /// its timer runs, and a Restart going through the run and attaching again.</summary>
    [AvaloniaFact]
    public void An_Aspire_services_restart_replica_and_profile_act_on_its_own_program_saying_what_failed()
    {
        project.Reset();
        project.BuildApi();
        File.Delete(project.KeyFile);
        AspireInteractionHost profiling = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        MainWindow profileWindow = OpenRunning(profiling);
        System.Net.WebSockets.ClientWebSocket? subscribed = null;
        try
        {
            Flow.Step("a service started with arguments by an AppHost that says no resources arguments starts without waiting for them",
                () => subscribed = A_service_started_with_arguments_by_an_AppHost_that_says_no_resources_arguments_starts_without_waiting_for_them(profileWindow));
            profiling.PushResource(ApiResource());
            Flow.Step("profile of a running AppHost asks which service in a dialog held to the dialogs rules", () => Profile_of_a_running_AppHost_asks_which_service_in_a_dialog_held_to_the_dialogs_rules(profiling, profileWindow));
            Flow.Step("stop reads the profile of an Aspire service as it runs before its program goes", () => Stop_reads_the_profile_of_an_Aspire_service_as_it_runs_before_its_program_goes(profiling, profileWindow));
        }
        finally
        {
            subscribed?.Dispose();
            profileWindow.Close();
            Ui.Await(Complete(profiling.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
        StepApart("a restart that fails is said as its refusal in words", t => t.A_restart_that_fails_is_said_as_its_refusal_in_words());
        StepApart("rerun restarts a service whose scoped CSS changed and nothing for other CSS", t => t.Rerun_restarts_a_service_whose_scoped_CSS_changed_and_nothing_for_other_CSS());
        StepApart("each replica of a service restarts by its own resource", t => t.Each_replica_of_a_service_restarts_by_its_own_resource());
        StepApart("each action on one replica of a service acts on its own program and holds it alone", t => t.Each_action_on_one_replica_of_a_service_acts_on_its_own_program_and_holds_it_alone());
        project.Reset();
        project.BuildApi();
        File.Delete(project.KeyFile);
        AspireInteractionHost limitHost = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        project.Serve(limitHost);
        MainWindow limitWindow = project.Open(project.Program, languageServer: false);
        try
        {
            Ui.WaitFor(() => limitWindow.Configurations.Any(configuration => configuration.Name == StandInAppHost.Configuration), "the stand-in AppHost's Aspire configuration");
            Assert.True(limitWindow.SelectConfiguration(StandInAppHost.Configuration));
            limitWindow.AspireRuntime.ProfileLimit = TimeSpan.FromMilliseconds(10);
            Flow.Step("profile of an AppHost gives up on a service past its time saying so (false)", () =>
            {
                Profile_of_an_AppHost_gives_up_on_a_service_past_its_time_saying_so(limitHost, limitWindow, false, firstRun: true);
                File.Delete(project.KeyFile);
                File.Delete(project.SessionFile);
            });
            Flow.Step("profile of an AppHost gives up on a service past its time saying so (true)",
                () => Profile_of_an_AppHost_gives_up_on_a_service_past_its_time_saying_so(limitHost, limitWindow, true, firstRun: false));
        }
        finally
        {
            limitWindow.Close();
            Ui.Await(Complete(limitHost.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
        StepApart("an Aspire services Restart goes through its run and one attached as it ran is attached again", t => t.An_Aspire_services_Restart_goes_through_its_run_and_one_attached_as_it_ran_is_attached_again());
        StepApart("a service stopped alone is ended at once as its Stop is asked for again", t => t.A_service_stopped_alone_is_ended_at_once_as_its_Stop_is_asked_for_again());
    }

    /// <summary>Debugging Aspire services: Rerun attaching again past a refused attach, both replicas debugged and one
    /// replica's Debug saying the next run debugs every one, and a service the debugger cannot reach running on saying so.</summary>
    [AvaloniaFact]
    public void Aspire_services_are_debugged_and_hot_reloaded_or_run_on_saying_why_the_debugger_could_not_reach_them()
    {
        StepApart("rerun attaches again to each service attached as it ran after one attach is refused", t => t.Rerun_attaches_again_to_each_service_attached_as_it_ran_after_one_attach_is_refused());
        StepApart("both replicas of a service are debugged at once each in a tab of its own", t => t.Both_replicas_of_a_service_are_debugged_at_once_each_in_a_tab_of_its_own());
        StepApart("debug of one replica says the next run debugs every replica which it does", t => t.Debug_of_one_replica_says_the_next_run_debugs_every_replica_which_it_does());
        project.Reset();
        project.BuildApi();
        File.Delete(project.KeyFile);
        AspireInteractionHost unreachableHost = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        project.Serve(unreachableHost);
        MainWindow unreachableWindow = project.Open(project.Program, languageServer: false);
        System.Net.WebSockets.ClientWebSocket? unreachableSocket = null;
        bool unreachableClosed = false;
        try
        {
            Ui.WaitFor(() => unreachableWindow.Configurations.Any(configuration => configuration.Name == StandInAppHost.Configuration), "the stand-in AppHost's Aspire configuration");
            Assert.True(unreachableWindow.SelectConfiguration(StandInAppHost.Configuration));
            Ui.Launched(unreachableWindow, unreachableWindow.DebugAsync(), "the stand-in AppHost to come up debugged");
            Flow.Step("a held Aspire service the debugger cannot reach runs on without it saying so",
                () => unreachableSocket = A_held_Aspire_service_the_debugger_cannot_reach_runs_on_without_it_saying_so(unreachableWindow));
            Flow.Step("an Aspire service the debugger cannot reach runs on and so does a program it starts",
                () => An_Aspire_service_the_debugger_cannot_reach_runs_on_and_so_does_a_program_it_starts(unreachableWindow));
            Flow.Step("a held services update handlers hook no debugger took lets go of its socket as the window closes",
                () => A_held_services_update_handlers_hook_no_debugger_took_lets_go_of_its_socket_as_the_window_closes(unreachableWindow, () => unreachableClosed = true));
        }
        finally
        {
            if (!unreachableClosed)
            {
                unreachableWindow.Close();
            }
            unreachableSocket?.Dispose();
            Ui.Await(Complete(unreachableHost.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>Hot Reload of Aspire services (one update per save and an edit made as it starts applied), service
    /// actions greyed on a container and Debug starting an unstarted service, and an Avalonia service's bindings and
    /// saved XAML.</summary>
    [AvaloniaFact]
    public void Aspire_services_take_hot_reload_start_on_debug_and_report_avalonia_bindings_and_xaml()
    {
        StepApart("a save during an apply to a service run with Hot Reload sends it one update", t => t.A_save_during_an_apply_to_a_service_run_with_Hot_Reload_sends_it_one_update());
        StepApart("an edit made after the AppHosts build as its service starts is applied once the service runs", t => t.An_edit_made_after_the_AppHosts_build_as_its_service_starts_is_applied_once_the_service_runs());
        StepApart("service actions grey with why on a container and Debug starts a service left unstarted under the debugger", t => t.Service_actions_grey_with_why_on_a_container_and_Debug_starts_a_service_left_unstarted_under_the_debugger());
        project.Reset();
        string bindingsApp = project.WriteBindingsApp();
        AspireInteractionHost bindingsHost = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        MainWindow bindingsWindow = OpenRunning(bindingsHost);
        try
        {
            (System.Net.WebSockets.ClientWebSocket notified, System.Net.HttpStatusCode answer) = project.AskToStartApi("bindings", projectPath: bindingsApp);
            using System.Net.WebSockets.ClientWebSocket subscribed = notified;
            Assert.True((int)answer is >= 200 and < 300, $"The IDE refused the run session: {answer}");
            Flow.Step("an agent is told the failed bindings of an Avalonia app the AppHost runs as a service",
                () => An_agent_is_told_the_failed_bindings_of_an_Avalonia_app_the_AppHost_runs_as_a_service(bindingsHost, bindingsWindow));
            Flow.Step("an Avalonia app the AppHost runs as a service takes its saved xaml into its window",
                () => An_Avalonia_app_the_AppHost_runs_as_a_service_takes_its_saved_xaml_into_its_window(bindingsHost, bindingsWindow, bindingsApp));
        }
        finally
        {
            bindingsWindow.Close();
            Ui.Await(Complete(bindingsHost.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>The AppHost's interactions as one flow, each step one test's check in an instance of its own: a
    /// confirmation cancelled and a form it updates sending what the dialog shows, a notification leaving the keys
    /// where the person types, a prompt closing with the window that ends the AppHost, a terminal prompt closed any way
    /// answered cancelled, and a file input it replaces refusing the upload under way.</summary>
    [AvaloniaFact]
    public void The_AppHosts_questions_are_answered_as_the_dialog_shows_them_and_never_take_the_persons_keys()
    {
        project.Reset();
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        MainWindow window = OpenRunning(backend);
        try
        {
            Flow.Step("a confirmation cancelled and a form the AppHost updates send what the dialog shows", () => A_confirmation_cancelled_and_a_form_the_AppHost_updates_send_what_the_dialog_shows(backend, window));
            Flow.Step("a notification the AppHost sends while the person types leaves the keys where they are", () => A_notification_the_AppHost_sends_while_the_person_types_leaves_the_keys_where_they_are(backend, window));
            Flow.Step("a terminal prompt closed any way is answered cancelled and ordinary prompts go on", () => A_terminal_prompt_closed_any_way_is_answered_cancelled_and_ordinary_prompts_go_on(backend, window));
            Flow.Step("a file input the AppHost replaces refuses the upload under way and takes the file chosen again", () => A_file_input_the_AppHost_replaces_refuses_the_upload_under_way_and_takes_the_file_chosen_again(backend, window));
            Flow.Step("a prompt the AppHost shows closes with the window whose close ends the AppHost", () => A_prompt_the_AppHost_shows_closes_with_the_window_whose_close_ends_the_AppHost(backend, window));
        }
        finally
        {
            window.Close();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>What the stand-in shell scripts answer as one flow, off Windows alone (it runs no shell script), each step in
    /// an instance of its own: HTTPS with no trusted certificate asked once, Debug taking Run's place, Discover taking a CLI
    /// of a supported line, an AppHost run outside read with no credentials and its service attached to, a Go AppHost run
    /// through the CLI, an engine stopping or down said once, and the Containers window's AppHost row merging its
    /// containers.</summary>
    [AvaloniaFact]
    public void An_AppHosts_certificate_CLI_and_container_engine_are_asked_and_said_as_each_answers()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in dev-certs, aspire CLI and container engine are shell scripts");
        project.Reset();
        string certStandIn = TestFolders.Create("devcerts-");
        File.WriteAllText(Path.Combine(certStandIn, "check"), "7");
        AspireInteractionHost certHost = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        const string Https = "https://localhost:7311";
        project.Serve(certHost, Https);
        MainWindow certWindow = new() { Width = 1200, Height = 800, Autosaves = false, StartsLanguageServer = false, DevCertificates = DevCerts.In(certStandIn) };
        certWindow.Show();
        certWindow.OpenFolder(project.Folder);
        Ui.Settle();
        try
        {
            Ui.WaitFor(() => certWindow.Configurations.Any(configuration => configuration.Name == StandInAppHost.Configuration), "the stand-in AppHost's Aspire configuration");
            Assert.True(certWindow.SelectConfiguration(StandInAppHost.Configuration));
            Flow.Step("an AppHost that serves HTTPS with no trusted certificate asks once before it starts to run over HTTP or trust it", () =>
            {
                An_AppHost_that_serves_HTTPS_with_no_trusted_certificate_asks_once_before_it_starts_to_run_over_HTTP_or_trust_it(certStandIn, certWindow, Https);
                if (certWindow.IsRunning)
                {
                    Assert.True(certWindow.Perform(AppActions.Stop), "Stop could not run");
                    Ui.WaitFor(() => certWindow.AspireRuntime.Apps.Count == 0 && !certWindow.IsRunning, "Stop to end the AppHost");
                }
                File.Delete(Path.Combine(certStandIn, "untrustable"));
                File.Delete(Path.Combine(certStandIn, "openssl"));
                File.Delete(Path.Combine(certStandIn, "asked"));
                File.Delete(project.KeyFile);
            });
            Flow.Step("debug while Run brings the AppHost up takes its place",
                () => Debug_while_Run_brings_the_AppHost_up_takes_its_place(certStandIn, certWindow));
        }
        finally
        {
            certWindow.Close();
            Ui.Await(Complete(certHost.DisposeAsync().AsTask()), "the stand-in resource service to stop");
            TestFolders.Delete(certStandIn);
        }

        project.Reset();
        string cli = StandInCli();
        string cliFolder = Path.GetDirectoryName(cli)!;
        MainWindow cliWindow = OpenWithCli(cli);
        try
        {
            Flow.Step("discover takes a CLI of a supported line from its least release and says why it will not take another",
                () => Discover_takes_a_CLI_of_a_supported_line_from_its_least_release_and_says_why_it_will_not_take_another(cliFolder, cliWindow));
            Flow.Step("an AppHost read through the CLI shows its addresses without credentials and its failure masked", () =>
            {
                An_AppHost_read_through_the_CLI_shows_its_addresses_without_credentials_and_its_failure_masked(cliFolder, cliWindow);
                File.Delete(Path.Combine(cliFolder, "failure"));
                File.WriteAllText(Path.Combine(cliFolder, "version"), new Version(AspireVersions.Lines.Max(line => line.Line) + 1, 0, 0) + "\n");
                FindAction(cliWindow, "Discover Aspire AppHosts");
                Ui.WaitFor(() => cliWindow.AspireWindow.AppSelector.Items.Count == 0, "the CLI's discovered AppHosts cleared between steps");
            });
            Flow.Step("a NET service of an AppHost run outside Passenger is attached to as it runs and a Go program is refused saying why",
                () => A_NET_service_of_an_AppHost_run_outside_Passenger_is_attached_to_as_it_runs_and_a_Go_program_is_refused_saying_why(cliFolder, cliWindow));
        }
        finally
        {
            cliWindow.Close();
            TestFolders.Delete(cliFolder);
        }
        Flow.StepApart("a Go AppHost runs through the aspire CLI and its NET service is debugged and takes Hot Reload", () => new AspireStandInTests(project), t => t.A_Go_AppHost_runs_through_the_aspire_CLI_and_its_NET_service_is_debugged_and_takes_Hot_Reload());

        project.Reset();
        string engineFolder = TestFolders.Create("aspire-engine-");
        (string engineCli, string engineState) = ContainersTests.StandInEngine(engineFolder, up: true);
        AspireInteractionHost engineHost = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        project.Serve(engineHost);
        MainWindow engineWindow = new()
        {
            Width = 1200, Height = 800, Autosaves = false, WarmServer = project.Server, StartsLanguageServer = false,
            Engine = new Passenger.App.Containers.ContainerEngine(cli: engineCli),
        };
        engineWindow.Show();
        engineWindow.OpenFolder(project.Folder);
        Ui.Settle();
        try
        {
            Ui.WaitFor(() => engineWindow.Configurations.Any(configuration => configuration.Name == StandInAppHost.Configuration), "the stand-in AppHost's Aspire configuration");
            Assert.True(engineWindow.SelectConfiguration(StandInAppHost.Configuration));
            Flow.Step("a container engine that stops while an AppHost runs is said in the status bar and Problems as for a container run", () =>
            {
                A_container_engine_that_stops_while_an_AppHost_runs_is_said_in_the_status_bar_and_Problems_as_for_a_container_run(engineHost, engineWindow, engineState);
                Assert.True(engineWindow.Perform(AppActions.Stop), "Stop could not run");
                Ui.WaitFor(() => engineWindow.AspireRuntime.Apps.Count == 0 && !engineWindow.IsRunning, "Stop to end the AppHost");
                File.Delete(project.KeyFile);
            });
            Flow.Step("an engine down as an AppHost starts is said once and its events ending leave the runs own words",
                () => An_engine_down_as_an_AppHost_starts_is_said_once_and_its_events_ending_leave_the_runs_own_words(engineWindow, engineFolder, engineState));
        }
        finally
        {
            engineWindow.Close();
            Ui.Await(Complete(engineHost.DisposeAsync().AsTask()), "the stand-in resource service to stop");
            TestFolders.Delete(engineFolder);
        }

        Flow.StepApart("the Containers windows AppHost row merges its containers logs and stats", () => new AspireStandInTests(project), t => t.The_Containers_windows_AppHost_row_merges_its_containers_logs_and_stats());
    }

    /// <summary>A single-file AppHost has its run configuration as the folder opens, found among the files of the folder's one
    /// walk, and as the folder watcher sees one come, a C# file gain the AppHost SDK's line, or one go; never one under a hidden
    /// folder, which a walk for what projects build passes over.</summary>
    private void Single_file_AppHosts_are_found_as_the_folder_opens_and_followed_as_files_come_change_and_go(MainWindow window, string sdk)
    {
        string loose = PathNames.Canonical(project.PathOf("Loose/apphost.cs"));
        string notes = PathNames.Canonical(project.PathOf("Later/Notes.cs"));
        Ui.WaitFor(() => Found(window, loose), "the single-file AppHost there as the folder opened");
        Assert.DoesNotContain(window.Configurations, c => c.Project.Contains($"{Path.DirectorySeparatorChar}.hidden{Path.DirectorySeparatorChar}", StringComparison.Ordinal));
        Assert.False(Found(window, notes), "A C# file without the AppHost SDK's line was taken for a single-file AppHost");

        TestFolders.Write(project.Folder, "Came/apphost.cs", sdk);
        string came = PathNames.Canonical(project.PathOf("Came/apphost.cs"));
        Ui.WaitFor(() => Found(window, came), "a single-file AppHost made after the folder opened");
        File.WriteAllText(notes, sdk);
        Ui.WaitFor(() => Found(window, notes), "a C# file that gained the AppHost SDK's line");
        File.Delete(loose);
        Ui.WaitFor(() => !Found(window, loose), "a deleted single-file AppHost's configuration to go");
        Assert.True(Found(window, came) && Found(window, notes), "The single-file AppHosts still there lost their configurations as another went");
        Assert.DoesNotContain(window.Configurations, c => c.Project.Contains($"{Path.DirectorySeparatorChar}.hidden{Path.DirectorySeparatorChar}", StringComparison.Ordinal));

        static bool Found(MainWindow window, string file) => window.Configurations.Any(c => c.Aspire && PathNames.Same(c.Project, file));
    }

    /// <summary>A single-file AppHost brought in with its folder by another program is read only once that folder has stood
    /// still: moved out again before then it is never read, which on Windows would refuse that move, and brought in to stay
    /// it is found once the folder has stood still.</summary>
    private void A_single_file_AppHost_that_came_with_its_folder_is_read_only_once_the_folder_has_stood_still(MainWindow window, string sdk)
    {
        string elsewhere = TestFolders.Create("elsewhere-");
        TestFolders.Write(elsewhere, "Moving/apphost.cs", sdk);
        string inside = Path.Combine(project.Folder, "Moving");
        string appHost = PathNames.Canonical(Path.Combine(inside, "apphost.cs"));
        string relative = Path.Combine("Moving", "apphost.cs");
        try
        {
            using (window.Session.AspireFiles.HoldArrivals())
            {
                Directory.Move(Path.Combine(elsewhere, "Moving"), inside);
                Ui.WaitFor(() => window.FileIndex.Files.Contains(relative), "the folder moved in in Go to File");
                Assert.False(Found(window, appHost), "The single-file AppHost that came was read before its folder stood still");
                Directory.Move(inside, Path.Combine(elsewhere, "Moved"));
                Ui.WaitFor(() => !window.FileIndex.Files.Contains(relative), "the folder moved out gone from Go to File");
            }
            Ui.Settle();
            Assert.False(Found(window, appHost), "A single-file AppHost moved out before its folder stood still was found all the same");

            Directory.Move(Path.Combine(elsewhere, "Moved"), inside);
            Ui.WaitFor(() => Found(window, appHost), "the single-file AppHost brought in to stay, once its folder stood still");
        }
        finally
        {
            TestFolders.Delete(elsewhere);
        }

        static bool Found(MainWindow window, string file) => window.Configurations.Any(c => c.Aspire && PathNames.Same(c.Project, file));
    }

    /// <summary>An AppHost serving HTTPS with no trusted development certificate (<see cref="DevCerts"/>' stand-in) asks once
    /// before it starts: Stop closes the question and starts nothing; Run over HTTP serves HTTP, unsecured transport allowed,
    /// the status bar saying why; Create and Trust has dev-certs trust it and the AppHost serve HTTPS, or a failed trust says
    /// all dev-certs said; on Linux a certificate dev-certs trusted for OpenSSL in its folder is found trusted with the folder
    /// named in SSL_CERT_DIR, which the AppHost is told too.</summary>
    private void An_AppHost_that_serves_HTTPS_with_no_trusted_certificate_asks_once_before_it_starts_to_run_over_HTTP_or_trust_it(string standIn, MainWindow window, string https)
    {
        Task<Words?> running = window.RunAsync();
        CertificateQuestionDialog asked = Question(window, running);
        Assert.Equal("The HTTPS development certificate is not trusted", asked.Title);
        Assert.True(window.Perform(AppActions.Stop), "Stop could not run");
        Assert.Equal($"{StandInAppHost.Configuration} was stopped as it started", Ui.Await(running, "the start to end once stopped")?.English);
        Ui.WaitFor(() => window.CertificateQuestion is null && !asked.IsVisible, "Stop to close the question");
        Assert.Empty(window.AspireRuntime.Apps);
        Assert.False(File.Exists(project.KeyFile), "The AppHost started though its start was stopped as it asked");

        File.Delete(Path.Combine(standIn, "asked"));
        running = window.RunAsync();
        asked = Question(window, running);
        Ui.Click(asked.HttpButton);
        Ui.Launched(window, running, "the AppHost to start over HTTP");
        Assert.Equal(["http://localhost:7311", "true"], Told());
        Assert.Contains("StandIn.AppHost over HTTP for this run: the development certificate is not trusted", window.Status, StringComparison.Ordinal);
        Assert.Equal("dev-certs https --check --trust\n", DevCerts.Asked(standIn));
        Assert.True(window.Perform(AppActions.Stop), "Stop could not run");
        Ui.WaitFor(() => window.AspireRuntime.Apps.Count == 0 && !window.IsRunning, "Stop to end the AppHost");
        File.Delete(project.KeyFile);

        File.WriteAllText(Path.Combine(standIn, "check"), "6");
        File.Delete(Path.Combine(standIn, "asked"));
        running = window.RunAsync();
        asked = Question(window, running);
        Assert.Equal("No HTTPS development certificate", asked.Title);
        Ui.Click(asked.CreateButton);
        Ui.Launched(window, running, "the AppHost to start over HTTPS");
        string[] told = Told();
        Assert.True(told[0].StartsWith(https + ";", StringComparison.Ordinal) && told[1].Length == 0, $"The AppHost was told {string.Join(" and ", told)}");
        Assert.Equal("dev-certs https --check --trust\ndev-certs https --trust\n", DevCerts.Asked(standIn));
        Assert.DoesNotContain("over HTTP", window.Status, StringComparison.Ordinal);
        Assert.True(window.Perform(AppActions.Stop), "Stop could not run");
        Ui.WaitFor(() => window.AspireRuntime.Apps.Count == 0 && !window.IsRunning, "Stop to end the AppHost");
        File.Delete(project.KeyFile);

        // A trust dev-certs could not finish is said with all it said, which names the step that failed.
        const string Why = "There was an error trusting the HTTPS developer certificate. It will be trusted by some clients but not by others.";
        File.WriteAllText(Path.Combine(standIn, "untrustable"), Why);
        running = window.RunAsync();
        Ui.Click(Question(window, running).CreateButton);
        Ui.Launched(window, running, "the AppHost to start over HTTP as its certificate's trust failed");
        Assert.True(window.Status?.Contains(Why, StringComparison.Ordinal) == true && Told()[1] == "true",
            $"A failed trust was said as \"{window.Status}\", not with what dev-certs said, the AppHost told {string.Join(" and ", Told())}");
        Assert.True(window.Perform(AppActions.Stop), "Stop could not run");
        Ui.WaitFor(() => window.AspireRuntime.Apps.Count == 0 && !window.IsRunning, "Stop to end the AppHost");
        File.Delete(project.KeyFile);

        // Linux's dev-certs trusts it for OpenSSL in a folder counted only where SSL_CERT_DIR names it, as Passenger does.
        if (OperatingSystem.IsLinux())
        {
            string trust = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".aspnet", "dev-certs", "trust");
            File.WriteAllText(Path.Combine(standIn, "openssl"), trust);
            File.Delete(Path.Combine(standIn, "asked"));
            running = window.RunAsync();
            Ui.Launched(window, running, "the AppHost to start over HTTPS with no question, its certificate trusted for OpenSSL");
            Assert.True(File.ReadAllText(project.OpenSslFile).StartsWith(trust + ":", StringComparison.Ordinal),
                $"The AppHost was told SSL_CERT_DIR={File.ReadAllText(project.OpenSslFile)}, which leaves out dev-certs' trust folder or puts it after another");
            Assert.Equal("dev-certs https --check --trust\n", DevCerts.Asked(standIn));
        }

        string[] Told() => File.ReadAllText(project.UrlsFile).Split('\n');
    }

    /// <summary>Debug pressed while Run brings the AppHost up takes Run's place: Run's start ends, saying so, and the
    /// AppHost comes up once, debugged. Run's start is held at its certificate's check, a stand-in that takes its time
    /// (<see cref="DevCerts"/>), which trusts nothing on this machine.</summary>
    private static void Debug_while_Run_brings_the_AppHost_up_takes_its_place(string standIn, MainWindow window)
    {
        File.WriteAllText(Path.Combine(standIn, "check"), "0");
        File.WriteAllText(Path.Combine(standIn, "slow"), string.Empty);
        Task<Words?> running = window.RunAsync();
        Ui.PumpUntil(() => window.Actions.Work.Of(AppActions.RunProgram)?.Stage.Shown.StartsWith("Checking the HTTPS", StringComparison.Ordinal) == true || running.IsCompleted,
            "Run to check the development certificate", TimeSpan.FromMinutes(2));
        Assert.False(running.IsCompleted, $"Run ended before it checked the certificate: {(running.IsCompleted ? running.Result : null)}");
        File.Delete(Path.Combine(standIn, "slow"));
        Task<Words?> debugging = window.DebugAsync();
        Assert.Equal($"{StandInAppHost.Configuration} was stopped as it started", Ui.Await(running, "Run's start to end as Debug takes its place")?.English);
        Ui.Launched(window, debugging, "the AppHost to come up debugged");
        Assert.Equal(RunStart.Debug, Assert.Single(window.AspireRuntime.Apps).Mode);
    }

    /// <summary>Rerun with nothing changed builds and restarts nothing; with the AppHost's own code changed it stops
    /// the AppHost first, then builds it and runs it again, never building over its running files, which Windows locks
    /// while it runs. Neither the builds nor the AppHost start on the window's thread, where a fork of a large process
    /// costs tens of milliseconds.</summary>
    private void Rerun_runs_an_AppHost_whose_own_code_changed_again_once_stopped_and_leaves_one_unchanged_running()
    {
        project.Reset();
        // Each AppHost writes its own key, which its resource connection is read by: none an earlier test's.
        File.Delete(project.KeyFile);
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        project.Serve(backend);
        string folder = PathNames.Canonical(project.Folder);
        List<(string Command, bool OnWindow)> heard = [];
        void Heard(object? sender, ChildStart start)
        {
            if (start.Folder.Length > 0 && PathNames.Within(PathNames.Canonical(start.Folder), folder))
            {
                lock (heard)
                {
                    heard.Add((start.Command, Avalonia.Threading.Dispatcher.UIThread.CheckAccess()));
                }
            }
        }
        ChildProcesses.Started += Heard;
        MainWindow window = Ui.OpenFolder(project.Folder, languageServer: false, autosaves: false);
        try
        {
            Ui.WaitFor(() => window.Configurations.Any(configuration => configuration.Name == StandInAppHost.Configuration), "the stand-in AppHost's Aspire configuration");
            Assert.True(window.SelectConfiguration(StandInAppHost.Configuration));
            Ui.Launched(window, window.RunAsync(), "the stand-in AppHost to come up");
            int first = Assert.Single(window.AspireRuntime.Apps).ProcessId!.Value;
            Ui.Run(window, AppActions.Rerun);
            Assert.Contains("nothing restarted", window.Status, StringComparison.Ordinal);
            Assert.Equal(first, Assert.Single(window.AspireRuntime.Apps).ProcessId);

            File.Delete(project.KeyFile);
            File.WriteAllText(project.Program, File.ReadAllText(project.Program).Replace("Console.WriteLine(\"The stand-in AppHost is up\");",
                "Console.CancelKeyPress += (_, asked) => { asked.Cancel = true; Console.WriteLine(\"The stand-in AppHost stays up\"); };\nConsole.WriteLine(\"The stand-in AppHost is up again\");", StringComparison.Ordinal));
            Ui.Run(window, AppActions.Rerun);
            Ui.WaitFor(() => window.AspireRuntime.Apps is [{ ProcessId: int again } app] && again != first && Said(app).Contains("The stand-in AppHost is up again", StringComparison.Ordinal),
                () => $"Rerun to run the changed AppHost again, the first as process {first}{Seen(window)}", TimeSpan.FromMinutes(3));
            Assert.False(Processes.IsRunning(first), "The AppHost that ran before Rerun still runs");
            lock (heard)
            {
                Assert.True(heard.Count >= 3, $"Only {heard.Count} programs were heard starting in the AppHost's folder: its two builds and runs were not");
                string[] onWindow = [.. heard.Where(start => start.OnWindow).Select(start => start.Command)];
                Assert.True(onWindow.Length == 0, $"{onWindow.Length} of the {heard.Count} programs started in the AppHost's folder started on the window's thread: {string.Join("; ", onWindow.Distinct())}");
            }

            // Now one that passes over being asked to end: Run asked for again ends it at once and starts it once.
            Passenger.App.Aspire.AspireAppRun deaf = Assert.Single(window.AspireRuntime.Apps);
            int second = deaf.ProcessId!.Value;
            File.Delete(project.KeyFile);
            Assert.Null(window.RunAsChosen(AppActions.RunProgram));
            Ui.PumpUntil(() => Said(deaf).Contains("The stand-in AppHost stays up", StringComparison.Ordinal), "Run to ask the AppHost that runs to end", TimeSpan.FromMinutes(1));
            Assert.Contains(LaunchWords.ShuttingDownToRestart(ActionTitles.RunProgram).Shown, Said(deaf), StringComparison.Ordinal);
            Words? refused = window.RunAsChosen(AppActions.RunProgram);
            Assert.True(refused is null, $"Run asked for again while the AppHost shut down was refused: {refused?.English}");
            Ui.WaitFor(() => window.AspireRuntime.Apps is [{ ProcessId: int again } app] && again != second && Said(app).Contains("The stand-in AppHost is up again", StringComparison.Ordinal),
                () => $"Run to run the AppHost again, the last as process {second}{Seen(window)}", TimeSpan.FromMinutes(3));
            Assert.Equal(StopWay.Ended, deaf.Runner.Stopped);

            // Debug asked for while a Run waits for the AppHost that runs takes its place.
            deaf = Assert.Single(window.AspireRuntime.Apps);
            File.Delete(project.KeyFile);
            Assert.Null(window.RunAsChosen(AppActions.RunProgram));
            Ui.PumpUntil(() => Said(deaf).Contains("The stand-in AppHost stays up", StringComparison.Ordinal), "Run to ask the AppHost that runs to end", TimeSpan.FromMinutes(1));
            Assert.Null(window.RunAsChosen(AppActions.Debug));
            Ui.WaitFor(() => window.AspireRuntime.Apps is [{ Mode: RunStart.Debug } app] && app != deaf && Said(app).Contains("The stand-in AppHost is up again", StringComparison.Ordinal),
                () => $"Debug to run the AppHost in Run's place{Seen(window)}", TimeSpan.FromMinutes(3));
            Assert.Equal(StopWay.Ended, deaf.Runner.Stopped);
        }
        finally
        {
            ChildProcesses.Started -= Heard;
            window.Close();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }

        static string Said(Passenger.App.Aspire.AspireAppRun app)
        {
            app.Console.Flush();
            return app.Console.Document.Snapshot.ToString();
        }

        // What a Rerun that never ran the change left, as the wait gives up.
        string Seen(MainWindow window)
        {
            string apps = string.Join(string.Empty, window.AspireRuntime.Apps.Select(app =>
                $"\nAn AppHost as process {app.ProcessId?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none"}, "
                + $"{(app.Runner.IsRunning ? "running" : "not running")}{(app.IsStopped ? ", stopping" : string.Empty)}, its console ending:\n{Tail(Said(app), 10)}"));
            string programs;
            lock (heard)
            {
                programs = string.Join(string.Empty, heard.Select(start => $"\n  {start.Command}"));
            }
            return $"\nThe status bar says: {window.Status}{(apps.Length == 0 ? "\nNo AppHost is listed" : apps)}"
                + $"\nThe Build window ends:\n{Tail(window.BottomPanel.Build.Document.Snapshot.ToString(), 15)}"
                + $"\nThe programs heard starting in the AppHost's folder:{(programs.Length == 0 ? " none" : programs)}";
        }

        static string Tail(string text, int lines) => string.Join('\n', text.Split('\n', StringSplitOptions.RemoveEmptyEntries).TakeLast(lines));
    }

    /// <summary>Release chosen, Run builds the AppHost as Release and runs the program its Release build made, whose console
    /// in the Aspire window names the file of a frame the AppHost writes from the open folder, as every program's console
    /// does, a link a click opens (#2653).</summary>
    private void Run_under_release_runs_the_AppHosts_release_build_whose_console_names_its_files_from_the_open_folder()
    {
        project.Reset();
        File.Delete(project.KeyFile);
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        project.Serve(backend);
        string release = Path.Combine(PathNames.Canonical(project.Folder), StandInAppHost.Name, "bin", "Release", TestProjects.Framework) + Path.DirectorySeparatorChar;
        MainWindow window = Ui.OpenFolder(project.Folder, languageServer: false, autosaves: false);
        try
        {
            Ui.WaitFor(() => BuildConfigurationTests.Offered(window) == "Debug, Release",
                () => $"Debug and Release offered, where the widget offers {BuildConfigurationTests.Offered(window)}");
            BuildConfigurationTests.Choose(window, "Release");
            Ui.WaitFor(() => window.Configurations.Any(configuration => configuration.Name == StandInAppHost.Configuration), "the stand-in AppHost's Aspire configuration");
            Assert.True(window.SelectConfiguration(StandInAppHost.Configuration));
            Ui.Launched(window, window.RunAsync(), "the stand-in AppHost to come up under Release");
            AspireAppRun app = Assert.Single(window.AspireRuntime.Apps);
            Ui.WaitFor(() => Said(app).Contains("The stand-in AppHost is up", StringComparison.Ordinal), () => $"the AppHost to say it is up:\n{Said(app)}");
            Assert.True(Said(app).Contains($"Built into {release}", StringComparison.Ordinal),
                $"Run under Release did not run the AppHost its Release build made, in {release}:\n{Said(app)}");

            string program = Path.Combine(PathNames.Canonical(project.Folder), StandInAppHost.Name, "Program.cs");
            string frame = Said(app).Split('\n').First(l => l.Contains(":line ", StringComparison.Ordinal));
            Assert.True(frame.Contains($" in {Path.Combine(StandInAppHost.Name, "Program.cs")}:line ", StringComparison.Ordinal)
                && !frame.Contains(PathNames.Canonical(project.Folder), StringComparison.Ordinal),
                $"The AppHost's console names the file of its frame otherwise than from the open folder: {frame}");
            Assert.True(Ui.LinksIn(app.Console.Links, frame) is [{ Target: FileLink { Path: var framed } }] && PathNames.Same(framed, program),
                $"The AppHost's frame is not a link to {program} in its console: {frame}");
            Assert.Null(window.Actions.Run(AppActions.AspireAppHostConsole)?.Shown);
            Ui.Settle();
            Ui.ClickLink(app.Console, frame);
            Assert.True(window.EditorArea.Active?.Path is { } opened && PathNames.Same(opened, program),
                $"A click on the AppHost's frame in its console opened {window.EditorArea.Active?.Path ?? "nothing"}, not {program}");
        }
        finally
        {
            window.Close();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }

        static string Said(AspireAppRun app)
        {
            app.Console.Flush();
            return app.Console.Document.Snapshot.ToString();
        }
    }

    /// <summary>The question a start asked of its certificate, held to the dialogs' rules.</summary>
    internal static CertificateQuestionDialog Question(MainWindow window, Task<Words?> running)
    {
        Ui.PumpUntil(() => window.CertificateQuestion is not null || running.IsCompleted, "the start to ask about the certificate", TimeSpan.FromMinutes(2));
        Assert.True(window.CertificateQuestion is not null, $"The start asked nothing of its certificate: {(running.IsCompleted ? running.Result : null)}");
        return DialogButtonsTests.Check(window.CertificateQuestion!);
    }

    private void The_console_drops_overlapping_lines_follows_a_new_generation_links_its_lines_and_ends_its_streams_when_hidden(AspireInteractionHost backend, MainWindow window)
    {
        List<string> started = [];
        EventHandler<ChildStart> observe = (_, child) =>
        {
            lock (started)
            {
                started.Add(child.Command);
            }
        };
        try
        {
            FindAction(window, "Show Aspire Log");
            Ui.WaitFor(() => backend.Consoles.Length == 1, "the console's subscription");
            AspireInteractionHost.ConsoleSubscription old = Assert.Single(backend.Consoles);
            Assert.Equal("apiservice", old.ResourceName);
            old.Push(Line(1), Line(2));
            old.Push(Line(2), Line(3));
            Ui.WaitFor(() => Console(window).Contains("line 3", StringComparison.Ordinal), "both overlapping batches");
            Assert.Equal(1, Console(window).Split('\n').Count(line => line.Trim() == "[apiservice] line 2"));
            Assert.False(old.Closed.Task.IsCompleted);
            backend.PushResource(new Resource { Name = "apiservice", DisplayName = "apiservice", Uid = "second", ResourceType = "Project", State = "Running" });
            Ui.WaitFor(() => old.Closed.Task.IsCompleted && backend.Consoles.Length == 2, "the old console subscription to be ended and replaced");
            AspireInteractionHost.ConsoleSubscription next = backend.Consoles[1];
            next.Push(new ConsoleLogLine { Text = "new generation", LineNumber = 1 });
            old.Push(new ConsoleLogLine { Text = "stale generation", LineNumber = 4 });
            Ui.WaitFor(() => Console(window).Contains("new generation", StringComparison.Ordinal), "the new generation's output");
            Assert.DoesNotContain("stale generation", Console(window), StringComparison.Ordinal);
            Assert.True(Console(window).IndexOf("[apiservice] line 3", StringComparison.Ordinal) is >= 0 and int before
                && before < Console(window).IndexOf("[apiservice] new generation", StringComparison.Ordinal),
                $"The new generation's lines did not follow those shown before its restart: {Console(window)}");
            next.Push(
                new ConsoleLogLine { Text = $"{project.Program}(3,4): error ASPIRETEST: request source", LineNumber = 2 },
                new ConsoleLogLine { Text = "See https://example.com/aspire/help.", LineNumber = 3 });
            Ui.WaitFor(() => Console(window).Contains("https://example.com/aspire/help", StringComparison.Ordinal), "the console's source and web links");
            ClickConsoleLink(window, "example.com");
            Assert.Equal("https://example.com/aspire/help", Assert.Single(window.Browsed).AbsoluteUri);
            // Named from the open folder where the console names it so, its file's path ends so either way.
            ClickConsoleLink(window, $"{Path.Combine(StandInAppHost.Name, "Program.cs")}(3,4)");
            Ui.WaitFor(() => window.EditorArea.Active is { } active && PathNames.Same(PathNames.Canonical(project.Program), active.Path)
                && window.EditorArea.CodeEditor.CaretPosition == new TextPosition(2, 3), "the console's source link to open its file at its line and column");
            Assert.Single(window.Browsed);

            FindAction(window, "Show Aspire Log");
            ChildProcesses.Started += observe;
            Ui.Click(window.AspireWindow.Console.Editor);
            Ui.Run(window, AppActions.HideToolWindow);
            Ui.WaitFor(() => next.Closed.Task.IsCompleted, "hiding the Aspire window to end its console's subscription");
            Ui.Settle();
            lock (started)
            {
                Assert.DoesNotContain(started, command => command.Contains("aspire", StringComparison.OrdinalIgnoreCase)
                    && (command.Contains("resource", StringComparison.OrdinalIgnoreCase) || command.Contains("telemetry", StringComparison.OrdinalIgnoreCase)));
            }
            Assert.True(window.IsRunning, "Hiding the Aspire window stopped the AppHost");
            Assert.Empty(backend.Errors);
        }
        finally
        {
            ChildProcesses.Started -= observe;
        }

        static ConsoleLogLine Line(int number) => new() { Text = $"line {number}", LineNumber = number };
    }

    /// <summary>Following an app's logs costs each log what it adds: a log landing while a thousand are kept allocates
    /// on the UI thread about what one does while ten are, and the oldest leaves the list as the dashboard's bound is
    /// passed.</summary>
    private static void A_log_landing_costs_the_UI_thread_what_it_adds_however_many_are_kept(AspireInteractionHost backend, AspireDashboardHost dashboard, MainWindow window)
    {
        int sent = 0;
        FindAction(window, "Show Aspire Resources");
        Ui.Click(Tab(window, "Telemetry"));
        Ui.WaitFor(() => dashboard.Following("logs") == 1, "the Telemetry tab to follow the dashboard's logs");
        long few = Costs(10);
        long many = Costs(AspireClient.LogLimit);
        // With a thousand kept, a row comes into view as the oldest leaves the top (about 45 KB); with ten, none.
        Assert.True(many < few + 128 * 1024,
            $"A log landing with {AspireClient.LogLimit} kept allocated {many / 1024} KB on the UI thread, with 10 kept {few / 1024} KB: the list is read again whole at each landing");
        IReadOnlyList<AspireStructuredLog> listed = window.AspireWindow.Telemetry.Logs;
        Assert.Equal(AspireClient.LogLimit, listed.Count);
        Assert.Equal($"log {sent - AspireClient.LogLimit + 1}", listed[0].Message);
        Assert.Equal($"log {sent}", listed[^1].Message);
        Assert.Empty(backend.Errors);

        // The least one log landing allocated on the UI thread, with as many kept as given (the first fill one envelope).
        long Costs(int kept)
        {
            sent = SendLogs(dashboard, sent, kept - sent);
            Ui.WaitFor(() => LogLanded(window, sent), $"the first {sent} logs to land");
            Ui.Settle();
            long least = long.MaxValue;
            for (int round = 0; round < 5; round++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                sent = SendLogs(dashboard, sent, 1);
                Ui.WaitFor(() => LogLanded(window, sent), $"log {sent} to land");
                Ui.Settle();
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            return least;
        }
    }

    /// <summary>A log's and a span's details read as tables of their fields, never their JSON in a console: a log's own
    /// fields by their names, the attributes its program wrote, its code's place a link to the file and its exception's
    /// frames links that open it; a span's name, attributes and events alike.</summary>
    private void A_logs_and_a_spans_details_read_as_tables_of_their_fields_their_code_and_frames_linked()
    {
        project.Reset();
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        backend.PushResource(new Resource { Name = "apiservice", DisplayName = "apiservice", Uid = "api", ResourceType = "Project", State = "Running" });
        AspireDashboardHost dashboard = Ui.Await(AspireDashboardHost.StartAsync(), "the stand-in dashboard");
        dashboard.Streams = true;
        MainWindow window = OpenRunning(backend, dashboard.Endpoint);
        try
        {
            string code = JsonSerializer.Serialize(PathNames.Canonical(project.Program));
            const string Service = "{\"resource\":{\"attributes\":[{\"key\":\"service.name\",\"value\":{\"stringValue\":\"apiservice\"}}]},";
            const string Ids = "\"traceId\":\"0af7651916cd43dd8448eb211c80319c\",\"spanId\":\"b7ad6b7169203331\"";
            FindAction(window, "Show Aspire Resources");
            Ui.Click(Tab(window, "Telemetry"));
            Ui.WaitFor(() => dashboard.Following("logs") == 1, "the Telemetry tab to follow the dashboard's logs");
            dashboard.Send("logs", "{\"resourceLogs\":[" + Service + "\"scopeLogs\":[{\"logRecords\":[{\"timeUnixNano\":\"1760000000000000000\",\"severityText\":\"Error\","
                + "\"body\":{\"stringValue\":\"order failed\"}," + Ids + ",\"attributes\":[{\"key\":\"shop.order\",\"value\":{\"intValue\":\"42\"}},"
                + $"{{\"key\":\"code.file.path\",\"value\":{{\"stringValue\":{code}}}}},{{\"key\":\"code.line.number\",\"value\":{{\"intValue\":\"3\"}}}},"
                + $"{{\"key\":\"exception.stacktrace\",\"value\":{{\"stringValue\":{JsonSerializer.Serialize($"System.InvalidOperationException: out of stock\n   at Shop.Orders.Take() in {PathNames.Canonical(project.Program)}:line 3")}}}}}]}}]}}]}}]}}");
            TelemetryView telemetry = window.AspireWindow.Telemetry;
            Ui.WaitFor(() => telemetry.Logs.Any(log => log.Message == "order failed"), "the log to land in the Telemetry tab");
            telemetry.StructuredLogs.SelectedItem = telemetry.ItemOf(telemetry.Logs.Single(log => log.Message == "order failed"));
            Ui.Settle();
            // The filter finds each word typed on its own, and F4 on the row goes to the line its record names.
            telemetry.LogFilter.Text = "FAILED apiservice";
            Ui.Settle();
            Assert.Single(telemetry.Logs);
            telemetry.LogFilter.Text = "failed elsewhere";
            Ui.Settle();
            Assert.True(telemetry.Logs.Count == 0 && telemetry.LogsStatus == SharedWords.NothingMatches.Shown, $"A filter nothing fits lists {telemetry.Logs.Count} logs, saying {telemetry.LogsStatus}");
            telemetry.LogFilter.Text = string.Empty;
            Ui.Settle();
            telemetry.StructuredLogs.SelectedItem = telemetry.ItemOf(telemetry.Logs.Single());
            ListKeys.Hold(telemetry.StructuredLogs);
            Assert.Equal("order failed", ListKeys.Copied(telemetry.StructuredLogs));
            Ui.Press(window, "F4");
            Ui.WaitFor(() => window.EditorArea.ActiveFile?.Path is { } shown && PathNames.Same(shown, project.Program) && window.EditorArea.CodeEditor.CaretPosition.Line == 2,
                () => $"F4 on the log to go to the line its record names ({window.Status})");
            window.ShowToolWindow(ToolWindowIds.Aspire);
            Ui.Settle();
            Assert.Empty(telemetry.LogsPage.GetVisualDescendants().OfType<OutputView>());
            Assert.Contains(TelemetryWords.MessageField.Shown, Shown(telemetry.LogDetails));
            Assert.Contains("order failed", Shown(telemetry.LogDetails));
            Assert.Contains("shop.order", Shown(telemetry.LogDetails));
            Assert.Contains(TelemetryWords.ExceptionTitle.Shown, Shown(telemetry.LogDetails));
            Ui.WaitFor(() => telemetry.LogDetails.GetVisualDescendants().OfType<Button>().Any(link => link.Name == "telemetryCode" && link.IsEffectivelyVisible),
                "the log's code place a link once the console finds its file");
            // The file named from the open folder, as the frames name it, the link's words whole.
            string named = Path.Combine(StandInAppHost.Name, "Program.cs");
            Button place = telemetry.LogDetails.GetVisualDescendants().OfType<Button>().Single(link => link.Name == "telemetryCode");
            Assert.Equal($"{named}:3", place.GetVisualDescendants().OfType<TextBlock>().Single().Text);
            Assert.False(TrimmedTip.IsCutShort(place.GetVisualDescendants().OfType<TextBlock>().Single()), "The log's code place is cut short where every value wraps");
            StackLines frames = telemetry.LogDetails.GetVisualDescendants().OfType<StackLines>().Single();
            Ui.WaitFor(() => frames.FrameLinks.Count == 1, () => $"the exception's frame a link to its file ({frames.Text})");
            Assert.StartsWith(named, frames.FrameLinks[0].GetVisualDescendants().OfType<TextBlock>().Single().Text, StringComparison.Ordinal);
            Ui.Click(frames.FrameLinks[0]);
            Ui.WaitFor(() => window.EditorArea.ActiveFile?.Path is { } open && PathNames.Same(open, project.Program), "the frame's file opened from its link");

            telemetry.ShowPage(TelemetryPage.Traces);
            Ui.WaitFor(() => dashboard.Following("spans") == 1, "the Telemetry tab to follow the dashboard's spans");
            dashboard.Send("spans", "{\"resourceSpans\":[" + Service + "\"scopeSpans\":[{\"spans\":[{" + Ids + ",\"name\":\"GET /orders\",\"startTimeUnixNano\":\"1760000000000000000\","
                + "\"endTimeUnixNano\":\"1760000000250000000\",\"status\":{\"code\":1},\"attributes\":[{\"key\":\"http.route\",\"value\":{\"stringValue\":\"/orders\"}}],"
                + "\"events\":[{\"timeUnixNano\":\"1760000000100000000\",\"name\":\"order.checked\",\"attributes\":[{\"key\":\"stock\",\"value\":{\"intValue\":\"3\"}}]},"
                + "{\"timeUnixNano\":\"1760000000200000000\",\"name\":\"exception\",\"attributes\":[{\"key\":\"exception.type\",\"value\":{\"stringValue\":\"System.InvalidOperationException\"}},"
                + $"{{\"key\":\"exception.stacktrace\",\"value\":{{\"stringValue\":{JsonSerializer.Serialize($"System.InvalidOperationException: no stock\n   at Shop.Orders.Count() in {PathNames.Canonical(project.Program)}:line 3")}}}}}]}}]}}]}}]}}]}}");
            Ui.WaitFor(() => telemetry.Traces.Count == 1, "the trace to land in the Telemetry tab");
            telemetry.TraceList.SelectedItem = telemetry.ItemOf(telemetry.Traces[0]);
            Ui.WaitFor(() => telemetry.SelectedSpan is not null, "the trace's span chosen");
            Ui.Settle();
            string span = Shown(telemetry.SpanDetails);
            Assert.Contains("GET /orders", span);
            Assert.Contains("http.route", span);
            Assert.Contains(TelemetryWords.EventsTitle.Shown, span);
            Assert.Contains("order.checked", span);
            // A span's exception, recorded as its "exception" event, is the Exception block, its frame a link.
            Assert.Contains(TelemetryWords.ExceptionTitle.Shown, span);
            StackLines thrown = telemetry.SpanDetails.GetVisualDescendants().OfType<StackLines>().Single();
            Ui.WaitFor(() => thrown.FrameLinks.Count == 1, () => $"the span's exception's frame a link to its file ({thrown.Text})");

            // A trace past what is kept of one, its root sent last as an app does, keeps the root and its first spans and says what it lacks (#4164).
            dashboard.Send("spans", "{\"resourceSpans\":[" + Service + "\"scopeSpans\":[{\"spans\":[" + StandInAppHost.LargeTrace(1, AspireClient.SpanLimit + 1, root: true) + "]}]}]}");
            KeepsItsStart(left: AspireClient.SpanLimit + 2 - AspireClient.TraceSpanLimit);
            // Another request's trace comes beside it, the large one as it was; then more of the large one, its later spans only counted.
            dashboard.Send("spans", "{\"resourceSpans\":[" + Service + "\"scopeSpans\":[{\"spans\":[{\"traceId\":\"2cf7651916cd43dd8448eb211c80319e\",\"spanId\":\"00000000000a0001\","
                + "\"name\":\"GET /health\",\"startTimeUnixNano\":\"1760000005000000000\",\"endTimeUnixNano\":\"1760000005100000000\"}]}]}]}");
            Ui.WaitFor(() => telemetry.Traces.Any(t => t.Data.GetProperty("title").GetString() == "GET /health"), "the small trace to land");
            KeepsItsStart(left: AspireClient.SpanLimit + 2 - AspireClient.TraceSpanLimit);
            dashboard.Send("spans", "{\"resourceSpans\":[" + Service + "\"scopeSpans\":[{\"spans\":[" + StandInAppHost.LargeTrace(AspireClient.SpanLimit + 2, 10, root: false) + "]}]}]}");
            KeepsItsStart(left: AspireClient.SpanLimit + 12 - AspireClient.TraceSpanLimit);
            Assert.Contains(telemetry.Traces, t => t.Data.GetProperty("title").GetString() == "GET /health");
            Assert.Empty(backend.Errors);
        }
        finally
        {
            window.Close();
            Ui.Await(Complete(dashboard.DisposeAsync().AsTask()), "the stand-in dashboard to stop");
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }

        static string Shown(Control details) => string.Join('\n', details.GetVisualDescendants().OfType<TextBlock>().Select(words => words.Text).OfType<string>());

        void KeepsItsStart(int left)
        {
            TelemetryView telemetry = window.AspireWindow.Telemetry;
            Ui.WaitFor(() => telemetry.Traces.Any(t => t.TraceId == StandInAppHost.LargeTraceId && t.LeftOut == left),
                () => $"the large trace to say {left} of its spans are left out ({string.Join("; ", telemetry.Traces.Select(t => $"{t.Spans.Count} of {t} and {t.LeftOut} left out"))})", TimeSpan.FromMinutes(1));
            AspireTrace large = telemetry.Traces.Single(t => t.TraceId == StandInAppHost.LargeTraceId);
            Assert.True(large.Spans.Count == AspireClient.TraceSpanLimit && large.Spans[0].Name == "GET /report" && large.Spans[1].Name == "SELECT 1" && large.Data.GetProperty("title").GetString() == "GET /report",
                $"A large trace, {left} of its spans left out, is listed with {large.Spans.Count}, from {large.Spans[0].Name}, as {large.Data}");
            Ui.Settle();
            Assert.Contains(TelemetryWords.TraceRowCut(trace: Passenger.Core.Words.Verbatim(string.Empty), count: left).Shown.Trim(), Shown(telemetry.TraceList), StringComparison.Ordinal);
        }
    }

    /// <summary>The apiservice's logs after the first <paramref name="sent"/>, as many as <paramref name="count"/>, sent by
    /// the stand-in dashboard in one envelope, each saying its number: how many it has sent now.</summary>
    private static int SendLogs(AspireDashboardHost dashboard, int sent, int count)
    {
        dashboard.Send("logs", "{\"resourceLogs\":[{\"resource\":{\"attributes\":[{\"key\":\"service.name\",\"value\":{\"stringValue\":\"apiservice\"}}]},"
            + "\"scopeLogs\":[{\"logRecords\":["
            + string.Join(",", Enumerable.Range(sent + 1, count).Select(number =>
                $"{{\"timeUnixNano\":\"1760000000000000000\",\"severityText\":\"Information\",\"body\":{{\"stringValue\":\"log {number}\"}}}}"))
            + "]}]}]}");
        return sent + count;
    }

    /// <summary>Whether the Telemetry tab lists the log of this number last.</summary>
    private static bool LogLanded(MainWindow window, int last) => window.AspireWindow.StructuredLogs.ItemCount > 0
        && window.AspireWindow.StructuredLogs.Items[window.AspireWindow.StructuredLogs.ItemCount - 1] is Passenger.App.ToolWindows.RunItem<AspireStructuredLog> item
        && item.Data.Message == $"log {last}";

    /// <summary>One resource's restart costs what it changed: with three resources' consoles merged and shown, a new
    /// generation of one ends its own stream alone and reads its lines again after those shown; the others' streams go
    /// on as they were, never asked for again, and every line already shown stays.</summary>
    private void A_resources_restart_reads_only_its_own_console_again()
    {
        project.Reset();
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        foreach (string name in (string[])["apiservice", "worker", "cache"])
        {
            backend.PushResource(new Resource { Name = name, DisplayName = name, Uid = name, ResourceType = "Project", State = "Running" });
        }
        MainWindow window = OpenRunning(backend);
        try
        {
            FindAction(window, "Show Aspire Log");
            Ui.WaitFor(() => backend.Consoles.Length == 3, "the three resources' console subscriptions");
            AspireInteractionHost.ConsoleSubscription api = Of("apiservice"), worker = Of("worker"), cache = Of("cache");
            api.Push(new ConsoleLogLine { Text = "api began", LineNumber = 1 });
            worker.Push(new ConsoleLogLine { Text = "worker began", LineNumber = 1 });
            cache.Push(new ConsoleLogLine { Text = "cache began", LineNumber = 1 });
            string[] began = ["[apiservice] api began", "[worker] worker began", "[cache] cache began"];
            Ui.WaitFor(() => began.All(line => Console(window).Contains(line, StringComparison.Ordinal)), "the three resources' lines merged");

            backend.PushResource(new Resource { Name = "apiservice", DisplayName = "apiservice", Uid = "apiservice again", ResourceType = "Project", State = "Running" });
            Ui.WaitFor(() => api.Closed.Task.IsCompleted && backend.Consoles.Count(console => console.ResourceName == "apiservice") == 2,
                "the restarted resource's console to be read again");
            Of("apiservice").Push(new ConsoleLogLine { Text = "api began again", LineNumber = 1 });
            worker.Push(new ConsoleLogLine { Text = "worker goes on", LineNumber = 2 });
            Ui.WaitFor(() => Console(window).Contains("[apiservice] api began again", StringComparison.Ordinal)
                && Console(window).Contains("[worker] worker goes on", StringComparison.Ordinal), "the restarted resource's lines and the others' going on");
            Assert.False(worker.Closed.Task.IsCompleted || cache.Closed.Task.IsCompleted, "One resource's restart ended the others' console streams");
            Assert.Equal(1, backend.Consoles.Count(console => console.ResourceName == "worker"));
            Assert.Equal(1, backend.Consoles.Count(console => console.ResourceName == "cache"));
            string shown = Console(window);
            Assert.All(began, line => Assert.Contains(line, shown, StringComparison.Ordinal));
            Assert.True(shown.IndexOf("[apiservice] api began", StringComparison.Ordinal) < shown.IndexOf("[apiservice] api began again", StringComparison.Ordinal),
                $"The restarted resource's lines did not follow those shown before: {shown}");
            Assert.Empty(backend.Errors);
        }
        finally
        {
            window.Close();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }

        AspireInteractionHost.ConsoleSubscription Of(string name) => backend.Consoles.Last(console => console.ResourceName == name);
    }

    /// <summary>The API's health in the language in force: its row's tag, its Details' state's tag and its health report's
    /// status, Aspire's own word never.</summary>
    private static void SaysHealthIn(MainWindow window, AspireDetailsPane details, string language)
    {
        Ui.Settle();
        string healthy = ToolWindowWords.HealthHealthy.Shown;
        string report = AspireWords.ReportSaid(ToolWindowWords.HealthHealthy, Passenger.Core.Words.Verbatim("It answers")).Shown;
        string[] row = [.. Row(window, "apiservice").GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty)];
        string[] said = [.. details.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? string.Empty)];
        Assert.True(healthy != "Healthy" && row.Contains(healthy) && said.Contains(healthy) && said.Contains(report) && !row.Concat(said).Any(w => w is "Healthy" or "healthy"),
            $"The API's health in {language} is not {healthy} on its row ({string.Join(" | ", row)}) and in its Details ({string.Join(" | ", said)})");
    }

    /// <summary>The Aspire window over the AppHost's resources, driven by clicks: a resource's row has its state's dot, its
    /// health's tag and its address as a link to the browser; its Details are framed tables, a secret's value masked (by its
    /// name, a connection string's password, an argument after its flag or marked sensitive, the others shown); its toolbar's
    /// icon buttons each run an action, showing its work; its commands are a menu; its console merges every resource's lines,
    /// a toggle each ending that resource's stream, with Find; and at the window's least width nothing overflows its room.</summary>
    private static void The_window_shows_a_resources_row_details_commands_and_merged_console_as_Containers_shows_a_services(AspireInteractionHost backend, MainWindow window, Resource service)
    {
        FindAction(window, "Show Aspire Resources");
        Ui.WaitFor(() => window.Aspire.Rows.Count == 2, "both resources' rows");
        Control api = Row(window, "apiservice");
        Assert.Contains(api.GetVisualDescendants().OfType<TextBlock>(), text => text.IsEffectivelyVisible && text.Text == "Healthy");
        Assert.True(api.GetSelfAndVisualDescendants().OfType<RunRowView>().Single().StateMark.IsEffectivelyVisible, "The resource's row has no state mark");
        Button address = api.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "aspireUrl");
        Assert.Equal("localhost:5310", Ui.WordsOf(address));
        Ui.Click(address);
        Assert.Equal("http://localhost:5310/", Assert.Single(window.Browsed).AbsoluteUri);

        Ui.Click(Words(api, "apiservice"));
        Ui.Click(Tab(window, "Details"));
        AspireDetailsPane details = window.AspireWindow.Details;
        Ui.WaitFor(() => details.Resource?.Name == "apiservice", "the API's details");
        string[] shown = [.. details.GetVisualDescendants().OfType<SelectableTextBlock>().Select(text => text.Text ?? string.Empty)];
        Assert.Contains("hello-shown", shown);
        // A type in the AppHost's words for people where it gives them (the cache's), else by its type's name (the API's).
        Assert.Contains("Project", shown);
        Assert.Contains(Row(window, "cache").GetVisualDescendants().OfType<TextBlock>(), text => text.IsEffectivelyVisible && text.Text == "Redis Insight");
        Assert.Contains(Passenger.App.Containers.ContainerSecrets.Masked, shown);
        Assert.DoesNotContain(shown, text => text.Contains("never-shown", StringComparison.Ordinal));
        Assert.Contains(shown, text => text.StartsWith("postgres://app:", StringComparison.Ordinal) && text.EndsWith("@db/shop", StringComparison.Ordinal));
        string masked = Passenger.App.Containers.ContainerSecrets.Masked;
        Assert.Contains($"--api-key, {masked}, --port, 5310, {masked}", shown);
        Assert.Contains(shown, text => text.Contains("It answers", StringComparison.Ordinal));
        foreach (string tag in (string[])["de", UiLanguage.PseudoTag])
        {
            UiLanguage.Put(UiLanguage.Of(tag, Passenger.App.Settings.LanguageSetting.Carried)!);
            try
            {
                SaysHealthIn(window, details, tag);
            }
            finally
            {
                UiLanguage.Put(UiLanguage.English);
            }
        }
        Assert.True(details.GetVisualDescendants().OfType<Border>().Count(border => border.Classes.Contains(StyleClasses.Framed)) >= 4,
            "The details are not framed tables as Containers' are");
        // Marks sent with lists not marked sensitive themselves still mask the argument they mark.
        backend.PushResource(WithArguments(service, ["--port", "5311", "second-never-shown"], [0, 0, 1], marked: false));
        string[] Shown() => [.. details.GetVisualDescendants().OfType<SelectableTextBlock>().Select(text => text.Text ?? string.Empty)];
        Ui.WaitFor(() => Shown().Any(text => text.Contains("5311", StringComparison.Ordinal)), "the API's details to show its arguments again");
        Assert.Contains($"--port, 5311, {masked}", Shown());
        Assert.DoesNotContain(Shown(), text => text.Contains("never-shown", StringComparison.Ordinal));

        foreach ((string action, Button button) in window.AspireWindow.Tools)
        {
            Assert.True(button.Classes.Contains(StyleClasses.Tool) && button.GetVisualDescendants().OfType<PathIcon>().Any(), $"{action} is not a toolbar's icon button");
            Assert.Equal(action, ActionButtons.GetAction(button));
        }
        Ui.Click(window.AspireWindow.Tools[AppActions.AspireCommand]);
        ContextMenu commands = window.GetVisualDescendants().OfType<ContextMenu>().FirstOrDefault(menu => menu.IsOpen)
            ?? throw new Xunit.Sdk.XunitException("The commands button opened no menu");
        Assert.Equal(["Restart"], commands.Items.OfType<MenuItem>().Select(item => (string)item.Header!));
        commands.Close();
        Ui.Settle();

        Ui.Click(Tab(window, "Log"));
        AspireInteractionHost.ConsoleSubscription[] Open() => [.. backend.Consoles.Where(console => !console.Closed.Task.IsCompleted)];
        Ui.WaitFor(() => Open().Length == 2, "both resources' console subscriptions");
        AspireInteractionHost.ConsoleSubscription apiLines = Open().Single(console => console.ResourceName == "apiservice");
        AspireInteractionHost.ConsoleSubscription cacheLines = Open().Single(console => console.ResourceName == "cache");
        int apiRead = backend.Consoles.Count(console => console.ResourceName == "apiservice");
        apiLines.Push(new ConsoleLogLine { Text = "api says hello", LineNumber = 1 });
        cacheLines.Push(new ConsoleLogLine { Text = "cache warms", LineNumber = 1 });
        Ui.WaitFor(() => Console(window).Contains("[apiservice] api says hello", StringComparison.Ordinal)
            && Console(window).Contains("[cache] cache warms", StringComparison.Ordinal), "both resources' lines merged");
        // One over while the other streams on leaves the line live; both over end it, and the one started again has it live again (#4250).
        bool Says(Words words) => window.AspireWindow.Log.GetVisualDescendants().OfType<TextBlock>().Any(text => text.IsEffectivelyVisible && text.Text == words.Shown);
        cacheLines.Updates.Writer.Complete();
        Ui.WaitFor(() => cacheLines.Closed.Task.IsCompleted, "the cache's stream to end");
        Ui.Settle();
        Assert.True(Says(AspireWords.LiveBounded) && !Says(AspireWords.ConsoleEnded), "One resource's stream over, the console is said to have ended while the other's goes on");
        apiLines.Updates.Writer.Complete();
        Ui.WaitFor(() => Says(AspireWords.ConsoleEnded), "the console said to have ended once every stream is over");
        Resource restarted = backend.ResourceNamed("cache");
        restarted.StartedAt = Google.Protobuf.WellKnownTypes.Timestamp.FromDateTime(DateTime.UtcNow);
        backend.PushResource(restarted);
        Ui.WaitFor(() => Open().Any(console => console.ResourceName == "cache") && Says(AspireWords.LiveBounded), "the console live again with the cache started again");
        Ui.Click(window.AspireWindow.Log.Toggles.Single(toggle => Equals(toggle.Content, "cache")));
        Ui.Click(window.AspireWindow.Log.Toggles.Single(toggle => Equals(toggle.Content, "cache")));
        Ui.WaitFor(() => Open().Length == 2, "both streams read again");
        cacheLines = Open().Single(console => console.ResourceName == "cache");
        apiRead = backend.Consoles.Count(console => console.ResourceName == "apiservice");
        Assert.Equal(["apiservice", "cache"], window.AspireWindow.Log.Toggles.Select(toggle => (string)toggle.Content!));
        Ui.Click(window.AspireWindow.Log.Toggles.Single(toggle => Equals(toggle.Content, "cache")));
        Ui.WaitFor(() => cacheLines.Closed.Task.IsCompleted, "the cache's toggle turned off to end its stream");
        // The API's console is read again from its start; the stand-in sends only what it is pushed.
        Ui.WaitFor(() => backend.Consoles.Count(console => console.ResourceName == "apiservice") == apiRead + 1, "the API's console read again");
        Assert.DoesNotContain(backend.Consoles, console => console.ResourceName == "cache" && !console.Closed.Task.IsCompleted);
        backend.Consoles.Last(console => console.ResourceName == "apiservice").Push(new ConsoleLogLine { Text = "api says hello", LineNumber = 1 });
        Ui.WaitFor(() => Console(window).Contains("[apiservice] api says hello", StringComparison.Ordinal), "the API's lines, read again");
        Assert.DoesNotContain("[cache]", Console(window), StringComparison.Ordinal);
        Ui.Click(window.AspireWindow.Log.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "aspireLogFind"));
        Assert.True(window.AspireWindow.Find.IsEffectivelyVisible, "The console's Find did not open");

        window.Width = MainWindow.SmallestWidth;
        Ui.Settle();
        UiRulesTests.FitsItsRoom(window, window.AspireWindow, "The Aspire window's Log");
        Ui.Click(Tab(window, "Details"));
        Ui.WaitFor(() => details.Resource?.Name == "apiservice" && details.IsEffectivelyVisible, "the API's details again");
        UiRulesTests.FitsItsRoom(window, window.AspireWindow, "The Aspire window's Details");
        TextBlock type = details.GetVisualDescendants().OfType<TextBlock>().First(text => text.Text == "Type" && text.IsEffectivelyVisible);
        Assert.True(type.Bounds.Width + type.Margin.Right <= details.Bounds.Width * 0.45,
            $"The Details' names take {type.Bounds.Width + type.Margin.Right:0} of its {details.Bounds.Width:0} px, leaving their values too little");
        Assert.Empty(backend.Errors);
    }

    /// <summary>A resource with its arguments and the AppHost's marks of which are sensitive (a number an argument), as two
    /// properties, each marked sensitive as a whole or not.</summary>
    private static Resource WithArguments(Resource resource, string[] words, int[] marks, bool marked)
    {
        Resource given = resource.Clone();
        given.Properties.Add(new ResourceProperty
        {
            Name = "resource.appArgs", IsSensitive = marked,
            Value = Google.Protobuf.WellKnownTypes.Value.ForList([.. words.Select(Google.Protobuf.WellKnownTypes.Value.ForString)]),
        });
        given.Properties.Add(new ResourceProperty
        {
            Name = "resource.appArgsSensitivity", IsSensitive = marked,
            Value = Google.Protobuf.WellKnownTypes.Value.ForList([.. marks.Select(mark => Google.Protobuf.WellKnownTypes.Value.ForNumber(mark))]),
        });
        return given;
    }

    /// <summary>An argument the AppHost marks sensitive is a secret wherever its service's command line is shown: DCP asks the
    /// IDE to start the service with it as a positional argument before an AppHost that says its resources' arguments (its
    /// cache's) has said the service's, as it may, and the start waits for them, so the IDE's log of the program's start, its
    /// console's echo and an agent's list of running programs show it as the dots, the arguments before it as they are.</summary>
    private void An_argument_the_AppHost_marks_sensitive_shows_as_dots_in_the_log_the_console_and_the_list_of_programs(AspireInteractionHost backend, MainWindow window)
    {
        const string Secret = "marked-never-shown";
        window.ApplySettings(window.Settings with { LogEveryProgram = true });
        try
        {
            backend.PushResource(WithArguments(new Resource { Name = "cache", DisplayName = "cache", Uid = "cache", ResourceType = "Container", State = "Running" }, [], [], marked: false));
            FindAction(window, "Show Aspire Resources");
            Ui.WaitFor(() => window.Aspire.Rows.Any(row => row.Resource.Name == "cache"), "the cache's row, its arguments said");
            Task<(System.Net.WebSockets.ClientWebSocket Notified, HttpStatusCode Answer)> asked =
                Waiting.Apart(() => project.StartApiAsync("apiservice", arguments: ["--port", "5310", Secret]));
            AspireAppRun app = window.AspireRuntime.Apps.Single();
            Ui.PumpUntil(() => app.Services.Count == 1 || asked.IsCompleted, "DCP's start of the API to reach the IDE");
            AspireResourceRun service = Assert.Single(app.Services);
            Assert.True(service.Console.Document.Snapshot.Length == 0 && service.ProcessId is null,
                $"The API started before its AppHost said which of its arguments are secrets: {service.Console.Document.Snapshot}");
            backend.PushResource(WithArguments(ApiResource(), ["--port", "5310", Secret], [0, 0, 1], marked: true));
            (System.Net.WebSockets.ClientWebSocket notified, HttpStatusCode answer) = Ui.Await(asked, "the IDE's answer to the run session");
            using System.Net.WebSockets.ClientWebSocket subscribed = notified;
            Assert.True((int)answer is >= 200 and < 300, $"The IDE refused the API's start: {answer} ({window.Status})");
            int api = Api(window);
            string masked = $"--port 5310 {Passenger.App.Containers.ContainerSecrets.Masked}";
            string echoed = service.Console.Document.Snapshot.ToString();
            Assert.True(echoed.Contains(masked, StringComparison.Ordinal) && !echoed.Contains(Secret, StringComparison.Ordinal),
                $"The API's console echoes its start, its marked argument shown: {echoed}");
            string Started() => Ui.Shared(IdeErrors.LogPath).Split('\n').FirstOrDefault(line => line.Contains($"Process {api} started", StringComparison.Ordinal)) ?? string.Empty;
            Ui.WaitFor(() => Started().Length > 0, "the IDE's log of the API's start");
            Assert.True(Started().TrimEnd().EndsWith(masked, StringComparison.Ordinal) && !Ui.Shared(IdeErrors.LogPath).Contains(Secret, StringComparison.Ordinal),
                $"The IDE's log shows the API's marked argument: {Started()}");
            object listed = Ui.Await(new Passenger.App.Mcp.PassengerTools(window).GetDebugState(of: "processes"), "an agent's list of running programs");
            Passenger.App.Mcp.ProcessInfo program = Assert.Single(Assert.IsAssignableFrom<IReadOnlyList<Passenger.App.Mcp.ProcessInfo>>(listed), process => process.ProcessId == api);
            Assert.True(program.CommandLine.EndsWith(masked, StringComparison.Ordinal) && !program.CommandLine.Contains(Secret, StringComparison.Ordinal),
                $"An agent's list of running programs shows the API's marked argument: {program.CommandLine}");
        }
        finally
        {
            window.ApplySettings(window.Settings with { LogEveryProgram = false });
        }
    }

    /// <summary>A database an AppHost runs is one of DB Deck's connections while it runs, whatever uses it, found
    /// as it starts with no Refresh: by the name shown, from the connection string the AppHost told and marks sensitive, its
    /// secret marked and never said; taken again as the AppHost tells another string; gone once the resource has ended.</summary>
    private void A_database_an_AppHost_runs_is_a_connection_while_it_runs_its_string_never_shown(AspireInteractionHost backend, MainWindow window)
    {
        const string Secret = "resource-never-shown";
        Resource Database(string state, string database = "shopdb") => new()
        {
            Name = "shopdb-x1", DisplayName = "shopdb", Uid = "shopdb", ResourceType = "PostgresDatabaseResource", State = state,
            Properties =
            {
                new ResourceProperty
                {
                    Name = "resource.connectionString", IsSensitive = true,
                    Value = Google.Protobuf.WellKnownTypes.Value.ForString($"Host=localhost;Port=5999;Database={database};Username=postgres;Password={Secret}"),
                },
            },
        };
        window.ShowToolWindow(ToolWindowIds.Database);
        Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy, () => window.Database.Said.English);
        backend.PushResource(Database("Running"));
        Ui.WaitFor(() => !window.Database.Busy && window.Database.Sources.Any(s => s.Found?.Contains("running resource", StringComparison.Ordinal) == true),
            () => $"the AppHost's database among the connections: {string.Join(", ", window.Database.Sources.Select(s => $"{s.Name} {s.Found}"))} ({window.Database.Said})");
        Passenger.App.Database.DatabaseSource found = Assert.Single(window.Database.Sources, s => s.Found?.Contains("running resource", StringComparison.Ordinal) == true);
        Assert.Equal((Passenger.App.Database.DatabaseKind.Postgres, "shopdb", "shopdb"), (found.Kind, found.Name, found.Database));
        Assert.DoesNotContain(Secret, window.Database.Said.English, StringComparison.Ordinal);
        Assert.Equal(Passenger.App.Containers.ContainerSecrets.Masked, Passenger.App.Containers.ContainerSecrets.InSaid(Secret));
        backend.PushResource(Database("Running", "orders"));
        Ui.WaitFor(() => !window.Database.Busy && window.Database.Sources.Any(s => s.Found?.Contains("running resource", StringComparison.Ordinal) == true && s.Database == "orders"),
            () => $"the connection string the AppHost told again, of another database, taken in place of the first: {string.Join(", ", window.Database.Sources.Select(s => $"{s.Name} {s.Database}"))}");
        backend.PushResource(Database("Finished"));
        Ui.WaitFor(() => !window.Database.Busy && !window.Database.Sources.Any(s => s.Found?.Contains("running resource", StringComparison.Ordinal) == true),
            () => $"the ended resource's database gone from the connections ({window.Database.Said})");
    }

    /// <summary>A service DCP starts with arguments starts at once where its AppHost has not shown it says its resources'
    /// arguments, as one older than Aspire 9.1 never does, never waiting for them.</summary>
    private System.Net.WebSockets.ClientWebSocket A_service_started_with_arguments_by_an_AppHost_that_says_no_resources_arguments_starts_without_waiting_for_them(MainWindow window)
    {
        IdeLog.Flush();
        int logged = Ui.Shared(IdeLog.PathOf(IdeLog.Ide)).Length;
        (System.Net.WebSockets.ClientWebSocket notified, HttpStatusCode answer) = Ui.Await(
            Waiting.Apart(() => project.StartApiAsync("apiservice", arguments: ["--port", "5310"])), "the IDE's answer to the run session");
        try
        {
            Assert.True((int)answer is >= 200 and < 300, $"The IDE refused the API's start: {answer} ({window.Status})");
            Assert.True(Processes.IsRunning(Api(window)), "The API did not start");
            IdeLog.Flush();
            string log = Ui.Shared(IdeLog.PathOf(IdeLog.Ide));
            string since = log[Math.Min(logged, log.Length)..];
            Assert.False(since.Contains("starts with arguments its AppHost had not said", StringComparison.Ordinal),
                $"The API's start waited for arguments its AppHost never says: {since}");
            return notified;
        }
        catch
        {
            notified.Dispose();
            throw;
        }
    }

    /// <summary>A service an Aspire 17 AppHost adds by a path outside the open folder (AddDotnetProject, which no ProjectReference
    /// backs) is lent the folder's trust as a solution's project beside it is, while the window holds it: its start, as DCP asks,
    /// runs it. One the AppHost names in a folder holding the open folder is lent nothing: its start is refused, the status and the
    /// AppHost's console saying why. The window is open on the AppHost's own folder, the stand-in's folder holding it.</summary>
    private void A_service_an_AppHost_adds_by_path_beside_the_open_folder_starts_lent_its_trust_and_one_above_it_is_refused_saying_why()
    {
        project.Reset();
        string beside = PathNames.Canonical(TestFolders.Create("aspire-beside-"));
        string service = PathNames.Canonical(TestFolders.Write(beside, "Beside.Api/Beside.Api.csproj", TestProjects.Console()));
        TestFolders.Write(beside, "Beside.Api/Program.cs", "System.Console.WriteLine(\"The service beside is up\");\nSystem.Threading.Thread.Sleep(System.Threading.Timeout.Infinite);\n");
        ChildResult built = Ui.Await(ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", service, "-nologo", "-v:q"]), limit: TimeSpan.FromMinutes(3).Scaled()),
            "the service beside's build", TimeSpan.FromMinutes(3));
        Assert.True(built.Succeeded, $"The service beside did not build: {built.Output}{built.Error}");
        string serviceFolder = Path.GetDirectoryName(service)!;
        string appHost = PathNames.Canonical(project.PathOf(StandInAppHost.Name));
        string above = PathNames.Canonical(project.Write("Above.Api.csproj", TestProjects.Console()));
        project.Write($"{StandInAppHost.Name}/Services.cs", $$"""
            // The services an Aspire 17 AppHost adds by path, as its builder's calls name them.
            internal static class StandInServices
            {
                internal static void Add(StandInBuilder builder)
                {
                    builder.AddDotnetProject("beside", "{{PathNames.Route(service, appHost)}}");
                    builder.AddDotnetProject("above", "../Above.Api.csproj");
                }
            }

            internal sealed class StandInBuilder
            {
                internal StandInBuilder AddDotnetProject(string name, string path) => this;
            }

            """);
        // Trusted only as the open folder lends it, in a process that trusts every other folder.
        using IDisposable asked = WorkspaceTrust.Ask(serviceFolder);
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        project.Serve(backend);
        MainWindow window = Ui.OpenFolder(appHost, languageServer: false, autosaves: false);
        System.Net.WebSockets.ClientWebSocket? subscribed = null;
        try
        {
            Ui.WaitFor(() => window.Session.Reached.Contains(serviceFolder, PathNames.Comparer),
                () => $"the folder of the service the AppHost names beside the open folder to be reached; it reaches {string.Join(", ", window.Session.Reached)}");
            Assert.True(WorkspaceTrust.Trusts(service), "The service the AppHost names beside the open folder was not lent its trust");
            Assert.DoesNotContain(PathNames.Canonical(project.Folder), window.Session.Reached);
            Ui.WaitFor(() => window.Configurations.Any(configuration => configuration.Name == StandInAppHost.Configuration), "the stand-in AppHost's Aspire configuration");
            Assert.True(window.SelectConfiguration(StandInAppHost.Configuration));
            Ui.Launched(window, window.RunAsync(), "the stand-in AppHost to come up");
            Ui.WaitFor(() => backend.Connected.Task.IsCompleted, $"the window to connect to the stand-in AppHost's resource service ({window.Status})");

            (subscribed, System.Net.HttpStatusCode refused) = project.AskToStartApi("above", projectPath: above);
            Assert.False((int)refused is >= 200 and < 300, "The IDE started a service in a folder holding the open folder, which it lends no trust");
            string why = Refusals.NotLent("Above.Api", PathNames.Canonical(project.Folder), Unlent.HoldsOpen).Shown;
            Ui.WaitFor(() => window.Status == why, () => $"the status to say why the service above was refused; it says {window.Status}");
            Assert.Contains(why, window.AspireRuntime.LastAppConsole?.Document.Snapshot.ToString() ?? string.Empty, StringComparison.Ordinal);

            (System.Net.WebSockets.ClientWebSocket unsubscribed, System.Net.HttpStatusCode answer) = Ui.Await(Waiting.Apart(() =>
                project.StartApiAsync("beside", subscribe: false, projectPath: service)), "the IDE's answer to the start of the service beside");
            unsubscribed.Dispose();
            Assert.True((int)answer is >= 200 and < 300, $"The IDE refused the start of the service the AppHost names beside the open folder: {answer} ({window.Status})");
            Ui.WaitFor(() => window.AspireRuntime.Apps.Single().Services.Any(s => PathNames.Same(s.Project, service) && s.ProcessId is > 0),
                $"the service beside started as DCP asked ({window.Status})");
        }
        finally
        {
            window.Close();
            subscribed?.Dispose();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
        Ui.WaitFor(() => !WorkspaceTrust.Trusts(service), "the service beside to be no longer trusted once the window that lent it closed");
    }

    /// <summary>A service the IDE starts as DCP asks has its output told to DCP a line at a time, each without its line end,
    /// however the service's writes split it, as DCP ends each message it keeps with a line break of its own.</summary>
    private void A_services_output_reaches_DCP_a_line_at_a_time_each_without_its_line_end()
    {
        (System.Net.WebSockets.ClientWebSocket notified, System.Net.HttpStatusCode answer) = project.AskToStartApi("apiservice");
        using System.Net.WebSockets.ClientWebSocket subscribed = notified;
        Assert.True((int)answer is >= 200 and < 300, $"The IDE refused the run session: {answer}");
        Ui.WaitFor(() => StandInAppHost.ApiSays.All(project.ServiceLogs.Contains),
            () => $"the API's lines, one written in two writes, told to DCP each whole and without its line end, or the dashboard shows them "
                + $"broken or with empty lines between; DCP was told {string.Join(", ", project.ServiceLogs.Select(m => JsonSerializer.Serialize(m)))}");
        Assert.DoesNotContain(project.ServiceLogs, message => message.Contains('\n', StringComparison.Ordinal) || message.Contains('\r', StringComparison.Ordinal));
    }

    /// <summary>Profile of an AppHost the window runs asks which of its running .NET services to profile, in a dialog held to
    /// the dialogs' rules: the stand-in AppHost's service started by the IDE as DCP asks it to (the execution protocol, with
    /// the endpoint and token the IDE gave the AppHost), listed by its resource; Cancel starts no profile.</summary>
    private static void Profile_of_a_running_AppHost_asks_which_service_in_a_dialog_held_to_the_dialogs_rules(AspireInteractionHost backend, MainWindow window)
    {
        Ui.WaitFor(() => window.Aspire.ResourceSnapshots.Any(resource => resource.Name == "apiservice"), "the API's resource");

        Assert.True(window.Perform(AppActions.Profile), "Profile did not run");
        Ui.PumpUntil(() => window.OwnedWindows.OfType<AspireServiceDialog>().Any(dialog => dialog.IsVisible), "the question which service to profile");
        AspireServiceDialog asked = DialogButtonsTests.Check(window.OwnedWindows.OfType<AspireServiceDialog>().Single());
        Assert.Equal(["apiservice"], asked.Services.Items.OfType<AspireSelection>().Select(selection => selection.Resource.Name));
        Ui.ClickButton(asked, "Cancel");
        Ui.WaitFor(() => !asked.IsVisible, "Cancel to close the question");
        Assert.Contains("Profiling was canceled", window.Status, StringComparison.Ordinal);
        Assert.Empty(backend.Errors);
    }

    /// <summary>Profile of an Aspire service as it runs (the stand-in's API, started by the IDE as DCP asks) records it
    /// through its AppHost's run: Stop reads its snapshot before the API's program goes, so the trace keeps its rundown
    /// and names the API's own code, which ran before the recording began.</summary>
    private static void Stop_reads_the_profile_of_an_Aspire_service_as_it_runs_before_its_program_goes(AspireInteractionHost backend, MainWindow window)
    {
        int api = Api(window);
        FindAction(window, "Show Aspire Resources");
        Ui.WaitFor(() => window.Aspire.Rows.Any(row => row.Resource.Name == "apiservice"), "the API's row");
        Ui.Click(Words(Row(window, "apiservice"), "apiservice"));
        FindAction(window, "Profile Service");
        Ui.WaitFor(() => window.Profiling?.ProcessId == api, $"Profile to record the API as it runs ({window.Status})");
        Ui.Hold(TimeSpan.FromSeconds(1), "the profiler to sample the API as it runs");

        Assert.True(window.Perform(AppActions.Stop), "Stop could not run");
        Ui.WaitFor(() => window.ProfilerView.Snapshot is not null || (window.Status ?? string.Empty).StartsWith("The snapshot could not be read", StringComparison.Ordinal),
            "Stop to read the API's snapshot", TimeSpan.FromMinutes(2));
        Passenger.Profiler.Snapshot snapshot = window.ProfilerView.Snapshot ?? throw new Xunit.Sdk.XunitException($"Stop read no snapshot of the API: {window.Status}");
        Assert.True(Named(snapshot.All), "Stop took the API's program before reading its recording: the trace lost its rundown, and the API's own code is unnamed");
        Ui.WaitFor(() => !Processes.IsRunning(api) && window.AspireRuntime.Apps.Count == 0, "Stop to end the API and its AppHost once its snapshot was read");
        Assert.Empty(backend.Errors);

        static bool Named(Passenger.Profiler.CallNode node) =>
            node.Module.Contains(StandInAppHost.Api, StringComparison.Ordinal) || node.Children.Any(Named);
    }

    /// <summary>An Avalonia app the AppHost runs as a service (DCP's start of it, Passenger's inspector put in it as in Run's
    /// app) has its failed bindings told to an agent as Problems lists them, named by its service.</summary>
    private static void An_agent_is_told_the_failed_bindings_of_an_Avalonia_app_the_AppHost_runs_as_a_service(AspireInteractionHost backend, MainWindow window)
    {
        Ui.WaitFor(() => window.Session.FailedBindings.Any(f => f.Failure.Path == "Nmae"), () => $"the service's caption binding to fail, as Problems lists it ({window.Status}): "
            + string.Join(", ", window.AspireRuntime.Apps.SelectMany(a => a.Services).Select(s => $"{((IRunService)s).Name} {s.Inspection?.State.ToString() ?? "uninspected"}")),
            TimeSpan.FromMinutes(2));
        IReadOnlyList<Passenger.App.Mcp.AppBindingError> told = Ui.Await(new Passenger.App.Mcp.PassengerTools(window).AppBindingErrors(), "the failed bindings an agent asks for");
        Assert.True(told.Any(f => f.Path == "Nmae" && f.Control == "TextBlock#Caption" && f.App.StartsWith("bindings of ", StringComparison.Ordinal)),
            $"An agent was not told the service's failed binding Problems lists: [{string.Join("; ", told.Select(f => $"{f.App}: {f.Control} {f.Path}"))}]");
        Assert.Empty(backend.Errors);
    }

    /// <summary>An Avalonia app the AppHost runs as a service takes XAML Hot Reload as Run's app does: a save of its window's
    /// XAML puts a button added into the window it shows, the apply said with the service's name.</summary>
    private static void An_Avalonia_app_the_AppHost_runs_as_a_service_takes_its_saved_xaml_into_its_window(AspireInteractionHost backend, MainWindow window, string app)
    {
        Passenger.App.LiveTree.LiveApp? inspection = null;
        Ui.WaitFor(() => (inspection = window.AspireRuntime.Apps.SelectMany(a => a.Services).Select(s => s.Inspection)
            .FirstOrDefault(i => i is { State: Passenger.App.LiveTree.LiveAppState.Connected })) is not null,
            () => $"the service's inspector to say hello ({window.Status})", TimeSpan.FromMinutes(2));

        window.OpenFile(Path.Combine(Path.GetDirectoryName(app)!, "MainWindow.axaml"));
        Typing.Replace(window, "Text=\"{Binding Nmae}\" />", "Text=\"{Binding Nmae}\" />\n        <Button x:Name=\"Added\" Content=\"Added\" />");
        string said = string.Empty;
        Ui.Run(window, AppActions.SaveAll);
        Ui.WaitFor(() => (said = window.Status ?? said).Contains(": XAML changes applied: MainWindow.axaml (MainWindow)", StringComparison.Ordinal),
            () => $"the apply to the service to be said ({window.Status})");
        Assert.StartsWith("bindings", said, StringComparison.Ordinal);
        Ui.WaitFor(() => Named(Ui.Await(inspection!.AgentTreeAsync([]), "the service's tree").Roots, "Added"), "the service's window to show the button added");
        Assert.Empty(backend.Errors);

        static bool Named(IEnumerable<Passenger.Inspector.Element> elements, string name) => elements.Any(e => e.Name == name || Named(e.Children, name));
    }

    /// <summary>"(running)" says only what runs, and Rerun follows the configuration chosen: a plain run that ended is not
    /// "(running)" once an AppHost runs; with the API's configuration chosen while the AppHost runs, Rerun runs the API beside
    /// it, then stops it and runs it again, the AppHost running on as another configuration's run.</summary>
    private void Running_and_Rerun_follow_the_configuration_chosen_while_an_AppHost_runs()
    {
        project.Reset();
        File.Delete(project.KeyFile);
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        project.Serve(backend);
        MainWindow window = project.Open(project.Program, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Configurations.Any(configuration => configuration.Name == StandInAppHost.Configuration)
                && window.Configurations.Any(configuration => !configuration.Aspire && PathNames.Same(configuration.Project, PathNames.Canonical(project.ApiProject))),
                "the AppHost's and the API's configurations");
            RunConfiguration api = window.Configurations.First(configuration => !configuration.Aspire && PathNames.Same(configuration.Project, PathNames.Canonical(project.ApiProject)));
            Assert.True(window.SelectConfiguration(api.Name));
            Ui.Launched(window, window.RunAsync(), "the API to run", TimeSpan.FromMinutes(3));
            Assert.Equal($"{api.Name} (running)", window.Listed(api).Shown.English);
            Assert.True(window.Perform(AppActions.Stop), "Stop could not run");
            Ui.WaitFor(() => !window.IsRunning, "Stop to end the API");

            Assert.True(window.SelectConfiguration(StandInAppHost.Configuration));
            Ui.Run(window, AppActions.RunProgram);
            Ui.WaitFor(() => backend.Connected.Task.IsCompleted && window.AspireRuntime.Apps.Count == 1, $"the stand-in AppHost's start ({window.Status})");
            int host = Assert.Single(window.AspireRuntime.Apps).ProcessId!.Value;
            Assert.Equal(api.Name, window.Listed(api).Shown.English);

            Assert.True(window.SelectConfiguration(api.Name));
            Ui.Run(window, AppActions.Rerun);
            Ui.WaitFor(() => window.Listed(api).Shown.English == $"{api.Name} (running)" && window.Session.Runner.ProcessId is not null,
                $"Rerun to run the API chosen while the AppHost runs ({window.Status})", TimeSpan.FromMinutes(3));
            int first = window.Session.Runner.ProcessId!.Value;
            Ui.Run(window, AppActions.Rerun);
            Ui.WaitFor(() => window.Session.Runner.ProcessId is int again && again != first && window.Session.Runner.IsRunning,
                $"Rerun to run the API again ({window.Status})", TimeSpan.FromMinutes(3));
            Assert.False(Processes.IsRunning(first), "The API that ran before Rerun still runs");
            Assert.True(Processes.IsRunning(host) && window.AspireRuntime.Apps.Count == 1, "Rerun of the API stopped the AppHost, another configuration's run");
            Assert.Equal($"{api.Name} (running)", window.Listed(api).Shown.English);
            Assert.Equal(StandInAppHost.Configuration + " (running)", window.Listed(window.Configurations.First(c => c.Name == StandInAppHost.Configuration)).Shown.English);
        }
        finally
        {
            window.Close();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>An AppHost that says, as its start fails, that the port Passenger chose for its resource service was taken
    /// before it bound it is started again on another port, the console of that start saying so: the stand-in, whose profile
    /// names no resource service, says so of the first port it is given, as ASP.NET Core's server does.</summary>
    private void An_AppHost_whose_chosen_resource_service_port_was_taken_as_it_started_is_started_again_on_another_saying_so()
    {
        project.Reset();
        const string Taken = "Taken.AppHost";
        string starts = project.PathOf("taken-starts.txt");
        File.Delete(starts);
        Directory.CreateDirectory(project.PathOf($"{Taken}/Properties"));
        project.Write([
            ($"{Taken}/{Taken}.csproj", File.ReadAllText(project.ProjectFile)),
            ($"{Taken}/Program.cs", """
                using System;
                using System.IO;
                using System.Threading;

                // Each start records the port it is given; the first says it was taken, in ASP.NET Core's server's words.
                string starts = Environment.GetEnvironmentVariable("PASSENGER_STAND_IN_STARTS")!;
                Uri endpoint = new(Environment.GetEnvironmentVariable("ASPIRE_RESOURCE_SERVICE_ENDPOINT_URL")!);
                File.AppendAllText(starts, $"{endpoint.Port}\n");
                if (File.ReadAllLines(starts).Length == 1)
                {
                    Console.Error.WriteLine($"Unhandled exception. System.IO.IOException: Failed to bind to address http://127.0.0.1:{endpoint.Port}: address already in use.");
                    return 1;
                }
                Console.WriteLine("The stand-in AppHost is up");
                Thread.Sleep(Timeout.Infinite);
                return 0;
                """),
            ($"{Taken}/Properties/launchSettings.json", JsonSerializer.Serialize(new { profiles = new { http = new { commandName = "Project", environmentVariables = new Dictionary<string, string>
            {
                ["PASSENGER_STAND_IN_STARTS"] = starts,
                [AspireVariables.AllowUnsecuredTransport] = "true",
            } } } })),
            ("StandIn.slnx", $"<Solution>\n  <Project Path=\"{StandInAppHost.Name}/{StandInAppHost.Name}.csproj\" />\n  <Project Path=\"{StandInAppHost.Api}/{StandInAppHost.Api}.csproj\" />\n" +
                $"  <Project Path=\"{Taken}/{Taken}.csproj\" />\n</Solution>\n"),
        ]);
        MainWindow window = project.Open(project.Program, languageServer: false);
        try
        {
            string configuration = $"Aspire: {Taken}: http";
            Ui.WaitFor(() => window.Configurations.Any(c => c.Name == configuration), "the AppHost's Aspire configuration");
            Assert.True(window.SelectConfiguration(configuration));
            Ui.Run(window, AppActions.RunProgram);
            Ui.WaitFor(() => File.Exists(starts) && File.ReadAllLines(starts).Length == 2,
                () => $"the AppHost started again once it said its resource service's port was taken ({window.Status}; given {(File.Exists(starts) ? File.ReadAllText(starts) : "nothing")})",
                TimeSpan.FromMinutes(3));
            string[] ports = File.ReadAllLines(starts);
            Assert.True(ports[0] != ports[1], $"The AppHost was started again on port {ports[1]}, the port it said was taken");
            string again = $"Port {ports[0]}, chosen for the AppHost's resource service, was taken by another program as the AppHost started";
            Ui.WaitFor(() => window.AspireRuntime.LastAppConsole?.Document.Snapshot.ToString().Contains(again, StringComparison.Ordinal) == true,
                () => $"the console of the AppHost's second start to say why it started again; it reads: {window.AspireRuntime.LastAppConsole?.Document.Snapshot}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>An AppHost whose profile names no HTTP address for its dashboard is handed one at port 0, which its
    /// orchestrator places, never a port Passenger chose and let go: its logs are read where the dashboard's resource says
    /// the orchestrator placed it, the Telemetry tab, shown before then, following them once it says so.</summary>
    private void An_AppHost_given_no_dashboard_address_has_its_logs_read_where_its_orchestrator_placed_the_dashboard()
    {
        project.Reset();
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        backend.PushResource(new Resource { Name = "apiservice", DisplayName = "apiservice", Uid = "api", ResourceType = "Project", State = "Running" });
        AspireDashboardHost dashboard = Ui.Await(AspireDashboardHost.StartAsync(), "the stand-in dashboard");
        dashboard.Streams = true;
        MainWindow window = OpenRunning(backend);
        try
        {
            string[] told = File.ReadAllText(project.UrlsFile).Split('\n');
            Assert.True(told[0] == DashboardAddress.Unplaced,
                $"The AppHost was told to serve its dashboard at {told[0]}, a port chosen and let go, which another program can take before it binds it");
            AspireAppRun app = Assert.Single(window.AspireRuntime.Apps);
            FindAction(window, "Show Aspire Resources");
            Ui.Click(Tab(window, "Telemetry"));
            Assert.True(app.Telemetry is null, $"The dashboard was read at {app.Telemetry?.Endpoint} before its resource said where it was placed");
            Assert.False(window.AspireWindow.DashboardLink.IsVisible, "The Aspire window offered a dashboard whose address was not yet placed");

            backend.PushResource(new Resource
            {
                Name = "aspire-dashboard-abcdefgh", DisplayName = DashboardAddress.Resource, Uid = "dashboard", ResourceType = "Executable", State = "Running", IsHidden = true,
                Urls =
                {
                    new Url { EndpointName = "otlp-http", FullUrl = "http://127.0.0.1:19065" },
                    new Url { EndpointName = "http", FullUrl = $"http://127.0.0.1:{dashboard.Endpoint.Port}/login?t=0123abcd" },
                },
            });
            Ui.WaitFor(() => dashboard.Following("logs") == 1,
                () => $"the Telemetry tab to follow the dashboard's logs where its resource says it was placed (read at {app.Telemetry?.Endpoint.ToString() ?? "nothing"})");
            int sent = SendLogs(dashboard, 0, 1);
            Ui.WaitFor(() => LogLanded(window, sent), "the placed dashboard's log to land in the Telemetry tab");
            Assert.Equal(File.ReadAllText(project.DashboardKeyFile), dashboard.Requests[^1].Key);
            Ui.WaitFor(() => window.AspireWindow.DashboardLink.IsEffectivelyVisible, "the Aspire window to offer the dashboard once placed");
            Assert.Empty(backend.Errors);
        }
        finally
        {
            window.Close();
            Ui.Await(Complete(dashboard.DisposeAsync().AsTask()), "the stand-in dashboard to stop");
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>An AppHost whose launch profile opens the browser has its dashboard opened once it answers, signed in with its
    /// token on no command line: the browser is given an address of Passenger's own, which redirects once to the dashboard's
    /// login with the token the AppHost was given, and never again; the Aspire window's Dashboard link, its tip naming the
    /// dashboard, opens it the same way, as does the login link the AppHost writes in its console, and goes with the run.</summary>
    private void An_AppHost_that_opens_the_browser_opens_its_dashboard_signed_in_and_the_Aspire_window_links_to_it()
    {
        project.Reset();
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        AspireDashboardHost dashboard = Ui.Await(AspireDashboardHost.StartAsync(), "the stand-in dashboard");
        MainWindow window = OpenRunning(backend, dashboard.Endpoint, launchBrowser: true);
        using HttpClient http = new(new HttpClientHandler { AllowAutoRedirect = false });
        try
        {
            string token = File.ReadAllText(project.BrowserTokenFile);
            Uri login = new(dashboard.Endpoint, "/login?t=" + token);
            Ui.WaitFor(() => window.Browsed.Count == 1, () => $"the dashboard to open in the browser once it answered ({window.Status})");
            Uri opened = window.Browsed[0];
            Assert.True(token.Length >= 32 && opened.IsLoopback && !opened.AbsoluteUri.Contains(token, StringComparison.Ordinal),
                $"The dashboard was opened at {opened}, the browser's command line holding its token, or the AppHost given none ({token})");
            Assert.Equal(login, Redirected(opened));
            Assert.True(Redirected(opened) is null, "The address the browser was given opened the dashboard signed in a second time");

            FindAction(window, "Show Aspire Resources");
            Button link = window.AspireWindow.DashboardLink;
            Assert.True(link.IsEffectivelyVisible && ToolTip.GetTip(link) is string tip && tip.Contains(dashboard.Endpoint.AbsoluteUri, StringComparison.Ordinal),
                $"The Aspire window's Dashboard link is not offered, or its tip does not say where it opens ({ToolTip.GetTip(link)})");
            Ui.Click(link);
            Assert.Equal(login, Redirected(Assert.Single(window.Browsed.Skip(1))));
            window.OpenLink(new WebLink(login));
            Assert.Equal(login, Redirected(window.Browsed[2]));

            Assert.True(window.Perform(AppActions.Stop), "Stop could not run");
            Ui.WaitFor(() => window.AspireRuntime.Apps.Count == 0 && !link.IsVisible, "Stop to end the AppHost and its Dashboard link to go");
            Assert.Equal("The chosen AppHost has no dashboard Passenger opens", window.Actions.WhyNot(AppActions.AspireDashboard, window.Actions.Context())?.English);
        }
        finally
        {
            window.Close();
            Ui.Await(Complete(dashboard.DisposeAsync().AsTask()), "the stand-in dashboard to stop");
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }

        Uri? Redirected(Uri address)
        {
            using HttpResponseMessage answer = Ui.Await(http.GetAsync(address), "Passenger's address for the dashboard to answer");
            return answer.StatusCode == HttpStatusCode.Redirect ? answer.Headers.Location : null;
        }
    }

    /// <summary>A run of an AppHost ends with its own AppHosts, whatever another configuration's still runs: with the stand-in
    /// AppHost running, Run of a second AppHost of the folder, whose program then ends, ends that run (what an agent's run
    /// waits on), the first running on.</summary>
    private void A_run_of_an_AppHost_ends_with_its_own_AppHosts_while_another_configurations_runs_on()
    {
        project.Reset();
        File.Delete(project.KeyFile);
        string secondKey = project.PathOf("second-resource-service.key");
        File.Delete(secondKey);
        AspireInteractionHost first = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        AspireInteractionHost second = Ui.Await(AspireInteractionHost.StartAsync(secondKey), "the second stand-in resource service");
        const string Second = "Second.AppHost";
        Directory.CreateDirectory(project.PathOf($"{Second}/Properties"));
        project.Write([
            ($"{Second}/{Second}.csproj", File.ReadAllText(project.ProjectFile)),
            ($"{Second}/Program.cs", File.ReadAllText(project.Program)),
            ($"{Second}/Properties/launchSettings.json", JsonSerializer.Serialize(new { profiles = new { http = new { commandName = "Project", environmentVariables = new Dictionary<string, string>
            {
                ["PASSENGER_STAND_IN_KEY"] = secondKey,
                [AspireVariables.AllowUnsecuredTransport] = "true",
                [AspireVariables.ResourceServiceEndpoint] = second.Endpoint.AbsoluteUri,
            } } } })),
            ("StandIn.slnx", $"<Solution>\n  <Project Path=\"{StandInAppHost.Name}/{StandInAppHost.Name}.csproj\" />\n  <Project Path=\"{StandInAppHost.Api}/{StandInAppHost.Api}.csproj\" />\n" +
                $"  <Project Path=\"{Second}/{Second}.csproj\" />\n</Solution>\n"),
        ]);
        MainWindow window = OpenRunning(first);
        try
        {
            AspireAppRun running = Assert.Single(window.AspireRuntime.Apps);
            string configuration = $"Aspire: {Second}: http";
            Ui.WaitFor(() => window.Configurations.Any(c => c.Name == configuration), "the second AppHost's Aspire configuration");
            Assert.True(window.SelectConfiguration(configuration));
            Ui.Run(window, AppActions.RunProgram);
            Ui.WaitFor(() => second.Connected.Task.IsCompleted && window.AspireRuntime.Apps.Count == 2,
                $"the window to connect to the second AppHost's resource service ({window.Status})", TimeSpan.FromMinutes(3));
            AspireAppRun started = window.AspireRuntime.Apps.Single(app => app != running);
            Task<int> ended = window.RunEnd;
            Assert.False(ended.IsCompleted, "The second AppHost's run ended as it started");

            OwnProcess.Of(started.ProcessId!.Value).Kill();
            Ui.WaitFor(() => ended.IsCompleted, () => $"the second AppHost's run to end with its program, the first AppHost still running ({window.Status})");
            Assert.True(running.Runner.IsRunning && window.AspireRuntime.Apps.Contains(running), "The first AppHost, another configuration's run, ended with the second's");
        }
        finally
        {
            window.Close();
            Ui.Await(Complete(second.DisposeAsync().AsTask()), "the second stand-in resource service to stop");
            Ui.Await(Complete(first.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>A restart that fails is said as the restart's refusal, in words, whoever asked for it: Rerun after the API's
    /// code changed has its AppHost stop it (the stand-in's stop command ends its program), builds it, and finds the resource
    /// to start again made anew under another identity, which it says rather than a sequence's raw complaint.</summary>
    private void A_restart_that_fails_is_said_as_its_refusal_in_words()
    {
        project.Reset();
        project.BuildApi();
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        MainWindow window = OpenRunning(backend);
        try
        {
            (System.Net.WebSockets.ClientWebSocket notified, System.Net.HttpStatusCode answer) = project.AskToStartApi("apiservice");
            using System.Net.WebSockets.ClientWebSocket subscribed = notified;
            Assert.True((int)answer is >= 200 and < 300, $"The IDE refused the run session: {answer}");
            OwnProcess api = OwnProcess.Of(Api(window));
            Resource resource = ApiResource();
            resource.Commands.Add(new ResourceCommand { Name = "resource-stop", DisplayName = "Stop", State = ResourceCommandState.Enabled });
            resource.Commands.Add(new ResourceCommand { Name = "resource-start", DisplayName = "Start", State = ResourceCommandState.Enabled });
            backend.PushResource(resource);
            Ui.WaitFor(() => window.Aspire.ResourceSnapshots.Any(shown => shown.Name == "apiservice" && shown.Commands.Count == 2), "the API's resource and its commands");
            backend.OnCommand = command =>
            {
                if (command.CommandName == "resource-stop")
                {
                    api.Kill();
                    resource.Uid = "made-anew";
                    backend.PushResource(resource);
                }
            };

            File.AppendAllText(project.PathOf($"{StandInAppHost.Api}/Program.cs"), "// changed since it started\n");
            Ui.Run(window, AppActions.Rerun);
            string config = StandInAppHost.Configuration;
            Ui.WaitFor(() => window.Status?.Contains("could not be restarted", StringComparison.Ordinal) == true, $"Rerun to say the API's restart failed ({window.Status})", TimeSpan.FromMinutes(3));
            Assert.Equal($"apiservice of {config} could not be restarted: apiservice is no longer one resource of {config} to start again after its build", window.Status);
            Assert.Equal(["resource-stop"], backend.Commands.Select(command => command.CommandName));
            Assert.Empty(backend.Errors);
        }
        finally
        {
            window.Close();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>Rerun after a service's scoped CSS changed, which its build makes into the app's styles, has its AppHost stop
    /// it, builds it and has it started again; after a change to another CSS file, which the app serves from where it is,
    /// it restarts nothing.</summary>
    private void Rerun_restarts_a_service_whose_scoped_CSS_changed_and_nothing_for_other_CSS()
    {
        project.Reset();
        string scoped = $"{StandInAppHost.Api}/Counter.razor.css";
        string served = $"{StandInAppHost.Api}/site.css";
        project.Write([(scoped, "h1 { color: red; }\n"), (served, "body { color: red; }\n")]);
        project.BuildApi();
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        MainWindow window = OpenRunning(backend);
        Task<(System.Net.WebSockets.ClientWebSocket Notified, System.Net.HttpStatusCode Answer)>? again = null;
        try
        {
            (System.Net.WebSockets.ClientWebSocket notified, System.Net.HttpStatusCode answer) = project.AskToStartApi("apiservice");
            using System.Net.WebSockets.ClientWebSocket subscribed = notified;
            Assert.True((int)answer is >= 200 and < 300, $"The IDE refused the run session: {answer}");
            OwnProcess first = OwnProcess.Of(Api(window));
            Resource resource = ApiResource();
            resource.Commands.Add(new ResourceCommand { Name = "resource-stop", DisplayName = "Stop", State = ResourceCommandState.Enabled });
            resource.Commands.Add(new ResourceCommand { Name = "resource-start", DisplayName = "Start", State = ResourceCommandState.Enabled });
            backend.PushResource(resource);
            Ui.WaitFor(() => window.Aspire.ResourceSnapshots.Any(shown => shown.Name == "apiservice" && shown.Commands.Count == 2), "the API's resource and its commands");
            backend.OnCommand = command =>
            {
                if (command.CommandName == "resource-stop")
                {
                    first.Kill();
                }
                else if (command.CommandName == "resource-start")
                {
                    again = Waiting.Apart(() => project.StartApiAsync("apiservice", subscribe: false));
                }
            };
            string config = StandInAppHost.Configuration;

            File.WriteAllText(project.PathOf(served), "body { color: blue; }\n");
            Ui.Run(window, AppActions.Rerun);
            Assert.Equal($"{config}: nothing changed, nothing restarted", window.Status);
            Assert.True(Processes.IsRunning(first.Id) && backend.Commands.Length == 0, "Rerun restarted the API for a CSS file its build makes nothing of");

            File.WriteAllText(project.PathOf(scoped), "h1 { color: blue; }\n");
            Ui.Run(window, AppActions.Rerun);
            Ui.WaitFor(() => window.Status == $"{config}: restarted apiservice with the new build"
                && window.AspireRuntime.Apps.Single().Services.SingleOrDefault() is { ProcessId: int restarted } && restarted != first.Id,
                () => $"Rerun to restart the API, whose scoped CSS changed ({window.Status})", TimeSpan.FromMinutes(3));
            Assert.False(Processes.IsRunning(first.Id), "The API that ran before Rerun still runs");
            Assert.Equal(["resource-stop", "resource-start"], backend.Commands.Select(command => command.CommandName));
            Assert.Empty(backend.Errors);
        }
        finally
        {
            window.Close();
            if (again is not null)
            {
                Ui.Await(again, "the restart's start request").Notified.Dispose();
            }
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>A service its AppHost runs as two replicas, which share the service's name and each tell its own instance
    /// (service.instance.id, the suffix of DCP's name for its resource), restarts each by its own resource: Rerun after an
    /// edit has the AppHost stop both, builds the project once and has each started again, and Restart of one replica
    /// restarts it alone.</summary>
    private void Each_replica_of_a_service_restarts_by_its_own_resource()
    {
        project.Reset();
        project.BuildApi();
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        MainWindow window = OpenRunning(backend);
        string[] instances = ["aaaaaaaa", "bbbbbbbb"];
        StandInReplicas replicas = new(project, backend, window, instances);
        try
        {
            Dictionary<string, int> first = replicas.Start(instances);

            File.AppendAllText(project.PathOf($"{StandInAppHost.Api}/Program.cs"), "// Changed for Rerun.\n");
            Ui.Run(window, AppActions.Rerun);
            Ui.WaitFor(() => window.Status is { } status && (status.StartsWith($"{StandInAppHost.Configuration}: restarted", StringComparison.Ordinal)
                || status.Contains("could not be restarted", StringComparison.Ordinal)),
                () => $"Rerun to restart the API, whose code changed ({window.Status})", TimeSpan.FromMinutes(3));
            Assert.Equal($"{StandInAppHost.Configuration}: restarted apiservice (2 replicas) with the new build", window.Status);
            Dictionary<string, int> rerun = replicas.Programs();
            Assert.All(instances, instance => Assert.False(Processes.IsRunning(first[instance]) || rerun[instance] == first[instance],
                $"Replica {instance} was not restarted by Rerun"));
            Assert.Equal([.. instances.Select(instance => ("resource-stop", $"apiservice-{instance}")), .. instances.Select(instance => ("resource-start", $"apiservice-{instance}"))],
                backend.Commands.Select(command => (command.CommandName, command.ResourceName)));

            replicas.Show(rerun);
            string said = Ui.Await(window.ExecuteAspireResourceCommandAsync(PathNames.Canonical(project.ProjectFile), $"apiservice-{instances[1]}", "resource-restart"),
                "Restart of the second replica");
            Assert.EndsWith(": restarted apiservice", said, StringComparison.Ordinal);
            Dictionary<string, int> restarted = replicas.Programs();
            Assert.True(restarted[instances[0]] == rerun[instances[0]] && Processes.IsRunning(rerun[instances[0]]), "Restart of the second replica restarted the first");
            Assert.False(Processes.IsRunning(rerun[instances[1]]) || restarted[instances[1]] == rerun[instances[1]], "Restart of the second replica did not restart it");
            Assert.Equal(("resource-restart", $"apiservice-{instances[1]}"), backend.Commands.Select(command => (command.CommandName, command.ResourceName)).Last());
            Assert.Empty(backend.Errors);
        }
        finally
        {
            window.Close();
            replicas.Dispose();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>The run's Rerun after a service's code changed attaches the debugger again to every replica attached to as it
    /// ran, in turn, whichever refuses: of three replicas attached to, the second's next start ends at once, so the debugger
    /// cannot reach it, which Rerun says, and the third is attached to again all the same.</summary>
    private void Rerun_attaches_again_to_each_service_attached_as_it_ran_after_one_attach_is_refused()
    {
        project.Reset();
        project.BuildApi();
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        MainWindow window = OpenRunning(backend);
        string[] instances = ["aaaaaaaa", "bbbbbbbb", "cccccccc"];
        StandInReplicas replicas = new(project, backend, window, instances);
        try
        {
            Dictionary<string, int> first = replicas.Start(instances);
            foreach (string instance in instances)
            {
                replicas.Choose(instance);
                FindAction(window, "Attach to Service");
                Ui.WaitFor(() => replicas.Of(instance) is [{ DebugTab.IsLive: true }], () => $"Attach to replica {instance} as it runs ({window.Status})", TimeSpan.FromMinutes(2));
            }

            // Its next start runs itself as the child it would start, which ends at once.
            replicas.Arguments[instances[1]] = ["child"];
            File.AppendAllText(project.PathOf($"{StandInAppHost.Api}/Program.cs"), "// Changed for Rerun.\n");
            // The run's own Rerun, which the window's routes to Debug while a session is live.
            string? reran = Ui.Await(window.Builds.RerunAsync(), "Rerun of the replicas, whose code changed", TimeSpan.FromMinutes(3))?.English;
            Assert.True(replicas.Of(instances[2]) is [{ ProcessId: int restarted, DebugTab.IsLive: true }] && restarted != first[instances[2]],
                $"After the second replica's attach was refused, Rerun restarted the third without the debugger ({window.Status})");
            Assert.True(replicas.Of(instances[0]) is [{ ProcessId: int before, DebugTab.IsLive: true }] && before != first[instances[0]],
                $"Rerun did not attach again to the first replica, restarted ({window.Status})");
            Assert.True(reran?.Contains("apiservice", StringComparison.Ordinal) == true, $"Rerun did not say the second replica's attach was refused: {reran ?? "nothing"}");
        }
        finally
        {
            window.Close();
            replicas.Dispose();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>Profile, Debug, Run without Debugger and Attach of one replica of a service its AppHost runs as two, chosen in
    /// the Aspire window, each act on that replica's own program, never the start of the service's name that came last:
    /// Profile records it, Debug restarts it held and attaches to it, its hold that replica's alone, so the other's restart
    /// starts the other unheld and leaves the session as it was; Run without Debugger restarts it unheld; and Attach reaches
    /// the other, now the older start, as it runs.</summary>
    private void Each_action_on_one_replica_of_a_service_acts_on_its_own_program_and_holds_it_alone()
    {
        project.Reset();
        project.BuildApi();
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        MainWindow window = OpenRunning(backend);
        (string first, string second) = ("aaaaaaaa", "bbbbbbbb");
        StandInReplicas replicas = new(project, backend, window, [first, second]);
        string config = StandInAppHost.Configuration;
        try
        {
            // The second replica starts first, so the first is the newest start of the service's name.
            Dictionary<string, int> started = replicas.Start(second, first);

            replicas.Choose(second);
            FindAction(window, "Profile Service");
            Ui.WaitFor(() => window.Profiling is not null, () => $"Profile to record the second replica as it runs ({window.Status})");
            Assert.True(window.Profiling!.ProcessId == started[second],
                $"Profile of the second replica recorded process {window.Profiling.ProcessId}, not its own {started[second]} (the first's is {started[first]})");
            Ui.Await(window.SnapshotAsync(), "the second replica's recording to end", TimeSpan.FromMinutes(2));

            replicas.Choose(second);
            FindAction(window, "Debug Service");
            Ui.WaitFor(() => replicas.Of(second) is [{ ProcessId: int restarted, DebugTab.IsLive: true }] && restarted != started[second] || replicas.Of(first) is not [{ DebugTab: null }],
                () => $"Debug to restart the second replica held and attach to it ({window.Status})", TimeSpan.FromMinutes(2));
            Assert.True(replicas.Of(first) is [{ DebugTab: null } untouched] && untouched.ProcessId == started[first] && Processes.IsRunning(started[first]),
                "Debug of the second replica restarted or debugged the first, the newest start of their name");
            AspireResourceRun debugged = Assert.Single(replicas.Of(second));
            int attached = Ui.Await(debugged.DebugTab!.Session!.ProcessStarted, "the second replica's session to name its program");
            Assert.True(attached == debugged.ProcessId, $"Debug of the second replica attached to process {attached}, not its own {debugged.ProcessId}");
            Assert.Equal(("resource-restart", $"apiservice-{second}"), backend.Commands.Select(command => (command.CommandName, command.ResourceName)).Last());

            Dictionary<string, int> held = replicas.Programs();
            replicas.Show(held);
            string said = Ui.Await(window.ExecuteAspireResourceCommandAsync(PathNames.Canonical(project.ProjectFile), $"apiservice-{first}", "resource-restart"),
                "Restart of the first replica");
            Assert.EndsWith(": restarted apiservice", said, StringComparison.Ordinal);
            Dictionary<string, int> unheld = replicas.Programs();
            Assert.True(unheld[first] != held[first] && replicas.Of(first) is [{ DebugTab: null }],
                "The first replica's restart held it for the debugger, which Debug chose for the second alone");
            Assert.True(replicas.Of(second) is [{ } still] && still == debugged && debugged.DebugTab is { IsLive: true },
                "The first replica's restart took the second's program or its session");

            replicas.Show(unheld);
            replicas.Choose(second);
            // Its session ends after its next start has landed, and must not have the last word of the restart.
            replicas.Late[second] = OwnProcess.Of(debugged.DebugTab!.Session!.AdapterProcessId);
            FindAction(window, "Run Service without Debugger");
            Ui.WaitFor(() => window.Status is { } status && status.StartsWith($"apiservice-{second} of {config}", StringComparison.Ordinal),
                () => $"Run without Debugger of the second replica to say what it did ({window.Status})", TimeSpan.FromMinutes(2));
            Assert.Equal($"apiservice-{second} of {config} restarted without the debugger; the next run runs every replica of apiservice without it", window.Status);
            Dictionary<string, int> undebugged = replicas.Programs();
            Assert.True(undebugged[second] != unheld[second] && replicas.Of(second) is [{ DebugTab: null }] && debugged.DebugTab is not { IsLive: true },
                "Run without Debugger of the second replica did not restart it unheld");
            Assert.True(undebugged[first] == unheld[first] && replicas.Of(first) is [{ DebugTab: null }], "Run without Debugger of the second replica touched the first");

            replicas.Show(undebugged);
            replicas.Choose(first);
            FindAction(window, "Attach to Service");
            Ui.WaitFor(() => replicas.Of(first) is [{ DebugTab.IsLive: true }] || replicas.Of(second) is not [{ DebugTab: null }],
                () => $"Attach to the first replica as it runs ({window.Status})", TimeSpan.FromMinutes(2));
            Assert.True(replicas.Of(second) is [{ DebugTab: null } other] && other.ProcessId == undebugged[second],
                "Attach to the first replica reached the second, the newest start of their name");
            AspireResourceRun reached = Assert.Single(replicas.Of(first));
            int reachedProgram = Ui.Await(reached.DebugTab!.Session!.ProcessStarted, "the first replica's session to name its program");
            Assert.True(reachedProgram == undebugged[first] && reached.ProcessId == undebugged[first],
                $"Attach to the first replica reached process {reachedProgram}, or restarted it, not its own {undebugged[first]} as it ran");
            Assert.Empty(backend.Errors);
        }
        finally
        {
            window.Close();
            replicas.Dispose();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>Both replicas of a service its AppHost runs as two, each debugged from the Aspire window, are debugged at once:
    /// each session in a Debug tab of its own, named by its replica's resource, attached to its own program, so Debug of the
    /// first leaves the second's session as it was; an agent's workspace names each one's session on its own resource.</summary>
    private void Both_replicas_of_a_service_are_debugged_at_once_each_in_a_tab_of_its_own()
    {
        project.Reset();
        project.BuildApi();
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        MainWindow window = OpenRunning(backend);
        string[] instances = ["aaaaaaaa", "bbbbbbbb"];
        StandInReplicas replicas = new(project, backend, window, instances);
        try
        {
            Dictionary<string, int> programs = replicas.Start(instances);
            // The second first, so the first's Debug comes while the second's session is live.
            foreach (string instance in (string[])[instances[1], instances[0]])
            {
                int before = programs[instance];
                replicas.Choose(instance);
                FindAction(window, "Debug Service");
                Ui.WaitFor(() => replicas.Of(instance) is [{ ProcessId: int restarted, DebugTab.IsLive: true }] && restarted != before,
                    () => $"Debug to restart replica {instance} held and attach to it ({window.Status})", TimeSpan.FromMinutes(2));
                programs = replicas.Programs();
                replicas.Show(programs);
            }
            AspireResourceRun[] debugged = [.. instances.Select(instance => Assert.Single(replicas.Of(instance)))];
            Assert.True(debugged.All(replica => replica.DebugTab is { IsLive: true }),
                "Debug of the first replica ended the second's session, which shared its name");
            Assert.Equal([.. instances.Select(instance => $"{Path.GetFileNameWithoutExtension(project.ProjectFile)}: apiservice-{instance}")],
                debugged.Select(replica => replica.DebugTab!.Name));
            Assert.Equal(2, window.Session.Debug.Tabs.Count(tab => tab.IsLive));
            foreach (AspireResourceRun replica in debugged)
            {
                int attached = Ui.Await(replica.DebugTab!.Session!.ProcessStarted, $"{replica.DebugTab.Name}'s session to name its program");
                Assert.True(attached == replica.ProcessId, $"{replica.DebugTab.Name}'s session attached to process {attached}, not its own {replica.ProcessId}");
            }
            // An agent's workspace names each replica's own session on its resource, the one its debug tools take.
            Passenger.App.Mcp.Workspace told = Ui.Await(new Passenger.App.Mcp.PassengerTools(window).GetWorkspace(), "an agent's workspace");
            Assert.Equal([.. debugged.Select(replica => (replica.DebugTab!.Name, "running"))], instances.Select(instance =>
                Assert.Single(Assert.Single(told.AspireApps).Resources, resource => resource.Name == $"apiservice-{instance}") is { } listed ? (listed.Session, listed.Debugger) : default));
            Assert.Empty(backend.Errors);
        }
        finally
        {
            window.Close();
            replicas.Dispose();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>Debug of one replica of a service its AppHost runs as two says, in its row's menu and the status bar, that the
    /// configuration's next run debugs every replica, as that run's replicas are new (their instances made again); and the next
    /// run does, each of its replicas held at its start and debugged.</summary>
    private void Debug_of_one_replica_says_the_next_run_debugs_every_replica_which_it_does()
    {
        project.Reset();
        project.BuildApi();
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        MainWindow window = OpenRunning(backend);
        (string first, string second) = ("aaaaaaaa", "bbbbbbbb");
        StandInReplicas replicas = new(project, backend, window, [first, second]);
        StandInReplicas? next = null;
        string config = StandInAppHost.Configuration;
        try
        {
            Dictionary<string, int> started = replicas.Start(first, second);
            replicas.Choose(second);
            Ui.RightClick(Words(Row(window, $"apiservice-{second}"), "apiservice"));
            ContextMenu menu = window.AspireWindow.ResourceList.ContextMenu ?? throw new Xunit.Sdk.XunitException("The replica's row has no menu");
            Ui.WaitFor(() => menu.IsOpen, "the replica's row menu to open");
            Assert.Equal(["Debug Replica (Every Replica Next Run)", "Attach to Service", "Run Replica without Debugger (Every Replica Next Run)", "Profile Service"],
                menu.Items.OfType<Control>().TakeWhile(item => item is MenuItem).Select(item => (string?)((MenuItem)item).Header));
            Ui.Choose(menu, "Debug Replica (Every Replica Next Run)");
            Ui.WaitFor(() => replicas.Of(second) is [{ ProcessId: int restarted, DebugTab.IsLive: true }] && restarted != started[second],
                () => $"Debug to restart the second replica held and attach to it ({window.Status})", TimeSpan.FromMinutes(2));
            Assert.Equal($"Debugging apiservice-{second} of {config} from its start; the rest run on as they were; the next run debugs every replica of apiservice",
                window.Status);

            replicas.Dispose();
            // Each AppHost writes its own key, which its resource connection is read by: none an earlier one's.
            File.Delete(project.KeyFile);
            Ui.Launched(window, window.RunAsync(), "the configuration's next run");
            next = new(project, backend, window, ["cccccccc", "dddddddd"]);
            next.Start("cccccccc", "dddddddd");
            Assert.True(((string[])["cccccccc", "dddddddd"]).All(instance => next.Of(instance) is [{ DebugTab.IsLive: true }]),
                "The next run did not debug every replica of the service, as Debug of one replica said it would");
            Assert.Empty(backend.Errors);
        }
        finally
        {
            window.Close();
            (next ?? replicas).Dispose();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>A service the stand-in AppHost runs as replicas, each telling its instance as DCP's starts of them do
    /// (service.instance.id, the suffix of DCP's name for its resource, apiservice-aaaaaaaa): the stand-in's commands act on
    /// each replica's program as DCP's do, a stop or restart ending it and a start or restart asking the IDE to start it
    /// again; disposed, the sockets its starts held are closed.</summary>
    private sealed class StandInReplicas(StandInAppHost project, AspireInteractionHost backend, MainWindow window, string[] instances) : IDisposable
    {
        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, OwnProcess> running = new(StringComparer.Ordinal);
        private readonly System.Collections.Concurrent.ConcurrentQueue<Task<(System.Net.WebSockets.ClientWebSocket Notified, HttpStatusCode Answer)>> starts = new();
        private System.Net.WebSockets.ClientWebSocket? subscribed;

        /// <summary>Has the IDE start each replica in the order given, as DCP asks, then shows their resources and acts on their
        /// commands: each replica's program.</summary>
        public Dictionary<string, int> Start(params string[] order)
        {
            foreach (string instance in order)
            {
                bool subscribe = subscribed is null;
                (System.Net.WebSockets.ClientWebSocket notified, HttpStatusCode answer) = Ui.Await(Waiting.Apart(() => project.StartApiAsync("apiservice",
                    environment: Told(instance), subscribe: subscribe)), $"the IDE's answer to replica {instance}'s run session");
                if (subscribed is null)
                {
                    subscribed = notified;
                }
                else
                {
                    notified.Dispose();
                }
                Assert.True((int)answer is >= 200 and < 300, $"The IDE refused replica {instance}'s run session: {answer}");
            }
            Dictionary<string, int> programs = Programs();
            Show(programs);
            backend.OnCommand = command =>
            {
                string instance = command.ResourceName["apiservice-".Length..];
                OwnProcess? debugger = Late.TryRemove(instance, out OwnProcess late) ? late : null;
                debugger?.Suspend("the replica's debugger");
                if (command.CommandName is "resource-stop" or "resource-restart")
                {
                    running[instance].Kill();
                }
                if (command.CommandName is "resource-start" or "resource-restart")
                {
                    string[]? given = Arguments.GetValueOrDefault(instance);
                    starts.Enqueue(Waiting.Apart(async () =>
                    {
                        try
                        {
                            return await project.StartApiAsync("apiservice", environment: Told(instance), subscribe: false, arguments: given);
                        }
                        finally
                        {
                            debugger?.Resume("the replica's debugger");
                        }
                    }));
                }
            };
            return programs;
        }

        /// <summary>The arguments a replica's next starts are given, by its instance (none where it has none).</summary>
        public System.Collections.Concurrent.ConcurrentDictionary<string, string[]> Arguments { get; } = new(StringComparer.Ordinal);

        /// <summary>The debugger of a replica, by its instance, that hears of its program's end only once the start after it has
        /// been answered: suspended for the replica's next command until then.</summary>
        public System.Collections.Concurrent.ConcurrentDictionary<string, OwnProcess> Late { get; } = new(StringComparer.Ordinal);

        /// <summary>What DCP tells a replica's start of its instance.</summary>
        private static Dictionary<string, string> Told(string instance) => new() { [OtelVariables.ResourceAttributes] = $"service.instance.id={instance}" };

        /// <summary>The starts of a replica the IDE runs now.</summary>
        public AspireResourceRun[] Of(string instance) => [.. window.AspireRuntime.Apps.Single().Services
            .Where(service => service.Plan.Environment.GetValueOrDefault(OtelVariables.ResourceAttributes) == $"service.instance.id={instance}")];

        /// <summary>Each replica's one program running, as the IDE started it.</summary>
        public Dictionary<string, int> Programs()
        {
            int[] Running(string instance) => [.. Of(instance).Select(service => service.ProcessId).OfType<int>()];
            Ui.WaitFor(() => instances.All(instance => Running(instance) is [int one] && Processes.IsRunning(one)), "each replica's one program running");
            return instances.ToDictionary(instance => instance, instance => Running(instance)[0]);
        }

        /// <summary>Each replica's resource as its AppHost says it runs, with its program and its commands.</summary>
        public void Show(Dictionary<string, int> programs)
        {
            foreach ((string instance, int program) in programs)
            {
                running[instance] = OwnProcess.Of(program);
                backend.PushResource(new Resource
                {
                    Name = $"apiservice-{instance}", DisplayName = "apiservice", Uid = $"api-{instance}", ResourceType = "Project", State = "Running",
                    Properties =
                    {
                        new ResourceProperty { Name = "project.path", Value = Google.Protobuf.WellKnownTypes.Value.ForString(PathNames.Canonical(project.ApiProject)) },
                        new ResourceProperty { Name = "executable.pid", Value = Google.Protobuf.WellKnownTypes.Value.ForNumber(program) },
                    },
                    Commands =
                    {
                        new ResourceCommand { Name = "resource-stop", DisplayName = "Stop", State = ResourceCommandState.Enabled },
                        new ResourceCommand { Name = "resource-start", DisplayName = "Start", State = ResourceCommandState.Enabled },
                        new ResourceCommand { Name = "resource-restart", DisplayName = "Restart", State = ResourceCommandState.Enabled },
                    },
                });
            }
            Ui.WaitFor(() => programs.All(replica => window.Aspire.ResourceSnapshots.Any(shown => shown.Name == $"apiservice-{replica.Key}" && Runs(shown, replica.Value))),
                "each replica's resource with its program");
        }

        /// <summary>Chooses a replica's row in the Aspire window, as its resource runs now.</summary>
        public void Choose(string instance)
        {
            FindAction(window, "Show Aspire Resources");
            int program = Assert.Single(Of(instance)).ProcessId!.Value;
            Ui.WaitFor(() => window.Aspire.Rows.Any(row => row.Resource.Name == $"apiservice-{instance}" && Runs(row.Resource, program)),
                $"replica {instance}'s row with its program");
            Ui.Click(Words(Row(window, $"apiservice-{instance}"), "apiservice"));
        }

        private static bool Runs(AspireResource resource, int program) => resource.Data.TryGetProperty("properties", out JsonElement properties)
            && properties.TryGetProperty("executable.pid", out JsonElement pid) && pid.ToString() == program.ToString(System.Globalization.CultureInfo.InvariantCulture);

        public void Dispose()
        {
            subscribed?.Dispose();
            while (starts.TryDequeue(out Task<(System.Net.WebSockets.ClientWebSocket Notified, HttpStatusCode Answer)>? start))
            {
                Ui.Await(start, "a replica's start request").Notified.Dispose();
            }
        }
    }

    /// <summary>Profile of an AppHost waits as long as the AppHost takes to ask for the service it records, then gives that
    /// service its time to reach the profiler, counted from the ask: past it, the start is given up as the time limit it is,
    /// never as a stop nobody pressed, and the AppHost is stopped, however late the limit's timer runs (held past Profile's
    /// answer, as a busy machine's may be). Here the window's limit is a moment, which the built API's start never meets.</summary>
    private void Profile_of_an_AppHost_gives_up_on_a_service_past_its_time_saying_so(AspireInteractionHost backend, MainWindow window, bool timerLate, bool firstRun)
    {
        TaskCompletionSource late = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            if (timerLate)
            {
                window.AspireRuntime.HoldNextProfileLimit(late.Task);
            }
            Task<Words?> profiling = window.ProfileAsync();
            Ui.PumpUntil(() => ((firstRun ? backend.Connected.Task.IsCompleted : File.Exists(project.KeyFile) && File.Exists(project.SessionFile))
                && window.AspireRuntime.Apps.Count == 1) || profiling.IsCompleted,
                "the AppHost to come up for Profile", TimeSpan.FromMinutes(2));
            Assert.False(profiling.IsCompleted, $"Profile ended before its AppHost asked for a service: {(profiling.IsCompleted ? profiling.Result : null)}");
            Assert.True(window.Actions.Work.Of(AppActions.Profile) is not null && window.Actions.Work.Of(AppActions.RunProgram) is null,
                "Profile of the AppHost did not start under Profile's own work");
            Ui.Hold(TimeSpan.FromSeconds(1), "Profile to wait on with no service asked for, however long its AppHost takes");
            Assert.False(profiling.IsCompleted, $"Profile gave up before its AppHost asked for a service: {(profiling.IsCompleted ? profiling.Result : null)}");

            (System.Net.WebSockets.ClientWebSocket notified, System.Net.HttpStatusCode _) = project.AskToStartApi("apiservice");
            using System.Net.WebSockets.ClientWebSocket subscribed = notified;
            string? why = Ui.Await(profiling, "Profile to give up on the API")?.English;
            Assert.True(why is not null && System.Text.RegularExpressions.Regex.IsMatch(why, $"^apiservice did not start under the profiler within {SaidWhile.Pattern} of its AppHost asking for it$"),
                $"Profile's time limit was said as '{why}': a service that reached the profiler past its time was recorded as one in time");
            Assert.Equal(why, window.Status);
            Ui.WaitFor(() => window.AspireRuntime.Apps.Count == 0, "the AppHost to stop as Profile gave up");
        }
        finally
        {
            late.TrySetResult();
        }
    }

    /// <summary>Run or Debug of a configuration that runs ends it and starts it again, a plain program's in the Run console and an
    /// AppHost's alike, each start in its own words; and "Already running" is said only of what shares the Run console, naming
    /// it: another configuration's Run while the API has it.</summary>
    private void Run_or_Debug_of_a_configuration_that_runs_starts_it_again_and_only_the_Run_consoles_own_is_said_running()
    {
        project.Reset();
        File.Delete(project.KeyFile);
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        project.Serve(backend);
        MainWindow window = project.Open(project.Program, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Configurations.Any(configuration => configuration.Name == StandInAppHost.Configuration)
                && window.Configurations.Any(configuration => !configuration.Aspire && PathNames.Same(configuration.Project, PathNames.Canonical(project.ApiProject))),
                "the AppHost's and the API's configurations");
            RunConfiguration api = window.Configurations.First(configuration => !configuration.Aspire && PathNames.Same(configuration.Project, PathNames.Canonical(project.ApiProject)));
            Assert.True(window.SelectConfiguration(api.Name));
            Ui.Launched(window, window.RunAsync(), "the API to run", TimeSpan.FromMinutes(3));
            int first = window.Session.Runner.ProcessId!.Value;
            Ui.Launched(window, window.RunAsync(), "Run of the API that runs to run it again", TimeSpan.FromMinutes(3));
            Assert.True(window.Session.Runner.ProcessId is int again && again != first && !Processes.IsRunning(first), "Run of the API that ran did not end it and run it again");

            RunConfiguration other = api.Copied() with { Name = "The API again", Generated = false };
            window.SetConfigurations([other], other.Name);
            Assert.Equal($"Already running: {api.Name} has the Run console; stop it first", Ui.Await(window.RunAsync(), "Run of another configuration")?.English);
            Assert.True(window.Perform(AppActions.Stop), "Stop could not run");
            Ui.WaitFor(() => !window.IsRunning, "Stop to end the API");

            string config = StandInAppHost.Configuration;
            Assert.True(window.SelectConfiguration(config));
            Ui.Launched(window, window.RunAsync(), "the stand-in AppHost to come up");
            int host = Assert.Single(window.AspireRuntime.Apps).ProcessId!.Value;
            // Each AppHost writes its own key, which its resource connection is read by: none an earlier one's.
            File.Delete(project.KeyFile);
            Ui.Launched(window, window.RunAsync(), "Run of the AppHost that runs to run it again");
            Assert.True(window.AspireRuntime.Apps is [{ ProcessId: int rerun }] && rerun != host && !Processes.IsRunning(host),
                $"Run of the AppHost that ran did not end it and run it again ({window.Status})");
            Assert.Equal($"Running {config}", window.Status);
            host = window.AspireRuntime.Apps.Single().ProcessId!.Value;
            File.Delete(project.KeyFile);
            Ui.Launched(window, window.DebugAsync(), "Debug of the AppHost that runs to debug it");
            Assert.True(window.AspireRuntime.Apps is [{ ProcessId: int debugged, Mode: RunStart.Debug }] && debugged != host && !Processes.IsRunning(host),
                $"Debug of the AppHost that ran did not end it and debug it ({window.Status})");
            Assert.Equal($"Debugging {config}: each .NET service it starts under the debugger", window.Status);
        }
        finally
        {
            window.Close();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>An Aspire service's Restart from the Aspire window goes through its run: one the debugger attached to
    /// as it ran is attached to again once its AppHost has started it again (the stand-in's restart command ends it and
    /// asks for it again, as DCP does). Run without Debugger of one that nothing holds or debugs restarts nothing,
    /// saying so.</summary>
    private void An_Aspire_services_Restart_goes_through_its_run_and_one_attached_as_it_ran_is_attached_again()
    {
        project.Reset();
        project.BuildApi();
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        MainWindow window = OpenRunning(backend);
        Task<(System.Net.WebSockets.ClientWebSocket Notified, System.Net.HttpStatusCode Answer)>? again = null;
        try
        {
            (System.Net.WebSockets.ClientWebSocket notified, System.Net.HttpStatusCode answer) = project.AskToStartApi("apiservice");
            using System.Net.WebSockets.ClientWebSocket subscribed = notified;
            Assert.True((int)answer is >= 200 and < 300, $"The IDE refused the run session: {answer}");
            OwnProcess first = OwnProcess.Of(Api(window));
            Resource resource = ApiResource();
            resource.Commands.Add(new ResourceCommand { Name = "resource-restart", DisplayName = "Restart", State = ResourceCommandState.Enabled });
            backend.PushResource(resource);
            FindAction(window, "Show Aspire Resources");
            Ui.WaitFor(() => window.Aspire.Rows.Any(row => row.Resource.Name == "apiservice"), "the API's row");
            Ui.Click(Words(Row(window, "apiservice"), "apiservice"));

            FindAction(window, "Run Service without Debugger");
            string config = StandInAppHost.Configuration;
            Ui.WaitFor(() => window.Status == $"apiservice of {config} already runs without the debugger: nothing restarted", $"Run without Debugger to say so ({window.Status})");
            Assert.True(Processes.IsRunning(first.Id) && Api(window) == first.Id && backend.Commands.Length == 0, "Run without Debugger restarted the API, which nothing held or debugged");

            FindAction(window, "Attach to Service");
            Ui.WaitFor(() => window.AspireRuntime.Apps.Single().Services.Single().DebugTab?.IsLive == true, $"Attach to the API as it runs ({window.Status})");
            backend.OnCommand = command =>
            {
                if (command.CommandName == "resource-restart")
                {
                    first.Kill();
                    again = Waiting.Apart(() => project.StartApiAsync("apiservice", subscribe: false));
                }
            };
            // Attach shows the Debug window: the Aspire window's resources are asked for again.
            FindAction(window, "Show Aspire Resources");
            Ui.Click(Words(Row(window, "apiservice"), "apiservice"));
            Ui.Click(window.AspireWindow.Tools[AppActions.AspireCommand]);
            ContextMenu commands = window.GetVisualDescendants().OfType<ContextMenu>().FirstOrDefault(menu => menu.IsOpen)
                ?? throw new Xunit.Sdk.XunitException("The commands button opened no menu");
            Ui.Choose(commands, "Restart");
            Ui.WaitFor(() => window.AspireRuntime.Apps.Single().Services.SingleOrDefault() is { ProcessId: int restarted, DebugTab.IsLive: true } && restarted != first.Id,
                $"the API restarted through its run and attached to again ({window.Status})", TimeSpan.FromMinutes(2));
            Assert.Equal(["resource-restart"], backend.Commands.Select(command => command.CommandName));
            Assert.Equal($"{config}: restarted apiservice", window.Status);

            // Its next start fails, its profile naming a folder that isn't there: why is said in the person's language too (#4165).
            Ui.Await(again!, "the restart's start request").Notified.Dispose();
            TestFolders.Write(project.Folder, $"{StandInAppHost.Api}/Properties/launchSettings.json", """{ "profiles": { "gone": { "commandName": "Project", "workingDirectory": "no-such-folder" } } }""");
            OwnProcess second = OwnProcess.Of(Api(window));
            backend.OnCommand = command =>
            {
                if (command.CommandName == "resource-restart")
                {
                    second.Kill();
                    again = Waiting.Apart(() => project.StartApiAsync("apiservice", subscribe: false, launchProfile: "gone"));
                }
            };
            window.ApplySettings(window.Settings with { DisplayLanguage = "de" });
            Ui.Settle();
            IRunService api = window.AspireRuntime.Apps.Single().Services.Single();
            Task<Passenger.Core.Words?> restarting = window.AspireRuntime.Apps.Single().RestartAsync([api], TestContext.Current.CancellationToken);
            Passenger.Core.Words? failed = Ui.Await(restarting, "the restart to say its service did not start", TimeSpan.FromMinutes(4));
            Assert.NotNull(failed);
            string why = failed.English[LaunchWords.DidNotStartAgain(name: "apiservice", why: Passenger.Core.Words.Verbatim(string.Empty)).English.Length..];
            Assert.True(why.Length > 0 && !failed.Shown.Contains(why, StringComparison.Ordinal), $"Why the service did not start again is said in English to a person reading German: {failed.Shown}");
            Assert.Empty(backend.Errors);
        }
        finally
        {
            window.Close();
            if (again is not null)
            {
                Ui.Await(again, "the restart's start request").Notified.Dispose();
            }
            File.Delete(project.PathOf($"{StandInAppHost.Api}/Properties/launchSettings.json"));
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>A service its AppHost stops alone, which passes over being asked to end: its row's Stop, which its AppHost
    /// says is disabled while it stops, stays there and ends it at once, the AppHost and the command it still answers going on.</summary>
    private void A_service_stopped_alone_is_ended_at_once_as_its_Stop_is_asked_for_again()
    {
        project.Reset();
        TestFolders.Write(project.Folder, $"{StandInAppHost.Api}/Program.cs", """
            System.Console.CancelKeyPress += (_, asked) =>
            {
                asked.Cancel = true;
                System.Console.WriteLine("The API stays up");
            };
            System.Console.WriteLine("The API is up");
            System.Threading.Thread.Sleep(System.Threading.Timeout.Infinite);
            """);
        project.BuildApi();
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        MainWindow window = OpenRunning(backend);
        try
        {
            (System.Net.WebSockets.ClientWebSocket notified, System.Net.HttpStatusCode answer) = project.AskToStartApi("apiservice");
            using System.Net.WebSockets.ClientWebSocket subscribed = notified;
            Assert.True((int)answer is >= 200 and < 300, $"The IDE refused the run session: {answer}");
            Api(window);
            AspireResourceRun api = window.AspireRuntime.Apps.Single().Services.Single();
            Ui.WaitFor(() => Said().Contains("The API is up", StringComparison.Ordinal), "the API to be up");
            Resource resource = ApiResource();
            ResourceCommand stop = new() { Name = "resource-stop", DisplayName = "Stop", State = ResourceCommandState.Enabled };
            resource.Commands.Add(stop);
            backend.PushResource(resource);
            // As DCP does, the command is answered once the service has gone.
            backend.OnCommand = _ =>
            {
                resource.State = AspireStates.Stopping;
                stop.State = ResourceCommandState.Disabled;
                backend.PushResource(resource);
                Blocking.Until(project.StopApiAsync(api.Id));
            };
            FindAction(window, "Show Aspire Resources");
            Ui.WaitFor(() => window.Aspire.Rows.Any(row => row.Resource.Name == "apiservice"), "the API's row");
            Ui.Click(Words(Row(window, "apiservice"), "apiservice"));
            ChooseStop(settle: false);
            Ui.PumpUntil(() => Said().Contains("The API stays up", StringComparison.Ordinal) && window.Aspire.ResourceSnapshots.Any(shown => shown.State == AspireStates.Stopping),
                "the API to be asked to end", TimeSpan.FromMinutes(1));
            Assert.Contains(ProgramStop.Stopping.Shown, Said(), StringComparison.Ordinal);
            Assert.True(Processes.IsRunning(api.ProcessId!.Value), "The API that passed over the asking was ended by it");

            ChooseStop(settle: false);
            Ui.WaitFor(() => window.AspireRuntime.Apps.Single().Services.Count == 0, $"the API to end as its Stop was asked for again ({window.Status})", TimeSpan.FromSeconds(20));
            Assert.DoesNotContain(LaunchWords.StoppedAtLimit(Durations.Words(ProgramStop.Limit)).Shown, Said(), StringComparison.Ordinal);
            Assert.Single(backend.Commands);
            Assert.True(window.AspireRuntime.Apps.Single().Runner.IsRunning, "The service's Stop ended its AppHost");
            Assert.Empty(backend.Errors);

            string Said()
            {
                api.Console.Flush();
                return api.Console.Document.Snapshot.ToString();
            }

            void ChooseStop(bool settle)
            {
                Ui.Click(window.AspireWindow.Tools[AppActions.AspireCommand], settle: settle);
                ContextMenu? commands = null;
                Ui.PumpUntil(() => (commands = window.GetVisualDescendants().OfType<ContextMenu>().FirstOrDefault(menu => menu.IsOpen)) is not null, "the commands menu");
                MenuItem item = commands!.Items.OfType<MenuItem>().Single(each => (string?)each.Header == "Stop");
                Assert.True(item.IsEnabled, $"Stop is greyed: {ToolTip.GetTip(item)}");
                Ui.Click(item, settle: settle);
            }
        }
        finally
        {
            window.Close();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>A service held at its start for a debugger that cannot reach it runs on without it, saying so, never left
    /// FailedToStart or held for good: debugged, the stand-in's API started by DCP with its runtime's diagnostics off.</summary>
    private System.Net.WebSockets.ClientWebSocket A_held_Aspire_service_the_debugger_cannot_reach_runs_on_without_it_saying_so(MainWindow window)
    {
        (System.Net.WebSockets.ClientWebSocket notified, System.Net.HttpStatusCode answer) = project.AskToStartApi("apiservice", "Debug",
            new Dictionary<string, string> { [RuntimeVariables.EnableDiagnostics] = "0" });
        try
        {
            Assert.True((int)answer is >= 200 and < 300, $"The IDE refused the held API's start: {answer} ({window.Status})");
            int api = Api(window);
            Assert.Equal("apiservice runs without the debugger: Its runtime was started with DOTNET_EnableDiagnostics=0, which turns its debugger off: nothing can attach to it",
                window.Status);
            Ui.Hold(TimeSpan.FromSeconds(1), "the API to run on");
            Assert.True(Processes.IsRunning(api) && window.AspireRuntime.Apps.Single().Services.Single() is { DebugTab: null }, "The API the debugger could not reach did not run on");
            OwnProcess.Of(api).Kill();
            Ui.WaitFor(() => window.AspireRuntime.Apps.Single().Services.Count == 0 && !Processes.IsRunning(api), "the first unreachable API to exit before the next step");
            return notified;
        }
        catch
        {
            notified.Dispose();
            throw;
        }
    }

    /// <summary>A service held at its start for the debugger, its update handlers' hook made, and the window closed before any
    /// debugger took the hook: the hook lets go of its socket, which its program, held, never reached (#1450).</summary>
    private void A_held_services_update_handlers_hook_no_debugger_took_lets_go_of_its_socket_as_the_window_closes(MainWindow window, Action onClosed)
    {
        string sockets = SocketFolders.Own(Passenger.App.State.StateStore.DefaultRoot);
        string[] before = Hooks(sockets);
        TaskCompletionSource<string?> given = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<(System.Net.WebSockets.ClientWebSocket Notified, HttpStatusCode Answer)>? asked = null;
        string? hook = null;
        try
        {
            TaskCompletionSource reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
            // No debugger takes the start: its attach waits until the start is given up, or the test lets it go.
            window.AspireRuntime.AttachStart = async (_, _, _, stop) =>
            {
                reached.TrySetResult();
                return await given.Task.WaitAsync(stop);
            };
            asked = Waiting.Apart(() => project.StartApiAsync("apiservice", "Debug", subscribe: false));
            // Not settled: the start under way holds the window's background work while its attach waits.
            Ui.PumpUntil(() => reached.Task.IsCompleted, "the held API's start to come to its attach", TimeSpan.FromMinutes(2));
            hook = Hooks(sockets).Except(before).SingleOrDefault();
            Assert.True(hook is not null, $"The held API's start made no update handlers' hook in {sockets}");
        }
        finally
        {
            onClosed();
            window.Close();
            given.TrySetResult("the test let the start go");
        }
        try
        {
            Ui.WaitFor(() => !File.Exists(hook), $"the update handlers' hook no debugger took to let go of its socket {hook} once the window closed: "
                + "it would wait for its program for good, listening there");
        }
        finally
        {
            if (asked is not null)
            {
                Ui.Await(asked, "the IDE's answer to the run session").Notified.Dispose();
            }
        }
    }

    /// <summary>The update handlers' hooks' sockets this process has made and not let go.</summary>
    private static string[] Hooks(string folder) => Directory.Exists(folder) ? Directory.GetFiles(folder, "*.handlers") : [];

    /// <summary>A service held at its start for a debugger its runtime keeps out (the debugger off, its diagnostic port on) runs
    /// on undebugged, and a .NET program it starts runs too, held for no one: debugged, the stand-in's API runs a child of its
    /// own as it starts, and says what the child wrote.</summary>
    private void An_Aspire_service_the_debugger_cannot_reach_runs_on_and_so_does_a_program_it_starts(MainWindow window)
    {
        (System.Net.WebSockets.ClientWebSocket notified, System.Net.HttpStatusCode answer) = Ui.Await(Waiting.Apart(() => project.StartApiAsync("apiservice", "Debug",
            new Dictionary<string, string> { [RuntimeVariables.EnableDiagnosticsDebugger] = "0", ["STAND_IN_CHILD"] = "1" }, subscribe: false)),
            "the IDE's answer to the run session");
        using System.Net.WebSockets.ClientWebSocket unused = notified;
        Assert.True((int)answer is >= 200 and < 300, $"The IDE refused the held API's start: {answer} ({window.Status})");
        int api = Api(window);
        AspireResourceRun service = window.AspireRuntime.Apps.Single().Services.Single();
        Ui.WaitFor(() => service.Console.Document.Snapshot.ToString().Contains("child said: child ran", StringComparison.Ordinal),
            () => $"the API, which the debugger could not reach, and the program it starts to run, not held at their start ({service.Console.Document.Snapshot})");
        Assert.StartsWith("apiservice runs without the debugger: ", window.Status, StringComparison.Ordinal);
        Assert.True(Processes.IsRunning(api) && service.DebugTab is null, "The API the debugger could not reach did not run on undebugged");
        OwnProcess.Of(api).Kill();
        Ui.WaitFor(() => window.AspireRuntime.Apps.Single().Services.Count == 0 && !Processes.IsRunning(api), "the second unreachable API to exit before the next step");
    }

    /// <summary>A save made while Apply Hot Reload Changes applies an edit to a service run with Hot Reload sends the service no
    /// second update: the save's apply waits for the one under way, which took the edit, and the service's console says the
    /// one apply. Run with Hot Reload, the stand-in's API is attached to quietly as DCP starts it.</summary>
    private void A_save_during_an_apply_to_a_service_run_with_Hot_Reload_sends_it_one_update()
    {
        project.Reset();
        project.BuildApi();
        File.Delete(project.KeyFile);
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        project.Serve(backend);
        MainWindow window = project.Open(project.Program);
        try
        {
            Ui.WaitFor(() => window.Configurations.Any(configuration => configuration.Name == StandInAppHost.Configuration), "the stand-in AppHost's Aspire configuration");
            Assert.True(window.SelectConfiguration(StandInAppHost.Configuration));
            window.ApplySettings(window.Settings with { HotReload = true });
            Ui.Run(window, AppActions.RunProgram);
            Ui.WaitFor(() => backend.Connected.Task.IsCompleted && window.AspireRuntime.Apps.Count == 1, $"the stand-in AppHost to come up ({window.Status})");
            (System.Net.WebSockets.ClientWebSocket notified, System.Net.HttpStatusCode answer) = project.AskToStartApi("apiservice");
            using System.Net.WebSockets.ClientWebSocket subscribed = notified;
            Assert.True((int)answer is >= 200 and < 300, $"The IDE refused the API's start: {answer} ({window.Status})");
            Ui.WaitFor(() => window.Debugger.Running.Count == 1, $"the API to be attached to for Hot Reload ({window.Status})");
            AspireResourceRun service = window.AspireRuntime.Apps.Single().Services.Single();

            Assert.Null(window.OpenFile(project.PathOf($"{StandInAppHost.Api}/Program.cs")));
            Typing.Replace(window, "\"The stand-in API is up\"", "\"The stand-in API is up, edited\"");
            List<Passenger.App.Debugging.HotReloadOutcome> told = [];
            window.Debugger.Applied += (_, outcome) => told.Add(outcome);
            // The action's apply under way, then the save, before anything has settled.
            Assert.Null(window.Actions.Run(AppActions.ApplyHotReloadChanges)?.Shown);
            Assert.True(window.EditorArea.SaveAll(), "The edited file was not saved");
            Ui.WaitFor(() => told.Count > 0 && window.Actions.Work.Of(AppActions.ApplyHotReloadChanges) is null, $"Apply Hot Reload Changes to end ({window.Status})",
                TimeSpan.FromMinutes(2));
            Ui.Settle();

            string console = service.Console.Document.Snapshot.ToString();
            Assert.True(told.Count == 1 && told[0].Result == Passenger.App.Debugging.HotReloadResult.Applied,
                $"The API took {told.Count} applies for one edit, saved as it applied: {string.Join("; ", told.Select(outcome => outcome.Said))}");
            Assert.True(console.Split('\n').Count(line => line.StartsWith("Hot Reload: ", StringComparison.Ordinal)) == 1,
                $"The API's console does not say the one apply its edit took: {console}");
        }
        finally
        {
            window.Close();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>Under Run with Hot Reload, an edit typed once the AppHost's build has saved the files, before DCP starts its
    /// service from that build, is one Apply Hot Reload Changes applies once the service runs: the service's session follows
    /// the edits from the AppHost's build, not from its attach.</summary>
    private void An_edit_made_after_the_AppHosts_build_as_its_service_starts_is_applied_once_the_service_runs()
    {
        project.Reset();
        project.BuildApi();
        File.Delete(project.KeyFile);
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        project.Serve(backend);
        MainWindow window = project.Open(project.Program);
        try
        {
            Ui.WaitFor(() => window.Configurations.Any(configuration => configuration.Name == StandInAppHost.Configuration), "the stand-in AppHost's Aspire configuration");
            Assert.True(window.SelectConfiguration(StandInAppHost.Configuration));
            window.ApplySettings(window.Settings with { HotReload = true });
            Ui.Run(window, AppActions.RunProgram);
            Ui.WaitFor(() => backend.Connected.Task.IsCompleted && window.AspireRuntime.Apps.Count == 1, $"the stand-in AppHost to come up ({window.Status})");
            Assert.Null(window.OpenFile(project.PathOf($"{StandInAppHost.Api}/Program.cs")));
            Typing.Replace(window, "\"The stand-in API is up\"", "\"The stand-in API is up, edited\"");

            (System.Net.WebSockets.ClientWebSocket notified, System.Net.HttpStatusCode answer) = project.AskToStartApi("apiservice");
            using System.Net.WebSockets.ClientWebSocket subscribed = notified;
            Assert.True((int)answer is >= 200 and < 300, $"The IDE refused the API's start: {answer} ({window.Status})");
            Ui.WaitFor(() => window.Debugger.Running.Count == 1, $"the API to be attached to for Hot Reload ({window.Status})");
            Ui.Run(window, AppActions.ApplyHotReloadChanges);
            Ui.WaitFor(() => window.Actions.Work.Of(AppActions.ApplyHotReloadChanges) is null, $"Apply Hot Reload Changes to end ({window.Status})", TimeSpan.FromMinutes(2));
            Assert.True(window.Debugger.LastApplied?.Result == Passenger.App.Debugging.HotReloadResult.Applied,
                $"The edit made before the API started was not applied: {window.Debugger.LastApplied?.Said}");
        }
        finally
        {
            window.Close();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>The stand-in API's program, once the IDE has started it as DCP asked.</summary>
    private static int Api(MainWindow window)
    {
        Ui.WaitFor(() => window.AspireRuntime.Apps.Single().Services.Any(service => service.ProcessId is > 0), "the API started as DCP asked");
        return window.AspireRuntime.Apps.Single().Services.Single().ProcessId!.Value;
    }

    /// <summary>The stand-in API as its AppHost's resource service says it runs.</summary>
    private Resource ApiResource() => new()
    {
        Name = "apiservice", DisplayName = "apiservice", Uid = "api", ResourceType = "Project", State = "Running",
        Properties = { new ResourceProperty { Name = "project.path", Value = Google.Protobuf.WellKnownTypes.Value.ForString(PathNames.Canonical(project.ApiProject)) } },
    };

    /// <summary>A service its run configuration says not to start is Not started, never a failure: the IDE refuses DCP's first
    /// start of it, and the resource DCP then calls FailedToStart has a muted dot and a tip saying why and how it runs, in its
    /// row and in its Details.</summary>
    private void A_service_marked_Dont_start_reads_Not_started_in_its_row_and_Details()
    {
        project.Reset();
        project.BuildApi();
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        project.Serve(backend);
        MainWindow window = project.Open(project.Program, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Configurations.Any(configuration => configuration.Name == StandInAppHost.Configuration), "the stand-in AppHost's Aspire configuration");
            RunConfiguration marked = project.DontStartApi(window.Configurations.First(configuration => configuration.Name == StandInAppHost.Configuration));
            window.SetConfigurations([marked], marked.Name);
            Ui.Run(window, AppActions.RunProgram);
            Ui.WaitFor(() => backend.Connected.Task.IsCompleted && window.AspireRuntime.Apps.Count == 1, $"the stand-in AppHost's start ({window.Status})");
            (System.Net.WebSockets.ClientWebSocket notified, System.Net.HttpStatusCode answer) = project.AskToStartApi("apiservice");
            using System.Net.WebSockets.ClientWebSocket subscribed = notified;
            Assert.False((int)answer is >= 200 and < 300, "The IDE started a service its configuration says not to start");
            Assert.DoesNotContain(window.AspireRuntime.Apps.Single().Services, service => service.ProcessId is > 0);
            // As DCP then says it: its start failed.
            backend.PushResource(project.Refused());
            FindAction(window, "Show Aspire Resources");
            Ui.WaitFor(() => window.Aspire.Rows.Any(row => row.Resource.Name == "apiservice"), "the refused service's row");
            Control row = Row(window, "apiservice");
            RowIcon dot = row.GetSelfAndVisualDescendants().OfType<RunRowView>().Single().StateMark;
            Assert.Equal(AspireWords.NotStartedTip(AspireAppRun.NotStartedWhy).Shown, ToolTip.GetTip(dot));
            Assert.True(dot.ForegroundKey == TokenKeys.TextMuted && dot.DataKey == RunRows.ShapeOf(RunState.Stopped),
                $"A service left unstarted is marked {dot.DataKey} in {dot.ForegroundKey}, not as stopped");
            Ui.Click(Words(row, "apiservice"));
            Ui.Click(Tab(window, "Details"));
            string[] shown = [.. window.AspireWindow.Details.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text ?? string.Empty)];
            Assert.Contains(AspireAppRun.NotStarted, shown);
            Assert.Contains(AspireAppRun.NotStartedWhy.English, shown);
            Assert.DoesNotContain("FailedToStart", shown);
            Assert.Empty(backend.Errors);
        }
        finally
        {
            window.Close();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>The Aspire window's service actions are the Containers window's, under the same titles and in the same
    /// place: its row's menu begins with them, as its toolbar's group after Refresh does, and Find Action lists each
    /// once. On a container they are greyed in the menu with why; and Debug Service of a service its run left unstarted
    /// (its configuration's Don't start), chosen from its row's menu, has its AppHost start it, the debugger attaching
    /// as it starts.</summary>
    private void Service_actions_grey_with_why_on_a_container_and_Debug_starts_a_service_left_unstarted_under_the_debugger()
    {
        project.Reset();
        project.BuildApi();
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        project.Serve(backend);
        MainWindow window = project.Open(project.Program, languageServer: false);
        System.Net.WebSockets.ClientWebSocket? started = null;
        try
        {
            Ui.WaitFor(() => window.Configurations.Any(configuration => configuration.Name == StandInAppHost.Configuration), "the stand-in AppHost's Aspire configuration");
            RunConfiguration marked = project.DontStartApi(window.Configurations.First(configuration => configuration.Name == StandInAppHost.Configuration));
            window.SetConfigurations([marked], marked.Name);
            Ui.Run(window, AppActions.RunProgram);
            Ui.WaitFor(() => backend.Connected.Task.IsCompleted && window.AspireRuntime.Apps.Count == 1, $"the stand-in AppHost's start ({window.Status})");
            (System.Net.WebSockets.ClientWebSocket refusedStart, System.Net.HttpStatusCode refused) = project.AskToStartApi("apiservice");
            refusedStart.Dispose();
            Assert.False((int)refused is >= 200 and < 300, "The IDE started a service its configuration says not to start");
            Resource unstarted = project.Refused();
            unstarted.Commands.Add(new ResourceCommand { Name = "resource-start", DisplayName = "Start", State = ResourceCommandState.Enabled });
            backend.PushResource(unstarted);
            backend.PushResource(new Resource { Name = "cache", DisplayName = "cache", Uid = "cache", ResourceType = "Container", State = "Running" });
            FindAction(window, "Show Aspire Resources");
            Ui.WaitFor(() => window.Aspire.Rows.Count == 2, "the API's and the cache's rows");
            string[] services = ["Debug Service", "Attach to Service", "Run Service without Debugger", "Profile Service"];
            Assert.Equal(services, window.AspireWindow.Tools.Keys.Skip(2).Take(4).Select(id => window.Actions[id]!.Title.English));

            // The toolbar greys as its actions do on the resource chosen: a container is no .NET service and gives no address here.
            window.Aspire.ChooseNamed("cache");
            Ui.Settle();
            foreach ((Button button, string action) in window.AspireWindow.ToolbarActions)
            {
                Passenger.Core.Words? why = window.Actions.WhyNot(action, window.Actions.Context());
                Assert.True(button.IsEnabled == why is null && Equals(ToolButtons.WhyGreyed(button), why), $"{action}'s button is {(button.IsEnabled ? "offered" : "greyed")}, where its action {(why is null ? "can run" : $"says {why.English}")}");
            }
            string[] none = [.. RunWindows.ServiceActions.Select(service => service.Action), AppActions.AspireOpenLink];
            Assert.All(none, action => Assert.False(window.AspireWindow.Tools[action].IsEnabled, $"{action} is offered on a container with no address"));

            ContextMenu menu = RowMenu(window, "cache");
            MenuItem[] first = [.. menu.Items.OfType<Control>().TakeWhile(item => item is MenuItem).Cast<MenuItem>()];
            Assert.Equal(services, first.Select(item => (string?)item.Header));
            foreach (MenuItem item in first)
            {
                Assert.False(item.IsEnabled, $"{item.Header} is not greyed on a container");
                Assert.Equal($"cache is not a .NET service of {marked.Name}", ToolTip.GetTip(item));
            }
            menu.Close();
            Ui.Settle();
            Ui.Run(window, AppActions.FindAction);
            window.KeyTextInput("Service");
            Ui.Settle();
            Passenger.App.Navigation.ActionPopup popup = Assert.IsType<Passenger.App.Navigation.ActionPopup>(window.Popup);
            Assert.All(services, title => Assert.Single(popup.Rows, row => row.Title.English == title));
            Ui.Press(window, "ESCAPE");

            Ui.Choose(RowMenu(window, "apiservice"), "Debug Service");
            Ui.WaitFor(() => backend.Commands.Any(command => command.CommandName == "resource-start"), $"the AppHost asked to start the API ({window.Status})");
            Assert.Equal($"Debugging apiservice of {marked.Name} from its start: its AppHost was asked to start it", window.Status);
            (started, System.Net.HttpStatusCode answer) = project.AskToStartApi("apiservice");
            Assert.True((int)answer is >= 200 and < 300, $"The IDE refused the API's start once Debug asked it: {answer} ({window.Status})");
            Ui.WaitFor(() => window.AspireRuntime.Apps.Single().Services.SingleOrDefault() is { ProcessId: > 0, DebugTab.IsLive: true },
                $"the API debugged from its start ({window.Status})", TimeSpan.FromMinutes(1));
            Assert.Empty(backend.Errors);
        }
        finally
        {
            window.Close();
            started?.Dispose();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>The AppHost's graph shows every resource at once, an edge for each wait and reference its relationships give,
    /// each resource right of those it waits for; a click on a node chooses its row; and it is copied as a Mermaid flowchart
    /// of the same nodes and edges.</summary>
    private static void The_apphosts_graph_has_an_edge_for_each_wait_and_a_node_chooses_its_row(AspireInteractionHost backend, MainWindow window)
    {
        FindAction(window, "Show Aspire Graph");
        AspireGraph graph = window.AspireWindow.Graph;
        Ui.WaitFor(() => graph.Nodes.Count == 4, () => $"the graph's four resources, not [{string.Join(", ", graph.Nodes.Keys)}]");
        Assert.Equal([new AspireEdge("web", "api", "WaitFor"), new AspireEdge("web", "cache", "Reference"), new AspireEdge("api", "cache", "WaitFor"), new AspireEdge("api", "db", "WaitFor")],
            graph.Edges.OrderBy(e => e.From == "web" ? 0 : 1).ThenBy(e => e.To, StringComparer.Ordinal));
        double Column(string name) => Canvas.GetLeft(graph.Nodes[name]);
        Assert.True(Column("cache") == Column("db") && Column("db") < Column("api") && Column("api") < Column("web"),
            $"The graph's columns put cache at {Column("cache")}, db at {Column("db")}, api at {Column("api")} and web at {Column("web")}");

        Ui.Click(graph.Nodes["db"]);
        Ui.WaitFor(() => window.Aspire.SelectedResource?.Name == "db", "the db node to choose db's row");
        Assert.True(window.FocusManager?.GetFocusedElement() == graph,
            $"A node clicked left the keys with {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}, not the graph, so a focus ring may stand outside its pane");
        // Its arrows step to the nearest node that way and Enter chooses its row, its zoom's keys zoom it, as every graph's.
        Ui.Press(window, "UP");
        Assert.Equal("cache", graph.Chosen);
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => window.Aspire.SelectedResource?.Name == "cache", "Enter on the cache node to choose cache's row");
        double fitted = graph.Zoom;
        Ui.Press(window, Ui.Command("EQUALS"));
        Assert.True(graph.Zoom > fitted, $"Zoomed in by its keys from {fitted:P0}, the graph stands at {graph.Zoom:P0}");
        double zoomedIn = graph.Zoom;
        Ui.Press(window, Ui.Command("MINUS"));
        Assert.True(graph.Zoom < zoomedIn, $"Zoomed out by its keys from {zoomedIn:P0}, the graph stands at {graph.Zoom:P0}, the keys taken by the keymap's action");
        // Every zoom keeps the drawing in view, about the chosen node.
        for (int step = 0; step < 8; step++)
        {
            Ui.Press(window, Ui.Command("EQUALS"));
        }
        graph.ActualSize();
        Ui.Settle();
        Assert.True(graph.Shown("cache") is { } cache && new Rect(graph.Bounds.Size).Contains(cache),
            $"Zoomed in and back to its actual size, the chosen cache node stands at {graph.Shown("cache")}, not whole in the graph's {graph.Bounds.Size}");
        // A drag on its ground pans it, as one from a node does, whose click it leaves undone, and the wheel there pans it.
        Point ground = new(graph.Bounds.Width - 4, graph.Bounds.Height - 4);
        Assert.Null(graph.NodeAtShown(ground));
        void Pans(Point from, Vector by, string what)
        {
            Point stood = graph.Shown("cache")!.Value.TopLeft;
            Point at = graph.TranslatePoint(from, window)!.Value;
            Ui.Drag(window, at, at + by);
            Vector moved = graph.Shown("cache")!.Value.TopLeft - stood;
            Assert.True(Math.Abs(moved.X - by.X) < 1 && Math.Abs(moved.Y - by.Y) < 1, $"A drag {what} moved the graph by {moved}, where it went {by}");
        }
        Pans(ground, new Vector(30, 20), "on the ground");
        Pans(graph.Shown("db")!.Value.Center, new Vector(-30, -20), "from the db node");
        Assert.Equal("cache", window.Aspire.SelectedResource?.Name);
        // A node clicked, the pointer passing on over the ground moves nothing.
        Ui.Click(graph.Nodes["cache"]);
        Point clicked = graph.Shown("cache")!.Value.TopLeft;
        window.MouseMove(graph.TranslatePoint(ground, window)!.Value);
        Ui.Settle();
        Assert.True(graph.Shown("cache")!.Value.TopLeft == clicked, $"The pointer moved on after a node's click carried the graph from {clicked} to {graph.Shown("cache")}");
        double top = graph.Shown("cache")!.Value.Y;
        window.MouseWheel(graph.TranslatePoint(ground, window)!.Value, new Vector(0, -1));
        Ui.Settle();
        Assert.True(graph.Shown("cache")!.Value.Y != top, "The wheel turned over the graph's ground left it where it stood");

        // Copied as Mermaid, it is the graph as drawn: a node a resource, an arrow a wait, a dashed line a reference.
        FindAction(window, "Copy Aspire Graph as Mermaid");
        Ui.WaitFor(() => window.Copied.FirstOrDefault().Text?.StartsWith("flowchart RL\n", StringComparison.Ordinal) == true,
            () => $"the graph copied as a Mermaid flowchart ({window.Status})");
        string[] lines = [.. window.Copied[0].Text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1).Select(line => line.Trim())];
        Dictionary<string, string> ids = lines.Select(line => System.Text.RegularExpressions.Regex.Match(line, "^(r[0-9]+)\\[\"([a-z]+)\"\\]$"))
            .Where(node => node.Success).ToDictionary(node => node.Groups[2].Value, node => node.Groups[1].Value);
        Assert.Equal(["api", "cache", "db", "web"], ids.Keys.Order(StringComparer.Ordinal));
        Assert.Equal([$"{ids["api"]} --> {ids["cache"]}", $"{ids["api"]} --> {ids["db"]}", $"{ids["web"]} --> {ids["api"]}", $"{ids["web"]} -.- {ids["cache"]}"],
            lines.Where(line => line.Contains(' ', StringComparison.Ordinal)).Order(StringComparer.Ordinal));
        Assert.Empty(backend.Errors);
    }

    /// <summary>A resource waiting for another says so in its Details, what it waits for and references each a link to that
    /// resource, whose own Details name it back as waiting for it and referencing it, a link that leads back; as the
    /// AppHost's relationships say, and as the other resource's state stands. A parameter missing its value says what gives
    /// one, and one made optional and left unset that what uses it gets none.</summary>
    private void A_resource_waiting_for_another_says_what_for_in_its_details_with_links_both_ways()
    {
        project.Reset();
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        backend.PushResource(new Resource
        {
            Name = "web", DisplayName = "web", Uid = "web", ResourceType = "Project", State = "Waiting",
            Relationships = { new ResourceRelationship { ResourceName = "cache", Type = "WaitFor" }, new ResourceRelationship { ResourceName = "cache", Type = "Reference" } },
        });
        backend.PushResource(new Resource { Name = "cache", DisplayName = "cache", Uid = "cache", ResourceType = "Container", State = "Starting" });
        MainWindow window = OpenRunning(backend);
        try
        {
            FindAction(window, "Show Aspire Resources");
            Ui.WaitFor(() => window.Aspire.Rows.Count == 2, "both resources' rows");
            Ui.Click(Words(Row(window, "web"), "web"));
            Ui.Click(Tab(window, "Details"));
            AspireDetailsPane details = window.AspireWindow.Details;
            Ui.WaitFor(() => details.Resource?.Name == "web", "web's details");
            Assert.Contains("Waiting for cache (Starting)", DetailsWords(details));
            Assert.Equal([("Waits for", "cache"), ("References", "cache")], RelatedLinks(details));

            Ui.Click(details.GetVisualDescendants().OfType<Button>().First(button => button.Name == "aspireRelated"));
            Ui.WaitFor(() => details.Resource?.Name == "cache" && window.Aspire.SelectedResource?.Name == "cache", "the link to choose cache and show its details");
            Assert.Equal([("Waited for by", "web"), ("Referenced by", "web")], RelatedLinks(details));

            Ui.Click(details.GetVisualDescendants().OfType<Button>().First(button => button.Name == "aspireRelated"));
            Ui.WaitFor(() => details.Resource?.Name == "web", "the link back to web's details");
            backend.PushResource(new Resource { Name = "cache", DisplayName = "cache", Uid = "cache", ResourceType = "Container", State = "Running" });
            backend.PushResource(new Resource
            {
                Name = "web", DisplayName = "web", Uid = "web", ResourceType = "Project", State = "Running",
                Relationships = { new ResourceRelationship { ResourceName = "cache", Type = "WaitFor" }, new ResourceRelationship { ResourceName = "cache", Type = "Reference" } },
            });
            Ui.WaitFor(() => !DetailsWords(details).Any(words => words.StartsWith("Waiting for", StringComparison.Ordinal)), "web's details to stop saying it waits once it runs");

            // A parameter with no value its AppHost needs says what it waits for, and one made optional and left unset that it has none.
            backend.PushResource(new Resource { Name = "password", DisplayName = "password", Uid = "password", ResourceType = "Parameter", State = AspireStates.ValueMissing });
            backend.PushResource(new Resource { Name = "region", DisplayName = "region", Uid = "region", ResourceType = "Parameter", State = AspireStates.Running });
            Resource valued = new() { Name = "mode", DisplayName = "mode", Uid = "mode", ResourceType = "Parameter", State = AspireStates.Running };
            valued.Properties.Add(new ResourceProperty { Name = "Value", Value = Google.Protobuf.WellKnownTypes.Value.ForString("fast") });
            backend.PushResource(valued);
            Ui.WaitFor(() => window.Aspire.Rows.Count == 5, "the parameters' rows");
            foreach ((string name, string? said) in (ReadOnlySpan<(string, string?)>)[
                ("password", AspireDetailsPane.ValueMissingWhy.Shown), ("region", AspireDetailsPane.UnsetWhy.Shown), ("mode", null)])
            {
                Ui.Click(Words(Row(window, name), name));
                Ui.WaitFor(() => details.Resource?.Name == name, $"{name}'s details");
                string[] words = DetailsWords(details);
                Assert.True(said is null ? !words.Contains(AspireDetailsPane.ValueMissingWhy.Shown) && !words.Contains(AspireDetailsPane.UnsetWhy.Shown) : words.Contains(said),
                    $"{name}'s details said [{string.Join(" | ", words)}], where a person must read {said ?? "nothing of a missing or unset value"}");
            }
            Assert.Empty(backend.Errors);
        }
        finally
        {
            window.Close();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>A JavaScript app the AppHost runs (npm in its own folder) is a row like any other: Open Aspire Resource Source
    /// chooses its folder in the Explorer, its Details' source is that folder, and its row's Restart, the AppHost's own
    /// command, restarts it.</summary>
    private static void A_javascript_app_resource_goes_to_its_folder_and_restarts_from_its_row(AspireInteractionHost backend, MainWindow window, string app)
    {
        backend.PushResource(new Resource
        {
            Name = "frontend", DisplayName = "frontend", Uid = "frontend", ResourceType = "JavaScriptApp", State = "Running",
            Urls = { new Url { EndpointName = "http", FullUrl = "http://localhost:5173/" } },
            Properties =
            {
                new ResourceProperty { Name = "executable.path", Value = Google.Protobuf.WellKnownTypes.Value.ForString("npm") },
                new ResourceProperty { Name = "executable.workDir", Value = Google.Protobuf.WellKnownTypes.Value.ForString(app) },
            },
            Commands = { new ResourceCommand { Name = "resource-restart", DisplayName = "Restart", State = ResourceCommandState.Enabled } },
        });
        FindAction(window, "Show Aspire Resources");
        Ui.WaitFor(() => window.Aspire.Rows.Count == 1, "the JavaScript app's row");
        Ui.Click(Words(Row(window, "frontend"), "frontend"));
        Assert.Equal(app, window.Aspire.SelectedResource?.Source);
        Ui.Press(window, "F4");
        Ui.WaitFor(() => window.ExplorerView.SelectedNodes.Any(node => node.Path is { } path && PathNames.Same(path, app)),
            () => $"the Explorer to choose the app's folder (it chose {string.Join(", ", window.ExplorerView.SelectedNodes.Select(node => node.Path))})");

        Ui.Choose(RowMenu(window, "frontend"), "Restart");
        Ui.WaitFor(() => backend.Commands.Any(command => command is { ResourceName: "frontend", CommandName: "resource-restart" }), "the row's Restart to reach the AppHost");
        Assert.Empty(backend.Errors);
    }

    /// <summary>A web service's metrics are read only while its Stats tab is shown: chosen there, the request duration of the
    /// requests it serves is charted from its runtime, their rate and median beside the line, and the count its own meter
    /// keeps once that meter is published; once another tab is shown nothing is read and nothing charted.</summary>
    private void A_web_services_request_duration_is_charted_on_its_Stats_tab_while_the_tab_is_shown(AspireInteractionHost backend, MainWindow window, string web)
    {
        // Held from every other program until web runs, which binds only past its gate: a port freed a minute ahead may be taken.
        using HeldPort port = new();
        string address = $"http://127.0.0.1:{port.Port.ToString(System.Globalization.CultureInfo.InvariantCulture)}/";
        string gate = $"{project.KeyFile}.web.gate";
        File.Delete(gate);
        using CancellationTokenSource stopAsking = new();
        Task asking = Task.CompletedTask;
        try
        {
            (System.Net.WebSockets.ClientWebSocket notified, System.Net.HttpStatusCode answer) = project.AskToStartApi("web",
                environment: new Dictionary<string, string> { [AspNetCoreVariables.Urls] = address, ["STAND_IN_GATE"] = gate }, projectPath: web);
            using System.Net.WebSockets.ClientWebSocket subscribed = notified;
            Assert.True((int)answer is >= 200 and < 300, $"The IDE refused the run session: {answer}");
            Ui.WaitFor(() => window.AspireRuntime.Apps.Single().Services.Any(service => service.ProcessId is > 0), "the web service started as DCP asked");
            int program = window.AspireRuntime.Apps.Single().Services.Single().ProcessId!.Value;
            port.LetGo(gate);
            backend.PushResource(new Resource
            {
                Name = "web", DisplayName = "web", Uid = "web", ResourceType = "Project", State = "Running",
                Urls = { new Url { EndpointName = "http", FullUrl = address } },
                Properties =
                {
                    new ResourceProperty { Name = "project.path", Value = Google.Protobuf.WellKnownTypes.Value.ForString(web) },
                    new ResourceProperty { Name = "executable.pid", Value = Google.Protobuf.WellKnownTypes.Value.ForNumber(program) },
                },
            });
            FindAction(window, "Show Aspire Stats");
            Ui.WaitFor(() => window.Aspire.Rows.Any(row => row.Resource.Name == "web"), "the web service's row");
            Ui.Click(Words(Row(window, "web"), "web"));
            // Requests sent all along, as a person tries the service while looking.
            asking = Waiting.Apart(async () =>
            {
                using HttpClient http = new() { Timeout = TimeSpan.FromSeconds(5) };
                while (!stopAsking.IsCancellationRequested)
                {
                    try
                    {
                        using HttpResponseMessage _ = await http.GetAsync(address, stopAsking.Token);
                    }
                    catch (HttpRequestException)
                    {
                        // Not yet listening.
                    }
                    catch (OperationCanceledException) when (stopAsking.IsCancellationRequested)
                    {
                    }
                    await Waiting.ForAsync(TimeSpan.FromMilliseconds(100), "a request's pause", stopAsking.Token).Ended();
                }
            });
            MetricsPane metrics = window.AspireWindow.Metrics;
            Ui.WaitFor(() => metrics.Charted.GetValueOrDefault("http.server.request.duration") >= 2,
                () => $"the request duration charted (the pane says {metrics.Said}, charting {string.Join(", ", metrics.Charted.Select(c => $"{c.Key} {c.Value}"))})",
                TimeSpan.FromMinutes(1));
            Assert.Matches(@"^[0-9.]+/s, median ", metrics.ValueOf("http.server.request.duration") ?? string.Empty);
            Ui.WaitFor(() => metrics.Charted.GetValueOrDefault("standin.served") >= 2,
                () => $"the app's own meter charted (charting {string.Join(", ", metrics.Charted.Select(c => $"{c.Key} {c.Value}"))})", TimeSpan.FromSeconds(30));
            Assert.EndsWith("/s", metrics.ValueOf("standin.served"), StringComparison.Ordinal);

            FindAction(window, "Show Aspire Resources");
            Assert.True(metrics.Charted.Count == 0 && metrics.Said.Length == 0, $"Details shown, the metrics were still read: {metrics.Said}");
            Assert.Empty(backend.Errors);
        }
        finally
        {
            stopAsking.Cancel();
            Ui.Await(asking.Ended(), "the requests sent to stop");
        }
    }

    /// <summary>Every text the details show.</summary>
    private static string[] DetailsWords(AspireDetailsPane details) => [.. details.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text ?? string.Empty)];

    /// <summary>The details' links to related resources, each with the words its row says it by.</summary>
    private static (string Says, string Resource)[] RelatedLinks(AspireDetailsPane details) =>
        [.. details.GetVisualDescendants().OfType<Button>().Where(button => button.Name == "aspireRelated").Select(button =>
            (button.GetVisualAncestors().OfType<Grid>().First().Children.OfType<TextBlock>()
                .FirstOrDefault(name => Grid.GetColumn(name) == 0 && Grid.GetRow(name) == Grid.GetRow(button))?.Text ?? "?", (button.Content as TextBlock)?.Text ?? "?"))];

    /// <summary>A resource's row's menu, opened by a right click on its name once a click has chosen it.</summary>
    private static ContextMenu RowMenu(MainWindow window, string name)
    {
        Ui.Click(Words(Row(window, name), name));
        Ui.RightClick(Words(Row(window, name), name));
        ContextMenu menu = window.AspireWindow.ResourceList.ContextMenu ?? throw new Xunit.Sdk.XunitException($"{name}'s row has no menu");
        Ui.WaitFor(() => menu.IsOpen, $"{name}'s row menu to open");
        return menu;
    }

    /// <summary>A resource's row as the Aspire window shows it, scrolled into view.</summary>
    internal static Control Row(MainWindow window, string name) => Ui.Row(window.AspireWindow.ResourceList, window.Aspire.ItemOf(name)
        ?? throw new Xunit.Sdk.XunitException($"The Aspire window lists no {name}, only {string.Join(", ", window.Aspire.Rows.Select(row => row.Resource.Name))}"));

    /// <summary>Words shown in a row.</summary>
    internal static TextBlock Words(Control row, string words) => row.GetVisualDescendants().OfType<TextBlock>().First(text => text.Text == words);

    /// <summary>A row's chevron, which opens and closes it.</summary>
    internal static RowIcon Chevron(MainWindow window, string name) =>
        Row(window, name).GetVisualDescendants().OfType<RowIcon>().Single(icon => icon.Name == "rowChevron");

    /// <summary>A tab of the Aspire window's pages.</summary>
    internal static Avalonia.Controls.Primitives.ToggleButton Tab(MainWindow window, string page) => window.AspireWindow.GetVisualDescendants()
        .OfType<Avalonia.Controls.Primitives.ToggleButton>().Single(tab => tab.Classes.Contains(StyleClasses.PanelTab) && Equals(tab.Content, page));

    private static void A_confirmation_cancelled_and_a_form_the_AppHost_updates_send_what_the_dialog_shows(AspireInteractionHost backend, MainWindow window)
    {
        backend.Push(new WatchInteractionsResponseUpdate
        {
            InteractionId = 1,
            Title = "Restart API?",
            Message = "Confirm restart, as [the guide](https://example.com/aspire/restart) says",
            EnableMessageMarkdown = true,
            ShowSecondaryButton = true,
            Notification = new InteractionNotification { Intent = MessageIntent.Confirmation },
        });
        AspireInteractionDialog confirmation = Interaction(window, "Restart API?");
        // Its Markdown drawn, its link opening in the browser.
        Uri guide = new("https://example.com/aspire/restart");
        Passenger.App.Editors.MarkdownText said = Assert.Single(confirmation.GetVisualDescendants().OfType<Passenger.App.Editors.MarkdownText>());
        Assert.True(said.Shown == "Confirm restart, as the guide says" && said.Links.Contains(("the guide", guide)),
            $"The AppHost's Markdown shows as \"{said.Shown}\" with the links {string.Join(", ", said.Links)}, where it says its words and links \"the guide\"");
        Ui.Click(said, said.PointOf(guide));
        Ui.WaitFor(() => window.Browsed.Contains(guide), "the prompt's link opened in the browser");
        Ui.Click(confirmation.Secondary);
        Ui.WaitFor(() => backend.Answers.Length == 1, "the confirmation's answer");
        WatchInteractionsRequestUpdate canceled = Assert.Single(backend.Answers);
        Assert.Equal(WatchInteractionsRequestUpdate.KindOneofCase.Notification, canceled.KindCase);
        Assert.False(canceled.Notification.Result);
        CompleteInteraction(backend, window, 1);

        backend.Push(Form("before"));
        AspireInteractionDialog form = Interaction(window, "API settings");
        TextBox input = Assert.IsType<TextBox>(form.InputControls["value"]);
        Ui.Click(input);
        // A form only shown sends nothing: a value goes to the AppHost as the person changes it.
        Assert.DoesNotContain(backend.Answers, answer => answer.InteractionId == 2);
        int baseline = backend.Answers.Length;
        AspireInteractionHost.WireBarrier sending = backend.HoldNextAnswer();
        string firstValue = new string('x', 256 * 1024) + "typed while connected";
        ReplaceDuringWork(form, firstValue);
        Ui.PumpUntil(() => sending.Entered.Task.IsCompleted, "the typed value's update to reach the held frame");
        Assert.Equal(baseline, backend.Answers.Length);
        WatchInteractionsResponseUpdate update = Form("server update");
        update.InputsDialog.InputItems[0].ValidationErrors.Add("Choose another value");
        backend.Push(update);
        Ui.PumpUntil(() => form.Problem.Text?.Contains("Choose another value", StringComparison.Ordinal) == true,
            "the AppHost's update while the first answer is still on its way");
        input = Assert.IsType<TextBox>(form.InputControls["value"]);
        Assert.Equal(firstValue, input.Text);
        Ui.Click(input, settle: false);
        ReplaceDuringWork(form, "superseded value");
        ReplaceDuringWork(form, "latest value");
        sending.Release.TrySetResult();
        Ui.WaitFor(() => backend.Answers.Length == baseline + 2, "the first update and the latest value after it");
        WatchInteractionsRequestUpdate[] updates = backend.Answers.Skip(baseline).ToArray();
        Assert.Equal(firstValue, updates[0].InputsDialog.InputItems[0].Value);
        Assert.Equal("latest value", updates[1].InputsDialog.InputItems[0].Value);
        Assert.All(updates, answer =>
        {
            Assert.Equal(2, answer.InteractionId);
            Assert.Equal(WatchInteractionsRequestUpdate.KindOneofCase.InputsDialog, answer.KindCase);
            Assert.True(answer.ResponseUpdate);
        });
        Ui.Click(form.Primary);
        Ui.WaitFor(() => backend.Answers.Length == baseline + 3, "the form's answer");
        Assert.False(backend.Answers[^1].ResponseUpdate);
        Assert.Equal("latest value", backend.Answers[^1].InputsDialog.InputItems[0].Value);
        CompleteInteraction(backend, window, 2);
        Assert.Empty(backend.Errors);
    }

    /// <summary>A notification the AppHost sends whenever its start gets to it (a real AppHost's development certificate's)
    /// shows over the window without taking its keys: what the person goes on typing in Find Action as it comes stays
    /// there, and Enter runs the action they typed. With no button of its own, its Close dismisses it.</summary>
    private static void A_notification_the_AppHost_sends_while_the_person_types_leaves_the_keys_where_they_are(AspireInteractionHost backend, MainWindow window)
    {
        Assert.NotEqual(Passenger.App.ToolWindows.RunWindows.DetailsTab, window.Aspire.ShownPage);
        Ui.Run(window, AppActions.FindAction);
        Passenger.App.Navigation.ActionPopup popup = Assert.IsType<Passenger.App.Navigation.ActionPopup>(window.Popup);
        backend.Push(new WatchInteractionsResponseUpdate
        {
            InteractionId = 4,
            Title = "No trusted development certificate",
            Message = "No trusted development certificate was found.",
            Notification = new InteractionNotification { Intent = MessageIntent.Error },
        });
        AspireInteractionDialog notification = Interaction(window, "No trusted development certificate");
        Ui.Settle();
        window.KeyTextInput("Show Aspire Resources");
        Ui.Settle();
        Assert.True(popup.Query == "Show Aspire Resources",
            $"The AppHost's notification took the keys typed in Find Action as it came: Find Action holds \"{popup.Query}\", "
            + $"the keys are with {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"}");
        Ui.Press(window, "ENTER");
        Assert.Null(window.Popup);
        Assert.Equal(Passenger.App.ToolWindows.RunWindows.DetailsTab, window.Aspire.ShownPage);
        Assert.True(notification.IsVisible, "The AppHost's notification went before the person answered it");
        // A notification of no button of its own closes, dismissed as the dashboard dismisses one.
        Assert.True(notification.Secondary.IsEffectivelyVisible && Equals(notification.Secondary.Content, SharedWords.Close.Shown),
            $"The AppHost's notification offers {(notification.Secondary.IsEffectivelyVisible ? notification.Secondary.Content : "nothing")} to close it, where it offers {SharedWords.Close.Shown}");
        int answered = backend.Answers.Length;
        Ui.Click(notification.Secondary);
        Ui.WaitFor(() => backend.Answers.Length == answered + 1, "the notification's dismissal");
        Assert.Equal(WatchInteractionsRequestUpdate.KindOneofCase.Complete, backend.Answers[^1].KindCase);
        CompleteInteraction(backend, window, 4);
        Assert.Empty(backend.Errors);
    }

    /// <summary>A prompt the AppHost shows (a real AppHost's own, as the development certificate's notification is)
    /// never keeps the main window open: the window's close closes it with it, and ends the AppHost as Stop
    /// would.</summary>
    private static void A_prompt_the_AppHost_shows_closes_with_the_window_whose_close_ends_the_AppHost(AspireInteractionHost backend, MainWindow window)
    {
        int host = Assert.Single(window.AspireRuntime.Apps).ProcessId!.Value;
        backend.Push(new WatchInteractionsResponseUpdate
        {
            InteractionId = 7,
            Title = "No trusted development certificate",
            MessageBox = new InteractionMessageBox { Intent = MessageIntent.Warning },
        });
        Interaction(window, "No trusted development certificate");
        window.Close();
        Assert.False(window.IsVisible, "The AppHost's prompt kept the window open as it was closed");
        Assert.True(window.Ended is not null, "The window's close did not end what its folder runs");
        Ui.WaitFor(() => !Processes.IsRunning(host), "the window's close to end the AppHost", TimeSpan.FromSeconds(30));
    }

    /// <summary>A terminal prompt, which Passenger cannot give, closed by its button, by Escape and by the window's close, each
    /// answered as cancelled for the request it shows last, the connection and the next prompt going on.</summary>
    private static void A_terminal_prompt_closed_any_way_is_answered_cancelled_and_ordinary_prompts_go_on(AspireInteractionHost backend, MainWindow window)
    {
        int id = 900;
        foreach (string close in (string[])["button", "escape", "window"])
        {
            WatchInteractionsResponseUpdate update = new()
            {
                InteractionId = id,
                Title = $"Open a terminal ({close})",
                PrimaryButtonText = "Open terminal",
                PromptTerminal = new InteractionPromptTerminal { TerminalId = "terminal-before" },
            };
            backend.Push(update);
            AspireInteractionDialog terminal = Interaction(window, update.Title);
            Assert.Equal("Close", Ui.WordsOf(terminal.Primary));
            Assert.Contains(terminal.GetVisualDescendants().OfType<TextBlock>(), block =>
                block.Text?.Contains("Terminal interactions are not supported", StringComparison.Ordinal) == true);
            update.PromptTerminal.TerminalId = "terminal-current";
            update.Title = $"Current terminal request ({close})";
            backend.Push(update);
            Ui.WaitFor(() => terminal.Title?.EndsWith(" · " + update.Title, StringComparison.Ordinal) == true,
                "the prompt's newer request");
            int answered = backend.Answers.Length;
            switch (close)
            {
                case "button":
                    Ui.Click(terminal.Primary);
                    break;
                case "escape":
                    Ui.Press(terminal, "ESCAPE");
                    break;
                default:
                    // The system's close, which the headless platform draws no button for.
                    terminal.Close();
                    break;
            }
            Ui.WaitFor(() => backend.Answers.Length == answered + 1, $"the terminal prompt closed by its {close} to be answered");
            WatchInteractionsRequestUpdate rejected = backend.Answers[^1];
            Assert.Equal(id, rejected.InteractionId);
            Assert.Equal(WatchInteractionsRequestUpdate.KindOneofCase.PromptTerminal, rejected.KindCase);
            Assert.Equal("terminal-current", rejected.PromptTerminal.TerminalId);
            Assert.True(rejected.PromptTerminal.HasResult);
            Assert.False(rejected.PromptTerminal.Result);
            Assert.False(backend.Disconnected.Task.IsCompleted, $"Closing a terminal prompt by its {close} ended the connection");
            CompleteInteraction(backend, window, id);
            id++;
        }

        backend.Push(new WatchInteractionsResponseUpdate
        {
            InteractionId = id,
            Title = "Continue normally",
            MessageBox = new InteractionMessageBox { Intent = MessageIntent.Confirmation },
        });
        AspireInteractionDialog ordinary = Interaction(window, "Continue normally");
        int before = backend.Answers.Length;
        Ui.Click(ordinary.Primary);
        Ui.WaitFor(() => backend.Answers.Length == before + 1, "the ordinary prompt's answer");
        Assert.Equal(id, backend.Answers[^1].InteractionId);
        Assert.Equal(WatchInteractionsRequestUpdate.KindOneofCase.MessageBox, backend.Answers[^1].KindCase);
        Assert.True(backend.Answers[^1].MessageBox.Result);
        Assert.False(backend.Disconnected.Task.IsCompleted);
        CompleteInteraction(backend, window, id);
        Assert.Empty(backend.Errors);
    }

    private void A_file_input_the_AppHost_replaces_refuses_the_upload_under_way_and_takes_the_file_chosen_again(AspireInteractionHost backend, MainWindow window)
    {
        int before = backend.Answers.Length;
        backend.Push(FileForm());
        AspireInteractionDialog dialog = Interaction(window, "Upload API settings");
        PickUploadFile(window, dialog, project.Program);
        Ui.PumpUntil(() => backend.FirstUpload.Entered.Task.IsCompleted, "the chosen file's upload to reach the held reply");
        UploadFileChunk[] oldUpload = Assert.Single(backend.Uploads);
        Assert.Equal(3, oldUpload[0].InteractionId);
        Assert.Equal("attachment", oldUpload[0].InputName);
        Assert.Equal(Path.GetFileName(project.Program), oldUpload[0].FileName);
        Assert.Equal(File.ReadAllBytes(project.Program), oldUpload.SelectMany(chunk => chunk.Data.ToByteArray()).ToArray());
        WatchInteractionsResponseUpdate update = FileForm();
        update.Message = "The server replaced this file input";
        backend.Push(update);
        Ui.PumpUntil(() => dialog.GetVisualDescendants().OfType<TextBlock>().Any(block => block.Text == update.Message),
            "the replaced file input while the first upload is held");
        Assert.Same(window, dialog.Owner);
        backend.FirstUpload.Release.TrySetResult();
        Ui.WaitFor(() => dialog.Problem.IsEffectivelyVisible && dialog.Problem.Text!.Contains("Choose the file again", StringComparison.Ordinal),
            "the dialog to refuse the upload made for the input replaced");
        Ui.Click(dialog.Primary);
        Ui.WaitFor(() => backend.Answers.Length == before + 1, "the answer with no file");
        WatchInteractionsRequestUpdate rejected = backend.Answers[^1];
        Assert.Equal(string.Empty, Assert.Single(rejected.InputsDialog.InputItems).Value);
        Assert.DoesNotContain("stale-file-id", rejected.ToString(), StringComparison.Ordinal);

        PickUploadFile(window, dialog, project.ProjectFile);
        Ui.WaitFor(() => Equals(((Button)dialog.InputControls["attachment"]).Content, AspireWords.FilesUploaded(1).Shown), "the second upload to finish");
        Assert.Equal(2, backend.Uploads.Length);
        Assert.Equal(File.ReadAllBytes(project.ProjectFile), backend.Uploads[1].SelectMany(chunk => chunk.Data.ToByteArray()).ToArray());
        Ui.Click(dialog.Primary);
        Ui.WaitFor(() => backend.Answers.Length == before + 2, "the answer with the file chosen again");
        Assert.False(backend.Answers[^1].ResponseUpdate);
        string value = Assert.Single(backend.Answers[^1].InputsDialog.InputItems).Value;
        using JsonDocument references = JsonDocument.Parse(value);
        JsonElement reference = Assert.Single(references.RootElement.EnumerateArray());
        Assert.Equal("current-file-id", reference.GetProperty("Id").GetString());
        Assert.Equal(Path.GetFileName(project.ProjectFile), reference.GetProperty("Name").GetString());
        Assert.DoesNotContain("stale-file-id", backend.Answers[^1].ToString(), StringComparison.Ordinal);
        CompleteInteraction(backend, window, 3);
        Assert.Empty(backend.Errors);

        static WatchInteractionsResponseUpdate FileForm() => new()
        {
            InteractionId = 3,
            Title = "Upload API settings",
            InputsDialog = new InteractionInputsDialog
            {
                InputItems = { new InteractionInput { Name = "attachment", Label = "Settings file", InputType = InputType.File } },
            },
        };
    }

    /// <summary>Discover asks the window's aspire CLI (a stand-in's, <see cref="MainWindow.AspireCliFrom"/>) its version first:
    /// of a supported line from its least release on (<see cref="AspireVersions"/>), any patch or minor, it lists the AppHosts
    /// the CLI finds; below a line's least, or of a line none supports, it says why and lists none.</summary>
    private void Discover_takes_a_CLI_of_a_supported_line_from_its_least_release_and_says_why_it_will_not_take_another(string folder, MainWindow window)
    {
        File.WriteAllText(Path.Combine(folder, "ps.json"), JsonSerializer.Serialize(new[]
        {
            new { appHostPath = PathNames.Canonical(project.ProjectFile), appHostPid = Environment.ProcessId, status = "Running" },
        }));
        // Each line's least, a patch and a minor past it; the release before a line's least; and the line after one none supports.
        List<(Version Version, Passenger.Core.Words? Refusal)> asked = [];
        foreach ((int line, Version? from) in AspireVersions.Lines)
        {
            Version least = from ?? new Version(line, 0, 0);
            asked.AddRange([(least, null), (new Version(line, least.Minor, least.Build + 3), null), (new Version(line, least.Minor + 1, 0), null)]);
            if (from is { Minor: > 0 })
            {
                Version older = new(line, from.Minor - 1, 4);
                asked.Add((older, AspireWords.CliTooOld(Passenger.Core.Words.Verbatim(older.ToString()), Passenger.Core.Words.Verbatim(from.ToString()))));
            }
            if (AspireVersions.Lines.All(other => other.Line != line + 1))
            {
                Version newer = new(line + 1, 0, 0);
                asked.Add((newer, AspireWords.CliUnverifiedMajor(Passenger.Core.Words.Verbatim(newer.ToString()), AspireVersions.Supported)));
            }
        }
        foreach ((Version version, Passenger.Core.Words? refusal) in asked)
        {
            File.WriteAllText(Path.Combine(folder, "version"), version + "\n");
            FindAction(window, "Discover Aspire AppHosts");
            Ui.WaitFor(() => refusal is null
                ? window.Aspire.Apps.Any(app => PathNames.Same(app.AppHostPath, PathNames.Canonical(project.ProjectFile)))
                : window.Aspire.Status.Shown.Contains(refusal.Shown, StringComparison.Ordinal) && window.AspireWindow.AppSelector.Items.Count == 0,
                $"Discover with aspire {version} ({window.Aspire.Status})");
        }
    }

    /// <summary>An AppHost the window did not start is read through the CLI: its addresses shown without the credentials or
    /// query keys they carried, one that is no web address not offered at all, and the CLI's failure said with its secrets
    /// masked.</summary>
    private void An_AppHost_read_through_the_CLI_shows_its_addresses_without_credentials_and_its_failure_masked(string folder, MainWindow window)
    {
        File.WriteAllText(Path.Combine(folder, "version"), "13.6.3\n");
        File.WriteAllText(Path.Combine(folder, "ps.json"), JsonSerializer.Serialize(new[]
        {
            new { appHostPath = PathNames.Canonical(project.ProjectFile), appHostPid = Environment.ProcessId, status = "Running" },
        }));
        File.WriteAllText(Path.Combine(folder, "resources.json"), JsonSerializer.Serialize(new
        {
            resources = new[]
            {
                new
                {
                    name = "api",
                    displayName = "api",
                    state = "Running",
                    healthStatus = "Healthy",
                    properties = new { },
                    environment = new { },
                    commands = new { },
                    urls = new[] { new { url = "http://user:password@localhost:8080/?api_key=private&view=1" }, new { url = "javascript:alert(1)" } },
                },
            },
        }));
        FindAction(window, "Discover Aspire AppHosts");
        Ui.WaitFor(() => window.AspireWindow.AppSelector.Items.Count == 1, $"the CLI's AppHost ({window.Aspire.Status})");
        ComboBox chooser = window.AspireWindow.AppSelector;
        Ui.Click(chooser);
        Ui.Press(window, "HOME");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => window.Aspire.ResourceSnapshots.Any(resource => resource.DisplayName == "api"), $"the CLI's resource ({window.Aspire.Status})");
        FindAction(window, "Show Aspire Resources");
        string[] Tips() => [.. window.AspireWindow.ResourceList.GetVisualDescendants().OfType<Button>().Select(button => ToolTip.GetTip(button) as string).OfType<string>()];
        Ui.WaitFor(() => Tips().Any(tip => tip.TrimEnd('/') == "http://localhost:8080/?view=1"), $"the resource's address as a link ({string.Join(", ", Tips())})");
        string[] tips = Tips();
        Assert.DoesNotContain(tips, tip => tip.Contains("password", StringComparison.Ordinal) || tip.Contains("private", StringComparison.Ordinal)
            || tip.StartsWith("javascript", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("password", window.Aspire.ResourceSnapshots.Single().Data.GetRawText(), StringComparison.Ordinal);

        File.WriteAllText(Path.Combine(folder, "failure"), "Configuration failed: Password=synthetic-password; Authorization=Bearer synthetic-token");
        FindAction(window, "Refresh Aspire Resources");
        Ui.WaitFor(() => window.Aspire.Status.Shown.Contains("Configuration failed", StringComparison.Ordinal), $"the CLI's failure said ({window.Aspire.Status})");
        Assert.DoesNotContain("synthetic-password", window.Aspire.Status.Shown, StringComparison.Ordinal);
        Assert.DoesNotContain("synthetic-token", window.Aspire.Status.Shown, StringComparison.Ordinal);
    }

    /// <summary>A .NET service of an AppHost that runs outside Passenger (aspire start's, which the CLI lists) is attached to
    /// as it runs, never restarted: Attach to Service attaches the debugger to the program its AppHost says it runs as, its
    /// session named for the resource and its AppHost, where Debug, Run without Debugger and Profile say Passenger does not
    /// run the AppHost; and a Go program it runs is refused all four, saying Passenger has no Go debugger.</summary>
    private void A_NET_service_of_an_AppHost_run_outside_Passenger_is_attached_to_as_it_runs_and_a_Go_program_is_refused_saying_why(string folder, MainWindow window)
    {
        project.BuildApi();
        string pidFile = Path.Combine(folder, "api.pid");
        System.Diagnostics.ProcessStartInfo start = ChildProcesses.DotnetCommand([Path.Combine(project.PathOf(StandInAppHost.Api), "bin", "Debug", TestProjects.Framework, $"{StandInAppHost.Api}.dll")]);
        start.Environment["STAND_IN_PID_FILE"] = pidFile;
        using System.Diagnostics.Process api = ChildProcesses.Start(start);
        try
        {
            Ui.WaitFor(() => File.Exists(pidFile), "the service run outside Passenger to say it is up");
            File.WriteAllText(Path.Combine(folder, "version"), "17.0.0\n");
            File.WriteAllText(Path.Combine(folder, "ps.json"), JsonSerializer.Serialize(new[]
            {
                new { appHostPath = PathNames.Canonical(project.ProjectFile), appHostPid = Environment.ProcessId, status = "Running" },
            }));
            JsonObject Resource(string name, string type, string program, int processId, string? source) => new()
            {
                ["name"] = $"{name}-x1y2z3", ["displayName"] = name, ["resourceType"] = type, ["state"] = AspireStates.Running, ["source"] = source,
                ["properties"] = new JsonObject { ["executable.path"] = program, ["executable.pid"] = processId },
                ["environment"] = new JsonObject(), ["commands"] = new JsonObject(),
            };
            File.WriteAllText(Path.Combine(folder, "resources.json"), new JsonObject
            {
                ["resources"] = new JsonArray(Resource("api", "Project", "dotnet", api.Id, PathNames.Canonical(project.ApiProject)),
                    Resource("goapi", "Executable", "/usr/local/go/bin/go", api.Id, null)),
            }.ToJsonString());
            FindAction(window, "Discover Aspire AppHosts");
            Ui.WaitFor(() => window.AspireWindow.AppSelector.Items.Count == 1, $"the AppHost the CLI lists ({window.Aspire.Status})");
            Ui.Click(window.AspireWindow.AppSelector);
            Ui.Press(window, "HOME");
            Ui.Press(window, "ENTER");
            FindAction(window, "Show Aspire Resources");
            Ui.WaitFor(() => window.Aspire.Rows.Count == 2, $"the service's and the Go program's rows ({window.Aspire.Status})");
            string[] services = ["Debug Service", "Attach to Service", "Run Service without Debugger", "Profile Service"];
            foreach ((string name, Func<string, string?> said) in (ReadOnlySpan<(string, Func<string, string?>)>)[
                ("goapi", _ => Refusals.NoGoDebugger("goapi").Shown),
                ("api", service => service == "Attach to Service" ? null
                    : $"Passenger does not run {StandInAppHost.Name}: Run, Debug or Profile its configuration first, or Attach to Service debugs api as it runs")])
            {
                ContextMenu menu = RowMenu(window, name);
                foreach (MenuItem item in menu.Items.OfType<MenuItem>().Where(item => services.Contains(item.Header as string)))
                {
                    string? why = said((string)item.Header!);
                    Assert.True(item.IsEnabled == (why is null) && Equals(ToolTip.GetTip(item), why),
                        $"{item.Header} on {name} was {(item.IsEnabled ? "enabled" : "greyed")} saying [{ToolTip.GetTip(item)}], where a person must read [{why ?? "nothing: it runs"}]");
                }
                menu.Close();
                Ui.Settle();
            }

            Ui.Choose(RowMenu(window, "api"), "Attach to Service");
            string session = $"api of {StandInAppHost.Name}";
            Ui.WaitFor(() => window.Debugger.SessionNamed(session) is { State: Passenger.App.Debugging.DebugState.Running or Passenger.App.Debugging.DebugState.Paused }, $"the debugger attached to the service as it runs ({window.Status})",
                TimeSpan.FromMinutes(1));
            Assert.True(DotnetProcesses.Runs(api), "Attaching to the service ended it, where it must run on");
            Assert.Null(Ui.Await(window.Debugger.DetachAsync(window.Debugger.SessionNamed(session)), "the debugger to let the service go"));
            Assert.True(DotnetProcesses.Runs(api), "Letting the service go ended it, where it must run on");
        }
        finally
        {
            ChildProcesses.Kill(api);
        }
    }

    /// <summary>An AppHost of another language (a Go AppHost, as its aspire.config.json names it) has its configuration as its
    /// file comes after the config, and Debug runs it as aspire run starts it, through the window's aspire CLI in its folder with the IDE's
    /// debug session and the environment its config's https profile gives; the .NET service its orchestrator asks the IDE to
    /// start runs debugged, and an edit made as it runs reaches it through Hot Reload, as a C# AppHost's service's does; the
    /// Aspire window says what Aspire's code help gives a Go AppHost. The stand-in CLI runs the stand-in AppHost, built here.</summary>
    private void A_Go_AppHost_runs_through_the_aspire_CLI_and_its_NET_service_is_debugged_and_takes_Hot_Reload()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in aspire CLI is a shell script, and Windows runs no shell script as a program");
        project.Reset();
        project.BuildApi();
        ChildResult built = Ui.Await(ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", PathNames.Canonical(project.ProjectFile), "-nologo", "-v:q"]),
            limit: TimeSpan.FromMinutes(3).Scaled()), "the stand-in AppHost's build");
        Assert.True(built.Succeeded, $"The stand-in AppHost did not build: {built.Output}{built.Error}");
        string appHost = Path.Combine(PathNames.Canonical(project.Folder), "GoHost", "apphost.go");
        File.Delete(project.KeyFile);
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        TestFolders.Write(project.Folder, "GoHost/aspire.config.json", JsonSerializer.Serialize(new
        {
            appHost = new { path = "apphost.go", language = "go" },
            profiles = new Dictionary<string, object>
            {
                ["http"] = new { environmentVariables = new Dictionary<string, string> { ["PASSENGER_STAND_IN_KEY"] = "not this profile" } },
                ["https"] = new
                {
                    environmentVariables = new Dictionary<string, string>
                    {
                        ["PASSENGER_STAND_IN_KEY"] = project.KeyFile,
                        [AspireVariables.AllowUnsecuredTransport] = "true",
                        [AspireVariables.ResourceServiceEndpoint] = backend.Endpoint.AbsoluteUri,
                    },
                },
            },
        }));
        string cli = StandInCli();
        string program = Path.Combine(project.PathOf(StandInAppHost.Name), "bin", "Debug", TestProjects.Framework, $"{StandInAppHost.Name}.dll");
        File.WriteAllText(cli, $"#!/bin/sh\nprintf '%s\\n' \"$PWD\" \"$@\" > \"$(dirname \"$0\")/ran\"\nexec '{Dotnet.Host()}' '{program}'\n");
        MainWindow window = new() { Width = 1200, Height = 800, Autosaves = false, WarmServer = project.Server, AspireCliFrom = cli };
        System.Net.WebSockets.ClientWebSocket? started = null;
        try
        {
            window.Show();
            window.OpenFolder(project.Folder);
            Ui.WaitFor(() => window.CSharpService is { IsReady: true }, $"the language server to load the projects ({window.CSharpService?.State})", TimeSpan.FromMinutes(3));
            Ui.Await(window.Session.AspireFiles.Read, "the folder's first read for its AppHosts");
            Ui.Settle();
            Assert.False(window.Configurations.Any(configuration => PathNames.Same(configuration.Project, appHost)), "The Go AppHost was configured before its file was there");
            TestFolders.Write(project.Folder, "GoHost/apphost.go", "package main\n\nfunc main() {}\n");
            Ui.WaitFor(() => window.Configurations.Any(configuration => configuration.Aspire && PathNames.Same(configuration.Project, appHost)),
                "the Go AppHost's Aspire configuration as its file comes after the aspire.config.json naming it");
            Assert.True(window.SelectConfiguration(window.Configurations.First(configuration => PathNames.Same(configuration.Project, appHost)).Name));
            window.ApplySettings(window.Settings with { HotReload = true });
            Ui.Run(window, AppActions.Debug);
            Ui.WaitFor(() => backend.Connected.Task.IsCompleted && window.AspireRuntime.Apps.Count == 1, $"the Go AppHost to come up through the aspire CLI ({window.Status}){project.StartSaid()}");
            Assert.Equal([Path.GetDirectoryName(appHost)!, "run", "--apphost", appHost, "--non-interactive", "--nologo"],
                File.ReadAllLines(Path.Combine(Path.GetDirectoryName(cli)!, "ran")).Select((line, index) => index == 0 ? PathNames.Canonical(line) : line));
            string helpNote = Passenger.App.Aspire.AspireWords.CodeHelpOfLanguage(string.Empty, "Go").English;
            Ui.WaitFor(() => window.Aspire.Status.English.EndsWith(helpNote, StringComparison.Ordinal),
                () => $"the Aspire window to say what Aspire's code help gives a Go AppHost beside its resources, not \"{window.Aspire.Status.English}\"");

            (started, System.Net.HttpStatusCode answer) = project.AskToStartApi("apiservice", "Debug");
            Assert.True((int)answer is >= 200 and < 300, $"The IDE refused the Go AppHost's .NET service: {answer} ({window.Status})");
            Ui.WaitFor(() => window.AspireRuntime.Apps.Single().Services.SingleOrDefault() is { ProcessId: > 0, DebugTab.IsLive: true },
                $"the Go AppHost's .NET service debugged from its start ({window.Status})", TimeSpan.FromMinutes(1));
            Assert.Null(window.OpenFile(project.PathOf($"{StandInAppHost.Api}/Program.cs")));
            Typing.Replace(window, "\"The stand-in API is up\"", "\"The stand-in API is up, edited\"");
            Ui.Run(window, AppActions.ApplyHotReloadChanges);
            Ui.WaitFor(() => window.Actions.Work.Of(AppActions.ApplyHotReloadChanges) is null, $"Apply Hot Reload Changes to end ({window.Status})", TimeSpan.FromMinutes(2));
            Assert.True(window.Debugger.LastApplied?.Result == Passenger.App.Debugging.HotReloadResult.Applied,
                $"The edit did not reach the Go AppHost's .NET service: {window.Debugger.LastApplied?.Said}");
            Assert.Empty(backend.Errors);
        }
        finally
        {
            window.Close();
            started?.Dispose();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>A stand-in aspire CLI in a folder of the test's: its version, ps and describe answers files beside it, and a
    /// failure file, when there is one, its error and exit code 9.</summary>
    private static string StandInCli()
    {
        string folder = TestFolders.Create("aspire-cli-");
        string cli = Path.Combine(folder, "aspire");
        File.WriteAllText(cli, "#!/bin/sh\nhere=$(dirname \"$0\")\nif [ \"$1\" = --version ]; then cat \"$here/version\"; exit 0; fi\n"
            + "if [ \"$1\" = ps ]; then cat \"$here/ps.json\"; exit 0; fi\n"
            + "if [ -f \"$here/failure\" ]; then cat \"$here/failure\" >&2; exit 9; fi\ncat \"$here/resources.json\"\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(cli, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        return cli;
    }

    /// <summary>A window on the stand-in AppHost's folder that runs the given aspire CLI for AppHosts it did not start; no C#
    /// language server.</summary>
    private MainWindow OpenWithCli(string cli)
    {
        MainWindow window = new() { Width = 1200, Height = 800, Autosaves = false, WarmServer = project.Server, StartsLanguageServer = false, AspireCliFrom = cli };
        window.Show();
        window.OpenFolder(project.Folder);
        Ui.Settle();
        return window;
    }

    /// <summary>A folder's projects kept by a Passenger from before evaluations said which are AppHosts (the cache's version 5,
    /// whose entries say nothing of it) are evaluated again as the folder opens, so its AppHost has its Aspire configuration,
    /// rather than shown as a plain program from the cache until its project changes.</summary>
    private void An_AppHost_an_older_Passenger_kept_as_a_plain_project_opens_with_its_Aspire_configuration()
    {
        project.Reset();
        string state = TestFolders.Create("aspire-state-");
        try
        {
            MainWindow first = Keeping(state);
            try
            {
                Ui.WaitFor(() => first.Configurations.Any(configuration => configuration.Name == StandInAppHost.Configuration),
                    "the stand-in AppHost's Aspire configuration");
            }
            finally
            {
                first.Close();
            }
            string cache = Directory.EnumerateFiles(state, "projectModels.json", SearchOption.AllDirectories).Single();
            JsonObject kept = (JsonObject)JsonNode.Parse(File.ReadAllText(cache))!;
            kept["version"] = 5;
            int told = 0;
            foreach ((string _, JsonNode? entry) in (JsonObject)kept["projects"]!)
            {
                told += ((JsonObject)entry!).Remove("isAspireHost") ? 1 : 0;
            }
            Assert.True(told > 0, $"The kept evaluations never said which project is an AppHost: {File.ReadAllText(cache)[..Math.Min(2000, new FileInfo(cache).Length is var length ? (int)length : 0)]}");
            File.WriteAllText(cache, kept.ToJsonString());

            MainWindow second = Keeping(state);
            try
            {
                Assert.True(second.Session.Models.Evaluations > 0,
                    "A folder whose kept evaluations say nothing of AppHosts was shown from them, its AppHost a plain program until it changes");
                Ui.WaitFor(() => second.Configurations.Any(configuration => configuration.Name == StandInAppHost.Configuration),
                    "the AppHost's Aspire configuration after the older Passenger's evaluations");
            }
            finally
            {
                second.Close();
            }
        }
        finally
        {
            TestFolders.Delete(state);
        }
    }

    /// <summary>A window on the stand-in AppHost's folder that keeps its state, the folder's projects' evaluations among it, in a
    /// state folder of the test's, once every project is evaluated; no C# language server.</summary>
    private MainWindow Keeping(string state)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = state, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(project.Folder);
        Ui.WaitFor(() => window.Session.Models.IsComplete, "every project's evaluation");
        Ui.Settle();
        return window;
    }

    /// <summary>The container engine stopping while an AppHost runs (Docker Desktop quit) is said where a container run
    /// says it, in the same words: the status bar, whose click starts Docker Desktop where it is installed (never
    /// clicked here), and Problems' Containers tab, which empties as the engine comes back; an engine with no Compose
    /// serves the run, which needs none. A stand-in engine stops and starts, never Docker Desktop.</summary>
    private static void A_container_engine_that_stops_while_an_AppHost_runs_is_said_in_the_status_bar_and_Problems_as_for_a_container_run(AspireInteractionHost backend, MainWindow window, string state)
    {
        Ui.Run(window, AppActions.RunProgram);
        Ui.WaitFor(() => backend.Connected.Task.IsCompleted && window.AspireRuntime.Apps.Count == 1,
            $"the window to connect to the stand-in AppHost's resource service ({window.Status})");
        Assert.Empty(window.BottomPanel.Problems.ContainerProblems);

        File.WriteAllText(state, "down");
        const string Down = "Docker isn't running (context stand-in)";
        Ui.WaitFor(() => window.BottomPanel.Problems.ContainerProblems.Any(problem => problem.Message.StartsWith(Down, StringComparison.Ordinal)),
            "the stopped engine listed in Problems' Containers tab", TimeSpan.FromMinutes(1));
        Assert.StartsWith(Down, window.Status, StringComparison.Ordinal);
        Assert.Equal(Passenger.App.Containers.EngineState.DesktopApp is null ? "see it in Problems, Containers" : "start Docker Desktop", window.StatusPlace?.Name.English);
        Assert.Single(window.BottomPanel.Problems.ContainerProblems);

        File.WriteAllText(state, "up");
        Ui.WaitFor(() => window.BottomPanel.Problems.ContainerProblems.Count == 0, "Problems' Containers tab emptied as the engine came back",
            TimeSpan.FromMinutes(1));
    }

    /// <summary>An engine already down as an AppHost starts is said once, as the run begins: its events ending later, as a
    /// slow CLI ends them, find it as it was and leave the status bar to the run's own words. A stand-in engine is held
    /// down, its events let end once the run has said it runs.</summary>
    private static void An_engine_down_as_an_AppHost_starts_is_said_once_and_its_events_ending_leave_the_runs_own_words(MainWindow window, string engineFolder, string state)
    {
        string calls = Path.Combine(engineFolder, "calls");
        File.WriteAllText(state, "held");
        File.WriteAllText(calls, string.Empty);
        string config = StandInAppHost.Configuration;
        Ui.Launched(window, window.RunAsync(), "the stand-in AppHost to come up");
        const string Down = "Docker isn't running (context stand-in)";
        Assert.StartsWith(Down, Assert.Single(window.BottomPanel.Problems.ContainerProblems).Message, StringComparison.Ordinal);
        Ui.WaitFor(() => File.ReadAllLines(calls).Contains("events"), "the run to follow the engine's events");
        Assert.Equal($"Running {config}", window.Status);

        File.WriteAllText(state, "down");
        Ui.WaitFor(() => File.ReadAllLines(calls).SkipWhile(call => call != "events-ended").Contains("version"),
            "the engine asked again as its events ended");
        Ui.Settle();
        Assert.Equal($"Running {config}", window.Status);
        Assert.StartsWith(Down, Assert.Single(window.BottomPanel.Problems.ContainerProblems).Message, StringComparison.Ordinal);
    }

    /// <summary>The Containers window's AppHost row has a merged Log and Stats over its containers: their lines each
    /// under its container's name, a toggle each, one turned off leaving its lines out, and each container's numbers a row of
    /// the Stats table, a reading changing its own row. A stand-in engine lists the two containers the stand-in AppHost's resources
    /// name (kept ones, which the run never takes down), their logs and stats what it echoes.</summary>
    private void The_Containers_windows_AppHost_row_merges_its_containers_logs_and_stats()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in engine is a shell script");
        project.Reset();
        const string Cache = "5a5d0c0ffee6";
        const string Queue = "5a5d0c0ffee7";
        static string Listed(string id, string name) =>
            $$"""{"ID":"{{id}}","Names":"{{name}}","Image":"redis:7","State":"running","Status":"Up 1 minute","Ports":"","Labels":"com.microsoft.developer.usvc-dev.uid=x"}""";
        static string Numbers(string id, string name, string cpu = "1.50%") =>
            $$"""{"Container":"{{id}}","Name":"{{name}}","CPUPerc":"{{cpu}}","MemPerc":"2.00%","MemUsage":"10MiB / 1GiB","NetIO":"1kB / 2kB","BlockIO":"0B / 0B","PIDs":"3"}""";
        (string cli, _) = ContainersTests.StandInEngine(TestFolders.Create("aspire-host-log-"), up: true,
            logs: "for word in \"$@\"; do last=$word; done; echo \"hello from $last\"; sleep 600",
            stats: $"echo '{Numbers(Cache, "cache-abc")}'; echo '{Numbers(Queue, "queue-def")}'; sleep 1; echo '{Numbers(Cache, "cache-abc", "4.25%")}'; sleep 600",
            more: [Listed(Cache, "cache-abc"), Listed(Queue, "queue-def")]);
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        foreach ((string name, string id) in (ReadOnlySpan<(string, string)>)[("cache-abc", Cache), ("queue-def", Queue)])
        {
            backend.PushResource(new Resource
            {
                Name = name, DisplayName = name[..name.IndexOf('-')], Uid = name, ResourceType = "Container", State = "Running",
                Properties =
                {
                    new ResourceProperty { Name = "container.id", Value = Google.Protobuf.WellKnownTypes.Value.ForString(id + new string('0', 52)) },
                    new ResourceProperty { Name = "container.lifetime", Value = Google.Protobuf.WellKnownTypes.Value.ForString("Persistent") },
                },
            });
        }
        project.Serve(backend);
        MainWindow window = new()
        {
            Width = 1200, Height = 800, Autosaves = false, WarmServer = project.Server, StartsLanguageServer = false,
            Engine = new Passenger.App.Containers.ContainerEngine(cli: cli),
        };
        window.Show();
        window.OpenFolder(project.Folder);
        Ui.Settle();
        try
        {
            Ui.WaitFor(() => window.Configurations.Any(configuration => configuration.Name == StandInAppHost.Configuration), "the stand-in AppHost's Aspire configuration");
            Assert.True(window.SelectConfiguration(StandInAppHost.Configuration));
            Ui.Run(window, AppActions.RunProgram);
            Ui.WaitFor(() => backend.Connected.Task.IsCompleted && window.AspireRuntime.Apps.Count == 1, $"the stand-in AppHost's start ({window.Status})");
            window.ShowToolWindow(ToolWindowIds.Containers);
            Ui.Settle();
            Passenger.App.Containers.ContainersView view = window.ContainersWindow;
            Ui.WaitFor(() => view.Rows.Any(row => row.Kind == Passenger.App.Containers.ContainerRowKind.AppHost && row.Containers.Count == 2),
                $"the AppHost's row over its two containers, not [{string.Join(", ", view.Rows.Select(row => $"{row.Kind} {row.Label}"))}]");
            Ui.Click(view.GetVisualDescendants().OfType<Passenger.App.ToolWindows.RunRowView>().Single(row => row.Shown?.Label.English == StandInAppHost.Configuration)
                .GetVisualDescendants().OfType<TextBlock>().First(text => text.Text == StandInAppHost.Configuration));
            Assert.Equal(Passenger.App.Containers.ContainerRowKind.AppHost, view.Chosen?.Kind);

            Assert.Equal("Log", view.ShownTab);
            string Shown()
            {
                view.Log.Console.Flush();
                return view.Log.Console.Document.Snapshot.ToString();
            }
            Ui.WaitFor(() => Shown().Contains($"[cache-abc] hello from {Cache}", StringComparison.Ordinal)
                && Shown().Contains($"[queue-def] hello from {Queue}", StringComparison.Ordinal), $"both containers' lines merged, not [{Shown()}]");
            Assert.Equal(["cache-abc", "queue-def"], view.Log.ServiceToggles.Select(toggle => (string?)toggle.Content));
            Ui.Click(view.Log.ServiceToggles.Single(toggle => Equals(toggle.Content, "queue-def")));
            Ui.WaitFor(() => Shown().Contains($"[cache-abc] hello from {Cache}", StringComparison.Ordinal) && !Shown().Contains("[queue-def]", StringComparison.Ordinal),
                $"the queue's lines left out once its toggle is off, not [{Shown()}]");

            Ui.Click(view.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Single(tab => tab.Name == "containersStatsTab"));
            Ui.WaitFor(() => view.Stats.Latest.Count == 2, $"both containers' numbers, not [{string.Join(", ", view.Stats.Latest.Select(sample => sample.Name))}] ({view.Stats.Said})");
            Assert.Equal(["cache-abc", "queue-def"], view.Stats.Latest.Select(sample => sample.Name).Order(StringComparer.Ordinal));
            // The table grid's rows: the sum's, then each container's by name, the cache's second reading taken into its own.
            Passenger.App.Tables.Table? table = null;
            string[] Rows() => (table = view.Stats.Table.Table) is { } shown ? [.. Enumerable.Range(0, shown.RowCount).Select(row => shown.Cell(row, 0))] : [];
            string[] rows = [Passenger.App.Containers.ContainerWords.StatsAll.Shown, "cache-abc", "queue-def"];
            Ui.WaitFor(() => Rows().SequenceEqual(rows) && table!.Cell(1, 1) == Passenger.Core.Numbers.Percent(4.25, 2).Shown,
                () => $"the cache's second reading in its own row, not {string.Join(" | ", Rows().Select((name, row) => $"{name} {table?.Cell(row, 1)}"))}");
            Assert.Empty(backend.Errors);
        }
        finally
        {
            window.Close();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>An AppHost told WSL Containers (ASPIRE_CONTAINER_RUNTIME=wslc), or on Windows told no runtime, on a machine
    /// whose docker finds no engine has its orchestrator's session container found through wslc, recorded as that
    /// runtime's, listed under its AppHost in the Containers window with its Details read there and its events followed, and
    /// Stop takes it and its session network down through wslc, every call one wslc's parser takes. A stand-in wslc, written
    /// from WSL's own source, answers as its CLI does; only a real one says how Aspire's orchestrator and WSL's session take it.</summary>
    private void An_AppHost_told_WSL_Containers_has_its_session_container_found_listed_followed_and_taken_down_through_wslc()
    {
        project.Reset();
        string folder = TestFolders.Create("aspire-wslc-");
        const string Network = "aspire-session-network-5a5d0c0f-cache";
        WslcStandIn wslc = WslcStandIn.Write(folder, "5a5d0c0ffee8" + new string('0', 52), "cache-wslc", Network);
        string? path = Environment.GetEnvironmentVariable("PATH");
        Environment.SetEnvironmentVariable("PATH", folder + Path.PathSeparator + path);
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        backend.PushResource(new Resource
        {
            Name = "cache-wslc", DisplayName = "cache", Uid = "cache-wslc", ResourceType = "Container", State = "Running",
            Properties =
            {
                new ResourceProperty { Name = "container.id", Value = Google.Protobuf.WellKnownTypes.Value.ForString(wslc.Id) },
                new ResourceProperty { Name = "container.lifetime", Value = Google.Protobuf.WellKnownTypes.Value.ForString("Session") },
            },
        });
        // Told nothing, an AppHost's orchestrator runs on WSL Containers on Windows where it finds no Docker or Podman.
        project.Serve(backend, runtime: OperatingSystem.IsWindows() ? null : Passenger.App.Containers.ContainerEngine.Wslc);
        MainWindow window = new()
        {
            Width = 1200, Height = 800, Autosaves = false, WarmServer = project.Server, StartsLanguageServer = false,
            Engine = new Passenger.App.Containers.ContainerEngine(search: false),
        };
        window.Show();
        window.OpenFolder(project.Folder);
        Ui.Settle();
        try
        {
            Ui.WaitFor(() => window.Configurations.Any(configuration => configuration.Name == StandInAppHost.Configuration), "the stand-in AppHost's Aspire configuration");
            Assert.True(window.SelectConfiguration(StandInAppHost.Configuration));
            Ui.Run(window, AppActions.RunProgram);
            Ui.WaitFor(() => backend.Connected.Task.IsCompleted && window.AspireRuntime.Apps.Count == 1, $"the stand-in AppHost's start ({window.Status})");
            string record = Path.Combine(window.StateFolder, "aspire-containers", "ownership.json");
            Ui.WaitFor(() => File.Exists(record) && Ui.Shared(record).Contains(wslc.Id, StringComparison.Ordinal),
                () => $"the session container recorded on WSL Containers (wslc was asked: {string.Join("; ", wslc.Calls)})");
            using (JsonDocument recorded = JsonDocument.Parse(Ui.Shared(record)))
            {
                JsonElement entry = Assert.Single(recorded.RootElement.GetProperty("entries").EnumerateArray(), entry => entry.GetProperty("id").GetString() == wslc.Id);
                Assert.True(entry.TryGetProperty("runtime", out JsonElement runtime) && runtime.GetString() == Passenger.App.Containers.ContainerEngine.Wslc
                    && entry.TryGetProperty("network", out JsonElement network) && network.GetString() == Network,
                    $"The session container was not recorded as on WSL Containers with its session network: {entry}");
            }

            window.ShowToolWindow(ToolWindowIds.Containers);
            Passenger.App.Containers.ContainersView view = window.ContainersWindow;
            Ui.WaitFor(() => view.Rows.Any(row => row.Kind == Passenger.App.Containers.ContainerRowKind.AppHost && row.Containers.Count == 1),
                $"the AppHost's row over its container on WSL Containers, not [{string.Join(", ", view.Rows.Select(row => $"{row.Kind} {row.Label}"))}]");
            Passenger.App.Containers.ContainerInfo listed = view.Rows.Single(row => row.Kind == Passenger.App.Containers.ContainerRowKind.AppHost).Containers.Single();
            Assert.True(listed.Engine is { } engine && engine.Cli == wslc.Cli && engine.Known is { IsWslc: true, EngineName: Passenger.App.Containers.ContainerEngine.WslContainers },
                $"{listed.Name} is not read from WSL Containers ({listed.Engine?.Cli})");
            Assert.True(view.Choose(row => row.Container is { } container && Passenger.App.Containers.ContainerRow.SameId(wslc.Id, container.Id)), "The session container's row");
            Ui.Settle();
            view.ShowTab("Details");
            Ui.WaitFor(() => view.Details.Details?.Id == wslc.Id, "the session container's Details, read through wslc");
            Ui.WaitFor(() => wslc.Calls.Contains("events --format json"), () => $"the Containers window to follow wslc's events (wslc was asked: {string.Join("; ", wslc.Calls)})");

            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => window.AspireRuntime.Apps.Count == 0, "Stop to end the AppHost", TimeSpan.FromMinutes(1));
            Ui.WaitFor(() => !wslc.Holds && !wslc.HoldsNetwork, () => $"Stop to take the session container and its network down through wslc (it was asked: {string.Join("; ", wslc.Calls)})");
            Assert.Contains($"rm -f {wslc.Id}", wslc.Calls);
            Assert.Contains($"network rm {Network}", wslc.Calls);
            Assert.True(wslc.Refused.Count == 0, $"Passenger asked wslc what its parser refuses: {string.Join("; ", wslc.Refused)}");
            Ui.WaitFor(() => !Ui.Shared(record).Contains(wslc.Id, StringComparison.Ordinal), "the taken-down container let go of in the record");
            Assert.Empty(backend.Errors);
        }
        finally
        {
            Environment.SetEnvironmentVariable("PATH", path);
            wslc.Down();
            window.Close();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
        }
    }

    /// <summary>A window on the stand-in AppHost, run from its Aspire configuration as a person runs it, once the
    /// window has connected to the stand-in resource service its launch profile names; no C# language server, which
    /// nothing here asks.</summary>
    private MainWindow OpenRunning(AspireInteractionHost backend, Uri? dashboard = null, bool launchBrowser = false)
    {
        if (dashboard is null)
        {
            project.Serve(backend);
        }
        else
        {
            project.Serve(backend, dashboard, launchBrowser);
        }
        MainWindow window = project.Open(project.Program, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Configurations.Any(configuration => configuration.Name == StandInAppHost.Configuration),
                "the stand-in AppHost's Aspire configuration");
            Assert.True(window.SelectConfiguration(StandInAppHost.Configuration));
            Ui.Run(window, AppActions.RunProgram);
            Ui.WaitFor(() => backend.Connected.Task.IsCompleted && window.AspireRuntime.Apps.Count == 1,
                $"the window to connect to the stand-in AppHost's resource service ({window.Status})");
            Assert.True(PathNames.Same(PathNames.Canonical(project.ProjectFile), Assert.Single(window.AspireRuntime.Apps).Configuration.Project));
            return window;
        }
        catch
        {
            window.Close();
            Ui.Await(Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
            throw;
        }
    }

    private static string Console(MainWindow window) => window.AspireWindow.Console.Document.Snapshot.ToString();

    /// <summary>Chooses a file for the prompt's file input as a person does in the window's file dialog, which the test
    /// answers for (<see cref="MainWindow.PickFiles"/>): one file, asked for by the input's label.</summary>
    private static void PickUploadFile(MainWindow window, AspireInteractionDialog dialog, string path)
    {
        List<(string Title, bool Several)> asked = [];
        window.PickFiles = (title, _, several) =>
        {
            asked.Add((title.English, several));
            return Task.FromResult<IReadOnlyList<string>>([path]);
        };
        Ui.Click(dialog.InputControls["attachment"], settle: false);
        Ui.PumpUntil(() => asked.Count == 1, "the file input to ask for a file");
        Assert.Equal(("Settings file", false), asked[0]);
    }

    internal static AspireInteractionDialog Interaction(MainWindow window, string title)
    {
        Ui.WaitFor(() => window.OwnedWindows.OfType<AspireInteractionDialog>().Any(dialog => dialog.IsVisible && dialog.Title?.EndsWith(" · " + title, StringComparison.Ordinal) == true),
            $"the AppHost's {title} prompt");
        AspireInteractionDialog dialog = Assert.Single(window.OwnedWindows.OfType<AspireInteractionDialog>(), dialog => dialog.Title?.EndsWith(" · " + title, StringComparison.Ordinal) == true);
        Assert.Same(window, dialog.Owner);
        return DialogButtonsTests.Check(dialog);
    }

    private static void CompleteInteraction(AspireInteractionHost backend, MainWindow window, int id)
    {
        backend.Push(new WatchInteractionsResponseUpdate { InteractionId = id, Complete = new InteractionComplete() });
        Ui.WaitFor(() => !window.OwnedWindows.OfType<AspireInteractionDialog>().Any(dialog => dialog.InteractionId == id),
            "the prompt the AppHost completed to close");
    }

    /// <summary>Select All (the system's command key with A) and typing, pressed without waiting for the window to settle,
    /// since a held answer holds it.</summary>
    private static void ReplaceDuringWork(TopLevel window, string text)
    {
        Ui.Press(window, Ui.Command("A"), settle: false);
        window.KeyTextInput(text);
    }

    private static void ClickConsoleLink(MainWindow window, string text)
    {
        Passenger.Editor.CodeEditor editor = window.AspireWindow.Console.Editor;
        int offset = editor.Document.Snapshot.ToString().IndexOf(text, StringComparison.Ordinal);
        Assert.True(offset >= 0, $"The Aspire console has no {text} link");
        int line = editor.Document.Snapshot.GetLineFromOffset(offset);
        editor.ScrollTo(new Vector(0, Math.Max(0, line * editor.LineHeight - editor.Bounds.Height / 3)));
        Ui.Settle();
        Point at = editor.PointOf(offset) + new Vector(2, editor.LineHeight / 2);
        window.MouseMove(editor.TranslatePoint(at, window)!.Value);
        Ui.WaitFor(() => editor.HoveredLink is { } link && link.Range.Start <= offset && offset < link.Range.End,
            $"the console's link for {text} under the pointer");
        Ui.Click(editor, at);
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

    private static WatchInteractionsResponseUpdate Form(string value) => new()
    {
        InteractionId = 2,
        Title = "API settings",
        InputsDialog = new InteractionInputsDialog
        {
            InputItems = { new InteractionInput { Name = "value", Label = "Value", InputType = InputType.Text, Value = value, UpdateStateOnChange = true } },
        },
    };

    /// <summary>A task's end as a result, which Ui.Await waits for.</summary>
    internal static async Task<bool> Complete(Task task)
    {
        await task;
        return true;
    }
}

/// <summary>What a program's output costs on its way into a console, counted on every thread: the class runs alone, as
/// whatever a class beside the window tests allocates meanwhile would count as the console's.</summary>
[Collection(ProcessAlone.Name)]
public sealed class AspireConsoleBytesTests(StandInAppHost project) : IClassFixture<StandInAppHost>
{
    /// <summary>A program's output costs the same small amount for each line however many come: 10,000 of the AppHost's own
    /// lines through its console allocate no more for each line off the window's thread, where they are read, than
    /// <see cref="PumpBytes"/> over what 1,000 do; and 10,000 from each of its two containers through the Containers
    /// window's merged log, each under its container's name, no more on every thread than <see cref="LineBytes"/>. A
    /// stand-in engine echoes the containers' lines.</summary>
    [AvaloniaFact]
    public void An_AppHosts_console_and_its_containers_merged_log_cost_a_small_constant_for_each_line_however_many_come()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in engine is a shell script");
        project.Reset();
        string program = project.PathOf($"{StandInAppHost.Name}/Program.cs");
        File.WriteAllText(program, File.ReadAllText(program).Replace("Thread.Sleep(Timeout.Infinite);", """
            string asked = keyFile + ".lines";
            while (true)
            {
                if (File.Exists(asked))
                {
                    int count = int.Parse(File.ReadAllText(asked));
                    File.Delete(asked);
                    for (int i = 1; i <= count; i++)
                    {
                        Console.WriteLine($"info: StandIn.AppHost[0] request {i:D6} served in 4 ms by worker {i % 8}");
                    }
                    Console.WriteLine($"wrote {count} lines");
                }
                Thread.Sleep(50);
            }
            """, StringComparison.Ordinal));
        const string Cache = "5a5d0c0ffee6";
        const string Queue = "5a5d0c0ffee7";
        static string Listed(string id, string name) =>
            $$"""{"ID":"{{id}}","Names":"{{name}}","Image":"redis:7","State":"running","Status":"Up 1 minute","Ports":"","Labels":"com.microsoft.developer.usvc-dev.uid=x"}""";
        string engine = TestFolders.Create("aspire-host-lines-");
        File.WriteAllText(Path.Combine(engine, "lines"), "1");
        (string cli, _) = ContainersTests.StandInEngine(engine, up: true,
            logs: """for word in "$@"; do last=$word; done; awk -v n="$(cat "$here/lines")" -v who="$last" 'BEGIN { for (i = 1; i <= n; i++) printf "%s info: request %06d served in 4 ms\n", substr(who, 1, 12), i; printf "%s wrote %d lines\n", substr(who, 1, 12), n }'; sleep 600""",
            more: [Listed(Cache, "cache-abc"), Listed(Queue, "queue-def")]);
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(project.KeyFile), "the stand-in resource service");
        foreach ((string name, string id) in (ReadOnlySpan<(string, string)>)[("cache-abc", Cache), ("queue-def", Queue)])
        {
            backend.PushResource(new Resource
            {
                Name = name, DisplayName = name[..name.IndexOf('-')], Uid = name, ResourceType = "Container", State = "Running",
                Properties =
                {
                    new ResourceProperty { Name = "container.id", Value = Google.Protobuf.WellKnownTypes.Value.ForString(id + new string('0', 52)) },
                    new ResourceProperty { Name = "container.lifetime", Value = Google.Protobuf.WellKnownTypes.Value.ForString("Persistent") },
                },
            });
        }
        project.Serve(backend);
        MainWindow window = new()
        {
            Width = 1200, Height = 800, Autosaves = false, WarmServer = project.Server, StartsLanguageServer = false,
            Engine = new Passenger.App.Containers.ContainerEngine(cli: cli),
        };
        window.Show();
        window.OpenFolder(project.Folder);
        Ui.Settle();
        try
        {
            Ui.WaitFor(() => window.Configurations.Any(configuration => configuration.Name == StandInAppHost.Configuration), "the stand-in AppHost's Aspire configuration");
            Assert.True(window.SelectConfiguration(StandInAppHost.Configuration));
            Ui.Run(window, AppActions.RunProgram);
            Ui.WaitFor(() => backend.Connected.Task.IsCompleted && window.AspireRuntime.Apps.Count == 1, $"the stand-in AppHost's start ({window.Status})");
            AspireAppRun app = window.AspireRuntime.Apps[0];
            (long, long) AppHost(int count) => Streamed(app.Console, [$"wrote {count} lines\n"], () =>
            {
                File.WriteAllText(project.KeyFile + ".lines.part", count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                File.Move(project.KeyFile + ".lines.part", project.KeyFile + ".lines");
            });
            LineCost host = PerLine(AppHost, 1);

            window.ShowToolWindow(ToolWindowIds.Containers);
            Ui.Settle();
            Passenger.App.Containers.ContainersView view = window.ContainersWindow;
            Ui.WaitFor(() => view.Rows.Any(row => row.Kind == Passenger.App.Containers.ContainerRowKind.AppHost && row.Containers.Count == 2),
                $"the AppHost's row over its two containers, not [{string.Join(", ", view.Rows.Select(row => $"{row.Kind} {row.Label}"))}]");
            Ui.Click(view.GetVisualDescendants().OfType<Passenger.App.ToolWindows.RunRowView>().Single(row => row.Shown?.Label.English == StandInAppHost.Configuration)
                .GetVisualDescendants().OfType<TextBlock>().First(text => text.Text == StandInAppHost.Configuration));
            Assert.Equal("Log", view.ShownTab);
            Avalonia.Controls.Primitives.ToggleButton timestamps = view.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Single(button => button.Name == "containerTimestamps");
            // Each streams the containers' logs again from their start, which the stand-in engine echoes as many lines as asked.
            (long, long) Merged(int count) => Streamed(view.Log.Console,
                [$"[cache-abc] {Cache} info: request {count:D6} served in 4 ms\n[", $"[cache-abc] {Cache} wrote {count} lines\n",
                    $"[queue-def] {Queue} info: request {count:D6} served in 4 ms\n[", $"[queue-def] {Queue} wrote {count} lines\n"], () =>
            {
                File.WriteAllText(Path.Combine(engine, "lines"), count.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Ui.Click(timestamps, settle: false);
            });
            LineCost merged = PerLine(Merged, 2);
            TestContext.Current.TestOutputHelper?.WriteLine($"For each line more: the AppHost's console {host}; the merged log {merged}");
            Assert.True(host.Pumps < PumpBytes,
                $"The AppHost's console allocated {host.Pumps:N0} bytes off the window's thread for each line of 10,000 more than of 1,000, as if each read were copied for no one");
            Assert.True(merged.All < LineBytes,
                $"The containers' merged log allocated {merged.All:N0} bytes for each line of 10,000 more than of 1,000, as if each container's lines filled a console of their own");
        }
        finally
        {
            window.Close();
            Ui.Await(AspireStandInTests.Complete(backend.DisposeAsync().AsTask()), "the stand-in resource service to stop");
            TestFolders.Delete(engine);
        }
    }

    /// <summary>What a line of 60 to 70 characters of a program's output may allocate on its way into a console, on every
    /// thread: its text kept there, with the batches it crosses in.</summary>
    internal const int LineBytes = 800;

    /// <summary>What such a line may allocate off the window's thread, where a program's output is read: its share of
    /// what waits for the console, and of what a mask is given.</summary>
    internal const int PumpBytes = 220;

    /// <summary>What streaming each line of a program's output costs, in bytes: on every thread, and on every thread but
    /// the window's.</summary>
    internal readonly record struct LineCost(double All, double Pumps)
    {
        public override string ToString() => $"{All:N0} bytes, {Pumps:N0} off the window's thread";
    }

    /// <summary>What each line of 10,000 allocates more than each of 1,000, from <paramref name="streams"/> streams at once:
    /// of two streams of each, the one that allocated least.</summary>
    internal static LineCost PerLine(Func<int, (long All, long Window)> streamed, int streams)
    {
        (long All, long Window) few = Least(streamed(1_000), streamed(1_000));
        (long All, long Window) many = Least(streamed(10_000), streamed(10_000));
        return new LineCost((double)(many.All - few.All) / (streams * 9_000),
            (double)(many.All - many.Window - (few.All - few.Window)) / (streams * 9_000));

        static (long All, long Window) Least((long All, long Window) one, (long All, long Window) other) => one.All <= other.All ? one : other;
    }

    /// <summary>What the process allocated, on every thread and on the window's, from <paramref name="start"/> until a console
    /// has taken in each of <paramref name="lines"/>, as often as it is listed (read as its batches come, one split between
    /// two batches too), and the window is quiet again.</summary>
    internal static (long All, long Window) Streamed(Passenger.App.ToolWindows.OutputView console, IReadOnlyList<string> lines, Action start)
    {
        Ui.Settle();
        Dictionary<string, int> wanted = new(StringComparer.Ordinal);
        foreach (string line in lines)
        {
            wanted[line] = wanted.GetValueOrDefault(line) + 1;
        }
        Dictionary<string, int> seen = wanted.Keys.ToDictionary(line => line, _ => 0, StringComparer.Ordinal);
        int unseen = lines.Count;
        int kept = lines.Max(line => line.Length) - 1;
        string carry = string.Empty;
        void Heard(object? sender, Passenger.App.ToolWindows.ConsoleWritten written)
        {
            string batch = written.Text;
            foreach ((string line, int times) in wanted)
            {
                // Those begun in the batches before and ended in this one, then those inside it.
                string across = carry[Math.Max(0, carry.Length - (line.Length - 1))..] + batch[..Math.Min(batch.Length, line.Length - 1)];
                int found = Count(across, line) + Count(batch, line);
                unseen -= Math.Max(0, Math.Min(found, times - seen[line]));
                seen[line] += found;
            }
            string last = carry + batch[Math.Max(0, batch.Length - kept)..];
            carry = last[Math.Max(0, last.Length - kept)..];
        }
        static int Count(string text, string line)
        {
            int found = 0;
            for (int at = text.IndexOf(line, StringComparison.Ordinal); at >= 0; at = text.IndexOf(line, at + 1, StringComparison.Ordinal))
            {
                found++;
            }
            return found;
        }
        console.Written += Heard;
        try
        {
            long before = GC.GetTotalAllocatedBytes(precise: true);
            long window = GC.GetAllocatedBytesForCurrentThread();
            start();
            Ui.WaitFor(() => unseen == 0, () => "the console to take in, as its batches came, "
                + string.Join(", ", wanted.Where(line => seen[line.Key] < line.Value).Select(line => $"\"{line.Key.TrimEnd('[', '\n')}\" {line.Value} times, not {seen[line.Key]}")));
            Ui.Settle();
            return (GC.GetTotalAllocatedBytes(precise: true) - before, GC.GetAllocatedBytesForCurrentThread() - window);
        }
        finally
        {
            console.Written -= Heard;
        }
    }
}

/// <summary>A stand-in AppHost: a console project the IDE runs as one (it sets IsAspireHost), which writes the resource service
/// key the IDE gave it where its stand-in resource service reads it (<see cref="AspireInteractionHost.KeyFile"/>) and waits to
/// be stopped; its launch profile, written for each test, names that stand-in's address. Run to list its steps, it answers
/// over the backchannel as an AppHost of Aspire 13.6 does, with an Azure Container Apps environment's steps as Aspire's own
/// source declares them, and runs none.</summary>
public sealed class StandInAppHost : SharedProject
{
    public const string Name = "StandIn.AppHost";
    public const string Configuration = $"Aspire: {Name}: http";

    public StandInAppHost() : base("aspire-stand-in-")
    {
        // The version the AppHost SDK would set, without which the .NET SDK takes the project for a workload-era AppHost.
        TestFolders.Write(Folder, $"{Name}/{Name}.csproj", TestProjects.Console("<IsAspireHost>true</IsAspireHost>",
            $"<AspireHostingSDKVersion>{AspireApp.TemplatesVersion}</AspireHostingSDKVersion>"));
        TestFolders.Write(Folder, $"{Name}/Program.cs", """
            using System;
            using System.IO;
            using System.Net.Sockets;
            using System.Text;
            using System.Text.Json;
            using System.Threading;

            // Listed as the Aspire CLI lists an AppHost's steps, it answers over the backchannel and runs nothing.
            if (Array.IndexOf(args, "--list-steps") >= 0 && Environment.GetEnvironmentVariable("ASPIRE_BACKCHANNEL_PATH") is { Length: > 0 } backchannel)
            {
                ListSteps(backchannel);
                return;
            }
            // Published as the Aspire CLI publishes an AppHost, it writes Docker Compose's file, as its publisher would.
            if (Array.IndexOf(args, "--operation") is int operation and >= 0 && operation + 1 < args.Length && args[operation + 1] == "publish")
            {
                string output = args[Array.IndexOf(args, "--output-path") + 1];
                Directory.CreateDirectory(output);
                File.WriteAllText(Path.Combine(output, "docker-compose.yaml"),
                    "services:\n  api:\n    image: \"standin-api:latest\"\n    environment:\n      ASPNETCORE_URLS: \"http://+:8080\"\n    ports:\n      - \"8080\"\n");
                // Beside it what a test gives, as a publisher's certificate or archive.
                if (Environment.GetEnvironmentVariable("PASSENGER_STAND_IN_PUBLISHES") is { Length: > 0 } more)
                {
                    foreach (string file in Directory.GetFiles(more))
                    {
                        File.Copy(file, Path.Combine(output, Path.GetFileName(file)));
                    }
                }
                Console.WriteLine($"Built into {AppContext.BaseDirectory}");
                Console.WriteLine("Generating Compose output");
                return;
            }
            string keyFile = Environment.GetEnvironmentVariable("PASSENGER_STAND_IN_KEY")!;
            File.WriteAllText(keyFile + ".urls", $"{Environment.GetEnvironmentVariable("ASPNETCORE_URLS")}\n{Environment.GetEnvironmentVariable("ASPIRE_ALLOW_UNSECURED_TRANSPORT")}");
            // The IDE's key as the dashboard of an AppHost keeping no user secrets takes it: its second, which it inherits.
            File.WriteAllText(keyFile + ".dashboard", Environment.GetEnvironmentVariable("DASHBOARD__API__SECONDARYAPIKEY"));
            File.WriteAllText(keyFile + ".browser", Environment.GetEnvironmentVariable("ASPIRE_DASHBOARD_FRONTEND_BROWSERTOKEN"));
            File.WriteAllText(keyFile + ".openssl", Environment.GetEnvironmentVariable("SSL_CERT_DIR"));
            File.WriteAllText(keyFile + ".session", $"{Environment.GetEnvironmentVariable("DEBUG_SESSION_PORT")}\n{Environment.GetEnvironmentVariable("DEBUG_SESSION_TOKEN")}\n{Environment.GetEnvironmentVariable("DEBUG_SESSION_INFO")}");
            // Said before the key, which lets its resource service answer: an agent's run answers once its resources are up.
            Console.WriteLine($"Built into {AppContext.BaseDirectory}");
            Console.WriteLine(new System.Diagnostics.StackTrace(true).ToString().TrimEnd());
            Console.WriteLine("The stand-in AppHost is up");
            File.WriteAllText(keyFile + ".part", Environment.GetEnvironmentVariable("ASPIRE_DASHBOARD_RESOURCESERVICE_APIKEY"));
            File.Move(keyFile + ".part", keyFile, overwrite: true);
            Thread.Sleep(Timeout.Infinite);

            // The backchannel's JSON-RPC, as StreamJsonRpc frames it, until it is asked to stop.
            static void ListSteps(string path)
            {
                using Socket listener = new(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
                File.Delete(path);
                listener.Bind(new UnixDomainSocketEndPoint(path));
                listener.Listen(1);
                using Socket client = listener.Accept();
                using NetworkStream stream = new(client);
                while (Read(stream) is { } request)
                {
                    using JsonDocument message = JsonDocument.Parse(request);
                    string method = message.RootElement.GetProperty("method").GetString()!;
                    object? result = method switch
                    {
                        "GetCapabilitiesAsync" => new[] { "baseline.v2", "pipeline-steps.v1", "pipeline-steps.v2" },
                        "GetPipelineStepsAsync" => new { Steps = Steps() },
                        _ => null,
                    };
                    if (message.RootElement.TryGetProperty("id", out JsonElement id))
                    {
                        byte[] answer = JsonSerializer.SerializeToUtf8Bytes(new { jsonrpc = "2.0", id, result });
                        stream.Write(Encoding.ASCII.GetBytes($"Content-Length: {answer.Length}\r\n\r\n"));
                        stream.Write(answer);
                    }
                    if (method == "RequestStopAsync")
                    {
                        return;
                    }
                }
            }

            static byte[]? Read(Stream stream)
            {
                int length = -1;
                StringBuilder line = new();
                while (true)
                {
                    int next = stream.ReadByte();
                    if (next < 0)
                    {
                        return null;
                    }
                    if (next != '\n')
                    {
                        line.Append((char)next);
                        continue;
                    }
                    string header = line.ToString().TrimEnd('\r');
                    line.Clear();
                    if (header.Length == 0)
                    {
                        break;
                    }
                    if (header.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                    {
                        length = int.Parse(header["Content-Length:".Length..].Trim());
                    }
                }
                byte[] body = new byte[length];
                stream.ReadExactly(body);
                return body;
            }

            // An Azure Container Apps environment's steps, named, described and ordered as Aspire 13.6 declares them.
            static object[] Steps() =>
            [
                Step("deploy-prereq", "Prerequisite step that runs before any deploy operations.", [], [], null),
                Step("build-prereq", "Prerequisite step that runs before any build operations.", [], [], null),
                Step("build-api", "Builds the container image for the api project.", ["build-prereq"], ["build-compute"], "api"),
                Step("validate-azure-login", "Validates Azure CLI authentication before deployment.", ["deploy-prereq"], [], "azure"),
                Step("create-provisioning-context", "Creates the Azure provisioning context for infrastructure deployment.", ["deploy-prereq", "validate-azure-login"], [], "azure"),
                Step("provision-azure-bicep-resources", "Aggregation step for all Azure infrastructure provisioning operations.", ["deploy-prereq", "create-provisioning-context"],
                    ["provision-infra"], "azure"),
                Step("deploy-api", "Aggregation step for deploying api to Azure Container Apps.", ["provision-azure-bicep-resources", "build-api"], ["deploy-compute"], "api"),
                Step("print-dashboard-url-env", "Prints the deployment summary and dashboard URL for env.", ["provision-azure-bicep-resources"], ["print-summary"], "env"),
                Step("deploy", "Aggregation step for all deploy operations. All deploy steps should be required by this step.",
                    ["deploy-prereq", "validate-azure-login", "create-provisioning-context", "provision-azure-bicep-resources", "build-api", "deploy-api", "print-dashboard-url-env"], [], null),
                Step("publish-prereq", "Prerequisite step that runs before any publish operations.", [], [], null),
                Step("publish-env", "Publishes the Azure environment configuration for env.", ["publish-prereq"], [], "env"),
                Step("publish", "Aggregation step for all publish operations. All publish steps should be required by this step.", ["publish-prereq", "publish-env"], [], null),
            ];

            static object Step(string name, string? description, string[] dependsOn, string[] tags, string? resource) =>
                new { Name = name, Description = description, DependsOn = dependsOn, Tags = tags, ResourceName = resource };

            """);
        TestFolders.Write(Folder, $"{Name}/Properties/launchSettings.json", Profile(null));
        TestFolders.Write(Folder, $"{Api}/{Api}.csproj", TestProjects.Console());
        TestFolders.Write(Folder, $"{Api}/Program.cs", """
            using System;
            using System.Diagnostics;
            using System.IO;
            using System.Threading;

            if (args is ["child"])
            {
                Console.WriteLine("child ran");
                return;
            }
            if (Environment.GetEnvironmentVariable("STAND_IN_CHILD") == "1")
            {
                ProcessStartInfo start = new(Environment.ProcessPath!) { RedirectStandardOutput = true };
                if (Path.GetFileNameWithoutExtension(Environment.ProcessPath) == "dotnet")
                {
                    start.ArgumentList.Add(System.Reflection.Assembly.GetEntryAssembly()!.Location);
                }
                start.ArgumentList.Add("child");
                using Process child = Process.Start(start)!;
                Console.WriteLine($"child said: {child.StandardOutput.ReadToEnd().Trim()}");
            }
            // A line in two writes, as a logger writes its parts.
            Console.Write("A line of ");
            Console.WriteLine("two writes");
            Console.WriteLine("The stand-in API is up");
            if (Environment.GetEnvironmentVariable("STAND_IN_PID_FILE") is { Length: > 0 } told)
            {
                File.WriteAllText(told + ".part", Environment.ProcessId.ToString());
                File.Move(told + ".part", told, overwrite: true);
                while (true)
                {
                    int pid = Environment.ProcessId;
                    Thread.Sleep(100);
                }
            }
            Thread.Sleep(Timeout.Infinite);

            """);
        TestFolders.Write(Folder, "StandIn.slnx", $"<Solution>\n  <Project Path=\"{Name}/{Name}.csproj\" />\n  <Project Path=\"{Api}/{Api}.csproj\" />\n</Solution>\n");
    }

    public string ProjectFile => PathOf($"{Name}/{Name}.csproj");

    /// <summary>A service the stand-in AppHost's orchestrator would start, which a test asks the IDE to start by the execution
    /// protocol, as DCP does: a console app that says it is up and waits, with STAND_IN_CHILD=1 having first run itself as a
    /// child and said what the child wrote; given STAND_IN_PID_FILE, it writes its process's id there and goes round
    /// <see cref="ApiLoop"/>, its id a local.</summary>
    public const string Api = "StandIn.Api";

    public const string LargeTraceId = "1bf7651916cd43dd8448eb211c80319d";

    /// <summary>Spans of one large trace as a dashboard sends them: a query for each of <paramref name="count"/> rows from
    /// <paramref name="first"/>, one after another, that of row <paramref name="failed"/> failing, then the request they are of, which
    /// an app sends last.</summary>
    public static string LargeTrace(int first, int count, bool root, int? failed = null)
    {
        const string Root = "00000000000f0000";
        return string.Join(",", Enumerable.Range(first, count)
            .Select(i => $"{{\"traceId\":\"{LargeTraceId}\",\"spanId\":\"{i:x16}\",\"parentSpanId\":\"{Root}\",\"name\":\"SELECT {i}\",\"startTimeUnixNano\":\"17600000010{i:D8}\",\"endTimeUnixNano\":\"17600000020{i:D8}\"{(i == failed ? ",\"status\":{\"code\":2}" : string.Empty)}}}")
            .Concat(root ? [$"{{\"traceId\":\"{LargeTraceId}\",\"spanId\":\"{Root}\",\"name\":\"GET /report\",\"startTimeUnixNano\":\"1760000001000000000\",\"endTimeUnixNano\":\"1760000003000000000\"}}"] : []));
    }

    /// <summary>What the service says as it starts, a line in two writes and one in one.</summary>
    public static readonly string[] ApiSays = ["A line of two writes", "The stand-in API is up"];

    /// <summary>What the IDE told DCP of the services' output (serviceLogs' log_message), in the order told, while a test
    /// subscribed to the sessions' notifications (<see cref="StartApiAsync"/>).</summary>
    public System.Collections.Concurrent.ConcurrentQueue<string> ServiceLogs { get; } = new();

    public string ApiProject => PathOf($"{Api}/{Api}.csproj");

    /// <summary>The line of the service's Program.cs it goes round given STAND_IN_PID_FILE, where a breakpoint stops it.</summary>
    public int ApiLoop => Array.FindIndex(File.ReadAllLines(PathOf($"{Api}/Program.cs")), line => line.Trim() == "Thread.Sleep(100);") + 1;

    /// <summary>Builds the stand-in's service, which the IDE starts as it is built, by its real path, as the IDE's
    /// builds of it (a restart's) name it: a build through the run folder's link (macOS's TMPDIR, under /var) after one
    /// of the IDE's would have MSBuild's IncrementalClean delete the runtimeconfig.json and deps.json the IDE's
    /// wrote. None when its files and what its last build here left are as they were then (<see cref="ApiBuilt"/>).</summary>
    internal void BuildApi()
    {
        if (!ApiUpToDate())
        {
            ApiBuiltBy(Ui.Await(ApiBuildAsync(), "the stand-in API's build"));
        }
    }

    /// <inheritdoc cref="BuildApi"/>
    internal async Task BuildApiAsync()
    {
        if (!ApiUpToDate())
        {
            ApiBuiltBy(await ApiBuildAsync());
        }
    }

    /// <summary>Whether the service's files and what its last build here left are as they were then, else forgotten.</summary>
    private bool ApiUpToDate()
    {
        if (apiBuilt is { } last && last.SequenceEqual(ApiBuilt()))
        {
            return true;
        }
        apiBuilt = null;
        return false;
    }

    private Task<ChildResult> ApiBuildAsync() => ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", PathNames.Canonical(ApiProject), "-nologo", "-v:q"]),
        limit: TimeSpan.FromMinutes(3).Scaled());

    private void ApiBuiltBy(ChildResult result)
    {
        Assert.True(result.Succeeded, $"The stand-in API did not build: {result.Output}{result.Error}");
        apiBuilt = ApiBuilt();
    }

    /// <summary>What the service's last build by <see cref="BuildApi"/> found and left, or null before one.</summary>
    private (string Path, DateTime Written, long Length)[]? apiBuilt;

    /// <summary>The service's own files, MSBuild's beside the solution (a Directory.Build.props among them), its restore's
    /// assets and what its build leaves for the IDE to start, each with its time and length (a file missing has neither):
    /// a test that changed, added or removed one, or a build that wrote one, shows here.</summary>
    private (string Path, DateTime Written, long Length)[] ApiBuilt()
    {
        string own = PathOf(Api);
        string output = Path.Combine(own, "bin", "Debug", TestProjects.Framework);
        IEnumerable<string> sources = Directory.EnumerateFiles(own, "*", SearchOption.AllDirectories)
            .Where(path => Path.GetRelativePath(own, path).Split(Path.DirectorySeparatorChar)[0] is not ("bin" or "obj"));
        IEnumerable<string> beside = Directory.EnumerateFiles(Folder).Where(path => Path.GetFileName(path).ToLowerInvariant() is "global.json" or "nuget.config"
            || Path.GetFileName(path).StartsWith("Directory.", StringComparison.OrdinalIgnoreCase));
        return [.. sources.Concat(beside).Order(StringComparer.Ordinal)
            .Concat([Path.Combine(own, "obj", "project.assets.json"), Path.Combine(output, $"{Api}.dll"), Path.Combine(output, $"{Api}.runtimeconfig.json"), Path.Combine(output, $"{Api}.deps.json")])
            .Select(path => new FileInfo(path)).Select(file => file.Exists ? (file.FullName, file.LastWriteTimeUtc, file.Length) : (file.FullName, DateTime.MinValue, -1L))];
    }

    /// <summary>Asks the IDE to start the stand-in's service as a resource of that name, as DCP starts a project resource: the
    /// sessions' notifications subscribed to first (held while the socket given back is open), then a run session asked of
    /// the execution endpoint the IDE gave the AppHost; with the IDE's answer.</summary>
    internal (System.Net.WebSockets.ClientWebSocket Notified, System.Net.HttpStatusCode Answer) AskToStartApi(string resource, string mode = "NoDebug",
        IReadOnlyDictionary<string, string>? environment = null, string? projectPath = null) =>
        Ui.Await(Waiting.Apart(() => StartApiAsync(resource, mode, environment, projectPath: projectPath)), "the IDE's answer to the run session");

    /// <summary>Writes tests/Debuggees/BindingErrorsApp into the stand-in's folder, restored from the run's feed and built by
    /// its real path, for the AppHost to start as a service of its own: an Avalonia app whose caption's binding fails. Its
    /// project's path; the next test's <see cref="SharedProject.Reset"/> takes it away.</summary>
    internal string WriteBindingsApp()
    {
        string folder = PathOf("Bindings");
        Directory.CreateDirectory(folder);
        string app = PathNames.Canonical(AvaloniaApp.Debuggee(folder, "BindingErrorsApp"));
        AvaloniaApp.UseFeed(folder);
        Restore.Run(app);
        ChildResult result = Ui.Await(ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", app, "-nologo", "-v:q"]),
            limit: TimeSpan.FromMinutes(4).Scaled()), "the Avalonia service's build");
        Assert.True(result.Succeeded, $"The Avalonia service did not build: {result.Output}{result.Error}");
        return app;
    }

    /// <summary>Writes an ASP.NET Core app into the stand-in's folder, built by its real path, for the AppHost to start as a web
    /// service: one route, /, which answers "up" and counts itself on a meter of the app's own (StandIn.Web's standin.served);
    /// given STAND_IN_PID_FILE, it writes its process's id there as it starts; given STAND_IN_GATE, it binds its address only
    /// once that file is there (<see cref="HeldPort.LetGo"/>). Its project's path; the next test's
    /// <see cref="SharedProject.Reset"/> takes it away.</summary>
    internal string WriteWebApp() => Ui.Await(WriteWebAppAsync(), "the web service's build", TimeSpan.FromMinutes(4));

    /// <inheritdoc cref="WriteWebApp"/>
    internal async Task<string> WriteWebAppAsync()
    {
        TestFolders.Write(Folder, "StandIn.Web/StandIn.Web.csproj", TestProjects.Web());
        TestFolders.Write(Folder, "StandIn.Web/Program.cs", """
            using System;
            using System.Diagnostics.Metrics;
            using System.IO;
            using System.Threading;
            using Microsoft.AspNetCore.Builder;

            if (Environment.GetEnvironmentVariable("STAND_IN_PID_FILE") is { Length: > 0 } told)
            {
                File.WriteAllText(told + ".part", Environment.ProcessId.ToString());
                File.Move(told + ".part", told, overwrite: true);
            }
            Meter meter = new("StandIn.Web");
            Counter<long> served = meter.CreateCounter<long>("standin.served", "{request}");
            WebApplication app = WebApplication.CreateBuilder(args).Build();
            app.MapGet("/", () =>
            {
                served.Add(1);
                return "up";
            });
            if (Environment.GetEnvironmentVariable("STAND_IN_GATE") is { Length: > 0 } gate)
            {
                while (!File.Exists(gate))
                {
                    Thread.Sleep(50);
                }
            }
            app.Run();

            """);
        string web = PathNames.Canonical(PathOf("StandIn.Web/StandIn.Web.csproj"));
        ChildResult result = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", web, "-nologo", "-v:q"]), limit: TimeSpan.FromMinutes(3).Scaled());
        Assert.True(result.Succeeded, $"The web service did not build: {result.Output}{result.Error}");
        return web;
    }

    /// <summary><see cref="AskToStartApi"/> off the window's thread, as DCP asks again for a resource its AppHost restarts:
    /// the session's mode as DCP gives it, variables beside the resource's name, and its arguments (none by default);
    /// subscribed to the sessions' notifications unless <paramref name="subscribe"/> is false (DCP subscribes once, which a
    /// second refuses), and reading them as DCP does until the socket closes. The IDE's answer is no status at all when it
    /// closed its endpoint as it stopped the AppHost.</summary>
    internal async Task<(System.Net.WebSockets.ClientWebSocket Notified, System.Net.HttpStatusCode Answer)> StartApiAsync(string resource, string mode = "NoDebug",
        IReadOnlyDictionary<string, string>? environment = null, bool subscribe = true, string? projectPath = null, string[]? arguments = null, string? launchProfile = null)
    {
        string[] session = (await File.ReadAllTextAsync(SessionFile)).Split('\n', 3);
        using JsonDocument info = JsonDocument.Parse(session[2]);
        string version = info.RootElement.GetProperty("protocols_supported")[0].GetString()!;
        const string Instance = "standin-tests-abcdefghijkl";
        System.Net.WebSockets.ClientWebSocket notified = new();
        notified.Options.SetRequestHeader("Authorization", "Bearer " + session[1]);
        notified.Options.SetRequestHeader("Microsoft-Developer-DCP-Instance-ID", Instance);
        if (subscribe)
        {
            await notified.ConnectAsync(new Uri($"ws://{session[0]}/run_session/notify?api-version={version}"), CancellationToken.None);
            // Unread, a service's logs fill the socket, and the IDE ends the AppHost's sessions once a send waits too long on it.
            UnawaitedWork.Dismiss(Waiting.Apart(() => HearAsync(notified, ServiceLogs)));
        }
        // Past the waits on its answer, which say what the IDE was busy with as they give up; scaled, as they are.
        using HttpClient http = new() { Timeout = TimeSpan.FromMinutes(2).Scaled() };
        using HttpRequestMessage start = new(HttpMethod.Put, $"http://{session[0]}/run_session?api-version={version}")
        {
            Content = new StringContent(JsonSerializer.Serialize(new
            {
                launch_configurations = new[] { new { type = "project", project_path = projectPath ?? ApiProject, mode, launch_profile = launchProfile } },
                env = new[] { new { name = OtelVariables.ServiceName, value = resource } }
                    .Concat((environment ?? new Dictionary<string, string>()).Select(variable => new { name = variable.Key, value = variable.Value })).ToArray(),
                args = arguments ?? [],
            }), System.Text.Encoding.UTF8, "application/json"),
        };
        start.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", session[1]);
        start.Headers.Add("Microsoft-Developer-DCP-Instance-ID", Instance);
        try
        {
            using HttpResponseMessage answered = await http.SendAsync(start);
            return (notified, answered.StatusCode);
        }
        catch (HttpRequestException)
        {
            return (notified, 0);
        }
    }

    /// <summary>Has the IDE stop the run session <paramref name="id"/>, as DCP does for a resource its AppHost stops; done as it
    /// answers.</summary>
    internal async Task StopApiAsync(string id)
    {
        string[] session = (await File.ReadAllTextAsync(SessionFile)).Split('\n', 3);
        using JsonDocument info = JsonDocument.Parse(session[2]);
        using HttpClient http = new() { Timeout = TimeSpan.FromMinutes(2).Scaled() };
        using HttpRequestMessage stop = new(HttpMethod.Delete, $"http://{session[0]}/run_session/{id}?api-version={info.RootElement.GetProperty("protocols_supported")[0].GetString()}");
        stop.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", session[1]);
        stop.Headers.Add("Microsoft-Developer-DCP-Instance-ID", "standin-tests-abcdefghijkl");
        (await http.SendAsync(stop)).Dispose();
    }

    /// <summary>Reads the notifications <paramref name="notified"/> brings, each JSON line of a message, until it closes or is
    /// let go of, keeping each service log's message in <paramref name="logs"/>.</summary>
    private static async Task HearAsync(System.Net.WebSockets.ClientWebSocket notified, System.Collections.Concurrent.ConcurrentQueue<string> logs)
    {
        byte[] buffer = new byte[16384];
        using MemoryStream message = new();
        try
        {
            System.Net.WebSockets.WebSocketReceiveResult read;
            while ((read = await notified.ReceiveAsync(buffer, CancellationToken.None)).MessageType != System.Net.WebSockets.WebSocketMessageType.Close)
            {
                message.Write(buffer, 0, read.Count);
                if (!read.EndOfMessage)
                {
                    continue;
                }
                foreach (string line in Encoding.UTF8.GetString(message.ToArray()).Split('\n', StringSplitOptions.RemoveEmptyEntries))
                {
                    using JsonDocument notification = JsonDocument.Parse(line);
                    if (JsonMembers.Text(notification.RootElement, "notification_type") == "serviceLogs" && JsonMembers.Text(notification.RootElement, "log_message") is { } logged)
                    {
                        logs.Enqueue(logged);
                    }
                }
                message.SetLength(0);
            }
        }
        catch (Exception closed) when (closed is System.Net.WebSockets.WebSocketException or ObjectDisposedException or OperationCanceledException)
        {
            // Let go of by the test, or closed by the IDE as it stopped the AppHost.
        }
    }

    /// <summary>The stand-in AppHost's configuration with its service, apiservice, marked Don't start.</summary>
    internal RunConfiguration DontStartApi(RunConfiguration generated) => generated with
    {
        Name = "Stand-in, API not started",
        Generated = false,
        ServiceActions = new Dictionary<string, ServiceStart> { ["apiservice"] = ServiceStart.DontStart },
        ServiceProjects = new Dictionary<string, string> { ["apiservice"] = PathNames.Canonical(ApiProject) },
    };

    /// <summary>The service as DCP says it once the IDE refused its start.</summary>
    internal Resource Refused() => new()
    {
        Name = "apiservice", DisplayName = "apiservice", Uid = "api", ResourceType = "Project", State = "FailedToStart",
        Properties = { new ResourceProperty { Name = "project.path", Value = Google.Protobuf.WellKnownTypes.Value.ForString(PathNames.Canonical(ApiProject)) } },
    };

    /// <summary>Where the stand-in AppHost writes, before its key, the IDE's execution endpoint (DEBUG_SESSION_PORT), its token
    /// and its session's info, a line each, as DCP reads them.</summary>
    public string SessionFile => KeyFile + ".session";

    public string Program => PathOf($"{Name}/Program.cs");

    public string KeyFile => PathOf("resource-service.key");

    /// <summary>Where the stand-in AppHost writes, as it starts, the addresses it was told to serve on (ASPNETCORE_URLS) and
    /// whether it may serve them unsecured (ASPIRE_ALLOW_UNSECURED_TRANSPORT), a line each, before its key.</summary>
    public string UrlsFile => KeyFile + ".urls";

    /// <summary>Where the stand-in AppHost writes, before its key, the dashboard key the IDE gave it that its dashboard takes
    /// as one of an AppHost keeping no user secrets (<see cref="AspireVariables.DashboardSecondApiKey"/>), which the IDE's
    /// telemetry requests carry.</summary>
    public string DashboardKeyFile => KeyFile + ".dashboard";

    /// <summary>Where the stand-in AppHost writes, before its key, the token its dashboard's pages are opened with.</summary>
    public string BrowserTokenFile => KeyFile + ".browser";

    /// <summary>Where the stand-in AppHost writes, before its key, the folders it was told OpenSSL reads certificates from.</summary>
    public string OpenSslFile => KeyFile + ".openssl";

    /// <summary>When the stand-in AppHost began (its <see cref="UrlsFile"/> written) and wrote its key, or that it has not,
    /// as a run that found no resource service says them beside the IDE's log.</summary>
    internal string StartSaid() => $"\nThe stand-in AppHost {Written(UrlsFile, "began")} and {Written(KeyFile, "wrote its key")}";

    private static string Written(string file, string what) => File.Exists(file)
        ? $"{what} at {File.GetLastWriteTime(file).ToString("HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture)}" : $"never {what}";

    /// <summary>The AppHost's launch profile, naming the stand-in resource service's address, as an AppHost's names its own;
    /// with <paramref name="https"/>, its dashboard served there as an https profile serves it, with no unsecured transport;
    /// with <paramref name="runtime"/>, its orchestrator told that container runtime.</summary>
    internal void Serve(AspireInteractionHost backend, string? https = null, string? runtime = null) =>
        Write($"{Name}/Properties/launchSettings.json", Profile(backend.Endpoint, https, runtime: runtime));

    /// <inheritdoc cref="Serve(AspireInteractionHost, string?)"/>
    internal Task ServeAsync(AspireInteractionHost backend) => WriteAsync($"{Name}/Properties/launchSettings.json", Profile(backend.Endpoint));

    /// <summary>The launch profile of <see cref="Serve(AspireInteractionHost, string?)"/>, the AppHost's own address
    /// (applicationUrl, where the IDE finds its dashboard) the stand-in dashboard's, the browser opened after launch where
    /// <paramref name="launchBrowser"/>.</summary>
    internal void Serve(AspireInteractionHost backend, Uri dashboard, bool launchBrowser = false) =>
        Write($"{Name}/Properties/launchSettings.json", Profile(backend.Endpoint, applicationUrl: dashboard.AbsoluteUri.TrimEnd('/'), launchBrowser: launchBrowser));

    /// <inheritdoc cref="Serve(AspireInteractionHost, Uri)"/>
    internal Task ServeAsync(AspireInteractionHost backend, Uri dashboard) =>
        WriteAsync($"{Name}/Properties/launchSettings.json", Profile(backend.Endpoint, applicationUrl: dashboard.AbsoluteUri.TrimEnd('/')));

    private string Profile(Uri? resourceService, string? https = null, string? applicationUrl = null, string? runtime = null, bool launchBrowser = false)
    {
        Dictionary<string, string> environment = new()
        {
            ["PASSENGER_STAND_IN_KEY"] = KeyFile,
        };
        if (runtime is not null)
        {
            environment[AspireVariables.ContainerRuntime] = runtime;
        }
        if (https is null)
        {
            environment[AspireVariables.AllowUnsecuredTransport] = "true";
        }
        else
        {
            environment[AspNetCoreVariables.Urls] = https;
        }
        if (resourceService is not null)
        {
            environment[AspireVariables.ResourceServiceEndpoint] = resourceService.AbsoluteUri;
        }
        return applicationUrl is null
            ? JsonSerializer.Serialize(new { profiles = new { http = new { commandName = "Project", environmentVariables = environment } } })
            : JsonSerializer.Serialize(new { profiles = new { http = new { commandName = "Project", applicationUrl, launchBrowser, environmentVariables = environment } } });
    }
}

/// <summary>What an AppHost's followed telemetry costs the IDE to read, counted across the process, so the class runs alone:
/// the dashboard a stand-in on a socket of the test's own, writing envelopes made before they are counted.</summary>
[Collection(ProcessAlone.Name)]
public sealed class AspireTelemetryBytesTests(ITestOutputHelper testOutput)
{
    private const string Key = "dashboard-key-6f1c2a";
    private const int Records = 200;

    /// <summary>A followed stream's log records, each with its body, trace and span and the attributes .NET's logging gives
    /// a request's end (its format, a status code, a time in milliseconds), headers with a credential in them, and every
    /// tenth an exception's: an envelope of 200 costs the reader at most twice its JSON, least of six, and each log reads
    /// as written, its credentials masked.</summary>
    [Fact]
    public async Task A_followed_streams_logs_cost_at_most_twice_their_JSON_to_read()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        Uri endpoint = new($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/");
        using SemaphoreSlim landed = new(0);
        AspireLogBatch? last = null;
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        Task watching = AspireTelemetry.WatchLogsAsync(endpoint, Key, batch =>
        {
            last = batch;
            landed.Release();
        }, stop.Token);
        byte[][] envelopes = [.. Enumerable.Range(0, 6).Select(e => Encoding.UTF8.GetBytes(LogEnvelope(e) + "\n"))];
        long least = await Measure(listener, "/api/telemetry/logs?follow=true", envelopes, landed, stop, watching);
        Assert.Equal(Records, last!.Added.Count);
        AspireStructuredLog log = last.Added[9];
        Assert.Equal(("apiservice-1", "apiservice", "Request 5009 finished in 12.5 ms"), (log.ResourceName, log.ServiceName, log.Message));
        Assert.Equal("••••••", log.Data.GetProperty("attributes").GetProperty("http.request.header.authorization").GetString());
        Assert.Equal("Bearer ••••••", log.Data.GetProperty("attributes").GetProperty("Forwarded").GetString());
        Assert.Equal("failed with ••••••", log.Data.GetProperty("exception").GetString());
        Assert.Equal("200", log.Data.GetProperty("attributes").GetProperty("StatusCode").GetString());
        Report("log", envelopes[0].Length - 1, least);
    }

    /// <summary>A followed stream's spans, ten to a trace, each with the attributes of an HTTP request and an event: an
    /// envelope of 200 costs the reader at most twice its JSON, least of six, and each span reads as written.</summary>
    [Fact]
    public async Task A_followed_streams_spans_cost_at_most_twice_their_JSON_to_read()
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        using TcpListener listener = new(IPAddress.Loopback, 0);
        listener.Start();
        Uri endpoint = new($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}/");
        using SemaphoreSlim landed = new(0);
        IReadOnlyList<AspireTrace>? last = null;
        using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        Task watching = AspireTelemetry.WatchTracesAsync(endpoint, Key, traces =>
        {
            last = traces;
            landed.Release();
        }, stop.Token);
        byte[][] envelopes = [.. Enumerable.Range(0, 6).Select(e => Encoding.UTF8.GetBytes(SpanEnvelope(e) + "\n"))];
        long least = await Measure(listener, "/api/telemetry/spans?follow=true", envelopes, landed, stop, watching);
        AspireTrace trace = last!.First(t => t.TraceId == TraceId(5, 3));
        Assert.Equal(10, trace.Spans.Count);
        AspireSpan root = Assert.Single(trace.Spans, span => span.ParentSpanId is null);
        Assert.Equal((SpanId(5, 3, 0), "apiservice-1", "apiservice"), (root.SpanId, root.Source, root.Service));
        Assert.Equal("GET /orders/53", root.Data.GetProperty("name").GetString());
        Assert.Equal("••••••", root.Data.GetProperty("attributes").GetProperty("db.password").GetString());
        Report("span", envelopes[0].Length - 1, least);
    }

    /// <summary>The least the process allocated from writing an envelope to the reader's batch of it, its stream the
    /// first connection's to the stand-in, the reader stopped before the connection ends.</summary>
    private static async Task<long> Measure(TcpListener listener, string path, byte[][] envelopes, SemaphoreSlim landed, CancellationTokenSource stop, Task watching)
    {
        CancellationToken cancel = TestContext.Current.CancellationToken;
        using TcpClient served = await listener.AcceptTcpClientAsync(cancel);
        NetworkStream stream = served.GetStream();
        byte[] head = new byte[8192];
        int read = 0;
        while (!Encoding.ASCII.GetString(head, 0, read).Contains("\r\n\r\n", StringComparison.Ordinal))
        {
            int more = await stream.ReadAsync(head.AsMemory(read), cancel);
            Assert.True(more > 0, "The reader closed its connection before its request was whole");
            read += more;
        }
        string request = Encoding.ASCII.GetString(head, 0, read);
        Assert.StartsWith($"GET {path} HTTP/1.1", request, StringComparison.Ordinal);
        Assert.Contains($"x-api-key: {Key}", request, StringComparison.OrdinalIgnoreCase);
        await stream.WriteAsync("HTTP/1.1 200 OK\r\nContent-Type: application/x-ndjson\r\n\r\n"u8.ToArray(), cancel);
        long least = long.MaxValue;
        foreach (byte[] envelope in envelopes)
        {
            long before = GC.GetTotalAllocatedBytes(precise: true);
            await stream.WriteAsync(envelope, cancel);
            Assert.True(await landed.WaitAsync(TimeSpan.FromSeconds(30).Scaled(), cancel), "The reader did not hand over an envelope's records within 30 s");
            least = Math.Min(least, GC.GetTotalAllocatedBytes(precise: true) - before);
        }
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => watching);
        return least;
    }

    private void Report(string record, long json, long least)
    {
        testOutput.WriteLine($"{json:N0} bytes of JSON, {least:N0} allocated ({(double)least / json:0.00}×), {least / Records:N0} a {record}");
        Assert.True(least <= json * 2,
            $"Reading an envelope of {Records} {record}s of {json:N0} bytes of JSON allocated {least:N0} bytes ({(double)least / json:0.0}× its JSON): every {record} an app sends costs the IDE that much more memory");
    }

    private static string LogEnvelope(int envelope) =>
        "{\"resourceLogs\":[{\"resource\":{\"attributes\":[{\"key\":\"service.name\",\"value\":{\"stringValue\":\"apiservice\"}},"
        + "{\"key\":\"service.instance.id\",\"value\":{\"stringValue\":\"1\"}}]},\"scopeLogs\":[{\"scope\":{\"name\":\"Microsoft.AspNetCore.Hosting.Diagnostics\"},\"logRecords\":["
        + string.Join(",", Enumerable.Range(0, Records).Select(i =>
        {
            int number = (envelope * 1000) + i;
            string exception = i % 10 == 9 ? $",{{\"key\":\"exception.message\",\"value\":{{\"stringValue\":\"failed with {Key}\"}}}}" : string.Empty;
            return $"{{\"timeUnixNano\":\"17600000000{number:D8}\",\"observedTimeUnixNano\":\"17600000000{number:D8}\",\"severityNumber\":9,\"severityText\":\"Information\","
                + $"\"body\":{{\"stringValue\":\"Request {number:D4} finished in 12.5 ms\"}},\"attributes\":["
                + "{\"key\":\"{OriginalFormat}\",\"value\":{\"stringValue\":\"Request {Number} finished in {ElapsedMilliseconds} ms\"}},"
                + "{\"key\":\"ElapsedMilliseconds\",\"value\":{\"doubleValue\":12.5}},{\"key\":\"StatusCode\",\"value\":{\"intValue\":\"200\"}},"
                + "{\"key\":\"http.request.header.authorization\",\"value\":{\"stringValue\":\"Bearer abc.def.ghi\"}},"
                + "{\"key\":\"Forwarded\",\"value\":{\"stringValue\":\"Bearer abc.def.ghi\"}},"
                + $"{{\"key\":\"Path\",\"value\":{{\"stringValue\":\"/orders/{number:D4}\"}}}}{exception}],\"flags\":1,"
                + $"\"traceId\":\"{TraceId(envelope, i / 10)}\",\"spanId\":\"{SpanId(envelope, i / 10, i % 10)}\"}}";
        }))
        + "]}]}]}";

    private static string SpanEnvelope(int envelope) =>
        "{\"resourceSpans\":[{\"resource\":{\"attributes\":[{\"key\":\"service.name\",\"value\":{\"stringValue\":\"apiservice\"}},"
        + "{\"key\":\"service.instance.id\",\"value\":{\"stringValue\":\"1\"}}]},\"scopeSpans\":[{\"scope\":{\"name\":\"Microsoft.AspNetCore\"},\"spans\":["
        + string.Join(",", Enumerable.Range(0, Records).Select(i =>
        {
            int trace = i / 10, span = i % 10;
            string parent = span == 0 ? string.Empty : $"\"parentSpanId\":\"{SpanId(envelope, trace, 0)}\",";
            return $"{{\"traceId\":\"{TraceId(envelope, trace)}\",\"spanId\":\"{SpanId(envelope, trace, span)}\",{parent}\"name\":\"GET /orders/{envelope}{trace}\",\"kind\":2,"
                + $"\"startTimeUnixNano\":\"17600000000{(envelope * 1000) + i:D8}\",\"endTimeUnixNano\":\"17600000001{(envelope * 1000) + i:D8}\",\"attributes\":["
                + "{\"key\":\"http.request.method\",\"value\":{\"stringValue\":\"GET\"}},{\"key\":\"url.path\",\"value\":{\"stringValue\":\"/orders\"}},"
                + "{\"key\":\"http.response.status_code\",\"value\":{\"intValue\":\"200\"}},{\"key\":\"server.address\",\"value\":{\"stringValue\":\"localhost\"}},"
                + "{\"key\":\"server.port\",\"value\":{\"intValue\":\"5000\"}},{\"key\":\"db.password\",\"value\":{\"stringValue\":\"hunter2\"}}],"
                + "\"events\":[{\"timeUnixNano\":\"1760000000500000000\",\"name\":\"retry\",\"attributes\":[{\"key\":\"attempt\",\"value\":{\"intValue\":\"1\"}}]}],"
                + "\"status\":{\"code\":1},\"flags\":256}";
        }))
        + "]}]}]}";

    private static string TraceId(int envelope, int trace) => $"{envelope:x4}{trace:x4}0af7651916cd43dd8448eb21";

    private static string SpanId(int envelope, int trace, int span) => $"{envelope:x4}{trace:x4}{span:x4}b7ad";
}
