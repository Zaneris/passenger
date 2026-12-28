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

/// <summary>The terminal never holds the window: a flood of output leaves it taking keys and Ctrl+C stops it, a paste into
/// a program that reads nothing returns before the program reads it, and the shell echoes what is typed before the busy
/// pool would get to it. The pool is taken from everything beside it, so the class runs alone.</summary>
[Collection(Alone.Name)]
public sealed class TerminalResponsivenessTests
{
    /// <summary>A Unix pseudo-terminal never holds the window: a flood of output leaves it taking keys and Ctrl+C stops
    /// it, a paste a program reads none of neither holds the window nor its end, and the shell echoes what is typed
    /// while every thread of the pool is busy.</summary>
    [AvaloniaFact]
    public void The_terminal_never_holds_the_window_whatever_its_programs_write_or_leave_unread()
    {
        Flow.StepApart<TerminalResponsivenessTests>("a flood of output leaves the window taking keys and Ctrl C stops it", t => t.A_flood_of_output_leaves_the_window_taking_keys_and_Ctrl_C_stops_it());
        Flow.StepApart<TerminalResponsivenessTests>("a paste into a program that reads nothing leaves the window taking keys", t => t.A_paste_into_a_program_that_reads_nothing_leaves_the_window_taking_keys());
        Flow.StepApart<TerminalResponsivenessTests>("a terminal whose program read none of a paste ends without holding the window", t => t.A_terminal_whose_program_read_none_of_a_paste_ends_without_holding_the_window());
        Flow.StepApart<TerminalResponsivenessTests>("the shell echoes what is typed while every thread of the pool is busy", t => t.The_shell_echoes_what_is_typed_while_every_thread_of_the_pool_is_busy());
    }

    private void A_flood_of_output_leaves_the_window_taking_keys_and_Ctrl_C_stops_it()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The flood is sh's seq, stopped by a Unix pseudo-terminal's own Ctrl+C, which ConPTY has none of");
        InFolder(folder =>
        {
            MainWindow? window = null;
            try
            {
                // 500 MB of numbered lines, made as read: many times what the window takes before Ctrl+C, but not endless.
                string lines = $"seq -f 'line %07.0f {new string('x', 86)}'";
                (window, TerminalSession shell) = Open(folder, "/bin/sh");
                // The lines' glyphs drawn once first, whose first layout holds a slow machine's window for a second anyway.
                window.KeyTextInput($"{lines} 0 2");
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => shell.Screen.ScreenText().Contains("line 0000002", StringComparison.Ordinal), "the first lines on the screen");
                Ui.Settle();
                window.KeyTextInput("clear");
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => !shell.Screen.ScreenText().Contains("xxxxxxxx", StringComparison.Ordinal), "the screen cleared");
                window.KeyTextInput($"{lines} 0 4999999");
                using (InputWait waits = new())
                {
                    // Pressed and waited for without settling, which waits for all the IDE's background work, seq pouring on.
                    window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
                    window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
                    Ui.PumpUntil(() => shell.Screen.ScreenText().Contains("xxxxxxxx", StringComparison.Ordinal), "seq's lines to come onto the screen");
                    // Looks at the window's thread, each posted once the last is answered, as keys come: twenty answered as seq pours on.
                    Ui.Pumped(() => waits.Answered >= 20, TimeSpan.FromSeconds(20));
                    waits.Stop();
                    Assert.True(waits.Answered >= 20, $"the window answered {waits.Answered} of {waits.Posted} looks at its thread while seq's output poured in");
                }

                // The window falls behind a moment: seq waits for it, unread, so Ctrl+C finds it running.
                long atCtrlC = -1;
                window.AddHandler(InputElement.KeyDownEvent, (_, e) =>
                {
                    if (e.Key == Key.C && e.KeyModifiers == KeyModifiers.Control)
                    {
                        atCtrlC = LastLine(shell);
                    }
                }, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
                Ui.Stall(TimeSpan.FromSeconds(2), "the window behind on seq's output, as a heavy frame holds it");
                Ui.Press(window, "control C");
                window.KeyTextInput("echo after-$((6*7))");
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => shell.Screen.ScreenText().Contains("after-42", StringComparison.Ordinal),
                    $"the shell's answer after Ctrl+C:\n{shell.Screen.ScreenText()}", TimeSpan.FromSeconds(30));
                long last = LastLine(shell);
                Assert.True(last < 4_999_999,
                    $"seq ran to the end of its 500 MB, line {atCtrlC} on the screen when Ctrl+C was pressed: Ctrl+C never stopped it");
                Assert.True(last - atCtrlC < 40_000,
                    $"{(last - atCtrlC) / 10_000.0:F1} MB of seq's output came after Ctrl+C: it was read into memory while the window was behind");
            }
            finally
            {
                // seq's lines outlast a test failing part-way, and end with the window's shells.
                window?.Close();
            }
        });
    }

    private void A_paste_into_a_program_that_reads_nothing_leaves_the_window_taking_keys()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(),
            "A Unix pseudo-terminal's input queue holds a kilobyte or so, past which a write waits for the program; ConPTY's has no such limit to hold");
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession shell) = Open(folder, "/bin/sh");
            // A loop that reads none of its input until the test lets it end.
            string go = Path.Combine(folder, "go");
            RunReadingNone(window, shell, $"while [ ! -e '{go}' ]; do sleep 0.1; done");

            // Far more than the pseudo-terminal holds, while the loop reads none of it.
            Copy(window, string.Concat(Enumerable.Range(0, 2000).Select(i => $"echo pasted {i}\n")));
            bool pasted = false;
            bool letGo = false;
            // A paste that waits for the loop to read it would never return: the loop is let go, the test failing, not hanging.
            Task giveUp = Waiting.Apart(() =>
            {
                if (!Waiting.Until(() => Volatile.Read(ref pasted), TimeSpan.FromSeconds(30)))
                {
                    Volatile.Write(ref letGo, true);
                    File.WriteAllText(go, string.Empty);
                }
            });
            Ui.Press(window, PasteKey);
            Volatile.Write(ref pasted, true);
            Assert.False(Volatile.Read(ref letGo), "the paste held the window until the program that reads nothing was let go");
            Ui.Await(giveUp, "the paste's give-up to stand down");
            // What the pseudo-terminal took it echoes, so the paste did go: seen before the loop ends, whose shell then overruns the scrollback.
            WaitForScreen(window, shell, _ => PasteEchoed(shell), "the start of the paste echoed", TimeSpan.FromSeconds(10));
            File.WriteAllText(go, string.Empty);

            Ui.Press(window, "shift ESCAPE");
            Assert.False(window.DockHost.IsShown(ToolWindowIds.Terminal), "the terminal is still shown after Shift+Escape");
            window.Close();
        });
    }

    /// <summary>A terminal ended while its program writes on and has read none of a paste ends without holding the window:
    /// Close Solution comes back, and the shell and its program end.</summary>
    private void A_terminal_whose_program_read_none_of_a_paste_ends_without_holding_the_window()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(),
            "A Unix pseudo-terminal's input queue holds a kilobyte or so, past which a write waits for the program; ConPTY's has no such limit to hold");
        InFolder(folder =>
        {
            (MainWindow window, TerminalSession shell) = Open(folder, "/bin/sh");
            int shellId = shell.ProcessId!.Value;
            // A loop that reads none of its input until the test lets it go, then yes, which reads none either and writes on.
            string go = Path.Combine(folder, "go");
            RunReadingNone(window, shell, $"while [ ! -e '{go}' ]; do sleep 0.1; done; yes tick");
            Copy(window, string.Concat(Enumerable.Range(0, 2000).Select(i => $"echo pasted {i}\n")));
            Ui.Press(window, PasteKey);
            WaitForScreen(window, shell, _ => PasteEchoed(shell), "the start of the paste echoed", TimeSpan.FromSeconds(10));
            File.WriteAllText(go, string.Empty);
            int[] started = [];
            Ui.WaitFor(() => (started = [.. Processes.Descendants(shellId)]).Length > 0 && shell.Screen.Lines.Count(l => l.Text() == "tick") > 2,
                "yes to write on");

            Assert.Null(window.CloseSolution());
            Ui.WaitFor(() => !Processes.IsRunning(shellId) && !started.Any(Processes.IsRunning),
                () => $"the shell and what it ran to end: {string.Join(", ", started.Prepend(shellId).Where(Processes.IsRunning).Select(Processes.Describe))}");
            window.Close();
        });
    }

    /// <summary>Types a command line that reads none of its input and waits for the shell's word that it runs, written only
    /// once its line editor has given the terminal back with echo on: the editor writes the line's end before that, and a
    /// paste then lands unechoed, held by the pseudo-terminal until a program reads it.</summary>
    private static void RunReadingNone(MainWindow window, TerminalSession shell, string command)
    {
        window.KeyTextInput($"echo started-$((6*7)); {command}");
        Ui.Press(window, "ENTER");
        WaitForScreen(window, shell, _ => Screen(shell).Contains("started-42", StringComparison.Ordinal), "the loop to start");
    }

    private static bool PasteEchoed(TerminalSession shell) => Screen(shell).Contains("echo pasted 0", StringComparison.Ordinal);

    private void The_shell_echoes_what_is_typed_while_every_thread_of_the_pool_is_busy()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "The shell held to its answer is sh, a Unix one");
        InFolder(folder =>
        {
            using ManualResetEventSlim release = new();
            try
            {
                (MainWindow window, TerminalSession shell) = Open(folder, "/bin/sh");
                // The pool's threads held, as builds and debuggers hold them, and more jobs waiting than it adds threads for soon.
                ThreadPool.GetMinThreads(out int threads, out _);
                int jobs = (threads * 4) + 32;
                int taken = 0;
                for (int i = 0; i < jobs; i++)
                {
                    ThreadPool.UnsafeQueueUserWorkItem(_ =>
                    {
                        Interlocked.Increment(ref taken);
                        release.Wait(TimeSpan.FromSeconds(60));
                    }, null);
                }
                Assert.True(Waiting.Until(() => Volatile.Read(ref taken) >= threads, TimeSpan.FromSeconds(10)), $"The pool took {Volatile.Read(ref taken)} of the {threads} jobs meant to hold its threads");
                window.KeyTextInput("echo typed");
                window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
                window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.None, null);
                // Frames pumped by hand: settling waits for background work, which the busy pool would hold.
                int takenAtEcho = -1;
                Ui.Pumped(() => Screen(shell).Contains("\ntyped", StringComparison.Ordinal) && (takenAtEcho = Volatile.Read(ref taken)) >= 0, TimeSpan.FromSeconds(60));
                release.Set();
                Assert.True(takenAtEcho >= 0, $"with the pool's {threads} threads busy, the shell never answered a command typed:\n{Screen(shell)}");
                // The pool takes its jobs in order, so terminal work queued on it would run only after all of the test's.
                Assert.True(takenAtEcho < jobs,
                    $"the shell's answer to a command typed came only once the pool had taken all {jobs} jobs queued before it: the terminal waited for the pool");
                window.Close();
            }
            finally
            {
                release.Set();
            }
        });
    }
}
