using System.Globalization;
using Passenger.App.Tables;
using Passenger.Core;
using Passenger.Profiler;

namespace Passenger.App.Profiling;

/// <summary>A Godot game's frames on the Frames page: physics, GDScript, the C# the engine called as sampled in the frame, and
/// the rest Godot's own; in the table GDScript's functions, those C# methods, scripts' calls into Godot's API, the servers'
/// functions and, where the game draws, the renderer's stages. The two languages are joined by frame, as the page says:
/// Godot measures GDScript by function and frame, never by caller, and the samples see GDScript only as Godot's own code.</summary>
public sealed class GodotFramesLook : GameFramesLook
{
    /// <summary>How the languages meet, which an agent is told too.</summary>
    public static Words Joined => ProfilingWords.GameFramesJoining;

    public override Words Joining => Joined;

    public override Words None => ProfilingWords.NoGodotFrames;

    public override bool OpensCalls => true;

    public override IReadOnlyList<(Words Label, string Brush)> Legend { get; } =
        [(ProfilingWords.PhysicsLegend, TokenKeys.Graph_1), (Words.Verbatim(Script), TokenKeys.Graph_0), (ProfilingWords.SampledCSharpLegend, TokenKeys.Graph_2),
            (Words.Verbatim(Engine), TokenKeys.TextMuted)];

    /// <summary>A frame's bar, as tall as Godot's time for it: its physics steps, then the GDScript functions' own time, the C#
    /// the engine called as sampled in it, and the rest Godot's own.</summary>
    public override IReadOnlyList<FramePart> Parts(GameProfile game, GameFrame frame, double sharp)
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

    /// <summary>The language's name, the kind of work its functions' rows are under.</summary>
    private const string Script = "GDScript";

    /// <summary>The engine's name, the legend's for the frames' time beyond what the rest name.</summary>
    private const string Engine = "Godot";

    /// <summary>The table's kinds of work over some frames, each with its rows.</summary>
    public override IReadOnlyList<GameWork> Kinds(GameProfile game, IReadOnlyList<GameFrame> over, GameJoin within)
    {
        List<GameWork> kinds = [];
        IReadOnlyList<ScriptSpot> spots = game.Spots(over);
        List<GameWork> scripts = [.. spots.Where(s => !s.Function.IsEngineCall).Select(s => new GameWork(Words.Verbatim(s.Function.Name), Words.Verbatim(PlaceOf(s.Function)),
            s.SelfMs, s.TotalMs, s.Calls, s.EngineMs, []) { Function = s.Function })];
        kinds.Add(new GameWork(Words.Verbatim(Script), null, scripts.Sum(s => s.Own), null, null, scripts.Sum(s => s.Engine), scripts) { OpensAtFirst = true });
        kinds.Add(Sampled(within, ProfilingWords.GodotNativeCode));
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

    public override Words Said(GameProfile game, IReadOnlyList<GameFrame> over, GameJoin within, bool chosen, double origin)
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
        if (chosen)
        {
            GameFrame one = over[0];
            return ProfilingWords.GameFrameSummary(FramesView.FrameNumber(one.Number), Numbers.Column(one.StartMs - origin, 0), Numbers.Column(one.FrameMs, 1), Numbers.Column(physics, 1),
                Numbers.Column(script, 1), Numbers.Column(sharp, 1), godot, drawn);
        }
        double[] times = [.. over.Select(f => f.FrameMs).Order()];
        GameFrame longest = over.MaxBy(f => f.FrameMs)!;
        return ProfilingWords.GameFramesSummary(game.Engine, over.Count, Numbers.Column(UiFrames.Percentile(times, 0.5), 1), Numbers.Column(longest.FrameMs, 1),
            FramesView.FrameNumber(longest.Number), Numbers.Column(physics, 1), Numbers.Column(script, 1), Numbers.Column(sharp, 1), godot, drawn);
    }

    /// <summary>A kind's or function's cells: its name, its own time, its time with what it called, its calls and its time in
    /// Godot's API.</summary>
    public override TableColumn<GameWork>[] Columns { get; } =
    [
        new(ProfilingWords.FunctionColumn, work => work.Name.Shown),
        FramesTable.Ms<GameWork>(ProfilingWords.OwnTimeColumn, work => work.Own, NumberWidth),
        FramesTable.Ms<GameWork>(ProfilingWords.TimeInAllColumn, work => work.All, NumberWidth),
        FramesTable.Count<GameWork>(ProfilingWords.CallsColumn, work => work.Calls, NumberWidth),
        FramesTable.Ms<GameWork>(ProfilingWords.InGodotApiColumn, work => work.Engine, NumberWidth + 16),
    ];
}
