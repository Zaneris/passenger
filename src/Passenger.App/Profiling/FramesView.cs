using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.Tables;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Profiler;

namespace Passenger.App.Profiling;

/// <summary>The profiler window's Frames page, for an Avalonia app profiled with Passenger's inspector in it: its frames as
/// bars (<see cref="FrameChart"/>), what they or the frame chosen cost, and their layout by control type, the heaviest by
/// its own time first, each type opening to its controls. A control's row opens its XAML, and chooses it in the Live Visual
/// Tree when that follows the app the frames came from.</summary>
public sealed class FramesView : DockPanel
{
    private const double NumberWidth = 92;

    private readonly FrameChart chart;
    private readonly TextBlock summary;
    private readonly MeasuredTree<LayoutCost> tree;
    private readonly EmptyState placeholder;
    private readonly BandOverTable shown;
    private IReadOnlyList<UiFrame> frames = [];
    private double origin;

    public FramesView()
    {
        chart = new FrameChart();
        chart.Chosen += (_, _) => Fill();
        ScrollViewer strip = FramesTable.Strip(chart);
        StackPanel legend = FramesTable.Legend([(ProfilingWords.MeasureLegend, TokenKeys.Graph_0), (ProfilingWords.ArrangeLegend, TokenKeys.Graph_1),
            (ProfilingWords.RenderLegend, TokenKeys.Graph_2), (ProfilingWords.OtherUiWorkLegend, TokenKeys.TextMuted), (ProfilingWords.CompositorLegend, TokenKeys.Graph_3)]);
        summary = MutedText.CaptionWrapped(Words.Verbatim(string.Empty));
        summary.Margin = new Thickness(Gaps.Wide, Gaps.Small, Gaps.Wide, Gaps.Small);
        tree = new MeasuredTree<LayoutCost>(Columns, cost => cost.Controls, new TreeLook<LayoutCost>
        {
            TopStrong = true,
            Tip = cost => cost.Control is { } control
                ? Words.Verbatim($"{control.FullType}{(control.File is { } file ? string.Create(CultureInfo.InvariantCulture, $"\n{Path.GetFileName(file)}:{LineOf?.Invoke(control) ?? control.Line}") : string.Empty)}")
                : ProfilingWords.ControlsOfType(cost.Controls.Count),
            Open = row => OpenControl(row.Node),
            Order = TreeLook<LayoutCost>.AsGiven,
            Named = ProfilingWords.FramesTab,
        });
        shown = new BandOverTable(new StackPanel { Children = { legend, strip, summary } }, tree.Titles, tree.List);
        placeholder = FramesTable.Placeholder(ProfilingWords.NoAvaloniaFrames);
        Children.Add(new Panel { Children = { shown, placeholder } });
        Show([], 0);
    }

    /// <summary>Why a run in a container has no frames: Passenger puts its inspector, which records them, in no container.</summary>
    public static Words InContainer(string where) => ProfilingWords.AvaloniaFramesInContainer(where);

    /// <summary>Why a run holds no frames, where what kept them out is known: it ran in a container, or an Avalonia app's
    /// build turned off the event sources they are told by, or the startup hooks the inspector telling them goes in by; null
    /// otherwise.</summary>
    public static Words? WhyNone(Snapshot snapshot) => snapshot.Place is { } elsewhere ? InContainer(elsewhere.Where)
        : !UiFrames.RanAvalonia(snapshot.HotSpots) ? null
        : AsyncView.EventSourcesOff(snapshot) ? ProfilingWords.EventSourcesOff(what: "frames", how: snapshot.Attached ? "attached" : "other")
        : snapshot.Configured is var (program, on) && on.Switch(RuntimeSwitches.StartupHooks) == false ? Run.LaunchWords.BuiltWithoutHooks(without: "other", program: program)
        : null;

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
    public IReadOnlyList<MeasuredRow<LayoutCost>> Rows => tree.Rows;

    public ListBox Table => tree.List;

    /// <summary>Every row opened, at every depth.</summary>
    public void ExpandAll() => tree.ExpandAll();

    /// <summary>Every row closed.</summary>
    public void CollapseAll() => tree.CollapseAll();

    /// <summary>The line over the table: the frames', or the chosen frame's, times.</summary>
    public string Summary => summary.Text ?? string.Empty;

    /// <summary>What the page says in place of frames, while it shows none.</summary>
    public string? Placeholder => placeholder.IsVisible ? placeholder.Text : null;

    /// <summary>Shows some frames, all of them chosen; <paramref name="start"/> is where the run began, which their times are
    /// said from. With none, the page says why: <paramref name="why"/>, else how a run gets them.</summary>
    public void Show(IReadOnlyList<UiFrame> shownFrames, double start, Words? why = null)
    {
        frames = shownFrames;
        origin = start;
        chart.Frames = [.. shownFrames.Select(Parts)];
        shown.IsVisible = shownFrames.Count > 0;
        placeholder.IsVisible = shownFrames.Count == 0;
        placeholder.Say(why ?? ProfilingWords.NoAvaloniaFrames);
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
    public void Toggle(MeasuredRow<LayoutCost> row) => tree.Toggle(row);

    /// <summary>The table and the summary, for the frame chosen or for all; the heaviest type opened.</summary>
    private void Fill()
    {
        IReadOnlyList<UiFrame> over = Chosen is { } frame ? [frame] : frames;
        ShownWords.Set(summary, TextBlock.TextProperty, Chosen is { } one ? Said(one) : Said(frames));
        IReadOnlyList<LayoutCost> types = UiFrames.ByType(over);
        tree.Show(types);
        if (types.Count > 0)
        {
            tree.Reveal(types[0].Controls.Count > 0 ? [types[0], types[0].Controls[0]] : [types[0]]);
        }
    }

    private static Words Said(IReadOnlyList<UiFrame> all)
    {
        if (all.Count == 0)
        {
            return Words.Verbatim(string.Empty);
        }
        UiFrame longest = all.MaxBy(f => f.DurationMs)!;
        return ProfilingWords.AvaloniaFramesSummary(all.Count, Numbers.Column(UiFrames.MedianMs(all), 1), Numbers.Column(longest.DurationMs, 1), FrameNumber(longest.Number),
            Numbers.Column(all.Sum(f => f.MeasureMs), 1), Numbers.Column(all.Sum(f => f.ArrangeMs), 1), Numbers.Column(all.Sum(f => f.RecordMs), 1), Numbers.Column(all.Sum(f => f.CompositeMs), 1));
    }

    private Words Said(UiFrame frame) =>
        ProfilingWords.AvaloniaFrameSummary(FrameNumber(frame.Number), Numbers.Column(frame.StartMs - origin, 0), Numbers.Column(frame.DurationMs, 1), frame.MeasurePasses, frame.ArrangePasses,
            frame.Measures, frame.Arranges, Numbers.Column(frame.MeasureMs, 1), Numbers.Column(frame.ArrangeMs, 1), Numbers.Column(frame.RecordMs, 1), Numbers.Column(frame.CompositeMs, 1));

    /// <summary>A frame's number as the page names it, written plain.</summary>
    internal static string FrameNumber(long number) => number.ToString(System.Globalization.CultureInfo.InvariantCulture);


    /// <summary>A control's row opened: its XAML, or its place in the Live Visual Tree; false for a type's row.</summary>
    private bool OpenControl(LayoutCost cost)
    {
        if (cost.Control is not { } control)
        {
            return false;
        }
        ControlOpened?.Invoke(this, control);
        return true;
    }

    /// <summary>A type's or control's cells: its name, and its layout's own time, measures and arranges and their times.</summary>
    private static readonly TableColumn<LayoutCost>[] Columns =
    [
        new(ProfilingWords.ControlColumn, cost => cost.Name),
        FramesTable.Ms<LayoutCost>(ProfilingWords.OwnTimeColumn, cost => cost.Work.SelfMs, NumberWidth),
        FramesTable.Count<LayoutCost>(ProfilingWords.MeasuresColumn, cost => cost.Work.Measures, NumberWidth),
        FramesTable.Ms<LayoutCost>(ProfilingWords.MeasureTimeColumn, cost => cost.Work.MeasureMs, NumberWidth),
        FramesTable.Count<LayoutCost>(ProfilingWords.ArrangesColumn, cost => cost.Work.Arranges, NumberWidth),
        FramesTable.Ms<LayoutCost>(ProfilingWords.ArrangeTimeColumn, cost => cost.Work.ArrangeMs, NumberWidth + 16),
    ];
}
