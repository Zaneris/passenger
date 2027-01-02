using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>A Blazor app's WebAssembly components debugged in a headless Chromium browser through .NET's browser debug
/// proxy: a Blazor Web App debugs its server on Passenger's engine and its client in a WebAssembly tab beside it, a
/// standalone app in its WebAssembly tab alone; a component's breakpoint stops as the page renders it, Step Over goes
/// to the next line and Variables shows its field, and a library's frames fold as a desktop program's do; a server
/// component's breakpoint stops in the same run; a page whose
/// browser's network service ended as it loaded is loaded again. A browser that ends as it starts ends its session
/// within seconds. The apps are the SDK's templates, restored from the package cache tests/BlazorGraphs fills. Skipped
/// without a Chromium browser. Debugged through the window, so run alone.</summary>
[Collection(ProcessAlone.Name)]
public sealed class BlazorBrowserDebuggingTests(StandInAppHost appHost, BlazorBrowserApps apps)
    : IDisposable, IClassFixture<StandInAppHost>, IClassFixture<BlazorBrowserApps>
{
    private readonly string folder = PathNames.Canonical(TestFolders.Create("blazor-browser-"));

    public void Dispose() => TestFolders.Delete(folder);

    private static void SkipWithoutBrowser() =>
        Assert.SkipWhen(ChromiumBrowsers.Find(null) is null, "No Chromium browser (Chrome, Edge, Chromium or Brave) is on this machine to debug WebAssembly in");

    /// <summary>Debug in a browser that ends as it starts ends its session within seconds, in the browser's own
    /// words.</summary>
    [AvaloniaFact]
    public void Debug_in_a_browser_that_ends_as_it_starts_ends_its_session()
    {
        Flow.StepApart(nameof(Debug_in_a_browser_that_ends_as_it_starts_ends_its_session_within_seconds_in_the_browsers_own_words), () => new BlazorBrowserDebuggingTests(appHost, apps),
            test => test.Debug_in_a_browser_that_ends_as_it_starts_ends_its_session_within_seconds_in_the_browsers_own_words());
    }

    /// <summary>A Blazor Web App's server and WebAssembly component both stop in one run and recover when the
    /// browser's network service ends while fetching its .NET code.</summary>
    [AvaloniaFact]
    public void A_Blazor_Web_Apps_server_and_WebAssembly_component_stop_and_recover_from_a_network_service_crash()
    {
        Flow.StepApart(nameof(A_Blazor_Web_Apps_server_and_its_WebAssembly_component_both_stop_in_one_run_each_in_its_own_tab), () => new BlazorBrowserDebuggingTests(appHost, apps),
            test => test.A_Blazor_Web_Apps_server_and_its_WebAssembly_component_both_stop_in_one_run_each_in_its_own_tab());
        OpenWindows.CloseAll();
        Flow.StepApart(nameof(A_page_whose_browsers_network_service_ends_as_it_fetches_its_dotnet_code_is_loaded_again_and_its_component_stops), () => new BlazorBrowserDebuggingTests(appHost, apps),
            test => test.A_page_whose_browsers_network_service_ends_as_it_fetches_its_dotnet_code_is_loaded_again_and_its_component_stops());
        OpenWindows.CloseAll();
        Flow.StepApart(nameof(A_page_that_fails_in_the_browser_marks_its_tab_until_its_console_is_seen_and_says_so_with_the_way_there), () => new BlazorBrowserDebuggingTests(appHost, apps),
            test => test.A_page_that_fails_in_the_browser_marks_its_tab_until_its_console_is_seen_and_says_so_with_the_way_there());
    }

    /// <summary>A component that throws as the page runs it: the page's tab, behind the server's, is marked, the status bar says
    /// it, and a click there shows the error in that tab's console, the mark gone. Its browser closed, the server ends too.</summary>
    private void A_page_that_fails_in_the_browser_marks_its_tab_until_its_console_is_seen_and_says_so_with_the_way_there()
    {
        SkipWithoutBrowser();
        using HeldPort port = new();
        string gate = HeldPort.GateIn(folder);
        apps.ProfileBwa(port.Port, gate: gate, launchUrl: "counter?fails");
        MainWindow window = Ui.OpenFolder(apps.BwaFolder, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Configurations.Any(c => c.Name == "Bwa: http"), "Bwa's http configuration", TimeSpan.FromMinutes(2));
            Assert.True(window.SelectConfiguration("Bwa: http"));
            Ui.Launched(window, window.DebugAsync(), "Bwa to build and start under the debugger", TimeSpan.FromMinutes(3));
            port.LetGo(gate);
            DebugTab? Page() => window.Debugger.Tabs.FirstOrDefault(t => t.Name == DebugController.BrowserTab("Bwa: http"));
            Ui.WaitFor(() => Page() is { HasUnseenFailure: true } || BrowserRefused(window), () => $"the page's failure to mark its tab ({Sessions(window)}; {Consoles(window)})", TimeSpan.FromMinutes(3));
            Assert.False(BrowserRefused(window), $"No browser asks for the page, as none started: {Ui.Said(window)}");
            Assert.True(window.StatusPlace?.Name == DebuggingWords.ShowPageError && !Page()!.IsChosen, $"The status bar says {window.Status} as the page failed behind the server's tab, with {(window.StatusPlace is null ? "no way" : "another way")} to its error");
            window.StatusPlace!.Go();
            Ui.WaitFor(() => Page() is { IsChosen: true, HasUnseenFailure: false } && window.BottomPanel.Debug.IsConsoleShown, "the status bar's click to show the page's console, its tab's mark gone");
            Assert.Contains("no count today", Page()!.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);

            // The browser closed behind the server's tab ends the app whole: its server is asked to end, and the window hears it.
            Ui.Await(window.Debugger.ChooseAsync(window.Debugger.Tabs.First(t => t.Name == "Bwa: http")), "choosing the server's tab");
            int browser = DebuggingBrowser();
            Assert.True(browser > 0, "The page's browser runs while the page is debugged");
            OwnProcess.Of(browser).Kill(waited: true);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, () => $"the browser's end to end the server too ({Sessions(window)}; {Ui.Shared(IdeLog.PathOf(IdeLog.Debugger))})", TimeSpan.FromMinutes(1));
        }
        finally
        {
            End(window);
        }
    }

    /// <summary>A standalone WebAssembly app steps, inspects fields and folds library frames, and an AppHost-started
    /// Blazor Web App's component stops in the browser beside its server.</summary>
    [AvaloniaFact]
    public void A_standalone_WebAssembly_app_and_an_AppHost_started_Blazor_Web_App_stop_in_the_browser()
    {
        Flow.StepApart(nameof(A_standalone_WebAssembly_apps_component_stops_in_the_browser_steps_shows_its_field_and_folds_a_librarys_frames), () => new BlazorBrowserDebuggingTests(appHost, apps),
            test => test.A_standalone_WebAssembly_apps_component_stops_in_the_browser_steps_shows_its_field_and_folds_a_librarys_frames());
        OpenWindows.CloseAll();
        Flow.StepApart(nameof(A_Blazor_Web_App_an_AppHost_starts_debugged_has_its_WebAssembly_component_stop_in_the_browser), () => new BlazorBrowserDebuggingTests(appHost, apps),
            test => test.A_Blazor_Web_App_an_AppHost_starts_debugged_has_its_WebAssembly_component_stop_in_the_browser());
    }

    /// <summary>A Blazor Web App's component edited under debug runs its new code in the browser too.</summary>
    [AvaloniaFact]
    public void An_edit_of_a_component_reaches_the_page_that_runs_it_in_the_browser()
    {
        Flow.StepApart(nameof(An_edit_applied_at_a_stop_in_the_browser_runs_there_once_the_page_goes_on_and_in_a_page_loaded_after), () => new BlazorBrowserDebuggingTests(appHost, apps),
            test => test.An_edit_applied_at_a_stop_in_the_browser_runs_there_once_the_page_goes_on_and_in_a_page_loaded_after(null));
        if (apps.Net10Sdk is { } sdk)
        {
            // The .NET 10 SDK's pages connect by another script, and are given the updates before them by the app.
            OpenWindows.CloseAll();
            Flow.StepApart($"{nameof(An_edit_applied_at_a_stop_in_the_browser_runs_there_once_the_page_goes_on_and_in_a_page_loaded_after)} on .NET 10's SDK",
                () => new BlazorBrowserDebuggingTests(appHost, apps), test => test.An_edit_applied_at_a_stop_in_the_browser_runs_there_once_the_page_goes_on_and_in_a_page_loaded_after(sdk));
        }
    }

    /// <summary>The browser a Blazor WebAssembly page is debugged in starts no updater while running.</summary>
    [AvaloniaFact]
    public void The_browser_a_page_is_debugged_in_starts_no_updater()
    {
        Flow.StepApart(nameof(The_browser_a_page_is_debugged_in_starts_no_updater_as_it_runs), () => new BlazorBrowserDebuggingTests(appHost, apps),
            test => test.The_browser_a_page_is_debugged_in_starts_no_updater_as_it_runs());
    }

    /// <summary>A Blazor Web App's server stops at its layout's breakpoint as the browser asks for the page, and once it goes
    /// on, that breakpoint gone, the page's WebAssembly component stops at its own in the WebAssembly tab beside the
    /// server's; Step Over goes to the next line, and Variables shows the field the line set.</summary>
    private void A_Blazor_Web_Apps_server_and_its_WebAssembly_component_both_stop_in_one_run_each_in_its_own_tab()
    {
        SkipWithoutBrowser();
        string layout = apps.BwaLayout;
        string counter = apps.BwaCounter;
        using HeldPort port = new();
        string gate = HeldPort.GateIn(folder);
        apps.ProfileBwa(port.Port, gate: gate);
        MainWindow window = Ui.OpenFolder(apps.BwaFolder, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Projects.Count == 2 && window.Projects.All(p => p.IsEvaluated) && window.Configurations.Any(c => c.Name == "Bwa: http"),
                () => $"Bwa and Bwa.Client evaluated with Bwa's http configuration; the window has {string.Join(", ", window.Configurations.Select(c => c.Name))}",
                TimeSpan.FromMinutes(2));
            Assert.True(window.SelectConfiguration("Bwa: http"));
            int served = LineOf(layout, "served = served.ToUpperInvariant();");
            int set = LineOf(counter, "currentCount = 41;");
            LineBreakpoint onServer = window.Debugger.Breakpoints.Set(layout, served, null);
            window.Debugger.Breakpoints.Set(counter, set, null);

            Ui.Launched(window, window.DebugAsync(), "Bwa to build and start under the debugger", TimeSpan.FromMinutes(3));
            port.LetGo(gate);
            Ui.WaitFor(() => window.Debugger.Session is { Engine: DebugEngine.Managed, State: DebugState.Paused } && Stopped(window, layout) == served || BrowserRefused(window),
                () => $"the server to stop in its layout as the browser asks for the page ({Sessions(window)}; {Ui.Said(window)}; {Consoles(window)})", TimeSpan.FromMinutes(3));
            Assert.False(BrowserRefused(window), $"No browser asks for the page, as none started: {Ui.Said(window)}");
            InPass(window, DebuggingWords.PassDrawingPage);
            // The layout renders again for each page the browser asks for (its icon's not-found page too), which would hold the page's own files.
            window.Debugger.Breakpoints.Remove(onServer);
            Ui.Run(window, AppActions.Resume);

            string tab = DebugController.BrowserTab("Bwa: http");
            Ui.WaitFor(() => window.Debugger.Session is { Engine: DebugEngine.WebAssembly, State: DebugState.Paused } && Stopped(window, counter) == set,
                () => $"the page's component to stop in the browser ({Sessions(window)}; {Ui.Said(window)}; {Consoles(window)})", TimeSpan.FromMinutes(3));
            Assert.Contains(window.Debugger.Tabs, t => t.Name == tab && t.Companion?.Name == "Bwa: http");
            InPass(window, DebuggingWords.PassInBrowser);
            SteppedWithItsField(window, counter, set);

            // Stop in the page's tab ends the app whole: its server, the browser and the proxy.
            int[] programs = [.. DotnetProcesses.StartedBy(Environment.ProcessId).Where(id => DotnetProcesses.Describe(id)?.CommandLine is { } line
                && (line.Contains("--remote-debugging-port=", StringComparison.Ordinal) || line.Contains(BrowserProxy.FileName, StringComparison.Ordinal)))];
            Assert.True(programs.Length == 2, $"The page is debugged by a browser and a proxy, where these are its programs: {string.Join(", ", programs.Select(id => DotnetProcesses.Describe(id)?.CommandLine))}");
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, () => $"Stop in the page's tab to end the server too ({Sessions(window)}; {Ui.Shared(IdeLog.PathOf(IdeLog.Debugger))})", TimeSpan.FromMinutes(1));
            Ui.WaitFor(() => !programs.Any(DotnetProcesses.Runs), "the browser and the proxy to end with the app", TimeSpan.FromSeconds(30));
        }
        finally
        {
            End(window);
        }
    }

    /// <summary>The stop's frame says which run of its component it is in, as the status bar does.</summary>
    private static void InPass(MainWindow window, Words pass) =>
        Ui.WaitFor(() => window.BottomPanel.Debug.FrameRows.FirstOrDefault()?.Pass == pass && window.Debugger.Summary?.English.Contains(pass.English, StringComparison.Ordinal) == true,
            () => $"the stop to say it is {pass.English}, where its frame says {window.BottomPanel.Debug.FrameRows.FirstOrDefault()?.Pass?.English ?? "nothing"} and the status bar {window.Debugger.Summary?.English}");

    /// <summary>A Blazor Web App's component stopped in the browser and edited there, a line added over the one stopped at: Apply says the
    /// browser takes it as the page goes on, and the page then does, named as run in it and never as old; the page loaded
    /// again, which is served the code as built, runs the edit too, its breakpoint stopping at the line's new place with
    /// the edit's value.</summary>
    private void An_edit_applied_at_a_stop_in_the_browser_runs_there_once_the_page_goes_on_and_in_a_page_loaded_after(string? sdk)
    {
        SkipWithoutBrowser();
        using HeldPort port = new();
        string gate = HeldPort.GateIn(folder);
        apps.ProfileBwa(port.Port, gate: gate);
        // A copy of its own, built by the SDK it names from nothing: another's build would leave the page that SDK's agent.
        string app = Path.Combine(folder, "app");
        WebLanguagesTests.CopyFolder(apps.BwaFolder, app);
        foreach (string project in (string[])["Bwa", "Bwa.Client"])
        {
            Directory.Delete(Path.Combine(app, project, "bin"), recursive: true);
            Directory.Delete(Path.Combine(app, project, "obj"), recursive: true);
        }
        if (sdk is not null)
        {
            File.WriteAllText(Path.Combine(app, "global.json"), $"{{ \"sdk\": {{ \"version\": \"{sdk}\", \"rollForward\": \"disable\" }} }}\n");
        }
        Restore.Run(Path.Combine(app, "Bwa", "Bwa.csproj"));
        string counter = Path.Combine(app, "Bwa.Client", "Pages", "Counter.razor");
        MainWindow window = Ui.OpenFolder(app);
        try
        {
            Ui.WaitFor(() => window.Projects.Count == 2 && window.Projects.All(p => p.IsEvaluated) && window.Configurations.Any(c => c.Name == "Bwa: http"),
                "Bwa and Bwa.Client evaluated with Bwa's http configuration", TimeSpan.FromMinutes(2));
            Assert.True(window.SelectConfiguration("Bwa: http"));
            int greets = LineOf(counter, "greeting = greeting + \" world\";");
            window.Debugger.Breakpoints.Set(counter, greets, null);
            Ui.Launched(window, window.DebugAsync(), "Bwa to build and start under the debugger", TimeSpan.FromMinutes(3));
            port.LetGo(gate);
            Ui.WaitFor(() => window.Debugger.Session is { Engine: DebugEngine.WebAssembly, State: DebugState.Paused } && Stopped(window, counter) == greets || BrowserRefused(window),
                () => $"the page's component to stop in the browser ({Sessions(window)}; {Ui.Said(window)}; {Consoles(window)}; the browser said: {BrowserSaid()})", TimeSpan.FromMinutes(3));
            Assert.False(BrowserRefused(window), $"No browser asks for the page, as none started: {Ui.Said(window)}");

            Typing.Replace(window, "currentCount++;", "currentCount++;\n            currentCount += 5;");
            Assert.True(window.Perform(AppActions.ApplyHotReloadChanges), $"Apply Hot Reload Changes could not run: {window.Status}");
            Ui.WaitFor(() => window.Actions.Work.Of(AppActions.ApplyHotReloadChanges) is null && window.Debugger.LastApplied is not null, () => $"the apply to end ({window.Status})", TimeSpan.FromMinutes(1));
            Assert.True(window.Debugger.LastApplied is { Result: HotReloadResult.Applied, KeptInBrowser.Count: 0, RunInBrowser.Count: 0 } && window.Debugger.FilesWaiting == 1,
                $"The page is stopped and cannot have taken the edit yet: {window.Debugger.LastApplied!.Said} ({window.Debugger.FilesWaiting} files wait)");

            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => window.Debugger.KeptInBrowser.Count > 0 || Consoles(window).Contains(DebuggingWords.BrowserTook("Counter.razor", 1).Shown, StringComparison.Ordinal),
                () => $"the open page to say it runs the edit as it goes on ({Sessions(window)}; {Consoles(window)}; the browser said: {BrowserSaid()})", TimeSpan.FromMinutes(1));
            Assert.True(window.Debugger is { KeptInBrowser.Count: 0, FilesWaiting: 0 }, $"The page kept the old code: {Consoles(window)}\n{Ui.Shared(IdeLog.PathOf(IdeLog.Debugger))}");

            // A static file changed has the page load again, from the server, whose copy of the browser's code is as built.
            string icon = Path.Combine(app, "Bwa", "wwwroot", "favicon.png");
            File.WriteAllBytes(icon, [.. File.ReadAllBytes(icon), 0]);
            Ui.WaitFor(() => window.Debugger.Session is { Engine: DebugEngine.WebAssembly, State: DebugState.Paused } && Stopped(window, counter) == greets + 1,
                () => $"the component of the page loaded again to stop where its line is now ({Sessions(window)}, the editor at {Stopped(window, counter) + 1}; {Consoles(window)}; the browser said: {BrowserSaid()})",
                TimeSpan.FromMinutes(3));
            DebugModel view = window.BottomPanel.Debug;
            Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Depth == 0 && r.Name == "this"), () => $"the component as this in Variables ({Rows(view)})");
            VariableNode self = view.Tree.Rows.First(r => r.Depth == 0 && r.Name == "this");
            Task opened = view.Tree.Expand(self);
            Ui.WaitFor(() => opened.IsCompleted, "this's rows");
            Assert.True((self.Children ?? []).Any(c => c.Name == "currentCount" && c.Value == "47"),
                $"The page loaded again runs the code as built: {string.Join("; ", (self.Children ?? []).Select(c => $"{c.Name} = {c.Value}"))}");
        }
        finally
        {
            End(window);
        }
    }

    /// <summary>A Blazor Web App's page whose browser's network service ends as the page fetches its .NET code (killed here, as
    /// a crash ends it), which leaves the page failing to fetch it for good: its WebAssembly session says so and loads the
    /// page again, and the component stops at its breakpoint. The server holds the page's .NET code until the test lets it
    /// go, so the service ends while the page waits for it.</summary>
    private void A_page_whose_browsers_network_service_ends_as_it_fetches_its_dotnet_code_is_loaded_again_and_its_component_stops()
    {
        SkipWithoutBrowser();
        string counter = apps.BwaCounter;
        using HeldPort port = new();
        string gate = HeldPort.GateIn(folder);
        string held = Path.Combine(folder, "code-held");
        apps.ProfileBwa(port.Port, gate: gate, codeHeld: held);
        MainWindow window = Ui.OpenFolder(apps.BwaFolder, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Projects.Count == 2 && window.Projects.All(p => p.IsEvaluated) && window.Configurations.Any(c => c.Name == "Bwa: http"),
                () => $"Bwa and Bwa.Client evaluated with Bwa's http configuration; the window has {string.Join(", ", window.Configurations.Select(c => c.Name))}",
                TimeSpan.FromMinutes(2));
            Assert.True(window.SelectConfiguration("Bwa: http"));
            int set = LineOf(counter, "currentCount = 41;");
            window.Debugger.Breakpoints.Set(counter, set, null);

            Ui.Launched(window, window.DebugAsync(), "Bwa to build and start under the debugger", TimeSpan.FromMinutes(3));
            port.LetGo(gate);
            Ui.WaitFor(() => File.Exists(held + BlazorBrowserApps.Asked) || BrowserRefused(window),
                () => $"the page to ask for its .NET code ({Sessions(window)}; {Ui.Said(window)}; {Consoles(window)}; the browser said: {BrowserSaid()})", TimeSpan.FromMinutes(3));
            Assert.False(BrowserRefused(window), $"No browser asks for the page, as none started: {Ui.Said(window)}");
            int ended = Ui.Await(Waiting.Apart(EndNetworkService), "the browser's network service to be ended");
            Assert.True(ended > 0, $"The browser Passenger started has no network service to end: {BrowserSaid()}");

            string browser = ChromiumBrowsers.Find(null)!.Name;
            Ui.WaitFor(() => Consoles(window).Contains($"{browser}'s network service ended as the page loaded its .NET code, which it could then not fetch: the page is loaded again",
                StringComparison.Ordinal), () => $"the page to be loaded again ({Sessions(window)}; {Consoles(window)}; the browser said: {BrowserSaid()})", TimeSpan.FromMinutes(1));
            File.WriteAllText(held, string.Empty);
            Ui.WaitFor(() => window.Debugger.Session is { Engine: DebugEngine.WebAssembly, State: DebugState.Paused } && Stopped(window, counter) == set,
                () => $"the page's component to stop in the browser once loaded again ({Sessions(window)}; {Ui.Said(window)}; {Consoles(window)}; the browser said: {BrowserSaid()})",
                TimeSpan.FromMinutes(3));
        }
        finally
        {
            File.WriteAllText(held, string.Empty);
            End(window);
        }
    }

    /// <summary>A Blazor Web App an AppHost starts debugged, as DCP asks for it, has its WebAssembly half debugged in the
    /// browser beside its server's tab, at the page its run serves (the address DCP gave it on its launch profile's path):
    /// the stand-in AppHost's service, its page's component stopping at its breakpoint in its WebAssembly tab.</summary>
    private void A_Blazor_Web_App_an_AppHost_starts_debugged_has_its_WebAssembly_component_stop_in_the_browser()
    {
        SkipWithoutBrowser();
        appHost.Reset();
        appHost.BuildApi();
        string counter = apps.BwaCounter;
        string server = apps.BwaServer;
        string client = apps.BwaClient;
        // Held from every other program until the service, started, waits at its gate.
        using HeldPort port = new();
        string gate = HeldPort.GateIn(folder);
        apps.ProfileBwa(port.Port);
        string appHostRoot = PathNames.Canonical(appHost.Folder);
        TestFolders.Write(appHost.Folder, "StandIn.slnx", $"<Solution>\n  <Project Path=\"{StandInAppHost.Name}/{StandInAppHost.Name}.csproj\" />\n  <Project Path=\"{StandInAppHost.Api}/{StandInAppHost.Api}.csproj\" />\n"
            + $"  <Project Path=\"{Path.GetRelativePath(appHostRoot, server)}\" />\n  <Project Path=\"{Path.GetRelativePath(appHostRoot, client)}\" />\n</Solution>\n");
        AspireInteractionHost backend = Ui.Await(AspireInteractionHost.StartAsync(appHost.KeyFile), "the stand-in resource service");
        appHost.Serve(backend);
        MainWindow window = appHost.Open(appHost.Program, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.Configurations.Any(c => c.Name == StandInAppHost.Configuration) && window.Projects.Any(p => p.Name == "Bwa.Client" && p.IsEvaluated),
                "the stand-in AppHost's configuration and Bwa's projects evaluated", TimeSpan.FromMinutes(2));
            Assert.True(window.SelectConfiguration(StandInAppHost.Configuration));
            int set = LineOf(counter, "currentCount = 41;");
            window.Debugger.Breakpoints.Set(counter, set, null);
            Ui.Launched(window, window.DebugAsync(), "the stand-in AppHost to come up debugged", TimeSpan.FromMinutes(3));
            string address = $"http://localhost:{port.Port.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
            (System.Net.WebSockets.ClientWebSocket notified, System.Net.HttpStatusCode answer) = appHost.AskToStartApi("bwa", "Debug",
                new Dictionary<string, string> { [AspNetCoreVariables.Urls] = address, [HeldPort.GateVariable] = gate }, projectPath: server);
            using System.Net.WebSockets.ClientWebSocket subscribed = notified;
            Assert.True((int)answer is >= 200 and < 300, $"The IDE refused Bwa's start: {answer} ({window.Status})");
            Ui.WaitFor(() => window.AspireRuntime.Apps.Single().Services.Any(service => service.ProcessId is > 0), "Bwa started as DCP asked");
            port.LetGo(gate);

            Ui.WaitFor(() => window.Debugger.Session is { Engine: DebugEngine.WebAssembly, State: DebugState.Paused } && Stopped(window, counter) == set || BrowserRefused(window),
                () => $"the service's page component to stop in the browser ({Sessions(window)}; {Ui.Said(window)}; {Consoles(window)}; the service said: "
                    + string.Join("\n", window.AspireRuntime.Apps.SelectMany(a => a.Services).Select(service => service.Console.Document.Snapshot.ToString()))
                    + $"; the browser said: {BrowserSaid()})", TimeSpan.FromMinutes(3));
            Assert.False(BrowserRefused(window), $"Bwa's components in the browser were not debugged: {Ui.Said(window)}");
            DebugTab browser = window.Debugger.Tabs.Single(t => t.Name.EndsWith(" (WebAssembly)", StringComparison.Ordinal));
            Assert.True(browser.Companion is { } beside && beside.Name.Contains("bwa", StringComparison.OrdinalIgnoreCase),
                $"The WebAssembly tab {browser.Name} is beside {browser.Companion?.Name}, not the service's tab");
        }
        finally
        {
            End(window);
            Ui.Await(backend.DisposeAsync().AsTask(), "the stand-in resource service to stop");
        }
    }

    /// <summary>A Blazor Web App whose page is served over HTTPS on a development certificate this machine does not trust has
    /// its components in the browser left undebugged, saying so and how to trust it (dotnet dev-certs https --trust, the
    /// person's to run): the certificate is only checked, never made or trusted, through a stand-in for dev-certs.</summary>
    [AvaloniaFact]
    public void A_Blazor_Web_Apps_https_page_on_an_untrusted_development_certificate_says_so_and_how_to_trust_it()
    {
        SkipWithoutBrowser();
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in for dotnet dev-certs is a shell script");
        // Its page over HTTPS; the server listening over HTTP on a system port, so it starts whatever certificate this machine has.
        int port = AspireApp.FreePort();
        apps.ProfileBwa(0, launchUrl: $"https://localhost:{port.ToString(System.Globalization.CultureInfo.InvariantCulture)}/counter");
        string certificates = TestFolders.Create("dev-certs-");
        File.WriteAllText(Path.Combine(certificates, "check"), "7");
        MainWindow window = ContainerRunsTests.Open(apps.BwaFolder, devCertificates: DevCerts.In(certificates));
        try
        {
            Ui.WaitFor(() => window.Projects.Count == 2 && window.Projects.All(p => p.IsEvaluated) && window.Configurations.Any(c => c.Name == "Bwa: http"),
                () => $"Bwa's http configuration; the window has {string.Join(", ", window.Configurations.Select(c => c.Name))}", TimeSpan.FromMinutes(2));
            Assert.True(window.SelectConfiguration("Bwa: http"));
            Ui.Launched(window, window.DebugAsync(), "Bwa to build and start under the debugger", TimeSpan.FromMinutes(3));
            Ui.WaitFor(() => BrowserRefused(window), () => $"the untrusted certificate said ({Sessions(window)}; {Ui.Said(window)})", TimeSpan.FromMinutes(2));
            Assert.Equal($"Bwa: http's components in the browser are not debugged: the development certificate its page localhost:{port.ToString(System.Globalization.CultureInfo.InvariantCulture)} "
                + "is served with is not trusted on this machine, so the browser refuses the page: run dotnet dev-certs https --trust in a terminal, then debug again", Ui.Said(window));
            Assert.Equal("dev-certs https --check --trust", DevCerts.Asked(certificates).Trim());
            Assert.DoesNotContain(window.Debugger.Tabs, t => t.Name.EndsWith(" (WebAssembly)", StringComparison.Ordinal));
        }
        finally
        {
            End(window);
            TestFolders.Delete(certificates);
        }
    }

    /// <summary>A standalone Blazor WebAssembly app debugs in its WebAssembly tab alone, which runs its development server:
    /// its component stops as the page renders it, Step Over goes to the next line, and Variables shows its field, and its
    /// property read by its getter through the proxy once its row is opened. Stopped in a callback a library calls, the
    /// library built for release outside the folder with its sources on this machine, as a package's may be, its frames are
    /// one folded row, as a desktop program's are, and an agent's answer folds them alike.</summary>
    private void A_standalone_WebAssembly_apps_component_stops_in_the_browser_steps_shows_its_field_and_folds_a_librarys_frames()
    {
        SkipWithoutBrowser();
        string counter = apps.WasmCounter;
        // The development server has no code of the test's to wait at a gate: its port is held until Debug begins its build.
        using HeldPort port = new();
        apps.ProfileWasm(port.Port);
        MainWindow window = Ui.OpenFolder(apps.WasmFolder, languageServer: false);
        // The browser found, told to keep its own log of every request it makes.
        string netLog = Path.Combine(folder, "net-log.json");
        window.ApplySettings(window.Settings with { Browser = $"\"{ChromiumBrowsers.Find(null)!.Program}\" --log-net-log={netLog}" });
        try
        {
            Ui.WaitFor(() => window.Configurations.Any(c => c.Name == "Wasm: http"), () => $"Wasm's http configuration; the window has {string.Join(", ", window.Configurations.Select(c => c.Name))}",
                TimeSpan.FromMinutes(2));
            Assert.True(window.SelectConfiguration("Wasm: http"));
            int set = LineOf(counter, "currentCount = 41;");
            LineBreakpoint breakpoint = window.Debugger.Breakpoints.Set(counter, set, null);

            port.LetGo();
            Ui.Launched(window, window.DebugAsync(), "Wasm to build and start in the browser", TimeSpan.FromMinutes(3));
            Ui.WaitFor(() => window.Debugger.Session is { Engine: DebugEngine.WebAssembly, State: DebugState.Paused } && Stopped(window, counter) == set,
                () => $"the page's component to stop in the browser ({Sessions(window)}; {Ui.Said(window)}; {Consoles(window)})", TimeSpan.FromMinutes(3));
            Assert.Equal(["Wasm: http"], window.Debugger.Tabs.Select(t => t.Name));
            Assert.Equal("bound", BreakpointStates.StateOf(breakpoint, window.Debugger.IsDebugging, muted: false));
            SteppedWithItsField(window, counter, set);
            BreakpointsThatDontStopArePassed(window, counter);

            int calledBack = LineOf(counter, "greeting = greeting + \"!\";");
            window.Debugger.Breakpoints.Set(counter, calledBack, null);
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => window.Debugger.Session is { State: DebugState.Paused } && Stopped(window, counter) == calledBack,
                () => $"the callback the library calls to stop ({Sessions(window)}, the editor at {Stopped(window, counter) + 1})", TimeSpan.FromMinutes(1));
            LibrarysFramesFolded(window);
        }
        finally
        {
            End(window);
        }
        // Its own log of every connection it made: to this machine alone (the app, the debug proxy, the test run's dead proxy).
        Ui.WaitFor(() => File.Exists(netLog), "the browser's network log");
        string[] reached = Reached(netLog);
        Assert.Contains(reached, address => address.StartsWith("127.0.0.1:", StringComparison.Ordinal) || address.StartsWith("[::1]:", StringComparison.Ordinal));
        string[] elsewhere = [.. reached.Where(address => !address.StartsWith("127.0.0.1:", StringComparison.Ordinal) && !address.StartsWith("[::1]:", StringComparison.Ordinal))];
        Assert.True(elsewhere.Length == 0, $"The browser Passenger started for debugging connected beyond this machine: {string.Join(", ", elsewhere)}");
    }

    /// <summary>The browser a standalone WebAssembly app is debugged in starts no updater while the app runs, past the 19 s
    /// after its start at which Chrome begins its updater's work: no process it starts, nor any those start, is an updater,
    /// and nothing it writes is an updater's.</summary>
    private void The_browser_a_page_is_debugged_in_starts_no_updater_as_it_runs()
    {
        SkipWithoutBrowser();
        using HeldPort port = new();
        apps.ProfileWasm(port.Port);
        MainWindow window = Ui.OpenFolder(apps.WasmFolder, languageServer: false);
        string tag = $"[{ChromiumBrowsers.Find(null)!.Name}] ";
        int logged = Ui.Shared(IdeLog.PathOf(IdeLog.Debugger)).Length;
        List<string> updaters = [];
        try
        {
            Ui.WaitFor(() => window.Configurations.Any(c => c.Name == "Wasm: http"), () => $"Wasm's http configuration; the window has {string.Join(", ", window.Configurations.Select(c => c.Name))}",
                TimeSpan.FromMinutes(2));
            Assert.True(window.SelectConfiguration("Wasm: http"));
            port.LetGo();
            Ui.Launched(window, window.DebugAsync(), "Wasm to build and start in the browser", TimeSpan.FromMinutes(3));
            int browser = 0;
            Ui.WaitFor(() => (browser = DebuggingBrowser()) > 0, () => $"the browser to start ({Sessions(window)}; {Ui.Said(window)})", TimeSpan.FromMinutes(3));
            for (int second = 0; second < 30; second++)
            {
                Ui.Hold(TimeSpan.FromSeconds(1), "the browser's run to go on past the moment Chrome wakes its updater");
                updaters.AddRange(Under(browser).Select(DotnetProcesses.Describe).OfType<DotnetProcess>()
                    .Where(p => p.Name.Contains("Updater", StringComparison.OrdinalIgnoreCase)).Select(p => $"{p.Id} {p.CommandLine}"));
            }
            Assert.True(DotnetProcesses.Runs(browser), $"The browser ended within the 30 s it was watched:\n{BrowserSaid()}");
        }
        finally
        {
            End(window);
        }
        Assert.True(updaters.Count == 0, $"The browser Passenger started for debugging started an updater: {string.Join("; ", updaters.Distinct())}");
        string log = Ui.Shared(IdeLog.PathOf(IdeLog.Debugger));
        string[] said = [.. log[Math.Min(logged, log.Length)..].Split('\n')
            .Where(l => l.Contains(tag, StringComparison.Ordinal) && l.Contains("updater", StringComparison.OrdinalIgnoreCase))];
        Assert.True(said.Length == 0, $"The browser Passenger started for debugging ran an updater, which wrote:\n{string.Join('\n', said.Take(6))}");

        static IEnumerable<int> Under(int id) => DotnetProcesses.StartedBy(id).SelectMany(child => (int[])[child, .. Under(child)]);
    }

    /// <summary>The browser this process started for debugging, by its remote debugging switch; 0 while there is none.</summary>
    private static int DebuggingBrowser() => DotnetProcesses.StartedBy(Environment.ProcessId)
        .FirstOrDefault(id => DotnetProcesses.Describe(id)?.CommandLine.Contains("--remote-debugging-port=", StringComparison.Ordinal) == true);

    /// <summary>The addresses a browser's network log says it sent to: each TCP connect's attempt, and each UDP socket's
    /// that sent bytes (a UDP connect alone sends nothing: the browser's check that IPv6 has a route makes one). Read an
    /// event a line, as a browser ended before its log's close leaves its last line cut.</summary>
    private static string[] Reached(string netLog)
    {
        string[] lines = Ui.Shared(netLog).Split('\n');
        JsonNode constants = JsonNode.Parse(lines[0].TrimEnd().TrimEnd(',') + "}")!["constants"]!["logEventTypes"]!;
        int attempt = constants["TCP_CONNECT_ATTEMPT"]!.GetValue<int>(), connect = constants["UDP_CONNECT"]!.GetValue<int>(),
            sent = constants["UDP_BYTES_SENT"]!.GetValue<int>();
        HashSet<string> reached = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<long, string> sockets = [];
        HashSet<long> sending = [];
        foreach (string line in lines.Skip(1).Select(l => l.TrimEnd().TrimEnd(',', ']')).Where(l => l.StartsWith('{') && l.EndsWith('}')))
        {
            JsonNode? node;
            try
            {
                node = JsonNode.Parse(line);
            }
            catch (System.Text.Json.JsonException)
            {
                continue;
            }
            int type = node!["type"]!.GetValue<int>();
            long source = node["source"]!["id"]!.GetValue<long>();
            string? address = node["params"]?["address"]?.GetValue<string>();
            if (type == attempt && address is not null)
            {
                reached.Add(address);
            }
            else if (type == connect && address is not null)
            {
                sockets[source] = address;
            }
            else if (type == sent)
            {
                sending.Add(source);
            }
        }
        reached.UnionWith(sockets.Where(s => sending.Contains(s.Key)).Select(s => s.Value));
        return [.. reached];
    }

    /// <summary>A browser that ends as it starts with words of its own (here, that it has no display): Debug ends its session
    /// within seconds, saying it in the browser's own words and its exit code, rather than waiting for a page.</summary>
    private void Debug_in_a_browser_that_ends_as_it_starts_ends_its_session_within_seconds_in_the_browsers_own_words()
    {
        // The browser starts once the page listens; the development server has no code of the test's to wait at a gate, so its
        // port is held until Debug begins its build.
        using HeldPort port = new();
        apps.ProfileWasm(port.Port);
        const string Words = "[4242:4242:1102/120000.000000:ERROR:ozone_platform_x11.cc(240)] Missing X server or $DISPLAY";
        string browser = ExitingBrowser(Words);
        MainWindow window = Ui.OpenFolder(apps.WasmFolder, languageServer: false);
        try
        {
            window.ApplySettings(window.Settings with { Browser = browser });
            Ui.WaitFor(() => window.Configurations.Any(c => c.Name == "Wasm: http"), () => $"Wasm's http configuration; the window has {string.Join(", ", window.Configurations.Select(c => c.Name))}",
                TimeSpan.FromMinutes(2));
            Assert.True(window.SelectConfiguration("Wasm: http"));
            port.LetGo();
            Task<Words?> launch = window.DebugAsync();
            string Said() => $"{Ui.Said(window)}\n{Consoles(window)}";
            // Its build and its development server's start first; the browser's end then ends the session at once.
            Ui.WaitFor(() => launch.IsCompleted && Said().Contains("ended as it started", StringComparison.Ordinal),
                () => $"Debug to end, saying the browser ended as it started ({Sessions(window)}; it said: {Said()})", TimeSpan.FromMinutes(3));
            Assert.Contains($"({browser}) ended as it started with exit code 3, saying: {Words}", Said(), StringComparison.Ordinal);
            Ui.WaitFor(() => !window.Debugger.IsDebugging, () => $"the session to end with its browser ({Sessions(window)})", TimeSpan.FromSeconds(20));
        }
        finally
        {
            End(window);
        }
    }

    /// <summary>A stand-in browser that writes <paramref name="words"/> to its standard error and ends with exit code 3.</summary>
    private string ExitingBrowser(string words)
    {
        if (OperatingSystem.IsWindows())
        {
            string script = Path.Combine(folder, "ending.cmd");
            File.WriteAllText(script, $"@echo off\r\necho {words} 1>&2\r\nexit /b 3\r\n");
            return script;
        }
        string program = Path.Combine(folder, "ending");
        File.WriteAllText(program, $"#!/bin/sh\necho '{words}' >&2\nexit 3\n");
        File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return program;
    }

    /// <summary>At a stop in the callback the library calls: the library's two frames between the callback and the
    /// component's method that called it are one closed row of the library's, and an agent's answer at the stop lists the
    /// rows alike, the run one line of its indexes and the row's words.</summary>
    private static void LibrarysFramesFolded(MainWindow window)
    {
        window.ShowToolWindow(ToolWindowIds.Debug);
        DebugModel debug = window.BottomPanel.Debug;
        string Rows() => string.Join(" | ", debug.FrameRows.Select(r => r.Frame?.Name ?? $"[{r.Said(debug.Frames).English}]"));
        Ui.WaitFor(() => debug.Frames.Count == 4 && debug.FrameRows.Count > 0,
            () => $"the stop's frames, the callback, the library's two and the component's, where the frames list shows {Rows()}");
        Assert.True(debug.FrameRows.Count == 3 && debug.FrameRows[0].Frame?.Source?.Name == "Counter.razor"
            && debug.FrameRows[1] is { Frame: null, IsExpanded: false } run && run.Said(debug.Frames).English == "2 frames of Library"
            && debug.FrameRows[2].Frame?.Name.EndsWith("Counter.OnInitialized", StringComparison.Ordinal) == true,
            $"The frames list shows {Rows()}, where it shows the callback, the library's frames as one closed row of the library's, and the component's OnInitialized");
        Passenger.App.Mcp.DebugSnapshot answer = Assert.IsType<Passenger.App.Mcp.DebugSnapshot>(
            Ui.Await(new Passenger.App.Mcp.PassengerTools(window).GetDebugState(), "an agent's answer at the stop", TimeSpan.FromMinutes(1)));
        Assert.True(answer.Frames.Count == 3 && answer.Frames[1] == "1-2: 2 frames of Library"
            && answer.Frames[0].StartsWith("0: Wasm.dll!", StringComparison.Ordinal) && answer.Frames[2].StartsWith("3: Wasm.dll!Wasm.Pages.Counter.OnInitialized at ", StringComparison.Ordinal),
            $"An agent's answer lists the frames as\n{string.Join('\n', answer.Frames)}\nwhere the Debug window folds them as {Rows()}");
    }

    /// <summary>A tracepoint naming what isn't there, and a breakpoint whose condition is false, in a loop the page runs: the tracepoint's line says
    /// at each turn that it can't be read, and the page runs on to the next breakpoint; then Step Over goes over a call of it to the
    /// next line, the tracepoint logging and neither stopping (#4262).</summary>
    private static void BreakpointsThatDontStopArePassed(MainWindow window, string counter)
    {
        BreakpointStore breakpoints = window.Debugger.Breakpoints;
        LineBreakpoint traced = breakpoints.Set(counter, LineOf(counter, "int before = currentCount;"), null);
        breakpoints.Update(traced, enabled: true, suspend: false, condition: null, hitCondition: null, logMessage: "turn {turn} of {missing}.");
        LineBreakpoint never = breakpoints.Set(counter, LineOf(counter, "currentCount = before + turn;"), null);
        breakpoints.SetCondition(never, "turn == 99", null);
        int call = LineOf(counter, "Tally(3);");
        LineBreakpoint before = breakpoints.Set(counter, call, null);
        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => window.Debugger.Session is { State: DebugState.Paused } && Stopped(window, counter) == call,
            () => $"the page to run past a tracepoint it can't read to the next breakpoint ({Sessions(window)}, the editor at {Stopped(window, counter) + 1}; {Consoles(window)})", TimeSpan.FromMinutes(1));
        Assert.Equal(1, Logged("turn 1 of <"));
        Ui.Run(window, AppActions.StepOver);
        Ui.WaitFor(() => window.Debugger.Session is { State: DebugState.Paused } && Stopped(window, counter) != call,
            () => $"the step over the call to end ({Sessions(window)}; {Consoles(window)})", TimeSpan.FromMinutes(1));
        Assert.True(Stopped(window, counter) == call + 1, $"Step Over ended at line {Stopped(window, counter) + 1}, not at {call + 2}, past the call it was asked to go over ({Consoles(window)})");
        Ui.WaitFor(() => Logged("turn 3 of <") == 1, () => $"the tracepoint's lines of the call stepped over ({Consoles(window)})");
        Assert.Equal((2, 1), (Logged("turn 1 of <"), Logged("turn 2 of <")));
        foreach (LineBreakpoint gone in (LineBreakpoint[])[traced, never, before])
        {
            breakpoints.Remove(gone);
        }

        int Logged(string line) => window.Debugger.Output(window.Debugger.Session).ToString().Split(line).Length - 1;
    }

    /// <summary>Step Over from the component's first line goes to the next, and Variables shows the field it set under this,
    /// and a property read by its getter as its row is opened.</summary>
    private static void SteppedWithItsField(MainWindow window, string counter, int set)
    {
        Ui.Run(window, AppActions.StepOver);
        Ui.WaitFor(() => window.Debugger.Session is { State: DebugState.Paused } && Stopped(window, counter) == set + 1,
            () => $"Step Over to go to the next line, {set + 2} ({Sessions(window)}, the editor at {Stopped(window, counter) + 1})", TimeSpan.FromMinutes(1));
        DebugModel view = window.BottomPanel.Debug;
        Ui.WaitFor(() => view.Tree.Rows.Any(r => r.Depth == 0 && r.Name == "this"), () => $"the component as this in Variables ({Rows(view)})");
        VariableNode self = view.Tree.Rows.First(r => r.Depth == 0 && r.Name == "this");
        Task opened = view.Tree.Expand(self);
        Ui.WaitFor(() => opened.IsCompleted, "this's rows");
        Assert.True((self.Children ?? []).Any(c => c.Name == "currentCount" && c.Value == "41" && c.Type == "int"),
            $"Variables showed the component's field set by the line stepped over as {string.Join("; ", (self.Children ?? []).Select(c => $"{c.Name} = {c.Value} ({c.Type})"))}");
        Assert.Contains(self.Children!, c => c.Name == "greeting" && c.Value == "\"hello\"");
        // A property the proxy reads only by its getter, read once its row is opened.
        VariableNode loud = self.Children!.First(c => c.Name == "Loud");
        Assert.True(loud.IsLazy, $"Variables read Loud before its row was opened, as {loud.Value}");
        Task read = view.Tree.Expand(loud);
        Ui.WaitFor(() => read.IsCompleted && loud.ReadAs is not null, "Loud's getter to be read");
        Assert.True(loud.ReadAs is { Value: "\"HELLO\"", Type: "string" },
            $"Loud's getter read as {loud.ReadAs!.Value} ({loud.ReadAs.Type}), where it returns \"HELLO\"");
    }

    /// <summary>Ends the network service of the browser this process started for debugging, alone, as a crash ends it: each
    /// of the browser's processes whose command line names the service. How many it ended.</summary>
    private static int EndNetworkService()
    {
        static IEnumerable<int> Under(int id) => DotnetProcesses.StartedBy(id).SelectMany(child => (int[])[child, .. Under(child)]);
        int[] services = [.. DotnetProcesses.StartedBy(Environment.ProcessId)
            .Where(id => DotnetProcesses.Describe(id)?.CommandLine.Contains("--remote-debugging-port=", StringComparison.Ordinal) == true)
            .SelectMany(Under).Where(id => DotnetProcesses.Describe(id)?.CommandLine.Contains("network.mojom.NetworkService", StringComparison.Ordinal) == true)];
        foreach (int service in services)
        {
            OwnProcess.Of(service).Kill(alone: true, waited: true);
        }
        return services.Length;
    }

    /// <summary>The last lines the debugging browser wrote, as the IDE's log keeps them, but for its verbose ones (the system
    /// updater's it starts) and its headless display's.</summary>
    private static string BrowserSaid()
    {
        string tag = $"[{ChromiumBrowsers.Find(null)?.Name}] ";
        return string.Join("\n", Ui.Shared(IdeLog.PathOf(IdeLog.Debugger)).Split('\n')
            .Where(l => l.Contains(tag, StringComparison.Ordinal) && !l.Contains(":VERBOSE", StringComparison.Ordinal) && !l.Contains("CVDisplayLink", StringComparison.Ordinal))
            .TakeLast(12));
    }

    /// <summary>The line (from zero) of a file's text.</summary>
    private static int LineOf(string path, string code) => File.ReadAllLines(path).ToList().FindIndex(l => l.Contains(code, StringComparison.Ordinal)) is int line and >= 0 ? line
        : throw new InvalidOperationException($"{Path.GetFileName(path)} has no line with {code}");

    /// <summary>The line (from zero) the window shows the program stopped at in a file, or -1.</summary>
    private static int Stopped(MainWindow window, string path) =>
        window.EditorArea.Active is { } active && PathNames.Same(active.Path, path)
        && window.EditorArea.CodeEditor.LineMarks.FirstOrDefault(m => m.Kind == LineMarkKind.ExecutionPoint) is { } mark ? mark.Line : -1;

    /// <summary>Whether the window said a Blazor Web App's components in the browser are not debugged, as its browser could not start.</summary>
    private static bool BrowserRefused(MainWindow window) => window.Status?.Contains("components in the browser are not debugged", StringComparison.Ordinal) == true;

    private static string Sessions(MainWindow window) =>
        string.Join(", ", window.Debugger.Tabs.Select(t => $"{t.Name}: {t.Session?.State.ToString() ?? "none"}"));

    private static string Consoles(MainWindow window) =>
        string.Join("\n---\n", window.Debugger.Tabs.Select(t => $"{t.Name}:\n{t.Console.Document.Snapshot}"));

    private static string Rows(DebugModel view) => string.Join("; ", view.Tree.Rows.Where(r => r.Depth == 0).Select(r => $"{r.Name} = {r.Value} ({r.Type})"));

    private static void End(MainWindow window)
    {
        if (window.Debugger.IsDebugging || window.IsRunning)
        {
            Assert.Null(window.Actions.Run(AppActions.StopAll)?.Shown);
            Ui.WaitFor(() => !window.Debugger.IsDebugging && !window.IsRunning, () => $"the app to end ({Sessions(window)})", TimeSpan.FromMinutes(1));
        }
        window.Close();
    }
}

/// <summary>The Blazor Web App and standalone WebAssembly app <see cref="BlazorBrowserDebuggingTests"/> shares across its
/// steps, made, restored and built once in parallel: each step only writes the http launch profile it runs with, gating
/// ports and holding .wasm requests through environment variables.</summary>
public sealed class BlazorBrowserApps : IAsyncLifetime
{
    /// <summary>What a server made with code-holding writes after its held file's name once the page first asks for its code.</summary>
    public const string Asked = ".asked";

    /// <summary>The longest dotnet new or dotnet build may take.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(3);

    /// <summary>The component the browser renders: its OnInitialized sets its fields a line at a time.</summary>
    private const string Counter = """
        @page "/counter"
        @rendermode @(new InteractiveWebAssemblyRenderMode(prerender: false))
        @inject NavigationManager Navigation

        <p role="status">Current count: @currentCount</p>

        @code {
            private int currentCount;
            private string greeting = "hello";
            private string Loud => greeting.ToUpperInvariant();

            protected override void OnInitialized()
            {
                if (Navigation.Uri.EndsWith("?fails", StringComparison.Ordinal)) throw new InvalidOperationException("no count today");
                currentCount = 41;
                currentCount++;
                greeting = greeting + " world";
            }
        }

        """;

    private const string Initialized = "        greeting = greeting + \" world\";\n";
    private const string Tallying = "        Tally(1);\n        Tally(3);\n        greeting = greeting + \".\";\n";
    private const string Tally = "    private void Tally(int most)\n    {\n        for (int turn = 1; turn <= most; turn++)\n        {\n            int before = currentCount;\n"
        + "            currentCount = before + turn;\n        }\n    }\n";
    private const string CallingBack = "        Library.Twice.Call(() =>\n        {\n            greeting = greeting + \"!\";\n        });\n";

    private string wasmLaunchSettings = string.Empty;
    private string bwaLaunchSettings = string.Empty;
    private string? bwaFolder;
    private string? libraryFolder;

    public string WasmFolder { get; private set; } = string.Empty;

    /// <summary>The newest .NET 10 SDK installed (a release); null where there is none.</summary>
    public string? Net10Sdk { get; private set; }

    public string WasmCounter => Path.Combine(WasmFolder, "Pages", "Counter.razor");

    public string BwaFolder => bwaFolder ?? throw new InvalidOperationException("Bwa was not created because no Chromium browser was found");

    public string BwaServer => Path.Combine(BwaFolder, "Bwa", "Bwa.csproj");

    public string BwaClient => Path.Combine(BwaFolder, "Bwa.Client", "Bwa.Client.csproj");

    public string BwaLayout => Path.Combine(BwaFolder, "Bwa", "Components", "Layout", "MainLayout.razor");

    public string BwaCounter => Path.Combine(BwaFolder, "Bwa.Client", "Pages", "Counter.razor");

    public async ValueTask InitializeAsync()
    {
        Net10Sdk = await BrowserRefreshApps.Net10SdkAsync();
        List<Task> tasks = [PrepareWasmAsync()];
        if (ChromiumBrowsers.Find(null) is not null)
        {
            tasks.Add(PrepareBwaAsync());
        }
        await Task.WhenAll(tasks);
    }

    public ValueTask DisposeAsync()
    {
        if (WasmFolder.Length > 0)
        {
            TestFolders.Delete(WasmFolder);
        }
        if (libraryFolder is not null)
        {
            TestFolders.Delete(libraryFolder);
        }
        if (bwaFolder is not null)
        {
            TestFolders.Delete(bwaFolder);
        }
        return ValueTask.CompletedTask;
    }

    /// <summary>Writes Wasm's http launch profile for <paramref name="port"/> from the clean template.</summary>
    public void ProfileWasm(int port) => WriteProfile(Path.Combine(WasmFolder, "Properties", "launchSettings.json"), wasmLaunchSettings, port, null, null, null);

    /// <summary>Writes Bwa's http launch profile from the clean template with the port, URL, gate and hold file given.</summary>
    public void ProfileBwa(int port, string? gate = null, string? codeHeld = null, string? launchUrl = null) =>
        WriteProfile(Path.Combine(BwaFolder, "Bwa", "Properties", "launchSettings.json"), bwaLaunchSettings, port, gate, codeHeld, launchUrl);

    private async Task PrepareWasmAsync()
    {
        string folder = PathNames.Canonical(TestFolders.Unowned("blazor-wasm-"));
        string library = PathNames.Canonical(TestFolders.Unowned("blazor-library-"));
        await TestFolders.PrepareAsync(async () =>
        {
            await MakeAsync(folder, "blazorwasm", "Wasm");
            string counter = Path.Combine(folder, "Pages", "Counter.razor");
            File.WriteAllText(counter, Counter.Replace("@rendermode @(new InteractiveWebAssemblyRenderMode(prerender: false))\n", string.Empty, StringComparison.Ordinal)
                .Replace(Initialized, Initialized + Tallying + CallingBack, StringComparison.Ordinal)
                .Replace("    protected override void OnInitialized()", Tally + "\n    protected override void OnInitialized()", StringComparison.Ordinal));
            WriteLibrary(library, Path.Combine(folder, "Wasm.csproj"));
            wasmLaunchSettings = File.ReadAllText(Path.Combine(folder, "Properties", "launchSettings.json"));
            string project = Path.Combine(folder, "Wasm.csproj");
            await Restore.RunAsync(project);
            await BuildAsync(project);
            WasmFolder = folder;
            libraryFolder = library;
        }, folder, library);
    }

    private async Task PrepareBwaAsync()
    {
        string folder = PathNames.Canonical(TestFolders.Unowned("blazor-bwa-"));
        await TestFolders.PrepareAsync(async () =>
        {
            await MakeAsync(folder, "blazor", "Bwa", "--interactivity", "WebAssembly", "--no-https");
            string layout = Path.Combine(folder, "Bwa", "Components", "Layout", "MainLayout.razor");
            File.AppendAllText(layout, "\n@code {\n    private string served = \"on the server\";\n\n    protected override void OnInitialized()\n    {\n        served = served.ToUpperInvariant();\n    }\n}\n");
            File.WriteAllText(Path.Combine(folder, "Bwa.Client", "Pages", "Counter.razor"), Counter);
            string serverDir = Path.Combine(folder, "Bwa");
            string program = Path.Combine(serverDir, "Program.cs");
            string text = HeldPort.Gated(File.ReadAllText(program));
            const string Built = "var app = builder.Build();";
            Assert.Contains(Built, text, StringComparison.Ordinal);
            File.WriteAllText(program, text.Replace(Built, Built + "\n" + $$"""
                if (System.Environment.GetEnvironmentVariable("CODE_HELD") is { Length: > 0 } codeHeld)
                {
                    int asked = 0;
                    app.Use(async (context, next) =>
                    {
                        if (context.Request.Path.Value?.EndsWith(".wasm", System.StringComparison.Ordinal) == true)
                        {
                            if (System.Threading.Interlocked.Exchange(ref asked, 1) == 0)
                            {
                                System.IO.File.WriteAllText(codeHeld + "{{Asked}}", string.Empty);
                            }
                            while (!System.IO.File.Exists(codeHeld))
                            {
                                await System.Threading.Tasks.Task.Delay(50);
                            }
                        }
                        await next();
                    });
                }

                """, StringComparison.Ordinal));
            bwaLaunchSettings = File.ReadAllText(Path.Combine(serverDir, "Properties", "launchSettings.json"));
            string server = Path.Combine(serverDir, "Bwa.csproj");
            await Restore.RunAsync(server);
            await BuildAsync(server);
            bwaFolder = folder;
        }, folder);
    }

    private static void WriteProfile(string settings, string template, int port, string? gate, string? codeHeld, string? launchUrl)
    {
        JsonNode launch = JsonNode.Parse(template)!;
        JsonNode http = launch["profiles"]!["http"]!;
        http["applicationUrl"] = port == 0 ? "http://127.0.0.1:0" : $"http://localhost:{port.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        http["launchUrl"] = launchUrl ?? "counter";
        http["launchBrowser"] = false;
        if (gate is not null)
        {
            ((http["environmentVariables"] ??= new JsonObject()).AsObject())[HeldPort.GateVariable] = gate;
        }
        if (codeHeld is not null)
        {
            ((http["environmentVariables"] ??= new JsonObject()).AsObject())["CODE_HELD"] = codeHeld;
        }
        File.WriteAllText(settings, launch.ToJsonString());
    }

    private static void WriteLibrary(string library, string project)
    {
        TestFolders.Write(library, "Library.csproj",
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(library, "Twice.cs", """
            using System;
            using System.Runtime.CompilerServices;

            namespace Library;

            public static class Twice
            {
                [MethodImpl(MethodImplOptions.NoInlining)]
                public static void Call(Action action)
                {
                    Again(action);
                    Again(action);
                }

                [MethodImpl(MethodImplOptions.NoInlining)]
                private static void Again(Action action)
                {
                    action();
                }
            }

            """);
        string text = File.ReadAllText(project);
        Assert.Contains("</Project>", text, StringComparison.Ordinal);
        File.WriteAllText(project, text.Replace("</Project>", $"  <ItemGroup>\n    <ProjectReference Include=\"{Path.Combine(library, "Library.csproj")}\" "
            + "SetConfiguration=\"Configuration=Release\" />\n  </ItemGroup>\n</Project>", StringComparison.Ordinal));
    }

    private static async Task MakeAsync(string folder, string template, string name, params string[] options)
    {
        ChildResult made = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(
            ["new", template, "--output", folder, "--name", name, "--framework", TestProjects.Framework, "--no-restore", .. options]), limit: Limit.Scaled());
        Assert.True(made.Succeeded, $"dotnet new {template} did not make the test's app (exit code {made.ExitCode}):\n{made.Output}{made.Error}");
        TestFolders.Write(folder, "nuget.config", "<configuration>\n  <packageSources><clear /><add key=\"local\" value=\"feed\" /></packageSources>\n</configuration>\n");
        Directory.CreateDirectory(Path.Combine(folder, "feed"));
    }

    private static async Task BuildAsync(string project)
    {
        ChildResult built = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", project, "-nologo", "-v:q", "--no-restore"]), limit: Limit.Scaled());
        Assert.True(built.Succeeded, $"{Path.GetFileName(project)} did not build: {built.Output}{built.Error}");
    }
}
