using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Debugging;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>A Visual Basic program debugged through the window: the Debug window speaks its language, and lists the recorded
/// calls of the function the caret is in. Debugged, so run in a process of its own.</summary>
[Collection(ProcessAlone.Name)]
public sealed class VisualBasicDebuggingTests
{
    private const string Program = """
        Public Class Till
            Private ReadOnly amounts As New List(Of Integer)

            Public Function AddLine(amount As Integer, note As String) As Integer
                Dim known As Boolean = amounts.Contains(amount)
                Dim take As Action = Sub()
                                         amounts.Add(amount)
                                     End Sub
                take()
                Return amounts.Count
            End Function

            Public Function Holds(amount As Integer) As Boolean
                Dim known As Boolean = amounts.Contains(amount)
                Return Not known ' in Holds
            End Function
        End Class

        Module Program
            Sub Main(args As String())
                Dim till As New Till()
                till.AddLine(3, Nothing)
                till.AddLine(4, Nothing)
            End Sub
        End Module

        """;

    [AvaloniaFact]
    public void A_stop_in_Visual_Basic_names_frames_and_values_as_its_code_does_and_lists_the_calls_of_the_function_the_caret_is_in()
    {
        string folder = Project(Program);
        MainWindow window = Ui.OpenFolder(folder, autosaves: false);
        try
        {
            string file = Path.Combine(folder, "Program.vb");
            Assert.Null(window.OpenFile(file));
            Ui.Settle();
            int stop = DebuggerRig.LineIn(file, "Return amounts.Count");
            window.Debugger.Breakpoints.Toggle(file, stop);
            Assert.True(window.Actions.WhyNot(AppActions.FormDesignOnly, window.Actions.Context()) == Refusals.NoForm, "A Visual Basic file of no form is offered a form's design");
            DebuggerRig.StartDebugging(window);
            DebugModel debug = window.BottomPanel.Debug;
            DebuggerRig.WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Tree.Rows.Any(r => r.Name == "note"), "the stop in AddLine");
            Assert.Equal(["Till.AddLine", "Program.Main"], debug.Frames.Take(2).Select(f => FrameRow.NameOf(f).Shown));
            Assert.EndsWith("Till.AddLine(amount As Integer, note As String)", FrameRow.WholeNameOf(debug.Frames[0]).Shown, StringComparison.Ordinal);
            string Row(string name) => debug.Tree.Rows.First(r => r.Name == name) is var row ? $"{row.NameShown}: {row.TypeLabel}{row.Shown}" : string.Empty;
            Assert.Equal(["Me: {Till}", "amount: {Integer} 3", "note: {String} Nothing", "known: {Boolean} False"], new[] { "this", "amount", "note", "known" }.Select(Row));
            // What isn't C# says that it is read as that, which nothing in the code shown tells.
            Assert.EndsWith(DebuggerWords.ReadAsCSharp(Words.Verbatim("|")).English.Split('|')[1], Asked(window, "amount AndAlso known"), StringComparison.Ordinal);
            PinnedValues pins = window.Debugger.Breakpoints.Pins;
            pins.Pin(file, DebuggerRig.LineIn(file, "Dim take As Action"), "known");
            pins.Pin(file, DebuggerRig.LineIn(file, "Return Not known"), "known");
            List<string> Pinned() => [.. window.EditorArea.Active!.PinnedValues.OrderBy(p => p.Line).Select(p => p.Text.English)];
            Ui.WaitFor(() => Pinned() is [var line, var holds] && line == InlineValues.Said("known", "False") && holds == InlineValues.Said("known", DebuggingWords.PinOutOfReach).English,
                () => $"AddLine's known read in its frame and Holds', which no frame runs, in none, as Variables writes it, where the pins show {string.Join(" | ", Pinned())}");
            pins.Clear();
            Assert.Equal("False", DebuggerHoverTests.Hover(window, "known As Boolean").Tree.Rows[0].Shown);
            window.MouseMove(new Avalonia.Point(0, 0), Avalonia.Input.RawInputModifiers.None);
            Ui.WaitFor(() => window.Assist.HoverText is null, "the card on AddLine's known to go");
            // Holds' own of the name, whose code no frame runs.
            DebuggerHoverTests.NotEvaluated(window, "known ' in Holds", "Holds");

            DebugView view = window.DebugWindow;
            Ui.Click(view.TimelineViews[TimelineShows.Calls]);
            window.EditorArea.CodeEditor.GoTo(new TextPosition(stop, 8));
            DebuggerRig.WaitDebugging(window, () => view.CallsList.Items.OfType<CallRow>().Count(r => r.Call is not null) == 1, "the one call of AddLine recorded by its first stop");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A line of each place Visual Basic's compiler keeps the code's variables somewhere of its own: a method whose
    /// lambda captures its parameter and changes it, with a With block and a Static local; a lambda within one that captures
    /// its locals; an iterator; and an async method.</summary>
    private const string Kept = """
        Imports System.Text
        Imports Invariant = System.Globalization.CultureInfo

        Public Class Till
            Private ReadOnly amounts As New List(Of Integer)
            Public Property Total As Integer = 10

            Public Function AddLine(amount As Integer) As Integer
                Static calls As Integer = 0
                calls += 1
                Dim raise As Action = Sub()
                                          amount += 1
                                          amounts.Add(amount) ' kept in the lambda
                                      End Sub
                raise()
                With amounts
                    .Add(Total) ' stop in With
                End With
                Return amounts.Count
            End Function

            Public Function Nest(outer As Integer) As Integer
                Dim twice As Func(Of Integer, Integer) = Function(x)
                                                             Dim local As Integer = x * 2
                                                             Dim deep As Func(Of Integer) = Function()
                                                                                                Return local + outer + Total ' stop in the inner lambda
                                                                                            End Function
                                                             Return deep()
                                                         End Function
                Return twice(3)
            End Function

            Public Iterator Function Lines(count As Integer) As IEnumerable(Of String)
                Dim prefix As String = "line "
                For i As Integer = 1 To count
                    Dim text As String = prefix & i
                    Yield text ' stop in the iterator
                Next
            End Function

            Public Async Function LoadAsync(name As String) As Threading.Tasks.Task(Of Integer)
                Dim before As Integer = name.Length
                Await Threading.Tasks.Task.Delay(1)
                Dim add As Func(Of Integer) = Function() before + name.Length
                Return add() + before ' stop in the async method
            End Function

            Public Function Hide(first As Integer) As Integer
                Dim put As Action(Of Integer) = Sub(Total)
                                                    amounts.Add(Total + first) ' stop where a parameter hides a member
                                                End Sub
                put(2)
                Return amounts.Count
            End Function
        End Class

        Module Sums
            Public Function Twice(value As Integer) As Integer
                Return value * 2
            End Function
        End Module

        Module Program
            Sub Main(args As String())
                Dim till As New Till()
                till.AddLine(3)
                till.Nest(4)
                For Each line In till.Lines(1)
                    Console.WriteLine(line)
                Next
                till.LoadAsync("abc").Wait()
                till.Hide(4)
            End Sub
        End Module

        """;

    [AvaloniaFact]
    public void The_variables_of_Visual_Basic_code_are_those_it_writes_wherever_its_compiler_keeps_them_each_evaluated_and_set_by_its_name()
    {
        string folder = Project(Kept);
        MainWindow window = Ui.OpenFolder(folder, autosaves: false);
        try
        {
            string file = Path.Combine(folder, "Program.vb");
            string[] stops = ["' stop in With", "' stop in the inner lambda", "' stop in the iterator", "' stop in the async method", "' stop where a parameter hides a member"];
            foreach (string stop in stops)
            {
                window.Debugger.Breakpoints.Toggle(file, DebuggerRig.LineIn(file, stop));
            }
            Assert.Null(window.OpenFile(file));
            window.EditorArea.CodeEditor.GoTo(new TextPosition(DebuggerRig.LineIn(file, "' kept in the lambda"), 42));
            Assert.True(window.Perform(AppActions.ToggleSnapshotPoint), Ui.Said(window));
            DebuggerRig.StartDebugging(window);
            Flow.Step("a method's captured parameter stands once, as its lambda left it, beside its Static local, with neither closure nor With's own local", () =>
            {
                Stopped(window, file, stops[0], "raise");
                Assert.Equal(["AddLine: 0", "amount: 4", "calls: 1", "raise", "this"], Rows(window));
                Assert.Equal("14", Asked(window, "amount + this.Total"));
                Assert.Equal("7", Asked(window, "amount = 7"));
                Assert.Equal("8", Asked(window, "calls + amount"));
                Assert.Equal("Till.Till.AddLine", window.BottomPanel.Debug.Frames[0].Name is { } named ? RecordedName(named) : null);
            });
            Flow.Step("an expression names what the project and the file import, and a module's members, as the code does", () =>
            {
                Assert.Equal("20", Asked(window, "Math.Max(amount, 20)"));
                Assert.Equal("false", Asked(window, "Console.IsOutputRedirected && false"));
                Assert.Equal("\"utf-8\"", Asked(window, "Encoding.UTF8.WebName"));
                Assert.Equal("\"\"", Asked(window, "Invariant.InvariantCulture.Name"));
                Assert.Equal("14", Asked(window, "Twice(amount)"));
            });
            Flow.Step("a lambda within a lambda has its captures and its method's, and Me", () =>
            {
                Next(window, file, stops[1], "outer");
                Assert.Equal(["local: 6", "outer: 4", "this"], Rows(window));
                Assert.Equal("20", Asked(window, "local + outer + Total"));
                Assert.Equal("1", Asked(window, "amounts.Count - 1"));
                Assert.Equal("5", Asked(window, "outer = 5"));
                Assert.Equal("Till.Till.Nest.lambda", RecordedName(window.BottomPanel.Debug.Frames[0].Name));
            });
            Flow.Step("an iterator has its parameter and its locals", () =>
            {
                Next(window, file, stops[2], "text");
                Assert.Equal(["count: 1", "i: 1", "prefix: \"line \"", "text: \"line 1\"", "this"], Rows(window));
                Assert.Equal("\"line 1\"", Asked(window, "prefix + count"));
                Assert.Equal("1", Asked(window, "vbTab.Length"));
                Assert.Equal("Till.Till.Lines", RecordedName(window.BottomPanel.Debug.Frames[0].Name));
            });
            Flow.Step("an async method past an await has its own, captured ones among them", () =>
            {
                Next(window, file, stops[3], "before");
                Assert.Equal(["add", "before: 3", "name: \"abc\"", "this"], Rows(window));
                Assert.Equal("6", Asked(window, "before + name.Length"));
                Assert.Equal("Till.Till.LoadAsync", RecordedName(window.BottomPanel.Debug.Frames[0].Name));
            });
            Flow.Step("a lambda's own parameter is read and set by its name where a member has it too, which Me still reaches", () =>
            {
                Next(window, file, stops[4], "first");
                Assert.Equal("6", Asked(window, "Total + first"));
                Assert.Equal("9", Asked(window, "Total = 9"));
                Assert.Equal("19", Asked(window, "Total + this.Total"));
                Assert.Equal("true", Asked(window, "amounts.Count > 0"));
            });
            Flow.Step("no recorded call is named by the compiler", () =>
            {
                DebugView view = window.DebugWindow;
                Ui.Click(view.TimelineViews[TimelineShows.Calls]);
                window.EditorArea.CodeEditor.GoTo(new TextPosition(DebuggerRig.LineIn(file, stops[1]), 0));
                DebuggerRig.WaitDebugging(window, () => view.CallsList.Items.OfType<CallRow>().Any(r => r.Call is not null), "the calls recorded in Nest");
                Assert.All(view.CallsList.Items.OfType<CallRow>().Where(r => r.Call is not null), r => Assert.DoesNotContain('$', r.Call!.Moment.Place.Name));
            });
            Flow.Step("no recorded moment has a frame or a value named by the compiler, a parameter by its own name", () =>
            {
                DebugView view = window.DebugWindow;
                Ui.Click(view.TimelineViews[TimelineShows.Moments]);
                DebuggerRig.WaitDebugging(window, () => view.MomentsList.Items.OfType<TimelineRow>().Any(r => r.Moment is not null), "the moments recorded");
                HashSet<string> named = [];
                foreach (TimelineRow row in view.MomentsList.Items.OfType<TimelineRow>().Where(r => r.Moment is not null).ToArray())
                {
                    view.MomentsList.ScrollIntoView(row);
                    Ui.Settle();
                    Ui.Click(Ui.Row(view.MomentsList, row));
                    Ui.WaitFor(() => window.Debugger.MomentShown?.Index == row.Moment!.Index, () => $"the moment {row.Moment!.Said.Format} to show, where the window says {Ui.Said(window)}");
                    named.UnionWith(window.BottomPanel.Debug.Tree.Rows.Select(r => r.Name));
                    named.UnionWith(window.BottomPanel.Debug.Frames.Select(f => f.Name));
                }
                Assert.True(named.Contains("outer") && !named.Any(name => name.Contains('$')), $"The recorded moments name {string.Join(", ", named)}");
            });
            Flow.Step("a snapshot taken in a lambda has the captured parameter by its own name, as it was then", () =>
            {
                TakenSnapshot snapshot = Assert.Single(window.BottomPanel.Debug.Snapshots);
                Assert.True(window.Perform(AppActions.ShowDebugSnapshots), Ui.Said(window));
                Ui.Settle();
                Ui.Click(Ui.Row(window.DebugWindow.SnapshotsList, snapshot));
                Ui.Press(window, "Enter");
                Ui.WaitFor(() => window.BottomPanel.Debug.ShownSnapshot == snapshot, "the snapshot to show");
                Assert.Equal(["amount: 4", "this"], Rows(window));
            });
        }
        finally
        {
            window.Close();
        }
    }

    private static void Next(MainWindow window, string file, string at, string variable)
    {
        Ui.Run(window, AppActions.Resume);
        Stopped(window, file, at, variable);
    }

    private static void Stopped(MainWindow window, string file, string at, string variable) => DebuggerRig.WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused
        && window.BottomPanel.Debug.Frames is [{ } top, ..] && top.Line == DebuggerRig.LineIn(file, at) + 1 && window.BottomPanel.Debug.Tree.Rows.Any(r => r.Name == variable), $"the stop at \"{at}\"");

    /// <summary>The frame's variables by name, each of a number or a string with its value.</summary>
    private static string[] Rows(MainWindow window) => [.. window.BottomPanel.Debug.Tree.Rows.Where(r => r.Depth == 0)
        .Select(r => r.Value.StartsWith('{') ? r.Name : $"{r.Name}: {r.Value}").Order(StringComparer.Ordinal)];

    private static string Asked(MainWindow window, string expression) => Ui.Await(window.Debugger.Session!.EvaluateAsync(expression, (LiveFrame)window.BottomPanel.Debug.SelectedFrame!, EvaluateContexts.Watch), expression).Result;

    /// <summary>A frame's method by its type and name, its module and parameters left out.</summary>
    private static string RecordedName(string frame) => frame[(frame.IndexOf('!', StringComparison.Ordinal) + 1)..frame.IndexOf('(', StringComparison.Ordinal)];

    private static string Project(string program)
    {
        string folder = PathNames.Canonical(TestFolders.Create("vb-debug-"));
        TestFolders.Write(folder, "Till.slnx", "<Solution>\n  <Project Path=\"Till.vbproj\" />\n</Solution>\n");
        TestFolders.Write(folder, "Till.vbproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(folder, "Program.vb", program);
        Restore.Run(folder);
        return folder;
    }
}
