# Core, and what each system does

Each name is the one way for its thing.

- `Passenger.Core` (no UI): a command's program `Programs.Command`/`CommandIn` (never an `.exe` or `.cmd` name by
  hand), on the PATH `OnPath`/`FirstOnPath`, whether a file is one `Programs.Runs` or `FileLinks.LeadsToFile`, never
  `File.Exists`, where a link leads `FileLinks.End` (PSG0018); .NET's folder `Dotnet.Root`, a folder's own
  `Dotnet.Root(folder)`/`Host(folder)` (with no global.json version, the first installation whose newest SDK builds
  the .NET the folder's projects target, `Dotnet.Target`; a project host standing for a folder only while it takes the
  installation it was started for, `ProjectHost.StartedFor`), never `Dotnet.Host()`'s folder, `Dotnet.Root(folder)`
  being where its SDK is, which may hold no dotnet, and a PATH's `Dotnet.HostFolder(folder)`, and where a built
  program starts `Dotnet.Running` (the App's `ProgramRuntimes.Of`), as the folder's .NET may lack its runtime; what a
  shell's startup file gets `ShellPath.Of`, an earlier release's lines there gone only through `EarlierLines.TakeOut`;
  a request of a host `OutboundHttp` (`Streams.Bounded`); anything packed from outside `ZipEntries`,
  `Streams.Unpacking`, `PortablePdbs` (ArchiveRulesTests); Source Link `SourceLinkMaps`, a PDB's documents
  `MappedSources`; a Unix socket `SocketFolders`, the user's temporary folder `UserTemporary`; a file of the
  folder that may be a database `HeldFiles.Open`/`OpenRead`/`Copy`, as any handle closed on one drops its engine's lock
  (#4049); a C call `Libc`, a
  Windows one `Kernel32` (`ExecutableOf`, never `Process.MainModule`), `WindowLongs`, never `GetWindowLongPtrW`;
  `UserEnvironment`, never the registry by hand; whether a process runs `DotnetProcesses.Runs`, never `HasExited`
  (PSG0007), its variable `DotnetProcesses.VariableOf`; a PASSENGER_*_MS `EnvironmentValues.Milliseconds`, a host's
  stand-in `EnvironmentValues.Address`; a wait's limit `Deadline`, time between the IDE's own moments
  `Stopwatch.GetElapsedTime`, never `DateTime.UtcNow` or `Environment.TickCount64` (WallClockTests); a protocol's
  standard output `StandardOutput.Take`/`Log`/`GiveBack` (StandardOutputRulesTests); the version `Product` (`Named`,
  `ShortCommit`, `Program`); for agents and logs `Durations.Said`, `Sizes.Said`, `Numbers.Said` (PSG0011); a log below
  the App `PassengerLog`, never `IdeLog`; an MSBuild name `MSBuildNames`, what a build of .NET
  Framework's older projects lacks `NetFrameworkBuilds` (the files in src/Passenger.NetFramework/build, which a project
  of the SDK takes nothing of), a project whose package only Visual Studio's own steps make, a .vdproj among them,
  `VisualStudioProjects`, a property switch `PropertySwitch.Of`, never
  a `-p:` by hand (PropertySwitchTests); the bytes of a JSON file a person wrote or chose `Utf8Json.Read`, never
  `JsonDocument.Parse`; another program's JSON `JsonMembers`, never a bare `TryGetProperty` (PSG0008); a compiler-made name `CompilerNames`; a path in a project file `ItemPaths`, its items `ProjectItems`; a database project
  `DatabaseProjects.Is`, the frameworks a project is shown with `ProjectModel.ShownFrameworks`, never `TargetFrameworks`;
  work begun once however many ask `SharedWork`; the command key `CommandKey`, never `OperatingSystem.IsMacOS()` for
  it; a walk up parents `FoldersUp.From`/`Found`; a shell's kind `ShellKinds.Of` (`QuotedAsSh`), the login shell's
  environment `ShellEnvironment.OfAsync` (what it is asked to run is one line PowerShell and Nushell read as sh does: no
  `$` outside single quotes, no double quote), a program not found because it could not be read `Refusals.OrInShell`;
  a name written in C# `CSharpNames.Written`; a text cut short `TextCuts` (PSG0021); requests answered by number
  `PendingRequests`; a helper's memory bound `HelperMemory`; a library taken from a Linux system is listed in
  `tools/linux/libraries`. A path cut in words is `TextCuts.PathTo`. A share whose host is away has every file said not
  to be there at once: what acts on a file or folder gone asks `RemoteVolume.Of(path)?.Answers()` after it, off the
  window's thread, and keeps what it had where that is false, until `Back`. On the window's thread a file or folder of
  the open folder, or an open file (`EditorArea.FollowVolume`), is asked for through `RemoteVolume.Near` (`FileThere`, `FolderThere`; `Reaches` before work that asks
  much), never `File.Exists` alone, which stands still for 21 s as the host goes; a path taken as written meanwhile is
  kept nowhere.
- **Windows.** A plain move over a file another program has open is refused (`AtomicFile.Move`), as is a replace over
  a fresh file another program just opened; a write waits out a reader (`FileText.WhileHeldAsync`); a folder can't be
  renamed while a file under it is open (`MovingFolders`; what holds a file `FileHolders`), nor deleted while a
  process works in it (a worktree's Passenger ends as Git deletes its `.git`, `WorktreePassengers.Gone`), and MSBuild
  nodes outlive their launcher (`ChildProcesses.HoldFamily`). NTFS gives a file made again within 15 s the old
  creation time, and a same-length write within a clock tick keeps its last-write time (`FileSummaries.Rested`).
  `DotnetProcesses.Runs(id)` may say of a process just ended that it still runs, while a handle to it is held. A
  layered child window needs `src/Passenger.App/app.manifest`, the tests included; ConPTY passes a key's modifiers
  only by the kitty protocol (`TerminalKeys`). WinGet's validation starts every program an install leaves, so it
  carries only programs Passenger starts (`tools/package-win.sh`, #2989).
- **macOS.** Gatekeeper rejects a notarized app carrying another platform's Mach-O among its code: such files live in
  Resources (`CarriedFiles`, #1869), the web servers too, and codesign takes a carried folder with a dot in its name
  for a bundle, so every build refuses one (`src/CarriedFolders.targets`; `CarriedForWindowsAlone` names what only
  Windows loads); the "damaged" dialog is a broken seal, so tests never start a program inside an unsigned bundle.
  `hdiutil detach` goes by the disk, never the mount point (`AttachedImages.DetachAsync`). Avalonia takes the
  application's menu once (App sets it in `Initialize`) and its exporters refuse a second NativeMenu (`NativeMenus`).
  A `DispatcherTimer` or `Stopwatch` counts only time awake (`MainWindow.UpdateClock`). An x64 Passenger under Rosetta
  loads MSBuild only from an x64 SDK (`DOTNET_ROOT_X64`). A zombie gives no process info and KERN_PROCARGS2 withholds
  a system program's environment (`DotnetProcesses`); a starting runtime's FIFO is opened first (`StartupPipe`);
  `execv` waits for every other thread to end, and FSEvents leaves some of the lowest class, seconds late on a loaded
  Mac, so a process that becomes another (`McpProxy.Become`) holds no watch; a variadic libc call through P/Invoke
  loses its arguments on arm64; `poll` never says a named pipe's writer has gone; a Unix socket path holds 104 bytes;
  `Screen.Scaling` is 1 on Retina (`RenderScaling`) and `PointToScreen` is in points; `TryGetGlyphTypeface` answers an
  unknown name with Helvetica (`WindowFonts`); TMPDIR goes through the /var link, so a test's path is
  `PathNames.Canonical` and its project built by its real path.
- **Linux**: X11 tells a window's state only once its window manager took it (`IdeWindow.ShowsIn`, #2891); Ubuntu
  26.04's coreutils (uutils) refuse to run under another name, so a stand-in is a script; pkexec in a container
  reaches no polkit daemon (#3081).
- **Watchers.** .NET's watcher on macOS passes over FSEvents' dropped events and FSEvents falls minutes behind unsaid:
  a folder is watched only through `WatchedTree`, a lone file through `WatchedFile`, whose folder is read alone on
  Windows (`SharedWatch`), (its owner says what it writes first, `WatchedFile.Writing`), never a bare
  `FileSystemWatcher` (WatcherRulesTests; a test holds the system's word back by `WatchedTree.HoldBack`), each looked
  at again as a window comes in front (`MainWindow.AddLookingAgain`). A state folder inside the open folder is passed
  over by its canonical path (`LocalHistory.Open`); Local History's `changes.log` is shared by every Passenger,
  written only under `LocalHistory.HoldToChange`. `WatchLag`'s beat holds every `WatchedFile` not disposed, and its
  window with it (#3085). Windows never tells a folder's watch of that folder's own rename (`SharedWatch`'s `Above`)
  and refuses to rename a folder with a handle open below it, so a lone file is watched there through `SharedWatch`; a
  folder that moved is found by what it is, `FolderPlace`, never by name.
