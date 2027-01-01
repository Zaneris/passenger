using System.Buffers.Binary;
using System.Globalization;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Models.Response;
using Passenger.Debugger.Recorder;

namespace Passenger.Debugger;

/// <summary>A recording's moments that are no call, each one a debugger's event the program stops for whatever records: an
/// exception thrown in the user's code (or reaching it from code that is not) and one caught there by a catch the person
/// wrote, the exception read as a stop's $exception is; and a hit of one of the person's breakpoints that went on (its
/// condition false, its hit count not reached, a tracepoint's message logged, a snapshot taken), its frame's values read as
/// a snapshot reads them. Each comes after the calls recorded before it, in the recorded call its frame is, which is settled
/// only as the recording is next read (<see cref="KeepEvents"/>): the event reads what it alone can tell, an exception's
/// bytes as a recorded call's object is, so a program that throws and catches often runs on almost as fast as one recording
/// nothing, however many calls it makes between.</summary>
public partial class ManagedDebugger
{
    /// <summary>The threads whose exception now passing through has been kept as thrown, until it is caught or ends them,
    /// each with the event it was first thrown at (null while that is being read).</summary>
    private readonly Dictionary<int, RecordedEvent?> _throwsRecorded = [];

    /// <summary>How many exceptions the person's catches took are followed at once, the oldest let go past them.</summary>
    private const int CaughtFollowed = 16;

    /// <summary>The exceptions the person's catches took, newest last, each by a weak handle with the event it
    /// was first thrown at: thrown again (a catch's throw;), it is still the one first thrown there (<see cref="RecordedMoment.FirstThrown"/>).</summary>
    private readonly List<(ICorDebugHandleValue Exception, RecordedEvent FirstThrown)> _caughtKept = [];

    /// <summary>An event read and not yet a moment: where the ring's writing stood, what it is, when, on which thread and in
    /// which frame, its rows, the newest recorded call open there and whether it is the frame's own, and the event an exception
    /// thrown again was first thrown at. Its moment's number, once it has one.</summary>
    private sealed record RecordedEvent(ulong Position, MomentKind Kind, int ThreadId, MomentTime At, StackFrameInfo Place, Core.Words Said, Core.Words? ThreadName,
        Capture Capture, int Top, (RecorderSlots.OpenCall Call, bool Own)? Open, RecordedEvent? FirstThrown)
    {
        public int Index { get; set; }
    }

    /// <summary>The events read since the recording was, in order.</summary>
    private readonly Queue<RecordedEvent> _events = [];

    /// <summary>Whether the program records now, and so keeps its debugger's events as moments.</summary>
    private bool RecordsMoments => _records && _recorder is { } region && (region.State & RecorderLayout.States.Loaded) != 0;

    /// <summary>Keeps an exception's moment: thrown where it is first seen in the user's code, caught where a catch the
    /// person wrote takes it; none for one that ends its thread, which stops, nor where the catch is the compiler's
    /// (<see cref="ModuleMetadataReader.IsCompilersCatch"/>): an async method's own only faults its task, its exception
    /// thrown again, and kept so, where an await takes it. The event is <paramref name="seen"/> at <paramref name="offset"/>
    /// of <paramref name="at"/> (none where it is in no frame), of an exception of <paramref name="type"/> as said.</summary>
    private async Task RecordExceptionAsync(ICorDebugThread thread, CorDebugExceptionCallbackType seen, ICorDebugFrame? at, uint offset, string type)
    {
        MomentKind kind;
        RecordedEvent? caughtFirst = null;
        switch (seen)
        {
            case CorDebugExceptionCallbackType.DEBUG_EXCEPTION_FIRST_CHANCE when IsUserCodeFrame(at):
            case CorDebugExceptionCallbackType.DEBUG_EXCEPTION_USER_FIRST_CHANCE:
                if (!_throwsRecorded.TryAdd(thread.Id, null))
                {
                    return;
                }
                kind = MomentKind.Thrown;
                break;
            case CorDebugExceptionCallbackType.DEBUG_EXCEPTION_CATCH_HANDLER_FOUND:
                _throwsRecorded.Remove(thread.Id, out caughtFirst);
                if (!IsUserCodeFrame(at))
                {
                    return;
                }
                kind = MomentKind.Caught;
                break;
            default:
                _throwsRecorded.Remove(thread.Id);
                return;
        }
        if (at is not ICorDebugILFrame frame)
        {
            return;
        }
        if (kind == MomentKind.Caught && FindModule(frame.Function.Module) is { } module
            && module.MetadataReader.IsCompilersCatch(frame.Function.Token, (int)offset, module.MetadataReader.VersionOf(frame)))
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Recording: an exception the compiler's catch takes on thread {thread.Id} is kept as no moment, the person's code catching nothing there"));
            return;
        }
        RingValue? thrown = thread.TryGetCurrentException(out ICorDebugValue? exception) is Cor.S_OK && exception is not null ? BytesOf(exception) : null;
        string? message = thrown is null ? null : ExceptionMessage(thrown);
        // The type as C# writes it, as Variables and the exception's card name it.
        string shown = Core.TypeNames.Short(type);
        Core.Words said = kind == MomentKind.Caught ? DebuggerWords.MomentCaught(shown) : message is null ? DebuggerWords.MomentThrown(shown) : DebuggerWords.MomentThrownWith(shown, Cut(message));
        RecordedEvent? firstThrown = kind == MomentKind.Thrown && exception is not null ? CaughtBefore(exception) : null;
        RecordedEvent kept = await ReadInFrameAsync(thread, frame, kind, said, capture =>
        {
            VariableInfo row = thrown is null ? NotRead(DapRows.Exception, type, DebuggerWords.RecordedNotCopied)
                : RecordedRow(capture, DapRows.Exception, new RecordedType(type, CorElementType.CLASS), thrown, fresh: true);
            capture.Count++;
            return Task.FromResult(capture.Add([row]));
        }, firstThrown);
        if (kind == MomentKind.Thrown && _throwsRecorded.ContainsKey(thread.Id))
        {
            _throwsRecorded[thread.Id] = firstThrown ?? kept;
        }
        else if (kind == MomentKind.Caught && caughtFirst is not null && exception?.UnwrapDebugValue() is ICorDebugHeapValue2 heap)
        {
            KeepCaught(heap, caughtFirst);
        }
    }

    /// <summary>Follows an exception a catch of the person's took, first thrown at <paramref name="first"/>.</summary>
    private void KeepCaught(ICorDebugHeapValue2 exception, RecordedEvent first)
    {
        try
        {
            if (_caughtKept.Count >= CaughtFollowed)
            {
                _caughtKept[0].Exception.TryDispose();
                _caughtKept.RemoveAt(0);
            }
            _caughtKept.Add((exception.CreateHandle(CorDebugHandleType.HANDLE_WEAK_TRACK_RESURRECTION), first));
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Recording: an exception caught is not followed, so its throw again is kept as a first: {error.Message}"));
        }
    }

    /// <summary>Where an exception thrown now is one a catch of the person's took, thrown again: the event it was first
    /// thrown at, which it is no longer followed from; null for any other.</summary>
    private RecordedEvent? CaughtBefore(ICorDebugValue exception)
    {
        if (_caughtKept.Count == 0)
        {
            return null;
        }
        try
        {
            CORDB_ADDRESS address = exception.UnwrapDebugValue().Address;
            int at = _caughtKept.FindLastIndex(each => each.Exception.TryDereference(out ICorDebugValue? held) is Cor.S_OK && held.Address == address);
            if (at < 0)
            {
                return null;
            }
            RecordedEvent first = _caughtKept[at].FirstThrown;
            _caughtKept[at].Exception.TryDispose();
            _caughtKept.RemoveAt(at);
            return first;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Recording: whether an exception thrown was caught before is unknown: {error.Message}"));
            return null;
        }
    }

    /// <summary>How many bytes of an exception a moment copies: past them its fields are said not copied.</summary>
    private const int ExceptionBytes = 512;

    /// <summary>An object's bytes as they are now, as the recorder copies a call's object: null for none, or one unread (a
    /// reference the runtime cannot follow).</summary>
    private RingValue? BytesOf(ICorDebugValue value)
    {
        ICorDebugValue? referred = value;
        if (value is ICorDebugReferenceValue reference && (reference.TryIsNull(out bool none) is not Cor.S_OK || none || reference.TryDereference(out referred) is not Cor.S_OK))
        {
            return null;
        }
        if (referred is not ICorDebugObjectValue held || held.TryGetAddress(out CORDB_ADDRESS address) is not Cor.S_OK
            || held.TryGetSize(out uint size) is not Cor.S_OK || _process is not ICorDebugProcess5 heap)
        {
            return null;
        }
        byte[] bytes = Read(heap, address.Value, (int)Math.Min(size, ExceptionBytes));
        return bytes.Length < 8 ? null : new RingValue(RecorderLayout.ValueKind.Object, size > bytes.Length ? RecorderLayout.ValueFlags.Cut : RecorderLayout.ValueFlags.None, address.Value, bytes);
    }

    /// <summary>An exception's message as it stores it, from its bytes; null where it holds none or is no exception.</summary>
    private string? ExceptionMessage(RingValue exception) =>
        RecordedLayoutOf(exception.Bytes) is { } layout && FieldNamed(layout, "_message") is { Kind: CorElementType.STRING or CorElementType.CLASS } field
            && field.Offset + 8 <= exception.Bytes.Length && _process is ICorDebugProcess5 heap
            ? TextAt(heap, BinaryPrimitives.ReadUInt64LittleEndian(exception.Bytes.AsSpan((int)field.Offset)))
            : null;

    /// <summary>Keeps a hit of the person's breakpoint that went on, and why, with its frame's values.</summary>
    private Task RecordPassedAsync(ICorDebugThread thread, Core.Words named, Core.Words why)
    {
        if (!RecordsMoments || TopFrame(thread) is not ICorDebugILFrame frame || FindModule(frame.Function.Module) is not { } module)
        {
            return Task.CompletedTask;
        }
        Core.Words said = DebuggerWords.MomentWentOn(named.Capitalized(), why);
        return ReadInFrameAsync(thread, frame, MomentKind.Passed, said, capture =>
        {
            List<VariableInfo> rows = [];
            return ReadRecordedAsync(capture, rows, () => AddFrameVariables(module, frame.Function, rows, new ThreadId(thread.Id), new FrameStackDepth(0)));
        });
    }

    /// <summary>Reads an event of <paramref name="kind"/> that stands in a frame, not a call, for the moment it becomes once the
    /// recording is read (<see cref="KeepEvents"/>): its rows those <paramref name="read"/> adds to the capture it is given, by
    /// their reference there; for an exception thrown again, the event it was first thrown at.</summary>
    private async Task<RecordedEvent> ReadInFrameAsync(ICorDebugThread thread, ICorDebugILFrame frame, MomentKind kind, Core.Words said, Func<Capture, Task<int>> read,
        RecordedEvent? firstThrown = null)
    {
        (RecorderSlots.OpenCall, bool)? open = OpenAt(thread, frame);
        StackFrameInfo place = DescribeFrame(0, frame);
        if (place.Source is not null && FindModule(frame.Function.Module) is { } module && module.MetadataReader.VersionOf(frame) is int version)
        {
            place.At = new CodePlace(module, frame.Function.Token, version, frame.IP.pnOffset, module.MetadataReader.Generations);
        }
        Capture capture = NewRecordingCapture(null, (uint)thread.Id);
        int top = await read(capture);
        RecordedEvent seen = new(_recorder?.Read64(RecorderLayout.Header.Head) ?? 0, kind, thread.Id, HeldTime(), place, said, ThreadNameOf(thread), capture, top, open, firstThrown);
        _events.Enqueue(seen);
        if (_events.Count >= MostMoments)
        {
            // As many as a recording keeps: read once for all of them, so each event still costs the reading of a moment at most.
            ReadRecorded();
        }
        return seen;
    }

    /// <summary>Keeps as moments the events seen before the ring's writing reached <paramref name="position"/>, after the calls
    /// recorded before them: each in the recorded call its frame is (its callers and the call it ran in), else one deeper than the
    /// newest recorded call open below the frame on the thread (a catch's, under the calls its exception passes through).</summary>
    private void KeepEvents(ulong position)
    {
        while (_events.TryPeek(out RecordedEvent? seen) && seen.Position <= position)
        {
            _events.Dequeue();
            KeptMoment? newest = seen.Open is { } open && _callMoments.TryGetValue(open.Call.Position, out int call) ? Find(call) : null;
            bool inside = seen.Open?.Own is true;
            // In the async call whose run goes on on the thread, where one does: an await's continuation runs on any thread.
            int raw = seen.Open is { } at ? at.Call.Depth + 1 : 0;
            Context context = ContextOf((uint)seen.ThreadId, raw);
            IReadOnlyList<StackFrameInfo> callers = inside ? newest?.Callers ?? [] : newest is { } holding ? [holding.Moment.Place] : [];
            seen.Index = _momentsRecorded + 1;
            Keep(new KeptMoment(new RecordedMoment(seen.Index, seen.Kind, seen.ThreadId, seen.At, seen.Place, context.DepthOf(raw), seen.Said) { FirstThrown = seen.FirstThrown?.Index },
                seen.ThreadName, callers, inside ? newest?.Parent : newest?.Moment.Index, seen.Capture.Values, seen.Top, seen.Capture.Values[seen.Top], seen.Capture.Said,
                context.FlowOf((uint)seen.ThreadId)) { Call = inside ? newest?.Moment.Index : null, Position = seen.Position });
        }
    }

    /// <summary>Rows <paramref name="read"/> adds to <paramref name="rows"/>, read running none of the program's code, then
    /// copied with their members into the capture; the copies' reference, an empty one's where the read failed.</summary>
    private async Task<int> ReadRecordedAsync(Capture capture, List<VariableInfo> rows, Func<Task> read)
    {
        Core.Words? wasOff = EvalStatus.ImplicitOff;
        EvalStatus.ImplicitOff = RecordingRunsNoCode;
        Queue<Opening> opening = new();
        try
        {
            await read();
            capture.Count += rows.Count;
            int top = capture.Add([.. rows.Where(Kept).Select(row => Copied(row, RecordedLevels, capture, opening))]);
            while (opening.TryDequeue(out Opening open))
            {
                await OpenAsync(open, capture, opening);
            }
            return top;
        }
        catch (Exception error) when (error is EvalException or ArgumentException or InvalidOperationException || Failures.OfRuntime(error))
        {
            _logger?.Invoke($"A recorded moment was cut short: {error}");
            capture.Cut(DebuggerWords.CutAfterFailedRead(DebuggerException.Of(error)));
            return capture.Add([]);
        }
        finally
        {
            EvalStatus.ImplicitOff = wasOff;
        }
    }
}
