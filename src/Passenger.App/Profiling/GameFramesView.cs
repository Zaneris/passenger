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

/// <summary>What a row of a Godot game's frames table stands for: a kind of work (GDScript, the C# the engine called,
/// scripts' calls into Godot's API, a server, the renderer), or one function or stage of it, with its own time, its time
/// with what it called, its calls and its time in Godot's API (milliseconds; null where it has none), and the script
/// function or C# method it opens.</summary>
public sealed class GameWork(Words name, Words? place, double? own, double? all, int? calls, double? engine, IReadOnlyList<GameWork> children)
{
    /// <summary>A kind of work's name, or a function's or stage's own, said as written.</summary>
    public Words Name { get; } = name;

    /// <summary>Where it is ("wander.gd:10"), or what more it says ("GPU 1.2 ms").</summary>
    public Words? Place { get; } = place;

    /// <summary>Whether the table opens it as it fills: GDScript's kind and the C# the engine called.</summary>
    public bool OpensAtFirst { get; init; }

    public double? Own { get; } = own;

    public double? All { get; } = all;

    public int? Calls { get; } = calls;

    public double? Engine { get; } = engine;

    public IReadOnlyList<GameWork> Children { get; } = children;

    public ScriptFunction? Function { get; init; }

    public HotSpot? Method { get; init; }
}

/// <summary>The profiler window's Frames page for a Godot game: its frames as Godot's own profiler measured them, as bars
/// (<see cref="FrameChart"/>: physics, GDScript, the C# the engine called as sampled in the frame, and the rest Godot's own),
/// what they or the frame chosen cost, and a table of where their time went in both languages: GDScript's functions, the C#
/// methods the engine called sampled in the same frames, scripts' calls into Godot's API, the servers' functions and, where
/// the game draws, the renderer's stages. The two languages are joined by frame, as the page says: Godot measures GDScript
/// by function and frame, never by caller, and the samples see GDScript only as Godot's own code.</summary>
public sealed class GameFramesView : DockPanel
{
    private const double NumberWidth = 92;

    /// <summary>What the page says of how the languages meet, under the summary.</summary>
    public static Words Joining => ProfilingWords.GameFramesJoining;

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

    public GameFramesView()
    {
        chart = new FrameChart();
        chart.Chosen += (_, _) => Fill();
        ScrollViewer strip = FramesTable.Strip(chart);
        StackPanel legend = FramesTable.Legend([(ProfilingWords.PhysicsLegend, TokenKeys.Graph_1), (Words.Verbatim(Script), TokenKeys.Graph_0), (ProfilingWords.SampledCSharpLegend, TokenKeys.Graph_2),
            (Words.Verbatim(Engine), TokenKeys.TextMuted)]);
        summary = MutedText.CaptionWrapped(Words.Verbatim(string.Empty));
        summary.Margin = new Thickness(Gaps.Wide, Gaps.Small, Gaps.Wide, Gaps.Hair);
        TextBlock joining = MutedText.CaptionWrapped(Joining);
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
        tree = new MeasuredTree<GameWork>(Columns, work => work.Children, new TreeLook<GameWork>
        {
            TopStrong = true,
            Detail = work => work.Place,
            Open = row => OpenRow(row.Node),
            Order = TreeLook<GameWork>.AsGiven,
            Named = ProfilingWords.FramesTab,
        });
        shown = new BandOverTable(new StackPanel { Children = { new DockPanel { Children = { legend, frameLink } }, strip, summary, joining } }, tree.Titles, tree.List);
        placeholder = FramesTable.Placeholder(ProfilingWords.NoGodotFrames);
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
        chart.Frames = [.. shownFrames.Select((f, i) => Parts(f, joined.FrameMs[i]))];
        shown.IsVisible = shownFrames.Count > 0;
        placeholder.IsVisible = shownFrames.Count == 0;
        placeholder.Say(game.Why ?? ProfilingWords.NoGodotFrames);
        Fill();
    }

    /// <summary>A frame's bar, as tall as Godot's time for it: its physics steps, then the GDScript functions' own time, the C#
    /// the engine called as sampled in it, and the rest Godot's own.</summary>
    private static IReadOnlyList<FramePart> Parts(GameFrame frame, double sharp)
    {
        double physics = Math.Max(0, frame.FrameMs - frame.ProcessMs);
        double script = Math.Clamp(frame.ScriptMs, 0, Math.Max(0, frame.FrameMs - physics));
        double csharp = Math.Clamp(sharp, 0, Math.Max(0, frame.FrameMs - physics - script));
        return
        [
            new(physics, TokenKeys.Graph_1),
            new(script, TokenKeys.Graph_0),
            new(csharp, TokenKeys.Graph_2),
            FramePart.Rest(Math.Max(0, frame.FrameMs - physics - script - csharp)),
        ];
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
        ShownWords.Set(summary, TextBlock.TextProperty, Said(game, over, within));
        ShownWords.Set(frameLink, ContentControl.ContentProperty, Opened is not { } opened ? null
            : Chosen is not null ? ProfilingWords.OpenFrameCalls(FramesView.FrameNumber(opened.Number))
            : ProfilingWords.OpenSlowestFrameCalls(FramesView.FrameNumber(opened.Number), Numbers.Column(opened.FrameMs, 1)));
        frameLink.IsVisible = Opened is not null;
        tree.Show(Kinds(game, over, within));
        foreach (MeasuredRow<GameWork> kind in tree.Rows.Where(r => r.Expands && r.Node.OpensAtFirst).ToList())
        {
            tree.Toggle(kind);
        }
        tree.Choose(tree.Rows.FirstOrDefault());
    }

    /// <summary>The language's name, the kind of work its functions' rows are under.</summary>
    private const string Script = "GDScript";

    /// <summary>The engine's name, the legend's for the frames' time beyond what the rest name.</summary>
    private const string Engine = "Godot";

    /// <summary>The table's kinds of work over some frames, each with its rows.</summary>
    private static IReadOnlyList<GameWork> Kinds(GameProfile game, IReadOnlyList<GameFrame> over, GameJoin within)
    {
        List<GameWork> kinds = [];
        IReadOnlyList<ScriptSpot> spots = game.Spots(over);
        List<GameWork> scripts = [.. spots.Where(s => !s.Function.IsEngineCall).Select(s => new GameWork(Words.Verbatim(s.Function.Name), Words.Verbatim(PlaceOf(s.Function)),
            s.SelfMs, s.TotalMs, s.Calls, s.EngineMs, []) { Function = s.Function })];
        kinds.Add(new GameWork(Words.Verbatim(Script), null, scripts.Sum(s => s.Own), null, null, scripts.Sum(s => s.Engine), scripts) { OpensAtFirst = true });
        List<GameWork> sharp = [.. within.CSharp.Take(200).Select(m => new GameWork(m.Written ?? Words.Verbatim(m.Name), m.Name.StartsWith('[') ? ProfilingWords.GodotNativeCode : null,
            m.Self * within.SampleMs, m.Total * within.SampleMs, null, null, []) { Method = m })];
        kinds.Add(new GameWork(ProfilingWords.EngineCalledCSharp, null, within.FrameMs.Sum(), null, null, null, sharp) { OpensAtFirst = true });
        List<GameWork> engine = [.. spots.Where(s => s.Function.IsEngineCall).Select(s => new GameWork(Words.Verbatim(s.Function.Name), ProfilingWords.CalledFrom(Path.GetFileName(s.Function.File)),
            s.SelfMs, s.TotalMs, s.Calls, null, []))];
        if (engine.Count > 0)
        {
            kinds.Add(new GameWork(ProfilingWords.ScriptsCallsIntoGodot, null, engine.Sum(e => e.Own), null, engine.Sum(e => e.Calls), null, engine));
        }
        foreach (IGrouping<string, ServerWork> server in GameProfile.Servers(over).GroupBy(s => s.Server))
        {
            List<GameWork> functions = [.. server.Select(f => new GameWork(Words.Verbatim(f.Function), null, f.Ms, null, null, null, []))];
            kinds.Add(new GameWork(Words.Verbatim(server.Key), ProfilingWords.ServerKind, functions.Sum(f => f.Own), null, null, null, functions));
        }
        IReadOnlyList<RenderArea> rendered = GameProfile.Rendered(over);
        if (rendered.Count > 0)
        {
            List<GameWork> stages = [.. rendered.Select(a => new GameWork(Words.Verbatim(a.Name), ProfilingWords.StageOnGpu(Numbers.Column(a.GpuMs, 1)), a.CpuMs, null, null, null, []))];
            kinds.Add(new GameWork(ProfilingWords.RenderingOnCpu, game.Gpu, stages.Sum(s => s.Own), null, null, null, stages));
        }
        return kinds;
    }

    /// <summary>A script function's place, as the table names it: its file's name and line.</summary>
    private static string PlaceOf(ScriptFunction function) => string.Create(CultureInfo.InvariantCulture, $"{Path.GetFileName(function.File)}:{function.Line}");

    private Words Said(GameProfile game, IReadOnlyList<GameFrame> over, GameJoin within)
    {
        if (over.Count == 0)
        {
            return Words.Verbatim(string.Empty);
        }
        // The select case of the summaries' sentence on what Godot drew.
        string drawn = !game.Draws ? "headless" : over.Any(f => f.Rendered.Count > 0) ? "drawn" : "unstaged";
        double physics = over.Sum(f => Math.Max(0, f.FrameMs - f.ProcessMs));
        double script = over.Sum(f => f.ScriptMs);
        double sharp = within.FrameMs.Sum();
        double all = over.Sum(f => f.FrameMs);
        Words godot = Numbers.Column(Math.Max(0, all - physics - script - sharp), 1);
        if (Chosen is { } one)
        {
            return ProfilingWords.GameFrameSummary(FramesView.FrameNumber(one.Number), Numbers.Column(one.StartMs - origin, 0), Numbers.Column(one.FrameMs, 1), Numbers.Column(physics, 1),
                Numbers.Column(script, 1), Numbers.Column(sharp, 1), godot, drawn);
        }
        double[] times = [.. over.Select(f => f.FrameMs).Order()];
        GameFrame longest = over.MaxBy(f => f.FrameMs)!;
        return ProfilingWords.GameFramesSummary(game.Engine, over.Count, Numbers.Column(UiFrames.Percentile(times, 0.5), 1), Numbers.Column(longest.FrameMs, 1),
            FramesView.FrameNumber(longest.Number), Numbers.Column(physics, 1), Numbers.Column(script, 1), Numbers.Column(sharp, 1), godot, drawn);
    }

    /// <summary>A function's row opened: its script at its line, or its C# source; false for any other row.</summary>
    private bool OpenRow(GameWork row)
    {
        if (row.Function is { } function && profile is { } game)
        {
            FunctionOpened?.Invoke(this, (function, game.Folder));
            return true;
        }
        if (row.Method is { } method && !method.Name.StartsWith('['))
        {
            MethodOpened?.Invoke(this, method);
            return true;
        }
        return false;
    }

    /// <summary>A kind's or function's cells: its name, its own time, its time with what it called, its calls and its time in
    /// Godot's API.</summary>
    private static readonly TableColumn<GameWork>[] Columns =
    [
        new(ProfilingWords.FunctionColumn, work => work.Name.Shown),
        FramesTable.Ms<GameWork>(ProfilingWords.OwnTimeColumn, work => work.Own, NumberWidth),
        FramesTable.Ms<GameWork>(ProfilingWords.TimeInAllColumn, work => work.All, NumberWidth),
        FramesTable.Count<GameWork>(ProfilingWords.CallsColumn, work => work.Calls, NumberWidth),
        FramesTable.Ms<GameWork>(ProfilingWords.InGodotApiColumn, work => work.Engine, NumberWidth + 16),
    ];
}
