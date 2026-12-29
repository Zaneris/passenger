using System.Buffers.Binary;
using System.Globalization;
using System.Reflection.Metadata;
using Microsoft.CodeAnalysis.CSharp;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.ExpressionEvaluator.Cil;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Models.Response;
using Passenger.Debugger.Recorder;

namespace Passenger.Debugger;

/// <summary>The lines a recorded call came to and its locals at each (<see cref="ReplayRun"/>), worked out as they are asked for
/// and kept while the program stands.</summary>
public partial class ManagedDebugger
{
    /// <summary>A run of a call's code as recorded: its record's position, its values, how many collections had begun and its thread; an async
    /// method's or an iterator's call has one for each time its state machine ran, its value its object.</summary>
    private sealed record CodeRun(ulong Position, IReadOnlyList<RingValue> Values, uint Collections, uint Thread, bool Resumed);

    /// <summary>The runs of the async methods' and iterators' calls kept, by their call's moment.</summary>
    private readonly Dictionary<int, List<CodeRun>> _codeRuns = [];

    /// <summary>The calls an exception ended, by their records' positions.</summary>
    private readonly HashSet<ulong> _unwoundCalls = [];

    /// <summary>The most runs of one call kept, the oldest let go past them.</summary>
    private const int MostRuns = 2_000;

    private void KeepRun(int moment, CodeRun run)
    {
        if (!_codeRuns.TryGetValue(moment, out List<CodeRun>? runs))
        {
            _codeRuns[moment] = runs = [];
            if (_codeRuns.Count > MostAsyncRuns && _moments.Count > 0)
            {
                foreach (int gone in _codeRuns.Keys.Where(each => each < _moments[0].Moment.Index).ToList())
                {
                    _codeRuns.Remove(gone);
                }
            }
        }
        runs.Add(run);
        if (runs.Count > MostRuns)
        {
            runs.RemoveRange(0, MostRuns / 4);
        }
    }

    /// <summary>A line of a call's: which of its runs' and which line there, and the moment recorded after it began that is the first
    /// there, int.MaxValue for none.</summary>
    private readonly record struct CallLine(int Run, int Line, int Next);

    /// <summary>A call's lines, over all its runs, and what it was given.</summary>
    private sealed record CallLines(RecordedMethod Method, IReadOnlyList<Replayed> Runs, IReadOnlyList<CallLine> Lines, IReadOnlyList<RingValue> Given, uint Collections);

    /// <summary>The calls' lines worked out while the program stands, and what the ring of reads holds.</summary>
    private readonly Dictionary<int, CallLines?> _callLines = [];
    private KeptReads? _keptReads;

    /// <summary>What the ring of reads holds, read once while no chunk is begun in it, as an evaluation may.</summary>
    private KeptReads Reads(RecorderRegion region) => _keptReads is { } kept && kept.Head == region.Read64(RecorderLayout.Header.ReadsHead) ? kept : _keptReads = KeptReads.Of(region);

    private void ForgetLines()
    {
        _callLines.Clear();
        _keptReads = null;
    }

    /// <summary>The lines of the call whose moment is <paramref name="moment"/>; null where none of what its code read is kept.</summary>
    private CallLines? LinesOf(int moment)
    {
        ReadRecorded();
        if (_callLines.TryGetValue(moment, out CallLines? known))
        {
            return known;
        }
        CallLines? lines = null;
        try
        {
            lines = Worked(moment);
        }
        catch (Exception error) when (Failures.OfRuntime(error) || error is UnsupportedException or InvalidOperationException)
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Moment {moment}'s lines were not worked out: {error}"));
        }
        _callLines[moment] = lines;
        return lines;
    }

    /// <summary>Whether the recorder hands over what the program's code reads: not in a program of a .NET before 9, nor one that asked
    /// for none.</summary>
    private bool TellsLines => _recorder is { } region && (region.State & RecorderLayout.States.LoopsTwice) != 0;

    /// <summary>Whether a method's code hands over what it reads, or needs to hand over nothing.</summary>
    private bool TellsLinesOf(RecordedMethod method) => TellsLines && !method.Module.MetadataReader.WasChanged(method.Code) && !method.Module.MetadataReader.IsRuntimeAsync(method.Code)
        && Planned(method.Module, method.Code) is { } plan && !FlagsOf(plan).HasFlag(RecorderLayout.PlanFlags.Untold);

    private CallLines? Worked(int moment)
    {
        if (_recorder is not { } region || !TellsLines || Find(moment) is not { Moment.Kind: MomentKind.Call, Position: ulong position, Copied: ({ } method, { } values, var collections) }
            || !TellsLinesOf(method))
        {
            return null;
        }
        IReadOnlyList<CodeRun> runs = method.Code == method.Token ? [new CodeRun(position, values, collections, (uint)Find(moment)!.Moment.ThreadId, false)] : _codeRuns.GetValueOrDefault(moment) ?? [];
        KeptReads reads = Reads(region);
        List<Replayed> replayed = [];
        List<(int Run, int Line)> all = [];
        foreach (Replayed part in runs.SelectMany(run => Parts(region, method, run, reads)))
        {
            Replayed came = part;
            // A run of its own not kept between leaves what it did unknown.
            if (replayed.Count > 0 && came.Lines.Count > 0 && (replayed[^1].Ended is not int left || left != came.Began))
            {
                came = came with { Lines = [came.Lines[0] with { Gap = LineGap.Untold }, .. came.Lines.Skip(1)] };
            }
            all.AddRange(Enumerable.Range(0, came.Lines.Count).Select(line => (replayed.Count, line)));
            replayed.Add(came);
            if (came.Left > 0)
            {
                _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Moment {moment}: {came.Left} reads were of no line followed"));
            }
        }
        if (replayed is [.., { Ended: > 0, Gap: LineGap.None } last] && method.Module.MetadataReader.HasFinallyApart(method.Code))
        {
            // One its reader lets go of there runs its finallies as it is disposed, in no run of its own.
            replayed[^1] = last with { Gap = LineGap.Untold };
        }
        return all.Count == 0 ? null : new CallLines(method, replayed, Ordered(moment, method, replayed, all), values, collections);
    }

    /// <summary>What a run of a method's code did, in one part, or where the person changed something as it stood (<see cref="SettleLines"/>) in one up
    /// to each change and what is known again past the last.</summary>
    private List<Replayed> Parts(RecorderRegion region, RecordedMethod method, CodeRun run, KeptReads reads)
    {
        ReplayRun Walk(CallReads kept, bool changed) =>
            new(this, method.Module, method.Code, method.Types, run.Values, run.Collections, kept, run.Resumed, _unwoundCalls.Contains(run.Position), changed);
        if (IsOneLine(method.Module, method.Code))
        {
            return [Walk(new CallReads([], false), false).Alone()];
        }
        if (_settled.GetValueOrDefault(run.Position) is not { } settled)
        {
            return [Walk(reads.For(run.Position, run.Thread), false).Read(OpenIn(region, run.Position, method))];
        }
        if (settled.Parts is not { } before)
        {
            // Changed again and again with no stop: told up to the last it read before the first, and no more.
            CallReads all = reads.For(run.Position, run.Thread);
            int past = KeptReads.Since(region, run.Thread, settled.Mark, run.Position).Count;
            return [Walk(all with { Reads = [.. all.Reads.SkipLast(past)] }, false).Read(static (_, _) => false) with { Gap = LineGap.Untold }];
        }
        IReadOnlyList<KeptRead> read = KeptReads.Since(region, run.Thread, settled.Mark, run.Position);
        if (settled.Closed is { } closed)
        {
            // Changed again by a breakpoint's own expression, the program going on: no more is told past that.
            read = [.. read.SkipLast(KeptReads.Since(region, run.Thread, closed, run.Position).Count)];
        }
        Replayed since = Walk(new CallReads([.. read], false), true).Read(settled.Closed is null ? OpenIn(region, run.Position, method) : static (_, _) => false);
        return since.Lines.Count == 0 ? before : [.. before, since];
    }

    /// <summary>The parts of a run told before the person changed something as it stood, null for one a breakpoint's own expression changed, and
    /// how far its thread had written its reads then; <paramref name="Closed"/>, how far as such an expression changed it after the person did.</summary>
    private sealed record SettledRun(List<Replayed>? Parts, ReadsMark Mark, ReadsMark? Closed = null);

    /// <summary>The runs something was changed under as they stood, by their records' positions, until their calls are let go of.</summary>
    private readonly Dictionary<ulong, SettledRun> _settled = [];

    /// <summary>The most calls of a thread's whose lines are told up to a change, its newest; those below say none of theirs.</summary>
    private const int MostSettled = 64;

    private readonly ExpressionWrites _writes = new();

    /// <summary>Tells the lines of every call running still before the person changes a value (<paramref name="expression"/> may) or where a thread goes on: what
    /// their code does from there doesn't follow from what it did, so it is known again only by what it then reads.</summary>
    internal void SettleLines(string? expression = null)
    {
        if (_recorder is not { } region || !TellsLines || expression is not null && !_writes.May(expression))
        {
            return;
        }
        // At a breakpoint's hit, whose own expressions decide and tell it, the program goes on after: that much isn't worked out at each.
        bool stands = _stopShown;
        if (stands)
        {
            ReadRecorded();
        }
        foreach (ThreadInfo thread in _threads.Values)
        {
            ulong[] open = [.. RecorderSlots.Open(region, (uint)thread.Thread.Id).Select(call => call.Position)
                .Where(position => position != RecorderLayout.NoPosition && (stands || _settled.GetValueOrDefault(position) is null or { Parts: not null, Closed: null })).OrderDescending()];
            if (open.Length == 0)
            {
                continue;
            }
            ReadsMark mark = KeptReads.MarkOf(region, (uint)thread.Thread.Id);
            foreach ((int at, ulong position) in open.Index())
            {
                _settled[position] = stands ? new SettledRun(at < MostSettled ? PartsNow(region, position) : [], mark)
                    : _settled.TryGetValue(position, out SettledRun? before) ? before with { Closed = mark } : new SettledRun(null, mark);
            }
        }
        LetSettledGo(region);
        _callLines.Clear();
    }

    /// <summary>What an evaluation gives a method of the program's own structs where they lie, which it may change with no assignment written
    /// (<c>pair.Grow(1)</c>): what is to be done as it ends, the lines settled where one was; null for nothing. Settled after, as a
    /// struct is none of what tells where a call stands.</summary>
    internal Action? PlacesGiven(ICorDebugFunction function, IReadOnlyList<ICorDebugValue> given)
    {
        if (_recorder is not { } region || !TellsLines)
        {
            return null;
        }
        // One in no memory is in optimized code, whose lines aren't told.
        List<(ulong Address, byte[] Was)> places = [.. given.OfType<ICorDebugGenericValue>().Where(value => value.Type == CorElementType.VALUETYPE)
            .Select(value => (Address: value.TryGetAddress(out CORDB_ADDRESS address) is Cor.S_OK ? address.Value : 0, value.Size)).Where(place => place.Address != 0)
            .Select(place => (place.Address, BytesAt(place.Address, (int)place.Size)))];
        // A constructor fills what the evaluation itself makes.
        if (places.Count == 0 || FindModule(function.Module)?.MetadataReader.IsConstructor(function.Token) == true)
        {
            return null;
        }
        ulong collections = region.Read64(RecorderLayout.Header.Collections);
        return () =>
        {
            // One in an object may lie elsewhere once a collection ran.
            if (region.Read64(RecorderLayout.Header.Collections) != collections || places.Any(place => !BytesAt(place.Address, place.Was.Length).AsSpan().SequenceEqual(place.Was)))
            {
                SettleLines();
            }
        };
    }

    private byte[] BytesAt(ulong address, int count) => _process is ICorDebugProcess5 process ? Read(process, address, count) : [];

    /// <summary>A running call's lines up to where it stands, what follows not known.</summary>
    private List<Replayed> PartsNow(RecorderRegion region, ulong position)
    {
        try
        {
            List<Replayed> parts = RunAt(position) is var (method, run) ? Parts(region, method, run, Reads(region)) : [];
            return [.. parts.SkipLast(1), .. parts.TakeLast(1).Select(last => last with { Gap = LineGap.Untold })];
        }
        catch (Exception error) when (Failures.OfRuntime(error) || error is UnsupportedException or InvalidOperationException)
        {
            // Its lines up to here are then not known, which no evaluation fails for.
            _logger?.Invoke($"A running call's lines were not worked out before a change: {error.Message}");
            return [];
        }
    }

    /// <summary>Lets go of what was settled of calls no moment is kept of, once there is twice what the moments kept can need.</summary>
    private void LetSettledGo(RecorderRegion region)
    {
        if (_settled.Count <= _settledMost)
        {
            return;
        }
        ReadRecorded();
        HashSet<ulong> kept = [.. _threads.Values.SelectMany(thread => RecorderSlots.Open(region, (uint)thread.Thread.Id)).Select(call => call.Position),
            .. _moments.Where(each => each.Moment.Kind == MomentKind.Call).Select(each => each.Position).OfType<ulong>(), .. _codeRuns.Values.SelectMany(runs => runs).Select(run => run.Position)];
        foreach (ulong gone in _settled.Keys.Where(position => !kept.Contains(position)).ToList())
        {
            _settled.Remove(gone);
        }
        _settledMost = Math.Max(2 * MostMoments, 2 * _settled.Count);
    }

    private int _settledMost = 2 * MostMoments;

    /// <summary>The method and the run whose record is at a position; null for one not kept, or whose lines aren't recorded.</summary>
    private (RecordedMethod Method, CodeRun Run)? RunAt(ulong position)
    {
        KeptMoment? call = _moments.LastOrDefault(each => each.Moment.Kind == MomentKind.Call && each.Position == position);
        CodeRun? run = call is null ? _codeRuns.Values.SelectMany(runs => runs).LastOrDefault(each => each.Position == position) : null;
        call ??= run is null ? null : Find(_codeRuns.First(runs => runs.Value.Contains(run)).Key);
        return call is not { Copied: ({ } method, { } values, var collections) } || !TellsLinesOf(method) ? null
            : (method, run ?? new CodeRun(position, values, collections, (uint)call.Moment.ThreadId, false));
    }

    /// <summary>For a call running still, whether it stands at an instruction with the locals it was followed to: its frame's own, or for
    /// one that made another call, which its return address tells by the statement alone, a call of that; null for one that ended.</summary>
    private Func<CilInstruction, IReadOnlyList<Held>, bool>? OpenIn(RecorderRegion region, ulong position, RecordedMethod method)
    {
        foreach (ThreadInfo each in _threads.Values)
        {
            if (each.Thread is not { } thread || !RecorderSlots.Open(region, (uint)thread.Id).Any(call => call.Position == position))
            {
                continue;
            }
            int behind = RecorderSlots.Open(region, (uint)thread.Id).Count(call => call.Position != RecorderLayout.NoPosition && call.Position > position
                && FunctionOf(region, call.Function) is { } other && other.Module == method.Module && other.Code == method.Code);
            ICorDebugILFrame? frame = FramesOnStack(thread).OfType<ICorDebugILFrame>()
                .Where(on => on.Function.Token == method.Code && FindModule(on.Function.Module) == method.Module).Skip(behind).FirstOrDefault();
            if (frame is null)
            {
                return static (_, _) => false;
            }
            int ip = frame.IP.pnOffset;
            bool top = StoppedFrame(thread) is { } stopped && RangeOf(stopped) == RangeOf(frame);
            IReadOnlyList<ModuleMetadataReader.Point> points = method.Module.MetadataReader.VisibleSequencePoints(method.Code);
            int statement = points.LastOrDefault(point => point.Offset <= ip).Offset;
            // Read once for however many of a loop's turns are held against them.
            Dictionary<int, Held> holds = [];
            Held Standing(int local) => holds.TryGetValue(local, out Held held) ? held : holds[local] = AheadRun.HeldOf(TryLocalOf(frame, local));
            return (at, locals) => (top ? at.Offset == ip
                    : at.Code is ILOpCode.Call or ILOpCode.Callvirt or ILOpCode.Newobj && points.LastOrDefault(point => point.Offset <= at.Offset).Offset == statement) && locals.Index().All(local => Agrees(local.Item, Standing(local.Index)));
        }
        return null;
    }

    /// <summary>Whether a value followed is the one the frame holds, as far as both tell.</summary>
    private static bool Agrees(Held followed, Held now) => (followed.Kind, now.Kind) switch
    {
        (AheadKind.Integer or AheadKind.Long, AheadKind.Integer or AheadKind.Long) => followed.Integer == now.Integer,
        (AheadKind.Real or AheadKind.Single, AheadKind.Real or AheadKind.Single) => followed.Real.Equals(now.Real),
        (AheadKind.Null, AheadKind.Reference or AheadKind.Text) or (AheadKind.Reference or AheadKind.Text, AheadKind.Null) => false,
        _ => true,
    };

    /// <summary>Each line with the moment that came next: those the call holds, a call by the line it was made from, any other by
    /// what its code had read by then.</summary>
    private IReadOnlyList<CallLine> Ordered(int moment, RecordedMethod method, IReadOnlyList<Replayed> runs, IReadOnlyList<(int Run, int Line)> lines)
    {
        int[] next = new int[lines.Count];
        Array.Fill(next, int.MaxValue);
        IReadOnlyList<ModuleMetadataReader.Point> points = method.Module.MetadataReader.VisibleSequencePoints(method.Code);
        Dictionary<int, int> lineAt = [];
        foreach (ModuleMetadataReader.Point point in points)
        {
            lineAt[point.Offset] = point.StartLine;
        }
        ulong After(int at) => runs[lines[at].Run].Lines[lines[at].Line].After;
        int LineOf(int at) => lineAt.GetValueOrDefault(runs[lines[at].Run].Lines[lines[at].Line].Offset);
        int Calls(int at) => runs[lines[at].Run].Lines[lines[at].Line].Calls;
        int from = 0;
        int[] held = new int[lines.Count];
        foreach (KeptMoment child in _moments.Where(each => each.Parent == moment && each.Moment.Kind != MomentKind.Return && each.Position is not null))
        {
            ulong position = child.Position!.Value;
            // The first line begun once a read made after the call had been: it was made in one before.
            int until = from;
            while (until < lines.Count && After(until) < position)
            {
                until++;
            }
            int made = Math.Max(from, until - 1);
            int called = child.Moment.Kind == MomentKind.Call ? child.Moment.CalledAt ?? 0 : child.Moment.Place.Line;
            // Of those since the read before it, and the one it was read in, the first of its line with a call more to make, as a loop comes back.
            ulong before = made < lines.Count ? After(made) : 0;
            int first = made;
            while (first > from && After(first - 1) == before)
            {
                first--;
            }
            first = Math.Max(from, first - 1);
            IEnumerable<int> own = Enumerable.Range(first, Math.Max(0, Math.Min(made + 1, lines.Count) - first)).Where(at => LineOf(at) == called);
            made = own.Where(at => child.Moment.Kind != MomentKind.Call || held[at] < Calls(at)).Concat(own).FirstOrDefault(made);
            if (made < lines.Count && child.Moment.Kind == MomentKind.Call)
            {
                held[made]++;
            }
            if (made < lines.Count && next[made] == int.MaxValue)
            {
                next[made] = child.Moment.Index;
            }
            from = Math.Min(made, Math.Max(0, lines.Count - 1));
        }
        return [.. lines.Select((line, at) => new CallLine(line.Run, line.Line, next[at]))];
    }

    /// <summary>The lines of a recorded call as the client steps through them; null where none are known.</summary>
    public RecordedLines? Lines(int moment)
    {
        if (LinesOf(moment) is not { } lines)
        {
            return null;
        }
        Dictionary<int, int> placed = [];
        List<StackFrameInfo> places = [];
        List<RecordedLine> told = [];
        foreach (CallLine line in lines.Lines)
        {
            ReplayedLine came = lines.Runs[line.Run].Lines[line.Line];
            if (!placed.TryGetValue(came.Offset, out int place))
            {
                placed[came.Offset] = place = places.Count;
                places.Add(PlaceOf(lines.Method, came.Offset));
            }
            told.Add(new RecordedLine(place, came.Gap, line.Next));
        }
        Replayed last = lines.Runs[^1];
        // An async call waiting still ran to where it waits.
        return new RecordedLines(places, told, last.Gap);
    }

    private static StackFrameInfo PlaceOf(RecordedMethod method, int offset)
    {
        StackFrameInfo place = Framed(method.Place, 0);
        if (method.Module.MetadataReader.VisibleSequencePoints(method.Code).LastOrDefault(point => point.Offset <= offset) is { Document: { } document } at)
        {
            (place.Source, place.Line, place.Column, place.EndLine, place.EndColumn) = (document, at.StartLine, at.StartColumn, at.EndLine, at.EndColumn);
        }
        return place;
    }

    /// <summary>The values a call's method held as one of its lines began, by its arguments' and locals' names; <paramref name="within"/>
    /// the line, where the moment in it isn't known, but those the line sets.</summary>
    private List<VariableInfo> LineRows(Capture capture, CallLines lines, int index, bool within = false)
    {
        CallLine line = lines.Lines[index];
        Replayed run = lines.Runs[line.Run];
        ReplayedLine came = run.Lines[line.Line];
        Dictionary<int, Held> values = run.At(line.Line);
        int until = !within ? came.Changes : line.Line + 1 < run.Lines.Count ? run.Lines[line.Line + 1].Changes : run.Changes.Count;
        foreach (ReplayedChange change in run.Changes.Skip(came.Changes).Take(until - came.Changes))
        {
            values[change.Slot] = Held.Unknown;
        }
        List<VariableInfo> rows = [.. NamesAt(lines, index, values).Select(named => LineRow(capture, lines.Method.Module, named.Name, named.Type, HeldAs(lines, named, values), named.Field))];
        capture.Count += rows.Count;
        return rows;
    }

    /// <summary>A name in scope at a line: the slot its value is in, null where none is known to hold it, and its type, or the field
    /// of a state machine's or a lambda's object it is.</summary>
    private readonly record struct LineName(string Name, int? Slot, RecordedType Type, RecordedField? Field = null);

    /// <summary>The names in scope as a line began, its parameters first, then its locals: where lambdas take one, the field their
    /// object holds it in from the moment it is made, in place of the argument it was copied from.</summary>
    private List<LineName> NamesAt(CallLines lines, int index, Dictionary<int, Held> values)
    {
        CallLine line = lines.Lines[index];
        Replayed run = lines.Runs[line.Run];
        int offset = run.Lines[line.Line].Offset;
        RecordedMethod method = lines.Method;
        ModuleMetadataReader reader = method.Module.MetadataReader;
        List<LineName> names = [];
        if (method.Code == method.Token)
        {
            names.AddRange(Enumerable.Range(0, method.Names.Count).Skip(method.InClosure ? 1 : 0).Select(i => new LineName(method.Names[i], -1 - i, method.Types[i])));
        }
        IReadOnlySet<int>? inScope = run.Machine is null ? null : reader.HoistedSlotsInScope(method.Code, offset);
        foreach (RecordedField field in run.Machine?.Fields ?? [])
        {
            MadeName made = MadeName.Of(field.Declared);
            if (made.Kind == MadeKind.Link && LayoutOf(field.Type.token1) is { } layout && values.GetValueOrDefault((int)field.Token).Kind != AheadKind.Null)
            {
                // What lambdas take of an async method is known where its code reads it, not at every line.
                Taken(layout, null);
                continue;
            }
            string? name = made.Kind switch
            {
                MadeKind.None when method.Names.Contains(field.Declared ?? field.Name) => field.Declared ?? field.Name,
                MadeKind.This => "this",
                MadeKind.Variable when inScope is null || InScope(field.Declared, inScope) => made.Variable,
                _ => null,
            };
            if (name is not null && !names.Any(each => each.Name == name))
            {
                names.Add(new LineName(name, (int)field.Token, TypeOf(field), field));
            }
        }
        IReadOnlyList<RecordedType> types = RecordedTypes.Locals(reader, method.Code);
        for (int i = 0; i < types.Count; i++)
        {
            if (reader.IsClosure(types[i].Type))
            {
                Held held = values.GetValueOrDefault(i);
                if (held.Kind != AheadKind.Null && (held.More is Closure its ? its.Layout : DeclaredLayout(method.Module, types[i])) is { } layout)
                {
                    Taken(layout, held.More as Closure);
                }
            }
            else if (reader.GetLocalVariableName(method.Code, i, offset) is { } name && name is not ("HIDDEN" or "NIL") && MadeName.Of(name).Kind is MadeKind.None)
            {
                names.Add(new LineName(name, i, types[i]));
            }
        }
        return names;

        void Taken(ObjectLayout layout, Closure? closure)
        {
            foreach (RecordedField field in layout.Fields.Where(each => MadeName.Of(each.Declared).Kind is MadeKind.None))
            {
                string name = field.Declared ?? field.Name;
                names.RemoveAll(each => each.Name == name);
                names.Add(new LineName(name, closure is not null && closure.Slots.TryGetValue((int)field.Token, out int slot) ? slot : null, TypeOf(field), field));
            }
        }
    }

    /// <summary>The value a name's slot holds; an async method's parameter, known in its state machine by its place alone, by what the
    /// call was recorded with of it.</summary>
    private static Held HeldAs(CallLines lines, LineName named, Dictionary<int, Held> values)
    {
        Held held = named.Slot is int slot ? values.GetValueOrDefault(slot) : Held.Unknown;
        return named.Slot >= 0x0400_0000 && held.More is ObjectCopy { Bytes.Length: 0 } place && lines.Method.Names.ToList().IndexOf(named.Name) is >= 0 and int given && given < lines.Given.Count
            && lines.Given[given] is { Kind: RecorderLayout.ValueKind.Object, Address: ulong address } recorded && lines.Collections == place.Collections && address == place.Address
                ? held with { More = new ObjectCopy(address, recorded.Bytes, lines.Collections) } : held;
    }

    private RecordedType TypeOf(RecordedField field) => new(FieldTypeName(field), field.Kind);

    /// <summary>A value as it was as a line began: a number, a string, a struct whole; an object by its type, what never changes of it
    /// below; any other said not recorded.</summary>
    private VariableInfo LineRow(Capture capture, ModuleInfo module, string name, RecordedType type, Held value, RecordedField? field = null)
    {
        try
        {
            switch (value.Kind)
            {
                case AheadKind.Null:
                    return Row(name, "null", type.Name);
                case AheadKind.Text:
                    return Row(name, SymbolDisplay.FormatLiteral(value.Text!, quote: true), "string");
                case AheadKind.Integer or AheadKind.Long:
                {
                    byte[] bytes = BitConverter.GetBytes(value.Integer);
                    // The runtime gives an enum's field its number's kind, its type the enum.
                    if (field is { Type.token1: not 0 } && PrimitiveFieldText(field, bytes, 0) is { } named)
                    {
                        return Row(name, named, FieldTypeName(field));
                    }
                    return type.Element == CorElementType.VALUETYPE && type.Type.IsNil == false && DeclaredLayout(module, type) is { } layout && ValueText(layout, bytes) is { } text
                        ? Row(name, text, layout.Name) : BytesRow(capture, module, name, type, bytes, false);
                }
                case AheadKind.Single:
                    return BytesRow(capture, module, name, type, BitConverter.GetBytes((float)value.Real), false);
                case AheadKind.Real:
                    return BytesRow(capture, module, name, type, BitConverter.GetBytes(value.Real), false);
                case AheadKind.Struct when value.More is Block block && block.Whole(block.Bytes.Length):
                    return ValueRow(capture, name, block.Layout, block.Bytes, block.Collections == CollectionsNow);
                case AheadKind.Reference when value.More is ObjectCopy { Bytes.Length: >= 8 } copy:
                    return CopyRow(capture, name, type, copy);
                case AheadKind.Reference when value.More is ObjectCopy place && Lying(place) is { } still:
                    return CopyRow(capture, name, type, still);
                case AheadKind.Reference when type.Name is not ("string" or "object"):
                    return Row(name, TypeAlone(type.Name), type.Name);
            }
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke($"The value {name} had at a recorded line was not read: {error.Message}");
        }
        return NotRead(name, type.Name, DebuggerWords.RecordedNotAtLine);
    }

    /// <summary>An object by its copy, which may be older than the line: a string, a box, and one nothing changes once it is made, whole;
    /// an array's length; any other's type, and its fields that never change.</summary>
    private VariableInfo CopyRow(Capture capture, string name, RecordedType type, ObjectCopy copy)
    {
        bool fresh = copy.Collections == CollectionsNow;
        RingValue value = new(RecorderLayout.ValueKind.Object, copy.Cut ? RecorderLayout.ValueFlags.Cut : RecorderLayout.ValueFlags.None, copy.Address, copy.Bytes);
        if (RecordedLayoutOf(copy.Bytes) is not { } layout || layout.Boxed is not null || layout.Element == CorElementType.STRING || layout.Fields.Count > 0 && layout.Fields.All(field => field.Fixed))
        {
            return ObjectRow(capture, name, type, value, fresh);
        }
        if (layout.Element is CorElementType.SZARRAY or CorElementType.ARRAY)
        {
            return Row(name, ArrayText(layout, copy.Bytes), layout.Name);
        }
        List<VariableInfo> rows = [.. layout.Fields.Where(field => field.Shown).Select(field => field.Fixed ? FieldRow(capture, field.Name, field, copy.Bytes, fresh)
            : NotRead(field.Name, FieldTypeName(field), DebuggerWords.RecordedMayHaveChanged))];
        capture.Count += rows.Count;
        return Row(name, TypeAlone(layout.Name), layout.Name, rows.Count == 0 ? 0 : capture.Add(rows));
    }

    /// <summary>An object known by its place alone, read where it lies still, no collection begun since: a string or an array, whose
    /// characters or length never change; null for any other, whose fields may have been set since.</summary>
    private ObjectCopy? Lying(ObjectCopy place) =>
        place.Collections == CollectionsNow && _process is ICorDebugProcess5 heap && TableAt(place.Address) is { Element: CorElementType.STRING or CorElementType.SZARRAY or CorElementType.ARRAY }
            && Read(heap, place.Address, RecordedObjectBytes) is { Length: >= 8 } bytes ? new ObjectCopy(place.Address, bytes, place.Collections) : null;

    /// <summary>How many collections the program has begun.</summary>
    private uint CollectionsNow => (uint)(_recorder?.Read64(RecorderLayout.Header.Collections) ?? 0);

    /// <summary>The line of a call a moment it holds came in, where that is the line it is said to be made at; null where none is known
    /// to be it.</summary>
    private int? LineHolding(CallLines lines, KeptMoment held, int line)
    {
        int found = -1;
        for (int at = 0; at < lines.Lines.Count; at++)
        {
            if (lines.Lines[at].Next <= held.Moment.Index)
            {
                found = at;
            }
        }
        return found >= 0 && PlaceOf(lines.Method, lines.Runs[lines.Lines[found].Run].Lines[lines.Lines[found].Line].Offset).Line == line ? found : null;
    }
}
