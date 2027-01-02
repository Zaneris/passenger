# The profiler

- `Passenger.Profiler`: a trace reaches TraceEvent only as a stream Passenger opened (`Snapshot.Opened`), its failures
  `TraceFailures`; a sample's time is `Snapshot.SampleMs`, from the sampler's passes, a call tree's shares
  `CallTree.Share`; an up-down counter there before the session tells its change alone (`MetricKind.Change`); a heap
  is held to `HeapGraph.Room` and dumped by Passenger's own `DumpTool`; Profile's program ends through
  `ProfiledProgram.Kill`; its Azure packages stay carried and its DAC stays loaded once used.
- A game's frames are its engine's (`GameProfile.Kind`), shown by its `GameFramesLook`. The sampler catches a thread only at
  a safe point, so a short method an engine calls has returned to native code by then: of 1,331 ms Unity timed in one, 7
  were sampled. What an engine's profiler times is never replaced by, or added to, the samples.
- **A method is named only through `ProfiledNames`** (`ProfiledName.Written` in a row, `Whole` in a tip and for agents);
  `Name` stays the trace's, which it is looked up by.
- **Lines.** A frame's IL offset is `CodeMaps`', never TraceEvent's `ILOffset`: a caller's address is the one its call
  returns to, in optimized code the next statement's, and a map is its code's by the method's id and its version (each
  tier has its own; at a recording's end it comes before its code). A method's lines are read only from the build the
  trace ran (`MethodCode.Build`), the person's own code told by its files (`MethodSources.LinesAsync`).
- What is kept of a recording beside its trace is `SnapshotFacts`, in the App's `SnapshotsState`; two are compared only
  by `RunComparison`, by times only where both programs ran to their own end, the person's own code told by its modules
  (`MethodSources.OwnAmong`), as an earlier build's lines are gone.
- **EventPipe.** A session enabling a managed EventSource as a program before .NET 11 RC starts hangs it
  (dotnet/runtime#119014), and .NET 11 answers a session's start before it turns it on: every live session starts
  through `SessionStarts`. .NET 10's LoggingEventSource takes no `:Level` (`LiveRequests.LogsSpec`);
  MetricsEventSource's CollectionStart reaches TraceEvent as `Collection/Start`; a program the debugger holds answers
  no session (`Refusals.PausedInDebugger`); an `EventListener`'s session drops what overflows unsaid.
