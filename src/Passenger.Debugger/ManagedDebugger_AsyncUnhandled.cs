using System.Globalization;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.Interop;

namespace Passenger.Debugger;

/// <summary>An exception the catch the compiler writes around an async method's body takes is not handled there: it
/// faults the method's task and is thrown again in what awaits it, or, from an async void method, where the method was
/// posted; nor is one the compiler's other catches take (an await using's), thrown again once their awaits have run.
/// Followed up the methods awaiting each other while its throw's frames still stand, it is known to go unhandled where
/// it reaches the program's async Main, or an async void method, with no catch of the user's on the way, or to be taken
/// by the catch of the person's it surely reaches first, and stops as such an exception does, at its throw with its
/// locals, once, never where the runtime's helpers throw it again on the way.</summary>
public partial class ManagedDebugger
{
    /// <summary>How many methods awaiting each other are followed before the answer is left unknown.</summary>
    private const int AwaitersFollowed = 64;

    /// <summary>The exception last known to go unhandled through what awaits it, whose later stops as unhandled (thrown
    /// again in each method awaiting it, then by the program's entry point) say nothing new; null when there is none.</summary>
    private ICorDebugHandleValue? _endsUnhandled;

    /// <summary>How many exceptions the compiler's catches took are followed at once, the oldest let go past them.</summary>
    private const int PassedOnFollowed = 16;

    /// <summary>The exceptions the compiler's catches took, newest last, each by a weak handle with whether it was first
    /// thrown in the user's code and the person's catch it was known to reach as the first took it: thrown again (past an
    /// await using's awaits, or where an await takes its task), each is still the one thrown there, until a catch of the
    /// person's or of other code takes it, or it goes unhandled.</summary>
    private readonly List<(ICorDebugHandleValue Exception, bool InUserCode, CatchAhead? Ahead)> _passedOn = [];

    /// <summary>The catch of the person's an exception a compiler's catch took is known to reach, by its async method's
    /// MoveNext in a module and its handler's IL offset, with the type arguments its method runs with, to name it.</summary>
    private sealed record CatchAhead(ModuleInfo Module, int MoveNext, int HandlerOffset, ICorDebugType[] TypeArguments);

    /// <summary>How an exception a compiler's catch took goes on through what awaits it (<see cref="SettledThroughAwaits"/>),
    /// and the person's catch that takes it where that is known.</summary>
    private sealed record SettledPastAwaits(ExceptionScenarios Scenario, CatchAhead? Catch);

    /// <summary>Whether the catch whose handler starts at an IL offset of a frame's method is one the compiler wrote
    /// (<see cref="ModuleMetadataReader.IsCompilersCatch"/>), which takes an exception only to pass it on.</summary>
    private bool IsCompilersCatch(ICorDebugFrame? handler, uint handlerOffset)
    {
        try
        {
            return handler is ICorDebugILFrame frame && FindModule(frame.Function.Module) is { } module
                && module.MetadataReader.IsCompilersCatch(frame.Function.Token, (int)handlerOffset, module.MetadataReader.VersionOf(frame));
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return false;
        }
    }

    /// <summary>Notes the thread's exception as one a compiler's catch took, first thrown where <paramref name="inUserCode"/>
    /// says, and known to reach the person's catch <paramref name="ahead"/> where that is given.</summary>
    private void PassesOn(ICorDebugThread thread, bool inUserCode, CatchAhead? ahead = null)
    {
        if (PassedOnAt(thread) >= 0 || thread.TryGetCurrentException(out ICorDebugValue? exception) is not Cor.S_OK
            || exception.UnwrapDebugValue() is not ICorDebugHeapValue2 thrown)
        {
            return;
        }
        if (_passedOn.Count >= PassedOnFollowed)
        {
            _passedOn[0].Exception.TryDispose();
            _passedOn.RemoveAt(0);
        }
        _passedOn.Add((thrown.CreateHandle(CorDebugHandleType.HANDLE_WEAK_TRACK_RESURRECTION), inUserCode, ahead));
    }

    /// <summary>Whether the thread's exception is one a compiler's catch took that was first thrown in the user's code.</summary>
    private bool PassedOnFromUserCode(ICorDebugThread thread) => PassedOnAt(thread) is >= 0 and var at && _passedOn[at].InUserCode;

    /// <summary>The person's catch the thread's exception was known to reach as a compiler's catch took it, its exception
    /// breakpoints tried there, at its throw; null where it is no exception a compiler's catch took, or went on unknown.</summary>
    private CatchAhead? KnownAhead(ICorDebugThread thread) => PassedOnAt(thread) is >= 0 and var at ? _passedOn[at].Ahead : null;

    /// <summary>Whether a catch found at <paramref name="handlerOffset"/> in a frame is the one <paramref name="ahead"/> names.</summary>
    private bool IsCatchAhead(ICorDebugFrame handler, uint handlerOffset, CatchAhead ahead)
    {
        try
        {
            return handler is ICorDebugILFrame frame && handlerOffset == (uint)ahead.HandlerOffset && frame.Function.Token == ahead.MoveNext
                && FindModule(frame.Function.Module) == ahead.Module;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return false;
        }
    }

    /// <summary>Lets go of the thread's exception as one a compiler's catch took, once another catch takes it or it goes unhandled.</summary>
    private void TakenOn(ICorDebugThread thread)
    {
        if (PassedOnAt(thread) is >= 0 and var at)
        {
            _passedOn[at].Exception.TryDispose();
            _passedOn.RemoveAt(at);
        }
    }

    /// <summary>Where the thread's exception stands among those the compiler's catches took; -1 where it is none of them.</summary>
    private int PassedOnAt(ICorDebugThread thread)
    {
        if (_passedOn.Count == 0)
        {
            return -1;
        }
        try
        {
            if (thread.TryGetCurrentException(out ICorDebugValue? exception) is not Cor.S_OK)
            {
                return -1;
            }
            CORDB_ADDRESS address = exception.UnwrapDebugValue().Address;
            return _passedOn.FindIndex(each => each.Exception.TryDereference(out ICorDebugValue? held) is Cor.S_OK && held.Address == address);
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Whether thread {thread.Id}'s exception is one a compiler's catch took is unknown: {error.Message}"));
            return -1;
        }
    }

    /// <summary>How an exception caught at <paramref name="handlerOffset"/> in <paramref name="handler"/> goes on where that is
    /// its async method's own catch, or another of the compiler's: unhandled where it reaches the async Main with no catch
    /// on the way, handled outside the user's code where an async void method's catch posts it on, or, its throw's frames
    /// still standing, by the person's catch it surely reaches first. Null where anything else on the way may catch it, or
    /// what takes a task is no method awaiting it (a wait, a fire and forget, Task.WhenAll).</summary>
    private SettledPastAwaits? SettledThroughAwaits(ICorDebugThread thread, ICorDebugFrame? handler, uint handlerOffset)
    {
        try
        {
            if (handler is not ICorDebugILFrame frame || FindModule(frame.Function.Module) is not { } module)
            {
                return null;
            }
            int moveNext = frame.Function.Token;
            int? version = module.MetadataReader.VersionOf(frame);
            if (module.MetadataReader.AsyncCatch(moveNext, version) is not { } caught
                || caught.Offset != (int)handlerOffset && !module.MetadataReader.IsCompilersCatch(moveNext, (int)handlerOffset, version)
                || ThrownTypes(thread) is not { } thrown)
            {
                return null;
            }
            // Taken by no compiler's catch before, it still stands where it was thrown, where its stop shows it.
            bool atThrow = PassedOnAt(thread) < 0;
            if (caught.Offset != (int)handlerOffset)
            {
                if (atThrow && module.MetadataReader.SurelyCaughtAt(moveNext, frame.IP.pnOffset, caught.Offset, thrown, version) is int own)
                {
                    return CaughtByPerson(thread, new CatchAhead(module, moveNext, own, frame.TypeParameters), 0);
                }
                if (module.MetadataReader.MayCatchAt(moveNext, frame.IP.pnOffset, caught.Offset, thrown, version))
                {
                    return null;
                }
            }
            if (frame.TryGetArgument(0, out ICorDebugValue? stateMachine) < 0 || stateMachine is null)
            {
                return null;
            }
            if (caught.Recorded && !IsAsyncMain(module, moveNext))
            {
                // Only an async void method's catch is recorded but the async Main's: it hands the exception on to be thrown where the method was posted.
                return new SettledPastAwaits(ExceptionScenarios.HandledInExternalCode, null);
            }
            ICorDebugFrame? running = frame;
            List<ICorDebugFrame> stack = [.. FramesOnStack(thread)];
            for (int followed = 0; followed < AwaitersFollowed; followed++)
            {
                if (IsAsyncMain(module, moveNext))
                {
                    _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"An exception caught to fault a task on thread {thread.Id} goes on unhandled through {Numbers.Said(followed)} awaiting method(s) to the program's async Main"));
                    return new SettledPastAwaits(ExceptionScenarios.Unhandled, null);
                }
                if ((AwaiterOf(stateMachine) ?? (running is null ? null : CallerAwaiting(stack, running, module, moveNext)) ?? AwaitingElsewhere(stateMachine, module, moveNext))
                    is not { } next || next.Module.MetadataReader.AsyncCatch(next.MoveNext) is not { } nextCatch)
                {
                    return null;
                }
                int at = next.Running is ICorDebugILFrame caller ? caller.IP.pnOffset : ResumeOffset(next.Module, next.MoveNext, next.StateMachine) ?? -1;
                if (at < 0)
                {
                    return null;
                }
                if (atThrow && next.Module.MetadataReader.SurelyCaughtAt(next.MoveNext, at, nextCatch.Offset, thrown) is int handled)
                {
                    ICorDebugType[] arguments = next.Running is ICorDebugILFrame awaiting ? awaiting.TypeParameters : next.StateMachine.UnwrapDebugValueToObjectOrNull()?.ExactType.TypeParameters ?? [];
                    return CaughtByPerson(thread, new CatchAhead(next.Module, next.MoveNext, handled, arguments), followed + 1);
                }
                if (next.Module.MetadataReader.MayCatchAt(next.MoveNext, at, nextCatch.Offset, thrown))
                {
                    return null;
                }
                (module, moveNext, stateMachine, running) = (next.Module, next.MoveNext, next.StateMachine, next.Running);
                stack = next.Stack ?? stack;
            }
            return null;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"How an exception caught to fault a task on thread {thread.Id} goes on is unknown: {error.Message}"));
            return null;
        }
    }

    /// <summary>An exception known to be taken by the person's catch <paramref name="ahead"/>, past the awaits of as many
    /// methods awaiting each other as <paramref name="awaiters"/> says: handled in the user's code, where the catch's method
    /// is the user's; else left unknown, to be settled where its catch takes it.</summary>
    private SettledPastAwaits? CaughtByPerson(ICorDebugThread thread, CatchAhead ahead, int awaiters)
    {
        if (!IsUsersMethod(ahead.Module, ahead.MoveNext))
        {
            return null;
        }
        _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"An exception caught to fault a task on thread {thread.Id} is taken by the person's catch at IL offset {ahead.HandlerOffset} past {Numbers.Said(awaiters)} awaiting method(s): tried at its throw"));
        return new SettledPastAwaits(ExceptionScenarios.HandledInUserCode, ahead);
    }

    /// <summary>Whether a module's method is the user's, as <see cref="IsUserCodeFrame"/> says of a frame running it; every
    /// method is without Just My Code.</summary>
    private bool IsUsersMethod(ModuleInfo module, int methodToken)
    {
        if (!_justMyCode)
        {
            return true;
        }
        try
        {
            return module.IsUserCode && (module.Module.TryGetFunctionFromToken(methodToken, out ICorDebugFunction? function) is not Cor.S_OK
                || function is not ICorDebugFunction2 marked || marked.TryGetJMCStatus(out bool isJustMyCode) is not Cor.S_OK || isJustMyCode);
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return false;
        }
    }

    /// <summary>Whether a MoveNext is the program's async Main's, which its entry point waits on, catching nothing.</summary>
    private static bool IsAsyncMain(ModuleInfo module, int moveNext) => module.MetadataReader.ResolveManagedEntryPoint() is { MethodToken: var entry } && entry == moveNext;

    /// <summary>The method awaiting a state machine's task, by its own state machine, suspended at an await; null where
    /// the task has no such continuation.</summary>
    private Awaiting? AwaiterOf(ICorDebugValue stateMachine)
    {
        if (GetStateMachineTask(stateMachine)?.UnwrapDebugValueToObjectOrNull() is not { } task
            || task.FieldNamed("m_continuationObject") is not { } continuation
            || FindStateMachine(continuation, 0) is not { } awaiter
            || CreateSyntheticAsyncCallerFrame(awaiter) is not { } method)
        {
            return null;
        }
        return new Awaiting(method.Module, method.MoveNextToken, awaiter, null, null);
    }

    /// <summary>An async method awaiting a task: its module, its MoveNext and state machine, its frame where it is still
    /// to await (on <see cref="Stack"/>, its thread's frames) and null where it is suspended at its await.</summary>
    private sealed record Awaiting(ModuleInfo Module, int MoveNext, ICorDebugValue StateMachine, ICorDebugFrame? Running, List<ICorDebugFrame>? Stack);

    /// <summary>The async method on the thread's stack below one that has not yet yielded, which called it and awaits
    /// the task it returns in the same statement; null where its caller is no async method, or does not await it there.</summary>
    private Awaiting? CallerAwaiting(List<ICorDebugFrame> stack, ICorDebugFrame running, ModuleInfo module, int moveNext)
    {
        if (module.MetadataReader.GetStateMachineKickoffMethodToken(moveNext) is not int kickoff || RangeOf(running) is not { } range)
        {
            return null;
        }
        int at = stack.FindIndex(frame => RangeOf(frame) == range);
        int started = at < 0 ? -1 : stack.FindIndex(at + 1, frame => frame is ICorDebugILFrame il && il.Function.Token == kickoff && FindModule(il.Function.Module) == module);
        return started < 0 || stack.Skip(started + 1).OfType<ICorDebugILFrame>().FirstOrDefault() is not { } caller ? null : AwaitingIn(caller, stack);
    }

    /// <summary>The async method a frame runs, where it stands in the statement of its next await, before the await
    /// resumes: before it yields, or handing what it awaits its continuation; null for a frame of another method, or
    /// standing elsewhere.</summary>
    private Awaiting? AwaitingIn(ICorDebugILFrame caller, List<ICorDebugFrame> stack)
    {
        if (FindModule(caller.Function.Module) is not { } callerModule
            || callerModule.MetadataReader.GetStateMachineKickoffMethodToken(caller.Function.Token) is null
            || callerModule.MetadataReader.GetAsyncMethodSteppingInfo(caller.Function.Token, callerModule.MetadataReader.VersionOf(caller)) is not { } awaits
            || caller.TryGetArgument(0, out ICorDebugValue? stateMachine) < 0 || stateMachine is null)
        {
            return null;
        }
        int call = caller.IP.pnOffset;
        int? version = callerModule.MetadataReader.VersionOf(caller);
        uint? awaited = awaits.AwaitInfos.Where(a => a.ResumeOffset > call).OrderBy(a => a.ResumeOffset).Select(a => a.YieldOffset).Cast<uint?>().FirstOrDefault();
        bool sameStatement = awaited is { } yieldOffset
            && callerModule.MetadataReader.GetSourceLocationForOffset(caller.Function.Token, call, version) is { } statement
            && callerModule.MetadataReader.GetSourceLocationForOffset(caller.Function.Token, (int)yieldOffset, version) is { } awaiting
            && (statement.startLine, statement.startColumn) == (awaiting.startLine, awaiting.startColumn);
        return sameStatement ? new Awaiting(callerModule, caller.Function.Token, stateMachine, caller, stack) : null;
    }

    /// <summary>The async method still to await a task nothing awaits yet, on any thread: one whose statement called the state
    /// machine's method, which ran on another thread from its first await while its caller had yet to hand the task its
    /// continuation. It stands before the statement's await, the task's own first run or an awaiter of it in a frame of
    /// its own or above it, the task called on, or the task as the call it is right after returned it. Null for a task
    /// with a continuation, which says what awaits it, and where no thread holds it so.</summary>
    private Awaiting? AwaitingElsewhere(ICorDebugValue stateMachine, ModuleInfo module, int moveNext)
    {
        if (_process is not { } process || module.MetadataReader.GetStateMachineKickoffMethodToken(moveNext) is not int kickoff
            || GetStateMachineTask(stateMachine)?.UnwrapDebugValueToObjectOrNull() is not { } task
            || task.FieldNamed("m_continuationObject") is not ICorDebugReferenceValue { IsNull: true })
        {
            return null;
        }
        CORDB_ADDRESS awaited = task.Address;
        foreach (ICorDebugThread thread in process.EnumerateThreads())
        {
            if (AwaitingOn(thread, awaited, module, kickoff) is { } found)
            {
                _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"An exception's async method's task, with no continuation yet, is still to be awaited by the method its thread {thread.Id} runs"));
                return found;
            }
        }
        return null;
    }

    /// <summary>The async method on a thread still to await a task (<see cref="AwaitingElsewhere"/>): the first below the
    /// frames of the task's own method, where it or the frames above it hold the task. Null for a thread whose frames the
    /// runtime does not give.</summary>
    private Awaiting? AwaitingOn(ICorDebugThread thread, CORDB_ADDRESS task, ModuleInfo module, int kickoff)
    {
        try
        {
            List<ICorDebugFrame> stack = [.. FramesOnStack(thread)];
            List<ICorDebugILFrame> above = [];
            foreach (ICorDebugILFrame frame in stack.OfType<ICorDebugILFrame>())
            {
                if (FindModule(frame.Function.Module) is not { } frameModule || frameModule.MetadataReader.GetStateMachineKickoffMethodToken(frame.Function.Token) is null
                    || frame.TryGetArgument(0, out ICorDebugValue? machine) < 0 || machine is null || MadeFor(machine, task))
                {
                    above.Add(frame);
                    continue;
                }
                return CallsIn(frame, frameModule, module, kickoff) && AwaitingIn(frame, stack) is { } awaiting
                    && (above.Any(each => Holds(each, task, calledOn: true)) || Holds(frame, task, calledOn: false)
                        || above.Count == 0 && ReturnedHolds(frame, frameModule, task))
                    ? awaiting
                    : null;
            }
            return null;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Whether thread {thread.Id} is still to await an exception's task is unknown: {error.Message}"));
            return null;
        }
    }

    /// <summary>Whether the statement a frame stands in calls a method (a module's, by its token).</summary>
    private bool CallsIn(ICorDebugILFrame frame, ModuleInfo frameModule, ModuleInfo module, int method)
    {
        int token = frame.Function.Token;
        int? version = frameModule.MetadataReader.VersionOf(frame);
        return frameModule.MetadataReader.GetStartAndEndSequencePointIlOffsetsForIlOffset(token, frame.IP.pnOffset, version) is var (start, end)
            && frameModule.MetadataReader.CallSites(token, start, end > start ? end : int.MaxValue, version)
                .Any(call => call.Kind == ModuleMetadataReader.CallKind.Call && ResolveCalledMethod(frameModule, call.Token) is var (called, calledToken)
                    && called == module && calledToken == method);
    }

    /// <summary>Whether a frame's arguments or locals, as far as it has them, hold what is made for a task
    /// (<see cref="MadeFor"/>), or, <paramref name="calledOn"/>, its first argument is the task.</summary>
    private bool Holds(ICorDebugILFrame frame, CORDB_ADDRESS task, bool calledOn)
    {
        try
        {
            return calledOn && frame.TryGetArgument(0, out ICorDebugValue? first) >= 0 && first?.UnwrapDebugValueToObjectOrNull()?.Address == task
                || frame.EnumerateArguments().Concat((LocalsOf(frame).Locals ?? []).OfType<ICorDebugValue>()).Any(value => MadeFor(value, task));
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return false;
        }
    }

    /// <summary>Whether a frame standing right after a call of its statement has the task, or what is made for it, as the
    /// value that call returned.</summary>
    private static bool ReturnedHolds(ICorDebugILFrame frame, ModuleInfo module, CORDB_ADDRESS task)
    {
        int token = frame.Function.Token;
        int ip = frame.IP.pnOffset;
        int? version = module.MetadataReader.VersionOf(frame);
        return module.MetadataReader.GetStartAndEndSequencePointIlOffsetsForIlOffset(token, ip, version) is var (start, _)
            && module.MetadataReader.CallSites(token, start, ip + 1, version).Any(call => call.Kind == ModuleMetadataReader.CallKind.Call && Read(frame, call.Offset) is { } value
                && (value.UnwrapDebugValueToObjectOrNull()?.Address == task || MadeFor(value, task)));
    }

    /// <summary>Whether a value is made for a task: the state machine whose task it is, or an awaiter of it.</summary>
    private static bool MadeFor(ICorDebugValue value, CORDB_ADDRESS task)
    {
        try
        {
            return value.UnwrapDebugValueToObjectOrNull() is { } held
                && (GetStateMachineTask(value)?.UnwrapDebugValueToObjectOrNull()?.Address == task || held.FieldNamed("m_task")?.UnwrapDebugValueToObjectOrNull()?.Address == task);
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return false;
        }
    }

    /// <summary>Where a suspended async method goes on once what it awaits is done, the IL offset its await resumes at.</summary>
    private static int? ResumeOffset(ModuleInfo module, int moveNext, ICorDebugValue stateMachine) =>
        AwaitsAt(stateMachine) is int state && module.MetadataReader.GetAsyncMethodSteppingInfo(moveNext) is { } awaits && state < awaits.AwaitInfos.Count
            ? (int)awaits.AwaitInfos[state].ResumeOffset
            : null;

    /// <summary>The await a state machine is suspended at, its state from zero up; null for one running, done, or (an
    /// iterator's) left at a yield.</summary>
    internal static int? AwaitsAt(ICorDebugValue stateMachine) => StateOf(stateMachine) is int state and >= 0 ? state : null;

    /// <summary>The state a state machine is in, as its compiler numbers them; null where it could not be read.</summary>
    internal static int? StateOf(ICorDebugValue stateMachine) =>
        stateMachine.UnwrapDebugValueToObjectOrNull() is { } machine
            ? ModuleMetadataReader.StateFields.Select(name => ReadInt32Field(machine, name)).FirstOrDefault(state => state is not null)
            : null;

    /// <summary>The full names of the thread's exception's type and each type it derives from, as a catch names one;
    /// null where the thread has none.</summary>
    private static HashSet<string>? ThrownTypes(ICorDebugThread thread)
    {
        if (thread.TryGetCurrentException(out ICorDebugValue? exception) is not Cor.S_OK)
        {
            return null;
        }
        HashSet<string> names = new(StringComparer.Ordinal);
        for (ICorDebugType? type = exception.ExactType; type is not null; type = type.Base)
        {
            ICorDebugClass corClass = type.Class;
            names.Add(MetadataTypeNames.Of(corClass.Module.GetMetaDataInterface<IMetaDataImport>(), corClass.Token));
        }
        return names;
    }

    /// <summary>Whether the thread's exception is the one already known to go unhandled (<see cref="EndsUnhandled"/>),
    /// whose stop was told where it was thrown.</summary>
    private bool EndsUnhandledAlready(ICorDebugThread thread)
    {
        try
        {
            return _endsUnhandled is { } known && thread.TryGetCurrentException(out ICorDebugValue? exception) is Cor.S_OK
                && known.Dereference().Address == exception.UnwrapDebugValue().Address;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Whether thread {thread.Id}'s exception is the one known to go unhandled is unknown: {error.Message}"));
            return false;
        }
    }

    /// <summary>Notes the thread's exception as one known to go unhandled, held so its later stops as unhandled are known as
    /// its own however a collection moves it.</summary>
    private void EndsUnhandled(ICorDebugThread thread)
    {
        _endsUnhandled?.TryDispose();
        _endsUnhandled = thread.TryGetCurrentException(out ICorDebugValue? exception) is Cor.S_OK && exception.UnwrapDebugValue() is ICorDebugHeapValue2 thrown
            ? thrown.CreateHandle(CorDebugHandleType.HANDLE_STRONG)
            : null;
    }
}
