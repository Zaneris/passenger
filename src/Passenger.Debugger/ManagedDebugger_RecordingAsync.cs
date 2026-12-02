using System.Buffers.Binary;
using Passenger.Dap;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Models.Response;
using Passenger.Debugger.Recorder;

namespace Passenger.Debugger;

/// <summary>A recording's async methods: the call is the method the person wrote, its arguments as given; its code runs in its
/// state machine's MoveNext, each run of which the recorder records as no call (<see cref="RecorderLayout.RecordKind.Resumed"/>
/// and <see cref="RecorderLayout.RecordKind.Suspended"/>, with a copy of the state machine). A run is the call's where it
/// is first run inside the call, and later where its state machine is the call's: by its address, or where a collection
/// moved it, the one of the method's calls the collection left unplaced. What a run calls stands one deeper than the call,
/// in the call's run; a run that completes keeps the call's return with the value its builder's task holds, an async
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

    /// <summary>The async iterators called and not yet run, by the state machine their call returned: their call's moment,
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

    private Context ContextOf(RingRecord record) =>
        _runsOn.TryGetValue(record.Thread, out List<(AsyncRun Run, int Base)>? runs) && runs.Count > 0 && record.Depth >= runs[^1].Base ? new(runs[^1].Run, runs[^1].Base) : default;

    /// <summary>The async method whose MoveNext a hooked function is; null for another.</summary>
    private (RecordedMethod Kickoff, ModuleMetadataReader.AsyncMethod Method)? AsyncOf(RecorderRegion region, uint index)
    {
        long entry = (long)region.Read64(RecorderLayout.Header.FunctionsOffset) + index * (long)RecorderLayout.Function.Size;
        ulong imageBase = region.Read64(entry + RecorderLayout.Function.ModuleBase);
        int token = (int)region.Read32(entry + RecorderLayout.Function.Token);
        if (_modules.Values.FirstOrDefault(m => m.Module.BaseAddress.Value == imageBase && m.IsUserCode) is not { } module)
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
            && run.Method?.YieldedAt is { } yields && yields.TryGetValue(now, out int offset) && FieldNamed(layout, ModuleMetadataReader.YieldedField) is { } current)
        {
            KeepYielded(run, record, machine.Bytes, current, offset, RecorderClock.Of(region), record.Collections == (uint)region.Read64(RecorderLayout.Header.Collections));
        }
        runs.Add((run, record.Depth));
    }

    /// <summary>A state machine's layout and state from a copy of it; null where its layout or state field is not read.</summary>
    private (ObjectLayout Layout, int State)? StateOf(byte[] machine) =>
        LayoutOf(BinaryPrimitives.ReadUInt64LittleEndian(machine)) is { } layout && FieldNamed(layout, ModuleMetadataReader.StateField) is { Kind: CorElementType.I4 } state
            && state.Offset + 4 <= machine.Length
            ? (layout, BinaryPrimitives.ReadInt32LittleEndian(machine.AsSpan((int)state.Offset)))
            : null;

    /// <summary>A state machine's run ended: done, the call's return kept; at an async iterator's yield, its item; at an
    /// await, nothing but where its state machine lies.</summary>
    private void Suspended(RecorderRegion region, RingRecord record, bool kept, RecorderClock clock, uint collections)
    {
        if (!_runsOn.TryGetValue(record.Thread, out List<(AsyncRun Run, int Base)>? runs) || runs.FindLastIndex(each => each.Run.Machine == record.Link) is not (>= 0 and int at))
        {
            return;
        }
        AsyncRun run = runs[at].Run;
        runs.RemoveRange(at, runs.Count - at);
        run.Collections = record.Collections;
        IReadOnlyList<RingValue> values = record.Values(region);
        if (run.Completed || values is not [{ Kind: RecorderLayout.ValueKind.Object, Bytes.Length: >= 8 } machine, ..] || StateOf(machine.Bytes) is not ({ } layout, int now))
        {
            return;
        }
        bool fresh = record.Collections == collections;
        if (now == -2)
        {
            _asyncRuns.Remove(run.Machine);
            run.Completed = true;
            if (kept)
            {
                KeepCompleted(run, record, values.Count > 1 ? values[1] : null, clock, fresh);
            }
        }
        else if (kept && run.Method?.YieldedAt is { } yields && yields.TryGetValue(now, out int offset) && FieldNamed(layout, ModuleMetadataReader.YieldedField) is { } current)
        {
            KeepYielded(run, record, machine.Bytes, current, offset, clock, fresh);
        }
    }

    /// <summary>An async call completed: its return kept with the value its task holds (none for a task of no value, nor
    /// for one an exception ended), at its last line, beside its arguments as they were at its call.</summary>
    private void KeepCompleted(AsyncRun run, RingRecord record, RingValue? task, RecorderClock clock, bool fresh)
    {
        KeptMoment? called = run.Call is int call ? Find(call) : null;
        Capture capture = NewRecordingCapture(called?.Values);
        Core.Words name = DebuggerWords.ReturnedRow(run.Kickoff.Label);
        List<VariableInfo> returned = [];
        if (task is { Bytes.Length: >= 8 } held && LayoutOf(BinaryPrimitives.ReadUInt64LittleEndian(held.Bytes)) is { } taskLayout)
        {
            // A task an exception or a cancellation ended ran to no completion, and returned nothing.
            if (FieldNamed(taskLayout, "m_stateFlags") is { } flags && flags.Offset + 4 <= held.Bytes.Length
                && (BinaryPrimitives.ReadInt32LittleEndian(held.Bytes.AsSpan((int)flags.Offset)) & RanToCompletion) == 0)
            {
                return;
            }
            if (run.Method?.Result is not null && FieldNamed(taskLayout, "m_result") is { } result)
            {
                returned.Add(FieldRow(name.English, result, held.Bytes, fresh));
                capture.Count++;
            }
        }
        NameRows(returned, 0, name);
        IReadOnlyList<VariableInfo> top = [.. returned, .. called?.TopRows ?? []];
        int topReference = capture.Add(top);
        Core.Words said = returned.Count > 0 ? DebuggerWords.MomentReturnedValue(run.Kickoff.Label, Cut(returned[0].Value)) : DebuggerWords.MomentReturned(run.Kickoff.Label);
        Keep(new KeptMoment(new RecordedMoment(_momentsRecorded + 1, MomentKind.Return, (int)record.Thread, clock.At(record.Time), Framed(run.Kickoff.End, 0), run.CallDepth, said),
            ThreadNameOf((int)record.Thread), called?.Callers ?? [], called?.Parent, capture.Values, topReference, top, capture.Said, run.Flow));
    }

    /// <summary>Task's flag of a task run to its completion.</summary>
    private const int RanToCompletion = 0x0100_0000;

    /// <summary>An async iterator's yield: the item its state machine holds, at the yield's line, beside the call's arguments.</summary>
    private void KeepYielded(AsyncRun run, RingRecord record, byte[] machine, RecordedField current, int offset, RecorderClock clock, bool fresh)
    {
        KeptMoment? called = run.Call is int call ? Find(call) : null;
        Capture capture = NewRecordingCapture(called?.Values);
        Core.Words name = DebuggerWords.YieldedRow(run.Kickoff.Label);
        List<VariableInfo> yielded = [FieldRow(name.English, current, machine, fresh)];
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
            topReference, top, capture.Said, run.Flow));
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
