using Passenger.App.Tables;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Profiler;

namespace Passenger.App.Profiling;

/// <summary>A Unity Editor's Play mode's frames on the Frames page, as Unity's own profiler measured them: physics, the C# Unity
/// called, rendering, the rest of Unity, then its waits and the editor's own; in the table the C# Unity timed, the C#
/// Passenger sampled in the same frames, then each other category of Unity's markers and its other threads. Unity's times and
/// the samples stand apart, as both hold the same C#: Unity times each method it calls whole, the samples show what it called.</summary>
public sealed class UnityFramesLook : GameFramesLook
{
    /// <summary>The engine's name, the legend's for the frames' time beyond what the rest name.</summary>
    private const string Engine = "Unity";

    private const string CSharp = "C#";

    /// <summary>Unity's category of the C# it calls.</summary>
    private const string ScriptsCategory = "Scripts";

    /// <summary>How Unity's times and the samples meet, which an agent is told too.</summary>
    public static Words Joined => ProfilingWords.UnityFramesJoining;

    public override Words Joining => Joined;

    public override Words None => ProfilingWords.NoUnityFrames;

    public override IReadOnlyList<(Words Label, string Brush)> Legend { get; } =
        [(ProfilingWords.PhysicsLegend, TokenKeys.Graph_1), (Words.Verbatim(CSharp), TokenKeys.Graph_2), (ProfilingWords.RenderingLegend, TokenKeys.Graph_3),
            (Words.Verbatim(Engine), TokenKeys.Graph_0), (ProfilingWords.WaitsAndEditorLegend, TokenKeys.TextMuted)];

    public override TableColumn<GameWork>[] Columns { get; } =
    [
        new(ProfilingWords.MarkerColumn, work => work.Name.Shown),
        FramesTable.Ms<GameWork>(ProfilingWords.OwnTimeColumn, work => work.Own, NumberWidth),
        FramesTable.Ms<GameWork>(ProfilingWords.TimeInAllColumn, work => work.All, NumberWidth),
        FramesTable.Count<GameWork>(ProfilingWords.CallsColumn, work => work.Calls, NumberWidth),
    ];

    public override IReadOnlyList<FramePart> Parts(GameProfile game, GameFrame frame, double sharp)
    {
        double physics = game.WorkMs(frame, EngineWork.Physics);
        double scripts = game.WorkMs(frame, EngineWork.Scripts);
        double rendering = game.WorkMs(frame, EngineWork.Rendering);
        double engine = game.WorkMs(frame, EngineWork.Engine);
        return
        [
            new(physics, TokenKeys.Graph_1),
            new(scripts, TokenKeys.Graph_2),
            new(rendering, TokenKeys.Graph_3),
            new(engine, TokenKeys.Graph_0),
            FramePart.Rest(Math.Max(0, frame.FrameMs - physics - scripts - rendering - engine)),
        ];
    }

    public override IReadOnlyList<GameWork> Kinds(GameProfile game, IReadOnlyList<GameFrame> over, GameJoin within)
    {
        ILookup<EngineThread, MarkerSpot> spots = game.MarkerSpots(over).ToLookup(s => s.Thread);
        ILookup<EngineWork, MarkerSpot> main = spots[EngineThread.Main].ToLookup(s => s.Marker.Work);
        GameWork[] rest =
        [
            .. spots[EngineThread.Main].Where(s => Busy(s) && s.Marker.Work != EngineWork.Scripts).GroupBy(s => s.Marker.Category, StringComparer.Ordinal).Select(c => Kind(Words.Verbatim(c.Key), c)),
            Kind(ProfilingWords.RenderThread, spots[EngineThread.Render].Where(Busy)),
            Kind(ProfilingWords.JobThreads, spots[EngineThread.Jobs].Where(Busy)),
            Kind(ProfilingWords.FrameWaits, main[EngineWork.Waiting]),
            new GameWork(ProfilingWords.EditorsOwn, null, over.Sum(f => f.EditorMs), null, null, null, []),
        ];
        // The C# leads, as Unity timed it and as sampled, then what took the most.
        return [Kind(Words.Verbatim(ScriptsCategory), main[EngineWork.Scripts], opens: true), Sampled(within, Words.Verbatim(Engine)), .. rest.Where(k => k.Own > 0).OrderByDescending(k => k.Own)];
    }

    /// <summary>Whether a marker is work of the game's, neither a wait nor the editor's.</summary>
    private static bool Busy(MarkerSpot spot) => spot.Marker.Work is not (EngineWork.Waiting or EngineWork.Editor);

    /// <summary>A kind of work with its markers under it, their own time the kind's.</summary>
    private static GameWork Kind(Words name, IEnumerable<MarkerSpot> spots, bool opens = false) =>
        new(name, null, spots.Sum(s => s.SelfMs), null, null, null, [.. spots.Take(200).Select(s =>
            new GameWork(Words.Verbatim(s.Marker.Shown), null, s.SelfMs, s.TotalMs, s.Calls, null, []) { Timed = s.Marker.IsMethod ? s.Marker : null })]) { OpensAtFirst = opens };

    public override Words Said(GameProfile game, IReadOnlyList<GameFrame> over, GameJoin within, bool chosen, double origin)
    {
        if (over.Count == 0)
        {
            return Words.Verbatim(string.Empty);
        }
        Words physics = Took(EngineWork.Physics);
        Words scripts = Took(EngineWork.Scripts);
        Words rendering = Took(EngineWork.Rendering);
        Words engine = Took(EngineWork.Engine);
        double graphics = over.Sum(f => f.GpuMs);
        // The select case of the summaries' sentence on the GPU, whose time Unity gives only where it measured one.
        string timed = graphics > 0 ? "timed" : "untimed";
        if (chosen)
        {
            GameFrame one = over[0];
            return ProfilingWords.UnityFrameSummary(FramesView.FrameNumber(one.Number), Numbers.Column(one.StartMs - origin, 0), Numbers.Column(one.FrameMs, 1), physics,
                scripts, rendering, engine, timed, Numbers.Column(graphics, 1));
        }
        double[] times = [.. over.Select(f => f.FrameMs).Order()];
        GameFrame longest = over.MaxBy(f => f.FrameMs)!;
        return ProfilingWords.UnityFramesSummary(game.Engine, over.Count, Numbers.Column(UiFrames.Percentile(times, 0.5), 1), Numbers.Column(longest.FrameMs, 1),
            FramesView.FrameNumber(longest.Number), physics, scripts, rendering, engine, timed, Numbers.Column(graphics, 1));

        Words Took(EngineWork work) => Numbers.Column(over.Sum(f => game.WorkMs(f, work)), 1);
    }
}
