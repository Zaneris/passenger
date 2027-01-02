using System.Globalization;
using Passenger.Core;

namespace Passenger.Dap;

/// <summary>A value a recorded moment kept, by its name, its text and its type's name as the debugger shows them.</summary>
public readonly record struct KeptValue(string Name, string Value, string? Type);

/// <summary>What the debugger kept of a call's or a return's moment: its rows (a call's arguments; a return's value first,
/// then its call's arguments) and the frame its call was made from.</summary>
public sealed record KeptCall(IReadOnlyList<KeptValue> Rows, DapStackFrame? Caller);

/// <summary>A run's recorded moments, oldest first, read as calls: each call paired with how it ended (its return, the
/// exception that went out of it, still running at the stop, or no end recorded), each moment with the call it ran in, so
/// the calls of one method (<see cref="CallsOf"/>) are read a page at a time (<see cref="Page"/>), counted along the run
/// (<see cref="Bins"/>) or one column of them followed along it (<see cref="Trend"/>). A call's method is told by where it
/// begins: every call of a method is placed at its first line.</summary>
public sealed class RecordedCalls
{
    private readonly IReadOnlyList<DapMoment> moments;
    private readonly Func<int, KeptCall?> kept;

    /// <summary>For a call, where its end lies among the moments (-1 for none recorded); for a return, its call's place.</summary>
    private readonly int[] paired;

    /// <summary>For a call, how it ended (<see cref="DapCallEnds"/>).</summary>
    private readonly string?[] ended;

    /// <summary>For each moment, the place of the call it ran in, -1 for none kept.</summary>
    private readonly int[] holder;

    /// <param name="moments">A run's moments, oldest first.</param>
    /// <param name="stopDepth">The depth the stopped thread stands at: a call shallower still open holds the stop.</param>
    /// <param name="kept">What the debugger kept of a call's or a return's moment, by its number; null once let go.</param>
    public RecordedCalls(IReadOnlyList<DapMoment> moments, int stopDepth, Func<int, KeptCall?> kept)
    {
        this.moments = moments;
        this.kept = kept;
        int count = moments.Count;
        paired = new int[count];
        ended = new string?[count];
        holder = new int[count];
        Array.Fill(paired, -1);
        Stack<int> open = new();
        for (int at = 0; at < count; at++)
        {
            DapMoment moment = moments[at];
            // A call as deep as this moment, or deeper, ended before it; a return of the same depth is the call's own.
            while (open.TryPeek(out int call) && (moments[call].Depth > moment.Depth || moments[call].Depth == moment.Depth && moment.Kind != DapMomentKinds.Return))
            {
                End(open.Pop(), at);
            }
            if (moment.Kind == DapMomentKinds.Return)
            {
                if (open.TryPeek(out int call) && moments[call].Depth == moment.Depth)
                {
                    open.Pop();
                    (paired[call], ended[call], paired[at]) = (at, DapCallEnds.Returned, call);
                }
                holder[at] = open.TryPeek(out int above) ? above : -1;
                continue;
            }
            holder[at] = open.TryPeek(out int inside) ? inside : -1;
            if (moment.Kind == DapMomentKinds.Call)
            {
                open.Push(at);
            }
        }
        while (open.TryPop(out int call))
        {
            if (moments[call].Depth < stopDepth)
            {
                ended[call] = DapCallEnds.Running;
            }
            else
            {
                End(call, count);
            }
        }
    }

    /// <summary>Where a call's end lies among the moments (-1 for none recorded), or a return's call; -1 for another moment.</summary>
    internal int PairOf(int at) => paired[at];

    /// <summary>How a call ended (<see cref="DapCallEnds"/>); null for another moment.</summary>
    internal string? EndOf(int at) => ended[at];

    /// <summary>The place of the call a moment ran in, -1 for none kept.</summary>
    internal int HolderOf(int at) => holder[at];

    /// <summary>A call that ended before the moment at <paramref name="before"/> with no return: by the exception its last
    /// moment threw, else with no end recorded.</summary>
    private void End(int call, int before)
    {
        bool threw = before - 1 > call && moments[before - 1].Kind == DapMomentKinds.Thrown;
        (paired[call], ended[call]) = threw ? (before - 1, DapCallEnds.Threw) : (-1, DapCallEnds.Unrecorded);
    }

    /// <summary>The places of the calls of the method <paramref name="of"/> names, oldest first; empty where none is kept.</summary>
    public IReadOnlyList<int> CallsTo(CallsOf of)
    {
        int first = SubjectOf(of);
        if (first < 0)
        {
            return [];
        }
        DapStackFrame place = moments[first].Place;
        List<int> calls = [];
        for (int at = 0; at < moments.Count; at++)
        {
            if (moments[at].Kind == DapMomentKinds.Call && SameMethod(moments[at].Place, place))
            {
                calls.Add(at);
            }
        }
        return calls;
    }

    /// <summary>A call of the method <paramref name="of"/> names, -1 for none: by a moment, its own call or the one it ran in;
    /// by a file's lines, the call recorded at the first place between them.</summary>
    private int SubjectOf(CallsOf of)
    {
        if (of.Moment is int number)
        {
            int at = Sorted.FirstAtOrAfter(moments.Count, moments, static (all, i) => all[i].Index, number);
            if (at >= moments.Count || moments[at].Index != number)
            {
                return -1;
            }
            return moments[at].Kind switch
            {
                DapMomentKinds.Call => at,
                DapMomentKinds.Return => paired[at] >= 0 ? paired[at] : holder[at],
                _ => holder[at],
            };
        }
        int best = -1;
        for (int at = 0; at < moments.Count; at++)
        {
            DapStackFrame place = moments[at].Place;
            if (moments[at].Kind == DapMomentKinds.Call && of.Holds(place)
                && (best < 0 || (place.Line, place.Column).CompareTo((moments[best].Place.Line, moments[best].Place.Column)) < 0))
            {
                best = at;
            }
        }
        return best;
    }

    /// <summary>Whether two calls' places are one method's: its file, first line and column, or its name where it has no file.</summary>
    private static bool SameMethod(DapStackFrame place, DapStackFrame other) =>
        place.Source?.Path is { } path ? other.Source?.Path is { } file && PathNames.Same(path, file) && place.Line == other.Line && place.Column == other.Column
            : other.Source?.Path is null && place.Name == other.Name;

    /// <summary>The calls <paramref name="asked"/> pages, with the method's columns.</summary>
    public CallsResponse Page(CallsArguments asked)
    {
        IReadOnlyList<int> calls = CallsTo(asked.Of);
        if (calls.Count == 0)
        {
            return new CallsResponse(null, [], false, []) { Moments = moments.Count };
        }
        DapStackFrame place = moments[calls[0]].Place;
        (IReadOnlyList<KeptValue> named, KeptValue? returned) = ShapeOf(calls);
        (int first, int count) = new TimelineArguments(Count: asked.Count, From: asked.From, Around: asked.Around).WindowOf(calls.Count, i => moments[calls[i]].Index);
        List<DapCall> page = new(count);
        for (int i = first; i < first + count; i++)
        {
            page.Add(CallAt(calls[i], named));
        }
        return new CallsResponse(new DapCalledMethod(NameOf(place.Name), place), [.. named.Select(value => new DapCallColumn(value.Name, IsNumber(value.Type)))],
            returned is { } value && IsNumber(value.Type), page)
        { First = first, Total = calls.Count, Moments = moments.Count };
    }

    /// <summary>A method's arguments (<c>this</c> left out) and the value it returned, as its first call that kept them shows them.</summary>
    private (IReadOnlyList<KeptValue> Arguments, KeptValue? Returned) ShapeOf(IReadOnlyList<int> calls)
    {
        IReadOnlyList<KeptValue>? arguments = null;
        foreach (int call in calls)
        {
            KeptCall? read = kept(moments[call].Index);
            arguments ??= read is null ? null : [.. read.Rows.Where(row => row.Name != "this")];
            if (ended[call] == DapCallEnds.Returned && Returned(call, read) is { } returned)
            {
                return (arguments ?? [], returned);
            }
        }
        return (arguments ?? [], null);
    }

    /// <summary>What a returned call's return kept beside its call's rows: its value's row; null for none.</summary>
    private KeptValue? Returned(int call, KeptCall? called)
    {
        KeptCall? read = kept(moments[paired[call]].Index);
        return read is not null && read.Rows.Count > (called?.Rows.Count ?? 0) ? read.Rows[0] : null;
    }

    private DapCall CallAt(int call, IReadOnlyList<KeptValue> columns)
    {
        DapMoment moment = moments[call];
        KeptCall? read = kept(moment.Index);
        string?[] values = new string?[columns.Count];
        for (int i = 0; i < columns.Count; i++)
        {
            values[i] = read?.Rows.FirstOrDefault(row => row.Name == columns[i].Name).Value;
        }
        int end = paired[call];
        string? result = ended[call] == DapCallEnds.Returned ? Returned(call, read)?.Value : null;
        double? took = end >= 0 ? Math.Max(0, moments[end].Ran - moment.Ran) : null;
        return new DapCall(moment, call, read?.Caller, values, ended[call]!, result, ended[call] == DapCallEnds.Threw ? moments[end].Said : null,
            end >= 0 ? moments[end].Index : null, took)
        { Held = end >= 0 ? Math.Max(0, moments[end].Held - moment.Held) : 0 };
    }

    /// <summary>The run's moments counted in <paramref name="bins"/> even stretches: the calls of the method <paramref name="of"/>
    /// names (every call's for none), the breakpoints passed, the exceptions thrown or caught; and where the moment numbered
    /// <paramref name="marked"/> stands.</summary>
    public TimelineBinsResponse Bins(int bins, CallsOf? of, int? marked)
    {
        bins = Math.Max(1, bins);
        int[] calls = new int[bins];
        int[] passed = new int[bins];
        int[] errors = new int[bins];
        int[] firstCalls = new int[bins];
        if (of is not null)
        {
            foreach (int call in CallsTo(of))
            {
                Count(call);
            }
        }
        for (int at = 0; at < moments.Count; at++)
        {
            int[]? lane = moments[at].Kind switch
            {
                DapMomentKinds.Passed => passed,
                DapMomentKinds.Thrown or DapMomentKinds.Caught => errors,
                _ => null,
            };
            if (lane is not null)
            {
                lane[BinOf(at, bins)]++;
            }
            else if (of is null && moments[at].Kind == DapMomentKinds.Call)
            {
                Count(at);
            }
        }
        int? markedAt = null;
        if (marked is int number && Sorted.FirstAtOrAfter(moments.Count, moments, static (all, i) => all[i].Index, number) is int place && place < moments.Count
            && moments[place].Index == number)
        {
            markedAt = place;
        }
        return new TimelineBinsResponse(moments.Count, calls, passed, errors, firstCalls, markedAt);

        void Count(int call)
        {
            int bin = BinOf(call, bins);
            if (calls[bin]++ == 0)
            {
                firstCalls[bin] = moments[call].Index;
            }
        }
    }

    /// <summary>One numeric column of a method's calls (-1 for what it returned) along the run in <paramref name="bins"/> even
    /// stretches, each holding any value its lowest and highest; a value that reads as no number left out.</summary>
    public TrendResponse Trend(CallsOf of, int column, int bins)
    {
        bins = Math.Max(1, bins);
        IReadOnlyList<int> calls = CallsTo(of);
        IReadOnlyList<KeptValue> named = calls.Count > 0 ? ShapeOf(calls).Arguments : [];
        Dictionary<int, DapTrendBin> stretches = [];
        double least = double.PositiveInfinity;
        double greatest = double.NegativeInfinity;
        foreach (int call in calls)
        {
            KeptCall? read = kept(moments[call].Index);
            string? text = column < 0 ? ended[call] == DapCallEnds.Returned ? Returned(call, read)?.Value : null
                : column < named.Count ? read?.Rows.FirstOrDefault(row => row.Name == named[column].Name).Value : null;
            if (NumberOf(text) is not double value)
            {
                continue;
            }
            (least, greatest) = (Math.Min(least, value), Math.Max(greatest, value));
            int bin = BinOf(call, bins);
            int number = moments[call].Index;
            stretches[bin] = stretches.TryGetValue(bin, out DapTrendBin? held)
                ? held with
                {
                    Count = held.Count + 1,
                    Low = Math.Min(held.Low, value),
                    LowMoment = value < held.Low ? number : held.LowMoment,
                    LowPosition = value < held.Low ? call : held.LowPosition,
                    High = Math.Max(held.High, value),
                    HighMoment = value > held.High ? number : held.HighMoment,
                    HighPosition = value > held.High ? call : held.HighPosition,
                }
                : new DapTrendBin(bin, 1, value, number, call, value, number, call);
        }
        return stretches.Count == 0 ? new TrendResponse(moments.Count, 0, 0, [])
            : new TrendResponse(moments.Count, least, greatest, [.. stretches.Values.OrderBy(stretch => stretch.Bin)]);
    }

    /// <summary>The stretch a place among the run's moments falls in.</summary>
    private int BinOf(int at, int bins) => (int)((long)at * bins / Math.Max(1, moments.Count));

    /// <summary>What a frame calls a lambda the compiler made a method of, after the method it is written in.</summary>
    public const string Lambda = CompilerNames.Lambda;

    /// <summary>A lambda's short name: by the method it is written in (<c>Close.lambda</c>), alone for one written in a program's
    /// top-level statements, whose words say so (<see cref="Said"/>).</summary>
    public static string LambdaIn(string? method) => method is null ? Lambda : $"{method}.{Lambda}";

    /// <summary>A lambda's short name (<see cref="LambdaIn"/>) by the method the compiler's name for it says it is written in
    /// (<c>Close</c>, <c>.ctor</c>, <c>get_Total</c>) and the type that method is of, as This Method names it: a constructor's
    /// by its type, without type arguments, an accessor's by its property or event; null for top-level statements.</summary>
    public static string LambdaOf(string? method, string? type) => LambdaIn(method switch
    {
        null => null,
        ".ctor" or ".cctor" when type is { Length: > 0 } => type.IndexOf('<', StringComparison.Ordinal) is > 0 and int arguments ? type[..arguments] : type,
        _ => AccessorPrefixes.FirstOrDefault(prefix => method.Length > prefix.Length && method.StartsWith(prefix, StringComparison.Ordinal)) is { } accessor
            ? method[accessor.Length..] : method.TrimStart('.'),
    });

    /// <summary>What the compiler names a property's and an event's accessors by, before the member's name.</summary>
    private static readonly string[] AccessorPrefixes = ["get_", "set_", "add_", "remove_"];

    /// <summary>A method's short name in the person's language: a lambda written in top-level statements as the frames say one.</summary>
    public static Words Said(string name) => name == Lambda ? CompilerNames.InTopLevelStatements(Lambda) : Words.Verbatim(name);

    /// <summary>A method's short name, as a frame names it (<c>Shop.Pricing.PriceAsync(Shop.Catalog catalog, …)</c>, a module first);
    /// a program's top-level statements, named by their class and words after it, its Main; an operator by its sign; a lambda
    /// by the method it is written in (<see cref="LambdaOf"/>).</summary>
    public static string NameOf(string frame)
    {
        string name = frame[(frame.IndexOf('!', StringComparison.Ordinal) + 1)..];
        int open = name.IndexOf('(', StringComparison.Ordinal);
        if (open > 0 && name[open - 1] == ' ')
        {
            return "Main";
        }
        name = open >= 0 ? name[..open] : name;
        // A generic type's or method's arguments hold dots of their own.
        List<string> parts = [];
        (int from, int nested) = (0, 0);
        for (int i = 0; i < name.Length; i++)
        {
            nested = name[i] switch
            {
                '<' => nested + 1,
                '>' => Math.Max(0, nested - 1),
                _ => nested,
            };
            if (name[i] == '.' && nested == 0 && i < name.Length - 1)
            {
                parts.Add(name[from..i]);
                from = i + 1;
            }
        }
        parts.Add(name[from..]);
        if (parts[^1] != Lambda)
        {
            return CSharpOperators.SignIn(parts[^1]) ?? parts[^1];
        }
        if (parts.Count < 2)
        {
            return Lambda;
        }
        // A constructor's name (.ctor) leaves an empty part before it.
        return parts[^2] is "ctor" or "cctor" && parts.Count >= 4 && parts[^3].Length == 0 ? LambdaOf($".{parts[^2]}", parts[^4]) : LambdaOf(parts[^2], null);
    }

    /// <summary>Whether a value's type is one of .NET's numbers, as the debugger names it.</summary>
    public static bool IsNumber(string? type) => type?.TrimEnd('?') is "sbyte" or "byte" or "short" or "ushort" or "int" or "uint" or "long" or "ulong"
        or "nint" or "nuint" or "float" or "double" or "decimal" or "Half";

    /// <summary>A value's text as a number, as the debugger writes one; null for any other, or one not finite.</summary>
    public static double? NumberOf(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) && double.IsFinite(value) ? value : null;
}
