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

/// <summary>What is typed, pasted or dropped in the Terminal: keys sent as xterm sends them and taken ahead of the IDE
/// only as meant, pastes that stay text, and nothing reaching a shell to run that the person did not type.</summary>
[AboutMacOS]
public sealed class TerminalKeysTests
{
    /// <summary>Keys reach a program in the terminal as xterm sends them in either cursor mode, Enter with each
    /// modifier and Ctrl+J as it asked for them whatever the keymap binds, while every tool window's shortcut still
    /// opens it; and the terminal takes the keys from the file only when the person shows it, a window opening on a
    /// kept layout with the terminal open giving the file it opens the keys; and chosen in a list it always shows.</summary>
    [AvaloniaFact]
    public void The_keys_reach_the_program_in_the_terminal_and_the_ide_only_as_meant()
    {
        Flow.StepApart<TerminalKeysTests>("keys reach a program as xterm sends them in either cursor mode", t => t.Keys_reach_a_program_as_xterm_sends_them_in_either_cursor_mode());
        Flow.StepApart<TerminalKeysTests>("enter with each modifier and Ctrl J reach a program as it asked for them in every keymap", t => t.Enter_with_each_modifier_and_Ctrl_J_reach_a_program_as_it_asked_for_them_in_every_keymap(KeymapPreset.IntelliJ));
        Flow.StepApart<TerminalKeysTests>("every tool window's shortcut opens it while the terminal has the keys", t => t.Every_tool_windows_shortcut_opens_it_while_the_terminal_has_the_keys());
        Flow.StepApart<TerminalKeysTests>("a window opening on a kept layout with the terminal open gives the file it opens the keys", t => t.A_window_opening_on_a_kept_layout_with_the_terminal_open_gives_the_file_it_opens_the_keys());
        Flow.StepApart<TerminalKeysTests>("the terminal shown by its stripe button takes the keys from the file", t => t.The_terminal_shown_by_its_stripe_button_takes_the_keys_from_the_file());
        Flow.StepApart<KeysPlaceTests>("the Terminal chosen in a list shows whatever had the keys, and its shortcut and icon alone hide it", t => t.The_terminal_chosen_in_a_list_shows_whatever_had_the_keys_and_its_shortcut_and_icon_alone_hide_it());
        Flow.StepApart<TerminalKeysTests>("a terminal's tab is called after what runs in it, then its folder, or what the person named it, which comes back with the folder", t => t.A_terminals_tab_is_called_after_what_runs_in_it_then_its_folder_or_what_the_person_named_it());
        Flow.StepApart<TerminalKeysTests>("closing a terminal a program runs in, or its window, asks first and a shell at its prompt closes at once", t => t.Closing_a_terminal_a_program_runs_in_or_its_window_asks_first_and_a_shell_at_its_prompt_closes_at_once());
    }

    /// <summary>Nothing reaches a terminal's shell to run that the person did not mean: a dropped file whose name holds
    /// a command is read as its name, and what Passenger took out of its environment and a tmux or screen it was
    /// started in reach no shell or run.</summary>
    [AvaloniaFact]
    public void Nothing_reaches_a_terminals_shell_to_run_that_the_person_did_not_type()
    {
        Flow.StepApart<TerminalKeysTests>("a file dropped on the terminal whose name holds a command is read as its name and nothing runs", t => t.A_file_dropped_on_the_terminal_whose_name_holds_a_command_is_read_as_its_name_and_nothing_runs());
        Flow.StepApart<TerminalKeysTests>("what Passenger takes out of its environment as it starts reaches no shell in its terminal", t => t.What_Passenger_takes_out_of_its_environment_as_it_starts_reaches_no_shell_in_its_terminal());
        Flow.StepApart<TerminalKeysTests>("a tmux or screen Passenger was started in reaches no shell or run in its terminal", t => t.A_tmux_or_screen_Passenger_was_started_in_reaches_no_shell_or_run_in_its_terminal());
    }

    /// <summary>A program other than the shell would go with its terminal, its unsaved text or work with it (#3611): the tab's ×
    /// and the window's close ask first, naming it, Enter keeping it; one stopped by Ctrl+Z, its shell back at the prompt, is
    /// asked about too. A shell waiting at its prompt closes at once.</summary>
    private void Closing_a_terminal_a_program_runs_in_or_its_window_asks_first_and_a_shell_at_its_prompt_closes_at_once()
    {
        InFolder(folder =>
        {
            MainWindow window = new() { Width = 1200, Height = 800, StartsLanguageServer = false, Unseen = false };
            window.Show();
            window.OpenFolder(folder);
            Ui.Settle();
            TerminalSession shell = OpenTerminal(window, OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh", []);
            Ui.AwaitPumped(window.TerminalPanel.NewSessionAsync(), "a second shell");
            Ui.WaitFor(() => window.TerminalPanel.Active!.Screen.CursorColumn > 0, "the second shell's prompt");
            Ui.Click(CloseOfShown());
            Assert.True(window.TerminalPanel.Tabs.Count == 1 && window.OwnedWindows.Count == 0, "A shell waiting at its prompt did not close at once");

            int process = shell.ProcessId!.Value;
            (string command, string name) = OperatingSystem.IsWindows() ? ("ping -n 600 127.0.0.1", "ping") : ("sleep 600", "sleep");
            Run(window, command);
            Ui.WaitFor(Runs, () => $"{name} to run in the terminal, whose programs are [{string.Join(", ", window.TerminalPanel.Programs)}]");
            Ui.Click(CloseOfShown());
            Kept("its tab's ×");
            window.Close();
            Kept("the window's close");
            if (!OperatingSystem.IsWindows())
            {
                shell.Write("\u001a");
                Ui.WaitFor(() => DotnetProcesses.ShellInFront(shell.ProcessId!.Value) == true, "the shell back in front of the program stopped");
                Assert.True(Runs(), $"A program stopped by Ctrl+Z, which ends with its shell, is not among the terminal's programs, [{string.Join(", ", window.TerminalPanel.Programs)}]");
            }
            window.Close();
            ConfirmDialog agreed = Asked("the window's close");
            Ui.Click(agreed.GetVisualDescendants().OfType<Button>().Single(b => Ui.WordsOf(b) == WindowWords.EndAndClose.Shown));
            Assert.False(window.IsVisible, "The person agreed to end what runs in the terminal, and the window stayed open");
            Ui.WaitFor(() => !DotnetProcesses.Runs(process), "the terminal's shell to end with its window");

            bool Runs() => window.TerminalPanel.Programs is [var only] && only.Equals(name, StringComparison.OrdinalIgnoreCase);

            Button CloseOfShown() => window.TerminalPanel.HeaderTools.GetVisualDescendants().OfType<Button>()
                .Single(b => b.Classes.Contains(StyleClasses.TabClose) && b.DataContext == window.TerminalPanel.ActiveTab);

            void Kept(string by)
            {
                Ui.Press(Asked(by), "ENTER");
                Assert.True(window.IsVisible && window.OwnedWindows.Count == 0 && window.TerminalPanel.Tabs.Count == 1 && shell.IsRunning && Runs(), $"Enter on the question {by} asked ended {name}");
            }

            ConfirmDialog Asked(string by)
            {
                Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(), $"the question before {by} ends {name}");
                return DialogButtonsTests.Check(window.OwnedWindows.OfType<ConfirmDialog>().Single());
            }
        });
    }

    private void Keys_reach_a_program_as_xterm_sends_them_in_either_cursor_mode()
    {
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession shell) = Open(folder);
            RunCase(window, "keys");
            WaitForLine(shell, "keys?", "the program to wait for its keys");
            // Shift+F10 is a program's on macOS alone: elsewhere it opens the terminal's menu.
            string[] own = OperatingSystem.IsMacOS() ? ["shift F10"] : [];
            string read = own.Length > 0 ? "^[[A^[[1;5C^[[3~^[[Z^[[21;2~" : "^[[A^[[1;5C^[[3~^[[Z";
            foreach (string key in (string[])["UP", "control RIGHT", "DELETE", "shift TAB", .. own, "ENTER"])
            {
                Ui.Press(window, key);
            }
            WaitForLine(shell, read, "the keys as the program read them");
            Ui.Press(window, "control C");
            WaitForPromptBelow(window, shell, read);

            RunCase(window, "keys", "application");
            WaitForScreen(window, shell, s => s.ApplicationCursorKeys && s.Lines.Count(l => l.Text() == "keys?") == 2, "the program to wait in the application cursor mode");
            Ui.Press(window, "UP");
            Ui.Press(window, "ENTER");
            WaitForLine(shell, "^[OA", "Up as the program read it in the application cursor mode");
            Ui.Press(window, "control C");
            window.Close();
        });
    }

    /// <summary>Enter held with each modifier, Enter alone and Ctrl+J reach a program in every keymap, no IDE shortcut taking
    /// one from the terminal: as xterm sends them (Ctrl+J a line feed), one line feed after each Return in new line mode
    /// (on Windows where the program set DISABLE_NEWLINE_AUTO_RETURN too), then as the kitty keyboard protocol's keys once
    /// asked, Enter alone a carriage return. The program asks for disambiguation and alternate keys, as OpenCode's library
    /// does, and is told disambiguation alone is in force; its flags go when it pops them.</summary>
    private void Enter_with_each_modifier_and_Ctrl_J_reach_a_program_as_it_asked_for_them_in_every_keymap(KeymapPreset keymap)
    {
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession shell) = Open(folder);
            try
            {
                window.ApplySettings(window.Settings with { Keymap = keymap });
                Ui.Settle();
                Assert.True(window.TerminalPanel.View.IsFocused, $"Choosing the {keymap} keymap took the keys from the terminal");
                string[] keys = ["shift ENTER", "control ENTER", "alt ENTER", "control shift ENTER", "alt shift ENTER", "control J", "ENTER"];
                // Option on the Mac types rather than sends ESC, so xterm's Alt+Enter is Enter there.
                string alt = OperatingSystem.IsMacOS() ? "" : "^[";

                RunCase(window, "keyboard");
                WaitForLine(shell, "keyboard?", "the program to wait for its keys");
                Press(window, keys);
                string legacy = $"^M^M{alt}^M^M{alt}^M^J^M";
                WaitForScreen(window, shell, s => Lines(s).Contains(legacy), $"the keys as xterm sends them, {legacy}, read by a program that never asked for more");
                WaitForPromptBelow(window, shell, legacy);

                RunCase(window, "keyboard", "newline");
                WaitForScreen(window, shell, s => Lines(s).Count(l => l == "keyboard?") == 2, "the program to wait for its keys in new line mode");
                Press(window, keys);
                string newLine = $"^M^J^M^J{alt}^M^J^M^J{alt}^M^J^J^M^J";
                WaitForScreen(window, shell, s => Lines(s).Contains(newLine), $"the keys as xterm sends them in new line mode, each Return a carriage return and a line feed, {newLine}");
                WaitForPromptBelow(window, shell, newLine);
                int asked = 2;
                if (OperatingSystem.IsWindows())
                {
                    // ConPTY's host takes new line mode itself once the program sets DISABLE_NEWLINE_AUTO_RETURN, and adds a line feed of its own to a Return.
                    RunCase(window, "keyboard", "newline", "noautoreturn");
                    asked++;
                    WaitForScreen(window, shell, s => Lines(s).Count(l => l == "keyboard?") == asked, "the program to wait for its keys in new line mode, DISABLE_NEWLINE_AUTO_RETURN set");
                    Press(window, keys);
                    WaitForScreen(window, shell, s => Lines(s).Count(l => l == newLine) == 2,
                        $"the keys in new line mode with DISABLE_NEWLINE_AUTO_RETURN set read as without it, each Return one carriage return and line feed, {newLine}");
                    WaitForPromptBelow(window, shell, newLine);
                }

                RunCase(window, "keyboard", "5");
                WaitForLine(shell, "flags 1", "the program told disambiguation alone is in force");
                WaitForScreen(window, shell, s => s.KeyboardFlags == TerminalKeys.Disambiguate && Lines(s).Count(l => l == "keyboard?") == asked + 1,
                    "the program to wait for its keys under the kitty keyboard protocol");
                Press(window, keys);
                string kitty = "^[[13;2u^[[13;5u^[[13;3u^[[13;6u^[[13;4u^[[106;5u^M";
                WaitForScreen(window, shell, s => Lines(s).Contains(kitty), $"the keys as the kitty keyboard protocol sends them, {kitty}");
                WaitForScreen(window, shell, s => s.KeyboardFlags == 0, "the program's flags to go as it pops them");
                WaitForPromptBelow(window, shell, kitty);
                Run(window, "echo after");
                WaitForLine(shell, "after", "a command Enter runs once the program has ended");
            }
            finally
            {
                // The keymap in force is the process's; the next test starts on the platform's own.
                window.ApplySettings(window.Settings with { Keymap = KeymapPreset.VisualStudio });
                window.Close();
            }

            static void Press(MainWindow window, string[] keys)
            {
                foreach (string key in keys)
                {
                    Ui.Press(window, key);
                }
                window.KeyTextInput("q");
            }
        });
    }

    /// <summary>The person's window on the layout they left with the Terminal open, starting as it shows on a folder and a
    /// file, gives the file's editor the keys, and what is typed goes into the file.</summary>
    private void A_window_opening_on_a_kept_layout_with_the_terminal_open_gives_the_file_it_opens_the_keys()
    {
        string state = TestFolders.Create("terminal-state-");
        try
        {
            MainWindow first = new() { Width = 1200, Height = 800, StateFolder = state, StartsLanguageServer = false };
            first.Show();
            first.KeepLayout();
            first.DockHost.Show(ToolWindowIds.Terminal);
            first.TerminalPanel.Shell = OperatingSystem.IsWindows() ? ("cmd.exe", []) : ("/bin/sh", []);
            Ui.Settle();
            first.Close();
            Ui.Settle();

            MainWindow window = new() { Width = 1200, Height = 800, StateFolder = state, StartsLanguageServer = false };
            window.KeepLayout();
            OpensWithTheKeysInTheFile(window, startsAsItShows: true);
        }
        finally
        {
            TestFolders.Delete(state);
        }
    }

    /// <summary>Opens a window whose layout shows the Terminal on a folder and a file in it, started after it shows or as it
    /// shows, and finds the file's editor with the keys once the Terminal's shell has started, and typed text in the file.</summary>
    private static void OpensWithTheKeysInTheFile(MainWindow window, bool startsAsItShows)
    {
        InFolder("terminal-keys-", folder =>
        {
            string notes = Path.Combine(folder, "notes.txt");
            File.WriteAllText(notes, "written\n");
            Assert.True(window.DockHost.IsShown(ToolWindowIds.Terminal), "The layout did not show the Terminal as the window was made");
            window.TerminalPanel.Shell = OperatingSystem.IsWindows() ? ("cmd.exe", []) : ("/bin/sh", []);
            LaunchOptions launch = LaunchOptions.Parse([folder, "--file", notes]);
            if (startsAsItShows)
            {
                window.Opened += (_, _) => window.Start(launch);
                window.Show();
                Ui.Settle();
            }
            else
            {
                Assert.True(Screenshot.Prepare(window, launch, []), "The window never settled");
            }
            Ui.WaitFor(() => window.TerminalPanel.Active is { IsRunning: true } shell && shell.Screen.CursorColumn > 0, "the Terminal's shell to prompt");
            Ui.Settle();
            string how = startsAsItShows ? "started as it showed" : "started after it showed";
            Assert.True(window.EditorArea.Active?.Path == PathNames.Canonical(notes) && window.EditorArea.CodeEditor.IsKeyboardFocusWithin && !window.TerminalPanel.View.IsFocused,
                $"The window {how} on notes.txt left the keys {(window.TerminalPanel.View.IsFocused ? "in the Terminal its layout showed" : "away from the file")}, the file shown {window.EditorArea.Active?.Path}");

            window.KeyTextInput("typed-into-the-file");
            Ui.Settle();
            Assert.True(window.EditorArea.CodeEditor.Document.Snapshot.ToString().Contains("typed-into-the-file", StringComparison.Ordinal)
                && !Screen(window.TerminalPanel.Active!).Contains("typed-into-the-file", StringComparison.Ordinal),
                $"What was typed in the window {how} went to the shell rather than the file:\n{Screen(window.TerminalPanel.Active!)}");
            window.Close();
        });
    }

    /// <summary>The Terminal shown by a click on its stripe's button takes the keys from the file, as its action gives them,
    /// so what is typed next goes to its shell.</summary>
    private void The_terminal_shown_by_its_stripe_button_takes_the_keys_from_the_file()
    {
        InFolder(folder =>
        {
            string notes = Path.Combine(folder, "notes.txt");
            File.WriteAllText(notes, "written\n");
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            window.TerminalPanel.Shell = OperatingSystem.IsWindows() ? ("cmd.exe", []) : ("/bin/sh", []);
            window.OpenFile(notes);
            Ui.Settle();
            Assert.True(window.EditorArea.CodeEditor.IsKeyboardFocusWithin, "The file opened without the keys");

            Ui.Click(window.DockHost.GetVisualDescendants().OfType<ToggleButton>().First(b => Equals(b.Tag, ToolWindowIds.Terminal)));
            Ui.WaitFor(() => window.TerminalPanel.Active is { IsRunning: true } shell && shell.Screen.CursorColumn > 0, "the Terminal's shell to prompt");
            Ui.WaitFor(() => window.TerminalPanel.View.IsFocused, "the keys to go to the Terminal its stripe's button showed");
            window.Close();
        });
    }

    private void Every_tool_windows_shortcut_opens_it_while_the_terminal_has_the_keys()
    {
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession _) = Open(folder);
            // Run, Git and Bookmarks by their one-key shortcuts (Alt+4, Alt+9 and Ctrl+`; Cmd+4, Cmd+9 and Ctrl+` on macOS).
            foreach ((string action, string shown) in new[] { (AppActions.ShowRun, ToolWindowIds.Run), (AppActions.ShowGit, ToolWindowIds.Git), (AppActions.ShowBookmarks, ToolWindowIds.Bookmarks) })
            {
                window.ShowToolWindow(ToolWindowIds.Terminal);
                window.TerminalPanel.FocusView();
                Ui.WaitFor(() => window.TerminalPanel.View.IsFocused, "the keys to go to the terminal");
                Passenger.Editor.Keystroke keys = window.Actions.Keymap.ShortcutsFor(action).First(s => s.Second is null).First;
                Ui.Press(window, keys.Notation());
                Assert.True(window.DockHost.IsShown(shown), $"{keys.Display().Shown}, pressed in the terminal, went to the shell rather than opening the {shown} window");
            }

            // Shift+F10 opens the terminal's own menu, as it opens every place's, on macOS only as the person's own shortcut.
            window.ShowToolWindow(ToolWindowIds.Terminal);
            window.TerminalPanel.FocusView();
            Ui.WaitFor(() => window.TerminalPanel.View.IsFocused, "the keys to go to the terminal");
            if (OperatingSystem.IsMacOS())
            {
                Ui.Run(window, AppActions.ShowContextMenu);
                Assert.True(window.TerminalPanel.View is { IsFocused: true, ContextMenu.IsOpen: false }, "Shift+F10, which no Mac program opens a menu by, was kept from the shell");
                window.ApplySettings(window.Settings.WithOwnShortcuts(new() { [AppActions.ShowContextMenu] = ["shift F10"] }));
                Ui.Settle();
            }
            Ui.Run(window, AppActions.ShowContextMenu);
            Assert.True(window.TerminalPanel.View.ContextMenu is { IsOpen: true, IsKeyboardFocusWithin: true }, "Show Context Menu's keys, pressed in the terminal, opened no menu of the terminal's with the keys in it");
            Ui.Press(window, "ESCAPE");
            Assert.True(window.TerminalPanel.View is { IsFocused: true, ContextMenu.IsOpen: false }, "Escape in the terminal's menu did not close it and give the terminal its keys back");

            // Next Tab and Previous Tab step the shells' tabs round, the keys staying with the shell shown.
            window.ShowToolWindow(ToolWindowIds.Terminal);
            window.Perform(AppActions.NewTerminalSession);
            Ui.WaitFor(() => window.TerminalPanel.Tabs.Count == 2 && window.TerminalPanel.View.IsFocused, "a second shell's tab with the keys");
            foreach ((string action, int step) in new[] { (AppActions.NextTab, 1), (AppActions.PreviousTab, -1) })
            {
                Passenger.Editor.Keystroke keys = window.Actions.Keymap.ShortcutsFor(action).First(s => s.Second is null).First;
                int from = window.TerminalPanel.Tabs.ToList().IndexOf(window.TerminalPanel.ActiveTab!);
                Ui.Press(window, keys.Notation());
                TerminalTab? shown = window.TerminalPanel.ActiveTab;
                Ui.WaitFor(() => window.TerminalPanel.View.IsFocused, () => $"the keys to stay with the terminal after {keys.Display().Shown}");
                Assert.True(shown == window.TerminalPanel.Tabs[(from + step + 2) % 2],
                    $"{keys.Display().Shown}, pressed in the terminal, left the shell of tab {from + 1} of 2 shown rather than stepping to the {(step > 0 ? "next" : "previous")} one");
            }
            window.Close();
        });
    }

    [AvaloniaFact]
    public void A_paste_cannot_end_its_own_bracket_and_run_the_line_after_it()
    {
        // zsh's line editor brackets pastes (as the Mac's own shell, it is always there on a Mac).
        Assert.SkipUnless(File.Exists("/bin/zsh"), "zsh, whose line editor asks for bracketed pastes, is not installed here");
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession shell) = Open(folder, "/bin/zsh", "-f");
            Ui.WaitFor(() => shell.Screen.BracketedPaste, "zsh to ask for bracketed pastes");

            // A clipboard that ends the bracket itself, then a line to run, as a web page can put there.
            Copy(window, "echo a\x1b[201~\rtouch hacked\n");
            Ui.Press(window, PasteKey);
            Ui.WaitFor(() => shell.Screen.ScreenText().Contains("touch hacked", StringComparison.Ordinal), $"the paste in zsh's line:\n{shell.Screen.ScreenText()}");

            // The paste is text in the line being edited, which Ctrl+C throws away; anything run would have run by the answer.
            Ui.Press(window, "control C");
            window.KeyTextInput("echo checked-$((6*7))");
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => shell.Screen.ScreenText().Contains("checked-42", StringComparison.Ordinal), $"zsh's answer:\n{shell.Screen.ScreenText()}");
            Assert.False(File.Exists(Path.Combine(folder, "hacked")), "the paste ended its own bracket and ran the line after it");
            window.Close();
        });
    }

    /// <summary>A file whose name holds a command, dropped on the terminal's own shell (PowerShell on Windows, sh elsewhere),
    /// is read by the shell as its name: its name is echoed as it is, and the command never runs.</summary>
    private void A_file_dropped_on_the_terminal_whose_name_holds_a_command_is_read_as_its_name_and_nothing_runs()
    {
        InFolder(folder =>
        {
            string name = OperatingSystem.IsWindows() ? "$(New-Item ran) it's.txt" : "$(touch ran) it's.txt";
            string dropped = Path.Combine(folder, name);
            File.WriteAllText(dropped, "dropped\n");
            (string shellProgram, string[] arguments) = OperatingSystem.IsWindows() ? TerminalSession.DefaultShell() : ("/bin/sh", []);
            (MainWindow window, TerminalSession shell) = Open(folder, shellProgram, arguments);
            window.KeyTextInput(OperatingSystem.IsWindows() ? "Split-Path -Leaf " : "basename ");
            Ui.Drop(window, window.TerminalPanel.View, dropped);
            Ui.Press(window, "ENTER");
            WaitForLine(shell, name, "the dropped file's name, read by the shell from its path as it is");
            Assert.False(File.Exists(Path.Combine(folder, "ran")), $"The command in the dropped file's name ran in {Path.GetFileName(shellProgram)}");
            window.Close();
        });
    }

    /// <summary>What an agent's --mcp-attach and a relay's session hand a Passenger they start, which it takes out of its
    /// environment as it starts, reaches no shell of its Terminal: each set as a parent's variables are, in the process's
    /// own environment, before the start's check takes them.</summary>
    private void What_Passenger_takes_out_of_its_environment_as_it_starts_reaches_no_shell_in_its_terminal()
    {
        InFolder(folder =>
        {
            string session = Path.Combine(folder, "relay-session.json");
            string[] takenOut = [Passenger.App.Mcp.McpProxy.StartedForVariable, Passenger.App.Mcp.McpProxy.SessionVariable];
            try
            {
                File.WriteAllText(session, """{"tools":"","carried":[],"begun":""}""");
                OwnEnvironment.Set(takenOut[0], "agent");
                OwnEnvironment.Set(takenOut[1], session);
                Passenger.App.Mcp.McpProxy.CheckVariable();
                Assert.False(File.Exists(session), "The start's check did not take the relay's session, so the test checks nothing");

                (MainWindow window, TerminalSession shell) = Open(folder);
                // Only these variables listed, so nothing else of the machine's environment reaches the screen.
                Run(window, OperatingSystem.IsWindows()
                    ? $"set {takenOut[0]}& set {takenOut[1]}& set TERM_PROGRAM& echo listed-929"
                    : $"env | grep -e '^{takenOut[0]}=' -e '^{takenOut[1]}=' -e '^TERM_PROGRAM='; echo listed-929");
                WaitForLine(shell, "listed-929", "the shell's environment listed");
                List<string> listed = Lines(shell.Screen);
                Assert.True(listed.Contains("TERM_PROGRAM=Passenger"), $"The shell's environment was not listed:\n{Screen(shell)}");
                foreach (string variable in takenOut)
                {
                    Assert.False(listed.Any(line => line.StartsWith(variable + "=", StringComparison.Ordinal)),
                        $"{variable}, taken out as Passenger started, reached the Terminal's shell and every program run there:\n{Screen(shell)}");
                }
                window.Close();
            }
            finally
            {
                foreach (string variable in takenOut)
                {
                    OwnEnvironment.Set(variable, null);
                }
                // Read again with neither given, so later tests in this process run as a start no agent made.
                Passenger.App.Mcp.McpProxy.CheckVariable();
            }
        });
    }

    /// <summary>The variables of a tmux pane or screen window Passenger was started in, held as a parent's are, in the
    /// process's own environment, reach no shell of its Terminal nor a program a run starts there, which would take itself
    /// for that pane (its tmux commands acting on the person's own session); what the run configuration gives one of them
    /// reaches its program.</summary>
    private void A_tmux_or_screen_Passenger_was_started_in_reaches_no_shell_or_run_in_its_terminal()
    {
        InFolder("terminal-outer-", folder =>
        {
            Dictionary<string, string> outer = new()
            {
                ["TMUX"] = "/tmp/tmux-501/default,4242,0",
                ["TMUX_PANE"] = "%3",
                ["STY"] = "4242.ttys001.host",
                ["WINDOW"] = "0",
            };
            MainWindow? window = null;
            try
            {
                foreach ((string variable, string value) in outer)
                {
                    OwnEnvironment.Set(variable, value);
                }
                string project = TestFolders.Write(folder, "Listed/Listed.csproj", TestProjects.Console());
                window = Ui.OpenFolder(folder, languageServer: false);
                TerminalSession shell = OpenTerminal(window, OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh", []);
                // Only these variables listed, so nothing else of the machine's environment reaches the screen.
                Run(window, OperatingSystem.IsWindows()
                    ? "set TMUX& set STY& set WINDOW& set TERM_PROGRAM& echo listed-933"
                    : "env | grep -e '^TMUX' -e '^STY=' -e '^WINDOW=' -e '^TERM_PROGRAM='; echo listed-933");
                WaitForLine(shell, "listed-933", "the shell's environment listed");
                List<string> listed = Lines(shell.Screen);
                Assert.True(listed.Contains("TERM_PROGRAM=Passenger"), $"The shell's environment was not listed:\n{Screen(shell)}");
                foreach (string variable in outer.Keys)
                {
                    Assert.False(listed.Any(line => line.StartsWith(variable + "=", StringComparison.Ordinal)),
                        $"{variable}, the outer tmux's or screen's, reached the Terminal's shell, which takes itself for its pane:\n{Screen(shell)}");
                }

                window.SetConfigurations([new RunConfiguration
                {
                    Name = "Outer",
                    Project = PathNames.Canonical(project),
                    Program = OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh",
                    Arguments = OperatingSystem.IsWindows()
                        ? "/c \"set TMUX& set STY& set WINDOW& echo run-933\""
                        : "-c \"env | grep -e '^TMUX' -e '^STY=' -e '^WINDOW='; echo run-933\"",
                    WorkingDirectory = folder,
                    Environment = { ["WINDOW"] = "given" },
                    BuildBeforeLaunch = false,
                    Console = ConsoleKind.Terminal,
                }], "Outer");
                Ui.Launched(window, window.RunAsync(), "the run to start", TimeSpan.FromMinutes(1));
                TerminalSession program = Assert.IsType<TerminalRun>(window.RunInTerminal).Session;
                WaitForLine(program, "run-933", "the program's environment listed");
                listed = Lines(program.Screen);
                Assert.True(listed.Contains("WINDOW=given"), $"What the run configuration gives WINDOW did not reach its program:\n{Screen(program)}");
                foreach (string variable in outer.Keys)
                {
                    Assert.False(listed.Any(line => line.StartsWith(variable + "=", StringComparison.Ordinal) && line != "WINDOW=given"),
                        $"{variable}, the outer tmux's or screen's, reached a program run in the Terminal:\n{Screen(program)}");
                }
            }
            finally
            {
                // The Terminal's shell works in the folder until its window closes, which a test failing part-way leaves open.
                window?.Close();
                foreach (string variable in outer.Keys)
                {
                    OwnEnvironment.Set(variable, null);
                }
            }
        });
    }

    /// <summary>A shell's tab says what runs in it once that has run a moment and its folder at a prompt, in a shell that says its
    /// command's line (zsh) and one asked of the system (bash, cmd), two in one folder told apart; a name given by hand stays
    /// whatever runs, its menu closes the others, and it comes back with its folder in the next window (#3616).</summary>
    private void A_terminals_tab_is_called_after_what_runs_in_it_then_its_folder_or_what_the_person_named_it()
    {
        string state = TestFolders.Create("terminal-names-");
        try
        {
            InFolder("shop-", folder =>
            {
                Directory.CreateDirectory(Path.Combine(folder, "inner"));
                string called = Path.GetFileName(folder);
                (string command, string name) = OperatingSystem.IsWindows() ? ("ping -n 600 127.0.0.1", "ping") : ("sleep 600", "sleep");
                MainWindow window = Kept(folder);
                foreach ((string Path, string[] Arguments) shell in OperatingSystem.IsWindows() ? [("cmd.exe", [])]
                    : ((string, string[])[])[.. File.Exists("/bin/zsh") ? [("/bin/zsh", (string[])["-i"])] : Array.Empty<(string, string[])>(), ("/bin/bash", ["--norc", "-i"])])
                {
                    window.TerminalPanel.Shell = shell;
                    Ui.AwaitPumped(window.TerminalPanel.NewSessionAsync(), "a shell");
                    window.DockHost.Show(ToolWindowIds.Terminal);
                    window.TerminalPanel.FocusView();
                    Ui.WaitFor(() => window.TerminalPanel.Active!.Screen.CursorColumn > 0 && window.TerminalPanel.View.IsFocused,
                        () => $"{shell.Path}'s prompt and the keys to go to it, where the cursor is at column {window.TerminalPanel.Active!.Screen.CursorColumn} and the keys are {(window.TerminalPanel.View.IsFocused ? "there" : "elsewhere")}");
                    Titled(called, $"{shell.Path} at its prompt in the folder");
                    Run(window, command);
                    Titled(name, $"{shell.Path} running {command}");
                    Ui.Press(window, "control C");
                    Titled(called, $"{shell.Path} back at its prompt");
                    Run(window, "cd inner");
                    Titled("inner", $"{shell.Path} in another folder");
                    Ui.AwaitPumped(window.TerminalPanel.NewSessionAsync(Path.Combine(folder, "inner")), "a second shell there");
                    Titled(ToolWindowWords.TerminalTabCounted(name: Passenger.Core.Words.Verbatim("inner"), count: 2).Shown, "a second shell in the same folder");
                    Assert.True(window.TerminalPanel.CloseTab(), "The second shell's tab did not close");
                    Ui.Settle();
                    Titled("inner", "the first shell, the second closed");

                    window.Perform(AppActions.RenameTerminalTab);
                    Ui.WaitFor(() => window.IsPopupOpen, "the name to be asked for");
                    window.KeyTextInput("api server");
                    Ui.Press(window, "ENTER");
                    window.TerminalPanel.FocusView();
                    Ui.WaitFor(() => window.TerminalPanel.View.IsFocused, "the keys to go back to the terminal");
                    Run(window, command);
                    Ui.WaitFor(() => window.TerminalPanel.Programs.Contains(name), $"{name} to run");
                    Ui.Hold(TimeSpan.FromSeconds(1), "the time a program runs before a tab with no name of its own is called after it");
                    Titled("api server", $"{shell.Path}, named by hand, running {command}");
                    Ui.Press(window, "control C");
                    Ui.WaitFor(() => window.TerminalPanel.Programs.Count == 0, $"{name} to end");

                    // Its name taken out, it has its own back.
                    window.Perform(AppActions.RenameTerminalTab);
                    Ui.WaitFor(() => window.IsPopupOpen, "the name to be asked for again");
                    Ui.Press(window, "BACK");
                    Ui.Press(window, "ENTER");
                    Assert.True(!window.IsPopupOpen && window.TerminalPanel.Tabs[0].Given is null, "A terminal tab's name left empty did not give it its own back");
                    window.TerminalPanel.Rename(window.TerminalPanel.Tabs[0], "api server");

                    Ui.AwaitPumped(window.TerminalPanel.NewSessionAsync(), "a shell to close from another's menu");
                    ToggleButton own = window.TerminalPanel.HeaderTools.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.DataContext is TerminalTab { Given: "api server" });
                    Ui.ChooseFromMenu(own, ActionTitles.CloseOtherTabs.Shown);
                    Assert.Equal(["api server"], window.TerminalPanel.Tabs.Select(t => t.Title.Shown));
                    Ui.AwaitPumped(window.TerminalPanel.NewSessionAsync(), "a shell to close by another's ×");
                    own = window.TerminalPanel.HeaderTools.GetVisualDescendants().OfType<ToggleButton>().Single(b => b.DataContext is TerminalTab { Given: "api server" });
                    Ui.Click(own.GetVisualDescendants().OfType<Button>().Single(b => b.Classes.Contains(StyleClasses.TabClose)), modifiers: RawInputModifiers.Alt);
                    Assert.Equal(["api server"], window.TerminalPanel.Tabs.Select(t => t.Title.Shown));

                    // The next window on the folder has the tab again, a new shell in it, though its layout shows the Terminal first.
                    window.Close();
                    Ui.Settle();
                    window = new() { Width = 1200, Height = 800, StateFolder = state, StartsLanguageServer = false };
                    window.Show();
                    string kept = Assert.Single(Directory.GetFiles(state, Passenger.App.State.ProjectState.WorkspaceFile, SearchOption.AllDirectories));
                    using (FileStream reading = new(kept + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                    {
                        window.KeepLayout();
                        window.TerminalPanel.Shell = shell;
                        window.OpenFolder(folder);
                        Ui.PumpUntil(() => window.TerminalPanel.IsAttachedToVisualTree(), "the Terminal of the person's layout");
                        Ui.Hold(TimeSpan.FromMilliseconds(300), "the Terminal shown while what the folder keeps is still being read");
                        Assert.Null(window.Folder);
                    }
                    Ui.WaitFor(() => window.TerminalPanel.Active is { IsRunning: true }, "the named tab's shell");
                    Assert.Equal(["api server"], window.TerminalPanel.Tabs.Select(t => t.Title.Shown));
                    Assert.True(window.TerminalPanel.CloseTab(), "The tab named by hand did not close");
                    Ui.Settle();
                }
                window.Close();

                void Titled(string expected, string what) => Ui.WaitFor(() => window.TerminalPanel.ActiveTab?.Title.Shown == expected,
                    () => $"the tab of {what} to be called '{expected}', where the tabs are [{string.Join(", ", window.TerminalPanel.Tabs.Select(t => t.Title.Shown))}]");
            });
        }
        finally
        {
            TestFolders.Delete(state);
        }

        MainWindow Kept(string folder)
        {
            MainWindow window = new() { Width = 1200, Height = 800, StateFolder = state, StartsLanguageServer = false };
            window.Show();
            window.KeepLayout();
            window.OpenFolder(folder);
            Ui.Settle();
            return window;
        }
    }
}
