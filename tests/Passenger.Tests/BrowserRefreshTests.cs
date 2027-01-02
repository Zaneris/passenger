using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>The SDK's own browser refresh under the debugger with Hot Reload, keeping a page up as dotnet watch does: a
/// Blazor app (<see cref="BellApp"/>) debugged, the page's refresh client the test's own, speaking as the SDK's client
/// in a page does with no browser (<see cref="RefreshClient"/>). A wwwroot stylesheet saved in the editor is applied in
/// place and served as saved, a component's scoped CSS another program wrote or deleted is bundled again and applied,
/// another static file changed reloads the page, and an applied update refreshes it: on the SDK the machine builds
/// with, and on .NET 10's SDK, which speaks the earlier way, where one is installed; and a Blazor Web App with
/// WebAssembly components, whose client's build makes its pages' browser tools, is kept up too. Debugged through the
/// window, so run alone.</summary>
[Collection(ProcessAlone.Name)]
public sealed class BrowserRefreshTests(BrowserRefreshApps apps) : IClassFixture<BrowserRefreshApps>
{
    /// <summary>Under debug a page's stylesheets apply in place, its other files reload it and an update refreshes
    /// it.</summary>
    [AvaloniaFact]
    public void A_debugged_pages_static_files_reach_it_in_place()
    {
        Flow.StepApart(nameof(Under_debug_a_pages_stylesheets_apply_in_place_its_other_static_files_reload_it_and_an_update_refreshes_it), () => new BrowserRefreshTests(apps),
            test => test.Under_debug_a_pages_stylesheets_apply_in_place_its_other_static_files_reload_it_and_an_update_refreshes_it());
    }

    /// <summary>A Blazor Web App with WebAssembly components keeps its page up through its client's browser
    /// tools.</summary>
    [AvaloniaFact]
    public void A_blazor_web_apps_page_stays_up_through_its_clients_tools()
    {
        Flow.StepApart(nameof(A_Blazor_Web_App_with_WebAssembly_components_keeps_its_page_up_through_its_clients_browser_tools), () => new BrowserRefreshTests(apps),
            test => test.A_Blazor_Web_App_with_WebAssembly_components_keeps_its_page_up_through_its_clients_browser_tools());
    }

    /// <summary>An update sent to the pages as their server comes to a stop, an exception of its own say: what they made of it is told once
    /// they have said it, the server standing there still, never only once it goes on.</summary>
    [AvaloniaFact]
    public void A_pages_word_of_an_edit_is_told_though_its_server_stands_at_a_stop()
    {
        bool runs = true;
        int told = 0;
        string file = PathNames.Canonical(Path.Combine(Path.GetTempPath(), "Counter.razor"));
        TaskCompletionSource<BrowserTook> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        BrowserHalf half = new(_ => "as edited", _ => "as built") { Pages = _ => answer.Task, BothRun = () => runs, Answered = () => told++ };
        half.Add("net10.0", [new Passenger.Roslyn.Extension.HotReloadModuleUpdate(Guid.NewGuid(), "App", [], [], [], [], [], [], [], [], []) { Files = [file] }]);
        Task<BrowserEdits> sent = half.SendAsync();
        runs = false;
        Assert.Empty(Ui.Await(sent, "the update to be left with the pages").Files);
        Assert.Equal((file, 0), (Assert.Single(half.Waiting), told));

        answer.SetResult(new BrowserTook(1, null));
        Ui.WaitFor(() => told == 1, "the pages' answer to be heard while the server stands");
        BrowserEdits took = Ui.Await(half.SendAsync(), "what the pages made of it");
        Assert.Equal((file, 1), (Assert.Single(took.Files), took.Pages));
        Assert.Empty(half.Waiting);
        Assert.Empty(half.Kept);
    }

    private void Under_debug_a_pages_stylesheets_apply_in_place_its_other_static_files_reload_it_and_an_update_refreshes_it()
    {
        KeptUp(apps.BellDefaultFolder);
    }

    [AvaloniaFact]
    public void On_the_NET_10_SDK_a_pages_stylesheets_apply_in_place_its_other_static_files_reload_it_and_an_update_refreshes_it()
    {
        Assert.SkipWhen(apps.Net10Sdk is null, "No .NET 10 SDK (a release, not a preview) is installed");
        KeptUp(apps.BellNet10Folder!);
    }

    /// <summary>A Blazor Web App with WebAssembly components on the tests' framework (.NET 10), built with the machine's SDK,
    /// whose browser tools (and the key Passenger proves itself with) its WebAssembly client's build makes: debugged, its page
    /// is kept up, a wwwroot stylesheet saved in the editor applied in place, with no word that it is not; and an edit of a
    /// component its page runs in the browser is called applied there only at the page's own word.</summary>
    private void A_Blazor_Web_App_with_WebAssembly_components_keeps_its_page_up_through_its_clients_browser_tools()
    {
        string folder = apps.BwaFolder;
        string app = Path.Combine(folder, "Bwa");
        MainWindow window = Ui.OpenFolder(folder);
        RefreshClient? client = null;
        try
        {
            // No browser debugs the client, so only the refresh client is a page.
            window.ApplySettings(window.Settings with { Browser = Path.Combine(folder, "no-browser", "chrome") });
            Ui.WaitFor(() => window.Configurations.Any(c => c.Name == "Bwa: http"), "Bwa's http configuration", TimeSpan.FromMinutes(2));
            Assert.True(window.SelectConfiguration("Bwa: http"));
            Ui.Launched(window, window.DebugAsync(), "Bwa to start under the debugger", TimeSpan.FromMinutes(3));
            Func<string> console = () => window.BottomPanel.Debug.Console.Document.Snapshot.ToString();
            Assert.Contains("<h1>Counter</h1>", BellApp.Page(window, console), StringComparison.Ordinal);
            Assert.False(console().Contains("the browser is not kept up", StringComparison.Ordinal), $"Passenger keeps no page up:\n{console()}");
            int port = HeardPorts.Of(console, "the app");
            client = Ui.AwaitPumped(Waiting.Apart(() => RefreshClient.ConnectAsync(port)), "the page's refresh client to connect to Passenger through the app");

            window.OpenFile(Path.Combine(app, "wwwroot", "app.css"));
            Ui.Settle();
            BellApp.Edit(window, "html, body {", ".kept-up-in-place { color: rebeccapurple; }\n\nhtml, body {");
            Assert.True(window.Perform(AppActions.Save), $"Save could not run: {window.Status}");
            Told(window, client, "UpdateStaticFile", "app.css", console);
            Assert.Contains("kept-up-in-place", Served(port, "/app.css"), StringComparison.Ordinal);
            Ui.WaitFor(() => console().Contains("Hot Reload: app.css applied in 1 page", StringComparison.Ordinal), () => $"the console to say where app.css went:\n{console()}");

            client = InTheBrowserOnlyByThePagesWord(window, port, client, Path.Combine(folder, "Bwa.Client", "Pages"));
        }
        finally
        {
            End(window, client);
        }
    }

    /// <summary>Components of the browser's half edited and applied: run in the browser by the pages that say so, one closed
    /// meanwhile no part of it; a page that comes later given the update anew; one asleep, which says nothing, leaving the
    /// file named as old there, with the restart a click away and the flame's dot kept, applied again or edited back, as a page
    /// may run either; a file no page was sent leaves once edited back; and the restart asked by the click runs the edits
    /// in both halves. The page left open, for the caller to close.</summary>
    private static RefreshClient InTheBrowserOnlyByThePagesWord(MainWindow window, int port, RefreshClient awake, string pages)
    {
        string counter = Path.Combine(pages, "Counter.razor");
        string note = Path.Combine(pages, "Note.razor");
        RefreshClient Page() => Ui.AwaitPumped(Waiting.Apart(() => RefreshClient.ConnectAsync(port)), "another page's refresh client to connect");
        void Close(RefreshClient page) => Ui.AwaitPumped(Waiting.Apart(async () => { await page.DisposeAsync(); return true; }), "a page's refresh client to close");
        HotReloadOutcome Applied(string path, string was, string now)
        {
            window.OpenFile(path);
            Ui.Settle();
            if (was != now)
            {
                BellApp.Edit(window, was, now);
            }
            Assert.True(window.Perform(AppActions.ApplyHotReloadChanges), $"Apply Hot Reload Changes could not run: {window.Status}");
            Ui.WaitFor(() => window.Actions.Work.Of(AppActions.ApplyHotReloadChanges) is null, () => $"the apply to end ({window.Status})", TimeSpan.FromMinutes(2));
            return window.Debugger.LastApplied!;
        }
        bool Dot() => window.GetVisualDescendants().OfType<Avalonia.Controls.Button>().First(b => b.Name == "HotReloadButton").Classes.Contains(StyleClasses.Waiting);

        Close(Page());
        HotReloadOutcome ran = Applied(counter, "<h1>Counter</h1>", "<h1>Tally</h1>");
        Assert.True(ran is { Result: HotReloadResult.Applied, KeptInBrowser.Count: 0 } && ran.RunInBrowser.SequenceEqual([counter]) && !Dot(),
            $"The open page took the edit, the other gone: {ran.Said}; it heard:\n{awake.Said}");

        RefreshClient asleep = Page();
        Assert.True(asleep.GivenFirst == 1, $"A page opened after the edit loads the code as built, and was given {asleep.GivenFirst} updates");
        asleep.Answers = null;
        HotReloadOutcome unheard = Applied(counter, "<h1>Tally</h1>", "<h1>Score</h1>");
        Assert.True(unheard.Result == HotReloadResult.Applied && unheard.KeptInBrowser.SequenceEqual([counter]) && unheard.RunInBrowser.Count == 0,
            $"One of two pages said nothing of the edit, and it is called applied: {unheard.Said}");
        Assert.True(window.StatusPlace is not null, "What was said offers no restart");
        Assert.True(Dot(), "The flame lost its dot, as if every page ran the edit");
        Assert.True(Applied(counter, "Score", "Score").KeptInBrowser.SequenceEqual([counter]), "Applied again, the browser's old code is passed over");
        Assert.True(Applied(counter, "<h1>Score</h1>", "<h1>Tally</h1>").KeptInBrowser.SequenceEqual([counter]), "Edited back, the page that took the edit runs it still");

        Assert.True(Applied(note, "Kept as built", "Kept as edited").KeptInBrowser.SequenceEqual([counter, note]), "Once a page missed an update none after it is sent, and nothing says so");
        Assert.True(Applied(note, "Kept as edited", "Kept as built").KeptInBrowser.SequenceEqual([counter]), "A file no page was sent reads as every page runs it, and is called old");

        Close(asleep);
        DebugSession before = window.Debugger.Session!;
        window.StatusPlace!.Go();
        Ui.WaitFor(() => window.Debugger.Session is { State: DebugState.Running } now && now != before, () => $"the program to restart ({window.Status})", TimeSpan.FromMinutes(3));
        Ui.Settle();
        Assert.True(window.Debugger.KeptInBrowser.Count == 0 && !Dot(), "The program runs the edits in both halves, and the flame still has its dot");
        return awake;
    }

    /// <summary>The app in <paramref name="folder"/> debugged, each change told to its page as the SDK's client hears
    /// it.</summary>
    private static void KeptUp(string folder)
    {
        MainWindow window = Ui.OpenFolder(folder);
        RefreshClient? client = null;
        try
        {
            Ui.WaitFor(() => window.Configurations.Any(c => c.Name == "Bell: http"), "Bell's http configuration", TimeSpan.FromMinutes(2));
            Assert.True(window.SelectConfiguration("Bell: http"));
            Ui.Launched(window, window.DebugAsync(), "Bell to start under the debugger", TimeSpan.FromMinutes(3));
            Func<string> console = () => window.BottomPanel.Debug.Console.Document.Snapshot.ToString();
            Assert.Contains("<h1>Counter</h1>", BellApp.Page(window, console), StringComparison.Ordinal);
            Assert.False(console().Contains("the browser is not kept up", StringComparison.Ordinal), $"Passenger keeps no page up:\n{console()}");
            int port = HeardPorts.Of(console, "the app");
            client = Ui.AwaitPumped(Waiting.Apart(() => RefreshClient.ConnectAsync(port)), "the page's refresh client to connect to Passenger through the app");

            window.OpenFile(Path.Combine(folder, "wwwroot", "app.css"));
            Ui.Settle();
            BellApp.Edit(window, "html, body {", ".kept-up-in-place { color: rebeccapurple; }\n\nhtml, body {");
            Assert.True(window.Perform(AppActions.Save), $"Save could not run: {window.Status}");
            Told(window, client, "UpdateStaticFile", "app.css", console);
            Assert.Contains("kept-up-in-place", Served(port, "/app.css"), StringComparison.Ordinal);
            Ui.WaitFor(() => console().Contains("Hot Reload: app.css applied in 1 page", StringComparison.Ordinal), () => $"the console to say where app.css went:\n{console()}");

            File.AppendAllText(Path.Combine(folder, "Components", "Layout", "MainLayout.razor.css"), "\n.kept-up-scoped {\n    color: rebeccapurple;\n}\n");
            Told(window, client, "UpdateStaticFile", "Bell.styles.css", console);
            Assert.Contains("kept-up-scoped", Served(port, "/Bell.styles.css"), StringComparison.Ordinal);

            File.Delete(Path.Combine(folder, "Components", "Layout", "MainLayout.razor.css"));
            Told(window, client, "UpdateStaticFile", "Bell.styles.css", console, times: 2);
            string bundled = Served(port, "/Bell.styles.css");
            Assert.DoesNotContain("kept-up-scoped", bundled, StringComparison.Ordinal);
            Assert.Contains("NavMenu.razor", bundled, StringComparison.Ordinal);

            string favicon = Path.Combine(folder, "wwwroot", "favicon.png");
            File.WriteAllBytes(favicon, [.. File.ReadAllBytes(favicon), 0]);
            Told(window, client, "UpdateStaticFile", "favicon.png", console);

            window.OpenFile(Path.Combine(folder, "Components", "Pages", "Counter.razor"));
            Ui.Settle();
            BellApp.Edit(window, "<h1>Counter</h1>", "<h1>Tally</h1>");
            Assert.True(window.Perform(AppActions.ApplyHotReloadChanges), $"Apply Hot Reload Changes could not run: {window.Status}");
            Told(window, client, "RefreshBrowser", null, console);
            Assert.True(window.Debugger.LastApplied is { Result: HotReloadResult.Applied }, $"The edit did not apply: {window.Debugger.LastApplied?.Said}");
        }
        finally
        {
            End(window, client);
        }
    }

    /// <summary>The page's refresh client closed, and the app's session ended with its window.</summary>
    private static void End(MainWindow window, RefreshClient? client)
    {
        if (client is not null)
        {
            Ui.AwaitPumped(Waiting.Apart(async () => { await client.DisposeAsync(); return true; }), "the page's refresh client to close");
        }
        window.Perform(AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        window.Close();
    }

    /// <summary>Waits for the page to be told a message of <paramref name="type"/> (for a path, of it) so many times.</summary>
    private static void Told(MainWindow window, RefreshClient client, string type, string? path, Func<string> console, int times = 1) =>
        Ui.WaitFor(() => client.Heard(type, path, times), () => $"the page to be told {type} {path} {times} times ({window.Status}); it heard:\n{client.Said}\nThe console has:\n{console()}",
            TimeSpan.FromMinutes(2));

    /// <summary>A file the app serves, as it serves it now.</summary>
    private static string Served(int port, string path)
    {
        using HttpClient http = new();
        return Ui.Await(http.GetStringAsync(new Uri($"http://127.0.0.1:{port}{path}")), $"{path} from the app", TimeSpan.FromMinutes(1));
    }
}

/// <summary>The Blazor apps <see cref="BrowserRefreshTests"/> debugs, all generated and restored in parallel once for the
/// class, with the installed .NET 10 SDK resolved once up front.</summary>
public sealed class BrowserRefreshApps : IAsyncLifetime
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(3);

    public string BellDefaultFolder { get; private set; } = string.Empty;

    public string BwaFolder { get; private set; } = string.Empty;

    public string? Net10Sdk { get; private set; }

    public string? BellNet10Folder { get; private set; }

    public async ValueTask InitializeAsync()
    {
        Net10Sdk = await Net10SdkAsync();

        List<Task> tasks =
        [
            PrepareBellAsync(sdk: null, folder => BellDefaultFolder = folder),
            PrepareBwaAsync(),
        ];
        if (Net10Sdk is not null)
        {
            tasks.Add(PrepareBellAsync(Net10Sdk, folder => BellNet10Folder = folder));
        }
        await Task.WhenAll(tasks);
    }

    /// <summary>The newest .NET 10 SDK installed (a release, not a preview); null where there is none.</summary>
    internal static async Task<string?> Net10SdkAsync()
    {
        ChildResult listed = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["--list-sdks"]));
        return listed.Output.Split('\n').Select(line => line.Split(' ')[0].Trim()).Where(version => Regex.IsMatch(version, @"^10\.0\.\d+$"))
            .OrderBy(version => int.Parse(version.Split('.')[2], System.Globalization.CultureInfo.InvariantCulture)).LastOrDefault();
    }

    public ValueTask DisposeAsync()
    {
        if (BellDefaultFolder.Length > 0)
        {
            TestFolders.Delete(BellDefaultFolder);
        }
        if (BwaFolder.Length > 0)
        {
            TestFolders.Delete(BwaFolder);
        }
        if (BellNet10Folder is not null)
        {
            TestFolders.Delete(BellNet10Folder);
        }
        return ValueTask.CompletedTask;
    }

    private static async Task PrepareBellAsync(string? sdk, Action<string> assign)
    {
        string folder = PathNames.Canonical(TestFolders.Unowned("browser-refresh-bell-"));
        await TestFolders.PrepareAsync(async () =>
        {
            Directory.CreateDirectory(folder);
            if (sdk is not null)
            {
                TestFolders.Write(folder, "global.json", $"{{ \"sdk\": {{ \"version\": \"{sdk}\", \"rollForward\": \"disable\" }} }}\n");
            }
            ChildResult made = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(
                ["new", "blazor", "--output", folder, "--name", "Bell", "--framework", TestProjects.Framework, "--interactivity", "Server", "--no-https", "--no-restore"], folder),
                limit: Limit.Scaled());
            Assert.True(made.Succeeded, $"dotnet new blazor did not make the test's app (exit code {made.ExitCode}):\n{made.Output}{made.Error}");
            PatchLaunchSettings(Path.Combine(folder, "Properties", "launchSettings.json"));
            TestFolders.Write(folder, "UpdateProbe.cs", "[assembly: System.Reflection.Metadata.MetadataUpdateHandler(typeof(UpdateProbe))]\n\n"
                + "internal static class UpdateProbe\n{\n    public static void UpdateApplication(Type[]? types) => Console.WriteLine(\"" + BellApp.HandlersRan + "\");\n}\n");
            WriteLocalFeed(folder);
            await Restore.RunAsync(Path.Combine(folder, "Bell.csproj"));
            assign(folder);
        }, folder);
    }

    private async Task PrepareBwaAsync()
    {
        string folder = PathNames.Canonical(TestFolders.Unowned("browser-refresh-bwa-"));
        await TestFolders.PrepareAsync(async () =>
        {
            ChildResult made = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(
                ["new", "blazor", "--output", folder, "--name", "Bwa", "--framework", TestProjects.Framework, "--interactivity", "WebAssembly", "--no-https", "--no-restore"]),
                limit: Limit.Scaled());
            Assert.True(made.Succeeded, $"dotnet new blazor did not make the test's app (exit code {made.ExitCode}):\n{made.Output}{made.Error}");
            string app = Path.Combine(folder, "Bwa");
            TestFolders.Write(folder, "Bwa.Client/Pages/Note.razor", "<p>Kept as built</p>\n");
            PatchLaunchSettings(Path.Combine(app, "Properties", "launchSettings.json"));
            WriteLocalFeed(folder);
            await Restore.RunAsync(Path.Combine(app, "Bwa.csproj"));
            BwaFolder = folder;
        }, folder);
    }

    private static void PatchLaunchSettings(string settings)
    {
        JsonNode launch = JsonNode.Parse(File.ReadAllText(settings))!;
        launch["profiles"]!["http"]!["applicationUrl"] = "http://127.0.0.1:0";
        launch["profiles"]!["http"]!["launchBrowser"] = false;
        File.WriteAllText(settings, launch.ToJsonString());
    }

    private static void WriteLocalFeed(string folder)
    {
        TestFolders.Write(folder, "nuget.config", "<configuration>\n  <packageSources><clear /><add key=\"local\" value=\"feed\" /></packageSources>\n</configuration>\n");
        Directory.CreateDirectory(Path.Combine(folder, "feed"));
    }
}
