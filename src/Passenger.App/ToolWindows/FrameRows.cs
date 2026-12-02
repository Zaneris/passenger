using Passenger.Core;
using Passenger.Dap;

namespace Passenger.App.ToolWindows;

/// <summary>A row of the Debug window's frames: a frame, or a run of frames outside the person's code folded into one
/// ("8 frames of .NET"), its frames under it while it is open. An agent's answer at a stop folds its frames by the same rows.</summary>
public sealed class FrameRow : Observable, ITreeRow
{
    private bool expanded;

    private FrameRow(DapStackFrame? frame, IReadOnlyList<DapStackFrame> folded, int depth)
    {
        Frame = frame;
        Folded = folded;
        Depth = depth;
        Below = frame is null ? [.. folded.Select(each => new FrameRow(each, [], depth + 1))] : [];
    }

    /// <summary>The frame it is; null for a run folded.</summary>
    public DapStackFrame? Frame { get; }

    /// <summary>The frames a run folded stands for, in the stack's order; none for a frame's row.</summary>
    public IReadOnlyList<DapStackFrame> Folded { get; }

    /// <summary>The rows of its frames, under it while it is open.</summary>
    internal IReadOnlyList<FrameRow> Below { get; }

    public int Depth { get; }

    public bool Expands => Frame is null;

    public bool IsExpanded
    {
        get => expanded;
        internal set => Set(ref expanded, value);
    }

    /// <summary>A stack's rows: each frame of the person's code a row, and each run of two or more frames outside it
    /// (<see cref="IsOwn"/>) one row, open where it holds the frame chosen; every frame a row where <paramref name="all"/>.</summary>
    public static List<FrameRow> Of(IReadOnlyList<DapStackFrame> stack, DapStackFrame? chosen, bool all)
    {
        List<FrameRow> rows = [];
        for (int at = 0; at < stack.Count; at++)
        {
            int end = at;
            while (!all && end < stack.Count && !IsOwn(stack[end]))
            {
                end++;
            }
            if (end - at < 2)
            {
                rows.Add(new FrameRow(stack[at], [], 0));
                continue;
            }
            FrameRow run = new(null, [.. stack.Skip(at).Take(end - at)], 0);
            run.expanded = chosen is not null && run.Folded.Contains(chosen);
            rows.Add(run);
            at = end - 1;
        }
        return rows;
    }

    /// <summary>Whether a frame is the person's own code: one the debugger reads as theirs (none it hints
    /// <see cref="FrameHints.Subtle"/>: built for debugging, or under the folders it was given as theirs) with a source to show.</summary>
    public static bool IsOwn(DapStackFrame frame) => frame.PresentationHint != FrameHints.Subtle && frame.Source?.Path is not null;

    /// <summary>What a run folded says it stands for: how many frames, and whose code they are, .NET's or each library's
    /// by its assembly, a module holding the person's own frames elsewhere in <paramref name="stack"/> named only where
    /// no other is.</summary>
    public Words Said(IReadOnlyList<DapStackFrame> stack)
    {
        HashSet<string> own = new(stack.Where(IsOwn).Select(ModuleOf).OfType<string>(), StringComparer.OrdinalIgnoreCase);
        List<string> owners = [];
        foreach (DapStackFrame frame in Folded)
        {
            string? module = ModuleOf(frame);
            string owner = module is null || IsDotnet(module) ? DotnetName : Path.GetFileNameWithoutExtension(module);
            if ((module is null || !own.Contains(module)) && !owners.Contains(owner))
            {
                owners.Add(owner);
            }
        }
        if (owners.Count == 0)
        {
            owners.AddRange(Folded.Select(ModuleOf).OfType<string>().Select(Path.GetFileNameWithoutExtension).OfType<string>().Distinct());
        }
        return ToolWindowWords.FramesOf(Folded.Count, Plural.Listed([.. owners.Take(MostOwners).Select(Words.Verbatim)]));
    }

    /// <summary>How many owners a run's words name, the first in the stack.</summary>
    private const int MostOwners = 3;

    /// <summary>.NET's name, as written in every language.</summary>
    private const string DotnetName = ".NET";

    /// <summary>A frame's module ("System.Private.CoreLib.dll"), as its name begins; null for one named without (a native frame).</summary>
    internal static string? ModuleOf(DapStackFrame frame) =>
        frame.Name.IndexOf('!', StringComparison.Ordinal) is int bang and > 0 ? frame.Name[..bang] : null;

    /// <summary>Whether a module is .NET's own: its runtime's, its framework's or its extensions'.</summary>
    private static bool IsDotnet(string module)
    {
        string name = Path.GetFileNameWithoutExtension(module);
        return name is "System" or "mscorlib" or "netstandard"
            || name.StartsWith("System.", StringComparison.Ordinal) || name.StartsWith("Microsoft.", StringComparison.Ordinal);
    }
}
