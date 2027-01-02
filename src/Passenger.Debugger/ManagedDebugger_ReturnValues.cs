using System.Globalization;
using System.Reflection.Metadata;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Models.Response;

namespace Passenger.Debugger;

/// <summary>What the calls a step ran returned, listed at the top of Variables ("Count() returned") and named for an
/// expression: $ReturnValue the last, $ReturnValue1 on in the order they returned. ICorDebug reads a call's value only
/// at the instruction after the call (ICorDebugCode3.GetReturnValueLiveOffset,
/// ICorDebugILFrame3.GetReturnValueForILOffset), so a step over puts a breakpoint there for each call of its statement,
/// and a step that returns to a caller reads the call it lands after; a step out of an async method reads what its task
/// completed with, or a runtime-async method's local its closing brace returns. Each value is kept past the stop, as the
/// registers it is read from are the program's again once it runs: a primitive as its bytes, a reference by a strong
/// handle, any other value type by one to a box of it the program makes.</summary>
public partial class ManagedDebugger
{
    /// <summary>A value a call returned: the label of the method, a handle to the value (none for null, for one not kept, or
    /// for a primitive no expression has named), a primitive's bytes, which its row shows, its type's name for an
    /// expression's alias, and why one was not kept.</summary>
    private sealed record ReturnedValue(string Method, ICorDebugHandleValue? Value, string TypeName, string AliasType, Words? Lost, Unboxed? Primitive = null);

    /// <summary>The values the last step's calls returned, in the order they returned, shown at that step's stop on the
    /// thread that stepped and forgotten when the program goes on.</summary>
    private readonly List<ReturnedValue> _returned = [];

    private int? _returnedThread;

    /// <summary>A step over's breakpoints after each call of its statement, where the call's value is still to be read: on
    /// the thread that steps, in the frame it steps in (a recursive call's own frame is another).</summary>
    private sealed record ReturnWatch(int ThreadId, StackRange Frame, IReadOnlyList<WatchedCall> Calls);

    private sealed record WatchedCall(ICorDebugFunctionBreakpoint Breakpoint, int CallOffset, string Method);

    private ReturnWatch? _returnWatch;

    /// <summary>The method a step began in (its label and return type), on its thread, and its caller's frame, to which the
    /// step returns when it goes past the method's end: what a returned row names where the runtime gives no value.</summary>
    private sealed record StepBegan(int ThreadId, StackRange Caller, string Method, string ReturnType);

    private StepBegan? _stepBegan;

    /// <summary>A returned row the runtime gave no value for, on the thread that stepped, with why, shown at the step's stop
    /// with the values.</summary>
    private (int ThreadId, StepBegan Method, Words Why)? _unshown;

    /// <summary>Watches the calls a step over of [start, end) of a frame will make for the values they return.</summary>
    private void WatchReturns(ICorDebugThread thread, ICorDebugILFrame frame, int start, int end)
    {
        EndReturnWatch();
        _readWatch = null;
        if (RangeOf(frame) is not { } range || frame is not ICorDebugNativeFrame native || FindModule(frame.Function.Module) is not { } module
            || native.TryGetCode(out ICorDebugCode? code) is not Cor.S_OK || code is not ICorDebugCode3 returns)
        {
            return;
        }
        (int ip, CorDebugMappingResult mapping) = frame.IP;
        int? version = module.MetadataReader.VersionOf(frame);
        // An awaited call's value is what its await gives, read where the await gives it, after any wait.
        List<ModuleMetadataReader.AwaitedCall> awaits = [.. module.MetadataReader.AwaitedCalls(frame.Function.Token, start, end, version)];
        List<WatchedCall> calls = [];
        // The runtime looks for a call in the IL it has, which the recorder moved: there what was recorded of each says its value.
        bool moved = Moved(module, frame.Function.Token);
        List<(int Offset, int Token, string Method)> read = [];
        foreach (ModuleMetadataReader.CallSite call in module.MetadataReader.CallSites(frame.Function.Token, start, end, version))
        {
            // A call before the stop has run already: the one the stop is right after (a step out's) included.
            bool toCome = call.Offset > ip || (call.Offset == ip && mapping.HasFlag(CorDebugMappingResult.MAPPING_EXACT));
            int given = awaits.FindIndex(awaited => awaited.Giving == call.Offset);
            if (call.Kind != ModuleMetadataReader.CallKind.Call || !toCome || awaits.Any(awaited => awaited.Awaited == call.Offset || awaited.Configured == call.Offset)
                || module.MetadataReader.DescribeCall(given < 0 ? call.Token : awaits[given].AwaitedToken) is not { } called
                || module.MetadataReader.DescribeCall(call.Token) is not { ReturnType: not "void" }
                || given < 0 && (IsCompilersOwn(called) || IsCompilersAccessor(module, called, call.Token)))
            {
                continue;
            }
            if (moved)
            {
                read.Add((call.Offset, call.Token, MethodLabel(called)));
                continue;
            }
            uint[] offsets = new uint[4];
            int found = returns.TryGetReturnValueLiveOffset(checked((uint)call.Offset), (uint)offsets.Length, out uint fetched, offsets);
            if (found is not Cor.S_OK)
            {
                _logger?.Invoke($"No place to read what the call at IL_{call.Offset:X4} returns: 0x{found:X8}");
                continue;
            }
            _logger?.Invoke($"Watching IL_{call.Offset:X4}, {called.Name}, at native {string.Join(", ", offsets.Take((int)Math.Min(fetched, (uint)offsets.Length)))}");
            foreach (uint offset in offsets.Take((int)Math.Min(fetched, (uint)offsets.Length)))
            {
                ICorDebugFunctionBreakpoint breakpoint = code.CreateBreakpoint(checked((int)offset));
                breakpoint.Activate(true);
                calls.Add(new WatchedCall(breakpoint, call.Offset, MethodLabel(called)));
            }
        }
        WatchReads(thread, frame, module, version, read);
        _returnWatch = calls.Count == 0 ? null : new ReturnWatch(thread.Id, range, calls);
    }

    /// <summary>The step's statement goes on after an await in its run resumed on this thread, in a frame of its own: the
    /// calls the statement makes after the await are watched there, and the values its calls returned before are kept.</summary>
    private void FollowReturnWatch(ICorDebugThread thread)
    {
        if (_returnWatch is { } watch && StoppedFrame(thread) is { } frame && RangeOf(frame) is { } range)
        {
            _returnWatch = watch with { ThreadId = thread.Id, Frame = range };
        }
        FollowReads(thread);
        if (_returnedThread is not null)
        {
            _returnedThread = thread.Id;
        }
    }

    /// <summary>The call a breakpoint is after, when it is one of the step's.</summary>
    private WatchedCall? WatchedCallOf(ICorDebugFunctionBreakpoint breakpoint) => _returnWatch?.Calls.FirstOrDefault(call => call.Breakpoint == breakpoint);

    /// <summary>Reads what a watched call returned, when the thread is the stepping one, in the frame it steps in. A struct's
    /// box is made by code the debugger runs in the program, after which the step's stepper never stops (it ran on to the
    /// next exception handler): it is put aside first, and a stepper made anew steps on through the rest of the statement,
    /// once the box's evaluation has returned where it was left running.</summary>
    private async Task TakeWatchedReturn(ICorDebugThread thread, WatchedCall call)
    {
        if (_returnWatch is not { } watch || thread.Id != watch.ThreadId || TopFrame(thread) is not ICorDebugILFrame frame
            || RangeOf(frame) != watch.Frame || Read(frame, call.CallOffset) is not { } value)
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The breakpoint after the call at IL_{call.CallOffset:X4} on thread {thread.Id} is not the step's: another frame's, or no value is there"));
            return;
        }
        if (value is ICorDebugReferenceValue || IsPrimitive(value.ExactType) || _stepper is not { } stepper)
        {
            await Take(thread, value, call.Method);
            return;
        }
        stepper.Deactivate();
        _stepper = null;
        try
        {
            await Take(thread, value, call.Method);
        }
        finally
        {
            if (!StepsAfterEvaluation(thread.Id, StepType.StepOver))
            {
                SetupStepper(thread, StepType.StepOver);
            }
        }
    }

    /// <summary>A step that returned to a caller (a step out, or a step past a method's end) stops right after the call that
    /// returned: its value is read there, from the one call of the statement the runtime finds the frame right after. A
    /// struct's box, which runs the program, may leave its evaluation running above the frame.</summary>
    private async Task TakeValueReturnedTo(ICorDebugThread thread, ICorDebugILFrame frame)
    {
        if (FindModule(frame.Function.Module) is not { } module)
        {
            return;
        }
        int token = frame.Function.Token;
        if (Moved(module, token) && await TakeRecordedReturn(thread))
        {
            return;
        }
        (int ip, CorDebugMappingResult mapping) = frame.IP;
        int? version = module.MetadataReader.VersionOf(frame);
        if (module.MetadataReader.GetStartAndEndSequencePointIlOffsetsForIlOffset(token, ip, version) is not var (start, end))
        {
            return;
        }
        // The stop's IL offset is where its statement's code begins, not the call it is after: every call of it is asked.
        foreach (ModuleMetadataReader.CallSite call in module.MetadataReader.CallSites(token, start, end > start ? end : int.MaxValue, version).Reverse())
        {
            if (call.Kind == ModuleMetadataReader.CallKind.Call && module.MetadataReader.DescribeCall(call.Token) is { ReturnType: not "void" } called
                && !IsCompilersOwn(called) && await ReadReturnedValue(thread, frame, call.Offset, MethodLabel(called)))
            {
                return;
            }
        }
        _logger?.Invoke($"No call of the statement at IL_{start:X4} returned to IL_{ip:X4} ({mapping}) has a value the runtime gives");
        if (_stepBegan is { } began && began.ThreadId == thread.Id && RangeOf(frame) == began.Caller
            && frame.Function.Module.Module2.TryGetJITCompilerFlags(out CorDebugJITCompilerFlags flags) is Cor.S_OK && flags == CorDebugJITCompilerFlags.CORDEBUG_JIT_DEFAULT)
        {
            // Code compiled for running, not debugging (an optimized build's): the JIT marks no place where a call's value is.
            _unshown = (thread.Id, began, DebuggerWords.ReturnedNotShownOptimized(module.ModuleName));
        }
    }

    /// <summary>The label of the async method whose state machine a frame runs, where its task gives a value (a Task&lt;T&gt;'s
    /// or a ValueTask&lt;T&gt;'s): what a step out of it lists once its caller has the value (<see cref="TakeTaskResult"/>).</summary>
    internal string? AsyncMethodGivingValue(ICorDebugILFrame frame) =>
        FindModule(frame.Function.Module) is { } module && module.MetadataReader.GetStateMachineKickoffMethodToken(frame.Function.Token) is int kickoff
        && module.MetadataReader.DescribeCall(kickoff) is { ReturnType: not ("void" or "Task" or "ValueTask") } method
            ? MethodLabel(method)
            : null;

    /// <summary>What a step out of an async method lists, read where its caller's await is told the method's task has
    /// completed (Task.NotifyDebuggerOfWaitCompletion, its this the task): the task's result, kept as a call's value is.
    /// Nothing for a task without one (a Task's, whose result is the runtime's VoidTaskResult).</summary>
    internal void TakeTaskResult(ICorDebugThread thread, string method)
    {
        ICorDebugValue? result;
        try
        {
            result = thread.ActiveFrame is ICorDebugILFrame frame && frame.Arguments is [ICorDebugReferenceValue { IsNull: false } task, ..]
                && task.Dereference() is ICorDebugObjectValue completed
                    ? ResultOf(completed)
                    : null;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke($"What {method}'s task completed with could not be read: {error.Message}");
            return;
        }
        if (result is null)
        {
            _logger?.Invoke($"{method}'s task completed with no value to show");
            return;
        }
        // The await's notice is no place to run code.
        TakeWithoutRunning(thread, result, method);
    }

    /// <summary>Keeps what a method a step leaves returned, read where its thread can run no code, or should not as its
    /// step goes on: a struct is boxed at the step's stop (<see cref="BoxUnboxed"/>).</summary>
    internal void TakeWithoutRunning(ICorDebugThread thread, ICorDebugValue value, string method)
    {
        TakeOn(thread);
        (ReturnedValue? kept, Unboxed? unboxed) = Taken(value, method);
        if (unboxed is not null)
        {
            _unboxed = unboxed;
        }
        else
        {
            _returned.Add(kept!);
        }
    }

    /// <summary>A struct a step read where no code could run to box it, boxed at the step's stop.</summary>
    private Unboxed? _unboxed;

    /// <summary>Boxes the value a step read where no code could run, now that the step has stopped where code runs, on the
    /// thread it goes on with, whose values it joins.</summary>
    internal async Task BoxUnboxed(ICorDebugThread thread)
    {
        if (_unboxed is not { } value)
        {
            return;
        }
        _unboxed = null;
        _returnedThread = thread.Id;
        _returned.Add(await Box(value, thread));
    }

    /// <summary>The label of a runtime-async method a frame runs, where its task gives a value: what a step out of it lists,
    /// read where it returns (<see cref="ModuleMetadataReader.ReturnsOfLocals"/>).</summary>
    internal string? RuntimeAsyncMethodGivingValue(ICorDebugILFrame frame) =>
        FindModule(frame.Function.Module) is { } module && module.MetadataReader.DescribeCall(frame.Function.Token) is { ReturnType: not ("void" or "Task" or "ValueTask") } method
            ? MethodLabel(method)
            : null;

    /// <summary>A task's result, the m_result its Task&lt;TResult&gt; holds; null for a task without one.</summary>
    private ICorDebugValue? ResultOf(ICorDebugObjectValue task)
    {
        for (ICorDebugType? type = task.ExactType; type is not null; type = type.Base)
        {
            ICorDebugClass declaring = type.Class;
            mdFieldDef field = declaring.FieldNamed("m_result");
            if (field.IsNil)
            {
                continue;
            }
            return FindModule(declaring.Module, reread: false) is { } module && IsCoreLib(module) && type.TypeParameters is [var resultType]
                && GetCorDebugTypeFriendlyName(resultType) != "System.Threading.Tasks.VoidTaskResult"
                    ? task.GetFieldValue(declaring, field)
                    : null;
        }
        return null;
    }

    /// <summary>The method a step begins in on a thread and its caller's frame; none where it returns nothing or has no caller.</summary>
    private StepBegan? BeganIn(ICorDebugThread thread)
    {
        ICorDebugILFrame[] frames = [.. EnumerateFramesForThread(thread).OfType<ICorDebugILFrame>().Take(2)];
        return frames is [var top, var caller] && RangeOf(caller) is { } range && FindModule(top.Function.Module) is { } module
            && module.MetadataReader.DescribeCall(top.Function.Token) is { ReturnType: not "void" } method
            ? new StepBegan(thread.Id, range, MethodLabel(method), method.ReturnType)
            : null;
    }

    /// <summary>Reads and keeps what the call at an IL offset of a frame returned; false when the frame is not right after
    /// that call. The frame is the program's no longer once a value type's box is made.</summary>
    private async Task<bool> ReadReturnedValue(ICorDebugThread thread, ICorDebugILFrame frame, int callOffset, string method)
    {
        if (Read(frame, callOffset) is not { } value)
        {
            return false;
        }
        await Take(thread, value, method);
        return true;
    }

    /// <summary>What the call at an IL offset of a frame returned, read from the registers, one returned by reference as what
    /// it refers to, so a struct is known for one before code is run to box it (#3817); null when the frame is not right after
    /// that call.</summary>
    private static ICorDebugValue? Read(ICorDebugILFrame frame, int callOffset)
    {
        if (frame is not ICorDebugILFrame3 returns || returns.TryGetReturnValueForILOffset(checked((uint)callOffset), out ICorDebugValue? value) is not Cor.S_OK)
        {
            return null;
        }
        return Referred(value);
    }

    /// <summary>What a reference to a variable refers to; the value itself for any other, or for one that refers to nothing.</summary>
    private static ICorDebugValue Referred(ICorDebugValue value) =>
        value is ICorDebugReferenceValue { Type: CorElementType.BYREF, IsNull: false } byReference && byReference.TryDereference(out ICorDebugValue? referred) is Cor.S_OK
            ? referred : value;

    private async Task Take(ICorDebugThread thread, ICorDebugValue value, string method)
    {
        TakeOn(thread);
        _returned.Add(await Keep(value, thread, method));
    }

    /// <summary>Makes the thread's the values listed, forgetting another's.</summary>
    private void TakeOn(ICorDebugThread thread)
    {
        if (_returnedThread != thread.Id)
        {
            ForgetReturnedValues();
            _returnedThread = thread.Id;
        }
    }

    /// <summary>A value read from the registers, kept past the stop: a primitive as its bytes, a reference by a strong handle
    /// to its object, a struct by one to a box of it made by the program (its bytes read first, as the box's making runs
    /// the program).</summary>
    private async Task<ReturnedValue> Keep(ICorDebugValue value, ICorDebugThread thread, string method)
    {
        (ReturnedValue? kept, Unboxed? unboxed) = Taken(value, method);
        return unboxed is null ? kept! : await Box(unboxed, thread);
    }

    /// <summary>A value type read but not yet boxed, which takes code run in the program: a struct, which a thread stopped
    /// where none can run boxes later, or a primitive, boxed only for an expression. Its method, its type and its bytes.</summary>
    private sealed record Unboxed(string Method, ICorDebugType Type, byte[] Bytes, string TypeName, string AliasType);

    /// <summary>A value read without running the program: a reference kept by a strong handle, a primitive kept as its bytes,
    /// a struct as its bytes for <see cref="Box"/>; a value that cannot be read, kept as lost, saying why.</summary>
    private (ReturnedValue? Kept, Unboxed? Unboxed) Taken(ICorDebugValue value, string method)
    {
        ICorDebugType type = value.ExactType;
        string typeName = GetCorDebugTypeFriendlyName(type);
        string aliasType = AliasTypeName(type);
        try
        {
            if (value is ICorDebugReferenceValue reference)
            {
                return (reference.IsNull
                    ? new ReturnedValue(method, null, typeName, aliasType, null)
                    : new ReturnedValue(method, ((ICorDebugHeapValue2)reference.Dereference()).CreateHandle(CorDebugHandleType.HANDLE_STRONG), typeName, aliasType, null), null);
            }
            byte[] bytes = (value.UnwrapDebugValue() as ICorDebugGenericValue ?? throw new DebuggerException(DebuggerWords.ReturnedNotWhole(typeName))).GetValueAsBytes();
            Unboxed read = new(method, type, bytes, typeName, aliasType);
            // A primitive's bytes hold no reference a collection could move, so they stay good however the program runs.
            return IsPrimitive(type) ? (new ReturnedValue(method, null, typeName, aliasType, null, read), null) : (null, read);
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke($"What {method} returned could not be kept: {error.Message}");
            return (new ReturnedValue(method, null, typeName, aliasType, DebuggerWords.ReturnedNotKept(DebuggerException.Of(error))), null);
        }
    }

    /// <summary>Whether a type is one of the runtime's primitives (a number, a bool or a char), whose row is its bytes.</summary>
    private static bool IsPrimitive(ICorDebugType type) => MetadataTypeNames.PrimitiveOf(type.Type) is { IsPrimitiveValue: true };

    /// <summary>A struct kept in a box the program makes; one whose box could not be made, kept as lost, saying why.</summary>
    private async Task<ReturnedValue> Box(Unboxed value, ICorDebugThread thread)
    {
        try
        {
            return new ReturnedValue(value.Method, await Boxed(value, thread), value.TypeName, value.AliasType, null);
        }
        catch (Exception error) when (error is EvalException || Failures.OfRuntime(error))
        {
            _logger?.Invoke($"What {value.Method} returned could not be kept: {error.Message}");
            return new ReturnedValue(value.Method, null, value.TypeName, value.AliasType, DebuggerWords.ReturnedBoxUnmade(DebuggerException.Of(error)));
        }
    }

    /// <summary>A value type's bytes in a box the program makes, kept by a strong handle; throws why it could not be made.</summary>
    private async Task<ICorDebugHandleValue> Boxed(Unboxed value, ICorDebugThread thread)
    {
        (_, ICorDebugType type, byte[] bytes, string typeName, _) = value;
        if (HoldsBoxes)
        {
            await HoldForInput(thread, DebuggerWords.HeldTheBox);
        }
        ICorDebugClass boxClass = type.Type is CorElementType.VALUETYPE
            ? type.Class
            : CorElementToValueClassMap.GetValueOrDefault(type.Type) ?? throw new DebuggerException(DebuggerWords.NoBoxClass(typeName));
        ICorDebugType[] typeArguments = type.TypeParameters;
        ICorDebugValue boxed = await thread.CreateEval().NewParameterizedObjectNoConstructorAsync(ProcessRuntimeEventsUntilEvalEvent, EvalStatus, boxClass,
            typeArguments.Length, typeArguments.Length == 0 ? null : typeArguments, throwOnException: true) ?? throw new DebuggerException(DebuggerWords.ReturnedNotBoxed(typeName));
        ICorDebugHandleValue handle = boxed as ICorDebugHandleValue ?? ((ICorDebugHeapValue2)boxed.UnwrapDebugValue()).CreateHandle(CorDebugHandleType.HANDLE_STRONG);
        ((ICorDebugGenericValue)handle.UnwrapDebugValue()).SetValue(bytes);
        return handle;
    }

    /// <summary>A test's hold's wait (<see cref="HoldsBoxes"/>, <see cref="HoldsAsyncSteps"/>), before <paramref name="what"/>
    /// runs code in the program: Console's Read run on the thread, which returns only once the program is given input.</summary>
    internal async Task HoldForInput(ICorDebugThread thread, Words what)
    {
        ModuleInfo console = _modules.Values.FirstOrDefault(module => module.ModuleName == Runtime.ConsoleLibrary)
            ?? throw new DebuggerException(DebuggerWords.ConsoleNotLoaded(what));
        IMetaDataImport metadata = console.Module.GetMetaDataInterface<IMetaDataImport>();
        mdTypeDef type = metadata.FindTypeDefByNameOrNull("System.Console", mdToken.Nil) ?? throw new DebuggerException(DebuggerWords.ConsoleTypeMissing);
        ICorDebugFunction read = console.Module.GetFunctionFromToken(metadata.FindMethod(type, "Read", 0, 0));
        _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Held: {what.English} on thread {thread.Id} waits for the program's input first"));
        ICorDebugValue? got = await thread.CreateEval().CallParameterizedFunctionAsync(ProcessRuntimeEventsUntilEvalEvent, EvalStatus, read, 0, null, 0, [], throwOnException: true);
        if (got is ICorDebugHandleValue handle)
        {
            handle.TryDispose();
        }
    }

    /// <summary>A call the compiler wrote rather than the user: an await's (GetAwaiter, IsCompleted, GetResult, or a
    /// runtime-async method's AsyncHelpers.Await), an interpolated string's or one of its own helpers' (an inline array's
    /// element, which a params span's arguments are written to), or a conversion the code doesn't write, whose values no one
    /// asked for.</summary>
    private static bool IsCompilersOwn(ModuleMetadataReader.CalledMethod called)
    {
        string type = CSharpTypeNames.WithoutTypeArguments(called.DeclaringType) ?? "";
        return called.Name is "GetAwaiter" or "op_Implicit" || type.EndsWith("Awaiter", StringComparison.Ordinal) || type.EndsWith("Awaitable", StringComparison.Ordinal)
            || type.EndsWith("MethodBuilder", StringComparison.Ordinal) || type is "DefaultInterpolatedStringHandler" or "AsyncHelpers" or "<PrivateImplementationDetails>";
    }

    /// <summary>A call of a property's getter the compiler wrote (an auto-property's, a record's), whose value is its field's,
    /// which the value's own row shows: no one asked for it, as a recording leaves it out.</summary>
    private bool IsCompilersAccessor(ModuleInfo module, ModuleMetadataReader.CalledMethod called, int token) =>
        called.Name.StartsWith("get_", StringComparison.Ordinal) && ResolveCalledMethod(module, token) is var (owner, method) && owner.MetadataReader.IsCompilerGenerated(method);

    /// <summary>The method a call names as its row names it: a property's accessor by the property, an operator by its sign, a
    /// local function by its own name, anything else by its name and "()".</summary>
    private static string MethodLabel(ModuleMetadataReader.CalledMethod called)
    {
        string name = called.Name;
        if (name.StartsWith("get_", StringComparison.Ordinal) || name.StartsWith("set_", StringComparison.Ordinal))
        {
            return name[4..];
        }
        return CSharpOperators.SignOf(name, called.ReturnType) ?? $"{FrameNames.WrittenName(name, called.WrittenIn)}()";
    }

    /// <summary>The return values' rows, at the top of the frame a step stopped in.</summary>
    private async Task AddReturnedValues(List<VariableInfo> result, ThreadId threadId, FrameStackDepth stackDepth)
    {
        if (stackDepth.Value == 0 && _unshown is (int unshownThread, StepBegan method, Words why) && unshownThread == threadId.Value)
        {
            Words unshownName = ReturnedRow(method.Method);
            result.Add(FailedRow(unshownName.English, why, method.ReturnType));
            NameRows(result, result.Count - 1, unshownName);
        }
        if (stackDepth.Value != 0 || _returnedThread != threadId.Value)
        {
            return;
        }
        for (int i = 0; i < _returned.Count; i++)
        {
            ReturnedValue returned = _returned[i];
            Words named = ReturnedRow(returned.Method);
            string name = named.English;
            string evaluateName = ReturnValueName(i);
            int first = result.Count;
            await AddReturnedValue(result, returned, name, evaluateName, threadId, stackDepth);
            NameRows(result, first, named);
        }
    }

    /// <summary>The row of one value a step's calls returned, named <paramref name="name"/>, reached by <paramref name="evaluateName"/>.</summary>
    private async Task AddReturnedValue(List<VariableInfo> result, ReturnedValue returned, string name, string evaluateName, ThreadId threadId, FrameStackDepth stackDepth)
    {
        if (returned.Lost is { } lost)
        {
            // Never kept, so running anything again cannot bring it back: the row offers no run with every thread let go.
            result.Add(new VariableInfo { Name = name, EvaluateName = evaluateName, Value = lost.English, Failure = lost, Type = returned.TypeName, PresentationHint = FailedRead, VariablesReference = 0 });
            return;
        }
        if (returned.Primitive is { } primitive)
        {
            // Its bytes, written as a local of its type is: no code runs for it.
            result.Add(new VariableInfo { Name = name, EvaluateName = evaluateName, Value = PrimitiveText(primitive.Type.Type, primitive.Bytes), Type = returned.TypeName, VariablesReference = 0 });
            return;
        }
        if (returned.Value is not { } handle)
        {
            result.Add(new VariableInfo { Name = name, EvaluateName = evaluateName, Value = "null", Type = returned.TypeName, VariablesReference = 0 });
            return;
        }
        // Opens by a handle of its own, which goes with the stop's rows: the object read without one is void once another row runs code.
        await WithFailureHandling(result, name, async () =>
        {
            ICorDebugHandleValue? opened = null;
            VariableInfo row = await ValueRow(name, evaluateName, handle, threadId, stackDepth,
                opens: () => opened = ((ICorDebugHeapValue2)handle.Dereference()).CreateHandle(CorDebugHandleType.HANDLE_STRONG));
            if (opened is not null && !ReferenceEquals(_variableManager.GetReference(row.VariablesReference)?.ObjectValue, opened))
            {
                opened.TryDispose();
            }
            result.Add(row);
        });
    }

    /// <summary>The name of the row of what a call returned, by its method's label (<see cref="MethodLabel"/>), in words.</summary>
    private static Words ReturnedRow(string method) => DebuggerWords.ReturnedRow(Words.Verbatim(method));

    /// <summary>Gives the rows from <paramref name="from"/> on the debugger's words for their name, its English theirs already.</summary>
    private static void NameRows(List<VariableInfo> rows, int from, Words name)
    {
        for (int at = from; at < rows.Count; at++)
        {
            rows[at].NameWords = name;
        }
    }

    /// <summary>Whether a stopped thread's top frame has return values to show.</summary>
    private bool HasReturnedValues(ThreadId threadId, FrameStackDepth stackDepth) =>
        stackDepth.Value == 0 && (_returnedThread == threadId.Value && _returned.Count > 0 || _unshown?.ThreadId == threadId.Value);

    /// <summary>An expression's name for the i-th value returned (from zero): $ReturnValue for the last, $ReturnValue1 on
    /// for the others, in the order they returned.</summary>
    private string ReturnValueName(int index) => index == _returned.Count - 1 ? DapRows.ReturnValue : string.Create(CultureInfo.InvariantCulture, $"{DapRows.ReturnValue}{index + 1}");

    /// <summary>The value an expression's $ReturnValue (0: the last) or $ReturnValueN (from one) names on a thread, and
    /// whether there is one: a null value is there, with no handle. A primitive is boxed the first time an expression names
    /// it, as the expression takes it as an object; one not kept, or whose box cannot be made, throws why.</summary>
    internal async Task<(bool Found, ICorDebugHandleValue? Value)> ReturnedValueAsync(ThreadId threadId, int index)
    {
        if (_returnedThread != threadId.Value || _returned.Count == 0 || index < 0 || index > _returned.Count)
        {
            return (false, null);
        }
        int at = index == 0 ? _returned.Count - 1 : index - 1;
        ReturnedValue returned = _returned[at];
        if (returned.Lost is { } why)
        {
            throw new EvalException(why);
        }
        if (returned is { Value: null, Primitive: { } primitive })
        {
            ICorDebugHandleValue boxed = await Boxed(primitive, _process!.GetThread(threadId.Value));
            if (_returnedThread != threadId.Value || at >= _returned.Count || _returned[at] != returned)
            {
                // Let go of while it was boxed, as the program went on.
                boxed.TryDispose();
                return (false, null);
            }
            _returned[at] = returned = returned with { Value = boxed };
        }
        return (true, returned.Value);
    }

    /// <summary>The return values' names and types, for the expression compiler's aliases: $ReturnValue, then $ReturnValue1 on.</summary>
    internal IReadOnlyList<(string Name, string Type)> ReturnValueAliases(ThreadId threadId) => _returnedThread != threadId.Value || _returned.Count == 0
        ? []
        : [(DapRows.ReturnValue, _returned[^1].AliasType), .. _returned.Select((returned, i) => (string.Create(CultureInfo.InvariantCulture, $"{DapRows.ReturnValue}{i + 1}"), returned.AliasType))];

    /// <summary>A $ReturnValue name's index (0 for $ReturnValue), any letter case, as Roslyn's expression compiler reads it.</summary>
    internal static int? ReturnValueIndex(string expression)
    {
        if (!expression.StartsWith(DapRows.ReturnValue, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }
        string rest = expression[DapRows.ReturnValue.Length..];
        return rest.Length == 0 ? 0 : rest.All(char.IsAsciiDigit) && int.TryParse(rest, out int index) && index > 0 ? index : null;
    }

    private void EndReturnWatch()
    {
        _recorder?.Write64(RecorderLayout.Header.Stepped, 0);
        if (_returnWatch is not { } watch)
        {
            return;
        }
        _returnWatch = null;
        foreach (WatchedCall call in watch.Calls)
        {
            call.Breakpoint.TryActivate(false);
        }
    }

    /// <summary>Lets go of the last step's return values, as the program goes on from its stop.</summary>
    private void ForgetReturnedValues()
    {
        foreach (ReturnedValue returned in _returned)
        {
            returned.Value?.TryDispose();
        }
        _returned.Clear();
        _returnedThread = null;
        _unshown = null;
        _unboxed = null;
    }

    /// <summary>A type's assembly-qualified name, as the expression compiler takes an alias's type: the program's own
    /// assemblies by their full names, a generic type's arguments within, object for what has no such name.</summary>
    internal string AliasTypeName(ICorDebugType type)
    {
        try
        {
            (string name, string assembly) = ReflectionName(type);
            return $"{name}, {assembly}";
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return typeof(object).AssemblyQualifiedName!;
        }
    }

    private (string Name, string Assembly) ReflectionName(ICorDebugType type)
    {
        string? primitive = MetadataTypeNames.PrimitiveOf(type.Type)?.SystemName;
        if (primitive is not null)
        {
            ModuleInfo coreLib = CoreLib ?? throw new DebuggerException(CoreLibNotLoaded);
            return (primitive, AssemblyName(coreLib));
        }
        if (type.Type is CorElementType.SZARRAY or CorElementType.ARRAY)
        {
            (string element, string assembly) = ReflectionName(type.FirstTypeParameter);
            return (type.Type is CorElementType.SZARRAY ? $"{element}[]" : $"{element}[{new string(',', type.Rank - 1)}]", assembly);
        }
        if (type.Type is not (CorElementType.CLASS or CorElementType.VALUETYPE))
        {
            throw new DebuggerException(DebuggerWords.NoReflectionName(Words.Named(type.Type)));
        }
        ICorDebugClass @class = type.Class;
        ModuleInfo module = FindModule(@class.Module) ?? throw new InvalidOperationException(ModuleWithoutMetadata);
        MetadataReader reader = module.MetadataReader.PeMetadataReader;
        string name = MetadataTypeNames.Of(reader, (TypeDefinitionHandle)System.Reflection.Metadata.Ecma335.MetadataTokens.Handle(@class.Token), '+');
        ICorDebugType[] arguments = type.TypeParameters;
        if (arguments.Length > 0)
        {
            name += $"[{string.Join(",", arguments.Select(argument => ReflectionName(argument)).Select(argument => $"[{argument.Name}, {argument.Assembly}]"))}]";
        }
        return (name, AssemblyName(module));

        static string AssemblyName(ModuleInfo module)
        {
            MetadataReader reader = module.MetadataReader.PeMetadataReader;
            return reader.IsAssembly ? reader.GetAssemblyDefinition().GetAssemblyName().FullName : module.ModuleName;
        }
    }
}
