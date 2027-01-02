# Code under src

What every change of the code keeps to, whatever the area. An analyzer (PSG), a banned symbol or a rule test holds
most of it, and its failure names the way through.

- **Every program Passenger starts goes through `ChildProcesses`** (`Command`, `DotnetCommand`, `HelperCommand`,
  `DotnetQuestion`, `Kill`; `ConservingMemory` never for the debug adapter), so none outlives the IDE but what a
  person's program left running as it ended by itself (started through `LaunchPlan.Leaving` or
  `ChildProcesses.ThePersons`, let go of only by `ChildProcesses.Leave`) (`Lifeline`; an end command
  `ChildProcesses.AtIdeEnd`). A .cmd or .bat runs through `WindowsCommandLine.ThroughCmd`, never a cmd.exe line of a
  caller's own; a child is given its folder as the disk names it, PWD too, an SDK command for an untrusted folder
  working outside it (`DotnetFolder`); a child is read through `Output`/`Errors`/`Hear`, never `Begin*ReadLine`
  (banned), its text decoded by `ChildEncoding` (UTF-8, a line that isn't in the system's ANSI code page; the debugged
  program too), what a person types into it written through `ChildEncoding.ForTyping` (as its output last came beyond
  ASCII, UTF-8 before). Started elsewhere: the terminal's shell (Porta.Pty), vstest.console, Velopack's Update.exe, an
  agent's `--mcp-attach` Passenger (`StartApart`), the web view's helpers.
- **A folder's code runs only once it is trusted** (`WorkspaceTrust.Trusts`; in a Git repository its top,
  `WorkspaceTrust.FolderToTrust`): until then the project host refuses it, git runs without the repository's programs,
  hooks or filters and reaches no remote (`UntrustedGit`: settings through GIT_CONFIG_COUNT, never `-c`; the working
  tree by GIT_WORK_TREE, never GIT_DIR, which skips safe.directory), and TypeScript, ESLint, Prettier, headless Godot,
  previewers, a global.json's dotnet, BuildKit checks and restores ask first. An action that would run its code greys
  with `Refusals.Untrusted`, an agent's tool through `McpTools.Untrusted`; every MSBuild question passes
  `WorkspaceTrust.Check`, every build, container run and restart `BuildRunController.Untrusted`, never an action's
  greying alone. Only the person gives trust, never an agent's input (`AgentAsks.PersonsAlone`), as with every action
  only the person does (`ConfirmDialog.PersonsAlone`; `MainWindow.RefusedToAgentsInput`, `AskedByAgent`, never
  `ByAgent` alone); it is taken back only through `WorkspaceTrust.TakeBack`; a worktree is trusted only through
  `WorkspaceTrust.TrustsWorktree`; a no is kept by the folder the question named (`Decline`), and the person's last
  and nearest answer holds, over what a trusted solution lends too; trusting starts what was held back
  (`ProjectSession.Trust`), never a restart. A trusted solution's outside projects come through `WorkspaceTrust.Lend`,
  never a disk's root, the home folder or a folder above the open one, nor widened by a solution an agent wrote
  (`AgentReach.WroteFor`). A Passenger nobody sees and a test run trust every folder (`WorkspaceTrust.Ask`,
  `--untrusted`). A question opens over `MainWindow.Frontmost`, never the main window behind a dialog.
- **No secret on a command line** (any process can read it): give it through the environment, or don't make it.
  Secrets are masked everywhere by one rule, `ContainerSecrets` (`ChildProcesses.Shown`; an agent's answer carrying
  another program's words `PassengerTools.Masked`, an IDE error's `IdeErrors.Masked`); an AppHost dashboard's login
  reaches the browser only through `DashboardLogin`.
- **An identifier is named from its home** (`[IdentifierHome]`), never written as text elsewhere (PSG0001).
- **Async is awaited** (PSG0002 to PSG0004); a caller that must stay synchronous goes through `Synchronously.Run` or
  Core's `Blocking.Until`, saying why.
- **Thread-pool work goes through `BackgroundWork`** (`Run`; `Debounce`, not a `DispatcherTimer`), so screenshots and
  tests wait for it; `Unheld`/`UnheldThread` for work that mustn't hold them, saying why (PSG0006); a synchronous
  Parallel loop through `ApartScheduler.ForEach` (PSG0010), a stream read for a session's life through `ApartStream`.
- **A catch-all is a boundary** that passes on what it caught (PSG0005); around the runtime's interop catch what
  `Failures.OfRuntime` names (`OfReading` for files and metadata).
- **A malformed flag or environment value is fatal**, never a silent default (`LaunchOptions.cs`).
- **Text a program reads is ordinal or invariant**, the choice written; the person's culture is only for words a
  person reads (PSG0019, PSG0020).
- **Work nothing awaits goes to `IdeErrors.Observe`** (`Core.UnawaitedWork.Observe` below the App), a fault no one is
  to hear to `UnawaitedWork.Dismiss`, a wait however it ended through `task.Ended()`; never a bare `_ =`,
  `ContinueWith` or a call left as a statement.
- **One threading rule.** Controls, documents, the window's `ProjectSession` and its parts, controllers and views
  belong to the UI thread (`UiThread.Check()` in entry points; an open text refuses a change from another,
  `TextDocument.HoldToThread`). Text, Vcs, Workspace, Packages, Lsp, Dap, Debugger and Profiler never reference
  Avalonia and raise events on any thread; Editor, Languages and Terminal on the UI thread. The App crosses from
  another thread only through `UiThread` (`Post`, `Marshal`, `InvokeAsync`), a load's bookkeeping (evaluations
  landing, the folder watcher's batches) posted below input, at Background, a batch of evaluations carried by its own
  projects (`ProjectFact`, `ReachFact`, `PathPlaces`), never a pass over every project per landing, a watcher's batch
  that may change the folder's read through `ProjectSession.ReadAgainHeard`, never `ReadAgain` on the window's thread.
- **A path read out of a program's or a file's text** (a frame, a compiler's message, a link, a PDB's document) is
  asked of the disk only where `FoundPaths.Askable` lets it (never a share's, a device's or one under an automount
  root; what a project's files name held too, `ProjectInputs`), and opened only through `FoundPaths.FileAsync`, off
  the window's thread, never `Askable` and `File.Exists` apart; made canonical by `FoundPaths.Canonical`, one of a
  shared `.passenger` too, a share's among those asked of its host only where the person opened it (`ShareFiles`).
- **Paths are canonical** (`PathNames.Canonical`, symlinks resolved): compare with
  `PathNames.Comparer`/`Same`/`IsUnder`, never `Comparison`; walk with `FoldersUnder`/`FilesUnder`; show with
  `PathNames.Shown`; a path below a folder is `PathNames.Relative`, never `GetRelativePath(…).Replace`; where one is
  once files moved, `PathNames.AfterMoves`.
- **`File.WriteAll…`** is banned under src/ (`src/BannedFileWrites.txt`) but in Passenger.WindowsForms, which stands in
  for those calls of somebody's app (BannedFileWritesTests).
- **Lines differ by reader.** Roslyn ends a line at a lone '\r', U+0085, U+2028 and U+2029, an XML reader at a lone
  '\r' only: every place crossing to a server, compiler, PDB or running app goes through `ServerLines`/`ServerPlaces`,
  never `new TextPosition(line, character)`; the debugger's lines through `Debugging/BuiltLines`.
- C#: explicit types over `var`, braces on every block, accessibility always written; the build fails on these and the
  rest.
- A comment speaks only of what it sits on, never how something else works, and says why, never what the next lines
  do. A file's or type's comment is at most 10 lines, a member's 5, and one inside a body 1 line, there only for a
  reason the code can't show (`just comments`).
- Code is written once: a run Find Code Clones finds again elsewhere (`CodeClonesRulesTests`, 80 tokens) is made one,
  or a copy's member says in its documentation why they are kept apart.
- **.NET.** A lambda shares its method's closure, so a handler outliving a session is a method, and one capturing a
  loop's local allocates at every pass, one that continues at once too, so such work is a method of its own;
  `ArrayPool.Shared` loses a thread's arrays at a Gen 2; `GC.GetAllocatedBytesForCurrentThread` counts an allocation
  context's unused rest at a background collection, so the unit tests collect blocking (#1355); on macOS the process
  culture comes from `LANG`/`LC_ALL`, and FileStream's shared flock is refused by a POSIX lock
  (`DatabaseFiles.KindOf`); DuckDB.NET keeps one instance per data source in its first open's configuration; a
  variable leaves the process's own environment only through `OwnEnvironment.Set`, Porta.Pty drops an empty one
  (`TerminalSession.Unsetting`); a shell's `&` starts a program with Ctrl+C's signal ignored, which all it starts
  inherit, so `ChildProcesses.TakeInterruptBack` stays the first thing in `Program.Start` (#3549); iOS has no Unix
  sockets.