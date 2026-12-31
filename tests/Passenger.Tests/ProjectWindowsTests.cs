using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Docking;
using Passenger.App.Explorer;
using Passenger.App.Navigation;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Several solutions open at once in one Passenger, a window each: each window has its own Explorer, language
/// server, builds and runs, on the person's one layout; Open asks This Window or New Window (or follows Settings' Open project in); the
/// Window menu lists the windows and Next and Previous Solution Window step between them; quitting closes them all and a
/// start reopens each, while one closed alone stays closed; and the settings are the process's, a change in one window
/// followed by every other and kept whole in settings.json, another Passenger's too.</summary>
[AboutMacOS]
public sealed class ProjectWindowsTests : ProjectWindowsFolders
{
    /// <summary>A window closed, after an agent's call, before its server's first colours or with its first load never
    /// ended, and a folder opened over another, each let go of the sessions before it, as one flow, each step the check
    /// one test made in an instance of its own.</summary>
    [AvaloniaFact]
    public void A_solution_window_closed_or_opened_over_lets_go_of_its_session()
    {
        Flow.StepApart<ProjectWindowsTests>("a window closed is let go with its session", t => t.A_window_closed_is_let_go_with_its_session());
        Flow.StepApart<ProjectWindowsTests>("a window closed after an agents call kept its file is let go", t => t.A_window_closed_after_an_agents_call_kept_its_file_is_let_go());
        Flow.StepApart<ProjectWindowsTests>("a window closed before its csharp servers first colours is let go", t => t.A_window_closed_before_its_csharp_servers_first_colours_is_let_go());
        Flow.StepApart<ProjectWindowsTests>("a window whose first projects load never ended is let go once closed", t => t.A_window_whose_first_projects_load_never_ended_is_let_go_once_closed());
        Flow.StepApart<ProjectWindowsTests>("a folder opened over another in its window lets go of the sessions before it", t => t.A_folder_opened_over_another_in_its_window_lets_go_of_the_sessions_before_it());
    }

    /// <summary>Two solutions open in windows of their own each with its explorer, server, build and run, Open asks
    /// where unless told, the Window menu steps between them, quitting reopens each on the person's one layout even past a
    /// question of a read-only file, a solution the system hands opens in front, and a setting changed in one shows in
    /// the other, as one flow, each step in an instance of its own.</summary>
    [AvaloniaFact]
    public void Solutions_open_in_windows_of_their_own_and_come_back_on_the_persons_one_layout()
    {
        Flow.StepApart<ProjectWindowsTests>("two solutions open in windows of their own each with its explorer language server colours diagnostics build and run", t => t.Two_solutions_open_in_windows_of_their_own_each_with_its_explorer_language_server_colours_diagnostics_build_and_run());
        Flow.StepApart<ProjectWindowsTests>("Open asks This Window or New Window and Dont ask again makes the answer the setting every window follows", t => t.Open_asks_This_Window_or_New_Window_and_Dont_ask_again_makes_the_answer_the_setting_every_window_follows());
        Flow.StepApart<ProjectWindowsTests>("the Window menu lists the solution windows and Next and Previous Solution Window step between them", t => t.The_Window_menu_lists_the_solution_windows_and_Next_and_Previous_Solution_Window_step_between_them());
        Flow.StepApart<ProjectWindowsTests>("quitting closes every window and a start reopens each on the persons one layout with both windows changes but not one closed alone", t => t.Quitting_closes_every_window_and_a_start_reopens_each_on_the_persons_one_layout_with_both_windows_changes_but_not_one_closed_alone());
        Flow.StepApart<ProjectWindowsTests>("a solution the system hands Passenger opens from a second window in front whose solution was closed", t => t.A_solution_the_system_hands_Passenger_opens_from_a_second_window_in_front_whose_solution_was_closed());
        Flow.StepApart<ProjectWindowsTests>("a quit that asks about a read only files changes carries on once answered and a start reopens every window", t => t.A_quit_that_asks_about_a_read_only_files_changes_carries_on_once_answered_and_a_start_reopens_every_window());
        Flow.StepApart<ProjectWindowsTests>("the system ending Passenger closes every window asking nothing and keeps what was typed the layout and each solution", t => t.The_system_ending_Passenger_closes_every_window_asking_nothing_and_keeps_what_was_typed_the_layout_and_each_solution());
        Flow.StepApart<ProjectWindowsTests>("a setting changed in one window shows in the other and both changes are kept in settings json", t => t.A_setting_changed_in_one_window_shows_in_the_other_and_both_changes_are_kept_in_settings_json());
    }

    /// <summary>A folder or file opened below the solution that names its project says so in a banner naming the solution,
    /// as what the window counts, finds and builds is the folder's alone, its Open Solution opening the solution here with
    /// the files open kept in their tabs; a folder holding its solution, or one no solution above names, says nothing (#3400).
    /// As one flow, each step in an instance of its own.</summary>
    [AvaloniaFact]
    public void A_folder_or_file_opened_below_its_solution_says_so_offering_to_open_the_solution()
    {
        Flow.StepApart<ProjectWindowsTests>("a projects folder opened below its solution names the solution in a banner whose Hide hides it",
            t => t.A_projects_folder_opened_below_its_solution_names_the_solution_in_a_banner_whose_Hide_hides_it());
        Flow.StepApart<ProjectWindowsTests>("a file the system hands Passenger from a folder inside a project below its solution names the solution",
            t => t.A_file_the_system_hands_Passenger_from_a_folder_inside_a_project_below_its_solution_names_the_solution());
        Flow.StepApart<ProjectWindowsTests>("the banners Open Solution opens the solution in the window keeping the files open in their tabs",
            t => t.The_banners_Open_Solution_opens_the_solution_in_the_window_keeping_the_files_open_in_their_tabs());
        Flow.StepApart<ProjectWindowsTests>("a folder holding its solution shows no banner however it was opened",
            t => t.A_folder_holding_its_solution_shows_no_banner_however_it_was_opened());
        Flow.StepApart<ProjectWindowsTests>("a folder whose project no solution above names shows no banner",
            t => t.A_folder_whose_project_no_solution_above_names_shows_no_banner());
    }

    /// <summary>The shop the banner's steps open: a solution naming Lib, a library with a file in a folder of its own, and
    /// beside them a project and a folder of notes the solution does not name. Its Service.cs.</summary>
    private string Shop()
    {
        string lib = Path.Combine(alpha, "Lib");
        TestFolders.Write(lib, "Lib.csproj", TestProjects.Library());
        TestFolders.Write(lib, "Models/Order.cs", "namespace Lib.Models;\n\npublic sealed class Order\n{\n}\n");
        TestFolders.Write(alpha, "Tools/Tools.csproj", TestProjects.Console());
        TestFolders.Write(alpha, "Notes/Plan.md", "# Plan\n");
        TestFolders.Write(alpha, "Shop.slnx", "<Solution>\n  <Project Path=\"Lib/Lib.csproj\" />\n</Solution>\n");
        return TestFolders.Write(lib, "Service.cs", "namespace Lib;\n\npublic static class Service\n{\n}\n");
    }

    /// <summary>The banner naming the shop's solution, as the person reads it.</summary>
    private static string NamesShop => WindowWords.PartOfSolutionAbove("Shop.slnx").Shown;

    private void A_projects_folder_opened_below_its_solution_names_the_solution_in_a_banner_whose_Hide_hides_it()
    {
        Shop();
        MainWindow window = Started(LaunchOptions.Empty with { Folder = Path.Combine(alpha, "Lib") }, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.SolutionAboveSaid == NamesShop, () => $"the banner naming Shop.slnx above the project's folder, not '{window.SolutionAboveSaid}'");
            Ui.ClickButton(window, WindowWords.HideBanner.Shown);
            Ui.Settle();
            Assert.True(window.SolutionAboveSaid is null, $"The banner's Hide left it saying '{window.SolutionAboveSaid}'");
        }
        finally
        {
            window.Close();
        }
    }

    private void A_file_the_system_hands_Passenger_from_a_folder_inside_a_project_below_its_solution_names_the_solution()
    {
        Shop();
        string order = PathNames.Canonical(Path.Combine(alpha, "Lib", "Models", "Order.cs"));
        MainWindow window = Started(LaunchOptions.Empty with { Folder = Path.GetDirectoryName(order), Files = [order] }, languageServer: false);
        try
        {
            Ui.WaitFor(() => window.SolutionAboveSaid == NamesShop && window.EditorArea.ActiveFile is { } shown && PathNames.Same(shown.Path, order),
                () => $"Order.cs open with the banner naming Shop.slnx, not '{window.SolutionAboveSaid}' over {window.EditorArea.ActiveFile?.Path}");
        }
        finally
        {
            window.Close();
        }
    }

    private void The_banners_Open_Solution_opens_the_solution_in_the_window_keeping_the_files_open_in_their_tabs()
    {
        string service = PathNames.Canonical(Shop());
        string order = PathNames.Canonical(Path.Combine(alpha, "Lib", "Models", "Order.cs"));
        MainWindow window = Started(LaunchOptions.Empty with { Folder = Path.Combine(alpha, "Lib") }, languageServer: false);
        try
        {
            window.OpenFile(order);
            window.OpenFile(service);
            Ui.WaitFor(() => window.SolutionAboveSaid == NamesShop, () => $"the banner naming Shop.slnx, not '{window.SolutionAboveSaid}'");
            Ui.ClickButton(window, WindowWords.OpenSolutionAbove.Shown);
            string[] Open() => [.. window.EditorArea.Documents.Where(d => !d.OfNoFile).Select(d => Path.GetFileName(d.Path)).Order(StringComparer.Ordinal)];
            Ui.WaitFor(() => window.WorkspaceModel?.OpenedAs is { } opened && Path.GetFileName(opened) == "Shop.slnx"
                && window.EditorArea.ActiveFile is { } shown && PathNames.Same(shown.Path, service) && Open().SequenceEqual(["Order.cs", "Service.cs"]),
                () => $"Shop.slnx open in the window with Order.cs and Service.cs in tabs, Service.cs in front, not {window.WorkspaceModel?.OpenedAs} with [{string.Join(", ", Open())}], "
                    + $"{window.EditorArea.ActiveFile?.Path} in front");
            Ui.Settle();
            Assert.True(window.SolutionAboveSaid is null, $"The banner still says '{window.SolutionAboveSaid}' with its solution open");
        }
        finally
        {
            window.Close();
        }
    }

    private void A_folder_holding_its_solution_shows_no_banner_however_it_was_opened()
    {
        Shop();
        foreach (string opened in (string[])[alpha, Path.Combine(alpha, "Shop.slnx")])
        {
            MainWindow window = Started(LaunchOptions.Empty with { Folder = alpha, Workspace = File.Exists(opened) ? PathNames.Canonical(opened) : null }, languageServer: false);
            try
            {
                Ui.Settle();
                Assert.True(window.SolutionAboveSaid is null, $"The shop's folder opened by {Path.GetFileName(opened)} shows the banner '{window.SolutionAboveSaid}'");
            }
            finally
            {
                window.Close();
            }
        }
    }

    private void A_folder_whose_project_no_solution_above_names_shows_no_banner()
    {
        Shop();
        foreach (string folder in (string[])[Path.Combine(alpha, "Tools"), Path.Combine(alpha, "Notes")])
        {
            MainWindow window = Started(LaunchOptions.Empty with { Folder = folder }, languageServer: false);
            try
            {
                Ui.Settle();
                Assert.True(window.SolutionAboveSaid is null, $"{Path.GetFileName(folder)}, which Shop.slnx above does not name, shows the banner '{window.SolutionAboveSaid}'");
            }
            finally
            {
                window.Close();
            }
        }
    }

    private void Two_solutions_open_in_windows_of_their_own_each_with_its_explorer_language_server_colours_diagnostics_build_and_run()
    {
        Project(alpha, "Alpha");
        Project(beta, "Beta");
        Restore.Run(alpha);
        Restore.Run(beta);
        MainWindow first = Started(LaunchOptions.Empty with { Folder = alpha });
        first.OpenFile("Program.cs");
        MainWindow second = InNewWindow(first, beta);
        second.OpenFile("Program.cs");
        Ui.Settle();

        Assert.Equal([first, second], PassengerApp.Windows);
        Assert.Equal((PathNames.Canonical(alpha), PathNames.Canonical(beta)), (first.Folder, second.Folder));
        // Each folder of one project alone opens as that project, its row the Explorer's top.
        Assert.True(first.ExplorerView.Tree.Rows is [{ Kind: NodeKind.Project, Name: "Alpha" }, ..] && !first.ExplorerView.Tree.Rows.Any(r => r.Name.StartsWith("Beta", StringComparison.Ordinal)),
            $"The first window's Explorer does not show its own project alone: [{string.Join(", ", first.ExplorerView.Tree.Rows.Select(r => $"{r.Kind} {r.Name}"))}]");
        Assert.True(second.ExplorerView.Tree.Rows is [{ Kind: NodeKind.Project, Name: "Beta" }, ..] && !second.ExplorerView.Tree.Rows.Any(r => r.Name.StartsWith("Alpha", StringComparison.Ordinal)),
            $"The second window's Explorer does not show its own project alone: [{string.Join(", ", second.ExplorerView.Tree.Rows.Select(r => $"{r.Kind} {r.Name}"))}]");

        Lsp.RoslynSession alphaServer = first.CSharpService?.Session ?? throw new InvalidOperationException($"No language server for the first window: {first.CSharpService?.State}");
        Lsp.RoslynSession betaServer = second.CSharpService?.Session ?? throw new InvalidOperationException($"No language server for the second window: {second.CSharpService?.State}");
        Assert.NotEqual(alphaServer.Server.ProcessId, betaServer.Server.ProcessId);
        Assert.Equal([PathNames.Canonical(Path.Combine(alpha, "Alpha.csproj"))], alphaServer.Projects);
        Assert.Equal([PathNames.Canonical(Path.Combine(beta, "Beta.csproj"))], betaServer.Projects);
        Coloured(first, "alphaTotal");
        Coloured(second, "betaTotal");
        Ui.WaitFor(() => Marked(first, "alphaUnused") && Marked(second, "betaUnused"), "each window's warning on its own unused local");
        Assert.False(Marked(first, "betaUnused") || Marked(second, "alphaUnused"), "A window marked the other window's file");

        BuildOutcome builtAlpha = Ui.Await(first.BuildAsync(), "the first window's build", TimeSpan.FromMinutes(3));
        BuildOutcome builtBeta = Ui.Await(second.BuildAsync(), "the second window's build", TimeSpan.FromMinutes(3));
        Assert.True(builtAlpha.Status == BuildStatus.Succeeded && builtBeta.Status == BuildStatus.Succeeded, $"{builtAlpha.Message}; {builtBeta.Message}");
        Assert.Contains("Alpha", first.BottomPanel.Build.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Beta.csproj", first.BottomPanel.Build.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.True(first.Perform(AppActions.RunProgram) && second.Perform(AppActions.RunProgram), "Run could not run in each window");
        Ui.WaitFor(() => Output(first).Contains("Process finished", StringComparison.Ordinal) && Output(second).Contains("Process finished", StringComparison.Ordinal),
            "both programs to run and finish", TimeSpan.FromMinutes(3));
        Assert.True(Output(first).Contains("alpha runs 6", StringComparison.Ordinal) && !Output(first).Contains("beta runs", StringComparison.Ordinal),
            $"The first window's Run window shows:\n{Output(first)}");
        Assert.True(Output(second).Contains("beta runs 6", StringComparison.Ordinal) && !Output(second).Contains("alpha runs", StringComparison.Ordinal),
            $"The second window's Run window shows:\n{Output(second)}");
        second.Close();
        first.Close();
    }

    /// <summary>A second window closed with a file open and tool windows shown (the Terminal's shell, Git, Problems, Local
    /// History, Find): the window and its session go, held by nothing the first window or the process keeps, and a key in
    /// the first window costs what it did before however many such windows came and went (#3134).</summary>
    private void A_window_closed_is_let_go_with_its_session()
    {
        File.WriteAllText(Path.Combine(beta, "One.cs"), "class One { }\n");
        string notes = Path.Combine(alpha, "Notes.txt");
        File.WriteAllText(notes, string.Concat(Enumerable.Range(0, 200).Select(i => $"The {i}th note of the window that stays open\n")));
        MainWindow first = Started(LaunchOptions.Empty with { Folder = alpha }, languageServer: false);
        try
        {
            (WeakReference<MainWindow> window, WeakReference<ProjectSession> session) = OpenedAndClosed(first, beta);
            Ui.Collected(window, "the closed window to be let go: held by the process or the window still open, each window closed "
                + "would keep its editors, tool windows and their output for good");
            Ui.Collected(session, "the closed window's session to be let go: its workspace, Git, index and services kept for good");
            long before = KeyBytes(first, notes);
            const int Windows = 6;
            for (int i = 0; i < Windows; i++)
            {
                OpenedAndClosed(first, beta);
            }
            long after = KeyBytes(first, notes);
            TestContext.Current.TestOutputHelper?.WriteLine($"A key in the window still open allocated {before:N0} bytes on its thread, and {after:N0} once {Windows} more windows had come and gone");
            Assert.True(after <= before + 768, $"A key in the window still open allocated {after:N0} bytes on its thread once {Windows} more windows "
                + $"had come and gone, where it allocated {before:N0} before them: each window closed leaves something every key walks");
        }
        finally
        {
            first.Close();
        }
    }

    /// <summary>The least a key in the middle of a plain text file allocates on the window's thread with its frame, of twelve,
    /// each key taken out again unmeasured, so the line every measure types in stays as long.</summary>
    private static long KeyBytes(MainWindow window, string file)
    {
        window.OpenFile(file);
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        string text = editor.Document.Snapshot.ToString();
        editor.Selections = SelectionSet.Single(text.Length / 2);
        editor.Focus();
        Ui.Settle();
        GC.Collect(1, GCCollectionMode.Forced, blocking: true);
        long least = long.MaxValue;
        for (int i = 0; i < 12; i++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            window.KeyTextInput("x");
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick(1);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            Ui.Settle();
            Ui.Press(window, "BACK_SPACE");
        }
        Assert.Equal(text, editor.Document.Snapshot.ToString());
        return least;
    }

    /// <summary>A second window on a folder with a file open and tool windows shown, then closed: held only weakly here.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static (WeakReference<MainWindow> Window, WeakReference<ProjectSession> Session) OpenedAndClosed(MainWindow first, string folder)
    {
        MainWindow second = InNewWindow(first, folder);
        second.OpenFile(Path.Combine(folder, "One.cs"));
        Ui.Settle();
        foreach (string shown in new[] { AppActions.ShowTerminal, AppActions.ShowGit, AppActions.ShowProblems, AppActions.ShowLocalHistory, AppActions.ShowFind })
        {
            Assert.True(second.Perform(shown), $"{shown} could not run in the second window");
            Ui.Settle();
        }
        WeakReference<ProjectSession> session = new(second.Session);
        second.Close();
        Ui.Settle();
        Assert.Equal([first], PassengerApp.Windows);
        return (new WeakReference<MainWindow>(second), session);
    }

    /// <summary>A second window closed just after an agent's edit in it, which keeps the file for the agent's next call: the
    /// window goes at once, held by nothing the kept file's idle wait carries (#1445).</summary>
    private void A_window_closed_after_an_agents_call_kept_its_file_is_let_go()
    {
        File.WriteAllText(Path.Combine(beta, "One.cs"), "class One { }\n");
        MainWindow first = Started(LaunchOptions.Empty with { Folder = alpha }, languageServer: false);
        try
        {
            Ui.Collected(AgentKept(first, beta), "the window closed after an agent's call to be let go well before the two minutes its kept file waits: "
                + "held by that wait, each window an agent worked in would be kept two minutes after it closed", TimeSpan.FromSeconds(20));
        }
        finally
        {
            first.Close();
        }
    }

    /// <summary>A second window on a folder, an agent's edit made in it, then closed: held only weakly here.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference<MainWindow> AgentKept(MainWindow first, string folder)
    {
        MainWindow second = InNewWindow(first, folder);
        Passenger.App.Mcp.PassengerTools agent = new(second);
        Ui.Await(agent.Edit("One.cs", "class One { }", "class One { int count; }"), "the agent's edit, which keeps One.cs for its next call");
        second.Close();
        Ui.Settle();
        return new WeakReference<MainWindow>(second);
    }

    /// <summary>A second window on a C# project closed once its language server has loaded and before any file is coloured,
    /// none being open: the window goes at once, held by nothing the wait for the server's first colours leaves (#1445).</summary>
    private void A_window_closed_before_its_csharp_servers_first_colours_is_let_go()
    {
        Project(beta, "Beta");
        Restore.Run(beta);
        string gamma = TestFolders.Create("gamma-");
        MainWindow first = Started(LaunchOptions.Empty with { Folder = gamma });
        try
        {
            Ui.Collected(Uncoloured(first, beta), "the window closed before its C# server coloured a file to be let go well before the ten minutes that wait gives it: "
                + "held by the wait, each such window would be kept ten minutes after it closed", TimeSpan.FromSeconds(20));
        }
        finally
        {
            first.Close();
        }
    }

    /// <summary>A second window on a C# project, its language server loaded with no file open, then closed: held only weakly
    /// here.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference<MainWindow> Uncoloured(MainWindow first, string folder)
    {
        MainWindow second = InNewWindow(first, folder);
        Ui.WaitFor(() => second.CSharpService is { IsReady: true }, () => $"the C# language server to load {folder} ({second.CSharpService?.State})", TimeSpan.FromMinutes(2));
        Assert.Empty(second.EditorArea.Documents);
        second.Close();
        Ui.Settle();
        return new WeakReference<MainWindow>(second);
    }

    /// <summary>A second window on a solution of two C# projects whose language server ends as it loads the project of the
    /// file shown (its design-time build held off), before the other is opened, then closed with the server started again in
    /// its place: the window goes at once, held by nothing the wait for that first load leaves (#1445).</summary>
    private void A_window_whose_first_projects_load_never_ended_is_let_go_once_closed()
    {
        string shop = TestFolders.Create("shop-");
        TestFolders.Write(shop, "Shop.slnx", "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"Other/Other.csproj\" />\n</Solution>\n");
        TestFolders.Write(shop, "App/App.csproj", TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>"));
        TestFolders.Write(shop, "App/Program.cs", "Console.WriteLine(\"app\");\n");
        TestFolders.Write(shop, "Other/Other.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\">\n</Project>\n");
        TestFolders.Write(shop, "Other/OtherCode.cs", "class OtherCode\n{\n}\n");
        string gamma = TestFolders.Create("gamma-");
        MainWindow first = Started(LaunchOptions.Empty with { Folder = gamma });
        try
        {
            Ui.Collected(Unloaded(shop), "the window closed after its first projects' load never ended to be let go well before the five minutes that load is waited for: "
                + "held by the wait, each such window would be kept five minutes after it closed", TimeSpan.FromSeconds(30));
        }
        finally
        {
            first.Close();
        }
    }

    /// <summary>A second window opened on a solution, its projects' design-time builds held off so the language server's load
    /// of the file shown's project waits, that server ended, then the window closed: held only weakly here.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private WeakReference<MainWindow> Unloaded(string folder)
    {
        string canonical = PathNames.Canonical(folder);
        MainWindow second = new() { Width = 1200, Height = 800, StateFolder = settings };
        second.Show();
        second.OpenFolder(Path.Combine(canonical, "Shop.slnx"));
        IDisposable held = second.Session.DesignTimeBuilds.HoldOff([canonical]).Held;
        second.OpenFile(Path.Combine(canonical, "App", "Program.cs"));
        // Not settled: the server's load waits for the build held off.
        Ui.PumpUntil(() => second.CSharpService?.Session is not null, $"the C# language server to start on {folder}", TimeSpan.FromMinutes(2));
        Passenger.Lsp.RoslynSession loading = second.CSharpService!.Session!;
        Assert.False(loading.IsLoaded, "The server loaded the project whose build was held off");
        // Ended as it loads, it never says the first projects loaded.
        OwnProcess.Of(loading.Server.ProcessId).Kill(alone: true);
        Ui.PumpUntil(() => loading.Server.HasExited && second.CSharpService?.Session is { } again && again != loading, "the server ended and another started in its place",
            TimeSpan.FromMinutes(2));
        second.Close();
        held.Dispose();
        Ui.Settle();
        return new WeakReference<MainWindow>(second);
    }

    /// <summary>A folder opened over another in its window: every session the window had before it (the empty one it began
    /// with, the first folder's, which followed a file come into it) goes, held by nothing the window keeps for the sessions
    /// after them.</summary>
    private void A_folder_opened_over_another_in_its_window_lets_go_of_the_sessions_before_it()
    {
        File.WriteAllText(Path.Combine(alpha, "One.cs"), "class One { }\n");
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
        try
        {
            WeakReference<ProjectSession>[] before = OpenedOver(window, alpha, beta);
            for (int i = 0; i < before.Length; i++)
            {
                Ui.Collected(before[i], $"session {i + 1} of the {before.Length} the window had before another folder opened in it to be let go: "
                    + "held by a handler the window keeps, each folder opened would keep the last one's workspace, Git, index and services for good");
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The window started on a folder with a file open and a file come into it, then another folder opened over it
    /// in This Window: the sessions it had before, held only weakly here.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference<ProjectSession>[] OpenedOver(MainWindow window, string first, string then)
    {
        WeakReference<ProjectSession> empty = new(window.Session);
        window.Show();
        window.Start(LaunchOptions.Empty with { Folder = first });
        Ui.Settle();
        window.OpenFile(Path.Combine(first, "One.cs"));
        Ui.Settle();
        // A file come into the folder, which the window follows to the end of the command being made.
        bool[] came = [false];
        window.Session.FilesCameOrWent += (_, paths) => came[0] |= paths.Any(p => Path.GetFileName(p) == "Two.cs");
        File.WriteAllText(Path.Combine(first, "Two.cs"), "class Two { }\n");
        Ui.WaitFor(() => came[0], $"the window to hear Two.cs come into {first}");
        WeakReference<ProjectSession> opened = new(window.Session);
        Assert.Null(window.Open(then));
        Ui.ClickButton(Asked(window), WindowWords.ThisWindow.English);
        Ui.WaitFor(() => window.Folder == PathNames.Canonical(then), $"{then} to open in the window over {first}");
        return [empty, opened];
    }

    private void Open_asks_This_Window_or_New_Window_and_Dont_ask_again_makes_the_answer_the_setting_every_window_follows()
    {
        string gamma = TestFolders.Create("gamma-");
        MainWindow window = Started(LaunchOptions.Empty with { Folder = alpha });

        // Each names what it opens: a solution, a project opened alone, a folder.
        string solution = TestFolders.Write(gamma, "Gamma.slnx", "<Solution />\n");
        string project = TestFolders.Write(gamma, "Lone.csproj", "<Project Sdk=\"Microsoft.NET.Sdk\" />\n");
        foreach ((string opened, string title, string question) in new[]
            {
                (solution, "Open Solution", "Where would you like to open the solution 'Gamma'?"),
                (project, "Open Project", "Where would you like to open the project 'Lone'?"),
            })
        {
            Assert.Null(window.Open(opened));
            OpenProjectDialog named = Asked(window);
            Assert.True((named.Title, named.Question) == (title, question), $"Opening {Path.GetFileName(opened)} over a folder asks \"{named.Question}\" under {named.Title}, not \"{question}\" under {title}");
            Ui.ClickButton(named, "Cancel");
        }
        File.Delete(solution);
        File.Delete(project);
        Assert.Null(window.Open(beta));
        OpenProjectDialog asked = Asked(window);
        Assert.True((asked.Title, asked.Question) == ("Open Folder", $"Where would you like to open the folder '{Path.GetFileName(beta)}'?"),
            $"Opening a folder over another asks \"{asked.Question}\" under {asked.Title}, naming no folder but a solution that is not there");
        // This Window (the default), New Window, Cancel, the row reversed on macOS.
        string[] order = [WindowWords.ThisWindow.English, WindowWords.NewWindow.English, "Cancel"];
        Assert.Equal(OperatingSystem.IsMacOS() ? order.Reverse() : order, Buttons(asked).Select(b => (string?)b.Content));
        Assert.Equal(WindowWords.ThisWindow.English, (string?)Assert.Single(Buttons(asked), b => b.IsDefault).Content);
        Ui.ClickButton(asked, "Cancel");
        Assert.True(window.Folder == PathNames.Canonical(alpha) && PassengerApp.Windows.Count == 1, "Cancel opened the folder anyway");

        window.Open(beta);
        Ui.ClickButton(Asked(window), WindowWords.ThisWindow.English);
        Assert.Equal(PathNames.Canonical(beta), window.Folder);
        Assert.Equal([window], PassengerApp.Windows);

        window.Open(alpha);
        Ui.ClickButton(Asked(window), WindowWords.NewWindow.English);
        MainWindow other = Assert.Single(PassengerApp.Windows, w => w != window);
        Assert.Equal((PathNames.Canonical(beta), PathNames.Canonical(alpha)), (window.Folder, other.Folder));
        Assert.Equal(other, PassengerApp.Front);

        PassengerApp.BringForward(window);
        Assert.Null(window.Open(alpha));
        Assert.Null(window.Asking);
        Assert.Equal(other, PassengerApp.Front);
        Assert.Equal(2, PassengerApp.Windows.Count);

        window.Open(gamma);
        OpenProjectDialog again = Asked(window);
        again.GetVisualDescendants().OfType<CheckBox>().Single(c => (string?)c.Content == "Don't ask again").IsChecked = true;
        Ui.ClickButton(again, WindowWords.ThisWindow.English);
        Assert.Equal(PathNames.Canonical(gamma), window.Folder);
        Assert.Equal((OpenProjectIn.CurrentWindow, OpenProjectIn.CurrentWindow), (window.Settings.OpenProjectIn, other.Settings.OpenProjectIn));
        Assert.Null(other.Open(beta));
        Assert.Null(other.Asking);
        Ui.WaitFor(() => other.Folder == PathNames.Canonical(beta),
            () => $"the other window to open {beta} itself, unasked, as Current window says: it has {other.Folder ?? "nothing"} open, its status \"{other.Status}\"");
        Assert.Equal(2, PassengerApp.Windows.Count);

        SettingsDialog dialog = window.ShowSettings();
        Ui.Settle();
        dialog.Query = "open project";
        Ui.Settle();
        Assert.Equal(SettingsDialog.GeneralPage, dialog.Page);
        Assert.Contains("Open project in", dialog.Shown);
        RadioButton[] choices = [.. dialog.GetVisualDescendants().OfType<RadioButton>()];
        Assert.Equal(["New window", "Current window", "Ask"], choices.Select(r => (string?)r.Content));
        Assert.True(choices[1].IsChecked == true, "Settings does not show the answer kept, Current window");
        choices[0].IsChecked = true;
        dialog.Ok();
        Ui.Settle();
        Assert.Null(window.Open(alpha));
        Assert.Equal(3, PassengerApp.Windows.Count);
        Ui.WaitFor(() => PassengerApp.Front?.Folder == PathNames.Canonical(alpha),
            () => $"a new window in front to open {alpha}, as New window says: the one in front has {PassengerApp.Front?.Folder ?? "nothing"} open, its status \"{PassengerApp.Front?.Status}\"");
        foreach (MainWindow each in PassengerApp.Windows.ToList())
        {
            each.Close();
        }
        Assert.Equal("NewWindow", (string?)Read(Path.Combine(settings, "settings.json"))["openProjectIn"]);
        TestFolders.Delete(gamma);
    }

    private void The_Window_menu_lists_the_solution_windows_and_Next_and_Previous_Solution_Window_step_between_them()
    {
        MainWindow first = Started(LaunchOptions.Empty with { Folder = alpha });
        MainWindow second = InNewWindow(first, beta);
        string alphaName = Path.GetFileName(PathNames.Canonical(alpha));
        string betaName = Path.GetFileName(PathNames.Canonical(beta));

        // Rider's keys: those of its Visual Studio keymaps' parents, Mac OS X 10.5+ and $default.
        Assert.Equal(Shortcut.Parse(OperatingSystem.IsMacOS() ? "meta alt BACK_QUOTE" : "control alt CLOSE_BRACKET"), AppActions.Keymap().ShortcutsFor(AppActions.NextProjectWindow)[0]);
        Assert.Equal(Shortcut.Parse(OperatingSystem.IsMacOS() ? "meta shift alt BACK_QUOTE" : "control alt OPEN_BRACKET"), AppActions.Keymap().ShortcutsFor(AppActions.PreviousProjectWindow)[0]);

        NativeMenuItemBase[] items = [.. Ui.Submenu(first.MenuBar, "Window").Items];
        // The keys' way round this window's regions, then the way between the windows, then the windows, each a group.
        string[] tail = [.. items.TakeLast(8).Select(i => (i as NativeMenuItem)?.Header ?? "-")];
        Assert.Equal(["Next Region", "Previous Region", "-", "Next Solution Window", "Previous Solution Window", "-", alphaName, betaName], tail);
        NativeMenuItem[] listed = [.. items.TakeLast(2).Cast<NativeMenuItem>()];
        Assert.True(listed[0].IsChecked && !listed[1].IsChecked, "The Window menu does not check the window it is in");

        listed[1].Command!.Execute(null);
        Ui.Settle();
        Assert.Equal(second, PassengerApp.Front);
        NativeMenuItem[] secondListed = [.. Ui.Submenu(second.MenuBar, "Window").Items.TakeLast(2).Cast<NativeMenuItem>()];
        Assert.True(!secondListed[0].IsChecked && secondListed[1].IsChecked, "The second window's Window menu does not check it");

        Ui.Run(second, AppActions.NextProjectWindow);
        Assert.Equal(first, PassengerApp.Front);
        Ui.Run(first, AppActions.NextProjectWindow);
        Assert.Equal(second, PassengerApp.Front);
        Ui.Run(second, AppActions.PreviousProjectWindow);
        Assert.Equal(first, PassengerApp.Front);

        ContextMenu widget = first.ShowProjectMenu();
        Ui.Settle();
        string[] shown = [.. widget.Items.OfType<MenuItem>().Select(i => i.Header as string ?? string.Empty)];
        Assert.True(shown.SkipWhile(h => h != "Open Solutions").Skip(1).Take(2).SequenceEqual([alphaName, betaName]),
            $"The project widget does not list the two windows under Open Solutions: [{string.Join(", ", shown)}]");
        widget.Close();

        second.Close();
        Assert.False(first.Perform(AppActions.NextProjectWindow));
        first.Close();
    }

    private void Quitting_closes_every_window_and_a_start_reopens_each_on_the_persons_one_layout_with_both_windows_changes_but_not_one_closed_alone()
    {
        MainWindow first = Started(LaunchOptions.Empty with { Folder = alpha });
        MainWindow second = InNewWindow(first, beta);
        first.DockHost.Move(first.DockHost[ToolWindowIds.Tests], ToolAnchor.RightBottom);
        first.DockHost.Show(ToolWindowIds.Tests);
        second.DockHost.Hide(ToolWindowIds.Explorer);
        second.DockHost.Show(ToolWindowIds.Build);
        Ui.Settle();

        Assert.True(first.Perform(AppActions.Exit));
        Ui.Settle();
        Assert.False(first.IsVisible || second.IsVisible, "Exit left a window open");
        Assert.Empty(PassengerApp.Windows);

        MainWindow again = Started(LaunchOptions.Empty);
        MainWindow other = Assert.Single(PassengerApp.Windows, w => w != again);
        Assert.Equal((PathNames.Canonical(alpha), PathNames.Canonical(beta)), (again.Folder, other.Folder));
        foreach (MainWindow reopened in new[] { again, other })
        {
            Assert.True(reopened.DockHost[ToolWindowIds.Tests].Anchor == ToolAnchor.RightBottom && reopened.DockHost.IsShown(ToolWindowIds.Tests)
                && !reopened.DockHost.IsShown(ToolWindowIds.Explorer) && reopened.DockHost.IsShown(ToolWindowIds.Build),
                $"The window on {reopened.Folder} did not reopen on the person's one layout with both windows' changes, the first's Tests window and the second's Explorer and Build window");
        }
        Assert.Equal(other, PassengerApp.Front);

        other.Close();
        again.Close();
        MainWindow last = Started(LaunchOptions.Empty);
        Assert.Equal([last], PassengerApp.Windows);
        Assert.Equal(PathNames.Canonical(alpha), last.Folder);
        last.Close();

        PassengerApp.OpenFromSystem([beta]);
        MainWindow handed = Started(LaunchOptions.Empty);
        Assert.Equal([handed], PassengerApp.Windows);
        Assert.Equal(PathNames.Canonical(beta), handed.Folder);

        PassengerApp.OpenFromSystem([alpha]);
        Ui.ClickButton(Asked(handed), WindowWords.NewWindow.English);
        Assert.Equal(PathNames.Canonical(alpha), PassengerApp.Front?.Folder);
        Assert.Equal(2, PassengerApp.Windows.Count);
        PassengerApp.Quit();
    }

    /// <summary>A solution the system hands a running Passenger (the Finder's Open, a drop on the Dock's icon) opens from the
    /// window in front, a second window whose solution was closed as much as the first; and a folder an agent asks Passenger
    /// to open (AppSocket's open, a new window from the one in front) opens there too, whatever folder it had before.</summary>
    private void A_solution_the_system_hands_Passenger_opens_from_a_second_window_in_front_whose_solution_was_closed()
    {
        string gamma = TestFolders.Create("gamma-");
        try
        {
            MainWindow first = Started(LaunchOptions.Empty with { Folder = alpha });
            MainWindow second = InNewWindow(first, beta);
            Assert.Null(second.CloseSolution());
            PassengerApp.BringForward(second);
            Ui.Settle();
            Assert.Equal(second, PassengerApp.Front);

            PassengerApp.OpenProject(gamma, OpenTarget.NewWindow, second);
            Ui.WaitFor(() => PassengerApp.Windows.Any(w => w.Folder == PathNames.Canonical(gamma)), "the folder an agent asked for to open");
            Assert.True(second.Folder == PathNames.Canonical(gamma) && PassengerApp.Windows.Count == 2,
                $"The folder an agent asked for opened in a window of its own ({PassengerApp.Windows.Count} windows), not the empty one in front");

            Assert.Null(second.CloseSolution());
            PassengerApp.OpenFromSystem([beta]);
            Ui.WaitFor(() => second.Folder == PathNames.Canonical(beta), "the solution handed to Passenger to open in the window in front, which had nothing open");
            Assert.Equal([first, second], PassengerApp.Windows);
            PassengerApp.Quit();
        }
        finally
        {
            TestFolders.Delete(gamma);
        }
    }

    /// <summary>Quitting, a window holding a read-only file's changes asks what to do with them: Cancel keeps every window
    /// open, and Close Without Saving carries the quit on, closing every window and keeping each one's solution, whether
    /// Passenger quits (File, Exit; Restart to Update) or the system asks it to (the application menu's Quit on macOS).</summary>
    private void A_quit_that_asks_about_a_read_only_files_changes_carries_on_once_answered_and_a_start_reopens_every_window()
    {
        string locked = Path.Combine(beta, "Locked.cs");
        File.WriteAllText(locked, "class Locked { }\n");
        File.SetAttributes(locked, FileAttributes.ReadOnly);
        try
        {
            MainWindow first = Started(LaunchOptions.Empty with { Folder = alpha });
            MainWindow second = InNewWindow(first, beta);
            EditLocked(second);

            Assert.True(first.Perform(AppActions.Exit));
            Ui.ClickButton(Unsaved(second), "Cancel");
            Assert.True(first.IsVisible && second.IsVisible, "Cancel kept the window with the read-only file open, but not every other");
            Assert.True(first.Perform(AppActions.Exit));
            Ui.ClickButton(Unsaved(second), "Close Without Saving");
            Ui.WaitFor(() => !first.IsVisible && !second.IsVisible, "Exit to close every window once the read-only file's question was answered");
            Assert.Empty(PassengerApp.Windows);
            Assert.Equal("class Locked { }\n", File.ReadAllText(locked));
            (MainWindow again, MainWindow other) = Reopened();

            // As the application menu's Quit: the system closes each window in the order they opened.
            EditLocked(other);
            foreach (MainWindow window in PassengerApp.Windows.ToList())
            {
                Ui.CloseAsQuit(window);
            }
            Ui.ClickButton(Unsaved(other), "Close Without Saving");
            Ui.WaitFor(() => !again.IsVisible && !other.IsVisible, "the system's quit to close every window once the read-only file's question was answered");
            Assert.Empty(PassengerApp.Windows);
            Reopened();
            PassengerApp.Quit();
        }
        finally
        {
            File.SetAttributes(locked, FileAttributes.Normal);
        }

        void EditLocked(MainWindow window)
        {
            window.Confirm = (_, _, _) => Task.FromResult(false);
            window.OpenFile("Locked.cs");
            Ui.Settle();
            window.EditorArea.CodeEditor.Selections = SelectionSet.Single(0);
            window.KeyTextInput("public ");
            Ui.Settle();
            Assert.True(window.EditorArea.Active is { IsModified: true, Name: "Locked.cs" }, "The read-only file was not left changed and unsaved");
        }

        (MainWindow, MainWindow) Reopened()
        {
            MainWindow reopened = Started(LaunchOptions.Empty);
            MainWindow beside = Assert.Single(PassengerApp.Windows, w => w != reopened);
            Assert.True((reopened.Folder, beside.Folder) == (PathNames.Canonical(alpha), PathNames.Canonical(beta)),
                $"A start after the quit reopened {reopened.Folder} and {beside.Folder}, not both solutions");
            return (reopened, beside);
        }
    }

    /// <summary>The system asks Passenger to end (<see cref="SystemEnd"/>) with a dialog open, each close asked about by its
    /// setting and changes in a read-only file no save takes: every window closes and none asks, what was typed the moment
    /// before is on disk, and a start reopens each solution on the layout just changed.</summary>
    private void The_system_ending_Passenger_closes_every_window_asking_nothing_and_keeps_what_was_typed_the_layout_and_each_solution()
    {
        string plan = TestFolders.Write(alpha, "Plan.txt", "plan\n");
        string locked = TestFolders.Write(beta, "Locked.txt", "locked\n");
        File.SetAttributes(locked, FileAttributes.ReadOnly);
        try
        {
            MainWindow first = Started(LaunchOptions.Empty with { Folder = alpha }, languageServer: false);
            MainWindow second = InNewWindow(first, beta);
            first.ApplySettings(first.Settings with { ConfirmBeforeClosing = ConfirmClosing.EveryWindow });
            Type(first, plan);
            Type(second, locked);
            bool built = second.DockHost.IsShown(ToolWindowIds.Build);
            second.DockHost.Toggle(ToolWindowIds.Build);
            SettingsDialog open = first.ShowSettings();
            Ui.Draw();

            Ui.EndedBySystem();
            Assert.True(PassengerApp.Windows.Count == 0 && !first.IsVisible && !second.IsVisible && !open.IsVisible,
                $"The system asked Passenger to end, and {PassengerApp.Windows.Count} windows stayed open: [{string.Join("; ", first.OwnedWindows.Concat(second.OwnedWindows).Select(w => w.Title))}]");
            Assert.True(File.ReadAllText(plan) == "typed plan\n", $"What was typed the moment before the system ended Passenger is lost: Plan.txt holds \"{File.ReadAllText(plan)}\"");
            Assert.Equal("locked\n", File.ReadAllText(locked));

            MainWindow again = Started(LaunchOptions.Empty, languageServer: false);
            MainWindow beside = Assert.Single(PassengerApp.Windows, w => w != again);
            Assert.True((again.Folder, beside.Folder) == (PathNames.Canonical(alpha), PathNames.Canonical(beta)) && again.DockHost.IsShown(ToolWindowIds.Build) != built,
                $"A start after the system's end opened {again.Folder} and {beside.Folder}, the Build window {(again.DockHost.IsShown(ToolWindowIds.Build) ? "shown" : "hidden")} as before it was {(built ? "hidden" : "shown")}");
            again.ApplySettings(again.Settings with { ConfirmBeforeClosing = ConfirmClosing.Never });
            PassengerApp.Quit();
        }
        finally
        {
            File.SetAttributes(locked, FileAttributes.Normal);
        }

        static void Type(MainWindow window, string file)
        {
            window.OpenFile(file);
            Ui.Settle();
            window.EditorArea.CodeEditor.Focus();
            window.KeyTextInput("typed ");
            Assert.True(window.EditorArea.Active is { IsModified: true }, $"What was typed in {file} was saved at once, so nothing here could be lost");
        }
    }

    private void A_setting_changed_in_one_window_shows_in_the_other_and_both_changes_are_kept_in_settings_json()
    {
        using IDisposable theme = TestsTheme();
        MainWindow first = Started(LaunchOptions.Empty with { Folder = alpha });
        MainWindow second = InNewWindow(first, beta);
        string file = Path.Combine(settings, "settings.json");
        try
        {
            // The second window's Settings, open before the first changed the font, changes only the theme.
            SettingsDialog later = second.ShowSettings();
            SettingsDialog font = first.ShowSettings();
            Ui.Settle();
            font.Change(s => s with { EditorFontSize = 17 });
            font.Ok();
            Ui.Settle();
            Assert.Equal(17, second.EditorArea.CodeEditor.FontSize);
            later.Change(s => s with { Theme = ThemeChoice.Light });
            later.Ok();
            Ui.Settle();
            Assert.True(first.Settings is { EditorFontSize: 17, Theme: ThemeChoice.Light } && second.Settings is { EditorFontSize: 17, Theme: ThemeChoice.Light },
                $"The windows hold {first.Settings.EditorFontSize}, {first.Settings.Theme} and {second.Settings.EditorFontSize}, {second.Settings.Theme}");
            Assert.Equal((17d, 17d), (first.EditorArea.CodeEditor.FontSize, second.EditorArea.CodeEditor.FontSize));
            Assert.Equal(Avalonia.Styling.ThemeVariant.Light, Avalonia.Application.Current!.RequestedThemeVariant);

            first.ApplySettings(first.Settings with { Shortcuts = new() { [AppActions.GoToFile] = ["meta shift Y"] } });
            Ui.Press(second, "meta shift Y");
            Assert.IsType<GoToFilePopup>(second.Popup);
            Ui.Press(second, "ESCAPE");

            Ui.WaitFor(() => ReadNow(file) is { } kept && (double?)kept["editorFontSize"] == 17 && (string?)kept["theme"] == "Light",
                "both changes in settings.json", TimeSpan.FromSeconds(10));

            JsonObject changed = Read(file);
            changed["terminalFontSize"] = 21;
            string written = Path.Combine(settings, "settings.json.other.tmp");
            File.WriteAllText(written, changed.ToJsonString());
            File.Move(written, file, overwrite: true);
            Ui.WaitFor(() => first.TerminalPanel.View.FontSize == 21 && second.TerminalPanel.View.FontSize == 21,
                "both windows to follow the change another Passenger made to settings.json", TimeSpan.FromSeconds(30));
            Assert.Equal(17, first.Settings.EditorFontSize);
        }
        finally
        {
            first.ApplySettings(first.Settings with { Shortcuts = [] });
            second.Close();
            first.Close();
        }
        JsonObject final = Read(file);
        Assert.True((double?)final["editorFontSize"] == 17 && (string?)final["theme"] == "Light" && (double?)final["terminalFontSize"] == 21,
            $"settings.json lost a change: {final.ToJsonString()}");
    }
}

/// <summary>Another folder opened in a window over one that runs and debugs its program: both programs end, the Run, Debug
/// and Problems windows are emptied, and Run is the second folder's. Debugs through the window, so the class runs alone.</summary>
[Collection(ProcessAlone.Name)]
public sealed class ProjectWindowDebuggingTests : ProjectWindowsFolders
{
    /// <summary>Opening another folder in a window ends what the first ran and Run runs the second's own, and a window
    /// that debugged with Hot Reload is let go once it opens another folder or closes, as one flow, each step the check
    /// one test made in an instance of its own.</summary>
    [AvaloniaFact]
    public void A_window_that_ran_or_debugged_lets_go_of_it_as_another_folder_opens_or_it_closes()
    {
        Flow.StepApart<ProjectWindowDebuggingTests>("opening another folder in this window ends what the first ran and Run runs the seconds own", t => t.Opening_another_folder_in_this_window_ends_what_the_first_ran_and_Run_runs_the_seconds_own());
        Flow.StepApart<ProjectWindowDebuggingTests>("a window that debugged with hot reload then opened another folder is let go once closed", t => t.A_window_that_debugged_with_hot_reload_then_opened_another_folder_is_let_go_once_closed());
        Flow.StepApart<ProjectWindowDebuggingTests>("a window closed as it debugs with hot reload is let go", t => t.A_window_closed_as_it_debugs_with_hot_reload_is_let_go());
    }

    /// <summary>A folder's program running, another of its programs paused at a breakpoint, its build's warning in
    /// Problems; another folder opened in the same window: both programs are gone, the Run, Debug and Problems windows show
    /// nothing of the first folder, and Run runs the second folder's own configuration rather than saying one runs.</summary>
    private void Opening_another_folder_in_this_window_ends_what_the_first_ran_and_Run_runs_the_seconds_own()
    {
        File.WriteAllText(Path.Combine(alpha, "Alpha.csproj"),
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n    <ImplicitUsings>enable</ImplicitUsings>\n  </PropertyGroup>\n"
            + "  <Target Name=\"Warn\" BeforeTargets=\"Build\">\n    <Warning Code=\"ALPHA1\" Text=\"alpha warns at every build\" />\n  </Target>\n</Project>\n");
        string program = Path.Combine(alpha, "Program.cs");
        File.WriteAllText(program, "string name = System.Diagnostics.Debugger.IsAttached ? \"debugged.pid\" : \"run.pid\";\n"
            + $"File.WriteAllText(Path.Combine(@\"{alpha}\", name), Environment.ProcessId.ToString());\n"
            + "Console.WriteLine(\"alpha runs\");\n"
            + "Thread.Sleep(Timeout.Infinite);\n");
        Project(beta, "Beta");
        Restore.Run(alpha);
        Restore.Run(beta);
        MainWindow window = Started(LaunchOptions.Empty with { Folder = alpha }, languageServer: false);
        OwnProcess running = default;
        OwnProcess debugged = default;
        try
        {
            Assert.True(window.Perform(AppActions.RunProgram), "Run could not run in the first folder");
            running = OwnProcess.Of(Processes.WrittenId(Path.Combine(alpha, "run.pid"), "the first folder's program to run"));
            Ui.WaitFor(() => window.BottomPanel.Problems.Problems.Any(p => p.Message.Contains("alpha warns", StringComparison.Ordinal)), "the first folder's build warning in Problems");
            Ui.WaitFor(() => Output(window).Contains("alpha runs", StringComparison.Ordinal), "the first folder's program's output in the Run window");
            window.Debugger.Breakpoints.Toggle(PathNames.Canonical(program), 3);
            Assert.True(window.Perform(AppActions.Debug), "Debug could not run in the first folder");
            debugged = OwnProcess.Of(Processes.WrittenId(Path.Combine(alpha, "debugged.pid"), "the first folder's program to start under the debugger"));
            Ui.WaitFor(() => window.Debugger.Session is { State: Passenger.App.Debugging.DebugState.Paused } && window.BottomPanel.Debug.Frames.Count > 0,
                "the debugged program to stop at its breakpoint", TimeSpan.FromMinutes(2));

            Assert.Null(window.Open(beta));
            Ui.ClickButton(Asked(window), WindowWords.ThisWindow.English);
            Ui.WaitFor(() => window.Folder == PathNames.Canonical(beta), "the second folder to open in the window");
            Assert.True(Processes.Gone(running.Id), "The first folder's program still runs after the second folder opened in its window");
            Assert.True(Processes.Gone(debugged.Id), "The first folder's debugged program still runs after the second folder opened in its window");
            Assert.False(window.Runner.IsRunning || window.Debugger.IsDebugging, "The window still runs or debugs the first folder's program");
            Assert.Equal(string.Empty, Output(window));
            Assert.Equal(string.Empty, window.BottomPanel.Debug.Console.Document.Snapshot.ToString());
            Assert.Empty(window.BottomPanel.Debug.Frames);
            Assert.Empty(window.BottomPanel.Problems.Problems);

            Assert.Equal("Beta", window.Configuration?.Name);
            Assert.True(window.Perform(AppActions.RunProgram), "Run could not run in the second folder");
            Ui.WaitFor(() => Output(window).Contains("Process finished", StringComparison.Ordinal), "the second folder's program to run", TimeSpan.FromMinutes(3));
            Assert.True(Output(window).Contains("beta runs 6", StringComparison.Ordinal), $"Run ran something other than the second folder's program:\n{Output(window)}");
        }
        finally
        {
            running.Kill();
            debugged.Kill();
            window.Close();
        }
    }

    /// <summary>A program debugged with Hot Reload, held at its start so its update handlers' hook never reaches the window;
    /// another folder opened over it in its window, then the window closed: the window goes, held by nothing the first
    /// folder's debugger left listening for the program (#1450).</summary>
    private void A_window_that_debugged_with_hot_reload_then_opened_another_folder_is_let_go_once_closed()
    {
        using Debugging.Helpers.StartHold hold = new();
        string gamma = Folders();
        MainWindow first = Started(LaunchOptions.Empty with { Folder = gamma }, languageServer: false);
        try
        {
            Ui.Collected(Debugged(first, hold, then: beta), "the window that debugged a program with Hot Reload, then opened another folder and closed, to be let go: "
                + "held by the first folder's update handlers' hook, still waiting for its program, each such window would be kept for good");
        }
        finally
        {
            first.Close();
        }
    }

    /// <summary>A program debugged with Hot Reload, held at its start so its update handlers' hook never reaches the window,
    /// and the window closed as it debugs: the window goes, held by nothing its debugger left listening for the program
    /// (#1450).</summary>
    private void A_window_closed_as_it_debugs_with_hot_reload_is_let_go()
    {
        using Debugging.Helpers.StartHold hold = new();
        string gamma = Folders();
        MainWindow first = Started(LaunchOptions.Empty with { Folder = gamma }, languageServer: false);
        try
        {
            Ui.Collected(Debugged(first, hold, then: null), "the window closed as it debugged a program with Hot Reload to be let go: "
                + "held by its update handlers' hook, still waiting for its program, each such window would be kept for good");
        }
        finally
        {
            first.Close();
        }
    }

    /// <summary>Alpha and Beta, each a console project restored, and an empty folder for the window that stays open.</summary>
    private string Folders()
    {
        Project(alpha, "Alpha");
        Project(beta, "Beta");
        Restore.Run(alpha);
        Restore.Run(beta);
        return TestFolders.Create("gamma-");
    }

    /// <summary>A window on alpha opened from <paramref name="first"/> that debugs its program with Hot Reload, the program
    /// held at its start; then, with <paramref name="then"/>, that folder opened over it in the window; then the window
    /// closed: held only weakly here.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private WeakReference<MainWindow> Debugged(MainWindow first, Debugging.Helpers.StartHold hold, string? then)
    {
        MainWindow window = InNewWindow(first, alpha);
        OwnProcess program = default;
        try
        {
            window.SetConfigurations([new RunConfiguration
            {
                Name = "Alpha held",
                Project = Path.Combine(PathNames.Canonical(alpha), "Alpha.csproj"),
                Environment = new Dictionary<string, string>(hold.Environment),
            }], "Alpha held");
            Task<int> held = hold.Held(TimeSpan.FromMinutes(3));
            // Not settled: the start holds the window's background work for as long as the debugger waits for the program.
            Assert.True(window.Perform(AppActions.Debug), $"Debug did not start: {Ui.Said(window)}");
            program = OwnProcess.Of(Ui.AwaitPumped(held, "the build, then the program's runtime to come to the hold", TimeSpan.FromMinutes(3)));
            Assert.Equal(Passenger.App.Debugging.DebugState.Starting, window.Debugger.Session?.State);
            if (then is not null)
            {
                Assert.Null(window.Open(then));
                // Not settled: the start under way holds the window's background work until leaving the folder stops it.
                Ui.PumpUntil(() => window.Asking is not null, "the window to ask where the other folder opens", TimeSpan.FromSeconds(30));
                Ui.Click(window.Asking!.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && b.Content as string == WindowWords.ThisWindow.English), settle: false);
                Ui.WaitFor(() => window.Folder == PathNames.Canonical(then), "the other folder to open in the window");
                Assert.True(Processes.Gone(program.Id), "The program debugged in the first folder still runs after another folder opened in its window");
            }
        }
        finally
        {
            window.Close();
            program.Kill();
        }
        Ui.Settle();
        Assert.Equal([first], PassengerApp.Windows);
        return new WeakReference<MainWindow>(window);
    }
}

/// <summary>The state folder and two folders a test of several windows opens, and the helpers that start and ask them.</summary>
public abstract class ProjectWindowsFolders : IDisposable
{
    protected readonly string settings = TestFolders.Create("windows-state-");
    protected readonly string alpha = TestFolders.Create("alpha-");
    protected readonly string beta = TestFolders.Create("beta-");

    public void Dispose()
    {
        TestFolders.Delete(settings);
        TestFolders.Delete(alpha);
        TestFolders.Delete(beta);
    }

    /// <summary>The window a person starts, as the app makes it: its layout and settings kept in the test's state folder,
    /// then the command line taken; with no C# language server for a test that asks nothing of C#
    /// (<paramref name="languageServer"/>), in whatever folder the window opens; asking what a person sees asked where
    /// <paramref name="seen"/>, as the run's windows are otherwise nobody's (<see cref="MainWindow.Unseen"/>).</summary>
    protected MainWindow Started(LaunchOptions options, bool languageServer = true, bool seen = false)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = languageServer, Unseen = !seen && PassengerApp.ShowsNoWindow };
        window.Show();
        window.KeepLayout();
        window.KeepSettings();
        window.Start(options);
        Ui.Settle();
        return window;
    }

    /// <summary>A folder opened from a window over another, answered New Window: the window it opened in.</summary>
    protected static MainWindow InNewWindow(MainWindow from, string folder)
    {
        Assert.Null(from.Open(folder));
        Ui.ClickButton(Asked(from), WindowWords.NewWindow.English);
        return PassengerApp.Windows.Single(w => w.Folder == PathNames.Canonical(folder));
    }

    protected static OpenProjectDialog Asked(MainWindow window)
    {
        Ui.Settle();
        return window.Asking ?? throw new InvalidOperationException($"Opening a folder over {window.Folder} did not ask where");
    }

    /// <summary>The question a window closed with a read-only file's changes asks, held to the dialogs' rules.</summary>
    protected static ChoiceDialog Unsaved(MainWindow window)
    {
        Ui.WaitFor(() => window.OwnedWindows.OfType<ChoiceDialog>().Any(), $"the window over {window.Folder} to ask about the changes it cannot save");
        ChoiceDialog asked = DialogButtonsTests.Check(window.OwnedWindows.OfType<ChoiceDialog>().Single());
        Assert.Equal("Clear Read-Only Status", asked.Title);
        return asked;
    }

    protected static Button[] Buttons(Window dialog) => [.. dialog.GetVisualDescendants().OfType<Button>().Where(b => b is not Avalonia.Controls.Primitives.ToggleButton)];

    /// <summary>A console project whose Program.cs prints its name with a total, has a local it never uses (a warning) and
    /// a local only the language server colours as one.</summary>
    protected static void Project(string folder, string name)
    {
        File.WriteAllText(Path.Combine(folder, $"{name}.csproj"),
            TestProjects.Console("<ImplicitUsings>enable</ImplicitUsings>"));
        string lower = name.ToLowerInvariant();
        File.WriteAllText(Path.Combine(folder, "Program.cs"),
            $"int {lower}Total = 2 * 3;\nint {lower}Unused = 1;\nConsole.WriteLine($\"{lower} runs {{{lower}Total}}\");\n");
    }

    /// <summary>Waits for the server's colour on the local's use in the window's file.</summary>
    protected static void Coloured(MainWindow window, string local)
    {
        OpenDocument document = window.EditorArea.Active!;
        int use = document.Text.Snapshot.ToString().IndexOf("{" + local, StringComparison.Ordinal) + 1;
        Ui.WaitFor(() => document.Highlighter!.GetSpans(document.Text.Snapshot, use, 1).Any(s => s.Start == use && s.Kind == TokenKind.Local),
            $"the language server's colour on {local} in {window.Folder}");
    }

    protected static bool Marked(MainWindow window, string local) =>
        window.EditorArea.Active!.Markers.Any(m => m.Message.Contains($"'{local}'", StringComparison.Ordinal));

    protected static string Output(MainWindow window) => window.BottomPanel.Run.Document.Snapshot.ToString();

    protected static JsonObject Read(string file) => (JsonObject)JsonNode.Parse(File.ReadAllText(file))!;

    /// <summary>The file as a wait looks at it: null while it is not there, or not yet whole, or being replaced (Windows
    /// refuses a reader as the store renames its temporary file over it).</summary>
    protected static JsonObject? ReadNow(string file)
    {
        try
        {
            return JsonNode.Parse(Ui.Shared(file)) as JsonObject;
        }
        catch (Exception unread) when (unread is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    protected static IDisposable TestsTheme() => new ThemeBack(Avalonia.Application.Current!.RequestedThemeVariant);

    private sealed class ThemeBack(Avalonia.Styling.ThemeVariant? theme) : IDisposable
    {
        public void Dispose() => Avalonia.Application.Current!.RequestedThemeVariant = theme;
    }
}
