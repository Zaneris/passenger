using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Models.Response;

namespace Passenger.Debugger;

/// <summary>A recording's moments that are no call, each one a debugger's event the program stops for whatever records: an
/// exception thrown in the user's code (or reaching it from code that is not) and one caught there by a catch the person
/// wrote, the exception read as a stop's $exception is; and a hit of one of the person's breakpoints that went on (its
/// condition false, its hit count not reached, a tracepoint's message logged, a snapshot taken), its frame's values read as
/// a snapshot reads them. Each comes after the calls recorded before it, in the recorded call its frame is.</summary>
public partial class ManagedDebugger
{
    /// <summary>The threads whose exception now passing through has been kept as thrown, until it is caught or ends them.</summary>
    private readonly HashSet<int> _throwsRecorded = [];

    /// <summary>Whether the program records now, and so keeps its debugger's events as moments.</summary>
    private bool RecordsMoments => _records && _recorder is { } region && (region.State & RecorderLayout.States.Loaded) != 0;

    /// <summary>Keeps an exception's moment: thrown where it is first seen in the user's code, caught where a catch the
    /// person wrote takes it; none for one that ends its thread, which stops, nor where the catch is the compiler's
    /// (<see cref="ModuleMetadataReader.IsCompilersCatch"/>): an async method's own only faults its task, its exception
    /// thrown again, and kept so, where an await takes it.</summary>
    private async Task RecordExceptionAsync(ICorDebugThread thread, Exception2CorDebugManagedCallbackEventArgs seen)
    {
        MomentKind kind;
        switch (seen.DwEventType)
        {
            case CorDebugExceptionCallbackType.DEBUG_EXCEPTION_FIRST_CHANCE when IsUserCodeFrame(seen.Frame):
            case CorDebugExceptionCallbackType.DEBUG_EXCEPTION_USER_FIRST_CHANCE:
                if (!_throwsRecorded.Add(thread.Id))
                {
                    return;
                }
                kind = MomentKind.Thrown;
                break;
            case CorDebugExceptionCallbackType.DEBUG_EXCEPTION_CATCH_HANDLER_FOUND:
                _throwsRecorded.Remove(thread.Id);
                if (!IsUserCodeFrame(seen.Frame))
                {
                    return;
                }
                kind = MomentKind.Caught;
                break;
            default:
                _throwsRecorded.Remove(thread.Id);
                return;
        }
        if (seen.Frame is not ICorDebugILFrame frame)
        {
            return;
        }
        if (kind == MomentKind.Caught && FindModule(frame.Function.Module) is { } module
            && module.MetadataReader.IsCompilersCatch(frame.Function.Token, (int)seen.NOffset, module.MetadataReader.VersionOf(frame)))
        {
            _logger?.Invoke($"Recording: an exception the compiler's catch takes on thread {thread.Id} is kept as no moment, the person's code catching nothing there");
            return;
        }
        string type = GetCurrentExceptionType(thread);
        string? message = thread.TryGetCurrentException(out ICorDebugValue? exception) is Cor.S_OK && exception is not null ? ExceptionMessage(exception) : null;
        Core.Words said = kind == MomentKind.Caught ? DebuggerWords.MomentCaught(type) : message is null ? DebuggerWords.MomentThrown(type) : DebuggerWords.MomentThrownWith(type, Cut(message));
        await KeepInFrameAsync(thread, frame, kind, said, rows => AddCurrentException(rows, new ThreadId(thread.Id), new FrameStackDepth(0)));
    }

    /// <summary>An exception's message as it stores it, null where it holds none or is no exception.</summary>
    private static string? ExceptionMessage(ICorDebugValue exception)
    {
        if (exception.UnwrapDebugValue() is not ICorDebugObjectValue thrown)
        {
            return null;
        }
        return thrown.FieldNamed("_message")?.UnwrapDebugValue() is ICorDebugStringValue text ? text.String : null;
    }

    /// <summary>Keeps a hit of the person's breakpoint that went on, and why, with its frame's values.</summary>
    private Task RecordPassedAsync(ICorDebugThread thread, Core.Words named, Core.Words why)
    {
        if (!RecordsMoments || TopFrame(thread) is not ICorDebugILFrame frame || FindModule(frame.Function.Module) is not { } module)
        {
            return Task.CompletedTask;
        }
        Core.Words said = DebuggerWords.MomentWentOn(named.Capitalized(), why);
        return KeepInFrameAsync(thread, frame, MomentKind.Passed, said, async rows =>
        {
            ThreadId threadId = new(thread.Id);
            await AddFrameVariables(module, frame.Function, rows, threadId, new FrameStackDepth(0));
        });
    }

    /// <summary>Keeps a moment that stands in a frame, not a call, after the calls recorded before it: in the recorded call
    /// the frame is (its callers and the call it ran in), else one deeper than the newest recorded call open on the thread,
    /// its rows those <paramref name="read"/> adds.</summary>
    private async Task KeepInFrameAsync(ICorDebugThread thread, ICorDebugILFrame frame, MomentKind kind, Core.Words said, Func<List<VariableInfo>, Task> read)
    {
        (Recorder.RecorderSlots.OpenCall Call, KeptMoment? Moment)? newest = NewestOpen(thread.Id);
        bool inside = newest is { } open && _recorder is { } region && FunctionOf(region, open.Call.Function) is { } method && FindModule(frame.Function.Module) == method.Module
            && frame.Function.Token == method.Token;
        StackFrameInfo place = DescribeFrame(0, frame);
        Capture capture = NewRecordingCapture(null);
        List<VariableInfo> rows = [];
        int top = await ReadRecordedAsync(capture, rows, () => read(rows));
        int depth = newest is { } call ? call.Call.Depth + 1 : 0;
        IReadOnlyList<StackFrameInfo> callers = inside ? newest?.Moment?.Callers ?? [] : newest?.Moment is { } holding ? [holding.Moment.Place] : [];
        int? parent = inside ? newest?.Moment?.Parent : newest?.Moment?.Moment.Index;
        Keep(new KeptMoment(new RecordedMoment(_momentsRecorded + 1, kind, thread.Id, DateTimeOffset.Now, place, depth, said), ThreadNameOf(thread), callers, parent,
            capture.Values, top, capture.Values[top], capture.Said, thread.Id));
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
