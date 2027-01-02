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

/// <summary>The profiler window's Frames page for a game: its frames as its engine's own profiler measured them, as bars
/// (<see cref="FrameChart"/>), what they or the frame chosen cost, and a table of where their time went, the C# the engine
/// called sampled in the same frames among it. What an engine measures, and so what the bars, the table and the words over
/// it say, is its look's (<see cref="GameFramesLook"/>).</summary>
public sealed class GameFramesView : DockPanel
{
    private readonly GameFramesLook look;
    private readonly FrameChart chart;
    private readonly TextBlock summary;
    private readonly MeasuredTree<GameWork> tree;
    private readonly EmptyState placeholder;
    private readonly BandOverTable shown;
    private IReadOnlyList<GameFrame> frames = [];
    private GameProfile? profile;
    private Func<IReadOnlyList<GameFrame>, GameJoin>? join;
    private GameJoin? joined;
    private double origin;

    public GameFramesView(GameFramesLook look)
    {
        this.look = look;
        chart = new FrameChart();
        chart.Chosen += (_, _) => Fill();
        ScrollViewer strip = FramesTable.Strip(chart);
        StackPanel legend = FramesTable.Legend(look.Legend);
        summary = MutedText.CaptionWrapped(Words.Verbatim(string.Empty));
        summary.Margin = new Thickness(Gaps.Wide, Gaps.Small, Gaps.Wide, Gaps.Hair);
        TextBlock joining = MutedText.CaptionWrapped(look.Joining);
        joining.Margin = new Thickness(Gaps.Wide, 0, Gaps.Wide, Gaps.Small);
        // On the legend's line, so the table under the band keeps its room in a short panel.
        frameLink = new Button { Classes = { StyleClasses.Link }, Margin = new Thickness(Gaps.Wide, Gaps.Hair, Gaps.Wide, 0), HorizontalAlignment = HorizontalAlignment.Right };
        ShownWords.Set(frameLink, ToolTip.TipProperty, ProfilingWords.FrameLinkTip);
        frameLink.Click += (_, _) =>
        {
            if (Opened is { } frame)
            {
                FrameOpened?.Invoke(this, frame);
            }
        };
        tree = new MeasuredTree<GameWork>(look.Columns, work => work.Children, new TreeLook<GameWork>
        {
            TopStrong = true,
            Detail = work => work.Place,
            Open = row => OpenRow(row.Node),
            Order = TreeLook<GameWork>.AsGiven,
            Tip = work => work.Method?.Called?.Whole,
            Named = ProfilingWords.FramesTab,
        });
        shown = new BandOverTable(new StackPanel { Children = { new DockPanel { Children = { legend, frameLink } }, strip, summary, joining } }, tree.Titles, tree.List);
        placeholder = FramesTable.Placeholder(look.None);
        Children.Add(new Panel { Children = { shown, placeholder } });
    }

    /// <summary>A GDScript function's row opened: its script, at its line.</summary>
    public event EventHandler<(ScriptFunction Function, string Folder)>? FunctionOpened;

    /// <summary>A frame asked opened on what it spent (<see cref="FrameLink"/>): the frame chosen, else the slowest shown.</summary>
    public event EventHandler<GameFrame>? FrameOpened;

    private readonly Button frameLink;

    /// <summary>The link that opens the chosen frame's calls, or the slowest frame's while none is chosen.</summary>
    public Button FrameLink => frameLink;

    /// <summary>The frame the link opens: the one chosen on the chart, else the slowest of those shown; none without frames.</summary>
    public GameFrame? Opened => Chosen ?? (frames.Count > 0 ? frames.MaxBy(f => f.FrameMs) : null);

    /// <summary>A C# method's row opened: its source.</summary>
    public event EventHandler<HotSpot>? MethodOpened;

    /// <summary>The row of a C# method Unity timed opened: its source.</summary>
    public event EventHandler<EngineMarker>? MarkerOpened;

    /// <summary>The frames shown, in order: the run's, or the stretch's chosen on the timeline.</summary>
    public IReadOnlyList<GameFrame> Frames => frames;

    /// <summary>The frame chosen on the chart, or null for all.</summary>
    public GameFrame? Chosen => chart.Selection is int at ? frames[at] : null;

    public FrameChart Chart => chart;

    /// <summary>The table's rows as listed now: the kinds of work, and the functions of those opened.</summary>
    public IReadOnlyList<MeasuredRow<GameWork>> Rows => tree.Rows;

    public ListBox Table => tree.List;

    /// <summary>Every row opened, at every depth.</summary>
    public void ExpandAll() => tree.ExpandAll();

    /// <summary>Every row closed.</summary>
    public void CollapseAll() => tree.CollapseAll();

    /// <summary>The line over the table: the frames', or the chosen frame's, times.</summary>
    public string Summary => summary.Text ?? string.Empty;

    /// <summary>What the page says in place of frames, while it shows none.</summary>
    public string? Placeholder => placeholder.IsVisible ? placeholder.Text : null;

    /// <summary>Shows a game's frames, all of them chosen, with the C# the engine called in them as <paramref name="joining"/>
    /// joins it; <paramref name="start"/> is where the run began, which their times are said from.</summary>
    public void Show(GameProfile game, IReadOnlyList<GameFrame> shownFrames, Func<IReadOnlyList<GameFrame>, GameJoin> joining, double start)
    {
        profile = game;
        frames = shownFrames;
        join = joining;
        origin = start;
        joined = joining(shownFrames);
        chart.Frames = [.. shownFrames.Select((f, i) => look.Parts(game, f, joined.FrameMs[i]))];
        shown.IsVisible = shownFrames.Count > 0;
        placeholder.IsVisible = shownFrames.Count == 0;
        placeholder.Say(game.Why ?? look.None);
        Fill();
    }

    /// <summary>Opens or closes a kind's row, as a click on its chevron does.</summary>
    public void Toggle(MeasuredRow<GameWork> row) => tree.Toggle(row);

    /// <summary>The table and the summary, for the frame chosen or for all; the kinds holding the most time opened.</summary>
    private void Fill()
    {
        if (profile is not { } game || join is null || joined is null)
        {
            tree.Show([]);
            ShownWords.Set(summary, TextBlock.TextProperty, Words.Verbatim(string.Empty));
            return;
        }
        IReadOnlyList<GameFrame> over = Chosen is { } frame ? [frame] : frames;
        GameJoin within = Chosen is not null ? join(over) : joined;
        ShownWords.Set(summary, TextBlock.TextProperty, look.Said(game, over, within, Chosen is not null, origin));
        ShownWords.Set(frameLink, ContentControl.ContentProperty, Opened is not { } opened ? null
            : Chosen is not null ? ProfilingWords.OpenFrameCalls(FramesView.FrameNumber(opened.Number))
            : ProfilingWords.OpenSlowestFrameCalls(FramesView.FrameNumber(opened.Number), Numbers.Column(opened.FrameMs, 1)));
        frameLink.IsVisible = look.OpensCalls && Opened is not null;
        tree.Show(look.Kinds(game, over, within));
        foreach (MeasuredRow<GameWork> kind in tree.Rows.Where(r => r.Expands && r.Node.OpensAtFirst).ToList())
        {
            tree.Toggle(kind);
        }
        tree.Choose(tree.Rows.FirstOrDefault());
    }

    /// <summary>A function's row opened: its script at its line, or its C# source; false for any other row.</summary>
    private bool OpenRow(GameWork row)
    {
        if (row.Function is { } function && profile is { } game)
        {
            FunctionOpened?.Invoke(this, (function, game.Folder));
            return true;
        }
        if (row.Timed is { } timed)
        {
            MarkerOpened?.Invoke(this, timed);
            return true;
        }
        if (row.Method is { } method && !method.Name.StartsWith('['))
        {
            MethodOpened?.Invoke(this, method);
            return true;
        }
        return false;
    }
}
