using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.CSharp;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Lsp;

namespace Passenger.Tests;

/// <summary>What the C# language server registered to hear of in a folder only Passenger's watchers of its own watch for
/// it, a project's obj: a burst there, a build's or a script's, more at once than macOS's watcher names, still reaches the
/// server, every file of it, as the folder's watcher's bursts do, and so does what a project below another's writes in its
/// own obj, and what was written there unheard once the window comes in front. The class's windows share one project,
/// restored once, but that one test's, which makes its own.</summary>
public sealed class ServerWatchTests : IClassFixture<ServerWatchTests.Project>
{
    private const int Files = 1000;

    /// <summary>How many sources a folder moved in or out holds.</summary>
    private const int Moved = 50;

    private readonly Project project;

    public ServerWatchTests(Project project)
    {
        this.project = project;
        project.Reset();
    }

    /// <summary>What a build writes into obj, or deletes there, reaches the server: a burst of sources and the assets
    /// it rewrote, a thousand deleted side by side, one told come then deleted unheard, and one written unheard once
    /// the window comes in front.</summary>
    [AvaloniaFact]
    public void What_a_build_writes_or_deletes_in_obj_reaches_the_server_heard_or_unheard()
    {
        Flow.StepApart("a build's burst into obj reaches the server, every file and the assets it rewrote", () => new ServerWatchTests(project), t => t.A_builds_burst_into_obj_reaches_the_server_every_file_and_the_assets_it_rewrote());
        Flow.StepApart("a thousand files deleted side by side in obj each reach the server as gone", () => new ServerWatchTests(project), t => t.A_thousand_files_deleted_side_by_side_in_obj_each_reach_the_server_as_gone());
        Flow.StepApart("a source told come then deleted unheard in obj reaches the server as gone", () => new ServerWatchTests(project), t => t.A_source_told_come_then_deleted_unheard_in_obj_reaches_the_server_as_gone());
        Flow.StepApart("a source written unheard in obj reaches the server once the window comes in front", () => new ServerWatchTests(project), t => t.A_source_written_unheard_in_obj_reaches_the_server_once_the_window_comes_in_front());
    }

    /// <summary>Folders moved in and out, and files written before the server's watches are registered or after it was
    /// given its builds, reach it as they stand: the first walks tell it only what no longer stands as it was given
    /// it.</summary>
    [AvaloniaFact]
    public void Folders_moved_and_files_written_before_the_servers_watches_or_its_start_reach_it_as_they_stand()
    {
        Flow.StepApart("a folder of fifty sources moved in reaches Go to File and the server as fifty made, and one deleted unheard as gone", () => new ServerWatchTests(project), t => t.A_folder_of_fifty_sources_moved_in_reaches_go_to_file_and_the_server_as_fifty_made_and_one_deleted_unheard_as_gone());
        Flow.StepApart("a folder of fifty sources moved out leaves Go to File and reaches the server as fifty deletions", () => new ServerWatchTests(project), t => t.A_folder_of_fifty_sources_moved_out_leaves_go_to_file_and_reaches_the_server_as_fifty_deletions());
        Flow.StepApart("while an outside folder's watcher makes its first walk, sources written in the project and in obj reach the server and the window goes quiet", () => new ServerWatchTests(project), t => t.While_an_outside_folders_watcher_makes_its_first_walk_sources_written_in_the_project_and_in_obj_reach_the_server_and_the_window_goes_quiet());
        Flow.StepApart("a server started ahead is told by the first walks only what was written after it was given its builds", () => new ServerWatchTests(project), t => t.A_server_started_ahead_is_told_by_the_first_walks_only_what_was_written_after_it_was_given_its_builds(false));
        Flow.StepApart("a server started ahead with a file written meanwhile is told it by the first walks", () => new ServerWatchTests(project), t => t.A_server_started_ahead_is_told_by_the_first_walks_only_what_was_written_after_it_was_given_its_builds(true));
        Flow.StepApart("files written together before the server's watches are registered cost it a handful of asks, are told it as they come, and a rename reaches them as written", () => new ServerWatchTests(project), t => t.Files_written_together_before_the_servers_watches_are_registered_cost_it_a_handful_of_asks_are_told_it_as_they_come_and_a_rename_reaches_them_as_written());
    }

    /// <summary>A build that writes a thousand sources into obj side by side, as a generator emitting its files does, and
    /// rewrites the project's restore assets among them: the server is told of every source and of the assets.</summary>
    private void A_builds_burst_into_obj_reaches_the_server_every_file_and_the_assets_it_rewrote()
    {
        MainWindow window = project.Open("Program.cs");
        WatchedFiles watched = Watched(window);
        string assets = project.PathOf(Path.Combine("obj", "project.assets.json"));
        DateTime assetsBefore = File.GetLastWriteTimeUtc(assets);
        Told told = new(watched, name => name.StartsWith("Burst", StringComparison.Ordinal) || name == "project.assets.json", gone: false);
        long began = System.Diagnostics.Stopwatch.GetTimestamp();
        window.Perform(AppActions.Build);
        Ui.WaitFor(() => !window.IsBuilding, "the build to end", TimeSpan.FromMinutes(3));
        double built = System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalSeconds;
        Assert.True(window.Status?.Contains("succeeded", StringComparison.Ordinal) == true, $"The build did not succeed: {window.Status}");
        Assert.True(File.GetLastWriteTimeUtc(assets) > assetsBefore, "The build did not rewrite the project's restore assets");
        Assert.Equal(Files, Directory.GetFiles(project.PathOf(Path.Combine("obj", "burst")), "Burst*.cs").Length);
        // Pumped, not settled, so the time is when it happened, not when the work after it ended.
        bool heard = Ui.Pumped(() => told.Count == Files + 1, TimeSpan.FromSeconds(90));
        double after = System.Diagnostics.Stopwatch.GetElapsedTime(began).TotalSeconds;
        told.Dispose();
        Assert.True(heard, $"Of the {Files} sources a build wrote into obj and its restore assets, the language server was told of {told.Count}"
            + $"{(told.Names.Contains("project.assets.json") ? "" : ", not the assets")}: {WatchLog(window)}");
        TestContext.Current.TestOutputHelper?.WriteLine($"A build writing {Files} sources into obj and its assets ended {built:0.00} s after it began; "
            + $"the language server was told of every one {after:0.00} s after it began, in {told.Notifications} notifications; {Recovered(window)}; {Records(window)}");
        window.Close();
    }

    /// <summary>A thousand sources in obj deleted side by side, as a clean or a script deletes them: the server, which hears
    /// of obj only from Passenger's own watcher of it, is told of every one as gone.</summary>
    private void A_thousand_files_deleted_side_by_side_in_obj_each_reach_the_server_as_gone()
    {
        MainWindow window = project.Open("Program.cs");
        WatchedFiles watched = Watched(window);
        string folder = Directory.CreateDirectory(project.PathOf(Path.Combine("obj", "gone"))).FullName;
        string Gone(int i) => Path.Combine(folder, $"Gone{i}.cs");
        Told made = new(watched, name => name.StartsWith("Gone", StringComparison.Ordinal), gone: false);
        ApartScheduler.ForEach("test writer", [.. Enumerable.Range(0, Files)], 0, TestContext.Current.CancellationToken, i => File.WriteAllText(Gone(i), $"static class Gone{i}\n{{\n}}\n"));
        bool heardMade = Ui.Pumped(() => made.Count == Files, TimeSpan.FromSeconds(90));
        made.Dispose();
        Assert.True(heardMade, $"Of the {Files} sources written into obj side by side, the language server was told of {made.Count}: {WatchLog(window)}");

        Told gone = new(watched, name => name.StartsWith("Gone", StringComparison.Ordinal), gone: true);
        long deleted = System.Diagnostics.Stopwatch.GetTimestamp();
        ApartScheduler.ForEach("test writer", [.. Enumerable.Range(0, Files)], 0, TestContext.Current.CancellationToken, i => File.Delete(Gone(i)));
        // Pumped, not settled, so the time is when it happened, not when the work after it ended.
        bool heard = Ui.Pumped(() => gone.Count == Files, TimeSpan.FromSeconds(90));
        double after = System.Diagnostics.Stopwatch.GetElapsedTime(deleted).TotalSeconds;
        gone.Dispose();
        Assert.True(heard, $"Of the {Files} sources deleted side by side in obj, the language server was told {gone.Count} went: {WatchLog(window)}");
        TestContext.Current.TestOutputHelper?.WriteLine($"{Files} sources deleted side by side in obj: the language server was told of every one {after:0.00} s after, "
            + $"in {gone.Notifications} notifications; {Recovered(window)}; {Records(window)}");
        window.Close();
    }

    /// <summary>A source written in obj, which the server is told came, then deleted unheard, as a burst on a busy machine
    /// drops the deletion's event: obj's watcher took the source into its record as it handed it over, so the listing
    /// after the burst finds it gone, and the server is told it went.</summary>
    private void A_source_told_come_then_deleted_unheard_in_obj_reaches_the_server_as_gone()
    {
        MainWindow window = project.Open("Program.cs");
        WatchedFiles watched = Watched(window);
        string obj = PathNames.Canonical(project.PathOf("obj"));
        WatchedTree tree = window.CSharpService!.Watching!.Of(obj)!;
        Ui.WaitFor(() => tree.Ready.IsCompleted, "obj's watcher to have recorded what is in it");
        IDisposable? deaf = null;
        string source = Path.Combine(obj, "Unheard.cs");
        using Told made = new(watched, name => name == "Unheard.cs", gone: false);
        using Told gone = new(watched, name => name == "Unheard.cs", gone: true);
        File.WriteAllText(source, "static class Unheard\n{\n}\n");
        Assert.True(Ui.Pumped(() => made.Count == 1, TimeSpan.FromSeconds(30)), $"The language server was not told of the source written in obj: {WatchLog(window)}");
        bool heardGone;
        try
        {
            deaf = tree.Deaf();
            File.Delete(source);
            tree.Fail(tree.Top, new InternalBufferOverflowException("Too many changes at once; directory listing is required."));
            heardGone = Ui.Pumped(() => gone.Count == 1, TimeSpan.FromSeconds(30));
        }
        finally
        {
            deaf?.Dispose();
        }
        Assert.True(heardGone, $"The language server was never told the source deleted unheard in obj went, so it keeps its document and its problems: {WatchLog(window)}");
        window.Close();
    }

    /// <summary>A source written in obj while obj's watcher heard nothing, as the system drops a change without a word,
    /// reaches the server once the window comes in front, as a person comes back from a terminal: the server's own watchers
    /// look again with the folder's.</summary>
    private void A_source_written_unheard_in_obj_reaches_the_server_once_the_window_comes_in_front()
    {
        MainWindow window = project.Open("Program.cs");
        WatchedFiles watched = Watched(window);
        string obj = PathNames.Canonical(project.PathOf("obj"));
        WatchedTree tree = window.CSharpService!.Watching!.Of(obj)!;
        Ui.WaitFor(() => tree.Ready.IsCompleted, "obj's watcher to have recorded what is in it");
        IDisposable? deaf = null;
        using Told made = new(watched, name => name == "Unheard.cs", gone: false);
        try
        {
            deaf = tree.Deaf();
            File.WriteAllText(Path.Combine(obj, "Unheard.cs"), "static class Unheard\n{\n}\n");
            Ui.Settle();
            Assert.True(made.Count == 0, "The server was told of a source written in obj while obj's watcher heard nothing before the window came in front");

            window.Activate();
            Assert.True(Ui.Pumped(() => made.Count == 1, TimeSpan.FromSeconds(30)),
                $"The language server was never told of the source written unheard in obj once the window came in front, so it never compiles it: {WatchLog(window)}");
        }
        finally
        {
            deaf?.Dispose();
        }
        window.Close();
    }

    /// <summary>A folder of fifty sources moved into the project from elsewhere, which a folder's watcher hears as the folder
    /// alone: Go to File lists every source and the server is told of each as made; one of them deleted after, unheard as a
    /// burst drops it, is found gone by the listing after the burst, and the server told it went.</summary>
    private void A_folder_of_fifty_sources_moved_in_reaches_go_to_file_and_the_server_as_fifty_made_and_one_deleted_unheard_as_gone()
    {
        MainWindow window = project.Open("Program.cs");
        WatchedFiles watched = Watched(window);
        string elsewhere = TestFolders.Create("elsewhere-");
        TestFolders.WriteAll(elsewhere, Enumerable.Range(0, Moved).Select(i => (Path.Combine("Arriving", $"Arriving{i}.cs"), $"static class Arriving{i}\n{{\n}}\n")));
        using Told made = new(watched, name => name.StartsWith("Arriving", StringComparison.Ordinal), gone: false);
        Directory.Move(Path.Combine(elsewhere, "Arriving"), project.PathOf("Arriving"));
        bool heardMade = Ui.Pumped(() => made.Count == Moved, TimeSpan.FromSeconds(60));
        Assert.True(heardMade, $"Of the {Moved} sources in a folder moved into the project, the language server was told of {made.Count} as made: {WatchLog(window)}");
        Ui.PumpUntil(() => Enumerable.Range(0, Moved).All(i => window.FileIndex.Files.Contains(Path.Combine("Arriving", $"Arriving{i}.cs"))), "every source moved in in Go to File");

        FolderWatcher watcher = window.FolderWatcher!;
        IDisposable? deaf = null;
        using Told gone = new(watched, name => name == "Arriving7.cs", gone: true);
        bool heardGone;
        try
        {
            deaf = watcher.Deaf();
            File.Delete(project.PathOf(Path.Combine("Arriving", "Arriving7.cs")));
            watcher.Fail(watcher.Top, new InternalBufferOverflowException("Too many changes at once; directory listing is required."));
            heardGone = Ui.Pumped(() => gone.Count == 1, TimeSpan.FromSeconds(30));
        }
        finally
        {
            deaf?.Dispose();
        }
        Assert.True(heardGone, $"The language server was never told a source of the folder moved in, deleted unheard, went: {WatchLog(window)}");
        Ui.PumpUntil(() => !window.FileIndex.Files.Contains(Path.Combine("Arriving", "Arriving7.cs")), "the source deleted unheard gone from Go to File");
        window.Close();
    }

    /// <summary>A folder of fifty sources the server was told of moved out of the project, which a folder's watcher hears as
    /// the folder alone: Go to File lets every source go, and the server is told of each as gone.</summary>
    private void A_folder_of_fifty_sources_moved_out_leaves_go_to_file_and_reaches_the_server_as_fifty_deletions()
    {
        MainWindow window = project.Open("Program.cs");
        WatchedFiles watched = Watched(window);
        using (Told made = new(watched, name => name.StartsWith("Leaving", StringComparison.Ordinal), gone: false))
        {
            TestFolders.WriteAll(project.Folder, Enumerable.Range(0, Moved).Select(i => (Path.Combine("Leaving", $"Leaving{i}.cs"), $"static class Leaving{i}\n{{\n}}\n")));
            Assert.True(Ui.Pumped(() => made.Count == Moved, TimeSpan.FromSeconds(60)), $"Of the {Moved} sources written, the language server was told of {made.Count}: {WatchLog(window)}");
        }
        Ui.PumpUntil(() => Enumerable.Range(0, Moved).All(i => window.FileIndex.Files.Contains(Path.Combine("Leaving", $"Leaving{i}.cs"))), "every source written in Go to File");

        using Told gone = new(watched, name => name.StartsWith("Leaving", StringComparison.Ordinal), gone: true);
        string elsewhere = Path.Combine(TestFolders.Create("elsewhere-"), "Leaving");
        Ui.PumpUntil(() => IsMoved(project.PathOf("Leaving"), elsewhere), "the folder to be let go of by who reads its sources, just written, as Windows moves it only then");
        bool heardGone = Ui.Pumped(() => gone.Count == Moved, TimeSpan.FromSeconds(60));
        Assert.True(heardGone, $"Of the {Moved} sources in a folder moved out of the project, the language server was told {gone.Count} went: {WatchLog(window)}");
        Ui.PumpUntil(() => !window.FileIndex.Files.Any(f => f.StartsWith("Leaving", StringComparison.Ordinal)), "every source moved out gone from Go to File");
        window.Close();
    }

    private static bool IsMoved(string from, string to)
    {
        try
        {
            Directory.Move(from, to);
            return true;
        }
        catch (Exception held) when (held is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>A folder outside the project watched for the server, its watcher started again with its first walk held, as a
    /// large folder's (the references' packs) went on for minutes on CI's cold Windows disk: a source written in the project
    /// and one written into obj, which a watcher of Passenger's own hears, still reach the server meanwhile, never waiting
    /// behind that walk, and the window goes quiet without it.</summary>
    private void While_an_outside_folders_watcher_makes_its_first_walk_sources_written_in_the_project_and_in_obj_reach_the_server_and_the_window_goes_quiet()
    {
        MainWindow window = project.Open("Program.cs");
        WatchedFiles watched = Watched(window);
        ServerWatches watches = window.CSharpService!.Watching!;
        string inside = PathNames.Canonical(project.Folder);
        (string Folder, bool Recursive)[] outside = [.. watches.Watching.Where(w => !PathNames.Within(w.Folder, inside)).OrderBy(w => w.Recursive)];
        Assert.True(outside.Length > 0, $"No folder outside the project is watched for the language server: {string.Join(", ", watches.Watching)}");
        string walked = outside[0].Folder;
        TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task holding = watches.HoldNextWalk(folder => PathNames.Same(folder, walked), released.Task);
        using Told told = new(watched, name => name is "Meanwhile.cs" or "Beside.cs", gone: false);
        bool heard;
        bool quiet;
        string busy;
        try
        {
            watches.LetGo([walked]).Held.Dispose();
            Assert.True(Ui.Pumped(() => holding.IsCompleted, TimeSpan.FromSeconds(30)), $"The watcher of {walked}, started again, never came to its first walk: {WatchLog(window)}");
            File.WriteAllText(project.PathOf("Meanwhile.cs"), "static class Meanwhile\n{\n}\n");
            File.WriteAllText(project.PathOf(Path.Combine("obj", "Beside.cs")), "static class Beside\n{\n}\n");
            // Pumped, not settled, so a walk that held the IDE's quiet fails here on what it held back, not on the settle.
            heard = Ui.Pumped(() => told.Count == 2, TimeSpan.FromSeconds(30));
            quiet = Ui.Quiet(TimeSpan.FromSeconds(30));
            busy = quiet ? string.Empty : Ui.Busy();
        }
        finally
        {
            released.TrySetResult();
        }
        Assert.True(heard, $"Of Meanwhile.cs written in the project and Beside.cs written into obj, the language server was told only of [{string.Join(", ", told.Names)}] "
            + $"while the watcher of {walked} made its first walk, so what a rename or a build writes waits until a walk of a folder outside the project ends: {WatchLog(window)}");
        Assert.True(quiet, $"The window never went quiet while the watcher of {walked} made its first walk, so every settle, screenshot and test waits out a walk "
            + $"of a folder outside the project, minutes long on a cold disk. Still busy:\n{busy}");
        window.Close();
    }

    /// <summary>A C# server started ahead of the window, which loads its projects from the head start's design-time builds
    /// before the window takes it up and starts the folder's watchers for it: their first walks tell the server of nothing
    /// those builds or the restore before them wrote, which it read as it loaded them, so it says its diagnostics may have
    /// changed no more after its load's word; but a file of its obj another program writes meanwhile, once the server was
    /// given them, is told it.</summary>
    private void A_server_started_ahead_is_told_by_the_first_walks_only_what_was_written_after_it_was_given_its_builds(bool meanwhile)
    {
        string folder = PathNames.Canonical(TestFolders.Create("ahead-"));
        string sum = TestFolders.Write(folder, "Sum.csproj", TestProjects.Library());
        TestFolders.Write(folder, "Helper.cs", "static class Helper\n{\n}\n");
        Restore.Run(sum);
        LaunchOptions launch = LaunchOptions.Parse([folder]);
        HashSet<string> existingLogs = Directory.Exists(CSharpService.LogFolder)
            ? new HashSet<string>(Directory.EnumerateFiles(CSharpService.LogFolder, "server-*.log"), StringComparer.Ordinal)
            : new HashSet<string>(StringComparer.Ordinal);
        DateTime began = DateTime.UtcNow;
        HeadStart ahead = HeadStart.Begin(launch, languageServer: true)!;
        MainWindow window = new() { Width = 1200, Height = 800, HeadStart = ahead };
        bool started = false;
        try
        {
            string log = string.Empty;
            // The server's log as it loads, before any window: its watches of the folder are only the window's to start.
            Ui.PumpUntil(() => Directory.Exists(CSharpService.LogFolder) && new DirectoryInfo(CSharpService.LogFolder).EnumerateFiles("server-*.log")
                .Where(f => !existingLogs.Contains(f.FullName) && f.CreationTimeUtc >= began).Any(f => Ui.Shared(log = f.FullName).Contains(LanguageServer.LoadedNote, StringComparison.Ordinal)),
                "the server started ahead to load Sum", TimeSpan.FromMinutes(2));
            string again = Directory.EnumerateFiles(Path.Combine(folder, "obj"), "*.AssemblyInfo.cs", SearchOption.AllDirectories).Single();
            if (meanwhile)
            {
                File.AppendAllText(again, "// Written again by another program.\n");
            }
            window.Show();
            window.Start(launch);
            started = true;
            Ui.WaitFor(() => window.CSharpService?.IsReady == true, () => $"the window to take up the server started ahead: {window.CSharpService?.State}", TimeSpan.FromMinutes(2));
            Assert.True(PathNames.Same(window.CSharpService!.Session!.Server.LogPath, log), $"The window started a server of its own ({window.CSharpService.Session.Server.LogPath}) in place of the one started ahead ({log})");
            string obj = $"the watcher of {Path.Combine(folder, "obj")} records";
            Ui.WaitFor(() => Ui.Shared(IdeLog.PathOf(IdeLog.Ide)).Contains(obj, StringComparison.Ordinal), $"the first walk of {folder}'s obj for the server");
            // What that walk found is told the server in a turn of its own, which the window's quiet waits for.
            Ui.Settle();
            string[] told = Told(log);
            if (meanwhile)
            {
                Assert.True(told is [{ } only] && only.EndsWith($"Told the server of 1 file changed on disk, {again} first", StringComparison.Ordinal),
                    $"As the window's watchers started, the server was told [{string.Join(" | ", told)}], where it was to be told of {Path.GetFileName(again)} alone, "
                    + "written by another program after it was given the head start's builds, and of none of what they or the restore wrote, which it read as it loaded them");
            }
            else
            {
                Assert.True(told.Length == 0, $"As the window's watchers started, the server was told [{string.Join(" | ", told)}], of what the head start's builds or the "
                    + "restore wrote and it read as it loaded them, so it said its diagnostics may have changed once more after its load's word");
            }
        }
        finally
        {
            if (!started)
            {
                Ui.AwaitPumped(ahead.EndAsync(), "the language server started ahead to end");
            }
            window.Close();
            TestFolders.Delete(folder);
        }

        static string[] Told(string log)
        {
            string[] lines = Ui.Shared(log).Split('\n');
            int loaded = Array.FindIndex(lines, l => l.TrimEnd().EndsWith(LanguageServer.LoadedNote, StringComparison.Ordinal));
            return [.. lines[(loaded + 1)..].Select(l => l.TrimEnd()).Where(l => l.Contains("Told the server of", StringComparison.Ordinal))];
        }
    }

    /// <summary>Closed files the server has read, written again together as a checkout does, before its watches of the folder
    /// are registered (held back here, as a registration may come after its load has ended): while it can't take them in,
    /// the window goes quiet, commands still wait for every one, and the usage counts' look costs the server a handful of
    /// asks however many files; told it as the watches come, a rename asked at once renames them as written, never refused
    /// after a wait for files the server was never told of.</summary>
    private void Files_written_together_before_the_servers_watches_are_registered_cost_it_a_handful_of_asks_are_told_it_as_they_come_and_a_rename_reaches_them_as_written()
    {
        string folder = PathNames.Canonical(TestFolders.Create("registered-late-"));
        string shop = TestFolders.Write(folder, "Shop.csproj", TestProjects.Library());
        string order = TestFolders.Write(folder, "Order.cs", "namespace Shop;\n\npublic class Order\n{\n    public int Total;\n}\n");
        const string Till = "namespace Shop;\n\npublic static class Till\n{\n    public static int Sum(Order order) => order.Total;\n}\n";
        string till = TestFolders.Write(folder, "Till.cs", Till);
        string[] ledgers = [.. Enumerable.Range(0, Ledgers).Select(i => TestFolders.Write(folder, $"Ledger{i}.cs", Ledger(i)))];
        Restore.Run(shop);
        TaskCompletionSource written = new(TaskCreationOptions.RunContinuationsAsynchronously);
        WatchedFiles.HoldRegistrations(folder, written.Task);
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            window.OpenFile(order);
            Ui.Settle();
            Assert.True(window.CSharpService?.IsReady, window.CSharpService?.State.English);
            RoslynSession session = window.CSharpService!.Session!;
            // Read by the server as first written, which it holds until told otherwise.
            Assert.NotNull(Assert.Single(Ui.Await(session.HeldTextsAsync([till]), "the server's text of Till.cs")).Hash);
            int server = session.Server.ProcessId;
            // Each look at what was written asks what that is once, then the texts of the files it found once.
            int looks = 0;
            int asked = 0;
            LanguageServer.Trace = (from, message) =>
            {
                if (from != server || !message.StartsWith("-->", StringComparison.Ordinal))
                {
                    return;
                }
                if (message.Contains(Passenger.Roslyn.Extension.Handlers.DocumentsWritten, StringComparison.Ordinal))
                {
                    Interlocked.Increment(ref looks);
                }
                else if (message.Contains(Passenger.Roslyn.Extension.Handlers.DocumentTexts, StringComparison.Ordinal)
                    && (message.Contains("Till.cs", StringComparison.Ordinal) || message.Contains("Ledger", StringComparison.Ordinal)))
                {
                    Interlocked.Increment(ref asked);
                }
            };
            string now = "// Summed at the till.\n" + Till;
            try
            {
                File.WriteAllText(till, now);
                for (int i = 0; i < Ledgers; i++)
                {
                    File.WriteAllText(ledgers[i], "// Kept in the ledger.\n" + Ledger(i));
                }
                Ui.PumpUntil(() => ledgers.Append(till).All(new HashSet<string>(session.Server.WatchedFiles.Changing().Paths, PathNames.Comparer).Contains),
                    "the folder's watcher to hear Till.cs and the ledgers written");
                // Nothing the server can't take in yet holds the window's quiet, nor lets go of what commands wait for.
                Ui.Settle();
                HashSet<string> changing = new(session.Server.WatchedFiles.Changing().Paths, PathNames.Comparer);
                Assert.True(ledgers.Append(till).All(changing.Contains),
                    $"Once the window went quiet, commands no longer wait for the server to read {ledgers.Append(till).Count(p => !changing.Contains(p))} of the files written, which it can't yet: {WatchLog(window)}");
                Assert.True(Volatile.Read(ref asked) <= Volatile.Read(ref looks) + CSharpService.AskedUntold,
                    $"While the server couldn't take in Till.cs and {Ledgers} ledgers written together, it was asked their texts {asked} times in {looks} looks at what was written, "
                    + $"where each look asks once and no more than {CSharpService.AskedUntold} asks follow them with no word from the server, however long it takes");
            }
            finally
            {
                LanguageServer.Trace = null;
            }
            Assert.DoesNotContain(session.Server.WatchedFiles.Watches, w => w.Folder is { } at && PathNames.Within(at, folder));
            written.SetResult();

            Ui.PlaceAfter(window.EditorArea.CodeEditor, "public int Tot");
            window.EditorArea.CodeEditor.Focus();
            Ui.Run(window, AppActions.Rename);
            Ui.Settle();
            Assert.True(window.Assist.Renaming is not null, "Rename opened no box");
            window.KeyTextInput("Amount");
            Ui.Press(window, "ENTER");
            Ui.Settle();
            Assert.True(File.ReadAllText(till) == now.Replace("order.Total", "order.Amount", StringComparison.Ordinal),
                $"Renaming Total to Amount left Till.cs, written before the server's watches were registered, otherwise: {File.ReadAllText(till)}; it said {window.Status}: {WatchLog(window)}");
            string[] missed = [.. ledgers.Where(l => !File.ReadAllText(l).Contains("order.Amount", StringComparison.Ordinal) || !File.ReadAllText(l).StartsWith("// Kept in the ledger.", StringComparison.Ordinal))];
            Assert.True(missed.Length == 0, $"Renaming Total to Amount left {missed.Length} of the {Ledgers} ledgers written with Till.cs otherwise, {Path.GetFileName(missed.FirstOrDefault())} first; it said {window.Status}");
        }
        finally
        {
            written.TrySetResult();
            window.Close();
            TestFolders.Delete(folder);
        }

        static string Ledger(int i) => $"namespace Shop;\n\npublic static class Ledger{i}\n{{\n    public static int Of(Order order) => order.Total;\n}}\n";
    }

    /// <summary>How many closed sources a checkout writes beside Till.cs in the step of files written before the server's watches.</summary>
    private const int Ledgers = 200;

    /// <summary>The server's watched files, once obj is watched for it by a watcher of Passenger's own whose first walk is done.</summary>
    private WatchedFiles Watched(MainWindow window)
    {
        string obj = PathNames.Canonical(project.PathOf("obj"));
        Ui.WaitFor(() => window.CSharpService?.Watching?.Watching.Contains((obj, true)) == true,
            () => $"obj to be watched for the language server, which watches {string.Join(", ", window.CSharpService?.Watching?.Watching ?? [])}");
        return window.CSharpService!.Session!.Server.WatchedFiles;
    }

    /// <summary>What the IDE's log says the watchers found by listing folders again after a burst of changes, last.</summary>
    private static string Recovered(MainWindow window) =>
        string.Join(" | ", Ui.IdeLog().Split('\n').Where(l => l.Contains("listed", StringComparison.Ordinal) && l.Contains("again after a burst", StringComparison.Ordinal)).TakeLast(4));

    /// <summary>What the IDE's log says each of the server's watchers of its own records, its folders and entries.</summary>
    private static string Records(MainWindow window) =>
        string.Join(" | ", Ui.IdeLog().Split('\n').Where(l => l.Contains($"(process {window.CSharpService!.Session!.Server.ProcessId}): the watcher of", StringComparison.Ordinal) && l.Contains(" records ", StringComparison.Ordinal)));

    /// <summary>What the server's log says of its files watched and told, and the IDE's of the folders watched for it, last.</summary>
    private static string WatchLog(MainWindow window)
    {
        LanguageServer server = window.CSharpService!.Session!.Server;
        IEnumerable<string> lines = Ui.Shared(server.LogPath).Split('\n').Where(l => l.Contains("watched for the server", StringComparison.Ordinal) || l.Contains("Told the server", StringComparison.Ordinal))
            .Concat(Ui.Shared(IdeLog.PathOf(IdeLog.Ide)).Split('\n').Where(l => l.Contains($"(process {server.ProcessId})", StringComparison.Ordinal)));
        return string.Join(" | ", lines.TakeLast(12));
    }

    /// <summary>The names of the files a server is told of from now on that a test looks for, made or changed, or gone.</summary>
    private sealed class Told : IDisposable
    {
        private readonly WatchedFiles watched;
        private readonly Func<string, bool> looked;
        private readonly bool gone;
        private readonly HashSet<string> names = new(StringComparer.Ordinal);
        private int notifications;

        public Told(WatchedFiles watched, Func<string, bool> looked, bool gone)
        {
            this.watched = watched;
            this.looked = looked;
            this.gone = gone;
            watched.Sent += OnSent;
        }

        public int Count
        {
            get
            {
                lock (names)
                {
                    return names.Count;
                }
            }
        }

        public IReadOnlySet<string> Names
        {
            get
            {
                lock (names)
                {
                    return new HashSet<string>(names, StringComparer.Ordinal);
                }
            }
        }

        public int Notifications => Volatile.Read(ref notifications);

        public void Dispose() => watched.Sent -= OnSent;

        private void OnSent(object? sender, IReadOnlyList<FileEvent> changes)
        {
            Interlocked.Increment(ref notifications);
            lock (names)
            {
                names.UnionWith(changes.Where(c => (c.Change == FileChangeType.Deleted) == gone).Select(c => Path.GetFileName(c.Path)).Where(looked));
            }
        }
    }

    /// <summary>A console project whose build, after it compiles, writes a thousand sources into obj side by side and its
    /// restore assets again among them (stamped anew, as a copy keeps its source's time), as a generator emitting its
    /// files and a restore do; restored once for every test.</summary>
    public sealed class Project : SharedProject
    {
        public Project()
            : base("server-watch-")
        {
            TestFolders.Write(Folder, "Sample.csproj", TestProjects.Console());
            TestFolders.Write(Folder, "Program.cs", "class Program\n{\n    static void Main()\n    {\n    }\n}\n");
            string burst = string.Join(";", Enumerable.Range(0, Files).Select(i => $"Burst{i}"));
            TestFolders.Write(Folder, "Directory.Build.targets", $$"""
                <Project>
                  <Target Name="BurstIntoObj" AfterTargets="Build" Condition="'$(DesignTimeBuild)' != 'true'">
                    <ItemGroup>
                      <Burst Include="{{burst}}" />
                    </ItemGroup>
                    <WriteLinesToFile File="$(BaseIntermediateOutputPath)burst-source/%(Burst.Identity).txt" Lines="static class %(Burst.Identity) { }" Overwrite="true" />
                    <Copy SourceFiles="$(ProjectAssetsFile)" DestinationFiles="$(BaseIntermediateOutputPath)assets.kept" />
                    <Touch Files="$(BaseIntermediateOutputPath)assets.kept" />
                    <Copy SourceFiles="@(Burst->'$(BaseIntermediateOutputPath)burst-source/%(Identity).txt');$(BaseIntermediateOutputPath)assets.kept"
                          DestinationFiles="@(Burst->'$(BaseIntermediateOutputPath)burst/%(Identity).cs');$(ProjectAssetsFile)" />
                  </Target>
                </Project>
                """);
            // The server's first load makes bin, which a reset would take for a file the test added: made now, the folder stays as reset.
            Directory.CreateDirectory(PathOf("bin"));
        }
    }
}
