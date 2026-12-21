using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.ToolWindows;
using Passenger.Core;

namespace Passenger.Tests;

/// <summary>An error inside the IDE is caught, written to the log and shown, never the end of it; a language server
/// that ends on its own (as it starts too), or stops answering, is started again with the open files, one that keeps
/// ending is left stopped until a person starts it again, and one still starting when its folder closes is ended, as is
/// one a window test that failed left loading.</summary>
public sealed class IdeErrorsTests : IClassFixture<RestoredFolders>, IDisposable
{
    /// <summary>What the C# language server's command line names it by.</summary>
    private const string RoslynServer = "Microsoft.CodeAnalysis.LanguageServer";

    private readonly RestoredFolders restored;
    private readonly string folder = TestFolders.Create("errors-");
    private readonly List<string> extraFolders = [];

    /// <summary>The language servers' logs from before the test, in the log folder the whole run shares.</summary>
    private readonly HashSet<string> earlierServers = [.. AllServerLogs()];

    public IdeErrorsTests(RestoredFolders restored) => this.restored = restored;

    public void Dispose()
    {
        IdeErrors.Clear();
        TestFolders.Delete(folder);
        foreach (string extra in extraFolders)
        {
            TestFolders.Delete(extra);
        }
    }

    /// <summary>The gate's checks of the IDE's errors but its rule over src, as one flow: a command or a change handler
    /// that throws leaving the window up and in step, errors counted, capped and logged, a window test failing on an
    /// error, and a language server started again or never started for a window gone.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_IDE_errors_hold_as_one_flow()
    {
        restored.Expect(1);
        File.WriteAllText(Path.Combine(folder, "One.cs"), "class One { }\n");
        File.WriteAllText(Path.Combine(folder, "Two.cs"), "class Two { }\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false, autosaves: false);
        try
        {
            Flow.Step("a command that throws leaves the window up with the error in the log and the status bar", () => A_command_that_throws_leaves_the_window_up_with_the_error_in_the_log_and_the_status_bar(window));
            ResetErrorWindow(window);
            Flow.Step("a handler of a files changes that throws leaves those after it in step with the text", () => A_handler_of_a_files_changes_that_throws_leaves_those_after_it_in_step_with_the_text(window));
            ResetErrorWindow(window);
            Flow.Step("the same error again and again is one row with its count and a log rotated under its size cap", () => The_same_error_again_and_again_is_one_row_with_its_count_and_a_log_rotated_under_its_size_cap(window));
            ResetErrorWindow(window);
            Flow.Step("past a hundred different errors the rest are only in the log and the count says there are more", () => Past_a_hundred_different_errors_the_rest_are_only_in_the_log_and_the_count_says_there_are_more(window));
            ResetErrorWindow(window);
            Flow.Step("a window test in which the ide caught an error fails naming it", A_window_test_in_which_the_ide_caught_an_error_fails_naming_it);
        }
        finally
        {
            IdeErrors.Clear();
            window.Close();
        }
        Flow.StepApart("a window closed before its folders projects are found starts no language server", () => new IdeErrorsTests(restored), t => t.A_window_closed_before_its_folders_projects_are_found_starts_no_language_server());
        Flow.StepApart("a language server that ends during its start is started again saying so", () => new IdeErrorsTests(restored), t => t.A_language_server_that_ends_during_its_start_is_started_again_saying_so());
    }

    /// <summary>An error in what Replace All, Abort Merge or the question of a file changed on disk set going is shown
    /// and logged as it happens, the merge and the disk's text kept, and IDE Internal Errors resized to read one, as one
    /// flow, each step the check one test made in an instance of its own.</summary>
    [AvaloniaFact]
    public void An_error_in_work_the_window_set_going_is_shown_and_logged_as_it_happens()
    {
        File.WriteAllText(Path.Combine(folder, "Alpha.cs"), "class Alpha { int count; }\n");
        MainWindow window = Ui.OpenFolder(folder, width: 1200, height: 900, languageServer: false);
        try
        {
            Flow.Step("an error in what replace all set going is shown and logged as it happens not once its task is collected", () => An_error_in_what_replace_all_set_going_is_shown_and_logged_as_it_happens_not_once_its_task_is_collected(window));
            ResetErrorWindow(window);
            Flow.Step("an error in what the Git menus Abort Merge set going is shown and logged as it happens and the merge stays", () => An_error_in_what_the_Git_menus_Abort_Merge_set_going_is_shown_and_logged_as_it_happens_and_the_merge_stays(window));
            ResetErrorWindow(window);
            Flow.Step("a change of an open files text asked off the windows thread is refused and its error names who asked", () => A_change_of_an_open_files_text_asked_off_the_windows_thread_is_refused_and_its_error_names_who_asked(window));
            ResetErrorWindow(window);
            Flow.Step("IDE Internal Errors is resized from its corner its details taking the height it gains", () => Ide_internal_errors_is_resized_from_its_corner_its_details_taking_the_height_it_gains(window));
            ResetErrorWindow(window);
            Flow.Step("an error in the question a file changed here and on disk asks is shown and logged as it happens and the disk keeps its text", () => An_error_in_the_question_a_file_changed_here_and_on_disk_asks_is_shown_and_logged_as_it_happens_and_the_disk_keeps_its_text(window));
        }
        finally
        {
            IdeErrors.Clear();
            if (window.IsVisible)
            {
                window.Close();
            }
        }
        Flow.StepApart("Report in IDE Internal Errors and Helps Report a Problem open GitHubs new issue page filled in with nothing private and a long stack cut", () => new IdeErrorsTests(restored), t => t.Report_in_IDE_Internal_Errors_and_Helps_Report_a_Problem_open_GitHubs_new_issue_page_filled_in_with_nothing_private_and_a_long_stack_cut());
    }

    /// <summary>Report in IDE Internal Errors opens GitHub's new issue page in the browser filled in with the chosen error,
    /// one caught now or the crash the last run ended on, and Help's Report a Problem with none: the repository's form, the
    /// error's type and method as the title, its exception and stack, and this Passenger's facts, with no secret (the log
    /// masking it too), open folder by either of macOS's names for it, home folder, user or computer name in it, a long
    /// stack cut at a line's end, naming the log; an agent's ide_action refused (#2645).</summary>
    private void Report_in_IDE_Internal_Errors_and_Helps_Report_a_Problem_open_GitHubs_new_issue_page_filled_in_with_nothing_private_and_a_long_stack_cut()
    {
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        string secret = $"hunter2-{Guid.NewGuid():N}";
        Exception ended = Ended($"A stand-in for what ended the last run, reading {Path.Combine(home, "notes.txt")}");
        Directory.CreateDirectory(IdeErrors.LogFolder);
        File.WriteAllText(Path.Combine(IdeErrors.LogFolder, CrashFile.Name), CrashText.Of(ended, DateTime.Now.AddMinutes(-1), 4242, Product.Version));
        MainWindow window = new() { Width = 1200, Height = 900, StartsLanguageServer = false, SaysLastCrash = true, Unseen = false };
        window.Show();
        window.Start(LaunchOptions.Empty with { Folder = folder });
        Ui.Settle();
        // On macOS the run's folder is under /private, which the system's own links name without it (/tmp, /var).
        string real = PathNames.Canonical(folder);
        string linked = real.StartsWith("/private/", StringComparison.Ordinal) ? real["/private".Length..] : real;
        string message = $"Could not read {Path.Combine(real, "Shop", "Shop.csproj")} or {Path.Combine(linked, "Shop.slnx")} beside {Path.Combine(home, "Private", "plan.txt")} "
            + $"as {Environment.UserName} on {Environment.MachineName} with password={secret}";
        // Thrown on purpose, deep enough that its stack outgrows the address; cleared as the step ends.
        Dispatcher.UIThread.Post(() => Deep(150, message));
        Ui.Settle();
        try
        {
            IdeError crash = Assert.Single(IdeErrors.Errors, e => e.EndedRun);
            ErrorsPopup popup = window.ShowErrors();
            Ui.Settle();
            string details = popup.GetVisualDescendants().OfType<TextBox>().Single(box => box.IsReadOnly).Text ?? string.Empty;
            IdeErrors.Flush();
            Assert.True(details.Contains("with password=", StringComparison.Ordinal) && !details.Contains(secret, StringComparison.Ordinal)
                && !Ui.Shared(IdeErrors.LogPath).Contains(secret, StringComparison.Ordinal),
                $"IDE Internal Errors and the log were to mask the secret an error says, as its report does; the details read:\n{details}");
            Button report = popup.GetVisualDescendants().OfType<Button>().Single(button => button.Name == ErrorsPopup.ReportName);
            Ui.Click(report);
            Ui.Settle();
            (string? title, string body, Uri address) = Reported(window);
            Assert.True(title == "IDE error: InvalidOperationException in IdeErrorsTests.Deep",
                $"Report of an error caught in IdeErrorsTests.Deep was to title the issue by its type and that method; its title is {title}");
            Assert.True(window.StatusEnglish == WindowWords.ReportOpened.English, $"Report said nothing of the page it opened; the status bar says {window.Status}");
            string sep = Path.DirectorySeparatorChar.ToString();
            Assert.True(body.Contains("**Now:** Passenger caught the error below and ran on.", StringComparison.Ordinal) && body.Contains("**The aim:**", StringComparison.Ordinal)
                && body.Contains("**Done when:**", StringComparison.Ordinal) && body.Contains($"- Version: {Product.Version}", StringComparison.Ordinal)
                && body.Contains($"Could not read {ReportPrivacy.FolderShown}{sep}Shop{sep}Shop.csproj or {ReportPrivacy.FolderShown}{sep}Shop.slnx beside ~{sep}Private{sep}plan.txt as {ReportPrivacy.UserShown} on {ReportPrivacy.ComputerShown} with password=", StringComparison.Ordinal),
                $"Report of an error was to fill in the repository's form, its exception masked and the facts of this Passenger; it filled in:\n{body}");
            Private(body, home, folder, secret);
            Assert.True(address.AbsoluteUri.Length <= ProblemReport.Longest && body.Contains("The rest is cut here to fit GitHub's address:", StringComparison.Ordinal)
                && body.Contains(Path.GetFileName(IdeErrors.LogPath), StringComparison.Ordinal) && body.Contains("at Passenger.Tests.IdeErrorsTests.Deep(", StringComparison.Ordinal),
                $"Report of an error whose stack outgrows the address was to cut it, saying so and naming the log, in {ProblemReport.Longest} characters; it is {address.AbsoluteUri.Length}:\n{body}");

            ListBox list = popup.GetVisualDescendants().OfType<ListBox>().Single();
            Ui.Click((Control)list.ContainerFromItem(crash)!);
            Ui.Click(report);
            Ui.Settle();
            (title, body, _) = Reported(window);
            Assert.True(title == "Crash: InvalidOperationException in IdeErrorsTests.EndRun"
                && body.Contains("**Now:** Passenger ended on the error below as it last ran.", StringComparison.Ordinal)
                && body.Contains($"System.InvalidOperationException: A stand-in for what ended the last run, reading ~{sep}notes.txt\n   at Passenger.Tests.IdeErrorsTests.EndRun(", StringComparison.Ordinal)
                && !body.Contains("ended on this error:", StringComparison.Ordinal) && !body.Contains("cut here", StringComparison.Ordinal),
                $"Report of the crash the last run ended on was to give its type and place as the title and its exception whole, with no line of the crash's file before it; it was titled {title} and filled in:\n{body}");
            Private(body, home, folder, secret);

            window.Actions.Run(AppActions.ReportProblem);
            Ui.Settle();
            (title, body, _) = Reported(window);
            Assert.True(title is null && body.Contains("**Now:** <!--", StringComparison.Ordinal) && !body.Contains("**The error:**", StringComparison.Ordinal)
                && body.Contains("- Theme: ", StringComparison.Ordinal) && body.Contains($"- Language: English ({UiLanguage.InForce.Tag})", StringComparison.Ordinal),
                $"Help's Report a Problem was to leave the title and the form's words to the person, with no error and the facts of this Passenger; it was titled {title ?? "nothing"} and filled in:\n{body}");
            Private(body, home, folder, secret);

            int browsed = window.Browsed.Count;
            Assert.True(window.Actions.RunForAgent(AppActions.ReportProblem)?.English == Refusals.ReportIsThePersons.English && window.Browsed.Count == browsed,
                $"An agent's Report a Problem was to be refused as the person's, opening nothing; {window.Browsed.Count - browsed} pages were opened");
        }
        finally
        {
            IdeErrors.Clear();
            window.Close();
        }

        static void Private(string body, string home, string folder, string secret)
        {
            string[] named = [.. ((string[])[Environment.UserName, Environment.MachineName, Path.GetFileName(folder)])
                .Where(name => System.Text.RegularExpressions.Regex.IsMatch(body, $@"(?<![\w]){System.Text.RegularExpressions.Regex.Escape(name)}(?![\w])", System.Text.RegularExpressions.RegexOptions.IgnoreCase))];
            Assert.True(named.Length == 0 && !body.Contains(secret, StringComparison.Ordinal) && !body.Contains(home, StringComparison.OrdinalIgnoreCase),
                $"A report was to say nothing private, the user's or computer's name, the open folder, a secret or the home folder; it says {string.Join(", ", named)}:\n{body}");
        }
    }

    /// <summary>The last page the window opened, as GitHub's new issue page reads its address: the title, null where none
    /// is given, and the body.</summary>
    private static (string? Title, string Body, Uri Address) Reported(MainWindow window)
    {
        Uri address = window.Browsed.LastOrDefault() ?? throw new Xunit.Sdk.XunitException("Report opened no page");
        Assert.True(address.GetLeftPart(UriPartial.Path) == ProblemReport.NewIssue.AbsoluteUri, $"Report opened {address.AbsoluteUri}, not GitHub's new issue page");
        Dictionary<string, string> asked = address.Query.TrimStart('?').Split('&').Select(part => part.Split('=', 2))
            .ToDictionary(part => part[0], part => Uri.UnescapeDataString(part[1]));
        return (asked.GetValueOrDefault("title"), asked.GetValueOrDefault("body") ?? string.Empty, address);
    }

    /// <summary>Throws from as deep a stack as asked.</summary>
    private static void Deep(int depth, string message)
    {
        if (depth == 0)
        {
            throw new InvalidOperationException(message);
        }
        Deep(depth - 1, message);
        GC.KeepAlive(message);
    }

    /// <summary>What stands in for an exception a run ended on, thrown by <see cref="EndRun"/> and caught, its stack short.</summary>
    private static Exception Ended(string message)
    {
        try
        {
            EndRun(message);
        }
        catch (InvalidOperationException thrown)
        {
            return thrown;
        }
        throw new Xunit.Sdk.XunitException("EndRun returned without throwing");
    }

    private static void EndRun(string message) => throw new InvalidOperationException(message);

    /// <summary>IDE Internal Errors is resized from its frame's lower right corner as a window is: wider, and its details
    /// taller, so a long stack trace reads whole, never past the window nor smaller than it opened (#2293).</summary>
    private static void Ide_internal_errors_is_resized_from_its_corner_its_details_taking_the_height_it_gains(MainWindow window)
    {
        // Thrown on purpose, for the popup to list; cleared as the step ends.
        Dispatcher.UIThread.Post(() => throw new InvalidOperationException("A posted job went wrong"));
        Ui.Settle();
        try
        {
            ErrorsPopup popup = window.ShowErrors();
            Ui.Settle();
            ResizeGrip grip = popup.GetVisualDescendants().OfType<ResizeGrip>().Single();
            TextBox details = popup.GetVisualDescendants().OfType<TextBox>().Single(box => box.IsReadOnly);
            (double width, double height) = (popup.Bounds.Width, details.Bounds.Height);
            Avalonia.Point corner = Ui.Centre(grip, window);
            Ui.Drag(window, corner, corner + new Avalonia.Point(80, 120));
            Ui.Settle();
            Assert.True(popup.Bounds.Width >= width + 150 && details.Bounds.Height >= height + 110,
                $"A drag from its corner left IDE Internal Errors {popup.Bounds.Width:0} wide, its details {details.Bounds.Height:0} high, where it opened {width:0} by {height:0}");
            Avalonia.Point lower = Ui.Centre(grip, window);
            Ui.Drag(window, lower, lower + new Avalonia.Point(0, 2000));
            Ui.Settle();
            Button close = popup.GetVisualDescendants().OfType<Button>().Single(button => button.Content as string == "Close");
            double foot = close.TranslatePoint(new Avalonia.Point(0, close.Bounds.Height), popup)?.Y ?? double.NaN;
            Assert.True(foot <= popup.Bounds.Height,
                $"A drag from its corner far below the window left IDE Internal Errors' Close ending at {foot:0}, past the foot of the popup the window holds, {popup.Bounds.Height:0}");
            Avalonia.Point moved = Ui.Centre(grip, window);
            Ui.Drag(window, moved, moved - new Avalonia.Point(400, 400));
            Ui.Settle();
            Assert.True(popup.Bounds.Width == width && details.Bounds.Height == height,
                $"A drag back past where it opened left IDE Internal Errors {popup.Bounds.Width:0} wide, its details {details.Bounds.Height:0} high, smaller than its {width:0} by {height:0}");
        }
        finally
        {
            IdeErrors.Clear();
        }
    }

    /// <summary>A language server that ends, stops answering, works past its check, or grows past its memory cap is
    /// handled and restarted cleanly.</summary>
    [AvaloniaFact]
    public void A_language_server_that_ends_or_stops_answering_is_started_again()
    {
        restored.Expect(1);
        string shared = TakeProgram();
        Passenger.App.CSharp.WarmServer warm = new();
        try
        {
            Flow.Step("a language server that ends is started again each time with the open file and a log of its own beside the ides", () => A_language_server_that_ends_is_started_again_each_time_with_the_open_file_and_a_log_of_its_own_beside_the_ides(shared, warm));
            Flow.Step("a language server that stops answering is reported not responding and started again", () => A_language_server_that_stops_answering_is_reported_not_responding_and_started_again(shared, warm));
            Flow.Step("a language server at work past its check is waited for saying so and never started again", () => A_language_server_at_work_past_its_check_is_waited_for_saying_so_and_never_started_again(shared, warm));
            Flow.Step("a language server grown past what a helper may hold is ended and started again saying so once", () => A_language_server_grown_past_what_a_helper_may_hold_is_ended_and_started_again_saying_so_once(shared, warm));
        }
        finally
        {
            DropWarm(warm);
        }
    }

    /// <summary>Requests cancelled as a server ends, servers ending just as they start, and call hierarchy during a
    /// server restart recover cleanly.</summary>
    [AvaloniaFact]
    public void A_language_server_restart_keeps_requests_and_call_hierarchy_clean()
    {
        restored.Expect(1);
        string shared = TakeProgram();
        Passenger.App.CSharp.WarmServer warm = new();
        try
        {
            Flow.Step("a request cancelled as its language server ends leaves no error once collected", () => A_request_cancelled_as_its_language_server_ends_leaves_no_error_once_collected(shared, warm));
            Flow.Step("a language server that ends just as it starts is started again", () => A_language_server_that_ends_just_as_it_starts_is_started_again(shared, warm));
            Flow.Step("call hierarchy asked while the language server starts again says why and the window shown before still opens a row after it", () => Call_hierarchy_asked_while_the_language_server_starts_again_says_why_and_the_window_shown_before_still_opens_a_row_after_it(shared, warm));
        }
        finally
        {
            DropWarm(warm);
        }
    }

    /// <summary>Switching folders or closing a window while C# starts, and servers failing on every start, leave no
    /// orphaned servers behind.</summary>
    [AvaloniaFact]
    public void Opening_or_closing_folders_and_repeated_start_failures_leave_servers_consistent()
    {
        restored.Expect(4);
        Flow.StepApart("opening another folder while csharp starts leaves only the new folders language server running", () => new IdeErrorsTests(restored), t => t.Opening_another_folder_while_csharp_starts_leaves_only_the_new_folders_language_server_running());
        Flow.StepApart("a window closed as its lone projects language server begins leaves none running", () => new IdeErrorsTests(restored), t => t.A_window_closed_as_its_lone_projects_language_server_begins_leaves_none_running());
        Flow.StepApart("a language server that ends during every start is left stopped saying so and its words start it again", () => new IdeErrorsTests(restored), t => t.A_language_server_that_ends_during_every_start_is_left_stopped_saying_so_and_its_words_start_it_again());
    }

    /// <summary>A window test that throws or closes its own window leaves no language server, held parse or pending
    /// background work for the next test.</summary>
    [AvaloniaFact]
    public void A_window_leaves_no_language_server_or_parse_behind_after_close_or_failure()
    {
        restored.Expect(2);
        Flow.StepApart("a window test that throws right after opening a project leaves no language server and no work for the next", () => new IdeErrorsTests(restored), t => t.A_window_test_that_throws_right_after_opening_a_project_leaves_no_language_server_and_no_work_for_the_next());
        Flow.StepApart("a window closed while a C sharp files parse after a key is held leaves the next window quiet", () => new IdeErrorsTests(restored), t => t.A_window_closed_while_a_C_sharp_files_parse_after_a_key_is_held_leaves_the_next_window_quiet());
        Flow.StepApart("a window test that closes its own window is over once what the window started has ended", () => new IdeErrorsTests(restored), t => t.A_window_test_that_closes_its_own_window_is_over_once_what_the_window_started_has_ended());
    }

    /// <summary>A rename that cannot write a file says so, and one whose write never lands takes the open file's change
    /// back, as one flow, each step in an instance of its own.</summary>
    [AvaloniaFact]
    public void A_rename_that_cannot_write_a_file_says_so_and_leaves_nothing_half_done()
    {
        restored.Expect(1);
        string helper = PrepareHelperProject(out string project);
        Passenger.App.CSharp.WarmServer warm = new();
        try
        {
            Flow.Step("a rename that cannot write a file it changes says so in the status bar", () => A_rename_that_cannot_write_a_file_it_changes_says_so_in_the_status_bar(project, helper, warm));
            Flow.Step("a rename whose write to a file never lands takes back the open files change and leaves nothing to Undo", () => A_rename_whose_write_to_a_file_never_lands_takes_back_the_open_files_change_and_leaves_nothing_to_Undo(project, helper, warm));
        }
        finally
        {
            DropWarm(warm);
        }
    }

    /// <summary>On Windows a rename into a file another program holds, or its Undo, says it waits and lands once the
    /// file is let go, as one flow of Windows's steps, each in an instance of its own.</summary>
    [AvaloniaFact]
    public void On_Windows_a_rename_or_its_Undo_into_a_held_file_waits_and_lands_once_it_is_let_go()
    {
        if (OperatingSystem.IsWindows())
        {
            restored.Expect(2);
        }
        Flow.Step("a rename into a file another program holds says it waits and renamed once the file is let go", A_rename_into_a_file_another_program_holds_says_it_waits_and_renamed_once_the_file_is_let_go);
        Flow.StepApart("Undo of a rename whose file another program holds says it waits and undone once the file is let go", () => new IdeErrorsTests(restored), t => t.Undo_of_a_rename_whose_file_another_program_holds_says_it_waits_and_undone_once_the_file_is_let_go());
    }

    private static void A_command_that_throws_leaves_the_window_up_with_the_error_in_the_log_and_the_status_bar(MainWindow window)
    {
        window.OpenFile("One.cs");
        window.OpenFile("Two.cs");
        Ui.Settle();
        IdeErrors.Clear();
        bool thrown = false;
        EventHandler onActiveChanged = (_, _) =>
        {
            if (!thrown)
            {
                thrown = true;
                throw new InvalidOperationException("Next Tab went wrong");
            }
        };
        window.EditorArea.ActiveChanged += onActiveChanged;
        try
        {
            Ui.Run(window, AppActions.NextTab);
            // And one thrown from work posted to the UI thread, as a click's handler runs.
            Dispatcher.UIThread.Post(() => throw new FormatException("A posted job went wrong"));
            Ui.Settle();

            Assert.True(window.IsVisible);
            string log = Ui.IdeLog();
            Assert.Contains("Next Tab went wrong", log);
            Assert.Contains("A posted job went wrong", log);
            Assert.Contains(IdeErrors.Errors, e => e.Kind == "InvalidOperationException" && e.Message == "Next Tab went wrong");
            // Once only, though the posted job's task, faulted with it and never awaited, reaches the finalizer.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            Ui.Settle();
            IdeError posted = Assert.Single(IdeErrors.Errors, e => e.Kind == "FormatException" && e.Message == "A posted job went wrong");
            Assert.True(posted.Count == 1, $"One exception reported twice (the dispatcher's, then its task's) was counted {posted.Count} times");
            Assert.Equal("IDE error: A posted job went wrong", window.Status);

            Assert.Equal("One.cs", window.EditorArea.Active!.Name);
            Ui.Run(window, AppActions.NextTab);
            Assert.Equal("Two.cs", window.EditorArea.Active!.Name);
            window.ShowErrors();
            Ui.Settle();
            Assert.IsType<ErrorsPopup>(window.Popup);
            // Thrown on purpose: the check that fails a test over a caught error is not to see these.
            IdeErrors.Clear();
        }
        finally
        {
            window.EditorArea.ActiveChanged -= onActiveChanged;
        }
    }

    /// <summary>A handler of a file's changes that throws is an error the IDE shows, and every handler after it still hears
    /// of the change: the file's parse keeps up with the keys, the first of which the handler threw on.</summary>
    private void A_handler_of_a_files_changes_that_throws_leaves_those_after_it_in_step_with_the_text(MainWindow window)
    {
        string changed = NewStepFolder();
        File.WriteAllText(Path.Combine(changed, "One.cs"), "class One { }\n");
        Ui.SwitchFolder(window, changed);
        window.OpenFile("One.cs");
        Ui.Settle();
        IdeErrors.Clear();
        Passenger.App.Workspace.OpenDocument document = window.EditorArea.Active!;
        Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
        bool thrown = false;
        // Heard ahead of every handler of Changed: the editor's, the parse's and the file's own.
        document.Text.ChangedFirst += (_, _) =>
        {
            if (!thrown)
            {
                thrown = true;
                throw new InvalidOperationException("A change's handler went wrong");
            }
        };
        editor.Selections = Passenger.Text.SelectionSet.Single("class One { ".Length);
        editor.Focus();

        window.KeyTextInput("x");
        window.KeyTextInput("y");
        Ui.Settle();

        Assert.Equal("class One { xy}\n", document.Text.Snapshot.ToString());
        Assert.True(document.Syntax!.Current.Text.ToString() == document.Text.Snapshot.ToString(),
            $"The file's parse read \"{document.Syntax.Current.Text}\" after the keys, having missed the change a handler before it threw on");
        Assert.Contains(IdeErrors.Errors, e => e.Kind == "InvalidOperationException" && e.Message == "A change's handler went wrong");
        // Thrown on purpose: the check that fails a test over a caught error is not to see it.
        IdeErrors.Clear();
        document.Reload(overUnsaved: true);
    }

    private void An_error_in_what_replace_all_set_going_is_shown_and_logged_as_it_happens_not_once_its_task_is_collected(MainWindow window)
    {
        Passenger.App.Navigation.FindInFilesPopup popup = window.ShowFindInFiles(replace: true)!;
        popup.Text = "count";
        Task searching = popup.SearchAsync();
        Ui.WaitFor(() => searching.IsCompleted, "the search for count");
        IdeErrors.Clear();
        // The question fails after Replace All's handler has returned, as work it awaits would.
        window.Confirm = async (_, _, _) =>
        {
            await Task.Yield();
            throw new InvalidOperationException("The question went wrong");
        };
        popup.Replacement = "total";
        popup.RequestReplace();
        Ui.Settle();

        Assert.True(IdeErrors.Errors.Any(e => e.Kind == "InvalidOperationException" && e.Message == "The question went wrong"),
            $"Replace All's error went unreported until its task would be collected; the IDE's errors: {string.Join("; ", IdeErrors.Errors.Select(e => e.Message))}");
        Assert.Equal("IDE error: The question went wrong", window.Status);
        Assert.Contains("The question went wrong", Ui.IdeLog(), StringComparison.Ordinal);
        Assert.Equal("class Alpha { int count; }\n", File.ReadAllText(Path.Combine(folder, "Alpha.cs")));
        // Thrown on purpose: the check that fails a test over a caught error is not to see it.
        IdeErrors.Clear();
    }

    /// <summary>A change of an open file's text, in its editor or in a tab behind, or of a console's, asked off the window's
    /// thread changes nothing, and the error shown names what asked, not only the editor it would have drawn wrongly
    /// (#3150).</summary>
    private void A_change_of_an_open_files_text_asked_off_the_windows_thread_is_refused_and_its_error_names_who_asked(MainWindow window)
    {
        string stepFolder = NewStepFolder();
        File.WriteAllText(Path.Combine(stepFolder, "Behind.cs"), "class One { }\n");
        File.WriteAllText(Path.Combine(stepFolder, "Shown.cs"), "class One { }\n");
        Ui.SwitchFolder(window, stepFolder);
        window.OpenFile("Behind.cs");
        window.OpenFile("Shown.cs");
        Ui.Settle();
        foreach (Passenger.App.Workspace.OpenDocument document in window.EditorArea.Documents)
        {
            IdeErrors.Clear();
            IdeErrors.Observe(Waiting.Apart(() => AskedOffTheThread(document.Text)));
            Ui.WaitFor(() => IdeErrors.Errors.Count > 0, $"the change of {document.Name} asked on another thread to be refused");
            IdeError refused = Assert.Single(IdeErrors.Errors);
            Assert.True(refused.Kind == nameof(Passenger.Text.OffThreadChangeException) && refused.Details.Contains($"{nameof(IdeErrorsTests)}.{nameof(AskedOffTheThread)}", StringComparison.Ordinal),
                $"The error of a change of {document.Name} asked on another thread does not name what asked, so a report of it cannot be followed:\n{refused.Details}");
            Assert.Equal("class One { }\n", document.Text.Snapshot.ToString());
        }
        Exception? console = Ui.Await(Waiting.Apart(() => Record.Exception(() => window.BottomPanel.Run.Document.Append("from another thread\n"))), "a console's text asked to change on another thread");
        Assert.IsType<Passenger.Text.OffThreadChangeException>(console);
        // Refused on purpose: the check that fails a test over a caught error is not to see it.
        IdeErrors.Clear();
    }

    /// <summary>A line put at a text's start, as a caller off the window's thread would.</summary>
    private static void AskedOffTheThread(Passenger.Text.TextDocument text) =>
        text.Edit([new Passenger.Text.TextEdit(0, 0, "// off the thread\n")], Passenger.Text.SelectionSet.Single(0), Passenger.Text.SelectionSet.Single(0));

    private void An_error_in_what_the_Git_menus_Abort_Merge_set_going_is_shown_and_logged_as_it_happens_and_the_merge_stays(MainWindow window)
    {
        string repo = NewStepFolder();
        string shop = Path.Combine(repo, "Shop.cs");
        File.WriteAllText(shop, "class Shop { int count; }\n");
        TestGit.Init(repo);
        TestGit.Run(repo, "switch", "-q", "-c", "feature");
        File.WriteAllText(shop, "class Shop { short count; }\n");
        TestGit.Run(repo, "commit", "-q", "-am", "Short");
        TestGit.Run(repo, "switch", "-q", "main");
        File.WriteAllText(shop, "class Shop { long count; }\n");
        TestGit.Run(repo, "commit", "-q", "-am", "Long");
        Passenger.Core.ChildResult merging = Ui.Await(Waiting.Apart(() => Passenger.Core.ChildProcesses.RunAsync(
            Passenger.Core.ChildProcesses.Command("git", ["merge", "feature"], repo), limit: TimeSpan.FromMinutes(1).Scaled())), "git merge feature");
        Assert.False(merging.Succeeded, $"git merge was to stop for its conflict: {merging.Output}");
        Ui.SwitchFolder(window, repo);
        Ui.Landed(() => window.CommitView.Rows.OfType<CommitGroup>().Any(g => g.Name == "Merge Conflicts"), "the merge's conflict");
        IdeErrors.Clear();
        // The question fails after the action has returned, as work it awaits would.
        window.Confirm = async (_, _, _) =>
        {
            await Task.Yield();
            throw new InvalidOperationException("Abort Merge's question went wrong");
        };

        Assert.True(window.Perform(AppActions.AbortMerge), window.Status);
        Ui.Settle();

        Assert.True(IdeErrors.Errors.Any(e => e.Kind == "InvalidOperationException" && e.Message == "Abort Merge's question went wrong"),
            $"Abort Merge's error went unreported until its task would be collected; the IDE's errors: {string.Join("; ", IdeErrors.Errors.Select(e => e.Message))}");
        Assert.Equal("IDE error: Abort Merge's question went wrong", window.Status);
        Assert.Contains("Abort Merge's question went wrong", Ui.IdeLog(), StringComparison.Ordinal);
        Assert.True(File.Exists(Path.Combine(repo, ".git", "MERGE_HEAD")), "The merge was aborted though its question failed");
        // Thrown on purpose: the check that fails a test over a caught error is not to see it.
        IdeErrors.Clear();
    }

    private void An_error_in_the_question_a_file_changed_here_and_on_disk_asks_is_shown_and_logged_as_it_happens_and_the_disk_keeps_its_text(MainWindow window)
    {
        string conflictFolder = NewStepFolder();
        string path = Path.Combine(conflictFolder, "One.cs");
        File.WriteAllText(path, "class One { }\n");
        Ui.SwitchFolder(window, conflictFolder);
        window.OpenFile("One.cs");
        Ui.Settle();
        IdeErrors.Clear();
        bool asked = false;
        // The question fails after the watcher's method has returned, as the dialog it awaits would.
        window.AskConflict = async _ =>
        {
            asked = true;
            await Task.Yield();
            throw new InvalidOperationException("The conflict's question went wrong");
        };
        window.EditorArea.CodeEditor.Selections = Passenger.Text.SelectionSet.Single(0);
        window.KeyTextInput("public ");
        Ui.Settle();

        File.WriteAllText(path, "class One { int disk; }\n");
        Ui.WaitFor(() => asked, "the File Cache Conflict question");
        Ui.Settle();

        Assert.True(IdeErrors.Errors.Any(e => e.Kind == "InvalidOperationException" && e.Message == "The conflict's question went wrong"),
            $"The conflict question's error went unreported until its task would be collected; the IDE's errors: {string.Join("; ", IdeErrors.Errors.Select(e => e.Message))}");
        Assert.Equal("IDE error: The conflict's question went wrong", window.Status);
        Assert.Contains("The conflict's question went wrong", Ui.IdeLog(), StringComparison.Ordinal);
        Assert.Equal("class One { int disk; }\n", File.ReadAllText(path));
        // Thrown on purpose: the check that fails a test over a caught error is not to see it.
        IdeErrors.Clear();
        // The edits the question never settled would keep the window open over them, into the next test.
        window.EditorArea.Active!.Reload(overUnsaved: true);
        window.Close();
        Assert.DoesNotContain(window, PassengerApp.Windows);
    }

    private static void The_same_error_again_and_again_is_one_row_with_its_count_and_a_log_rotated_under_its_size_cap(MainWindow window)
    {
        long limit = IdeErrors.LogLimit;
        IdeErrors.LogLimit = 16 * 1024;
        try
        {
            IdeErrors.Clear();

            // As a timer whose every tick throws would, three thousand times over.
            for (int i = 0; i < 3000; i++)
            {
                Dispatcher.UIThread.Post(Tick);
            }
            Ui.Settle();

            Assert.True(IdeErrors.Errors.Count == 1, $"One error thrown again and again was listed {IdeErrors.Errors.Count} times");
            Assert.Equal(3000, IdeErrors.Errors[0].Count);
            Assert.Equal("1", window.FindControl<TextBlock>("ErrorsCount")!.Text);
            ErrorsPopup popup = window.ShowErrors();
            Ui.Settle();
            ListBoxItem row = Assert.Single(popup.GetVisualDescendants().OfType<ListBoxItem>());
            string?[] shown = [.. row.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text)];
            Assert.Contains(shown, t => t?.EndsWith("  InvalidOperationException: The timer went wrong", StringComparison.Ordinal) == true);
            Assert.Contains($"{Numbers.Said(3000)} times", shown);
            Assert.Contains(popup.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.StartsWith($"Occurred {Numbers.Said(3000)} times, from ", StringComparison.Ordinal) == true);

            // The log's own thread writes the last repeat unasked, a line of its own: the details are the first time's.
            Ui.WaitFor(() => Ui.Shared(IdeErrors.LogPath).Contains($"Error, occurred {Numbers.Said(3000)} times: InvalidOperationException: The timer went wrong", StringComparison.Ordinal),
                "the log's thread to write the last repeat");
            IdeErrors.Flush();
            string[] logs = Directory.GetFiles(IdeErrors.LogFolder, "passenger*.log");
            Assert.All(logs, log => Assert.True(new FileInfo(log).Length <= IdeErrors.LogLimit,
                $"{Path.GetFileName(log)} grew to {new FileInfo(log).Length} bytes, past the log's limit of {IdeErrors.LogLimit}"));
            // Twelve kept beside the current one, the oldest gone.
            Assert.Equal(
                Enumerable.Range(1, IdeErrors.Rotations).Select(n => $"passenger.{n}.log").Append("passenger.log").Order(StringComparer.Ordinal),
                logs.Select(log => Path.GetFileName(log)).Order(StringComparer.Ordinal));
            int traces = logs.Sum(log => Ui.Shared(log).Split($"{nameof(IdeErrorsTests)}.{nameof(Tick)}()").Length - 1);
            Assert.True(traces <= 1, $"The stack trace is in the log {traces} times: a repeat wrote it again rather than a line");
            IdeErrors.Clear();
        }
        finally
        {
            IdeErrors.LogLimit = limit;
        }
    }

    private static void Past_a_hundred_different_errors_the_rest_are_only_in_the_log_and_the_count_says_there_are_more(MainWindow window)
    {
        IdeErrors.Clear();

        for (int i = 0; i < IdeErrors.Limit + 20; i++)
        {
            string message = $"Error number {i}";
            Dispatcher.UIThread.Post(() => throw new InvalidOperationException(message));
        }
        Ui.Settle();

        Assert.True(IdeErrors.Errors.Count == IdeErrors.Limit, $"{IdeErrors.Errors.Count} errors were listed, not the limit of {IdeErrors.Limit}");
        Assert.Equal("Error number 0", IdeErrors.Errors[0].Message);
        Assert.Equal(20, IdeErrors.Unlisted);
        Assert.Equal($"{IdeErrors.Limit}+", window.FindControl<TextBlock>("ErrorsCount")!.Text);
        Assert.Contains($"Error number {IdeErrors.Limit + 19}", Ui.IdeLog(), StringComparison.Ordinal);
        ErrorsPopup popup = window.ShowErrors();
        Ui.Settle();
        Assert.Contains(popup.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("as are 20 more", StringComparison.Ordinal) == true);
        IdeErrors.Clear();
    }

    private static void A_window_test_in_which_the_ide_caught_an_error_fails_naming_it()
    {
        Dispatcher.UIThread.Post(() => throw new ArgumentException("A posted job went wrong in a test"));
        Dispatcher.UIThread.Post(AskedForWhatFailed);
        // A request a language server let go of, nobody waiting on it, is the log's alone.
        IdeErrors.Report(new Passenger.Lsp.LanguageServerFailed(Words.Verbatim("the server let go of it"), Passenger.Lsp.LspMethods.Hover) { LetGo = true });
        // A timed wait's fault is never thrown, so it carries no stack: where its task was observed stands in for one.
        IdeErrors.Observe(new TaskCompletionSource().Task.WaitAsync(TimeSpan.Zero, TestContext.Current.CancellationToken));
        Ui.Settle();
        FailOnIdeErrorsAttribute check = new();
        // The window test this runs in, as the check is handed after each.
        System.Reflection.MethodInfo self = Assert.IsAssignableFrom<Xunit.v3.IXunitTestMethod>(TestContext.Current.TestMethod).Method;
        InvalidOperationException failed = Assert.Throws<InvalidOperationException>(() => check.After(self, null!));
        Assert.Contains("ArgumentException: A posted job went wrong in a test", failed.Message, StringComparison.Ordinal);
        Assert.Contains($"TimeoutException: The operation has timed out.\n   at {nameof(A_window_test_in_which_the_ide_caught_an_error_fails_naming_it)} in ", failed.Message, StringComparison.Ordinal);
        Assert.Contains($"{nameof(IdeErrorsTests)}.cs:line ", failed.Message, StringComparison.Ordinal);
        Assert.True(failed.Message.Contains(nameof(Failing), StringComparison.Ordinal) && failed.Message.Contains(nameof(AskedForWhatFailed), StringComparison.Ordinal),
            $"An error whose cause was thrown elsewhere does not name both what failed and what asked for it: {failed.Message}");
        Assert.DoesNotContain(nameof(Passenger.Lsp.LanguageServerFailed), failed.Message, StringComparison.Ordinal);
        Assert.Contains(Passenger.Lsp.LspMethods.Hover, Ui.IdeLog(), StringComparison.Ordinal);
        Assert.Empty(IdeErrors.Errors);

        static void AskedForWhatFailed()
        {
            try
            {
                Failing();
            }
            catch (IOException inner)
            {
                throw new InvalidOperationException("What was asked for failed", inner);
            }
        }

        static void Failing() => throw new IOException("It could not be done");
    }

    private void A_language_server_that_ends_is_started_again_each_time_with_the_open_file_and_a_log_of_its_own_beside_the_ides(string project, Passenger.App.CSharp.WarmServer warm)
    {
        MainWindow window = OpenProgramAt(project, warm);
        List<int> ended = [];
        foreach (string time in (string[])["once", "a second time"])
        {
            int server = window.CSharpService!.Session!.Server.ProcessId;
            OwnProcess.Of(server).Kill(alone: true);
            Ui.WaitFor(() => window.CSharpService.Session is { IsLoaded: true } session && session.Server.ProcessId != server,
                $"the language server to be started again after it ended {time} ({window.CSharpService.State})");
            Assert.Contains($"process {server}) ended", Ui.IdeLog());
            ended.Add(server);
        }

        foreach (int server in ended)
        {
            string[] logs = [.. ServerLogs().Where(log => ServerOf(log) == server)];
            Assert.True(logs.Length == 1, $"The server that ended (process {server}) left {logs.Length} logs of its own beside the IDE's, in {IdeErrors.LogFolder}");
            Ui.WaitFor(() => LetGo(logs[0]), $"the ended server's log {Path.GetFileName(logs[0])} to be closed, which until then can be neither moved nor deleted");
        }
        TypeAnErrorAndSeeItReported(window);
        CloseWarm(window);
    }

    private void Opening_another_folder_while_csharp_starts_leaves_only_the_new_folders_language_server_running()
    {
        string firstFolder = TakeProgram();
        string other = TakeProgram();
        MainWindow window = new() { Width = 1200, Height = 800 };
        window.Show();
        window.OpenFolder(firstFolder);
        // Its server has begun once its log has, named for its process; the window's loop runs, never waiting for the load.
        Ui.PumpUntil(() => ServerLogs().Length > 0, $"a language server to begin for the first folder ({window.CSharpService?.State})", TimeSpan.FromMinutes(1));
        int first = ServerOf(Assert.Single(ServerLogs()));
        Assert.True(window.CSharpService?.Session is null, "The first folder's language server answered before the second folder opened, so it was not still starting");

        window.OpenFolder(other);
        Ui.Settle();

        Assert.True(window.CSharpService?.IsReady, window.CSharpService?.State.English);
        int second = window.CSharpService!.Session!.Server.ProcessId;
        Assert.True(Processes.Gone(first), $"The first folder's language server (process {first}) still runs, loading a folder no longer open");
        int[] running = [.. ServerLogs().Select(ServerOf).Where(Processes.IsRunning)];
        Assert.True(running.SequenceEqual([second]), $"Language servers running: {string.Join(", ", running.Select(Processes.Describe))}; only the second folder's, {second}, should be");
        window.Close();
    }

    /// <summary>A folder without a solution or a project at its top has its projects found by a walk off the window's thread,
    /// and its language server starts once that walk lands: a window closed before then starts none, which nothing would end.</summary>
    private void A_window_closed_before_its_folders_projects_are_found_starts_no_language_server()
    {
        // Below the top, so the walk alone finds it.
        WriteProgramFiles(Directory.CreateDirectory(Path.Combine(folder, "App")).FullName);
        MainWindow window = new() { Width = 1200, Height = 800 };
        window.Show();
        window.OpenFolder(folder);
        Assert.True(window.CSharpService is null, "The folder's project was known before the walk for it landed, so there was no walk to close the window before");
        window.Close();
        Ui.Settle();
        string[] started = ServerLogs();
        Assert.True(started.Length == 0,
            $"A language server started for the window after it had closed, which nothing ends before the IDE's own end: {string.Join(", ", started.Select(log => Processes.Describe(ServerOf(log))))}");
    }

    /// <summary>A folder holding one project at its top opens as that project, its language server begun with no walk to
    /// wait for: a window closed as it begins ends it, leaving none running for a window that's gone.</summary>
    private void A_window_closed_as_its_lone_projects_language_server_begins_leaves_none_running()
    {
        string project = TakeProgram();
        MainWindow window = new() { Width = 1200, Height = 800 };
        window.Show();
        window.OpenFolder(project);
        Assert.True(window.CSharpService is not null, "The folder's lone project was not known before the walk for it landed, so no language server had begun as the window closed");
        window.Close();
        Ui.Settle();
        int[] running = [.. ServerLogs().Select(ServerOf).Where(server => !Processes.Gone(server))];
        Assert.True(running.Length == 0,
            $"A language server begun for the window still runs after it closed, which nothing ends before the IDE's own end: {string.Join(", ", running.Select(Processes.Describe))}");
    }

    private void A_window_test_that_throws_right_after_opening_a_project_leaves_no_language_server_and_no_work_for_the_next()
    {
        string project = TakeProgram();
        int server = 0;
        void FailingTest()
        {
            MainWindow window = new() { Width = 1200, Height = 800 };
            window.Show();
            window.OpenFolder(project);
            window.OpenFile("Program.cs");
            Ui.PumpUntil(() => window.CSharpService?.Session is not null, $"the language server to start on the project ({window.CSharpService?.State})");
            server = window.CSharpService!.Session!.Server.ProcessId;
            throw new InvalidOperationException("The test failed with its project still loading, before its own close");
        }
        Assert.Throws<InvalidOperationException>(FailingTest);
        Assert.True(Processes.IsRunning(server), "The language server had ended before the test failed, so there was none for the failure to leave");

        // What runs after every window test, however it ended.
        new TestsLeaveNothingBehindAttribute().After(
            typeof(IdeErrorsTests).GetMethod(nameof(A_window_leaves_no_language_server_or_parse_behind_after_close_or_failure))!,
            (Xunit.v3.IXunitTest)TestContext.Current.Test!);

        Assert.True(Processes.Gone(server), $"The language server (process {server}) still runs after the window test that opened it failed, loading a folder for nobody into the next test");
        Assert.True(Core.BackgroundWork.Pending == 0, $"{Core.BackgroundWork.Pending} pieces of the failed test's work were still held for the next test to wait out");
    }

    /// <summary>A window closed while its C# file's parse after a key has yet to land lets go of that parse with the file, as
    /// nothing draws it again, so a window opened after it is quiet at once rather than waiting for good on its colours.</summary>
    private void A_window_closed_while_a_C_sharp_files_parse_after_a_key_is_held_leaves_the_next_window_quiet()
    {
        File.WriteAllText(Path.Combine(folder, "Program.cs"), "class Program\n{\n}\n");
        TaskCompletionSource parse = new(TaskCreationOptions.RunContinuationsAsynchronously);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.OpenFile("Program.cs");
            Ui.Settle();
            Languages.CSharp.CSharpHighlighter syntax = window.EditorArea.Active!.Syntax!;
            int parses = syntax.Worked.Parses;
            window.EditorArea.CodeEditor.Focus();
            Languages.CSharp.CSharpHighlighter.HeldParses = parse.Task;
            window.KeyTextInput("x");
            Languages.CSharp.CSharpHighlighter.HeldParses = null;
            window.Close();

            MainWindow next = new() { Width = 1200, Height = 800, StartsLanguageServer = false };
            next.Show();
            Assert.True(Ui.Quiet(TimeSpan.FromSeconds(90)),
                $"The parse under way as the window closed still held the IDE's quiet, so every window after it waits for good on colours nothing draws:\n{Ui.Busy()}");
            Assert.True(syntax.Worked.Parses == parses, "The key's parse ran though it was held, so the window closed with no parse under way to let go of");
            next.Close();
        }
        finally
        {
            Languages.CSharp.CSharpHighlighter.HeldParses = null;
            parse.TrySetResult();
        }
    }

    /// <summary>A window test that closes its own window, as most do, is over only once what that window started has ended,
    /// as one it left open is: here a language server that answers nothing, which the window's end kills at its limit. On
    /// Windows a program still ending holds the DLLs it loaded, which the next test's reset of a shared project deletes.</summary>
    private void A_window_test_that_closes_its_own_window_is_over_once_what_the_window_started_has_ended()
    {
        MainWindow window = OpenProgram();
        int server = window.CSharpService!.Session!.Server.ProcessId;
        OwnProcess stopped = OwnProcess.Of(server);
        stopped.Suspend("The language server");
        try
        {
            window.Close();

            // What runs after every window test, however it ended.
            new TestsLeaveNothingBehindAttribute().After(
                typeof(IdeErrorsTests).GetMethod(nameof(A_window_leaves_no_language_server_or_parse_behind_after_close_or_failure))!,
                (Xunit.v3.IXunitTest)TestContext.Current.Test!);

            Assert.True(window.Ended is { IsCompleted: true },
                $"The window test was over with what its closed window started still ending, its language server among it ({Processes.Describe(server)})");
            Assert.True(Processes.Gone(server), $"The language server that answered nothing (process {server}) still runs after its window's end");
        }
        finally
        {
            // Stopped, it never ends by itself, whatever failed above.
            stopped.Kill();
        }
    }

    private static void A_language_server_that_stops_answering_is_reported_not_responding_and_started_again(string project, Passenger.App.CSharp.WarmServer warm)
    {
        MainWindow window = OpenProgramAt(project, warm);
        Passenger.Lsp.LanguageServer server = window.CSharpService!.Session!.Server;
        int first = server.ProcessId;
        // Its 5 s and 10 s, shortened for this server alone: on any other a slow answer would end it.
        (server.SlowRequest, server.ResponseLimit) = (TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));

        OwnProcess stopped = OwnProcess.Of(first);
        stopped.Suspend("The language server");
        bool replaced = false;
        try
        {
            // Find Usages waits on a server that will never answer, as on one deadlocked: without the watch, for ever.
            string text = window.EditorArea.CodeEditor.Document.Snapshot.ToString();
            window.EditorArea.CodeEditor.Selections = Text.SelectionSet.Single(text.IndexOf("Main", StringComparison.Ordinal) + 1);
            Ui.Run(window, AppActions.FindUsages);
            Ui.WaitFor(() => window.CSharpService.Session is { IsLoaded: true } session && session.Server.ProcessId != first, "a new language server");
            replaced = true;
        }
        finally
        {
            if (!replaced)
            {
                stopped.Kill(alone: true);
            }
        }
        Assert.Equal("Find Usages failed: the language server stopped responding, so it was ended", window.Status);
        string[] said = [.. Ui.IdeLog().Split('\n').Where(l => l.Contains($"process {first})", StringComparison.Ordinal))];
        // The first request past its limit is named, which may be one the window asked just before the stop (a refresh's colours).
        Assert.True(said.Any(l => l.Contains($"process {first}) is not responding: ", StringComparison.Ordinal) && l.Contains(" waited ", StringComparison.Ordinal)
                && l.Contains("with the server using no processor time and sending nothing", StringComparison.Ordinal)),
            $"The log did not say the server stopped answering, doing nothing all the while; of process {first} it said: {string.Join(" | ", said)}");
        Ui.WaitFor(() => !Running(first), "the server that stopped answering to be ended, not left behind");

        TypeAnErrorAndSeeItReported(window);
        Passenger.Lsp.LanguageServer next = window.CSharpService.Session!.Server;
        Assert.True(next.ResponseLimit == Passenger.Core.Waits.Of(TimeSpan.FromSeconds(10)) * 2,
            $"The server started in place of one that stopped answering waits {next.ResponseLimit} for its check, where twice the first's wait gives a stuck spell that would only begin again more room");
        Assert.DoesNotContain(Ui.IdeLog().Split('\n'), l => l.Contains($"process {next.ProcessId}) is not responding", StringComparison.Ordinal));
        next.ResponseLimit = Passenger.Core.Waits.Of(TimeSpan.FromSeconds(10));
        CloseWarm(window);
    }

    /// <summary>A language server holding more of the machine's memory than a helper may (here past a bound of 1 MB, for this
    /// server alone) is ended and started again in its place, as one grown without end would be before it took the machine
    /// down: the status bar says how much it held, once, the log names it, and C# works on the server in its place, which
    /// keeps the machine's bound.</summary>
    private static void A_language_server_grown_past_what_a_helper_may_hold_is_ended_and_started_again_saying_so_once(string project, Passenger.App.CSharp.WarmServer warm)
    {
        MainWindow window = OpenProgramAt(project, warm);
        List<string> said = [];
        using IDisposable following = Ui.FollowStatus(window, said);
        Passenger.Lsp.LanguageServer server = window.CSharpService!.Session!.Server;
        int first = server.ProcessId;
        server.MemoryBound = 1024 * 1024;
        Ui.WaitFor(() => window.CSharpService.Session is { IsLoaded: true } session && session.Server.ProcessId != first,
            () => $"the language server past its bound to be started again within {HelperMemory.Every} and more ({window.CSharpService.State}; the status bar said {string.Join(" | ", said)})");
        Assert.Equal(HelperMemory.Bound, window.CSharpService.Session!.Server.MemoryBound);
        string[] grown = [.. said.Where(s => s.StartsWith("The C# language server grew to ", StringComparison.Ordinal))];
        Assert.True(grown is [{ } once] && once.EndsWith(" of memory; starting it again", StringComparison.Ordinal),
            $"The status bar said of the server past its bound: {string.Join(" | ", grown)}; it said in all: {string.Join(" | ", said)}");
        Assert.Contains(Ui.IdeLog().Split('\n'), l => l.Contains($"The C# language server (process {first}) held ", StringComparison.Ordinal)
            && l.Contains(", past the 1 MB a helper may hold, so it was ended", StringComparison.Ordinal));
        Ui.WaitFor(() => !Running(first), "the server past its bound to be ended, not left behind");
        TypeAnErrorAndSeeItReported(window);
        CloseWarm(window);
    }

    /// <summary>A language server whose check goes unanswered while it works (here answering other requests, as a busy one
    /// answers what it ran before) is waited for past many of its check's limits, never ended and started again: the status
    /// bar says it is busy while it is, and its words go once it answers.</summary>
    private static void A_language_server_at_work_past_its_check_is_waited_for_saying_so_and_never_started_again(string project, Passenger.App.CSharp.WarmServer warm)
    {
        MainWindow window = OpenProgramAt(project, warm);
        Passenger.Lsp.RoslynSession session = window.CSharpService!.Session!;
        Passenger.Lsp.LanguageServer server = session.Server;
        int first = server.ProcessId;
        (TimeSpan slow, TimeSpan limit) = (server.SlowRequest, server.ResponseLimit);
        // Its 5 s and 10 s, shortened for this server alone, as for one that stops answering.
        (server.SlowRequest, server.ResponseLimit) = (TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2));
        TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task asking = Task.CompletedTask;
        try
        {
            try
            {
                // The check held unsent, as one queued behind the server's work, once a request waits past the time it is asked.
                Task checkHeld = server.HoldNext(Passenger.Lsp.LspMethods.FoldingRange, Passenger.Lsp.LanguageServer.IsCheck, released.Task);
                Task answerHeld = server.HoldNextAnswer(Passenger.Lsp.LspMethods.WorkspaceSymbol, _ => true, released.Task);
                Task<IReadOnlyList<Passenger.Lsp.SymbolInformation>> waits = session.SymbolsAsync("Main");
                Ui.PumpUntil(() => answerHeld.IsCompleted && checkHeld.IsCompleted, "a request to wait past the time the server is checked, and its check held");
                // The server goes on answering meanwhile, as one at work does.
                asking = Waiting.Apart(async () =>
                {
                    while (!released.Task.IsCompleted)
                    {
                        await session.SymbolsAsync("Program");
                        await Waiting.ForAsync(TimeSpan.FromMilliseconds(250), "a moment between questions the server answers");
                    }
                });
                Ui.Hold(server.ResponseLimit * 4, "four of the check's limits, each of which would have ended a server that did nothing");
                Assert.True(window.CSharpService.Session?.Server.ProcessId == first && Running(first),
                    $"The server at work past its check was ended and started again: {string.Join(" | ", Ui.IdeLog().Split('\n').Where(l => l.Contains($"process {first})", StringComparison.Ordinal)))}");
                Assert.StartsWith("The C# language server is busy: workspace/symbol has waited ", window.StatusEnglish ?? string.Empty);
                Assert.EndsWith("; Passenger waits for it while it works", window.StatusEnglish ?? string.Empty);
                // What showed it working is said too: the answers it sent, or the processor time it took to send them.
                Assert.Contains(Ui.IdeLog().Split('\n'), l => l.Contains($"C# language server (process {first}) is busy, so it is waited for: workspace/symbol has waited ", StringComparison.Ordinal)
                    && (l.Contains(", and it sent messages in the last ", StringComparison.Ordinal) || l.Contains(" of processor time in the last ", StringComparison.Ordinal)));
            }
            finally
            {
                released.TrySetResult();
            }
            Ui.Await(asking, "the questions asked while the check was held to end");
            Ui.WaitFor(() => Ui.IdeLog().Contains($"C# language server (process {first}) is no longer busy: it answered its check after ", StringComparison.Ordinal),
                "the server to answer its check once let go");
            Assert.False(window.StatusEnglish?.StartsWith("The C# language server is busy", StringComparison.Ordinal) == true,
                $"The status bar still said the server was busy once it answered its check: {window.StatusEnglish}");
            Assert.Equal(first, window.CSharpService.Session?.Server.ProcessId);
        }
        finally
        {
            (server.SlowRequest, server.ResponseLimit) = (slow, limit);
            CloseWarm(window);
        }
    }

    /// <summary>A request cancelled as its language server's connection goes is said to no one: the word of the
    /// cancellation finds no server to tell, which is no error, and the request's caller alone hears how it ended. A
    /// failure nothing observed shows once its task is collected.</summary>
    private static void A_request_cancelled_as_its_language_server_ends_leaves_no_error_once_collected(string project, Passenger.App.CSharp.WarmServer warm)
    {
        MainWindow window = OpenProgramAt(project, warm);
        Passenger.Lsp.RoslynSession session = window.CSharpService!.Session!;
        int first = session.Server.ProcessId;
        // Held to not answering here alone: on its own limits the IDE would end it first.
        (session.Server.SlowRequest, session.Server.ResponseLimit) = (TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(2));
        using CancellationTokenSource asking = new();
        // Cancelled as the connection's end is heard, while the request still waits on its answer.
        session.Server.Exited += (_, _) => asking.Cancel();
        TaskCompletionSource written = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Passenger.Lsp.LanguageServer.Trace = (from, message) =>
        {
            if (from == first && message.StartsWith("-->", StringComparison.Ordinal)
                && message.Contains($"\"{Passenger.Lsp.LspMethods.WorkspaceSymbol}\"", StringComparison.Ordinal))
            {
                written.TrySetResult();
            }
        };
        Task<IReadOnlyList<Passenger.Lsp.SymbolInformation>> asked;
        OwnProcess stopped = OwnProcess.Of(first);
        stopped.Suspend("The language server");
        try
        {
            asked = session.SymbolsAsync("Main", asking.Token);
            // Pumped, not settled: the request is in flight until its server ends.
            Ui.PumpUntil(() => written.Task.IsCompleted, "the request for symbols written to the server, which holds its answer");
        }
        finally
        {
            Passenger.Lsp.LanguageServer.Trace = null;
            stopped.Kill(alone: true);
        }
        Ui.PumpUntil(() => asked.IsCompleted, "the request to end with its server");
        Assert.True(asked.IsCanceled, $"The request cancelled as its server ended came to {asked.Status}: {asked.Exception?.InnerException?.Message}");
        Ui.WaitFor(() => window.CSharpService.Session is { IsLoaded: true } next && next.Server.ProcessId != first, "a new language server");

        Ui.Hold(TimeSpan.FromSeconds(1), "a moment for the word of the cancellation, sent where nothing waits on it, to fail");
        GC.Collect();
        GC.WaitForPendingFinalizers();
        Ui.Settle();
        Assert.True(IdeErrors.Errors.Count == 0, "A request cancelled as its language server ended left the IDE showing "
            + string.Join(" | ", IdeErrors.Errors.Select(e => $"{e.Kind}: {e.Message}")));
        CloseWarm(window);
    }

    /// <summary>A server that ends as its start comes back to the window, before the window listens for its end, is
    /// started again as one that ends later is, never left loading.</summary>
    private static void A_language_server_that_ends_just_as_it_starts_is_started_again(string project, Passenger.App.CSharp.WarmServer warm)
    {
        MainWindow window = OpenProgramAt(project, warm);
        Passenger.App.CSharp.CSharpService csharp = window.CSharpService!;
        int first = csharp.Session!.Server.ProcessId;
        int next = 0;
        EventHandler<Passenger.Core.ChildStart> started = (_, child) =>
        {
            if (child.Command.Contains("Microsoft.CodeAnalysis.LanguageServer", StringComparison.Ordinal))
            {
                Interlocked.CompareExchange(ref next, child.ProcessId, 0);
            }
        };
        Passenger.Core.ChildProcesses.Started += started;
        string folder = window.Folder!;
        string? missed = null;
        try
        {
            // From its projects' answer, which can come before the server started again has begun, the window's thread is held until that server's start came back and it ended.
            Assert.NotNull(csharp.Feed);
            csharp.Feed = new EndingOnce(csharp.Feed, () =>
            {
                int server = 0;
                if (!Waiting.Until(() => (server = Volatile.Read(ref next)) != 0 && Said($"C# language server (process {server}) started for {folder}") > 0,
                    TimeSpan.FromMinutes(2), every: TimeSpan.FromMilliseconds(50)))
                {
                    missed = server == 0 ? "no language server was started again" : $"the start of the server (process {server}) never came back";
                    return;
                }
                int endedBefore = Said($"The C# language server (process {server}) ended");
                OwnProcess.Of(server).Kill(alone: true, waited: true);
                if (!Waiting.Until(() => Said($"The C# language server (process {server}) ended") > endedBefore, TimeSpan.FromMinutes(1), every: TimeSpan.FromMilliseconds(50)))
                {
                    missed = $"the end of the server (process {server}) was never heard";
                }
            });
            OwnProcess.Of(first).Kill(alone: true);
            Ui.WaitFor(() => missed is not null || (next != 0 && !Running(next)), "the server started again to be ended as its start came back");
            Assert.True(missed is null, $"The window's thread was let go before its server's start and end had both come: {missed}");
            Ui.WaitFor(() => csharp.Session is { IsLoaded: true } session && session.Server.ProcessId != first && session.Server.ProcessId != next,
                $"the language server ended as it started to be started again ({csharp.State})");
        }
        finally
        {
            Passenger.Core.ChildProcesses.Started -= started;
        }
        TypeAnErrorAndSeeItReported(window);
        CloseWarm(window);

        // How many of the IDE's log lines say it.
        static int Said(string text) => Ui.IdeLog().Split('\n').Count(l => l.Contains(text, StringComparison.Ordinal));
    }

    /// <summary>The window's projects, the first time asked, then once on the window's thread what ends its server.</summary>
    private sealed class EndingOnce(Passenger.Lsp.IProjectFeed feed, Action end) : Passenger.Lsp.IProjectFeed
    {
        private int ended;

        public async Task<Passenger.Lsp.FedProjects?> ProjectsAsync(CancellationToken cancel)
        {
            Passenger.Lsp.FedProjects? projects = await feed.ProjectsAsync(cancel);
            if (Interlocked.Exchange(ref ended, 1) == 0)
            {
                Dispatcher.UIThread.Post(end);
            }
            return projects;
        }

        public Task<Passenger.Lsp.FedProject> InfoAsync(string path, CancellationToken cancel) => feed.InfoAsync(path, cancel);
    }

    /// <summary>A server whose process ends during its own start, before it has answered, is started again as one that ends
    /// later is, the window saying so, and C# comes back for the file open; asked to, the IDE starts it again in place of
    /// the one running.</summary>
    private void A_language_server_that_ends_during_its_start_is_started_again_saying_so()
    {
        string project = TakeProgram();
        MainWindow window = new() { Width = 1200, Height = 800 };
        window.Show();
        List<string> said = [];
        using IDisposable following = Ui.FollowStatus(window, said);
        int ended;
        using (EndingAsTheyStart ending = new(RoslynServer, times: 1))
        {
            window.OpenFolder(project);
            window.OpenFile("Program.cs");
            Ui.WaitFor(() => window.CSharpService is { IsReady: true }, () => $"C# to come back after its language server ended as it started ({window.CSharpService?.State})");
            ended = Assert.Single(ending.Ended);
        }
        Passenger.App.CSharp.CSharpService csharp = window.CSharpService!;
        int running = csharp.Session!.Server.ProcessId;
        Assert.True(running != ended, $"C# is ready on the server that was ended as it started (process {ended})");
        Assert.True(said.Contains("The C# language server ended as it started; starting it again"),
            $"The status bar never said the server that ended as it started was started again; it said: {string.Join(" | ", said)}");
        Assert.Contains($"The C# language server ended as it started for {window.Folder}", Ui.IdeLog());
        TypeAnErrorAndSeeItReported(window);

        Assert.True(window.Perform(AppActions.RestartCSharpServer), $"Restart C# Language Server did not run on a server that runs: {window.Status}");
        Ui.WaitFor(() => csharp.Session is { IsLoaded: true } session && session.Server.ProcessId != running,
            () => $"the language server to be started again in place of the one running ({csharp.State})");
        Ui.WaitFor(() => !Running(running), $"the server restarted in place of (process {running}) to be ended, not left behind");
        window.Close();
    }

    /// <summary>A server that ends during every start is started again only as often as one that ends later is, then left
    /// stopped, the window saying why and where to start it again; once what ended it is gone, its words start it again,
    /// as Restart C# Language Server does, without the folder opened again.</summary>
    private void A_language_server_that_ends_during_every_start_is_left_stopped_saying_so_and_its_words_start_it_again()
    {
        string project = TakeProgram();
        MainWindow window = new() { Width = 1200, Height = 800 };
        window.Show();
        List<string> said = [];
        using IDisposable following = Ui.FollowStatus(window, said);
        const string LeftStopped = "The C# language server ended as it started 4 times in 5 minutes, so it was left stopped; Restart C# Language Server starts it again";
        using (EndingAsTheyStart ending = new(RoslynServer))
        {
            window.OpenFolder(project);
            window.OpenFile("Program.cs");
            Ui.WaitFor(() => window.CSharpService is { IsStopped: true },
                () => $"C# to be left stopped after its language server ended as it started {ending.Ended.Count} times ({window.CSharpService?.State})");
            Ui.Settle();
            Assert.True(ending.Ended.Count == 4, $"The language server was started {ending.Ended.Count} times, ending each time as it started, rather than once and then 3 times again");
        }
        Passenger.App.CSharp.CSharpService csharp = window.CSharpService!;
        Assert.Equal("C# stopped", csharp.State.English);
        Assert.Equal("C# · C# stopped", window.FindControl<TextBlock>("LanguageText")!.Text);
        Assert.True(said.Contains("The C# language server ended as it started; starting it again"),
            $"The status bar never said the server that ended as it started was started again; it said: {string.Join(" | ", said)}");
        Assert.True(window.Status == LeftStopped, $"The status bar says \"{window.Status}\" of C# left stopped, having said: {string.Join(" | ", said)}");
        Assert.Equal("start it again", window.StatusPlace?.Name.English);

        Ui.Click(window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "StatusMessage"));
        Ui.WaitFor(() => csharp.IsReady, () => $"C# left stopped to be started again by the status bar's words ({csharp.State}; the status bar says {window.Status})");
        Assert.False(csharp.IsStopped, "C# started again is still said to be left stopped");
        Assert.True(said.Contains("Starting the C# language server again"),
            $"The status bar never said C# left stopped was started again; it said: {string.Join(" | ", said)}");
        // The words clicked have the keys: the editor takes them back as a person's click there does.
        Ui.Click(window.EditorArea.CodeEditor);
        TypeAnErrorAndSeeItReported(window);
        window.Close();
    }

    /// <summary>Call Hierarchy asked of a server that stops before it answers says so, and asked while the next one starts
    /// says it needs the server; once it is back, the Hierarchy window shown before it ended still opens a row, its callers
    /// asked of the server running now, and Call Hierarchy works again.</summary>
    private static void Call_hierarchy_asked_while_the_language_server_starts_again_says_why_and_the_window_shown_before_still_opens_a_row_after_it(string project, Passenger.App.CSharp.WarmServer warm)
    {
        RewriteWarm(warm, Path.Combine(project, "Program.cs"), Calls);
        MainWindow window = OpenProgramAt(project, warm);
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "static void Ot");
        Task<Words?> shown = window.ShowCallHierarchyAsync();
        Assert.Null(Ui.Await(shown, "the call hierarchy"));
        HierarchyRow caller = Assert.Single(window.Hierarchy.Rows, r => r.Depth == 1);
        Assert.Contains("Helper", caller.Node.Item.Name, StringComparison.Ordinal);
        int first = window.CSharpService!.Session!.Server.ProcessId;

        OwnProcess stopped = OwnProcess.Of(first);
        stopped.Suspend("The language server");
        Task<Words?> asked;
        try
        {
            asked = window.ShowCallHierarchyAsync();
            Ui.Hold(TimeSpan.FromMilliseconds(200), "a moment in which a stopped server cannot answer");
            Assert.False(asked.IsCompleted, "Call Hierarchy answered from a stopped server");
        }
        finally
        {
            stopped.Kill(alone: true);
        }
        Assert.Equal("Call Hierarchy failed: the language server stopped before it answered", Ui.AwaitPumped(asked, "Call Hierarchy to give up on the server that ended")?.English);

        Ui.PumpUntil(() => window.CSharpService.Session is null, "the ended server to be let go");
        Task<Words?> starting = window.ShowCallHierarchyAsync();
        Assert.True(starting.IsCompleted, "Call Hierarchy waited for a server that is not there");
        string? refused = Ui.Await(starting, "Call Hierarchy's refusal")?.English;
        Assert.StartsWith("Call Hierarchy needs the C# language server: ", refused, StringComparison.Ordinal);
        Assert.Equal(refused, window.Status);
        Ui.WaitFor(() => window.CSharpService.Session is { IsLoaded: true }, $"the language server to be started again ({window.CSharpService.State})");

        Task opening = window.Hierarchy.ExpandAsync(caller);
        Ui.WaitFor(() => opening.IsCompleted, "the caller's row to open");
        Assert.True(opening.IsCompletedSuccessfully, $"Opening a row of the Hierarchy window after the language server started again failed: {opening.Exception?.InnerException}");
        Assert.True(caller.IsExpanded, "The caller's row did not open");
        Assert.All(caller.Children!, c => Assert.Contains("Main", c.Item.Name, StringComparison.Ordinal));

        Task<Words?> again = window.ShowCallHierarchyAsync();
        Assert.Null(Ui.Await(again, "the call hierarchy from the new server"));
        Assert.Contains(window.Hierarchy.Rows, r => r.Depth == 1 && r.Node.Item.Name.Contains("Helper", StringComparison.Ordinal));
        CloseWarm(window);
    }

    /// <summary>A rename whose write to a file it changes is refused says so, the file left as it was: at once where the disk
    /// refuses it, and on Windows, where another program holding the file refuses it, once the write has waited for the
    /// file to be let go and given up, the status bar saying meanwhile that it waits for that file, never that it renamed.</summary>
    private static void A_rename_that_cannot_write_a_file_it_changes_says_so_in_the_status_bar(string project, string helper, Passenger.App.CSharp.WarmServer warm)
    {
        MainWindow window = OpenHelperAt(project, warm);
        try
        {
            List<string> said = [];
            using (Unwritable(helper))
            {
                Rename(window, "Double");
                SaidUntil(window, said, s => s.StartsWith("Rename failed", StringComparison.Ordinal), "the rename to say it failed");
                Assert.StartsWith("Rename failed: Helper.cs could not be written", window.Status, StringComparison.Ordinal);
            }
            Assert.DoesNotContain(said, s => s.StartsWith("Renamed", StringComparison.Ordinal));
            if (OperatingSystem.IsWindows())
            {
                Assert.Contains("Waiting for Helper.cs to be saved…", said);
            }
            Assert.Contains("Twice", File.ReadAllText(helper), StringComparison.Ordinal);
            Assert.Empty(Directory.EnumerateFiles(Path.GetDirectoryName(helper)!, "*" + Passenger.Text.FileText.SaveSuffix));
            Assert.StartsWith("Rename failed: Helper.cs could not be written", window.Status, StringComparison.Ordinal);
        }
        finally
        {
            CloseWarm(window);
        }
    }

    /// <summary>On Windows a rename's write to a file another program holds waits for it off the window's thread: while it
    /// is held the status bar says the rename waits for that file, never that it renamed, and once the program lets go the
    /// write lands and the rename says it renamed in every file.</summary>
    private void A_rename_into_a_file_another_program_holds_says_it_waits_and_renamed_once_the_file_is_let_go()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to replace or write a file another program holds");
        string helper = HelperOfProgram(out MainWindow window);
        List<string> said = [];
        using (new FileStream(helper, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Rename(window, "Double");
            SaidUntil(window, said, s => s == "Waiting for Helper.cs to be saved…", "the rename to say it waits for the held Helper.cs");
            Assert.Contains("Twice", File.ReadAllText(helper), StringComparison.Ordinal);
        }
        SaidUntil(window, said, s => s.StartsWith("Renamed", StringComparison.Ordinal), "the rename to say it renamed once Helper.cs was let go");
        Assert.Equal("Renamed in 2 files", window.Status);
        Assert.Equal(["Waiting for Helper.cs to be saved…", "Renamed in 2 files"], said.Where(s => s.StartsWith("Waiting", StringComparison.Ordinal) || s.StartsWith("Renamed", StringComparison.Ordinal)));
        Assert.Contains("public static int Double(int value)", File.ReadAllText(helper), StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFiles(Path.GetDirectoryName(helper)!, "*" + Passenger.Text.FileText.SaveSuffix));
        window.Close();
    }

    /// <summary>On Windows Undo of a rename puts back a file not open that another program holds as the rename wrote it: while
    /// it is held the status bar says Undo waits for that file, never that it undid the rename, and once the program lets go
    /// the file has its old name back and Undo says it undid the rename.</summary>
    private void Undo_of_a_rename_whose_file_another_program_holds_says_it_waits_and_undone_once_the_file_is_let_go()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows refuses to replace or write a file another program holds");
        string helper = HelperOfProgram(out MainWindow window);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        List<string> said = [];
        Rename(window, "Double");
        SaidUntil(window, said, s => s.StartsWith("Renamed", StringComparison.Ordinal), "the rename to say it renamed");
        Assert.Contains("public static int Double(int value)", File.ReadAllText(helper), StringComparison.Ordinal);
        Ui.Settle();
        said.Clear();
        using (new FileStream(helper, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Ui.Run(window, Passenger.Editor.EditorActions.Undo, settle: false);
            SaidUntil(window, said, s => s.StartsWith("Waiting", StringComparison.Ordinal) || s.StartsWith("Undone", StringComparison.Ordinal),
                "Undo to say it waits for the held Helper.cs");
            Assert.Contains("Double", File.ReadAllText(helper), StringComparison.Ordinal);
        }
        SaidUntil(window, said, s => s.StartsWith("Undone", StringComparison.Ordinal) || s.StartsWith("Cannot undo", StringComparison.Ordinal),
            "Undo to say it undid the rename once Helper.cs was let go");
        Assert.Equal(["Waiting for Helper.cs to be saved…", "Undone: Rename Twice to Double"],
            said.Where(s => s.StartsWith("Waiting", StringComparison.Ordinal) || s.StartsWith("Undone", StringComparison.Ordinal) || s.StartsWith("Cannot", StringComparison.Ordinal)));
        Assert.Contains("public static int Twice(int value)", File.ReadAllText(helper), StringComparison.Ordinal);
        Assert.Contains("Helper.Twice(2)", window.EditorArea.CodeEditor.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Empty(Directory.EnumerateFiles(Path.GetDirectoryName(helper)!, "*" + Passenger.Text.FileText.SaveSuffix));
        window.Close();
    }

    /// <summary>A rename whose write to a file it changes never lands (refused at once, or on Windows held by another program
    /// past the save's wait) takes back all it did as it says so: the open file's change goes back, nothing left unsaved
    /// and nothing asked, no command is left for Undo, and the file stays as the disk has it.</summary>
    private static void A_rename_whose_write_to_a_file_never_lands_takes_back_the_open_files_change_and_leaves_nothing_to_Undo(string project, string helper, Passenger.App.CSharp.WarmServer warm)
    {
        MainWindow window = OpenHelperAt(project, warm);
        try
        {
            List<string> asked = [];
            window.Confirm = (_, question, _) =>
            {
                asked.Add(question);
                return Task.FromResult(true);
            };
            List<string> said = [];
            using (Unwritable(helper))
            {
                Rename(window, "Double");
                SaidUntil(window, said, s => s.StartsWith("Rename failed", StringComparison.Ordinal), "the rename to say it failed");
            }
            Assert.StartsWith("Rename failed: Helper.cs could not be written", window.Status, StringComparison.Ordinal);
            Assert.DoesNotContain("could not all be put back", window.Status, StringComparison.Ordinal);
            Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
            Assert.True(editor.Document.Snapshot.ToString().Contains("Helper.Twice(2)", StringComparison.Ordinal) && window.EditorArea.Documents.All(d => !d.IsModified),
                $"The rename refused left the call renamed or a file changed and unsaved, where it takes back all it did: {window.Status}\n{editor.Document.Snapshot}");
            Assert.True(window.EditorArea.Commands.ToUndo(null) is null, "The rename refused left a command for Undo to take back");
            Ui.Run(window, Passenger.Editor.EditorActions.Undo);
            Assert.Contains("Helper.Twice(2)", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
            Assert.Empty(asked);
            Assert.Contains("public static int Twice(int value)", File.ReadAllText(helper), StringComparison.Ordinal);
        }
        finally
        {
            CloseWarm(window);
        }
    }

    /// <summary>A program calling Helper.Twice, declared in a file not open (whose path this is), the caret on the call.</summary>
    private string HelperOfProgram(out MainWindow window)
    {
        string helper = PrepareHelperProject(out string project);
        window = Ui.OpenFolder(project);
        window.OpenFile("Program.cs");
        Ui.Settle();
        Assert.True(window.CSharpService?.IsReady, window.CSharpService?.State.English);
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "Helper.Tw");
        return helper;
    }

    /// <summary>Writes a restored project calling Helper.Twice in Library/Helper.cs and returns Helper.cs's path.</summary>
    private string PrepareHelperProject(out string project)
    {
        project = TakeProgram("class Program\n{\n    static void Main()\n    {\n        int result = Helper.Twice(2);\n    }\n}\n");
        string library = Path.Combine(project, "Library");
        Directory.CreateDirectory(library);
        string helper = Path.Combine(library, "Helper.cs");
        File.WriteAllText(helper, "static class Helper\n{\n    public static int Twice(int value) => value * 2;\n}\n");
        return helper;
    }

    /// <summary>Opens the Helper.Twice project on a warm server with the caret on the call.</summary>
    private static MainWindow OpenHelperAt(string project, Passenger.App.CSharp.WarmServer warm)
    {
        MainWindow window = OpenProgramAt(project, warm);
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "Helper.Tw");
        return window;
    }

    /// <summary>Rename at the caret, the new name typed into its box and Enter pressed, the rename left to run.</summary>
    private static void Rename(MainWindow window, string name)
    {
        Ui.Run(window, AppActions.Rename);
        Ui.Settle();
        window.KeyTextInput(name);
        Ui.Press(window, "ENTER", settle: false);
    }

    /// <summary>Each thing the status bar says, in turn, as a person reads it while the window runs, added to
    /// <paramref name="said"/> until it says what <paramref name="until"/> waits for.</summary>
    private static void SaidUntil(MainWindow window, List<string> said, Func<string, bool> until, string what)
    {
        Ui.PumpUntil(() =>
        {
            if (window.Status is { Length: > 0 } now && (said.Count == 0 || said[^1] != now))
            {
                said.Add(now);
            }
            return said.Count > 0 && until(said[^1]);
        }, what);
    }

    /// <summary>Three methods, each calling the next.</summary>
    private const string Calls = "class Program\n{\n    static void Main()\n    {\n        Helper();\n    }\n\n    static void Helper()\n    {\n        Other();\n    }\n\n    static void Other()\n    {\n    }\n}\n";

    /// <summary>A file no save can replace while this is held: its folder made read-only on macOS and Linux, and on Windows
    /// the file held open for reading only, which refuses both the move over it and a write in place.</summary>
    private static IDisposable Unwritable(string file)
    {
        if (OperatingSystem.IsWindows())
        {
            return new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        string parent = Path.GetDirectoryName(file)!;
        UnixFileMode mode = File.GetUnixFileMode(parent);
        File.SetUnixFileMode(parent, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        return new Restored(() =>
        {
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(parent, mode);
            }
        });
    }

    private sealed class Restored(Action undo) : IDisposable
    {
        public void Dispose() => undo();
    }

    /// <summary>A restored console project from the class's fixture, its Program.cs replaced when given.</summary>
    private string TakeProgram(string? program = null)
    {
        string taken = restored.Take("errors-", WriteProgramFiles);
        extraFolders.Add(taken);
        if (program is not null)
        {
            File.WriteAllText(Path.Combine(taken, "Program.cs"), program);
        }
        return taken;
    }

    /// <summary>A fresh folder tracked for cleanup for one step sharing an existing window.</summary>
    private string NewStepFolder()
    {
        string created = TestFolders.Create("errors-");
        extraFolders.Add(created);
        return created;
    }

    /// <summary>Clears popups, prompt overrides and recorded errors between steps sharing one window.</summary>
    private static void ResetErrorWindow(MainWindow window)
    {
        window.Popups.Close();
        Ui.ResetPrompts(window);
        IdeErrors.Clear();
        Ui.Settle();
    }

    /// <summary>A restored console project with its Program.cs open, the language server ready on it.</summary>
    private MainWindow OpenProgram()
    {
        string project = TakeProgram();
        MainWindow window = Ui.OpenFolder(project);
        window.OpenFile("Program.cs");
        Ui.Settle();
        Assert.True(window.CSharpService?.IsReady, window.CSharpService?.State.English);
        return window;
    }

    /// <summary>Opens a restored console project on a shared warm server with Program.cs open and C# ready.</summary>
    private static MainWindow OpenProgramAt(string project, Passenger.App.CSharp.WarmServer warm)
    {
        MainWindow window = new() { Width = 1200, Height = 800, Autosaves = false, WarmServer = warm };
        window.Show();
        window.OpenFolder(project);
        window.OpenFile("Program.cs");
        Ui.Settle();
        Ui.WaitFor(() => window.CSharpService is { IsReady: true }, () => $"the language server to load the project ({window.CSharpService?.State})");
        Assert.True(window.CSharpService?.IsReady, window.CSharpService?.State.English);
        return window;
    }

    /// <summary>Closes a window sharing a warm server and waits for its shutdown work to finish.</summary>
    private static void CloseWarm(MainWindow window)
    {
        window.Close();
        if (window.Ended is { } ended)
        {
            Ui.AwaitPumped(ended, "the window to finish closing", MainWindow.EndLimit + TestFolders.Spare);
        }
    }

    /// <summary>Rewrites a file of a warm server's project and waits for the kept server to hold the new text.</summary>
    private static void RewriteWarm(Passenger.App.CSharp.WarmServer warm, string path, string text)
    {
        File.WriteAllText(path, text);
        TimeSpan reading = TimeSpan.FromSeconds(10);
        if (!Ui.AwaitPumped(Waiting.Apart(() => warm.HoldsAsync(new Dictionary<string, string>(StringComparer.Ordinal) { [path] = text }, reading.Scaled())),
            "the kept language server to read Program.cs again", reading + TestFolders.Spare))
        {
            DropWarm(warm);
        }
    }

    /// <summary>Ends the shared warm server and waits until it has exited.</summary>
    private static void DropWarm(Passenger.App.CSharp.WarmServer warm) =>
        Ui.AwaitPumped(Waiting.Apart(warm.Drop), "the shared language server to end", MainWindow.EndLimit + TestFolders.Spare);

    /// <summary>A console project's files written into a folder, returning it for <see cref="RestoredFolders"/>.</summary>
    private static string WriteProgramFiles(string at)
    {
        File.WriteAllText(Path.Combine(at, "Sample.csproj"), TestProjects.Console());
        File.WriteAllText(Path.Combine(at, "Program.cs"), "class Program\n{\n    static void Main()\n    {\n    }\n}\n");
        return at;
    }

    /// <summary>The language servers' logs this test's IDE wrote, one to each server it started, where Help, Show Log finds
    /// them: in the folder of the IDE's own log.</summary>
    private string[] ServerLogs() => [.. AllServerLogs().Where(log => !earlierServers.Contains(log))];

    private static string[] AllServerLogs() =>
        Directory.Exists(IdeErrors.LogFolder) ? Directory.GetFiles(IdeErrors.LogFolder, "server-*.log", SearchOption.AllDirectories) : [];

    /// <summary>The server a log is of: its process, the last part of the log's name.</summary>
    private static int ServerOf(string log) =>
        int.Parse(Path.GetFileNameWithoutExtension(log).Split('-')[^1], System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Whether nothing holds a file open any longer: only then does it open unshared, on Windows and macOS alike.</summary>
    private static bool LetGo(string path)
    {
        try
        {
            using FileStream only = new(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    /// <summary>The file open before is open in the new server: an error typed into it is reported.</summary>
    private static void TypeAnErrorAndSeeItReported(MainWindow window)
    {
        string text = window.EditorArea.CodeEditor.Document.Snapshot.ToString();
        window.EditorArea.CodeEditor.Selections = Text.SelectionSet.Single(text.IndexOf("    }", StringComparison.Ordinal));
        window.KeyTextInput("int number = \"text\";");
        Ui.WaitFor(() => window.EditorArea.Active!.Markers.Any(m => m.Kind == Editor.MarkerKind.Error), "the new server's diagnostics");
    }

    private static bool Running(int id) => Passenger.Core.DotnetProcesses.Runs(id);

    private static void Tick() => throw new InvalidOperationException("The timer went wrong");
}

/// <summary>Static IL check that no code under src lets go of a task it started without observing or dismissing its fault;
/// opens no window so runs in <see cref="Beside"/>.</summary>
[Collection(Beside.Name)]
public sealed class DroppedTasksRulesTests
{
    /// <summary>Every place src's code lets go of a task it started (DroppedTasks): a discard, a call as a statement, a
    /// lambda for a delegate that returns nothing, a continuation that only marks a fault seen among them, or a timed
    /// wait's own task waited on through Ended.</summary>
    [Gate]
    [Fact]
    public void Nothing_in_src_leaves_a_fault_in_the_work_it_starts_for_the_garbage_collector_to_find()
    {
        string root = Passenger.Tests.Debugging.Helpers.Debuggees.Root;
        List<string> found = [];
        List<string> read = [];
        foreach ((string name, string assembly) in SrcAssemblies.Built())
        {
            read.Add(name);
            foreach ((string file, int line) in DroppedTasks.In(assembly))
            {
                found.Add($"{Path.GetRelativePath(root, file).Replace('\\', '/')}:{line}: {File.ReadAllLines(file)[line - 1].Trim()}");
            }
        }
        Assert.Contains("Passenger.App", read);
        Assert.True(found.Count == 0, $"Work whose task is let go reports its fault only once the task is collected, which may be never; "
            + $"give it to IdeErrors.Observe (Core.UnawaitedWork.Observe below the app), or to UnawaitedWork.Dismiss where its fault is no one's to hear, "
            + $"and a timed wait waited on however it ends to UnawaitedWork.EndedWithin, never WaitAsync's own task to Ended:\n{string.Join('\n', found.Order(StringComparer.Ordinal))}");
    }
}
