using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Input.TextInput;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Docking;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Terminal;
using Passenger.Text;
using static Passenger.Tests.TerminalRig;

namespace Passenger.Tests;

/// <summary>What runs in the Terminal: a run configuration's program in a tab of its own, which reads what is typed
/// there and draws as it likes, and which Stop ends with all it started; no program but a terminal's own holding its
/// pseudo-terminal; and the links in what programs print.</summary>
[AboutMacOS]
public sealed class TerminalRunTests
{
    /// <summary>A program run in the terminal reads a key and a line typed there and draws in colour where it puts the
    /// cursor, one needing a terminal in the Run window is offered one, Stop ends it with what it started, a variable
    /// the run takes away never reaches it, and a line it writes as it ends at once is on its tab every run.</summary>
    [AvaloniaFact]
    public void A_program_run_in_the_terminal_reads_what_is_typed_shows_all_it_wrote_and_ends_with_what_it_started()
    {
        Flow.StepApart<TerminalRunTests>("a program run in the terminal reads a key and a line typed there and draws in colour where it puts the cursor", t => t.A_program_run_in_the_terminal_reads_a_key_and_a_line_typed_there_and_draws_in_colour_where_it_puts_the_cursor());
        Flow.StepApart<TerminalRunTests>("a program run in the terminal with Hot Reload reads what is typed there and takes an edit applied meanwhile", t => t.A_program_run_in_the_terminal_with_Hot_Reload_reads_what_is_typed_there_and_takes_an_edit_applied_meanwhile());
        Flow.StepApart<TerminalRunTests>("a program needing a terminal in the Run window is offered one and reads a key there", t => t.A_program_needing_a_terminal_in_the_Run_window_is_offered_one_and_reads_a_key_there());
        Flow.StepApart<TerminalRunTests>("stop ends a program running in the terminal and what it started", t => t.Stop_ends_a_program_running_in_the_terminal_and_what_it_started());
        Flow.StepApart<TerminalRunTests>("a variable a run in the terminal takes away never reaches its program", t => t.A_variable_a_run_in_the_terminal_takes_away_never_reaches_its_program());
        Flow.StepApart<TerminalRunTests>("a program that writes a line and ends at once has it on its tab every run", t => t.A_program_that_writes_a_line_and_ends_at_once_has_it_on_its_tab_every_run());
        Flow.StepApart<TerminalRunTests>("a .NET program a command in the terminal starts apart leaves no socket or pipe once another kills it", t => t.A_dotnet_program_a_command_in_the_terminal_starts_apart_leaves_no_socket_or_pipe_once_another_kills_it());
    }

    /// <summary>#2111: a .NET program that a command typed in the terminal starts apart, in a session of its own with a
    /// temporary folder of its own, as `aspire run`'s orchestrator runs the dashboard, and that another program kills after
    /// it ran a while, leaves no socket or pipe of its runtime: the shell carries Passenger's lineage, by which the program
    /// is found wherever its TMPDIR puts them, though a wrapper with a temporary folder of its own ran a while in its process
    /// before it exec'd the program (#2815).</summary>
    private void A_dotnet_program_a_command_in_the_terminal_starts_apart_leaves_no_socket_or_pipe_once_another_kills_it()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows' runtime pipes go with their process");
        InFolder("terminal-apart-", folder =>
        {
            string own = Directory.CreateDirectory(Path.Combine(TestRun.Temporary, "own")).FullName;
            try
            {
                // Its parent ends at once; its child, in a session of its own holding none of its pipes, writes its id, waits, then execs the program with a TMPDIR not its own.
                string apart = TestFolders.Write(folder, "apart.pl", "use POSIX;\nexit if fork;\nPOSIX::setsid();\n"
                    + "open(STDIN, '<', '/dev/null'); open(STDOUT, '>', '/dev/null'); open(STDERR, '>', '/dev/null');\n"
                    + "my ($to, $own) = (shift, shift);\nopen(my $f, '>', \"$to.new\") or die;\nprint $f $$;\nclose $f;\nrename(\"$to.new\", $to) or die;\n"
                    + "sleep 3;\n$ENV{TMPDIR} = $own;\nexec @ARGV or die;\n");
                string written = Path.Combine(folder, "id");
                (MainWindow window, TerminalSession shell) = Open(folder);
                Run(window, $"perl '{apart}' '{written}' '{own}' '{Debugging.Helpers.Debuggees.Apphost("LoopingConsoleApp")}' asleep");
                Ui.WaitFor(() => File.Exists(written), "the program the command started apart to write its id");
                OwnProcess program = OwnProcess.Of(int.Parse(File.ReadAllText(written), CultureInfo.InvariantCulture));
                // Read first as the wrapper, whose environment names another folder or none, then as the program it execs.
                RuntimeFiles? read = null;
                Ui.WaitFor(() => (read = RuntimeFiles.Of(program.Id)) is { } now && File.Exists(now.Socket),
                    () => $"the program's runtime to make its socket where its environment names it, not {read?.Socket ?? "nowhere"}");
                RuntimeFiles files = read!;
                Assert.True(Path.GetDirectoryName(files.Socket) == own, $"The program's runtime keeps its files in {Path.GetDirectoryName(files.Socket)}, not the temporary folder of its own {own}");
                Ui.Hold(TimeSpan.FromSeconds(3), "the program running apart a while, as a dashboard runs while its AppHost does");

                program.Kill(alone: true, waited: true);
                Ui.WaitFor(() => !files.Paths.Any(File.Exists), () => $"the files of the program started apart and killed by another to go; [{string.Join(", ", files.Paths.Where(File.Exists))}] are left");
                window.Close();
            }
            finally
            {
                Directory.Delete(own, recursive: true);
            }
        });
    }

    /// <summary>On a Unix pseudo-terminal a program's reset gives the cursor back the shape the person set, and nothing
    /// run in one terminal or started by the IDE can type into another.</summary>
    [AvaloniaFact]
    public void On_a_Unix_terminal_a_programs_reset_restores_the_cursor_and_nothing_types_into_another_terminal()
    {
        Flow.StepApart<TerminalRunTests>("a program's reset gives back the cursor shape the person set", t => t.Programs_override_the_configured_cursor_and_reset_restores_it("\\033[0 q"));
        Flow.StepApart<TerminalRunTests>("nothing run in one terminal or started by the IDE can type into another terminal", t => t.Nothing_run_in_one_terminal_or_started_by_the_IDE_can_type_into_another_terminal());
    }

    /// <summary>An address or a file's path in the terminal opens with a click, and words a program links (OSC 8) are a
    /// link a click opens: a web address in the browser, a file only on this machine, the disk asked only on the click,
    /// what it opens told from its address alone, and a path naming another machine never asked of the disk, in the
    /// terminal or a console.</summary>
    [AvaloniaFact]
    public void Links_in_the_terminal_open_what_they_name_and_never_ask_another_machine_of_the_disk()
    {
        Flow.StepApart<TerminalRunTests>("an address in the terminal opens with a click or cmd click and a file's path with cmd click", t => t.An_address_in_the_terminal_opens_with_a_click_or_cmd_click_and_a_files_path_with_cmd_click(false));
        Flow.StepApart<TerminalRunTests>("words a program links to a web address are a link a click opens", t => t.Words_a_program_links_to_a_web_address_are_a_link_a_click_opens());
        Flow.StepApart<TerminalRunTests>("words a program links to a file are a link only on this machine and a click asks the disk", t => t.Words_a_program_links_to_a_file_are_a_link_only_on_this_machine_and_a_click_asks_the_disk());
        Flow.StepApart<TerminalRunTests>("what a program's link opens is told from its address alone", t => t.What_a_programs_link_opens_is_told_from_its_address_alone());
        Flow.StepApart<TerminalRunTests>("a link to a file's lines opens at the first with the rest in view and marked", t => t.A_link_to_a_files_lines_opens_at_the_first_with_the_rest_in_view_and_marked());
        Flow.StepApart<TerminalRunTests>("a path naming another machine in the terminal or a console is never asked of the disk", t => t.A_path_naming_another_machine_in_the_terminal_or_a_console_is_never_asked_of_the_disk());
        Flow.StepApart<TerminalRunTests>("a relative path printed while ssh runs in front of the shell is no link until the shell is back", t => t.A_relative_path_printed_while_ssh_runs_in_front_of_the_shell_is_no_link_until_the_shell_is_back());
    }

    /// <summary>A relative path printed while ssh or a container tool's exec runs in front of the shell is the other machine's:
    /// no link while it runs, and one again once the shell is back in front, whatever folder the server said and with nothing
    /// drawn or pointed at since, in a shell marking its prompts as its own (zsh, bash, cmd) and one marking none (sh); a
    /// program of this machine run next leaves it a link (#3207). The stand-ins wait on the terminal under the other's name:
    /// cat on macOS and sh on Linux, linked, ended by Ctrl+D; on Windows sort copied as ssh.exe and docker.exe, by Ctrl+Z.</summary>
    private void A_relative_path_printed_while_ssh_runs_in_front_of_the_shell_is_no_link_until_the_shell_is_back()
    {
        (string Program, string[] Arguments)[] shells = OperatingSystem.IsWindows() ? [("cmd.exe", [])]
            : [("/bin/sh", []), OperatingSystem.IsMacOS() ? ("/bin/zsh", []) : ("/bin/bash", ["--noprofile", "--norc"])];
        foreach ((string program, string[] arguments) in shells)
        {
            InFolder(folder =>
            {
                TestFolders.Write(folder, "src/Program.cs", "class Program\n{\n}\n");
                string bin = Directory.CreateDirectory(Path.Combine(folder, "bin")).FullName;
                foreach (string name in (string[])["ssh", "docker"])
                {
                    if (OperatingSystem.IsWindows())
                    {
                        File.Copy(Path.Combine(Environment.SystemDirectory, "sort.exe"), Path.Combine(bin, name + ".exe"));
                    }
                    else
                    {
                        // Linux's coreutils may be one program that refuses to run by another name (Ubuntu's from 26.04).
                        File.CreateSymbolicLink(Path.Combine(bin, name), OperatingSystem.IsMacOS() ? "/bin/cat" : "/bin/sh");
                    }
                }
                (MainWindow window, TerminalSession shell) = Open(folder, program, arguments);
                TerminalView view = window.TerminalPanel.View;
                RawInputModifiers command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
                string end = OperatingSystem.IsWindows() ? "\u001a\r" : "\u0004";
                long line = -1;
                // Printed anew, the path is in sight whatever was drawn since, and pointed at where it now stands.
                void Print()
                {
                    long before = line;
                    Run(window, "echo src/Program.cs:2");
                    Ui.WaitFor(() => (line = WaitForLine(shell, l => l.TrimEnd() == "src/Program.cs:2", "the path printed")) > before, "the path printed anew");
                    WaitForPromptBelow(window, shell, "src/Program.cs:2");
                    Ui.WaitFor(Linked, () => $"the path printed by this machine's {program} to be a link. The terminal shows:\n{Screen(shell)}");
                }
                bool Linked()
                {
                    window.MouseMove(view.TranslatePoint(view.PointOf(line, 3), window)!.Value, command);
                    Ui.Settle();
                    return view.HoveredLink is not null;
                }
                bool Looked() => window.TerminalLinks!.Folders().Count > 0;
                Print();
                Assert.True(shell.Screen.AtOwnPrompt == (program != "/bin/sh"), $"{program}'s prompt was {(shell.Screen.AtOwnPrompt ? "" : "not ")}marked as this machine's own");

                Run(window, OperatingSystem.IsWindows() ? "bin\\ssh.exe" : "./bin/ssh");
                Ui.WaitFor(() => !Linked(), () => $"the path to be no link while ssh runs in front of {program}, as the other machine's; the system says the shell"
                    + $" has the terminal: {DotnetProcesses.ShellInFront(shell.ProcessId!.Value)?.ToString() ?? "unsaid"},"
                    + $" a shell elsewhere in front: {DotnetProcesses.ElsewhereInFront(shell.ProcessId!.Value)?.ToString() ?? "unsaid"}. The terminal shows:\n{Screen(shell)}");
                Ui.Hold(TimeSpan.FromMilliseconds(1500), "ssh running past the next look, which must still find it in front");
                Assert.False(Linked(), $"The path became a link again while ssh still ran in front of {program}");
                if (!OperatingSystem.IsWindows())
                {
                    // The server says its folder, through cat as its line written back, through sh as its printf.
                    const string Far = "]7;file://far-server.example.com/home/shop";
                    if (OperatingSystem.IsMacOS())
                    {
                        shell.Write($"\u001b{Far}\u0007\r");
                    }
                    else
                    {
                        Run(window, $"printf '\\033{Far}\\007'");
                    }
                    Ui.WaitFor(() => shell.Screen.IsElsewhere, () => $"the folder the server said through ssh to be taken as another machine's. The terminal shows:\n{Screen(shell)}");
                }

                shell.Write(end);
                Ui.WaitFor(Looked, () => $"this machine's folders to be looked in again once {program} is back in front of ssh, nothing drawn or pointed at since:"
                    + $" a relative path stays no link until a key is pressed. The terminal shows:\n{Screen(shell)}");
                Ui.WaitFor(Linked, $"the path to be a link again once {program} is back in front");
                // Windows' own by its path: Git's, first on the PATH under its bash, ends its input by Ctrl+D and takes no Ctrl+Z.
                Run(window, OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, "sort.exe") : "cat");
                Assert.True(Looked(), $"A program of this machine run in {program} after ssh was taken for ssh still in front, so the paths it prints are no links");
                Ui.WaitFor(() => window.TerminalPanel.Programs.Count == 1, () => $"this machine's program to run in {program}, where the terminal's programs are [{string.Join(", ", window.TerminalPanel.Programs)}]. The terminal shows:\n{Screen(shell)}");
                if (OperatingSystem.IsWindows())
                {
                    // As a person ends it, by the keys the terminal sends on.
                    Ui.Press(window, "control Z");
                    Ui.Press(window, "ENTER");
                }
                else
                {
                    shell.Write(end);
                }
                Ui.WaitFor(() => shell.Screen.CursorColumn > 0 && DotnetProcesses.ShellInFront(shell.ProcessId!.Value) == true, () => $"{program} back in front of this machine's program,"
                    + $" once its input ended; the terminal's programs are [{string.Join(", ", window.TerminalPanel.Programs)}], and the system says the shell has the terminal:"
                    + $" {DotnetProcesses.ShellInFront(shell.ProcessId!.Value)?.ToString() ?? "unsaid"}. It was sent {(OperatingSystem.IsWindows() ? "Ctrl+Z and Enter" : "Ctrl+D")}, and the PATH's own sort is"
                    + $" {Programs.OnPath("sort") ?? "none"}. The terminal shows:\n{string.Join('\n', Screen(shell).Split('\n').Where(l => l.Length > 0))}");

                // A container tool's exec is told by its arguments, read from the system on each.
                Print();
                Run(window, OperatingSystem.IsWindows() ? "bin\\docker.exe /o exec" : OperatingSystem.IsMacOS() ? "./bin/docker - exec" : "./bin/docker -s exec");
                Ui.WaitFor(() => !Linked(), () => $"the path to be no link while docker exec runs in front of {program}, as the container's; the system says"
                    + $" a shell elsewhere in front: {DotnetProcesses.ElsewhereInFront(shell.ProcessId!.Value)?.ToString() ?? "unsaid"}. The terminal shows:\n{Screen(shell)}");
                shell.Write(end);
                Ui.WaitFor(Linked, () => $"the path to be a link again once {program} is back in front of docker exec. The terminal shows:\n{Screen(shell)}");
                window.Close();
            });
        }
    }

    private void Programs_override_the_configured_cursor_and_reset_restores_it(string reset)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The program's cursor requests are written by sh's printf, which cmd.exe has none of");
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession shell) = Open(folder, "/bin/sh");
            SettingsDialog dialog = SettingsTests.TerminalDialog(window);
            Assert.Contains("Cursor style", dialog.Shown);
            ComboBox style = SettingsTests.Editor<ComboBox>(dialog, "Cursor style");
            style.SelectedIndex = 2;
            dialog.Ok();
            Ui.Settle();
            window.TerminalPanel.FocusView();
            Ui.Settle();
            TerminalView view = window.TerminalPanel.View;
            Color background = ((ISolidColorBrush)view.FindResource(window.ActualThemeVariant, TokenKeys.Terminal_Background)!).Color;
            Assert.Equal(background, Ui.Pixel(window, CursorCentre(window)));
            Run(window, $"printf '\\033[2 q'; read x; printf '{reset}'");
            WaitForScreen(window, shell, s => s.CursorColumn == 0 && s.RequestedCursorShape == CursorShape.Block, "the program waiting with its block cursor");
            Assert.NotEqual(background, Ui.Pixel(window, CursorCentre(window)));
            Ui.Press(window, "ENTER");
            WaitForScreen(window, shell, s => s.CursorColumn > 0, "the prompt after the program resets the terminal");
            Assert.Equal(background, Ui.Pixel(window, CursorCentre(window)));
            window.Close();
        });
    }

    /// <summary>A terminal's pseudo-terminal is its own: neither the shell of a terminal opened after it nor a program the
    /// IDE starts after it holds it, so nothing run there can type a command into it. Each writes a command into every
    /// descriptor it holds that is a terminal (through bash, which takes a descriptor above 9 where dash takes none); a
    /// command typed into each terminal afterwards, which its shell reads after all written to it before, shows that
    /// neither ran.</summary>
    private void Nothing_run_in_one_terminal_or_started_by_the_IDE_can_type_into_another_terminal()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "What types into the descriptors it holds is bash, writing to Unix ones");
        InFolder("terminal-own-", folder =>
        {
            MainWindow? window = null;
            try
            {
                (window, TerminalSession first) = Open(folder, "/bin/bash", "--norc", "--noprofile");
                window.Perform(AppActions.NewTerminalSession);
                Ui.WaitFor(() => window.TerminalPanel.Active is { IsRunning: true } active && active != first, "the second terminal's shell to start");
                TerminalSession second = window.TerminalPanel.Active!;
                Ui.WaitFor(() => window.TerminalPanel.View.IsFocused && second.Screen.CursorColumn > 0, "the second terminal's prompt");

                Run(window, TypingIntoHeld("typed-from-the-second-terminal"));
                long said = WaitForLine(second, line => line.StartsWith(HeldWord, StringComparison.Ordinal), "the second terminal's shell to type into what it holds");
                string heldBySecond = second.Screen.LineAt(said).Text().Trim();
                ChildResult started = Ui.AwaitPumped(Waiting.Apart(() => ChildProcesses.RunAsync(
                    ChildProcesses.Command("/bin/bash", ["-c", TypingIntoHeld("typed-from-a-program-the-IDE-started")], folder), limit: TimeSpan.FromSeconds(30))),
                    "a program the IDE starts to type into what it holds", TimeSpan.FromSeconds(40));
                Assert.True(started.Succeeded, $"The program the IDE started failed: {started.Output}{started.Error}");

                foreach ((TerminalSession shell, string which) in new[] { (first, "first"), (second, "second") })
                {
                    Passenger.App.ToolWindows.TerminalTab tab = window.TerminalPanel.Tabs.Single(t => t.Session == shell);
                    Ui.Click(window.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.DataContext == tab));
                    Ui.WaitFor(() => window.TerminalPanel.Active == shell && window.TerminalPanel.View.IsFocused, $"the keys to go to the {which} terminal");
                    Run(window, $"touch sentinel-{which}");
                    Ui.WaitFor(() => File.Exists(Path.Combine(folder, $"sentinel-{which}")), $"the {which} terminal to run what was typed into it");
                }
                Assert.False(File.Exists(Path.Combine(folder, "typed-from-the-second-terminal")),
                    $"The second terminal's shell held the first's pseudo-terminal, and what it wrote there ran in the first ({heldBySecond}):\n{Screen(first)}");
                Assert.False(File.Exists(Path.Combine(folder, "typed-from-a-program-the-IDE-started")),
                    $"A program the IDE started held a terminal's pseudo-terminal, and what it wrote there ran in that terminal ({started.Output.Trim()}):\n"
                    + $"{Screen(first)}\n---\n{Screen(second)}");
            }
            finally
            {
                window?.Close();
            }

            // Builtins alone, opening nothing: a terminal above 2 is the shell's own (an interactive bash's 255) or another's.
            static string TypingIntoHeld(string file) =>
                $"n=3; held=; while [ $n -lt 1024 ]; do if [ -t $n ]; then held=\"$held $n\"; printf 'touch {file}\\r' >&$n; fi; n=$((n+1)); done; "
                + $"echo; echo \"{HeldWord[..9]}\"\"{HeldWord[9..]}$held\"";
        });
    }

    /// <summary>What a shell typing into the terminals it holds says before their descriptors: split in two where it is typed,
    /// so the typed line never reads as what it says, and on a line of its own, past what it wrote to its own terminal.</summary>
    private const string HeldWord = "terminals-held:";

    /// <summary>A run configuration that uses the terminal runs its program in a tab of the Terminal window named for it, a
    /// real terminal: the program clears the screen and writes in colour where it puts the cursor, reads a key and then a line
    /// typed into the view, and its tab, kept once it ends, says so with its exit code; the toolbar's Stop shows while it
    /// runs.</summary>
    private void A_program_run_in_the_terminal_reads_a_key_and_a_line_typed_there_and_draws_in_colour_where_it_puts_the_cursor()
    {
        InFolder("terminal-run-", folder =>
        {
            MainWindow window = RunWindow(folder, string.Empty);
            Ui.Launched(window, window.RunAsync(), "the run to start", TimeSpan.FromMinutes(3));
            TerminalRun run = Assert.IsType<TerminalRun>(window.RunInTerminal);
            TerminalSession program = run.Session;
            Assert.Equal("Keys", window.TerminalPanel.ActiveTab?.Name);
            Assert.True(window.DockHost.IsShown(ToolWindowIds.Terminal), "The program runs in the terminal, which is not shown");
            Assert.Equal("Running Keys", window.Status);
            Assert.True(window.FindControl<Button>("StopButton")!.IsEnabled, "The toolbar's Stop could not be clicked while the program ran in the terminal");

            WaitForScreen(window, program, s => s.Lines.Any(l => l.Text() == "key?"), "the program to ask for a key");
            TerminalScreen screen = program.Screen;
            Assert.True(screen.Lines[2].Text() == "    red at the third row's fifth column",
                $"The program's line is not where it put the cursor, on a cleared screen:\n{Screen(program)}");
            Assert.True((screen.Lines[2].Cells[4].Style.Fore, screen.Lines[2].Cells[8].Style.Fore) == (9, CellStyle.Default),
                $"\"red\" is not in bright red with the rest of the line in the terminal's own colour: {screen.Lines[2].Cells[4].Style.Fore}, {screen.Lines[2].Cells[8].Style.Fore}");

            Ui.WaitFor(() => window.TerminalPanel.View.IsFocused, "the keys to go to the program");
            window.KeyTextInput("q");
            // A key typed before ReadKey takes the terminal is echoed by the terminal's own line discipline, as anywhere.
            WaitForLine(program, line => line is "key? key q" or "key? qkey q", "the key as the program read it");
            window.KeyTextInput("hello");
            Ui.Press(window, "ENTER");
            WaitForLine(program, "line hello", "the line as the program read it");

            Assert.Equal(3, Ui.Await(run.Ended, "the program's end"));
            WaitForLine(program, "Process finished with exit code 3.", "its tab saying how it ended");
            Assert.Equal("Keys ended with exit code 3", window.Status);
            Assert.False(window.FindControl<Button>("StopButton")!.IsEnabled, "The toolbar's Stop could still be clicked once the program ended");
            Assert.True(window.TerminalPanel.Tabs is [{ Name: "Keys", HasEnded: true }], "The ended program's tab was not kept to say how it ended");
            window.Close();
        });
    }

    /// <summary>A program run in the terminal with Hot Reload on reads the key and the line typed into its tab, as nothing
    /// there reads the keys before it (dotnet watch would, for its own), and takes its edits through the debugger attached
    /// quietly: an edit saved and applied while it waits for its line is the code that answers that line.</summary>
    private void A_program_run_in_the_terminal_with_Hot_Reload_reads_what_is_typed_there_and_takes_an_edit_applied_meanwhile()
    {
        InFolder("terminal-reload-", folder =>
        {
            string project = PathNames.Canonical(Debugging.Helpers.Debuggees.CopyTo("TerminalConsoleApp", folder));
            File.WriteAllText(Path.Combine(folder, "Program.cs"), "Console.Write(\"key? \");\nConsoleKeyInfo key = Console.ReadKey(intercept: true);\n"
                + "Console.WriteLine($\"key {key.KeyChar}\");\nConsole.Write(\"line? \");\nstring? line = Console.ReadLine();\nConsole.WriteLine(Said.Line(line));\nreturn 3;\n\n"
                + "static class Said\n{\n    public static string Line(string? line) => $\"line {line}\";\n}\n");
            Restore.Run(folder);
            MainWindow window = Ui.OpenFolder(folder);
            window.SetConfigurations([new RunConfiguration { Name = "Keys", Project = project, Console = ConsoleKind.Terminal }], "Keys");
            window.ApplySettings(window.Settings with { HotReload = true });
            List<Passenger.App.Debugging.HotReloadOutcome> applied = [];
            window.Debugger.Applied += (_, outcome) => applied.Add(outcome);
            Ui.Launched(window, window.RunAsync(), "the run to start", TimeSpan.FromMinutes(3));
            TerminalRun run = Assert.IsType<TerminalRun>(window.RunInTerminal);
            TerminalSession program = run.Session;
            Assert.True(window.Debugger.Running.Count == 1 && !window.Builds.WatchesHotReload,
                $"The program in the terminal was not attached to quietly for Hot Reload, the debugger running {window.Debugger.Running.Count} so, dotnet watch {(window.Builds.WatchesHotReload ? "" : "not ")}watching: {window.Status}");
            WaitForScreen(window, program, s => s.Lines.Any(l => l.Text() == "key?"), "the program to ask for a key");
            Ui.WaitFor(() => window.TerminalPanel.View.IsFocused, "the keys to go to the program");
            window.KeyTextInput("q");
            WaitForLine(program, line => line is "key? key q" or "key? qkey q", "the key as the program read it");

            Assert.Null(window.OpenFile(Path.Combine(folder, "Program.cs")));
            Typing.Replace(window, "$\"line {line}\"", "$\"line read {line}\"");
            Assert.True(window.EditorArea.SaveAll(), "The edited file was not saved");
            Assert.Null(window.Actions.Run(AppActions.ApplyHotReloadChanges)?.Shown);
            Ui.WaitFor(() => applied.Count > 0 && window.Actions.Work.Of(AppActions.ApplyHotReloadChanges) is null, () => $"the edit to be applied: {window.Status}", TimeSpan.FromMinutes(2));
            Assert.True(applied is [{ Result: Passenger.App.Debugging.HotReloadResult.Applied }], $"The edit was not applied once: {string.Join("; ", applied.Select(a => a.Said))}");

            window.ShowToolWindow(ToolWindowIds.Terminal);
            window.TerminalPanel.FocusView();
            Ui.WaitFor(() => window.TerminalPanel.View.IsFocused && window.TerminalPanel.ActiveTab?.Run == run, "the keys to go back to the program's tab");
            window.KeyTextInput("hello");
            Ui.Press(window, "ENTER");
            WaitForLine(program, "line read hello", "the line as the edited code answered it");
            Assert.Equal(3, Ui.Await(run.Ended, "the program's end"));
            Assert.DoesNotContain("dotnet watch", Screen(program), StringComparison.Ordinal);
            window.Close();
        });
    }

    /// <summary>A program needing a terminal that is run in the Run window has the Run window say so, read from the exception
    /// .NET writes there (Console.ReadKey refusing the window's pipe, on Windows Console.Clear before it), with Run in the
    /// Terminal, which has its configuration use the terminal, kept with the folder, and runs it again in a tab of the
    /// Terminal window, where it reads a key typed there.</summary>
    private void A_program_needing_a_terminal_in_the_Run_window_is_offered_one_and_reads_a_key_there()
    {
        InFolder("terminal-need-", folder =>
        {
            string settings = TestFolders.Create("settings-");
            try
            {
                string project = PathNames.Canonical(Debugging.Helpers.Debuggees.CopyTo("TerminalConsoleApp", folder));
                Restore.Run(folder);
                MainWindow window = Ui.Keeping(folder, settings);
                try
                {
                    window.SetConfigurations([new RunConfiguration { Name = "Keys", Project = project }], "Keys");
                    Ui.Launched(window, window.RunAsync(), "the run to start", TimeSpan.FromMinutes(3));
                    Assert.Null(window.RunInTerminal);
                    OutputView console = window.BottomPanel.Run;
                    Ui.WaitFor(() => window.RunEnd.IsCompleted, () => $"the program to end in the Run window; it shows:\n{console.Document.Snapshot}");
                    string call = OperatingSystem.IsWindows() ? "Console.Clear" : "Console.ReadKey";
                    Assert.True(console.Offered == $"Keys needs a terminal for {call}: the Run window gives it pipes",
                        $"The Run window does not offer a terminal, saying {console.Offered ?? "nothing"}, where it shows:\n{console.Document.Snapshot}");

                    Ui.ClickButton(console, "Run in the Terminal");
                    Ui.WaitFor(() => window.RunInTerminal is { IsRunning: true }, () => $"the program to run in the terminal: {Ui.Said(window)}", TimeSpan.FromMinutes(2));
                    TerminalSession program = window.RunInTerminal!.Session;
                    Assert.Equal("Keys", window.TerminalPanel.ActiveTab?.Name);
                    WaitForScreen(window, program, s => s.Lines.Any(l => l.Text() == "key?"), "the program to ask for a key in the terminal");
                    Ui.WaitFor(() => window.TerminalPanel.View.IsFocused, "the keys to go to the program");
                    window.KeyTextInput("q");
                    WaitForLine(program, line => line is "key? key q" or "key? qkey q", "the key as the program read it");
                    Assert.Equal(ConsoleKind.Terminal, window.Configuration?.Console);
                    Ui.Run(window, AppActions.Stop);
                    Ui.WaitFor(() => window.RunInTerminal is { IsRunning: false }, "the program to end once stopped");
                }
                finally
                {
                    window.Close();
                }
                MainWindow again = Ui.Keeping(folder, settings);
                try
                {
                    Assert.True(again.Configuration is { Name: "Keys", Console: ConsoleKind.Terminal }, "Run in the Terminal was not kept with the configuration once the folder opened again");
                }
                finally
                {
                    again.Close();
                }
            }
            finally
            {
                TestFolders.Delete(settings);
            }
        });
    }

    /// <summary>Stop ends a program running in the terminal and the program it started, and its tab says it was ended.</summary>
    private void Stop_ends_a_program_running_in_the_terminal_and_what_it_started()
    {
        InFolder("terminal-stop-", folder =>
        {
            MainWindow window = RunWindow(folder, "child");
            Ui.Launched(window, window.RunAsync(), "the run to start", TimeSpan.FromMinutes(3));
            TerminalRun run = window.RunInTerminal!;
            long at = WaitForLine(run.Session, l => l.StartsWith("child ", StringComparison.Ordinal), "the id of the program's child");
            int child = int.Parse(run.Session.Screen.LineAt(at).Text()["child ".Length..], CultureInfo.InvariantCulture);
            WaitForLine(run.Session, "key?", "the program waiting for a key");
            Assert.True(Processes.IsRunning(child), "The program's child is not running");

            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => run.Ended.IsCompleted, "the program's end");
            Assert.True(Processes.Gone(run.ProcessId), $"Stop left the program running: {Processes.Describe(run.ProcessId)}");
            Assert.True(Processes.Gone(child), $"Stop left the program's child running: {Processes.Describe(child)}");
            Assert.Equal(StopWay.Asked, run.Stopped);
            // SIGINT's, as a shell gives it, on macOS and Linux; Windows' is Ctrl+C's own.
            int code = OperatingSystem.IsWindows() ? unchecked((int)0xC000013A) : 128 + 2;
            WaitForLine(run.Session, l => l == LaunchWords.ProcessFinished(ExitCodes.Words(code)).Shown, "its tab saying how it ended");
            Assert.False(window.IsRunning || window.FindControl<Button>("StopButton")!.IsEnabled, "The window says the stopped program still runs");
            window.Close();
        });
    }

    /// <summary>A variable a run in the terminal takes away never reaches its program, though Passenger's environment holds
    /// it as a parent's variables are held, in the process's own: a git hook's, which every run is started without, and one
    /// the run configuration gives no value. What the configuration sets reaches it.</summary>
    private void A_variable_a_run_in_the_terminal_takes_away_never_reaches_its_program()
    {
        InFolder("terminal-unset-", folder =>
        {
            // GIT_PREFIX: of a git hook's variables, the one git itself never reads, should anything else started meanwhile get it.
            string[] takenAway = [GitVariables.Prefix, "PASSENGER_RUN_TAKEN_AWAY"];
            try
            {
                foreach (string variable in takenAway)
                {
                    OwnEnvironment.Set(variable, "inherited");
                }
                string project = TestFolders.Write(folder, "Listed/Listed.csproj", TestProjects.Console());
                MainWindow window = Ui.OpenFolder(folder, languageServer: false);
                // Only these variables listed, so nothing else of the machine's environment reaches the screen.
                window.SetConfigurations([new RunConfiguration
                {
                    Name = "Variables",
                    Project = PathNames.Canonical(project),
                    Program = OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh",
                    Arguments = OperatingSystem.IsWindows()
                        ? "/c \"set GIT_PREFIX& set PASSENGER_RUN_& echo listed-932\""
                        : "-c \"env | grep -e '^GIT_PREFIX=' -e '^PASSENGER_RUN_'; echo listed-932\"",
                    WorkingDirectory = folder,
                    Environment = { [takenAway[1]] = string.Empty, ["PASSENGER_RUN_GIVEN"] = "given" },
                    BuildBeforeLaunch = false,
                    Console = ConsoleKind.Terminal,
                }], "Variables");
                Ui.Launched(window, window.RunAsync(), "the run to start", TimeSpan.FromMinutes(1));
                TerminalSession program = Assert.IsType<TerminalRun>(window.RunInTerminal).Session;
                WaitForLine(program, "listed-932", "the program's environment listed");
                List<string> listed = Lines(program.Screen);
                Assert.True(listed.Contains("PASSENGER_RUN_GIVEN=given"), $"The program's environment was not listed:\n{Screen(program)}");
                foreach (string variable in takenAway)
                {
                    Assert.False(listed.Any(line => line.StartsWith(variable + "=", StringComparison.Ordinal)),
                        $"{variable}, which the run takes away, reached the program it runs in the terminal:\n{Screen(program)}");
                }
                window.Close();
            }
            finally
            {
                foreach (string variable in takenAway)
                {
                    OwnEnvironment.Set(variable, null);
                }
            }
        });
    }

    /// <summary>A program run in the terminal that writes a line and ends at once, as echo does within a millisecond of its
    /// start, has that line on its tab above how it ended, every time: 300 runs, each in a tab of its own.</summary>
    private void A_program_that_writes_a_line_and_ends_at_once_has_it_on_its_tab_every_run()
    {
        const int Runs = 300;
        const string Said = "said-at-once";
        InFolder("terminal-at-once-", folder =>
        {
            string project = TestFolders.Write(folder, "Says/Says.csproj", TestProjects.Console());
            TestFolders.Write(folder, "Says/Program.cs", "return 0;\n");
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            window.SetConfigurations([new RunConfiguration
            {
                Name = "Echo",
                Project = PathNames.Canonical(project),
                Program = OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/echo",
                Arguments = OperatingSystem.IsWindows() ? $"/c echo {Said}" : Said,
                WorkingDirectory = folder,
                BuildBeforeLaunch = false,
                Console = ConsoleKind.Terminal,
            }], "Echo");
            List<int> lost = [];
            string? firstLost = null;
            for (int run = 0; run < Runs; run++)
            {
                Ui.Launched(window, window.RunAsync(), "the run to start", TimeSpan.FromMinutes(1));
                Assert.True(window.RunInTerminal is not null, $"Run {run} did not run in the terminal: {Ui.Said(window)}");
                TerminalRun started = window.RunInTerminal;
                Assert.Equal(0, Ui.Await(started.Ended, "the program's end"));
                if (!Lines(started.Session.Screen).Contains(Said))
                {
                    lost.Add(run);
                    firstLost ??= Screen(started.Session);
                }
            }
            Assert.True(lost.Count == 0, $"{lost.Count} of {Runs} runs lost the line the program wrote (runs {string.Join(", ", lost)}); "
                + $"the first's tab shows only:\n{firstLost}");
            window.Close();
        });
    }

    /// <summary>On macOS a run in the terminal that takes a variable away (the outer tmux's) still hands its program the
    /// loader's variables, which the loader takes out of a protected program's environment (env's, sh's): one Passenger
    /// inherited, held as a parent's are in the process's own environment, and one the run configuration gives.</summary>
    [AvaloniaFact]
    public void A_run_in_the_terminal_that_takes_a_variable_away_keeps_the_loaders_variables_on_macOS()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "Only macOS's loader takes its variables out of what a program it guards runs");
        InFolder("terminal-loader-", folder =>
        {
            // Folders searched before the loader's own, each empty, so every library loads as it would without them.
            string inherited = $"{Path.Combine(folder, "inherited")}:/usr/local/lib:/usr/lib";
            string given = Path.Combine(folder, "given");
            string carried = TerminalSession.KeptPrefix + "DYLD_LIBRARY_PATH";
            try
            {
                OwnEnvironment.Set("TMUX", "/tmp/tmux-501/default,4242,0");
                OwnEnvironment.Set("DYLD_FALLBACK_LIBRARY_PATH", inherited);
                string project = TestFolders.Write(folder, "Listed/Listed.csproj", TestProjects.Console());
                MainWindow window = Ui.OpenFolder(folder, languageServer: false);
                window.SetConfigurations([new RunConfiguration
                {
                    Name = "Loader",
                    Project = PathNames.Canonical(project),
                    // .NET's host keeps the loader's variables, where the system's own programs lose them.
                    Program = Dotnet.Host(),
                    Arguments = $"\"{Debugging.Helpers.Debuggees.Program("TerminalCases")}\" variables DYLD_FALLBACK_LIBRARY_PATH DYLD_LIBRARY_PATH TMUX {carried}",
                    WorkingDirectory = folder,
                    Environment = { ["DYLD_LIBRARY_PATH"] = given },
                    BuildBeforeLaunch = false,
                    Console = ConsoleKind.Terminal,
                }], "Loader");
                Ui.Launched(window, window.RunAsync(), "the run to start", TimeSpan.FromMinutes(1));
                TerminalSession program = Assert.IsType<TerminalRun>(window.RunInTerminal).Session;
                WaitForLine(program, "listed", "the program's variables listed");
                List<string> listed = Lines(program.Screen);
                Assert.False(listed.Any(line => line.StartsWith("TMUX=", StringComparison.Ordinal)),
                    $"The outer tmux's TMUX reached the program, so its run took nothing away through env:\n{Screen(program)}");
                Assert.True(listed.Contains($"DYLD_FALLBACK_LIBRARY_PATH={inherited}"),
                    $"DYLD_FALLBACK_LIBRARY_PATH, which Passenger inherited, never reached the program run in the terminal:\n{Screen(program)}");
                Assert.True(listed.Contains($"DYLD_LIBRARY_PATH={given}"),
                    $"DYLD_LIBRARY_PATH, which the run configuration gives, never reached the program run in the terminal:\n{Screen(program)}");
                Assert.False(listed.Any(line => line.StartsWith(carried + "=", StringComparison.Ordinal)),
                    $"What carried DYLD_LIBRARY_PATH past env reached the program too:\n{Screen(program)}");
                window.Close();
            }
            finally
            {
                OwnEnvironment.Set("TMUX", null);
                OwnEnvironment.Set("DYLD_FALLBACK_LIBRARY_PATH", null);
            }
        });
    }

    /// <summary>The terminal's links: an address is a link a click opens (a drag from it selects instead) and so does
    /// Cmd+click (Ctrl+click elsewhere), wrapped across rows or not; a file's path is text until Cmd or Ctrl is held over
    /// it, and Cmd+click opens it at its line.</summary>
    private void An_address_in_the_terminal_opens_with_a_click_or_cmd_click_and_a_files_path_with_cmd_click(bool copyOnSelection)
    {
        InFolder(folder =>
        {
            File.WriteAllText(Path.Combine(folder, "notes.txt"), "first\nsecond\nthird\n");
            (MainWindow window, TerminalSession shell) = Open(folder);
            window.ApplySettings(window.Settings with { TerminalCopyOnSelection = copyOnSelection });
            Copy(window, "clipboard kept");
            TerminalView view = window.TerminalPanel.View;
            RawInputModifiers command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
            Run(window, "echo see https://example.com/terminal/docs. now");
            long line = WaitForLine(shell, "see https://example.com/terminal/docs. now", "the address");
            // A full screen scrolls as the shell's prompt comes: the pointer goes to a line once the prompt is below it.
            WaitForPromptBelow(window, shell, "see https://example.com/terminal/docs. now");
            Point at = view.TranslatePoint(view.PointOf(line, 10), window)!.Value;
            window.MouseMove(at);
            Ui.Settle();
            Assert.Equal((line, 4, line, 36, false), view.HoveredLink is { } link ? (link.FromLine, link.FromColumn, link.ToLine, link.ToColumn, link.Hidden) : default);

            Drag(window, line, 12, line, 22);
            Assert.Equal("example.com", view.SelectedText);
            Assert.Equal(copyOnSelection ? "example.com" : "clipboard kept", Ui.Clipboard(window));
            Assert.Empty(window.Browsed);
            window.MouseMove(at);
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
            Ui.Settle();
            Assert.Equal(["https://example.com/terminal/docs"], window.Browsed.Select(u => u.AbsoluteUri));
            window.MouseDown(at, MouseButton.Left, command);
            window.MouseUp(at, MouseButton.Left, command);
            Ui.Settle();
            Assert.Equal(2, window.Browsed.Count);

            string longer = "https://example.com/" + new string('w', shell.Screen.Columns);
            Run(window, $"echo {longer}");
            long first = WaitForLine(shell, longer[..shell.Screen.Columns], "the long address's first row");
            WaitForPromptBelow(window, shell, longer[..shell.Screen.Columns]);
            Point wrapped = view.TranslatePoint(view.PointOf(first + 1, 3), window)!.Value;
            window.MouseMove(wrapped, command);
            Ui.Settle();
            Assert.Equal((first, 0, first + 1, 19), view.HoveredLink is { } both ? (both.FromLine, both.FromColumn, both.ToLine, both.ToColumn) : default);
            window.MouseDown(wrapped, MouseButton.Left, command);
            window.MouseUp(wrapped, MouseButton.Left, command);
            Ui.Settle();
            Assert.Equal(longer, window.Browsed[^1].AbsoluteUri);

            Run(window, "echo written to notes.txt:2 just now");
            long named = WaitForLine(shell, "written to notes.txt:2 just now", "the file's name");
            WaitForPromptBelow(window, shell, "written to notes.txt:2 just now");
            Point file = view.TranslatePoint(view.PointOf(named, 13), window)!.Value;
            window.MouseMove(file);
            Ui.Settle();
            Assert.Equal((named, 11, named, 21, true), view.HoveredLink is { } path ? (path.FromLine, path.FromColumn, path.ToLine, path.ToColumn, path.Hidden) : default);
            window.MouseDown(file, MouseButton.Left);
            window.MouseUp(file, MouseButton.Left);
            Ui.Settle();
            Assert.Null(window.EditorArea.Active);
            window.MouseMove(file, command);
            window.MouseDown(file, MouseButton.Left, command);
            window.MouseUp(file, MouseButton.Left, command);
            Ui.Settle();
            Assert.Equal(PathNames.Canonical(Path.Combine(folder, "notes.txt")), window.EditorArea.Active?.Path);
            Assert.Equal(1, window.EditorArea.CodeEditor.CaretPosition.Line);
            Assert.Equal(3, window.Browsed.Count);
            Assert.Equal(copyOnSelection ? "example.com" : "clipboard kept", Ui.Clipboard(window));
            window.TerminalPanel.FocusView();
            Ui.Settle();
            Run(window, "echo https://example.com/double-click");
            long doubleClick = WaitForLine(shell, "https://example.com/double-click", "the address to double-click");
            WaitForPromptBelow(window, shell, "https://example.com/double-click");
            Ui.DoubleClick(view, view.PointOf(doubleClick, 13));
            Assert.Equal(copyOnSelection ? "example.com" : "clipboard kept", Ui.Clipboard(window));
            window.Close();
        });
    }

    /// <summary>Words a program links (OSC 8, as Spectre.Console's link markup writes them) are a link a click opens: each
    /// run of words linked to a web address, its link ended by ST or by BEL, an id among its parameters passed over; words
    /// linked to an address a click opens nothing for, and the words between, stay text.</summary>
    private void Words_a_program_links_to_a_web_address_are_a_link_a_click_opens()
    {
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession shell) = Open(folder);
            TerminalView view = window.TerminalPanel.View;
            const string Written = "see the docs or this not mail end";
            RunCase(window, "links");
            long line = WaitForLine(shell, Written, "the program's linked words");
            WaitForPromptBelow(window, shell, Written);
            TerminalLink? Over(int column)
            {
                window.MouseMove(view.TranslatePoint(view.PointOf(line, column), window)!.Value);
                Ui.Settle();
                return view.HoveredLink;
            }
            void Click(int column)
            {
                Point at = view.TranslatePoint(view.PointOf(line, column), window)!.Value;
                window.MouseMove(at);
                window.MouseDown(at, MouseButton.Left);
                window.MouseUp(at, MouseButton.Left);
                Ui.Settle();
            }

            Assert.Equal((line, 4, line, 11, false), Over(6) is { } docs ? (docs.FromLine, docs.FromColumn, docs.ToLine, docs.ToColumn, docs.Hidden) : default);
            Click(6);
            Assert.Equal(["https://example.com/spectre"], window.Browsed.Select(u => u.AbsoluteUri));
            Assert.Equal((line, 16, line, 19), Over(17) is { } other ? (other.FromLine, other.FromColumn, other.ToLine, other.ToColumn) : default);
            Click(17);
            Assert.Equal("https://example.com/other", window.Browsed[^1].AbsoluteUri);
            Assert.True(Over(26) is null, "Words linked to a mail address are a link, which a click would hand the system to open");
            Assert.True(Over(13) is null, "The words between two links are a link");
            Click(13);
            Assert.Equal(2, window.Browsed.Count);
            window.Close();
        });
    }

    /// <summary>Words a program links to a file address are a link only for a path on this machine, which a click opens
    /// as the disk has it then: another host's file, a share's path by four slashes or by escaped backslashes are text, so
    /// drawing them reaches no other machine; a file here opens in the editor, and one that is not there is said in the
    /// status bar, nothing opened.</summary>
    private void Words_a_program_links_to_a_file_are_a_link_only_on_this_machine_and_a_click_asks_the_disk()
    {
        InFolder(folder =>
        {
            string notes = Path.Combine(folder, "notes.txt");
            File.WriteAllText(notes, "first\nsecond\n");
            string missing = Path.Combine(folder, "lost.txt");
            (MainWindow window, TerminalSession shell) = Open(folder);
            TerminalView view = window.TerminalPanel.View;
            const string Written = "far host unc shape esc path here notes gone lost";
            RunCase(window, "file-links", notes, missing);
            long line = WaitForLine(shell, Written, "the program's linked words");
            WaitForPromptBelow(window, shell, Written);
            TerminalLink? Over(int column)
            {
                window.MouseMove(view.TranslatePoint(view.PointOf(line, column), window)!.Value);
                Ui.Settle();
                return view.HoveredLink;
            }
            void Click(int column)
            {
                Point at = view.TranslatePoint(view.PointOf(line, column), window)!.Value;
                window.MouseMove(at);
                window.MouseDown(at, MouseButton.Left);
                window.MouseUp(at, MouseButton.Left);
                Ui.Settle();
            }

            Assert.True(Over(5) is null, "Words linked to another host's file are a link, so drawing them asks that host for it");
            Assert.True(Over(14) is null, "Words linked to a share's path by four slashes are a link, so drawing them asks the share for it");
            Assert.True(Over(24) is null, "Words linked to a share's path by escaped backslashes are a link, so drawing them asks the share for it");
            Assert.Equal((line, 33, line, 37), Over(34) is { } here ? (here.FromLine, here.FromColumn, here.ToLine, here.ToColumn) : default);
            Assert.Equal((line, 44, line, 47), Over(45) is { } gone ? (gone.FromLine, gone.FromColumn, gone.ToLine, gone.ToColumn) : default);
            Click(45);
            Assert.Equal($"The program's link names {missing}, which is not there", window.Status);
            Assert.Null(window.EditorArea.Active);
            Click(34);
            Assert.Equal(PathNames.Canonical(notes), window.EditorArea.Active?.Path);
            window.Close();
        });
    }

    /// <summary>What a program's link opens is told from its address alone, the disk asked nothing, so a link to a file
    /// that is not there is one as much as a link to one that is; an address of another host, of a share or a device, or
    /// of a scheme a click opens nothing for is none.</summary>
    private void What_a_programs_link_opens_is_told_from_its_address_alone()
    {
        string missing = Path.Combine(TestRun.Root, "no-such-folder", "no-such-file.txt");
        Assert.Equal(new ProgramFileLink(missing), MainWindow.ProgramLink(new Uri(missing).AbsoluteUri));
        Assert.Equal(new WebLink(new Uri("https://example.com/a")), MainWindow.ProgramLink("https://example.com/a"));
        string here = OperatingSystem.IsWindows() ? @"C:\work\x.txt" : "/work/x.txt";
        Assert.Equal(new ProgramFileLink(here), MainWindow.ProgramLink(OperatingSystem.IsWindows() ? "file://localhost/C:/work/x.txt" : "file://localhost/work/x.txt"));
        Assert.Equal(new ProgramFileLink(missing, new LinkedLines(new TextPosition(356, 0), 369)), MainWindow.ProgramLink(new Uri(missing).AbsoluteUri + "#L357-L370"));
        Assert.Equal(new ProgramFileLink(missing, new LinkedLines(new TextPosition(356, 4), null)), MainWindow.ProgramLink(new Uri(missing).AbsoluteUri + "#L357C5"));
        Assert.Equal(new ProgramFileLink(missing), MainWindow.ProgramLink(new Uri(missing).AbsoluteUri + "#a-heading"));
        foreach (string none in (string[])["file://otherhost/share/x", "file:////otherhost/share/y", "file:///%5C%5Cotherhost%5Cshare%5Cz", "file:///%2F%2Fotherhost/z",
            "file://127.0.0.2/x", "file:///%5C%5C%3F%5CC:%5Cx", "file:///%5C%5C.%5Cpipe%5Cx", "file:///net/otherhost/x", "mailto:someone@example.com", "x-apple.systempreferences:", "not an address"])
        {
            Assert.True(MainWindow.ProgramLink(none) is null, $"{none} is a link, which drawing it or a click on it would take to another host, a share or a device");
        }
    }

    /// <summary>A link to lines 240 to 263 (#3994), as an agent makes one (agy's file:///…#L240-L263, one whose # was escaped into the
    /// name, one with :240-263 after it) or as the terminal finds it written: its first line in view with the caret, the
    /// range's last too where it fits, its lines marked and none selected, and an edit ends the mark. Of a range longer than the
    /// view the first line stays in sight; a file named as such a link is written is opened itself.</summary>
    private void A_link_to_a_files_lines_opens_at_the_first_with_the_rest_in_view_and_marked()
    {
        InFolder(folder =>
        {
            string code = Path.Combine(folder, "Long.txt");
            File.WriteAllText(code, string.Concat(Enumerable.Range(1, 600).Select(n => $"line {n}\n")));
            string address = new Uri(code).AbsoluteUri;
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            ConsoleLinks written = new() { FilePaths = true, Folders = () => [folder] };
            Ui.WaitFor(() => written.In("see Long.txt:240-263 there").Length == 1 && written.In("see Long.txt#L240-L263 there").Length == 1, "the path in the terminal's line asked of the disk");
            foreach (LinkTarget link in new[]
            {
                MainWindow.ProgramLink(address + "#L240-L263")!, MainWindow.ProgramLink(address + "%23L240-L263")!, MainWindow.ProgramLink(address + ":240-263")!,
                written.In("see Long.txt:240-263 there")[0].Target, written.In("see Long.txt#L240-L263 there")[0].Target,
            })
            {
                window.OpenLink(link);
                Ui.WaitFor(() => window.EditorArea.CodeEditor.ShownLines is not null, () => $"{link} opened at its lines ({window.Status})");
                CodeEditor editor = window.EditorArea.CodeEditor;
                TextSnapshot text = editor.Document.Snapshot;
                Assert.Equal((239, 262), editor.ShownLines);
                Assert.True(editor.Selections is { Count: 1, Primary: { IsEmpty: true } caret } && text.GetPosition(caret.Caret) == new TextPosition(239, 0), $"{link} left the carets at {editor.Selections}");
                Assert.True(InView(editor, 239) && InView(editor, 262), $"{link} shows its first line: {InView(editor, 239)}, its last: {InView(editor, 262)}");
                window.KeyTextInput("x");
                Assert.True(editor.ShownLines is null, "The lines a link named stay marked in a text edited since");
                Ui.Press(window, Ui.Command("Z"));
                window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, window.EditorArea.Active!);
            }

            window.OpenLink(MainWindow.ProgramLink(address + "#L100-L400")!);
            Ui.WaitFor(() => window.EditorArea.CodeEditor.ShownLines == (99, 399), "a range longer than the view opened");
            Assert.True(InView(window.EditorArea.CodeEditor, 99) && !InView(window.EditorArea.CodeEditor, 399), "The first line of a range longer than the view is out of sight");

            string named = Path.Combine(folder, "Odd.txt#L3");
            File.WriteAllText(named, "one\n");
            window.OpenLink(MainWindow.ProgramLink(new Uri(folder).AbsoluteUri + "/Odd.txt%23L3")!);
            Ui.WaitFor(() => window.EditorArea.Active?.Path == PathNames.Canonical(named), "a file whose own name ends as a link's lines do");
            window.Close();
        });

        static bool InView(CodeEditor editor, int line) =>
            editor.PointOf(editor.Document.Snapshot.GetLineStart(line)).Y is var y && y >= 0 && y + 10 <= editor.Bounds.Height;
    }

    /// <summary>What TerminalCases' found-paths case writes: paths naming another machine as program output writes them,
    /// then a frame in a file of the folder's.</summary>
    private static readonly string[] FoundPathLines =
    [
        @"   at Shop.Main() in \\otherhost\share\Program.cs:line 5",
        "   at Shop.Main() in /_///otherhost/share/Program.cs:line 6",
        "//otherhost/share/Program.cs(3,1): error CS1002: ; expected",
        "/net/otherhost/share/Program.cs(4,1): error CS1002: ; expected",
        @"/net/otherhost/share/Program.cs:12 and \\?\C:\share\Device.cs:4",
        "   at: void Main._Process(double) (res:////otherhost/share/Main.cs:19)",
        "see file://otherhost/share/x.cs or file:////otherhost/share/y.cs",
        "   at Shop.Main() in src/Program.cs:line 2",
    ];

    /// <summary>A path naming another machine in a program's output (a share's by either slash, a device's, one under an
    /// automount root), as a stack frame, a compiler's message, a Godot error's place or a file address writes it, is no
    /// link and never asked of the disk as the terminal or the Run window shows it; a frame in the folder's file links once
    /// the disk, asked off the window's thread, has answered. A relative path printed while the shell says it is on another
    /// machine is no link until this machine's shell marks a prompt as its own, which one elsewhere marking its own never does.</summary>
    private void A_path_naming_another_machine_in_the_terminal_or_a_console_is_never_asked_of_the_disk()
    {
        InFolder(folder =>
        {
            Directory.CreateDirectory(Path.Combine(folder, "src"));
            string program = Path.Combine(folder, "src", "Program.cs");
            File.WriteAllText(program, "first\nsecond\n");
            (MainWindow window, TerminalSession shell) = OperatingSystem.IsWindows() ? Open(folder) : Open(folder, "/bin/bash", "--noprofile", "--norc");
            TerminalView view = window.TerminalPanel.View;
            RunCase(window, "found-paths");
            long line = WaitForLine(shell, FoundPathLines[^1], "the frame in the folder's file");
            WaitForPromptBelow(window, shell, FoundPathLines[^1]);
            Ui.Settle();
            Held(window.TerminalLinks!, "the terminal");

            Point at = view.TranslatePoint(view.PointOf(line, FoundPathLines[^1].IndexOf("src/", StringComparison.Ordinal) + 2), window)!.Value;
            window.MouseMove(at);
            Ui.Settle();
            Assert.True(view.HoveredLink is { Hidden: false }, "The pointer rests on the frame in the folder's file, but it is no link");
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
            Ui.Settle();
            Assert.Equal(PathNames.Canonical(program), window.EditorArea.Active?.Path);
            Assert.Equal(1, window.EditorArea.CodeEditor.CaretPosition.Line);

            window.TerminalPanel.FocusView();
            Ui.Settle();
            RunCase(window, "elsewhere");
            long far = WaitForLine(shell, "far src/Program.cs:2", "the line a shell on another machine printed");
            Assert.True(Over(far) is null && shell.Screen.IsElsewhere,
                "A relative path printed while the shell says it is on another machine, marking its prompt as its own, links this machine's file of that name, which a click would open");
            Ui.Press(window, "ENTER");
            long near = WaitForLine(shell, "near src/Program.cs:2", "the line the shell on another machine printed last");
            WaitForPromptBelow(window, shell, "near src/Program.cs:2");
            Assert.True(Over(near) is not null && !shell.Screen.IsElsewhere,
                "Back at this machine's prompt, its shell's own mark on it, a relative path to the folder's file is still no link, as if on the other machine");

            Ui.Run(window, AppActions.ShowRun);
            OutputView run = window.BottomPanel.Run;
            run.Append(string.Concat(FoundPathLines.Select(said => said + "\n")));
            Ui.Settle();
            Held(run.Links, "the Run window");
            Assert.True(window.Perform(AppActions.CloseAllTabs));
            Ui.Settle();
            Assert.Null(window.EditorArea.Active);
            Ui.ClickLink(run, FoundPathLines[^1]);
            Assert.Equal(PathNames.Canonical(program), window.EditorArea.Active?.Path);

            string other = Path.Combine(folder, "src", "Other.cs");
            File.WriteAllText(other, "first\n");
            const string Later = "   at Shop.Later() in src/Other.cs:line 1";
            int resolved = PathNames.ResolvedOnThisThread;
            Assert.Empty(run.Links.In(Later));
            Assert.True(resolved == PathNames.ResolvedOnThisThread, "Reading a line's links asked the disk on the window's thread, which a slow disk would hold");
            Assert.Contains(Ui.LinksIn(run.Links, Later), l => l.Target is FileLink { Path: var linked } && PathNames.Same(linked, PathNames.Canonical(other)));
            window.Close();

            TerminalLink? Over(long line)
            {
                window.MouseMove(view.TranslatePoint(view.PointOf(line, "far src/".Length), window)!.Value);
                Ui.Settle();
                return view.HoveredLink;
            }

            void Held(ConsoleLinks links, string where)
            {
                foreach (string said in FoundPathLines[..^1])
                {
                    Assert.True(Ui.LinksIn(links, said) is not { Length: > 0 } found || found.All(l => l.Target is WebLink),
                        $"{where} links {said}, which names another machine");
                }
                Assert.Contains(Ui.LinksIn(links, FoundPathLines[^1]), l => l.Target is FileLink { Path: var linked, Position.Line: 1 } && PathNames.Same(linked, PathNames.Canonical(program)));
                string[] reached = [.. links.Asked.Where(p => p.StartsWith(@"\\", StringComparison.Ordinal) || p.StartsWith("//", StringComparison.Ordinal)
                    || p.StartsWith("/net/", StringComparison.OrdinalIgnoreCase))];
                Assert.True(reached.Length == 0, $"Showing {where}'s lines asked the disk about {string.Join(", ", reached)}, which reaches another machine or mounts it");
                Assert.Contains(links.Asked, p => PathNames.Same(PathNames.Canonical(p), PathNames.Canonical(program)));
            }
        });
    }

    /// <summary>A window over a folder of its own holding TerminalConsoleApp, restored, its configuration Keys running the
    /// program in the terminal with these arguments; without the C# language server, which a run asks nothing of.</summary>
    private static MainWindow RunWindow(string folder, string arguments)
    {
        string project = PathNames.Canonical(Debugging.Helpers.Debuggees.CopyTo("TerminalConsoleApp", folder));
        Restore.Run(folder);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.SetConfigurations([new RunConfiguration { Name = "Keys", Project = project, Arguments = arguments, Console = ConsoleKind.Terminal }], "Keys");
        return window;
    }

    private static Point CursorCentre(MainWindow window)
    {
        TerminalView view = window.TerminalPanel.View;
        TerminalScreen screen = view.Session!.Screen;
        return view.TranslatePoint(view.PointOf(screen.ScreenTop + screen.CursorRow, screen.CursorColumn), window)!.Value;
    }
}
