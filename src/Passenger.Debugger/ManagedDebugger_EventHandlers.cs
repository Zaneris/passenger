using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.ExpressionEvaluator;
using Passenger.Debugger.ExpressionEvaluator.Cil;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Models.Response;

namespace Passenger.Debugger;

public partial class ManagedDebugger
{
    private void HandleProcessCreated(object? sender, CreateProcessCorDebugManagedCallbackEventArgs createProcessCorDebugManagedCallbackEventArgs)
    {
        _logger?.Invoke("Process created event");
        if (Runtime.TellsAtItsStart)
        {
            ConfigureExceptionCallbacks();
            createProcessCorDebugManagedCallbackEventArgs.Process.TryEnableLogMessages(true);
        }
        Continue(clearVariables: false);
    }

    private async Task HandleProcessExited(ExitProcessCorDebugManagedCallbackEventArgs exitProcessCorDebugManagedCallbackEventArgs)
    {
        _logger?.Invoke($"Process exited");
        // A launched program's end is its process's, told by the launch's wait: a Godot game tears down past its runtime's.
        if (_launchExit is { IsCompleted: false })
        {
            _logger?.Invoke("Its runtime has shut down before its process ended: its end is told as the process ends");
            return;
        }
        await ReportExitAsync(await EndedWithAsync().ConfigureAwait(false)).ConfigureAwait(false);
        ReportTerminated();
    }

    /// <summary>The runtime's debugging of the program failed for good (ICorDebug's DebuggerError): it answers nothing more,
    /// no continue or detach among it, so the program never runs on from where the failure held it. The debugging ends
    /// saying why, as the program's end would: one the session launched is ended, one attached to left as it is.</summary>
    private async Task HandleDebuggerError(DebuggerErrorCorDebugManagedCallbackEventArgs error)
    {
        if (Failure is not null)
        {
            return;
        }
        string hr = $"0x{error.ErrorHR:X8}";
        Words code = error.ErrorCode == 0 ? Words.Verbatim(hr) : DebuggerWords.ErrorWithCode(hr, error.ErrorCode.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Failure = DebuggerWords.DebuggingFailed(code);
        OnConsole?.Invoke($"The runtime's debugging of the program failed ({code.English}): it can be debugged no further, "
            + (_launched ? "so it is ended.\n" : "and it is left as the failure left it, which may hold it.\n"));
        if (_launch is { } launch)
        {
            // Its end, which the launch's wait hears, tells the client.
            launch.Kill();
            return;
        }
        if (_launched && _attachedId != 0)
        {
            EndHeld(_attachedId);
        }
        await ReportExitAsync(null).ConfigureAwait(false);
        ReportTerminated();
    }

    /// <summary>A thread's name as every place names it (the threads' list, a snapshot's, a recorded moment's): the one the
    /// program gave it, read once until it names the thread again (<see cref="HandleNameChange"/>), else Main Thread for the
    /// thread that runs Main, in the debugger's words; null for another it left unnamed.</summary>
    private Words? ThreadNameOf(ICorDebugThread thread)
    {
        int id = thread.Id;
        ThreadInfo? info = _threads.GetValueOrDefault(id);
        string? name = info?.Name;
        if (info is not { NameRead: true })
        {
            try
            {
                name = thread.GetThreadNameOrNull(Runtime);
                if (info is not null)
                {
                    (info.Name, info.NameRead) = (name, true);
                }
            }
            catch (Exception error) when (Failures.OfRuntime(error))
            {
                _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Thread {id}'s name is not read: {error.Message}"));
            }
        }
        return name is not null ? Words.Verbatim(name) : id == _mainThreadId ? ThreadWords.Main : null;
    }

    /// <summary>A thread the program names anew, read again where its name is next asked for.</summary>
    private void HandleNameChange(NameChangeCorDebugManagedCallbackEventArgs changed)
    {
        if (changed.Thread is { } thread && _threads.GetValueOrDefault(thread.Id) is { } info)
        {
            info.NameRead = false;
        }
        Continue(clearVariables: false);
    }

    private async Task HandleThreadCreated(CreateThreadCorDebugManagedCallbackEventArgs createThreadCorDebugManagedCallbackEventArgs)
    {
        ICorDebugThread corThread = createThreadCorDebugManagedCallbackEventArgs.Thread;
        NoteMainThread(corThread);
        _threads[corThread.Id] = new ThreadInfo(corThread);
        _announcedIn[corThread.Id] = _continued;
        if (_dataSlots.Any(slot => slot is not null))
        {
            // A thread made since a data breakpoint was set watches what the others do.
            ApplyDataRegisters(corThread.Id);
        }
        OnThreadStarted?.Invoke(corThread.Id);
        (int Evaluating, string Named)? during = EvalStatus.ThreadId is int evaluating && !EvalStatus.LetThreadsRun && !HoldsNoneAtEvaluations
            ? (evaluating, StartsTold([corThread]))
            : null;
        if (during is not null)
        {
            // Held by the evaluation's hold already when the runtime listed it before announcing it.
            corThread.TrySetDebugState(CorDebugThreadState.THREAD_RUN);
        }
        else if (HoldsStartOf is { } held && corThread.GetThreadNameOrNull(Runtime) == held)
        {
            Hold(corThread, "held where it was announced, a test's hold");
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Held: thread {corThread.Id}, {held}, where it was announced, at its first instruction, a test's hold"));
        }
        else if (_steppingAlone is int alone)
        {
            Hold(corThread, string.Create(CultureInfo.InvariantCulture, $"made while thread {alone} steps alone, a test's hold"));
        }
        Continue(clearVariables: false);
        if (during is { } evaluation)
        {
            await HoldPastItsStartAsync(corThread, evaluation.Evaluating, evaluation.Named).ConfigureAwait(false);
        }
    }

    /// <summary>Every thread but the evaluation's, held while it runs alone, but the runtime's tiering worker
    /// (<see cref="RuntimeThreads"/>), which runs none of the program's code and is never told to the debugger as one that
    /// does (one the debugger cannot tell, through a relay to a device, is held with the rest), and a thread at its first
    /// instruction, held once past it (<see cref="LeaveStartsRunning"/>). A thread whose event waits to be handled is held
    /// again by itself (<see cref="HoldWaiting"/>).</summary>
    private void HoldOthersDuringEvaluation(ICorDebugThread evaluating)
    {
        ICorDebugProcess process = evaluating.Process;
        if (HoldsNoneAtEvaluations)
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Held none: every other thread is left running during the evaluation on thread {evaluating.Id}, a test's hold"));
        }
        else
        {
            process.SetAllThreadsDebugState(CorDebugThreadState.THREAD_SUSPEND, evaluating);
            LeaveTieringWorkerRunning(process);
            LeaveStartsRunning(evaluating);
        }
        HoldWaiting(evaluating.Id);
    }

    private void LeaveTieringWorkerRunning(ICorDebugProcess process)
    {
        if (_throughRelay || process.TryGetID(out uint processId) is not Cor.S_OK)
        {
            return;
        }
        RuntimeThreads runtime = _runtimeThreads is { } known && known.ProcessId == (int)processId ? known : _runtimeThreads = new RuntimeThreads((int)processId);
        foreach (ICorDebugThread thread in process.EnumerateThreads())
        {
            int id = thread.Id;
            if (!_threads.ContainsKey(id) && runtime.IsTieringWorker(process, thread) && thread.TrySetDebugState(CorDebugThreadState.THREAD_RUN) is Cor.S_OK
                && _leftRunning.Add(id))
            {
                _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Left running during evaluations: thread {id}, the runtime's tiering worker"));
            }
        }
    }

    /// <summary>Each thread whose event was put off, held where the event found it by itself, beside the hold of every
    /// thread an evaluation takes: the runtime's hold of every thread once missed one, and a thread whose event waits,
    /// let run, would pass that place and more, the event then tried where it had gone on to.</summary>
    private void HoldWaiting(int evaluating)
    {
        foreach (ICorDebugThread thread in _deferredEvents.Concat(_behindStep).Select(WaitingThread).OfType<ICorDebugThread>().DistinctBy(thread => thread.Id))
        {
            if (thread.Id != evaluating)
            {
                Hold(thread, string.Create(CultureInfo.InvariantCulture, $"its event waits while an evaluation runs on thread {evaluating}"));
            }
        }
    }

    /// <summary>The thread an event put off is about, which stands where the event found it until it is handled.</summary>
    private static ICorDebugThread? WaitingThread(CorDebugManagedCallbackEventArgs callbackEvent) => callbackEvent switch
    {
        BreakpointCorDebugManagedCallbackEventArgs hit => hit.Thread,
        StepCompleteCorDebugManagedCallbackEventArgs step => step.Thread,
        BreakCorDebugManagedCallbackEventArgs pause => pause.Thread,
        DataBreakpointCorDebugManagedCallbackEventArgs write => write.Thread,
        DeferredExceptionStop exception => exception.Thread,
        _ => null,
    };

    /// <summary>Holds one thread until the threads are let go again, saying so only where it could not be held.</summary>
    private void Hold(ICorDebugThread thread, string why)
    {
        int held = thread.TrySetDebugState(CorDebugThreadState.THREAD_SUSPEND);
        if (held is not Cor.S_OK)
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Thread {thread.Id}, {why}, could not be held: 0x{held:X8}"));
        }
    }

    /// <summary>The runtime's own threads left running during an evaluation, each said once in the engine's log.</summary>
    private readonly HashSet<int> _leftRunning = [];

    /// <summary>What tells the program's runtime's own threads, made for the program as it is first held.</summary>
    private RuntimeThreads? _runtimeThreads;

    /// <summary>Notes the thread running Main. The runtime announces it first, but to a debugger that takes hold once
    /// the program is under way it lists the threads in the order they were made, and Windows makes the finalizer's
    /// before Main's. So where the thread the program was started on is known (<see cref="_initialThreadId"/>, a launch
    /// on Windows), that one is Main's.</summary>
    private void NoteMainThread(ICorDebugThread thread)
    {
        if (_mainThreadId is null || thread.Id == _initialThreadId)
        {
            _mainThreadId = thread.Id;
        }
    }

    private void HandleThreadExited(object? sender, ExitThreadCorDebugManagedCallbackEventArgs exitThreadCorDebugManagedCallbackEventArgs)
    {
        ICorDebugThread corThread = exitThreadCorDebugManagedCallbackEventArgs.Thread;
        _threads.Remove(corThread.Id);
        _announcedIn.Remove(corThread.Id);
        _exceptionBreakModes.Remove(new ThreadId(corThread.Id));
        OnThreadExited?.Invoke(corThread.Id);
        Continue(clearVariables: false);
    }

    private void HandleModuleLoaded(object? sender, LoadModuleCorDebugManagedCallbackEventArgs loadModuleCorDebugManagedCallbackEventArgs)
    {
        ICorDebugModule corModule = loadModuleCorDebugManagedCallbackEventArgs.Module;
        string modulePath = corModule.Name;
        string moduleName = Path.GetFileName(modulePath);
        CORDB_ADDRESS baseAddress = corModule.BaseAddress;

        _logger?.Invoke($"Module loaded: {modulePath} at 0x{(long)baseAddress:X}");

        ModuleMetadataReader? metadataReader = null;
        bool emitted = corModule.IsDynamic;
        try
        {
            if (emitted)
            {
                metadataReader = ReadEmittedMetadata(corModule);
            }
            else if (corModule.IsInMemory)
            {
                // Its size is the program's word, so the image is read only as long as its headers lay it out, a piece at a time.
                System.Runtime.InteropServices.Marshal.ThrowExceptionForHR(corModule.TryGetSize(out uint size));
                ICorDebugProcess process = _process ?? throw new UnreachableException("A module loaded before its process");
                metadataReader = ModuleMetadataReader.TryLoadFromBytes(Relay.ModuleImages.Read(process, baseAddress.Value, size, out Words? why)
                    ?? throw new DebuggerException(DebuggerWords.ImageUnread(why ?? Words.Verbatim(string.Empty))), _pathsFrom);
            }
            else
            {
                metadataReader = ModuleMetadataReader.TryLoad(modulePath);
            }
            if (metadataReader is null)
            {
                throw new DebuggerException(DebuggerWords.ModuleMetadataUnread);
            }
            // A PDB a symbol server gave an earlier session is read as the library loads, so a breakpoint in its source binds.
            if (!emitted && !metadataReader.HasSymbols)
            {
                LoadServedSymbols(metadataReader, Path.GetFileNameWithoutExtension(moduleName));
            }

            _logger?.Invoke(metadataReader.HasSymbols ? $"  Symbols loaded for {moduleName}"
                : $"  No symbols found for {moduleName}{(metadataReader.SymbolsUnread is { } unread ? $": {unread(moduleName).English}" : string.Empty)}");
        }
        catch (Exception ex) when (Failures.OfRuntime(ex))
        {
            _logger?.Invoke($"  Error loading symbols for {moduleName}: {ex.Message}");
        }

        if (metadataReader is null)
        {
            _logger?.Invoke($"  Module metadata unavailable for {moduleName}");
            Continue(clearVariables: false);
            return;
        }
        if (TryConsumeTransientEvaluationModule(metadataReader.Mvid))
        {
            _logger?.Invoke($"  Kept apart: the evaluation's module {metadataReader.Mvid}");
            KeepEvaluationModule(new ModuleInfo(corModule, modulePath, metadataReader, isUserCode: false));
            Continue(clearVariables: false);
            return;
        }

        // The user's own code (the folder's files, or a Debug build's) is Just My Code's where it runs unoptimized; emitted or carried in, never.
        bool builtUnoptimized = Unoptimized(corModule);
        bool own = !emitted && !(AssemblyNameOf(metadataReader) is { } assembly && _carried.Contains(assembly))
            && (builtUnoptimized && !_ownAlone || OwnSources(metadataReader));
        bool isUserCode = own && (builtUnoptimized || OwnUnoptimized(corModule, moduleName));
        if (own && _ownAlone)
        {
            metadataReader.OwnFilesOnly(IsOwnFile);
        }
        if (_justMyCode && isUserCode && metadataReader.HasSymbols)
        {
            MarkUsersCode(corModule, metadataReader);
        }

        ModuleInfo moduleInfo = new ModuleInfo(corModule, modulePath, metadataReader, isUserCode, emitted ? new CORDB_ADDRESS(_lastEmittedModuleKey--) : null)
        {
            IsOwn = own,
            BuiltOptimized = isUserCode && !builtUnoptimized,
        };
        _modules[corModule] = moduleInfo;
        if (!emitted)
        {
            EnableEditAndContinue(corModule, moduleInfo);
        }
        // The user's code runs unoptimized (built so, or asked as it loads), as does one Edit and Continue was turned on for.
        moduleInfo.CompiledOptimized = !(builtUnoptimized || isUserCode || moduleInfo.Editable);
        ModuleSet_Version++;
        TryBindEntryBreakpoint(moduleInfo);
        TryBindFirstCall(moduleInfo);

        if (IsCoreLib(moduleInfo))
        {
            Passenger.Debugger.ExpressionEvaluator.Cil.CilValue.PointerSize = metadataReader.PointerSize;
            Passenger.Debugger.ExpressionEvaluator.Cil.CilValue.RuntimeVersion = metadataReader.PeMetadataReader.GetAssemblyDefinition().Version.Major;
            // Evaluations call methods on primitives through their value classes.
            MapRuntimePrimitiveTypesToCorDebugClass(moduleInfo);
            // Made with CoreLib, which loads before any stop.
            RuntimeAssemblyPrimitiveTypeClasses runtimeAssemblyPrimitiveTypeClasses = new RuntimeAssemblyPrimitiveTypeClasses(CorElementToValueClassMap, CorVoidClass, CorDecimalClass);
            _expressionEvaluator = new CilExpressionEvaluator(runtimeAssemblyPrimitiveTypeClasses, this);
            RecorderLoaded();
            KeepFromRuntimeExit();
            _coreLibCame.TrySetResult();
        }
        PlanTurns(moduleInfo);

        OnModuleLoaded?.Invoke(Described(moduleInfo));
        if (!metadataReader.HasSymbols && DecompiledBreakpointIn(moduleInfo))
        {
            DecompiledFor(Path.GetFileNameWithoutExtension(moduleInfo.ModuleName), metadataReader.Mvid, moduleInfo);
        }

        // One whose symbols could not be read binds none, which those still waiting are told.
        if (metadataReader.HasSymbols || metadataReader.SymbolsUnread is not null)
        {
            BindLineBreakpoints(moduleInfo);
        }
        if (metadataReader.HasSymbols)
        {
            PlanRecording(moduleInfo);
            foreach (BreakpointManager.BreakpointInfo breakpoint in _breakpointManager.GetFunctionBreakpoints().Where(b => !b.Refused))
            {
                bool becameVerified = TryBindFunctionBreakpoint(breakpoint, moduleInfo);
                if (becameVerified)
                {
                    OnBreakpointChanged?.Invoke(breakpoint);
                }
            }
        }

        Continue(clearVariables: false);
    }

    /// <summary>Whether the runtime compiles a module's code unoptimized, as a debugger steps through it and reads it.</summary>
    private static bool Unoptimized(ICorDebugModule module) =>
        module.JITCompilerFlags is CorDebugJITCompilerFlags.CORDEBUG_JIT_DISABLE_OPTIMIZATION or CorDebugJITCompilerFlags.CORDEBUG_JIT_ENABLE_ENC;

    /// <summary>Whether a module of the folder's own built optimized, its symbols naming a source file under a folder the
    /// client named (<see cref="Own"/>), is now compiled unoptimized, as the runtime is asked to as the module loads. One
    /// whose code was compiled before the debugger came keeps it, and no step stops there: said once in the Debug
    /// console.</summary>
    private bool OwnUnoptimized(ICorDebugModule module, string moduleName)
    {
        int set = module.Module2.TrySetJITCompilerFlags(CorDebugJITCompilerFlags.CORDEBUG_JIT_DISABLE_OPTIMIZATION);
        if (set >= 0 && Unoptimized(module))
        {
            _logger?.Invoke($"  {moduleName} is the folder's own, built optimized: compiled unoptimized from here on");
            return true;
        }
        _logger?.Invoke($"  {moduleName} is the folder's own, built optimized, and keeps the code compiled for it: 0x{set:X8}");
        OnConsole?.Invoke($"{moduleName} is built optimized (a Release build), and its code was compiled before the debugger could have it compiled for debugging: "
            + $"steps pass over it and some of its locals cannot be read. {_optimizedAdvice ?? "Debug the program from its start to step through it."}\n");
        return false;
    }

    /// <summary>Whether a module's symbols name a source file of the user's (<see cref="IsOwnFile"/>).</summary>
    private bool OwnSources(ModuleMetadataReader reader) =>
        _ownFolders.Count > 0 && reader.HasSymbols && reader.GetSourceFiles().Any(IsOwnFile);

    /// <summary>Whether a source file is the user's: under a folder the client named as the user's, none it set apart (<see cref="Own"/>).</summary>
    private bool IsOwnFile(string file) =>
        _ownFolders.Any(folder => PathNames.IsUnder(file, folder)) && !_ownApart.Any(apart => PathNames.IsUnder(file, apart));

    /// <summary>A type loaded: one emitted into a module made as the program runs adds to that module's metadata, which is
    /// read again when next needed.</summary>
    private void HandleClassLoaded(LoadClassCorDebugManagedCallbackEventArgs classLoaded)
    {
        try
        {
            if (FindModule(classLoaded.C.Module, reread: false) is { IsDynamic: true } module)
            {
                module.Stale = true;
            }
        }
        catch (System.Runtime.InteropServices.COMException error)
        {
            _logger?.Invoke($"A loaded class's module could not be told: {error.Message}");
        }
        Continue(clearVariables: false);
    }

    private void HandleModuleUnloaded(object? sender, UnloadModuleCorDebugManagedCallbackEventArgs unloadModuleEvent)
    {
        ICorDebugModule corModule = unloadModuleEvent.Module;
        if (LetGoOfEvaluationModule(corModule) || FindModule(corModule, reread: false) is not { } moduleInfo)
        {
            RecordingUnloaded(null);
            Continue(clearVariables: false);
            return;
        }
        RecordingUnloaded(moduleInfo);
        _modules.Remove(moduleInfo.Module);

        _logger?.Invoke($"Module unloaded: {moduleInfo.ModulePath} from 0x{(long)moduleInfo.BaseAddress:X}");
        // Told of below, read before its metadata is let go of.
        DapModule unloaded = Described(moduleInfo);
        moduleInfo.Dispose();
        ModuleSet_Version++;
        SystemTypes.LetGo();

        foreach (BreakpointManager.BreakpointInfo breakpoint in _breakpointManager.GetAllBreakpoints())
        {
            int removedBindingCount = breakpoint.Bindings.RemoveAll(binding => ReferenceEquals(binding.Module, moduleInfo));
            if (removedBindingCount is 0 || breakpoint.Bindings.Count > 0)
            {
                continue;
            }

            breakpoint.Verified = false;
            if (breakpoint.IsFunctionBreakpoint)
            {
                breakpoint.Message = DebuggerWords.NoMatchingFunction;
            }
            else
            {
                breakpoint.Message = DebuggerWords.NoModuleYet;
                breakpoint.Unbindable = false;
                TryBindBreakpoint(breakpoint);
            }
            OnBreakpointChanged?.Invoke(breakpoint);
        }

        OnModuleUnloaded?.Invoke(unloaded);
        Continue(clearVariables: false);
    }

    private async Task HandleBreakpoint(object? sender, BreakpointCorDebugManagedCallbackEventArgs breakpointCorDebugManagedCallbackEventArgs)
    {
        ICorDebugBreakpoint breakpoint = breakpointCorDebugManagedCallbackEventArgs.Breakpoint;
        ArgumentNullException.ThrowIfNull(breakpoint);

        if (PutOffDuringEvaluation(breakpointCorDebugManagedCallbackEventArgs, breakpointCorDebugManagedCallbackEventArgs.Thread))
        {
            return;
        }
        if (breakpoint is ICorDebugFunctionBreakpoint first && await TookFirstCallAsync(breakpointCorDebugManagedCallbackEventArgs.Thread, first))
        {
            return;
        }
        if (breakpoint is ICorDebugFunctionBreakpoint place && await TookPlaceAsync(breakpointCorDebugManagedCallbackEventArgs.Thread, place))
        {
            return;
        }
        if (LateYield && _heldYield is null && breakpointCorDebugManagedCallbackEventArgs != _handedYield && breakpoint is ICorDebugFunctionBreakpoint late
            && _asyncStepper?.IsYield(late) is true)
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Held back: the yield on thread {breakpointCorDebugManagedCallbackEventArgs.Thread.Id}, until its step's end comes"));
            _heldYield = breakpointCorDebugManagedCallbackEventArgs;
            Continue(clearVariables: false);
            return;
        }

        if (breakpoint is ICorDebugFunctionBreakpoint afterCall && WatchedCallOf(afterCall) is { } watched)
        {
            // Right after a call a step over runs: what it returned is read, and the step goes on.
            await TakeWatchedReturn(breakpointCorDebugManagedCallbackEventArgs.Thread, watched);
            Continue(clearVariables: true);
            return;
        }

        if (_smartStep is { } smart && breakpoint is ICorDebugFunctionBreakpoint entered && entered == smart.Breakpoint)
        {
            TakeSmartStepEntry(breakpointCorDebugManagedCallbackEventArgs.Thread, smart);
            return;
        }

        ICorDebugThread corThread = breakpointCorDebugManagedCallbackEventArgs.Thread;
        // The stepping thread leaving at an await, handed over only with its step's end, is the async step's wherever that end is.
        bool leavesAtAwait = breakpoint is ICorDebugFunctionBreakpoint leaving && _asyncStepper?.IsYield(leaving) is true;
        if (!leavesAtAwait && _stepper is { IsActive: false } completed && Stepping is (int stepping, _))
        {
            if (stepping == corThread.Id)
            {
                // The step is complete and its StepComplete queued behind this, at the same place: one stop, the hit tried with it.
                _hitAtStepEnd = (completed, breakpointCorDebugManagedCallbackEventArgs);
                Continue(clearVariables: true);
                return;
            }
            PutOffBehindStep(breakpointCorDebugManagedCallbackEventArgs, corThread.Id, stepping);
            return;
        }
        // A step still going is ended only once this breakpoint stops (EndStepForStop), never by one that tests false or logs.

        if (breakpoint is not ICorDebugFunctionBreakpoint functionBreakpoint)
        {
            _logger?.Invoke("Unknown breakpoint type hit");
            Continue(clearVariables: false);
            return;
        }

        if (_entryBreakpoint is { } entryBreakpoint && entryBreakpoint.CorBreakpoint == functionBreakpoint)
        {
            // Remove the one-shot breakpoint unless a user breakpoint shares the same CLR breakpoint.
            if (_breakpointManager.FindByCorBreakpoint(functionBreakpoint) is null)
            {
                functionBreakpoint.TryActivate(false);
            }

            _entryBreakpoint = null;
            _stopAtEntry = false;
            EndStepForStop();
            SourceInfo? sourceInfo = GetSourceInfoAtFrame(StoppedFrame(corThread), JustMyCodeNow is false);
            if (sourceInfo is null)
            {
                ReportStop(corThread.Id, StopReasons.Entry);
            }
            else
            {
                ReportStop(corThread.Id, StopReasons.Entry, sourceInfo.Value.FilePath, sourceInfo.Value.StartLine, sourceInfo.Value.StartColumn, null);
            }

            return;
        }

        if (_asyncStepper is not null)
        {
            // The async step's own breakpoints at an await, where it hands the step to the run's thread, never stop.
            (bool asyncHandled, bool? shouldStop) = await _asyncStepper.TryHandleBreakpoint(corThread, functionBreakpoint);
            if (asyncHandled)
            {
                if (shouldStop is false)
                {
                    Continue(clearVariables: true);
                    return;
                }
                if (shouldStop is null)
                {
                    // The async step ended here and showed its stop.
                    return;
                }

                if (_stepper is not null)
                {
                    _stepper.Deactivate();
                    _stepper = null;
                }

                SourceInfo? sourceInfo = GetSourceInfoAtFrame(StoppedFrame(corThread), JustMyCodeNow is false);
                if (sourceInfo is null)
                {
                    // Into Task.NotifyDebuggerOfWaitCompletion, on toward the awaiting caller's next user code.
                    SetupStepper(corThread, StepType.StepIn);
                    Continue(clearVariables: true);
                    return;
                }
            }
        }

        BreakpointManager.BreakpointInfo? managedBreakpoint = _breakpointManager.FindByCorBreakpoint(functionBreakpoint);
        if (managedBreakpoint is null)
        {
            _logger?.Invoke("Hit a breakpoint that has since been replaced - continuing");
            Continue(clearVariables: true);
            return;
        }

        BreakpointManager.BreakpointBinding? hit = managedBreakpoint.Bindings.Find(binding => binding.CorBreakpoint == functionBreakpoint);
        if (!await HitStopsAsync(breakpointCorDebugManagedCallbackEventArgs, managedBreakpoint, hit))
        {
            Continue(clearVariables: true);
            TellTaken();
            return;
        }
        // Run to Cursor's hold on a snapshot point: its capture is told with the stop.
        TellTaken();

        EndStepForStop();
        if (managedBreakpoint.IsFunctionBreakpoint)
        {
            SourceInfo? sourceInfo = GetSourceInfoAtFrame(StoppedFrame(corThread), JustMyCodeNow is false);
            // Told as a breakpoint's stop, not with the protocol's function breakpoint reason.
            if (sourceInfo is null)
            {
                ReportStop(corThread.Id, StopReasons.Breakpoint);
            }
            else
            {
                ReportStop(corThread.Id, StopReasons.Breakpoint, sourceInfo.Value.FilePath, sourceInfo.Value.StartLine, sourceInfo.Value.StartColumn, [managedBreakpoint.Id]);
            }

            return;
        }

        if (hit?.Source is not { } resolvedBreakpoint)
        {
            throw new UnreachableException("Breakpoint was not resolved from PDB - this should never happen, as source breakpoints are only bound to resolved source locations");
        }
        // One bound by decompiled symbols read beside the module's own stops where those place its code, as its frames show it.
        if (!ReferenceEquals(SymbolsOf(managedBreakpoint, hit.Module), hit.Module.MetadataReader)
            && GetSourceInfoAtFrame(StoppedFrame(corThread), JustMyCodeNow is false) is { } own)
        {
            ReportStop(corThread.Id, StopReasons.Breakpoint, own.FilePath, own.StartLine, own.StartColumn, [managedBreakpoint.Id]);
            return;
        }
        if (resolvedBreakpoint.Placed && StoppedFrame(corThread) is { } shortOf && RangeOf(shortOf) is { } shortRange)
        {
            _stoppedShort = (corThread.Id, shortRange, resolvedBreakpoint);
        }

        ReportStop(corThread.Id, StopReasons.Breakpoint, managedBreakpoint.Library is null ? managedBreakpoint.FilePath : resolvedBreakpoint.DocumentPath, resolvedBreakpoint.StartLine, resolvedBreakpoint.StartColumn, [managedBreakpoint.Id]);
    }

    private void TryBindEntryBreakpoint(ModuleInfo moduleInfo)
    {
        if (_stopAtEntry is false || _entryBreakpoint is not null)
        {
            return;
        }

        try
        {
            if (moduleInfo.MetadataReader.ResolveManagedEntryPoint() is not { } entryPoint)
            {
                return;
            }

            ICorDebugFunction function = moduleInfo.Module.GetFunctionFromToken(entryPoint.MethodToken);
            Pin(moduleInfo, entryPoint.MethodToken);
            ICorDebugFunctionBreakpoint corBreakpoint = function.ILCode.CreateBreakpoint(entryPoint.ILOffset);
            corBreakpoint.Activate(true);
            _entryBreakpoint = new EntryBreakpoint(corBreakpoint, moduleInfo, entryPoint.MethodToken, entryPoint.ILOffset);
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Entry breakpoint bound in {moduleInfo.ModuleName} at method 0x{entryPoint.MethodToken:X}, IL offset {entryPoint.ILOffset}"));
        }
        catch (Exception ex) when (Failures.OfRuntime(ex))
        {
            _logger?.Invoke($"Error binding entry breakpoint in {moduleInfo.ModuleName}: {ex.Message}");
        }
    }

    private async Task HandleStepComplete(object? sender, StepCompleteCorDebugManagedCallbackEventArgs stepCompleteEventArgs)
    {
        ICorDebugThread corThread = stepCompleteEventArgs.Thread;
        if (_heldYield is { } late && late.Thread.Id == corThread.Id && !EvalStatus.IsRunning)
        {
            // LateYield's hand-over: the yield first, this end then in place of its continue.
            _heldYield = null;
            _handedYield = late;
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Handed over: the yield held back on thread {corThread.Id}, with its step's end"));
            _deferredEvents.Enqueue(stepCompleteEventArgs);
            await HandleBreakpoint(sender, late);
            return;
        }
        bool evaluatedHere = EvalStatus.ThreadId == corThread.Id || EvalStatus.Abandoned.ContainsKey(corThread.Id);
        if (PutOffDuringEvaluation(stepCompleteEventArgs, corThread))
        {
            if (evaluatedHere && stepCompleteEventArgs.Stepper == _stepper)
            {
                // Let go with the evaluated code's events, the step ends: no breakpoint may take it for one whose end is queued.
                _stepper = null;
                TakeBehindStep();
            }
            return;
        }
        TakeBehindStep();
        if (_unwinding is { Guard: { } unwound } following && stepCompleteEventArgs.Stepper == unwound)
        {
            FollowUnwinding(corThread, following);
            if (!following.CarriesStep || following.Guard is not null)
            {
                _stepper = following.CarriesStep ? following.Guard : _stepper;
                Continue(clearVariables: false);
                return;
            }
            // The step the guard carried is back in the user's code: it stops here, as a step out does.
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The step on thread {corThread.Id} is back in the user's code below the frame it went from: it stops here"));
            _unwinding = null;
        }
        if (_returnGuard is ({ } guard, { } guarded, bool runsOn) && _stepper is { } lost && guarded == lost && stepCompleteEventArgs.Stepper == guard)
        {
            _returnGuard = null;
            lost.TryDeactivate();
            if (runsOn && _asyncStepper is { WaitsForConsumer: true } waiting)
            {
                _stepper = null;
                EndReturnGuard();
                EndReturnWatch();
                if (_process is { } process && waiting.ConsumerOnItsWay(process, corThread.Id) is var (consumer, returning))
                {
                    // A consumer that had not yet looked takes what the iterator gave at once, with no hand-over: the step goes back with it.
                    waiting.EndConsumerWait();
                    _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The step on thread {corThread.Id} leaves the async iterator, its consumer on its way back through MoveNextAsync on thread {consumer.Id}: the step goes on there"));
                    SetupStepper(consumer, StepType.StepOut, returning);
                    Continue(clearVariables: true);
                    return;
                }
                _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The step on thread {corThread.Id} leaves the async iterator, none of the user's code below it: the step waits for its consumer"));
                Continue(clearVariables: true);
                return;
            }
            if (runsOn)
            {
                _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The step on thread {corThread.Id} ends as its frame returns to code that is not the user's, none of theirs below it: the program runs on"));
                _stepper = null;
                EndStepForStop();
                EndReturnWatch();
                Continue(clearVariables: true);
                return;
            }
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The step on thread {corThread.Id} ends where its guard's step out did, its frame having returned to native code"));
            _stepper = guard;
        }
        if (stepCompleteEventArgs.Stepper != _stepper)
        {
            // A step that had completed when a stop (another thread's, a pause) ended it: its end, queued behind, stops nothing.
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The end of a step on thread {corThread.Id} that a stop ended meanwhile is let go"));
            if (TakeHitAtEndOf(stepCompleteEventArgs.Stepper) is { } left)
            {
                // Kept for that step's stop, which is not to come: a hit as any other.
                await HandleBreakpoint(sender, left);
                return;
            }
            Continue(clearVariables: false);
            return;
        }
        if (_unwinding is { } unwinding && unwinding.Thread == corThread.Id && LaterTurn(corThread, unwinding) is { } through)
        {
            stepCompleteEventArgs.Stepper.TryDeactivate();
            if (unwinding.Guard is { } carrier && ReturnsWhereSteppedIn(corThread))
            {
                _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The step on thread {corThread.Id} reaches the user's code through a new call of {through}, which it had returned from: ")
                    + "a later turn of what called its frame, which was stepped into from the user's code below, so the step goes on to that code as a step out of it does");
                unwinding.CarriesStep = true;
                _stepper = carrier;
                EndReturnWatch();
                Continue(clearVariables: true);
                return;
            }
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The step on thread {corThread.Id} reaches the user's code through a new call of {through}, which it had returned from: ")
                + "a later turn of what called its frame, not the step's, so the program runs on");
            _stepper = null;
            EndStepForStop();
            EndReturnWatch();
            Continue(clearVariables: true);
            return;
        }
        EndReturnGuard();
        if (_asyncStepper?.IteratorAwaits(StoppedFrame(corThread)) is true)
        {
            // Out of an async iterator that left at an await: its consumer has nothing yet, and the step goes on where it takes what comes.
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The step on thread {corThread.Id} left the async iterator at an await: it waits for its consumer"));
            stepCompleteEventArgs.Stepper.Deactivate();
            _stepper = null;
            Continue(clearVariables: true);
            return;
        }
        if (_asyncStepper?.WaitsAtAwait(corThread) is true)
        {
            // The step's runtime-async method left at an await that suspended: the step goes on where its run does.
            stepCompleteEventArgs.Stepper.Deactivate();
            _stepper = null;
            Continue(clearVariables: true);
            return;
        }
        ICorDebugFrame? landed = StoppedFrame(corThread);
        // An async step's breakpoint at an await, which the step ran to, was not hit: the async step is over.
        _asyncStepper?.ClearActiveAsyncStep();
        ICorDebugStepper stepper = stepCompleteEventArgs.Stepper;
        stepper.Deactivate();
        _stepper = null;
        EndReturnWatch();
        // The statement is left without its Smart Step Into target entered (not called, or called on another thread).
        EndSmartStep();
        if (landed is not ICorDebugILFrame ilFrame)
        {
            // Out of the thread's managed code (past its first method's end): nothing of it is left to stop in.
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The step on thread {corThread.Id} ended outside managed code: the program runs on"));
            Continue(clearVariables: true);
            return;
        }
        if (stepCompleteEventArgs.Reason is CorDebugStepReason.STEP_RETURN && _linelessFrom is (int from, StackRange frame) && from == corThread.Id
            && RangeOf(ilFrame) == frame)
        {
            // Back from a method with no lines it stepped into, which ran none of the user's: on through the statement.
            _linelessFrom = null;
            _logger?.Invoke($"The step is back in {FrameTold(ilFrame)} from a call with no lines: it goes on through the rest of its statement");
            SetupStepper(corThread, StepType.StepIn, ilFrame);
            Continue(clearVariables: true);
            return;
        }
        if (stepCompleteEventArgs.Reason is CorDebugStepReason.STEP_RETURN)
        {
            // Back in a caller; reading a struct's return runs the program, so the frame is read again.
            await TakeValueReturnedTo(corThread, ilFrame);
            ilFrame = StoppedFrame(corThread) as ICorDebugILFrame ?? ilFrame;
        }
        await TakeReads(corThread, ilFrame);
        ilFrame = StoppedFrame(corThread) as ICorDebugILFrame ?? ilFrame;
        if (_unboxed is not null)
        {
            await BoxUnboxed(corThread);
            ilFrame = StoppedFrame(corThread) as ICorDebugILFrame ?? ilFrame;
        }
        if (TakeHitAtEndOf(stepper) is { } met)
        {
            await TakeHitWithStep(met);
            ilFrame = StoppedFrame(corThread) as ICorDebugILFrame ?? ilFrame;
        }
        if (EvalStatus.Abandoned.ContainsKey(corThread.Id))
        {
            // A box's evaluation left running holds the thread, so no stepper could go on from here: the step stops where it ended.
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The step on thread {corThread.Id} stops where it ended, the box's evaluation left running above it"));
            SourceInfo? held = FindModule(ilFrame.Function.Module) is null ? null : GetSourceInfoAtFrame(ilFrame, JustMyCodeNow is false);
            _steppedIntoHidden = IsHiddenFrame(ilFrame) ? corThread.Id : null;
            ReportStop(corThread.Id, StopReasons.Step, held?.FilePath, held?.StartLine ?? 0, held?.StartColumn ?? 0, null);
            return;
        }
        ModuleInfo? module = FindModule(ilFrame.Function.Module);
        if (_endTakenIn is { } taken && taken.ThreadId == corThread.Id && RangeOf(ilFrame) == taken.Frame && ilFrame.Function.Token == taken.Method
            && module is not null && GetSourceInfoAtFrame(ilFrame, JustMyCodeNow is false) is { } awaited)
        {
            // Back at the consumer's await that took the async iterator's end, in its hidden code: shown at that await's statement.
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The step on thread {corThread.Id} is back at the await that took the async iterator's end: it stops there"));
            _steppedIntoHidden = IsHiddenFrame(ilFrame) ? corThread.Id : null;
            ReportStop(corThread.Id, StopReasons.Step, awaited.FilePath, awaited.StartLine, awaited.StartColumn, null);
            return;
        }
        if (module is not null && module.MetadataReader.IsCurrentSequencePointHidden(ilFrame.Function.Token, ilFrame.IP.pnOffset, module.MetadataReader.VersionOf(ilFrame)))
        {
            // Past a hidden sequence point, which would show the line before it as where the step ended.
            SetupStepper(corThread, StepType.StepOver, ilFrame);
            Continue(clearVariables: true);
            return;
        }
        SourceInfo? sourceInfo = module is null ? null : GetSourceInfoAtFrame(ilFrame, JustMyCodeNow is false);
        if (module is null || sourceInfo is null)
        {
            // No line to show (no symbols, code the compiler made, an async state machine's start): the step goes on to one.
            if (stepCompleteEventArgs.Reason is CorDebugStepReason.STEP_CALL && CallerOf(corThread, ilFrame) is { } caller && RangeOf(caller) is { } called)
            {
                _linelessFrom ??= (corThread.Id, called);
            }
            SetupStepper(corThread, StepType.StepIn, ilFrame);
            Continue(clearVariables: true);
            return;
        }
        ModuleMetadataReader metadataReader = module.MetadataReader;

        (int currentIlOffset, int? nextUserCodeIlOffset) = metadataReader.GetFrameCurrentIlOffsetAndNextUserCodeIlOffset(ilFrame);
        if (stepCompleteEventArgs.Reason is CorDebugStepReason.STEP_CALL && currentIlOffset < nextUserCodeIlOffset)
        {
            SetupStepper(corThread, StepType.StepOver, ilFrame);
            Continue(clearVariables: true);
            return;
        }

        if (nextUserCodeIlOffset is null)
        {
            IMetaDataImport metadataImport = ilFrame.Function.Module.GetMetaDataInterface<IMetaDataImport>();
            mdMethodDef mdMethodDef = ilFrame.Function.Token;
            bool methodIsNotDebuggable =
                metadataImport.HasAnyAttribute(mdMethodDef, AttributeConstants.JmcMethodAttributeNames);
            if (methodIsNotDebuggable)
            {
                SetupStepper(corThread, StepType.StepIn, ilFrame);
                Continue(clearVariables: true);
                return;
            }
        }

        string sourceFilePath = sourceInfo.Value.FilePath;
        int line = sourceInfo.Value.StartLine;
        int column = sourceInfo.Value.StartColumn;
        _steppedIntoHidden = IsHiddenFrame(ilFrame) ? corThread.Id : null;
        ReportStop(corThread.Id, StopReasons.Step, sourceFilePath, line, column, null);
    }

    /// <summary>A breakpoint that stops ends the step in progress, on its own thread or another: the stepper, an async
    /// step's breakpoints at an await, and the step a remap would make again in the new code. One whose condition is
    /// false, or a tracepoint, leaves it going.</summary>
    private void EndStepForStop()
    {
        _asyncStepper?.Disable();
        LetGoOfPlace();
        _stepAfterEvaluation = null;
        _restepAfterRemap = null;
        EndSmartStep();
        if (_stepper is not null)
        {
            _stepper.Deactivate();
            _stepper = null;
        }
        EndReturnGuard();
    }

    /// <summary>A breakpoint the runtime handed over where a step had just completed on the same thread, by the step's stepper,
    /// its StepComplete queued behind it: what the breakpoint does at a hit is done as that comes, since an evaluation
    /// before it would take the step's end for one of its own.</summary>
    private (ICorDebugStepper Stepper, BreakpointCorDebugManagedCallbackEventArgs Hit)? _hitAtStepEnd;

    /// <summary>The hit kept for the end of this stepper's step (<see cref="_hitAtStepEnd"/>), taken once.</summary>
    private BreakpointCorDebugManagedCallbackEventArgs? TakeHitAtEndOf(ICorDebugStepper stepper)
    {
        if (_hitAtStepEnd is not var (ended, hit) || ended != stepper)
        {
            return null;
        }
        _hitAtStepEnd = null;
        return hit;
    }

    /// <summary>A breakpoint's hit where a step ended: counted, its message written, its snapshot taken and told, those waiting
    /// for it let go, as at any hit (#4347). Whether it would stop is nothing to ask: the step's stop stands for both.</summary>
    private async Task TakeHitWithStep(BreakpointCorDebugManagedCallbackEventArgs met)
    {
        if (met.Breakpoint is not ICorDebugFunctionBreakpoint function || _breakpointManager.FindByCorBreakpoint(function) is not { } breakpoint)
        {
            return;
        }
        await HitStopsAsync(met, breakpoint, breakpoint.Bindings.Find(binding => binding.CorBreakpoint == function));
        TellTaken();
    }

    /// <summary>A located breakpoint's hit tried (<see cref="HitStopsAsync(ICorDebugThread, IHitBreakpoint, Words, Func{string}, long?)"/>),
    /// said where it is bound, its program held since the event came.</summary>
    private Task<bool> HitStopsAsync(BreakpointCorDebugManagedCallbackEventArgs met, BreakpointManager.BreakpointInfo breakpoint, BreakpointManager.BreakpointBinding? binding)
    {
        long came = _hitCame.TryGetValue(met, out StrongBox<long>? held) ? held.Value : System.Diagnostics.Stopwatch.GetTimestamp();
        return HitStopsAsync(met.Thread, breakpoint, DebuggerWords.TheBreakpoint, () => binding?.Source is { } where
            ? BreakpointHits.Reached(breakpoint.IsFunctionBreakpoint ? where.DocumentPath : breakpoint.FilePath, where.StartLine)
            : BreakpointHits.Reached(breakpoint.FilePath, breakpoint.Line), came);
    }

    /// <summary>Another thread's breakpoint the runtime handed over just as a step completed, the step's StepComplete queued
    /// behind it: put off, its thread held at the breakpoint, until the step's end has been handled; then it waits with the
    /// events put off during an evaluation, and is handled as a hit once the program goes on from the step's stop. So both
    /// stop, the step that had completed first, rather than the breakpoint ending a step no longer in progress.</summary>
    private void PutOffBehindStep(CorDebugManagedCallbackEventArgs callbackEvent, int thread, int stepping)
    {
        _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Put off: {callbackEvent.GetType().Name} on thread {thread}, behind the step completed on thread {stepping}"));
        _behindStep.Enqueue(callbackEvent);
        Continue(clearVariables: false);
    }

    /// <summary>The events put off behind a step's end (<see cref="PutOffBehindStep"/>), which has come: they wait with those put
    /// off during an evaluation, handed back in order once the program goes on.</summary>
    private void TakeBehindStep()
    {
        while (_behindStep.TryDequeue(out CorDebugManagedCallbackEventArgs? behind))
        {
            _deferredEvents.Enqueue(behind);
        }
    }

    /// <summary>An event that came while an evaluation ran: the evaluated code's own is let go, since an evaluation never
    /// stops part way; another thread's waits, its thread held where the event found it (<see cref="HoldPutOff"/>), until
    /// the evaluation's own stop is over. True when the event was either.</summary>
    private bool PutOffDuringEvaluation(CorDebugManagedCallbackEventArgs callbackEvent, ICorDebugThread thread)
    {
        if (EvalStatus.Abandoned.ContainsKey(thread.Id))
        {
            // The code of an evaluation given up, which runs on until it returns: it never stops part way either.
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Let go: {callbackEvent.GetType().Name} on thread {thread.Id}, in an evaluation given up"));
            Continue(clearVariables: false);
            return true;
        }
        if (EvalStatus.ThreadId is not { } evaluating)
        {
            if (!_stopShown)
            {
                return false;
            }
            // On its way as a pause stopped the program: answered, it waits for the continue under the pause's hold.
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Put off: {callbackEvent.GetType().Name} on thread {thread.Id}, while a stop is shown"));
            _deferredEvents.Enqueue(callbackEvent);
            ContinueProgram(_process!);
            return true;
        }
        if (thread.Id != evaluating && EvalStatus.LetThreadsRun)
        {
            // Its thread runs on with the evaluation's, so it is passed over, and the evaluation's answer says so.
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Passed over: {callbackEvent.GetType().Name} on thread {thread.Id}, during an evaluation on thread {evaluating} with every thread let go"));
            EvalStatus.PassedOver.Add(callbackEvent switch
            {
                BreakpointCorDebugManagedCallbackEventArgs or DataBreakpointCorDebugManagedCallbackEventArgs => DebuggerWords.PassedABreakpoint,
                BreakCorDebugManagedCallbackEventArgs => DebuggerWords.PassedABreak,
                _ => DebuggerWords.PassedAStop,
            });
        }
        else if (thread.Id != evaluating)
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Put off: {callbackEvent.GetType().Name} on thread {thread.Id}, during an evaluation on thread {evaluating}"));
            _deferredEvents.Enqueue(callbackEvent);
            HoldPutOff(thread, evaluating);
        }
        ContinueProgram(_process!);
        return true;
    }

    /// <summary>The thread of an event put off during an evaluation, held where the event found it until the event is
    /// handled. The runtime sends no event from a thread an evaluation's hold reached, so one sent while the evaluation
    /// runs is from a thread the hold missed: let run, it would pass that place and more, its event then tried where it
    /// had gone on to.</summary>
    private void HoldPutOff(ICorDebugThread thread, int evaluating) =>
        Hold(thread, string.Create(CultureInfo.InvariantCulture, $"its event put off during an evaluation on thread {evaluating}"));

    private void HandleBreak(object? sender, BreakCorDebugManagedCallbackEventArgs breakEventArgs)
    {
        ICorDebugThread corThread = breakEventArgs.Thread;
        if (PutOffDuringEvaluation(breakEventArgs, corThread))
        {
            return;
        }
        EndStepForStop();
        ReportStop(corThread.Id, StopReasons.Pause);
    }

    private void HandleException(object? sender, ExceptionCorDebugManagedCallbackEventArgs exceptionEventArgs)
    {
        // ICorDebugManagedCallback2 supplies the exception stage needed for filtering.
        Continue(clearVariables: false);
    }

    private async Task HandleException2(object? sender, Exception2CorDebugManagedCallbackEventArgs exceptionEventArgs)
    {
        ICorDebugThread corThread = exceptionEventArgs.Thread;
        if (EvalStatus.ThreadId == corThread.Id || EvalStatus.Abandoned.ContainsKey(corThread.Id))
        {
            // The evaluated code's own: caught inside it, or the evaluation's result.
            Continue(clearVariables: false);
            return;
        }

        ThreadId threadId = new ThreadId(corThread.Id);
        // A catch given in no frame is found on the stack, the type kept from an earlier event; one the thread ran past, nowhere.
        bool unplaced = UnplacesCatches && exceptionEventArgs.DwEventType == CorDebugExceptionCallbackType.DEBUG_EXCEPTION_CATCH_HANDLER_FOUND;
        bool ranOn = RanOnPast(corThread);
        ICorDebugFrame? eventFrame = unplaced || ranOn ? null : exceptionEventArgs.Frame;
        string? typeRead = unplaced || ranOn ? null : ExceptionTypeOf(corThread);
        string exceptionType = typeRead ?? _exceptionStates.GetValueOrDefault(threadId)?.Type ?? UnknownException;
        ICorDebugFrame? placed = exceptionEventArgs.DwEventType == CorDebugExceptionCallbackType.DEBUG_EXCEPTION_CATCH_HANDLER_FOUND && !ranOn
            ? CatchFrame(corThread, eventFrame, exceptionEventArgs.NOffset)
            : eventFrame;
        if (RecordsMoments && !EvalStatus.IsRunning && !_stopShown)
        {
            await RecordExceptionAsync(corThread, exceptionEventArgs.DwEventType, placed, exceptionEventArgs.NOffset, exceptionType);
        }
        bool shouldStop = false;
        ExceptionBreakMode breakMode = ExceptionBreakMode.Unknown;
        StackRange? handler = null;
        // Where it is caught, said at its stop: read while the handler's frame is good, before a condition's evaluation runs.
        ExceptionCatch? caught = null;
        // The exception breakpoints whose type and scenario this is, their hit counts and conditions yet to be tried.
        List<ExceptionRule> rules = [];
        // A handler outside the user's code that a step under way is to step past, unless the exception stops.
        ICorDebugFrame? stepPast = null;

        switch (exceptionEventArgs.DwEventType)
        {
            case CorDebugExceptionCallbackType.DEBUG_EXCEPTION_FIRST_CHANCE:
                {
                    bool inUserCode = IsUserCodeFrame(placed);
                    ExceptionPropagationState state = new ExceptionPropagationState
                    {
                        HasReachedUserCode = inUserCode,
                        AlwaysStopReported = false,
                        ThrownInUserCode = !_justMyCode || inUserCode || PassedOnFromUserCode(corThread),
                        Type = typeRead,
                    };
                    _exceptionStates[threadId] = state;
                    shouldStop = MatchesExceptionBreakpoint(ExceptionBreakpointFilter.All, exceptionType);
                    state.AlwaysStopReported = shouldStop;
                    breakMode = ExceptionBreakMode.Always;
                    break;
                }
            case CorDebugExceptionCallbackType.DEBUG_EXCEPTION_USER_FIRST_CHANCE:
                {
                    if (_exceptionStates.TryGetValue(threadId, out ExceptionPropagationState? state) is false)
                    {
                        // Just My Code tells no first chance: this comes at the first of the user's frames the exception meets, which threw it or called what did.
                        state = new ExceptionPropagationState
                        {
                            HasReachedUserCode = false,
                            AlwaysStopReported = false,
                            ThrownInUserCode = PassedOnFromUserCode(corThread) || ThrownIn(corThread, placed),
                        };
                        _exceptionStates[threadId] = state;
                    }
                    state.Type ??= typeRead;
                    state.HasReachedUserCode = true;
                    shouldStop = state.AlwaysStopReported is false && MatchesExceptionBreakpoint(ExceptionBreakpointFilter.All, exceptionType);
                    state.AlwaysStopReported |= shouldStop;
                    breakMode = ExceptionBreakMode.Always;
                    break;
                }
            case CorDebugExceptionCallbackType.DEBUG_EXCEPTION_CATCH_HANDLER_FOUND:
                {
                    if (placed is null)
                    {
                        // Neither the person's code nor another's is known to take it, so it decides no stop.
                        _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"A catch found on thread {corThread.Id} at offset {exceptionEventArgs.NOffset} lies in no frame on its stack: it stops nothing"));
                        _exceptionStates.Remove(threadId);
                        TakenOn(corThread);
                        break;
                    }
                    bool handlerIsUserCode = IsUserCodeFrame(placed);
                    _asyncStepper?.CaughtOn(corThread, placed);
                    bool seen = _exceptionStates.TryGetValue(threadId, out ExceptionPropagationState? state);
                    if (KnownAhead(corThread) is { } ahead)
                    {
                        bool passing = IsCompilersCatch(placed, exceptionEventArgs.NOffset);
                        if (passing || IsCatchAhead(placed, exceptionEventArgs.NOffset, ahead))
                        {
                            // Tried at its throw, the person's catch ahead known: neither the compiler's catches on the way nor that one tells it again.
                            _exceptionStates.Remove(threadId);
                            if (!passing)
                            {
                                TakenOn(corThread);
                            }
                            break;
                        }
                    }
                    if (SettledThroughAwaits(corThread, placed, exceptionEventArgs.NOffset) is { } settled)
                    {
                        _exceptionStates.Remove(threadId);
                        bool thrownInUserCode = !seen || state!.ThrownInUserCode;
                        if (settled.Catch is { } person)
                        {
                            // Taken past its awaits by the person's catch: tried once, here, where it was thrown, its frames still there.
                            PassesOn(corThread, thrownInUserCode, person);
                            rules = MatchingRules(exceptionType, thrownInUserCode, settled.Scenario);
                            breakMode = ExceptionBreakMode.Always;
                            caught = rules.Count > 0 ? CaughtAt(person) : null;
                            break;
                        }
                        // Caught only to fault a task nothing awaiting it catches: told once, where it was thrown, its frames still there.
                        bool told = EndsUnhandledAlready(corThread);
                        EndsUnhandled(corThread);
                        bool unhandled = settled.Scenario is Passenger.Dap.ExceptionScenarios.Unhandled;
                        shouldStop = !told && (unhandled ? _exceptionRules is null : _justMyCode && MatchesExceptionBreakpoint(ExceptionBreakpointFilter.UserUnhandled, exceptionType));
                        rules = told ? [] : MatchingRules(exceptionType, thrownInUserCode, settled.Scenario);
                        breakMode = unhandled ? ExceptionBreakMode.Unhandled : ExceptionBreakMode.UserUnhandled;
                        break;
                    }
                    if ((handlerIsUserCode || !_justMyCode) && IsCompilersCatch(placed, exceptionEventArgs.NOffset))
                    {
                        // No handler of the person's: what it takes is thrown again past its awaits, or where its task is awaited, and settled there.
                        _exceptionStates.Remove(threadId);
                        PassesOn(corThread, !seen || state!.ThrownInUserCode);
                        break;
                    }
                    TakenOn(corThread);
                    shouldStop = _justMyCode && handlerIsUserCode is false && seen && state!.HasReachedUserCode && MatchesExceptionBreakpoint(ExceptionBreakpointFilter.UserUnhandled, exceptionType);
                    // Without Just My Code every frame is the user's, so an exception is handled in user code or not at all.
                    bool handledInUserCode = !_justMyCode || handlerIsUserCode;
                    if (seen || !_justMyCode)
                    {
                        rules = MatchingRules(exceptionType, state?.ThrownInUserCode ?? true,
                            handledInUserCode ? Passenger.Dap.ExceptionScenarios.HandledInUserCode : Passenger.Dap.ExceptionScenarios.HandledInExternalCode);
                    }
                    _exceptionStates.Remove(threadId);
                    breakMode = shouldStop || !handledInUserCode ? ExceptionBreakMode.UserUnhandled : ExceptionBreakMode.Always;
                    if (_justMyCode && !handlerIsUserCode)
                    {
                        handler = RangeOf(placed);
                        stepPast = shouldStop || EvalStatus.IsRunning ? null : placed;
                    }
                    if (stepPast is not null && rules.Count == 0)
                    {
                        StepPastHandler(corThread, stepPast);
                        stepPast = null;
                    }
                    if (shouldStop || rules.Count > 0)
                    {
                        caught = CaughtAt(placed, exceptionEventArgs.NOffset);
                    }
                    break;
                }
            case CorDebugExceptionCallbackType.DEBUG_EXCEPTION_UNHANDLED:
                {
                    bool seen = _exceptionStates.Remove(threadId, out ExceptionPropagationState? state);
                    TakenOn(corThread);
                    // One told already where it was thrown, ending through what awaited it, has nothing new to tell.
                    bool told = EndsUnhandledAlready(corThread);
                    // A client that gives no exception breakpoints has every unhandled exception stop; one that does, where they say.
                    shouldStop = !told && _exceptionRules is null;
                    rules = told ? [] : MatchingRules(exceptionType, seen ? state!.ThrownInUserCode : !_justMyCode || IsUserCodeFrame(placed),
                        Passenger.Dap.ExceptionScenarios.Unhandled);
                    breakMode = ExceptionBreakMode.Unhandled;
                    break;
                }
        }

        if (EvalStatus.IsRunning || _stopShown)
        {
            // Another thread's, queued or come with a pause: decided while its frame is good, its stop put off.
            if ((shouldStop || rules.Count > 0) && EvalStatus.LetThreadsRun)
            {
                _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Passed over: a stop at an exception on thread {corThread.Id}, during an evaluation on thread {EvalStatus.ThreadId} with every thread let go"));
                EvalStatus.PassedOver.Add(DebuggerWords.PassedAnException(exceptionType));
            }
            else if (shouldStop || rules.Count > 0)
            {
                _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Put off: a stop at an exception on thread {corThread.Id}, during an evaluation on thread {EvalStatus.ThreadId} or a stop shown"));
                _deferredEvents.Enqueue(new DeferredExceptionStop(corThread, breakMode, handler, exceptionType, shouldStop, rules, stepPast, caught));
                if (EvalStatus.ThreadId is int evaluating)
                {
                    HoldPutOff(corThread, evaluating);
                }
            }
            ContinueProgram(_process!);
            return;
        }
        await StopAtExceptionIfHit(new DeferredExceptionStop(corThread, breakMode, handler, exceptionType, shouldStop, rules, stepPast, caught));
    }

    /// <summary>Stops at an exception a filter stops at, or one of its exception breakpoints whose hit count and condition
    /// allow; else lets the program go on, past a handler outside the user's code a step under way would stop in.</summary>
    private async Task StopAtExceptionIfHit(DeferredExceptionStop exception)
    {
        IReadOnlyList<int> hit = exception.Rules.Count == 0 ? [] : await TryExceptionRules(exception.Thread, exception.ExceptionType, exception.Rules);
        if (!exception.Stops && hit.Count == 0)
        {
            if (exception.StepPast is { } handlerFrame && !EvalStatus.IsRunning)
            {
                StepPastHandler(exception.Thread, handlerFrame);
            }
            Continue(clearVariables: true);
            return;
        }
        StopAtException(exception.Thread, exception.BreakMode, exception.ExceptionType, exception.Handler, hit, exception.Caught);
    }

    private void StopAtException(ICorDebugThread corThread, ExceptionBreakMode breakMode, string type, StackRange? handler = null, IReadOnlyList<int>? hit = null, ExceptionCatch? caught = null)
    {
        EndStepForStop();
        _exceptionBreakModes[new ThreadId(corThread.Id)] = (breakMode, caught, type == UnknownException ? null : type);
        _unhandledByUser = breakMode is ExceptionBreakMode.UserUnhandled && handler is { } range ? (corThread.Id, range) : null;
        ReportStop(corThread.Id, StopReasons.Exception, hitBreakpointIds: hit is { Count: > 0 } ? hit : null);
    }

    /// <summary>The exception breakpoints for an exception of this type thrown where it was and handled as it is (or not).</summary>
    private List<ExceptionRule> MatchingRules(string exceptionType, bool thrownInUserCode, Passenger.Dap.ExceptionScenarios handled)
    {
        if (_exceptionRules is not { Count: > 0 } rules)
        {
            return [];
        }
        Passenger.Dap.ExceptionScenarios thrown = thrownInUserCode ? Passenger.Dap.ExceptionScenarios.ThrownInUserCode : Passenger.Dap.ExceptionScenarios.ThrownInExternalCode;
        return [.. rules.Where(rule => rule.Refused is null && rule.Request.Scenarios.HasFlag(thrown) && rule.Request.Scenarios.HasFlag(handled) && rule.IsFor(exceptionType))];
    }

    /// <summary>Tries the exception breakpoints an exception matched as every breakpoint's hit is tried
    /// (<see cref="HitStopsAsync"/>). The ids of those that stop.</summary>
    private async Task<IReadOnlyList<int>> TryExceptionRules(ICorDebugThread thread, string exceptionType, IReadOnlyList<ExceptionRule> rules)
    {
        List<int> stopping = [];
        foreach (ExceptionRule rule in rules)
        {
            if (await HitStopsAsync(thread, rule, DebuggerWords.TheBreakpointOn(exceptionType), () => BreakpointHits.ExceptionReached(exceptionType)))
            {
                stopping.Add(rule.Id);
            }
        }
        return stopping;
    }

    /// <summary>An exception's type where nothing read it.</summary>
    private const string UnknownException = "<unknown exception>";

    /// <summary>The type of the exception passing through a thread, as said; null where the runtime gives it as no object it
    /// can read, as it does at times for an exception's later events (the thread's exception then held by no object).</summary>
    private static string? ExceptionTypeOf(ICorDebugThread thread)
    {
        try
        {
            return thread.TryGetCurrentException(out ICorDebugValue? exception) is Cor.S_OK && exception is ICorDebugValue2 typed
                && typed.TryGetExactType(out ICorDebugType? type) is Cor.S_OK && type is not null ? GetCorDebugTypeFriendlyName(type) : null;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return null;
        }
    }

    /// <summary>Whether a thread ran on past the event it is handled for, as the runtime lets one at times under load: it
    /// held the thread for none of its events, whose next is queued already, so all are handed over together, each read as
    /// the thread stands after them (another call in the frame's place, the exception let go). Such an event is placed in no
    /// frame, so nothing is decided from where the thread now stands.</summary>
    private bool RanOnPast(ICorDebugThread thread)
    {
        if (_process is not ICorDebugController process || process.TryHasQueuedCallbacks(thread, out bool queued) is not Cor.S_OK || !queued)
        {
            return false;
        }
        _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"An exception's event on thread {thread.Id} comes with another of its events queued, the thread run on past it: it is placed in no frame"));
        return true;
    }

    /// <summary>The frame a catch the runtime found stands in: the frame its event gives, unless its method has no catch or
    /// filter whose handler holds <paramref name="handlerOffset"/>, as one of another call found by its stack pointer
    /// alone; else the frame found on the stack (<see cref="HandlerFrame"/>), as the runtime places some in no frame; null
    /// for none. A stub's catch of no IL offset, and a frame whose method's body is not read, keep the frame given.</summary>
    private ICorDebugFrame? CatchFrame(ICorDebugThread thread, ICorDebugFrame? given, uint handlerOffset)
    {
        if (given is not null && (handlerOffset == NoILOffset || CatchesAt(given, handlerOffset) is not false))
        {
            return given;
        }
        if (given is not null)
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"A catch found on thread {thread.Id} at offset {handlerOffset} is not the given frame's: it is looked for on the stack"));
        }
        return HandlerFrame(thread, handlerOffset);
    }

    /// <summary>The IL offset a stub's catch is given at.</summary>
    private const uint NoILOffset = uint.MaxValue;

    /// <summary>Whether a frame's method has a catch or filter whose handler holds <paramref name="handlerOffset"/>; null
    /// where that cannot be read (no IL frame, its body unread).</summary>
    private bool? CatchesAt(ICorDebugFrame frame, uint handlerOffset)
    {
        try
        {
            return frame is ICorDebugILFrame il && FindModule(il.Function.Module) is { } module
                ? module.MetadataReader.CatchesAt(il.Function.Token, (int)handlerOffset, module.MetadataReader.VersionOf(il))
                : null;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return null;
        }
    }

    /// <summary>Whether a frame's catch or filter whose handler holds <paramref name="handlerOffset"/> guards where the frame
    /// stands; false where the frame cannot be read.</summary>
    private bool Guards(ICorDebugFrame frame, uint handlerOffset)
    {
        try
        {
            return frame is ICorDebugILFrame il && FindModule(il.Function.Module) is { } module && il.TryGetIP(out uint at, out _) is Cor.S_OK
                && module.MetadataReader.GuardsAt(il.Function.Token, (int)at, (int)handlerOffset, module.MetadataReader.VersionOf(il));
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return false;
        }
    }

    /// <summary>The frame of a catch the runtime found but placed in no frame: the newest on the thread's stack whose
    /// method's catch or filter whose handler holds <paramref name="handlerOffset"/> guards where the frame stands; null for none.</summary>
    private ICorDebugFrame? HandlerFrame(ICorDebugThread thread, uint handlerOffset)
    {
        try
        {
            return FramesOnStack(thread).FirstOrDefault(frame => Guards(frame, handlerOffset));
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The frame of a catch found on thread {thread.Id} was not read: {error.Message}"));
            return null;
        }
    }

    /// <summary>Whether an exception was thrown in a frame: the innermost of its chain's frames, the runtime's exception
    /// dispatch running in chains of its own above the frame that threw.</summary>
    private static bool ThrownIn(ICorDebugThread thread, ICorDebugFrame? frame)
    {
        if (frame is null || RangeOf(frame) is not { } range)
        {
            return false;
        }
        try
        {
            foreach (ICorDebugChain chain in thread.EnumerateChains().Where(chain => chain.IsManaged))
            {
                bool innermost = true;
                foreach (ICorDebugFrame each in chain.EnumerateFrames())
                {
                    if (RangeOf(each) == range)
                    {
                        return innermost;
                    }
                    innermost = false;
                }
            }
            return false;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return false;
        }
    }

    private bool IsUserCodeFrame(ICorDebugFrame? frame)
    {
        if (_justMyCode is false)
        {
            return false;
        }

        try
        {
            return frame is not null && FindModule(frame.Function.Module) is { IsUserCode: true }
                && (frame.Function is not ICorDebugFunction2 function || function.TryGetJMCStatus(out bool isJustMyCode) is not Cor.S_OK || isJustMyCode);
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return false;
        }
    }

    private bool MatchesExceptionBreakpoint(ExceptionBreakpointFilter filter, string exceptionType)
    {
        return _exceptionBreakpoints.Any(breakpoint => breakpoint.Filter == filter && MatchesCondition(breakpoint.Condition, exceptionType));

        static bool MatchesCondition(string? condition, string type)
        {
            if (string.IsNullOrWhiteSpace(condition))
            {
                return true;
            }

            ReadOnlySpan<char> typeAsSpan = type.AsSpan();
            ReadOnlySpan<char> trimmed = condition.AsSpan().Trim();
            bool exclude = trimmed.StartsWith('!');
            if (exclude)
            {
                trimmed = trimmed[1..];
            }

            bool contains = false;
            foreach (Range range in trimmed.SplitAny([',', ' ', '\t', '\r', '\n']))
            {
                ReadOnlySpan<char> entry = trimmed[range].Trim();
                if (entry.IsEmpty)
                {
                    continue;
                }

                if (entry.Equals(typeAsSpan, StringComparison.Ordinal))
                {
                    contains = true;
                    break;
                }
            }
            return exclude ? !contains : contains;
        }
    }
}
