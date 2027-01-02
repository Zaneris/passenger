using System.Globalization;
using Passenger.Debugger.Interop;
using System.Diagnostics;
using Passenger.Dap;

namespace Passenger.Debugger;

public enum StepType
{
    StepIn,
    StepOver,
    StepOut
}

internal sealed partial class AsyncStepper
{
    private readonly ManagedDebugger _debugger;
    private class AsyncBreakpoint
    {
        public ICorDebugFunctionBreakpoint? Breakpoint;
        public CORDB_ADDRESS ModuleAddress;
        public mdMethodDef MethodToken;
        public uint ILOffset;

        /// <summary>Those beside it in the other copy of a loop the recorder laid twice.</summary>
        public IReadOnlyList<ICorDebugFunctionBreakpoint> InCopies = [];

        public bool Is(ICorDebugFunctionBreakpoint hit) => Breakpoint == hit || InCopies.Contains(hit);

        public void Deactivate()
        {
            // A breakpoint the runtime cannot deactivate is one whose module or process has gone, with nothing left to stop.
            Breakpoint?.TryActivate(false);
            foreach (ICorDebugFunctionBreakpoint each in InCopies)
            {
                each.TryActivate(false);
            }
        }

        public void Dispose()
        {
            Deactivate();
        }
    }

    /// <summary>A step over (or into) an await: from its line on the thread that steps, to the line after it on whichever
    /// thread the method's run goes on.</summary>
    private class AsyncStep
    {
        public int ThreadId;
        public StepType InitialStepType;
        public uint ResumeOffset;

        /// <summary>The method's code the step's breakpoints are set in, where it stepped from.</summary>
        public required ICorDebugCode Code;
        public CORDB_ADDRESS ModuleAddress;
        public mdMethodDef MethodToken;

        /// <summary>Where the stepping thread leaves the method at the await, before the awaiter is told to go on with it.</summary>
        public AsyncBreakpoint? Yield;

        /// <summary>Where the method's runs go on after the await: set as the step begins when its run is told by its state
        /// machine, else as the stepping thread leaves the method.</summary>
        public AsyncBreakpoint? Resume;

        /// <summary>Which run of the method the step is in; none when it could not be told, and the method's first resume
        /// is then the step's.</summary>
        public RunId? Run;

        public void Dispose()
        {
            Yield?.Dispose();
            Resume?.Dispose();
            Run?.Handle.TryDispose();
        }
    }

    /// <summary>A run of an async method, by a strong handle compared by address at a stop: its state machine where that
    /// is a class (a Debug build's), read with nothing run in the program, else the id its builder gives a debugger.</summary>
    private sealed record RunId(ICorDebugHandleValue Handle, bool IsStateMachine);

    // Every call comes under the engine's lock (a request or a runtime event at a time), so the stepper needs no lock of its own.
    private AsyncStep? _currentAsyncStep;
    private AsyncBreakpoint? _notifyDebuggerBreakpoint;

    /// <summary>Whether an async step waits at its breakpoints for its run to go on, on whichever thread.</summary>
    public bool Steps => _currentAsyncStep is not null || _runtimeStep is not null || _notifyDebuggerBreakpoint is not null || _consumerWait is not null;

    /// <summary>A step from an async iterator waiting for its consumer to take what the iterator gives next (an item at
    /// its yield, or its end): the iterator's run, by a strong handle, its MoveNextAsync, and the breakpoints where that is
    /// handed over.</summary>
    private sealed record ConsumerWait(ICorDebugHandleValue Iterator, CORDB_ADDRESS Module, int MoveNext, int? MoveNextAsync, IReadOnlyList<AsyncBreakpoint> HandOvers);

    private ConsumerWait? _consumerWait;

    /// <summary>Whether the step waits for an async iterator's consumer to take what it gives next, however the frame the
    /// step left returns: its consumer goes on in the step's run, or later on a thread of its own.</summary>
    public bool WaitsForConsumer => _consumerWait is not null;

    /// <summary>The label of the async method a step out leaves through its builder, while its task gives a value: listed as
    /// what it returned once its caller's await is told the task has completed.</summary>
    private string? _steppedOutOf;

    public AsyncStepper(ManagedDebugger debugger)
    {
        _debugger = debugger;
    }

    /// <summary>Asks an async method's builder to have its task tell the debugger as its caller's await completes; a builder
    /// that cannot be asked (a ValueTask's) gives its task, which is asked itself.</summary>
    private async Task<bool> SetNotificationForWaitCompletion(ICorDebugValue builder, ICorDebugThread thread)
    {
        ICorDebugHandleValue? task = null;
        try
        {
            if (ManagedDebugger.HoldsAsyncSteps)
            {
                await _debugger.HoldForInput(thread, DebuggerWords.HeldStepOutAsk);
            }
            ICorDebugObjectValue objectValue = builder.UnwrapDebugValueToObject();

            ICorDebugEval eval = thread.CreateEval();
            ICorDebugValue boolValue = eval.NewBooleanValue(true);

            ICorDebugFunction? function = _debugger.FindMethodOnType(objectValue.ExactType, "SetNotificationForWaitCompletion", [boolValue], false, false);
            ICorDebugValue told = builder;
            ICorDebugType[] typeParameterArgs = objectValue.ExactType.TypeParameters;
            if (function is null)
            {
                task = await GetObjectIdForDebugger(builder, thread) ?? throw new DebuggerException(DebuggerWords.BuilderHasNoTask);
                // Task's own, which takes no type arguments: the box's are its state machine's.
                eval = thread.CreateEval();
                boolValue = eval.NewBooleanValue(true);
                function = _debugger.FindMethodOnType(task.Dereference().ExactType, "SetNotificationForWaitCompletion", [boolValue], false, false);
                told = task;
                typeParameterArgs = [];
            }
            ArgumentNullException.ThrowIfNull(function);

            ICorDebugValue? result = await eval.CallParameterizedFunctionAsync(
                _debugger.ProcessRuntimeEventsUntilEvalEvent,
                _debugger.EvalStatus,
                function,
                typeParameterArgs.Length,
                typeParameterArgs,
                2,
                [told, boolValue]
            );
            if (result is not null)
            {
                throw new UnreachableException("SetNotificationForWaitCompletion returned a value when void was expected");
            }

            return true;
        }
        catch (Exception error)
        {
            // A call into the program, whose failure (its throw, its abort, the runtime's refusal) leaves the step a plain one.
            _debugger.Log($"The async step out could not ask the builder to tell of its end: {error}");
            return false;
        }
        finally
        {
            task?.TryDispose();
        }
    }

    /// <summary>
    /// Setup breakpoint in Task.NotifyDebuggerOfWaitCompletion method
    /// </summary>
    private bool SetupNotifyDebuggerOfWaitCompletionBreakpoint()
    {
        try
        {
            const string className = "System.Threading.Tasks.Task";
            const string methodName = "NotifyDebuggerOfWaitCompletion";

            if (_debugger.CoreLib?.Module is not { } targetModule)
            {
                return false;
            }

            IMetaDataImport metadataImport = targetModule.GetMetaDataInterface<IMetaDataImport>();
            mdTypeDef? classDef = metadataImport.FindTypeDefByNameOrNull(className, mdToken.Nil);
            if (classDef is null)
            {
                return false;
            }

            mdMethodDef methodDef = metadataImport.FindMethod(classDef.Value, methodName, 0, 0);
            if (methodDef.IsNil)
            {
                return false;
            }

            ICorDebugFunction function = targetModule.GetFunctionFromToken(methodDef);
            ICorDebugCode ilCode = function.ILCode;
            ICorDebugFunctionBreakpoint breakpoint = ilCode.CreateBreakpoint(0);
            breakpoint.Activate(true);

            _notifyDebuggerBreakpoint = new AsyncBreakpoint
            {
                Breakpoint = breakpoint,
                ModuleAddress = targetModule.BaseAddress,
                MethodToken = methodDef,
                ILOffset = 0
            };

            return true;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return false;
        }
    }

    /// <summary>Sets up an async step where the step is over an await or out of an async method: whether the async
    /// stepper took it, and whether a simple stepper steps too.</summary>
    public async Task<(bool HandledByAsyncStepper, bool? ShouldUseSimpleStepper)> TrySetupAsyncStep(ICorDebugThread thread, StepType stepType)
    {
        try
        {
            ICorDebugFrame? frame = _debugger.TopFrame(thread);
            if (frame is null)
            {
                return (false, null);
            }

            _runtimeStep?.Dispose();
            _runtimeStep = null;
            if (frame is ICorDebugILFrame awaiting && TrySetupRuntimeAsyncStep(thread, awaiting, stepType))
            {
                // A run whose caller waits in a continuation runs to it with no stepper, which would pass its breakpoint by.
                return (true, _runtimeStep!.FrameAwaits);
            }

            ICorDebugFunction function = frame.Function;
            CORDB_ADDRESS moduleAddress = function.Module.BaseAddress;
            mdMethodDef methodToken = function.Token;
            ICorDebugCode ilCode = frame is ICorDebugILFrame running ? _debugger.CodeOf(running) : function.ILCode;

            if (_debugger.FindModule(function.Module) is not { } moduleInfo || moduleInfo.MetadataReader.HasSymbols is false)
            {
                return (false, null);
            }
            int methodVersion = moduleInfo.MetadataReader.VersionOf(frame) ?? ilCode.VersionNumber;

            ModuleMetadataReader.AsyncMethodSteppingInfo? asyncInfo = moduleInfo.MetadataReader.GetAsyncMethodSteppingInfo(methodToken, methodVersion);
            if (asyncInfo is null)
            {
                return (false, null);
            }

            ICorDebugILFrame? ilFrame = frame as ICorDebugILFrame;

            if (stepType != StepType.StepOut)
            {
                if (ilFrame is not null)
                {
                    (int pnOffset, CorDebugMappingResult pMappingResult) ipResult = ilFrame.IP;
                    int currentOffset = ipResult.pnOffset;
                    CorDebugMappingResult mappingResult = ipResult.pMappingResult;

                    if (mappingResult != CorDebugMappingResult.MAPPING_PROLOG &&
                        mappingResult != CorDebugMappingResult.MAPPING_EPILOG &&
                        currentOffset >= asyncInfo.LastUserCodeIlOffset)
                    {
                        stepType = StepType.StepOut;
                    }
                }
            }

            _currentAsyncStep?.Dispose();
            _currentAsyncStep = null;

            if (stepType == StepType.StepOut)
            {
                if (ilFrame is not null && WaitForConsumer(ilFrame, moduleInfo))
                {
                    // A step out of it that returns to a consumer below goes on where that takes what it gives.
                    return (true, true);
                }
                ICorDebugValue? builder = ilFrame is not null ? GetAsyncBuilder(ilFrame) : null;
                if (builder is not null)
                {
                    string builderType = ManagedDebugger.GetCorDebugTypeFriendlyName(builder.ExactType);
                    if (builderType == "System.Runtime.CompilerServices.AsyncVoidMethodBuilder")
                    {
                        return (false, null);
                    }

                    // Read before the call into the program, after which the frame is the program's no longer.
                    string? steppedOutOf = _debugger.AsyncMethodGivingValue(ilFrame!);
                    bool success = await SetNotificationForWaitCompletion(builder, thread);
                    if (success)
                    {
                        bool notifyBpSuccess = SetupNotifyDebuggerOfWaitCompletionBreakpoint();
                        if (notifyBpSuccess)
                        {
                            _steppedOutOf = steppedOutOf;
                            return (true, false);
                        }
                    }
                }

                return (false, null);
            }

            if (ilFrame is null)
            {
                return (false, null);
            }

            int stepFrom = ilFrame.IP.pnOffset;
            // A line of an async iterator may leave it at a yield, handing its consumer the item: the step goes on there.
            bool waitsForConsumer = WaitForConsumer(ilFrame, moduleInfo);
            ModuleMetadataReader.AsyncAwaitInfo? awaitInfo = FindNextAwaitInfo(asyncInfo, (uint)stepFrom);
            if (awaitInfo is null)
            {
                return waitsForConsumer ? (true, true) : (false, null);
            }

            // Watched from now, as the stepping thread's leaving at the await may be told only once its run has resumed.
            RunId? run = StateMachineOf(ilFrame);
            _currentAsyncStep = new AsyncStep
            {
                ThreadId = thread.Id,
                InitialStepType = stepType,
                ResumeOffset = awaitInfo.ResumeOffset,
                Code = ilCode,
                ModuleAddress = moduleAddress,
                MethodToken = methodToken,
                Yield = Arm(ilCode, moduleAddress, methodToken, awaitInfo.YieldOffset),
                Run = run,
                Resume = run is null ? null : Arm(ilCode, moduleAddress, methodToken, awaitInfo.ResumeOffset),
            };

            // The simple stepper steps on until the yield breakpoint is reached.
            return (true, true);
        }
        catch (Exception)
        {
            throw;
        }
    }

    /// <summary>Handles a breakpoint hit as part of an async step: whether the async stepper took it, and whether the
    /// program stops there (none when the step has ended there, its stop shown).</summary>
    public async Task<(bool HandledByAsyncStepper, bool? ShouldStop)> TryHandleBreakpoint(ICorDebugThread thread, ICorDebugFunctionBreakpoint breakpoint)
    {
        if (_runtimeStep is { } runtime && runtime.Resume.Is(breakpoint))
        {
            return (true, await TakeRuntimeResume(runtime, thread) ? null : false);
        }
        if (_runtimeStep is { } leaving && leaving.ReturnAt(breakpoint) is int local)
        {
            TakeRuntimeReturn(leaving, thread, local);
            return (true, false);
        }

        if (_consumerWait is { } waiting && waiting.HandOvers.Any(handOver => handOver.Is(breakpoint)))
        {
            if (!HandsOver(waiting, thread))
            {
                return (true, false);
            }
            // Its end the consumer takes at its await and then leaves its loop: the step stops on that await.
            bool ended = HasEnded(waiting);
            EndConsumerWait();
            // The iterator's next await, which its run reaches only after its consumer goes on, is the step's no longer.
            ClearActiveAsyncStep();
            _debugger.Log(ended
                ? string.Create(CultureInfo.InvariantCulture, $"The async iterator hands its end to its consumer on thread {thread.Id}: the step stops at the consumer's await that takes it")
                : string.Create(CultureInfo.InvariantCulture, $"The async iterator hands what it gave to its consumer on thread {thread.Id}: the step goes on to the consumer's next line"));
            if (WaitForRuntimeConsumer(thread, ended))
            {
                _debugger.EndStepper();
                return (true, false);
            }
            _debugger.StepOnToConsumer(thread, ended);
            return (true, false);
        }

        if (_notifyDebuggerBreakpoint is not null &&
            MatchesBreakpoint(breakpoint, _notifyDebuggerBreakpoint, thread))
        {
            _notifyDebuggerBreakpoint?.Dispose();
            _notifyDebuggerBreakpoint = null;
            if (_steppedOutOf is { } method)
            {
                _steppedOutOf = null;
                _debugger.TakeTaskResult(thread, method);
            }

            // The breakpoint's handler steps into the hook, on to the awaiting continuation's next user code.
            return (true, true);
        }

        if (_currentAsyncStep is not { } step)
        {
            return (false, null);
        }
        bool atYield = step.Yield is { } yield && yield.Is(breakpoint);
        if (!atYield && (step.Resume is not { } resume || !resume.Is(breakpoint)))
        {
            // Another breakpoint ends the async step only if it stops, which the debugger tells once its condition is tested.
            return (false, null);
        }

        AsyncBreakpoint met = atYield ? step.Yield! : step.Resume!;
        ICorDebugILFrame? frame = thread.ActiveFrame as ICorDebugILFrame;
        bool there = frame is not null && Stands(frame, met);
        if (atYield)
        {
            // Another run of the method leaving it at the await is not the step's.
            return step.ThreadId == thread.Id ? (true, await HandleYieldBreakpoint(step, there ? frame : null)) : (false, null);
        }
        if (!there)
        {
            _debugger.Log(string.Create(CultureInfo.InvariantCulture, $"The async step's breakpoint at IL_{met.ILOffset:X4} was met on thread {thread.Id} ")
                + $"at {(frame is null ? "no IL frame" : $"IL_{frame.IP.pnOffset:X4}")}: the async step ends");
            step.Dispose();
            _currentAsyncStep = null;
            return (false, null);
        }
        await HandleResumeBreakpoint(step, thread, frame!);
        return (true, false);
    }

    /// <summary>Whether the yield breakpoint of the async step under way is this one: the stepping thread leaving the
    /// method at the await, which the step goes on from however late the runtime hands it over.</summary>
    public bool IsYield(ICorDebugFunctionBreakpoint breakpoint) => _currentAsyncStep?.Yield is { } yield && yield.Is(breakpoint);

    /// <summary>Whether a frame stands where an async step's breakpoint is: in its method, at its offset.</summary>
    private static bool Stands(ICorDebugILFrame frame, AsyncBreakpoint at)
    {
        try
        {
            ICorDebugFunction function = frame.Function;
            return function.Module.BaseAddress == at.ModuleAddress && function.Token == at.MethodToken && frame.IP.pnOffset == at.ILOffset;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return false;
        }
    }

    /// <summary>The stepping thread is leaving the method at the await (Roslyn's yield point comes before the awaiter is
    /// told to go on with it): its stepper goes, and the step waits where the run resumes, its run told first. Never stops,
    /// and never fails: a run not told makes the method's first resume the step's. The runtime may hand the yield over
    /// only once the thread has run on past it (<paramref name="frame"/> none), its step's end with it: the step still
    /// goes on where the run resumes, and that end is let go.</summary>
    private async Task<bool> HandleYieldBreakpoint(AsyncStep step, ICorDebugILFrame? frame)
    {
        _debugger.EndStepper();
        step.Yield!.Dispose();
        step.Yield = null;
        if (step.Run is null && frame is not null)
        {
            step.Run = StateMachineOf(frame) ?? await BuilderRunOf(frame);
        }
        step.Resume ??= Arm(step.Code, step.ModuleAddress, step.MethodToken, step.ResumeOffset);
        string told = step.Run is not { } run ? "the run not told" : run.IsStateMachine ? "the run told by its state machine" : "the run told by its builder";
        _debugger.Log(frame is null
            ? string.Create(CultureInfo.InvariantCulture, $"Thread {step.ThreadId} left the method at the await, told only once it had run on: the step waits where its run resumes, IL_{step.ResumeOffset:X4}, {told}")
            : string.Create(CultureInfo.InvariantCulture, $"Thread {step.ThreadId} leaves the method at the await: the step waits where its run resumes, IL_{step.ResumeOffset:X4}, {told}"));
        return false;
    }

    /// <summary>A run of the method goes on after the await: when it is the step's, the step goes on from here, on
    /// whichever thread. Another run's is let go on.</summary>
    private async Task HandleResumeBreakpoint(AsyncStep step, ICorDebugThread thread, ICorDebugILFrame frame)
    {
        if (!await IsTheStepsRun(step, thread, frame))
        {
            _debugger.Log(string.Create(CultureInfo.InvariantCulture, $"A run of the method resumes on thread {thread.Id}, not the step's: it runs on"));
            return;
        }
        _currentAsyncStep = null;
        step.Dispose();
        _debugger.Log(string.Create(CultureInfo.InvariantCulture, $"The awaited run goes on on thread {thread.Id}{(thread.Id == step.ThreadId ? "" : string.Create(CultureInfo.InvariantCulture, $", not the stepping thread {step.ThreadId}"))}: the step goes on there"));
        _debugger.StepOnFromResume(thread, step.InitialStepType);
    }

    /// <summary>Whether a run resuming is the step's: its state machine the step's, compared with nothing run in the
    /// program; the id its builder gives a debugger the same; or the first resume, when the step's run could not be told.</summary>
    private async Task<bool> IsTheStepsRun(AsyncStep step, ICorDebugThread thread, ICorDebugILFrame frame)
    {
        if (step.Run is not { } run)
        {
            return true;
        }
        if (ManagedDebugger.HoldsAsyncSteps)
        {
            try
            {
                await _debugger.HoldForInput(thread, DebuggerWords.HeldWhichRunResumed);
            }
            catch (Exception error) when (error is ManagedDebugger.EvalException || Failures.OfRuntime(error))
            {
                _debugger.Log(string.Create(CultureInfo.InvariantCulture, $"The hold before asking which run resumed on thread {thread.Id} ended: {error.Message}"));
            }
        }
        RunId? resumed = run.IsStateMachine ? StateMachineOf(frame) : await BuilderRunOf(frame);
        if (resumed is null)
        {
            return true;
        }
        try
        {
            return resumed.Handle.Dereference().Address == run.Handle.Dereference().Address;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _debugger.Log(string.Create(CultureInfo.InvariantCulture, $"Which run of the method resumed on thread {thread.Id} could not be told: {error.Message}"));
            return true;
        }
        finally
        {
            resumed.Handle.TryDispose();
        }
    }

    /// <summary>The run of a frame's async method by its state machine, when that is a class (a Debug build's), as its
    /// <c>this</c>; none for a struct's, whose runs move from the stack to a box at their first await.</summary>
    private RunId? StateMachineOf(ICorDebugILFrame frame)
    {
        try
        {
            return frame.Arguments is [ICorDebugReferenceValue { Type: CorElementType.CLASS, IsNull: false } stateMachine, ..]
                && stateMachine.Dereference() is ICorDebugHeapValue2 heap
                ? new RunId(heap.CreateHandle(CorDebugHandleType.HANDLE_STRONG), IsStateMachine: true)
                : null;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _debugger.Log($"The async method's state machine could not be read: {error.Message}");
            return null;
        }
    }

    /// <summary>The run of a frame's async method by the id its builder gives a debugger, which code run in the program
    /// reads (only that thread runs): none when it could not be read, as when that code waits on a thread held meanwhile.</summary>
    private async Task<RunId?> BuilderRunOf(ICorDebugILFrame frame)
    {
        try
        {
            return await GetAsyncIdReference(frame) is { } id ? new RunId(id, IsStateMachine: false) : null;
        }
        catch (Exception error) when (error is ManagedDebugger.EvalException || Failures.OfRuntime(error))
        {
            _debugger.Log($"Which run of the async method this is could not be read, so its first resume is taken as the step's: {error.Message}");
            return null;
        }
    }

    private AsyncBreakpoint Arm(ICorDebugCode ilCode, CORDB_ADDRESS module, mdMethodDef method, uint offset)
    {
        ICorDebugFunctionBreakpoint breakpoint = ilCode.CreateBreakpoint((int)offset);
        breakpoint.Activate(true);
        return new AsyncBreakpoint
        {
            Breakpoint = breakpoint,
            ModuleAddress = module,
            MethodToken = method,
            ILOffset = offset,
            InCopies = ilCode.TryGetFunction(out ICorDebugFunction? function) is Cor.S_OK && function is not null && _debugger.FindModule(function.Module) is { } of
                ? _debugger.SetInCopies(of, method, (int)offset) : [],
        };
    }

    private ModuleMetadataReader.AsyncAwaitInfo? FindNextAwaitInfo(ModuleMetadataReader.AsyncMethodSteppingInfo asyncInfo, uint currentOffset)
    {
        foreach (ModuleMetadataReader.AsyncAwaitInfo awaitInfo in asyncInfo.AwaitInfos)
        {
            if (currentOffset <= awaitInfo.YieldOffset)
            {
                return awaitInfo;
            }
            if (currentOffset < awaitInfo.ResumeOffset)
            {
                break;
            }
        }
        return null;
    }

    private async Task<ICorDebugHandleValue?> GetAsyncIdReference(ICorDebugILFrame frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        ICorDebugValue? builder = GetAsyncBuilder(frame);
        if (builder is null)
        {
            return null;
        }

        ICorDebugHandleValue? objectId = await GetObjectIdForDebugger(builder, frame.Chain.Thread);
        return objectId;
    }

    private ICorDebugValue? GetAsyncBuilder(ICorDebugILFrame frame)
    {
        try
        {
            ICorDebugFunction function = frame.Function;
            ICorDebugModule module = function.Module;
            mdMethodDef methodToken = function.Token;
            IMetaDataImport metadataImport = module.GetMetaDataInterface<IMetaDataImport>();

            (string szMethod, mdTypeDef pClass, CorMethodAttr pdwAttr, nint ppvSigBlob, int pcbSigBlob, int pulCodeRVA, int pdwImplFlags) methodProps = metadataImport.GetMethodProps(methodToken);
            bool isStatic = (methodProps.pdwAttr & CorMethodAttr.mdStatic) != 0;

            if (isStatic)
            {
                return null;
            }

            ICorDebugValue[] arguments = frame.Arguments;
            if (arguments.Length == 0)
            {
                return null;
            }

            ICorDebugValue thisValue = arguments[0];
            ICorDebugReferenceValue? thisRefValue = thisValue as ICorDebugReferenceValue;
            if (thisRefValue is null || thisRefValue.IsNull)
            {
                return null;
            }

            ICorDebugValue thisValueUnwrapped = thisRefValue.Dereference();
            ICorDebugObjectValue? thisObjectValue = thisValueUnwrapped as ICorDebugObjectValue;
            if (thisObjectValue is null)
            {
                return null;
            }

            ICorDebugClass thisClass = thisObjectValue.Class;
            mdFieldDef fieldDef = ModuleMetadataReader.BuilderFields.SelectMany(name => metadataImport.EnumFieldsWithName(thisClass.Token, name)).FirstOrDefault();
            if (fieldDef.IsNil)
            {
                return null;
            }

            ICorDebugValue fieldValue = thisObjectValue.GetFieldValue(thisClass, fieldDef);
            ICorDebugValue fieldValueUnwrapped = fieldValue.UnwrapDebugValue();
            return fieldValueUnwrapped;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return null;
        }
    }

    private async Task<ICorDebugHandleValue?> GetObjectIdForDebugger(ICorDebugValue builder, ICorDebugThread thread)
    {

        ICorDebugObjectValue objectValue = builder.UnwrapDebugValueToObject();
        ICorDebugClass @class = objectValue.Class;
        ICorDebugModule module = @class.Module;
        IMetaDataImport metadataImport = module.GetMetaDataInterface<IMetaDataImport>();

        mdProperty? propertyDef = metadataImport.GetPropertyWithName(@class.Token, "ObjectIdForDebugger");
        if (propertyDef is null || propertyDef.Value.IsNil)
        {
            return null;
        }

        (string szProperty, mdTypeDef pClass, CorPropertyAttr pdwPropFlags, nint ppvSig, int pbSig, CorElementType pdwCPlusTypeFlag, nint ppDefaultValue, int pcchDefaultValue, mdMethodDef pmdSetter, mdMethodDef pmdGetter, mdMethodDef rmdOtherMethod, int pcOtherMethod) propertyProps = metadataImport.GetPropertyProps(propertyDef.Value);
        mdMethodDef getMethodDef = propertyProps.pmdGetter;
        if (getMethodDef.IsNil)
        {
            return null;
        }

        ICorDebugFunction getMethod = module.GetFunctionFromToken(getMethodDef);
        ICorDebugEval eval = thread.CreateEval();

        ICorDebugValue? result = await eval.CallParameterizedFunctionAsync(
            _debugger.ProcessRuntimeEventsUntilEvalEvent,
            _debugger.EvalStatus,
            getMethod,
            builder.ExactType.TypeParameters.Length,
            builder.ExactType.TypeParameters,
            1,
            [builder]
        );

        if (result is not ICorDebugHandleValue handleValue)
        {
            throw new DebuggerException(DebuggerWords.ObjectIdNotHandle);
        }

        return handleValue;
    }

    private bool MatchesBreakpoint(ICorDebugFunctionBreakpoint breakpoint, AsyncBreakpoint asyncBp, ICorDebugThread thread)
    {
        ICorDebugFrame? frame = thread.ActiveFrame;
        if (frame is null)
        {
            return false;
        }

        ICorDebugFunction function = frame.Function;
        CORDB_ADDRESS moduleAddress = function.Module.BaseAddress;
        mdMethodDef methodToken = function.Token;

        return moduleAddress == asyncBp.ModuleAddress && methodToken == asyncBp.MethodToken && asyncBp.Is(breakpoint);
    }

    /// <summary>Waits, where a frame runs an async iterator's state machine, for its consumer to take what it gives next,
    /// at its promise's GetResult, which the consumer's await calls as it goes on with what it waited for; false, waiting
    /// for nothing, for any other frame. A consumer below the frame, which takes it at once, the step's stepper reaches.</summary>
    private bool WaitForConsumer(ICorDebugILFrame frame, ModuleInfo module)
    {
        EndConsumerWait();
        ICorDebugFunction function = frame.Function;
        if (module.MetadataReader.IteratorGetResult(function.Token) is not int getResult || StateMachineOf(frame) is not { } run)
        {
            return false;
        }
        ICorDebugModule code = function.Module;
        _consumerWait = new ConsumerWait(run.Handle, code.BaseAddress, function.Token, module.MetadataReader.IteratorMoveNextAsync(function.Token),
            [Arm(code.GetFunctionFromToken(getResult).ILCode, code.BaseAddress, getResult, 0)]);
        _debugger.Log("The step is in an async iterator: it goes on where the iterator's consumer takes what it gives next, if the step leaves it");
        return true;
    }

    /// <summary>A consumer of the async iterator the step waits for, on its way back through the iterator's MoveNextAsync
    /// on a thread not the step's: one that had not yet looked when the iterator gave what it gives on another thread, which
    /// it takes at once, with no hand-over to wait for. Its thread and that frame; null for none.</summary>
    public (ICorDebugThread Thread, ICorDebugILFrame Frame)? ConsumerOnItsWay(ICorDebugProcess process, int stepping)
    {
        if (_consumerWait is not { MoveNextAsync: int moveNextAsync } waiting)
        {
            return null;
        }
        try
        {
            CORDB_ADDRESS iterator = waiting.Iterator.Dereference().Address;
            foreach (ICorDebugThread thread in process.EnumerateThreads())
            {
                if (thread.Id == stepping)
                {
                    continue;
                }
                foreach (ICorDebugFrame frame in _debugger.EnumerateFramesForThread(thread))
                {
                    if (frame is ICorDebugILFrame through && through.Function.Token == moveNextAsync && through.Function.Module.BaseAddress == waiting.Module
                        && through.Arguments is [ICorDebugReferenceValue { IsNull: false } self, ..] && self.Dereference().Address == iterator)
                    {
                        return (thread, through);
                    }
                }
            }
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _debugger.Log($"Whether the async iterator's consumer is on its way back on another thread could not be read: {error.Message}");
        }
        return null;
    }

    /// <summary>Whether the step, ended in a frame not the async iterator's it waits for, left it at an await, its state
    /// one of its awaits' (from zero up), its consumer given nothing yet.</summary>
    public bool IteratorAwaits(ICorDebugFrame? landed)
    {
        if (_consumerWait is not { } waiting)
        {
            return false;
        }
        try
        {
            if (landed?.Function is { } function && function.Token == waiting.MoveNext && function.Module.BaseAddress == waiting.Module)
            {
                return false;
            }
            int? state = ManagedDebugger.StateOf(waiting.Iterator);
            if (state is >= 0)
            {
                return true;
            }
            _debugger.Log(string.Create(CultureInfo.InvariantCulture, $"The step left the async iterator awaiting nothing, its state {(state is int read ? read.ToString(CultureInfo.InvariantCulture) : "unread")}: it stops where it came back to"));
            return false;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return false;
        }
    }

    /// <summary>Whether the async iterator a step waits for has run to its end, which is then what it hands its consumer, no
    /// item; false where its state could not be read.</summary>
    private bool HasEnded(ConsumerWait waiting)
    {
        try
        {
            return ManagedDebugger.StateOf(waiting.Iterator) == ModuleMetadataReader.AsyncDone;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _debugger.Log($"Whether the async iterator has ended could not be read: {error.Message}");
            return false;
        }
    }

    /// <summary>Whether a hand-over's breakpoint met on a thread is the waited-for iterator's, its frame's this that run;
    /// another run of the same iterator method is let go on.</summary>
    private bool HandsOver(ConsumerWait waiting, ICorDebugThread thread)
    {
        try
        {
            return thread.ActiveFrame is ICorDebugILFrame frame && frame.Arguments is [ICorDebugReferenceValue { IsNull: false } self, ..]
                && self.Dereference().Address == waiting.Iterator.Dereference().Address;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _debugger.Log(string.Create(CultureInfo.InvariantCulture, $"Which async iterator hands an item over on thread {thread.Id} could not be told: {error.Message}"));
            return true;
        }
    }

    /// <summary>Ends a step's wait for an async iterator's consumer, as the step stops or another begins.</summary>
    public void EndConsumerWait()
    {
        if (_consumerWait is not { } waiting)
        {
            return;
        }
        _consumerWait = null;
        foreach (AsyncBreakpoint handOver in waiting.HandOvers)
        {
            handOver.Dispose();
        }
        waiting.Iterator.TryDispose();
    }

    public void ClearActiveAsyncStep()
    {
        _currentAsyncStep?.Dispose();
        _currentAsyncStep = null;
        _runtimeStep?.Dispose();
        _runtimeStep = null;
    }

    /// <summary>
    /// Disable all async stepping and cleanup
    /// </summary>
    public void Disable()
    {
        _currentAsyncStep?.Dispose();
        _currentAsyncStep = null;
        _runtimeStep?.Dispose();
        _runtimeStep = null;
        _notifyDebuggerBreakpoint?.Dispose();
        _notifyDebuggerBreakpoint = null;
        _steppedOutOf = null;
        EndConsumerWait();
    }

    public void Dispose()
    {
        Disable();
    }
}
