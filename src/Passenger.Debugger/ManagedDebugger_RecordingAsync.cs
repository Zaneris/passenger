using System.Buffers.Binary;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Models.Response;
using Passenger.Debugger.Recorder;

namespace Passenger.Debugger;

/// <summary>A recording's async methods and iterators: the call is the method the person wrote, its arguments as given; its
/// code runs in its state machine's MoveNext, each run of which the recorder records as no call (<see cref="RecorderLayout.RecordKind.Resumed"/>
/// and <see cref="RecorderLayout.RecordKind.Suspended"/>, with a copy of the state machine). A run is the call's where it
/// is first run inside the call, and later where its state machine is the call's: by its address, or where a collection
/// moved it, the one of the method's calls the collection left unplaced. What a run calls stands one deeper than the call,
/// in the call's run; a run that completes keeps the call's return with the value its builder's task holds, an
/// iterator's run that yields keeps the item at the yield's line.</summary>
public partial class ManagedDebugger
{
    /// <summary>A call of an async method being followed: its moment, depth and run, its method, and where its state machine
    /// lay as last heard, with the collections begun by then.</summary>
    private sealed class AsyncRun(int? call, int callDepth, int flow, RecordedMethod kickoff, ModuleMetadataReader.AsyncMethod? method)
    {
        public int? Call { get; } = call;
        public int CallDepth { get; } = callDepth;
        public int Flow { get; } = flow;
        public RecordedMethod Kickoff { get; } = kickoff;
        /// <summary>Its state machine's method; null for a runtime-async method's, which has none.</summary>
        public ModuleMetadataReader.AsyncMethod? Method { get; } = method;
        public ulong Machine { get; set; }
        public uint Collections { get; set; }

        /// <summary>Whether its return has been kept: a run that completed it inside another of its runs (an async iterator's
        /// consumer going on inside its yield) leaves the outer run done too.</summary>
        public bool Completed { get; set; }
    }

    /// <summary>The async calls followed, by where their state machines lie.</summary>
    private readonly Dictionary<ulong, AsyncRun> _asyncRuns = [];

    /// <summary>The runs going on on each OS thread, the newest last, each with the depth its records begin at.</summary>
    private readonly Dictionary<uint, List<(AsyncRun Run, int Base)>> _runsOn = [];

    /// <summary>The iterators called and not yet run, by the state machine their call returned: their call's moment,
    /// depth and run.</summary>
    private readonly Dictionary<ulong, (int Call, (int Depth, int Flow) At, RecordedMethod Kickoff)> _iterators = [];

    /// <summary>Each module's async methods by their MoveNext, read once.</summary>
    private readonly Dictionary<ModuleInfo, Dictionary<int, ModuleMetadataReader.AsyncMethod>> _asyncMethods = new(ReferenceEqualityComparer.Instance);

    /// <summary>The most async calls a recording follows, the oldest let go past them.</summary>
    private const int MostAsyncRuns = 1_000;

    /// <summary>Where a record stands: in the newest run going on on its thread, from its base depth, or in none.</summary>
    private readonly record struct Context(AsyncRun? Run, int Base)
    {
        /// <summary>A record's depth in the recording: one deeper than the run's call for each level past its base.</summary>
        public int DepthOf(int raw) => Run is { } run && raw >= Base ? run.CallDepth + 1 + raw - Base : raw;

        /// <summary>The run a record is in: the run's, else its thread's own.</summary>
        public int FlowOf(uint thread) => Run?.Flow ?? (int)thread;

        /// <summary>Whether a call record is made straight from the run's own code.</summary>
        public bool Inside(RingRecord record) => Run is not null && record.Depth == Base;
    }

    private Context ContextOf(RingRecord record) => ContextOf(record.Thread, record.Depth);

    /// <summary>Where a moment at <paramref name="depth"/> on <paramref name="thread"/>, as its recorder counts it, stands.</summary>
    private Context ContextOf(uint thread, int depth) =>
        _runsOn.TryGetValue(thread, out List<(AsyncRun Run, int Base)>? runs) && runs.Count > 0 && depth >= runs[^1].Base ? new(runs[^1].Run, runs[^1].Base) : default;

    /// <summary>The async method whose MoveNext a hooked function is; null for another.</summary>
    private (RecordedMethod Kickoff, ModuleMetadataReader.AsyncMethod Method)? AsyncOf(RecorderRegion region, uint index)
    {
        if (FunctionEntry(region, index) is not long entry)
        {
            return null;
        }
        int token = (int)region.Read32(entry + RecorderLayout.Function.Token);
        if (PlannedModuleOf(region, entry) is not { } module)
        {
            return null;
        }
        if (!_asyncMethods.TryGetValue(module, out Dictionary<int, ModuleMetadataReader.AsyncMethod>? methods))
        {
            _asyncMethods[module] = methods = module.MetadataReader.RecordedAsyncMethods().ToDictionary(method => method.MoveNext);
        }
        return methods.TryGetValue(token, out ModuleMetadataReader.AsyncMethod? method) ? (MethodRecorded(module, method.Kickoff), method) : null;
    }

    /// <summary>A state machine's run begun: the call it is a run of found (the one it runs inside, as its first run does; the
    /// one its state machine is; else the one of its method a collection left unplaced), and the run followed on its thread.</summary>
    private void Resumed(RecorderRegion region, RingRecord record, List<(ulong Position, uint Function)> depths, Context context)
    {
        if (AsyncOf(region, record.Function) is not { } async)
        {
            return;
        }
        AsyncRun? run = _asyncRuns.GetValueOrDefault(record.Link);
        if (run is null && record.Depth > 0 && record.Depth - 1 < depths.Count && depths[record.Depth - 1] is var called
            && FunctionOf(region, called.Function) is { } kickoff && kickoff == async.Kickoff)
        {
            run = new AsyncRun(_callMoments.TryGetValue(called.Position, out int moment) ? moment : null, context.DepthOf(record.Depth - 1), context.FlowOf(record.Thread),
                async.Kickoff, async.Method);
        }
        if (run is null && _iterators.Remove(record.Link, out (int Call, (int Depth, int Flow) At, RecordedMethod Kickoff) iterated) && iterated.Kickoff == async.Kickoff)
        {
            run = new AsyncRun(iterated.Call, iterated.At.Depth, iterated.At.Flow, async.Kickoff, async.Method);
        }
        if (run is null && _asyncRuns.Values.Where(open => open.Method == async.Method && open.Collections != record.Collections).ToList() is [var moved])
        {
            _asyncRuns.Remove(moved.Machine);
            run = moved;
        }
        if (run is null)
        {
            return;
        }
        if (run.Call is int of)
        {
            KeepRun(of, new CodeRun(record.Position, record.Values(region), record.Collections, record.Thread, true));
        }
        (run.Machine, run.Collections) = (record.Link, record.Collections);
        _asyncRuns[record.Link] = run;
        if (_asyncRuns.Count > MostAsyncRuns)
        {
            _asyncRuns.Remove(_asyncRuns.Keys.First());
        }
        if (_iterators.Count > MostAsyncRuns)
        {
            _iterators.Remove(_iterators.Keys.First());
        }
        if (!_runsOn.TryGetValue(record.Thread, out List<(AsyncRun Run, int Base)>? runs))
        {
            _runsOn[record.Thread] = runs = [];
        }
        // Begun inside another of its runs (a consumer going on inside the yield that gave its item): that yield, gone by its end.
        if (runs.Any(each => each.Run == run) && record.Values(region) is [{ Bytes.Length: >= 8 } machine, ..] && StateOf(machine.Bytes) is ({ } layout, int now)
            && run.Method?.YieldedAt is { } yields && yields.TryGetValue(now, out int offset) && FieldNamed(layout, ModuleMetadataReader.YieldedFields) is { } current)
        {
            KeepYielded(run, record, machine.Bytes, current, offset, RecorderClock.Of(region, _holds), record.Collections == (uint)region.Read64(RecorderLayout.Header.Collections));
        }
        runs.Add((run, record.Depth));
    }

    /// <summary>An async call whose task, completing, ran what awaited it inside its run, whose end comes only after: its
    /// return kept as that continuation begins, before what it did, by the run's state machine at its end later in
    /// <paramref name="records"/> (unless its own code ran after the continuation: it completed later), else, the program
    /// stopped inside the continuation, as it is now.</summary>
    private void CompletedInline(RecorderRegion region, List<RingRecord> records, int at, bool kept, RecorderClock clock, uint collections)
    {
        RingRecord resumed = records[at];
        if (!_runsOn.TryGetValue(resumed.Thread, out List<(AsyncRun Run, int Base)>? runs) || runs.Count == 0)
        {
            return;
        }
        (AsyncRun open, int basis) = runs[^1];
        // A continuation stands straight in the completing run; a first run of a method it called stands inside that call.
        if (open.Completed || open.Method is null or { PlainIterator: true } || open.Machine == resumed.Link || resumed.Depth != basis)
        {
            return;
        }
        // What a completing task runs inline is what awaited it: the run its call was made in, never one it called itself.
        if (_asyncRuns.GetValueOrDefault(resumed.Link) is not { Call: int awaiting } || open.Call is not int called || Find(called)?.Parent != awaiting)
        {
            return;
        }
        HashSet<ulong> nested = [resumed.Link];
        // Its own state machine run again inside the continuation (an iterator's next item): it handed an item, completing nothing.
        int again = 0;
        bool ranAgain = false;
        for (int i = at + 1; i < records.Count; i++)
        {
            RingRecord next = records[i];
            if (next.Thread != resumed.Thread)
            {
                continue;
            }
            if (next.Kind == RecorderLayout.RecordKind.Resumed && next.Link == open.Machine)
            {
                again++;
                ranAgain = true;
                continue;
            }
            if (next.Kind == RecorderLayout.RecordKind.Suspended && next.Link == open.Machine && again > 0)
            {
                again--;
                continue;
            }
            if (next.Kind == RecorderLayout.RecordKind.Suspended && next.Link == open.Machine)
            {
                IReadOnlyList<RingValue> values = next.Values(region);
                if (!ranAgain && values is [{ Bytes.Length: >= 8 } machine, ..] && StateOf(machine.Bytes) is (_, ModuleMetadataReader.AsyncDone))
                {
                    Complete(open, resumed, values.Count > 1 ? values[1] : null, kept, clock, next.Collections == collections);
                }
                return;
            }
            if (next.Kind == RecorderLayout.RecordKind.Resumed)
            {
                nested.Add(next.Link);
            }
            else if (next.Kind == RecorderLayout.RecordKind.Suspended)
            {
                nested.Remove(next.Link);
            }
            else if (next.Kind == RecorderLayout.RecordKind.Call && nested.Count == 0 && again == 0 && next.Depth == basis)
            {
                // The completing run's own code went on after the continuation: it completed later.
                return;
            }
        }
        if (!ranAgain && _process is ICorDebugProcess5 heap && Read(heap, open.Machine, 2 * (int)region.Read32(RecorderLayout.Header.ObjectBytes)) is { Length: >= 8 } now
            && StateOf(now) is ({ } layout, ModuleMetadataReader.AsyncDone))
        {
            RingValue? task = FieldNamed(layout, ModuleMetadataReader.BuilderFields) is { } builder && builder.Offset + 8 <= now.Length
                && BinaryPrimitives.ReadUInt64LittleEndian(now.AsSpan((int)builder.Offset)) is var address and not 0
                ? new RingValue(RecorderLayout.ValueKind.Object, RecorderLayout.ValueFlags.None, address, Read(heap, address, (int)region.Read32(RecorderLayout.Header.ObjectBytes)))
                : null;
            Complete(open, resumed, task, kept, clock, fresh: true);
        }
    }

    /// <summary>An async call completed, heard at <paramref name="record"/>: no longer followed, its return kept where
    /// <paramref name="kept"/> with the value <paramref name="task"/> holds.</summary>
    private void Complete(AsyncRun run, RingRecord record, RingValue? task, bool kept, RecorderClock clock, bool fresh)
    {
        _asyncRuns.Remove(run.Machine);
        run.Completed = true;
        if (kept)
        {
            KeepCompleted(run, record, task, clock, fresh);
        }
    }

    /// <summary>A state machine's layout and state from a copy of it; null where its layout or state field is not read.</summary>
    private (ObjectLayout Layout, int State)? StateOf(byte[] machine) =>
        RecordedLayoutOf(machine) is { } layout && FieldNamed(layout, ModuleMetadataReader.StateFields) is { Kind: CorElementType.I4 } state
            && state.Offset + 4 <= machine.Length
            ? (layout, BinaryPrimitives.ReadInt32LittleEndian(machine.AsSpan((int)state.Offset)))
            : null;

    /// <summary>A state machine's run ended: done, the call's return kept; at an iterator's yield, its item; at an
    /// await, nothing but where its state machine lies.</summary>
    private void Suspended(RecorderRegion region, RingRecord record, bool kept, RecorderClock clock, uint collections)
    {
        if (!_runsOn.TryGetValue(record.Thread, out List<(AsyncRun Run, int Base)>? runs) || runs.FindLastIndex(each => each.Run.Machine == record.Link) is not (>= 0 and int at))
        {
            return;
        }
        AsyncRun run = runs[at].Run;
        runs.RemoveRange(at, runs.Count - at);
        IReadOnlyList<RingValue> values = record.Values(region);
        // Copied where a collection during the run moved it; uncopied, it stands as it was, which a later collection moves.
        if (values is [{ Kind: RecorderLayout.ValueKind.Object, Address: ulong lies and not 0 }, ..])
        {
            run.Collections = record.Collections;
            if (lies != run.Machine && _asyncRuns.Remove(run.Machine))
            {
                _asyncRuns[lies] = run;
            }
            run.Machine = lies;
        }
        if (run.Completed || values is not [{ Kind: RecorderLayout.ValueKind.Object, Bytes.Length: >= 8 } machine, ..] || StateOf(machine.Bytes) is not ({ } layout, int now))
        {
            return;
        }
        bool fresh = record.Collections == collections;
        if (now == (run.Method?.Done ?? ModuleMetadataReader.AsyncDone))
        {
            Complete(run, record, values.Count > 1 ? values[1] : null, kept, clock, fresh);
        }
        else if (kept && run.Method?.YieldedAt is { } yields && yields.TryGetValue(now, out int offset) && FieldNamed(layout, ModuleMetadataReader.YieldedFields) is { } current)
        {
            KeepYielded(run, record, machine.Bytes, current, offset, clock, fresh);
        }
    }

    /// <summary>An async call completed: its return kept with the value its task holds (none for a task of no value, nor
    /// for one an exception ended), at its last line, beside its arguments as they were at its call.</summary>
    private void KeepCompleted(AsyncRun run, RingRecord record, RingValue? task, RecorderClock clock, bool fresh)
    {
        KeptMoment? called = run.Call is int call ? Find(call) : null;
        Capture capture = NewRecordingCapture(called?.Values, record.Thread);
        Core.Words name = DebuggerWords.ReturnedRow(run.Kickoff.Label);
        List<VariableInfo> returned = [];
        if (task is { Bytes.Length: >= 8 } held && RecordedLayoutOf(held.Bytes) is { } taskLayout)
        {
            // A task an exception or a cancellation ended ran to no completion, and returned nothing.
            if (FieldNamed(taskLayout, "m_stateFlags") is { } flags && flags.Offset + 4 <= held.Bytes.Length
                && (BinaryPrimitives.ReadInt32LittleEndian(held.Bytes.AsSpan((int)flags.Offset)) & RanToCompletion) == 0)
            {
                return;
            }
            if (run.Method?.Result is not null && FieldNamed(taskLayout, "m_result") is { } result)
            {
                returned.Add(FieldRow(capture, name.English, result, held.Bytes, fresh));
                capture.Count++;
            }
        }
        KeepReturned(run.Kickoff, record, called, capture, name, returned, run.CallDepth, run.Flow, clock);
    }

    /// <summary>Task's flag of a task run to its completion.</summary>
    private const int RanToCompletion = 0x0100_0000;

    /// <summary>An iterator's yield: the item its state machine holds, at the yield's line, beside the call's arguments.</summary>
    private void KeepYielded(AsyncRun run, RingRecord record, byte[] machine, RecordedField current, int offset, RecorderClock clock, bool fresh)
    {
        KeptMoment? called = run.Call is int call ? Find(call) : null;
        Capture capture = NewRecordingCapture(called?.Values, record.Thread);
        Core.Words name = DebuggerWords.YieldedRow(run.Kickoff.Label);
        List<VariableInfo> yielded = [FieldRow(capture, name.English, current, machine, fresh)];
        capture.Count++;
        NameRows(yielded, 0, name);
        IReadOnlyList<VariableInfo> top = [.. yielded, .. called?.TopRows ?? []];
        int topReference = capture.Add(top);
        StackFrameInfo place = Framed(run.Kickoff.End, 0);
        if (run.Method is { } stateMachine && run.Kickoff.Module.MetadataReader.VisibleSequencePoints(stateMachine.MoveNext).LastOrDefault(at => at.Offset <= offset) is { Document: { } document } at)
        {
            (place.Source, place.Line, place.Column, place.EndLine, place.EndColumn) = (document, at.StartLine, at.StartColumn, at.EndLine, at.EndColumn);
        }
        Keep(new KeptMoment(new RecordedMoment(_momentsRecorded + 1, MomentKind.Return, (int)record.Thread, clock.At(record.Time), place, run.CallDepth,
            DebuggerWords.MomentYieldedValue(run.Kickoff.Label, Cut(yielded[0].Value))), ThreadNameOf((int)record.Thread), called?.Callers ?? [], called?.Parent, capture.Values,
            topReference, top, capture.Said, run.Flow) { Share = record.Function });
    }

    /// <summary>The run a stopped thread is in and how many recorded calls it stands in: the async call whose run goes on on
    /// it, one deeper than that call for each level past the run's base; else its own run, as its recorder's slot holds its
    /// open calls; in none where nothing records.</summary>
    private (int Flow, int Depth) RunOf(int threadId)
    {
        if (_recorder is not { } region || (region.State & RecorderLayout.States.Loaded) == 0)
        {
            return (threadId, 0);
        }
        int depth = RecorderSlots.Open(region, (uint)threadId) is [.., var newest] ? newest.Depth + (newest.Recorded ? 1 : 0) : 0;
        return _runsOn.TryGetValue((uint)threadId, out List<(AsyncRun Run, int Base)>? runs) && runs.Count > 0 && depth >= runs[^1].Base
            ? (runs[^1].Run.Flow, runs[^1].Run.CallDepth + 1 + depth - runs[^1].Base)
            : (threadId, depth);
    }
}
