using System.Globalization;
using System.Text;
using Passenger.Core;

namespace Passenger.Profiler;

public sealed partial class Snapshot
{
    /// <summary>For a program on .NET Framework, whose runtime samples nothing by itself, the share of its run it was held for its
    /// threads to be looked at, 0 to 1, by which it ran the longer; null for one its own runtime sampled.</summary>
    public double? HeldShare => Whole.heldShare;

    private double? heldShare;

    /// <summary>How many times a thread of such a program was caught in .NET code whose stack could not be walked to its thread's
    /// first frame: counted here alone, and in none of the views.</summary>
    public int Unwalked => Whole.unwalked;

    private int unwalked;

    /// <summary>A thread caught in one pass: which, its stack, and where in memory the stack's first frame lay.</summary>
    private readonly record struct HeldStack(int Pass, int Stack, ulong First);

    /// <summary>Reads the recording of a program on .NET Framework (<see cref="HeldTraceWords"/>). One cut short holds what was
    /// written before; one of another Passenger's making is a <see cref="ProfilerFailure"/>.</summary>
    private static Snapshot ReadHeld(string trace)
    {
        using StreamReader lines = new(Opened(trace));
        using DeclaredMethods declared = new();
        FrameTable table = new(declared);
        List<(string Full, string Module, MethodCode? Code)> methods = [];
        List<int> places = [];
        List<int[]> stacks = [];
        Dictionary<int, string> names = [];
        Dictionary<int, List<HeldStack>> threads = [];
        List<double> passes = [];
        double held = 0;
        double? end = null;
        bool givenUp = false;
        int unwalked = 0;
        // An empty one is a program's that ended before its first line.
        if (lines.ReadLine() is { } heading && heading != HeldTraceWords.Heading)
        {
            throw new ProfilerFailure(ProfilerWords.NoRecording(Path.GetFileName(trace)));
        }
        while (end is null && lines.ReadLine() is { } line)
        {
            string[] fields = line.Split('\t');
            try
            {
                switch (fields[0])
                {
                    case HeldTraceWords.Method:
                        string file = fields[4];
                        methods.Add((Bare(fields[5]), Path.GetFileNameWithoutExtension(file.Replace('\\', '/')), file.Length > 0 ? new MethodCode(file, Number(fields[2]), Guid.Parse(fields[3])) : null));
                        break;
                    case HeldTraceWords.Place:
                        (string full, string module, MethodCode? code) = methods[Number(fields[2])];
                        places.Add(table.Number(full, module, code, Pretty(full), code is { } own && !MethodSources.OfFramework(own.ModuleFile) ? Number(fields[3]) : -1));
                        break;
                    case HeldTraceWords.Stack:
                        stacks.Add([.. fields.Skip(2).Select(p => places[Number(p)])]);
                        break;
                    case HeldTraceWords.Thread:
                        names[Number(fields[1])] = fields[2];
                        break;
                    case HeldTraceWords.Pass:
                        double at = Milliseconds(fields[1]);
                        held += Milliseconds(fields[2]);
                        unwalked += Number(fields[3]);
                        passes.Add(at);
                        foreach (string[] thread in fields.Skip(4).Select(t => t.Split(':')))
                        {
                            int id = Number(thread[0]);
                            (threads.TryGetValue(id, out List<HeldStack>? taken) ? taken : threads[id] = []).Add(new HeldStack(passes.Count - 1, Number(thread[1]), ulong.Parse(thread[2], NumberStyles.None, CultureInfo.InvariantCulture)));
                        }
                        break;
                    case HeldTraceWords.Cloned:
                        held += Milliseconds(fields[2]);
                        break;
                    case HeldTraceWords.End or HeldTraceWords.GivenUp:
                        givenUp = fields[0] == HeldTraceWords.GivenUp;
                        end = Milliseconds(fields[1]);
                        break;
                }
            }
            catch (Exception cut) when (cut is FormatException or IndexOutOfRangeException or ArgumentOutOfRangeException or OverflowException)
            {
                // The line it was writing as it ended.
                break;
            }
        }
        (double apart, int[] until) = Even(passes);
        List<(int Thread, SampleRun[] Runs)> runs = [];
        foreach ((int thread, List<HeldStack> taken) in threads)
        {
            bool[] whole = Reaching(taken, stacks);
            unwalked += whole.Count(w => !w);
            List<SampleRun> made = [];
            foreach (HeldStack each in taken.Where((_, i) => whole[i]))
            {
                for (int sample = each.Pass == 0 ? 0 : until[each.Pass - 1]; sample < until[each.Pass]; sample++)
                {
                    AddSample(made, Math.Min(passes[0] + sample * apart, passes[^1]), each.Stack, Math.Max(LongestGap, 1.5 * apart));
                }
            }
            if (made.Count > 0)
            {
                runs.Add((thread, [.. made]));
            }
        }
        double last = Math.Max(end ?? 0, passes.LastOrDefault());
        return new Snapshot(runs, stacks, table.Frames, names, [], [], [], null, null, apart, 0, last, trace, null)
        {
            heldShare = last > 0 ? Math.Min(1, held / last) : 0,
            unwalked = unwalked,
            cutShort = givenUp ? ProfilerWords.HeldTooLong.Shown : end is null ? ProfilerWords.HeldCutShort.Shown : null,
        };
    }

    /// <summary>The passes as samples evenly apart, each the pass nearest it, so that one counts for as long as it stands for: they come
    /// further apart where the program was held longer. How far apart, which is as near as two passes came, so none is
    /// left out, and for each pass the number of the first sample after its own.</summary>
    private static (double Apart, int[] Until) Even(IReadOnlyList<double> passes)
    {
        double apart = 1;
        if (passes.Count > 1)
        {
            apart = Math.Max(1, passes.Zip(passes.Skip(1), (before, after) => after - before).Min());
        }
        int[] until = new int[passes.Count];
        for (int i = 0; i < until.Length; i++)
        {
            double ends = i + 1 < passes.Count ? (passes[i] + passes[i + 1]) / 2 : passes[i] + apart / 2;
            until[i] = (int)Math.Ceiling((ends - passes[0]) / apart - 1e-9);
        }
        return (apart, until);
    }

    /// <summary>Which of a thread's stacks were walked to its first frame, as far as those before and after tell: where a frame
    /// lay nearer the thread's start both before and after one, it stood there meanwhile too, and a walk that ended
    /// deeper lost its way.</summary>
    private static bool[] Reaching(IReadOnlyList<HeldStack> taken, IReadOnlyList<int[]> stacks)
    {
        Dictionary<(int Frame, ulong First), int> until = [];
        for (int i = 0; i < taken.Count; i++)
        {
            until[(stacks[taken[i].Stack][^1], taken[i].First)] = i;
        }
        // Those that stand, the nearest the thread's start first.
        PriorityQueue<(ulong First, int Until), ulong> standing = new(Comparer<ulong>.Create((a, b) => b.CompareTo(a)));
        bool[] reaches = new bool[taken.Count];
        for (int i = 0; i < taken.Count; i++)
        {
            while (standing.TryPeek(out (ulong First, int Until) gone, out _) && gone.Until < i)
            {
                standing.Dequeue();
            }
            ulong first = taken[i].First;
            reaches[i] = !(standing.TryPeek(out (ulong First, int Until) top, out _) && top.First > first);
            standing.Enqueue((first, until[(stacks[taken[i].Stack][^1], first)]), first);
        }
        return reaches;
    }

    /// <summary>A method's full name with its type arguments as .NET's runtime writes them in a trace, a type each
    /// (<c>List`1[System.Int32]</c>), where .NET Framework's names each one's assembly
    /// (<c>List`1[[System.Int32, mscorlib]]</c>).</summary>
    internal static string Bare(string full)
    {
        StringBuilder written = new(full.Length);
        // For each bracket open, whether it holds one argument and its assembly, and whether the assembly has begun.
        Stack<(bool Argument, bool Assembly)> open = [];
        for (int i = 0; i < full.Length; i++)
        {
            char c = full[i];
            bool inAssembly = open.TryPeek(out (bool Argument, bool Assembly) within) && within.Assembly;
            if (c == '[')
            {
                bool argument = i > 0 && (full[i - 1] == '[' || full[i - 1] == ',' && open.Count > 0 && !within.Argument);
                open.Push((argument, false));
                written.Append(argument ? string.Empty : "[");
            }
            else if (c == ']' && open.TryPop(out (bool Argument, bool Assembly) closed))
            {
                written.Append(closed.Argument ? string.Empty : "]");
            }
            else if (c == ',' && within.Argument && !inAssembly)
            {
                open.Pop();
                open.Push((true, true));
            }
            else if (!inAssembly)
            {
                written.Append(c);
            }
        }
        return written.ToString();
    }

    private static int Number(string written) => int.Parse(written, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);

    private static double Milliseconds(string written) => double.Parse(written, NumberStyles.Float, CultureInfo.InvariantCulture);
}
