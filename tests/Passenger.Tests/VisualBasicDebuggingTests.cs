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
        string folder = PathNames.Canonical(TestFolders.Create("vb-debug-"));
        TestFolders.Write(folder, "Till.slnx", "<Solution>\n  <Project Path=\"Till.vbproj\" />\n</Solution>\n");
        TestFolders.Write(folder, "Till.vbproj", $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <OutputType>Exe</OutputType>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(folder, "Program.vb", Program);
        Restore.Run(folder);
        MainWindow window = Ui.OpenFolder(folder, autosaves: false);
        try
        {
            string file = Path.Combine(folder, "Program.vb");
            Assert.Null(window.OpenFile(file));
            Ui.Settle();
            int stop = DebuggerTests.LineIn(file, "Return amounts.Count");
            window.Debugger.Breakpoints.Toggle(file, stop);
            Assert.True(window.Actions.WhyNot(AppActions.FormDesignOnly, window.Actions.Context()) == Refusals.NoVisualBasicDesign, "A Visual Basic file's form is refused for want of a form, where its language is why");
            DebuggerTests.StartDebugging(window);
            DebugModel debug = window.BottomPanel.Debug;
            DebuggerTests.WaitDebugging(window, () => window.Debugger.Session?.State == DebugState.Paused && debug.Tree.Rows.Any(r => r.Name == "note"), "the stop in AddLine");
            Assert.Equal(["Till.AddLine", "Program.Main"], debug.Frames.Take(2).Select(f => FrameRow.NameOf(f).Shown));
            Assert.EndsWith("Till.AddLine(amount As Integer, note As String)", FrameRow.WholeNameOf(debug.Frames[0]).Shown, StringComparison.Ordinal);
            string Row(string name) => debug.Tree.Rows.First(r => r.Name == name) is var row ? $"{row.NameShown}: {row.TypeLabel}{row.Shown}" : string.Empty;
            Assert.Equal(["Me: {Till}", "amount: {Integer} 3", "note: {String} Nothing", "known: {Boolean} False"], new[] { "this", "amount", "note", "known" }.Select(Row));

            DebugView view = window.DebugWindow;
            Ui.Click(view.TimelineViews[TimelineShows.Calls]);
            window.EditorArea.CodeEditor.GoTo(new TextPosition(stop, 8));
            DebuggerTests.WaitDebugging(window, () => view.CallsList.Items.OfType<CallRow>().Count(r => r.Call is not null) == 1, "the one call of AddLine recorded by its first stop");
        }
        finally
        {
            window.Close();
        }
    }
}
