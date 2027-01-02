using Passenger.App.Tables;
using Passenger.Core;
using Passenger.Profiler;

namespace Passenger.App.Profiling;

/// <summary>What a row of a game's frames table stands for: a kind of work (GDScript, the C# the engine called, a server,
/// a category of Unity's markers), or one function, stage or marker of it, with its own time, its time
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

    /// <summary>The C# method Unity timed the row stands for; none for any other marker.</summary>
    public EngineMarker? Timed { get; init; }
}

/// <summary>What the Frames page shows of an engine's frames: its bars' parts and their legend, the kinds of work of its table
/// with the columns, and the words over it.</summary>
public abstract class GameFramesLook
{
    protected const double NumberWidth = 92;

    /// <summary>What the page says of how the engine's times and the samples meet, under the summary.</summary>
    public abstract Words Joining { get; }

    /// <summary>What the page says of a run with no frames.</summary>
    public abstract Words None { get; }

    /// <summary>The bars' parts by name, each with its colour's token.</summary>
    public abstract IReadOnlyList<(Words Label, string Brush)> Legend { get; }

    public abstract TableColumn<GameWork>[] Columns { get; }

    /// <summary>Whether a frame opens on its calls in the call tree, which holds what the engine measured.</summary>
    public virtual bool OpensCalls => false;

    /// <summary>A frame's bar, as tall as the engine's time for it; <paramref name="sharp"/> is its C# as sampled.</summary>
    public abstract IReadOnlyList<FramePart> Parts(GameProfile game, GameFrame frame, double sharp);

    /// <summary>The table's kinds of work over some frames, each with its rows.</summary>
    public abstract IReadOnlyList<GameWork> Kinds(GameProfile game, IReadOnlyList<GameFrame> over, GameJoin within);

    /// <summary>The line over the table: the frames' times, or the one's <paramref name="chosen"/>, said from <paramref name="origin"/>.</summary>
    public abstract Words Said(GameProfile game, IReadOnlyList<GameFrame> over, GameJoin within, bool chosen, double origin);

    /// <summary>The C# the engine called as sampled in some frames, a kind of work of every engine's.</summary>
    protected static GameWork Sampled(GameJoin within, Words native)
    {
        List<GameWork> sharp = [.. within.CSharp.Take(200).Select(m => new GameWork(m.Called?.Written ?? Words.Verbatim(m.Name), m.Name.StartsWith('[') ? native : null,
            m.Self * within.SampleMs, m.Total * within.SampleMs, null, null, []) { Method = m })];
        return new GameWork(ProfilingWords.EngineCalledCSharp, null, within.FrameMs.Sum(), null, null, null, sharp) { OpensAtFirst = true };
    }
}
