using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.Editors;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>A Godot 4 game in C# as a person works on it: its project (Godot.NET.Sdk, restored from the packages the
/// Godot found carries, never nuget.org) has run configurations for its game and for Godot's editor; Run starts the
/// game on that Godot, Debug stops at a breakpoint in a script's <c>_Process</c>, a Hot Reload edit reaches the game as
/// it runs, and Profile records it, its script's own time among the samples; a game that quits ends its session with
/// its own exit code, and its live tree shows its nodes and properties. Godot runs headless, its user folders the
/// run's. Without a Godot 4 .NET build (GODOT, the PATH, Applications) each test skips saying why. Debugged, so run
/// alone.</summary>
[Collection(Alone.Name)]
public sealed class GodotTests : IClassFixture<GodotTests.Game>
{
    private readonly Game game;

    public GodotTests(Game game)
    {
        this.game = game;
        Assert.SkipWhen(game.Godot is null || game.Godot.WhyNot is not null, game.Skipped);
        game.Reset();
    }

    /// <summary>The script: each frame spins a few milliseconds in a loop that calls nothing, which the profiler's sampler can
    /// stop in, every tenth says its greeting (a property the scene can set) and its number, and the twentieth raises an error.</summary>
    private const string Script = """
        using Godot;

        public partial class Main : Node
        {
            private int frames;

            private long spun;

            [Export]
            public string Greeting { get; set; } = "frame";

            public override void _Process(double delta)
            {
                frames++;
                Spin();
                if (frames % 10 == 0)
                {
                    Say(frames);
                }
                if (frames == 20)
                {
                    GD.PushError("Spinner fell over");
                }
            }

            private void Say(int frames)
            {
                GD.Print($"{Greeting} {frames}");
            }

            private void Spin()
            {
                long sum = 0;
                for (int i = 0; i < 2000000; i++)
                {
                    sum += i ^ frames;
                }
                spun = sum;
            }
        }

        """;

    private const string Scene = """
        [gd_scene load_steps=2 format=3]

        [ext_resource type="Script" path="res://Main.cs" id="1"]

        [node name="Main" type="Node"]
        script = ExtResource("1")

        """;

    private string ScriptPath => Path.Combine(PathNames.Canonical(game.Folder), "Main.cs");

    /// <summary>A C# Godot game runs from its configuration and takes Hot Reload's edits, under the debugger too, and one on
    /// .NET 10 starts a thread recorded under the debugger.</summary>
    [AvaloniaFact]
    public void A_godot_game_runs_and_takes_hot_reload()
    {
        Flow.Step(nameof(Run_starts_the_game_on_Godot_from_its_configuration_beside_one_for_Godots_editor),
            Run_starts_the_game_on_Godot_from_its_configuration_beside_one_for_Godots_editor);
        OpenWindows.CloseAll();
        game.Reset();
        game.Reset();
        Flow.Step(nameof(Run_with_Hot_Reload_on_applies_an_edit_to_the_running_game_through_a_quiet_debugger),
            Run_with_Hot_Reload_on_applies_an_edit_to_the_running_game_through_a_quiet_debugger);
        OpenWindows.CloseAll();
        game.Reset();
        game.Reset();
        game.Reset();
        Flow.Step(nameof(A_breakpoint_in_Process_stops_the_game_in_its_own_code_alone_and_a_Hot_Reload_edit_reaches_it),
            A_breakpoint_in_Process_stops_the_game_in_its_own_code_alone_and_a_Hot_Reload_edit_reaches_it);
        OpenWindows.CloseAll();
        game.Reset();
        game.Reset();
        Flow.Step(nameof(A_recorded_game_on_dotnet_10_starts_a_thread_where_dotnets_trace_of_its_start_reads_before_its_entry_and_plays_on),
            A_recorded_game_on_dotnet_10_starts_a_thread_where_dotnets_trace_of_its_start_reads_before_its_entry_and_plays_on);
        OpenWindows.CloseAll();
        game.Reset();
    }

    /// <summary>A debugged game ends with its own exit code, is profiled across GDScript and C#, and shows its live
    /// tree and properties.</summary>
    [AvaloniaFact]
    public void A_debugged_and_profiled_game_ends_and_shows_its_tree()
    {
        game.Reset();
        Flow.Step(nameof(A_debugged_game_that_quits_ends_its_session_through_its_debuggers_word_with_its_own_exit_code),
            A_debugged_game_that_quits_ends_its_session_through_its_debuggers_word_with_its_own_exit_code);
        OpenWindows.CloseAll();
        game.Reset();
        game.Reset();
        game.Reset();
        game.Reset();
        Flow.Step(nameof(Profile_puts_GDScripts_and_CSharps_functions_in_one_call_tree_and_opens_the_slowest_frame_on_its_costliest_function),
            Profile_puts_GDScripts_and_CSharps_functions_in_one_call_tree_and_opens_the_slowest_frame_on_its_costliest_function);
        OpenWindows.CloseAll();
        game.Reset();
        Flow.Step(nameof(The_running_games_tree_shows_its_nodes_a_property_typed_there_changes_it_its_error_links_to_its_line_and_its_monitors_read),
            The_running_games_tree_shows_its_nodes_a_property_typed_there_changes_it_its_error_links_to_its_line_and_its_monitors_read);
        OpenWindows.CloseAll();
        game.Reset();
        game.Reset();
        game.Reset();
    }

    /// <summary>The project's generated configurations are its game and Godot's editor on it, each on the Godot found with
    /// --path naming the project, headless as the window nobody sees runs every Godot; Run of the game builds it and starts it there, its words in the Run console, Apply Hot
    /// Reload Changes saying it runs without Hot Reload; the editor's configuration says what Hot Reload is to Godot's editor.</summary>
    private void Run_starts_the_game_on_Godot_from_its_configuration_beside_one_for_Godots_editor()
    {
        MainWindow window = game.Open(null, languageServer: false);
        try
        {
            string folder = PathNames.Canonical(game.Folder);
            RunConfiguration played = Generated(window, "Spinner");
            RunConfiguration edited = Generated(window, $"Spinner: {RunConfiguration.GodotEditorName}");
            Assert.False(played.GodotEditor, "The game's configuration starts Godot's editor");
            Assert.True(edited.GodotEditor, "The editor's configuration starts the game, not Godot's editor");
            (LaunchPlan? editor, Words? problem) = Ui.Await(window.Builds.ResolvePlanAsync(edited, null), "the editor's plan", TimeSpan.FromMinutes(1));
            Assert.True(editor is not null, $"Godot's editor has no plan: {problem}");
            Assert.Equal(game.Godot!.Executable, editor.Program);
            Assert.Equal([GodotExecutables.Headless, "--path", folder, "--editor"], editor.Arguments);
            // A window given no user folders for Godot keeps its Godots in the run's, never the person's.
            IReadOnlyDictionary<string, string> run = Passenger.App.Godot.GodotUserFolders.OfVariable()!;
            Assert.True(run.All(v => editor.Environment.GetValueOrDefault(v.Key) == v.Value),
                $"The generated configuration's Godot editor would keep its settings in the person's user folders: its environment is {string.Join(", ", editor.Environment)}");

            Choose(window, played);
            Ui.Launched(window, window.RunAsync(), "the game's build and start", TimeSpan.FromMinutes(3));
            Ui.WaitFor(() => Run(window).Contains("frame 10", StringComparison.Ordinal), () => $"the game to run its script ({Run(window)})", TimeSpan.FromMinutes(1));
            // Passenger listens for the game as its remote debugger, on loopback.
            Assert.Contains($"{game.Godot.Executable} --path {folder} {Passenger.App.Godot.GodotGame.RemoteDebug} tcp://127.0.0.1:", Run(window), StringComparison.Ordinal);
            Assert.Contains(" --headless\n", Run(window), StringComparison.Ordinal);
            Assert.StartsWith("This program runs without Hot Reload: Run it with Hot Reload on", window.Actions.WhyNot(AppActions.ApplyHotReloadChanges, window.Actions.Context())?.Shown);
            Stop(window);

            RunConfigurationsDialog dialog = window.ShowRunConfigurations();
            Assert.True(dialog.Choose(edited.Name), $"Edit Configurations lists no {edited.Name}");
            Ui.WaitFor(() => dialog.Note.Contains($"Hot Reload: {GodotLaunch.EditorReloads.English}.", StringComparison.Ordinal),
                () => $"the editor's configuration to say what Hot Reload is to Godot's editor ({dialog.Note})");
            dialog.Close();
            Ui.Settle();
        }
        finally
        {
            End(window);
        }
    }

    /// <summary>Run with Hot Reload on starts the game held for a quiet debugger, nothing of a debug session shown: an edit to
    /// the method its _Process calls, applied by Apply Hot Reload Changes, is what the game then prints in the Run console.</summary>
    private void Run_with_Hot_Reload_on_applies_an_edit_to_the_running_game_through_a_quiet_debugger()
    {
        MainWindow window = game.Open(ScriptPath);
        try
        {
            Choose(window, Generated(window, "Spinner"));
            Ui.Launched(window, window.Builds.RunAsync(hotReload: true), "the game's build and start with Hot Reload on", TimeSpan.FromMinutes(3));
            Ui.WaitFor(() => window.Debugger.Running.Any(r => r.Name == "Spinner on Godot") && Run(window).Contains("frame 10", StringComparison.Ordinal),
                () => $"the game to run with the debugger attached for Hot Reload ({window.Status}; {Run(window)})", TimeSpan.FromMinutes(1));
            Assert.Equal("Running Spinner on Godot with Hot Reload: a save applies its changes", window.Status);
            Assert.False(window.Debugger.IsDebugging, "Run with Hot Reload showed a debug session");
            Assert.DoesNotContain("dotnet watch", Run(window), StringComparison.Ordinal);
            Assert.Null(window.Actions.WhyNot(AppActions.ApplyHotReloadChanges, window.Actions.Context())?.Shown);

            Typing.Replace(window, "{Greeting} {frames}", "tick {frames}");
            Ui.Run(window, AppActions.ApplyHotReloadChanges);
            Ui.WaitFor(() => window.Debugger.LastApplied is not null, "Hot Reload to say what it applied");
            Assert.True(window.Debugger.LastApplied!.Result == HotReloadResult.Applied, $"The edit to the game's script was not applied: {window.Debugger.LastApplied.Said}");
            Ui.WaitFor(() => Run(window).Contains("tick ", StringComparison.Ordinal), () => $"the game to print what the edited method prints ({Run(window)})", TimeSpan.FromMinutes(1));
            Assert.False(window.Debugger.IsDebugging, "Hot Reload's apply showed a debug session");
            Stop(window);
            Ui.WaitFor(() => window.Debugger.Running.Count == 0, "the quiet session to end with the game");
        }
        finally
        {
            End(window);
        }
    }

    /// <summary>Debug of the game stops at a breakpoint in its script's _Process, Godot having loaded the script's assembly
    /// itself, the script's frames alone shown as the person's code: never GodotSharp's (which Godot carries built for
    /// debugging) nor the glue Godot's generators write beside the script, which calls _Process; with Record Calls on, the
    /// game records from its start, its moments the script's calls alone; an edit to the script applied by Hot Reload is what
    /// the game prints once it goes on, and Step Into at that print, a call into GodotSharp, stays in the script.</summary>
    private void A_breakpoint_in_Process_stops_the_game_in_its_own_code_alone_and_a_Hot_Reload_edit_reaches_it()
    {
        MainWindow window = game.Open(ScriptPath);
        try
        {
            Choose(window, Generated(window, "Spinner"));
            CodeEditor editor = window.EditorArea.CodeEditor;
            int line = LineOf(editor, "frames++;");
            editor.GoTo(new TextPosition(line, 9));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            Ui.Launched(window, window.DebugAsync(), "the game's build and start under the debugger", TimeSpan.FromMinutes(3));
            Passenger.App.ToolWindows.DebugModel debug = window.BottomPanel.Debug;
            Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && editor.LineMarks.Any(m => m.Kind == LineMarkKind.ExecutionPoint && m.Line == line)
                && debug.Frames.Count > 1, () => $"the game to stop at the breakpoint in _Process ({window.Debugger.Session?.State}, {Ui.Said(window)}; {window.Debugger.Output()})",
                TimeSpan.FromMinutes(1));
            // Recorded from its start inside Godot's .NET: the script's own calls, never GodotSharp's nor the generated glue's.
            Ui.WaitFor(() => debug.TimelineRead is { Moments.Count: > 0 }, () => $"the stop's recording to be read ({Ui.Said(window)}; {window.Debugger.Summary})");
            Passenger.Dap.TimelineResponse recorded = debug.TimelineRead!;
            Assert.True(recorded.Moments.Any(m => m.Said.Format.StartsWith("_Ready(", StringComparison.Ordinal) || m.Said.Format.StartsWith("_Process(", StringComparison.Ordinal))
                && recorded.Moments.All(m => m.Place.Source?.Path is { } recordedIn && PathNames.Same(recordedIn, ScriptPath)),
                "The game's recording holds " + string.Join(" · ", recorded.Moments.Take(12).Select(m => $"{m.Said.Format} at {m.Place.Source?.Path}:{m.Place.Line}"))
                + ", where it holds the script's calls alone");
            string[] owned = [.. debug.Frames.Where(f => f.PresentationHint != Passenger.Dap.FrameHints.Subtle).Select(f => $"{f.Name} at {f.Source?.Path}:{f.Line}")];
            // The generated glue calling _Process: 4.7's InvokeGodotClassMethod, 4.8's method trampolines.
            Assert.True(debug.Frames.Any(f => f.Name.Contains("InvokeGodotClassMethod", StringComparison.Ordinal) || f.Name.Contains(".GodotInternal.", StringComparison.Ordinal))
                && debug.Frames.Where(f => f.PresentationHint != Passenger.Dap.FrameHints.Subtle).All(f => f.Source?.Path is { } path && PathNames.Same(path, ScriptPath)),
                $"The stop's frames shown as the person's code are {string.Join("; ", owned)}, where only the script's are, the generated glue calling _Process and GodotSharp below it not: "
                + string.Join("; ", debug.Frames.Select(f => $"{f.Name} {f.PresentationHint}")));

            editor.GoTo(new TextPosition(line, 9));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            Typing.Replace(window, "{Greeting} {frames}", "tick {frames}");
            Ui.Run(window, AppActions.ApplyHotReloadChanges);
            Ui.WaitFor(() => window.Debugger.LastApplied is not null, "Hot Reload to say what it applied");
            Assert.True(window.Debugger.LastApplied!.Result == HotReloadResult.Applied, $"The edit to the game's script was not applied: {window.Debugger.LastApplied.Said}");
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => window.Debugger.Output().ToString().Contains("tick", StringComparison.Ordinal),
                () => $"the game to print what the edited script prints ({window.Debugger.Output()})", TimeSpan.FromMinutes(1));

            // Step Into at a call into GodotSharp passes over it, Just My Code taking the script's own code alone.
            int print = LineOf(editor, "GD.Print(");
            editor.GoTo(new TextPosition(print - 1, 9));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.Count > 0 && debug.Frames[0].Line == print,
                () => $"the game to stop at Say's print ({window.Debugger.Session?.State}, {string.Join(", ", debug.Frames.Take(1).Select(f => $"{f.Source?.Path}:{f.Line}"))})", TimeSpan.FromMinutes(1));
            Ui.Run(window, AppActions.StepInto);
            Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.Count > 0 && debug.Frames[0].Line != print,
                () => $"Step Into at Say's print to stop ({window.Debugger.Session?.State}; {Ui.Said(window)})", TimeSpan.FromMinutes(1));
            Passenger.Dap.DapStackFrame stepped = debug.Frames[0];
            Assert.True(stepped.Source?.Path is { } into && PathNames.Same(into, ScriptPath) && stepped.Line == print + 1,
                $"Step Into at Say's print stopped in {stepped.Name} at {stepped.Source?.Path}:{stepped.Line}, where it passes over GodotSharp's GD.Print to Say's end, line {print + 1}");
        }
        finally
        {
            End(window);
        }
    }

    /// <summary>A recorded game on .NET 10 (Godot's .NET given an installation of .NET 10 alone) whose node's _Ready makes the
    /// entry .NET starts each thread through first in a fresh reservation of its precodes, then starts a thread: run alone it
    /// says so and runs the thread. Debugged, recording, .NET's trace of that thread's start would read the uncommitted page
    /// before the entry and end the game, and Godot runs no startup hook, so the debugger has Passenger's hook make the entry
    /// as Godot first calls into the game's .NET: the game finds it made before, runs its thread and plays on, recorded.</summary>
    private void A_recorded_game_on_dotnet_10_starts_a_thread_where_dotnets_trace_of_its_start_reads_before_its_entry_and_plays_on()
    {
        (string? dotnet, string? missing) = Dotnet10Alone();
        Assert.SkipWhen(dotnet is null, missing ?? string.Empty);
        string edge = Path.Combine(game.Folder, "Edge.cs");
        string pads = Path.Combine(game.Folder, "Pad.cs");
        File.WriteAllText(edge, Edge);
        File.WriteAllText(pads, Pads());
        File.WriteAllText(Path.Combine(game.Folder, "main.tscn"), EdgeScene);
        MainWindow window = game.Open(ScriptPath);
        try
        {
            Choose(window, Generated(window, "Spinner"), dotnet: dotnet);
            Ui.Launched(window, window.Builds.RunAsync(hotReload: false), "the game's build and run alone", TimeSpan.FromMinutes(3));
            Ui.WaitFor(() => Run(window).Contains("the new thread ran", StringComparison.Ordinal) && Run(window).Contains("frame 10", StringComparison.Ordinal),
                () => $"the game run alone to run its thread and play on ({Run(window)})", TimeSpan.FromMinutes(1));
            string alone = Run(window);
            Assert.True(alone.Contains("on .NET 10.", StringComparison.Ordinal) && alone.Contains(", first in a fresh reservation", StringComparison.Ordinal),
                $"Run alone, the game did not make the entry each thread starts through first in a fresh reservation on .NET 10, so debugged without Passenger's hook it would not end at its thread's start and the debugged run below holds nothing; it says:\n{alone}");
            Stop(window);

            window.ApplySettings(window.Settings with { RecordCalls = true });
            CodeEditor editor = window.EditorArea.CodeEditor;
            int line = LineOf(editor, "frames++;");
            editor.GoTo(new TextPosition(line, 9));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            Ui.Launched(window, window.DebugAsync(), "the game's build and start under the debugger, recording", TimeSpan.FromMinutes(3));
            Passenger.App.ToolWindows.DebugModel debug = window.BottomPanel.Debug;
            Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && debug.Frames.Count > 0 || !window.Debugger.IsDebugging,
                () => $"the game to stop in _Process or end ({window.Debugger.Session?.State}, {Ui.Said(window)}; {window.Debugger.Output()})", TimeSpan.FromMinutes(1));
            string said = window.Debugger.Output().ToString();
            Assert.True(window.Debugger.Session?.State == DebugState.Paused && said.Contains("the new thread ran", StringComparison.Ordinal),
                $"Debugged recording, the game did not run its thread and come to _Process, so .NET's trace of the thread's start ended it; it says:\n{said}");
            Assert.True(said.Contains(", made before", StringComparison.Ordinal),
                $"Debugged recording, the game made the entry each thread starts through itself, so the debugger did not have Passenger's hook make it as Godot first called into the game's .NET; it says:\n{said}");
            Ui.WaitFor(() => debug.TimelineRead is { Moments.Count: > 0 }, () => $"the stop's recording to be read ({Ui.Said(window)}; {window.Debugger.Summary})");
            Assert.True(debug.TimelineRead!.Moments.Any(m => m.Place.Source?.Path is { } recordedIn && PathNames.Same(recordedIn, edge)),
                "The game's recording holds " + string.Join(" · ", debug.TimelineRead.Moments.Take(12).Select(m => $"{m.Said.Format} at {m.Place.Source?.Path}:{m.Place.Line}"))
                + ", where it holds the edge node's calls as it made the entry, recorded from the game's start");

            editor.GoTo(new TextPosition(line, 9));
            Ui.Run(window, AppActions.ToggleBreakpoint);
            Ui.Run(window, AppActions.Resume);
            Ui.WaitFor(() => window.Debugger.Output().ToString().Contains("frame 10", StringComparison.Ordinal),
                () => $"the debugged game to play on past its thread ({window.Debugger.Session?.State}; {window.Debugger.Output()})", TimeSpan.FromMinutes(1));
        }
        finally
        {
            window.ApplySettings(window.Settings with { RecordCalls = new AppSettings().RecordCalls });
            End(window);
            File.Delete(edge);
            File.Delete(pads);
            File.WriteAllText(Path.Combine(game.Folder, "main.tscn"), Scene);
        }
    }

    /// <summary>The scene with an edge node (<see cref="Edge"/>) under the spinner, so its _Ready runs before the first frame.</summary>
    private const string EdgeScene = """
        [gd_scene load_steps=3 format=3]

        [ext_resource type="Script" path="res://Main.cs" id="1"]
        [ext_resource type="Script" path="res://Edge.cs" id="2"]

        [node name="Main" type="Node"]
        script = ExtResource("1")

        [node name="Edge" type="Node" parent="."]
        script = ExtResource("2")

        """;

    /// <summary>A node whose _Ready makes the entry .NET starts each thread through first in a fresh reservation of its
    /// precodes, the page before it uncommitted, as EdgeThread does with 6,000 methods never called (<see cref="Pads"/>), then
    /// starts a thread, saying on which .NET it runs, where the entry was made and that the thread ran.</summary>
    private const string Edge = """
        using System;
        using System.Linq;
        using System.Reflection;
        using System.Runtime.Loader;
        using System.Threading;
        using Godot;

        public partial class Edge : Node
        {
            private const int StubPage = 16384;

            public override void _Ready()
            {
                GD.Print($"on .NET {System.Environment.Version}");
                RuntimeMethodHandle[] pads = [.. typeof(Pad).GetMethods(BindingFlags.Public | BindingFlags.Static).Where(m => m.Name.StartsWith('M')).Select(m => m.MethodHandle)];
                RuntimeMethodHandle startCallback = typeof(Thread).GetMethod("StartCallback", BindingFlags.NonPublic | BindingFlags.Instance)!.MethodHandle;
                string path = ProjectSettings.GlobalizePath("res://.godot/mono/temp/bin/Debug/Spinner.dll");
                int next = 0;
                nint Make() => pads[next++].GetFunctionPointer();
                static nint Page(nint address) => address & ~(nint)(StubPage - 1);
                Make();
                Make();
                for (int i = 0; i < 3; i++)
                {
                    AssemblyLoadContext warm = new("warm", isCollectible: true);
                    warm.LoadFromAssemblyPath(path);
                    GC.KeepAlive(warm);
                }
                nint size = 0;
                nint last = Make();
                nint reservation = 0;
                while (next < pads.Length)
                {
                    nint made = Make();
                    if (Page(made) == Page(last))
                    {
                        size = made - last;
                    }
                    else if (Page(made) - Page(last) != 2 * StubPage)
                    {
                        reservation = Page(made);
                        last = made;
                        break;
                    }
                    last = made;
                }
                AssemblyLoadContext other = new("other", isCollectible: true);
                other.LoadFromAssemblyPath(path);
                GC.KeepAlive(other);
                while (next < pads.Length && !(Page(last) == reservation + 2 * StubPage && Page(last + 2 * size - 1) != Page(last)))
                {
                    last = Make();
                }
                nint entry = startCallback.GetFunctionPointer();
                string where = Page(entry) < reservation ? "made before"
                    : entry % StubPage == 0 && Page(entry) - Page(last) > 2 * StubPage ? "first in a fresh reservation"
                    : "not first in a fresh reservation";
                GD.Print($"Thread.StartCallback's entry 0x{entry:x}, {where}");
                Thread thread = new(() => GD.Print("the new thread ran"));
                thread.Start();
                thread.Join();
            }
        }

        """;

    /// <summary>The 6,000 static methods never called that <see cref="Edge"/> asks the addresses of, each one more precode.</summary>
    private static string Pads() => "public static class Pad\n{\n"
        + string.Concat(Enumerable.Range(0, 6000).Select(i => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"    public static int M{i:D4}() => {i % 10};\n")))
        + "}\n";

    /// <summary>A debugged game that quits by itself (its GDScript's get_tree().quit(), its tree's exit held a moment, so
    /// Godot's teardown outlasts what its .NET does) ends its session through its debugger's word that its debugging ended,
    /// with the game's own exit code: the session's fallback for an adapter that never says so is not used, and nothing is
    /// left running for Passenger to end.</summary>
    private void A_debugged_game_that_quits_ends_its_session_through_its_debuggers_word_with_its_own_exit_code()
    {
        string quitter = Path.Combine(game.Folder, "quitter.gd");
        File.WriteAllText(quitter, "extends Node\n\nvar frames := 0\n\n\nfunc _process(_delta: float) -> void:\n\tframes += 1\n\tif frames == 60:\n"
            + "\t\tprint(\"quitting\")\n\t\tget_tree().quit()\n\n\nfunc _exit_tree() -> void:\n\tOS.delay_msec(2500)\n");
        File.WriteAllText(Path.Combine(game.Folder, "main.tscn"), """
            [gd_scene load_steps=3 format=3]

            [ext_resource type="Script" path="res://Main.cs" id="1"]
            [ext_resource type="Script" path="res://quitter.gd" id="2"]

            [node name="Main" type="Node"]
            script = ExtResource("1")

            [node name="Quitter" type="Node" parent="."]
            script = ExtResource("2")

            """);
        MainWindow window = game.Open(null, languageServer: false);
        try
        {
            Choose(window, Generated(window, "Spinner"));
            Ui.Launched(window, window.DebugAsync(), "the game's build and start under the debugger", TimeSpan.FromMinutes(3));
            Ui.WaitFor(() => window.Debugger.SessionNamed("Spinner on Godot") is not null, () => $"the game's session ({Debugged(window)}; {Ui.Said(window)})", TimeSpan.FromMinutes(1));
            DebugSession session = window.Debugger.SessionNamed("Spinner on Godot")!;
            Ui.WaitFor(() => session.State == DebugState.Ended, () => $"the game to quit and its session to end ({Debugged(window)}; {window.Debugger.Output()})", TimeSpan.FromMinutes(2));
            string said = window.Debugger.Output().ToString();
            Assert.True(said.Contains("quitting", StringComparison.Ordinal), $"The game's session ended before it quit by itself:\n{said}");
            Assert.False(session.FallbackUsed, $"The game's session was ended without its debugger saying its debugging ended:\n{said}");
            Assert.True(session.ExitCode == 0, $"The game's exit code was {session.ExitCode?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "never said"}, not its own 0:\n{said}");
            Assert.False(said.Contains("was left running by the debugger", StringComparison.Ordinal), $"Passenger ended the game as it tore down:\n{said}");
        }
        finally
        {
            End(window);
            File.Delete(quitter);
        }
    }

    /// <summary>The GDScript of <see cref="Profile_puts_GDScripts_and_CSharps_functions_in_one_call_tree_and_opens_the_slowest_frame_on_its_costliest_function"/>:
    /// each frame it spins in wander, then has the C# Ledger spin, which calls back into its crawl.</summary>
    private const string Crawler = "extends Node\n\nvar ledger\nvar total := 0\n\nfunc _ready():\n\tledger = load(\"res://Ledger.cs\").new()\n\n"
        + "func _process(_delta):\n\twander()\n\ttotal += ledger.Tally(2000000, self)\n\nfunc wander():\n\tvar sum := 0\n\tfor i in 60000:\n\t\tsum += i\n\ttotal = sum\n\n"
        + "func crawl():\n\tvar sum := 0\n\tfor i in 40000:\n\t\tsum += i\n\treturn sum\n";

    /// <summary>Profile of a game whose GDScript calls C# and whose C# calls GDScript back puts both languages' functions in
    /// the one call tree beside the threads, GDScript's as Godot measured them, each with its own time and opening its script,
    /// and the C# sampled; the Frames page's link opens the slowest frame alone on the call tree, its costliest function chosen.</summary>
    private void Profile_puts_GDScripts_and_CSharps_functions_in_one_call_tree_and_opens_the_slowest_frame_on_its_costliest_function()
    {
        string crawler = Path.Combine(game.Folder, "wander.gd");
        string ledger = Path.Combine(game.Folder, "Ledger.cs");
        File.WriteAllText(crawler, Crawler);
        File.WriteAllText(ledger, """
            using Godot;

            public partial class Ledger : RefCounted
            {
                public long Tally(int rounds, GodotObject back)
                {
                    long sum = 0;
                    for (int i = 0; i < rounds; i++)
                    {
                        sum += i ^ rounds;
                    }
                    return sum + back.Call("crawl").AsInt64();
                }
            }

            """);
        File.WriteAllText(Path.Combine(game.Folder, "main.tscn"), """
            [gd_scene load_steps=3 format=3]

            [ext_resource type="Script" path="res://Main.cs" id="1"]
            [ext_resource type="Script" path="res://wander.gd" id="2"]

            [node name="Main" type="Node"]
            script = ExtResource("1")

            [node name="Wanderer" type="Node" parent="."]
            script = ExtResource("2")

            """);
        MainWindow window = game.Open(null, languageServer: false);
        try
        {
            Choose(window, Generated(window, "Spinner"));
            Ui.Launched(window, window.ProfileAsync(), "the game's build and start under the profiler", TimeSpan.FromMinutes(3));
            Ui.WaitFor(() => Run(window).Contains("frame 300", StringComparison.Ordinal), () => $"the profiled game to run its scripts ({Run(window)})", TimeSpan.FromMinutes(1));
            Passenger.App.Profiling.SnapshotRead read = Ui.Await(window.SnapshotAsync(), "the game's snapshot", TimeSpan.FromMinutes(2));
            Assert.True(read.Snapshot is { Game: not null, GameFrames.Count: > 100 }, $"{read.Message}: {read.Snapshot?.GameFrames.Count} of Godot's frames, {read.Snapshot?.Game?.Why}");

            // The game's one thread runs wander or C#, never both, so the two together take no longer than the run.
            Passenger.Profiler.Snapshot run = read.Snapshot!;
            double sampledMs = run.Milliseconds(run.Threads[0].Total);
            double wanderedMs = run.Game!.Spots(run.GameFrames).First(s => s.Function.Name == "wander").SelfMs;
            Assert.True(sampledMs + wanderedMs <= run.Duration.TotalMilliseconds,
                $"C# is said to have run {sampledMs:0} ms beside wander's {wanderedMs:0} in a run of {run.Duration.TotalMilliseconds:0} ms: a sample is taken to stand for {run.SampleMs:0.00} ms");

            Passenger.App.Profiling.ProfilerView view = window.ProfilerView;
            view.ShowPage(Passenger.App.Profiling.ProfilerPage.CallTree);
            Passenger.Profiler.CallNode scripts = view.Rows.Select(r => r.Node).FirstOrDefault(n => n.Name == Passenger.Profiler.GameProfile.GDScriptRoot.English)
                ?? throw new Xunit.Sdk.XunitException($"The call tree has no GDScript beside its threads: {string.Join(", ", view.Rows.Where(r => r.Depth == 0).Select(r => r.Node.Name))}");
            string named = string.Join("; ", scripts.Ordered.Select(n => $"{n.Name} {n.Module} {n.Self}/{n.Total}"));
            foreach ((string function, string line) in new[] { ("wander", "func wander"), ("crawl", "func crawl") })
            {
                Assert.True(scripts.Ordered.FirstOrDefault(n => n.Name == function) is { Script: not null, Self: > 0 } node && node.Module == $"wander.gd:{LineOf(Crawler, line) + 1}",
                    $"The call tree's GDScript lacks {function} at its line with its own time: {named}");
            }
            Passenger.Profiler.CallNode[] sampled = [.. Nodes(view.Rows.Where(r => r.Depth == 0 && r.Node != scripts).Select(r => r.Node)).Where(n => n.Self > 0)];
            Assert.True(sampled.Any(n => n.Name.Contains("Ledger.Tally", StringComparison.Ordinal)),
                $"The call tree beside the GDScript names no time of the C# method the GDScript called: {string.Join("; ", sampled.OrderByDescending(n => n.Self).Take(8).Select(n => $"{n.Name} {n.Self}/{n.Total}"))}");

            view.ShowPage(Passenger.App.Profiling.ProfilerPage.Frames);
            Passenger.App.Profiling.GameFramesView frames = view.GamePage;
            Ui.WaitFor(() => frames.IsEffectivelyVisible && frames.FrameLink.IsEffectivelyVisible, "the Frames page's link to the slowest frame");
            Passenger.Profiler.GameFrame slowest = frames.Opened!;
            Assert.Equal(frames.Frames.Max(f => f.FrameMs), slowest.FrameMs);
            Assert.StartsWith("Open the slowest frame's calls in the call tree", frames.FrameLink.Content as string, StringComparison.Ordinal);
            Ui.Click(frames.FrameLink);
            Ui.WaitFor(() => view.Page == Passenger.App.Profiling.ProfilerPage.CallTree && view.Snapshot is { } shown && !ReferenceEquals(shown, shown.Whole) && view.ChosenCall is not null,
                () => $"the slowest frame's calls on the call tree ({view.Page}, {view.ChosenCall?.Node.Name})", TimeSpan.FromMinutes(1));
            Passenger.Profiler.CallNode chosen = view.ChosenCall!.Node;
            Passenger.Profiler.CallNode? costliest = Passenger.App.Profiling.ProfilerView.Costliest(view.Rows.Where(r => r.Depth == 0).Select(r => r.Node));
            Assert.True(costliest is not null && chosen == costliest && (chosen.Script is not null || chosen.Code is not null),
                $"The slowest frame opened on {chosen.Name} ({chosen.Self}), not its costliest function {costliest?.Name} ({costliest?.Self})");
            Assert.True(view.Snapshot!.GameFrames.Any(f => f.Number == slowest.Number), $"The call tree shows frames {string.Join(", ", view.Snapshot.GameFrames.Select(f => f.Number))}, not frame {slowest.Number}");
        }
        finally
        {
            End(window);
            File.Delete(crawler);
            File.Delete(ledger);
        }

        // Every node under some roots, the roots among them.
        static IEnumerable<Passenger.Profiler.CallNode> Nodes(IEnumerable<Passenger.Profiler.CallNode> roots) => roots.SelectMany(r => Nodes(r.Children).Prepend(r));
    }

    /// <summary>Run makes Passenger the game's remote debugger: the Live Visual Tree shows its scene tree, the Main node's
    /// script property typed there is what the game then prints, the error the script raises is in Problems at its line and
    /// linked from Godot's words in the Run console, and the window's status line reads the game's monitors.</summary>
    private void The_running_games_tree_shows_its_nodes_a_property_typed_there_changes_it_its_error_links_to_its_line_and_its_monitors_read()
    {
        MainWindow window = game.Open(null, languageServer: false);
        try
        {
            Choose(window, Generated(window, "Spinner"));
            Ui.Launched(window, window.RunAsync(), "the game's build and start", TimeSpan.FromMinutes(3));
            Ui.WaitFor(() => window.LiveTree.Rows.Any(r => r.Element.Name == "Main"),
                () => $"the Live Visual Tree to show the game's nodes ({window.LiveSource?.State}; {string.Join(", ", window.LiveTree.Rows.Select(r => r.Element.Name))})",
                TimeSpan.FromMinutes(1));
            Assert.Contains(window.LiveTree.Rows, r => r.Element.Name == "root" && r.Element.Type == "Window");

            Passenger.App.LiveTree.LiveTreeView tree = window.LiveTree;
            tree.Tree.SelectedItem = tree.Rows.First(r => r.Element.Name == "Main");
            Ui.WaitFor(() => window.LiveDetails.PropertyRows.Any(p => p.Name == "Greeting"), () => $"Main's properties ({window.LiveDetails.Details?.Type}: {string.Join(", ", window.LiveDetails.PropertyRows.Select(p => p.Name))})");
            Assert.Equal("frame", window.LiveDetails.PropertyRows.First(p => p.Name == "Greeting").Value);
            Assert.True(window.LiveDetails.Details!.Source is { } script && PathNames.Same(script.File, ScriptPath), $"Main's link goes to {window.LiveDetails.Details.Source?.File}, not its script");
            window.LiveDetails.PropertyList.SelectedItem = window.LiveDetails.PropertyRows.First(p => p.Name == "Greeting");
            window.LiveDetails.Edit(window.LiveDetails.PropertyRows.First(p => p.Name == "Greeting"));
            Ui.WaitFor(() => window.LiveDetails.Editing is { IsVisible: true }, "the Greeting's value to become a box to type in");
            window.LiveDetails.Editing!.Focus();
            window.LiveDetails.Editing.SelectAll();
            window.KeyTextInput("hello");
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => Run(window).Contains("hello ", StringComparison.Ordinal), () => $"the game to print the greeting typed ({Run(window)})", TimeSpan.FromMinutes(1));
            Ui.WaitFor(() => window.LiveDetails.PropertyRows.Any(p => p.Name == "Greeting" && p.Value == "hello"), "the Greeting's row to show what the game now holds");

            int raised = LineOf(File.ReadAllText(ScriptPath), "GD.PushError");
            Ui.WaitFor(() => window.BottomPanel.Problems.GodotProblems.Any(p => p.Message == "Spinner fell over"),
                () => $"Problems' Godot tab to list the error ({string.Join("; ", window.BottomPanel.Problems.GodotProblems.Select(p => $"{p.Message} {p.Where}"))})");
            Passenger.App.Run.Problem error = window.BottomPanel.Problems.GodotProblems.First(p => p.Message == "Spinner fell over");
            Assert.True(PathNames.Same(error.Path!, ScriptPath) && error.Position.Line == raised - 1, $"The error is placed at {error.Path}:{error.Position.Line + 1}, not Main.cs:{raised}");
            string at = Run(window).Split('\n').First(l => l.Contains("(res://Main.cs:", StringComparison.Ordinal)).TrimEnd('\r');
            Passenger.App.ToolWindows.FileLink link = Assert.IsType<Passenger.App.ToolWindows.FileLink>(Assert.Single(Ui.LinksIn(window.BottomPanel.Run.Links, at)).Target);
            Assert.True(PathNames.Same(link.Path, ScriptPath) && link.Position.Line == raised - 1, $"Godot's line '{at}' links to {link.Path}:{link.Position.Line + 1}");

            Ui.WaitFor(() => window.Session.Game?.Monitors is { Objects: > 0, Nodes: >= 2 }, "the game's monitors");
            Ui.WaitFor(() => tree.MonitorsLine?.Contains(" FPS · ", StringComparison.Ordinal) == true, () => $"the Live Visual Tree to read the game's monitors ({tree.MonitorsLine})");
            string german = (window.Session.Game!.Monitors! with { Process = 0.0012 }).Said.In(UiLanguage.Of("de", LanguageSetting.Carried)!);
            Assert.True(german.Contains("1,2 ms", StringComparison.Ordinal), $"The monitors' line in German writes a frame's process time as \"{german}\", where German writes 1,2 as its other numbers");
            Stop(window);
        }
        finally
        {
            End(window);
        }
    }

    /// <summary>A configuration the folder generated, by its name.</summary>
    private static RunConfiguration Generated(MainWindow window, string name)
    {
        Ui.WaitFor(() => window.Configurations.Any(c => c.Generated && c.Name == name),
            () => $"the Godot project's configuration {name} ({string.Join(", ", window.Configurations.Select(c => c.Name))})", TimeSpan.FromMinutes(1));
        return window.Configurations.Single(c => c.Generated && c.Name == name);
    }

    /// <summary>A copy of a generated configuration chosen, Godot run headless and its user folders the run's, never the
    /// person's, in the console given; its .NET the installation at <paramref name="dotnet"/> where given.</summary>
    private void Choose(MainWindow window, RunConfiguration generated, ConsoleKind console = ConsoleKind.Internal, string? dotnet = null)
    {
        Dictionary<string, string> environment = new(game.Homes);
        if (dotnet is not null)
        {
            environment[RuntimeVariables.Root] = dotnet;
            environment[RuntimeVariables.RootFor(System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture.ToString())] = dotnet;
        }
        window.SetConfigurations([generated with { Name = $"{generated.Name} on Godot", Generated = false, Arguments = "--headless", Environment = environment, Console = console }],
            $"{generated.Name} on Godot");
    }

    /// <summary>An installation of the run's own .NET 10 runtime alone, the newest Godot's .NET rolls forward to there: its
    /// host's resolver copied, as the resolver takes the folder it lies in for the installation's, and the runtime's folder
    /// linked; null, with why, where the run's .NET holds no .NET 10 runtime or no link can be made.</summary>
    private static (string? Root, string? Missing) Dotnet10Alone()
    {
        string root = Dotnet.Root();
        string runtimes = Path.Combine(root, "shared", "Microsoft.NETCore.App");
        string fxr = Path.Combine(root, "host", "fxr");
        if ((Directory.Exists(runtimes) ? VersionOrder.Newest(Directory.GetDirectories(runtimes).Where(d => Path.GetFileName(d).StartsWith("10.", StringComparison.Ordinal))) : null) is not { } runtime
            || (Directory.Exists(fxr) ? VersionOrder.Newest(Directory.GetDirectories(fxr)) : null) is not { } resolver)
        {
            return (null, $"The run's .NET at {root} holds no .NET 10 runtime for a game on .NET 10 to run on");
        }
        string made = TestFolders.Create("dotnet10-");
        string copied = Directory.CreateDirectory(Path.Combine(made, "host", "fxr", Path.GetFileName(resolver))).FullName;
        foreach (string file in Directory.GetFiles(resolver))
        {
            File.Copy(file, Path.Combine(copied, Path.GetFileName(file)));
        }
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(Directory.CreateDirectory(Path.Combine(made, "shared", "Microsoft.NETCore.App")).FullName, Path.GetFileName(runtime)), runtime);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return (null, $"No link to .NET 10's runtime could be made for a game on .NET 10 to run on: {error.Message}");
        }
        return (made, null);
    }

    private static int LineOf(string text, string code) => Array.FindIndex(text.Split('\n'), l => l.Contains(code, StringComparison.Ordinal)) + 1;

    private static int LineOf(CodeEditor editor, string code)
    {
        string[] lines = editor.Document.Snapshot.ToString().Split('\n');
        int index = Array.FindIndex(lines, l => l.Contains(code, StringComparison.Ordinal));
        Assert.True(index >= 0, $"The script has no line of {code}");
        return index + 1;
    }

    private static string Run(MainWindow window)
    {
        window.BottomPanel.Run.Flush();
        return window.BottomPanel.Run.Document.Snapshot.ToString();
    }

    private static void Stop(MainWindow window)
    {
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.IsRunning, "the game to end");
    }

    /// <summary>Stop of what still runs, then the window closed; a failure names each game given whose process still runs.</summary>
    private static void End(MainWindow window, IReadOnlyList<(string Name, int? Process)>? games = null)
    {
        if (window.Debugger.IsDebugging || window.IsRunning || window.Profiling is not null)
        {
            Ui.Run(window, AppActions.Stop);
            Ui.WaitFor(() => !window.Debugger.IsDebugging && !window.IsRunning, () => $"the game to end ({Debugged(window)}; {window.Status}; {Running(games ?? [])})");
        }
        window.Close();
    }

    /// <summary>Each Debug tab's state, the chosen one marked.</summary>
    private static string Debugged(MainWindow window) => string.Join(", ", window.Debugger.Tabs.Select(t =>
        $"{t.Name}{(t.IsChosen ? " chosen" : string.Empty)}: {(t.IsLive ? t.Session?.State.ToString() ?? "opening" : "ended")}"));

    /// <summary>Whether each game's process still runs, by its id.</summary>
    private static string Running(IReadOnlyList<(string Name, int? Process)> games) => string.Join(", ", games.Select(g =>
        $"{g.Name}'s process {(g.Process is int id ? $"{id} {(DotnetProcesses.Runs(id) ? "still runs" : "has ended")}" : "unknown")}"));

    /// <summary>A Godot 4 C# project of one scene, its node's script <see cref="Script"/>, on the Godot found: its
    /// Godot.NET.Sdk the version that Godot carries, restored from that Godot's own packages alone.</summary>
    public sealed class Game : SharedProject
    {
        public Game()
            : base("godot-")
        {
            Godot = GodotExecutables.Find(null);
            Homes = Home(Path.Combine(Folder, "..", Path.GetFileName(Folder) + "-home"));
            if (Godot is not { WhyNot: null, Version: { } version, Packages: { } packages })
            {
                return;
            }
            Make(Folder, version, packages, Script, Scene);
        }

        /// <summary>Writes a Godot 4 C# project named Spinner into a folder: its project.godot (the scene its game starts in
        /// res://main.tscn), its project on the Godot.NET.Sdk of the Godot's version, its script Main.cs and scene, and a
        /// nuget.config whose one source is the Godot's own packages.</summary>
        internal static void Make(string folder, string version, string packages, string script, string scene)
        {
            string PathOf(string name) => Path.Combine(folder, name);
            string features = string.Join('.', version.Split('.').Take(2));
            File.WriteAllText(PathOf("project.godot"), $"""
                ; Engine configuration file.
                config_version=5

                [application]

                config/name="Spinner"
                run/main_scene="res://main.tscn"
                config/features=PackedStringArray("{features}", "C#")

                [dotnet]

                project/assembly_name="Spinner"

                """);
            File.WriteAllText(PathOf("Spinner.csproj"), $"<Project Sdk=\"Godot.NET.Sdk/{version}\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n"
                + "    <EnableDynamicLoading>true</EnableDynamicLoading>\n  </PropertyGroup>\n</Project>\n");
            File.WriteAllText(PathOf("Main.cs"), script);
            File.WriteAllText(PathOf("main.tscn"), scene);
            File.WriteAllText(PathOf("nuget.config"), $"""
                <?xml version="1.0" encoding="utf-8"?>
                <configuration>
                  <packageSources>
                    <clear />
                    <add key="godot" value="{System.Security.SecurityElement.Escape(packages)}" />
                  </packageSources>
                </configuration>
                """);
            // Godot's build output goes under .godot, made now so a reset takes no folder the first build makes for one a test added.
            Directory.CreateDirectory(PathOf(Path.Combine(IgnoredFolders.GodotCache, "mono", "temp")));
        }

        /// <summary>The Godot found, or null.</summary>
        public GodotFound? Godot { get; }

        /// <summary>Why each test skips, where it does.</summary>
        public string Skipped => Godot is null ? "No Godot was found (GODOT, the PATH, Applications): install Godot 4's .NET build to run these tests"
            : $"The Godot found cannot run a C# game: {Godot.WhyNot}";

        /// <summary>The variables that give Godot user folders of the run's, where its game keeps its logs and its editor
        /// its settings: HOME on macOS and Linux (and XDG's on Linux), APPDATA and LOCALAPPDATA on Windows.</summary>
        public IReadOnlyDictionary<string, string> Homes { get; }

        public override ValueTask InitializeAsync() => Godot is { WhyNot: null } ? base.InitializeAsync() : ValueTask.CompletedTask;

        /// <summary>The variables that keep a Godot's user folders under <paramref name="home"/>.</summary>
        internal static Dictionary<string, string> Home(string home) => Passenger.App.Godot.GodotUserFolders.Under(home);
    }
}
