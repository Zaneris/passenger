# Tests

Tests drive the IDE whole, headless (`tests/Passenger.Tests`): real keys by Rider's macOS keymap (`EditorRig`),
clicks, files on disk. Pure logic (no window, process, network or clock) is unit tested in
`tests/Passenger.UnitTests`, seeded where random, never end to end. A test's name says what holds; its failure message
names the consequence. **A test never checks exact wording** (the owner's rule): it checks behavior and structure,
which row, refusal, tip or status is there by its resource key, `Words` member, action id or kind, and where words
must be compared, the same resource the code shows, never an English literal; a wording change never touches a test
(#3306).

**Tests must earn their place** (#2095): a new check joins a flow as a step (`Flow`: steps in turn sharing one window,
ended by the first failure or skip; a step dispatching into the headless session deadlocks in an [AvaloniaFact] flow)
or a table as a row (`Cases`). A port is held to the program it follows over seeded random inputs (`VimTests`,
`GitDifferentialTests` and their kind).

**The gate** (`[Gate]`, and every unit test) blocks CI and a release: a test enters it only with a clean record on CI on
all three systems, no measured time or allocation bound and no container, real-Aspire or Node.js need, guarding a core
flow; one that fails there for a test's reason leaves it until rewritten. Every other test is in the report lane, whose
failures never fail a run but each become a `ci-report` issue. `BannedSymbols.txt` bans driving internals directly
(`Rig.cs` excepted), raising Click events (`Ui.Click` instead), fixed sleeps (`Thread.Sleep`, `Task.Delay`,
`Screenshot.Pump`) outside `Waiting` and `Ui`, `GC.GetTotalMemory` (`HeldBytes.Of`) and `Process.Kill`
(`ChildProcesses.Kill`, `OwnProcess`). The long random editing session checks every key against a string model: keep it
passing, never narrow it. Performance is held by what the UI thread allocates in a small case against a large one, never
by a time.

**Waits (#237).** A test waits for what it checks, however slow the machine. `Ui.Settle` (and `Press`, `Landed`,
`WaitFor` on it) waits until the IDE is quiet; `Ui.PumpUntil` runs the loop unsettled, for a program that keeps the
window busy; `Waiting.Until`/`Within` wait off the UI thread; a task's answer is read through `Ui.Await`; a test's own
work starts through `Waiting.Apart`; time that must pass is `Ui.Hold(time, why)`, `Ui.Stall` or `Waiting.For`. Not
waited for: a running program, the state store's 0.5 s write delay, the watcher's delay. Every limit is a `Deadline`
scaled by `TestRun.TimeScale` (`PASSENGER_TEST_TIME_SCALE`), the IDE's own waits by `PASSENGER_WAIT_SCALE`; a unit test
waits with the test's token alone (WaitLimitsTests). A timed wait the window's thread runs ends with what it waits on,
or it fails a later test once its dispatcher stopped; a test holding a server to not answering sets that server's
limits, never the run's. `FLAKES.md` records each CI failure's cause.

**Isolation.** A run keeps to its own folder (`TestRun`): state, logs, sockets, Git configuration, NuGet's home, user
secrets, templates, themes, Godot's user folders (`PersonsGodot` fails a run that writes the person's). It never
reaches nuget.org (local feeds, `TestRun.Feedless`, the restore-only `tests/*Graphs`, which name every package their
test apps resolve: a CI cache restored by key prefix hides one missing), GitHub, Open VSX, registries, symbol servers
or the person's Passenger (`PASSENGER_START=headless`). After each window test its windows close, what they started is
waited out (`TestsLeaveNothingBehind`) and the settings it left in force are put back (`ProcessSettings`); on macOS
its builds use no compiler server, which locks in TMPDIR and listens in /tmp (`TestRun.SharedCompilationVariable`);
each takes its own dispatcher (`UiThread.Own`). A plain `[Fact]` that needs a window goes through
`OpenWindows.InAppApartAsync`, never a `HeadlessUnitTestSession.Dispatch` of its own; a window left open fails the
test that left it. Unity's preferences are under `PASSENGER_UNITY_HOME`, its registry `PASSENGER_UNITY_REGISTRY`.

**Collections** (`Collections.cs`). Window tests run one at a time on the session's thread; beside them only
`DebugSession.Collection` and `Beside` classes. A class with a test held to a time, or one that cannot share the
machine, is `[Collection(Alone.Name)]`, run last alone (CollectionRulesTests), as is a unit test class unloading a load
context or making an event listener (AllocationCountTests). One that needs only its process to itself, as debugging
through the window or counting every thread's allocations does, is `[Collection(ProcessAlone.Name)]`: alone in its
process beside other processes, and Alone on CI. A class sharing one project derives from `SharedProject` (a new file
through `project.Write`, which ends the server unless `loadsAgain`); `MadeApps` and `RestoredFolders` hand a class's
later tests what its first made. xunit v3 calls only `DisposeAsync` on a class with both. A test asking nothing of C#
opens with `languageServer: false`.

**Runs.** `just test` deals every class outside Alone to N processes, then the Alone classes; `--plan` shows the deal.
A report class marked `[SameOnEverySystem]` runs on Linux alone on CI. On CI blame stops a test after test-shards.py's
`HANG` (10 min); locally `test-run.py` ends a process that starts or ends no test for as long. A test of minutes
begins `Limits.BeginHang`. The VMs: Windows on Arm `~/Documents/passenger-vm/vm-test.sh NAME FILTER` (no Node.js),
Ubuntu 26.04 ARM64 `vm-test-linux.sh NAME FILTER`.

**Helpers** (`Ui`, `Waiting`, `TestProjects`, `TestFolders`, `McpRig`, `Docker`; a rule test reads the sources through
`SourceFiles`): a click is `Ui.Click`; an action's keys `Ui.Shortcut(id)` or `Ui.Command(key)`, never "meta X"; a chord
one `Ui.Press(window, "control M , control S")`; multi-line edits `Typing.Replace`; a touch fling `Ui.Fling`, a drag
whose drawing is checked `Ui.DragDrawn`; a server's request or answer held by `LanguageServer.HoldNext`/
`HoldNextAnswer`, a typing pause by `Debounce.HoldOpen`; a terminal test acts once the prompt is below it
(`WaitForPromptBelow`); a dialog is held to `DialogButtonsTests.Check`; a diff is found through `OpenDiffs`, a test
never assuming a setting's value; a file standing in for a program is written by `StandInProgram.Write`, its record
through `TestFolders.RecordsCmd`/`RecordsSh` (RigRulesTests), leaving files a target writes as it found them (a new one
makes MSBuild skip the target); a test asking a shell empties TERM_PROGRAM; a process the test found by id ends through
`OwnProcess`.

**What a test needs, or skips saying why without:** a Linux container engine (label everything with `Docker.RunLabel`,
remove dead runs' leftovers, never prune or start or stop Docker Desktop, pull nothing large), Node.js (web languages),
Postgres's image, `PassengerAspireRuntime=true` (real AppHosts), Windows (WPF, data breakpoints on x64,
`DOTNET_ROOT_X86` for the 32-bit designer; a new SDK fails WpfXamlTests naming the `WindowsDesktopRefVersion` to pin),
an MSBuild node (`Processes.MSBuildNodesCounted`).

**Debuggees** (`tests/Debuggees`): tests find their lines by code (`Debuggees.Line`), so changing a line's code means
changing the tests that name it (a breakpoint binds the statement that starts first on its line, inside a lambda only
where the line starts in one: give the lambda's column); a thread a debuggee starts just before a stop can hold that
stop's evaluations, so stop once it has run a round (#599); `SelfDebuggingTests` finds its breakpoint by the code
`Refuse(why, RefusalPlace(action));` in MainWindow.Actions.cs.

**MCP tests** (`McpRig`) check a tool's answer, leaving the window's steps to the window's tests.