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

/// <summary>A run with Hot Reload: edits reach the running program, a change that can't restarts it, and it ends with
/// the window; and a console copies no line it has linked as output streams.</summary>
public sealed class HotReloadRunTests : BuildRunRig<HotReloadRunTests>
{
    public HotReloadRunTests(RestoredFolders folders)
        : base(folders)
    {
    }

    private HotReloadRunTests(RestoredFolders folders, string preRestored)
        : base(folders, preRestored)
    {
    }

    private protected override HotReloadRunTests Another(string? preRestored = null) => preRestored is null ? new(folders) : new(folders, preRestored);

    /// <summary>The gate's checks of Hot Reload and streaming output links, as one flow.</summary>
    [Gate]
    [AvaloniaFact]
    public void The_gates_hot_reload_and_streaming_links_hold_as_one_flow()
    {
        folders.Expect(1);
        StepApart("with hot reload edits reach the running program a signature change restarts it and it ends with the window", t => t.With_hot_reload_edits_reach_the_running_program_a_signature_change_restarts_it_and_it_ends_with_the_window());
        StepApart("a console as output streams copies no line it has linked", t => t.A_console_as_output_streams_copies_no_line_it_has_linked());
    }

    /// <summary>One program under dotnet watch, never built before: a saved edit changes what it does with no restart; Apply
    /// Hot Reload Changes in the Run window saves and says what dotnet watch made of it; a parameter added with a default,
    /// which leaves the callers calling the method the update deletes, is said as the restart dotnet watch makes, however
    /// long after the Apply the program calls it and however far the window fell behind; and the program dotnet watch
    /// started again, and dotnet watch, end with the window.</summary>
    private void With_hot_reload_edits_reach_the_running_program_a_signature_change_restarts_it_and_it_ends_with_the_window()
    {
        string started = Path.Combine(Folder, "program.pid");
        string asked = Path.Combine(Folder, "asked");
        // Later, once asked, only after dotnet watch hooks its deleted body: called before, it ends the program instead.
        Write("src/Hello/Program.cs", $$"""
            File.WriteAllText(@"{{started}}", Environment.ProcessId.ToString());
            while (true)
            {
                Console.WriteLine(Talk.Say());
                if (File.Exists(@"{{asked}}") && Talk.Hooked())
                {
                    Console.WriteLine(Talk.Later());
                }
                Thread.Sleep(200);
            }

            static class Talk
            {
                public static string Say() => "before the edit";

                public static string Later() => "asked later";

                public static bool Hooked() => {{DeletedBodyHooks}}.Any(hook => hook.GetValue(null) is not null);
            }

            """);
        MainWindow window = Open();
        window.ApplySettings(window.Settings with { HotReload = true });
        bool ending = false;
        try
        {
            window.OpenFile(Path.Combine(Folder, "src", "Hello", "Program.cs"));
            Ui.Settle();
            // Never built: the output folder, the program's working folder, is left for dotnet watch's first build to make.
            TestFolders.Delete(Path.Combine(Folder, "src", "Hello", "bin"));
            window.Perform(AppActions.RunProgram);
            // dotnet watch watches once it has loaded the project, which is after the program has started.
            WaitWatched(window, () => Output(window).Contains("before the edit", StringComparison.Ordinal) && Output(window).Contains("Waiting for changes", StringComparison.Ordinal),
                "the program to run under dotnet watch", TimeSpan.FromMinutes(2));

            Passenger.App.Workspace.OpenDocument program = window.EditorArea.Active!;
            int at = program.Text.Snapshot.ToString().IndexOf("before the edit", StringComparison.Ordinal);
            window.EditorArea.CodeEditor.ApplyEdits([new TextEdit(at, "before the edit".Length, "after the edit")]);
            window.Perform(AppActions.Save);
            Ui.WaitFor(() => Output(window).Contains("after the edit", StringComparison.Ordinal), "the edit to reach the program", TimeSpan.FromMinutes(1));
            Assert.True(window.Runner.IsRunning);

            Assert.True(window.BottomPanel.Run.ShowsHotReload, "The Run window should offer Apply Hot Reload Changes under dotnet watch");
            at = program.Text.Snapshot.ToString().IndexOf("after the edit", StringComparison.Ordinal);
            window.EditorArea.CodeEditor.ApplyEdits([new TextEdit(at, "after the edit".Length, "applied again")]);
            window.Perform(AppActions.ApplyHotReloadChanges);
            Ui.WaitFor(() => Output(window).Contains("applied again", StringComparison.Ordinal), "the applied edit to reach the program", TimeSpan.FromMinutes(1));
            WaitWatched(window, () => window.Status?.Contains("dotnet watch applied the changes", StringComparison.Ordinal) == true, "the status bar to say the changes applied");

            // The status bar says the restart however late: here once the Apply has ended.
            WaitWatched(window, () => window.Actions.Work.Of(AppActions.ApplyHotReloadChanges) is null, "the Apply before to end");
            int first = Processes.ReadId(started);
            // A start again writes the id file again, told by its write rather than by an id the system may give twice.
            DateTime firstWritten = FileStamp.WrittenAt(started);
            at = program.Text.Snapshot.ToString().IndexOf("Later() =>", StringComparison.Ordinal);
            window.EditorArea.CodeEditor.ApplyEdits([new TextEdit(at, "Later() =>".Length, "Later(int times = 1) =>")]);
            Assert.True(window.Perform(AppActions.ApplyHotReloadChanges), $"Apply Hot Reload Changes could not run: {window.Status}");
            WaitWatched(window, () => window.Status?.Contains("dotnet watch applied the changes", StringComparison.Ordinal) == true
                && window.Actions.Work.Of(AppActions.ApplyHotReloadChanges) is null, "the Apply of a changed signature to end with the changes applied");
            Write("asked", "");
            WaitWatched(window, () => window.Status?.Contains("dotnet watch is restarting the application", StringComparison.Ordinal) == true,
                "the status bar to say dotnet watch restarts the program, which called the method as it was after the Apply had ended", TimeSpan.FromMinutes(1));
            // An edit before dotnet watch loads the project again is in what it loads, never applied.
            WaitWatched(window, () => FileStamp.WrittenAt(started) > firstWritten && Processes.ReadId(started) > 0
                && Output(window) is { } output && output.LastIndexOf("Waiting for changes", StringComparison.Ordinal) > output.LastIndexOf("Restarting application", StringComparison.Ordinal),
                () => $"dotnet watch to start the program again and watch it (its id file {IdSaid(started)}, process {first} before{(Processes.IsRunning(first) ? ", still running" : string.Empty)})", TimeSpan.FromMinutes(1));

            // The window kept from drawing from the Apply to the restart, as a slow machine's falls behind: both words come at once.
            int second = Processes.ReadId(started);
            DateTime secondWritten = FileStamp.WrittenAt(started);
            at = program.Text.Snapshot.ToString().IndexOf("Later(int times = 1) =>", StringComparison.Ordinal);
            window.EditorArea.CodeEditor.ApplyEdits([new TextEdit(at, "Later(int times = 1) =>".Length, "Later(int times = 1, bool again = true) =>")]);
            Assert.True(window.Perform(AppActions.ApplyHotReloadChanges), $"Apply Hot Reload Changes could not run: {window.Status}");
            Assert.Equal("Hot Reload: saved for dotnet watch to apply", window.Status);
            if (!Waiting.Until(() => FileStamp.WrittenAt(started) > secondWritten && Processes.ReadId(started) > 0, TimeSpan.FromMinutes(1)))
            {
                // What dotnet watch said meanwhile reaches the Run window only once the window runs again.
                Ui.Settle();
                Assert.Fail($"dotnet watch did not start the program again, for the signature changed while the window was held (its id file {IdSaid(started)}, "
                    + $"process {second} before{(Processes.IsRunning(second) ? ", still running" : string.Empty)}); the Run window:\n{Output(window)}");
            }
            WaitWatched(window, () => window.Status?.Contains("dotnet watch is restarting the application", StringComparison.Ordinal) == true,
                "the status bar to say dotnet watch restarted the program while the window was held", TimeSpan.FromMinutes(1));

            ending = true;
            AssertEndsWithTheWindow(window, started, "the program dotnet watch started");
        }
        finally
        {
            if (!ending)
            {
                window.Perform(AppActions.Stop);
                Ui.WaitFor(() => !window.Runner.IsRunning, "the program to stop");
                window.Close();
            }
            window.ApplySettings(new Passenger.App.Settings.AppSettings());
        }
    }

    /// <summary>A console as output streams copies none of the lines on screen it has linked before, nor makes their links
    /// again: six stack frames a program writes, each drawn, and the pointer moved onto a linked row after each, copy only
    /// the lines written to find their links, and a row on screen throughout has the same links at the end as at the start.
    /// Each frame names its file as a program built here does, by its whole path, which the console names from the open
    /// folder, a row each, never copying a row's text again as its colours are compared or its links drawn.</summary>
    private void A_console_as_output_streams_copies_no_line_it_has_linked()
    {
        string folder = TestFolders.Create("links-");
        string source = PathNames.Canonical(TestFolders.Write(folder, "Orders.cs", "static class Orders\n{\n}\n"));
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.ShowToolWindow(ToolWindowIds.Run);
        OutputView run = window.BottomPanel.Run;
        for (int i = 0; i < 80; i++)
        {
            run.Sink.Write(Frame(i));
        }
        Ui.Settle();
        CodeEditor editor = run.Editor;
        int rows = editor.LinesShown.Last - editor.LinesShown.First + 1;
        int kept = editor.LinesShown.Last - 2;
        string frame = editor.Document.Snapshot.GetLineText(kept);
        Assert.True(rows >= 10 && frame == $"   at Orders.Load{kept}(String file) in Orders.cs:line {(kept % 3) + 1}",
            $"The Run window showed {rows} rows of the stack frames a program wrote, each to name its file from the open folder, a row each; one reads \"{frame}\"");
        IReadOnlyList<TextLink> first = editor.Links!(editor.Document.Snapshot, kept);
        Assert.Single(first);
        long copied = run.Links.LinesCopied;
        for (int i = 0; i < 6; i++)
        {
            run.Sink.Write(Frame(100 + i));
            Ui.Settle();
            int line = editor.LinesShown.Last - 2;
            TextLink link = Assert.Single(editor.Links!(editor.Document.Snapshot, line));
            Ui.RestOn(editor, link.Range.Start + 2 + i);
            Ui.Settle();
            Assert.Equal(link.Range, editor.HoveredLink?.Range);
        }
        Assert.True(run.Links.LinesCopied - copied <= 6,
            $"Six lines written to a console showing {rows} rows of linked stack frames, and the pointer moved onto one after each, copied {run.Links.LinesCopied - copied} lines to find their links: lines it had linked were copied again");
        Assert.InRange(kept, editor.LinesShown.First, editor.LinesShown.Last);
        Assert.Same(first, editor.Links!(editor.Document.Snapshot, kept));
        window.Close();
        TestFolders.Delete(folder);

        string Frame(int i) => $"   at Orders.Load{i}(String file) in {source}:line {(i % 3) + 1}\n";
    }

    /// <summary>What a program's id file says and when it was last written, for a wait on a program's start to say.</summary>
    private static string IdSaid(string file)
    {
        try
        {
            return File.Exists(file) ? $"says \"{File.ReadAllText(file)}\", written {FileStamp.WrittenAt(file):HH:mm:ss.fff}" : "is not there";
        }
        catch (IOException error)
        {
            return $"could not be read: {error.Message}";
        }
    }
}
