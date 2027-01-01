using System.Globalization;
using Passenger.Dap;
using Passenger.Debugger.Interop;

namespace Passenger.Debugger;

/// <summary>Set Next Statement: a paused thread goes on from another line of the method it is in, the runtime moving
/// its instruction pointer (ICorDebugILFrame.SetIP) once it says the move is safe. The line is read in the code the frame
/// runs, which after a Hot Reload update may be the method's code from before it, its lines where the text now has
/// them; one the update added is gone to as the runtime takes the frame into the new code (<see cref="GoOnInNewCode"/>).</summary>
public partial class ManagedDebugger
{
    /// <summary>The runtime's warning that the place moved to is part way through a statement (CORDBG_S_BAD_END_SEQUENCE_POINT).</summary>
    private const int PartWayThrough = 0x0013130C;

    /// <summary>The runtime's warning that the place moved from is part way through a statement
    /// (CORDBG_S_BAD_START_SEQUENCE_POINT): a stop after Step Out, at an exception or a data breakpoint, or a pause.</summary>
    private const int FromPartWay = 0x0013130B;

    /// <summary>Where a paused thread could go on from at a line, or a place in it given a column: the line's first statement
    /// (1-based, as its sequence point starts) and its IL offset, when the line is in the method its top frame runs, else a
    /// statement of that method starting on the line beside another's, in the code an update gave the method where the frame's has none there
    /// (<see cref="InNewCode"/>); null otherwise. Throws, saying why, for a line of code an update changed that the frame can't be taken to,
    /// and for one of a method inside a native call, whose stub the runtime may show above it.</summary>
    public (int Line, int Column, int ILOffset, bool InNewCode)? GotoTarget(int threadId, string filePath, int line, int? column = null)
    {
        if (!_threads.TryGetValue(threadId, out ThreadInfo? info))
        {
            return null;
        }
        // Code the runtime made for itself, a native call's stub, has no module of the program's.
        (ICorDebugILFrame? Frame, ModuleInfo? Module, bool IsTop) at = EnumerateFramesForThread(info.Thread)
            .Select((each, above) => (Frame: each as ICorDebugILFrame, Module: each is ICorDebugILFrame il ? FindModule(il.Function.Module) : null, IsTop: above == 0))
            .FirstOrDefault(each => each.Module is not null);
        if (at is not { Frame: { } frame, Module: { } module })
        {
            return null;
        }
        ICorDebugFunction function = frame.Function;
        int? version = module.MetadataReader.VersionOf(frame);
        (int, int?) running = (function.Token, version);
        ModuleMetadataReader.ResolvedBreakpoint? target = module.MetadataReader.ResolveBreakpoint(filePath, line, column, running: running);
        if (target?.MethodToken != function.Token)
        {
            target = module.MetadataReader.ResolveBreakpoint(filePath, line, column, function.Token, running) is { } own
                && own.StartLine == line && own.MethodToken == function.Token ? own : null;
        }
        if (at.IsTop && target?.StartLine != line && InNewCode(frame, module, threadId, filePath, line, column) is { } added)
        {
            return (added.StartLine, added.StartColumn, added.ILOffset, true);
        }
        if (target is not null && (target.Rewritten || (target.StartLine != line && RunsReplacedCode(function, version))))
        {
            throw new DebuggerException(DebuggerWords.LineInReplacedCode(line.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }
        if (target is not null && !at.IsTop)
        {
            throw new DebuggerException(DebuggerWords.CannotGoOnThere(DebuggerWords.RuntimeCodeAbove));
        }
        return target is null ? null : (target.StartLine, target.StartColumn, target.ILOffset, false);
    }

    /// <summary>The statement that starts on a line in the code an update gave the method of a frame still in the code from before it,
    /// where the runtime will take the frame there as its thread goes on: it stands at an active statement whose place in the new code
    /// is known, in the same handler as the line's, and holds the closures used there. Null otherwise.</summary>
    private ModuleMetadataReader.ResolvedBreakpoint? InNewCode(ICorDebugILFrame frame, ModuleInfo module, int threadId, string filePath, int line, int? column)
    {
        ModuleMetadataReader reader = module.MetadataReader;
        int token = frame.Function.Token;
        (int ip, CorDebugMappingResult mapping) = frame.IP;
        // A step begun on a thread moved while merely caught can be lost, and this begins one.
        if (_movedCaught.ContainsKey(threadId) || reader.VersionOf(frame) is not int from || frame.Function.TryGetCurrentVersionNumber(out uint newest) is not Cor.S_OK || newest == from || !mapping.HasFlag(CorDebugMappingResult.MAPPING_EXACT)
            || !_statementUpdates.ContainsKey((reader.Mvid, token, from, ip)) || RemapTarget(module, token, from, (int)newest, ip, threadId, stepping: false) is not { Document: not null } there)
        {
            return null;
        }
        return reader.ResolveBreakpoint(filePath, line, column, token, (token, (int)newest)) is { } added && added.StartLine == line && added.MethodToken == token
            && Handlers(there.Offset).SequenceEqual(Handlers(added.ILOffset)) && reader.HoldsClosuresOf(token, from, ip, (int)newest, added.ILOffset) ? added : null;

        IEnumerable<int> Handlers(int offset) => (reader.Regions(token, (int)newest) ?? []).Where(region => offset >= region.HandlerOffset && offset < region.HandlerOffset + region.HandlerLength)
            .Select(region => region.HandlerOffset);
    }

    /// <summary>A thread on its way into the code an update gave the method it is in, and the IL offset it is to stop at there.</summary>
    private (int Thread, int ILOffset)? _goesOnInNew;

    /// <summary>Takes a paused thread, still in its method's code from before an update, to a statement of the new code: let go, it
    /// runs nothing of the old, the runtime offering the new code right where it stands (<see cref="TookChosenPlace"/>).</summary>
    public void GoOnInNewCode(int threadId, int ilOffset)
    {
        ICorDebugThread thread = SteppingThread(threadId).Thread;
        if (_stepper is not null || _stepAfterEvaluation is not null || _stepFromPlace is not null)
        {
            throw new DebuggerException(DebuggerWords.StepUnderWay);
        }
        SettleLines();
        ForgetReturnedValues();
        _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Set Next Statement on thread {threadId} to IL_{ilOffset:X4} of its method's new code"));
        // Were the new code not offered, the thread would stop at its next statement and no further.
        SetupStepper(thread, StepType.StepOver);
        _goesOnInNew = (threadId, ilOffset);
        Continue(clearVariables: true);
    }

    /// <summary>What stands for the runtime's answer where the thread offered the new code shows no frame to take there (E_FAIL).</summary>
    private const int NoFrameToMove = unchecked((int)0x80004005);

    /// <summary>The new code offered to the thread on its way there: taken at the place chosen, where it then stops
    /// (<see cref="StoodInNewCode"/>); refused, it stops where it stands, saying why. Whether the offer was that thread's.</summary>
    private bool TookChosenPlace(FunctionRemapOpportunityCorDebugManagedCallbackEventArgs offer)
    {
        if (_goesOnInNew is not (int going, int offset) || going != offer.Thread.Id)
        {
            return false;
        }
        EndStepForStop();
        int taken = offer.Thread.ActiveFrame is ICorDebugILFrame2 frame ? frame.TryRemapFunction((uint)offset) : NoFrameToMove;
        _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Thread {going} goes on in the new code at IL_{offset:X4}, from IL_{offer.OldILOffset:X4}: 0x{taken:X8}"));
        if (taken != Cor.S_OK)
        {
            ReportStop(going, StopReasons.Goto, text: DebuggerWords.CannotGoOnThere(DebuggerWords.WillNotMove(taken.ToString("X8", CultureInfo.InvariantCulture))));
            return true;
        }
        Continue(clearVariables: false);
        return true;
    }

    /// <summary>The thread stands in the new code at the place chosen, held there by the runtime's own patch before anything of it runs: the
    /// stop. Whether it was that thread.</summary>
    private bool StoodInNewCode(FunctionRemapCompleteCorDebugManagedCallbackEventArgs complete)
    {
        if (_goesOnInNew?.Thread != complete.Thread.Id)
        {
            return false;
        }
        _stoppedByEvent = complete.Thread.Id;
        ReportStop(complete.Thread.Id, StopReasons.Goto);
        return true;
    }

    /// <summary>Whether a frame at a version of a function runs code a Hot Reload update has replaced since.</summary>
    private static bool RunsReplacedCode(ICorDebugFunction function, int? version) =>
        version is int at && function.TryGetCurrentVersionNumber(out uint current) is Cor.S_OK && current != at;

    /// <summary>Moves a paused thread's next statement to an IL offset of its top frame's method, where a statement of the
    /// code the frame runs begins. Throws, saying why, when the offset is not one, or the runtime finds the move unsafe:
    /// into a statement part way, out of a finally block, into a catch or finally block; or when Windows would end the program for it
    /// (<see cref="GuardsStacks"/>).</summary>
    public void SetNextStatement(int threadId, int ilOffset)
    {
        if (!_threads.TryGetValue(threadId, out ThreadInfo? info) || TopFrame(info.Thread) is not ICorDebugILFrame frame)
        {
            throw new DebuggerException(DebuggerWords.ThreadNotInManaged);
        }
        ICorDebugFunction function = frame.Function;
        if (FindModule(function.Module) is not { MetadataReader.HasSymbols: true } module
            || !module.MetadataReader.Points(function.Token, module.MetadataReader.VersionOf(frame)).Any(point => !point.IsHidden && point.Offset == ilOffset))
        {
            throw new DebuggerException(DebuggerWords.CannotGoOnThere(DebuggerWords.NoStatementThere));
        }
        int safe = frame.TryCanSetIP(checked((uint)ilOffset));
        _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Set Next Statement on thread {threadId} to IL_{ilOffset:X4}: the runtime says 0x{safe:X8}"));
        if (safe is not (Cor.S_OK or FromPartWay))
        {
            throw new DebuggerException(DebuggerWords.CannotGoOnThere(WhyNotThere(safe, info.Thread)));
        }
        if (threadId != _stoppedInDispatch && GuardsStacks())
        {
            throw new DebuggerException(DebuggerWords.CannotGoOnThere(DebuggerWords.StackGuarded));
        }
        SettleLines();
        uint? stood = NativePlace(info.Thread);
        frame.SetIP(ilOffset);
        if (stood is not null && NativePlace(info.Thread) == stood && !StandsAt(info.Thread, module, ilOffset))
        {
            // The runtime answers a move of a thread inside a native call as made, and moves nothing.
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Set Next Statement moved nothing: thread {threadId} still stands at native offset {stood}"));
            throw new DebuggerException(DebuggerWords.CannotGoOnThere(DebuggerWords.RuntimeCodeAbove));
        }
        ForgetReturnedValues();
        // Every frame and value of the thread was invalidated by the move: the stop is new, shown where the thread now is.
        _variableManager.ClearAndDisposeHandleValues();
        _frameReferenceManager.Clear();
        _stepInTargets.Clear();
        _writtenAt = null;
        _stoppedShort = null;
        if (threadId != _stoppedByEvent)
        {
            _movedCaught[threadId] = (function, ilOffset);
        }
        ReportStop(threadId, StopReasons.Goto);
    }

    /// <summary>The threads moved from where they were merely caught, by a pause or another thread's stop, and where each was put, until an
    /// event or a pause stops the program again. A step begun there can be lost by the runtime (#3833): it starts the thread through a copy of the instruction its step's
    /// trap is over, and where another thread's end holds the program in that moment the thread meets the copy's end for ever, the program
    /// neither stopping nor to be paused. One held at a breakpoint of its own is stepped from there safely (<see cref="MeetsPlaceFirst"/>).</summary>
    private readonly Dictionary<int, (ICorDebugFunction Function, int ILOffset)> _movedCaught = [];

    /// <summary>A step that waits for its thread to meet the breakpoint set where it was moved to, and what begins it there.</summary>
    private (int Thread, ICorDebugFunctionBreakpoint Place, Func<Task> Begin)? _stepFromPlace;

    /// <summary>Has a thread of <see cref="_movedCaught"/> meet a breakpoint of the debugger's own at its place before the step asked of it
    /// begins, which <see cref="TookPlaceAsync"/> then does; whether it does, the program then to be let go.</summary>
    private bool MeetsPlaceFirst(int threadId, Func<Task> begin)
    {
        if (!_movedCaught.Remove(threadId, out (ICorDebugFunction Function, int ILOffset) moved))
        {
            return false;
        }
        (ICorDebugFunction function, int offset) = moved;
        ICorDebugFunctionBreakpoint place = function.ILCode.CreateBreakpoint(offset);
        place.Activate(true);
        _stepFromPlace = (threadId, place, begin);
        _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Thread {threadId} meets a breakpoint at IL_{offset:X4}, where it was moved to, before its step begins"));
        return true;
    }

    /// <summary>A breakpoint met that is the place's: its step begun, where its thread met it, another thread let past. Whether it was.</summary>
    private async Task<bool> TookPlaceAsync(ICorDebugThread thread, ICorDebugFunctionBreakpoint met)
    {
        if (_stepFromPlace is not (int waiting, { } place, { } begin) || place != met)
        {
            return false;
        }
        if (thread.Id != waiting)
        {
            Continue(clearVariables: false);
            return true;
        }
        LetGoOfPlace();
        _stoppedByEvent = waiting;
        await begin().ConfigureAwait(false);
        return true;
    }

    private void LetGoOfPlace()
    {
        _stepFromPlace?.Place.TryActivate(false);
        _stepFromPlace = null;
    }

    /// <summary>The native offset a thread's top frame stands at; null where it isn't told.</summary>
    private uint? NativePlace(ICorDebugThread thread) => TopFrame(thread) is ICorDebugNativeFrame native && native.TryGetIP(out uint offset) is Cor.S_OK ? offset : null;

    /// <summary>Whether a thread's top frame stands in the statement of a module's method that begins at an IL offset.</summary>
    private bool StandsAt(ICorDebugThread thread, ModuleInfo module, int ilOffset) =>
        TopFrame(thread) is ICorDebugILFrame at
        && module.MetadataReader.Points(at.Function.Token, module.MetadataReader.VersionOf(at)).LastOrDefault(point => !point.IsHidden && point.Offset <= at.IP.pnOffset).Offset == ilOffset;

    /// <summary>Whether Windows ends the program where a thread is moved that no breakpoint or step of its own holds. With CET's
    /// shadow stacks such a thread, caught by a pause or another thread's stop, goes on in the program itself from the place the
    /// runtime kept for it, and Windows fails the program fast (0xC0000409) for one the shadow stack doesn't hold; the runtime's
    /// CanSetIP answers for its IL alone. One held at a patch is moved from the debugger, which Windows allows.</summary>
    private bool GuardsStacks()
    {
        if (!OperatingSystem.IsWindows() || _throughRelay || _process is not { } process || process.TryGetID(out uint id) is not Cor.S_OK)
        {
            return false;
        }
        if (_guardsStacks is not var (asked, guards) || asked != id)
        {
            bool? guarded = Core.Kernel32.HasShadowStacks((int)id);
            _logger?.Invoke($"The program's shadow stacks: {guarded switch { true => "on", false => "off", null => "not told, taken as on" }}");
            _guardsStacks = (id, guards = guarded != false);
        }
        return guards;
    }

    /// <summary>What <see cref="GuardsStacks"/> was told of a process, by its id: Windows settles it as the process starts.</summary>
    private (uint Process, bool Guards)? _guardsStacks;

    /// <summary>The first runtime that refuses an evaluation Windows would end the program for; one before it takes the thread
    /// there all the same.</summary>
    private const int RefusesOfItself = 10;

    /// <summary>Why an evaluation may not begin on a thread at the stop shown: to run one the runtime moves the thread, for which
    /// Windows ends the program (<see cref="GuardsStacks"/>) where no event of the thread's own holds it. Null where one may.</summary>
    private Core.Words? WhyNoneRuns(ICorDebugThread thread) =>
        ExpressionEvaluator.Cil.CilValue.RuntimeVersion < RefusesOfItself && _stopShown && thread.Id != _stoppedByEvent && GuardsStacks()
            ? DebuggerWords.EvaluationStackGuarded : null;

    /// <summary>Why the runtime will not move a thread to a place, in a person's words, by its answer to CanSetIP. A frame the
    /// runtime's own code runs above (<see cref="TopFrame"/>) is no leaf to it: at an exception, its dispatch.</summary>
    private static Core.Words WhyNotThere(int answer, ICorDebugThread thread) => unchecked((uint)answer) switch
    {
        PartWayThrough => DebuggerWords.PartWayThrough,
        0x8013130E => DebuggerWords.IntoFinally,
        0x8013130F or 0x8013131E => DebuggerWords.InFinally,
        0x80131310 => DebuggerWords.IntoCatch,
        0x8013131F => DebuggerWords.InCatch,
        0x8013131C => DebuggerWords.AcrossFilter,
        0x80131333 => DebuggerWords.AtException,
        0x80131311 when thread.TryGetCurrentException(out _) is Cor.S_OK => DebuggerWords.AtException,
        0x80131311 => DebuggerWords.RuntimeCodeAbove,
        _ => DebuggerWords.WillNotMove(answer.ToString("X8", System.Globalization.CultureInfo.InvariantCulture)),
    };

}
