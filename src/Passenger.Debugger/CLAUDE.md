# The debugger's engine

Passenger.Dap, Passenger.DebugAdapter, Passenger.DebugRelay and Passenger.Recorder are here too.

- `Passenger.Dap`, `Passenger.Debugger`, `Passenger.DebugAdapter`: a runtime's DBI or DAC that won't load said by
  `DebuggingLibraries`, never unloaded. On a device it runs through `Passenger.DebugRelay` (Rust), planned from the
  interop declarations in `Passenger.Debugger/Relay` (`RelaySession`); an in-memory module's image
  `ModuleImages.Read`, an app's metadata past `DeviceMetadata.Refused`.
- **The debugger's engine** (`ManagedDebugger`). The runtime's `DebuggerError` ends a session
  (`ManagedDebugger.HandleDebuggerError`). `EngineLock` is not re-entrant; never decompile under it; never leave
  `_stepper` set but inactive. Abort an evaluation past its time only where the abort takes, never rudely (#238);
  letting threads run voids every value read before, so an evaluation left running returns first
  (`LetAbandonedReturnAsync`): never Continue there. Before letting a program go, run it off patch and step stops (CET
  would fault it); a thread caught by a pause or another's stop is never moved there (`GuardsStacks`). One assembly in
  two load contexts is two modules at one base address: key by `ICorDebugModule`, bindings by `ModuleInfo`. After a Hot
  Reload update read a method's points, locals and IL at the frame's version; a thread is taken into the new code only as the
  runtime offers it (`GoOnInNewCode`), and at FunctionRemapComplete already stands at a patch there, where a breakpoint set
  then is never met. A stop's frames come from
  `EnumerateFramesForThread` and `TopFrame`, never `thread.ActiveFrame`, which may be hidden code (#1503). With Just My
  Code the runtime sends no first-chance event (`ThrownIn`); under load breakpoints and an exception's events come late
  (`RanOnPast`, `CatchFrame`). `Task.NotifyDebuggerOfWaitCompletion`'s breakpoint is no GC-safe point. On Windows the
  runtime asks the debugger of a Ctrl+C the program didn't take: `ControlCTrap` answers S_FALSE, or the key is
  swallowed. `PASSENGER_ENGINE_LOG=FILE` keeps the engine's log. A program asked to end is continued only from a stop
  that is shown; else its event's own handling lets it go.
- **A breakpoint by IL binds in the first copy of a loop the recorder laid twice** (#3794):
  each `ILCode.CreateBreakpoint` goes with `SetInCopies`, or with `Pin` where only calls to come can meet it.
- **A recorded call's lines and locals are worked out, never guessed** (`ReplayRun`, #3794): a read is taken only by the
  instruction that made it, so what finds.rs hands over and what `ReplayRun` follows are changed together, and
  RecordedLinesTests holds both to random programs. The recorder reads a signature or an instruction it knows or leaves
  the whole method as built (types.rs, finds.rs: None, never a default), and MovedAssembliesTests holds it to real
  assemblies. A value not surely that line's is unknown, never its last. What
  the person changes at a stop is told first (`SettleLines`), and code an update gave or that wasn't moved is
  `PlanFlags.Untold`: the runtime places a method's new code by the old one's map, which the recorder then tells anew.
- **The runtime finds a call's returned value by the IL it has now**, so in moved code `WatchReads` lists it instead.
- **The recorder never ends the program it is in**: what no object, local or stack surely holds, a returned reference above all,
  is read through `platform::copy_readable` each time, no page remembered, and only in the method `Header.Stepped` names.
- **What moved code reads by its address lies in the region, mapped apart from the runtime's code** (`platform::apart`), never
  in a static of the recorder's: about 1 GB above it, on x64 Windows, a breakpoint in such code ended the program (seen; that the
  JIT compiles the method twice there is the likely why).
- **.NET 11's `libmscordbi` crashes its debugger as the program ends**, on macOS and Linux (#3824, dotnet/runtime#139290):
  `KeepFromRuntimeExit` holds its pipe open and never returns from its exit callback, so ICorDebug is not shut down there;
  drop it once no .NET 11 is supported.
- **.NET Framework's programs** (#3700), on Windows alone: whatever its runtime does otherwise is a member of
  `DebuggedRuntime`, asked of the runtime the program was reached through, never a module's name or a target framework.
  Its own ICorDebug (`FrameworkDebugging`) starts the program, so in a terminal it is started onto the console
  `TerminalStandIn` keeps; it loads only in the program's own processor (`ProgramProcessors.RunsAs`), and refuses what
  is asked of a process before its CreateProcess event. A Windows PDB is read once, into a portable one (`WindowsPdbs`),
  by the Framework's own reader, which knows no ISymUnmanagedReader3.
- **A name a compiler made**, C#'s or Visual Basic's, is told and read only through `MadeName` (#3719), never by a sign
  looked for in it. An expression holds no `$` within a name, so Visual Basic's reach the evaluator's compilation as
  `SpelledNames` spells them, in a copy of the module's metadata; what looks one up there compares it so spelled.
  What its code names without a namespace, its project's imports among them, comes through `VisualBasicImports`.
- **The runtime under the debugger, recorder and profiler.** .NET 9 and 10's debugger reads the bytes before
  Thread.StartCallback's precode, a bus error at times: every program recorded or run with Hot Reload carries
  Passenger's startup hook first (`ThreadStartEntry`, `UpdateHandlerHook.Placing`). The DAC faults uncaught on a
  method table that isn't one, so nothing handed to it is a guess (`OwnTable`). The unwind enters the catching frame
  but never leaves it, so a recorded call closes at ExceptionUnwindFunctionLeave. A runtime-async thunk is passed no
  continuation (#2913). On Linux a continue may answer after the program ran on (`ProgramHolds.Unseen`).
