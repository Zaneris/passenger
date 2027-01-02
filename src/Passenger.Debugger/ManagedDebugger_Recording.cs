using System.Globalization;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Runtime.InteropServices;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger.Interop;
using Passenger.Debugger.Models.Response;
using Passenger.Debugger.Recorder;

namespace Passenger.Debugger;

/// <summary>Step back debugging: a program started to record loads Passenger's recorder (src/Passenger.Recorder), which
/// copies each call of the person's own code, as each module's plan says (<see cref="RecorderPlans"/>), with its values and
/// its return into a region the debugger shares (<see cref="RecorderRegion"/>), stopping nothing. At a stop the debugger
/// reads what it added into moments, each a past stop: its method's frame where it stood, its values as the recorder copied
/// them, the frames of the recorded calls it ran in. What it keeps is bounded, the methods sharing the room alike: the
/// oldest moments of those holding the most let go first (<see cref="RecordedShares"/>).</summary>
public partial class ManagedDebugger
{
    /// <summary>How many moments a recording keeps, the oldest of the methods holding the most let go past them.</summary>
    internal const int MostMoments = 10_000;

    /// <summary>How many levels of members below each argument and returned value a moment reads.</summary>
    internal const int RecordedLevels = 1;

    /// <summary>How many values a moment reads in all.</summary>
    internal const int RecordedValues = 200;

    /// <summary>Why a value a recording would run code to read is not read: a getter, a ToString, a debugger view.</summary>
    internal static Words RecordingRunsNoCode => DebuggerWords.RecordingRunsNoCode;

    /// <summary>How long a moment's words give each value, the rest cut.</summary>
    private const int SaidValueLength = 40;

    /// <summary>Whether calls are recorded now.</summary>
    private bool _records;

    /// <summary>The region the program's recorder writes, where it was started to record.</summary>
    private RecorderRegion? _recorder;

    /// <summary>Why the program, started to record, records nothing: this adapter carries no recorder, no region could be
    /// made for it, or its runtime did not load it.</summary>
    private Core.Words? _unrecorded;

    /// <summary>Why the program records none of its calls, as far as is known; null while nothing says so.</summary>
    public Core.Words? RecordsNothing => _unrecorded;

    /// <summary>The ring's position read up to.</summary>
    private ulong _ringRead;

    /// <summary>The newest call recorded at each depth of each OS thread, by its record's position and its function: the
    /// call a call one deeper runs in.</summary>
    private readonly Dictionary<uint, List<(ulong Position, uint Function)>> _ringDepths = [];

    /// <summary>The moment of each call kept, by its record's position.</summary>
    private readonly Dictionary<ulong, int> _callMoments = [];

    /// <summary>The method of each function the recorder hooked, by its index, read once.</summary>
    private readonly Dictionary<uint, RecordedMethod?> _ringFunctions = [];

    /// <summary>Each module planned, by its entry in the region's module table, which the functions hooked by its plan name;
    /// one unloaded is let go.</summary>
    private readonly Dictionary<uint, ModuleInfo> _plannedModules = [];

    /// <summary>What a recording says of each method it records, read once.</summary>
    private readonly Dictionary<(ModuleInfo Module, int Token), RecordedMethod> _recordedMethods = [];

    /// <summary>The library methods marking a loop's turn, as the modules read so far name them.</summary>
    private readonly LoopTurns _loopTurns = new();

    /// <summary>How many methods marking a loop's turn each library module's plan holds, so a module read again is planned
    /// anew only where it holds more.</summary>
    private readonly Dictionary<ModuleInfo, int> _turnsPlanned = new(ReferenceEqualityComparer.Instance);

    /// <summary>The turn each library method planned marks, by its module and token: what names its moments.</summary>
    private readonly Dictionary<(ModuleInfo Module, int Token), LoopTurns.Turn> _turns = [];

    private readonly List<KeptMoment> _moments = [];
    private int _momentsDropped;
    private int _momentsRecorded;

    /// <summary>A method a recording records: its module and token, its label, its frame at its first line and at its last,
    /// its values' names (this first where it has one) and declared types, the method its code runs in (an async method's
    /// state machine's MoveNext, else its own), and whether its this is a closure the compiler made (a lambda's).</summary>
    private sealed record RecordedMethod(ModuleInfo Module, int Token, Core.Words Label, StackFrameInfo Place, StackFrameInfo End,
        IReadOnlyList<string> Names, IReadOnlyList<RecordedType> Types, RecordedType Returned, int Code, bool InClosure)
    {
        /// <summary>The version of its code, the newest as it was read.</summary>
        public int Version { get; } = Module.MetadataReader.Generations + 1;
    }

    /// <summary>Has a recorded frame stand at the statement that holds an IL offset of a method's code at a version, its lines where the
    /// code now is; false, left as it is, where the method has none there.</summary>
    private static bool Stands(StackFrameInfo frame, ModuleInfo module, int code, int version, int offset)
    {
        if (module.MetadataReader.VisibleSequencePoints(code, version).LastOrDefault(point => point.Offset <= offset) is not { Document: { } document } at)
        {
            return false;
        }
        (frame.Source, frame.Line, frame.Column, frame.EndLine, frame.EndColumn) = (document, at.StartLine, at.StartColumn, at.EndLine, at.EndColumn);
        frame.At = new CodePlace(module, code, version, at.Offset, module.MetadataReader.Generations);
        if (at.Rewritten)
        {
            Unplace(frame, DebuggerWords.FrameCodeChanged);
        }
        return true;
    }

    /// <summary>Puts a recorded frame's lines where updates since it was read moved its code; code an update rewrote is said to have
    /// changed, at no line.</summary>
    private static void Settle(StackFrameInfo frame)
    {
        if (frame.At is { } at && at.Generations != at.Module.MetadataReader.Generations)
        {
            Stands(frame, at.Module, at.Code, at.Version, at.Offset);
        }
    }

    /// <summary>After an update to a module, what was recorded stands where its code now is, and the methods it changed are read anew at
    /// their next calls.</summary>
    private void SettleRecorded(ModuleInfo module, HashSet<int> changed)
    {
        foreach ((ModuleInfo, int) known in _recordedMethods.Where(of => ReferenceEquals(of.Key.Module, module) && (changed.Contains(of.Value.Token) || changed.Contains(of.Value.Code)))
            .Select(of => of.Key).ToList())
        {
            RecordedMethod stale = _recordedMethods[known];
            _recordedMethods.Remove(known);
            foreach (uint index in _ringFunctions.Where(of => ReferenceEquals(of.Value, stale)).Select(of => of.Key).ToList())
            {
                _ringFunctions.Remove(index);
            }
        }
        foreach (StackFrameInfo site in _callers.Values.OfType<CompiledCaller>().SelectMany(caller => caller.Sites.Values).OfType<StackFrameInfo>())
        {
            Settle(site);
        }
        foreach (KeptMoment kept in _moments)
        {
            SettleMoment(kept);
        }
    }

    private static void SettleMoment(KeptMoment kept)
    {
        Settle(kept.Moment.Place);
        foreach (StackFrameInfo caller in kept.Callers)
        {
            Settle(caller);
        }
        if (kept.Moment.Kind is MomentKind.Call or MomentKind.Return && kept.Callers is [var made, ..])
        {
            kept.Moment.CalledAt = made.Line;
        }
    }

    /// <summary>A moment kept: what the timeline lists, the frame it was called from and the recorded call that is, its values
    /// by references of its own, its top frame's rows, what it left out, and its run: the thread a run of calls began on.</summary>
    private sealed record KeptMoment(RecordedMoment Moment, Words? ThreadName, IReadOnlyList<StackFrameInfo> Callers, int? Parent,
        IReadOnlyDictionary<int, IReadOnlyList<VariableInfo>> Values, int Top, IReadOnlyList<VariableInfo> TopRows, Core.Words? Cut, int Flow)
    {
        /// <summary>The method whose share of the room the moment takes: its hooked function's index, -1 for a moment no
        /// call recorded (an exception's, a breakpoint's).</summary>
        public long Share { get; init; } = -1;

        /// <summary>What the recorder copied of a call (its values, in the order its method names them) or of its return (the
        /// value returned), of which method, and how many collections had begun; none for an event.</summary>
        public (RecordedMethod Method, IReadOnlyList<RingValue> Values, uint Collections)? Copied { get; init; }

        /// <summary>Whether it is an iterator's yield rather than its method's return, its value among its rows alone.</summary>
        public bool Yielded { get; init; }

        /// <summary>Where in the ring its record lies, or for an event how far the ring was written.</summary>
        public ulong? Position { get; init; }

        /// <summary>The moment of the call a return, or an event in the call's own frame, is of; null for a call, or one not kept.</summary>
        public int? Call { get; init; }
    }

    /// <summary>The recorder this adapter carries beside it (or in a macOS bundle's Resources), built for its system and
    /// processor; null where it carries none, built where no cargo was. A test's stand-in comes first
    /// (<see cref="AdapterEnvironment.Recorder"/>).</summary>
    private static string? CarriedRecorder
    {
        get
        {
            if (AdapterEnvironment.Recorder is { } standIn)
            {
                return standIn;
            }
            string file = OperatingSystem.IsWindows() ? "passenger_recorder.dll" : OperatingSystem.IsMacOS() ? "libpassenger_recorder.dylib" : "libpassenger_recorder.so";
            string beside = Path.Combine(AppContext.BaseDirectory, "recorder", file);
            string resources = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "Resources", "debugger", "recorder", file));
            return File.Exists(beside) ? beside : File.Exists(resources) ? resources : null;
        }
    }

    /// <summary>Why no program of the adapter's processor, the program's own, is recorded: none is built for a 32-bit one, and
    /// the one carried is another's where the adapter runs in its host for an x64 program on Arm64 Windows. Null where the
    /// recorder carried, if any, is its processor's.</summary>
    private static Words? NotForItsProcessor =>
        RuntimeInformation.ProcessArchitecture is Architecture.X86 ? DebuggerWords.RecorderNot32Bit
        : CarriedRecorder is { } library && ProgramProcessors.Of(library) is [var built] && built != RuntimeInformation.ProcessArchitecture ? DebuggerWords.RecorderOtherProcessor
        : null;

    /// <summary>Loads the recorder into a program about to start with <paramref name="environment"/>, where recording is on
    /// before it starts: the variables that load it added, its region made; nothing where the recorder is not for the program's processor or this
    /// adapter carries no recorder (<see cref="CarriedRecorder"/>), which the Timeline says, the program loads a profiler of
    /// its own, or no region can be made.</summary>
    public void RecordFromStart(Dictionary<string, string> environment)
    {
        if (!_records)
        {
            return;
        }
        if (NotForItsProcessor is { } other)
        {
            _logger?.Invoke($"The recorder carried is not for this program's processor, {RuntimeInformation.ProcessArchitecture}, so it records nothing");
            _unrecorded = other;
            return;
        }
        if (CarriedRecorder is not { } library)
        {
            _logger?.Invoke("This adapter carries no recorder, so the program records nothing");
            _unrecorded = DebuggerWords.RecorderNotCarried;
            return;
        }
        if (RecorderFor(library, environment) is { } loading)
        {
            foreach ((string name, string value) in loading)
            {
                environment[name] = value;
            }
        }
    }

    /// <summary>The variables that load the recorder at <paramref name="library"/> into a program of <paramref name="environment"/>
    /// (the adapter's own beside it), its region made; null, nothing made, where the program names a profiler of its own or
    /// no region can be made.</summary>
    private IReadOnlyDictionary<string, string>? RecorderFor(string library, IReadOnlyDictionary<string, string> environment)
    {
        if (RecorderRegion.ProfilerNamedStarting(environment))
        {
            _logger?.Invoke("The program loads a profiler of its own, so it records nothing");
            return null;
        }
        _recorder?.Dispose();
        bool reads = environment.GetValueOrDefault(RecorderLayout.ReadsVariable) is not RecorderLayout.ReadsNone;
        _recorder = RecorderRegion.Make(functions: RecordedMethods, readsSize: reads ? RecorderLayout.DefaultReadsSize : 0);
        if (_recorder is null)
        {
            _logger?.Invoke("No region for the recorder could be made, so the program records nothing");
            _unrecorded = RecorderRoom.Short() ?? DebuggerWords.RecorderNotLoaded;
            return null;
        }
        _recorder.Set(RecorderLayout.States.Recording, _records);
        _recorder.Write32(RecorderLayout.Header.Limit, _callsASecond);
        return _recorder.Variables(library);
    }

    /// <summary>Takes the region a program attached to was started with, made by what started it before it did (named
    /// <paramref name="name"/>); one another process took records none of this program's calls.</summary>
    private void OpenRecorder(string name, int processId)
    {
        _recorder?.Dispose();
        _recorder = RecorderRegion.Open(name);
        if (_recorder is null)
        {
            _logger?.Invoke($"The recorder's region {name} could not be opened, so the program records nothing");
            return;
        }
        if (_recorder.ProcessId is not 0 and int other && other != processId)
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"The recorder's region {name} was taken by process {other}, not {processId}, so the program records nothing"));
            _recorder.Dispose();
            _recorder = null;
            return;
        }
        _recorder.Set(RecorderLayout.States.Recording, _records);
        _recorder.Write32(RecorderLayout.Header.Limit, _callsASecond);
    }

    /// <summary>At CoreLib's load, which the runtime begins only once it has loaded the profiler it was given: a region the
    /// recorder never took (the system refused its library, or anything else kept the runtime from it) records nothing,
    /// which the Timeline says, and is let go.</summary>
    private void RecorderLoaded()
    {
        if (_recorder is { } region && (region.State & RecorderLayout.States.Loaded) == 0)
        {
            _logger?.Invoke("The program's runtime did not load the recorder, so the program records nothing");
            _unrecorded = Runtime.RecordsNoCalls ?? NotForItsProcessor ?? DebuggerWords.RecorderNotLoaded;
            LetGoOfRecorder();
        }
    }

    /// <summary>The program the region is for, written before it runs.</summary>
    private void RecorderStarted(int processId) => _recorder?.Write32(RecorderLayout.Header.ProcessId, (uint)processId);

    /// <summary>The calls a second each method records at most, 0 for no limit.</summary>
    private uint _callsASecond = RecorderLayout.DefaultLimit;

    /// <summary>Starts or stops recording the program's calls, each method's at most <paramref name="callsASecond"/> a second (0
    /// for no limit): where its recorder is loaded, at once; before the program starts, it then loads the recorder
    /// (<see cref="RecorderFor"/>).</summary>
    public void Record(bool on, uint callsASecond = RecorderLayout.DefaultLimit)
    {
        _callsASecond = callsASecond;
        _recorder?.Write32(RecorderLayout.Header.Limit, callsASecond);
        if (_records == on)
        {
            return;
        }
        _records = on;
        _recorder?.Set(RecorderLayout.States.Recording, on);
        _logger?.Invoke(on ? "Recording" : $"Recording stopped, {Core.Numbers.Said(_moments.Count)} moments kept");
    }

    /// <summary>Plans a module of the person's own code as it loads, before any of its code runs, where the program records.</summary>
    private void PlanRecording(ModuleInfo module)
    {
        if (_recorder is null || !module.IsUserCode || !module.MetadataReader.HasSymbols)
        {
            return;
        }
        IReadOnlyList<ModuleMetadataReader.AsyncMethod> async = [.. module.MetadataReader.RecordedAsyncMethods()];
        IEnumerable<int> tokens = module.MetadataReader.RecordedMethodTokens().Concat(async.Select(method => method.Kickoff));
        uint? planned = RecorderPlans.Write(_recorder, module.Module.BaseAddress.Value, module.MetadataReader, tokens, async);
        if (planned is uint entry)
        {
            _plannedModules[entry] = module;
        }
        _logger?.Invoke(planned is not null ? $"Recording planned for {module.ModuleName}" : $"No room left to plan {module.ModuleName}'s recording");
    }

    /// <summary>Plans a library module's methods that mark a loop's turn (<see cref="LoopTurns"/>) as it loads, before any of
    /// its code runs, where the program records: each call of them is recorded only where the person's own code made it. A
    /// module naming a type a turn's method is declared or overridden in reads the modules loaded before it again.</summary>
    private void PlanTurns(ModuleInfo module)
    {
        if (_recorder is null || module.IsUserCode || module.IsDynamic || !PlannedTurns(module))
        {
            return;
        }
        foreach (ModuleInfo other in _modules.Values.Where(other => other != module && !other.IsUserCode && !other.IsDynamic).ToList())
        {
            PlannedTurns(other);
        }
    }

    /// <summary>Plans a library module's methods that mark a loop's turn where it holds more than its plan does: whether it
    /// named a type of a turn no module read before did.</summary>
    private bool PlannedTurns(ModuleInfo module)
    {
        (Dictionary<int, LoopTurns.Turn> methods, bool learned) = _loopTurns.In(module.MetadataReader.PeMetadataReader);
        if (_recorder is not { } region || methods.Count <= _turnsPlanned.GetValueOrDefault(module))
        {
            return learned;
        }
        uint? planned = RecorderPlans.Write(region, module.Module.BaseAddress.Value, module.MetadataReader, methods.Keys, [], RecorderLayout.PlanFlags.Turn);
        if (planned is uint entry)
        {
            _plannedModules[entry] = module;
            _turnsPlanned[module] = methods.Count;
            foreach ((int token, LoopTurns.Turn turn) in methods)
            {
                _turns[(module, token)] = turn;
            }
        }
        _logger?.Invoke(planned is not null ? string.Create(CultureInfo.InvariantCulture, $"Loop turns planned for {module.ModuleName}: {methods.Count} methods")
            : $"No room left to plan {module.ModuleName}'s loop turns");
        return learned;
    }

    /// <summary>A module unloading (null for one the debugger never read), at its event's stop, which the runtime sends before
    /// it frees the module's types: what the ring holds read into moments while every type it names is loaded and a planned
    /// module's metadata at hand, then a planned one's plan let go on both sides, so a module loaded where its image lay
    /// records by its own plan alone; and every method table read so far forgotten, as its types' may be freed
    /// (<see cref="ForgetTables"/>).</summary>
    private void RecordingUnloaded(ModuleInfo? module)
    {
        ReadRecorded();
        if (_recorder is { } region && module is not null)
        {
            // A library's plan of the turns of its loop, written again as later modules named more, is its own entry too.
            foreach (uint entry in _plannedModules.Where(planned => ReferenceEquals(planned.Value, module)).Select(planned => planned.Key).ToList())
            {
                RecorderPlans.Unloaded(region, entry);
                _plannedModules.Remove(entry);
            }
            _turnsPlanned.Remove(module);
            foreach ((ModuleInfo Module, int Token) turn in _turns.Keys.Where(key => ReferenceEquals(key.Module, module)).ToList())
            {
                _turns.Remove(turn);
            }
        }
        ForgetTables();
    }

    /// <summary>The module a hooked function's plan is of, by the entry the recorder wrote it under; null for one unloaded
    /// or none the debugger planned.</summary>
    private ModuleInfo? PlannedModuleOf(RecorderRegion region, long entry) => _plannedModules.GetValueOrDefault(region.Read32(entry + RecorderLayout.Function.Module));

    /// <summary>Reads what the recorder added since the last read into moments, <see cref="MostMoments"/> of them at most,
    /// each method's newest within its share (<see cref="RecordedShares"/>), and the events seen meanwhile among them, each where
    /// it came (<see cref="KeepEvents"/>): at a stop, where no thread of the program writes. An event the program goes on from
    /// (an exception caught, a breakpoint passed) reads none of it, as a call's values take long to read and most would be let
    /// go before anyone looks.</summary>
    private void ReadRecorded()
    {
        if (_recorder is not { } region || (region.State & RecorderLayout.States.Loaded) == 0 || _attachedId > 0 && region.ProcessId != _attachedId)
        {
            return;
        }
        ulong head = region.Read64(RecorderLayout.Header.Head);
        if (head == _ringRead)
        {
            KeepEvents(ulong.MaxValue);
            // Every record the program writes from here is newer than the holds ended.
            _holds.Fold();
            return;
        }
        List<RingRecord> records = RingRecords.Read(region, _ringRead, head, out ulong lost);
        _ringRead = head;
        if (lost > 0)
        {
            // Records never read, recorded all the same: the depths heard since stand until calls at them are heard again.
            int unread = (int)Math.Min(int.MaxValue / 2, lost);
            _momentsDropped += unread;
            _momentsRecorded += unread;
        }
        RecorderClock clock = RecorderClock.Of(region, _holds);
        // A call made while the debugger held the program, or its thread apart, is its own evaluation's (a condition's, a watch's).
        records.RemoveAll(record => clock.Held(record.Time, record.Thread));
        bool[]? shared = records.Count > MostMoments ? RecordedShares.Kept([.. records.Select(record => (long)record.Function)], MostMoments) : null;
        _momentsDropped += shared?.Count(kept => !kept) ?? 0;
        uint collections = (uint)region.Read64(RecorderLayout.Header.Collections);
        int events = _events.Count;
        for (int i = 0; i < records.Count; i++)
        {
            RingRecord record = records[i];
            KeepEvents(record.Position);
            List<(ulong Position, uint Function)> depths = DepthsOf(record.Thread);
            Context context = ContextOf(record);
            bool kept = shared?[i] ?? true;
            // A record let go before it was kept was recorded all the same, and numbers the moments after it.
            _momentsRecorded += kept ? 0 : 1;
            switch (record.Kind)
            {
                case RecorderLayout.RecordKind.Call:
                    (ulong Position, uint Function)? parent = record.Depth > 0 && record.Depth - 1 < depths.Count ? depths[record.Depth - 1] : null;
                    if (depths.Count > record.Depth)
                    {
                        depths.RemoveRange(record.Depth, depths.Count - record.Depth);
                    }
                    while (depths.Count < record.Depth)
                    {
                        depths.Add((RecorderLayout.NoPosition, uint.MaxValue));
                    }
                    depths.Add((record.Position, record.Function));
                    (ulong Position, uint Function)? calledFrom = context.Inside(record) ? null : parent;
                    if (!TookRuntimeAsyncCall(region, records, i, calledFrom, context, clock, collections, kept) && kept)
                    {
                        KeepCall(region, record, calledFrom, context, clock, collections);
                    }
                    break;
                case RecorderLayout.RecordKind.Return or RecorderLayout.RecordKind.Unwound:
                    if (depths.Count > record.Depth)
                    {
                        depths.RemoveRange(record.Depth, depths.Count - record.Depth);
                    }
                    if (record.Kind == RecorderLayout.RecordKind.Return && !TookRuntimeAsyncReturn(region, record, clock, collections, kept) && kept)
                    {
                        KeepReturn(region, record, clock, collections);
                    }
                    if (record.Kind == RecorderLayout.RecordKind.Unwound && _unwoundCalls.Add(record.Link) && _unwoundCalls.Count > 2 * MostMoments && _moments.Count > 0)
                    {
                        ulong oldest = _moments[0].Position ?? 0;
                        _unwoundCalls.RemoveWhere(call => call < oldest);
                    }
                    _callMoments.Remove(record.Link);
                    break;
                case RecorderLayout.RecordKind.Resumed:
                    CompletedInline(region, records, i, kept, clock, collections);
                    Resumed(region, record, depths, context);
                    break;
                case RecorderLayout.RecordKind.Suspended:
                    Suspended(region, record, kept, clock, collections);
                    break;
            }
        }
        KeepEvents(ulong.MaxValue);
        _holds.Fold();
        _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Recording read: {records.Count} records, {shared?.Count(kept => kept) ?? records.Count} of them made moments, and {events} events"));
    }

    private List<(ulong Position, uint Function)> DepthsOf(uint thread)
    {
        if (!_ringDepths.TryGetValue(thread, out List<(ulong Position, uint Function)>? depths))
        {
            _ringDepths[thread] = depths = [];
        }
        return depths;
    }

    /// <summary>Where a hooked function's entry lies in the region; null for an index the recorder took for none (the depth
    /// of a call whose own call record the ring let go before it was read).</summary>
    private static long? FunctionEntry(RecorderRegion region, uint index) =>
        index < Math.Min(region.Read32(RecorderLayout.Header.FunctionsUsed), region.Read32(RecorderLayout.Header.FunctionsCapacity))
            ? (long)region.Read64(RecorderLayout.Header.FunctionsOffset) + index * (long)RecorderLayout.Function.Size
            : null;

    /// <summary>The method a hooked function is, from its entry; null for one of no module the debugger knows, or no function.</summary>
    private RecordedMethod? FunctionOf(RecorderRegion region, uint index)
    {
        if (_ringFunctions.TryGetValue(index, out RecordedMethod? known))
        {
            return known;
        }
        if (FunctionEntry(region, index) is not long entry)
        {
            return null;
        }
        int token = (int)region.Read32(entry + RecorderLayout.Function.Token);
        ModuleInfo? module = PlannedModuleOf(region, entry);
        RecordedMethod? method = module is null ? null : MethodRecorded(module, token);
        _ringFunctions[index] = method;
        return method;
    }

    /// <summary>What a recording says of a method, read at its first call: its frames at its first and last visible lines.</summary>
    private RecordedMethod MethodRecorded(ModuleInfo module, int token)
    {
        if (_recordedMethods.TryGetValue((module, token), out RecordedMethod? method))
        {
            return method;
        }
        ModuleMetadataReader.CalledMethod? described = module.MetadataReader.DescribeCall(token);
        int named = module.MetadataReader.GetStateMachineKickoffMethodToken(token) ?? token;
        int code = module.MetadataReader.GetStateMachineMoveNextToken(token) ?? token;
        IReadOnlyList<ModuleMetadataReader.Point> points = module.MetadataReader.VisibleSequencePoints(code);
        FrameNamed place = GetMethodNamed(module, named, []);
        // A library's method marking a loop's turn, named by the type the turn is: Console.ReadLine, TextReader.ReadLine.
        Core.Words label = _turns.TryGetValue((module, token), out LoopTurns.Turn? turn) && described is not null
            ? Core.Words.Verbatim($"{LoopTurns.ShortName(turn)}.{MethodLabel(described)}") : LabelOf(described);
        StackFrameInfo Placed(ModuleMetadataReader.Point? point)
        {
            StackFrameInfo frame = new()
            {
                Id = 0,
                Name = place.Whole,
                NameWords = place.Words,
                ShortName = place.Short,
                Line = 0,
                EndLine = null,
                Column = 0,
                EndColumn = null,
                Source = null,
                IsOwn = module.IsOwn,
                IsResolved = module.MetadataReader.HasSymbols,
                DecompiledSourceInfo = null,
            };
            if (point is { } at)
            {
                Stands(frame, module, code, module.MetadataReader.Generations + 1, at.Offset);
            }
            return frame;
        }
        (IReadOnlyList<string> names, IReadOnlyList<RecordedType> types, RecordedType returned) = RecordedTypes.Of(module.MetadataReader, token);
        MetadataReader reader = module.MetadataReader.PeMetadataReader;
        bool closure = ModuleMetadataReader.IsClosure(reader, reader.GetMethodDefinition(MetadataTokens.MethodDefinitionHandle(token)).GetDeclaringType());
        method = new RecordedMethod(module, token, label, Placed(points.Count > 0 ? points[0] : null), Placed(points.Count > 0 ? points[^1] : null), names, types,
            returned, code, closure);
        _recordedMethods[(module, token)] = method;
        return method;
    }

    /// <summary>Keeps a call's moment: its values as copied, its caller's frame where its return address lies in the call it
    /// ran in, beside that call's moment.</summary>
    private void KeepCall(RecorderRegion region, RingRecord record, (ulong Position, uint Function)? parent, Context context, RecorderClock clock, uint collections)
    {
        if (FunctionOf(region, record.Function) is not { } method)
        {
            return;
        }
        // A call made straight from an async method's resumed run is made in that method's code, inside its call.
        int? parentMoment = parent is { } up ? _callMoments.TryGetValue(up.Position, out int moment) ? moment : null : context.Inside(record) ? context.Run?.Call : null;
        RecordedMethod? caller = parent is { } from ? FunctionOf(region, from.Function) : context.Inside(record) ? context.Run?.Kickoff : null;
        IReadOnlyList<StackFrameInfo> callers = caller is null ? [] : [CallSite(caller, record.Link) ?? Unplaced(caller.Place)];
        Capture capture = NewRecordingCapture(null, record.Thread);
        IReadOnlyList<RingValue> values = record.Values(region);
        List<VariableInfo> rows = RecordedRows(capture, method.Module, method.Names, method.Types, values, record.Collections == collections, whole: true);
        // A call of more values than its record keeps says so after those it keeps.
        int unkept = Math.Max(0, method.Names.Count - values.Count);
        if (method.InClosure && rows is [{ Name: "this" }, ..])
        {
            // The compiler's closure is none of the call's values.
            rows.RemoveAt(0);
        }
        int top = capture.Add(rows);
        int index = _momentsRecorded + 1;
        string args = string.Join(", ", [.. rows.SkipLast(unkept).Where(row => row.Name != "this").Select(row => Cut(row.Value)), .. unkept > 0 ? ["…"] : (string[])[]]);
        // The method's name and the program's values, as written.
        Core.Words said = method.Label.IsVerbatim && method.Label.Key.EndsWith("()", StringComparison.Ordinal) ? Core.Words.Verbatim($"{method.Label.Key[..^2]}({args})") : method.Label;
        Keep(new KeptMoment(new RecordedMoment(index, MomentKind.Call, (int)record.Thread, clock.At(record.Time), Framed(method.Place, 0), context.DepthOf(record.Depth), said),
            ThreadNameOf((int)record.Thread), callers, parentMoment, capture.Values, top, rows, capture.Said, context.FlowOf(record.Thread))
        {
            Share = record.Function,
            Copied = (method, values, record.Collections),
            Position = record.Position,
        });
        _callMoments[record.Position] = index;
    }

    /// <summary>Keeps a return's moment: the value returned beside its call's values, at the method's last line, in its run;
    /// none for a method that returns no value (a void method's, a constructor's), whose call alone is its moment, nor for an
    /// async method's, which its state machine's last run says.</summary>
    private void KeepReturn(RecorderRegion region, RingRecord record, RecorderClock clock, uint collections)
    {
        if (FunctionOf(region, record.Function) is not { Returned.Element: not CorElementType.END } method)
        {
            return;
        }
        // A loop's turn returning a task is a call of an async method as the person's are, its task no value of its own.
        if (_turns.ContainsKey((method.Module, method.Token)) && ReturnsTask(method))
        {
            return;
        }
        // An async method's task is no value of its own; an iterator's state machine is followed until its consumer runs it.
        if (method.Code != method.Token)
        {
            if (record.Values(region) is [{ Address: ulong machine and not 0 }, ..] && _callMoments.TryGetValue(record.Link, out int iterated))
            {
                _iterators[machine] = (iterated, Find(iterated) is { } started ? (started.Moment.Depth, started.Flow) : (record.Depth, (int)record.Thread), method);
            }
            return;
        }
        KeptMoment? called = _callMoments.TryGetValue(record.Link, out int call) ? Find(call) : null;
        Capture capture = NewRecordingCapture(called?.Values, record.Thread);
        Core.Words name = DebuggerWords.ReturnedRow(method.Label);
        IReadOnlyList<RingValue> values = record.Values(region);
        List<VariableInfo> returned = RecordedRows(capture, method.Module, [name.English], [method.Returned], values, record.Collections == collections);
        KeepReturned(method, record, called, capture, name, returned, called?.Moment.Depth ?? record.Depth, called?.Flow ?? (int)record.Thread, clock, values);
    }

    /// <summary>Keeps <paramref name="method"/>'s return as a moment at its last line, at <paramref name="depth"/> in the run
    /// <paramref name="flow"/>: its returned row (none for a value not kept) first, then its call's rows.</summary>
    private void KeepReturned(RecordedMethod method, RingRecord record, KeptMoment? called, Capture capture, Core.Words name, List<VariableInfo> returned, int depth, int flow,
        RecorderClock clock, IReadOnlyList<RingValue>? values = null)
    {
        NameRows(returned, 0, name);
        IReadOnlyList<VariableInfo> top = [.. returned, .. called?.TopRows ?? []];
        int topReference = capture.Add(top);
        Core.Words said = returned.Count > 0 ? DebuggerWords.MomentReturnedValue(method.Label, Cut(returned[0].Value)) : DebuggerWords.MomentReturned(method.Label);
        Keep(new KeptMoment(new RecordedMoment(_momentsRecorded + 1, MomentKind.Return, (int)record.Thread, clock.At(record.Time), Framed(method.End, 0), depth, said),
            ThreadNameOf((int)record.Thread), called?.Callers ?? [], called?.Parent, capture.Values, topReference, top, capture.Said, flow)
        {
            Share = record.Function,
            Copied = (method, values ?? [], record.Collections),
            Position = record.Position,
            Call = called?.Moment.Index,
        });
    }

    /// <summary>Whether a method returns a task: Task, ValueTask or either's generic.</summary>
    private static bool ReturnsTask(RecordedMethod method)
    {
        MetadataReader reader = method.Module.MetadataReader.PeMetadataReader;
        string? named = method.Returned.Type.Kind switch
        {
            HandleKind.TypeReference => MetadataTypeNames.Of(reader, (TypeReferenceHandle)method.Returned.Type),
            HandleKind.TypeDefinition => MetadataTypeNames.Of(reader, (TypeDefinitionHandle)method.Returned.Type),
            _ => null,
        };
        return named is "System.Threading.Tasks.Task" or "System.Threading.Tasks.Task`1" or "System.Threading.Tasks.ValueTask" or "System.Threading.Tasks.ValueTask`1";
    }

    /// <summary>A recorded caller's compiled code as last read, its start, size and IL map, and the frame each return address
    /// in it was called from (null for one outside it).</summary>
    private sealed record CompiledCaller(ulong Start, uint Size, COR_DEBUG_IL_TO_NATIVE_MAP[] Map, int Version)
    {
        public Dictionary<ulong, StackFrameInfo?> Sites { get; } = [];

        public bool Holds(ulong returnAddress) => returnAddress > Start && returnAddress <= Start + Size;
    }

    /// <summary>Each recorded caller's code as last read, by its method's module and token.</summary>
    private readonly Dictionary<(ModuleInfo Module, int Code), CompiledCaller?> _callers = [];

    /// <summary>The frame a call was made from, where its return address lies in the code its caller runs now: the caller's
    /// line there; null where the address is none or not in it (code between that is not the person's). The caller's code
    /// is read once, and again only for an address outside it, as it may have been compiled again since.</summary>
    private StackFrameInfo? CallSite(RecordedMethod caller, ulong returnAddress)
    {
        if (returnAddress == 0)
        {
            return null;
        }
        (ModuleInfo, int) key = (caller.Module, caller.Code);
        CompiledCaller? code = _callers.GetValueOrDefault(key);
        if (code is null || !code.Holds(returnAddress) && !code.Sites.ContainsKey(returnAddress))
        {
            CompiledCaller? now = CompiledCodeOf(caller);
            code = now is not null && code is not null && (now.Start, now.Size) == (code.Start, code.Size) ? code : now;
            _callers[key] = code;
            if (code is null)
            {
                return null;
            }
        }
        if (code.Sites.TryGetValue(returnAddress, out StackFrameInfo? known))
        {
            return known;
        }
        StackFrameInfo? site = Framed(caller.Place, 0);
        // The call ends just before the address it returns to.
        if (!code.Holds(returnAddress) || code.Map.Length == 0
            || !Stands(site, caller.Module, caller.Code, code.Version, CompiledOffsets.ILAt(code.Map, (uint)(returnAddress - code.Start - 1))))
        {
            site = null;
        }
        code.Sites[returnAddress] = site;
        return site;
    }

    /// <summary>A caller's frame where the line that made the call is not known (made through code no hook follows, whose
    /// frames the recorder could not read up to the caller's): its method, said so, at no line rather than its first.</summary>
    private static StackFrameInfo Unplaced(StackFrameInfo place)
    {
        StackFrameInfo frame = Framed(place, 0);
        Unplace(frame, DebuggerWords.FrameLineUnrecorded);
        return frame;
    }

    /// <summary>Has a frame stand at no line, its method saying why.</summary>
    private static void Unplace(StackFrameInfo frame, Func<Core.Words, Core.Words> why)
    {
        int module = frame.Name.IndexOf('!', StringComparison.Ordinal);
        Core.Words said = why(frame.NameWords ?? Core.Words.Verbatim(frame.Name[(module + 1)..]));
        (frame.Name, frame.NameWords) = ($"{frame.Name[..(module + 1)]}{said.English}", said);
        frame.ShortName = frame.ShortName is { } named ? why(named) : null;
        (frame.Source, frame.Line, frame.Column, frame.EndLine, frame.EndColumn, frame.At) = (null, 0, 0, null, null, null);
    }

    /// <summary>A recorded caller's compiled code as the runtime has it now; null where it has none or cannot say.</summary>
    private CompiledCaller? CompiledCodeOf(RecordedMethod caller)
    {
        try
        {
            if (caller.Module.Module.GetFunctionFromToken(caller.Code) is not { } function || function.TryGetNativeCode(out ICorDebugCode? code) is not Cor.S_OK || code is null
                || code.TryGetAddress(out CORDB_ADDRESS start) is not Cor.S_OK || code.TryGetSize(out uint size) is not Cor.S_OK
                || code.TryGetILToNativeMapping(0, out uint count, null) is not Cor.S_OK)
            {
                return null;
            }
            COR_DEBUG_IL_TO_NATIVE_MAP[] map = new COR_DEBUG_IL_TO_NATIVE_MAP[count];
            return count == 0 || code.TryGetILToNativeMapping(count, out count, map) is Cor.S_OK
                ? new CompiledCaller(start.Value, size, map[..(int)Math.Min(count, (uint)map.Length)], caller.Module.MetadataReader.Generations + 1) : null;
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke($"No call site read of {caller.Label.English}: {error.Message}");
            return null;
        }
    }

    /// <summary>A thread's name as every place names it, by its id; null for one gone.</summary>
    private Words? ThreadNameOf(int threadId) => _threads.GetValueOrDefault(threadId)?.Thread is { } thread ? ThreadNameOf(thread) : null;

    /// <summary>A recording's capture of values <paramref name="thread"/> held, its words its own, a record's numbers written
    /// in that thread's culture (<see cref="RecordedNumberFormat"/>), after <paramref name="seed"/>'s rows where it has some.</summary>
    private Capture NewRecordingCapture(IReadOnlyDictionary<int, IReadOnlyList<VariableInfo>>? seed, uint thread) =>
        new(RecordingRunsNoCode, DebuggerWords.RecordingLevels(RecordedLevels), RecordedValues, DebuggerWords.RecordingValues(RecordedValues), seed)
        {
            NumbersOf = () => RecordedNumberFormat(thread),
        };

    /// <summary>A method's label as a moment says it: a constructor by its type, a property's accessor by the property,
    /// a top-level program's entry point as Main, a lambda by the method it is written in.</summary>
    private static Core.Words LabelOf(ModuleMetadataReader.CalledMethod? method) => method?.Name switch
    {
        null => DebuggerWords.AMethod,
        ".ctor" or ".cctor" => Core.Words.Verbatim($"new {method.DeclaringType}()"),
        "<Main>$" => Core.Words.Verbatim("Main()"),
        _ => Core.Words.Verbatim(MethodLabel(method)),
    };

    private static string Cut(string value) => TextCuts.To(value, SaidValueLength);

    /// <summary>Keeps a moment, letting a tenth go while the recording keeps more than its bound: the oldest of the methods
    /// holding more than their share of the room (<see cref="RecordedShares"/>).</summary>
    private void Keep(KeptMoment kept)
    {
        // An event seen before an update is kept after it.
        SettleMoment(kept);
        _moments.Add(kept);
        _momentsRecorded++;
        if (_moments.Count > MostMoments)
        {
            bool[] stays = RecordedShares.Kept([.. _moments.Select(moment => moment.Share)], MostMoments - Math.Max(1, MostMoments / 10));
            int write = 0;
            for (int read = 0; read < _moments.Count; read++)
            {
                if (stays[read])
                {
                    _moments[write++] = _moments[read];
                }
            }
            _momentsDropped += _moments.Count - write;
            _moments.RemoveRange(write, _moments.Count - write);
        }
    }

    /// <summary>A kept moment by its number, null once let go.</summary>
    private KeptMoment? Find(int index) =>
        Sorted.FirstAtOrAfter(_moments.Count, _moments, static (moments, at) => moments[at].Moment.Index, index) is int at && at < _moments.Count
            && _moments[at].Moment.Index == index ? _moments[at] : null;

    /// <summary>A recorded frame as a past stop's frame <paramref name="id"/>, named as the live stop names its method.</summary>
    private static StackFrameInfo Framed(StackFrameInfo frame, int id)
    {
        Settle(frame);
        return new StackFrameInfo
        {
            Id = id,
            Name = frame.Name,
            NameWords = frame.NameWords,
            ShortName = frame.ShortName,
            At = frame.At,
            Line = frame.Line,
            EndLine = frame.EndLine,
            Column = frame.Column,
            EndColumn = frame.EndColumn,
            Source = frame.Source,
            IsOwn = frame.IsOwn,
            IsResolved = frame.IsResolved,
            DecompiledSourceInfo = frame.DecompiledSourceInfo,
        };
    }

    /// <summary>The recording's timeline of the run a stopped thread is in (<see cref="RunOf"/>; every run's where none is
    /// named), oldest first, with the depth the thread stands at.</summary>
    public RecordedTimeline Timeline(int? threadId)
    {
        ReadRecorded();
        (int Flow, int Depth)? run = threadId is int stopped ? RunOf(stopped) : null;
        return new(_records && _recorder is not null, [.. _moments.Where(kept => run is not { } only || kept.Flow == only.Flow).Select(kept => kept.Moment)], _momentsDropped,
            _momentsRecorded, MostMoments, _recorder?.RingSize ?? 0, run?.Depth ?? 0) { LeftOut = LeftOut(), Unrecorded = _recorder is null ? _unrecorded : null, Stopped = StoppedTime(),
                TellsLines = TellsLines };
    }

    /// <summary>What the program left unrecorded since it started, as its recorder counted: each method's calls past its limit,
    /// summed, naming the method that left out the most, the calls deeper than a thread's slot holds, and the methods it
    /// hooked none of, its function table full.</summary>
    private RecordedLeftOut LeftOut()
    {
        if (_recorder is not { } region || (region.State & RecorderLayout.States.Loaded) == 0)
        {
            return new(0, (int)_callsASecond, null, 0, 0);
        }
        long pastLimit = 0;
        (ulong Count, uint Index) most = (0, 0);
        for (uint index = 0; FunctionEntry(region, index) is long entry; index++)
        {
            ulong leftOut = region.Read64(entry + RecorderLayout.Function.LeftOut);
            pastLimit += (long)Math.Min(leftOut, long.MaxValue / 2);
            most = leftOut > most.Count ? (leftOut, index) : most;
        }
        string? mostLabel = most.Count > 0 && FunctionOf(region, most.Index) is { } method ? method.Label.English : null;
        return new(pastLimit, (int)region.Read32(RecorderLayout.Header.Limit), mostLabel, (long)Math.Min(region.Read64(RecorderLayout.Header.LeftOutDeep), long.MaxValue),
            (int)region.Read32(RecorderLayout.Header.FramesPerThread), region.Read32(RecorderLayout.Header.Unhooked), (int)region.Read32(RecorderLayout.Header.FunctionsCapacity));
    }

    /// <summary>A moment as a past stop: its method's frame where it stood, its values as they were, then the frames of the
    /// recorded calls it ran in, each where it made the next call; at <paramref name="line"/> of the call's lines (<see cref="Lines"/>)
    /// where one is given; null for one let go.</summary>
    public Snapshot? MomentAt(int index, int? line = null)
    {
        ReadRecorded();
        if (Find(index) is not { } kept)
        {
            return null;
        }
        Dictionary<int, IReadOnlyList<VariableInfo>> values = new(kept.Values);
        List<SnapshotFrame> frames = [new SnapshotFrame(Framed(kept.Moment.Place, 1), kept.Top)];
        if (line is int at && LinesOf(index) is { } lines && at >= 0 && at < lines.Lines.Count)
        {
            CallLine came = lines.Lines[at];
            frames = [new SnapshotFrame(Framed(PlaceOf(lines.Method, lines.Runs[came.Run].Lines[came.Line].Offset), 1), JoinedLine(lines, at, false, kept, values))];
        }
        (IReadOnlyList<StackFrameInfo> callers, int? parent, KeptMoment below) = (kept.Callers, kept.Parent, kept);
        for (int level = 0; level < 256 && callers.Count > 0; level++)
        {
            // The last frame a moment was called through is its recorded call's, which shows its arguments as at its call.
            KeptMoment? up = parent is int above ? Find(above) : null;
            for (int i = 0; i < callers.Count; i++)
            {
                bool recorded = up is not null && i == callers.Count - 1;
                // Its locals too, where the line it stands at was worked out.
                frames.Add(new SnapshotFrame(Framed(callers[i], frames.Count + 1), !recorded ? 0
                    : LinesOf(up!.Moment.Index) is { } around && LineHolding(around, below, callers[i].Line) is int stood ? JoinedLine(around, stood, true, up, values) : Joined(up, values)));
            }
            if (up is null)
            {
                break;
            }
            (callers, parent, below) = (up.Callers, up.Parent, up);
        }
        return new Snapshot(0, kept.Moment.ThreadId, kept.ThreadName, kept.Moment.At.Wall, TimeSpan.Zero, frames, values, [], kept.Cut);
    }

    /// <summary>The values of a call's line joined to <paramref name="values"/>, its rows' the reference given.</summary>
    private int JoinedLine(CallLines lines, int at, bool within, KeptMoment call, Dictionary<int, IReadOnlyList<VariableInfo>> values)
    {
        Capture capture = NewRecordingCapture(null, (uint)call.Moment.ThreadId);
        int top = capture.Add(LineRows(capture, lines, at, within));
        return Joined(capture.Values, top, values);
    }

    /// <summary>Another moment's values joined to <paramref name="values"/> under references after theirs, its top rows' the
    /// reference given.</summary>
    private static int Joined(KeptMoment other, Dictionary<int, IReadOnlyList<VariableInfo>> values) => Joined(other.Values, other.Top, values);

    private static int Joined(IReadOnlyDictionary<int, IReadOnlyList<VariableInfo>> others, int top, Dictionary<int, IReadOnlyList<VariableInfo>> values)
    {
        int by = values.Count == 0 ? 0 : values.Keys.Max();
        foreach ((int reference, IReadOnlyList<VariableInfo> rows) in others)
        {
            values[reference + by] = [.. rows.Select(row => new VariableInfo
            {
                Name = row.Name,
                NameWords = row.NameWords,
                EvaluateName = row.EvaluateName,
                DeclaringType = row.DeclaringType,
                Value = row.Value,
                Failure = row.Failure,
                Type = row.Type,
                VariablesReference = row.VariablesReference > 0 ? row.VariablesReference + by : row.VariablesReference,
                PresentationHint = row.PresentationHint,
                PassedOver = row.PassedOver,
                ImplicitOff = row.ImplicitOff,
                Mark = row.Mark,
            })];
        }
        return top + by;
    }

    /// <summary>The newest recorded call open on a thread now that <paramref name="frame"/> stands in or below, as its recorder's
    /// slot holds it, and whether it is the frame's own call; null for none. The calls open above the frame (those an exception
    /// caught there passes through, before its unwind closes them) are passed over, each matched to a frame above it on the
    /// thread's stack.</summary>
    private (RecorderSlots.OpenCall Call, bool Own)? OpenAt(ICorDebugThread thread, ICorDebugILFrame frame)
    {
        if (_recorder is not { } region || (region.State & RecorderLayout.States.Loaded) == 0)
        {
            return null;
        }
        IReadOnlyList<RecorderSlots.OpenCall> open = RecorderSlots.Open(region, (uint)thread.Id);
        int standing = open.Count - OpenAbove(region, open, thread, frame);
        bool own = standing > 0 && FunctionOf(region, open[standing - 1].Function) is { } method && method.Module == FindModule(frame.Function.Module)
            && method.Token == frame.Function.Token;
        int newest = own && open[standing - 1].Recorded ? standing - 1 : open.Take(standing - (own ? 1 : 0)).ToList().FindLastIndex(call => call.Recorded);
        return newest < 0 ? null : (open[newest], own && newest == standing - 1);
    }

    /// <summary>How many of a thread's open calls, the newest first, are of frames above <paramref name="frame"/> on its stack:
    /// each matched to the next such frame of its method, frames of methods the recording does not hook passed over.</summary>
    private int OpenAbove(RecorderRegion region, IReadOnlyList<RecorderSlots.OpenCall> open, ICorDebugThread thread, ICorDebugILFrame frame)
    {
        List<(ModuleInfo? Module, int Token)> above = [];
        try
        {
            if (RangeOf(frame) is not { } at)
            {
                return 0;
            }
            bool reached = false;
            foreach (ICorDebugFrame on in FramesOnStack(thread))
            {
                reached = RangeOf(on) == at;
                if (reached)
                {
                    break;
                }
                if (on is ICorDebugILFrame il)
                {
                    above.Add((FindModule(il.Function.Module), il.Function.Token));
                }
            }
            if (!reached)
            {
                return 0;
            }
        }
        catch (Exception error) when (Failures.OfRuntime(error))
        {
            _logger?.Invoke(string.Create(CultureInfo.InvariantCulture, $"Recording: the frames above a moment's on thread {thread.Id} were not read: {error.Message}"));
            return 0;
        }
        int matched = 0;
        int next = 0;
        for (int i = open.Count - 1; i >= 0; i--)
        {
            RecordedMethod? method = FunctionOf(region, open[i].Function);
            int found = method is null ? -1 : above.FindIndex(next, frameOf => frameOf.Module == method.Module && frameOf.Token == method.Token);
            if (found < 0)
            {
                break;
            }
            next = found + 1;
            matched++;
        }
        return matched;
    }

    /// <summary>Lets go of the recorder's region as the session ends.</summary>
    private void LetGoOfRecorder()
    {
        _recorder?.Dispose();
        _recorder = null;
    }
}
