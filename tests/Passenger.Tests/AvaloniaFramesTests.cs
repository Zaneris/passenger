using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.LiveTree;
using Passenger.App.Profiling;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Inspector;
using Passenger.Profiler;
using Debuggees = Passenger.Tests.Debugging.Helpers.Debuggees;

namespace Passenger.Tests;

/// <summary>An Avalonia app's frames, layout and rendering in the profiler, and Avalonia's renderer debug overlays from the
/// Run and Debug windows: tests/Debuggees/FramesApp, written into a folder of its own with a project file on the tests' own
/// Avalonia, headless, whose SlowPanel spins 30 ms in each measure ("--frames N" measures it again N times and ends the app;
/// "slow N" typed into its console does the same and leaves it running, "stall MS" spins one measure that long, "listened"
/// says whether its layout is listened to). Profiled and debugged through the window, so run alone.</summary>
[Collection(Alone.Name)]
public sealed class AvaloniaFramesTests : IClassFixture<AvaloniaFramesTests.FramesProject>
{
    private readonly FramesProject project;

    public AvaloniaFramesTests(FramesProject project)
    {
        this.project = project;
        project.Reset();
    }

    private string Folder => PathNames.Canonical(project.Folder);

    private string Xaml => Path.Combine(Folder, "MainWindow.axaml");

    /// <summary>An Avalonia app's frames: a slow measure in a profiled app is its heaviest control in each frame and in
    /// all, and the profiler attached to a debugged app records its frames, its overlays toggled from the debug
    /// window.</summary>
    [AvaloniaFact]
    public void A_profiled_or_debugged_avalonia_apps_frames_are_recorded_naming_their_heaviest_control()
    {
        MainWindow window = project.Open(null, width: 1400, height: 900, languageServer: false);
        try
        {
            Flow.Step("a slow measure in a profiled Avalonia app is its heaviest control in each frame and in all", () =>
                A_slow_measure_in_a_profiled_avalonia_app_is_its_heaviest_control_in_each_frame_and_in_all(window));
            window.EditorArea.CloseAll();
            Ui.Settle();
            Flow.Step("the profiler attached to a debugged Avalonia app records its frames, and its overlays toggle from the debug window", () =>
                The_profiler_attached_to_a_debugged_avalonia_app_records_its_frames_and_its_overlays_toggle_from_the_debug_window(window));
        }
        finally
        {
            if (window.Debugger.IsDebugging)
            {
                Ui.Run(window, AppActions.Stop);
                Ui.WaitFor(() => !window.Debugger.IsDebugging, "the debugging to end");
            }
            window.Close();
        }
    }

    private void A_slow_measure_in_a_profiled_avalonia_app_is_its_heaviest_control_in_each_frame_and_in_all(MainWindow window)
    {
        // 80 slow frames (2.4 s), so the panel leads the table even when the first layout shapes text slowly.
        Ui.Launched(window, window.ProfileAsync("--frames 80"), "the app to build and start under the profiler", TimeSpan.FromMinutes(4));
        Ui.WaitFor(() => window.ProfilerView.Snapshot is not null, $"the app's end to show its snapshot ({window.ProfilerView.Status})", TimeSpan.FromMinutes(2));
        ProfilerView view = window.ProfilerView;
        view.ShowPage(ProfilerPage.Frames);
        Ui.Settle();
        FramesView frames = view.FramesPage;
        // In the window's bottom pane, however short, the band over the table leaves the table its rows.
        Assert.True(frames.Table.Bounds.Height >= BandOverTable.RowsKept * ListRow.Height,
            $"The Frames page's table is {frames.Table.Bounds.Height} high under its band in a page {frames.Bounds.Height} high, so fewer than {BandOverTable.RowsKept} of its rows are in view to read and choose");

        IReadOnlyList<UiFrame> slow = [.. frames.Frames.Where(f => f.Controls.Any(c => c.Control.Type == "SlowPanel"))];
        Assert.True(slow.Count >= 31, $"{slow.Count} of the app's {frames.Frames.Count} frames measured the slow panel, not the window's first and its 30 after");
        // The window's first layout shapes text for the first time, as slow as the panel or more: the frames after are the panel's.
        foreach (UiFrame frame in slow.Skip(1))
        {
            ControlWork heaviest = frame.Controls[0];
            Assert.True(heaviest.Control.Label == "SlowPanel#Slow", $"Frame {frame.Number}'s heaviest control was {heaviest.Control.Label} ({heaviest.Work.SelfMs:0.0} ms), not the slow panel");
            Assert.InRange(heaviest.Work.MeasureSelfMs, 29.5, 2000);
            Assert.True(frame.MeasureMs >= heaviest.Work.MeasureMs - 0.1, $"Frame {frame.Number} measured for {frame.MeasureMs:0.0} ms, less than its slow panel's {heaviest.Work.MeasureMs:0.0}");
            Assert.True(frame.MeasurePasses >= 1 && frame.ArrangePasses >= 1, $"Frame {frame.Number} had {frame.MeasurePasses} measure and {frame.ArrangePasses} arrange passes");
            Assert.True(frame.DurationMs >= frame.LayoutMs - 0.1, $"Frame {frame.Number} took {frame.DurationMs:0.0} ms for {frame.LayoutMs:0.0} ms of layout");
        }
        Assert.Contains(frames.Frames, f => f.RecordMs > 0);
        Assert.Contains(frames.Frames, f => f.CompositeMs > 0);

        MeasuredRow<LayoutCost> type = frames.Rows[0];
        Assert.True(type.Node.Name == "SlowPanel", $"The heaviest control type was {type.Node.Name} ({type.Node.Work.SelfMs:0.0} ms), not SlowPanel: {string.Join(", ", frames.Rows.Take(5).Select(r => $"{r.Node.Name} {r.Node.Work.SelfMs:0.0} ms"))}");
        Assert.True(type.IsExpanded);
        MeasuredRow<LayoutCost> panel = frames.Rows[1];
        Assert.Equal("SlowPanel#Slow", panel.Node.Name);
        Assert.True(panel.Node.Work.Measures >= 31, $"The slow panel was measured {panel.Node.Work.Measures} times");
        Assert.True(panel.Node.Work.MeasureSelfMs >= 30 * 29.5, $"The slow panel's own measuring came to {panel.Node.Work.MeasureSelfMs:0} ms");
        Assert.Contains("frames:", frames.Summary, StringComparison.Ordinal);
        TreeKeysCheck.Press(window, frames.Rows, frames.Rows[0], "the Frames page's layout");

        int chosen = frames.Frames.ToList().IndexOf(slow[5]);
        frames.Chart.Select(chosen);
        Ui.Settle();
        Assert.StartsWith($"Frame {slow[5].Number} at ", frames.Summary, StringComparison.Ordinal);
        Assert.Equal(["SlowPanel", "SlowPanel#Slow"], frames.Rows.Take(2).Select(r => r.Node.Name));
        Assert.Equal(1, frames.Rows[1].Node.Work.Measures);

        Assert.Equal((Xaml, Line("x:Name=\"Slow\"")), (frames.Rows[1].Node.Control?.File is { } file ? PathNames.Canonical(file) : null, frames.Rows[1].Node.Control?.Line));
        Open(window, frames, frames.Rows[1]);
        Assert.True(window.EditorArea.Active?.Path == Xaml, $"The panel's row opened {window.EditorArea.Active?.Path}, not its XAML ({window.Status})");
        Assert.Equal(Line("x:Name=\"Slow\"") - 1, window.EditorArea.CodeEditor.CaretPosition.Line);

        string trace = view.Snapshot!.TracePath;
        Snapshot reopened = Ui.Await(window.OpenSnapshotAsync(trace), "the snapshot to open again")!;
        Assert.Equal(frames.Frames.Count, reopened.UiFrames.Count);
        Assert.Equal("SlowPanel", UiFrames.ByType(reopened.UiFrames)[0].Name);
    }

    private void The_profiler_attached_to_a_debugged_avalonia_app_records_its_frames_and_its_overlays_toggle_from_the_debug_window(MainWindow window)
    {
        Ui.Launched(window, window.DebugAsync(), "the app to build and start under the debugger", TimeSpan.FromMinutes(4));
        Ui.WaitFor(() => window.LiveApp?.State == LiveAppState.Connected, $"the app's inspector to say hello ({window.LiveApp?.State} {window.LiveApp?.Problem})", TimeSpan.FromMinutes(2));

        Ui.Launched(window, window.AttachProfilerAsync(), "the profiler to attach to the debugged app");
        Assert.True(window.Profiling is { Attached: true }, "The profiler did not attach to the debugged app");
        OutputView console = window.BottomPanel.Debug.Console;
        Ui.TypeToDebugged(window, "slow 5");
        Ui.WaitFor(() =>
        {
            console.Flush();
            return console.Document.Snapshot.ToString().Contains("measured 5 times", StringComparison.Ordinal);
        }, "the app to measure its slow panel five times");
        Ui.TypeToDebugged(window, "listened");
        Ui.WaitFor(() => Said(console, "layout listened") is not null, "the app to say whether its layout is listened to");
        Assert.Equal("layout listened: activities True, meters True", Said(console, "layout listened"));
        SnapshotRead read = Ui.Await(window.SnapshotAsync(), "the attached run's snapshot", TimeSpan.FromMinutes(2));
        Assert.True(read.Snapshot is not null, read.Message.English);
        Assert.True(window.Debugger.IsDebugging, "The debugged app ended with the profiler's snapshot");
        FramesView frames = window.ProfilerView.FramesPage;
        Assert.True(frames.Frames.Count(f => f.Controls.Any(c => c.Control.Label == "SlowPanel#Slow")) >= 5,
            $"{frames.Frames.Count} frames recorded, {frames.Frames.Count(f => f.Controls.Any(c => c.Control.Label == "SlowPanel#Slow"))} of them measuring the slow panel");
        Assert.Equal(["SlowPanel", "SlowPanel#Slow"], frames.Rows.Take(2).Select(r => r.Node.Name));

        window.ProfilerView.ShowPage(ProfilerPage.Frames);
        Ui.Settle();
        Open(window, frames, frames.Rows[1]);
        Ui.WaitFor(() => window.LiveDetails.Details?.Name == "Slow", "the Live Visual Tree to choose the slow panel");
        Assert.Equal(Xaml, window.EditorArea.Active?.Path);

        Ui.Launched(window, window.AttachProfilerAsync(), "the profiler to attach to the debugged app again");
        Ui.TypeToDebugged(window, "stall 6000");
        Ui.WaitFor(() => Said(console, "measuring, stalled") is not null, "the app to begin a long layout");
        SnapshotRead stalled = Ui.Await(window.SnapshotAsync(), "the snapshot taken mid-layout", TimeSpan.FromMinutes(2));
        Assert.True(stalled.Snapshot is not null, stalled.Message.English);
        Ui.TypeToDebugged(window, "slow 1");
        Ui.WaitFor(() => Said(console, "measured 1 times") is not null, "the app's UI thread to lay out again once the profiler had gone");

        Ui.TypeToDebugged(window, "listened");
        Ui.WaitFor(() => Said(console, "layout listened", 1) is not null, "the app to say again whether its layout is listened to");
        Assert.True(Said(console, "layout listened", 1) == "layout listened: activities False, meters False",
            $"The app's frames were still recorded once the profiler's session had ended: {Said(console, "layout listened", 1)}");

        DebugModel debug = window.BottomPanel.Debug;
        Assert.True(debug.Overlays.IsVisible, "The Debug window has no overlay toggle while an inspected app is debugged");
        Toggle(window, ToolWindowIds.Debug, debug.Overlays, "LayoutTimeGraph");
        Assert.Equal(["LayoutTimeGraph"], Shown(window.LiveApp!));
        Assert.Equal(["LayoutTimeGraph"], window.Session.Overlays);

        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the debugging to end");
        Ui.WaitFor(() => !debug.Overlays.IsVisible, "the overlay toggle to go with the app");
    }

    /// <summary>A double-click on a row of the Frames page's table, where it is drawn.</summary>
    private static void Open(MainWindow window, FramesView frames, MeasuredRow<LayoutCost> row)
    {
        frames.Table.ScrollIntoView(row);
        Ui.Settle();
        Avalonia.Controls.ListBoxItem item = Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(frames.Table).OfType<Avalonia.Controls.ListBoxItem>()
            .First(i => i.DataContext == row);
        Ui.DoubleClick(item);
    }

    /// <summary>The overlays the app's main window shows, read back from its renderer by the inspector.</summary>
    private static IReadOnlyList<string>? Shown(LiveApp app) =>
        Ui.Await(app.WindowsAsync(), "the app's windows").Single(w => w.Owner is null && w.Type == "MainWindow").Overlays;

    /// <summary>A click on a tool window's overlay toggle and on an overlay in its menu, then the app's answer.</summary>
    private static void Toggle(MainWindow window, string toolWindow, OverlaysButton button, string overlay)
    {
        window.ShowToolWindow(toolWindow);
        Ui.Settle();
        Ui.Click(button);
        Assert.True(button.Menu is not null, "The overlay toggle opened no menu");
        string before = window.Status ?? string.Empty;
        button.Choose(overlay);
        Ui.WaitFor(() => window.Status != before && window.Status?.Contains("shows", StringComparison.Ordinal) == true, $"the app to say it shows what was chosen ({window.Status})");
    }

    /// <summary>The line of a console beginning so, the first or a later one, or null while it has not come.</summary>
    private static string? Said(OutputView console, string start, int skipped = 0)
    {
        console.Flush();
        return console.Document.Snapshot.ToString().Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.StartsWith(start, StringComparison.Ordinal)).Skip(skipped).FirstOrDefault();
    }

    /// <summary>The line (from one) of MainWindow.axaml holding some text, so a test names what it means rather than a number.</summary>
    private int Line(string text) => Array.FindIndex(File.ReadAllLines(Xaml), l => l.Contains(text, StringComparison.Ordinal)) + 1;

    /// <summary>tests/Debuggees/FramesApp in a folder of its own, restored once for the class's tests.</summary>
    public sealed class FramesProject : SharedProject
    {
        public FramesProject()
            : base("frames-")
        {
            AvaloniaApp.Debuggee(Folder, "FramesApp");
            // The first build makes bin, which a reset would take for a file the test added: made now, the folder stays as reset.
            Directory.CreateDirectory(PathOf("bin"));
        }

        public override ValueTask InitializeAsync() => new(PrepareAsync(byRealPath: true));
    }
}
