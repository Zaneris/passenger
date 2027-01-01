using System.Globalization;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Debugger;
using Passenger.Debugger.Models;
using Passenger.Debugger.Models.Response;
using Passenger.Debugger.PresentationHintModels;

namespace Passenger.DebugAdapter;

/// <summary>The engine behind the Debug Adapter Protocol. Each request runs under the engine's lock,
/// after the runtime events queued before it, so a request never sees the debuggee half way through
/// an event; a read of the stop (<see cref="Read{T}(Func{T})"/>) waits behind every other request, and the read under way
/// gives way as one that leaves the stop comes (<see cref="Leave"/>). Each engine event goes out as the protocol's.
/// Lines and columns are the client's choice of base, the engine's own counting from one.</summary>
public sealed class DebugAdapter
{
    private readonly ManagedDebugger debugger;
    private readonly DapConnection connection;
    private readonly Action<string>? log;
    private bool linesStartAt1 = true;
    private int? stoppedThread;

    private bool columnsStartAt1 = true;
    private int shutdownRequested;

    /// <summary>Whether the client said at initialize that it starts programs in its terminal.</summary>
    private bool runsInTerminal;
    private bool memoryReferences;

    /// <summary>Whether the client shows the debugger's long work, so it is told of it (<see cref="ProgressStartEvent"/>).</summary>
    private bool reportsProgress;

    /// <summary>The client runs on another machine (this adapter inside a container): the processes it tells of are local
    /// to the adapter but not to the client, which must never take their ids for its own machine's.</summary>
    public bool Remote { get; init; }

    /// <summary>The longest the client may take to start a program in its terminal.</summary>
    private static readonly TimeSpan RunInTerminalLimit = TimeSpan.FromSeconds(30);

    /// <summary>How long a Hot Reload update waits for a program let go at its start to load its CoreLib, longer on a slower
    /// machine as <see cref="Waits"/> says.</summary>
    private static readonly TimeSpan CoreLibLimit = TimeSpan.FromSeconds(10);

    /// <summary>The engine's lock as configurationDone leaves it, held until its answer has been written.</summary>
    private IDisposable? configuring;

    /// <summary>The client went without disconnecting (<see cref="AbortAsync"/>): no answer of configurationDone's will be written.</summary>
    private bool aborted;

    /// <summary>The adapter over a connection; <paramref name="symbols"/> keeps the symbols decompiled for assemblies that
    /// ship none, without which their frames have no source.</summary>
    public DebugAdapter(DapConnection connection, Action<string>? log = null, Passenger.Debugger.Decompilation.SymbolCache? symbols = null)
    {
        this.connection = connection;
        this.log = log;
        debugger = new ManagedDebugger(log, symbols);
        Subscribe();
        Register();
    }

    /// <summary>Raised once a disconnect has been answered: the session is over and the process may end.
    /// A terminate is not the end, since a client may still disconnect after it. Raised on any thread.</summary>
    public event Action? ShutdownRequested;

    /// <summary>Lets the debuggee go when the client went away without disconnecting, under the engine's lock as a disconnect
    /// is, so the event loop is not amid one of the program's events: a program the adapter launched ends, one it attached to
    /// runs on. Does nothing after a disconnect, which let it go already. A request still holding the lock after 10 s (one
    /// that never ends) is not waited for longer.</summary>
    public async Task AbortAsync()
    {
        // The client that went may have gone before configurationDone's answer could be written.
        Volatile.Write(ref aborted, true);
        debugger.Ending();
        LetEventsGo();
        try
        {
            using CancellationTokenSource limit = new(TimeSpan.FromSeconds(debugger.Unanswering.IsCompleted ? 0.1 : 10));
            IDisposable? held = null;
            try
            {
                held = await debugger.DapRequestAndRuntimeEventLock.LockAsync(limit.Token);
                await debugger.DrainRuntimeEventQueue();
            }
            catch (OperationCanceledException)
            {
                log?.Invoke("Abort: a request still holds the engine after 10 s; the program is let go without waiting for it");
            }
            using (held)
            {
                await debugger.AbandonAsync();
            }
        }
        catch (Exception error)
        {
            log?.Invoke($"Abort: {error}");
        }
    }

    private void Register()
    {
        connection.Handle<InitializeArguments, DapCapabilities>(DapCommands.Initialize, Initialize, then: () => connection.SendEvent(DapEvents.Initialized));
        connection.Handle<LaunchArguments>(DapCommands.Launch, Launch);
        connection.Handle<AttachArguments>(DapCommands.Attach, Attach);
        connection.Handle<DapEmpty>(DapCommands.ConfigurationDone, ConfigurationDone, then: LetEventsGo, evenIfFailed: true);
        connection.Handle<SetBreakpointsArguments, SetBreakpointsResponse>(DapCommands.SetBreakpoints, SetBreakpoints);
        connection.Handle<SetFunctionBreakpointsArguments, SetBreakpointsResponse>(DapCommands.SetFunctionBreakpoints, SetFunctionBreakpoints);
        connection.Handle<SetExceptionBreakpointsArguments, SetExceptionBreakpointsResponse>(DapCommands.SetExceptionBreakpoints, SetExceptionBreakpoints);
        connection.Handle<DataBreakpointInfoArguments, DataBreakpointInfoResponse>(DapCommands.DataBreakpointInfo, async arguments =>
        {
            DataBreakpointAnswer answer = await Read(() => debugger.DataBreakpointInfo(arguments.VariablesReference, arguments.Name));
            return new DataBreakpointInfoResponse
            {
                DataId = answer.DataId,
                DescriptionWords = answer.Description,
                AccessTypes = answer.DataId is null ? null : ["write"],
                CanPersist = false,
            };
        });
        connection.Handle<SetDataBreakpointsArguments, SetDataBreakpointsResponse>(DapCommands.SetDataBreakpoints, SetDataBreakpoints);
        connection.Handle<DapEmpty, ThreadsResponse>(DapCommands.Threads, async _ =>
        {
            List<(int id, Words? name, bool main)> threads = await Read(() => debugger.GetThreads());
            return new ThreadsResponse([.. threads.Select(t => Thread(t.id, t.name) with { IsMain = t.main ? true : null })]);
        });
        connection.Handle<StackTraceArguments, StackTraceResponse>(DapCommands.StackTrace, async arguments =>
        {
            List<StackFrameInfo> frames = await Read(() => debugger.GetStackTrace(arguments.ThreadId, arguments.StartFrame ?? 0, arguments.Levels));
            return new StackTraceResponse([.. frames.Select(ToProtocol)]);
        });
        // Decompiled between two holds of the engine's lock, never under one (CoreLib's takes seconds).
        connection.Handle<ResolveStackFrameArguments, ResolveStackFrameResponse>(DapCommands.ResolveStackFrame, async arguments =>
        {
            if (await Read(() => debugger.SymbolsWantedAt(arguments.StackFrameId)) is { } wanted)
            {
                await debugger.MakeSymbolsAsync(wanted).ConfigureAwait(false);
            }
            return new ResolveStackFrameResponse(ToProtocol(await Read(() => debugger.ResolveStackFrame(arguments.StackFrameId))));
        });
        connection.Handle<SourceArguments, SourceResponse>(DapCommands.Source, async arguments =>
            new SourceResponse(await Read(() => debugger.DocumentText(arguments.SourceReference)), "text/x-csharp"));
        connection.Handle<JustMyCodeArguments>(DapCommands.JustMyCode, arguments => Locked(() => debugger.SetJustMyCode(arguments.On)));
        connection.Handle<ScopesArguments, ScopesResponse>(DapCommands.Scopes, async arguments =>
        {
            List<ScopeInfo> scopes = await Read(() => debugger.GetScopes(arguments.FrameId));
            return new ScopesResponse([.. scopes.Select(s => new DapScope(s.Name, s.VariablesReference, s.Expensive))]);
        });
        connection.Handle<VariablesArguments, VariablesResponse>(DapCommands.Variables, async arguments =>
        {
            List<VariableInfo> variables = await Read(() => debugger.GetVariables(arguments.VariablesReference));
            return new VariablesResponse([.. variables.Select(variable => ToProtocol(variable, memoryReferences))]);
        });
        connection.Handle<ReadMemoryArguments, ReadMemoryResponse>(DapCommands.ReadMemory, ReadMemory);
        connection.Handle<ResolveMemoryArguments, ResolveMemoryResponse>(DapCommands.ResolveMemory, async arguments =>
        {
            try
            {
                ulong address = await Read(() => debugger.ResolveMemoryAsync(arguments.Expression, arguments.FrameId));
                return new ResolveMemoryResponse(MemoryAddresses.Show(address));
            }
            catch (InvalidOperationException refused)
            {
                throw new DapException(DapCommands.ResolveMemory, DebuggerException.Of(refused));
            }
        });
        // Mark Object: an object known again at every stop and named by its label.
        connection.Handle<MarkObjectArguments, MarkObjectResponse>(DapCommands.MarkObject, async arguments =>
        {
            try
            {
                return new MarkObjectResponse(await Read(() => debugger.MarkObject(arguments.Expression, arguments.FrameId)));
            }
            catch (InvalidOperationException refused)
            {
                throw new DapException(DapCommands.MarkObject, DebuggerException.Of(refused));
            }
        });
        connection.Handle<UnmarkObjectArguments>(DapCommands.UnmarkObject, arguments => Locked(() => debugger.UnmarkObject(arguments.Label)));
        // Step back debugging: the calls recorded from now on or no longer, the timeline kept, a moment as a past stop.
        connection.Handle<RecordArguments>(DapCommands.Record, arguments => Locked(() => debugger.Record(arguments.On, (uint)Math.Max(0, arguments.CallsASecond))));
        connection.Handle<TimelineArguments, TimelineResponse>(DapCommands.Timeline, async arguments =>
        {
            RecordedTimeline timeline = await Read(() => debugger.Timeline(arguments.ThreadId));
            (int first, int count) = arguments.WindowOf(timeline.Moments.Count, at => timeline.Moments[at].Index);
            return new TimelineResponse(timeline.Recording, [.. timeline.Moments.Skip(first).Take(count).Select(ToProtocol)], timeline.Dropped, timeline.Recorded,
                timeline.MostMoments, timeline.MostBytes, timeline.StopDepth)
            {
                First = first,
                Total = timeline.Moments.Count,
                Stopped = timeline.Stopped?.Ran.TotalMilliseconds,
                LeftOut = timeline.LeftOut.PastLimit,
                CallsASecond = timeline.LeftOut.CallsASecond,
                LeftOutMost = timeline.LeftOut.Most,
                LeftOutDeep = timeline.LeftOut.Deeper,
                DeepestFollowed = timeline.LeftOut.Depth,
                Unhooked = timeline.LeftOut.Unhooked,
                MostMethods = timeline.LeftOut.MostMethods,
                Unrecorded = timeline.Unrecorded,
                TellsLines = timeline.TellsLines,
            };
        });
        // One method's calls, the run counted by stretch, and one column of the calls along it, read under the stop's lock.
        connection.Handle<CallsArguments, CallsResponse>(DapCommands.Calls, async arguments =>
            await Read(() => CallsIn(arguments.ThreadId).Page(arguments)));
        connection.Handle<TimelineBinsArguments, TimelineBinsResponse>(DapCommands.TimelineBins, async arguments =>
            await Read(() => CallsIn(arguments.ThreadId).Bins(arguments.Bins, arguments.Of, arguments.Marked)));
        connection.Handle<TrendArguments, TrendResponse>(DapCommands.Trend, async arguments =>
            await Read(() => CallsIn(arguments.ThreadId).Trend(arguments.Of, arguments.Column, arguments.Bins)));
        connection.Handle<AheadArguments, AheadResponse>(DapCommands.Ahead, async arguments =>
            await Read(() => debugger.Ahead(arguments.FrameId)) is { } read
                ? new AheadResponse([.. read.WontRun.Select(s => new DapSpan(s.Line, s.Column, s.EndLine, s.EndColumn))],
                    [.. read.Values.Select(v => new DapAheadValue(v.Line, v.Name, v.Value))], read.UnsureFrom)
                : new AheadResponse([], [], null));
        connection.Handle<MomentArguments, SnapshotEvent>(DapCommands.Moment, async arguments =>
            await Read(() => debugger.MomentAt(arguments.Index, arguments.Line)) is { } moment ? ToProtocol(moment)
                : throw new DapException(DapCommands.Moment, DebuggerWords.MomentLetGo(arguments.Index.ToString(System.Globalization.CultureInfo.InvariantCulture))));
        connection.Handle<LinesArguments, LinesResponse>(DapCommands.Lines, async arguments =>
            await Read(() => debugger.Lines(arguments.Moment)) is { } lines
                ? new LinesResponse([.. lines.Places.Select(ToProtocol)], [.. lines.Lines.Select(line => line.Place)],
                    [.. lines.Lines.Select(line => line.Gap).Append(lines.Gap).Index().Where(gap => gap.Item != LineGap.None).Select(gap => new LinesGap(gap.Index, gap.Item switch
                    {
                        LineGap.TooOften => DapLineGaps.TooOften,
                        LineGap.LetGo => DapLineGaps.LetGo,
                        _ => DapLineGaps.Untold,
                    }))],
                    [.. lines.Lines.Index().Where(line => line.Item.Next != int.MaxValue).Select(line => new LineMoment(line.Index, line.Item.Next))])
                : new LinesResponse([], [], [], []));
        connection.Handle<BuiltTextsArguments, BuiltTextsResponse>(DapCommands.BuiltTexts, async arguments =>
            new BuiltTextsResponse([.. (await Read(() => debugger.BuiltTexts(arguments.Paths)))
                .Select(text => new BuiltText([.. text.Hashes.Select(sum => new DapChecksum(sum.Algorithm, sum.Hash))], text.Embedded))]));
        connection.Handle<WhenChangedArguments, WhenChangedResponse>(DapCommands.WhenChanged, async arguments =>
        {
            ChangeFound found = await Read(() => debugger.WhenChanged(arguments.Expression, arguments.FrameId, arguments.Moment, arguments.MomentFrame, arguments.Line));
            return new WhenChangedResponse(found.Place is { } place ? ToProtocol(place) : null, found.Said, found.Line);
        });
        connection.Handle<EvaluateArguments, EvaluateResponse>(DapCommands.Evaluate, async arguments =>
        {
            // A hover, or a value the client shows of itself, is an implicit evaluation.
            VariableInfo value = await Read(() => debugger.Evaluate(arguments.Expression, arguments.FrameId, implicitly: arguments.Context is EvaluateContexts.Hover or EvaluateContexts.Variables,
                letThreadsRun: arguments.LetThreadsRun is true));
            return new EvaluateResponse
            {
                Result = value.Value,
                ResultWords = value.Failure,
                Type = value.Type,
                MemoryReference = memoryReferences ? value.MemoryReference : null,
                VariablesReference = value.VariablesReference,
                PresentationHint = ToProtocol(value.PresentationHint),
                PassedOver = value.PassedOver,
                ImplicitOff = value.ImplicitOff,
                Mark = value.Mark,
            };
        });
        // Set Next Statement: a target per line (or column), in the thread's method, its id the IL offset goto takes.
        connection.Handle<GotoTargetsArguments, GotoTargetsResponse>(DapCommands.GotoTargets, async arguments =>
        {
            if ((arguments.ThreadId ?? stoppedThread) is not int thread || arguments.Source.Path is not { } path)
            {
                return new GotoTargetsResponse();
            }
            (int Line, int Column, int ILOffset, bool InNewCode)? target = await Read(() => debugger.GotoTarget(thread, path, LineIn(arguments.Line), arguments.Column is int column ? ColumnIn(column) : null));
            return target is { } found
                ? new GotoTargetsResponse { Targets = [new GotoTarget(found.InNewCode ? -1 - found.ILOffset : found.ILOffset, string.Create(CultureInfo.InvariantCulture, $"Line {found.Line}"), LineOut(found.Line), ColumnOut(found.Column))] }
                : new GotoTargetsResponse();
        });
        connection.Handle<GotoArguments, object>(DapCommands.Goto, async arguments =>
        {
            await Locked(() =>
            {
                // A place in a method's new code is told from one in the code the thread runs by its sign.
                if (arguments.TargetId < 0)
                {
                    debugger.GoOnInNewCode(arguments.ThreadId, -1 - arguments.TargetId);
                }
                else
                {
                    debugger.SetNextStatement(arguments.ThreadId, arguments.TargetId);
                }
                return 0;
            });
            return new object();
        });
        connection.Handle<SetExpressionArguments, SetExpressionResponse>(DapCommands.SetExpression, async arguments =>
        {
            VariableInfo assigned = await Locked(() => debugger.Assign(arguments.Expression, arguments.Value, arguments.FrameId));
            if (assigned.PresentationHint?.Attributes is AttributesValue.FailedEvaluation or AttributesValue.FailedNeedingThreads)
            {
                throw new DebuggerException(assigned.Failure is { } failure ? Unprefixed(failure) : assigned.Value);
            }
            return new SetExpressionResponse { Value = assigned.Value, Type = assigned.Type, VariablesReference = assigned.VariablesReference };
        });
        connection.Handle<GoingArguments, ContinueResponse>(DapCommands.Continue, async arguments =>
        {
            await Leave(() =>
            {
                debugger.Continue(arguments.Force == true);
                return Task.CompletedTask;
            });
            return new ContinueResponse(AllThreadsContinued: true);
        });
        connection.Handle<GoingArguments>(DapCommands.Next, arguments => Leave(() => debugger.Step(arguments.ThreadId, StepType.StepOver, arguments.Force == true)));
        connection.Handle<StepInArguments>(DapCommands.StepIn, arguments => Leave(() => arguments.TargetId is int target
            ? debugger.StepIntoTarget(arguments.ThreadId, target)
            : debugger.Step(arguments.ThreadId, StepType.StepIn, arguments.Force == true)));
        // Smart Step Into: the calls of the frame's statement, each placed where it is written.
        connection.Handle<StepInTargetsArguments, StepInTargetsResponse>(DapCommands.StepInTargets, async arguments =>
        {
            List<StepInTargetInfo> targets = await Read(() => debugger.StepInTargets(arguments.FrameId, arguments.PreprocessorSymbols, arguments.LanguageVersion));
            return new StepInTargetsResponse
            {
                Targets = [.. targets.Select(t => new StepInTarget
                {
                    Id = t.Id,
                    Label = t.Label,
                    Line = t.Line is int line ? LineOut(line) : null,
                    Column = t.Column is int column ? ColumnOut(column) : null,
                    EndLine = t.EndLine is int endLine ? LineOut(endLine) : null,
                    EndColumn = t.EndColumn is int endColumn ? ColumnOut(endColumn) : null,
                })],
            };
        });
        // Hot Reload: what the language's Edit and Continue needs of the program (a running one held for it), and its updates applied.
        connection.Handle<HotReloadStateArguments, HotReloadStateResponse>(DapCommands.HotReloadState, async arguments =>
        {
            // Outside the engine's lock, which the CoreLib's load takes.
            await debugger.CoreLibLoadedAsync(Waits.Of(CoreLibLimit));
            return await Locked(() =>
            {
                bool held = arguments.Hold == true && debugger.HoldForHotReload();
                (IReadOnlyList<string>? capabilities, Core.Words? unknown) = debugger.HotReloadCapabilities();
                return new HotReloadStateResponse
                {
                    Held = held,
                    Capabilities = capabilities,
                    CapabilitiesUnknown = unknown,
                    Modules = [.. debugger.HotReloadModules().Select(m => new DapHotReloadModule(m.Mvid, m.Name, m.Path, m.Editable, m.WhyNot))],
                    ActiveStatements = [.. debugger.ActiveStatements().Select(s => new DapActiveStatement(s.Module, s.Token, s.Version, s.ILOffset, s.Document,
                        s.StartLine, s.StartColumn, s.EndLine, s.EndColumn, s.Flags))],
                };
            });
        });
        connection.Handle<ApplyChangesArguments, ApplyChangesResponse>(DapCommands.ApplyChanges, async arguments =>
        {
            List<ModuleUpdate> updates = [.. arguments.Updates.Select(u => new ModuleUpdate(u.Module, u.Name, u.Metadata, u.IL, u.Pdb, u.UpdatedMethods, u.UpdatedTypes,
                [.. u.Lines.Select(l => (l.Document, (IReadOnlyList<(int, int)>)[.. l.Updates.Select(x => (x.OldLine, x.NewLine))]))],
                [.. u.ActiveStatements.Select(a => new StatementUpdate(a.Token, a.Version, a.ILOffset, a.StartLine, a.StartColumn, a.EndLine, a.EndColumn))],
                [.. u.FirstChanges.Select(c => new TextChange(c.Document, c.Line, c.TailWas, c.TailNow))]))];
            IReadOnlyList<ModuleApplied> applied = await Locked(() => debugger.ApplyChanges(updates));
            return new ApplyChangesResponse([.. applied.Select(a => new DapModuleApplied(a.Module, a.Name, a.Applied, a.Message))]);
        });
        connection.Handle<DapEmpty>(DapCommands.HotReloadRelease, _ => Locked(() => debugger.ReleaseHotReloadHold()));
        connection.Handle<ThreadArguments>(DapCommands.StepOut, arguments => Leave(() => debugger.Step(arguments.ThreadId, StepType.StepOut)));
        connection.Handle<ThreadArguments>(DapCommands.Pause, _ => Locked(() => debugger.Pause()));
        // A start still waiting for the program's runtime holds the engine's lock: told the session is ending, it lets go.
        connection.Handle<DisconnectArguments>(DapCommands.Disconnect, arguments =>
        {
            debugger.Ending();
            return LeaveOrGoneAsync(() => debugger.DisconnectAsync(arguments.TerminateDebuggee ?? false,
                arguments.LetGoWithin is int within and > 0 ? TimeSpan.FromMilliseconds(within) : null));
        }, then: RequestShutdown);
        connection.Handle<TerminateArguments, TerminateResponse>(DapCommands.Terminate, async arguments =>
        {
            bool asked = false;
            await Leave(() =>
            {
                asked = debugger.AskToEnd(arguments.AskedByClient == true);
                return Task.CompletedTask;
            });
            return new TerminateResponse(asked);
        });
        connection.Handle<ThreadArguments, ExceptionInfoResponse>(DapCommands.ExceptionInfo, ExceptionInfo);
        // Not under the engine's lock: a program waiting for input may be running, and the write is all.
        connection.Handle<InputArguments>(DapCommands.Input, arguments =>
        {
            debugger.WriteInput(arguments.Text, arguments.Close ?? false);
            return Task.CompletedTask;
        });
    }

    private void Subscribe()
    {
        debugger.OnStopped += stop =>
        {
            stoppedThread = stop.ThreadId;
            connection.SendEvent(DapEvents.Stopped, new StoppedEvent
            {
                Reason = StopReason(stop.Reason),
                TextWords = stop.Text,
                ThreadId = stop.ThreadId,
                AllThreadsStopped = true,
                HitBreakpointIds = stop.HitBreakpointIds,
                Source = stop.FilePath is { } path ? new DapSource { Path = path } : null,
                Line = stop.FilePath is null ? null : LineOut(stop.Line),
                Column = stop.FilePath is null ? null : ColumnOut(stop.Column),
                RanMilliseconds = stop.Ran?.TotalMilliseconds,
                HeldMilliseconds = stop.Held?.TotalMilliseconds,
            });
        };
        debugger.OnBreakpointChanged += breakpoint => connection.SendEvent(DapEvents.Breakpoint, new BreakpointEvent { Reason = EventReasons.Changed, Breakpoint = ToProtocol(breakpoint, isEvent: true) });
        debugger.OnBreakpointMessage += (id, message) => connection.SendEvent(DapEvents.Breakpoint, new BreakpointEvent { Reason = EventReasons.Changed, Breakpoint = new DapBreakpoint { Id = id, Verified = true, MessageWords = message } });
        debugger.OnBreakpointRemoved += id => connection.SendEvent(DapEvents.Breakpoint, new BreakpointEvent { Reason = EventReasons.Removed, Breakpoint = new DapBreakpoint { Id = id } });
        debugger.OnSnapshot += snapshot => connection.SendEvent(DapEvents.Snapshot, ToProtocol(snapshot));
        debugger.OnProgressStart += (id, title) =>
        {
            if (reportsProgress)
            {
                connection.SendEvent(DapEvents.ProgressStart, new ProgressStartEvent { ProgressId = id, TitleWords = title, Cancellable = false });
            }
        };
        debugger.OnProgressEnd += id =>
        {
            if (reportsProgress)
            {
                connection.SendEvent(DapEvents.ProgressEnd, new ProgressEndEvent(id));
            }
        };
        // Told only when known: a process attached to on macOS or Linux tells its exit code to its parent alone.
        debugger.OnExited += exitCode =>
        {
            if (exitCode is int code)
            {
                connection.SendEvent(DapEvents.Exited, new ExitedEvent(code));
            }
        };
        debugger.OnTerminated += () => connection.SendEvent(DapEvents.Terminated, new TerminatedEvent(Failure: debugger.Failure));
        debugger.OnThreadStarted += threadId => connection.SendEvent(DapEvents.Thread, new ThreadEvent(EventReasons.Started, threadId));
        debugger.OnThreadExited += threadId => connection.SendEvent(DapEvents.Thread, new ThreadEvent(EventReasons.Exited, threadId));
        debugger.OnModuleLoaded += module => connection.SendEvent(DapEvents.Module, new ModuleEvent(EventReasons.New, module));
        debugger.OnModuleChanged += module => connection.SendEvent(DapEvents.Module, new ModuleEvent(EventReasons.Changed, module));
        debugger.OnModuleUnloaded += module => connection.SendEvent(DapEvents.Module, new ModuleEvent(EventReasons.Removed, module));
        debugger.OnProcessStarted += (processId, name) => connection.SendEvent(DapEvents.Process, new ProcessEvent(name, processId, IsLocalProcess: !Remote, StartMethod: DapCommands.Launch) { Unrecorded = debugger.RecordsNothing });
        debugger.OnAttached += processId => connection.SendEvent(DapEvents.Process, new ProcessEvent(string.Create(CultureInfo.InvariantCulture, $"process {processId}"), processId, IsLocalProcess: !Remote, StartMethod: DapCommands.Attach) { Unrecorded = debugger.RecordsNothing });
        debugger.OnOutput += (output, isStdError) => connection.SendEvent(DapEvents.Output, new OutputEvent(output, isStdError ? DapOutputCategories.Stderr : DapOutputCategories.Stdout));
        debugger.OnConsole += message => connection.SendEvent(DapEvents.Output, new OutputEvent(message, DapOutputCategories.Console));
        debugger.OnLogged += (message, breakpoint) => connection.SendEvent(DapEvents.Output, new OutputEvent(message, DapOutputCategories.Console) { LoggedBy = breakpoint });
        debugger.OnFirstCallFailed += why => connection.SendEvent(DapEvents.FirstCallFailed, new FirstCallFailedEvent(DapMessage.Of(Unprefixed(why))));
        debugger.OnProgramLogged += line => connection.SendEvent(DapEvents.Output, new OutputEvent(line, DapOutputCategories.ProgramLog));
        debugger.SendRunInTerminalRequest += RunInTerminal;
    }

    private Task<DapCapabilities> Initialize(InitializeArguments arguments)
    {
        linesStartAt1 = arguments.LinesStartAt1 ?? true;
        columnsStartAt1 = arguments.ColumnsStartAt1 ?? true;
        runsInTerminal = arguments.SupportsRunInTerminalRequest ?? false;
        memoryReferences = arguments.SupportsMemoryReferences == true;
        reportsProgress = arguments.SupportsProgressReporting == true;
        return Task.FromResult(new DapCapabilities
        {
            SupportsConfigurationDoneRequest = true,
            SupportsFunctionBreakpoints = true,
            SupportsConditionalBreakpoints = true,
            SupportsHitConditionalBreakpoints = true,
            SupportsLogPoints = true,
            SupportsEvaluateForHovers = true,
            SupportsStepBack = false,
            SupportsSetVariable = false,
            SupportsReadMemoryRequest = true,
            SupportsSetExpression = true,
            SupportsRestartFrame = false,
            SupportsTerminateRequest = true,
            SupportsExceptionInfoRequest = true,
            SupportsExceptionFilterOptions = true,
            SupportsExceptionOptions = true,
            SupportsStepInTargetsRequest = true,
            SupportsGotoTargetsRequest = true,
            SupportsDataBreakpoints = ManagedDebugger.DataBreakpointsUnavailable is null,
            SupportsMarkObject = true,
            SupportsForcedSteps = true,
            DataBreakpointsUnavailable = ManagedDebugger.DataBreakpointsUnavailable,
            ExceptionBreakpointFilters =
            [
                new DapExceptionFilter(DapExceptionFilters.All, "All Exceptions", Default: false),
                new DapExceptionFilter(DapExceptionFilters.UserUnhandled, "User-Unhandled Exceptions", Default: true),
            ],
        });
    }

    private async Task Launch(LaunchArguments arguments)
    {
        try
        {
            string program = string.IsNullOrEmpty(arguments.Program) ? throw new DebuggerException(DebuggerWords.NoProgramPath) : arguments.Program;
            List<string> args = [.. arguments.Args ?? []];
            LaunchRequestConsoleType console = arguments.Console switch
            {
                ConsoleKinds.IntegratedTerminal => LaunchRequestConsoleType.IntegratedTerminal,
                ConsoleKinds.ExternalTerminal => LaunchRequestConsoleType.ExternalTerminal,
                ConsoleKinds.InternalConsole or null => LaunchRequestConsoleType.InternalConsole,
                _ => throw new DebuggerException(DebuggerWords.UnknownConsole(arguments.Console ?? string.Empty)),
            };
            if (console != LaunchRequestConsoleType.InternalConsole && !runsInTerminal)
            {
                throw new DebuggerException(DebuggerWords.NoTerminalClient(arguments.Console ?? string.Empty, ConsoleKinds.InternalConsole));
            }
            // A .dll runs under the host; an apphost or another executable runs itself.
            if (Path.GetExtension(program).Equals(".dll", StringComparison.OrdinalIgnoreCase))
            {
                args.Insert(0, program);
                program = "dotnet";
            }
            Dictionary<string, string> environment = arguments.Env?.ToDictionary() ?? [];
            bool hotReload = arguments.HotReload ?? false;
            if (hotReload)
            {
                // The runtime's switch for code that may change (Hot Reload); a launch's own is kept.
                environment.TryAdd(RuntimeVariables.ModifiableAssemblies, RuntimeVariables.ModifiableAssembliesDebug);
            }
            LaunchInfo launch = new()
            {
                Program = program,
                Arguments = args,
                Cwd = arguments.Cwd,
                Env = environment,
                StopAtEntry = arguments.StopAtEntry ?? false,
                LaunchRequestConsoleType = console,
                HotReload = hotReload,
                Unseen = arguments.Unseen ?? false,
                HostsNetFramework = arguments.HostsNetFramework ?? false,
            };
            Prepare(arguments);
            await Locked(() => debugger.Launch(launch, arguments.JustMyCode ?? true));
        }
        catch (Exception error)
        {
            throw new DebuggerException(DebuggerWords.FailedToLaunch(DebuggerException.Of(error)), error);
        }
    }

    /// <summary>Tells the debugger what a session takes, launched or attached, before it starts.</summary>
    private void Prepare(SessionArguments arguments)
    {
        debugger.Present(arguments.Presentations ?? []);
        debugger.Carry(arguments.Carried ?? []);
        debugger.Own(arguments.Own ?? [], arguments.OwnAlone ?? false, arguments.OptimizedAdvice, arguments.OwnApart ?? []);
        debugger.NamePathsFrom(arguments.PathsFrom);
        debugger.AllowSymbolServers(arguments.SymbolServers ?? []);
        debugger.EvaluateAtFirstCall(arguments.FirstCall);
    }

    private async Task Attach(AttachArguments arguments)
    {
        try
        {
            bool justMyCode = arguments.JustMyCode ?? true;
            Prepare(arguments);
            if (arguments.Relay is { } relay)
            {
                await Locked(() => debugger.AttachThroughRelay(relay, arguments.RelayModules, arguments.RelayToken, justMyCode, arguments.HotReload ?? false));
                return;
            }
            int processId = arguments.ProcessId ?? throw new DebuggerException(DebuggerWords.NoProcessId);
            await Locked(() => debugger.Attach(processId, justMyCode, arguments.HotReload ?? false, arguments.Recorder));
        }
        catch (Exception error)
        {
            throw new DebuggerException(DebuggerWords.FailedToAttach(DebuggerException.Of(error)), error);
        }
    }

    /// <summary>Launches or attaches as asked, under the engine's lock, which is held until the answer has been written
    /// (<see cref="LetEventsGo"/>): the program runs from here, and none of its events (a stop at its first line, its end) is
    /// handled, and so told, before the client hears that its configuration is done. A failure's answer is written under it
    /// too, so a disconnect waiting for the lock cannot end the adapter before the client hears why the start failed.</summary>
    private async Task ConfigurationDone(DapEmpty _)
    {
        IDisposable held = await debugger.DapRequestAndRuntimeEventLock.LockAsync();
        try
        {
            await debugger.DrainRuntimeEventQueue();
            await debugger.ConfigurationDone().ConfigureAwait(false);
        }
        finally
        {
            Interlocked.Exchange(ref configuring, held);
            if (Volatile.Read(ref aborted))
            {
                LetEventsGo();
            }
        }
    }

    /// <summary>configurationDone's answer is written, or never will be (the client went): the program's events are handled.</summary>
    private void LetEventsGo() => Interlocked.Exchange(ref configuring, null)?.Dispose();

    private async Task<SetBreakpointsResponse> SetBreakpoints(SetBreakpointsArguments arguments)
    {
        string path = arguments.Source?.Path ?? throw new DebuggerException(DebuggerWords.NoSourcePath);
        LibraryFile? library = arguments.Source is { Decompiled: not null } or { Checksums.Count: > 0 }
            ? new LibraryFile(arguments.Source.Decompiled, arguments.Source.Text, [.. (arguments.Source.Checksums ?? []).Select(sum => (sum.Algorithm, sum.Checksum))]) : null;
        BreakpointRequest[] requests = [.. (arguments.Breakpoints ?? []).Select(b => new BreakpointRequest(
            LineIn(b.Line),
            b.Condition,
            b.HitCondition,
            b.Column is int column ? ColumnIn(column) : null,
            b.LogMessage,
            b.Suspend,
            b.RunTo == true,
            b.Key,
            b.WaitFor,
            b.Temporary == true,
            b.Snapshot == true,
            b.Captures,
            b.CaptureLimit))];
        List<BreakpointManager.BreakpointInfo> breakpoints = await Locked(() => debugger.SetBreakpoints(path, requests, library));
        return new SetBreakpointsResponse([.. breakpoints.Select(b => ToProtocol(b, isEvent: false))]);
    }

    private async Task<SetBreakpointsResponse> SetFunctionBreakpoints(SetFunctionBreakpointsArguments arguments)
    {
        FunctionBreakpointRequest[] requests = [.. (arguments.Breakpoints ?? []).Select(b => new FunctionBreakpointRequest(b.Name, b.Condition, b.HitCondition, b.LogMessage, b.Suspend,
            b.Key, b.WaitFor, b.Temporary == true, b.Snapshot == true, b.Captures, b.CaptureLimit))];
        List<BreakpointManager.BreakpointInfo> breakpoints = await Locked(() => debugger.SetFunctionBreakpoints(requests));
        return new SetBreakpointsResponse([.. breakpoints.Select(b => new DapBreakpoint { Id = b.Id, Verified = b.Verified, MessageWords = b.Message, Reason = b.Refused ? BreakpointReasons.Failed : null })]);
    }

    private async Task<SetExceptionBreakpointsResponse> SetExceptionBreakpoints(SetExceptionBreakpointsArguments arguments)
    {
        List<ExceptionBreakpointRequest> requests = [];
        foreach (string filter in arguments.Filters ?? [])
        {
            requests.Add(new ExceptionBreakpointRequest(ExceptionFilter(filter)));
        }
        foreach (DapExceptionFilterOptions option in arguments.FilterOptions ?? [])
        {
            requests.Add(new ExceptionBreakpointRequest(ExceptionFilter(option.FilterId), option.Condition));
        }
        List<ExceptionRuleRequest>? rules = arguments.ExceptionOptions?.Select(Rule).ToList();
        log?.Invoke($"Exception breakpoints: {string.Join(", ", requests)}{(rules is null ? string.Empty : $"; {string.Join(", ", rules)}")}");
        IReadOnlyList<ExceptionRule> made = await Locked(() => debugger.SetExceptionBreakpoints(requests, rules));
        return new SetExceptionBreakpointsResponse(
        [
            .. requests.Select(_ => new DapBreakpoint { Verified = true }),
            .. made.Select(rule => new DapBreakpoint { Id = rule.Id, Verified = rule.Refused is null, MessageWords = rule.Refused ?? rule.Message, Reason = rule.Refused is null ? null : BreakpointReasons.Failed }),
        ]);

        static ExceptionBreakpointFilter ExceptionFilter(string filter) => filter switch
        {
            DapExceptionFilters.All => ExceptionBreakpointFilter.All,
            DapExceptionFilters.UserUnhandled => ExceptionBreakpointFilter.UserUnhandled,
            _ => throw new DebuggerException(DebuggerWords.UnknownExceptionFilter(filter)),
        };

        // The path is CLR, then the types (none: every exception); scenarios, when given, stand for the break mode.
        static ExceptionRuleRequest Rule(DapExceptionOptions option)
        {
            IReadOnlyList<DapExceptionPathSegment> path = option.Path ?? [];
            if (path.Count > 0 && !path[0].Names.Contains("CLR"))
            {
                throw new DebuggerException(DebuggerWords.ExceptionOptionsForClr(string.Join(", ", path[0].Names)));
            }
            DapExceptionPathSegment? types = path.Count > 1 ? path[1] : null;
            Passenger.Dap.ExceptionScenarios scenarios = option.Scenarios is { } named
                ? ExceptionScenarioNames.Parse(named)
                : ExceptionScenarioNames.OfBreakMode(option.BreakMode);
            return new ExceptionRuleRequest([.. types?.Names ?? []], types?.Negate ?? false, scenarios,
                string.IsNullOrWhiteSpace(option.Condition) ? null : option.Condition,
                string.IsNullOrWhiteSpace(option.HitCondition) ? null : option.HitCondition,
                string.IsNullOrEmpty(option.LogMessage) ? null : option.LogMessage,
                option.Suspend ?? string.IsNullOrEmpty(option.LogMessage));
        }
    }

    /// <summary>The data breakpoints, each watching for a write, the only access the runtime watches.</summary>
    private async Task<SetDataBreakpointsResponse> SetDataBreakpoints(SetDataBreakpointsArguments arguments)
    {
        List<DataBreakpointRequest> requests = [];
        foreach (DapDataBreakpoint breakpoint in arguments.Breakpoints ?? [])
        {
            if (breakpoint.AccessType is not (null or "write"))
            {
                throw new DebuggerException(DebuggerWords.DataStopsAtWrite(breakpoint.AccessType));
            }
            requests.Add(new DataBreakpointRequest(breakpoint.DataId,
                string.IsNullOrWhiteSpace(breakpoint.Condition) ? null : breakpoint.Condition,
                string.IsNullOrWhiteSpace(breakpoint.HitCondition) ? null : breakpoint.HitCondition,
                string.IsNullOrEmpty(breakpoint.LogMessage) ? null : breakpoint.LogMessage,
                breakpoint.Suspend ?? string.IsNullOrEmpty(breakpoint.LogMessage)));
        }
        List<DataBreakpointResult> results = await Locked(() => debugger.SetDataBreakpoints(requests));
        return new SetDataBreakpointsResponse([.. results.Select(r => new DapBreakpoint { Id = r.Id, Verified = r.Verified, MessageWords = r.Message, Reason = r.Verified ? null : BreakpointReasons.Failed })]);
    }

    private async Task<ExceptionInfoResponse> ExceptionInfo(ThreadArguments arguments)
    {
        ExceptionInfo info = await Read(() => debugger.ExceptionInfo(new ThreadId(arguments.ThreadId)));
        return new ExceptionInfoResponse
        {
            ExceptionId = info.ExceptionId,
            DescriptionWords = info.Description,
            BreakMode = info.BreakMode switch
            {
                ExceptionBreakMode.Never => DapBreakModes.Never,
                ExceptionBreakMode.Always => DapBreakModes.Always,
                ExceptionBreakMode.UserUnhandled => DapBreakModes.UserUnhandled,
                _ => DapBreakModes.Unhandled,
            },
            CaughtIn = info.CaughtIn is { } caught ? new DapExceptionCatch(caught.Method, caught.Path, caught.Line) { MethodWords = caught.MethodWords } : null,
            Code = info.Code,
            Details = info.Details is { } details ? ToProtocol(details) : null,
        };
    }

    /// <summary>Asks the client to start the program in its terminal, held at its start for the debugger to take hold of,
    /// and answers with its process. Asked from inside configurationDone, under the engine's lock, so a client that never
    /// answers fails the request after <see cref="RunInTerminalLimit"/> rather than holding the engine for good.</summary>
    private async Task<int> RunInTerminal(LaunchInfo launch)
    {
        string programForTitle = launch.StandsInFor ?? (launch.Program is "dotnet" ? launch.Arguments[0] : launch.Program);
        // The program waits at startup for the debugger to attach and let it go, its recorder loaded where it records.
        Dictionary<string, string> env = new(launch.Env);
        if (launch.StandsInFor is null)
        {
            debugger.RecordFromStart(env);
            foreach ((string name, string value) in HeldStart.Variables(changeable: false))
            {
                env[name] = value;
            }
        }
        RunInTerminalArguments arguments = new(
            launch.LaunchRequestConsoleType switch
            {
                LaunchRequestConsoleType.IntegratedTerminal => RunInTerminalKinds.Integrated,
                LaunchRequestConsoleType.ExternalTerminal => RunInTerminalKinds.External,
                _ => throw new ArgumentOutOfRangeException(nameof(launch), $"Invalid console type for runInTerminal: '{launch.LaunchRequestConsoleType}'"),
            },
            $"{Path.GetFileName(programForTitle)} [DEBUG]",
            launch.Cwd,
            [launch.Program, .. launch.Arguments],
            env);
        using CancellationTokenSource limit = new(RunInTerminalLimit);
        RunInTerminalResponse response;
        try
        {
            // The connection reads the answer on a thread of its own, so this wait never holds up the read that brings it.
            response = await connection.RequestAsync<RunInTerminalResponse>(DapCommands.RunInTerminal, arguments, limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (limit.IsCancellationRequested)
        {
            throw new DebuggerException(DebuggerWords.TerminalNotStarted(Path.GetFileName(programForTitle), Durations.Words(RunInTerminalLimit)));
        }
        catch (DapException refused)
        {
            throw new DebuggerException(DebuggerWords.TerminalRefused(Path.GetFileName(programForTitle), refused.Why), refused);
        }
        // VS Code answers with no process for its terminals (microsoft/vscode#61640).
        return response.ProcessId ?? throw new DebuggerException(DebuggerWords.TerminalGaveNoProcess);
    }

    private void RequestShutdown()
    {
        if (Interlocked.Exchange(ref shutdownRequested, 1) == 0)
        {
            log?.Invoke("Shutdown requested");
            ShutdownRequested?.Invoke();
        }
    }

    /// <summary>A read of the stop (its threads, frames, values, an evaluation): it waits behind every other request, and its
    /// evaluations give way to one that leaves the stop.</summary>
    private async Task<T> Read<T>(Func<Task<T>> work)
    {
        using (await debugger.DapRequestAndRuntimeEventLock.ReadLockAsync())
        {
            await debugger.DrainRuntimeEventQueue();
            debugger.Reading = true;
            try
            {
                return await work().ConfigureAwait(false);
            }
            finally
            {
                debugger.Reading = false;
            }
        }
    }

    private async Task<T> Read<T>(Func<T> work)
    {
        using (await debugger.DapRequestAndRuntimeEventLock.ReadLockAsync())
        {
            await debugger.DrainRuntimeEventQueue();
            return work();
        }
    }

    /// <summary>A request that leaves the stop (a continue, a step, a disconnect, a terminate): it goes ahead of the reads still
    /// waiting, which then find the program gone on, and the read under way is told as it comes, so it evaluates no more and
    /// leaves the evaluation it runs to the program.</summary>
    private async Task Leave(Func<Task> work)
    {
        // In line first, so nothing the read under way does as it gives way gets the lock before this.
        Task<IDisposable> locking = debugger.DapRequestAndRuntimeEventLock.LockAsync();
        debugger.Leaving();
        IDisposable held;
        try
        {
            held = await locking;
        }
        finally
        {
            debugger.Left();
        }
        using (held)
        {
            await debugger.DrainRuntimeEventQueue();
            await work().ConfigureAwait(false);
        }
    }

    /// <summary>A disconnect: as <see cref="Leave"/>, but answered too where the program is gone and the engine still waits on it.</summary>
    private async Task LeaveOrGoneAsync(Func<Task> work)
    {
        Task left = Leave(work);
        if (await Task.WhenAny(left, debugger.Unanswering) != left)
        {
            log?.Invoke("Disconnect: answered while the engine waits on a program that is gone");
            UnawaitedWork.Dismiss(left);
            return;
        }
        await left;
    }

    private async Task<T> Locked<T>(Func<Task<T>> work)
    {
        using (await debugger.DapRequestAndRuntimeEventLock.LockAsync())
        {
            await debugger.DrainRuntimeEventQueue();
            return await work().ConfigureAwait(false);
        }
    }

    private async Task<T> Locked<T>(Func<T> work)
    {
        using (await debugger.DapRequestAndRuntimeEventLock.LockAsync())
        {
            await debugger.DrainRuntimeEventQueue();
            return work();
        }
    }

    private async Task Locked(Func<Task> work)
    {
        using (await debugger.DapRequestAndRuntimeEventLock.LockAsync())
        {
            await debugger.DrainRuntimeEventQueue();
            await work().ConfigureAwait(false);
        }
    }

    private async Task Locked(Action work)
    {
        using (await debugger.DapRequestAndRuntimeEventLock.LockAsync())
        {
            await debugger.DrainRuntimeEventQueue();
            work();
        }
    }

    private DapBreakpoint ToProtocol(BreakpointManager.BreakpointInfo breakpoint, bool isEvent)
    {
        bool bound = breakpoint is { IsFunctionBreakpoint: false, Verified: true };
        DapSource? source = isEvent
            ? (bound ? new DapSource { Path = breakpoint.FilePath, Name = Path.GetFileName(breakpoint.FilePath), SourceReference = 0 } : null)
            : new DapSource { Path = breakpoint.FilePath };
        return new DapBreakpoint
        {
            Id = breakpoint.Id,
            Verified = breakpoint.Verified,
            Line = breakpoint.IsFunctionBreakpoint ? null : LineOut(breakpoint.Line),
            Column = bound && breakpoint.Column is int column ? ColumnOut(column) : null,
            EndLine = bound ? LineOut(breakpoint.EndLine) : null,
            EndColumn = bound && breakpoint.EndColumn is int endColumn ? ColumnOut(endColumn) : null,
            Offset = isEvent && bound ? 0 : null,
            MessageWords = breakpoint.Message,
            Reason = breakpoint.Refused || breakpoint.Unbindable ? BreakpointReasons.Failed : breakpoint.Verified ? null : BreakpointReasons.Pending,
            Source = source,
        };
    }

    /// <summary>A recorded moment as the protocol says it.</summary>
    private DapMoment ToProtocol(RecordedMoment moment) => new(moment.Index, moment.Kind switch
    {
        MomentKind.Call => DapMomentKinds.Call,
        MomentKind.Return => DapMomentKinds.Return,
        MomentKind.Thrown => DapMomentKinds.Thrown,
        MomentKind.Caught => DapMomentKinds.Caught,
        _ => DapMomentKinds.Passed,
    }, moment.ThreadId, moment.At.Ran.TotalMilliseconds, ToProtocol(moment.Place), moment.Depth, moment.Said)
    {
        Held = moment.At.Held.TotalMilliseconds,
        CalledAt = moment.CalledAt is int line ? LineOut(line) : null,
        FirstThrown = moment.FirstThrown,
    };

    /// <summary>The recorded calls of a thread's run (every run's without one), each moment's values read as asked.</summary>
    private RecordedCalls CallsIn(int? threadId)
    {
        RecordedTimeline timeline = debugger.Timeline(threadId);
        return new RecordedCalls([.. timeline.Moments.Select(ToProtocol)], timeline.StopDepth, index => debugger.ValuesAt(index) is { } read
            ? new KeptCall([.. read.Rows.Select(row => new KeptValue(row.Name, row.Value, row.Type))], read.Caller is { } caller ? ToProtocol(caller) : null)
            : null);
    }

    private DapStackFrame ToProtocol(StackFrameInfo frame) => new()
    {
        Id = frame.Id,
        Name = frame.Name,
        NameWords = frame.NameWords,
        ShortName = frame.ShortName,
        Line = LineOut(frame.Line),
        EndLine = frame.EndLine is int endLine ? LineOut(endLine) : null,
        Column = ColumnOut(frame.Column),
        EndColumn = frame.EndColumn is int endColumn ? ColumnOut(endColumn) : null,
        Source = frame.Source is not null ? new DapSource
        {
            Path = frame.Source,
            Name = Path.GetFileName(frame.Source),
            SourceReference = frame.Library?.Reference ?? 0,
            SourceLink = frame.Library?.SourceLink,
            Assembly = frame.Library?.Assembly,
            Checksums = frame.Library?.Checksum is { } sum ? [new DapChecksum(sum.Algorithm, sum.Hash)] : null,
        } : null,
        MethodLines = frame.MethodLines is { } own ? [.. own.Select(lines => new DapLines(LineOut(lines.First), LineOut(lines.Last), lines.Nested ? true : null))] : null,
        PresentationHint = frame.IsOwn ? null : FrameHints.Subtle,
        IsResolved = frame.IsResolved,
        DecompiledSourceInfo = frame.DecompiledSourceInfo is { } decompiled
            ? new DapDecompiledSource(decompiled.TypeFullName, new DapAssembly(decompiled.Assembly.AssemblyPath, decompiled.Assembly.Mvid), decompiled.CallingUserCodeAssemblyPath)
            : null,
    };

    /// <summary>A thread as the protocol carries it: by the name the program gave it, or the debugger's words for it, or
    /// as the protocol names a thread unnamed.</summary>
    private static DapThread Thread(int id, Words? name) => name switch
    {
        null => new DapThread(id, "<No Name>"),
        { IsVerbatim: true } named => new DapThread(id, named.English),
        _ => DapThread.Named(id, name),
    };

    /// <summary>A snapshot's capture, or a recorded moment's, as the protocol carries it.</summary>
    private SnapshotEvent ToProtocol(Snapshot snapshot) => new()
    {
        BreakpointId = snapshot.BreakpointId,
        ThreadId = snapshot.ThreadId,
        ThreadName = snapshot.ThreadName?.English,
        ThreadNameWords = snapshot.ThreadName is { IsVerbatim: false } words ? words : null,
        At = snapshot.At,
        PausedMilliseconds = snapshot.Paused.TotalMilliseconds,
        Frames = [.. snapshot.Frames.Select(f => new DapSnapshotFrame(ToProtocol(f.Frame), f.Locals))],
        Values = snapshot.Values.ToDictionary(v => v.Key, v => (IReadOnlyList<DapVariable>)[.. v.Value.Select(value => ToProtocol(value, false))]),
        Asked = [.. snapshot.Asked.Select(value => ToProtocol(value, false))],
        Cut = snapshot.Cut,
    };

    private async Task<ReadMemoryResponse> ReadMemory(ReadMemoryArguments request)
    {
        if (!MemoryAddresses.TryParse(request.MemoryReference, out ulong start)
            || !MemoryAddresses.TryOffset(start, request.Offset ?? 0, out ulong address))
        {
            throw new DapException(DapCommands.ReadMemory, DebuggerWords.AddressOutsideSpace);
        }
        try
        {
            byte[] bytes = await Read(() => debugger.ReadMemory(address, request.Count));
            int unread = request.Count - bytes.Length;
            return new ReadMemoryResponse(MemoryAddresses.Show(address), bytes, unread == 0 ? null : unread, debugger.MemoryPointerSize, BitConverter.IsLittleEndian);
        }
        catch (InvalidOperationException refused)
        {
            throw new DapException(DapCommands.ReadMemory, DebuggerException.Of(refused));
        }
    }

    /// <summary>Why an evaluation failed without the "error: " a row's value begins with, as a refusal says it.</summary>
    private static Words Unprefixed(Words failure) => failure.Keep() is { Key: nameof(DebuggerWords.EvaluationError), Arguments: [{ Words: { } why }] }
        ? Words.Of(why, typeof(DebuggerWords).Assembly) : failure;

    private static DapVariable ToProtocol(VariableInfo variable, bool memory) => new()
    {
        Name = variable.Name,
        NameWords = variable.NameWords,
        EvaluateName = variable.EvaluateName,
        Value = variable.Value,
        ValueWords = variable.Failure,
        Type = variable.Type,
        PresentationHint = ToProtocol(variable.PresentationHint),
        VariablesReference = variable.VariablesReference,
        MemoryReference = memory ? variable.MemoryReference : null,
        Mark = variable.Mark,
    };

    private static DapPresentationHint? ToProtocol(VariablePresentationHint? hint)
    {
        if (hint is not { } h)
        {
            return null;
        }
        string? kind = h.Kind switch
        {
            null => null,
            PresentationHintKind.Property => PresentationHintKinds.Property,
            PresentationHintKind.Method => PresentationHintKinds.Method,
            PresentationHintKind.Event => PresentationHintKinds.Event,
            PresentationHintKind.Class => PresentationHintKinds.Class,
            PresentationHintKind.Data => PresentationHintKinds.Data,
            PresentationHintKind.Virtual => PresentationHintKinds.Virtual,
            _ => throw new ArgumentOutOfRangeException(nameof(hint), h.Kind, null),
        };
        IReadOnlyList<string>? attributes = h.Attributes switch
        {
            null or AttributesValue.None => null,
            AttributesValue.FailedEvaluation => [DapAttributes.FailedEvaluation],
            AttributesValue.FailedNeedingThreads => [DapAttributes.FailedEvaluation, DapAttributes.NeedsThreads],
            AttributesValue.ReadOnly => [DapAttributes.ReadOnly],
            _ => throw new ArgumentOutOfRangeException(nameof(hint), h.Attributes, null),
        };
        string? visibility = h.NotPublic switch
        {
            null => null,
            true => DapVisibilities.Private,
            false => DapVisibilities.Public,
        };
        return new DapPresentationHint(kind, attributes, visibility, h.Lazy);
    }

    private static DapExceptionDetails ToProtocol(ExceptionInfo.ExceptionDetails details) => new()
    {
        Message = details.Message,
        TypeName = details.TypeName,
        FullTypeName = details.FullTypeName,
        EvaluateName = details.EvaluateName,
        StackTrace = details.StackTrace,
        InnerException = [.. details.InnerException.Select(ToProtocol)],
        FormattedDescription = details.FormattedDescription,
        HResult = details.HResult,
        Source = details.Source,
    };

    private static string StopReason(string reason) => reason.ToLowerInvariant() switch
    {
        StopReasons.Step or StopReasons.Breakpoint or StopReasons.Exception or StopReasons.Pause or StopReasons.Entry or StopReasons.Goto
            or StopReasons.FunctionBreakpoint or StopReasons.DataBreakpoint or StopReasons.InstructionBreakpoint => reason.ToLowerInvariant(),
        _ => StopReasons.Unknown,
    };

    private int LineIn(int line) => linesStartAt1 ? line : line + 1;

    private int LineOut(int line) => linesStartAt1 ? line : line - 1;

    private int ColumnIn(int column) => columnsStartAt1 ? column : column + 1;

    private int ColumnOut(int column) => columnsStartAt1 ? column : column - 1;
}
