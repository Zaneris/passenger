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

namespace Passenger.Tests;

/// <summary>What the classes of the Terminal window's tests share: a shell opened in a window of a folder's own, waits
/// for what its screen shows, and what is run, copied or dragged in it.</summary>
internal static class TerminalRig
{
    /// <summary>Waits for the terminal's screen to show something, failing with what it shows instead, its size, its
    /// cursor and what has the keys.</summary>
    internal static void WaitForScreen(MainWindow window, TerminalSession shell, Func<TerminalScreen, bool> shows, string what, TimeSpan? limit = null)
    {
        try
        {
            Ui.WaitFor(() => shows(shell.Screen), what, limit);
        }
        catch (TimeoutException waited)
        {
            TerminalScreen screen = shell.Screen;
            throw new TimeoutException($"{waited.Message}. The terminal, {screen.Columns} by {screen.Rows} with its cursor at row {screen.CursorRow} "
                + $"column {screen.CursorColumn}, {window.FocusManager?.GetFocusedElement()?.GetType().Name ?? "nothing"} having the keys, shows:\n{Screen(shell)}", waited);
        }
    }

    /// <summary>Waits for the shell's prompt on a row below a program's last line, so the program has ended and its terminal
    /// modes are the shell's again: a line typed sooner comes while the program still puts them back, unechoed and its
    /// Enter a bare carriage return, or echoed ahead of the prompt, which comes with the line again a row lower once the
    /// program has gone.</summary>
    internal static void WaitForPromptBelow(MainWindow window, TerminalSession shell, string last)
    {
        WaitForScreen(window, shell, PromptBelow, $"the shell's prompt below the program's last line, {last}");

        bool PromptBelow(TerminalScreen screen)
        {
            if (screen.CursorColumn == 0)
            {
                return false;
            }
            for (long line = screen.ScreenTop + screen.CursorRow - 1; line >= screen.FirstLine; line--)
            {
                if (screen.LineAt(line).Text() == last)
                {
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>Runs a case of the TerminalCases debuggee through the terminal's shell, so its program writes the same
    /// bytes on every system: typed as a short launcher in the folder, so the command line wraps alike whatever the
    /// checkout's path.</summary>
    internal static void RunCase(MainWindow window, params string[] words)
    {
        string launcher = Path.Combine(window.Folder!, OperatingSystem.IsWindows() ? "cases.cmd" : "cases");
        if (!File.Exists(launcher))
        {
            string program = Debugging.Helpers.Debuggees.Program("TerminalCases");
            if (OperatingSystem.IsWindows())
            {
                File.WriteAllText(launcher, $"@\"{Dotnet.Host()}\" \"{program}\" %*\r\n");
            }
            else
            {
                File.WriteAllText(launcher, $"#!/bin/sh\nexec \"{Dotnet.Host()}\" \"{program}\" \"$@\"\n");
                File.SetUnixFileMode(launcher, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
        }
        Run(window, $"{(OperatingSystem.IsWindows() ? "cases" : "./cases")} {string.Join(' ', words)}");
    }

    /// <summary>Types a command into the terminal and presses Enter.</summary>
    internal static void Run(MainWindow window, string command)
    {
        window.KeyTextInput(command);
        Ui.Press(window, "ENTER");
    }

    /// <summary>Waits for a line of the scrollback or screen to read just so, and gives its number.</summary>
    internal static long WaitForLine(TerminalSession shell, string text, string what) => WaitForLine(shell, line => line == text, what);

    /// <summary>Waits for a line of the scrollback or screen whose text passes a test, and gives the newest one's number; a
    /// wait that runs out says what the terminal shows instead.</summary>
    internal static long WaitForLine(TerminalSession shell, Func<string, bool> test, string what)
    {
        long found = -1;
        try
        {
            Ui.WaitFor(Shown, what, TimeSpan.FromSeconds(30));
        }
        catch (TimeoutException waited)
        {
            throw new TimeoutException($"{waited.Message}. The terminal shows:\n{Screen(shell)}", waited);
        }
        return found;

        bool Shown()
        {
            TerminalScreen screen = shell.Screen;
            for (long line = screen.ScreenTop + screen.Rows - 1; line >= screen.FirstLine; line--)
            {
                if (test(screen.LineAt(line).Text()))
                {
                    found = line;
                    return true;
                }
            }
            return false;
        }
    }

    /// <summary>The scrollback's and screen's text, rows joined where the text wrapped, as a copy of them reads.</summary>
    internal static List<string> Lines(TerminalScreen screen)
    {
        List<string> lines = [];
        System.Text.StringBuilder line = new();
        for (long at = screen.FirstLine; at < screen.ScreenTop + screen.Rows; at++)
        {
            TerminalLine row = screen.LineAt(at);
            line.Append(row.Text());
            if (!row.Wrapped)
            {
                lines.Add(line.ToString());
                line.Clear();
            }
        }
        return lines;
    }

    /// <summary>A drag with the mouse from one cell to another, as a person chooses text.</summary>
    internal static void Drag(MainWindow window, long fromLine, int fromColumn, long toLine, int toColumn)
    {
        TerminalView view = window.TerminalPanel.View;
        Point from = view.TranslatePoint(view.PointOf(fromLine, fromColumn), window)!.Value;
        Point to = view.TranslatePoint(view.PointOf(toLine, toColumn), window)!.Value;
        Ui.Drag(window, from, to);
    }

    /// <summary>A step in a test folder of its own, removed once it has ended. A step that fails has the windows it left
    /// open closed first, which ends the terminal's shell and the program it runs in the folder, so the step's own
    /// failure is the one reported: Windows removes no folder a program works in, and said that in its place.</summary>
    internal static void InFolder(string prefix, Action<string> step)
    {
        string folder = TestFolders.Create(prefix);
        try
        {
            step(folder);
        }
        catch
        {
            OpenWindows.CloseAll();
            try
            {
                TestFolders.Delete(folder);
            }
            catch (IOException)
            {
                // The step's failure is the one to say: the run's end removes the folder, or names what holds it.
            }
            throw;
        }
        TestFolders.Delete(folder);
    }

    /// <inheritdoc cref="InFolder(string, Action{string})"/>
    internal static void InFolder(Action<string> step) => InFolder("terminal-", step);

    /// <summary>The window over a folder, its Terminal open on the system's plain shell (cmd.exe on Windows, sh elsewhere).</summary>
    internal static (MainWindow Window, TerminalSession Shell) Open(string folder) => Open(folder, OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh");

    /// <summary>The window over a folder, its Terminal open on a shell of the test's and the keys going to it.</summary>
    internal static (MainWindow Window, TerminalSession Shell) Open(string folder, string shell, params string[] arguments) =>
        Open(folder, shell, arguments, answered: null);

    /// <summary>The window over a folder, its Terminal open on a shell of the test's and the keys going to it, each answer
    /// its screen gives the shell (a cursor position report) added to <paramref name="answered"/> from the shell's start.</summary>
    internal static (MainWindow Window, TerminalSession Shell) Open(string folder, string shell, string[] arguments, List<string>? answered)
    {
        MainWindow window = Ui.OpenFolder(folder);
        return (window, OpenTerminal(window, shell, arguments, answered));
    }

    /// <summary>The window's Terminal open on a shell of the test's, the keys going to it, its screen's answers to the shell
    /// added to <paramref name="answered"/> where given, heard from the session's first moment.</summary>
    internal static TerminalSession OpenTerminal(MainWindow window, string shell, string[] arguments, List<string>? answered = null)
    {
        window.TerminalPanel.Shell = (shell, arguments);
        Ui.Run(window, AppActions.ShowTerminal, settle: answered is null);
        if (answered is not null)
        {
            Ui.PumpUntil(() => window.TerminalPanel.Active is not null, "the terminal's session");
            window.TerminalPanel.Active!.Screen.Reply += answered.Add;
        }
        Ui.WaitFor(() => window.TerminalPanel.Active is { IsRunning: true }, "the shell to start");
        Ui.WaitFor(() => window.TerminalPanel.View.IsFocused, "the keys to go to the terminal");
        Ui.WaitFor(() => window.TerminalPanel.Active!.Screen.CursorColumn > 0, "the shell's prompt");
        return window.TerminalPanel.Active!;
    }

    /// <summary>The terminal's Paste: Cmd+V on the Mac, Ctrl+Shift+V elsewhere.</summary>
    internal static string PasteKey => OperatingSystem.IsMacOS() ? "meta V" : "control shift V";

    internal static void Copy(TopLevel window, string text) => Ui.Await(window.Clipboard!.SetTextAsync(text), "the clipboard to take the text");

    /// <summary>The number of the last of seq's lines in the terminal, its scrollback included; -1 before the first.</summary>
    internal static long LastLine(TerminalSession session)
    {
        long last = -1;
        foreach (string line in Screen(session).Split('\n'))
        {
            string[] words = line.Split(' ', 3);
            if (words.Length == 3 && words[0] == "line" && long.TryParse(words[1], NumberStyles.None, CultureInfo.InvariantCulture, out long number))
            {
                last = Math.Max(last, number);
            }
        }
        return last;
    }

    internal static string Screen(TerminalSession session) =>
        string.Join('\n', session.Screen.Scrollback.Select(l => l.Text()).Concat(session.Screen.Lines.Select(l => l.Text())));
}
