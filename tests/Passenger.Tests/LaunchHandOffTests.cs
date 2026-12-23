using System.Diagnostics;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.State;
using Passenger.App.Welcome;
using Passenger.Core;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>A person's second launch, as Godot's editor makes one for a script: Passenger's own executable run with a
/// folder, <c>--file</c> and <c>--caret</c> hands them to the Passenger already running in its state and ends, the
/// running one's window on that folder taking the file at the line, no second Passenger or window made; one for a folder
/// no window has is opened by the running Passenger in a window of its own; with none running, the launch is the
/// Passenger (headless here, as the run's launches are), and the next launch goes to it.</summary>
public sealed class LaunchHandOffTests
{
    private static readonly string Passenger = Product.Program;

    /// <summary>A second launch, a recent solution's shortcut or New Window goes to the Passenger already running, to
    /// the window on its folder at its line, or opens one of its own, and with none running the launch is the
    /// Passenger, as one flow, each step the check one test made in an instance of its own.</summary>
    [AvaloniaFact]
    public void A_launch_goes_to_the_running_Passenger_and_its_window_on_the_folder()
    {
        Flow.StepApart<LaunchHandOffTests>("a second launch with a file and caret goes to the window on its folder at its line with no second window", t => t.A_second_launch_with_a_file_and_caret_goes_to_the_window_on_its_folder_at_its_line_with_no_second_window());
        Flow.StepApart<LaunchHandOffTests>("a launch counting its caret from zero as Godot s editor fills it in puts the caret on that line", t => t.A_launch_counting_its_caret_from_zero_as_Godot_s_editor_fills_it_in_puts_the_caret_on_that_line());
        Flow.StepApart<LaunchHandOffTests>("a launch for a folder no window has is opened by the running Passenger in a window of its own", t => t.A_launch_for_a_folder_no_window_has_is_opened_by_the_running_Passenger_in_a_window_of_its_own());
        Flow.StepApart<LaunchHandOffTests>("a recent solution s shortcut opens it in the running Passenger and New Window makes a window with nothing open", t => t.A_recent_solution_s_shortcut_opens_it_in_the_running_Passenger_and_New_Window_makes_a_window_with_nothing_open());
        Flow.StepApart<LaunchHandOffTests>("with no Passenger running a launch is the Passenger and the next launch goes to it", t => t.With_no_Passenger_running_a_launch_is_the_Passenger_and_the_next_launch_goes_to_it());
        Flow.StepApart<LaunchHandOffTests>("a start on a solution puts the caret its command line names over the place its window kept for that file", t => t.A_start_on_a_solution_puts_the_caret_its_command_line_names_over_the_place_its_window_kept_for_that_file());
        Flow.StepApart<LaunchHandOffTests>("a worktree named by its branch opens on the solution its repository s window shows comes forward again with its file at the caret and a name none has is refused", t => t.A_worktree_named_by_its_branch_opens_on_the_solution_its_repository_s_window_shows_comes_forward_again_with_its_file_at_the_caret_and_a_name_none_has_is_refused());
        Flow.StepApart<LaunchHandOffTests>("with no Passenger running a worktree opens on the solution Recent Solutions last had for its repository", t => t.With_no_Passenger_running_a_worktree_opens_on_the_solution_Recent_Solutions_last_had_for_its_repository());
        Flow.StepApart<LaunchHandOffTests>("a worktree s launch goes to a window on that worktree alone never to one on a worktree inside its folder", t => t.A_worktree_s_launch_goes_to_a_window_on_that_worktree_alone_never_to_one_on_a_worktree_inside_its_folder());
        Flow.StepApart<LaunchHandOffTests>("a worktree opened from a trusted repository s window on a folder is trusted as the repository is and shows that folder", t => t.A_worktree_opened_from_a_trusted_repository_s_window_on_a_folder_is_trusted_as_the_repository_is_and_shows_that_folder());
        Flow.StepApart<LaunchHandOffTests>("a worktree started with no window of its repository is trusted as its repository is and asks where that is not", t => t.A_worktree_started_with_no_window_of_its_repository_is_trusted_as_its_repository_is_and_asks_where_that_is_not());
        Flow.StepApart<LaunchHandOffTests>("a bare repository s own folder is no worktree to open or to list", t => t.A_bare_repository_s_own_folder_is_no_worktree_to_open_or_to_list());
    }

    /// <summary>Where a worktree launch's solution lies below the repository's top, so a window on it is told from one on
    /// the worktree's folder by the folder it holds.</summary>
    private const string Below = "src/App.slnx";

    /// <summary>A repository on main holding <see cref="Below"/> and a file of 30 lines beside it, with a worktree on
    /// feature-x in a folder of another name and one on other in a folder named feature-x, both in <paramref name="worktrees"/>:
    /// the worktree on feature-x's folder.</summary>
    private static string Repository(string main, string worktrees)
    {
        TestFolders.Write(main, Below, "<Solution />\n");
        TestFolders.Write(main, "src/Foo.cs", string.Concat(Enumerable.Range(1, 30).Select(n => $"// line {n}\n")));
        TestGit.Init(main);
        string tree = PathNames.Canonical(Path.Combine(worktrees, "app-feature-x"));
        TestGit.Run(main, "worktree", "add", "-q", "-b", "feature-x", tree);
        TestGit.Run(main, "worktree", "add", "-q", "-b", "other", Path.Combine(worktrees, "feature-x"));
        return tree;
    }

    /// <summary><c>passenger --worktree feature-x</c> from the main worktree's folder, as an agent finishing there runs it:
    /// the worktree on that branch, not the one whose folder is named so, opens in a window of its own on the solution the
    /// repository's window shows; again, with a file of it from its top and a caret, that window comes forward with the
    /// file at the caret; a name no worktree has is refused, naming the worktrees there are.</summary>
    private void A_worktree_named_by_its_branch_opens_on_the_solution_its_repository_s_window_shows_comes_forward_again_with_its_file_at_the_caret_and_a_name_none_has_is_refused()
    {
        string main = TestFolders.Create("launch-repo-");
        string worktrees = TestFolders.Create("launch-worktrees-");
        try
        {
            string tree = Repository(main, worktrees);
            string solution = PathNames.Canonical(Path.Combine(tree, Below));
            MainWindow window = Ui.OpenFolder(Path.Combine(main, Below), languageServer: false);
            Ui.Landed(() => window.Vcs.Branch == "main", "the window's repository read");

            Launched(["--worktree", "feature-x"], StateStore.DefaultRoot, from: main);

            Ui.WaitFor(() => PassengerApp.Windows.Any(w => w != window && w.WorkspaceModel?.OpenedAs is { } shown && PathNames.Same(shown, solution)),
                () => $"a window of its own on {solution}; the windows have {string.Join(", ", PassengerApp.Windows.Select(w => w.WorkspaceModel?.OpenedAs ?? w.Folder ?? "nothing"))} open");
            MainWindow opened = PassengerApp.Windows.Single(w => w.WorkspaceModel?.OpenedAs is { } shown && PathNames.Same(shown, solution));
            int windows = PassengerApp.Windows.Count;
            PassengerApp.BringForward(window);
            Ui.Settle();

            Launched(["--worktree", "feature-x", "--file", "src/Foo.cs", "--caret", "20:4"], StateStore.DefaultRoot, from: main);

            Ui.WaitFor(() => Caret(opened) == (PathNames.Canonical(Path.Combine(tree, "src", "Foo.cs")), new TextPosition(19, 3)),
                () => $"the worktree's src/Foo.cs at 20:4 in its window; it shows {opened.EditorArea.Active?.Path ?? "nothing"} at {Caret(opened).At}");
            Assert.True(PassengerApp.Windows.Count == windows && PassengerApp.Front == opened,
                $"The second launch was to bring the worktree's window forward with no other window made; {PassengerApp.Windows.Count} windows are open where {windows} were, the front one on {PassengerApp.Front?.Folder}");

            (int code, string said) = Ended(["--worktree", "no-such"], StateStore.DefaultRoot, main);
            string[] listed = [$"main ({Path.GetFileName(PathNames.Canonical(main))})", "feature-x (app-feature-x)", "other (feature-x)"];
            Assert.True(code == 2 && said.StartsWith("passenger: no worktree of the repository has the branch or folder 'no-such'; its worktrees are ", StringComparison.Ordinal)
                && listed.All(l => said.Contains(l, StringComparison.Ordinal)),
                $"A name no worktree has was to be refused with exit code 2, naming {string.Join(", ", listed)}; it exited {code} and wrote:\n{said}");
            opened.Close();
            Ui.Settle();
        }
        finally
        {
            TestFolders.Delete(worktrees);
        }
    }

    /// <summary>A worktree inside the main one's folder (as agents make them, under a dot folder) is another checkout: with
    /// only its window open, <c>--worktree main</c> opens the main worktree in a window of its own, its file there; and with
    /// a window on a solution deep in the main worktree, whose folder's path is the longer, that window takes the launch.</summary>
    private void A_worktree_s_launch_goes_to_a_window_on_that_worktree_alone_never_to_one_on_a_worktree_inside_its_folder()
    {
        const string deep = "src/Passenger.App.Desktop/App.slnx";
        string main = PathNames.Canonical(TestFolders.Create("launch-repo-"));
        TestFolders.Write(main, deep, "<Solution />\n");
        TestFolders.Write(main, "src/Passenger.App.Desktop/Foo.cs", string.Concat(Enumerable.Range(1, 30).Select(n => $"// line {n}\n")));
        TestGit.Init(main);
        string inside = PathNames.Canonical(Path.Combine(main, ".wt", "x"));
        TestGit.Run(main, "worktree", "add", "-q", "-b", "x", inside);
        string file = PathNames.Canonical(Path.Combine(main, "src", "Passenger.App.Desktop", "Foo.cs"));
        MainWindow nested = Ui.OpenFolder(inside, languageServer: false);
        Ui.Landed(() => nested.Vcs.Branch == "x", "the nested worktree's window's repository read");

        Launched(["--worktree", "main", "--file", "src/Passenger.App.Desktop/Foo.cs", "--caret", "20:4"], StateStore.DefaultRoot, from: main);

        Ui.WaitFor(() => PassengerApp.Windows.Any(w => w != nested && w.Folder is { } on && PathNames.Same(on, main)),
            () => $"a window of its own on the main worktree, {main}, where only one on the worktree inside it was open; the windows are on {string.Join(", ", PassengerApp.Windows.Select(w => w.Folder ?? "nothing"))}, the nested one showing {nested.EditorArea.Active?.Path ?? "no file"}");
        MainWindow first = PassengerApp.Windows.Single(w => w != nested && w.Folder is { } on && PathNames.Same(on, main));
        Ui.WaitFor(() => Caret(first) == (file, new TextPosition(19, 3)),
            () => $"the main worktree's Foo.cs at 20:4 in its window; it shows {first.EditorArea.Active?.Path ?? "nothing"} at {Caret(first).At}");
        Assert.True(nested.EditorArea.Active is null, $"The window on the worktree inside was to be left alone; it shows {nested.EditorArea.Active?.Path}, a file of another checkout");
        first.Close();
        Ui.Settle();

        MainWindow onSolution = Ui.OpenFolder(Path.Combine(main, deep), languageServer: false);
        Ui.Landed(() => onSolution.Vcs.Branch == "main", "the main worktree's window's repository read");
        Assert.True(onSolution.Folder!.Length > inside.Length, $"The solution's folder, {onSolution.Folder}, was to have a longer path than the worktree inside, {inside}");
        PassengerApp.BringForward(nested);
        Ui.Settle();
        int windows = PassengerApp.Windows.Count;

        Launched(["--worktree", "main", "--file", "src/Passenger.App.Desktop/Foo.cs", "--caret", "10:2"], StateStore.DefaultRoot, from: main);

        Ui.WaitFor(() => Caret(onSolution) == (file, new TextPosition(9, 1)),
            () => $"the main worktree's Foo.cs at 10:2 in the window on its solution; that window shows {onSolution.EditorArea.Active?.Path ?? "nothing"} at {Caret(onSolution).At}, the one on the worktree inside {nested.EditorArea.Active?.Path ?? "no file"}");
        Assert.True(PassengerApp.Windows.Count == windows && PassengerApp.Front == onSolution && nested.EditorArea.Active is null,
            $"The main worktree's window was to come forward with no other made and the nested one left alone; {PassengerApp.Windows.Count} windows are open where {windows} were, the front one on {PassengerApp.Front?.Folder}, the nested one showing {nested.EditorArea.Active?.Path ?? "no file"}");
        onSolution.Close();
        nested.Close();
        Ui.Settle();
    }

    /// <summary>With the repository trusted by the person and its window on a folder below its top, the worktree
    /// <c>--worktree</c> names opens as Open Worktree… opens it from that window: trusted as the repository is, asking
    /// nothing, on the same folder below its own top.</summary>
    private void A_worktree_opened_from_a_trusted_repository_s_window_on_a_folder_is_trusted_as_the_repository_is_and_shows_that_folder()
    {
        string main = PathNames.Canonical(TestFolders.Create("launch-repo-"));
        string worktrees = TestFolders.Create("launch-worktrees-");
        string? tree = null;
        try
        {
            TestFolders.Write(main, "docs/notes.md", "# Notes\n");
            tree = Repository(main, worktrees);
            using IDisposable askedMain = WorkspaceTrust.Ask(main);
            using IDisposable askedTree = WorkspaceTrust.Ask(tree);
            WorkspaceTrust.Trust(main);
            MainWindow window = Ui.OpenFolder(Path.Combine(main, "docs"), languageServer: false);
            Ui.Landed(() => window.Vcs.Branch == "main", "the window's repository read");
            Assert.True(!WorkspaceTrust.Trusts(tree), $"The worktree {tree} was to be untrusted before it is opened");
            string below = PathNames.Canonical(Path.Combine(tree, "docs"));

            Launched(["--worktree", "feature-x"], StateStore.DefaultRoot, from: main);

            Ui.WaitFor(() => PassengerApp.Windows.Any(w => w != window && w.Folder is { } on && PathNames.Same(on, below) && w.WorkspaceModel?.OpenedAs is { } shown && PathNames.Same(shown, below)),
                () => $"a window of its own on the worktree's folder {below}, as the repository's window is on its docs; the windows have {string.Join(", ", PassengerApp.Windows.Select(w => w.WorkspaceModel?.OpenedAs ?? w.Folder ?? "nothing"))} open");
            MainWindow opened = PassengerApp.Windows.Single(w => w != window && w.Folder is { } on && PathNames.Same(on, below));
            Ui.Settle();
            Assert.True(WorkspaceTrust.Trusts(tree) && opened.AskingTrust is null,
                $"The worktree of a trusted repository was to open trusted, asking nothing, as Open Worktree… opens it; trusted: {WorkspaceTrust.Trusts(tree)}, asking: {opened.AskingTrust is not null}");
            opened.Close();
            Ui.Settle();
        }
        finally
        {
            WorkspaceTrust.TakeBack(main);
            if (tree is not null)
            {
                WorkspaceTrust.TakeBack(tree);
            }
            TestFolders.Delete(worktrees);
        }
    }

    /// <summary>Passenger started on a worktree with no window of its repository to open it from, as <c>--worktree</c> starts
    /// it with no Passenger running: one of a repository the person trusts opens trusted, asking nothing, as Open Worktree…
    /// opens one; one of a repository they never trusted asks, whichever worktree Passenger was started in.</summary>
    private void A_worktree_started_with_no_window_of_its_repository_is_trusted_as_its_repository_is_and_asks_where_that_is_not()
    {
        string main = PathNames.Canonical(TestFolders.Create("launch-repo-"));
        string worktrees = TestFolders.Create("launch-worktrees-");
        string? tree = null;
        try
        {
            tree = Repository(main, worktrees);
            string other = PathNames.Canonical(Path.Combine(worktrees, "feature-x"));
            string repository = PathNames.Canonical(Path.Combine(main, ".git"));
            using IDisposable askedMain = WorkspaceTrust.Ask(main);
            using IDisposable askedTree = WorkspaceTrust.Ask(tree);
            using IDisposable askedOther = WorkspaceTrust.Ask(other);
            MainWindow Started(string worktree)
            {
                MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false };
                window.Show();
                window.Start(LaunchOptions.Empty with { Folder = worktree, Worktrees = [main, tree, other], Repository = repository });
                Ui.Settle();
                return window;
            }

            MainWindow asking = Started(other);
            Assert.True(!WorkspaceTrust.Trusts(other) && asking.AskingTrust is not null,
                $"A worktree of a repository never trusted was to open untrusted and ask; trusted: {WorkspaceTrust.Trusts(other)}, asking: {asking.AskingTrust is not null}");
            asking.AskingTrust!.Close();
            asking.Close();
            Ui.Settle();

            WorkspaceTrust.Trust(main);
            MainWindow trusted = Started(tree);
            Assert.True(WorkspaceTrust.Trusts(tree) && trusted.AskingTrust is null && trusted.Folder is { } on && PathNames.Same(on, tree),
                $"A worktree of a trusted repository was to open trusted, asking nothing, as Open Worktree… opens one; it opened {trusted.Folder ?? "nothing"}, trusted: {WorkspaceTrust.Trusts(tree)}, asking: {trusted.AskingTrust is not null}");
            trusted.Close();
            Ui.Settle();
        }
        finally
        {
            WorkspaceTrust.TakeBack(main);
            if (tree is not null)
            {
                WorkspaceTrust.TakeBack(tree);
            }
            TestFolders.Delete(worktrees);
        }
    }

    /// <summary>From a worktree of a bare repository, the repository's own folder, which git lists first, has no checkout:
    /// its name is refused as no worktree's, and the worktrees named are the real ones alone.</summary>
    private void A_bare_repository_s_own_folder_is_no_worktree_to_open_or_to_list()
    {
        string main = TestFolders.Create("launch-repo-");
        string beside = TestFolders.Create("launch-bare-");
        TestFolders.Write(main, Below, "<Solution />\n");
        TestGit.Init(main);
        string bare = Path.Combine(beside, "bare.git");
        TestGit.Run(main, "clone", "-q", "--bare", main, bare);
        string linked = Path.Combine(beside, "bare-main");
        TestGit.Run(bare, "worktree", "add", "-q", linked, "main");

        (int code, string said) = Ended(["--worktree", "bare.git"], StateStore.DefaultRoot, linked);

        Assert.True(code == 2 && said.TrimEnd().EndsWith("no worktree of the repository has the branch or folder 'bare.git'; its worktrees are main (bare-main)", StringComparison.Ordinal),
            $"A bare repository's folder was to be refused as no worktree, naming main (bare-main) alone; it exited {code} and wrote:\n{said}");
    }

    /// <summary>With no Passenger running there is no window to take the solution's path from: the launch is the Passenger,
    /// on the worktree's solution at the path of the one Recent Solutions last had for the repository, which a second
    /// launch for the worktree finds open.</summary>
    private void With_no_Passenger_running_a_worktree_opens_on_the_solution_Recent_Solutions_last_had_for_its_repository()
    {
        string state = TestFolders.Create("launch-state-");
        string main = TestFolders.Create("launch-repo-");
        string worktrees = TestFolders.Create("launch-worktrees-");
        try
        {
            string tree = Repository(main, worktrees);
            MainWindow window = Keeping(state, main);
            window.OpenFolder(Path.Combine(main, Below));
            Ui.Settle();
            window.Close();
            Ui.Settle();
            StateStore.LandWaiting();
            string held = PathNames.Canonical(Path.Combine(tree, "src"));

            using Process first = Start(["--worktree", "feature-x"], state, main);
            Task<string> said = first.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
            try
            {
                string sockets = SocketFolders.For(state);
                Ui.PumpUntil(() => Directory.Exists(sockets) && Directory.EnumerateFiles(sockets, "*.open").Any() || !DotnetProcesses.Runs(first),
                    $"the Passenger the worktree's launch started to listen for launches in {sockets}", TimeSpan.FromMinutes(2));
                if (!DotnetProcesses.Runs(first))
                {
                    Assert.Fail($"The worktree's launch, with no Passenger running, ended with exit code {first.ExitCode} rather than being the Passenger");
                }

                string log = Path.Combine(state, "logs", "passenger.log");
                Launched(["--worktree", "feature-x"], state, () => File.Exists(log) ? Ui.Shared(log) : "no log", main);

                Ui.PumpUntil(() => File.Exists(log) && Ui.Shared(log).Contains("taken by the window on " + held, StringComparison.Ordinal),
                    $"the first launch's Passenger to say in its log that its window on the worktree's solution, in {held}, took the second launch");
            }
            finally
            {
                first.StandardInput.Close();
                if (!Ui.Pumped(() => !DotnetProcesses.Runs(first), TimeSpan.FromSeconds(30)))
                {
                    OwnProcess.Of(first).Kill();
                }
                Ui.AwaitPumped(said, "the first launch's standard error to end");
            }
        }
        finally
        {
            TestFolders.Delete(worktrees);
        }
    }

    /// <summary>Passenger started on a solution with <c>--file</c> and <c>--caret</c>, where its window kept that file's
    /// caret on another line and another file's tab as it last quit: the file is in front at the caret the command line
    /// names, laid after the kept tabs came back, the other tab still open.</summary>
    private void A_start_on_a_solution_puts_the_caret_its_command_line_names_over_the_place_its_window_kept_for_that_file()
    {
        string state = TestFolders.Create("launch-state-");
        string game = PathNames.Canonical(TestFolders.Create("launch-game-"));
        string solution = TestFolders.Write(game, "Game.slnx", "<Solution />\n");
        string foo = PathNames.Canonical(TestFolders.Write(game, "src/Foo.cs", string.Concat(Enumerable.Range(1, 30).Select(n => $"// line {n}\n"))));
        string bar = PathNames.Canonical(TestFolders.Write(game, "src/Bar.cs", "// bar\n"));
        MainWindow kept = Keeping(state, solution);
        kept.OpenFile(bar);
        kept.NavigateTo(foo, new TextPosition(2, 0));
        Ui.Settle();
        kept.Close();
        Ui.Settle();
        StateStore.LandWaiting();

        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false, StateFolder = state };
        window.Show();
        window.KeepLayout();
        window.Start(LaunchOptions.Parse([solution, "--file", "src/Foo.cs", "--caret", "20:4"]));
        Ui.Settle();

        Assert.True(Caret(window) == (foo, new TextPosition(19, 3)) && window.EditorArea.Documents.Any(d => d.Path == bar),
            $"The start was to show src/Foo.cs at 20:4 over the line 3 its window kept, with Bar.cs's kept tab still open; it shows {window.EditorArea.Active?.Path ?? "nothing"} at "
            + $"{Caret(window).At} beside {string.Join(", ", window.EditorArea.Documents.Select(d => d.Path))}");
        window.Close();
    }

    private void A_second_launch_with_a_file_and_caret_goes_to_the_window_on_its_folder_at_its_line_with_no_second_window()
    {
        string folder = TestFolders.Create("launch-");
        string script = TestFolders.Write(folder, "Player.cs", "one\ntwo\nthree\nfour\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        int windows = PassengerApp.Windows.Count;

        Launched([folder, "--file", script, "--caret", "3:2"], StateStore.DefaultRoot);

        Ui.WaitFor(() => Caret(window) == (PathNames.Canonical(script), new TextPosition(2, 1)),
            () => $"the launch's file in the window on its folder with the caret at 3:2; it shows {window.EditorArea.Active?.Path ?? "nothing"} at {Caret(window).At}");
        Assert.True(PassengerApp.Windows.Count == windows && PassengerApp.Front == window,
            $"The launch was to go to the window on its folder, brought forward, with no other window made; {PassengerApp.Windows.Count} windows are open "
            + $"where {windows} were, the front one on {PassengerApp.Front?.Folder}");
    }

    private void A_launch_counting_its_caret_from_zero_as_Godot_s_editor_fills_it_in_puts_the_caret_on_that_line()
    {
        string folder = TestFolders.Create("launch-");
        string script = TestFolders.Write(folder, "Player.cs", "one\ntwo\nthree\nfour\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);

        Launched([folder, "--file", script, "--caret", "0:0", "--zero-based"], StateStore.DefaultRoot);

        Ui.WaitFor(() => Caret(window) == (PathNames.Canonical(script), new TextPosition(0, 0)),
            () => $"the caret at the file's first line and column, as Godot's 0:0 says; it shows {window.EditorArea.Active?.Path ?? "nothing"} at {Caret(window).At}");
    }

    private void A_launch_for_a_folder_no_window_has_is_opened_by_the_running_Passenger_in_a_window_of_its_own()
    {
        string open = TestFolders.Create("launch-open-");
        TestFolders.Write(open, "notes.txt", "open\n");
        string other = TestFolders.Create("launch-other-");
        string script = TestFolders.Write(other, "Enemy.cs", "one\ntwo\nthree\n");
        MainWindow window = Ui.OpenFolder(open, languageServer: false);

        Launched([other, "--file", script, "--caret", "2:1"], StateStore.DefaultRoot);

        Ui.WaitFor(() => PassengerApp.Windows.Any(w => w != window && w.Folder == PathNames.Canonical(other)),
            () => $"a window of the running Passenger's own on {other}; its windows are on {string.Join(", ", PassengerApp.Windows.Select(w => w.Folder ?? "nothing"))}");
        MainWindow opened = PassengerApp.Windows.Single(w => w.Folder == PathNames.Canonical(other));
        Ui.WaitFor(() => Caret(opened) == (PathNames.Canonical(script), new TextPosition(1, 0)),
            () => $"the launch's file at 2:1 in the window made for its folder; it shows {opened.EditorArea.Active?.Path ?? "nothing"} at {Caret(opened).At}");
        Assert.True(window.Folder == PathNames.Canonical(open) && PassengerApp.Front == opened,
            $"The window on {open} was to keep its folder and the new one to come forward; it is on {window.Folder}, the front one on {PassengerApp.Front?.Folder}");
    }

    /// <summary>The taskbar's jump list and the Dock's menu list the window's recent ones as starts of Passenger naming each,
    /// which the running Passenger takes as it takes any second start; its New Window task makes a window with nothing open.</summary>
    private void A_recent_solution_s_shortcut_opens_it_in_the_running_Passenger_and_New_Window_makes_a_window_with_nothing_open()
    {
        string state = TestFolders.Create("launch-state-");
        string gone = TestFolders.Create("launch-gone-");
        string game = PathNames.Canonical(TestFolders.Create("launch-game-"));
        string solution = TestFolders.Write(game, "Game.slnx", "<Solution />\n");
        string notes = PathNames.Canonical(TestFolders.Create("launch-notes-"));
        TestFolders.Write(notes, "notes.txt", "notes\n");
        MainWindow window = Keeping(state, gone);
        window.OpenFolder(solution);
        Ui.Settle();
        window.OpenFolder(notes);
        Ui.Settle();
        TestFolders.Delete(gone);
        Ui.Await(window.LookAtRecentAsync(), "the recent ones looked at on disk");

        (string Path, RecentShortcut Shortcut)[] listed = [.. window.Shortcuts];

        Assert.True(listed.Select(l => (l.Path, l.Shortcut.Title)).SequenceEqual([(notes, Path.GetFileName(notes)), (solution, "Game")]),
            $"The jump list was to list the folder and the solution opened, newest first, and not the folder gone from disk; it lists {string.Join(", ", listed.Select(l => $"{l.Shortcut.Title} ({l.Path})"))}");
        Launched(listed[1].Shortcut.Arguments, StateStore.DefaultRoot);
        Ui.WaitFor(() => PassengerApp.Windows.Any(w => w != window && w.WorkspaceModel?.OpenedAs == solution),
            () => $"a window of the running Passenger's on {solution}; its windows are on {string.Join(", ", PassengerApp.Windows.Select(w => w.WorkspaceModel?.OpenedAs ?? w.Folder ?? "nothing"))}");

        int windows = PassengerApp.Windows.Count;
        Launched(RecentShortcuts.NewWindow.Arguments, StateStore.DefaultRoot);
        Ui.WaitFor(() => PassengerApp.Windows.Count == windows + 1 && PassengerApp.Front is { Folder: null } made && made != window,
            () => $"a new window with nothing open in front; {PassengerApp.Windows.Count} windows are open where {windows} were, the front one on {PassengerApp.Front?.Folder ?? "nothing"}");
    }

    /// <summary>A window keeping its folder's tabs in the state given.</summary>
    private static MainWindow Keeping(string state, string folder)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false, StateFolder = state };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(folder);
        Ui.Settle();
        return window;
    }

    private void With_no_Passenger_running_a_launch_is_the_Passenger_and_the_next_launch_goes_to_it()
    {
        string state = TestFolders.Create("launch-state-");
        string folder = TestFolders.Write(TestFolders.Create("launch-"), "Player.cs", "one\ntwo\nthree\n");
        string project = Path.GetDirectoryName(folder)!;
        using Process first = Start([project], state);
        Task<string> said = first.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        try
        {
            string sockets = SocketFolders.For(state);
            Ui.PumpUntil(() => Directory.Exists(sockets) && Directory.EnumerateFiles(sockets, "*.open").Any() || !DotnetProcesses.Runs(first),
                $"the Passenger the first launch started to listen for launches in {sockets}", TimeSpan.FromMinutes(2));
            if (!DotnetProcesses.Runs(first))
            {
                Assert.Fail($"The first launch, with no Passenger running, ended with exit code {first.ExitCode} rather than being the Passenger");
            }

            string log = Path.Combine(state, "logs", "passenger.log");
            Launched([project, "--file", folder, "--caret", "3:1"], state, () => File.Exists(log) ? Ui.Shared(log) : "no log");

            Ui.PumpUntil(() => File.Exists(log) && Ui.Shared(log).Contains("taken by the window on " + PathNames.Canonical(project), StringComparison.Ordinal),
                $"the first launch's Passenger to say in its log that it took the second launch in its window on {project}");
        }
        finally
        {
            first.StandardInput.Close();
            if (!Ui.Pumped(() => !DotnetProcesses.Runs(first), TimeSpan.FromSeconds(30)))
            {
                OwnProcess.Of(first).Kill();
            }
            Ui.AwaitPumped(said, "the first launch's standard error to end");
        }
    }

    /// <summary>The caret's place in the window's file shown, and that file.</summary>
    private static (string? Path, TextPosition At) Caret(MainWindow window)
    {
        if (window.EditorArea.Active is not { } shown)
        {
            return (null, default);
        }
        int caret = window.EditorArea.CodeEditor.Selections.Primary.Caret;
        TextSnapshot text = shown.Text.Snapshot;
        int line = text.GetLineFromOffset(caret);
        return (shown.Path, new TextPosition(line, caret - text.GetLineStart(line)));
    }

    /// <summary>A launch run with its input left open, so one that started a Passenger of its own rather than handing itself
    /// over would never end: fails unless it ended with exit code 0 within the limit, its window's loop run meanwhile.</summary>
    private static void Launched(IReadOnlyList<string> arguments, string state, Func<string>? running = null, string? from = null)
    {
        using Process launch = Start(arguments, state, from);
        Task<string> error = launch.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        try
        {
            bool ended = Ui.Pumped(() => !DotnetProcesses.Runs(launch), TimeSpan.FromSeconds(60));
            string errors = ended ? Ui.AwaitPumped(error, "the launch's standard error to end") : string.Empty;
            Assert.True(ended && launch.ExitCode == 0, ended ? $"The launch ended with exit code {launch.ExitCode}: {errors}"
                : $"The launch was still running after 60 s: it started a Passenger of its own rather than handing itself to the one running{(running is null ? string.Empty : $"\nThe running one's log:\n{running()}")}");
        }
        finally
        {
            if (DotnetProcesses.Runs(launch))
            {
                OwnProcess.Of(launch).Kill();
            }
        }
    }

    /// <summary>A launch refused before anything starts: its exit code and what it wrote on standard error.</summary>
    private static (int Code, string Said) Ended(IReadOnlyList<string> arguments, string state, string from)
    {
        using Process launch = Start(arguments, state, from);
        Task<string> error = launch.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
        try
        {
            Assert.True(Ui.Pumped(() => !DotnetProcesses.Runs(launch), TimeSpan.FromSeconds(60)), "The launch was still running after 60 s where it was to be refused");
            return (launch.ExitCode, Ui.AwaitPumped(error, "the launch's standard error to end"));
        }
        finally
        {
            if (DotnetProcesses.Runs(launch))
            {
                OwnProcess.Of(launch).Kill();
            }
        }
    }

    /// <summary>Passenger's executable started with these arguments in the state given, in the folder
    /// <paramref name="from"/> where given, its input kept and its errors read.</summary>
    private static Process Start(IReadOnlyList<string> arguments, string state, string? from = null)
    {
        ProcessStartInfo start = new(Passenger)
        {
            RedirectStandardInput = true,
            RedirectStandardError = true,
            WorkingDirectory = from ?? string.Empty,
        };
        foreach (string argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }
        start.Environment[StateStore.Variable] = state;
        return Process.Start(start)!;
    }
}
