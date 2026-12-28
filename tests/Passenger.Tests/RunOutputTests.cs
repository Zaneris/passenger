using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Docking;
using Passenger.App.Explorer;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.App.Welcome;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Running from the window: a program's output in the Run window, its links, colours and typed input, a rerun
/// or a stop as asked, launch profiles, Run Anything, and the code its build compiled.</summary>
public sealed class RunOutputTests : BuildRunRig<RunOutputTests>
{
    public RunOutputTests(RestoredFolders folders)
        : base(folders)
    {
    }

    private RunOutputTests(RestoredFolders folders, string preRestored)
        : base(folders, preRestored)
    {
    }

    private protected override RunOutputTests Another(string? preRestored = null) => preRestored is null ? new(folders) : new(folders, preRestored);

    /// <summary>The gate's checks of the Run console's input, colours, buffer, and links in a program's output, as one
    /// flow.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_run_console_and_output_links_hold_as_one_flow()
    {
        folders.Expect(2);
        StepApart("the run console takes typed input never shows a split colour code colours standard error clears from its menu and keeps riders buffer", t => t.The_run_console_takes_typed_input_never_shows_a_split_colour_code_colours_standard_error_clears_from_its_menu_and_keeps_riders_buffer());
        StepApart("an address a message naming a file and a stack trace a program writes are links where they point", t => t.An_address_a_message_naming_a_file_and_a_stack_trace_a_program_writes_are_links_where_they_point());
    }

    /// <summary>The gate's checks of rerunning and ending programs with the window and running after a terminal build, as
    /// one flow.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_reruns_and_terminal_builds_hold_as_one_flow()
    {
        folders.Expect(2);
        StepApart("the run windows rerun while the program runs stops it and runs it again and a program still running ends with the window", t => t.The_run_windows_rerun_while_the_program_runs_stops_it_and_runs_it_again_and_a_program_still_running_ends_with_the_window());
        StepApart("a program run built and built again in the terminal starts with no build before it", t => t.A_program_run_built_and_built_again_in_the_terminal_starts_with_no_build_before_it());
    }

    /// <summary>Rerun asks first and Stop ends the program, each stream's lines heard and shown whole however the other
    /// writes into them, characters outside the system's code page reaching both ways, and the apphost started on
    /// Passenger's dotnet, sharing one console solution across compatible stream/encoding/apphost checks.</summary>
    [AvaloniaFact]
    public void The_run_window_shows_a_programs_output_whole_and_reruns_or_stops_as_asked()
    {
        folders.Expect(2);
        StepApart("asked before a rerun cancel leaves the program running stop ends it and stop and rerun starts it again", t => t.Asked_before_a_rerun_cancel_leaves_the_program_running_stop_ends_it_and_stop_and_rerun_starts_it_again());
        StepApart("console streams, prompts, code-page characters, and apphost runtime", t => t.Console_streams_encoding_and_apphost_steps());
    }

    /// <summary>A web project's unrunnable launch profile, a build's SDK switches, Choose and Run and Run Anything, a
    /// message naming a file linked, and the build's compiled code shown, as one flow.</summary>
    [AvaloniaFact]
    public void Launch_profiles_build_switches_run_anything_and_compiled_code_hold_as_one_flow()
    {
        folders.Expect(3);
        string siteFolder = TestFolders.Create("build-site-");
        string ilFolder = TestFolders.Create("il-viewer");
        try
        {
            string ilProject = TestFolders.Write(ilFolder, "Sample.csproj", TestProjects.Library());
            RestoreParallel(WriteHelloAndSiteSolution(siteFolder), ilProject);

            StepApart("a web project whose only launch profile cannot run here says so as it runs and the environment it runs in", siteFolder, t => t.A_web_project_whose_only_launch_profile_cannot_run_here_says_so_as_it_runs_and_the_environment_it_runs_in(preRestored: true));
            StepApart("a builds command line turns the terminal logger off only where the folders SDK takes the switch", t => t.A_builds_command_line_turns_the_terminal_logger_off_only_where_the_folders_SDK_takes_the_switch());
            StepApart("Choose and Run runs the configuration chosen and Run Anything a command line in a Terminal tab from their keys", t => t.Choose_and_Run_runs_the_configuration_chosen_and_Run_Anything_a_command_line_in_a_Terminal_tab_from_their_keys());
            StepApart("a build message naming a file but no place in it links the file and a failed builds error reads whole where it was first said", t => t.A_build_message_naming_a_file_but_no_place_in_it_links_the_file_and_a_failed_builds_error_reads_whole_where_it_was_first_said());
            StepApart("Compiled Code shows the last build's IL and low-level C# of the file shown and follows the caret and the file", t => t.Compiled_Code_shows_the_last_builds_il_and_low_level_csharp_of_the_file_shown_and_follows_the_caret_and_the_file(ilFolder));
        }
        finally
        {
            TestFolders.Delete(siteFolder);
            TestFolders.Delete(ilFolder);
        }
    }

    /// <summary>Shares one Hello solution and MainWindow across four sequential console-program checks.</summary>
    private void Console_streams_encoding_and_apphost_steps()
    {
        MainWindow window = Open();
        try
        {
            Flow.Step("a programs output and errors written into each others lines are heard a whole line of each stream at a time",
                () => A_programs_output_and_errors_written_into_each_others_lines_are_heard_a_whole_line_of_each_stream_at_a_time(window));
            Flow.Step("the run window shows each streams line whole whatever the other writes into it and a prompt as written",
                () => The_run_window_shows_each_streams_line_whole_whatever_the_other_writes_into_it_and_a_prompt_as_written(window));
            Flow.Step("a programs characters outside the systems code page reach the run window as written and the program as typed in the encoding it last wrote",
                () => A_programs_characters_outside_the_systems_code_page_reach_the_run_window_as_written_and_the_program_as_typed_in_the_encoding_it_last_wrote(window));
            Flow.Step("Run starts the projects apphost on the dotnet passenger builds with",
                () => Run_starts_the_projects_apphost_on_the_dotnet_passenger_builds_with(window));
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning, "the run to end");
            window.Close();
        }
    }

    /// <summary>With Ask before stopping a running configuration to start it again on, Run of the program that runs asks
    /// first: Cancel leaves it running, Stop ends it and starts nothing, a Run with nothing running asks nothing, and Stop and
    /// Rerun with Don't ask again ticked runs it again and turns the question off. The first save of what the program runs
    /// asks, over its console, whether Run runs with Hot Reload, a Yes running it again so.</summary>
    private void Asked_before_a_rerun_cancel_leaves_the_program_running_stop_ends_it_and_stop_and_rerun_starts_it_again()
    {
        string started = Path.Combine(Folder, "program.pid");
        Write("src/Hello/Program.cs", $$"""
            File.WriteAllText(@"{{started}}", Environment.ProcessId.ToString());
            while (true)
            {
                Console.WriteLine("running");
                Thread.Sleep(200);
            }

            """);
        // Seen, as only a window the person sees asks them.
        MainWindow window = new() { Width = 1200, Height = 800, Unseen = false, StartsLanguageServer = false };
        window.Show();
        window.OpenFolder(Folder);
        Ui.Settle();
        window.ApplySettings(window.Settings with { AskBeforeRerun = true });
        try
        {
            // Run is asked for once the projects are read, which says until then that they are not.
            string reading = Refusals.NothingReadTo("run").Shown;
            string? Refused() => window.Actions.WhyNot(AppActions.RunProgram, window.Actions.Context())?.Shown;
            Ui.WaitFor(() => Refused() is not { } why || why != reading, "the projects read");
            Assert.True(window.Perform(AppActions.RunProgram), $"Run could not run: {Refused()}");
            Ui.WaitFor(() => window.Runner.IsRunning && Processes.ReadId(started) > 0, "the program to run", TimeSpan.FromMinutes(2));
            Assert.True(!window.Builds.WatchesHotReload && UnpromptedQuestion.Showing is null, "The first Run ran with Hot Reload, or asked about it before anything was saved");
            int first = Processes.ReadId(started);

            ChoiceDialog cancelled = RunAgainAsked(window);
            Ui.ClickButton(cancelled, "Cancel");
            Ui.WaitFor(() => window.Actions.Work.Of(AppActions.RunProgram) is null, "the start the person cancelled to end");
            Assert.True(window.Runner.IsRunning && Processes.ReadId(started) == first && Processes.IsRunning(first),
                $"Cancel did not leave the program running as it was: the status bar says \"{window.Status}\"");

            Ui.ClickButton(RunAgainAsked(window), "Stop");
            Ui.WaitFor(() => !window.Runner.IsRunning && window.Actions.Work.Of(AppActions.RunProgram) is null, "the program to stop, nothing started");
            Assert.True(Processes.ReadId(started) == first && !Processes.IsRunning(first), $"Stop started the program again or left it running: \"{window.Status}\"");

            Assert.True(window.Perform(AppActions.RunProgram), $"Run could not run: {window.Status}");
            Assert.Null(window.RunAgainQuestion);
            Ui.WaitFor(() => window.Runner.IsRunning && Processes.ReadId(started) is int again && again > 0 && again != first, "the program to run again, asked nothing", TimeSpan.FromMinutes(2));
            int second = Processes.ReadId(started);

            ChoiceDialog rerun = RunAgainAsked(window);
            rerun.GetVisualDescendants().OfType<CheckBox>().Single(c => (string?)c.Content == "Don't ask again").IsChecked = true;
            Ui.ClickButton(rerun, "Stop and Rerun");
            Ui.WaitFor(() => window.Runner.IsRunning && Processes.ReadId(started) is int third && third > 0 && third != second, "the program to run again", TimeSpan.FromMinutes(2));
            Assert.False(Processes.IsRunning(second), "Stop and Rerun left the program it stopped running beside the new one");
            Assert.False(window.Settings.AskBeforeRerun, "Don't ask again left the question on");

            // What it runs saved while it runs without Hot Reload, which it does not show, asks over its console.
            int running = Processes.ReadId(started);
            window.OpenFile(Path.Combine(Folder, "src", "Hello", "Program.cs"));
            Ui.Settle();
            window.EditorArea.CodeEditor.ApplyEdits([new Passenger.Text.TextEdit(0, 0, "// saved as it runs\n")]);
            Ui.Run(window, AppActions.Save);
            Ui.PumpUntil(() => window.Questions.Showing(Declared.RunWithHotReload) is not null, "the question whether to run with Hot Reload, as what the program runs is saved");
            QuestionPlace hotReload = window.Questions.Showing(Declared.RunWithHotReload)!;
            Assert.Same(window.BottomPanel.Run.Question, hotReload);
            Ui.Click(hotReload.Yes);
            Assert.True(window.Settings.HotReload, "Yes did not turn on Settings' Hot Reload");
            Ui.WaitFor(() => window.Runner.IsRunning && Processes.ReadId(started) is int reloaded && reloaded > 0 && reloaded != running, "the program to run again with Hot Reload", TimeSpan.FromMinutes(2));
            Assert.False(window.Questions.WouldAsk(Declared.RunWithHotReload), "The repository's Hot Reload question would be asked again");
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning, "the program to stop");
            window.ApplySettings(new Passenger.App.Settings.AppSettings());
            window.Close();
        }

        static ChoiceDialog RunAgainAsked(MainWindow window)
        {
            Assert.True(window.Perform(AppActions.RunProgram), $"Run could not run: {window.Status}");
            Ui.PumpUntil(() => window.RunAgainQuestion is not null, "Run to ask about the program that runs", TimeSpan.FromMinutes(1));
            return DialogButtonsTests.Check(window.RunAgainQuestion!);
        }
    }

    /// <summary>A compiler's message about a file as a whole, which names no place in it (MSBuild's "file : warning
    /// AVLN3001: ...", as Avalonia's XAML compiler writes one), links its file in the Build window, a path with a space in it
    /// whole, and the link opens it.</summary>
    private void Compiled_Code_shows_the_last_builds_il_and_low_level_csharp_of_the_file_shown_and_follows_the_caret_and_the_file(string? preRestored = null)
    {
        string folder = preRestored ?? TestFolders.Create("il-viewer");
        string project = preRestored is null ? TestFolders.Write(folder, "Sample.csproj", TestProjects.Library()) : Path.Combine(folder, "Sample.csproj");
        string first = TestFolders.Write(folder, "Counter.cs", """
            using System.Threading.Tasks;

            public static partial class Counter
            {
                [Marker]
                public static async Task<int> CountAsync()
                {
                    await Task.Yield();
                    return 1;
                }
            }
            """);
        string second = TestFolders.Write(folder, "Counter.Other.cs", """
            public static partial class Counter
            {
                public static int OtherCount() => 2;
            }

            public sealed class MarkerAttribute : System.Attribute { }
            """);
        MainWindow window = Ui.OpenFolder(project);
        try
        {
            Ui.WaitFor(() => window.Projects is [{ IsEvaluated: true }], "the C# project evaluation");
            Assert.Null(window.OpenFile(first));
            Ui.WaitFor(() => window.EditorArea.Active?.ProjectContext is not null, "the active file's C# project context", Restore.Limit);
            Assert.True(window.Perform(AppActions.ShowIlViewer), "Compiled Code did not open by its action");
            ToolWindow tool = window.DockHost[ToolWindowIds.IlViewer];
            Assert.Equal(ToolAnchor.RightTop, tool.Anchor);
            Ui.WaitFor(() => tool.Content.GetVisualDescendants().OfType<TextBlock>().Any(text =>
                text.Text == "Build the project to see the compiled code for Counter.cs"), "the prompt to build first");
            Assert.StartsWith(ActionTitles.Build.Shown, tool.Content.GetVisualDescendants().OfType<EmptyState>().Single().Offered, StringComparison.Ordinal);

            BuildOutcome built = Ui.Await(window.BuildAsync(), "the C# project build", Restore.Limit);
            Assert.True(built.Succeeded, built.Message + string.Join(Environment.NewLine, built.Output));
            CodeEditor output = tool.Content.GetVisualDescendants().OfType<CodeEditor>().Single();
            Ui.WaitFor(() => Text().Contains("IL_0000", StringComparison.Ordinal), "IL from the build");
            Assert.Contains("CountAsync", Text(), StringComparison.Ordinal);
            Assert.DoesNotContain("OtherCount", Text(), StringComparison.Ordinal);

            Ui.PlaceAfter(window.EditorArea.CodeEditor, "await Task.Yield()");
            Ui.WaitFor(() => Highlight().Contains("::Yield()", StringComparison.Ordinal), "the IL instructions for the await statement");
            Assert.DoesNotContain("ldc.i4.1", Highlight(), StringComparison.Ordinal);
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "return 1");
            Ui.WaitFor(() => Highlight().Contains("ldc.i4.1", StringComparison.Ordinal), "the IL instructions for the return statement");
            Assert.DoesNotContain("::Yield()", Highlight(), StringComparison.Ordinal);

            int opcode = Text().IndexOf("ldc.i4.1", output.Highlights[0].Start, StringComparison.Ordinal);
            Assert.True(output.Highlights[0].Contains(opcode));
            Assert.Contains(output.Highlighter!.GetSpans(output.Document.Snapshot, opcode - 9, 17), span =>
                span is { Kind: TokenKind.Keyword } && span.Start == opcode && span.Length == "ldc.i4.1".Length);
            Assert.Contains(output.Highlighter.GetSpans(output.Document.Snapshot, opcode - 9, 17), span =>
                span is { Kind: TokenKind.Constant } && span.Start < opcode);
            // An opcode's help shows on the documentation card every editor's documentation shows on, placed over the code.
            Ui.RestOn(output, opcode + 1);
            Ui.Settle();
            Ui.WaitFor(() => window.Assist.HoverText?.Contains("ldc.i4.1", StringComparison.Ordinal) == true, () => $"the opcode's help on the documentation card, not \"{window.Assist.HoverText}\"");
            Assert.Contains("pop 0 · push 1", window.Assist.HoverText!, StringComparison.Ordinal);
            Assert.True(window.Assist.HoverCard is { } card && tool.Content.GetVisualDescendants().Contains(card),
                "The opcode's help is shown on no card over Compiled Code's own code");
            Assert.Null(ToolTip.GetTip(output));
            Ui.RestOn(output, opcode - 5);
            Ui.Settle();
            Ui.WaitFor(() => window.Assist.HoverText is null, "the card going over the IL offset");
            // Quick Documentation's keys show the caret's opcode's help, as the pointer's rest does.
            output.GoTo(output.Document.Snapshot.GetPosition(opcode));
            output.Focus();
            Ui.Press(window, AppActions.Keymap().ShortcutsFor(AppActions.QuickDocumentation).First().Notation());
            Ui.WaitFor(() => window.Assist.HoverText?.StartsWith("ldc.i4.1", StringComparison.Ordinal) == true, () => $"the caret's opcode's help, not \"{window.Assist.HoverText}\" (the keys in Compiled Code: {output.IsKeyboardFocusWithin}, its code shown: {output.IsEffectivelyVisible}, the caret at {output.CaretPosition})");

            // A change to the file since the build says over its code that it is of the build before.
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "return 1");
            window.EditorArea.CodeEditor.Focus();
            window.KeyTextInput("0");
            Ui.Settle();
            Banner stale = tool.Content.GetVisualDescendants().OfType<Banner>().Single();
            Assert.Equal(Passenger.App.IlViewer.IlWords.Stale.Shown, stale.Said);
            // At the window's narrowest its Build stands under the words, which take the banner's width, never a column beside it.
            double wide = window.Width;
            window.Width = MainWindow.SmallestWidth;
            Ui.Settle();
            TextBlock words = stale.GetVisualDescendants().OfType<TextBlock>().First(text => text.Text == stale.Said);
            Button build = stale.GetVisualDescendants().OfType<Button>().Single(button => button.IsEffectivelyVisible);
            Rect wordsAt = new(words.TranslatePoint(default, stale)!.Value, words.Bounds.Size);
            Rect buildAt = new(build.TranslatePoint(default, stale)!.Value, build.Bounds.Size);
            Assert.True(stale.LinksUnder && buildAt.Top >= wordsAt.Bottom && buildAt.Bottom <= stale.Bounds.Height && wordsAt.Width + words.Margin.Left + words.Margin.Right >= stale.Bounds.Width - 1,
                $"At {window.Width} wide Compiled Code's banner ({stale.Bounds.Size}) lays its words at {wordsAt} and Build at {buildAt}, where Build stands under "
                + "the words, inside the banner, and the words take its width");
            window.Width = wide;
            Ui.Settle();
            Ui.Run(window, EditorActions.Undo);

            Ui.Click(tool.Content.GetVisualDescendants().OfType<ToggleButton>().Single(button => button.Name == "IlViewerCSharp"));
            Ui.WaitFor(() => Text().Contains("void MoveNext()", StringComparison.Ordinal), "the decompiled async state machine");
            Assert.Null(tool.Content.GetVisualDescendants().OfType<Banner>().Single().Said);
            Assert.Contains("IAsyncStateMachine", Text(), StringComparison.Ordinal);
            int attribute = Text().IndexOf("[Marker]", StringComparison.Ordinal) + 1;
            Assert.True(attribute > 0);
            Assert.NotNull(output.LinkOn(attribute));
            output.GoTo(output.Document.Snapshot.GetPosition(attribute));
            Ui.Settle();
            Ui.Click(output, output.PointOf(attribute + 1) + new Point(0, output.LineHeight / 2));
            Ui.WaitFor(() => window.EditorArea.Active?.Text.Snapshot.ToString().Contains("class MarkerAttribute", StringComparison.Ordinal) == true,
                "the clicked attribute's declaration", TimeSpan.FromSeconds(10));

            // A library's member the compiled code links opens where Go to Declaration in C# opens it.
            Assert.Null(window.OpenFile(first));
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "Task.Yi");
            Ui.Run(window, AppActions.GoToDeclaration);
            Ui.WaitFor(() => window.EditorArea.Active is { } shown && !PathNames.Same(shown.Path, PathNames.Canonical(first)), "Go to Declaration of Task.Yield", Restore.Limit);
            (string Path, int Line) declared = (window.EditorArea.Active!.Path, window.EditorArea.CodeEditor.CaretPosition.Line);
            Assert.Null(window.OpenFile(first));
            Ui.WaitFor(() => Text().Contains("Yield()", StringComparison.Ordinal), "the file's low-level C# again");
            int yield = Text().IndexOf("Yield()", StringComparison.Ordinal) + 1;
            Assert.NotNull(output.LinkOn(yield));
            output.GoTo(output.Document.Snapshot.GetPosition(yield));
            Ui.Settle();
            Ui.Click(output, output.PointOf(yield + 1) + new Point(0, output.LineHeight / 2));
            Ui.WaitFor(() => window.EditorArea.Active is { } opened && !PathNames.Same(opened.Path, PathNames.Canonical(first)),
                "the clicked library member's declaration", TimeSpan.FromSeconds(10));
            Assert.True(PathNames.Same(window.EditorArea.Active!.Path, declared.Path) && window.EditorArea.CodeEditor.CaretPosition.Line == declared.Line,
                $"Task.Yield in the compiled code opened {window.EditorArea.Active.Path}:{window.EditorArea.CodeEditor.CaretPosition.Line + 1}, where Go to Declaration in C# "
                + $"opens {declared.Path}:{declared.Line + 1}: a library's code is reached two ways");

            Assert.Null(window.OpenFile(second));
            Ui.WaitFor(() => Text().Contains("OtherCount", StringComparison.Ordinal), "the second file's compiled output");
            Assert.DoesNotContain("CountAsync", Text(), StringComparison.Ordinal);

            string Text() => output.Document.Snapshot.ToString();
            string Highlight() => output.Highlights.Count == 1 ? Text().Substring(output.Highlights[0].Start, output.Highlights[0].Length) : string.Empty;
        }
        finally
        {
            window.Close();
            TestFolders.Delete(folder);
        }
    }

    /// <summary>A build's message naming a file but no place in it links the file, and opens it. A failed build's error reads
    /// whole in the Build window: its file named from the open folder, as is the project MSBuild names after it, its line
    /// wrapped where the window is narrower, its place still a link to the file, and the window standing at the line where
    /// the build first said it, the caret there, rather than at its summary, which says it again.</summary>
    private void A_build_message_naming_a_file_but_no_place_in_it_links_the_file_and_a_failed_builds_error_reads_whole_where_it_was_first_said()
    {
        const string Refused = "the orders cannot be built until every one of them names the shop it came from, the day it was taken and who took it";
        Write("src/Hello/Hello.csproj",
            $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n    <ImplicitUsings>enable</ImplicitUsings>\n  </PropertyGroup>\n" +
            "  <Target Name=\"Placeless\" BeforeTargets=\"CoreCompile\">\n" +
            "    <Warning File=\"Views/Tools Window.axaml\" Code=\"AVLN3001\" Text=\"XAML resource won't be reachable via runtime loader\" />\n" +
            "  </Target>\n</Project>\n");
        Write("src/Hello/Program.cs", $"#error {Refused}\nConsole.WriteLine(\"Hello\");\n");
        Write("src/Hello/Views/Tools Window.axaml", "<UserControl xmlns=\"https://github.com/avaloniaui\" />\n");
        string axaml = PathNames.Canonical(Path.Combine(Folder, "src", "Hello", "Views", "Tools Window.axaml"));
        MainWindow window = Open();
        Ui.Press(window, Ui.Shortcut(AppActions.Build));
        Ui.Settle();

        OutputView build = window.BottomPanel.Build;
        TextSnapshot text = build.Document.Snapshot;
        int line = Enumerable.Range(0, text.LineCount).FirstOrDefault(l => text.GetLineText(l).Contains(" : warning AVLN3001", StringComparison.Ordinal), -1);
        Assert.True(line >= 0, $"The Build window shows no warning about the file as a whole:\n{text}");
        string said = text.GetLineText(line);
        FoundLink link = Assert.Single(Ui.LinksIn(build.Links, said), l => l.Target is FileLink);
        Assert.True(link.Target is FileLink { Path: var linked, Position: var at } && PathNames.Same(linked, axaml) && at == default
            && said.Substring(link.Start, link.Length).EndsWith("Tools Window.axaml", StringComparison.Ordinal),
            $"The warning's file is linked as {said.Substring(link.Start, link.Length)} to {link.Target}, not as the file {axaml} as a whole, in: {said}");

        // The error, where the build first said it.
        CodeEditor editor = build.Editor;
        string program = PathNames.Canonical(Path.Combine(Folder, "src", "Hello", "Program.cs"));
        string shown = Path.Combine("src", "Hello", "Program.cs");
        int error = Enumerable.Range(0, text.LineCount).FirstOrDefault(l => text.GetLineText(l).Contains(": error CS1029", StringComparison.Ordinal), -1);
        Assert.True(error >= 0 && text.GetLineText(error) is { } failed && failed.TrimStart().StartsWith($"{shown}(1,", StringComparison.Ordinal) && failed.Contains(Refused, StringComparison.Ordinal)
            && failed.EndsWith($"[{Path.Combine("src", "Hello", "Hello.csproj")}]", StringComparison.Ordinal) && !failed.Contains(PathNames.Canonical(Folder), StringComparison.Ordinal),
            $"The build's error does not name its file and project from the open folder:\n{text}");
        string first = text.GetLineText(error);
        FoundLink place = Assert.Single(Ui.LinksIn(build.Links, first), l => l.Target is FileLink);
        Assert.True(place.Target is FileLink { Path: var placed, Position.Line: 0 } && PathNames.Same(placed, program)
            && first.Substring(place.Start, place.Length).StartsWith($"{shown}(1,", StringComparison.Ordinal),
            $"The error's place is linked as {first.Substring(place.Start, place.Length)} to {place.Target}, not to {program} at its first line, in: {first}");
        LineSpan span = text.GetLine(error);
        Assert.True(editor.CaretPosition.Line == error && editor.LinesShown.First <= error && error < editor.LinesShown.Last,
            $"The failed build's Build window stands at lines {editor.LinesShown.First} to {editor.LinesShown.Last}, its caret on line {editor.CaretPosition.Line}, "
            + $"not at line {error}, where the build first said its error:\n{text}");
        Assert.True(editor.PointOf(span.End).Y > editor.PointOf(span.Start).Y && editor.PointOf(span.End).X <= editor.Bounds.Width,
            $"The error's line runs past the Build window's edge ({editor.PointOf(span.End).X:0} of {editor.Bounds.Width:0}) where it should wrap: {first}");

        Click(window, build.Editor, text.GetLine(line).Start + link.Start + 1);
        Assert.True(window.EditorArea.Active?.Path is { } opened && PathNames.Same(opened, axaml),
            $"A click on the warning's file opened {window.EditorArea.Active?.Path ?? "nothing"}, not {axaml}");
        window.Close();
    }

    /// <summary>A program whose errors begin a line its output writes a whole line into before they end it, and whose output
    /// begins a line its errors write a whole line into: each stream's lines are heard whole, as dotnet watch's words are
    /// read whatever the program it runs writes between a word's start and its end.</summary>
    private void A_programs_output_and_errors_written_into_each_others_lines_are_heard_a_whole_line_of_each_stream_at_a_time(MainWindow window)
    {
        Write("src/Hello/Program.cs", """
            Console.Error.Write("dotnet watch : ");
            Thread.Sleep(300);
            Console.Out.WriteLine("the program's own line");
            Thread.Sleep(300);
            Console.Error.WriteLine("Waiting for changes");
            Console.Out.Write("output begun, ");
            Thread.Sleep(300);
            Console.Error.WriteLine("an error between");
            Thread.Sleep(300);
            Console.Out.WriteLine("output ended");

            """);
        List<string> heard = [];
        void OnLine(object? sender, string line) => heard.Add(line);
        window.Runner.Line += OnLine;
        try
        {
            window.Perform(AppActions.RunProgram);
            Ui.WaitFor(() => Output(window).Contains("Process finished", StringComparison.Ordinal), "the program to end", TimeSpan.FromMinutes(2));
            string[] written = ["dotnet watch", "the program's own line", "Waiting for changes", "output begun", "an error between", "output ended"];
            string[] lines = [.. heard.Where(line => written.Any(part => line.Contains(part, StringComparison.Ordinal)))];
            Assert.True(lines.SequenceEqual(["the program's own line", "dotnet watch : Waiting for changes", "an error between", "output begun, output ended"]),
                $"The lines heard are not each stream's own, so dotnet watch's word that it watches the program it started is missed when the program writes "
                + $"between its start and its end: [{string.Join(" | ", lines)}]");
        }
        finally
        {
            window.Runner.Line -= OnLine;
        }
    }

    /// <summary>A program whose errors begin a line its output writes a whole line into a moment before they end it, and
    /// whose output begins a line its errors write a whole line into, shows each line whole in the Run window; and its
    /// prompt, which ends with no line break, shows as written while it waits for its input (#2048).</summary>
    private void The_run_window_shows_each_streams_line_whole_whatever_the_other_writes_into_it_and_a_prompt_as_written(MainWindow window)
    {
        Write("src/Hello/Program.cs", """
            Console.Error.Write("dotnet watch : ");
            Console.Out.WriteLine("the program's own line");
            Thread.Sleep(20);
            Console.Error.WriteLine("Waiting for changes");
            Console.Out.Write("output begun, ");
            Console.Error.WriteLine("an error between");
            Thread.Sleep(20);
            Console.Out.WriteLine("output ended");
            Console.Out.Write("Name? ");
            string? name = Console.ReadLine();
            Console.Out.WriteLine($"Hello, {name}");

            """);
        OutputView run = window.BottomPanel.Run;
        try
        {
            window.Perform(AppActions.RunProgram);
            Ui.WaitFor(() => Output(window).EndsWith("Name? ", StringComparison.Ordinal), () => $"the program's prompt, with no line break after it, where the Run window shows:\n{Output(window)}",
                TimeSpan.FromMinutes(2));
            Assert.True(window.Runner.IsRunning, "The program ended before its prompt showed, where it waits for its input");
            string[] written = ["dotnet watch", "the program's own line", "Waiting for changes", "output begun", "an error between", "output ended", "Name?"];
            string[] lines = [.. Output(window).Split('\n').Where(line => written.Any(part => line.Contains(part, StringComparison.Ordinal)))];
            // Read apart, one stream's line may come before or after the other's written first; each stream's own order holds.
            string[] output = ["the program's own line", "output begun, output ended", "Name? "];
            string[] errors = ["dotnet watch : Waiting for changes", "an error between"];
            Assert.True(lines.Where(output.Contains).SequenceEqual(output) && lines.Where(errors.Contains).SequenceEqual(errors) && lines.Length == output.Length + errors.Length,
                $"The Run window shows a line of one stream inside the other's, as written between its two writes: [{string.Join(" | ", lines)}]");

            Ui.Click(run.Editor, settle: false);
            window.KeyTextInput("Ada");
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => Output(window).Contains("Process finished", StringComparison.Ordinal), "the program to read the line typed and end");
            Assert.Contains("Name? Ada\nHello, Ada\n", Output(window), StringComparison.Ordinal);
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning, "the run to end");
        }
    }

    /// <summary>Run starts a project's apphost, as dotnet run does, so what only it carries (a Windows app's manifest, its
    /// icon, its name) reaches the program, which runs on the .NET Passenger builds with, never one the apphost finds
    /// itself (#1416).</summary>
    private void Run_starts_the_projects_apphost_on_the_dotnet_passenger_builds_with(MainWindow window)
    {
        Write("src/Hello/Program.cs", $$"""
            Console.WriteLine($"started as {Path.GetFileNameWithoutExtension(Environment.ProcessPath)}");
            Console.WriteLine($"runtime from {Environment.GetEnvironmentVariable("{{RuntimeVariables.Root}}_" + System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString().ToUpperInvariant())}");

            """);
        window.Perform(AppActions.RunProgram);
        Ui.WaitFor(() => Output(window).Contains("Process finished", StringComparison.Ordinal), "the program to end", TimeSpan.FromMinutes(2));
        string output = Output(window);
        Assert.True(output.Contains("started as Hello", StringComparison.Ordinal) && output.Contains($"runtime from {Dotnet.Root()}", StringComparison.Ordinal),
            $"Run started the program other than through its apphost on Passenger's .NET ({Dotnet.Root()}), so an app's manifest is lost or it runs on "
            + $"another runtime: {output}");
    }

    /// <summary>A web project whose launchSettings.json holds an IIS Express profile alone runs as its own program, with no
    /// profile, as dotnet run does; its console says the profile was passed over and why, and the environment the app runs in,
    /// which the profile's variables would have named. With an ordinary profile beside it nothing is passed over: neither
    /// that profile's plan nor one made by hand with no profile says so (#3121).</summary>
    private void A_web_project_whose_only_launch_profile_cannot_run_here_says_so_as_it_runs_and_the_environment_it_runs_in(bool preRestored = false)
    {
        if (!preRestored)
        {
            Write("Sample.slnx", "<Solution>\n  <Project Path=\"src/Hello/Hello.csproj\" />\n  <Project Path=\"src/Site/Site.csproj\" />\n</Solution>\n");
            Write("src/Site/Site.csproj", TestProjects.Web("<ImplicitUsings>enable</ImplicitUsings>"));
            Restore.Run(Path.Combine(Folder, "src", "Site"));
        }
        Write("src/Site/Program.cs", "WebApplication app = WebApplication.Create(args);\nConsole.WriteLine($\"Environment: {app.Environment.EnvironmentName}\");\n");
        Write("src/Site/Properties/launchSettings.json", "{\n  \"iisSettings\": { \"iisExpress\": { \"applicationUrl\": \"http://localhost:51234\", \"sslPort\": 0 } },\n"
            + "  \"profiles\": {\n    \"IIS Express\": { \"commandName\": \"IISExpress\", \"environmentVariables\": { \"ASPNETCORE_ENVIRONMENT\": \"Development\" } }\n  }\n}\n");
        MainWindow window = Open();
        try
        {
            Assert.Equal(["Hello", "Site", "Site: IIS Express"], window.Configurations.Select(c => c.Name));
            Assert.True(window.SelectConfiguration("Site"));
            Ui.Launched(window, window.RunAsync(), "the site to start", TimeSpan.FromMinutes(2));
            Ui.WaitFor(() => Output(window).Contains("Process finished", StringComparison.Ordinal), "the site to end", TimeSpan.FromMinutes(2));
            string output = Output(window);
            // Passenger's own variables reach every run, so the environment is the one they name where they name one.
            (string environment, RunEnvironmentFrom from) = AspNetCoreVariables.RunEnvironment(_ => null, "Production");
            string passedOver = LaunchWords.ProfilePassedOver("Site", Words.Verbatim("IIS Express"), Words.Verbatim("Properties/launchSettings.json"), LaunchWords.IisExpressProfile).Shown;
            string runsIn = LaunchWords.RunsInEnvironment(from: from == RunEnvironmentFrom.Passenger ? "passenger" : "default", name: "Site", environment: Words.Verbatim(environment)).Shown;
            Assert.True(output.Contains($"Environment: {environment}", StringComparison.Ordinal), $"The site ran in another environment than {environment}: {output}");
            Assert.True(output.Contains(passedOver, StringComparison.Ordinal) && output.Contains(runsIn, StringComparison.Ordinal),
                $"The run did not say the IIS Express profile was passed over (\"{passedOver}\") and the environment it runs in (\"{runsIn}\"): {output}");

            Write("src/Site/Properties/launchSettings.json", "{\n  \"profiles\": {\n    \"IIS Express\": { \"commandName\": \"IISExpress\" },\n"
                + "    \"Kestrel\": { \"commandName\": \"Project\", \"environmentVariables\": { \"ASPNETCORE_ENVIRONMENT\": \"Development\" } }\n  }\n}\n");
            Ui.WaitFor(() => window.Configurations.Select(c => c.Name).SequenceEqual(["Hello", "Site: IIS Express", "Site: Kestrel"]),
                () => $"the Kestrel profile's configuration in place of the project's own, where the window has {string.Join(", ", window.Configurations.Select(c => c.Name))}");
            RunConfiguration byHand = new() { Name = "Site by hand", Project = Path.Combine(Folder, "src", "Site", "Site.csproj") };
            foreach (RunConfiguration beside in (RunConfiguration[])[window.Configurations.Single(c => c.Name == "Site: Kestrel"), byHand])
            {
                (LaunchPlan? plan, Words? problem) = Ui.Await(window.Builds.ResolvePlanAsync(beside, null), $"{beside.Name}'s plan", TimeSpan.FromMinutes(1));
                Assert.True(plan is { Notes.Count: 0 },
                    $"{beside.Name}, of a project with a profile that runs here, has no plan or says a profile was passed over: {problem?.English ?? string.Join("; ", plan!.Notes.Select(n => n.English))}");
            }
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning, "the site to stop");
            window.Close();
        }
    }

    /// <summary>A build's command line holds MSBuild's terminal logger switch only where the SDK the folder's dotnet names
    /// takes it: one before 8.0.100 (here a stand-in for the folder's dotnet --version, its project host loading this
    /// machine's SDK, which builds) refuses it as unknown (MSB1001), so its build leaves it out and keeps its other switches;
    /// this machine's SDK takes it, so its build turns the terminal logger off (#2946).</summary>
    private void A_builds_command_line_turns_the_terminal_logger_off_only_where_the_folders_SDK_takes_the_switch()
    {
        string folder = PathNames.Canonical(Folder);
        string standIn = TestFolders.StandIn(TestFolders.Create("sdk-"), "version", "echo 7.0.410", "echo 7.0.410");
        List<IReadOnlyList<string>> builds = [];
        EventHandler<ChildStart> started = (_, child) =>
        {
            if (child.Start is { ArgumentList: ["build", ..] } start)
            {
                lock (builds)
                {
                    builds.Add([.. start.ArgumentList]);
                }
            }
        };
        Func<string, ProcessStartInfo> question = Dotnet.SdkQuestion;
        // Named before the window opens, so the folder's project host is its own.
        Dotnet.SdkQuestion = at => PathNames.Same(PathNames.Canonical(at), folder) ? ChildProcesses.Command(standIn, [], at) : question(at);
        Dotnet.ForgetSdks();
        ChildProcesses.Started += started;
        MainWindow? window = null;
        try
        {
            window = Ui.OpenFolder(Folder, languageServer: false);
            IReadOnlyList<string> old = BuiltWith(window, builds, "the build of a folder whose dotnet names the SDK 7.0.410");
            Assert.True(!old.Contains("-tl:off") && old.Contains("-clp:NoSummary;ForceNoAlign"),
                $"The build of a folder whose dotnet names the SDK 7.0.410 ran as `dotnet {string.Join(' ', old)}`: with -tl:off, which MSBuild before 17.8 refuses as unknown, a folder whose global.json pins an SDK before 8.0.100 builds nothing, and without its console logger's switches every problem is said twice");

            Dotnet.SdkQuestion = question;
            Dotnet.ForgetSdks();
            IReadOnlyList<string> own = BuiltWith(window, builds, "the build of a folder on this machine's SDK");
            Assert.True(own.Contains("-tl:off"),
                $"The build of a folder on this machine's SDK ran as `dotnet {string.Join(' ', own)}`, without -tl:off, so where a person's environment turns MSBuild's terminal logger on its animation fills the Build window");
        }
        finally
        {
            ChildProcesses.Started -= started;
            Dotnet.SdkQuestion = question;
            Dotnet.ForgetSdks();
            window?.Close();
        }

        static IReadOnlyList<string> BuiltWith(MainWindow window, List<IReadOnlyList<string>> builds, string what)
        {
            int before;
            lock (builds)
            {
                before = builds.Count;
            }
            BuildOutcome built = Ui.Await(window.BuildAsync(), what, TimeSpan.FromMinutes(2));
            Assert.True(built.Succeeded, $"{what} ended {built.Status}: {built.Message.English}\n{string.Join("\n", built.Output)}");
            lock (builds)
            {
                Assert.True(builds.Count == before + 1, $"{what} ran {builds.Count - before} dotnet builds, not one, so its command line is not the one read");
                return builds[^1];
            }
        }
    }

    /// <summary>Choose and Run's keys list the folder's configurations, Edit Configurations last, and Enter on one chooses it
    /// and runs it; Choose and Debug's open its own list; Run Anything's double Ctrl takes a command line typed and runs it in
    /// a Terminal tab of the open folder, then offers it again, kept with the folder, Ctrl's double tap in that terminal
    /// opening it too, until the keymap's Delete forgets it, as its row says, where Backspace forgets nothing (#2314, #2388, #2910).</summary>
    private void Choose_and_Run_runs_the_configuration_chosen_and_Run_Anything_a_command_line_in_a_Terminal_tab_from_their_keys()
    {
        string settings = TestFolders.Create("state-");
        MainWindow window = Keeping(settings);
        try
        {
            Ui.WaitFor(() => window.Configurations.Any(c => c.Name == "Hello"), "Hello's run configuration");
            Ui.Run(window, AppActions.ChooseDebugConfiguration);
            Assert.True(window.Popup is RunOffersPopup { Title.English: "Choose and Debug" }, $"Choose and Debug's key opened {window.Popup?.GetType().Name ?? "nothing"}");
            Ui.Press(window, "ESCAPE");
            Ui.Run(window, AppActions.ChooseRunConfiguration);
            RunOffersPopup choose = Assert.IsType<RunOffersPopup>(window.Popup);
            Assert.True(choose.Rows.Select(r => r.Label.English).SequenceEqual([.. window.Configurations.Select(c => c.Name), "Edit Configurations…"]),
                $"Choose and Run listed [{string.Join(", ", choose.Rows.Select(r => r.Label))}], where it lists the configurations, Edit Configurations last");
            window.KeyTextInput("Hello");
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => Output(window).Contains("Process finished", StringComparison.Ordinal), "Hello to run and end", TimeSpan.FromMinutes(2));
            Assert.True(window.Configuration?.Name == "Hello" && Output(window).Contains("Hello from the run", StringComparison.Ordinal),
                $"Choose and Run on Hello did not run it, chosen: {window.Configuration?.Name}; {window.Status}\n{Output(window)}");

            Ui.Press(window, "control , control");
            RunOffersPopup anything = Assert.IsType<RunOffersPopup>(window.Popup);
            Assert.Equal("Run Anything", anything.Title.English);
            window.KeyTextInput("echo ran-from-anything");
            Assert.True(anything.Rows is [.., { Command: "echo ran-from-anything" }], $"Run Anything offered no command line for what was typed: [{string.Join(", ", anything.Rows.Select(r => r.Label))}]");
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => window.TerminalPanel.Active is { } shell && TerminalRig.Screen(shell).Split('\n').Any(l => l.Trim() == "ran-from-anything"),
                () => $"the command line to run in a Terminal tab: {(window.TerminalPanel.Active is { } shell ? TerminalRig.Screen(shell) : "no tab")}");
            // A lone Ctrl types nothing in the shell, so its double tap opens Run Anything from the terminal too.
            window.TerminalPanel.FocusView();
            Ui.Settle();
            Assert.True(window.TerminalPanel.View.IsFocused, "The terminal did not have the keys before Ctrl's double tap");
            Ui.Press(window, "control , control");
            Assert.Contains(Assert.IsType<RunOffersPopup>(window.Popup).Rows, r => r is { Command: "echo ran-from-anything", Detail: var detail }
                && detail.Shown == RunWords.RecentInTerminal(KeyWords.Of(AppActions.Keymap().ShortcutsFor(EditorActions.Delete)[0])).Shown);
            Ui.Press(window, "ESCAPE");
            window.Close();

            window = Keeping(settings);
            window.ExplorerView.FocusRows();
            Ui.Press(window, "control , control");
            Assert.True(window.Popup is RunOffersPopup { Rows: [.., { Command: "echo ran-from-anything" }] },
                "Run Anything offered no command line run before the folder opened again: it is not kept with the folder");
            // The keymap's Delete on it (⌘⌫ on a Mac), with nothing typed, forgets it, as the folder does; Backspace forgets nothing.
            RunOffersPopup kept = (RunOffersPopup)window.Popup!;
            for (int down = kept.Rows.ToList().FindIndex(r => r.Command == "echo ran-from-anything"); down > 0; down--)
            {
                Ui.Press(window, "DOWN");
            }
            Ui.Press(window, "BACK_SPACE");
            Assert.True(kept.Selected is { Command: "echo ran-from-anything" }, "Backspace with nothing typed forgot a command line run before");
            Ui.Press(window, AppActions.Keymap().ShortcutsFor(EditorActions.Delete)[^1].First.Notation());
            Assert.True(window.Popup == kept && kept.Rows.All(r => r.Command != "echo ran-from-anything"),
                $"The keymap's Delete on a command line run before left Run Anything offering [{string.Join(", ", kept.Rows.Select(r => r.Label))}]");
            Ui.Press(window, "ESCAPE");
            Ui.Press(window, "control , control");
            Assert.True(window.Popup is RunOffersPopup again && again.Rows.All(r => r.Command != "echo ran-from-anything"),
                "Run Anything offered a command line forgotten by Delete again");
            Ui.Press(window, "ESCAPE");
        }
        finally
        {
            window.Close();
            TestFolders.Delete(settings);
        }
    }

    /// <summary>A window on the solution that keeps the folder's state in its own state folder, as a person's does.</summary>
    private MainWindow Keeping(string settings)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(Folder);
        Ui.Settle();
        return window;
    }

    /// <summary>The Run console over three programs run one after another in one window: what is typed into it is the
    /// first one's input, Ctrl+D ending it; what the second writes to standard error alone is drawn in the error
    /// colour, whatever colour codes it writes, none of which shows even split between two reads, and the console's
    /// menu clears it with its colours; and the third's three megabytes keep to the console's buffer, its oldest lines
    /// dropped.</summary>
    private void The_run_console_takes_typed_input_never_shows_a_split_colour_code_colours_standard_error_clears_from_its_menu_and_keeps_riders_buffer()
    {
        Write("src/Hello/Program.cs",
            "Console.Write(\"Name? \");\nstring? name = Console.ReadLine();\nConsole.WriteLine($\"Hello, {name}\");\n"
            + "string rest = Console.In.ReadToEnd();\nConsole.WriteLine($\"then {rest.Length} more, and the end of its input\");\n");
        MainWindow window = Open();
        OutputView run = window.BottomPanel.Run;
        try
        {
            window.Perform(AppActions.RunProgram);
            WaitWatched(window, () => Output(window).Contains("Name? ", StringComparison.Ordinal), "the program to ask", TimeSpan.FromMinutes(2));
            Ui.Click(run.Editor, settle: false);
            window.KeyTextInput("Adx");
            Ui.Press(window, "BACK_SPACE");
            window.KeyTextInput("a");
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => Output(window).Contains("Hello, Ada\n", StringComparison.Ordinal), "the program to read the line typed");
            Assert.Contains("Name? Ada\nHello, Ada\n", Output(window), StringComparison.Ordinal);
            TextSnapshot text = run.Document.Snapshot;
            Passenger.Editor.SyntaxSpan typed = Assert.Single(run.Editor.Highlighter!.GetSpans(text, 0, text.Length), s => s.Kind == Passenger.Editor.TokenKind.UserInput);
            Assert.Equal("Ada", text.GetText(typed.Start, typed.Length));

            // Ctrl+D, Rider's Send EOF on every platform, sends what was typed and ends the input, which ends the program.
            window.KeyTextInput("ok");
            Ui.Press(window, "control D");
            Ui.WaitFor(() => Output(window).Contains("Process finished", StringComparison.Ordinal), "the program to end at the end of its input");
            Assert.Contains("ok^D\nthen 2 more, and the end of its input\n", Output(window), StringComparison.Ordinal);
            Assert.Contains("exit code 0", Output(window), StringComparison.Ordinal);

            // The first sequence straddles a read's end at 8,192 characters; the rest are cut by pauses in the writing.
            Write("src/Hello/Program.cs",
                "Console.Out.Write(new string('x', 8190) + \"\\u001b[32mgreen\\u001b[0m\\n\");\nConsole.Out.Flush();\n"
                + "Console.Out.Write(\"before \\u001b[3\");\nConsole.Out.Flush();\nThread.Sleep(500);\n"
                + "Console.Out.Write(\"1mred\\u001b[0m after\\r\");\nConsole.Out.Flush();\nThread.Sleep(300);\nConsole.Out.Write(\"\\n\");\nConsole.Out.Flush();\nThread.Sleep(300);\n"
                + "Console.Error.Write(\"\\u001b]0;a title\\u0007error \\u001b[1;3\");\nConsole.Error.Flush();\nThread.Sleep(300);\n"
                + "Console.Error.Write(\"1mbold\\u001b[0m\\n\");\nConsole.Error.Flush();\n");
            window.Perform(AppActions.RunProgram);
            Ui.WaitFor(() => Output(window).Contains("Process finished", StringComparison.Ordinal), "the program writing colour codes to finish", TimeSpan.FromMinutes(2));
            string output = Output(window);
            Assert.DoesNotContain("Name?", output, StringComparison.Ordinal);
            Assert.DoesNotContain("\u001b", output, StringComparison.Ordinal);
            Assert.DoesNotContain("[3", output, StringComparison.Ordinal);
            // A split code's second half before its words, never two letters the run's paths may hold.
            Assert.DoesNotContain("1mred", output, StringComparison.Ordinal);
            Assert.DoesNotContain("1mbold", output, StringComparison.Ordinal);
            Assert.DoesNotContain("\r", output, StringComparison.Ordinal);
            Assert.Contains(new string('x', 8190) + "green\n", output, StringComparison.Ordinal);
            Assert.Contains("\nbefore red after\n", output, StringComparison.Ordinal);
            text = run.Document.Snapshot;
            Passenger.Editor.IHighlighter colours = run.Editor.Highlighter!;
            // Each sequence read whole however it was split: green, red, and standard error's bold red in the error colour.
            IReadOnlyList<Passenger.Editor.SyntaxSpan> coloured = colours.GetSpans(text, 0, text.Length);
            Assert.Equal(["green", "red", "error ", "bold", "\n"], coloured.Select(s => text.GetText(s.Start, s.Length)));
            Assert.Equal(Passenger.Editor.TokenKind.ErrorOutput, coloured[2].Kind);
            Assert.Equal(Passenger.Editor.TokenKind.ErrorOutput, coloured[4].Kind);
            Assert.True(Passenger.Editor.TextLooks.TryGet(coloured[3].Kind, out Passenger.Editor.TextLook bold), $"The bold red is drawn as {coloured[3].Kind}");
            Assert.Equal(new Passenger.Editor.TextLook(Passenger.Editor.LookColour.Of(TokenKeys.Terminal_Ansi1), default, Passenger.Editor.LookStyle.Bold), bold);

            // On a row in view, the long first line wrapped above them.
            Ui.RightClick(run.Editor, run.Editor.PointOf(text.ToString().IndexOf("before red after", StringComparison.Ordinal) + 2) + new Avalonia.Vector(1, run.Editor.LineHeight / 2));
            ContextMenu menu = Assert.IsType<ContextMenu>(run.Menu);
            Assert.Equal(["Copy", "Select All", ActionTitles.ClearConsole.English], menu.Items.OfType<MenuItem>().Select(i => (string?)i.Header));
            Assert.False(menu.Items.OfType<MenuItem>().First().IsEnabled, "Copy is offered with nothing chosen");
            Ui.Choose(menu, ActionTitles.ClearConsole.English);
            menu.Close();
            text = run.Document.Snapshot;
            Assert.Equal(string.Empty, text.ToString());
            Assert.Empty(colours.GetSpans(text, 0, text.Length));

            // Three megabytes, two lines of it on standard error, each between pauses since the two streams' reads may cross.
            Write("src/Hello/Program.cs",
                "for (int i = 0; i < 50_000; i++)\n{\n    Console.WriteLine($\"line {i:D6} \" + new string('x', 52));\n"
                + "    if (i is 38_000 or 49_999)\n    {\n        Thread.Sleep(300);\n"
                + "        Console.Error.WriteLine($\"error {i:D6} \" + new string('e', 51));\n        Thread.Sleep(300);\n    }\n}\n");
            window.Perform(AppActions.RunProgram);
            Ui.WaitFor(() => Output(window).Contains("Process finished", StringComparison.Ordinal), "the program writing three megabytes to finish", TimeSpan.FromMinutes(2));
            text = run.Document.Snapshot;
            Assert.InRange(text.Length, 900 * 1024, OutputView.DefaultLimitKb * 1024);
            Assert.Matches(@"^line \d{6} x{52}$", text.GetLineText(0));
            Assert.DoesNotContain("line 000000 ", text.ToString(), StringComparison.Ordinal);
            Assert.Contains($"line 049999 {new string('x', 52)}\n", text.ToString(), StringComparison.Ordinal);
            IReadOnlyList<Passenger.Editor.SyntaxSpan> errors = colours.GetSpans(text, 0, text.Length);
            Assert.Equal([$"error 038000 {new string('e', 51)}\n", $"error 049999 {new string('e', 51)}\n"], errors.Select(e => text.GetText(e.Start, e.Length)));
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning, "the run to end");
            window.Close();
        }
    }

    /// <summary>A program run writes characters outside an English Windows' code page (an é, the narrow no-break space
    /// French groups digits with, a CJK letter), then a line in the system's own code page, as a program that writes its
    /// own way does there (Python, a C program), and reads a line typed in that code page, then one in UTF-8 after a line
    /// of UTF-8: the Run window shows each line as the program wrote it, and the program reads each as typed, on every
    /// system and in whatever code page this process has (a Chinese Windows' GBK too).</summary>
    private void A_programs_characters_outside_the_systems_code_page_reach_the_run_window_as_written_and_the_program_as_typed_in_the_encoding_it_last_wrote(MainWindow window)
    {
        // The system's code page as this process has it, which Passenger reads and writes in: elsewhere than Windows, UTF-8.
        System.Text.Encoding system = System.Text.CodePagesEncodingProvider.Instance.GetEncoding(0) ?? System.Text.Encoding.UTF8;
        Write("src/Hello/Program.cs",
            "Console.WriteLine(\"caf\\u00e9 1\\u202f234,5 \\u6f22\");\n"
            + "System.Text.Encoding.RegisterProvider(System.Text.CodePagesEncodingProvider.Instance);\n"
            + $"System.Text.Encoding system = System.Text.Encoding.GetEncoding({system.CodePage});\n"
            + "Stream input = Console.OpenStandardInput();\n"
            + "string Typed(System.Text.Encoding encoding)\n{\n    List<byte> line = [];\n"
            + "    for (int b = input.ReadByte(); b is not (-1 or '\\n'); b = input.ReadByte())\n    {\n        line.Add((byte)b);\n    }\n"
            + "    string typed = encoding.GetString([.. line]).TrimEnd('\\r');\n"
            + "    return $\"read {typed} as {string.Join(' ', typed.Select(c => ((int)c).ToString(\"x4\")))}\";\n}\n"
            + "Console.OpenStandardOutput().Write(system.GetBytes(\"code page caf\\u00e9 \\u4e2d\\u6587\\n\"));\n"
            + "Console.WriteLine(Typed(system));\n"
            + "Console.WriteLine(\"UTF-8 caf\\u00e9 \\u6f22\");\n"
            + "Console.WriteLine(Typed(System.Text.Encoding.UTF8));\n");
        // What the code page holds of each line, as the program writes or reads it there.
        string Held(string text) => system.GetString(system.GetBytes(text));
        static string Codes(string text) => string.Join(' ', text.Select(c => ((int)c).ToString("x4", System.Globalization.CultureInfo.InvariantCulture)));
        try
        {
            window.Perform(AppActions.RunProgram);
            Ui.WaitFor(() => Output(window).Contains("code page", StringComparison.Ordinal), "the program to write its lines", TimeSpan.FromMinutes(2));
            Assert.True(Output(window).Contains("caf\u00e9 1\u202f234,5 \u6f22\n", StringComparison.Ordinal),
                $"The program wrote caf\u00e9 1\u202f234,5 \u6f22 but the Run window shows something else:\n{Output(window)}");
            string inCodePage = Held("code page caf\u00e9 \u4e2d\u6587\n");
            Assert.True(Output(window).Contains(inCodePage, StringComparison.Ordinal),
                $"The program wrote {inCodePage.TrimEnd()} in the system's code page ({system.WebName}) but the Run window shows something else:\n{Output(window)}");
            Ui.Click(window.BottomPanel.Run.Editor, settle: false);
            window.KeyTextInput("na\u00efve \u6f22");
            Ui.Press(window, "ENTER");
            string typed = Held("na\u00efve \u6f22");
            Ui.WaitFor(() => Output(window).Contains("read ", StringComparison.Ordinal), "the program to read the line typed in its code page");
            Assert.True(Output(window).Contains($"read {typed} as {Codes(typed)}\n", StringComparison.Ordinal),
                $"na\u00efve \u6f22 was typed after the program wrote in {system.WebName}, which it reads in, but it read something else:\n{Output(window)}");
            Ui.WaitFor(() => Output(window).Contains("UTF-8 caf\u00e9 \u6f22\n", StringComparison.Ordinal), "the program to write a line in UTF-8");
            window.KeyTextInput("na\u00efve \u6f22");
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => Output(window).Contains("Process finished", StringComparison.Ordinal), "the program to read the line typed in UTF-8 and end");
            Assert.True(Output(window).Contains("read na\u00efve \u6f22 as 006e 0061 00ef 0076 0065 0020 6f22\n", StringComparison.Ordinal),
                $"na\u00efve \u6f22 was typed after the program wrote in UTF-8, which it reads in, but it read something else:\n{Output(window)}");
        }
        finally
        {
            window.Perform(AppActions.Stop);
            Ui.WaitFor(() => !window.Runner.IsRunning, "the run to end");
        }
    }

    /// <summary>What a program writes in the Run window links where it points: an address opens in the browser, a message
    /// naming a file of its project in a compiler's shape opens that file (a relative path the project's, though the run's
    /// working folder is its output folder), and the stack trace of what it threw has each frame's file and line a link.</summary>
    private void An_address_a_message_naming_a_file_and_a_stack_trace_a_program_writes_are_links_where_they_point()
    {
        Write("src/Hello/Program.cs", "Console.WriteLine(\"The orders are documented at https://example.com/orders/help?topic=load.\");\n"
            + "Console.WriteLine(\"Program.cs(2,9): warning ORD001: the orders were checked by the program\");\nOrders.Load(\"orders.json\");\n\nstatic class Orders\n{\n"
            + "    public static void Load(string file)\n    {\n        Parse(file);\n    }\n\n"
            + "    private static void Parse(string file) =>\n        throw new InvalidOperationException($\"No orders in {file}\");\n}\n");
        // No solution at the top, as in many repositories: Run runs src/Hello/Hello.csproj.
        File.Delete(Path.Combine(Folder, "Sample.slnx"));
        MainWindow window = Open();
        Assert.Equal(["Hello"], window.Configurations.Select(c => c.Name));
        string output = RunToEnd(window);
        Assert.Contains("The orders are documented", output, StringComparison.Ordinal);
        OutputView run = window.BottomPanel.Run;
        Click(window, run.Editor, output.IndexOf("example.com", StringComparison.Ordinal));
        Assert.Equal(["https://example.com/orders/help?topic=load"], window.Browsed.Select(u => u.AbsoluteUri));
        Assert.Null(window.EditorArea.Active);
        Click(window, run.Editor, output.IndexOf("Program.cs(2,9)", StringComparison.Ordinal) + 2);
        Assert.Equal(PathNames.Canonical(Path.Combine(Folder, "src", "Hello", "Program.cs")), window.EditorArea.Active?.Path);
        Assert.Equal(new TextPosition(1, 8), window.EditorArea.CodeEditor.CaretPosition);
        Assert.Single(window.Browsed);

        string frame = output.Split('\n').FirstOrDefault(l => l.Contains("at Orders.Load(", StringComparison.Ordinal)) ?? string.Empty;
        Assert.True(frame.EndsWith("Program.cs:line 9", StringComparison.Ordinal), $"The run's output has no frame of Load at its line:\n{output}");
        int start = output.IndexOf(frame, StringComparison.Ordinal);
        string place = frame[(frame.IndexOf(" in ", StringComparison.Ordinal) + 4)..];
        int link = start + frame.Length - place.Length;

        Rest(run.Editor, start + frame.IndexOf("Orders.Load", StringComparison.Ordinal));
        Assert.Null(run.Editor.HoveredLink);
        Rest(run.Editor, link + 3);
        TextLink hovered = run.Editor.HoveredLink ?? throw new Xunit.Sdk.XunitException($"The pointer rests on the frame's file but nothing is underlined:\n{frame}");
        Assert.Equal(place, run.Document.Snapshot.GetText(hovered.Range.Start, hovered.Range.Length));
        Assert.Contains(run.Editor.Highlighter!.GetSpans(run.Document.Snapshot, start, frame.Length), span => span.Kind == TokenKind.Link && span.Start == link && span.Length == place.Length);

        Click(window, run.Editor, link + 3);
        Assert.Equal(PathNames.Canonical(Path.Combine(Folder, "src", "Hello", "Program.cs")), window.EditorArea.Active?.Path);
        Assert.Equal(new TextPosition(8, 0), window.EditorArea.CodeEditor.CaretPosition);
        Assert.True(window.EditorArea.CodeEditor.IsFocused, "The frame's file opened, but the keys stayed in the Run window");
        window.Close();
    }

    /// <summary>The pointer brought to rest on a character of a console.</summary>
    private static void Rest(CodeEditor editor, int offset)
    {
        Ui.RestOn(editor, offset);
        Ui.Settle();
    }

    /// <summary>A program that runs until it is ended: the Run window's Rerun while it runs stops it and runs it again, and the
    /// one run again, still running when the window closes, ends with it.</summary>
    private void The_run_windows_rerun_while_the_program_runs_stops_it_and_runs_it_again_and_a_program_still_running_ends_with_the_window()
    {
        string runs = Path.Combine(Folder, "program.pids");
        string started = Path.Combine(Folder, "program.pid");
        Write("src/Hello/Program.cs", $"File.WriteAllText(@\"{started}\", Environment.ProcessId.ToString());\n"
            + $"File.AppendAllText(@\"{runs}\", Environment.ProcessId + \"\\n\");\nThread.Sleep(Timeout.Infinite);\n");
        MainWindow window = Open();
        bool ending = false;
        try
        {
            window.Perform(AppActions.RunProgram);
            Ui.WaitFor(() => Runs(runs).Length == 1, "the program to start", TimeSpan.FromMinutes(2));
            int first = Runs(runs)[0];

            Button rerun = window.BottomPanel.Run.GetVisualDescendants().OfType<Button>().Single(b => ToolTip.GetTip(b) is string tip && tip.StartsWith("Rerun", StringComparison.Ordinal));
            Assert.True(rerun.IsEffectivelyEnabled, "The Run window's Rerun is greyed while its program runs");
            Ui.Click(rerun, settle: false);
            Ui.WaitFor(() => Runs(runs).Length == 2, "the program to run again", TimeSpan.FromMinutes(2));
            Assert.True(Processes.Gone(first), $"Rerun left the first run going: {Processes.Describe(first)}");
            Assert.True(window.IsRunning, "The program Rerun started again is not running");

            ending = true;
            AssertEndsWithTheWindow(window, started, "the program Run started again");
        }
        finally
        {
            if (!ending)
            {
                window.Close();
            }
        }

        static int[] Runs(string file) => File.Exists(file)
            ? [.. Ui.Shared(file).Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse)]
            : [];
    }

    /// <summary>A program Run built, built again by a dotnet build typed in the Terminal window, still starts with no
    /// build before it, though Passenger was started from a shell whose PWD names the folder through a link: the
    /// terminal's shell is told its folder by its real path, as the IDE's builds name it, since a build through another
    /// spelling of a project's path deletes what the IDE's build wrote and it did not (IncrementalClean),
    /// runtimeconfig.json and deps.json among them.</summary>
    private void A_program_run_built_and_built_again_in_the_terminal_starts_with_no_build_before_it()
    {
        string folder = Folder;
        // Windows' shells read no PWD.
        string? linked = OperatingSystem.IsWindows() ? null : Path.Combine(TestFolders.Create("build-link-"), "Sample");
        if (linked is not null)
        {
            TestFolders.LinkFolder(linked, PathNames.Canonical(folder));
        }
        MainWindow window = Open();
        try
        {
            Ui.Launched(window, window.RunAsync(), "the run built before it", TimeSpan.FromMinutes(2));
            Assert.Contains("Hello from the run", Ended(window), StringComparison.Ordinal);

            window.TerminalPanel.Shell = OperatingSystem.IsWindows() ? ("cmd.exe", []) : ("/bin/sh", []);
            string? pwd = Environment.GetEnvironmentVariable("PWD");
            Environment.SetEnvironmentVariable("PWD", linked ?? pwd);
            try
            {
                Ui.Run(window, AppActions.ShowTerminal);
                Ui.WaitFor(() => window.TerminalPanel.Active is { IsRunning: true }, "the shell to start");
            }
            finally
            {
                Environment.SetEnvironmentVariable("PWD", pwd);
            }
            Passenger.Terminal.TerminalSession shell = window.TerminalPanel.Active!;
            Ui.WaitFor(() => window.TerminalPanel.View.IsFocused, "the keys to go to the terminal");
            // Its nodes end with it: what it writes is the same, and nothing of it outlives the test.
            window.KeyTextInput($"\"{Dotnet.Host()}\" build -nodeReuse:false && echo built-0 || echo built-1");
            Ui.Press(window, "ENTER");
            try
            {
                Ui.WaitFor(() => Said(shell) is not null, "the terminal's build to end", TimeSpan.FromMinutes(3));
            }
            catch (TimeoutException waited)
            {
                throw new TimeoutException($"{waited.Message}. The terminal shows:\n{TerminalRig.Screen(shell)}", waited);
            }
            Assert.True(Said(shell) == "built-0", $"The build typed in the terminal failed:\n{TerminalRig.Screen(shell)}");

            RunConfigurationsDialog dialog = DialogButtonsTests.Check(window.ShowRunConfigurations());
            dialog.BuildBox.IsChecked = false;
            Ui.Settle();
            Ui.Click(dialog.OkButton);
            Assert.False(window.Configuration?.BuildBeforeLaunch, "Edit Configurations kept Hello's build before launch");
            Ui.Launched(window, window.RunAsync(), "the run with no build before it");
            string output = Ended(window);
            Assert.True(output.Contains("Hello from the run", StringComparison.Ordinal) && output.Contains("Process finished with exit code 0.", StringComparison.Ordinal),
                $"After a build in the terminal, Hello did not start as the IDE's build left it:\n{output}");
        }
        finally
        {
            window.Close();
        }

        static string? Said(Passenger.Terminal.TerminalSession shell) =>
            TerminalRig.Screen(shell).Split('\n').Select(line => line.Trim()).LastOrDefault(line => line is "built-0" or "built-1");
    }

    private static string RunToEnd(MainWindow window)
    {
        if (!window.Runner.IsRunning)
        {
            Ui.Press(window, Ui.Shortcut(AppActions.RunProgram));
        }
        return Ended(window);
    }
}
