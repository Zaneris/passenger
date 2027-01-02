using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App.Editors;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Data breakpoints, from the window: Set Data Breakpoint on a field in Variables stops the program at the
/// line that changes it, the breakpoint listed in the Breakpoints window with a line breakpoint's options. The .NET
/// runtime watches memory for a debugger on Windows x64 alone, so there the program is debugged, and elsewhere the
/// action is greyed saying so. Debugged through the window, so run alone.</summary>
[Collection(ProcessAlone.Name)]
public sealed class DataBreakpointTests : IClassFixture<RestoredFolders>, IDisposable
{
    /// <summary>Program.cs's line (from zero) where the program waits to be watched, and the one that writes the field.</summary>
    private const int Ready = 6;
    private const int Writes = 27;

    private const string OnlyOnWindowsX64 = "Data breakpoints are only available on Windows x64, where the .NET runtime watches memory for a debugger";

    private readonly string folder;
    private readonly string program;

    /// <summary>Where each step of a flow takes its own folder from.</summary>
    private readonly RestoredFolders folders;

    public DataBreakpointTests(RestoredFolders folders)
    {
        this.folders = folders;
        folder = folders.Take("data-", made =>
        {
            File.WriteAllText(Path.Combine(made, "Sum.csproj"), Project);
            File.WriteAllText(Path.Combine(made, "Program.cs"), Source);
            return made;
        });
        program = Path.Combine(PathNames.Canonical(folder), "Program.cs");
    }

    private const string Project =
        $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n"
        + "    <ImplicitUsings>enable</ImplicitUsings>\n    <AllowUnsafeBlocks>true</AllowUnsafeBlocks>\n  </PropertyGroup>\n</Project>\n";

    // Garbage before the neighbour, so the compacting collection moves it; the counter, watched, is held where it is. A
    // statement follows the write: the runtime stops only where the thread can be, which a method's epilog is not.
    private const string Source =
        "using System.Runtime.CompilerServices;\n"
        + "\n"
        + "List<byte[]> before = Garbage();\n"
        + "Neighbour neighbour = new();\n"
        + "List<byte[]> after = Garbage();\n"
        + "Counter counter = new();\n"
        + "Console.WriteLine(\"ready\");\n"
        + "nint was = Place.Of(neighbour);\n"
        + "before.Clear();\n"
        + "after.Clear();\n"
        + "GC.Collect(2, GCCollectionMode.Forced, blocking: true, compacting: true);\n"
        + "Console.WriteLine($\"collected; the neighbour moved: {Place.Of(neighbour) != was}\");\n"
        + "counter.Set(0);\n"
        + "counter.Set(2);\n"
        + "counter.Set(3);\n"
        + "Console.WriteLine($\"count {counter.Count}\");\n"
        + "\n"
        + "static List<byte[]> Garbage() => [.. Enumerable.Range(0, 4000).Select(_ => new byte[48])];\n"
        + "\n"
        + "sealed class Counter\n"
        + "{\n"
        + "    private int count, first, second, third, fourth;\n"
        + "\n"
        + "    public int Count => count;\n"
        + "\n"
        + "    public void Set(int value)\n"
        + "    {\n"
        + "        count = value;\n"
        + "        Console.WriteLine($\"set {value}\");\n"
        + "    }\n"
        + "}\n"
        + "\n"
        + "sealed class Neighbour\n"
        + "{\n"
        + "    public long Payload = 7;\n"
        + "}\n"
        + "\n"
        + "static unsafe class Place\n"
        + "{\n"
        + "    public static nint Of(object value) => *(nint*)Unsafe.AsPointer(ref value);\n"
        + "}\n";

    public void Dispose() => TestFolders.Delete(folder);

    private static bool Watches => OperatingSystem.IsWindows() && RuntimeInformation.OSArchitecture == Architecture.X64;

    /// <summary>Set Data Breakpoint on a field stops at the line that changes it, after a compacting collection too,
    /// and not where it is written unchanged; at its stop Set Next Statement shows its line and Step Over runs it; the
    /// Breakpoints window lists it and removing it there lets the program run past the writes; a condition typed for
    /// it decides which write stops, and one that cannot be told stops at the write saying why.</summary>
    [AvaloniaFact]
    public void A_data_breakpoint_stops_where_its_field_changes_as_its_condition_allows_and_lets_the_program_go_once_removed()
    {
        Flow.StepApart<DataBreakpointTests>("set data breakpoint on a field stops at the line that changes it after a compacting collection and not where it is written unchanged", () => new DataBreakpointTests(folders), t =>
        {
            t.Set_data_breakpoint_on_a_field_stops_at_the_line_that_changes_it_after_a_compacting_collection_and_not_where_it_is_written_unchanged();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<DataBreakpointTests>("at a data breakpoint's stop set next statement shows its line and step over runs that line", () => new DataBreakpointTests(folders), t =>
        {
            t.At_a_data_breakpoints_stop_set_next_statement_shows_its_line_and_step_over_runs_that_line();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<DataBreakpointTests>("the Breakpoints window lists a data breakpoint and removing it there lets the program run past the writes", () => new DataBreakpointTests(folders), t =>
        {
            t.The_breakpoints_window_lists_a_data_breakpoint_and_removing_it_there_lets_the_program_run_past_the_writes();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<DataBreakpointTests>("a fifth data breakpoint turned on again is refused alone and the four watched stay so", () => new DataBreakpointTests(folders), t =>
        {
            t.A_fifth_data_breakpoint_turned_on_again_is_refused_alone_and_the_four_watched_stay_so();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<DataBreakpointTests>("a condition typed for a data breakpoint in the Breakpoints window decides which write stops", () => new DataBreakpointTests(folders), t =>
        {
            t.A_condition_typed_for_a_data_breakpoint_in_the_breakpoints_window_decides_which_write_stops();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<DataBreakpointTests>("a data breakpoint's condition that cannot be told stops at the write and says why on the breakpoint", () => new DataBreakpointTests(folders), t =>
        {
            t.A_data_breakpoints_condition_that_cannot_be_told_stops_at_the_write_and_says_why_on_the_breakpoint();
            OpenWindows.CloseAll();
        });
    }

    private void Set_data_breakpoint_on_a_field_stops_at_the_line_that_changes_it_after_a_compacting_collection_and_not_where_it_is_written_unchanged()
    {
        Assert.SkipUnless(Watches, OnlyOnWindowsX64);
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Passenger.App.ToolWindows.DebugModel view = PausedAtReady(window);
        VariableNode count = Member(view, "counter", "count");
        Assert.Equal(DebuggingWords.SetDataBreakpoint.Shown, Offered(window, view, count).Item.Header as string);
        Ui.ChooseFromMenu(window.DebugWindow.VariablesList, DebuggingWords.SetDataBreakpoint.Shown);
        DataBreakpoint watched = Assert.Single(window.Debugger.Breakpoints.Data);
        Assert.StartsWith("count on counter", watched.Location, StringComparison.Ordinal);
        Ui.WaitFor(() => watched.Status == BreakpointStatus.Bound, $"the debugger to take the data breakpoint, not to say {watched.Message}");
        Assert.Equal(DebuggingWords.RemoveDataBreakpoint.Shown, Offered(window, view, Member(view, "counter", "count")).Item.Header as string);

        // Set(0) writes the value the field has, which does not stop it; Set(2) changes it, after the collection.
        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => window.Debugger.Session?.StopReason == "data breakpoint" || window.Debugger.Session?.State == DebugState.Ended, "the stop at the write");
        Assert.True(window.Debugger.Session?.StopReason == "data breakpoint", $"The program never stopped at the write to count: {window.Status}");
        string console = window.BottomPanel.Debug.Console.Document.Snapshot.ToString();
        Assert.True(console.Contains("collected; the neighbour moved: True", StringComparison.Ordinal),
            $"The collection before the write moved nothing, so it did not test that the watch holds through one: {console}");
        Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(Writes, LineMarkKind.ExecutionPoint)), "the execution point at the line that wrote the field");
        Ui.WaitFor(() => Value(window, "value") == "2", "the stop at Set(2), past Set(0)'s write of the same value");
        Says(window, "Data Breakpoint Hit: count on counter");
        Says(window, "Previous Value: 0, New Value: 2");

        Ui.Run(window, AppActions.StepOver);
        Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(Writes + 1, LineMarkKind.ExecutionPoint)), "the step to the line after the write");

        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => Value(window, "value") == "3", "the stop at the next write that changes count");
        Says(window, "Previous Value: 2, New Value: 3");
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        // The object was that session's: the breakpoint goes with it.
        Assert.Empty(window.Debugger.Breakpoints.Data);
        window.Close();
    }

    /// <summary>At a data breakpoint's stop, shown at the write the thread has gone past, Set Next Statement onto the line
    /// after it shows the stop there, and Step Over runs that line, stopping after it.</summary>
    private void At_a_data_breakpoints_stop_set_next_statement_shows_its_line_and_step_over_runs_that_line()
    {
        Assert.SkipUnless(Watches, OnlyOnWindowsX64);
        MainWindow window = Open();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Passenger.App.ToolWindows.DebugModel view = PausedAtReady(window);
        window.DebugWindow.VariablesList.SelectedItem = Member(view, "counter", "count");
        Ui.ChooseFromMenu(window.DebugWindow.VariablesList, DebuggingWords.SetDataBreakpoint.Shown);
        DataBreakpoint watched = Assert.Single(window.Debugger.Breakpoints.Data);
        Ui.WaitFor(() => watched.Status == BreakpointStatus.Bound, $"the debugger to take the data breakpoint, not to say {watched.Message}");
        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => window.Debugger.Session?.StopReason == "data breakpoint" || window.Debugger.Session?.State == DebugState.Ended, "the stop at the write");
        Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(Writes, LineMarkKind.ExecutionPoint)), "the execution point at the line that wrote the field");

        editor.GoTo(new TextPosition(Writes + 1, 8));
        Ui.Run(window, AppActions.SetNextStatement);
        Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(Writes + 1, LineMarkKind.ExecutionPoint)),
            () => $"the arrow at the line Set Next Statement chose, not the write's (marks {string.Join(", ", editor.LineMarks)}; status: {window.Status})");
        Ui.Run(window, AppActions.StepOver);
        Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(Writes + 2, LineMarkKind.ExecutionPoint)),
            () => $"Step Over to run the line and stop after it (marks {string.Join(", ", editor.LineMarks)})");
        Assert.Contains("set 2", window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        window.Close();
    }

    private void The_breakpoints_window_lists_a_data_breakpoint_and_removing_it_there_lets_the_program_run_past_the_writes()
    {
        Assert.SkipUnless(Watches, OnlyOnWindowsX64);
        MainWindow window = Open();
        Passenger.App.ToolWindows.DebugModel view = PausedAtReady(window);
        window.DebugWindow.VariablesList.SelectedItem = Member(view, "counter", "count");
        Ui.ChooseFromMenu(window.DebugWindow.VariablesList, DebuggingWords.SetDataBreakpoint.Shown);
        DataBreakpoint watched = Assert.Single(window.Debugger.Breakpoints.Data);

        Ui.Run(window, AppActions.ViewBreakpoints);
        BreakpointsWindow breakpoints = Assert.IsType<BreakpointsWindow>(window.Popup);
        Assert.Equal(["Program.cs:7", watched.Location, ExceptionBreakpoint.AnyException], breakpoints.Listed.Select(b => b.Location));
        Assert.Contains(breakpoints.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Data Breakpoints");
        Ui.Click(Row(breakpoints, watched.Location));
        Assert.Same(watched, breakpoints.Chosen);
        Ui.Press(window, "Delete");
        Assert.Equal(["Program.cs:7", ExceptionBreakpoint.AnyException], breakpoints.Listed.Select(b => b.Location));
        Ui.Press(window, "Escape");
        Assert.Empty(window.Debugger.Breakpoints.Data);

        // Paused until the debugger answers the resume, which no background work waits for: only a state after it counts.
        DebugSession session = window.Debugger.Session!;
        bool resumed = false;
        session.StateChanged += (_, _) => resumed |= session.State != DebugState.Paused;
        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => resumed && session.State is DebugState.Ended or DebugState.Paused, "the program to run to its end");
        Assert.True(session.State == DebugState.Ended, $"Removed, the data breakpoint still stopped the program: {window.Status}");
        Assert.Contains("count 3", window.BottomPanel.Debug.Console.Document.Snapshot.ToString(), StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>Four data breakpoints watched, the first turned off, a fifth set in its place and the first turned on again (#4183): that one
    /// is refused, though it is the first of the list, and the other four stay watched.</summary>
    private void A_fifth_data_breakpoint_turned_on_again_is_refused_alone_and_the_four_watched_stay_so()
    {
        Assert.SkipUnless(Watches, OnlyOnWindowsX64);
        MainWindow window = Open();
        Passenger.App.ToolWindows.DebugModel view = PausedAtReady(window);
        BreakpointStore breakpoints = window.Debugger.Breakpoints;
        foreach (string field in (string[])["count", "first", "second", "third"])
        {
            Watch(field);
        }
        DataBreakpoint off = breakpoints.Data[0];
        breakpoints.ToggleEnabled(off);
        Ui.Settle();
        Watch("fourth");
        breakpoints.ToggleEnabled(off);
        Ui.WaitFor(() => off.Status == BreakpointStatus.Invalid, () => $"the fifth to be refused (they are {Watched()})");
        Ui.Settle();
        Assert.True(breakpoints.Data.Skip(1).All(d => d.Status == BreakpointStatus.Bound), $"The four watched didn't stay so as a fifth was turned on: {Watched()}");
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        window.Close();

        void Watch(string field)
        {
            window.DebugWindow.VariablesList.SelectedItem = Member(view, "counter", field);
            Ui.ChooseFromMenu(window.DebugWindow.VariablesList, DebuggingWords.SetDataBreakpoint.Shown);
            DataBreakpoint set = breakpoints.Data[^1];
            Ui.WaitFor(() => set.Status == BreakpointStatus.Bound, () => $"{field} to be watched (they are {Watched()})");
        }

        string Watched() => string.Join("; ", breakpoints.Data.Select(d => $"{d.Location}: {d.Status} {d.Message}"));
    }

    private void A_condition_typed_for_a_data_breakpoint_in_the_breakpoints_window_decides_which_write_stops()
    {
        Assert.SkipUnless(Watches, OnlyOnWindowsX64);
        MainWindow window = Open();
        Passenger.App.ToolWindows.DebugModel view = PausedAtReady(window);
        window.DebugWindow.VariablesList.SelectedItem = Member(view, "counter", "count");
        Ui.ChooseFromMenu(window.DebugWindow.VariablesList, DebuggingWords.SetDataBreakpoint.Shown);
        DataBreakpoint watched = Assert.Single(window.Debugger.Breakpoints.Data);

        Ui.Run(window, AppActions.ViewBreakpoints);
        BreakpointsWindow breakpoints = Assert.IsType<BreakpointsWindow>(window.Popup);
        Ui.Click(Row(breakpoints, watched.Location));
        Ui.Click(breakpoints.GetVisualDescendants().OfType<TextBox>().First(t => t.PlaceholderText?.StartsWith("A C# condition", StringComparison.Ordinal) == true));
        window.KeyTextInput("value == 3");
        Ui.Click(breakpoints.GetVisualDescendants().OfType<Button>().First(b => (b.Content as string) == "Done" && b.IsEffectivelyVisible));
        Assert.Equal("value == 3", watched.Condition);

        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => window.Debugger.Session?.StopReason == "data breakpoint" || window.Debugger.Session?.State == DebugState.Ended, "the stop the condition allows");
        Ui.WaitFor(() => Value(window, "value") == "3", "the stop at Set(3), the write of 2 passed by the condition");
        Says(window, "Previous Value: 2, New Value: 3");
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        window.Close();
    }

    /// <summary>A data breakpoint whose condition cannot be told stops at the write that changes its data, and the
    /// breakpoint says why, as a line breakpoint does.</summary>
    private void A_data_breakpoints_condition_that_cannot_be_told_stops_at_the_write_and_says_why_on_the_breakpoint()
    {
        Assert.SkipUnless(Watches, OnlyOnWindowsX64);
        MainWindow window = Open();
        Passenger.App.ToolWindows.DebugModel view = PausedAtReady(window);
        window.DebugWindow.VariablesList.SelectedItem = Member(view, "counter", "count");
        Ui.ChooseFromMenu(window.DebugWindow.VariablesList, DebuggingWords.SetDataBreakpoint.Shown);
        DataBreakpoint watched = Assert.Single(window.Debugger.Breakpoints.Data);

        Ui.Run(window, AppActions.ViewBreakpoints);
        BreakpointsWindow breakpoints = Assert.IsType<BreakpointsWindow>(window.Popup);
        Ui.Click(Row(breakpoints, watched.Location));
        Ui.Click(breakpoints.GetVisualDescendants().OfType<TextBox>().First(t => t.PlaceholderText?.StartsWith("A C# condition", StringComparison.Ordinal) == true));
        window.KeyTextInput("noSuchName == 3");
        Ui.Click(breakpoints.GetVisualDescendants().OfType<Button>().First(b => (b.Content as string) == "Done" && b.IsEffectivelyVisible));
        Assert.Equal("noSuchName == 3", watched.Condition);

        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => window.Debugger.Session?.StopReason == "data breakpoint" || window.Debugger.Session?.State == DebugState.Ended, "the stop at the write");
        Ui.WaitFor(() => Value(window, "value") == "2", "the stop at Set(2), the first write that changes count");
        Ui.WaitFor(() => watched.Message is not null, () => $"the data breakpoint to say why it stopped, its condition not told (it is {watched.Status})");
        Assert.StartsWith("The condition 'noSuchName == 3' could not be evaluated", watched.Message!.English, StringComparison.Ordinal);
        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        window.Close();
    }

    /// <summary>The program debugged from its start to the line where it waits to be watched, its Debug window then.</summary>
    private Passenger.App.ToolWindows.DebugModel PausedAtReady(MainWindow window)
    {
        window.EditorArea.CodeEditor.GoTo(new TextPosition(Ready, 0));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        Ui.Run(window, AppActions.Debug);
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && Value(window, "counter") is not null, "the stop before the program is watched");
        return window.BottomPanel.Debug;
    }

    /// <summary>A member of a top-level row of Variables, the row opened to show it.</summary>
    private static VariableNode Member(Passenger.App.ToolWindows.DebugModel view, string row, string name)
    {
        VariableNode owner = view.Tree.Rows.First(r => r.Depth == 0 && r.Name == row);
        if (!owner.IsExpanded)
        {
            _ = view.Tree.Expand(owner);
        }
        Ui.WaitFor(() => owner.Children?.Any(c => c.Name == name) == true, $"{row}'s {name} in Variables");
        return owner.Children!.First(c => c.Name == name);
    }

    /// <summary>The data breakpoint item of a row's menu as it opens on the row, once the debugger has answered, and why
    /// it is greyed when it is.</summary>
    private static (MenuItem Item, string? WhyNot) Offered(MainWindow window, Passenger.App.ToolWindows.DebugModel view, VariableNode node)
    {
        window.DebugWindow.VariablesList.SelectedItem = node;
        ContextMenu menu = window.DebugWindow.VariablesList.ContextMenu ?? throw new InvalidOperationException("The row has no menu");
        window.DebugWindow.VariablesList.RaiseEvent(new ContextRequestedEventArgs());
        Ui.Settle();
        MenuItem item = menu.Items.OfType<MenuItem>().Single(i => i.Header as string == DebuggingWords.SetDataBreakpoint.Shown || i.Header as string == DebuggingWords.RemoveDataBreakpoint.Shown);
        menu.Close();
        Ui.Settle();
        return (item, ToolTip.GetTip(item) as string);
    }

    /// <summary>The status bar comes to say a stop, told once it is read whole: its values show before that.</summary>
    private static void Says(MainWindow window, string stop) =>
        Ui.WaitFor(() => window.Status?.Contains(stop, StringComparison.Ordinal) == true, () => $"the status bar to say \"{stop}\", which says: {window.Status}");

    private static string? Value(MainWindow window, string name) =>
        window.BottomPanel.Debug.Tree.Rows.FirstOrDefault(r => r.Depth == 0 && r.Name == name)?.Value;

    private static ListBoxItem Row(BreakpointsWindow breakpoints, string location) =>
        breakpoints.GetVisualDescendants().OfType<ListBoxItem>().First(i => (i.Tag as Breakpoint)?.Location == location);

    /// <summary>A window on the program with its file open, with no C# language server, which debugging asks nothing of.</summary>
    private MainWindow Open()
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile(program);
        Ui.Settle();
        return window;
    }
}
