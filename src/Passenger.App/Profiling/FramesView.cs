using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Profiler;

namespace Passenger.App.Profiling;

/// <summary>A row of the Frames page's layout table: a control type, or one of its controls under it once the type is opened.</summary>
public sealed class LayoutRow(LayoutCost cost, int depth) : Observable, ITreeRow
{
    private bool isExpanded;
    private List<LayoutRow>? controls;

    public LayoutCost Cost { get; } = cost;

    public int Depth { get; } = depth;

    public bool Expands => Cost.Controls.Count > 0;

    /// <summary>A type's rows of its controls, made the first time it opens.</summary>
    public IReadOnlyList<LayoutRow> Controls => controls ??= [.. Cost.Controls.Select(c => new LayoutRow(c, Depth + 1))];

    public bool IsExpanded
    {
        get => isExpanded;
        set => Set(ref isExpanded, value);
    }
}

/// <summary>The profiler window's Frames page, for an Avalonia app profiled with Passenger's inspector in it: its frames as
/// bars (<see cref="FrameChart"/>), what they or the frame chosen cost, and their layout by control type, the heaviest by
/// its own time first, each type opening to its controls. A control's row opens its XAML, and chooses it in the Live Visual
/// Tree when that follows the app the frames came from.</summary>
public sealed class FramesView : DockPanel
{
    private const double NumberWidth = 92;

    private readonly FrameChart chart;
    private readonly TextBlock summary;
    private readonly TreeRows<LayoutRow> rows = [];
    private readonly TreeList table;
    private readonly EmptyState placeholder;
    private readonly BandOverTable shown;
    private IReadOnlyList<UiFrame> frames = [];
    private double origin;

    public FramesView()
    {
        chart = new FrameChart();
        chart.Chosen += (_, _) => Fill();
        ScrollViewer strip = FramesTable.Strip(chart);
        StackPanel legend = FramesTable.Legend([("Measure", TokenKeys.Graph_0), ("Arrange", TokenKeys.Graph_1), ("Render", TokenKeys.Graph_2), ("Other UI work", TokenKeys.TextMuted),
            ("Compositor", TokenKeys.Graph_3)]);
        summary = FramesTable.Muted(string.Empty);
        summary.Margin = new Thickness(Gaps.Wide, Gaps.Small, Gaps.Wide, Gaps.Small);
        summary.TextWrapping = TextWrapping.Wrap;
        ColumnTitles titles = ColumnTitles.OfNumbers((ProfilingWords.ControlColumn, 0), (ProfilingWords.OwnTimeColumn, NumberWidth), (ProfilingWords.MeasuresColumn, NumberWidth),
            (ProfilingWords.MeasureTimeColumn, NumberWidth), (ProfilingWords.ArrangesColumn, NumberWidth), (ProfilingWords.ArrangeTimeColumn, NumberWidth + 16));
        table = FramesTable.Table(rows, () => RowOf(titles));
        TreeKeys.Attach<LayoutRow>(table, Toggle, OpenControl);
        shown = new BandOverTable(new StackPanel { Children = { legend, strip, summary } }, titles, table);
        placeholder = FramesTable.Placeholder(NoFrames);
        Children.Add(new Panel { Children = { shown, placeholder } });
        Show([], 0);
    }

    /// <summary>What the page says of a run with no frames.</summary>
    private const string NoFrames = "No Avalonia frames in this run. Passenger records an Avalonia app's frames, layout and rendering when it profiles one it launched (Profile) or one Run or Debug started (Attach Profiler).";

    /// <summary>Why a run in a container has no frames: Passenger puts its inspector, which records them, in no container.</summary>
    public static string InContainer(string where) =>
        $"No Avalonia frames in this run: it ran in container {where}, where Passenger puts no inspector to record an Avalonia app's frames, layout and rendering. "
        + "Profile the app on this machine (Profile, or Attach Profiler to what Run or Debug started there) for them.";

    /// <summary>A control's row opened (double-click, Enter): its XAML, or its place in the Live Visual Tree.</summary>
    public event EventHandler<UiControl>? ControlOpened;

    /// <summary>The line (from one) a control's row names: where its element is in the editor's lines (the app's count is
    /// its XAML compiler's).</summary>
    public Func<UiControl, int>? LineOf { get; set; }

    /// <summary>The frames shown, in order: the run's, or the stretch's chosen on the timeline.</summary>
    public IReadOnlyList<UiFrame> Frames => frames;

    /// <summary>The frame chosen on the chart, or null for all.</summary>
    public UiFrame? Chosen => chart.Selection is int at ? frames[at] : null;

    public FrameChart Chart => chart;

    /// <summary>The layout table's rows as listed now: types, and the controls of those opened.</summary>
    public IReadOnlyList<LayoutRow> Rows => rows;

    public ListBox Table => table;

    /// <summary>The line over the table: the frames', or the chosen frame's, times.</summary>
    public string Summary => summary.Text ?? string.Empty;

    /// <summary>What the page says in place of frames, while it shows none.</summary>
    public string? Placeholder => placeholder.IsVisible ? placeholder.Text : null;

    /// <summary>Shows some frames, all of them chosen; <paramref name="start"/> is where the run began, which their times are
    /// said from. With none, the page says why: <paramref name="why"/>, else how a run gets them.</summary>
    public void Show(IReadOnlyList<UiFrame> shownFrames, double start, string? why = null)
    {
        frames = shownFrames;
        origin = start;
        chart.Frames = [.. shownFrames.Select(Parts)];
        shown.IsVisible = shownFrames.Count > 0;
        placeholder.IsVisible = shownFrames.Count == 0;
        placeholder.Text = why ?? NoFrames;
        Fill();
    }

    /// <summary>A frame's bar: measuring, arranging and recording what to render on the UI thread, the rest of its UI work,
    /// then the compositor drawing it.</summary>
    private static IReadOnlyList<FramePart> Parts(UiFrame frame) =>
    [
        new(frame.MeasureMs, TokenKeys.Graph_0),
        new(frame.ArrangeMs, TokenKeys.Graph_1),
        new(frame.RecordMs, TokenKeys.Graph_2),
        FramePart.Rest(Math.Max(0, frame.DurationMs - frame.LayoutMs - frame.RecordMs)),
        new(frame.CompositeMs, TokenKeys.Graph_3),
    ];

    /// <summary>Opens or closes a type's row, as a click on its chevron does.</summary>
    public void Toggle(LayoutRow row)
    {
        if (row.IsExpanded)
        {
            row.IsExpanded = false;
            rows.Close(row);
        }
        else if (row.Expands)
        {
            row.IsExpanded = true;
            rows.Open(row, row.Controls);
        }
    }

    /// <summary>The table and the summary, for the frame chosen or for all; the heaviest type opened.</summary>
    private void Fill()
    {
        IReadOnlyList<UiFrame> over = Chosen is { } frame ? [frame] : frames;
        ShownWords.Set(summary, TextBlock.TextProperty, Words.Verbatim(Chosen is { } one ? Said(one) : Said(frames)));
        rows.Clear();
        foreach (LayoutCost type in UiFrames.ByType(over))
        {
            rows.Add(new LayoutRow(type, 0));
        }
        if (rows.Count > 0)
        {
            Toggle(rows[0]);
            table.SelectedItem = rows.Count > 1 ? rows[1] : rows[0];
        }
    }

    private string Said(IReadOnlyList<UiFrame> all)
    {
        if (all.Count == 0)
        {
            return string.Empty;
        }
        UiFrame longest = all.MaxBy(f => f.DurationMs)!;
        return $"{Numbers.Said(all.Count)} {Plural.Noun(all.Count, "frame")}: {Numbers.Fixed(UiFrames.MedianMs(all), 1)} ms on the UI thread at the median, {Numbers.Fixed(longest.DurationMs, 1)} ms at the longest (frame {longest.Number}); "
            + $"measuring {Numbers.Fixed(all.Sum(f => f.MeasureMs), 1)} ms, arranging {Numbers.Fixed(all.Sum(f => f.ArrangeMs), 1)} ms, rendering {Numbers.Fixed(all.Sum(f => f.RecordMs), 1)} ms, the compositor {Numbers.Fixed(all.Sum(f => f.CompositeMs), 1)} ms in all. "
            + "Choose a frame for its own.";
    }

    private string Said(UiFrame frame) =>
        $"Frame {frame.Number} at {Numbers.Fixed(frame.StartMs - origin, 0)} ms: {Numbers.Fixed(frame.DurationMs, 1)} ms on the UI thread, {Numbers.Said(frame.MeasurePasses)} {Plural.Noun(frame.MeasurePasses, "measure pass", "measure passes")} and "
        + $"{Numbers.Said(frame.ArrangePasses)} {Plural.Noun(frame.ArrangePasses, "arrange pass", "arrange passes")} ({Numbers.Said(frame.Measures)} {Plural.Noun(frame.Measures, "measure")}, {Numbers.Said(frame.Arranges)} {Plural.Noun(frame.Arranges, "arrange")}); "
        + $"measuring {Numbers.Fixed(frame.MeasureMs, 1)} ms, arranging {Numbers.Fixed(frame.ArrangeMs, 1)} ms, rendering {Numbers.Fixed(frame.RecordMs, 1)} ms, then the compositor {Numbers.Fixed(frame.CompositeMs, 1)} ms.";


    /// <summary>A control's row opened: its XAML, or its place in the Live Visual Tree; false for a type's row.</summary>
    private bool OpenControl(LayoutRow row)
    {
        if (row.Cost.Control is not { } control)
        {
            return false;
        }
        ControlOpened?.Invoke(this, control);
        return true;
    }

    /// <summary>A row for whichever control or type the list hands its container: its chevron and name, and its layout's
    /// time and counts in their columns.</summary>
    private Control RowOf(ColumnTitles titles)
    {
        (StackPanel named, RowExpander chevron, TextBlock name) = FramesTable.Named<LayoutRow>(Toggle);
        TextBlock[] numbers = [ColumnTitles.Number(), ColumnTitles.Number(), ColumnTitles.Number(), ColumnTitles.Number(), ColumnTitles.Number()];
        Grid row = titles.Row([named, .. numbers]);
        return row.Showing<LayoutRow>(shown =>
        {
            chevron.Expands = shown.Cost.Controls.Count > 0;
            chevron.IsOpen = shown.IsExpanded;
            name.Text = shown.Cost.Name;
            name.Classes.Set(StyleClasses.Strong, shown.Depth == 0);
            ToolTip.SetTip(name, shown.Cost.Control is { } control
                ? $"{control.FullType}{(control.File is { } file ? $"\n{Path.GetFileName(file)}:{LineOf?.Invoke(control) ?? control.Line}" : string.Empty)}"
                : Plural.Of(shown.Cost.Controls.Count, "control"));
            named.Margin = new Thickness(shown.Depth * Gaps.Indent, 0, 0, 0);
            LayoutWork work = shown.Cost.Work;
            FramesTable.Put(numbers[0], $"{Numbers.Fixed(work.SelfMs, 1)} ms");
            FramesTable.Put(numbers[1], Numbers.Said(work.Measures));
            FramesTable.Put(numbers[2], $"{Numbers.Fixed(work.MeasureMs, 1)} ms");
            FramesTable.Put(numbers[3], Numbers.Said(work.Arranges));
            FramesTable.Put(numbers[4], $"{Numbers.Fixed(work.ArrangeMs, 1)} ms");
        });
    }
}
