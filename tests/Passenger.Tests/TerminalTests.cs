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
using static Passenger.Tests.TerminalRig;

namespace Passenger.Tests;

/// <summary>The Terminal window as programs draw in it: a real shell in a pseudo-terminal, read as xterm is (scroll
/// regions, the alternate screen, colours, wide characters, answers to a program's questions, the scrollback). Accents
/// and emoji take the columns the shell counts, lines reflow as it resizes, and a place or a selection holds as output
/// streams. What a program writes or reads comes from the TerminalCases debuggee, the same bytes on every system, so
/// Windows checks what ConPTY makes of them.</summary>
[AboutMacOS]
public sealed class TerminalTests
{
    /// <summary>A shell in the Terminal starts in the window's folder, takes commands and hides as it exits; a full-screen
    /// program's screen gives the shell's back, its questions are answered, an emoji takes two columns, and an input
    /// method's text goes in as committed; the scrollback holds output, which the Terminal's own Find searches, its place, a
    /// selection and a long line through a resize, a long log costing a line and frame what a short one does, Clear Buffer
    /// leaves the prompt, the cursor its shape.</summary>
    [AvaloniaFact]
    public void A_shell_in_the_terminal_takes_commands_draws_what_programs_write_and_keeps_its_scrollback()
    {
        Flow.StepApart<TerminalTests>("the terminal window runs a shell that takes typed commands and hides when it exits", t => t.The_terminal_window_runs_a_shell_that_takes_typed_commands_and_hides_when_it_exits());
        Flow.StepApart<TerminalTests>("a terminal shown as the window is made starts its shell in the folder the window starts on", t => t.A_terminal_shown_as_the_window_is_made_starts_its_shell_in_the_folder_the_window_starts_on());
        Flow.StepApart<TerminalTests>("what a full screen program draws lands where it puts it and the shell's screen comes back after", t => t.What_a_full_screen_program_draws_lands_where_it_puts_it_and_the_shells_screen_comes_back_after());
        Flow.StepApart<TerminalTests>("a program's questions about the terminal are answered", t => t.A_programs_questions_about_the_terminal_are_answered());
        Flow.StepApart<TerminalTests>("an emoji takes the two columns the shell counts so the text after it stays in place", t => t.An_emoji_takes_the_two_columns_the_shell_counts_so_the_text_after_it_stays_in_place());
        Flow.StepApart<TerminalTests>("text an input method composes shows at the cursor and reaches the program only as it is committed", t => t.Text_an_input_method_composes_shows_at_the_cursor_and_reaches_the_program_only_as_it_is_committed());
        Flow.StepApart<TerminalTests>("output past the screen goes to the scrollback which find searches and clear buffer leaves only the prompt at the top", t => t.Output_past_the_screen_goes_to_the_scrollback_which_find_searches_and_clear_buffer_leaves_only_the_prompt_at_the_top());
        Flow.StepApart<TerminalTests>("scrolled back the terminal holds its place as output arrives", t => t.Scrolled_back_the_terminal_holds_its_place_as_output_arrives());
        Flow.StepApart<TerminalTests>("a selection stays on its text as output streams past the scrollback's limit", t => t.A_selection_stays_on_its_text_as_output_streams_past_the_scrollbacks_limit());
        Flow.StepApart<TerminalTests>("a long line reads whole after the terminal narrows and widens again and the prompt keeps its cursor", t => t.A_long_line_reads_whole_after_the_terminal_narrows_and_widens_again_and_the_prompt_keeps_its_cursor());
        Flow.StepApart<TerminalTests>("a log three times the scrollback costs the window no more for each line than one just past it", t => t.A_log_three_times_the_scrollback_costs_the_window_no_more_for_each_line_than_one_just_past_it());
        Flow.StepApart<TerminalTests>("a log in colour streaming up the screen costs a frame what one changed row does", t => t.A_log_in_colour_streaming_up_the_screen_costs_a_frame_what_one_changed_row_does());
        Flow.StepApart<TerminalTests>("copy on selection copies a finished drag only when enabled", t => t.Copy_on_selection_copies_a_finished_drag_only_when_enabled());
        Flow.StepApart<TerminalTests>("the keys a person has in the terminal never go to an agent's shell", t => t.The_keys_a_person_has_in_the_terminal_never_go_to_an_agents_shell());
        Flow.StepApart<TerminalTests>("a tab closed before its shell has started leaves none running", t => t.A_tab_closed_before_its_shell_has_started_leaves_none_running());
        Flow.StepApart<TerminalTests>("the terminal draws the configured cursor shape", t => t.The_terminal_draws_the_configured_cursor_shape(CursorShape.Bar, false, true, false));
    }

    /// <summary>The Agent Shell ends with the person's keys in it: the agents' next one comes behind its ended tab, which keeps
    /// them, and takes its place once they are elsewhere; and a person's shell that ends leaves the keys to another of
    /// theirs, past an Agent Shell beside it (#4174).</summary>
    private void The_keys_a_person_has_in_the_terminal_never_go_to_an_agents_shell()
    {
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession persons) = Open(folder);
            TerminalPanel panel = window.TerminalPanel;
            TerminalSession first = AgentShell();
            TerminalTab ended = panel.Tabs.Single(t => t.Session == first);
            Choose(ended);
            first.Write("exit\r");
            Ui.WaitFor(() => ended.HasEnded, "the Agent Shell to end under the person's keys");

            TerminalSession second = AgentShell();
            window.KeyTextInput("persons-words");
            second.Write("echo agents-words\r");
            WaitForScreen(window, second, _ => Screen(second).Contains("agents-words", StringComparison.Ordinal), "the agent's own command in its new shell");
            Assert.True(panel.ActiveTab == ended && !Screen(second).Contains("persons-words", StringComparison.Ordinal),
                $"What the person typed went to the agent's new shell, {panel.ActiveTab?.Name} shown:\n{Screen(second)}");

            Choose(panel.Tabs.Single(t => t.Session == persons));
            second.Write("exit\r");
            Ui.WaitFor(() => panel.AgentShell is null, "the Agent Shell to end behind the person's tab");
            TerminalSession third = AgentShell();
            Assert.Equal(third, Assert.Single(panel.Tabs, t => t.Name == TerminalPanel.AgentShellName).Session);

            TerminalSession other = Ui.Await(panel.NewSessionAsync(), "another shell of the person's", TimeSpan.FromMinutes(1));
            Choose(panel.Tabs.Single(t => t.Session == persons));
            persons.Write("exit\r");
            Ui.WaitFor(() => panel.Tabs.All(t => t.Session != persons), "the person's shell to end");
            Assert.True(panel.Active == other, $"The keys of a person's shell that ended went to {panel.ActiveTab?.Name}, not to their other shell");
            window.Close();

            TerminalSession AgentShell()
            {
                (TerminalSession shell, string? problem) = Ui.Await(panel.AgentShellAsync(show: false), "the Agent Shell to start", TimeSpan.FromMinutes(1));
                Assert.Null(problem);
                return shell;
            }

            void Choose(TerminalTab tab)
            {
                Ui.Click(window.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.DataContext == tab));
                Ui.WaitFor(() => panel.ActiveTab == tab && panel.View.IsFocused, $"the keys to go to {tab.Name}");
            }
        });
    }

    /// <summary>A new tab closed at once, its shell yet to start, leaves no shell running (#4174).</summary>
    private void A_tab_closed_before_its_shell_has_started_leaves_none_running()
    {
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession persons) = Open(folder);
            Task<TerminalSession> coming = window.TerminalPanel.NewSessionAsync();
            Assert.True(window.TerminalPanel.CloseTab(), "The new tab did not close");
            TerminalSession closed = Ui.Await(coming, "the closed tab's start to end", TimeSpan.FromMinutes(1));
            Assert.True(closed is { ProcessId: null, IsRunning: false }, $"The shell of a tab closed before it started runs, as process {closed.ProcessId}");
            Assert.True(persons.IsRunning && window.TerminalPanel.Active == persons, "The close of the new tab took the person's shell");
            window.Close();
        });
    }

    private void The_terminal_draws_the_configured_cursor_shape(CursorShape style, bool centre, bool left, bool bottom)
    {
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession shell) = Open(folder, OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh");
            window.ApplySettings(window.Settings with { TerminalCursorStyle = style });
            Ui.Settle();
            TerminalView view = window.TerminalPanel.View;
            long row = shell.Screen.ScreenTop + shell.Screen.CursorRow;
            int column = shell.Screen.CursorColumn;
            Point cell = view.PointOf(row, column);
            double width = view.PointOf(row, column + 1).X - cell.X;
            double height = view.PointOf(row + 1, column).Y - cell.Y;
            Color background = ((ISolidColorBrush)view.FindResource(window.ActualThemeVariant, TokenKeys.Terminal_Background)!).Color;
            bool Drawn(Point at) => Ui.Pixel(window, view.TranslatePoint(at, window)!.Value) != background;
            Assert.Equal(centre, Drawn(cell));
            Assert.Equal(left, Drawn(cell + new Point(1 - width / 2, 0)));
            Assert.Equal(bottom, Drawn(cell + new Point(0, height / 2 - 1)));
            window.Close();
        });
    }

    private void Copy_on_selection_copies_a_finished_drag_only_when_enabled()
    {
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession shell) = Open(folder, OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh");
            Run(window, "echo selection-marker");
            long line = WaitForLine(shell, "selection-marker", "the text to select");
            Copy(window, "clipboard kept");
            Drag(window, line, 0, line, 8);
            Assert.Equal("clipboard kept", Ui.Clipboard(window));
            SettingsDialog dialog = SettingsTests.TerminalDialog(window);
            Assert.Contains("Copy on selection", dialog.Shown);
            CheckBox copy = SettingsTests.Editor<CheckBox>(dialog, "Copy on selection");
            Ui.Click(copy);
            dialog.Ok();
            Ui.Settle();
            TerminalView view = window.TerminalPanel.View;
            Ui.Click(view, view.PointOf(line, 13));
            Assert.Equal("clipboard kept", Ui.Clipboard(window));
            Drag(window, line, 0, line, 8);
            Assert.Equal("selection", Ui.Clipboard(window));
            Copy(window, "waiting for release");
            Ui.Click(view, view.PointOf(line, 13));
            Point from = view.TranslatePoint(view.PointOf(line, 0), window)!.Value;
            Point to = view.TranslatePoint(view.PointOf(line, 8), window)!.Value;
            window.MouseDown(from, MouseButton.Left);
            window.MouseMove(to, RawInputModifiers.LeftMouseButton);
            Ui.Settle();
            Assert.Equal("waiting for release", Ui.Clipboard(window));
            window.MouseUp(to, MouseButton.Left);
            Ui.Settle();
            Assert.Equal("selection", Ui.Clipboard(window));
            Ui.DoubleClick(view, view.PointOf(line, 3));
            Assert.Equal("selection-marker", Ui.Clipboard(window));
            if (!OperatingSystem.IsWindows())
            {
                Run(window, "printf '\\033[?1000h\\033[?1006h'; read x; printf '\\033[?1000l\\033[?1006l'");
                WaitForScreen(window, shell, s => s.MouseTracking == MouseTracking.Press, "the program to request mouse reports");
                Copy(window, "program owns the mouse");
                Drag(window, line, 0, line, 8);
                Assert.Equal("program owns the mouse", Ui.Clipboard(window));
                Ui.Click(view, view.PointOf(line, 13));
                window.MouseDown(from, MouseButton.Left, RawInputModifiers.Shift);
                window.MouseMove(to, RawInputModifiers.LeftMouseButton | RawInputModifiers.Shift);
                window.MouseUp(to, MouseButton.Left, RawInputModifiers.Shift);
                Ui.Settle();
                Assert.Equal("selection", Ui.Clipboard(window));
                Ui.Press(window, "ENTER");
                WaitForScreen(window, shell, s => s.MouseTracking == MouseTracking.None, "the program to release the mouse");
            }
            window.Close();
        });
    }

    private void What_a_full_screen_program_draws_lands_where_it_puts_it_and_the_shells_screen_comes_back_after()
    {
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession shell) = Open(folder);
            TerminalScreen screen = shell.Screen;
            // Room for the program's twelve rows and the line it leaves the cursor on: the terminal given the frame.
            window.Perform(AppActions.MaximizeToolWindow);
            WaitForScreen(window, shell, s => s.Rows >= 13, "the terminal to take the frame");
            Run(window, "echo before");
            WaitForLine(shell, "before", "the line before the program");

            string columns = screen.Columns.ToString(CultureInfo.InvariantCulture);
            RunCase(window, "draw", columns);
            WaitForScreen(window, shell, s => s.IsAlternate && s.Lines[11].Cells[0].Rune == '漢', "the program to draw its screen");
            Assert.Equal(["1111111111", "22", "     33333", "!"], screen.Lines[..4].Select(l => l.Text()));
            Assert.True(screen.Lines[4..9].Select(l => l.Text()).SequenceEqual(["top", "b", "c", "d", "bottom"]),
                $"a line fed at the foot of a scroll region over rows 6 to 8 moved rows outside it:\n{Screen(shell)}");
            Cell[] colours = screen.Lines[9].Cells;
            Assert.Equal((1, CellFlags.Bold), (colours[0].Style.Fore, colours[0].Style.Flags));
            Assert.Equal(208, colours[1].Style.Fore);
            Assert.Equal(CellStyle.FromRgb(10, 20, 30), colours[2].Style.Fore);
            Assert.Equal(CellStyle.FromRgb(40, 50, 60), colours[3].Style.Fore);
            Assert.Equal((CellStyle.Default, 4), (colours[4].Style.Fore, colours[4].Style.Back));
            Assert.Equal(CellStyle.Plain, colours[5].Style);
            Assert.True(screen.Lines[10].Text().EndsWith("abcd", StringComparison.Ordinal) && screen.Lines[10].Wrapped,
                $"abcd at the right edge reads \"{screen.Lines[10].Text()}\"");
            Assert.True((screen.Lines[11].Cells[0].Width, screen.Lines[11].Cells[1].Width) == (2, 0),
                "the wide character at the edge was split across the rows rather than taken whole to the next");

            Ui.Press(window, "ENTER");
            WaitForScreen(window, shell, s => !s.IsAlternate && s.CursorColumn > 0 && s.Lines[s.CursorRow].Text().Trim().Length > 0, "the shell's screen back with its prompt");
            Assert.Contains("before", Lines(screen));
            Assert.Contains(Lines(screen), l => l.EndsWith($"draw {columns}", StringComparison.Ordinal));
            Assert.DoesNotContain(Lines(screen), l => l is "1111111111" or "     33333" or "bottom");
            window.Close();
        });
    }

    private void A_programs_questions_about_the_terminal_are_answered()
    {
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession shell) = Open(folder);
            // Where the cursor is, as a program asks before drawing, and what the terminal is, each answer read back.
            RunCase(window, "ask");
            WaitForLine(shell, "at 5;10 is ?62;22", "the program's answers");
            window.Close();
        });
    }

    private void Output_past_the_screen_goes_to_the_scrollback_which_find_searches_and_clear_buffer_leaves_only_the_prompt_at_the_top()
    {
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession shell) = Open(folder);
            TerminalScreen screen = shell.Screen;
            RunCase(window, "long", (screen.Columns + 4).ToString(CultureInfo.InvariantCulture));
            WaitForLine(shell, "200", "the program's lines");
            // Cleared before the shell's prompt came, the screen would be left empty, the prompt coming after it.
            WaitForPromptBelow(window, shell, "200");
            Assert.True(screen.Scrollback.Count > 0 && screen.LineAt(screen.FirstLine).Text() != "1",
                $"the program's first lines left nothing in the scrollback: it holds {screen.Scrollback.Count}");
            string wrapped = new string('0', screen.Columns + 4) + "7";
            Assert.Contains(wrapped, Lines(screen));

            // #2786: Find in the Terminal searches its scrollback, the editors' Find over the file shown staying shut.
            string notes = Path.Combine(window.Folder!, "notes.txt");
            File.WriteAllText(notes, wrapped + "\n");
            window.OpenFile(notes);
            Ui.Settle();
            Ui.Click(window.TerminalPanel.View);
            Ui.WaitFor(() => window.TerminalPanel.View.IsFocused, "the keys back in the Terminal clicked");
            if (OperatingSystem.IsMacOS())
            {
                Ui.Press(window, Ui.Shortcut(AppActions.Find));
            }
            else
            {
                // Ctrl+F is the shell's off the Mac: Find comes from the Edit menu there.
                Assert.Null(window.Actions.Run(AppActions.Find)?.Shown);
            }
            Passenger.App.Editors.FindBar find = window.TerminalPanel.Find;
            Ui.WaitFor(() => find.IsVisible && find.IsKeyboardFocusWithin, "the Terminal's Find to open with the keys");
            List<(string Words, Avalonia.Automation.AutomationLiveSetting Live)> heard = AccessibilityTests.Listen(window);
            window.KeyTextInput(wrapped);
            Ui.Settle();
            string said = Passenger.App.Editors.EditorWords.MatchHeard(at: 1, count: 1).Shown;
            Assert.True(heard.Any(h => h.Words.StartsWith(said, StringComparison.Ordinal)), $"what the Terminal's Find found was heard as {AccessibilityTests.Said(heard)}, not from \"{said}\"");
            TerminalView view = window.TerminalPanel.View;
            Assert.True(find.CountText == "1/1" && view.CurrentMatch == 0, $"the Terminal's Find counted \"{find.CountText}\" of the line wrapped in its scrollback");
            TerminalRange match = view.Matches[0];
            Assert.True(match.FromLine < screen.ScreenTop && match.ToLine == match.FromLine + 1 && match.ToColumn == 4,
                $"the match was placed at {match}, not over the scrollback's two rows the line wraps across");
            Assert.True(view.TopLine <= match.FromLine && match.ToLine < view.TopLine + screen.Rows, $"the Terminal shows lines from {view.TopLine}, not the match at {match.FromLine}");
            Assert.False(window.EditorArea.FindBar.IsVisible, "the editors' Find opened over notes.txt from the Terminal");
            Ui.Press(window, "ESCAPE");
            Ui.WaitFor(() => !find.IsVisible && view.IsFocused && view.Matches.Count == 0, "the Terminal's Find to close, the keys back in the Terminal");

            // #3801: what is chosen there is looked for as it is written, Regex left on or not.
            Run(window, "echo n.o nxo");
            long written = WaitForLine(shell, "n.o nxo", "the text to choose from");
            WaitForPromptBelow(window, shell, "n.o nxo");
            find.FindControl<Avalonia.Controls.Primitives.ToggleButton>("UseRegex")!.IsChecked = true;
            view.Select(written, 0, written, 2);
            Assert.Equal("n.o", view.SelectedText);
            Assert.Null(window.Actions.Run(AppActions.Find)?.Shown);
            Ui.WaitFor(() => find.IsVisible && find.IsKeyboardFocusWithin, "the Terminal's Find to open on what is chosen");
            Assert.True(find.CurrentQuery is { Regex: false, Text: "n.o" }, $"with n.o chosen and Regex left on, the Terminal's Find looks for {find.CurrentQuery}, a pattern that finds nxo too");
            Ui.Press(window, "ESCAPE");
            Ui.WaitFor(() => !find.IsVisible && view.IsFocused, "the Terminal's Find to close, the keys back in the Terminal");

            // #3803: Paste from History there types what is chosen into the shell, the file shown left as it is.
            Ui.Await(view.CopyAsync(), "n.o copied");
            Assert.Null(window.Actions.Run(AppActions.PasteFromHistory)?.Shown);
            Ui.WaitFor(() => window.Popup is Passenger.App.Vcs.ChoicePopup, "Paste from History's list over the Terminal");
            Ui.Press(window, "ENTER");
            WaitForScreen(window, shell, s => s.Lines[s.CursorRow].Text().EndsWith("n.o", StringComparison.Ordinal), "n.o typed at the shell's prompt");
            Assert.Equal(wrapped + "\n", window.EditorArea.Active!.Text.Snapshot.ToString());
            Ui.WaitFor(() => view.IsFocused, "the keys back in the Terminal");
            foreach (string back in (string[])["BACK", "BACK", "BACK"])
            {
                Ui.Press(window, back);
            }
            WaitForScreen(window, shell, s => !s.Lines[s.CursorRow].Text().EndsWith("n.o", StringComparison.Ordinal), "n.o taken back");

            // #2806: Replace greys in the Terminal, whose text its programs write, opening nothing; off the Mac its Ctrl+H is the shell's.
            Ui.AskRefused(window, AppActions.Replace, Refusals.OutputReadOnly, view, pressed: OperatingSystem.IsMacOS(), "Edit", "Find");
            Assert.False(find.IsVisible || window.EditorArea.FindBar.IsVisible, "Replace asked in the Terminal opened a find bar");

            // Find Word at Caret and Find in Selection grey there; Incremental Search opens the Terminal's own Find, empty.
            Ui.AskRefused(window, AppActions.FindWordAtCaret, Refusals.TerminalFindsTyped, view, pressed: OperatingSystem.IsMacOS(), "Edit", "Find");
            Ui.AskRefused(window, AppActions.FindInSelection, Refusals.TerminalFindsTyped, view, pressed: false, "Edit", "Find");
            if (OperatingSystem.IsMacOS())
            {
                Ui.Press(window, Ui.Shortcut(AppActions.IncrementalSearch));
            }
            else
            {
                // Ctrl+I is the shell's Tab off the Mac.
                Assert.Null(window.Actions.Run(AppActions.IncrementalSearch)?.Shown);
            }
            Ui.WaitFor(() => find.IsVisible && find.IsKeyboardFocusWithin && find.CurrentQuery.Text.Length == 0, "Incremental Search in the Terminal to open its Find empty, with the keys");
            Assert.False(window.EditorArea.FindBar.IsVisible, "Incremental Search in the Terminal opened the editors' Find over notes.txt");
            Ui.Press(window, "ESCAPE");
            Ui.WaitFor(() => !find.IsVisible && view.IsFocused, "the Terminal's Find to close again, the keys back in the Terminal");

            Ui.ChooseFromMenu(window.TerminalPanel.View, "Clear Buffer");
            Assert.Empty(screen.Scrollback);
            Assert.True(screen.CursorRow == 0 && screen.Lines[0].Text().Length > 0 && screen.Lines.Skip(1).All(l => l.Text().Length == 0),
                $"after Clear Buffer the screen is not the prompt alone at its top:\n{Screen(shell)}");
            Run(window, "echo after");
            WaitForLine(shell, "after", "a command run after the clear");
            window.Close();
        });
    }

    private void A_terminal_shown_as_the_window_is_made_starts_its_shell_in_the_folder_the_window_starts_on()
    {
        InFolder(folder =>
        {
            MainWindow window = new() { Width = 1200, Height = 800 };
            // Shown before any folder is open, as a theme's layout or the person's kept one shows it.
            window.ShowToolWindow(ToolWindowIds.Terminal);
            window.TerminalPanel.Shell = OperatingSystem.IsWindows() ? ("cmd.exe", []) : ("/bin/sh", []);
            Assert.True(Screenshot.Prepare(window, LaunchOptions.Parse([folder]), []), "The window never settled");
            Ui.WaitFor(() => window.TerminalPanel.Active is { IsRunning: true }, "the shell to start");
            TerminalSession shell = window.TerminalPanel.Active!;
            // A layout's Terminal takes no keys as it shows: a click in it gives them.
            Ui.Click(window.TerminalPanel.View);
            Ui.WaitFor(() => window.TerminalPanel.View.IsFocused, "the keys to go to the terminal clicked");

            Run(window, OperatingSystem.IsWindows() ? "echo %CD%" : "pwd");
            string where = PathNames.Canonical(folder);
            Ui.WaitFor(() => Screen(shell).Contains(where, StringComparison.Ordinal),
                () => $"the shell shown as the window was made started outside the folder it opened on:\n{Screen(shell)}");
            Assert.True(window.TerminalPanel.Tabs.Count == 1, $"{window.TerminalPanel.Tabs.Count} shells were started for the one window shown");
            window.Close();
        });
    }

    private void The_terminal_window_runs_a_shell_that_takes_typed_commands_and_hides_when_it_exits()
    {
        InFolder(folder =>
        {
            MainWindow window = Ui.OpenFolder(folder);
            window.TerminalPanel.Shell = OperatingSystem.IsWindows() ? ("cmd.exe", []) : ("/bin/sh", []);
            Ui.Run(window, AppActions.ShowTerminal);
            Ui.WaitFor(() => window.TerminalPanel.Active is { IsRunning: true }, "the shell to start");
            TerminalSession shell = window.TerminalPanel.Active!;
            Ui.WaitFor(() => window.TerminalPanel.View.IsFocused, "the keys to go to the terminal");

            window.KeyTextInput(OperatingSystem.IsWindows() ? "echo %CD%" : "pwd");
            Ui.Press(window, "ENTER");
            string where = PathNames.Canonical(folder);
            Ui.WaitFor(() => Screen(shell).Contains(where, StringComparison.Ordinal), $"the folder on the screen:\n{Screen(shell)}");

            Assert.True(shell.Screen.Columns > 80, $"{shell.Screen.Columns} columns");

            Ui.Press(window, "shift ESCAPE");
            Assert.False(window.DockHost.IsShown(ToolWindowIds.Terminal));
            Ui.Run(window, AppActions.ShowTerminal);
            Assert.True(window.DockHost.IsShown(ToolWindowIds.Terminal));

            Ui.WaitFor(() => window.TerminalPanel.View.IsFocused, "the terminal focused again");
            window.KeyTextInput("exit");
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => window.TerminalPanel.Tabs.Count == 0, "the tab to close");
            Assert.False(window.DockHost.IsShown(ToolWindowIds.Terminal));
            window.Close();
        });
    }

    private void An_emoji_takes_the_two_columns_the_shell_counts_so_the_text_after_it_stays_in_place()
    {
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession shell) = Open(folder);
            // A rocket (U+1F680), then a check mark (U+2705) and a lightning bolt (U+26A1), each two columns in zsh's count.
            RunCase(window, "emoji");
            long rocket = WaitForLine(shell, "\U0001F680x", "the rocket printed");
            Assert.True(shell.Screen.LineAt(rocket).Cells[2].Rune == 'x',
                $"x printed after a rocket stands in column {Array.FindIndex(shell.Screen.LineAt(rocket).Cells, c => c.Rune == 'x')}, not 2: the rocket overlaps it");
            TerminalLine marks = shell.Screen.LineAt(rocket + 1);
            Assert.True(marks.Text() == "\u2705\u26A1y" && marks.Cells[4].Rune == 'y',
                $"y printed after a check mark and a lightning bolt stands in column {Array.FindIndex(marks.Cells, c => c.Rune == 'y')}, not 4");
            window.Close();
        });
    }

    /// <summary>A word in Devanagari or Gurmukhi, which the terminal's font lacks, keeps the columns wcwidth counts (the
    /// cursor after it, a selection over them its text) and is drawn whole across them, its conjuncts joined: pra, a pa,
    /// a virama and a ra in two columns, inks far less than its pa with the virama and its ra drawn apart, as the virama
    /// goes and the ra becomes a stroke under the pa, where a cell drawn alone inked the same either way.</summary>
    [AvaloniaFact]
    public void A_Hindi_or_Punjabi_word_is_drawn_with_its_letters_joined_on_the_columns_the_program_counts()
    {
        foreach (string language in (string[])["hi", "pa"])
        {
            if (ScriptFonts.Lacking(UiLanguage.Of(language, LanguageSetting.Carried)!) is { } lacking)
            {
                Assert.Skip($"No installed face draws the script: {lacking.English}");
            }
        }
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession shell) = Open(folder);
            TerminalView view = window.TerminalPanel.View;
            RunCase(window, "conjuncts");
            long hindi = WaitForLine(shell, "प्रोसेस|", "Hindi's word printed");
            TerminalScreen screen = shell.Screen;
            WaitForScreen(window, shell, s => s.Lines[s.CursorRow].Text() == "प्रोसेस", "the program to wait after its word");
            Assert.True(screen.LineAt(hindi).Cells[5].Rune == '|' && screen.LineAt(hindi + 1).Cells[4].Rune == '|' && screen.CursorColumn == 5,
                $"प्रोसेस and ਪ੍ਰੋਸੈਸ took other columns than the five and four the program counts: | stands in {Array.FindIndex(screen.LineAt(hindi).Cells, c => c.Rune == '|')} "
                + $"and {Array.FindIndex(screen.LineAt(hindi + 1).Cells, c => c.Rune == '|')}, the cursor after the word in {screen.CursorColumn}");
            Drag(window, hindi, 0, hindi, 4);
            Assert.Equal("प्रोसेस", view.SelectedText);

            foreach ((long line, string pra) in (ReadOnlySpan<(long, string)>)[(hindi + 2, "प्र"), (hindi + 3, "ਪ੍ਰ")])
            {
                double whole = Ink(window, line, 0) + Ink(window, line, 1);
                double apart = Ink(window, line, 3) + Ink(window, line, 5);
                Assert.True(whole < apart * 0.85,
                    $"{pra} is drawn as its letters apart, its virama shown and its ra whole (ink {whole:F0} against {apart:F0} drawn apart): its conjunct is broken across its columns");
            }
            Ui.Press(window, "ENTER");
            window.Close();
        });
    }

    /// <summary>The ink of a line's cell where it is drawn: how far each of its pixels stands from the terminal's ground, summed.</summary>
    private static double Ink(MainWindow window, long line, int column) => Inks(window, line, column, 1).Sum(row => row.Sum());

    /// <summary>The longest stroke drawn across the cells a line draws from a column on, in cells: the most pixels side by
    /// side in one row of them inked at least a third as much as the most inked.</summary>
    private static double LongestStroke(MainWindow window, long line, int column, int columns)
    {
        double[][] inks = Inks(window, line, column, columns);
        double least = inks.Max(row => row.Max()) / 3;
        int longest = 0;
        foreach (double[] row in inks)
        {
            int run = 0;
            foreach (double ink in row)
            {
                run = least > 0 && ink >= least ? run + 1 : 0;
                longest = Math.Max(longest, run);
            }
        }
        return longest / CellSize(window.TerminalPanel.View).Width;
    }

    /// <summary>Where the ink of the cells a line draws from a column on begins and ends, in cells from their left, and
    /// the widest blank between, 0 for one stroke: every pixel across it inked somewhere at least a third as much as the
    /// most inked.</summary>
    private static (double From, double To, double Blank) Reach(MainWindow window, long line, int column, int columns)
    {
        double[][] inks = Inks(window, line, column, columns);
        double least = inks.Max(row => row.Max()) / 3;
        bool[] inked = [.. Enumerable.Range(0, inks[0].Length).Select(x => least > 0 && inks.Any(row => row[x] >= least))];
        int first = Array.IndexOf(inked, true);
        int last = Array.LastIndexOf(inked, true);
        double cell = CellSize(window.TerminalPanel.View).Width;
        int widest = 0;
        for (int x = Math.Max(0, first), blank = 0; x <= last; x++)
        {
            blank = inked[x] ? 0 : blank + 1;
            widest = Math.Max(widest, blank);
        }
        return (first / cell, (last + 1) / cell, first < 0 ? columns : widest / cell);
    }

    /// <summary>How far each pixel of the cells a line draws from a column on stands from the terminal's ground, row by
    /// row from their top, each row from the leftmost of them as they are drawn.</summary>
    private static double[][] Inks(MainWindow window, long line, int column, int columns)
    {
        TerminalView view = window.TerminalPanel.View;
        Color background = ((ISolidColorBrush)view.FindResource(window.ActualThemeVariant, TokenKeys.Terminal_Background)!).Color;
        Size cell = CellSize(view);
        double left = Enumerable.Range(column, columns).Min(each => view.PointOf(line, each).X) - (cell.Width / 2);
        double top = view.PointOf(line, column).Y - (cell.Height / 2);
        int width = (int)Math.Round(cell.Width * columns);
        List<Point> pixels = [];
        for (double y = top + 0.5; y < top + cell.Height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                pixels.Add(view.TranslatePoint(new Point(left + x + 0.5, y), window)!.Value);
            }
        }
        return [.. Ui.Pixels(window, pixels).Select(c => (double)Math.Max(Math.Abs(c.R - background.R), Math.Max(Math.Abs(c.G - background.G), Math.Abs(c.B - background.B)))).Chunk(width)];
    }

    /// <summary>A cell's size, from a line past the screen's last, whose cells stand in their columns whatever the rows hold.</summary>
    private static Size CellSize(TerminalView view)
    {
        long past = view.Session!.Screen.ScreenTop + view.Session.Screen.Rows;
        Point first = view.PointOf(past, 0);
        return new Size(view.PointOf(past, 1).X - first.X, view.PointOf(past + 1, 0).Y - first.Y);
    }

    /// <summary>#2826: a row holding Hebrew or Arabic is drawn in the order read, each right-to-left word right to left
    /// and a number in it left to right; an Arabic word is drawn joined, one unbroken stroke as wide as its cells (#2852),
    /// and one of letters that join nothing with a letter in each cell; the cursor stands after the row's text and, on
    /// a Hebrew word's first letter, at that word's right end; a drag over cells as they are seen chooses the letters
    /// drawn there, filled where they stand, and copies them in the order written; a match is filled there too.</summary>
    [AvaloniaFact]
    public void Arabic_and_Hebrew_among_English_are_drawn_in_the_order_read_with_Arabic_joined_and_pointed_at_where_they_are_seen()
    {
        foreach ((string script, int letter) in (ReadOnlySpan<(string, int)>)[("Arabic", 'ب'), ("Hebrew", 'ש')])
        {
            if (!FontManager.Current.TryMatchCharacter(letter, FontStyle.Normal, FontWeight.Normal, FontStretch.Normal, null, CultureInfo.InvariantCulture, out _))
            {
                Assert.Skip($"No installed face draws {script}'s letters");
            }
        }
        const string Hebrew = "abc שלום עולם 123 xyz|";
        const string Word = "تثبيت";
        const string Mixed = $"run {Word} 12 מהר";
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession shell) = Open(folder);
            window.ApplySettings(window.Settings with { TerminalCursorStyle = CursorShape.Block });
            TerminalView view = window.TerminalPanel.View;
            RunCase(window, "bidi");
            long hebrew = WaitForLine(shell, Hebrew, "Hebrew among English printed");
            TerminalScreen screen = shell.Screen;
            WaitForScreen(window, shell, s => s.Lines[s.CursorRow].Text() == Mixed && s.CursorColumn == 16, "the program to wait after its last row");
            long mixed = hebrew + 2;
            string Seen(long line)
            {
                TerminalLine row = screen.LineAt(line);
                return row.Order is { } order ? string.Concat(Enumerable.Range(0, row.Length).Select(place => row.TextOf(order.ColumnAt(place)))) : "the order written";
            }
            string Backwards(string text) => string.Concat(text.Reverse());
            (string seenHebrew, string seenMixed) = (Seen(hebrew), Seen(mixed));
            double joined = LongestStroke(window, hebrew + 1, 0, 5);
            double alone = Enumerable.Range(0, 5).Max(letter => LongestStroke(window, hebrew + 1, 6 + (letter * 2), 1));
            (double from, double to, double broken) = Reach(window, hebrew + 1, 0, 5);
            bool unbroken = broken == 0;
            (double houseFrom, double houseTo, _) = Reach(window, hebrew + 1, 16, 3);
            // Words whose lam and alef no letter joins: "the first", "no" and "Islam".
            (double firstFrom, double firstTo, double firstBlank) = Reach(window, hebrew + 1, 20, 5);
            (double noFrom, double noTo, _) = Reach(window, hebrew + 1, 26, 2);
            double islam = LongestStroke(window, hebrew + 1, 29, 7);
            // The name of God, whose lam, lam and heh are one ligature.
            (double godFrom, double godTo, double godBlank) = Reach(window, hebrew + 1, 37, 4);
            double god = LongestStroke(window, hebrew + 1, 37, 4);
            // Across a word and the one before it, the widest blank is the space between them.
            (double godBefore, double firstBefore) = (Reach(window, hebrew + 1, 29, 12).Blank, Reach(window, hebrew + 1, 16, 9).Blank);
            (double byGod, double byGodBefore) = (Reach(window, hebrew + 1, 42, 5).Blank, Reach(window, hebrew + 1, 37, 10).Blank);
            (double except, double exceptBefore) = (Reach(window, hebrew + 1, 48, 3).Blank, Reach(window, hebrew + 1, 42, 9).Blank);
            // A blank as measured takes an outline's faint edge for ground, so it runs a little past the room between two runs.
            const double Apart = Kashidas.Apart + 0.2;
            TestContext.Current.TestOutputHelper?.WriteLine($"{Word}'s longest stroke runs {joined:F2} cells, its longest letter's drawn alone {alone:F2}; "
                + $"its ink reaches from {from:F2} to {to:F2} of its five cells{(unbroken ? "" : ", broken between")}. الأول reaches from {firstFrom:F2} to "
                + $"{firstTo:F2} of its five, its widest blank {firstBlank:F2}, {firstBefore:F2} before it; لا from {noFrom:F2} to {noTo:F2} of its two; "
                + $"الإسلام's longest stroke runs {islam:F2}; الله reaches from {godFrom:F2} to {godTo:F2} of its four, its widest blank {godBlank:F2}, "
                + $"{godBefore:F2} before it, its longest stroke {god:F2}; بالله's widest blank {byGod:F2}, {byGodBefore:F2} before it; إلا's {except:F2}, "
                + $"{exceptBefore:F2} before it.");

            Size cell = CellSize(view);
            Color ground = ((ISolidColorBrush)view.FindResource(window.ActualThemeVariant, TokenKeys.Terminal_Background)!).Color;
            Color cursor = ((ISolidColorBrush)view.FindResource(window.ActualThemeVariant, TokenKeys.Terminal_Cursor)!).Color;
            // A place of the row, counted from its left as a person sees it: its middle, and the colour at its corner, clear of any letter's ink.
            long past = screen.ScreenTop + screen.Rows;
            Point Middle(int place) => view.TranslatePoint(new Point(view.PointOf(past, place).X, view.PointOf(mixed, 0).Y), window)!.Value;
            Color At(int place) => Ui.Pixel(window, Middle(place) - new Point((cell.Width / 2) - 1.5, (cell.Height / 2) - 1.5));
            (Color after, Color inText) = (At(16), At(4));

            Ui.Drag(window, Middle(11), Middle(12));
            string chosen = view.SelectedText;
            Color[] chosenFills = [At(11), At(12), At(7), At(8)];
            view.ClearSelection();
            view.ShowMatches([new TerminalRange(mixed, 13, mixed, 15)], -1, reveal: false);
            Ui.Settle();
            Color[] matchFills = [At(4), At(5), At(13), At(14)];
            view.ShowMatches([], -1, reveal: false);

            Ui.Press(window, "ENTER");
            WaitForScreen(window, shell, s => s.CursorColumn == 13, "the program to move the cursor onto the Hebrew word's first letter");
            (Color onLetter, Color atColumn) = (At(6), At(13));
            // The program ends before anything is held against what was seen, so a failure leaves nothing running in the folder.
            Ui.Press(window, "ENTER");
            WaitForPromptBelow(window, shell, Mixed);

            Assert.True(seenHebrew == $"abc 123 {Backwards("עולם")} {Backwards("שלום")} xyz|",
                $"Hebrew among English is drawn as \"{seenHebrew}\": its words read left to right, or stand elsewhere than a person reads them");
            Assert.True(seenMixed == $"run {Backwards("מהר")} 12 {Backwards(Word)}",
                $"English, Arabic, a number and Hebrew are drawn as \"{seenMixed}\": the number is turned with the words, or the words are not turned");
            Assert.True(joined > alone * 1.5,
                $"{Word}'s longest stroke runs {joined:F2} cells where its longest letter's drawn alone runs {alone:F2}: its letters are drawn apart, each in the form it has alone, not joined");
            Assert.True(from < 1.0 / 3 && to > 5 - (1.0 / 3) && unbroken,
                $"{Word} is drawn from {from:F2} to {to:F2} of the five cells the program gave it{(unbroken ? "" : ", its stroke broken between")}: "
                + "room is left beside it, so a line's words stand unevenly apart, or the kashidas widening it do not join its letters");
            Assert.True(houseFrom < 0.5 && houseTo > 2.5,
                $"دار, whose letters join nothing, is drawn from {houseFrom:F2} to {houseTo:F2} of its three cells: its letters stand together at one end, not one in each cell");
            Assert.True(Math.Abs(firstFrom - (5 - firstTo)) < 0.25 && firstBlank < Apart && firstBlank * 2 < firstBefore,
                $"الأول, whose lam and alef no letter joins, is drawn from {firstFrom:F2} to {firstTo:F2} of its five cells, its widest blank {firstBlank:F2}, "
                + $"{firstBefore:F2} before it: it stands at one end of them with room beside it, or its pieces stand as far apart as words, so it reads in two");
            Assert.True(Math.Abs(noFrom - (2 - noTo)) < 0.25,
                $"لا is drawn from {noFrom:F2} to {noTo:F2} of its two cells: its room is all on one side, so it stands nearer one neighbor than the other");
            Assert.True(islam < 3.5,
                $"الإسلام's longest stroke runs {islam:F2} cells, past the three of its seen, lam and alef: its room went into one long kashida");
            Assert.True(god < 2,
                $"الله's longest stroke runs {god:F2} cells: kashidas stand between its lams and its heh, breaking the ligature the name of God is drawn in");
            Assert.True(Math.Abs(godFrom - (4 - godTo)) < 0.25 && godBlank < Apart && godBlank * 2 < godBefore,
                $"الله is drawn from {godFrom:F2} to {godTo:F2} of its four cells, its alef {godBlank:F2} from the rest and {godBefore:F2} from the word before: "
                + "more room at one end than the other, or its alef as far from it as a word, so it reads as two");
            Assert.True(after == cursor && inText == ground, $"The cursor waiting after the row's text is not drawn after it at the 17th place ({after}), or is drawn in the text ({inText})");
            Assert.True(chosen == "يت", $"A drag over the two leftmost letters of {Word} as drawn chose \"{chosen}\", not its last two letters as written");
            Assert.True(chosenFills[0] != ground && chosenFills[1] != ground && chosenFills[2] == ground && chosenFills[3] == ground,
                $"The letters chosen are filled elsewhere than where they are drawn: their places and then their columns' own hold {string.Join(", ", chosenFills)}");
            Assert.True(matchFills[0] != ground && matchFills[1] != ground && matchFills[2] == ground && matchFills[3] == ground,
                $"A match over the Hebrew word is filled elsewhere than where the word is drawn: its places and then its columns' own hold {string.Join(", ", matchFills)}");
            Assert.True(onLetter == cursor && atColumn != cursor,
                $"The cursor on the Hebrew word's first letter is not drawn at the word's right end, the 7th place ({onLetter}), but at its column's ({atColumn})");
            window.Close();
        });
    }

    /// <summary>Text an input method composes (kana here, as Chinese comes by Pinyin) is drawn at the cursor, underlined, two
    /// columns a character, the input method's window opening at its cursor in it; none of it reaches the program, nor a
    /// key the input method takes (Enter, a candidate's number on the keypad), until it is committed, and the program then
    /// reads the committed text alone, under the kitty keyboard protocol as an agent's prompt asks, in the columns the
    /// composition took; a composition left as the keys go elsewhere is dropped.</summary>
    private void Text_an_input_method_composes_shows_at_the_cursor_and_reaches_the_program_only_as_it_is_committed()
    {
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession shell) = Open(folder);
            TerminalView view = window.TerminalPanel.View;
            TextInputMethodClientRequestedEventArgs asked = new() { RoutedEvent = InputElement.TextInputMethodClientRequestedEvent };
            view.RaiseEvent(asked);
            TextInputMethodClient client = asked.Client ?? throw new InvalidOperationException("The terminal gave the input method no client, so it composes nothing there");
            Assert.True(client.SupportsPreedit && client.TextViewVisual == view, "The terminal does not draw what the input method composes");

            RunCase(window, "typed", "1");
            WaitForScreen(window, shell, s => s.KeyboardFlags == TerminalKeys.Disambiguate && Lines(s).Contains("typed?"),
                "the program to wait for what is typed under the kitty keyboard protocol");
            TerminalScreen screen = shell.Screen;
            long line = screen.ScreenTop + screen.CursorRow;
            int column = screen.CursorColumn;
            Point CellAt(int at)
            {
                Point centre = view.PointOf(line, at);
                return new Point(centre.X - ((view.PointOf(line, at + 1).X - centre.X) / 2), centre.Y - ((view.PointOf(line + 1, at).Y - centre.Y) / 2));
            }
            void InputMethodAt(int at, string when)
            {
                Point expected = CellAt(at);
                Point told = client.CursorRectangle.TopLeft;
                Assert.True(Math.Abs(told.X - expected.X) < 0.01 && Math.Abs(told.Y - expected.Y) < 0.01,
                    $"{when}, the input method's window would open at {told}, not at column {at} of the cursor's row, {expected}");
            }
            InputMethodAt(column, "Before a composition");

            client.SetPreeditText("にほん");
            Ui.Settle();
            Color foreground = ((ISolidColorBrush)view.FindResource(window.ActualThemeVariant, TokenKeys.Terminal_Foreground)!).Color;
            double underline = view.PointOf(line + 1, 0).Y - view.PointOf(line, 0).Y;
            Color[] under = Ui.Pixels(window, [.. Enumerable.Range(column, 7).Select(at => view.TranslatePoint(view.PointOf(line, at) + new Point(0, (underline / 2) - 1.5), window)!.Value)]);
            Assert.True(under[..6].All(c => c == foreground) && under[6] != foreground,
                $"The composition is not drawn underlined over the six columns its three kana take from the cursor: [{string.Join(", ", under)}], the text {foreground}");
            InputMethodAt(column + 6, "Past three kana");

            foreach (PhysicalKey key in (PhysicalKey[])[PhysicalKey.Enter, PhysicalKey.NumPad1])
            {
                window.KeyPress(Key.ImeProcessed, RawInputModifiers.None, key, null);
                window.KeyRelease(Key.ImeProcessed, RawInputModifiers.None, key, null);
            }
            client.SetPreeditText("日本", 1);
            Ui.Settle();
            InputMethodAt(column + 2, "At the second of two Han characters");
            client.SetPreeditText(null);
            window.KeyTextInput("日本");
            Ui.Settle();
            InputMethodAt(column, "Once the composition was committed, before the program moved the cursor");
            client.SetPreeditText("ご");
            Ui.Settle();
            Ui.Click(window.GetVisualDescendants().OfType<TextBox>().First(t => t.IsEffectivelyVisible));
            Ui.Click(view, view.PointOf(line, column + 10));
            Assert.True(view.IsFocused && Ui.Pixel(window, view.TranslatePoint(view.PointOf(line, column) + new Point(0, (underline / 2) - 1.5), window)!.Value) != foreground,
                "A composition left as the keys went elsewhere is still drawn once they came back");
            window.KeyTextInput("q");
            WaitForLine(shell, "U+65E5 U+672C U+3054", "the committed text and what was half composed as the keys left, as the program read them");
            TerminalLine read = screen.LineAt(WaitForLine(shell, "日本ご|", "the text as the program wrote it back"));
            Assert.True(read.Cells[0].Width == 2 && read.Cells[2].Rune == '本' && read.Cells[6].Rune == '|',
                $"日本ご| took other columns than the composition did: [{string.Join("|", Enumerable.Range(0, 6).Select(read.TextOf))}]");
            WaitForScreen(window, shell, s => s.KeyboardFlags == 0, "the program's flags to go as it pops them");
            window.Close();
        });
    }

    private void A_long_line_reads_whole_after_the_terminal_narrows_and_widens_again_and_the_prompt_keeps_its_cursor()
    {
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession shell) = Open(folder);
            TerminalScreen screen = shell.Screen;
            int wide = screen.Columns;
            Assert.True(wide >= 100, $"the terminal has {wide} columns, too few for a line of 100");
            // The numbers 10 to 59 in a row: a line of 100 characters.
            string hundred = string.Concat(Enumerable.Range(10, 50));
            RunCase(window, "hundred");
            WaitForLine(shell, hundred, "the line of 100 printed");
            WaitForScreen(window, shell, s => s.CursorColumn > 0 && s.Lines[s.CursorRow].Text() != hundred, "the prompt after the program");
            window.KeyTextInput("echo kept");
            Ui.WaitFor(() => screen.Lines[screen.CursorRow].Text().EndsWith("echo kept", StringComparison.Ordinal), "the command typed");
            string prompt = screen.Lines[screen.CursorRow].Text();

            // Moved to the right side, as a drag of its stripe button moves it, the terminal is a side panel's width.
            DockHost dock = window.DockHost;
            dock.Move(dock[ToolWindowIds.Terminal], ToolAnchor.RightTop);
            Ui.WaitFor(() => screen.Columns < wide, "the terminal to narrow on the right side");
            Assert.True(screen.Columns < 100, $"on the right side the terminal has {screen.Columns} columns, room for the whole line");
            Assert.True(Lines(screen).Contains(hundred), $"at {screen.Columns} columns the line of 100 no longer reads whole, its rows joined:\n{Screen(shell)}");

            dock.Move(dock[ToolWindowIds.Terminal], ToolAnchor.BottomLeft);
            Ui.WaitFor(() => screen.Columns == wide, "the terminal to widen back at the bottom");
            Ui.Settle();
            Assert.True(Enumerable.Range(0, screen.Rows).Any(r => screen.Lines[r].Text() == hundred),
                $"widened again to {wide} columns, the line of 100 is not one row of the screen: the narrower width cut it\n{Screen(shell)}");
            Assert.True(screen.Lines[screen.CursorRow].Text() == prompt && screen.CursorColumn == prompt.Length,
                $"the cursor is at row {screen.CursorRow}, column {screen.CursorColumn}, not after the command typed ({prompt}):\n{Screen(shell)}");
            Ui.Press(window, "ENTER");
            WaitForLine(shell, "kept", "the command typed before the resizes to run");

            dock.Move(dock[ToolWindowIds.Terminal], ToolAnchor.RightTop);
            Ui.WaitFor(() => screen.Columns < wide, "the terminal to narrow again");
            RunCase(window, "size");
            WaitForLine(shell, $"{screen.Rows} {screen.Columns}", $"the program to count the terminal's {screen.Rows} rows and {screen.Columns} columns");
            window.Close();
        });
    }

    private void Scrolled_back_the_terminal_holds_its_place_as_output_arrives()
    {
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession shell) = Open(folder);
            TerminalView view = window.TerminalPanel.View;
            RunCase(window, "lines", "1", "300");
            WaitForLine(shell, "300", "the program's lines");
            WaitForPromptBelow(window, shell, "300");
            // Output that comes once the person is reading back: the program waits for a file the test makes.
            RunCase(window, "wait", "go", "1001", "1100");
            Ui.WaitFor(() => shell.Screen.Lines[shell.Screen.CursorRow].Text().Length == 0, "the loop to start waiting");

            // A notch scrolls back the lines the system says a notch moves.
            using IDisposable four = SystemWheel.StandIn(() => new WheelAsked(4, 3));
            Point middle = view.TranslatePoint(new Point(view.Bounds.Width / 2, view.Bounds.Height / 2), window)!.Value;
            for (int notch = 0; notch < 7; notch++)
            {
                window.MouseWheel(middle, new Vector(0, 1));
            }
            Ui.Settle();
            Assert.True(view.ScrolledBack == 28, $"seven notches of the wheel scrolled {view.ScrolledBack} lines back, not the 28 the system's four lines a notch move");
            string top = shell.Screen.LineAt(view.TopLine).Text();

            File.WriteAllText(Path.Combine(folder, "go"), string.Empty);
            WaitForLine(shell, "1100", "the hundred lines that came while scrolled back");
            Ui.Settle();
            Assert.True(view.ScrolledBack > 0, "the output scrolled the view back to the bottom while the person read back");
            Assert.True(shell.Screen.LineAt(view.TopLine).Text() == top,
                $"scrolled back to \"{top}\", the view moved to \"{shell.Screen.LineAt(view.TopLine).Text()}\" as 100 lines arrived");
            window.Close();
        });
    }

    private void A_selection_stays_on_its_text_as_output_streams_past_the_scrollbacks_limit()
    {
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession shell) = Open(folder);
            TerminalScreen screen = shell.Screen;
            string text = $"{TerminalScreen.ScrollbackLimit + 100}";
            RunCase(window, "lines", "1", text);
            WaitForLine(shell, text, "the program's lines");
            Assert.True(screen.Scrollback.Count == TerminalScreen.ScrollbackLimit, $"the scrollback holds {screen.Scrollback.Count} lines, short of its limit");
            WaitForPromptBelow(window, shell, text);
            RunCase(window, "wait", "go", "20001", "20100");
            Ui.WaitFor(() => screen.Lines[screen.CursorRow].Text().Length == 0, "the loop to start waiting");

            long chosen = WaitForLine(shell, text, "the program's last line");
            Drag(window, chosen, 0, chosen, text.Length - 1);
            Assert.Equal(text, window.TerminalPanel.View.SelectedText);
            File.WriteAllText(Path.Combine(folder, "go"), string.Empty);
            WaitForLine(shell, "20100", "the hundred lines streamed past the limit");
            Ui.Press(window, CopyKey);
            Assert.True(Ui.Clipboard(window) == text,
                $"the selection made on \"{text}\" copied \"{Ui.Clipboard(window)}\" once 100 more lines had dropped the oldest");
            window.Close();
        });
    }

    /// <summary>A log longer than the scrollback holds costs the window's thread nothing for each line past it: the line a
    /// full scrollback lets go is the next row. 30,000 lines allocate on the UI thread under 64 bytes a line more than
    /// 12,000, where a new row's cells alone take 16 bytes a column; the terminal is hidden meanwhile, so no frame counts.</summary>
    private void A_log_three_times_the_scrollback_costs_the_window_no_more_for_each_line_than_one_just_past_it()
    {
        long few = UiBytesForLog(12_000);
        long many = UiBytesForLog(30_000);
        long each = (many - few) / 18_000;
        TestContext.Current.TestOutputHelper?.WriteLine($"The log allocated {few / 1024:N0} KB on the UI thread for 12,000 lines, {many / 1024:N0} KB for 30,000: {each} bytes for each line more.");
        Assert.True(each < 64,
            $"30,000 lines of a log allocated {many / 1024:N0} KB on the UI thread, 12,000 {few / 1024:N0} KB: {each} bytes for each line more, a row made new for each");
    }

    /// <summary>What a log of some lines allocates on the UI thread from its start to its last line, the terminal hidden.</summary>
    private static long UiBytesForLog(int lines)
    {
        long allocated = 0;
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession shell) = Open(folder);
            RunCase(window, "log", "go", lines.ToString(CultureInfo.InvariantCulture));
            Ui.WaitFor(() => shell.Screen.Lines[shell.Screen.CursorRow].Text().Length == 0, "the program to start waiting");
            Ui.Press(window, "shift ESCAPE");
            Assert.False(window.DockHost.IsShown(ToolWindowIds.Terminal), "the terminal is still shown after Shift+Escape");
            Ui.Settle();
            long before = GC.GetAllocatedBytesForCurrentThread();
            File.WriteAllText(Path.Combine(folder, "go"), string.Empty);
            Ui.WaitFor(() => Done(shell.Screen), $"the log's {lines} lines");
            allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            string last = $"line {lines:D7} of the build";
            Assert.True(Lines(shell.Screen).Any(l => l.StartsWith(last, StringComparison.Ordinal)), $"the log's last line, {last}, is not in the terminal:\n{Screen(shell)}");
            window.Close();
        });
        return allocated;

        // Read from the cells, so the looks while the log comes allocate nothing of their own.
        static bool Done(TerminalScreen screen)
        {
            foreach (TerminalLine line in screen.Lines)
            {
                Cell[] cells = line.Cells;
                if (cells.Length > 4 && cells[0].Rune == 'd' && cells[1].Rune == 'o' && cells[2].Rune == 'n' && cells[3].Rune == 'e' && cells[4].Rune == 0)
                {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>A log in colour streaming up a full screen costs a frame on the UI thread what a frame with one row of an
    /// empty screen written again costs, and what drawing each other row as it was shaped records, under 2 KB a row where
    /// shaping one of these takes tens; so does a full-screen program drawing its whole screen again with one row changed.</summary>
    private void A_log_in_colour_streaming_up_the_screen_costs_a_frame_what_one_changed_row_does()
    {
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession shell) = Open(folder);
            window.Perform(AppActions.MaximizeToolWindow);
            WaitForScreen(window, shell, s => s.Rows >= 24 && s.Columns >= 80, "the terminal to take the frame");
            int rows = shell.Screen.Rows;
            long row = UiBytesForLines(window, shell, "row", rows);
            long log = UiBytesForLines(window, shell, "scroll", rows);
            long redrawn = UiBytesForLines(window, shell, "redraw", rows);
            TestContext.Current.TestOutputHelper?.WriteLine($"A frame allocated {row / 1024.0:N1} KB on the UI thread for one row of an empty screen written again, "
                + $"{log / 1024.0:N1} KB for a line streaming up a full screen of {rows} rows, {redrawn / 1024.0:N1} KB for that screen drawn again with one row changed.");
            long most = row + (rows * 2048);
            Assert.True(log < most,
                $"Each frame of a log in colour streaming up {rows} rows allocated {log / 1024.0:N1} KB on the UI thread, where one with a row of an empty screen written again allocated {row / 1024.0:N1} KB: every row was shaped again");
            Assert.True(redrawn < most,
                $"Each frame of a screen of {rows} rows in colour drawn again with one row changed allocated {redrawn / 1024.0:N1} KB on the UI thread, where one with a row of an empty screen written again allocated {row / 1024.0:N1} KB: every row written was shaped again");
            window.Close();
        });
    }

    /// <summary>What a frame of the colours case allocates on the UI thread, the least of twenty, each drawing a line
    /// the program brought once the test made its file.</summary>
    private static long UiBytesForLines(MainWindow window, TerminalSession shell, string mode, int rows)
    {
        string folder = window.Folder!;
        int at = mode == "scroll" ? rows - 1 : 0;
        int number = mode == "scroll" ? rows : 1;
        RunCase(window, "colours", mode, rows.ToString(CultureInfo.InvariantCulture));
        WaitForScreen(window, shell, s => s.IsAlternate && Numbered(s.Lines[at], number), $"the {mode} case's first lines");
        string[] next = [.. Enumerable.Range(1, 23).Select(i => Path.Combine(folder, $"next-{i}"))];
        long least = long.MaxValue;
        for (int step = 0; step < next.Length; step++)
        {
            Ui.Settle();
            long before = GC.GetAllocatedBytesForCurrentThread();
            File.WriteAllBytes(next[step], []);
            number++;
            Ui.PumpUntil(() => Numbered(shell.Screen.Lines[at], number), "the case's next line");
            Ui.Draw();
            // The first lines are the first of everything they draw.
            if (step >= 3)
            {
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }
        }
        File.WriteAllBytes(Path.Combine(folder, "done"), []);
        WaitForScreen(window, shell, s => !s.IsAlternate, "the shell's screen back after the case");
        foreach (string made in next)
        {
            File.Delete(made);
        }
        File.Delete(Path.Combine(folder, "done"));
        return least;
    }

    /// <summary>Whether a row begins with a line's four-digit number, read from its cells, so a look allocates nothing.</summary>
    private static bool Numbered(TerminalLine line, int number)
    {
        Cell[] cells = line.Cells;
        for (int i = 3; i >= 0; i--, number /= 10)
        {
            if (cells[i].Rune != '0' + (number % 10))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>The terminal's Copy: Cmd+C on the Mac, Ctrl+Shift+C elsewhere.</summary>
    private static string CopyKey => OperatingSystem.IsMacOS() ? "meta C" : "control shift C";
}
