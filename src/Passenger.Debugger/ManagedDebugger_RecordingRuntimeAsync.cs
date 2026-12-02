using System.Buffers.Binary;
using Passenger.Dap;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Models.Response;
using Passenger.Debugger.Recorder;

namespace Passenger.Debugger;

/// <summary>A recording's runtime-async methods (.NET 11), which have no state machine: a method is two functions, a thunk
/// that callers awaiting nothing call, which calls the method's async variant at once, and that variant, which async
/// callers call. A variant that suspends leaves with no return; the runtime resumes it later, on whichever thread, entering
/// it again with the continuation it suspended into before its own arguments, null on a call. So a call is the thunk's,
/// or the variant's where no thunk called it; a resumption is the call whose continuation it is (the same object each time
/// it suspends), or, at its first, the call of the method resumed none yet whose arguments its continuation keeps, else
/// the oldest; and the variant's return, its value, is the call's.</summary>
public partial class ManagedDebugger
{
    /// <summary>A runtime-async call not yet returned: its moment, depth and run, its method, its arguments' bytes as recorded,
    /// and the continuation it last went on from (0 before it has).</summary>
    private sealed class RuntimeAsyncCall(int? moment, int depth, int flow, RecordedMethod method, IReadOnlyList<RingValue> arguments)
    {
        public int? Moment { get; } = moment;
        public int Depth { get; } = depth;
        public int Flow { get; } = flow;
        public RecordedMethod Method { get; } = method;
        public IReadOnlyList<RingValue> Arguments { get; } = arguments;
        public ulong Continuation { get; set; }
    }

    /// <summary>Each runtime-async call by the positions of its records (its thunk's, its variant's, each resumption's).</summary>
    private readonly Dictionary<ulong, RuntimeAsyncCall> _runtimeAsyncAt = [];

    /// <summary>The runtime-async calls not yet returned, the oldest first.</summary>
    private readonly List<RuntimeAsyncCall> _runtimeAsyncOpen = [];

    /// <summary>The functions known to be thunks, by their index.</summary>
    private readonly HashSet<uint> _thunks = [];

    /// <summary>Takes a call record of a runtime-async method: its call's moment where it is one, its resumption followed as
    /// a run of the call; false for a call of any other method.</summary>
    private bool TookRuntimeAsyncCall(RecorderRegion region, List<RingRecord> records, int at, (ulong Position, uint Function)? parent, Context context, RecorderClock clock,
        uint collections, bool kept)
    {
        RingRecord record = records[at];
        if (FunctionOf(region, record.Function) is not { } method || !method.Module.MetadataReader.IsRuntimeAsync(method.Token))
        {
            return false;
        }
        IReadOnlyList<RingValue> values = record.Values(region);
        IReadOnlyList<RingValue> arguments = [.. values.Take(method.Names.Count)];
        if (_thunks.Contains(record.Function) || NextOn(records, at) is { Kind: RecorderLayout.RecordKind.Call } next && next.Depth == record.Depth + 1
            && next.Function != record.Function && FunctionOf(region, next.Function) == method)
        {
            _thunks.Add(record.Function);
            return Opened(record, method, arguments, parent, context, clock, collections, kept);
        }
        // The variant its thunk calls at once: the thunk's call is the call.
        if (parent is { } up && _thunks.Contains(up.Function) && _runtimeAsyncAt.TryGetValue(up.Position, out RuntimeAsyncCall? thunked) && thunked.Method == method)
        {
            _runtimeAsyncAt[record.Position] = thunked;
            return true;
        }
        bool hidden = (record.Flags & RecorderLayout.RecordFlags.Hidden) != 0 && values.Count > method.Names.Count;
        ulong continuation = hidden && values[method.Names.Count].Bytes is { Length: 8 } bytes ? BinaryPrimitives.ReadUInt64LittleEndian(bytes) : 0;
        if (continuation == 0)
        {
            return Opened(record, method, arguments, parent, context, clock, collections, kept);
        }
        RingValue? copy = values.Count > method.Names.Count + 1 ? values[method.Names.Count + 1] : null;
        if ((_runtimeAsyncOpen.FirstOrDefault(each => each.Method == method && each.Continuation == continuation) ?? FirstResumed(method, copy)) is not { } call)
        {
            return true;
        }
        call.Continuation = continuation;
        _runtimeAsyncAt[record.Position] = call;
        // What the resumed variant calls stands one deeper than its call, in the call's run.
        if (!_runsOn.TryGetValue(record.Thread, out List<(AsyncRun Run, int Base)>? runs))
        {
            _runsOn[record.Thread] = runs = [];
        }
        runs.RemoveAll(each => each.Base > record.Depth);
        runs.Add((new AsyncRun(call.Moment, call.Depth, call.Flow, method, null), record.Depth + 1));
        return true;
    }

    /// <summary>A runtime-async call begun: its moment as any call's, and it followed until its variant returns.</summary>
    private bool Opened(RingRecord record, RecordedMethod method, IReadOnlyList<RingValue> arguments, (ulong Position, uint Function)? parent, Context context, RecorderClock clock,
        uint collections, bool kept)
    {
        if (kept)
        {
            KeepCall(_recorder!, record, parent, context, clock, collections);
        }
        RuntimeAsyncCall call = new(_callMoments.TryGetValue(record.Position, out int moment) ? moment : null, context.DepthOf(record.Depth), context.FlowOf(record.Thread), method,
            arguments);
        _runtimeAsyncAt[record.Position] = call;
        _runtimeAsyncOpen.Add(call);
        if (_runtimeAsyncOpen.Count > MostAsyncRuns)
        {
            _runtimeAsyncOpen.RemoveAt(0);
        }
        return true;
    }

    /// <summary>The call of a method a first resumption goes on: of those resumed none yet, the one whose arguments' bytes
    /// the continuation keeps (past its own fields), else the oldest; null for none.</summary>
    private RuntimeAsyncCall? FirstResumed(RecordedMethod method, RingValue? continuation)
    {
        List<RuntimeAsyncCall> waiting = [.. _runtimeAsyncOpen.Where(call => call.Method == method && call.Continuation == 0)];
        if (waiting.Count <= 1 || continuation is not { Bytes.Length: > ContinuationFields } kept)
        {
            return waiting.FirstOrDefault();
        }
        byte[] data = kept.Bytes[ContinuationFields..];
        List<(RuntimeAsyncCall Call, int Found)> scored = [.. waiting.Select(call => (call, call.Arguments.Count(argument => argument.Bytes is { Length: >= 4 } bytes
            && bytes.Any(b => b != 0) && data.AsSpan().IndexOf(bytes.AsSpan(0, Math.Min(bytes.Length, 8))) >= 0)))];
        int best = scored.Max(each => each.Found);
        return best > 0 && scored.Count(each => each.Found == best) == 1 ? scored.First(each => each.Found == best).Call : waiting[0];
    }

    /// <summary>The bytes a continuation begins with before what it keeps of its method: its type, the next continuation, its
    /// resumption, its state and its flags.</summary>
    private const int ContinuationFields = 32;

    /// <summary>The next record of the same thread after <paramref name="at"/>; null for none.</summary>
    private static RingRecord? NextOn(List<RingRecord> records, int at)
    {
        for (int i = at + 1; i < records.Count && i < at + 64; i++)
        {
            if (records[i].Thread == records[at].Thread)
            {
                return records[i];
            }
        }
        return null;
    }

    /// <summary>Takes a return record of a runtime-async method: its variant's return is its call's, with the value the
    /// method's task holds; its thunk's, a task, is no moment; false for a return of any other method.</summary>
    private bool TookRuntimeAsyncReturn(RecorderRegion region, RingRecord record, RecorderClock clock, uint collections, bool kept)
    {
        if (FunctionOf(region, record.Function) is not { } method || !method.Module.MetadataReader.IsRuntimeAsync(method.Token))
        {
            return false;
        }
        if (_thunks.Contains(record.Function) || !_runtimeAsyncAt.TryGetValue(record.Link, out RuntimeAsyncCall? call))
        {
            return true;
        }
        _runtimeAsyncOpen.Remove(call);
        foreach (ulong position in _runtimeAsyncAt.Where(each => each.Value == call).Select(each => each.Key).ToList())
        {
            _runtimeAsyncAt.Remove(position);
        }
        if (_runsOn.TryGetValue(record.Thread, out List<(AsyncRun Run, int Base)>? runs))
        {
            runs.RemoveAll(each => each.Base > record.Depth);
        }
        if (kept)
        {
            KeepRuntimeAsyncReturned(region, record, call, clock, record.Collections == collections);
        }
        return true;
    }

    /// <summary>A runtime-async call's return: the value its variant returned, of its task's type argument (none for a task of
    /// no value), at its last line, beside its arguments as they were at its call, in its run.</summary>
    private void KeepRuntimeAsyncReturned(RecorderRegion region, RingRecord record, RuntimeAsyncCall call, RecorderClock clock, bool fresh)
    {
        KeptMoment? called = call.Moment is int moment ? Find(moment) : null;
        Capture capture = NewRecordingCapture(called?.Values);
        Core.Words name = DebuggerWords.ReturnedRow(call.Method.Label);
        List<VariableInfo> returned = call.Method.Returned.Arguments is [{ } result] && record.Values(region) is [{ } value, ..]
            ? RecordedRows(capture, [name.English], [result], [value], fresh)
            : [];
        NameRows(returned, 0, name);
        IReadOnlyList<VariableInfo> top = [.. returned, .. called?.TopRows ?? []];
        int topReference = capture.Add(top);
        Core.Words said = returned.Count > 0 ? DebuggerWords.MomentReturnedValue(call.Method.Label, Cut(returned[0].Value)) : DebuggerWords.MomentReturned(call.Method.Label);
        Keep(new KeptMoment(new RecordedMoment(_momentsRecorded + 1, MomentKind.Return, (int)record.Thread, clock.At(record.Time), Framed(call.Method.End, 0), call.Depth, said),
            ThreadNameOf((int)record.Thread), called?.Callers ?? [], called?.Parent, capture.Values, topReference, top, capture.Said, call.Flow));
    }
}
