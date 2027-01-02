using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.ExpressionEvaluator.Cil;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Models;
using Passenger.Debugger.Models.Response;

namespace Passenger.Debugger;

public partial class ManagedDebugger
{
    private ICorDebug? _corDebug;
    private ICorDebugProcess? _process;

    /// <summary>The runtime of the program debugged, set as it is reached.</summary>
    internal DebuggedRuntime Runtime { get; private set; } = DebuggedRuntime.Dotnet;

    /// <summary>Set on the runtime's callback thread the moment the debuggee is gone, before the event is
    /// queued: from then on mscordbi neuters the process on its own thread and shuts its transport down, and
    /// a call into the process races that and can crash the adapter (a Stop or Detach sent over a transport
    /// being torn down).</summary>
    private readonly ManualResetEventSlim _exited = new();
    private readonly CorDebugManagedCallback _callbacks;
    private readonly BreakpointManager _breakpointManager;
    private readonly VariableManager _variableManager;
    private readonly FrameReferenceManager _frameReferenceManager;
    private readonly Action<string>? _logger;
    private sealed class ThreadInfo(ICorDebugThread thread)
    {
        public ICorDebugThread Thread { get; } = thread;

        /// <summary>The name the program gave it, as last read; null for none.</summary>
        public string? Name { get; set; }

        /// <summary>Whether <see cref="Name"/> was read since the program last named the thread.</summary>
        public bool NameRead { get; set; }
    }

    private readonly Dictionary<int, ThreadInfo> _threads = new();
    private int? _mainThreadId;
    /// <summary>The operating system's thread the launched program was started on, which runs its Main, where it can be told.</summary>
    private int? _initialThreadId;
    /// <summary>The loaded modules, each by the runtime's own object for it, never by its base address: one assembly loaded
    /// into two load contexts is two modules over one image, at one address, with code of its own in each.</summary>
    private readonly Dictionary<ICorDebugModule, ModuleInfo> _modules = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<COR_TYPEID> _initializedStaticTypes = [];
    private ICorDebugFunction? _suppressFinalizeFunction;
    /// <summary>
    /// Monotonically increasing version of the set of loaded debuggee modules. Incremented whenever a module
    /// is loaded or unloaded, so anything derived from <see cref="AllModules"/> (the expression compile cache and the
    /// metadata-blocks cache) can detect staleness and rebuild.
    /// </summary>
    internal int ModuleSet_Version { get; private set; }
    private bool _isAttached;
    private int? _pendingAttachProcessId;
    private (string Relay, string? Modules, string? Token)? _pendingRelay;

    /// <summary>Whether the program is a device's, reached through Passenger's relay: its threads' ids are the device's.</summary>
    private bool _throughRelay;

    /// <summary>The process attached to, by its id where the adapter runs, while held; 0 for none.</summary>
    private int _attachedId;

    /// <summary>The process an attach is to take hold of, from the attach request until its runtime has been let go (or was
    /// running already); 0 when there is none. One held at its start (DOTNET_DefaultDiagnosticPortSuspend) waits there for
    /// the debugger, so an attach that fails, or a session that ends first, lets it go (<see cref="ReleaseHeldTargetAsync"/>).</summary>
    private int _heldTarget;

    /// <summary>Whether the session's program was launched for it (by the adapter, or in the client's terminal) rather than
    /// attached to: only such a program ends with a client that goes without disconnecting (<see cref="AbandonAsync"/>).</summary>
    private bool _launched;
    private bool _justMyCode;

    /// <summary>Whether the client's last step or continue was forced (Force Step Into and Over, Force Run to Cursor): it
    /// runs without Just My Code, its stop read so too, and passes every breakpoint by but Run to Cursor's.</summary>
    private bool _forcing;

    /// <summary>Just My Code as the step under way and its stop take it: off for a forced one.</summary>
    private bool JustMyCodeNow => _justMyCode && !_forcing;

    /// <summary>The assemblies the client carries into the program, by name, never the user's code (<see cref="Carry"/>).</summary>
    private HashSet<string> _carried = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Takes the names of the assemblies the client carries into the program for this session, before it launches
    /// or attaches: their code, however built, is never the user's, so Just My Code steps through it and over it.</summary>
    public void Carry(IReadOnlyList<string> assemblies) => _carried = new HashSet<string>(assemblies, StringComparer.OrdinalIgnoreCase);

    /// <summary>The folders whose source is the user's own (<see cref="Own"/>).</summary>
    private IReadOnlyList<string> _ownFolders = [];

    /// <summary>Folders under <see cref="_ownFolders"/> whose files are not the user's (<see cref="Own"/>).</summary>
    private IReadOnlyList<string> _ownApart = [];

    /// <summary>Whether a module is the user's code only where its symbols name a file under <see cref="_ownFolders"/>.</summary>
    private bool _ownAlone;

    /// <summary>What the console says to do of the user's code compiled optimized before the debugger came, or null for the
    /// debugger's own words.</summary>
    private string? _optimizedAdvice;

    /// <summary>Takes the folders whose source the user writes for this session, before it launches or attaches, none of
    /// <paramref name="apart"/>'s files the user's: a module whose symbols name a file of them is the user's code however it
    /// was built (<see cref="OwnUnoptimized"/>). With <paramref name="alone"/> no other module is (an engine's editor runs its
    /// own unoptimized), nor a method placed only in other files; <paramref name="optimizedAdvice"/>, where given, says how
    /// to have the user's code compiled for debugging.</summary>
    public void Own(IReadOnlyList<string> folders, bool alone = false, string? optimizedAdvice = null, IReadOnlyList<string>? apart = null)
    {
        _ownFolders = [.. folders.Where(f => f.Length > 0)];
        _ownApart = [.. (apart ?? []).Where(f => f.Length > 0)];
        _ownAlone = alone && _ownFolders.Count > 0;
        _optimizedAdvice = optimizedAdvice;
    }

    /// <summary>The folder the program's builds name relative paths from (<see cref="NamePathsFrom"/>), or null.</summary>
    private string? _pathsFrom;

    /// <summary>Takes the folder the program's builds name relative paths from for this session, before it launches or
    /// attaches (an engine's editor, which compiles its project's code there and loads it from memory): a module with no
    /// file finds its symbols where its image names them relative to it, and a document its symbols name relative, from no
    /// folder up from the module's file, is that folder's.</summary>
    public void NamePathsFrom(string? folder) => _pathsFrom = folder is { Length: > 0 } ? folder : null;

    private bool _stopAtEntry;
    private EntryBreakpoint? _entryBreakpoint;
    private sealed record EntryBreakpoint(ICorDebugFunctionBreakpoint CorBreakpoint, ModuleInfo Module, int MethodToken, int IlOffset);

    // The active exception filters and optional type conditions supplied by the DAP client.
    private IReadOnlyList<ExceptionBreakpointRequest> _exceptionBreakpoints = [];
    // The client's CLR exception breakpoints, or null when it has given none (and every unhandled exception stops).
    private IReadOnlyList<ExceptionRule>? _exceptionRules;
    // Per-thread state retained between callbacks for the same exception propagation sequence.
    private readonly Dictionary<ThreadId, ExceptionPropagationState> _exceptionStates = [];
    // The mode that caused each thread's latest exception stop, where its exception is caught, and its type as its event gave it, for the exceptionInfo response.
    private readonly Dictionary<ThreadId, (ExceptionBreakMode Mode, ExceptionCatch? Caught, string? Type)> _exceptionBreakModes = [];
    private AsyncStepper? _asyncStepper;
    private CilExpressionEvaluator _expressionEvaluator = null!;

    /// <summary>A process attached to, held on Windows (its handle open, so its id is never another's meanwhile) for the
    /// exit code the system tells a process that is not its parent.</summary>
    private Process? _attached;

    /// <summary>The program the adapter launched, and how it ended once it has.</summary>
    private SuspendedLaunch? _launch;
    private Task<int?>? _launchExit;

    /// <summary>The socket and pipes the launched program's runtime keeps in its temporary folder, which it leaves when ended.</summary>
    private Core.RuntimeFiles? _launchFiles;
    private Task? _launchOutput;

    /// <summary>When the launched program's output was last read (a <see cref="Stopwatch"/> timestamp).</summary>
    private long _lastOutputAt;
    private int _exitReported;
    private int _terminatedReported;
    private TaskCompletionSource _exitTold = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>Why the debugging ended other than by the program's end or the client's asking: the runtime's own debugging
    /// of the program failed (<see cref="HandleDebuggerError"/>), after which it answers nothing; null until then.</summary>
    public Core.Words? Failure { get; private set; }

    /// <summary>Tells the client its debugging has ended, once, after the program's end was told: for a launched program as
    /// its process ends, whatever became of the runtime's word of it, which mscordbi may lose tearing down.</summary>
    private void ReportTerminated()
    {
        if (Interlocked.Exchange(ref _terminatedReported, 1) == 0)
        {
            OnTerminated?.Invoke();
        }
    }

    /// <summary>A launched program's process has ended: what its runtime <paramref name="left"/> in its temporary folder
    /// removed, its end told, then the end of its debugging.</summary>
    private async Task EndedLaunchAsync(Task<int?> ended, Core.RuntimeFiles? left)
    {
        int? exitCode = await ended.ConfigureAwait(false);
        // Its runtime takes its socket and pipes away only as it ends of itself, never as Stop ends it.
        left?.Remove();
        await ReportExitAsync(exitCode).ConfigureAwait(false);
        ReportTerminated();
    }

    /// <summary>Tells the client the program has ended, once, after the last of its output, and why its exit code is lost
    /// where it is. A second caller (the runtime's word of the end, after the wait's) ends only once it has been told, so
    /// the end it tells next comes after.</summary>
    private async Task ReportExitAsync(int? exitCode)
    {
        if (Interlocked.Exchange(ref _exitReported, 1) == 1)
        {
            await Task.WhenAny(_exitTold.Task, Task.Delay(TimeSpan.FromSeconds(15))).ConfigureAwait(false);
            return;
        }
        try
        {
            await WaitForLastOutputAsync().ConfigureAwait(false);
            if (exitCode is null && _launch?.CodeLost is { } lost)
            {
                OnConsole?.Invoke($"The program ended, but its exit code is lost: {lost}.\n");
            }
            OnExited?.Invoke(exitCode);
        }
        finally
        {
            _exitTold.TrySetResult();
        }
    }

    /// <summary>Waits for the launched program's output readers to end, while its output still comes: a program it started
    /// that holds its output open gives up the wait once a second passes with nothing read, and 3 s at the most, far longer
    /// than what a pipe holds takes to read: what still comes then is that program's.</summary>
    private async Task WaitForLastOutputAsync()
    {
        if (_launchOutput is not { } output)
        {
            return;
        }
        long began = Stopwatch.GetTimestamp();
        while (await Task.WhenAny(output, Task.Delay(TimeSpan.FromMilliseconds(100))).ConfigureAwait(false) != output)
        {
            long quietSince = Math.Max(began, Interlocked.Read(ref _lastOutputAt));
            if (Stopwatch.GetElapsedTime(quietSince) >= TimeSpan.FromSeconds(1) || Stopwatch.GetElapsedTime(began) >= TimeSpan.FromSeconds(3))
            {
                _launch?.LeaveOutput();
                return;
            }
        }
    }

    /// <summary>How the program ended, once the runtime has said it has: a launched one's as its wait saw it, an attached
    /// one's as Windows tells it; null where it cannot be known (attached on macOS or Linux, where only a parent learns it).</summary>
    private async Task<int?> EndedWithAsync()
    {
        // The program's own end follows the runtime's word of it by a moment.
        if (_launchExit is { } ended)
        {
            await Task.WhenAny(ended, Task.Delay(TimeSpan.FromSeconds(2))).ConfigureAwait(false);
            return ended.IsCompletedSuccessfully ? ended.Result : null;
        }
        try
        {
            return OperatingSystem.IsWindows() && _attached is { } attached && attached.WaitForExit(TimeSpan.FromSeconds(2)) ? attached.ExitCode : null;
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    /// <summary>Opens a process's handle and keeps it open with the process; false when the system will not open it.</summary>
    private static bool TryHold(Process process)
    {
        try
        {
            _ = process.SafeHandle;
            return true;
        }
        catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    // Every event below is raised on any thread (the runtime's callback thread, a request's, an output reader).
    public event Action<StopInfo>? OnStopped;
    public event Action<int?>? OnExited;
    public event Action? OnTerminated;
    public event Action<int>? OnThreadStarted;
    public event Action<int>? OnThreadExited;
    /// <summary>A module loaded, as <see cref="Described"/> says it.</summary>
    public event Action<DapModule>? OnModuleLoaded;

    /// <summary>A module's symbols loaded since it was told of (decompiled for a frame in it).</summary>
    public event Action<DapModule>? OnModuleChanged;

    public event Action<DapModule>? OnModuleUnloaded;
    // Output text, isError (true for stderr, false for stdout)
    public event Action<string, bool>? OnOutput;
    /// <summary>What the debugger itself has to tell the user, beside the program's output.</summary>
    public event Action<string>? OnConsole;

    /// <summary>A breakpoint's log message for the console, with the id of the breakpoint that logged it.</summary>
    public event Action<string, int>? OnLogged;

    /// <summary>What the program logged for its debugger (Debug's and Trace's lines, Debugger.Log's messages), a line for
    /// each message (<see cref="LoggedLine"/>).</summary>
    public event Action<string>? OnProgramLogged;
    public event Action<Words>? OnFirstCallFailed;
    public event Action<int, string>? OnProcessStarted;

    /// <summary>The debugger has hold of a process it attached to, told before configurationDone answers.</summary>
    public event Action<int>? OnAttached;
    public event Action<BreakpointManager.BreakpointInfo>? OnBreakpointChanged;
    /// <summary>Asks the client to start a program in its terminal, held at its start, and answers with its process; it
    /// fails, rather than waits for good, when the client never answers.</summary>
    public event Func<LaunchInfo, Task<int>> SendRunInTerminalRequest = null!;

    internal EvalStatus EvalStatus { get; }

    /// <summary>The System.Type the program made for each type an expression named, kept for the session.</summary>
    internal ExpressionEvaluator.Cil.SystemTypes SystemTypes { get; } = new();

    private readonly Channel<CorDebugManagedCallbackEventArgs> _runtimeEventChannel;
    public readonly EngineLock DapRequestAndRuntimeEventLock = new();

    /// <summary>Where symbols decompiled for assemblies without their own are kept; none without it, a frame of such an
    /// assembly then shown without source.</summary>
    private readonly Decompilation.SymbolCache? _symbols;

    /// <summary>Each assembly's PDB asked of the symbol servers this session, by its version (MVID), running or done: kept
    /// where one gave it, else the decompile the cache has read or one made; locked itself, as they are asked for under the
    /// engine's lock and made off it.</summary>
    private readonly Dictionary<Guid, Task<bool>> _fetching = [];

    /// <summary>Each assembly's decompile this session, by its version, running or done, whoever asked: its symbols made, or
    /// a breakpoint in a decompiled document. Locked itself, as <see cref="_fetching"/>.</summary>
    private readonly Dictionary<Guid, Task<bool>> _decompiling = [];

    /// <summary>Cancelled as the session ends, which gives up a decompile under way and a start still waiting for the
    /// program's runtime.</summary>
    private readonly CancellationTokenSource _ending = new();

    /// <summary>The session is ending (a disconnect, a terminate, the client gone): what waits on it gives up. Called before the
    /// engine's lock is asked for, since configurationDone holds that lock while it waits for the program's runtime.</summary>
    public void Ending() => Core.UnawaitedWork.Observe(_ending.CancelAsync());

    /// <summary>A request that leaves the stop (a continue, a step, a disconnect, a terminate) has come and waits for the
    /// engine's lock: an evaluation a read is running for the stop is left at once to end in the program, and no read
    /// evaluates, until that request holds the lock and calls <see cref="Left"/>. Called once it is in line for it.</summary>
    public void Leaving() => EvalStatus.Leave();

    /// <summary>The request that called <see cref="Leaving"/> holds the engine's lock.</summary>
    public void Left() => EvalStatus.Left();

    /// <summary>Set while a read (frames, values, an evaluation the client asked for) holds the engine's lock, whose
    /// evaluations give way to a request that leaves the stop.</summary>
    public bool Reading
    {
        get => EvalStatus.ForRead;
        set => EvalStatus.ForRead = value;
    }

    /// <summary>How often the program has been let go, so an event put off for a decompile is dropped when it was let go
    /// meanwhile (<see cref="AfterDecompiling"/>).</summary>
    private int _continued;

    public ManagedDebugger(Action<string>? logger = null, Decompilation.SymbolCache? symbols = null)
    {
        _logger = logger;
        _symbols = symbols;
        _breakpointManager = new BreakpointManager();
        _variableManager = new VariableManager();
        _frameReferenceManager = new FrameReferenceManager();
        _callbacks = new CorDebugManagedCallback();
        EvalStatus = new EvalStatus
        {
            AbortWhenDue = (thread, eval, after) => Core.UnawaitedWork.Observe(AbortWhenDueAsync(thread, eval, after)),
            WhyNoAbortTakes = WhyNoAbortTakes,
            WhyNoneRuns = WhyNoneRuns,
            Running = EvaluationRunning,
            HoldOthers = HoldOthersDuringEvaluation,
            GoesButOn = GoesButOn,
            HoldsAgain = () => HoldBegins(),
            ClearStarts = ClearStartsAsync,
            Log = logger,
            PlacesGiven = PlacesGiven,
            TellThreads = logger is null ? null : thread => logger(WhereThreadsStand(thread)),
        };
        _asyncStepper = new AsyncStepper(this);
        // The runtime's callback thread writes, and so does whichever thread hands back an event put off during an evaluation.
        _runtimeEventChannel = Channel.CreateUnbounded<CorDebugManagedCallbackEventArgs>(new UnboundedChannelOptions
        {
            SingleReader = false,
            SingleWriter = false
        });
        _callbacks.OnAnyEvent += QueueEvent;
        // Not held: it serves the runtime's events for as long as the session lasts.
        Core.UnawaitedWork.Observe(Core.BackgroundWork.Unheld(ProcessRuntimeEventQueue));
        // Not held, and off the program's path: the session's first condition, message, watch or snapshot then compiles warm.
        Core.UnawaitedWork.Observe(Core.BackgroundWork.Unheld(ExpressionEvaluator.Compiler.CilExpressionCompiler.WarmUp));
    }

    private void QueueEvent(object? sender, CorDebugManagedCallbackEventArgs e)
    {
        // Every event comes with the program held, until a continue lets it go.
        HoldBegins(heard: true);
        if (e is ExitProcessCorDebugManagedCallbackEventArgs)
        {
            _exited.Set();
            _coreLibCame.TrySetResult();
        }
        else if (e is EvalCompleteCorDebugManagedCallbackEventArgs or EvalExceptionCorDebugManagedCallbackEventArgs)
        {
            int? thread = EvaluationThread(e)?.TryGetID(out uint id) is Cor.S_OK ? (int)id : null;
            EvalStatus.EndCame(e, thread);
            if (thread is int on && TimesHolds)
            {
                _holds.Returned(on, System.Diagnostics.Stopwatch.GetTimestamp());
            }
        }
        else if (e is BreakpointCorDebugManagedCallbackEventArgs or Exception2CorDebugManagedCallbackEventArgs)
        {
            _hitCame.AddOrUpdate(e, new StrongBox<long>(System.Diagnostics.Stopwatch.GetTimestamp()));
        }
        _runtimeEventChannel.Writer.TryWrite(e);
    }

    /// <summary>Handles the runtime's events queued so far, for a request about to run. The caller holds the engine's lock,
    /// which is not re-entrant: taking it again here would wait for good.</summary>
    public async Task DrainRuntimeEventQueue()
    {
        ChannelReader<CorDebugManagedCallbackEventArgs> reader = _runtimeEventChannel.Reader;
        while (reader.TryRead(out CorDebugManagedCallbackEventArgs? callbackEvent))
        {
            await OnAnyEvent(this, callbackEvent).ConfigureAwait(false);
        }
    }

    private async Task ProcessRuntimeEventQueue()
    {
        try
        {
            ChannelReader<CorDebugManagedCallbackEventArgs> reader = _runtimeEventChannel.Reader;
            while (await reader.WaitToReadAsync())
            {
                // A request holding the lock drains the events itself, so the read below may find none.
                using (await DapRequestAndRuntimeEventLock.LockAsync())
                {
                    if (reader.TryRead(out CorDebugManagedCallbackEventArgs? callbackEvent) is false)
                    {
                        continue;
                    }

                    await OnAnyEvent(this, callbackEvent).ConfigureAwait(false);
                }
            }
        }
        catch (Exception e)
        {
            _logger?.Invoke($"Critical failure processing runtime event queue, no further events will be processed: {e}");
            throw;
        }
    }

    /// <summary>Handles the runtime's events while an evaluation runs, under the request's hold of the engine's lock, until
    /// the evaluation's end; that of one given up earlier is let go on the way. Ends when the evaluation is given up.</summary>
    internal async Task<CorDebugManagedCallbackEventArgs> ProcessRuntimeEventsUntilEvalEvent()
    {
        CancellationToken givenUp = EvalStatus.Reading;
        ChannelReader<CorDebugManagedCallbackEventArgs> reader = _runtimeEventChannel.Reader;
        while (await reader.WaitToReadAsync(givenUp))
        {
            if (reader.TryRead(out CorDebugManagedCallbackEventArgs? callbackEvent) is false)
            {
                throw new UnreachableException("Expected to read an event from the runtime event queue, but none was available");
            }

            bool abandoned = IsAbandonedEvaluationsEnd(callbackEvent);
            await OnAnyEvent(this, callbackEvent).ConfigureAwait(false);
            if (callbackEvent is EvalCompleteCorDebugManagedCallbackEventArgs or EvalExceptionCorDebugManagedCallbackEventArgs && !abandoned)
            {
                // The program's code ran, whose reads lie in the ring with the rest.
                ForgetLines();
                return callbackEvent;
            }
        }
        throw new DebuggerException(DebuggerWords.EventsEnded);
    }

    private static ICorDebugThread? EvaluationThread(CorDebugManagedCallbackEventArgs callbackEvent) => callbackEvent switch
    {
        EvalCompleteCorDebugManagedCallbackEventArgs complete => complete.Thread,
        EvalExceptionCorDebugManagedCallbackEventArgs exception => exception.Thread,
        _ => null,
    };

    private bool IsAbandonedEvaluationsEnd(CorDebugManagedCallbackEventArgs callbackEvent) =>
        EvaluationThread(callbackEvent) is { } thread && EvalStatus.Abandoned.ContainsKey(thread.Id);

    /// <summary>The end of an evaluation given up because it could not be stopped, come at last: its value is let go, its
    /// thread is free for evaluations again, and the program goes on, from the stop the evaluation began at, with the step
    /// that waited for it, whose stepper refused is its own event's failure (<see cref="StepsOn"/>).</summary>
    private void LetGoAbandonedEvaluation(CorDebugManagedCallbackEventArgs callbackEvent)
    {
        ICorDebugThread thread = ForgetAbandonedEvaluation(callbackEvent);
        if (_stepAfterEvaluation is (int stepping, StepType type) && stepping == thread.Id)
        {
            // The evaluation's session is over (the runtime ends it before it tells of the end), so this stepper is the stop's.
            _stepAfterEvaluation = null;
            SetupStepper(thread, type, EnumerateFramesForThread(thread).First());
        }
        Continue(clearVariables: false);
    }

    /// <summary>Lets go of an evaluation given up whose end has come, its value and its place among those given up; its thread.</summary>
    private ICorDebugThread ForgetAbandonedEvaluation(CorDebugManagedCallbackEventArgs callbackEvent)
    {
        ICorDebugThread thread = EvaluationThread(callbackEvent)!;
        EvalStatus.DueAt.Remove(thread.Id);
        if (EvalStatus.Abandoned.Remove(thread.Id, out ICorDebugEval? eval) && eval.TryGetResult(out ICorDebugValue? value) is Cor.S_OK && value is ICorDebugHandleValue handle)
        {
            handle.TryDispose();
        }
        _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The evaluation given up on thread {thread.Id} has returned; its end is let go"));
        return thread;
    }

    /// <summary>An event put off while the symbols of the code its thread stopped in were decompiled off the engine's lock,
    /// handed back to the event loop once they were, the program held where the event found it meanwhile; dropped if the
    /// program was let go since, as nothing it said holds then.</summary>
    private sealed class AfterDecompiling(CorDebugManagedCallbackEventArgs held, int continued) : CorDebugManagedCallbackEventArgs
    {
        public CorDebugManagedCallbackEventArgs Held { get; } = held;
        public int Continued { get; } = continued;
    }

    /// <summary>Without Just My Code every stop shows its code, decompiled where the assembly has no symbols: an event that
    /// may stop in such code (a breakpoint, a step's end, a data breakpoint) first waits for that decompile, which runs off
    /// the engine's lock so a request meanwhile (a disconnect) is answered. True when the event was put off.</summary>
    private bool DecompileFirst(CorDebugManagedCallbackEventArgs e)
    {
        // During an evaluation an event is put off as it is (PutOffDuringEvaluation), and decompiled for once handed back.
        if (_justMyCode || _symbols is null || EvalStatus.IsRunning)
        {
            return false;
        }
        ICorDebugThread? thread = e switch
        {
            BreakpointCorDebugManagedCallbackEventArgs breakpoint => breakpoint.Thread,
            StepCompleteCorDebugManagedCallbackEventArgs step => step.Thread,
            DataBreakpointCorDebugManagedCallbackEventArgs data => data.Thread,
            _ => null,
        };
        SymbolsWanted? wanted;
        try
        {
            // A step stops where it lands, hidden code too, where a data breakpoint shows the frame that wrote.
            ICorDebugFrame? stopsIn = thread is null ? null : e is StepCompleteCorDebugManagedCallbackEventArgs ? StoppedFrame(thread) : TopFrame(thread);
            wanted = stopsIn is ICorDebugILFrame frame && FindModule(frame.Function.Module) is { } module ? WantedFor(module) : null;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return false;
        }
        if (wanted is null)
        {
            return false;
        }
        int continued = _continued;
        _logger?.Invoke($"{e.GetType().Name} waits for {wanted.Name}'s symbols to be decompiled");
        Core.UnawaitedWork.Observe(MakeSymbolsAsync(wanted).ContinueWith(_ => _runtimeEventChannel.Writer.TryWrite(new AfterDecompiling(e, continued)),
            CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default));
        return true;
    }

    private async Task OnAnyEvent(object? sender, CorDebugManagedCallbackEventArgs e)
    {
        int? stepping = null;
        bool shown = _stopShown;
        try
        {
            if (e is AfterDecompiling after)
            {
                if (after.Continued != _continued)
                {
                    _logger?.Invoke($"{after.Held.GetType().Name}, put off for a decompile, is dropped: the program was let go meanwhile");
                    return;
                }
                e = after.Held;
            }
            else if (DecompileFirst(e))
            {
                return;
            }
            if (FailAtModule is { } failing && e is LoadModuleCorDebugManagedCallbackEventArgs load && _process is { } held
                && string.Equals(Path.GetFileName(load.Module.Name), failing, StringComparison.OrdinalIgnoreCase))
            {
                _logger?.Invoke($"Held: the load of {failing} taken as the runtime's failure");
                e = new DebuggerErrorCorDebugManagedCallbackEventArgs(held, HeldFailure, 0);
            }
            stepping = StepsOn(e);
            EndSteppingAlone(e);
            _logger?.Invoke($"Event: {e.GetType().Name}{(DispatchThread(e) is int thread ? string.Create(CultureInfo.InvariantCulture, $" on thread {thread}") : "")}"
                + (e is DebuggerErrorCorDebugManagedCallbackEventArgs error ? $": 0x{error.ErrorHR:X8}, code {error.ErrorCode}" : ""));
            if (Failure is not null && e is not (ExitProcessCorDebugManagedCallbackEventArgs or DebuggerErrorCorDebugManagedCallbackEventArgs))
            {
                // Its process answers nothing since its debugging failed: no continue, which would throw, is asked of it.
                return;
            }
            if (_runsToItsEnd && MayStop(e))
            {
                Continue(clearVariables: false);
                return;
            }
            if (FailsHandling is { } failed && e.GetType().Name == failed + EventSuffix)
            {
                throw new DebuggerException(DebuggerWords.HandlingHeld(failed));
            }
            switch (e)
            {
                case LogMessageCorDebugManagedCallbackEventArgs a: HandleLogMessage(sender, a); break;
                case NameChangeCorDebugManagedCallbackEventArgs a: HandleNameChange(a); break;
                case CreateProcessCorDebugManagedCallbackEventArgs a: HandleProcessCreated(sender, a); break;
                case ExitProcessCorDebugManagedCallbackEventArgs a: await HandleProcessExited(a).ConfigureAwait(false); break;
                case CreateThreadCorDebugManagedCallbackEventArgs a: await HandleThreadCreated(a).ConfigureAwait(false); break;
                case ExitThreadCorDebugManagedCallbackEventArgs a: HandleThreadExited(sender, a); break;
                case LoadModuleCorDebugManagedCallbackEventArgs a: HandleModuleLoaded(sender, a); break;
                case LoadClassCorDebugManagedCallbackEventArgs a: HandleClassLoaded(a); break;
                case UnloadModuleCorDebugManagedCallbackEventArgs a: HandleModuleUnloaded(sender, a); break;
                case BreakpointCorDebugManagedCallbackEventArgs a: await HandleBreakpoint(sender, a).ConfigureAwait(false); break;
                case StepCompleteCorDebugManagedCallbackEventArgs a: await HandleStepComplete(sender, a).ConfigureAwait(false); break;
                case BreakCorDebugManagedCallbackEventArgs a: HandleBreak(sender, a); break;
                case ExceptionCorDebugManagedCallbackEventArgs a: HandleException(sender, a); break;
                case Exception2CorDebugManagedCallbackEventArgs a: await HandleException2(sender, a).ConfigureAwait(false); break;
                case DeferredExceptionStop a: await StopAtExceptionIfHit(a).ConfigureAwait(false); break;
                case HandlingFailed a: StopForFailure(a); break;
                case DataBreakpointCorDebugManagedCallbackEventArgs a: await HandleDataBreakpoint(a).ConfigureAwait(false); break;
                case FunctionRemapOpportunityCorDebugManagedCallbackEventArgs a when TookChosenPlace(a): break;
                case FunctionRemapOpportunityCorDebugManagedCallbackEventArgs a: HandleFunctionRemapOpportunity(a); break;
                case FunctionRemapCompleteCorDebugManagedCallbackEventArgs a when StoodInNewCode(a): break;
                case FunctionRemapCompleteCorDebugManagedCallbackEventArgs a: HandleFunctionRemapComplete(a); break;
                case DebuggerErrorCorDebugManagedCallbackEventArgs a: await HandleDebuggerError(a).ConfigureAwait(false); break;
                case EvalCompleteCorDebugManagedCallbackEventArgs or EvalExceptionCorDebugManagedCallbackEventArgs when IsAbandonedEvaluationsEnd(e): LetGoAbandonedEvaluation(e); break;
                case EvalCompleteCorDebugManagedCallbackEventArgs or EvalExceptionCorDebugManagedCallbackEventArgs: break; // don't continue on these, as they are being used for expression evaluation
                default:
                    if (_process is not null)
                    {
                        Continue(clearVariables: false);
                    }
                    break;
            }
        }
        catch (Exception ex)
        {
            _logger?.Invoke($"Error handling event {e.GetType().Name}: {ex}");
            // Not where the handler let the program go, or stopped it and showed that stop, before it failed.
            if (_process is not null && _process.TryIsRunning(out bool isRunning) is Cor.S_OK && isRunning is false && (shown || !_stopShown))
            {
                TakeFailure(e, stepping, ex);
            }
        }
    }

    /// <summary>Lets the threads <see cref="StepsAlone"/> held go on with the program as the step lands, a breakpoint is met
    /// or a pause comes, the program held for that event.</summary>
    private void EndSteppingAlone(CorDebugManagedCallbackEventArgs e)
    {
        if (_steppingAlone is not int alone || WaitingThread(e) is not { } thread)
        {
            return;
        }
        _steppingAlone = null;
        int let = thread.Process.TrySetAllThreadsDebugState(CorDebugThreadState.THREAD_RUN, thread);
        _logger?.Invoke(let is Cor.S_OK
            ? string.Create(CultureInfo.InvariantCulture, $"Let go: the threads held while thread {alone} stepped")
            : string.Create(CultureInfo.InvariantCulture, $"The threads held while thread {alone} stepped could not all be let go: 0x{let:X8}"));
    }

    /// <summary>The thread of a step under way that an event belongs to: the step's end, a breakpoint its thread met as the
    /// step ran (one after a call it watches), one an async step waits at, on whichever thread, a remap of the step's frame
    /// into new code, or the return of an evaluation it waits for, either of which makes its stepper; null for any other.</summary>
    private int? StepsOn(CorDebugManagedCallbackEventArgs e) => (e, Stepping) switch
    {
        (StepCompleteCorDebugManagedCallbackEventArgs ended, (int thread, _)) when ended.Thread.Id == thread => thread,
        (BreakpointCorDebugManagedCallbackEventArgs met, (int thread, _)) when met.Thread.Id == thread => thread,
        (BreakpointCorDebugManagedCallbackEventArgs met, _) when _asyncStepper?.Steps is true || _stepFromPlace?.Thread == met.Thread.Id => met.Thread.Id,
        (FunctionRemapOpportunityCorDebugManagedCallbackEventArgs offered, (int thread, _)) when offered.Thread.Id == thread => thread,
        (FunctionRemapCompleteCorDebugManagedCallbackEventArgs remapped, _) when _restepAfterRemap == remapped.Thread.Id => remapped.Thread.Id,
        (EvalCompleteCorDebugManagedCallbackEventArgs or EvalExceptionCorDebugManagedCallbackEventArgs, _)
            when _stepAfterEvaluation is (int waiting, _) && EvaluationThread(e)?.Id == waiting && IsAbandonedEvaluationsEnd(e) => waiting,
        _ => null,
    };

    /// <summary>An event whose handling failed, the program still held for it, as a stop of its own: the step's it belongs
    /// to, or one an event of its kind may make, put off while an evaluation runs or a stop is shown.</summary>
    private sealed class HandlingFailed(CorDebugManagedCallbackEventArgs failed, ICorDebugThread thread, string reason, Core.Words why) : CorDebugManagedCallbackEventArgs
    {
        public CorDebugManagedCallbackEventArgs Failed { get; } = failed;
        public ICorDebugThread Thread { get; } = thread;
        public string Reason { get; } = reason;
        public Core.Words Why { get; } = why;
    }

    /// <summary>An event whose handling failed with the program still held for it. One that stops the program, or may (a
    /// step's own, a breakpoint, a data breakpoint, a Debugger.Break(), an exception the person may stop at), stops it where
    /// its thread stands, saying why, once any evaluation under way or stop shown is over; any other lets the program go
    /// on, saying why, once for each kind of event.</summary>
    private void TakeFailure(CorDebugManagedCallbackEventArgs e, int? stepping, Exception error)
    {
        string kind = e.GetType().Name.Replace(EventSuffix, "", StringComparison.Ordinal);
        Core.Words why = stepping is null ? DebuggerWords.EventNotHandled(kind, DebuggerException.Of(error)) : DebuggerWords.StepEventNotHandled(kind, DebuggerException.Of(error));
        if (StoppingThread(e) is { } thread && (stepping is not null || StopReasonOf(e) is not null))
        {
            HandlingFailed failed = new(e, thread, stepping is null ? StopReasonOf(e)! : StopReasons.Step, why);
            if (!PutOffDuringEvaluation(failed, thread))
            {
                StopForFailure(failed);
            }
            return;
        }
        Continue(clearVariables: false);
        if (_failedKinds.Add(kind))
        {
            Say($"The program went on, as {why.English}");
        }
    }

    /// <summary>The kinds of event whose failed handling the Debug Console has said, each once.</summary>
    private readonly HashSet<string> _failedKinds = [];

    /// <summary>The thread an event that may stop the program stopped, as its handler would have read it.</summary>
    private static ICorDebugThread? StoppingThread(CorDebugManagedCallbackEventArgs e) => e switch
    {
        BreakpointCorDebugManagedCallbackEventArgs met => met.Thread,
        StepCompleteCorDebugManagedCallbackEventArgs ended => ended.Thread,
        DataBreakpointCorDebugManagedCallbackEventArgs written => written.Thread,
        BreakCorDebugManagedCallbackEventArgs broke => broke.Thread,
        Exception2CorDebugManagedCallbackEventArgs thrown => thrown.Thread,
        DeferredExceptionStop thrown => thrown.Thread,
        FunctionRemapOpportunityCorDebugManagedCallbackEventArgs offered => offered.Thread,
        FunctionRemapCompleteCorDebugManagedCallbackEventArgs remapped => remapped.Thread,
        EvalCompleteCorDebugManagedCallbackEventArgs returned => returned.Thread,
        EvalExceptionCorDebugManagedCallbackEventArgs returned => returned.Thread,
        _ => null,
    };

    /// <summary>How an event that may stop the program would have stopped it: a breakpoint, a data breakpoint, a
    /// Debugger.Break() as a pause, an exception the person may stop at (one already found to stop, one left unhandled, or
    /// any while exception breakpoints are set); null for an event that stops nothing of itself.</summary>
    private string? StopReasonOf(CorDebugManagedCallbackEventArgs e) => e switch
    {
        BreakpointCorDebugManagedCallbackEventArgs => StopReasons.Breakpoint,
        DataBreakpointCorDebugManagedCallbackEventArgs => StopReasons.DataBreakpoint,
        BreakCorDebugManagedCallbackEventArgs => StopReasons.Pause,
        DeferredExceptionStop or Exception2CorDebugManagedCallbackEventArgs { DwEventType: CorDebugExceptionCallbackType.DEBUG_EXCEPTION_UNHANDLED } => StopReasons.Exception,
        Exception2CorDebugManagedCallbackEventArgs when _exceptionBreakpoints.Count > 0 || _exceptionRules is { Count: > 0 } => StopReasons.Exception,
        _ => null,
    };

    /// <summary>Stops the program where an event whose handling failed left its thread, the step under way ended, saying
    /// why in the Debug Console and the stop's own words.</summary>
    private void StopForFailure(HandlingFailed failed)
    {
        ICorDebugThread thread = failed.Thread;
        _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Thread {thread.Id} stops where it stands for {failed.Reason}: {failed.Why.English}"));
        EndStepForStop();
        SourceInfo? source = null;
        try
        {
            source = GetSourceInfoAtFrame(StoppedFrame(thread), JustMyCodeNow is false);
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Where thread {thread.Id} stands could not be read: {error.Message}"));
        }
        Say($"{(failed.Reason == StopReasons.Step ? "The step" : "The program")} stopped where its thread stands, as {failed.Why.English}");
        ReportStop(thread.Id, failed.Reason, source?.FilePath, source?.StartLine ?? 0, source?.StartColumn ?? 0, null, failed.Why);
    }

    private void HandleLogMessage(object? sender, LogMessageCorDebugManagedCallbackEventArgs logMessageEvent)
    {
        _logger?.Invoke($"Log: {logMessageEvent.Message}");
        OnProgramLogged?.Invoke(LoggedLine(logMessageEvent.LogSwitchName, logMessageEvent.Message));
        Continue(clearVariables: false);
    }

    /// <summary>A message the program logged, as <see cref="OnProgramLogged"/> tells it: its category before it where it
    /// names one, as Debug's own category is written, its line breaks '\n' and its last one the line's end.</summary>
    private static string LoggedLine(string? category, string? message)
    {
        string text = (message ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal);
        text = text.EndsWith('\n') ? text[..^1] : text;
        return string.IsNullOrEmpty(category) ? $"{text}\n" : $"{category}: {text}\n";
    }

    /// <summary>Takes hold of a process before configurationDone answers, under the engine's lock: a running one where it is,
    /// one held at its start once the debugger is registered for its runtime and has let it go (<paramref name="resume"/>),
    /// so a client that lets it go itself once answered finds the debugger there, and none of its events is handled before
    /// the process is the engine's. A failure answers the request with its reason.</summary>
    private async Task PerformAttach(int processId, Func<Process, Task, CancellationToken, Task> resume)
    {
        _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Attaching to process: {processId}"));
        Process process;
        try
        {
            process = Process.GetProcessById(processId);
        }
        catch (ArgumentException)
        {
            throw new DebuggerException(DebuggerWords.NoProcessToAttach(processId.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        }
        bool found = true;
        try
        {
            _exited.Reset();
            RefuseOtherProcessor(OperatingSystem.IsWindows() ? DotnetProcesses.ProcessorOf(processId) : null);
            found = ProgramTemporary.TakeOf(processId, _logger);
            if (DotnetProcesses.IsDebugged(processId))
            {
                throw new DebuggerException(DebuggerWords.DebuggedAlready);
            }
            WatchAttachedEnd(processId);
            if (OperatingSystem.IsWindows() && await FrameworkDebugging.AttachableAsync(process, _ending.Token) is { } framework)
            {
                Runtime = framework;
                _unrecorded = framework.RecordsNoCalls;
                ICorDebug corDebug = FrameworkDebugging.Debugging(framework, _callbacks);
                (_corDebug, _process) = (corDebug, TakeProcess(corDebug));
                Interlocked.CompareExchange(ref _heldTarget, 0, processId);
            }
            else
            {
                (_corDebug, _process) = await ClrDebugExtensions.Automatic(processId, LetGoAsync, TakeHold, () => !DotnetProcesses.Runs(process), _ending.Token, _logger);
            }
        }
        catch (Exception error)
        {
            process.Dispose();
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Attaching to process {processId} failed: {error}"));
            // A program held at its start, which the attach never let go, runs on undebugged rather than wait there for good.
            await ReleaseHeldTargetAsync().ConfigureAwait(false);
            Words why = found || error is DebuggerException { InnerException: null } ? DebuggerException.Of(error) : DebuggerWords.TemporaryUnread(Path.GetTempPath());
            throw new DebuggerException(DebuggerWords.CouldNotAttach(processId.ToString(System.Globalization.CultureInfo.InvariantCulture), why), error);
        }
        if (OperatingSystem.IsWindows() && TryHold(process))
        {
            _attached = process;
        }
        else
        {
            process.Dispose();
        }
        _isAttached = true;
        _attachedId = processId;
        ConfigureExceptionCallbacks();

        _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Attached to process: {processId}"));
        SetGoing();
        OnAttached?.Invoke(processId);
        SendAllBreakpointEvents();

        // Its runtime let go, or running already: nothing of the session's end need let it go again.
        async Task LetGoAsync(Task answered)
        {
            await resume(process, answered, _ending.Token).ConfigureAwait(false);
            Interlocked.CompareExchange(ref _heldTarget, 0, processId);
        }

        ICorDebugProcess TakeHold(ICorDebug corDebug)
        {
            corDebug.Initialize();
            corDebug.SetManagedHandler(_callbacks);
            return TakeProcess(corDebug);
        }

        ICorDebugProcess TakeProcess(ICorDebug corDebug)
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Taking hold of process {processId}"));
            try
            {
                return corDebug.DebugActiveProcess(processId, false);
            }
            catch
            {
                corDebug.TryTerminate();
                throw;
            }
        }
    }

    /// <summary>Takes hold of an app through Passenger's relay in it: the relay's ICorDebug, the app's own runtime's, is
    /// driven as a local one is, and the app's start goes on once the attach is made.</summary>
    private void PerformRelayAttach(string relay, string? modules, string? token)
    {
        _logger?.Invoke($"Attaching through the relay at {relay}");
        Relay.RelayConnection connection = Relay.RelayConnection.Connect(relay, token, TimeSpan.FromSeconds(60), _logger);
        _exited.Reset();
        ICorDebug corDebug = Relay.RemoteObjects.Start(connection, new Relay.DeviceModules(modules), _logger);
        corDebug.Initialize();
        corDebug.SetManagedHandler(_callbacks);
        int processId = (int)connection.ProcessId;
        ICorDebugProcess process = corDebug.DebugActiveProcess(processId, false);
        _process = process;
        _corDebug = corDebug;
        // The app's process is on its device: its end is its runtime's word, else its relay's stream ending with it.
        connection.WhenGone(() =>
        {
            if (!_exited.IsSet)
            {
                _logger?.Invoke("The relay's stream ended before the runtime said the process exited: its end is the process's");
                QueueEvent(this, new ExitProcessCorDebugManagedCallbackEventArgs(process));
            }
        });
        connection.Go();
        _isAttached = true;
        _throughRelay = true;
        _attachedId = processId;
        ConfigureExceptionCallbacks();
        _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Attached through the relay to process {processId}"));
        OnAttached?.Invoke(processId);
        SendAllBreakpointEvents();
    }

    /// <summary>Refuses a program of another processor than the debugger's, whose runtime's debugging library it cannot
    /// load, at once; one whose processor is not known is tried.</summary>
    private static void RefuseOtherProcessor(Architecture? runsAs)
    {
        if (runsAs is { } program && program != RuntimeInformation.ProcessArchitecture)
        {
            throw new DebuggerException(DebuggerWords.OtherProcessor(Words.Named(program), Words.Named(RuntimeInformation.ProcessArchitecture)));
        }
    }

    private void SendAllBreakpointEvents()
    {
        // Every breakpoint is unverified until it binds again.
        foreach (BreakpointManager.BreakpointInfo bp in _breakpointManager.GetAllBreakpoints())
        {
            OnBreakpointChanged?.Invoke(bp);
        }
    }

    /// <summary>Lets the program go on, unless another thread's event put off during an evaluation is handled first, or a
    /// pause waits to be taken there; during an evaluation it only lets that go on. <paramref name="clearVariables"/> when
    /// the program runs on from a stop or from an event that does not stop it: the stop's values and frames go with it,
    /// and a pause asked for meanwhile. <paramref name="allowSuperfluous"/> for the client's continue of a program running.</summary>
    private void Continue(bool clearVariables, bool allowSuperfluous = false)
    {
        ArgumentNullException.ThrowIfNull(_process);
        ForgetLines();
        if (clearVariables)
        {
            if (_stopShown)
            {
                SetGoing();
            }
            _stopShown = false;
            _pauseRequested = false;
            EvalStatus.ImplicitOff = null;
            _unhandledByUser = null;
            _variableManager.ClearAndDisposeHandleValues();
            _frameReferenceManager.Clear();
            _stepInTargets.Clear();
            _recordedNumbers.Clear();
            _writtenAt = null;
            _stoppedShort = null;
            _steppedIntoHidden = null;
        }
        if (!EvalStatus.IsRunning && (TakeDeferredEvent() || TakePendingPause()))
        {
            return;
        }
        int result = TryContinueProgram(_process);
        if (result is Cor.CORDBG_E_SUPERFLOUS_CONTINUE && allowSuperfluous)
        {
            return;
        }
        if (_runsToItsEnd && result is Cor.E_ACCESSDENIED)
        {
            // Windows refuses it of a program already ending, which goes on ending held or not.
            _logger?.Invoke("Not let go: the program is ending");
            return;
        }
        Marshal.ThrowExceptionForHR(result);
        _continued++;
    }

    /// <summary>Set once the client is told the program has stopped, until it lets the program go on (a continue, a step):
    /// an event that comes meanwhile, which the runtime had on its way as a pause stopped the program, waits until then.</summary>
    private bool _stopShown;

    /// <summary>The thread whose own event (a breakpoint, a step's end, an exception) the stop shown is, which stands in the
    /// managed code its top frame shows; none at a pause, which holds every thread wherever it stood. A thread moved there
    /// (Set Next Statement) has had no event by that.</summary>
    private int? _stoppedByEvent;

    private void ReportStop(int threadId, string reason, string? filePath = null, int line = 0, int column = 0, IReadOnlyList<int>? hitBreakpointIds = null, Core.Words? text = null)
    {
        // A step's calls' values are shown at its own stop; one that stops anywhere else stops showing them.
        EndReturnWatch();
        EndSmartStep();
        _asyncStepper?.EndConsumerWait();
        LetGoOfPlace();
        _goesOnInNew = null;
        if (reason != StopReasons.Goto)
        {
            _movedCaught.Clear();
            _stoppedByEvent = reason is StopReasons.Pause ? null : threadId;
        }
        _heldYield = null;
        _linelessFrom = null;
        _endTakenIn = null;
        _steppedInFrom = reason == StopReasons.Step ? SteppedInFrom(threadId) : null;
        _stepFrom = null;
        _readWatch = null;
        if (reason != StopReasons.Step)
        {
            ForgetReturnedValues();
        }
        _stopShown = true;
        // A pause holds threads where they stand, and an exception inside its managed dispatch, neither at a patch.
        _stoppedInDispatch = reason is StopReasons.Pause or StopReasons.Exception ? null : threadId;
        _stoppedAt = _stoppedInDispatch is int stopped && _process is { } held ? PlaceOf(held, stopped) : null;
        (TimeSpan Ran, TimeSpan Held)? ran = RanToStop();
        _setGoing = null;
        OnStopped?.Invoke(new StopInfo(threadId, reason, filePath, line, column, hitBreakpointIds, text) { Ran = ran?.Ran, Held = ran?.Held });
    }

    /// <summary>Hands the first event put off during an evaluation to the event loop in place of a continue, the process
    /// still stopped and its thread still where the event found it; true when there was one. None is handed over while a
    /// stop is shown.</summary>
    private bool TakeDeferredEvent()
    {
        if (EvalStatus.IsRunning || _stopShown || !_deferredEvents.TryDequeue(out CorDebugManagedCallbackEventArgs? later))
        {
            return false;
        }
        _runtimeEventChannel.Writer.TryWrite(later);
        return true;
    }

    /// <summary>Other threads' events put off during an evaluation, queued with the one it began from or sent by a thread its
    /// hold missed: their threads are held where they were until each is handled, in order (<see cref="HoldWaiting"/>).</summary>
    private readonly Queue<CorDebugManagedCallbackEventArgs> _deferredEvents = new();

    /// <summary>Other threads' breakpoints handed over just as a step completed, which wait for the step's end to come before
    /// they join <see cref="_deferredEvents"/>: their threads stay where they stopped meanwhile.</summary>
    private readonly Queue<CorDebugManagedCallbackEventArgs> _behindStep = new();

    /// <summary>An exception that may stop the program: a filter's stop (<see cref="Stops"/>), or its exception breakpoints'
    /// once their hit counts and conditions are tried. Put off as one on another thread when found while an evaluation ran.</summary>
    private sealed class DeferredExceptionStop(ICorDebugThread thread, ExceptionBreakMode breakMode, StackRange? handler, string exceptionType, bool stops,
        IReadOnlyList<ExceptionRule> rules, ICorDebugFrame? stepPast, ExceptionCatch? caught) : CorDebugManagedCallbackEventArgs
    {
        public ICorDebugThread Thread { get; } = thread;
        public ExceptionBreakMode BreakMode { get; } = breakMode;
        public StackRange? Handler { get; } = handler;

        /// <summary>Where the exception is caught, read while the handler's frame was good; null where nothing catches it.</summary>
        public ExceptionCatch? Caught { get; } = caught;
        public string ExceptionType { get; } = exceptionType;
        public bool Stops { get; } = stops;
        public IReadOnlyList<ExceptionRule> Rules { get; } = rules;

        /// <summary>A handler outside the user's code that a step under way steps past if the exception does not stop.</summary>
        public ICorDebugFrame? StepPast { get; } = stepPast;
    }

    private void ConfigureExceptionCallbacks()
    {
        if (_process is not ICorDebugProcess8 process8)
        {
            return;
        }

        int result = process8.TryEnableExceptionCallbacksOutsideOfMyCode(!_justMyCode);
        if (result is not Cor.S_OK)
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Unable to configure exception callbacks outside user code: {result}"));
        }
    }

    private ICorDebugStepper? _stepper;

    /// <summary>A test's hold: the stepping thread's breakpoint where it leaves an async method at an await is let go
    /// unhandled, the thread running on, and handed over only as its step's end comes, as the runtime once handed both under
    /// load.</summary>
    public static bool LateYield { get; set; }

    /// <summary>A test's hold: every thread but a step's own is held from the step's start until it lands, meets a
    /// breakpoint or is paused, a thread made meanwhile too, so the stepping thread goes on ahead of every other, as on a
    /// machine where it always ran ahead.</summary>
    public static bool StepsAlone { get; set; }

    /// <summary>The thread <see cref="StepsAlone"/> lets step alone now, every other held.</summary>
    private int? _steppingAlone;

    /// <summary>A test's hold: the load of the module of this file name is taken as the runtime's word that its debugging
    /// of the program failed for good (<see cref="HandleDebuggerError"/>), as it once said under load.</summary>
    public static string? FailAtModule { get; set; }

    /// <summary>A test's hold: an evaluation holds no other thread, nor one made while it runs, as the runtime's hold once
    /// missed a thread that went on to meet breakpoints while the evaluation ran.</summary>
    public static bool HoldsNoneAtEvaluations { get; set; }

    /// <summary>A test's hold: the thread of this name is held where the runtime announces it, at its first instruction, as
    /// a stop once caught a thread on its way out of its announcement, until an evaluation lets it past.</summary>
    public static string? HoldsStartOf { get; set; }

    /// <summary>A test's hold: each box of a value a call returned first waits in the program for its input, so the
    /// evaluation making it is held unfinished, as one that never ends is, until the program is given some.</summary>
    public static bool HoldsBoxes { get; set; }

    /// <summary>A test's hold: before the async stepper asks the program where a step goes (a step out's builder, to tell
    /// of its end; which run goes on after an await), the thread waits in the program for its input, so an evaluation is
    /// held unfinished there, as one that never ends is, until the program is given some.</summary>
    public static bool HoldsAsyncSteps { get; set; }

    /// <summary>A test's hold: a let-go waits, the program running, until each evaluation given up still to end has ended,
    /// before it holds the program, so that end lies queued unread as the let-go begins, as one once came.</summary>
    public static bool HoldsLetGo { get; set; }

    /// <summary>A test's hold: a program just asked to end (<see cref="AskToEnd"/>) is let run on only once the runtime's next
    /// event of it has come and holds it, or it has ended, as either came at times.</summary>
    public static bool HoldsAsked { get; set; }

    /// <summary>A test's hold: each catch the runtime finds of an exception comes as it gives some under load, in no frame
    /// and the thread's exception held by no object, as is a stop's at such a catch.</summary>
    public static bool UnplacesCatches { get; set; }

    /// <summary>How many methods a recording of the engine's own launch follows: the default, or fewer as a test's hold, so a
    /// program compiles more than it follows.</summary>
    public static int RecordedMethods { get; set; } = RecorderLayout.DefaultFunctions;

    /// <summary>A test's hold: the handling of each event of this kind (its callback's name, as Breakpoint) fails as it
    /// begins, as an error inside its handler would. A name that is no kind of event is refused.</summary>
    public static string? FailsHandling
    {
        get;
        set => field = value is null || typeof(CorDebugManagedCallbackEventArgs).Assembly.GetType($"{typeof(CorDebugManagedCallbackEventArgs).Namespace}.{value}{EventSuffix}") is not null
            ? value
            : throw new ArgumentException($"\"{value}\" names no kind of the runtime's events to fail the handling of", nameof(value));
    }

    /// <summary>What each of the runtime's events' types is named with, after its kind.</summary>
    private const string EventSuffix = "CorDebugManagedCallbackEventArgs";

    /// <summary>The failure <see cref="FailAtModule"/> stands in for the runtime's with: E_FAIL.</summary>
    private const int HeldFailure = unchecked((int)0x80004005);

    /// <summary>The breakpoint <see cref="LateYield"/> holds back, and the one it is handing over, which is not held again.</summary>
    private BreakpointCorDebugManagedCallbackEventArgs? _heldYield;
    private BreakpointCorDebugManagedCallbackEventArgs? _handedYield;

    internal void Log(string message) => _logger?.Invoke(message);

    /// <summary>The step goes on from where an async iterator hands its consumer what it gave, on this thread: through the
    /// rest of the method handing it over to the next of the user's code the thread runs, the consumer going on, with no
    /// guard over that method's return, as the consumer may go on only after it returns. The iterator's end stops the step
    /// as it comes back to the consumer awaiting it, at that await (<see cref="_endTakenIn"/>).</summary>
    internal void StepOnToConsumer(ICorDebugThread thread, bool ended)
    {
        EndStepper();
        if (thread.ActiveFrame is not ICorDebugILFrame handing)
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The hand-over on thread {thread.Id} is in no frame of IL: the step ends there, the program running on"));
            return;
        }
        _endTakenIn = ended && EnumerateFramesForThread(thread).Skip(1).FirstOrDefault(IsAsyncFrame) is ICorDebugILFrame consumer && RangeOf(consumer) is { } awaiting
            ? (thread.Id, awaiting, consumer.Function.Token)
            : null;
        uint end = checked((uint)handing.Function.ILCode.Size);
        _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Stepper set on thread {thread.Id}: StepIn through {FrameTold(handing)} to the user's next code"));
        BeginStep(Intercepting(handing.CreateStepper()), thread, from: null, JustMyCodeNow, stepper => stepper.StepRange(true, [new COR_DEBUG_STEP_RANGE { startOffset = 0, endOffset = end }], 1));
    }

    /// <summary>Ends the step's stepper as its thread leaves an async method at an await, the async stepper's step going on
    /// from where the method's run resumes. A stepper left set, though inactive, would take the next breakpoint for its own.</summary>
    internal void EndStepper()
    {
        _stepper?.TryDeactivate();
        _stepper = null;
        EndReturnGuard();
    }

    /// <summary>A step out standing guard over the return of a step's frame, with the step it guards. Just My Code off, over a
    /// frame whose caller is native code, which the runtime's stepper loses: the guard's end is the step's
    /// (<see cref="AboveShownCaller"/>). Just My Code on, over a frame with none of the user's code below it to go back to
    /// (<see cref="GoesBackToUsersCode"/>): the guard's end ends the step with no stop, the program running on.</summary>
    private (ICorDebugStepper Guard, ICorDebugStepper Step, bool RunsOn)? _returnGuard;

    /// <summary>A step out of a frame, unmapped code stepped through, standing guard over its return.</summary>
    private ICorDebugStepper GuardOver(ICorDebugFrame frame)
    {
        ICorDebugStepper guard = Intercepting(frame.CreateStepper());
        guard.SetUnmappedStopMask(CorDebugUnmappedStop.STOP_NONE);
        guard.StepOut();
        return guard;
    }

    /// <summary>Ends a step's guard, with the step it guards or when another step begins.</summary>
    private void EndReturnGuard()
    {
        _returnGuard?.Guard.TryDeactivate();
        _returnGuard = null;
        EndUnwinding();
    }

    /// <summary>The step over an await goes on from where its run resumed, on this thread, which need not be the one that
    /// stepped: the statement's return-value watch follows it there.</summary>
    internal void StepOnFromResume(ICorDebugThread thread, StepType type)
    {
        EndStepper();
        FollowReturnWatch(thread);
        if (!StepsAfterEvaluation(thread.Id, type))
        {
            SetupStepper(thread, type);
        }
    }

    /// <summary>Where an evaluation left running holds a thread a step goes on from (the async stepper's, a box's), a
    /// stepper made now would be the evaluation's, ended with it: the step is made once that evaluation returns. True
    /// when it waits for it.</summary>
    private bool StepsAfterEvaluation(int thread, StepType type)
    {
        if (!EvalStatus.Abandoned.ContainsKey(thread))
        {
            return false;
        }
        _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The evaluation on thread {thread} is left running: the step goes on once it returns"));
        _stepAfterEvaluation = (thread, type);
        return true;
    }

    /// <summary>The step through an await ends where its run goes on, on this thread, already on a line after the await's
    /// statement. False, stopping nothing, where that shows no line: none read, a hidden one, or under Just My Code
    /// not the user's code.</summary>
    internal bool StopStepAt(ICorDebugThread thread)
    {
        if (TopFrame(thread) is not ICorDebugILFrame frame || (JustMyCodeNow && !IsUserCodeFrame(frame)) || FindModule(frame.Function.Module) is not { } module
            || module.MetadataReader.IsCurrentSequencePointHidden(frame.Function.Token, frame.IP.pnOffset, module.MetadataReader.VersionOf(frame))
            || GetSourceInfoAtFrame(frame, JustMyCodeNow is false) is not { } source)
        {
            return false;
        }
        EndStepper();
        ReportStop(thread.Id, StopReasons.Step, source.FilePath, source.StartLine, source.StartColumn);
        return true;
    }

    /// <summary>A pause that came while the process was held for an event of its own, taken at the next Continue.</summary>
    private bool _pauseRequested;

    /// <summary>A step asked of a thread whose evaluation was given up and runs on, begun once that evaluation returns.</summary>
    private (int ThreadId, StepType Type)? _stepAfterEvaluation;

    /// <summary>A thread stopped at an exception its user's code left unhandled, and the stack range of the frame of the
    /// handler outside that code which caught it, until the program runs on: a step from the stop steps out of it.</summary>
    private (int ThreadId, StackRange Handler)? _unhandledByUser;

    /// <summary>The thread the stepper in <see cref="_stepper"/> steps, and the stack range of the frame it steps from (none
    /// for a thread stepped out to managed code), set with the stepper and read through <see cref="Stepping"/>.</summary>
    private (int ThreadId, StackRange? Frame)? _stepping;

    /// <summary>The thread the step in progress steps and the frame it steps from, while its stepper stands: none once the
    /// step has ended, wherever it ended.</summary>
    private (int ThreadId, StackRange? Frame)? Stepping => _stepper is null ? null : _stepping;

    /// <summary>The thread and frame a step went from into a method with no lines (an iterator's, whose body runs later),
    /// until it stops: back there from that method, the step goes on through the rest of the frame's statement.</summary>
    private (int ThreadId, StackRange Frame)? _linelessFrom;

    /// <summary>The thread, frame and method of the consumer an async iterator handed its end to, until the step stops:
    /// back in that frame, at the await that took the end, the step stops there, the loop the end leaves still to come.</summary>
    private (int ThreadId, StackRange Frame, mdMethodDef Method)? _endTakenIn;

    /// <summary>On the thread of the step's stop shown, the user's frame below the stop that a step went into it from (Main,
    /// stepped into a getter a library of Main's calls), while it stands there: a step off the stop's frame comes back to it
    /// as a step out does, never lost to the library's later calls of the user's code (<see cref="LaterTurn"/>).</summary>
    private (int ThreadId, StackRange Frame)? _steppedInFrom;

    /// <summary>The person's step under way: its thread, the frame it goes from, and the frame that one was stepped into
    /// from, if any, until the step stops.</summary>
    private (int ThreadId, StackRange? From, StackRange? Origin)? _stepFrom;

    /// <summary>Keeps where the person's step on a thread goes from, as it begins, its method's loops from then on in the copy that
    /// hands over what they read, for a step back there.</summary>
    private void BeginPersonsStep(ICorDebugThread thread)
    {
        ICorDebugFrame? top = TopFrame(thread);
        if (top is ICorDebugILFrame il && FindModule(il.Function.Module) is { } module)
        {
            Pin(module, il.Function.Token);
        }
        _stepFrom = (thread.Id, top is null ? null : RangeOf(top), _steppedInFrom is (int stopped, StackRange origin) && stopped == thread.Id ? origin : null);
    }

    /// <summary>The user's frame below a step's stop that the step went into it from: the frame the step began in, where it
    /// stands below the stop, else the one that frame was stepped into from, where that still stands below it.</summary>
    private (int ThreadId, StackRange Frame)? SteppedInFrom(int threadId)
    {
        if (_stepFrom is not (int stepping, var from, var origin) || stepping != threadId || _process is null)
        {
            return null;
        }
        try
        {
            List<StackRange?> frames = [.. EnumerateFramesForThread(_process.GetThread(threadId)).Select(RangeOf)];
            return from is { } began && frames.IndexOf(began) > 0 ? (threadId, began)
                : origin is { } below && frames.IndexOf(below) > 0 ? (threadId, below)
                : null;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return null;
        }
    }

    /// <summary>Where a frame lies on its thread's stack: its identity while it lives, as the stack's memory does not move.</summary>
    internal readonly record struct StackRange(CORDB_ADDRESS Start, CORDB_ADDRESS End);

    internal static StackRange? RangeOf(ICorDebugFrame frame) =>
        frame.TryGetStackRange(out CORDB_ADDRESS start, out CORDB_ADDRESS end) is Cor.S_OK ? new StackRange(start, end) : null;

    /// <summary>Steps out of the frame of a handler outside the user's code, Just My Code: the step ends where the
    /// user's code goes on, rather than in the handler.</summary>
    private void StepOutOfHandler(ICorDebugThread thread, ICorDebugFrame handler) =>
        BeginStep(handler.CreateStepper(), thread, handler, justMyCode: true, stepper => stepper.StepOut());

    /// <summary>Makes a stepper (a frame's, or a thread's outside managed code) the step in progress: it stops nowhere
    /// unmapped, and, Just My Code, only in the user's code, ending where its frame returns if none of that code is below
    /// it to go back to, as the runtime's would stop in whatever of it the thread runs next; <paramref name="step"/> says
    /// where it goes.</summary>
    private ICorDebugStepper BeginStep(ICorDebugStepper stepper, ICorDebugThread thread, ICorDebugFrame? from, bool justMyCode, Action<ICorDebugStepper> step)
    {
        EndReturnGuard();
        stepper.SetUnmappedStopMask(CorDebugUnmappedStop.STOP_NONE);
        if (justMyCode)
        {
            stepper.SetJMC(true);
        }
        step(stepper);
        _stepper = stepper;
        _stepping = (thread.Id, from is null ? null : RangeOf(from));
        if (StepsAlone && _steppingAlone is null)
        {
            thread.Process.SetAllThreadsDebugState(CorDebugThreadState.THREAD_SUSPEND, thread);
            _steppingAlone = thread.Id;
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Held: every thread but {thread.Id} while it steps, a test's hold"));
        }
        if (justMyCode && from is not null && !GoesBackToUsersCode(thread, from))
        {
            _returnGuard = (GuardOver(from), stepper, RunsOn: true);
            _logger?.Invoke($"  None of the user's code is below {FrameTold(from)}: a step out of it stands guard, the step ending as it returns");
        }
        else if (justMyCode && from is not null && CallerOf(thread, from) is { } caller && !IsUserCodeFrame(caller) && !IsAsyncFrame(from))
        {
            _unwinding = new Unwinding(thread.Id);
            GuardUnwinding(_unwinding, from);
            _logger?.Invoke($"  {FrameTold(from)} returns to {FrameTold(caller)}, not the user's code: a step out of each frame it returns through stands guard in turn");
        }
        return stepper;
    }

    /// <summary>A Just My Code step from a frame that returns to code not the user's, theirs further below (a library's
    /// loop calling the frame, a window's or a dispatcher's): a step out of the innermost frame the thread has not returned
    /// from since the step began stands guard, moved down as each returns, and the methods returned from are kept. The
    /// user's code the step reaches through a new call of one of them is a later turn of what called the frame, never the
    /// step's (<see cref="LaterTurn"/>), where the guard alone goes on if it was stepped into (<see cref="_steppedInFrom"/>).</summary>
    private Unwinding? _unwinding;

    private sealed class Unwinding(int thread)
    {
        public int Thread { get; } = thread;

        public ICorDebugStepper? Guard { get; set; }

        /// <summary>The frame the guard steps out of, which the thread has not returned from, and its method.</summary>
        public StackRange? Standing { get; set; }

        public (ModuleInfo Module, int Token)? StandingMethod { get; set; }

        /// <summary>The methods of the frames the thread has returned from since the step began.</summary>
        public HashSet<(ModuleInfo Module, int Token)> Left { get; } = [];

        /// <summary>Whether the guard is the step itself, its stepper let go at a later turn: it ends as the guard lands in
        /// the user's code, the frame the step's frame was stepped into from below.</summary>
        public bool CarriesStep { get; set; }
    }

    private void GuardUnwinding(Unwinding unwinding, ICorDebugFrame frame)
    {
        unwinding.Guard = GuardOver(frame);
        unwinding.Standing = RangeOf(frame);
        unwinding.StandingMethod = MethodOf(frame);
    }

    /// <summary>The guarded frame has returned: its method is kept as left, and the guard moves to the frame it returned to,
    /// unless that is the user's code, where the step stops as its stepper takes it.</summary>
    private void FollowUnwinding(ICorDebugThread thread, Unwinding unwinding)
    {
        if (unwinding.StandingMethod is { } left)
        {
            unwinding.Left.Add(left);
        }
        unwinding.Guard?.TryDeactivate();
        unwinding.Guard = null;
        unwinding.Standing = null;
        unwinding.StandingMethod = null;
        if (StoppedFrame(thread) is { } landed && !IsUserCodeFrame(landed))
        {
            GuardUnwinding(unwinding, landed);
        }
    }

    private void EndUnwinding()
    {
        _unwinding?.Guard?.TryDeactivate();
        _unwinding = null;
    }

    /// <summary>Where the step has reached the user's code through a new call of a method it had returned from, between
    /// that code and the frame it has not returned from: that method, as the call stack names it. Null where the step
    /// reached it from the frame it has not returned from, or from below it.</summary>
    private string? LaterTurn(ICorDebugThread thread, Unwinding unwinding)
    {
        if (unwinding.Standing is not { } standing || unwinding.Left.Count == 0)
        {
            return null;
        }
        try
        {
            bool reached = false;
            foreach (ICorDebugChain chain in thread.EnumerateChains())
            {
                foreach (ICorDebugFrame frame in chain.IsManaged ? chain.EnumerateFrames() : [])
                {
                    if (frame is ICorDebugInternalFrame)
                    {
                        continue;
                    }
                    if (RangeOf(frame) == standing)
                    {
                        return null;
                    }
                    if (reached && MethodOf(frame) is { } method && unwinding.Left.Contains(method))
                    {
                        return FrameTold(frame);
                    }
                    reached = true;
                }
            }
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return null;
        }
        return null;
    }

    /// <summary>Whether the person's step on a thread goes from a frame stepped into from the user's code below, which
    /// still stands: a later turn there takes the step back to that code, as a step out of the frame does.</summary>
    private bool ReturnsWhereSteppedIn(ICorDebugThread thread)
    {
        if (_stepFrom is not (int stepping, _, StackRange origin) || stepping != thread.Id)
        {
            return false;
        }
        try
        {
            return FramesOnStack(thread).Any(frame => RangeOf(frame) == origin);
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return false;
        }
    }

    /// <summary>The frame a frame returns to, in its own chain; null where it was called from native code.</summary>
    private static ICorDebugFrame? CallerOf(ICorDebugThread thread, ICorDebugFrame frame)
    {
        if (RangeOf(frame) is not { } of)
        {
            return null;
        }
        foreach (ICorDebugChain chain in thread.EnumerateChains())
        {
            bool found = false;
            foreach (ICorDebugFrame below in chain.IsManaged ? chain.EnumerateFrames() : [])
            {
                if (found && below is not ICorDebugInternalFrame)
                {
                    return below;
                }
                found = found || RangeOf(below) == of;
            }
            if (found)
            {
                return null;
            }
        }
        return null;
    }

    private (ModuleInfo Module, int Token)? MethodOf(ICorDebugFrame frame)
    {
        try
        {
            return frame.Function is { } function && FindModule(function.Module) is { } module ? (module, function.Token) : null;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return null;
        }
    }

    /// <summary>Whether a frame runs an async method's state machine, whose steps the async stepper follows.</summary>
    private bool IsAsyncFrame(ICorDebugFrame frame)
    {
        try
        {
            return frame is ICorDebugILFrame il && FindModule(il.Function.Module) is { } module
                && module.MetadataReader.GetAsyncMethodSteppingInfo(il.Function.Token, module.MetadataReader.VersionOf(il)) is not null;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return false;
        }
    }

    /// <summary>Whether a frame, once it returns, goes back to the user's code on its thread: a frame of theirs below it
    /// before native code, or past native code that called the frame itself (a static constructor's, a native library's
    /// callback's), but one past its last line (<see cref="PastItsLastLine"/>). Not where it returns to code that is not
    /// theirs with none of theirs below (a web request's, a window's event loop, a timer's): what that thread runs next
    /// comes of something else, never of the step.</summary>
    private bool GoesBackToUsersCode(ICorDebugThread thread, ICorDebugFrame frame)
    {
        if (RangeOf(frame) is not { } stepping)
        {
            return true;
        }
        bool found = false;
        List<ICorDebugChain> chains = [.. thread.EnumerateChains()];
        for (int at = chains.FindLastIndex(chain => chain.Reason is CorDebugChainReason.CHAIN_FUNC_EVAL) + 1; at < chains.Count; at++)
        {
            if (!chains[at].IsManaged)
            {
                continue;
            }
            bool returnsHere = false;
            foreach (ICorDebugFrame below in chains[at].EnumerateFrames())
            {
                if (!found)
                {
                    found = RangeOf(below) == stepping;
                    continue;
                }
                if (below is ICorDebugInternalFrame)
                {
                    continue;
                }
                if (IsUserCodeFrame(below))
                {
                    if (!PastItsLastLine(below))
                    {
                        _logger?.Invoke($"  The user's {FrameTold(below)} is below it: the step goes on to their code as its frame returns");
                        return true;
                    }
                    _logger?.Invoke($"  The user's {FrameTold(below)} below it is past its last line, completing its task: none of their code is left there");
                }
                returnsHere = true;
            }
            if (returnsHere)
            {
                return false;
            }
        }
        return !found;
    }

    /// <summary>Whether a frame of an async method's state machine stands in the compiler's code past its last line, where
    /// its builder completes the method's task: that may go on with what awaits it, on this thread above the frame, and
    /// what is left of the frame once it returns runs none of the user's code.</summary>
    private bool PastItsLastLine(ICorDebugFrame frame)
    {
        try
        {
            if (frame is not ICorDebugILFrame il || FindModule(il.Function.Module) is not { } module)
            {
                return false;
            }
            int token = il.Function.Token;
            int? version = module.MetadataReader.VersionOf(il);
            int at = il.IP.pnOffset;
            return module.MetadataReader.GetAsyncMethodSteppingInfo(token, version) is { } method && at > method.LastUserCodeIlOffset
                && module.MetadataReader.IsCurrentSequencePointHidden(token, at, version);
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return false;
        }
    }

    /// <summary>A step under way whose frame an exception will unwind, to a handler outside the user's code: the runtime's
    /// Just My Code stepper stops neither in that handler nor after it, so the step would run on to whatever stops next. It
    /// steps out of the handler instead, to where the user's code goes on. A handler in a call the step steps over, above
    /// the step's frame on the stack, leaves the step as it is.</summary>
    private void StepPastHandler(ICorDebugThread thread, ICorDebugFrame handler)
    {
        if (_stepper is null || Stepping is not (int steppingThread, StackRange stepped) || steppingThread != thread.Id || RangeOf(handler) is not { } caught)
        {
            return;
        }
        List<StackRange?> frames = [.. EnumerateFramesForThread(thread).Select(RangeOf)];
        int stepping = frames.IndexOf(stepped);
        if (stepping < 0 || frames.IndexOf(caught) <= stepping)
        {
            return;
        }
        _logger?.Invoke($"The step's frame is unwound to a handler outside the user's code: stepping out of the handler");
        _stepper.Deactivate();
        StepOutOfHandler(thread, handler);
    }

    /// <summary>A step from a frame, the thread's top one unless another is given, set up without letting the program go:
    /// through its statement, or the IL range given. Without Just My Code, a frame whose caller is native code, whose return
    /// the runtime's stepper loses, is stepped out of as the hidden frame below that code that returns to the frame shown,
    /// whose step out also stands guard over its other steps (<see cref="AboveShownCaller"/>).</summary>
    internal ICorDebugStepper SetupStepper(ICorDebugThread thread, StepType stepType, ICorDebugFrame? from = null, (int Start, int End)? through = null)
    {
        ICorDebugFrame? frame = from ?? TopFrame(thread);
        if (frame is not ICorDebugILFrame ilFrame)
        {
            throw new DebuggerException(DebuggerWords.FrameNotIl);
        }

        if (_stepper is not null)
        {
            throw new DebuggerException(DebuggerWords.StepUnderWay);
        }

        ICorDebugILFrame? below = JustMyCodeNow ? null : AboveShownCaller(thread, frame);
        if (stepType is StepType.StepOut && below is not null)
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Stepper set on thread {thread.Id}: out of {FrameTold(frame)}, whose caller is native code, as out of {FrameTold(below)}"));
            return BeginStep(Intercepting(below.CreateStepper()), thread, below, justMyCode: false, stepper => stepper.StepOut());
        }
        bool justMyCode = JustMyCodeNow && _asyncStepper?.SeesFrameLeave(thread, frame) is not true;
        ICorDebugStepper begun = BeginStep(Intercepting(frame.CreateStepper()), thread, frame, justMyCode, stepper =>
        {
            if (stepType == StepType.StepOut)
            {
                _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Stepper set on thread {thread.Id}: out of {FrameTold(frame)}"));
                stepper.StepOut();
                return;
            }
            bool stepIn = stepType is StepType.StepIn;
            // A module the debugger could not read has no lines: the step is the runtime's own, an instruction's.
            if ((through ?? StepRangeOf(ilFrame)) is not var (start, end))
            {
                _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Stepper set on thread {thread.Id}: {stepType} an instruction of {FrameTold(frame)}, which has no lines"));
                stepper.Step(stepIn);
                return;
            }
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Stepper set on thread {thread.Id}: {stepType} IL_{start:X4} to IL_{end:X4} of {FrameTold(frame)}{(justMyCode ? ", Just My Code" : "")}"));
            COR_DEBUG_STEP_RANGE range = new() { startOffset = checked((uint)start), endOffset = checked((uint)end) };
            stepper.StepRange(stepIn, [range], 1);
        });
        if (below is not null)
        {
            _returnGuard = (GuardOver(below), begun, RunsOn: false);
            _logger?.Invoke($"  Its frame's caller is native code: a step out of {FrameTold(below)} stands guard over its return");
        }
        return begun;
    }

    /// <summary>A stepper that stops in the runtime's interceptors but its class initialization and security checks.</summary>
    private static ICorDebugStepper Intercepting(ICorDebugStepper stepper)
    {
        stepper.SetInterceptMask(CorDebugIntercept.INTERCEPT_ALL & ~(CorDebugIntercept.INTERCEPT_SECURITY | CorDebugIntercept.INTERCEPT_CLASS_INIT));
        return stepper;
    }

    /// <summary>For a frame whose caller is native code, which called it from below a frame the stack shows (the runtime's
    /// class initialization, called by the code that read the class through its hidden helpers): the frame directly above
    /// that shown one, the hidden helper it called, whose step out returns there. Null where the frame's caller is managed,
    /// or the shown frame called the native code itself.</summary>
    private ICorDebugILFrame? AboveShownCaller(ICorDebugThread thread, ICorDebugFrame frame)
    {
        if (RangeOf(frame) is not { } stepping)
        {
            return null;
        }
        List<ICorDebugChain> chains = [.. thread.EnumerateChains()];
        int at = chains.FindLastIndex(chain => chain.Reason is CorDebugChainReason.CHAIN_FUNC_EVAL) + 1;
        bool? callerManaged = null;
        for (; at < chains.Count && callerManaged is null; at++)
        {
            if (chains[at].IsManaged)
            {
                callerManaged = CallerIn(chains[at], stepping);
            }
        }
        if (callerManaged is not false || at >= chains.Count || chains[at].IsManaged)
        {
            return null;
        }
        for (; at < chains.Count; at++)
        {
            if (!chains[at].IsManaged)
            {
                continue;
            }
            ICorDebugFrame? above = null;
            foreach (ICorDebugFrame below in chains[at].EnumerateFrames())
            {
                if (below is ICorDebugILFrame && !IsHiddenFrame(below))
                {
                    return above as ICorDebugILFrame;
                }
                above = below;
            }
        }
        return null;
    }

    /// <summary>Whether a frame of the chain, known by its stack range, has a managed caller in the chain after it; null
    /// where the chain does not hold the frame.</summary>
    private static bool? CallerIn(ICorDebugChain chain, StackRange stepping)
    {
        bool found = false;
        foreach (ICorDebugFrame frame in chain.EnumerateFrames())
        {
            if (found && frame is not ICorDebugInternalFrame)
            {
                return true;
            }
            found = found || RangeOf(frame) == stepping;
        }
        return found ? false : null;
    }

    /// <summary>The IL a step from a frame's statement (the one at its IP, or at the IL offset given) steps through: its
    /// sequence point to the next one that shows a line, to the method's end from one of no length. None in a module the
    /// debugger could not read.</summary>
    internal (int Start, int End)? StepRangeOf(ICorDebugILFrame frame, int? at = null)
    {
        ICorDebugFunction function = frame.Function;
        if (FindModule(function.Module)?.MetadataReader is not { } reader)
        {
            return null;
        }
        int? version = reader.VersionOf(frame);
        if (reader.GetStartAndEndSequencePointIlOffsetsForIlOffset(function.Token, at ?? frame.IP.pnOffset, version) is not var (start, end))
        {
            return null;
        }
        return (start, start != end ? end : reader.MethodIL(function.Token, version)?.Length ?? function.ILCode.Size);
    }

    /// <summary>Which loaded module has a PDB that could not be read, and why, as a breakpoint no module holds the code of may
    /// be in it; null for none.</summary>
    private Words? SymbolsUnread() => _modules.Values.Where(module => !module.MetadataReader.HasSymbols)
        .Select(module => module.MetadataReader.SymbolsUnread?.Invoke(module.ModuleName)).FirstOrDefault(said => said is not null);

    /// <summary>Why a breakpoint in a library's decompile is not bound where the program has loaded another version of that library;
    /// null where it hasn't.</summary>
    private Words? OtherVersionOf(BreakpointManager.BreakpointInfo bp) =>
        bp.Library is not null && DecompiledDocuments.Of(bp.Document) is { } of
        && _modules.Values.Where(m => string.Equals(Path.GetFileNameWithoutExtension(m.ModuleName), of.Assembly, StringComparison.OrdinalIgnoreCase)).ToList() is { Count: > 0 } loaded
        && loaded.TrueForAll(m => m.MetadataReader.Mvid != of.Mvid) ? DebuggerWords.OtherVersionLoaded(of.Assembly) : null;

    /// <summary>Binds a line breakpoint in every loaded module (or the one just <paramref name="loaded"/>) whose symbols name
    /// its file as well as the best one it can bind in does: one file compiled into two assemblies, or one assembly loaded
    /// into two load contexts, is code in each. Those it is bound in already are kept. False, with why on the breakpoint,
    /// when it is bound in none.</summary>
    private bool TryBindBreakpoint(BreakpointManager.BreakpointInfo bp, ModuleInfo? loaded = null)
    {
        if (_process is null)
        {
            return false;
        }
        if (DecompiledDocuments.Of(bp.Document) is { } decompiled)
        {
            DecompiledFor(decompiled.Assembly, decompiled.Mvid, loaded);
        }

        // Never just a file of the same name (SourcePaths), nor one named less well than a module it is bound in.
        int best = bp.Bindings.Count == 0 ? 0 : bp.Bindings.Max(binding => DocumentIn(bp, binding.Module).Match);
        Words? why = null;
        bool held = false;
        IEnumerable<ModuleInfo> candidates = loaded is null ? _modules.Values : [loaded];
        foreach ((ModuleInfo module, int score) in candidates
            .Where(m => SymbolsOf(bp, m).HasSymbols && !bp.Bindings.Any(binding => ReferenceEquals(binding.Module, m)))
            .Select(m => (Module: m, Score: DocumentIn(bp, m).Match))
            .Where(m => m.Score > 0 && m.Score >= best)
            .OrderByDescending(m => m.Score)
            .ToList())
        {
            if (score < best)
            {
                break;
            }
            held = true;
            (bool bound, Words? refused) = BindIn(bp, module);
            if (bound)
            {
                best = score;
            }
            why ??= refused;
        }

        if (bp.Bindings.Count > 0)
        {
            bp.Unbindable = false;
            return true;
        }
        bp.Verified = false;
        // A module that holds the file's code and bound nothing there will not; any other may yet load.
        bp.Unbindable = held || bp.Unbindable;
        bp.Message = why ?? (bp.Unbindable ? DebuggerWords.NoCode : OtherVersionOf(bp) ?? SymbolsUnread() ?? DebuggerWords.NoModuleYet);
        if (!held)
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Breakpoint at {bp.FilePath}:{bp.Line} - no symbols found"));
        }
        return false;
    }

    /// <summary>Binds a line breakpoint in one module, at the line and column asked for: false with no reason where the
    /// module has no code there, with one where it will not take it. The breakpoint shows the place of its first binding.</summary>
    private (bool Bound, Words? Why) BindIn(BreakpointManager.BreakpointInfo bp, ModuleInfo module)
    {
        (int line, int? column) = bp.Request is { } asked ? (asked.Line, asked.Column) : (bp.Line, bp.Column);
        try
        {
            string document = DocumentIn(bp, module).Document;
            int? decompiled = null;
            if (bp.Library is { Decompiled: not null } library && (decompiled = LineDecompiled(library, SymbolsOf(bp, module), document, line)) is null)
            {
                return (false, DebuggerWords.NotInDecompiled);
            }
            if (SymbolsOf(bp, module).ResolveBreakpoint(document, decompiled ?? line, decompiled is null ? column : null) is not { } resolved)
            {
                return (false, null);
            }

            // No stop in a method its code says is not the user's (Just My Code), nor in a [DebuggerHidden] one.
            if (module.MetadataReader.IsHidden(resolved.MethodToken)
                || (_justMyCode && module.IsUserCode && module.MetadataReader.IsNonUserCode(resolved.MethodToken)))
            {
                return (false, DebuggerWords.PassedOverByJustMyCode);
            }

            ICorDebugFunctionBreakpoint corBreakpoint = TryGetEntryBreakpoint(module, resolved.MethodToken, resolved.BindOffset)
                ?? module.Module.GetFunctionFromToken(resolved.MethodToken).ILCode.CreateBreakpoint(resolved.BindOffset);
            if (corBreakpoint != _entryBreakpoint?.CorBreakpoint)
            {
                corBreakpoint.Activate(true);
            }

            bp.Bindings.Add(new BreakpointManager.BreakpointBinding(corBreakpoint, resolved.MethodToken, resolved, module));
            bool first = bp.Bindings.Count == 1;
            FollowIntoCopies(bp, module, resolved.MethodToken, resolved.BindOffset, resolved);
            if (decompiled is not null)
            {
                // A place in the debugger's own decompile is none of the file's the client shows: there it stays at the line asked for.
                bp.EndLine = line;
            }
            else if (first)
            {
                bp.Line = resolved.StartLine;
                bp.Column = resolved.StartColumn;
                bp.EndLine = resolved.EndLine;
                bp.EndColumn = resolved.EndColumn;
            }
            bp.Verified = true;
            bp.Message = null;

            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Breakpoint bound at {bp.FilePath}:{line} -> resolved to line {resolved.StartLine}, IL offset {resolved.ILOffset}")
                + (resolved.BindOffset != resolved.ILOffset ? string.Create(CultureInfo.InvariantCulture, $" (bound at {resolved.BindOffset}, where the JIT maps code)") : string.Empty) + $" in method 0x{resolved.MethodToken:X} of {module.ModuleName}");
            return (true, null);
        }
        catch (Exception ex)
        {
            // One module's failure to bind the breakpoint is its own, said on it, never the binding of those beside it.
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Error binding breakpoint at {bp.FilePath}:{line} in {module.ModuleName}: {ex}"));
            return (false, DebuggerWords.CouldNotBind(DebuggerException.Of(ex)));
        }
    }

    /// <summary>Binds the line breakpoints in a module with symbols as it loads: those no module could take yet, and those
    /// bound already in modules whose symbols name their file no better.</summary>
    private void BindLineBreakpoints(ModuleInfo loaded)
    {
        foreach (BreakpointManager.BreakpointInfo bp in _breakpointManager.GetAllBreakpoints().Where(bp => !bp.IsFunctionBreakpoint && !bp.Refused))
        {
            if (bp.Verified)
            {
                TryBindBreakpoint(bp, loaded);
                continue;
            }
            // Bound now, or found to have no code where its file's code loaded: the client hears either.
            (bool unbindable, Words? said) = (bp.Unbindable, bp.Message);
            if (TryBindBreakpoint(bp) || bp.Unbindable != unbindable || bp.Message != said)
            {
                OnBreakpointChanged?.Invoke(bp);
            }
        }
    }

    /// <summary>
    /// Binds all matching functions in a module and returns true only when the BreakpointInfo becomes verified.
    /// </summary>
    private bool TryBindFunctionBreakpoint(BreakpointManager.BreakpointInfo bp, ModuleInfo module)
    {
        if (module.MetadataReader.HasSymbols is false || bp.FunctionName is null)
        {
            return false;
        }

        bool wasVerified = bp.Verified;
        try
        {
            FunctionBreakpointPattern pattern = FunctionBreakpointPattern.Parse(bp.FunctionName);
            foreach (ResolvedFunctionBreakpoint resolved in FunctionBreakpointMetadataResolver.Resolve(module.MetadataReader, pattern))
            {
                if (bp.Bindings.Any(binding => ReferenceEquals(binding.Module, module) && binding.MethodToken == resolved.MethodToken))
                {
                    continue;
                }
                ICorDebugFunction function = module.Module.GetFunctionFromToken(resolved.MethodToken);
                ICorDebugFunctionBreakpoint corBreakpoint = TryGetEntryBreakpoint(module, resolved.MethodToken, resolved.Source.ILOffset)
                    ?? function.ILCode.CreateBreakpoint(resolved.Source.ILOffset);
                if (corBreakpoint != _entryBreakpoint?.CorBreakpoint)
                {
                    corBreakpoint.Activate(true);
                }

                bp.Bindings.Add(new BreakpointManager.BreakpointBinding(corBreakpoint, resolved.MethodToken, resolved.Source, module));
                FollowIntoCopies(bp, module, resolved.MethodToken, resolved.Source.ILOffset, resolved.Source);
                bp.Verified = true;
                bp.Message = null;
            }
        }
        catch (Exception ex)
        {
            // One module's failure to bind the breakpoint is its own, never the binding in the modules beside it.
            _logger?.Invoke($"Error binding function breakpoint '{bp.FunctionName}' in {module.ModuleName}: {ex}");
            if (!bp.Verified)
            {
                bp.Message = DebuggerWords.FunctionBindFailed(DebuggerException.Of(ex));
            }
        }
        return wasVerified is false && bp.Verified;
    }

    private void EnsureNoProcessBeingDebugged()
    {
        if (_process is not null)
        {
            throw new DebuggerException(DebuggerWords.AlreadyDebugging);
        }
    }

    /// <summary>Refuses a request that reads the program's threads while it runs, saying so, where ICorDebug would answer
    /// CORDBG_E_PROCESS_NOT_SYNCHRONIZED: a stop the client was told of holds until the client lets the program go on.</summary>
    private void RequireStop()
    {
        if (_process is { } process && process.TryIsRunning(out bool running) is Cor.S_OK && running)
        {
            throw new DebuggerException(DebuggerWords.RunningUnread);
        }
    }

    private ICorDebugFunctionBreakpoint? TryGetEntryBreakpoint(ModuleInfo module, int methodToken, int ilOffset)
    {
        return _entryBreakpoint is { } entry && ReferenceEquals(entry.Module, module) &&
            entry.MethodToken == methodToken && entry.IlOffset == ilOffset
            ? entry.CorBreakpoint
            : null;
    }

    internal ICorDebugILFrame GetIlFrameForThreadIdAndStackDepth(ThreadId threadId, FrameStackDepth stackDepth)
    {
        ICorDebugFrame frame = GetFrameForThreadIdAndStackDepth(threadId, stackDepth);
        if (frame is not ICorDebugILFrame ilFrame)
        {
            throw new DebuggerException(DebuggerWords.FrameNotIl);
        }

        return ilFrame;
    }

    internal ICorDebugFrame GetFrameForThreadIdAndStackDepth(ThreadId threadId, FrameStackDepth stackDepth)
    {
        // Found again, as an evaluation may have neutered the frame.
        ICorDebugThread thread = _process!.GetThread(threadId.Value);
        ICorDebugFrame frame = EnumerateFramesForThread(thread).ElementAt(stackDepth.Value);
        return frame;
    }

    /// <summary>The thread's managed frames from its stop down, as its stack shows them: those of <see cref="FramesOnStack"/>
    /// but code its attributes hide (<see cref="ModuleMetadataReader.IsHiddenFrame"/>), on every runtime: a helper compiled
    /// code calls, a program's method so marked, and from .NET 11, whose runtime no longer leaves them out itself, its
    /// exception dispatch above the frame that threw and its call of the entry point.</summary>
    internal IEnumerable<ICorDebugFrame> EnumerateFramesForThread(ICorDebugThread thread)
    {
        bool leaf = _steppedIntoHidden == thread.Id;
        foreach (ICorDebugFrame frame in FramesOnStack(thread))
        {
            if (leaf || !IsHiddenFrame(frame))
            {
                yield return frame;
            }
            leaf = false;
        }
    }

    /// <summary>A thread a step stopped in hidden code on, Just My Code off: its frames show that code's frame on top, where
    /// the stop is and the next step goes from, until the program runs on.</summary>
    private int? _steppedIntoHidden;

    /// <summary>Every managed frame of the thread from its stop down. An evaluation given up, still running on the thread, is a
    /// chain of its own above the stop's (CHAIN_FUNC_EVAL, ending at its [Func Eval] frame): its frames are left out, so a
    /// frame's depth names the same frame as before the evaluation began.</summary>
    private static IEnumerable<ICorDebugFrame> FramesOnStack(ICorDebugThread thread)
    {
        List<ICorDebugChain> chains = [.. thread.EnumerateChains()];
        int stop = chains.FindLastIndex(chain => chain.Reason is CorDebugChainReason.CHAIN_FUNC_EVAL) + 1;
        foreach (ICorDebugChain chain in chains.Skip(stop))
        {
            if (chain.IsManaged is false)
            {
                continue;
            }

            foreach (ICorDebugFrame frame in chain.EnumerateFrames())
            {
                yield return frame;
            }
        }
    }

    /// <summary>The frame a thread stands in as its stack shows it, where hidden code may run above it.</summary>
    internal ICorDebugFrame? TopFrame(ICorDebugThread thread) => EnumerateFramesForThread(thread).FirstOrDefault();

    /// <summary>The frame an event stopped a thread in, hidden code too: its active frame, or, where an evaluation run since
    /// was left running above it, the frame below that evaluation's.</summary>
    private ICorDebugFrame? StoppedFrame(ICorDebugThread thread) =>
        EvalStatus.Abandoned.ContainsKey(thread.Id) ? FramesOnStack(thread).FirstOrDefault() : thread.ActiveFrame;

    private bool IsHiddenFrame(ICorDebugFrame frame)
    {
        try
        {
            return frame is ICorDebugILFrame il && FindModule(il.Function.Module, reread: false) is { } module && module.MetadataReader.IsHiddenFrame(il.Function.Token);
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            return false;
        }
    }

    internal IReadOnlyCollection<ModuleInfo> AllModules => _modules.Values;

    /// <summary>The program's CoreLib, which defines its primitives, its tasks and its culture; null until the runtime has
    /// loaded it, before any of the program's own code runs.</summary>
    internal ModuleInfo? CoreLib => _modules.Values.FirstOrDefault(IsCoreLib);

    /// <summary>Whether a module is the program's CoreLib, its runtime's own.</summary>
    internal bool IsCoreLib(ModuleInfo module) => module.ModuleName == Runtime.CoreLibrary;

    /// <summary>Why what <see cref="CoreLib"/> holds cannot be read yet.</summary>
    internal static Core.Words CoreLibNotLoaded => DebuggerWords.CoreLibNotLoaded;

    internal ModuleInfo GetModuleInfoForModule(ICorDebugModule module) =>
        FindModule(module) ?? FindEvaluationModule(module) ?? throw new InvalidOperationException(ModuleWithoutMetadata);

    private const string ModuleWithoutMetadata = "The code is in a module whose metadata the debugger could not read";

    /// <summary>Keys of modules emitted as the program runs, which have no image and so all have base address 0.</summary>
    private ulong _lastEmittedModuleKey = ulong.MaxValue;

    /// <summary>The module tracked for one the runtime names, null if the debugger could not read it: by the runtime's object
    /// for it, else by its base address, or, for one emitted as the program runs, by its metadata's id; an emitted one's
    /// metadata read again if the runtime has added to it.</summary>
    internal ModuleInfo? FindModule(ICorDebugModule module, bool reread = true)
    {
        if (!_modules.TryGetValue(module, out ModuleInfo? found))
        {
            CORDB_ADDRESS address = module.BaseAddress;
            if (address.Value != 0)
            {
                return _modules.Values.FirstOrDefault(info => !info.IsDynamic && info.BaseAddress == address);
            }
            if (_modules.Values.Any(info => info.IsDynamic) && module.TryGetMetaDataInterface(out IMetaDataImport? metadata) is Cor.S_OK && metadata is not null)
            {
                Guid mvid = metadata.ScopeProps.pmvid;
                found = _modules.Values.FirstOrDefault(info => info.IsDynamic && info.MetadataReader.Mvid == mvid);
            }
        }
        if (reread && found is { Stale: true } && ReadEmittedMetadata(found.Module) is { } current)
        {
            found.Reload(current);
            ModuleSet_Version++;
        }
        return found;
    }

    /// <summary>A module emitted as the program runs (System.Reflection.Emit), which has no image on disk or in memory:
    /// a copy of its metadata as the runtime holds it; null when it cannot be read.</summary>
    private ModuleMetadataReader? ReadEmittedMetadata(ICorDebugModule module)
    {
        try
        {
            (nint pointer, int size) = module.GetMetaDataInterface<IMetaDataTables2>().MetaDataStorage;
            byte[] metadata = new byte[size];
            System.Runtime.InteropServices.Marshal.Copy(pointer, metadata, 0, size);
            return ModuleMetadataReader.TryLoadFromMetadata(metadata);
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke($"  The emitted module's metadata could not be read: {error.Message}");
            return null;
        }
    }

    internal ICorDebugValue? GetCurrentException(ThreadId threadId)
    {
        ICorDebugThread? thread = _process?.GetThread(threadId.Value);
        if (thread is null)
        {
            return null;
        }

        thread.TryGetCurrentException(out ICorDebugValue? currentException);
        return currentException;
    }

    /// <summary>Lets go of the session's program and all the engine holds of it, as a disconnect or a terminate ends the
    /// session; <paramref name="letGo"/> when the program runs on after (a detach), so no thread may be left inside the
    /// runtime's handling of a stop.</summary>
    private async Task EndAsync(bool letGo = false, TimeSpan? within = null)
    {
        // A decompile under way is given up, its temporary file deleted, whether or not a process was ever held.
        _ending.Cancel();
        // An attach asked for and never made (no configurationDone, or it failed) leaves no program held at its start.
        await ReleaseHeldTargetAsync(within).ConfigureAwait(false);
        if (_process is null)
        {
            return; // A client may terminate, then disconnect, each of which ends the session here, which needs doing only once.
        }
        // An exited process is the runtime's to tear down, and a failed one answers nothing: nothing below may call into either.
        bool failed = Failure is not null;
        bool exited = _exited.IsSet || failed;
        // Only a let-go runs held threads off: an exited program's throw when asked their id, failing the disconnect.
        bool runsOff = letGo && !exited;
        // The threads the runtime holds inside its handling of a breakpoint or a step's end, run off it before the detach.
        List<int> inDispatch = runsOff ? [.. _deferredEvents.Concat(_behindStep).Select(DispatchThread).OfType<int>()] : [];
        // The stop's thread also once a continue left it in an evaluation given up there, to which it returns as that ends.
        bool backToStop = _stoppedInDispatch is int returning && EvalStatus.Abandoned.ContainsKey(returning);
        if ((_stopShown || backToStop) && _stoppedInDispatch is int stopped)
        {
            inDispatch.Insert(0, stopped);
            if (backToStop && !_stopShown && runsOff)
            {
                _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Letting go: thread {stopped} goes back to its stop as its evaluation given up there returns, and is run off it"));
            }
        }
        // The client's time for the let-go, and where each held thread stands before anything below runs it, the stop's as it came.
        long? letGoBy = within is { } given ? Stopwatch.GetTimestamp() + (long)(given.TotalSeconds * Stopwatch.Frequency) : null;
        Dictionary<int, ThreadPlace?> heldAt = [];
        if (!exited && letGo && _process is { } measured)
        {
            if (_stoppedInDispatch is int shown && inDispatch.Contains(shown) && _stoppedAt is { } stood)
            {
                heldAt[shown] = stood;
            }
            foreach (int thread in inDispatch)
            {
                heldAt.TryAdd(thread, PlaceOf(measured, thread));
            }
        }

        // Dispose modules, which releases PDB files
        foreach (ModuleInfo moduleInfo in _modules.Values)
        {
            moduleInfo.Dispose();
        }
        _modules.Clear();
        LetGoOfEvaluationModules();

        if (_entryBreakpoint is { } entryBreakpoint && !exited)
        {
            entryBreakpoint.CorBreakpoint.TryActivate(false);
        }
        _entryBreakpoint = null;
        _stopAtEntry = false;
        if (_firstCallBreakpoint is { } firstCall && !exited)
        {
            firstCall.TryActivate(false);
        }
        _firstCallBreakpoint = null;
        foreach (BreakpointManager.BreakpointInfo? bp in _breakpointManager.GetAllBreakpoints().Where(b => !exited))
        {
            foreach (BreakpointManager.BreakpointBinding binding in bp.Bindings)
            {
                int hResult = binding.CorBreakpoint.TryActivate(false);
                if (hResult is Cor.CORDBG_E_PROCESS_TERMINATED)
                {
                    break;
                }

                if (hResult is not Cor.S_OK)
                {
                    _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Failed to deactivate breakpoint {bp.Id}: {hResult}"));
                }
            }
        }
        _breakpointManager.Clear();
        // Before the program is let go: a debug register left set would end it at the next write it watched.
        ForgetDataBreakpoints(exited);
        SystemTypes.LetGo(exited);

        _asyncStepper?.Dispose();
        _asyncStepper = null;
        if (exited)
        {
            _returnWatch = null;
            _returned.Clear();
            _returnedThread = null;
            _smartStep = null;
        }
        else
        {
            EndReturnWatch();
            ForgetReturnedValues();
            EndSmartStep();
        }
        _stepInTargets.Clear();
        if (!exited)
        {
            // A step under way would stop the program as it runs off its stop, and fails the detach.
            _stepper?.TryDeactivate();
            _returnGuard?.Guard.TryDeactivate();
            _unwinding?.Guard?.TryDeactivate();
        }
        _stepper = null!;
        _returnGuard = null;
        _unwinding = null;
        _stepping = null;
        _stepAfterEvaluation = null;
        if (!exited)
        {
            LetGoOfPlace();
        }
        _stepFromPlace = null;
        _goesOnInNew = null;
        _movedCaught.Clear();
        _unhandledByUser = null;
        _stopShown = false;
        if (!exited && letGo && _process is { } held)
        {
            // An evaluation left running would hold its thread for good once no debugger is there to go on with it.
            EndAbandonedEvaluations(held, letGoBy);
            exited = _exited.IsSet;
        }
        // A thread still in an evaluation given up stays there until it returns, so the let-go's rounds never wait on it.
        HashSet<int> evaluating = [.. EvalStatus.Abandoned.Keys];
        EvalStatus.Abandoned.Clear();
        EvalStatus.DueAt.Clear();
        EvalStatus.ImplicitOff = null;
        _threads.Clear();
        _announcedIn.Clear();
        _leftRunning.Clear();
        _deferredEvents.Clear();
        _behindStep.Clear();
        _hitAtStepEnd = null;
        _mainThreadId = null;
        _initialThreadId = null;
        _exceptionStates.Clear();
        _passedOn.Clear();
        _caughtKept.Clear();
        _events.Clear();
        _exceptionBreakModes.Clear();
        _initializedStaticTypes.Clear();
        _suppressFinalizeFunction = null;
        if (exited)
        {
            _variableManager.Clear();
            LetGoOfRecorder();
        }
        else
        {
            _variableManager.ClearAndTryDisposeHandleValues();
        }
        _frameReferenceManager.Clear();

        _callbacks.OnAnyEvent -= QueueEvent;
        _runtimeEventChannel.Writer.Complete();
        // The event loop waits on the lock held here: what it has left is read and dropped here, not waited for.
        while (_runtimeEventChannel.Reader.TryRead(out CorDebugManagedCallbackEventArgs? unhandled))
        {
            if (runsOff && DispatchThread(unhandled) is int thread)
            {
                inDispatch.Add(thread);
            }
        }

        // Detach from the process, once no thread is left for it to answer; the program may end as it runs off its stop.
        if (!exited && letGo)
        {
            foreach (int thread in inDispatch)
            {
                heldAt.TryAdd(thread, PlaceOf(_process, thread));
            }
            RunOffDispatch(_process, heldAt.Where(h => !evaluating.Contains(h.Key)).ToDictionary(), letGoBy);
            exited = _exited.IsSet;
        }
        if (!exited)
        {
            if (_process?.TryDetach() is int detached and not Cor.S_OK)
            {
                // Refused while an evaluation that could not be stopped still runs: the program is let go rather than left held.
                _logger?.Invoke($"Detach: 0x{detached:X8}; the program is let go");
                _process.TryContinue(false);
            }
            LetGoOfRuntimePipe();
        }
        else if (_corDebug is not null && !KeepsRuntimeExit && !_exitUnheard && (!failed || _exited.IsSet))
        {
            // One whose debugging failed is never neutered while its process lives, so it goes with the adapter.
            ShutDown(_corDebug);
        }

        _isAttached = false;
        _throughRelay = false;
        _attachedId = 0;
        _process = null;
        _corDebug = null;

        _attached?.Dispose();
        _attached = null;
        _launch?.Dispose();
        _launch = null;
    }

    /// <summary>ICorDebug's own shutdown, once the process it debugged has exited: refused until the runtime's
    /// thread has finished neutering the process, then it stops that thread, so the adapter never exits (or
    /// releases the runtime's objects) under it.</summary>
    private void ShutDown(ICorDebug corDebug)
    {
        Deadline until = Deadline.In(TimeSpan.FromSeconds(5));
        int result;
        while ((result = corDebug.TryTerminate()) == Cor.CORDBG_E_ILLEGAL_SHUTDOWN_ORDER && !until.Passed)
        {
            Thread.Sleep(20);
        }
        if (result != Cor.S_OK)
        {
            _logger?.Invoke($"ICorDebug.Terminate: 0x{result:X8}");
        }
    }

    private sealed class ExceptionPropagationState
    {
        // True once exception propagation has entered a JMC-marked frame. If the runtime later finds a
        // handler outside JMC code, the exception is user-unhandled.
        public required bool HasReachedUserCode { get; set; }

        // Prevents the first-chance and user-first-chance callbacks for the same exception from producing
        // duplicate "all exceptions" stops.
        public required bool AlwaysStopReported { get; set; }

        // Where it was thrown, for the exception breakpoints' "Exception thrown in": every frame is the user's without Just My Code.
        public required bool ThrownInUserCode { get; init; }

        // Its type as read at the first of its events that could, for those at which the runtime holds it by no object.
        public string? Type { get; set; }
    }
}

/// <summary>A stop as the client is told it, with where it is when the debugger can say, so the client need not ask before
/// showing it; <see cref="Text"/> says more of it in words (a data breakpoint's change, a failed event's why).</summary>
public sealed record StopInfo(int ThreadId, string Reason, string? FilePath, int Line, int Column, IReadOnlyList<int>? HitBreakpointIds, Core.Words? Text = null)
{
    /// <summary>How long the program ran of its own since it was last set going (its start, a continue or a step), the
    /// debugger's holds meanwhile left out; null where the debugger did not time them.</summary>
    public TimeSpan? Ran { get; init; }

    /// <summary>How long the debugger held the program meanwhile, beside <see cref="Ran"/>.</summary>
    public TimeSpan? Held { get; init; }
}

internal sealed class EvalStatus
{
    /// <summary>The thread an evaluation runs on, while one runs: the only thread of the program let go meanwhile.</summary>
    internal int? ThreadId { get; set; }

    internal bool IsRunning => ThreadId is not null;

    /// <summary>Asked as a method is given values, what to do as it ends where it changed one of them (<see cref="ManagedDebugger.PlacesGiven"/>).</summary>
    internal Func<ICorDebugFunction, IReadOnlyList<ICorDebugValue>, Action?>? PlacesGiven { get; init; }

    /// <summary>When each evaluation's end came from the runtime (a <see cref="System.Diagnostics.Stopwatch"/> timestamp), taken
    /// on its callback thread, so the time the program took is told from the time the debugger took to hear it.</summary>
    private readonly ConditionalWeakTable<CorDebugManagedCallbackEventArgs, StrongBox<long>> came = [];

    /// <summary>The threads whose latest evaluation's end has come from the runtime, taken on its callback thread: an end
    /// queued behind the engine's lock is known by it before the event is read.</summary>
    private readonly ConcurrentDictionary<int, bool> ended = [];

    /// <summary>An evaluation's end has come from the runtime on a thread, before it is queued.</summary>
    internal void EndCame(CorDebugManagedCallbackEventArgs end, int? thread)
    {
        came.AddOrUpdate(end, new StrongBox<long>(System.Diagnostics.Stopwatch.GetTimestamp()));
        if (thread is int on)
        {
            ended[on] = true;
        }
    }

    /// <summary>An evaluation begins on the thread: an end said of it from here is this one's.</summary>
    internal void Begins(int thread) => ended.TryRemove(thread, out _);

    /// <summary>Whether the end of the evaluation begun last on the thread has come, read or not.</summary>
    internal bool HasEnded(int thread) => ended.ContainsKey(thread);

    /// <summary>When an evaluation's end came (<see cref="EndCame"/>), or null for one never stamped.</summary>
    internal long? CameAt(CorDebugManagedCallbackEventArgs end) => came.TryGetValue(end, out StrongBox<long>? at) ? at.Value : null;

    /// <summary>Cancelled when the running evaluation is given up, so its wait for the runtime's events ends with it and
    /// nothing reads them outside the engine's lock.</summary>
    internal CancellationToken Reading { get; set; }

    /// <summary>Evaluations given up, by their thread, that could not be stopped or were left to a request that left the
    /// stop: each goes on only as the program does, held with it at a stop, until it returns, and its end, whenever it comes,
    /// is let go rather than taken for another's.</summary>
    internal Dictionary<int, ICorDebugEval> Abandoned { get; } = [];

    /// <summary>When the time of each evaluation given up for a request that left its stop is up (a <see cref="System.Diagnostics.Stopwatch"/>
    /// timestamp), by its thread, which a let-go waits for it to at most; one that could not be stopped has had its time and
    /// its abort's window already, and has none.</summary>
    internal Dictionary<int, long> DueAt { get; } = [];

    /// <summary>Aborts an evaluation left running for a request that left its stop once the time it had left is up.</summary>
    internal Action<int, ICorDebugEval, TimeSpan>? AbortWhenDue { get; init; }

    /// <summary>Why an abort asked of an evaluation's thread, the program held, would not take as the thread goes on; null
    /// when it would (<see cref="ManagedDebugger.WhyNoAbortTakes"/>).</summary>
    internal required Func<ICorDebugThread, Words?> WhyNoAbortTakes { get; init; }

    /// <summary>Why no evaluation may be asked of the runtime on a thread, as it would end the program; null where one may
    /// (<see cref="ManagedDebugger.WhyNoneRuns"/>).</summary>
    internal required Func<ICorDebugThread, Words?> WhyNoneRuns { get; init; }

    /// <summary>The method an evaluation on the thread runs, the program held, as the call stack names it; null where none
    /// of its own runs there (<see cref="ManagedDebugger.EvaluationRunning"/>).</summary>
    internal required Func<ICorDebugThread, string?> Running { get; init; }

    /// <summary>Holds every thread but the one given while an evaluation runs on it alone, but the runtime's own that runs
    /// none of the program's code and one at its first instruction, left to <see cref="ClearStarts"/>
    /// (<see cref="ManagedDebugger.HoldOthersDuringEvaluation"/>).</summary>
    internal required Action<ICorDebugThread> HoldOthers { get; init; }

    /// <summary>Lets every thread go for an evaluation on the thread given that the person asked to run so: the program's own
    /// code runs on the others, that thread held apart until its end (<see cref="ManagedDebugger.GoesButOn"/>).</summary>
    internal required Action<ICorDebugThread> GoesButOn { get; init; }

    /// <summary>The program is held from now by a stop an evaluation asks, which it stands at once the evaluation is left
    /// unfinished (<see cref="ManagedDebugger.HoldBegins"/>).</summary>
    internal required Action HoldsAgain { get; init; }

    /// <summary>With the evaluation on the thread given let go, lets each thread its hold left at its first instruction run
    /// past it, then holds it, so the hold keeps none where no collection can run (<see cref="ManagedDebugger.ClearStartsAsync"/>).</summary>
    internal required Func<ICorDebugThread, Task> ClearStarts { get; init; }

    /// <summary>The engine's log, for what becomes of an evaluation past its time.</summary>
    internal Action<string>? Log { get; init; }

    /// <summary>Says in the engine's log where the program's threads stand, at the first look at an evaluation past its time
    /// on the thread given and again as it is left to run on, so a thread that moved between is told from one that stood
    /// still, and as an expression's own time runs out (<see cref="ManagedDebugger.WhereThreadsStand"/>).</summary>
    internal Action<ICorDebugThread>? TellThreads { get; init; }

    /// <summary>The time of the expression being interpreted, while one is: its evaluations count what they took there, and
    /// one still running as it falls due says where the threads stand.</summary>
    internal ExpressionEvaluator.Cil.ExpressionTime? Expression { get; set; }

    /// <summary>Why code the debugger would run of itself (a getter, a ToString, a proxy) is not run, once an evaluation
    /// past its time was stopped or is held unfinished, until the program next runs on, naming that evaluation; one that
    /// ended of itself as it was looked at turns nothing off.</summary>
    internal Words? ImplicitOff { get; set; }

    /// <summary>Set while an evaluation asked for by name runs (the Evaluate window, a watch), which runs code regardless.</summary>
    internal bool Explicit { get; set; }

    /// <summary>Set while an evaluation the person asked to run with every thread let go runs: the other threads run with
    /// it, and what they meet meanwhile (a breakpoint, an exception) is passed over, said in <see cref="PassedOver"/>.</summary>
    internal bool LetThreadsRun { get; set; }

    /// <summary>What other threads met and passed over while an evaluation ran with every thread let go.</summary>
    internal List<Words> PassedOver { get; } = [];

    private readonly Lock leavingGate = new();
    private CancellationTokenSource leaving = new();
    private int leavers;

    /// <summary>Set while a read (what a stop shows, an evaluation the client asked for) holds the engine's lock: its
    /// evaluations give way to a request that leaves the stop (<see cref="Leaving"/>).</summary>
    internal bool ForRead { get; set; }

    /// <summary>Cancelled while a request that leaves the stop (a continue, a step, a stop) waits for the engine's lock, for
    /// a read's evaluations alone: the one running is left to the program then, and no other starts.</summary>
    internal CancellationToken Leaving
    {
        get
        {
            if (!ForRead)
            {
                return CancellationToken.None;
            }
            lock (leavingGate)
            {
                return leaving.Token;
            }
        }
    }

    /// <summary>A request that leaves the stop has come; told on the thread pool, so what the read under way does as it gives
    /// way never runs on the thread that reads the client's requests.</summary>
    internal void Leave()
    {
        CancellationTokenSource cancelling;
        lock (leavingGate)
        {
            leavers++;
            cancelling = leaving;
        }
        Core.UnawaitedWork.Observe(cancelling.CancelAsync());
    }

    /// <summary>That request has the engine's lock: reads evaluate again once no other such waits.</summary>
    internal void Left()
    {
        lock (leavingGate)
        {
            // Not disposed: a read may have taken its token a moment ago.
            if (--leavers == 0 && leaving.IsCancellationRequested)
            {
                leaving = new CancellationTokenSource();
            }
        }
    }
}
