using System.Globalization;
using Passenger.App.Debugging;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Workspace;

namespace Passenger.App.Godot;

/// <summary>A Godot game's GDScript debugger: a debug adapter inside the IDE speaking Passenger's protocol to its session (over
/// an <see cref="InProcessEnd"/>) and Godot's remote debug protocol to the game, over the game's one connection
/// (<see cref="GodotGame"/>), so the Debug window, Variables, the gutter and agents' debug tools show a GDScript stop as they
/// show any. Godot sets breakpoints by file and line and stops at script errors; their conditions, hit counts and messages
/// are read here at each hit, as every debugger reads them (<see cref="BreakpointHits"/>), the game let go on where they
/// say. An evaluation runs where Godot's own does, in a frame of a script's instance, and Set Value sets a member or property
/// of an object the game has. Beside a game's C# it attaches to the game Debug started; for a game of GDScript alone it
/// launches the game itself, its output the session's. Requests run on the UI thread, where the game's messages are heard.</summary>
public sealed class GodotScriptAdapter : InProcessAdapter
{
    /// <summary>The exception filter GDScript Errors is sent as.</summary>
    public const string ErrorsFilter = "gdscript-errors";

    /// <summary>What a stop at a script's error is called to the debugger's client, which names it in its own words.</summary>
    [VerbatimWords("a debug adapter's id of an exception, told apart by it")]
    public const string ScriptError = "GDScript error";

    /// <summary>Why a frame of a static function, or a pause outside every script, evaluates nothing.</summary>
    public static Words NoInstance => DebuggerWords.GodotNoInstance;

    /// <summary>Why steps are refused at a script error.</summary>
    public static Words NoStepFromError => DebuggerWords.NoStepFromError;

    /// <summary>Why a frame's local cannot be set.</summary>
    public static Words NoLocalSet => DebuggerWords.GodotSetsNoLocal;

    /// <summary>Why a value inside another (an element, a component) cannot be set alone.</summary>
    public static Words NoPartSet => DebuggerWords.GodotSetsWhole;

    private readonly GodotGame game;

    /// <summary>What ends the game a Stop of this session ends: the session's beside it, or, for a game this adapter launched,
    /// null, the game's process ended here.</summary>
    private readonly Func<Task>? terminate;

    /// <summary>Whether its session starts a program in a tab of the Terminal window when asked (runInTerminal).</summary>
    private bool runsInTerminal;

    /// <summary>What each row a person may set names, by its expression: the object it is of and the property, for this stop.</summary>
    private readonly Dictionary<string, (ulong Owner, string Property)> settable = new(StringComparer.Ordinal);

    /// <summary>One question of the game's at a time: its answers come by name, in the order asked.</summary>
    private readonly SemaphoreSlim asking = new(1, 1);

    /// <summary>The breakpoints wanted in each file, by its <c>res://</c> path.</summary>
    private readonly Dictionary<string, List<AskedLine>> wanted = new(StringComparer.Ordinal);

    /// <summary>The breakpoints the game has, by file and line.</summary>
    private readonly HashSet<(string Resource, int Line)> inGame;

    private AskedErrors? errors;
    private int lastId;
    private bool configured;
    private GodotBreak? stop;
    private int generation;
    private IReadOnlyList<GodotScriptFrame>? frames;
    private readonly Dictionary<int, IReadOnlyList<GodotScriptVariable>> variables = [];
    private Going going;
    private bool letGo;

    private TaskCompletionSource<IReadOnlyList<GodotScriptFrame>>? stackAsked;
    private TaskCompletionSource<IReadOnlyList<GodotScriptVariable>>? variablesAsked;
    private List<GodotScriptVariable>? variablesHeard;
    private int variablesExpected;
    private TaskCompletionSource<GodotScriptVariable>? evaluationAsked;

    /// <summary>The errors of the evaluation under way, which the game raises after its answer and before it reads the next
    /// message: taken from its answer (<see cref="claiming"/>) to the stack asked for with it, so no other message's is taken.</summary>
    private List<GodotError>? evaluationErrors;

    /// <summary>Whether the evaluation under way has answered and the stack asked for with it has yet to come.</summary>
    private bool claiming;

    private enum Going
    {
        None,
        Stepping,
        Pausing,
    }

    /// <summary>GDScript Errors as asked for, with its hits so far: a breakpoint of every script error.</summary>
    private sealed class AskedErrors(DapExceptionFilterOptions request) : IHitBreakpoint
    {
        public int Id => 0;

        public DapExceptionFilterOptions Request { get; } = request;

        public string? Condition => Request.Condition;

        public string? HitCondition => Request.HitCondition;

        public string? LogMessage => Request.LogMessage;

        public bool Suspend => Request.Suspend ?? true;

        public int HitCount { get; set; }

        public Words? Message { get; set; }
    }

    /// <summary>The adapter of a game over <paramref name="end"/>; <paramref name="terminate"/> ends the game, as a Stop of
    /// this session asks; null where the session launches the game itself, which this adapter then ends.</summary>
    public GodotScriptAdapter(GodotGame game, InProcessEnd end, Func<Task>? terminate) : base(end)
    {
        this.game = game;
        this.terminate = terminate;
        inGame = [.. game.StartBreakpoints];
        Register();
    }

    protected override Words StopGone => DebuggerWords.GameStopGone;

    protected override Words NoInput => DebuggerWords.GameReadsNoInput(game.Name);

    protected override Words InputEnded(Words why) => DebuggerWords.GameTakesNoMoreInput(game.Name, why);

    /// <summary>Whether a file is a GDScript file, whose breakpoints this adapter takes.</summary>
    public static bool Takes(string path) => Languages.Language.ForPath(path) == Languages.Language.GDScript;

    private static Task<T> OnUi<T>(Func<Task<T>> work) => UiThread.InvokeAsync(work);

    /// <summary>What it answers the session's initialize with.</summary>
    private static DapCapabilities Answered => Capabilities(DebuggerWords.GodotWatchesNoData) with
    {
        SupportsExceptionFilterOptions = true,
        SupportsSetExpression = true,
        ExceptionBreakpointFilters = [new DapExceptionFilter(ErrorsFilter, "GDScript errors", Default: true, SupportsCondition: true)],
    };

    private void Register()
    {
        Connection.Handle<InitializeArguments, DapCapabilities>(DapCommands.Initialize, arguments =>
        {
            runsInTerminal = arguments.SupportsRunInTerminalRequest == true;
            return Task.FromResult(Answered);
        }, then: () => Tell(DapEvents.Initialized, null));
        Connection.Handle<AttachArguments>(DapCommands.Attach, _ => OnUi(AttachAsync));
        Connection.Handle<LaunchArguments>(DapCommands.Launch, arguments => OnUi(() => LaunchAsync(arguments)));
        Connection.Handle<InputArguments>(DapCommands.Input, arguments => OnUi(() => InputAsync(arguments)));
        Connection.Handle<SetExpressionArguments, SetExpressionResponse>(DapCommands.SetExpression, arguments => OnUi(() => SetAsync(arguments)));
        Connection.Handle<DapEmpty>(DapCommands.ConfigurationDone, _ => OnUi(ConfiguredAsync));
        Connection.Handle<SetBreakpointsArguments, SetBreakpointsResponse>(DapCommands.SetBreakpoints, arguments => OnUi(() => SetBreakpointsAsync(arguments)));
        Connection.Handle<SetExceptionBreakpointsArguments, SetExceptionBreakpointsResponse>(DapCommands.SetExceptionBreakpoints,
            arguments => OnUi(() => SetErrorsAsync(arguments)));
        Connection.Handle<DapEmpty, ThreadsResponse>(DapCommands.Threads, _ => OnUi(() => Task.FromResult(Threads())));
        Connection.Handle<StackTraceArguments, StackTraceResponse>(DapCommands.StackTrace, arguments => OnUi(() => StackTraceAsync(arguments)));
        Connection.Handle<ScopesArguments, ScopesResponse>(DapCommands.Scopes, arguments => OnUi(() => ScopesAsync(arguments.FrameId)));
        Connection.Handle<VariablesArguments, VariablesResponse>(DapCommands.Variables, arguments => OnUi(() => VariablesAsync(arguments.VariablesReference)));
        Connection.Handle<EvaluateArguments, EvaluateResponse>(DapCommands.Evaluate, arguments => OnUi(() => EvaluateAsync(arguments)));
        Connection.Handle<ThreadArguments, ExceptionInfoResponse>(DapCommands.ExceptionInfo, _ => OnUi(() => Task.FromResult(ExceptionInfo())));
        Connection.Handle<ThreadArguments>(DapCommands.Continue, _ => OnUi(() => ResumeAsync(DapCommands.Continue, GodotWords.Continue, Going.None)));
        Connection.Handle<ThreadArguments>(DapCommands.Next, _ => OnUi(() => ResumeAsync(DapCommands.Next, GodotWords.Next, Going.Stepping)));
        Connection.Handle<StepInArguments>(DapCommands.StepIn, _ => OnUi(() => ResumeAsync(DapCommands.StepIn, GodotWords.Step, Going.Stepping)));
        Connection.Handle<ThreadArguments>(DapCommands.StepOut, _ => OnUi(() => ResumeAsync(DapCommands.StepOut, GodotWords.Out, Going.Stepping)));
        Connection.Handle<ThreadArguments>(DapCommands.Pause, _ => OnUi(PauseAsync));
        Connection.Handle<DisconnectArguments>(DapCommands.Disconnect, arguments => OnUi(() => DisconnectAsync(arguments)), then: Ended, evenIfFailed: true);
    }

    /// <summary>Takes the game's debugging over once it has connected: its stops come here from then on.</summary>
    private async Task<bool> AttachAsync()
    {
        TaskCompletionSource connected = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void Changed(object? sender, EventArgs e)
        {
            if (game.State != LiveTree.LiveAppState.Waiting)
            {
                connected.TrySetResult();
            }
        }
        game.StateChanged += Changed;
        try
        {
            Changed(null, EventArgs.Empty);
            await connected.Task.WaitAsync(Waits.Of(TimeSpan.FromSeconds(60)));
        }
        catch (TimeoutException)
        {
            throw new DapException(DapCommands.Attach, DebuggerWords.GameNotConnected(game.Name));
        }
        finally
        {
            game.StateChanged -= Changed;
        }
        if (game.State != LiveTree.LiveAppState.Connected)
        {
            throw new DapException(DapCommands.Attach, DebuggerWords.GameEndedBeforeDebugger(game.Name));
        }
        game.Scripts = this;
        if (game.ProcessId is int id)
        {
            Tell(DapEvents.Process, new ProcessEvent(game.Name, id, IsLocalProcess: true, StartMethod: DapCommands.Attach));
        }
        return true;
    }

    /// <summary>Launches a game of GDScript alone, as the plan its session was given says: its output and errors told to the
    /// session as they come, its end once both are read, and the game ended with the session however that ends. Answered
    /// once the game has connected, from which its stops come here.</summary>
    private async Task<bool> LaunchAsync(LaunchArguments arguments)
    {
        string program = arguments.Program ?? throw new DapException(DapCommands.Launch, DebuggerWords.NoProgramToLaunch);
        if (arguments.Console == ConsoleKinds.IntegratedTerminal && runsInTerminal)
        {
            return await LaunchInTerminalAsync(program, arguments);
        }
        System.Diagnostics.ProcessStartInfo start = ChildProcesses.Command(program, arguments.Args ?? [], arguments.Cwd, arguments.Env);
        start.RedirectStandardOutput = true;
        start.RedirectStandardError = true;
        start.RedirectStandardInput = true;
        ChildEncoding.ForTyping(start);
        if (arguments.Unseen == true)
        {
            ChildProcesses.OnDesktopOfItsOwn(start, $"{game.Name} is an agent's game, drawn where no one sees it for its frames");
        }
        Tell(DapEvents.Output, new OutputEvent($"{ChildProcesses.Shown(start)}\n", DapOutputCategories.Console));
        System.Diagnostics.Process process;
        try
        {
            process = await ChildProcesses.StartAsync(start);
        }
        catch (Exception error) when (ChildFailures.Of(error))
        {
            throw new DapException(DapCommands.Launch, DebuggerWords.CouldNotStart(Path.GetFileName(start.FileName), DebuggerException.Of(error)));
        }
        Launched = process;
        // For the game's life: no wait for the IDE to be quiet waits out a game that runs until it is stopped.
        Task told = Task.WhenAll(BackgroundWork.Unheld(() => TellAsync(ChildProcesses.Output(process), DapOutputCategories.Stdout)),
            BackgroundWork.Unheld(() => TellAsync(ChildProcesses.Errors(process), DapOutputCategories.Stderr)));
        IdeErrors.Observe(BackgroundWork.Unheld(() => EndedAsync(process, told)));
        IdeErrors.Observe(BackgroundWork.Unheld(async () =>
        {
            await End.Exited;
            ChildProcesses.Kill(process);
        }));
        return await AttachAsync();
    }

    /// <summary>Has the session start the game in a tab of the Terminal window, which reads its keys and shows what it writes
    /// (<see cref="Run.GodotConsole"/>), and ends it there with a Stop; its end is its connection's. Answered once the game
    /// has connected.</summary>
    private async Task<bool> LaunchInTerminalAsync(string program, LaunchArguments arguments)
    {
        try
        {
            await Connection.RequestAsync<RunInTerminalResponse>(DapCommands.RunInTerminal,
                new RunInTerminalArguments(RunInTerminalKinds.Integrated, game.Name, arguments.Cwd, [program, .. arguments.Args ?? []], arguments.Env));
        }
        catch (DapException refused)
        {
            throw new DapException(DapCommands.Launch, DebuggerWords.GameNotStartedInTerminal(game.Name, refused.Why));
        }
        return await AttachAsync();
    }

    /// <summary>What the game writes on one stream, told to the session as it comes, to the stream's end.</summary>
    private async Task TellAsync(TextReader stream, string category)
    {
        using (stream)
        {
            char[] buffer = new char[4096];
            while (true)
            {
                int read;
                try
                {
                    read = await stream.ReadAsync(buffer.AsMemory(), CancellationToken.None);
                }
                catch (IOException)
                {
                    // A pipe broken as the game was killed: the stream has ended all the same.
                    read = 0;
                }
                if (read == 0)
                {
                    return;
                }
                Tell(DapEvents.Output, new OutputEvent(new string(buffer, 0, read), category));
            }
        }
    }

    /// <summary>The game launched has ended, what it wrote told: its exit code, then the session's end.</summary>
    private async Task EndedAsync(System.Diagnostics.Process process, Task told)
    {
        await process.WaitForExitAsync();
        await Task.WhenAny(told, Task.Delay(TimeSpan.FromSeconds(2)));
        Tell(DapEvents.Exited, new ExitedEvent(process.ExitCode));
        Tell(DapEvents.Terminated, new TerminatedEvent());
    }

    /// <summary>The session has sent its breakpoints: a stop the game made before (a breakpoint in what runs first) is told now.</summary>
    private Task<bool> ConfiguredAsync()
    {
        configured = true;
        if ((game.TakeHeldBreak() ?? early) is { } held)
        {
            early = null;
            IdeErrors.Observe(OnBreakAsync(held));
        }
        return Task.FromResult(true);
    }

    /// <summary>A stop the game made after the attach but before the session's breakpoints came, told once they have.</summary>
    private GodotBreak? early;

    private async Task<SetBreakpointsResponse> SetBreakpointsAsync(SetBreakpointsArguments arguments)
    {
        IReadOnlyList<DapSourceBreakpoint> asked = arguments.Breakpoints ?? [];
        string? path = arguments.Source.Path;
        string? resource = path is null ? null : Passenger.Workspace.GodotResPaths.Of(game.Folder, path);
        if (resource is null)
        {
            Words why = DebuggerWords.NotInGodotProject(game.Folder);
            return new SetBreakpointsResponse([.. asked.Select(_ => new DapBreakpoint { Verified = false, Reason = BreakpointReasons.Failed, MessageWords = why })]);
        }
        string text = await BackgroundWork.Run(() => File.Exists(path) ? File.ReadAllText(path!) : string.Empty);
        List<DapSourceBreakpoint> lines = [.. asked.Where(b => Refused(b) is null && GodotScriptBreakpoints.IsCodeLine(text, b.Line))];
        (AskedLine? Kept, int Hits)[] matched = BreakpointHits.Reconcile(lines, wanted.GetValueOrDefault(resource) ?? [], w => w.Request,
            static (was, now) => was.Line == now.Line, out _);
        List<DapBreakpoint> said = [];
        List<AskedLine> taken = [];
        int next = 0;
        foreach (DapSourceBreakpoint breakpoint in asked)
        {
            if (Refused(breakpoint) is { } refused)
            {
                said.Add(refused);
                continue;
            }
            if (!GodotScriptBreakpoints.IsCodeLine(text, breakpoint.Line))
            {
                said.Add(new DapBreakpoint { Verified = false, Reason = BreakpointReasons.Failed, Line = breakpoint.Line,
                    MessageWords = DebuggerWords.NoScriptCode(breakpoint.Line.ToString(System.Globalization.CultureInfo.InvariantCulture)) });
                continue;
            }
            (AskedLine? kept, int hits) = matched[next++];
            AskedLine now = kept ?? new AskedLine(++lastId, breakpoint) { HitCount = hits };
            taken.Add(now);
            said.Add(new DapBreakpoint { Id = now.Id, Verified = true, Line = breakpoint.Line, Source = arguments.Source });
        }
        wanted[resource] = taken;
        HashSet<int> stopping = [.. taken.Select(w => w.Request.Line)];
        foreach ((string file, int line) in inGame.Where(b => b.Resource == resource && !stopping.Contains(b.Line)).ToList())
        {
            inGame.Remove((file, line));
            await SendAsync(GodotWords.Breakpoint, file, (long)line, false);
        }
        foreach (int line in stopping.Where(l => !inGame.Contains((resource, l))))
        {
            inGame.Add((resource, line));
            await SendAsync(GodotWords.Breakpoint, resource, (long)line, true);
        }
        return new SetBreakpointsResponse(said);
    }

    private async Task<SetExceptionBreakpointsResponse> SetErrorsAsync(SetExceptionBreakpointsArguments arguments)
    {
        bool on = arguments.Filters?.Contains(ErrorsFilter) == true;
        DapExceptionFilterOptions? options = arguments.FilterOptions?.FirstOrDefault(f => f.FilterId == ErrorsFilter);
        Words? unreadHits = BreakpointHits.Unreadable(options?.HitCondition);
        Words? misread = DisplayFormat.Misread(options?.LogMessage);
        Words? problem = unreadHits ?? misread;
        // A hit count it cannot read or a message it would misread is said, the errors stopping as if it were not written.
        DapExceptionFilterOptions asked = problem is null ? options ?? new DapExceptionFilterOptions(ErrorsFilter)
            : options! with { HitCondition = unreadHits is null ? options.HitCondition : null, LogMessage = misread is null ? options.LogMessage : null };
        (AskedErrors? Kept, int Hits)[] matched = BreakpointHits.Reconcile<AskedErrors, DapExceptionFilterOptions>([asked], errors is { } before ? [before] : [], e => e.Request,
            static (_, _) => true, out _);
        errors = on ? matched[0].Kept ?? new AskedErrors(asked) { HitCount = matched[0].Hits } : null;
        await SendAsync(GodotWords.IgnoreErrorBreaks, !on);
        return new SetExceptionBreakpointsResponse(on ? [new DapBreakpoint { Verified = problem is null, Reason = problem is null ? null : BreakpointReasons.Failed, MessageWords = problem }] : []);
    }

    private ThreadsResponse Threads() =>
        new([DapThread.Named((int)GodotMessage.MainThread, ThreadWords.Main) with { IsMain = true },
            .. stop is { Thread: not GodotMessage.MainThread } stopped
                ? [DapThread.Named((int)stopped.Thread, ThreadWords.Numbered(Words.Verbatim(stopped.Thread.ToString(System.Globalization.CultureInfo.InvariantCulture))).Capitalized())]
                : (DapThread[])[]]);

    private async Task<StackTraceResponse> StackTraceAsync(StackTraceArguments arguments)
    {
        if (stop is not { HasStack: true } stopped || arguments.ThreadId != stopped.Thread)
        {
            return new StackTraceResponse([]);
        }
        IReadOnlyList<GodotScriptFrame> stack = await FramesAsync();
        return new StackTraceResponse([.. stack.Select((f, level) => GodotFrame.DebuggerFrame(f.File, f.Function, f.Line, game.PathOf(f.File)) with { Id = FrameId(level) })]);
    }

    /// <summary>A frame's id at this stop: its level, and the stop it is of, so a frame of a stop gone is told apart.</summary>
    private int FrameId(int level) => (generation % 0x10000 * 0x1000) + level + 1;

    /// <summary>The level of a frame this stop gave, or a refusal for one of a stop gone.</summary>
    private int Level(int frameId, string command)
    {
        int level = (frameId & 0xFFF) - 1;
        return frameId >> 12 == generation % 0x10000 && level >= 0 && frames is { } stack && level < stack.Count ? level
            : throw new DapException(command, DebuggerWords.GameFrameGone);
    }

    private async Task<ScopesResponse> ScopesAsync(int frameId)
    {
        int level = Level(frameId, DapCommands.Scopes);
        IReadOnlyList<GodotScriptVariable> all = await VariablesOfAsync(level);
        List<DapVariable> rows = [.. all.Where(v => v.Scope == GodotScope.Local).Select(v => Row(v.Name, v.Name, v.Value, v.Type, v.Hint) with { Unsettable = NoLocalSet })];
        if (all.FirstOrDefault(v => v.Scope == GodotScope.Member && v.Name == "self") is { } self)
        {
            List<GodotScriptVariable> members = [.. all.Where(v => v.Scope == GodotScope.Member && v.Name != "self")];
            rows.Add(new DapVariable
            {
                Name = "self",
                Value = self.Shown,
                Type = self.TypeName,
                EvaluateName = "self",
                VariablesReference = Reference(() => SelfAsync(members, self)),
                Unsettable = DebuggerWords.SelfNotSettable,
            });
        }
        List<GodotScriptVariable> globals = [.. all.Where(v => v.Scope == GodotScope.Global)];
        if (globals.Count > 0)
        {
            rows.Add(new DapVariable
            {
                NameWords = DebuggerWords.GlobalsRow,
                ValueWords = DebuggerWords.Autoloads(globals.Count),
                VariablesReference = Reference(() => Task.FromResult<IReadOnlyList<DapVariable>>([.. globals.Select(v => Row(v.Name, v.Name, v.Value, v.Type, v.Hint)
                    with { Unsettable = DebuggerWords.AutoloadNotSettable })])),
                PresentationHint = new DapPresentationHint(Kind: PresentationHintKinds.Virtual),
            });
        }
        return new ScopesResponse([new DapScope("Locals", Reference(() => Task.FromResult<IReadOnlyList<DapVariable>>(rows)), false)]);
    }

    /// <summary>What <c>self</c> holds: the script's members as the frame sees them, then the object's properties as the game
    /// has them, by the class each comes from.</summary>
    private async Task<IReadOnlyList<DapVariable>> SelfAsync(IReadOnlyList<GodotScriptVariable> members, GodotScriptVariable self)
    {
        ulong? owner = (self.Value as GodotObjectId)?.Id;
        List<DapVariable> rows = [.. members.Select(m => Settable(Row(m.Name, $"self.{m.Name}", m.Value, m.Type, m.Hint), owner, m.Name, null))];
        if (owner is { } id)
        {
            rows.AddRange(await PropertiesAsync(id, "self", script: false));
        }
        return rows;
    }

    /// <summary>A row Set Value sets as a property of an object (<paramref name="owner"/>, null where it is unknown), unless
    /// <paramref name="why"/> says why not.</summary>
    private DapVariable Settable(DapVariable row, ulong? owner, string property, Words? why)
    {
        if (why is null && owner is { } id && row.EvaluateName is { } expression)
        {
            settable[expression] = (id, property);
            return row;
        }
        return row with { Unsettable = why ?? DebuggerWords.NoOwnerToSet };
    }

    /// <summary>An object's properties, each class's under its name; with <paramref name="script"/>, its script's members among
    /// them too.</summary>
    private async Task<IReadOnlyList<DapVariable>> PropertiesAsync(ulong id, string? expression, bool script = true)
    {
        GodotObjectState state;
        try
        {
            state = await game.InspectAsync(id);
        }
        catch (LiveTree.LiveAppException unread)
        {
            return [new DapVariable { NameWords = DebuggerWords.ErrorRow, Value = unread.Message }];
        }
        List<DapVariable> rows = [];
        foreach (IGrouping<string, GodotProperty> category in state.Properties.Where(p => script || (p.Usage & ScriptVariable) == 0).GroupBy(p => p.Category))
        {
            List<GodotProperty> properties = [.. category];
            rows.Add(new DapVariable
            {
                Name = category.Key.Length > 0 ? category.Key : state.Class,
                ValueWords = DebuggerWords.Properties(properties.Count),
                PresentationHint = new DapPresentationHint(Kind: PresentationHintKinds.Virtual),
                VariablesReference = Reference(() => Task.FromResult<IReadOnlyList<DapVariable>>(
                    [.. properties.Select(p => Settable(Row(p.Name, $"{expression ?? $"instance_from_id({id})"}.{p.Name}", p.Value, p.Type, p.Value is GodotObjectId ? p.HintString : string.Empty),
                        id, p.Name, p.Settable ? null : (p.Usage & ReadOnlyUsage) != 0 ? DebuggerWords.ReadOnlyPropertyUnset(p.Name, Words.Named(p.Type)) : DebuggerWords.PropertyUnset(p.Name, Words.Named(p.Type))))])),
            });
        }
        return rows;
    }

    /// <summary>The usage flag of a property a script declares.</summary>
    private const long ScriptVariable = 1 << 12;

    /// <summary>The usage flag of a property Godot's inspector shows read-only.</summary>
    private const long ReadOnlyUsage = 1 << 28;

    /// <summary>A variable's row: its value shown, its type, and what it holds behind a reference, a long array's or
    /// dictionary's in ranges.</summary>
    private DapVariable Row(string name, string? expression, object? value, GodotType type, string hint)
    {
        int reference = value switch
        {
            GodotObjectId id => Reference(() => PropertiesAsync(id.Id, expression)),
            _ when GodotScriptValues.Inside(value, expression) is { Count: > 0 } held => Reference(() => Task.FromResult(InRanges(0, held.Count,
                at => at.ToString(CultureInfo.InvariantCulture),
                at => Row(held[at].Name, held[at].Expression, held[at].Value, GodotVariant.TypeOf(held[at].Value), string.Empty) with { Unsettable = NoPartSet }))),
            _ => 0,
        };
        return new DapVariable
        {
            Name = name,
            Value = GodotScriptValues.Shown(value, hint),
            ValueWords = value is byte[] bytes ? Sizes.Words(bytes.Length) : null,
            Type = GodotScriptValues.TypeName(type, hint),
            EvaluateName = expression,
            VariablesReference = reference,
        };
    }

    /// <summary>Set Value: the member or property a row names takes the value typed, read as every typed Godot value is
    /// (<see cref="GodotVariant.ReadAsync"/>: as its type's value is shown, else as GDScript in the frame), set in the game
    /// through <c>scene:set_object_property</c>, then read back; a value Godot would not take for it is said, the old one kept.</summary>
    private async Task<SetExpressionResponse> SetAsync(SetExpressionArguments arguments)
    {
        if (stop is null)
        {
            throw new DapException(DapCommands.SetExpression, DebuggerWords.GameRunningNoSet);
        }
        if (!settable.TryGetValue(arguments.Expression, out (ulong Owner, string Property) target))
        {
            throw new DapException(DapCommands.SetExpression, DebuggerWords.GameNoMember(arguments.Expression));
        }
        int level = arguments.FrameId is int frameId ? Level(frameId, DapCommands.SetExpression) : 0;
        (object? before, GodotType type) = await ReadBackAsync(target, level);
        (object? value, Words? wanted) = await GodotVariant.ReadAsync(type, arguments.Value, async text =>
        {
            try
            {
                return ((await ReadAsync(text, level)).Value, null);
            }
            catch (DapException unread)
            {
                return (null, unread.Reason);
            }
        });
        if (wanted is not null)
        {
            throw new DapException(DapCommands.SetExpression, DebuggerWords.GameValueUnread(arguments.Value, target.Property, wanted));
        }
        if (value is GodotObjectId or GodotObject)
        {
            throw new DapException(DapCommands.SetExpression, DebuggerWords.GodotSetsNoObject);
        }
        try
        {
            await game.SetPropertyAsync(target.Owner, target.Property, value);
        }
        catch (LiveTree.LiveAppException lost)
        {
            throw new DapException(DapCommands.SetExpression, lost.Why);
        }
        variables.Clear();
        (object? after, GodotType now) = await ReadBackAsync(target, level);
        string shown = GodotScriptValues.Shown(after);
        if (shown == GodotScriptValues.Shown(before) && GodotScriptValues.Shown(value) != shown)
        {
            throw new DapException(DapCommands.SetExpression, DebuggerWords.GodotKeptValue(target.Property, shown, GodotScriptValues.TypeName(GodotVariant.TypeOf(value)),
                GodotScriptValues.Shown(value)));
        }
        return new SetExpressionResponse { Value = shown, Type = GodotScriptValues.TypeName(now) };
    }

    /// <summary>A target's value as the game has it now, and its type: a member of the frame's object from the frame's values,
    /// any other property from its object's.</summary>
    private async Task<(object? Value, GodotType Type)> ReadBackAsync((ulong Owner, string Property) target, int level)
    {
        IReadOnlyList<GodotScriptVariable> all = await VariablesOfAsync(level);
        if (all.FirstOrDefault(v => v.Scope == GodotScope.Member && v.Name == "self")?.Value is GodotObjectId self && self.Id == target.Owner
            && all.FirstOrDefault(v => v.Scope == GodotScope.Member && v.Name == target.Property) is { } member)
        {
            return (member.Value, member.Type);
        }
        try
        {
            GodotObjectState state = await game.InspectAsync(target.Owner);
            return state.Properties.FirstOrDefault(p => p.Name == target.Property) is { } property ? (property.Value, property.Type)
                : throw new DapException(DapCommands.SetExpression, DebuggerWords.PropertyGone(target.Property));
        }
        catch (LiveTree.LiveAppException unread)
        {
            throw new DapException(DapCommands.SetExpression, unread.Why);
        }
    }

    private async Task<EvaluateResponse> EvaluateAsync(EvaluateArguments arguments)
    {
        if (stop is not { } stopped)
        {
            throw new DapException(DapCommands.Evaluate, DebuggerWords.GameRunningNoRead);
        }
        if (!stopped.HasStack)
        {
            throw new DapException(DapCommands.Evaluate, DebuggerWords.GamePausedOutsideScripts);
        }
        if (frames is null)
        {
            await FramesAsync();
        }
        int level = arguments.FrameId is int frameId ? Level(frameId, DapCommands.Evaluate) : 0;
        GodotScriptVariable answer = await ReadAsync(arguments.Expression, level);
        return new EvaluateResponse
        {
            Result = answer.Shown,
            Type = answer.TypeName,
            VariablesReference = Row(answer.Name, arguments.Expression, answer.Value, answer.Type, answer.Hint).VariablesReference,
        };
    }

    /// <summary>An expression's value in a frame of the stop; its failure (a parse error, a call that fails) throws what Godot
    /// said. Refused in a frame with no instance, where Godot's evaluation would let the game go on.</summary>
    private async Task<GodotScriptVariable> ReadAsync(string expression, int level)
    {
        if (!(await VariablesOfAsync(level)).Any(v => v.Scope == GodotScope.Member && v.Name == "self"))
        {
            throw new DapException(DapCommands.Evaluate, NoInstance);
        }
        GodotBreak stopped = stop ?? throw new DapException(DapCommands.Evaluate, DebuggerWords.GameWentOn);
        await asking.WaitAsync();
        List<GodotError> raised = [];
        try
        {
            evaluationAsked = Question<GodotScriptVariable>();
            stackAsked = Question<IReadOnlyList<GodotScriptFrame>>();
            evaluationErrors = raised;
            Task<GodotScriptVariable> answered = evaluationAsked.Task;
            Task<IReadOnlyList<GodotScriptFrame>> fenced = stackAsked.Task;
            // Its errors are written out before the game reads its next question, whose answer comes after them.
            await game.SendTogetherAsync(stopped.Thread, [(GodotWords.Evaluate, [expression, (long)level]), (GodotWords.GetStackDump, [])]);
            GodotScriptVariable answer = await Answer(answered, DebuggerWords.WithExpressionValue);
            await Answer(fenced, DebuggerWords.WithItsStack);
            return raised.FirstOrDefault(e => !e.Warning) is { } failed ? throw new DapException(DapCommands.Evaluate, GodotScriptValues.Failure(failed)) : answer;
        }
        finally
        {
            evaluationAsked = null;
            stackAsked = null;
            evaluationErrors = null;
            claiming = false;
            asking.Release();
        }
    }

    private ExceptionInfoResponse ExceptionInfo() => stop is { IsError: true } stopped
        ? new ExceptionInfoResponse
        {
            ExceptionId = ScriptError,
            Description = stopped.Error,
            BreakMode = DapBreakModes.Always,
            Details = new DapExceptionDetails { Message = stopped.Error, TypeName = ScriptError },
        }
        : throw new DapException(DapCommands.ExceptionInfo, DebuggerWords.GameNotAtError);

    private async Task<bool> ResumeAsync(string command, string word, Going how)
    {
        if (stop is not { } stopped)
        {
            return true;
        }
        if (how == Going.Stepping && !stopped.CanStep)
        {
            throw new DapException(command, NoStepFromError);
        }
        going = how;
        Left();
        await game.SendToAsync(word, stopped.Thread);
        return true;
    }

    private async Task<bool> PauseAsync()
    {
        if (stop is null && going != Going.Pausing)
        {
            going = Going.Pausing;
            await SendAsync(GodotWords.Break);
        }
        return true;
    }

    private async Task<bool> DisconnectAsync(DisconnectArguments arguments)
    {
        if (Launched is { } process)
        {
            // A game this adapter launched is the session's to its end, Detach or not.
            ChildProcesses.Kill(process);
            return true;
        }
        if (arguments.TerminateDebuggee == true && game.State == LiveTree.LiveAppState.Connected && terminate is not null)
        {
            await terminate();
            return true;
        }
        await LetGoAsync();
        return true;
    }

    /// <summary>Lets the game go on without this debugger: no breakpoint or error stops it, and a stop it is at goes on.</summary>
    private async Task LetGoAsync()
    {
        letGo = true;
        if (game.Scripts == this)
        {
            game.Scripts = null;
        }
        if (game.State != LiveTree.LiveAppState.Connected)
        {
            return;
        }
        // No stop waits for a script debugger from now: the game skips its breakpoints and goes on past its errors.
        game.LetScriptsGo();
        try
        {
            foreach ((string file, int line) in inGame.ToList())
            {
                await SendAsync(GodotWords.Breakpoint, file, (long)line, false);
            }
            inGame.Clear();
            if (stop is { } stopped)
            {
                Left();
                await game.SendToAsync(GodotWords.Continue, stopped.Thread);
            }
        }
        catch (LiveTree.LiveAppException)
        {
            // The game went as it was let go.
        }
    }

    /// <summary>The disconnect has been answered: the adapter ends, and its session hears it gone.</summary>
    private void Ended() => UiThread.Post(() =>
    {
        if (game.Scripts == this)
        {
            game.Scripts = null;
        }
        End.End();
        IdeErrors.Observe(Connection.DisposeAsync().AsTask());
    });

    /// <summary>The game ended, its connection with it: its session hears the end, but of a game this adapter launched, which
    /// it tells with its exit code once the game's process has gone and what it wrote has been told.</summary>
    internal void GameEnded()
    {
        stackAsked?.TrySetException(new LiveTree.LiveAppException(DebuggerWords.GameEnded(game.Name)));
        variablesAsked?.TrySetException(new LiveTree.LiveAppException(DebuggerWords.GameEnded(game.Name)));
        evaluationAsked?.TrySetException(new LiveTree.LiveAppException(DebuggerWords.GameEnded(game.Name)));
        stop = null;
        if (Launched is null)
        {
            Tell(DapEvents.Terminated, new TerminatedEvent());
        }
    }

    /// <summary>Whether an error the game raised is this debugger's own doing, kept out of Problems: one an evaluation raised,
    /// or Godot's word that a frame asked of is past its stack.</summary>
    internal bool Claims(GodotError error)
    {
        if (claiming && evaluationErrors is { } raised)
        {
            raised.Add(error);
            return true;
        }
        return error.Function.StartsWith("debug_get_stack_level_", StringComparison.Ordinal);
    }

    /// <summary>A message of the game's debugger: a stop, its end, or an answer to a question asked.</summary>
    internal void Heard(GodotMessage message)
    {
        switch (message.Name)
        {
            case GodotWords.DebugEnter when GodotBreak.Read(message.Data) is { } stopped && !configured:
                early = stopped;
                break;
            case GodotWords.DebugEnter when GodotBreak.Read(message.Data) is { } stopped:
                IdeErrors.Observe(OnBreakAsync(stopped));
                break;
            case GodotWords.DebugExit when stop is { } gone && gone.Thread == message.Thread:
                // Gone on with no continue or step of the session's.
                Left();
                Tell(DapEvents.Continued, new ContinuedEvent((int)gone.Thread));
                break;
            case GodotWords.StackDump:
                claiming = false;
                stackAsked?.TrySetResult(GodotScriptFrame.Stack(message.Data) ?? []);
                break;
            case GodotWords.StackFrameVars when GodotScriptVariable.Count(message.Data) is int count && variablesAsked is { } asked:
                variablesHeard = [];
                variablesExpected = count;
                if (count == 0)
                {
                    asked.TrySetResult([]);
                }
                break;
            case GodotWords.StackFrameVar when variablesHeard is { } heard && variablesAsked is { } asked:
                if (GodotScriptVariable.Read(message.Data) is { } variable)
                {
                    heard.Add(variable);
                }
                if (--variablesExpected <= 0)
                {
                    asked.TrySetResult(heard);
                }
                break;
            case GodotWords.EvaluationReturn when GodotScriptVariable.Read(message.Data) is { } answer:
                claiming = evaluationErrors is not null;
                evaluationAsked?.TrySetResult(answer);
                break;
        }
    }

    /// <summary>A stop of the game's: told to the session as a step's end, a pause, an error or a breakpoint, where its hit
    /// stops as every debugger's does (a tracepoint logs and goes on); else the game goes on unseen. One whose
    /// stack the game does not say is told as a pause, saying so, the game held there until the session lets it go.</summary>
    private async Task OnBreakAsync(GodotBreak stopped)
    {
        if (letGo)
        {
            await game.SendToAsync(GodotWords.Continue, stopped.Thread);
            return;
        }
        Left();
        stop = stopped;
        generation++;
        Going was = going;
        going = Going.None;
        if (!stopped.HasStack)
        {
            Stopped(StopReasons.Pause, null, null);
            return;
        }
        IReadOnlyList<GodotScriptFrame> stack;
        try
        {
            stack = await FramesAsync();
        }
        catch (LiveTree.LiveAppException)
        {
            return;
        }
        catch (DapException unanswered)
        {
            if (stop == stopped && game.State == LiveTree.LiveAppState.Connected)
            {
                Say(unanswered.Reason);
                Stopped(StopReasons.Pause, null, null);
            }
            return;
        }
        if (stopped.IsError)
        {
            if (errors is not { } watched || await TriedAsync(watched, DebuggerWords.TheBreakpointOnScriptErrors, () => BreakpointHits.ExceptionReached("GDScript error"), _ => { }))
            {
                Stopped(StopReasons.Exception, stopped.Error, null);
                return;
            }
            await GoOnAsync(stopped);
            return;
        }
        GodotScriptFrame? top = stack.FirstOrDefault();
        AskedLine? hit = top is null ? null : wanted.GetValueOrDefault(top.File)?.FirstOrDefault(w => w.Request.Line == top.Line);
        bool stops = top is null || hit is null || await TriedAsync(hit, DebuggerWords.TheBreakpoint, () => BreakpointHits.Reached(top.File, top.Line),
            told => Told(told, game.PathOf(top.File) ?? top.File, top.Line));
        if (was != Going.None)
        {
            // The game stops once for a step's end or a pause and the breakpoint on its line, whose hit is tried all the same (#4347).
            Stopped(was == Going.Stepping ? StopReasons.Step : StopReasons.Pause, null, null);
        }
        else if (stops)
        {
            // With none of Passenger's there, GDScript's own breakpoint statement.
            Stopped(StopReasons.Breakpoint, null, hit is null ? null : [hit.Id]);
        }
        else
        {
            await GoOnAsync(stopped);
        }
    }

    /// <summary>Whether a hit of a breakpoint stops the game, tried as every debugger tries one (<see cref="BreakpointHits.StopsAsync"/>),
    /// its condition read as the game's own <c>if</c> reads it and its message read in the stop's frame.</summary>
    private Task<bool> TriedAsync(IHitBreakpoint breakpoint, Words named, Func<string> reached, Action<IHitBreakpoint> told) => BreakpointHits.StopsAsync(breakpoint, new HitReading
    {
        Named = named,
        Holds = HoldsAsync,
        Logged = message => BreakpointHits.LoggedAsync(message, ShownAsync),
        Reached = reached,
        Say = Say,
        SayLogged = SayLogged,
        Told = told,
        Session = Hits,
        Removed = Removed,
    });

    /// <summary>The game goes on from a stop that is not shown.</summary>
    private Task GoOnAsync(GodotBreak stopped)
    {
        Left();
        return game.SendToAsync(GodotWords.Continue, stopped.Thread);
    }

    /// <summary>Whether a condition holds in the stop's frame, as the game's own <c>if</c> reads its value, or why it could
    /// not be told.</summary>
    private async Task<ConditionRead> HoldsAsync(string condition)
    {
        try
        {
            return new ConditionRead((await ReadAsync(GodotScriptBreakpoints.Truth(condition), 0)).Value is true);
        }
        catch (DapException unread)
        {
            return new ConditionRead(true, unread.Why);
        }
    }

    /// <summary>An expression of a tracepoint's message as read in the stop's frame, or why it could not be read.</summary>
    private async Task<DisplayValue> ShownAsync(string expression)
    {
        try
        {
            return GodotScriptValues.Displayed((await ReadAsync(expression, 0)).Value);
        }
        catch (DapException unread)
        {
            return DisplayValue.Said($"<{unread.Reason}>");
        }
    }

    private void Stopped(string reason, Words? text, IReadOnlyList<int>? hit) =>
        Stopped(reason, text, hit, (int)stop!.Thread, allThreads: false, stop.CanStep ? null : NoStepFromError);

    /// <summary>The stop is over: what was read of it goes.</summary>
    protected override void Left()
    {
        stop = null;
        frames = null;
        variables.Clear();
        settable.Clear();
        base.Left();
    }

    private async Task<IReadOnlyList<GodotScriptFrame>> FramesAsync()
    {
        if (frames is { } known)
        {
            return known;
        }
        GodotBreak stopped = stop ?? throw new LiveTree.LiveAppException(DebuggerWords.GameNamedWentOn(game.Name));
        int at = generation;
        await asking.WaitAsync();
        try
        {
            stackAsked = Question<IReadOnlyList<GodotScriptFrame>>();
            Task<IReadOnlyList<GodotScriptFrame>> answered = stackAsked.Task;
            await game.SendToAsync(GodotWords.GetStackDump, stopped.Thread);
            IReadOnlyList<GodotScriptFrame> stack = await Answer(answered, DebuggerWords.WithItsStack);
            if (at == generation && stop == stopped)
            {
                frames = stack;
            }
            return stack;
        }
        finally
        {
            stackAsked = null;
            asking.Release();
        }
    }

    private async Task<IReadOnlyList<GodotScriptVariable>> VariablesOfAsync(int level)
    {
        if (variables.TryGetValue(level, out IReadOnlyList<GodotScriptVariable>? known))
        {
            return known;
        }
        GodotBreak stopped = stop ?? throw new DapException(DapCommands.Variables, DebuggerWords.GameWentOn);
        int at = generation;
        await asking.WaitAsync();
        try
        {
            variablesAsked = Question<IReadOnlyList<GodotScriptVariable>>();
            variablesHeard = null;
            Task<IReadOnlyList<GodotScriptVariable>> answered = variablesAsked.Task;
            await game.SendToAsync(GodotWords.GetStackFrameVars, stopped.Thread, (long)level);
            IReadOnlyList<GodotScriptVariable> read = await Answer(answered, DebuggerWords.WithFrameValues);
            if (at == generation)
            {
                variables[level] = read;
            }
            return read;
        }
        finally
        {
            variablesAsked = null;
            variablesHeard = null;
            asking.Release();
        }
    }

    /// <summary>A question for the game, its answer to come by name. Its fault as the game ends is heard only by what awaits
    /// it: one given up on (past its limit, or asked behind another that failed) is no one's to hear.</summary>
    private static TaskCompletionSource<T> Question<T>()
    {
        TaskCompletionSource<T> asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        UnawaitedWork.Dismiss(asked.Task);
        return asked;
    }

    /// <summary>A question's answer, or a refusal saying the game gave none.</summary>
    private async Task<T> Answer<T>(Task<T> answer, Words what)
    {
        try
        {
            return await answer.WaitAsync(LiveTree.LiveApp.AnswerLimit);
        }
        catch (TimeoutException)
        {
            throw new DapException("godot", DebuggerWords.GameDidNotAnswer(game.Name, what, Durations.Words(LiveTree.LiveApp.AnswerLimit)));
        }
        catch (LiveTree.LiveAppException gone)
        {
            throw new DapException("godot", gone.Why);
        }
    }

    private async Task SendAsync(string name, params object?[] data)
    {
        try
        {
            await game.SendToAsync(name, GodotMessage.MainThread, data);
        }
        catch (LiveTree.LiveAppException lost)
        {
            throw new DapException(name, lost.Why);
        }
    }
}
