# CLAUDE.md

Guidance for Claude Code in this repository: the rules, the commands, where things are and the traps the code doesn't
show. For how something works, read the code; Passenger's own MCP tools (below) are the quickest way. Every session
loads this file, so keep it short: a change adds a rule, a trap or a pointer where one is missing, in a line, never a
description of what the code does.

## What this is

**Passenger** is an IDE for C# and modern .NET (CoreCLR first: .NET Framework projects are
built, run and tested on Windows, never debugged (#2816); no Mono, Unity's Mono included; Unity on
CoreCLR, Unity 7's editor and its players, is in; the one exception, Blazor's WebAssembly half debugged through the
runtime's browser debug proxy, #586), written in C# on .NET 11 with an Avalonia 12 UI, for Windows, macOS and Linux.
v0.3.0 shipped; the Backlog (https://github.com/Zaneris/passenger/milestone/2) holds what's next. Each issue says
**Now:**, **The aim:** and **Done when:**; read it before anything larger than a fix, and close or tick it when it
lands. A new feature is the best Passenger can make it, never a copy of another IDE's; only its keys follow Rider's
keymaps (their files are in the jars of `~/Applications/Rider.app`).

**Consistency is key.** Each thing is done one way, IDE-wide: what several places share is one mechanism, declared once
and applied the same everywhere (a shared helper, base style, token or declaration, held by a rule test), never written
again per place.

## Commands

```sh
just build                 # Debug build of Passenger.slnx; warnings are errors
just run [PATH] [args]     # the IDE on a folder or file (--file F, --caret L:C, --theme T, --run|--debug [NAME])
just screenshot X.png ...  # the main window drawn off-screen to a PNG, after the steps given
just test [filter] [N] [--gate|--report]  # matching tests in N processes, then the Alone classes (tools/test-run.py);
                           # results and logs in artifacts/test-results/local; --plan shows the deal
just test-times RUN...     # rewrite tests/Passenger.Tests/TestTimes.json from CI runs (it deals CI's shards)
just publish RID           # self-contained Release build: osx-arm64, osx-x64, win-x64, win-arm64, linux-x64, linux-arm64
just package-mac [RID]     # the .dmg, signed by PASSENGER_SIGN_IDENTITY and notarized by PASSENGER_NOTARY_PROFILE when
                           # set, else ad hoc
just package-win [RID]     # Velopack's per-user installer; just package-linux [RID]: the .tar.gz with install.sh
just first-start-shots     # the first start's theme pictures, retaken in a version bump's commit (FirstStartPicturesTests)
just debug-relay [android] [apple]  # the debugger's relay into artifacts/debug-relay/<rid>/
just container-tools [RID] [--archive]  # the in-container tools into artifacts/container-tools
just notices               # fail naming any carried package the notices miss
just versions [--check]    # every pin and supported program against its maker's newest stable
just mcp [FOLDER]          # Passenger as an MCP server over a folder, from a clone of the last build
just mcp-call FOLDER TOOL [JSON]  # one MCP tool over a folder (a worktree) from the shell, its server kept
just site-shots [--language TAG]... [--at-once N] [--compare-starts] [SCENE...]  # site/images/<scene>-<dark|light>.webp
                           # retaken, several scenes at once (macOS, cwebp)
just site [--check | --widths [W...]]  # passenger-ide.net built into site/ from site-src; --check writes nothing
just words [--check]       # translations brought in step; --check, a release's gate, fails on any unfinished, on
                           # a unit an agent marked as a person's review, and on one left in English
just xlf status|export|import|check  # a translator's units by area (docs/translating/)
just godot-sweep [NAME...] # tools/godot-projects.json's Godot projects swept by a headless Passenger (report.md)
just win32-facts FOLDER    # what Windows told tests/Win32Asks, packed as Passenger.Win32 carries it
just comments | vim        # the comment lengths held; the pinned Vim that VimTests follows (tools/vim.sh)
just icons | file-icons | themes | unicode-widths | unicode-identifiers | unicode-joining | aspire-protocol | app-icon |
     godot-shader-types | godot-theme   # regenerate: what each makes comes only from its recipe
```

**Use Passenger on itself.** `.mcp.json` starts Passenger's MCP server over this repository (`tools/mcp.sh`, a clone of
the main checkout's last Debug build, which a landing in a worktree never rebuilds: build there and reconnect). Ask
Roslyn with `diagnostics`, `find_symbol`, `outline` and `usages`, debug the IDE's projects, and look at the window with
`app_screenshot` (`app` ide). Lines and columns count from 1. Anything it gets wrong is a Passenger bug.

**Look at UI changes** with a headless screenshot at `--scale 2` before calling them done (real Skia and real input,
never a window or the focus; it waits for background work):

```sh
artifacts/bin/Passenger.App/debug/Passenger . --file src/Passenger.App/App.axaml.cs --caret 12:5 \
    --key enter --type "var x = 1;" --key "shift+meta+left" --click 400,300 \
    --screenshot out.png --size 1400x880 --scale 2 --crop 320,76,900,500 --theme light
```

Steps: `--key` (as a US keyboard types it: `shift+4` is `$`), `--type` (one input, so completion opens only on a trigger
typed alone), `--click`, `--right-click`, `--middle-click`, `--hover X,Y` (logical units), `--click-name NAME` (a
control's name, else an action's id run as Find Action runs it; exit 2 if neither, naming the nearest ids), `--drag[-hold]`, `--wait MS`,
`--wait-for still|paused|ELEMENT` (what a step brings, `no ELEMENT`, `ELEMENT{Property>=N}`), `--picture PATH` (a picture partway),
`--set-language TAG`, `--set-theme T`, `--set-look`, `--set-scheme`, `--window-buttons`, `--untrusted`,
`--agent COMMAND` (an agent in the Terminal's Agent tab), `--offer-agents`; a step after one that opens a dialog goes to
the dialog. State is kept only where PASSENGER_SETTINGS names a folder (short on macOS: a socket path holds 103 bytes);
a Passenger with no state of its own reads the person's kept caches only through `StateDocument.KeptUnwritten`, never
`KeptNow` (#2851). Headless, dispatcher timers fire only inside a running frame (`Screenshot.Pump`, `Ui.WaitFor`).

**Build facts.** Everything builds under `artifacts/`. Package versions live only in `Directory.Packages.props` (each
kept pin saying why), shared properties only in `Directory.Build.props` (the version too). Packages come from nuget.org
alone at what each `packages.lock.json` pins: CI restores locked, so commit a rewritten lock file with its change; every
lock file holds all eight `RuntimeIdentifiers`, even a Windows-only project's. A path under `$(NuGetPackageRoot)` is
joined through `EnsureTrailingSlash` (`NUGET_PACKAGES` gives it as written). Every recipe and CI set
`AVALONIA_TELEMETRY_OPTOUT=1`. Every assembly of Passenger's is built for any processor (`tools/processors.py`). CI and
Release install exactly the SDK global.json names through `.github/actions/dotnet` (`tools/dotnet-sdk.py`,
`tools/workload-install.sh` at `WORKLOAD_SET`; ToolsRulesTests), so moving to a servicing release is one commit:
global.json's version, `WORKLOAD_SET` and the lock files a build on it rewrites. The App and the tests run with a 4 MB
`System.GC.Gen0MaxBudget`, so a young collection fits a 144 Hz frame. A servicing SDK also moves the Windows Forms
packs' `ContentHash` in `Passenger.FormsHost.csproj`. A helper takes files that match the app's from it
(`TakeAppCopies`); an assembly only a feature loads stands in Passenger.App.csproj's one `PublishReadyToRunExclude`
list.

## Rules

Where an analyzer (PSG, `src/Passenger.Analyzers/Rules.cs`), a banned symbol (`src/BannedSymbols.txt`) or a rule test
holds a rule, its failure names the way through, so the line here says the rule and its one way.

- **Native code is Rust** (the owner's rule): a cdylib or program per target, panic=abort, no third-party crate without
  saying why, built by cargo from its project's MSBuild target (`src/Cargo.targets`); C only where it absolutely has to
  be.
- **Never Microsoft's debugger (vsdbg) or anything of C# Dev Kit**, its pieces inside VS Code's C# extension
  (`.debugger`, `.roslynDevKit`, `.testDiscovery`) and `VSCodeDebugProtocol` included; nothing is copied out of an
  installed extension. Roslyn's server comes from NuGet; `Passenger.Dap` is the protocol.
- **No Avalonia Accelerate** (TreeDataGrid, DevTools: `DeveloperTools.TakeOut`); Avalonia.Controls.WebView, MIT, is
  allowed (#1078).
- **A supported program's version is written once**, in `tools/supported-versions.json` (code reads the generated
  `SupportedVersions`; ToolsRulesTests holds every other place to it); Aspire's lines through `AspireVersions` (`SupportedVersions.Aspire`), its pins held to `tested`; holds stay in `tools/versions.json`, one until right after a release naming it in `after`.
- **Every dependency, icon or asset has an open-source licence and an entry in `THIRD_PARTY_NOTICES.md`** in the same
  change (`just notices`; a new SPDX text in `tools/Passenger.Notices/Licenses`; a package inside Roslyn's server in its
  table). MIT first. The owner's exceptions: Visual Studio Telemetry and Utilities.Internal inside Roslyn's server, and
  the TextMate bundle licence.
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
  only the person does (`ConfirmDialog.PersonsAlone`; `MainWindow.RefusedToAgentsInput`, `AskedByAgent`, never `ByAgent`
  alone); it is taken back only through `WorkspaceTrust.TakeBack`; a worktree is trusted only
  through `WorkspaceTrust.TrustsWorktree`; a no is kept by the folder the question named (`Decline`), and the person's last
  and nearest answer holds, over what a trusted solution lends too; trusting starts what was held back
  (`ProjectSession.Trust`), never a restart. A trusted solution's outside projects come through `WorkspaceTrust.Lend`,
  never a disk's root, the home folder or a folder above the open one, nor widened by a solution an agent wrote
  (`AgentReach.WroteFor`). A Passenger nobody sees and a test run trust every folder (`WorkspaceTrust.Ask`,
  `--untrusted`). A question opens over `MainWindow.Frontmost`, never the main window behind a dialog.
- **No link to or download of software Passenger doesn't make** (the owner's rule): a missing SDK or program is named
  with the version needed, never an install, a download or a download page's link. Passenger runs the ecosystem's own
  commands (`dotnet workload install`, a package's own manager, NuGet restore), downloads its own pieces and reads data
  as data (Open VSX themes, JSON schemas, symbol servers); RefusalsTests holds sources, site and README to it
  (`SoftwareHomes`, `DataAddresses`, #3000).
- **No secret on a command line** (any process can read it): give it through the environment, or don't make it. Secrets
  are masked everywhere by one rule, `ContainerSecrets` (`ChildProcesses.Shown`; an agent's answer carrying another
  program's words `PassengerTools.Masked`, an IDE error's `IdeErrors.Masked`); an AppHost dashboard's login reaches the
  browser only through `DashboardLogin`.
- **Containers are ended by label** (`ContainerLabels`, a Compose project's `ContainerLabels.Ours`), never by `down` or
  `--remove-orphans`, which take the person's own; Aspire's unlabelled DCP containers through
  `AspireContainerOwnership`; persistent ones and the person's never.
- **Colours are tokens** (`Passenger.*` in `Theme/Tokens.axaml`, laid under every theme through `ThemeResources`), given
  in every theme (the others in Zaneris/passenger-themes, the tests' copy in `tests/Passenger.Tests/Themes`;
  `just themes`; one a theme may leave out in `ThemeFiles.Optional`, one that then takes another's in
  `ThemeFiles.Follows`). A theme file is read only through `ThemeFiles`
  (`docs/themes.md`), a VS Code theme as data only (`VsCodeThemes`), Open VSX only through `OpenVsx`, never Microsoft's
  Marketplace. A control drawing its own colours reads `Tokens.Brush`/`Find` as it draws and follows `Tokens.Follow`,
  its words' family `TextElement.GetFontFamily`, never a named one; the typefaces are `WindowFonts.Key` and
  `CodeFonts.Key`, the code's size `AppSettings.CodeSize()`, never `EditorFontSize`; no access keys; no font is carried
  for a language's script, and a language no installed face draws (`ScriptFonts.Lacking`) is never in force. The forms of letters languages
  share follow the language in force alone (`UiLanguage.Letters`, `LetterForms`), never a culture named beside them.
  UiRulesTests fails a colour or non-zero CornerRadius outside `Theme/`, an unmapped Fluent key
  (`Theme/FluentKeys.axaml`) and a colour short of WCAG AA on what Tokens.axaml says it is read on. A theme file this
  Passenger refuses is looked for in its source's history only through `ThemeHistory`; a title-bar widget's greyed
  words take `TitleBar.TextMuted`.
- **Words a person reads come from resources**: a `.resx` beside its home class makes them `Words` (`.Shown` for the
  person, `.English` for agents, logs and comparisons; PSG0012–PSG0017, another program's words passing only where
  `[VerbatimWords(why)]` marks the place); a control's or tip's through `ShownWords`/`TrimmedTip`, a view making its own words following the language through
  `ShownWords.Follow`, never `UiLanguage.Changed` (LiveChangesTests), kept in state `KeptWords`, a console's own line `OutputView.Say`; a failure a `RefusedException` or `IWordedFailure` (.NET's own
  through `SystemFailures.Of`, never its `.Message`); words crossing a process are keyed (`DapMessage`, the extension's
  `Wording`, `InContainer.LineOf`, `DesignerSays`, `InspectorSays`); a place in the window `PlacePath.Of`; a number,
  while, size or moment `Numbers.Words`, `Durations.Words`, `Sizes.Words`, `Moments.Words`; an enum's name
  `Words.Named`, code `Words.Code`; a list sorted by `Collation.Shown`, searched through `WordsMatch`. UiRulesTests'
  pseudo-locale run fails on English shown in any window. A generated words method takes its arguments in the English's
  order, so a call passes them by name; an ICU message writes a literal apostrophe beside a brace as `''`.
- **An identifier is named from its home** (`[IdentifierHome]`: action and tool window ids, DAP and LSP names,
  `McpTools`, each `PASSENGER_` variable, `TokenKeys`, `IconKeys`, `StyleClasses`, `VimKeys`), never written as text
  elsewhere (PSG0001).
- **Async is awaited**: no async void (PSG0002), no async lambda given to a void delegate (PSG0003), no blocking wait on
  a task (PSG0004); a caller that must stay synchronous goes through `Synchronously.Run` or Core's `Blocking.Until`,
  saying why.
- **Thread-pool work goes through `BackgroundWork`** (`Run`; `Debounce`, not a `DispatcherTimer`), so screenshots and
  tests wait for it; `Unheld`/`UnheldThread` for work that mustn't hold them, saying why (PSG0006); a synchronous
  Parallel loop through `ApartScheduler.ForEach` (PSG0010), a stream read for a session's life through `ApartStream`.
- **A catch-all is a boundary** that passes on what it caught (PSG0005); a catch around the runtime's interop takes what
  it can throw, `Failures.OfRuntime` (`OfReading` for files and metadata).
- **A malformed flag or environment value is fatal**, never a silent default (`LaunchOptions.cs`).
- **Text a program reads is cased, compared, sorted and matched with its choice written** (PSG0019): ordinal or
  invariant where a program or file reads it, the person's culture only for words a person reads; a fractional number or
  a moment is read or written with a provider (PSG0020); a `[GeneratedRegex]` ignoring case takes `CultureInvariant`.
- **A warning is fixed at its cause.** NoWarn, a pragma, a lowered severity, a suppression, an analyzer's baseline, or a
  raised budget or limit does not count as fixing it.
- **Work nothing awaits goes to `IdeErrors.Observe`** (`Core.UnawaitedWork.Observe` below the App), a fault no one is to
  hear to `UnawaitedWork.Dismiss`, a wait however it ended through `task.Ended()`; never a bare `_ =`, `ContinueWith` or
  a call left as a statement (IdeErrorsTests reads the built IL).
- **One threading rule.** Controls, documents, the window's `ProjectSession` and its parts, controllers and views belong
  to the UI thread (`UiThread.Check()` in entry points; an open text refuses a change from another,
  `TextDocument.HoldToThread`). Text, Vcs, Workspace, Packages, Lsp, Dap, Debugger and Profiler never reference Avalonia
  and raise events on any thread; Editor, Languages and Terminal on the UI thread. The App crosses from another thread
  only through `UiThread` (`Post`, `Marshal`, `InvokeAsync`), a load's bookkeeping (evaluations landing, the folder
  watcher's batches) posted below input, at Background, a batch of evaluations carried by its own projects (`ProjectFact`,
  `ReachFact`, `PathPlaces`), never a pass over every project per landing, a watcher's batch that may change the
  folder's read through `ProjectSession.ReadAgainHeard`, never `ReadAgain` on the window's thread.
- **A path read out of a program's or a file's text** (a frame, a compiler's message, a link, a PDB's document) is
  asked of the disk only where `FoundPaths.Askable` lets it (never a share's, a device's or one under an automount
  root; what a project's files name held too, `ProjectInputs`), and opened only through `FoundPaths.FileAsync`, off
  the window's thread, never `Askable` and `File.Exists` apart; made canonical by `FoundPaths.Canonical`, one of a
  shared `.passenger` too, a share's among those asked of its host only where the person opened it (`ShareFiles`).
- **Paths are canonical** (`PathNames.Canonical`, symlinks resolved): compare with
  `PathNames.Comparer`/`Same`/`IsUnder`, never `Comparison`; walk with `FoldersUnder`/`FilesUnder`; show with
  `PathNames.Shown`; a path below a folder is `PathNames.Relative`, never `GetRelativePath(…).Replace`; where one is
  once files moved, `PathNames.AfterMoves`.
- **Lines differ by reader.** Roslyn ends a line at a lone '\r', U+0085, U+2028 and U+2029, an XML reader at a lone '\r'
  only: every place crossing to a server, compiler, PDB or running app goes through `ServerLines`/`ServerPlaces`, never
  `new TextPosition(line, character)`; the debugger's lines through `Debugging/BuiltLines`. MCP's places are the
  editor's.
- **Writes go one way.** Every write first passes `EditorArea.ClearAsync` (what the person's Godot editor holds
  unsaved). A workspace file: `FileText.Save`; a file the IDE makes `SaveNew`/`SaveNewOnly`/`SaveOver`; one the window
  changes itself `MainWindow.ChangeFileAsync`, an export `MainWindow.ExportAsync`; a file landed byte for byte
  `LandedFiles`; one handed to git for a call `CommitFile`, never `GetTempFileName`; any other whole file
  `AtomicFile.Write`, one put in another's place `AtomicFile.Move`, never `File.Move(…, overwrite: true)` (PSG0009); a
  state file only the person may read `OwnFiles`, a file in a store of secrets the person's alone (`SecretStores`);
  never `File.WriteAll*` (banned). An open project, solution, nuget.config or props file is saved before Passenger
  writes it and loaded after (`SaveBeforeWriting`). Server edits pass `LineEndings.Fit` then `Indentation.Fit`.
- **A change of several files, or a move, is one command of global undo** (`EditorArea.Commands.Record`; `RecordWrites`
  for one that waits between writes): moves through `Recording.Move`, never a bare `EditorArea.MoveFile`; a delete kept
  by its move to the Trash (`Recording.Deleted`, `Trash.MoveAsync`/`PutBackAsync` across drives), never its bytes, and
  Git's files no commit has through `VcsController.MoveToTrash`, never deleted in Vcs; a copy `Recording.CopiedAsync`, a
  paste `MainWindow.PutAsync` (`Recording.PutBackAsync`); a closed file `Recording.Change`; a file opened for the change
  alone lent with `EditorArea.Lend(path, goes: true)`. The window follows only what a change made, moved or deleted
  (`ProjectSession.CameOrWent`), never a re-read of the folder; a change that may make or delete a file runs in
  `AssistContext.ChangeFilesAsync`.
- **Saves land in order.** A save Windows refuses while another program holds the file lands in the background
  (`FileText.Landed`); what hands files to another program (a build, Git, a restore, an agent) waits for it
  (`SaveAllLandedAsync`); a change writing closed files is done once its writes landed (`WorkspaceEdits.LandedAsync`).
  Text no save took is kept only through `UnsavedTexts` and `LocalHistory.KeepUnsaved`; whether a close is the
  system's is `SystemEnd.Ends`, never `CloseReason` alone.
- **A file shown read-only refuses every change** (`TextDocument.IsReadOnly`, set only by `OpenDocument`; by where it
  lies, open or not, `ReadOnlyFiles`): an action on it greys with `Refusals.ReadOnly`, an agent's change is refused up
  front, and why is said through `OpenDocument.Refused` and `CodeEditor.ReadOnlyWhy`.
- **State is a `StateDocument`** in the one `StateStore` (versioned, `Clamped`, merged, locked across processes, read
  off the UI thread), never a file of its own, and opened `unwritten` in a window keeping no state, one of a
  `.passenger` followed as others write it only through `FollowedDocument`; a cache path is
  `StateStore.Cache`/`CacheIn`; a renamed key moves in `IStateDocument.Renamed`. A new setting: an `AppSettings`
  property, its row and range in `Declared` at its place among its page's rows, a line in `MainWindow.Follow` or
  `SettingsStore.InForce`, a look's in `SettingsPreview.Over` and `MainWindow.OnPreviewChanged` instead; a row
  .editorconfig says over declares its keys (`SettingRow.Over`). A Settings row is an `OptionRow`, never a fixed
  `Width`; a number box comes from `NumberBoxes`; a setting a theme may default is a `ThemedChoiceSetting`
  (UiRulesTests). What a person arranged in a trusted folder is in its `.passenger` (`ProjectState.Place`,
  `PassengerFolder`, paths through `KeptPaths`), written only by a window on the person's own state
  (`StateStore.KeepsInFoldersAt`), made and moved into only by one the person sees (`StateStore.MovesIntoFoldersAt`);
  consent, secrets, caches and what a program made stay in the state folder (`RunSecretsState`, `DatabaseState.Split`,
  `EndpointDocuments`; the Commit window's holds wherever `ProjectState.CommitOf` says). Every new setting is
  classified in `AppSettings.ByRepository` or `NotByRepository`, one saying what Passenger keeps, sends or fetches
  declared `[KeepsOrSends]`; a repository's are read only through `RepositorySettings` (after .editorconfig, before
  the person's) and let go by `MainWindow.LetGoOfRepository`; team files only through `TeamFiles.Of`. On a Settings
  row a refusal is `OptionRow.Refusal`, its label's level `OptionRow.FirstLine`, Restore Defaults through
  `SettingMembers`.
- **Every action is an `IdeAction`** in the window's `ActionRegistry` (ids and keymaps in `AppActions.cs`): keys, menus,
  Find Action, context menus and MCP's `ide_action` all run it. `WhyNot` greys it with why, in `Refusals`' words
  (RefusalsTests fails a copy); titles come from the registry, one that asks more ending in "…", a menu item's keys only
  through `ActionRegistry.ShowKeys`; a menu opened from the keys only through `MenuKeys.Open`, Avalonia's own menu keys staying
  taken from the platform (`MenuKeys.TakeFrom`), as it closes a menu when they are let go; an action's file is `ActionContext.File`, a tab of no file `ActionContext.Shown`, a
  tool window's context `MainWindow.ToolContext`. Work that takes a while holds a `Working` (`ActionWork.Begin`), saying
  each stage, honouring `Stopping`, and tells what it came to (`Working.Tell`). Toolbar buttons bind with
  `ActionButtons.Bind`, a tool button greying through `ActionButtons.Greys` (UiRulesTests); the open folder is named by
  `MainWindow.FolderNamed`. Run, Debug, Profile and the gutter grey by one refusal,
  `RunConfigurations.ChosenWhyNotHere`.
- **An agent's paths are the open folder's** and, trusted, its solution's projects beside it (`ProjectSession.Reached`):
  every tool's path goes through `PassengerTools.Resolve` (`AgentReach`, `Refusals.OutOfReach`), its project through
  `PassengerTools.NamedProject`; only `open` and the debugger's places take any path, never a share's; a setting naming
  a program or a server, and whether Passenger checks for updates, is the person's (`AppSettings.PersonsAlone`).
- **An agent never takes the person's keys or brings a window forward** (`ActionRegistry.RunForAgent`,
  `DockHost.ShowBehind`); `AgentAsks` cancels an attached agent's focus moves and refuses its popups and modal dialogs
  (`Refusals.AsksThePerson`); a file it opens comes in a tab behind.
- **One way out to the system:** a browser only through `MainWindow.Browse`, a problem report `MainWindow.ReportProblem`
  (masked by `ReportPrivacy`), the file manager `ShowInFileManager`, the system's panel for a folder or file `Pickers`,
  the clipboard `ClipboardText`.
- **Shortcuts follow Rider's** Visual Studio (Windows) or Visual Studio OSX (macOS) keymap, and its VS Code and IntelliJ
  (`$default`, `Mac OS X 10.5+`) keymaps for those presets, resolved as IntelliJ does; a keypad key Rider binds beside a
  main key is bound too; a key IntelliJ gives two actions by place goes to one (`AppActions.KeysIn`). Mouse gestures
  take Rider's notation (`Keymap.Bind`); an editor asks its window's keymap and names no IDE action.
- **Workflows run only by hand** (the owner's choice): never `gh workflow run` unless the owner says; the one exception
  is `versions.yml`'s weekly `just versions --check`. Commit messages go through a file (`git commit -F msg.txt`):
  backticks in a `-m` string are zsh command substitution.

## Where things are

Projects in `src/`; `find_symbol` finds the rest from the names here. Each name is the one way for its thing; a
pointer's "never" is a rule.

- `Passenger.Core` (no UI): a command's program `Programs.Command`/`CommandIn` (never an `.exe` or `.cmd` name by hand),
  on the PATH `OnPath`/`FirstOnPath`, whether a file is one `Programs.Runs` or `FileLinks.LeadsToFile`, never
  `File.Exists`, where a link leads `FileLinks.End` (PSG0018); .NET's folder `Dotnet.Root`, a folder's own
  `Dotnet.Root(folder)`/`Host(folder)` (with no global.json version, the first installation whose newest SDK builds the
  .NET the folder's projects target, `Dotnet.Target`; a project host standing for a folder only while it takes the
  installation it was started for, `ProjectHost.StartedFor`), never `Dotnet.Host()`'s folder, `Dotnet.Root(folder)` being where its SDK is, which may hold no
  dotnet, and a PATH's `Dotnet.HostFolder(folder)`; a request of a host `OutboundHttp`
  (`Streams.Bounded`); anything packed from outside `ZipEntries`, `Streams.Unpacking`, `PortablePdbs`
  (ArchiveRulesTests); Source Link `SourceLinkMaps`, a PDB's documents `MappedSources`; a Unix socket `SocketFolders`,
  the user's temporary folder `UserTemporary`; a C call `Libc`, a Windows one `Kernel32` (`ExecutableOf`, never
  `Process.MainModule`), `WindowLongs`, never `GetWindowLongPtrW`; `UserEnvironment`, never the registry by hand;
  `WindowsCommandLine`; whether a process runs `DotnetProcesses.Runs`, never `HasExited` (PSG0007), its variable
  `DotnetProcesses.VariableOf`, Linux's stat `ProcStat`; a Mac bundle `MacBundles`; a PASSENGER_*_MS
  `EnvironmentValues.Milliseconds`, a host's stand-in `EnvironmentValues.Address`; a wait's limit `Deadline`, time
  between the IDE's own moments `Stopwatch.GetElapsedTime`, never `DateTime.UtcNow` or `Environment.TickCount64`
  (WallClockTests); a protocol's standard output `StandardOutput.Take`/`Log`/`GiveBack` (StandardOutputRulesTests);
  git's variables `GitVariables`; the version `Product` (`Named`, `ShortCommit`, `Program`); for agents and logs
  `Durations.Said`, `Sizes.Said`, `Numbers.Said` (PSG0011); `XdgFolders`; `FileNames`; a log below the App
  `PassengerLog`, never `IdeLog`; an MSBuild name `MSBuildNames`, a property switch `PropertySwitch.Of`, never a `-p:`
  by hand (PropertySwitchTests); another program's JSON `JsonMembers`, never a bare `TryGetProperty` (PSG0008); a search
  by halving `Sorted`; `VersionOrder.Newest`; a compiler-made name `CompilerNames`; `FileStamp`; a path in a project
  file `ItemPaths`, its items `ProjectItems`; work begun once however many ask `SharedWork`; the command key
  `CommandKey`, never `OperatingSystem.IsMacOS()` for it; a walk up parents `FoldersUp.From`/`Found`; a shell's kind
  `ShellKinds.Of` (`QuotedAsSh`), the login shell's environment `ShellEnvironment.OfAsync`; a name written in C#
  `CSharpNames.Written`; a text cut short `TextCuts` (PSG0021); requests answered by number `PendingRequests`; a
  helper's memory bound `HelperMemory` (all the machine gives but a reserve, an eighth and at least 1.5 GB, only against a
  helper growing without end, `HelperMemory.BoundOf`); a library taken from a Linux system is listed in
  `tools/linux/libraries`. A path cut in words is `TextCuts.PathTo`.
- `Passenger.Text`: the rope, `TextDocument`, editing commands as pure functions to an `EditPlan`, `FileText`; an XML
  value `XmlEntities`, never `SecurityElement.Escape`; a place held by an anchor (`AnchorAt`), never your own
  `TextEditing.Map*`; a line's ends and indent `TextNavigation`; `TextRange.Trimmed`; `BackslashEscapes.Read`;
  `TextEdit.Applied`; what two texts share `TextSnapshot.AlikeWith`; what a text search starts from `FindBar.Seeding`; Find in Files' reads `FileSearch` (`FileSummaries`,
  `MatchFilter.MayHold`).
- `Passenger.Editor`: `CodeEditor`, `Keymap`, `EditorActions`; a range drawn on a row `CodeEditor.Across`; a tab's width
  `Advances.TabFrom`, never a fixed width; Ctrl+wheel or a pinch over a view that zooms `WheelZoom` (the code's size, or Markdown's through `MarkdownSizes` over
  Shell.axaml's steps); a wheel turn over a view scrolled by rows `WheelSteps.Rows` (its lines read by the
  App's `SystemWheel`, Settings' own number put in the system's place by `SystemWheel.Choose`), never a step of the
  view's own (UiRulesTests); a chip `CodeEditor.DrawChip`; a shortcut's words `Keystroke.Display`; a font
  family named through `FallbackFonts`; the input method `ViewInputMethod`; the editor names no debugger, test or VCS
  concept (`IGutterColumn`, EditorRulesTests); a file's editors draw its one `DocumentDecorations`; a file's blocks only
  through `CodeBlocks` (`Language.Blocks`, `FoldList.Reaching`, `IBraceMatcher.DepthAt`), never counted from lines; a
  word's characters `WordCharacters`, never `char.IsLetterOrDigit` or `\w`; a character's columns
  `WideCharacters.Cells`; a pattern made from a repository's or a person's text runs `RegexOptions.NonBacktracking`, a
  regex's time limit is `TextSearch`'s. Vim mode (`Vim` over `IVimView`, taken by `CodeEditor.PressVim` before any
  keymap; what only the window can do a `VimRequest`, `MainWindow.Vim.cs`), is written from Vim's observed behaviour and
  help alone, never its source, and held to tools/vim.sh's pinned Vim by `VimTests`. A Vim option that is a setting is
  the setting itself (`number`/`relativenumber` are `VimOptions.Numbers` over `LineNumbering`, kept in step by
  `MainWindow.FollowEditorSettings`), never a copy of Vim's own. Where Vim and Neovim differ in a default, Vim mode takes
  Neovim's (the owner's call): Ctrl-A and Ctrl-X read numbers only through `VimNumbers` ('nrformats' bin,hex, which
  VimTests' Vim is set to).
- **A key costs what it changed, not the file's size**: keep it so. Wraps, rows, folds, hints and built lines move only
  where an edit reaches, carried through it (`FoldLines.Through`, `RowMap.Through`, `RangeSums`), never read again for a
  key; a highlighter keeps colours an edit didn't reach (`KeptColours`); a row is a retained visual
  (`CodeEditor.Rows.cs`) drawn again only where its key changed (FlingTests, ScrollingTests, RetainedRowsTests,
  LongTextTests).
- `Passenger.Languages`: C# by Roslyn's parser in-process, each open file's one syntax (`OpenDocument.Syntax`), every
  parse through `CSharpParsing.Parse`/`Changed`, never `ParseText` (Roslyn's parser recurses unchecked); the rest by
  TextMate grammars (`TextMateHighlighter`, `ScopeColours`). A new language: one `Language` entry, its grammar and a
  notices entry; compare entries, never names. Server folds only through `ServerFolds.AskAsync`; a recursive reader of a
  person's text goes through `DeepestNesting` and checks `StackLeft`; a finder never tells its answer inside a
  document's `Changed`. Brace folds are `FoldScan`, an outline Passenger reads itself `FileOutline.OfParts`; the app's
  C# runs on the server's Roslyn (`ReferenceRoslynServer`, `RoslynServerFolder.LendCompiler`; a test's analyzer
  `TestProjects.AnalyzersCompiler`).
- `Passenger.Xaml`: Passenger's own XAML core (no Avalonia; WPF shares it; not Avalonia.Ide.CompletionEngine): a file's
  URI `XamlProject.UriOf`/`PathIn`, a library's file an include names `XamlAssist.LibraryFileAsync`, never a fetch of
  its own, Reformat's one layout `XmlFormatter`, a value written as text read as its framework reads it only through
  `XamlValues` (its type through `XamlValues.ReadAs`: a nullable's held type, a source-named type's full name); one after
  the `{}` escape through `MarkupExtension.Unescaped`. MAUI's XAML is a dialect (`MauiDialect`,
  `XamlDialect`): a C# expression is the compiler's to check, mapped only through `MauiExpressionCode` and answered
  through the extension's `MauiExpressionDocument`, never its `.xsg.cs`; a reference pack
  `FrameworkDependencies.TargetingPacks`, never `<framework>.Ref`.
- `Passenger.Lsp`: the LSP client (StreamJsonRpc, whose types never leave the project); `LspDocument` (never a change
  between a "\r\n"'s halves; sends in turn, `LanguageServer.NotifyApart`); a request a server cancels by itself is
  asked again only in `LanguageServer.RequestAsync`; F#'s server takes messages sent together in any order, so its
  texts go whole, a save or close through `LanguageServer.NotifyAlone`, and a check ends at its own word
  (`PushPace.SaysWhenDone`); a server's file URI `DocumentUris.WrittenPath`; Roslyn's server's language
  `ServerLocales`, its load and restore lines read only through `LoaderWords` (in its own words, never its English
  alone; a reload settled by `LoadsEnded` too, a restore by `RestoreEnded`); a server title matched through
  `ServerTitles`, never by its English, its words to an agent `LspDocument.EnglishAsync`; a project-wide pull waits
  its project's turn (`RoslynSession.ProjectWideTurnAsync`); Roslyn's server (`RoslynServer.targets`); the web servers
  under `web/` (to move a pin: edit `WebServers/package.json`, `npm install --package-lock-only --ignore-scripts`, the
  notices' "Inside web/"). Visual Basic is carried beside the server at `RoslynVisualBasicVersion`
  (`tools/Passenger.RoslynPatch`'s `Carried`) and answered by the protocol alone (`LspDocument.IsVisualBasic`): what
  is C#'s own asks `IsCSharp`, never "not Razor". The server's languages are those `ServerLocales.NeverSpoken` leaves.
- `Passenger.Roslyn.Extension`: Passenger's handlers inside Roslyn's server (`src/Publicize.targets`); a handler reads
  the solution, never changes it; a root and its semantic model `SyntaxReads.BoundAsync`, a document by path
  `SyntaxReads.DocumentIdsOf`.
- `Passenger.Host`: MSBuild in a process per SDK and global.json (`ProjectHosts`, `DesignTimeBuilds`): a design-time
  build's global properties reach every build it runs, so never `UseAppHost=false`; a load problem crosses the server
  only through `ProjectDiagnostic.Logged`/`Read`; `hold` keeps design-time builds off while Passenger builds; a stale
  analyzer project's build is offered, never run (`AnalyzerBuilds.Stale`); file-based programs `ProgramFiles`; whether
  MSBuild reaches its nodes is `ProjectHosts.Nodes`, a round's left nodes ended only by `SessionProcesses`.
- `Passenger.Vcs`, `Passenger.Workspace`, `Passenger.Packages`: UI-free. Text edited in place: `JsonText`,
  `TomlTables`, `YamlScalars`, `CSharpLiterals`. Every git call but a clone goes through `Git.RunAsync<T>`, paths on
  git's input, never its command line; git in a folder that is gone answers `Git.Gone`, never "git is not installed";
  git's questions `GitAskPass`, GPG's `GpgLoopback`; the repository a path lies in `ProjectSession.RepositoryAtAsync`,
  what Git ignores of many files `ProjectSession.Ignored`; a revision's bytes `Git.BytesAtAsync`, never `git show`
  decoded as UTF-8; whether git stores line breaks alike `Git.BreaksStoredAlikeAsync`, never a rule of autocrlf; a
  write of the working tree tells its files first (`Git.Writing`); whether Git's state moved is `Git.StateHeld` over
  `GitState`, by what its files hold, never a time or a length; a commit's own index `Git.PrivateIndexAsync`, never a
  plain `read-tree`; Git's index moves no Commit window file nor box, and a box never stages: a staged file is tagged
  (`ChangedFileRow.ShowStaged`) and goes in as staged (`VcsController.GoesInAsStaged`, through
  `Git.CommitApartAsync`'s private index), for `vcs_commit` too; moves reach the index through `VcsController.Moved`,
  never one git per file; an agent's commit lines `PartialCommit`; what the Commit window holds back `HeldBack` (a
  change by its hash, never its text; through a stash until `KeptUnchanged`; one check, `NowAsync`, for the window,
  `vcs_commit` and `vcs_status`; a window keeping no state reads the person's unwritten, `ReadFrom`); a merge with
  changes in its way `MainWindow.MergeWithChangesAsync`; a project holding a package of a family
  `ProjectModel.InFamily`. What git may not have is asked only through `GitAnswers.cs` (`Sure`, `EntryAtAsync`), never
  read from an exit code or git's "missing" (GitAnswersRulesTests), and an action that asks git first is observed by
  `MainWindow.ObserveGit`, never `IdeErrors.Observe`.
- `Passenger.Dap`, `Passenger.Debugger`, `Passenger.DebugAdapter`: Passenger's own debugger behind its own DAP; a
  runtime's DBI or DAC that won't load said by `DebuggingLibraries`, never unloaded. On a device it runs through
  `Passenger.DebugRelay` (Rust), planned from the interop declarations in `Passenger.Debugger/Relay` (`RelaySession`);
  an in-memory module's image `ModuleImages.Read`, an app's metadata past `DeviceMetadata.Refused`.
  `Passenger.ContainerTools` runs inside a Linux container.
- `Passenger.Profiler`: EventPipe and ClrMD. A trace reaches TraceEvent only as a stream Passenger opened
  (`Snapshot.Opened`), its failures `TraceFailures`; a sample's time is `Snapshot.SampleMs`,
  from the sampler's passes, a call tree's shares `CallTree.Share`; an up-down counter there before the session tells its
  change alone (`MetricKind.Change`); a heap is held to `HeapGraph.Room` and dumped by Passenger's own
  `DumpTool`; Profile's program ends through `ProfiledProgram.Kill`; its Azure packages stay carried and its DAC stays
  loaded once used.
- `Passenger.Win32` answers Windows' functions as Windows Forms calls them, off Windows: each answer from Microsoft's
  documentation, its MIT code or a measurement on Windows, never from Wine or ReactOS, what isn't known logged, held
  to Windows by `tests/Win32Asks`. `Passenger.FormsHost` runs Microsoft's own Windows Forms over it
  (`tools/Passenger.WinFormsPatch`), started only by `ChildProcesses.FormsCommand`. It takes nothing from the IDE's
  projects, as it becomes a NuGet package, `Passenger.WindowsForms` (#3537).
- **The form designer** (Passenger.Workspace): a design is `FormModel`, edited only through `FormEdits` and written
  only by `FormCode`, the one serializer, in the file's own style; the Windows helper edits no form
  (`Refusals.DesignChangeUnwritten`). An edit that would lose or repeat code no designer writes is refused whole
  (`FormEdits.Kept`), code the drawing passed over among it (`FormDesignReply.Passed`). Sizes Windows Forms measures
  come from a trial layout (`FormDesign.TrialAsync`), a scaled form's numbers go through `FormUnits`; a localizable
  form goes through `FormLocalization`; a design's .resx through `ResourceFiles.Made`/`WithElements`. It is drawn on
  every system by `Passenger.WinFormsDesigner` on Microsoft's Windows Forms, so it runs the project's code: only in a
  trusted folder, a control that code stops a box saying why (`Stopped`). WinFormsDesignerTests holds the serializer
  to Windows Forms' own, WinFormsAnswersTests the drawing to what Windows answered (`tests/Win32Asks/Told`).
- `Passenger.UpdateHandlers`; `Passenger.Inspector` (+`.Wpf`, `.Maui`; `Protocol.cs` in every end; a MAUI app read only
  through `IVisualTreeElement`, `AndroidViews`, `AppleViews`); `Passenger.WpfPreview`, `Passenger.MauiPreview` (their
  wire Core's `PreviewWire`; a previewer's or designer's process spoken to only through `PreviewerProcess`,
  DesignRulesTests; a MAUI page's preview draws the views it includes
  from their text only where edited since the build, `MauiPreviewView.Edited`, redrawn as one is edited, `XamlService.Edited`); `Passenger.TestFrames`; `Passenger.Analyzers`
  (`Rules.cs`; a rule goes on only where nothing it flags is left); `tools/`.
- `Passenger.Terminal` (Porta.Pty): Find through `FindBar.Attach(TerminalView)`, matches drawn only through `FindMarks`
  (EditorRulesTests); command marks `ShellMarks`, this machine's prompt told only by its own mark (`ShellMarks.IsOwn`),
  never a host name; lines as a program wrote them `TerminalScreen.TextOf`; a program's own link judged by
  `MainWindow.ProgramLink`; a cell's x `TerminalView.Area`/`PlaceOf`/`ColumnAt` over `TerminalLine.Order`, never a
  column times the cell's width; Arabic joined by `Kashidas`, never a stretched glyph; a key's bytes `TerminalKeys`.

`src/Passenger.App`, by area:
- **Shell.** Every open goes through `PassengerApp.OpenProject` (a folder below a solution that names its project
  saying so, `WorkspaceModel.SolutionAbove`), a worktree only through `MainWindow.OpenWorktree`, trusted only through
  `MainWindow.TrustAsRepository`, removed only through `MainWindow.RemoveWorktreeAsync`; the open folder gone from
  disk is `MainWindow.FolderGone.cs`'s alone, looked at twice and left through `CloseSolution`; what closing a window
  asks first goes through `MainWindow.CloseAskedAsync`, the programs a terminal would end with it `TerminalPrograms`;
  a recent solution's row, its words and whether it is missing come only through `RecentRow.Of`, the disk asked only
  through `RecentPlaces`; a `.slnf`'s left-out projects are never saved as the person's; a handler acts only while its
  session is bound (`MainWindow.WhileBound`); `KeepWorkspace` writes `WorkspaceState` whole, so a field added to it is
  added there too. A Passenger nobody sees (`ShowsNoWindow`) shows no first start, runs Godot, browsers and desktop
  apps unseen (`UnseenApps`) and plays no sound; a seen window draws on `DesktopPlatform`, an unseen one on
  `HeadlessPlatform` (UiRulesTests); a crash is kept by `CrashFile`; the system's request to end (SIGTERM) is taken
  only through `SystemEnd`, whose `Asked` means nothing is asked; a Linux display is taken by `NoDisplay`, never by
  unsetting `WAYLAND_DISPLAY`. Anything new on the toolbar goes inside `ToolbarStart` or `ToolbarEnd`, or Windows
  takes a press for the caption's, and into the toolbar's row (`MainWindow.FillTools`); what comes and goes with a run
  is a `PassingTool`, so nothing before it moves. The `passenger-ide` command is `PassengerCommand` (on Windows in
  `bin\`, never inside `current\`); the display scale is one `InterfaceScale` transform per window. The code a build
  writes is `BuiltProject.Made`, never a walk of `obj`; an inspected app is waited for through `Looking`, never a
  fixed sleep. A window tells the person only through its `Announcer` (live words a `LiveText`; what changes by itself
  `TellOnceStood`, a list open at the code `ListHearing`, a list's choice moved from its field `ListKeys.ChosenSaid`;
  a dialog has its own), what takes the keys, a press or a choice has a name (`HeardFaults`), a field's its
  `FormRows.Label`, a row's box is said by `RowPeer.Ticks`, a control drawing its own text through
  `AccessibleTextPeer`, a peer's change through `PeerChanges.Tell`; every tree is a `TreeList` taken by
  `TreeKeys.Attach`; a row that matters stays in sight as its view shrinks by `HeldInSight` (a list's by
  `ChosenInSight`), and a tree on the rows it shows as others come or go above (`TreeList`); what says a theme's
  default follows `Themes.FollowDefaults`; motion, contrast and screen readers are read only through `SystemMotion`,
  `SystemContrast` and `ScreenReaders`; the person is called only through `MainWindow.CallPerson`; a question
  Passenger asks of its own accord goes only through `UnpromptedQuestion`, one at a time, in a `QuestionPlace` over
  what it is about. A recent one's menu is `RecentMenu.Of`, a filter's opened rows `FilterOpenings`, a menu row of a
  name and a muted detail `MenuChoice.Detailed`.
- **Editors.** `EditorArea`: a file in two windows is one `OpenDocument`; one whose folder was removed under it is in
  `EditorArea.LeftBehind`, written only by its own Save, and holds back no build, run or commit; a file opens through
  `MainWindow.OpenFile(path, opened)`; a jump is `CodeEditor.GoTo`; every editor through `ForEachEditor`; the one
  close `CloseTab`; tabs of one name told apart only through `EditorArea.ToldApart`, files of one name `NamesApart`;
  the file shown `EditorArea.ActiveFile`, the one a shown tab is of `OpenDocument.FilePath`, never `Active?.Path`,
  Recent Files following every file brought to the front (`Editors.ActiveChanged`), never `OpenFile` alone, a tab of
  no file `OpenDocument.OfNoFile` (a diff only through `MainWindow.ShowDiff`, one whose versions are read first
  through `ReadDiffAsync`, never after an await of its own, a `DiffNotice` in its place meanwhile, its sides' places
  only through `DiffPanes.ForFile`'s `places`, every place with lines written by `LinePlaces`; a tool window only
  through `DockHost.EditorTabs`; neither in `Documents`); editor settings taken through
  `MainWindow.TakeEditorSettings` (`EditorSettingsTaken`); a pause after a key only in `TypingPauses`; a colour's
  swatch is an inline hint of its own (`InlayHintKind.Swatch`, `DocumentDecorations.Swatches`, from `ColourSwatches`),
  opened through `CodeEditor.SwatchClicked` or Choose Color… (`EditorFix.Opens`, never offered to agents), a web
  colour written in its server's form (`textDocument/colorPresentation`); code shown to read a `ColouredCode`; a
  file's own pane by `EditorArea.LayoutOf`/`SetLayout` over `PaneKind`, resting through `RestingViews`. An SVG preview
  is a `ZoomedPicture`, never a bitmap; an HTML preview is never made in a window nobody sees, its page never leaves
  itself (`HtmlPreview.Leaving`), its white the web view's own (`DrawGround`), never CSS; a Markdown preview leads the
  editor only after the person's own input in it, a block's words past `LongMarkdownText.Longest` drawn as
  `MarkdownLines` parts from `MarkdownWords`, its selection and accessible text whole across them, and a changed
  block's control takes its new version through `Markdown.Retake`.
- **Docking.** The tool-window layout is the person's one (`StateStore.Layout`, `MainWindow.KeepDock`), a folder
  keeping none (#2894); a theme's default (`DockHost.UseDefault`) is never laid over a kept layout or what the person
  placed. A kept layout records windows by `ToolWindowIds`, so a value never changes; one `Dock.Add` per window; a
  window leaves its stripe only through `DockHost.SetOnStripe`, comes by itself only through `DockHost.Offer`, takes
  the keys through `ToolWindow.TakeKeys` and gives them back as it hides by `DockHost.KeysLeft`; a press of the mouse
  leaves the keys where they are on every button and edge (`PressedKeys`, a control pressed as a button marked
  `LeavesKeys`); a window asks its split through `ToolWindow.Half` and its least width through `IWantsWidth`, never
  `MinWidth`; a header cuts the name of the view it shows last (`ToolPane.NamesView`); the room between panels and
  their line only through `Panels`; where a dragged window will stand `DockHost.LandingOf`; every row of tabs short of
  room is laid out by `TabsInSight`, a tab cut at its end only where its icon shows (`ShrinkingRow.LeadOf`); every
  property list a `PropertyList<T>`. A view is built when first shown: what the IDE writes while it's hidden lives in
  a model; a view letting go on `DetachedFromVisualTree` shows itself again on attach. A side's two places share its
  height only through `DockShares.Halves`, a view saying what it needs by `IWantsHeight`, the panels' gap between them
  laid by the same `Fit`.
- **C#.** `CSharpService`, `CodeAssist`, each language's answers a `LanguageAssist` in `LanguageAssists`' one order
  (Go to Declaration finds, and hands back what goes there); an ask holding an offset over a wait goes through
  `AssistContext.AsAskedAsync`, or maps it (`ChangeTracker`). A check of Passenger's own on an open file derives from
  `OpenFileChecks`; a reformat ends through `CodeActions.Reformatted`; a type's short name `TypeNames.Short`, a
  declaration's `DeclaredNames.Of`; a C# name's characters are Roslyn's (`SyntaxFacts`, Core's `CSharpNames`); a
  settings file's keys `ConfigurationKeys` (ConfigurationRulesTests; those an app's code adds
  `ProjectSession.SettingsLoaded` and the extension's `ConfigurationSource`; OpenTelemetry's
  `OtlpEnvironment.Configured` over `ConfigurationFiles.ReadInRun`); a server's documentation reaches a card through
  `InfoCard.AddDocumentation`, a symbol's whole one is `WholeDocumentations`; a Rename box opens only through
  `CodeActions.AskRename`; a list or card a person asks for at a place is a `LatestAsk` (a later ask of its kind lets
  the waiting one go; it opens only while its place stands), Show Fixes opening at once in a project
  `CSharpService.HasCompiled` hasn't seen compile, its server's parts joining; a completion list worked out over a
  wait ends in `LanguageAssist.OvertakenAsync`; a refactoring's check of what it is asked `RefactoringChecks`; every
  Go to list ranks through `GoToRank`, completion through `CompletionRanking` (CompletionRankingTests), what an item
  of Passenger's own is said by `CompletionItem.Said` (`Detail` is a server's alone); what Show Fixes, the bulb and
  `code_actions` offer `CodeActions.OffersAsync` (a fix by the problem it answers, never the server's `quickfix`
  kind), an action's edit `CodeActions.ApplyEditAsync`, a server's command `ServerCommands`, its edits
  `WorkspaceEdits`; a file's usings tidied only by the extension's `TidyUsings`, never the server's code-action lists;
  what Problems lists of a C# diagnostic `DiagnosticMarks.Kind` alone. A generated document is never opened in the
  server (`GeneratedCode`, `RoslynSession.Unopened`; Go to Declaration from a copy `CSharpAssist.DeclaredAsync` over
  `GeneratedCode.AskableAsync`); a place in a generator's code goes back to its source only through `MadeCode`,
  whether a place is generated `GeneratedCode.SetApartAsync`, never a file-name rule; a library's code
  `CSharpService.LibraryDeclaredAsync`, else `LibrarySources.Decompile`, a framework's from `RuntimeAssemblies`, never
  the reference pack, and asked no diagnostics (`LspDocument.IsLibraryCode`); a reported file and line opens through
  `MainWindow.GoToReportedAsync`. Usages are counted as `Usage.Uses`; signposts count a file written on disk again
  only once the server took it in (`Signposts.Written`), following it through `CSharpService.FollowWrittenAsync`
  (asking again at the server's word, never polling, never settling `WatchedFiles.Changing`, which only commands'
  `TakeInWrittenAsync` settles), and say why where a project that may use a file's code failed to load
  (`ProjectSession.WhyUsesUncounted`), never a partial count, and every list of its usages or callers says what it
  went without (`UsesWithout`), of its subtypes or implementations `DeclaredWithout`, a choice list under its rows
  (`ChoicePopup.Note`). A multi-targeted project's framework is one choice (`TargetFrameworkChoices`), .NET
  Framework's among them for reading alone: what runs is `ProjectModel.RunFramework`/`RunFor`, never
  `TargetFrameworks[0]`; solution-wide analysis pulls through the extension (`ChosenFrameworksHandler`, `AsBuilt`, a
  project's last two analyses kept by a checksum of its state, its generators' code and its references', so a round
  re-analyses only what changed), never Roslyn's FullSolutionAnalysis or `workspace/diagnostic`, at once only for
  files on screen (`EditorArea.OnScreen`), a later round said through `CSharpService.IsChecking` (Refresh
  `AnalyseAnew`). A list asked before its project has compiled opens on the extension's `UnboundRefactorings` and the
  kept type index's usings (`ImportIndex`, `ImportableNames`; cache/importables), the providers found binding kept in
  `BindingRefactorings` (cache/binding-refactorings.txt); the projects of files on screen compile first
  (`AskedFirst.Shown`). Search Everywhere's text is `TextGroup`'s, a popup's group heading `SearchPopup.IsHeading`,
  completion's kind filters `Completion.KindOf`; signposts count what lies beside the server through
  `Signposts.CountBesideAsync`.
- **Godot code.** `GodotScenes`, `GodotSceneIndex` (never a walk of every file on the window's thread), the extension's
  `GodotChecks` and `GodotKinds`. GDScript is Godot's parser and analyzer, ported (`GDScriptTree`, `GDScriptAnalyzer`; a
  name `GDScriptTokenizer.IsIdentifier`, a light read `GDScriptScan`): a newer Godot's warning is gated on
  `GodotEngineApi.Version`, an error said only where sure (`GDScriptAnalyzer.Knows`, `Sure`); a GDScript session starts
  no Godot editor (`WebLanguages.AskGodot`); `GDScriptFormatter` refuses unless `Differs` finds the same tokens, and
  Reformat never runs `OrderParts`; moved code asks `GDScriptEffects`. An engine's companion files (`.uid`, `.import`,
  Unity's `.meta`) go with their file only through `CompanionFiles`; a move in a Godot project follows through
  `CSharpAssist.GodotFollowAsync`, a copy `GodotCopiedAsync`; binary scenes `GodotBinaryResource`; text typed for a
  scene `GodotVariantText`, never `GodotFile`; shader marks `GodotShaderChecker`; the person's Godot editor is asked
  through `GodotIdeLink`, never Passenger's headless editors.
- **Unity.** Text assets are read only through `UnityAssetFile`, held by `UnityAssetIndex` (rereads shared with
  Godot's scenes, `ReadInTurn`) and asked through `UnityAssets`; the extension's `UnityNames`, `UnityStored` and
  `UnityMember` say what code they reach. ShaderLab is `ShaderLabFile`, its words `ShaderLabCommands`. A project is
  made by `UnityNewProjects`, a script by `UnityScripts` with its `.meta` (`CompanionFiles.UnityMade`), packages
  changed through `UnityManifest.With`, registries asked through `UnityRegistries`, players exported through
  `BuildRunController.ExportUnityAsync` where `UnityPlatforms.Judge` finds CoreCLR's. Kept Play-mode values, counters
  and property pickers are one mechanism with Godot's (`ITunedGame`, `IMonitoredGame`, `GodotResourcePicker`); a
  change in the person's editor is one named Undo (`PassengerEditing`).
- **Web languages.** `WebLanguages`: one Node.js server per kind but GDScript's, each one `WebServer` entry in `WebServers.All` beside its
  `Language` and `WebServerKind`, never a per-kind switch (a family grows by one entry, RegistrationRulesTests: an agent
  `AgentSurface.All`, a device platform `DevicePlatforms.All`, a carried theme `tools/themes.py`'s `BUILT_IN`);
  a schema's file only through `JsonSchemas.ContentAsync`; `JsonSchemas` and `PageStylesheets` reach the web only while
  Settings allows; servers start from `WebLanguages.Modules`, never `web/node_modules`; one tsserver
  (`WebLanguages.OwnTypeScript`), never `useSyntaxServer`; `typescript` stays on 6.x (7 carries no `tsserver`; a project
  on 7 runs its own `tsc --lsp`, `ProjectTypeScript.Native`); Razor's HTML copies `RazorHtmlCopies`; .NET's
  configuration JSON is JSON with comments (`WebDocument.Configuration`). F#'s server is FsAutoComplete, an entry in
  `WebServers.All` as the rest (`FSharpServer.targets`, `Elsewhere`), started only in a trusted folder; Fantomas is
  the folder's own, never installed.
- **Build and run.** `BuildRunController`, `LaunchPlan` (one resolution for Run, Debug, Profile, Hot Reload and a
  debugged test host), `UpToDate`. The build configuration and platform are one choice (`BuildConfigurationChoices`):
  command lines take it through `WorkspaceModel.BuildArgumentsFor`/`PublishArgumentsFor`, evaluations through
  `ProjectModels.Properties`/`Each`, never a `-c` written elsewhere; an MSBuild question is
  `MSBuildQuestions.AskAsync`, never a `-getProperty` of one's own, a build's switches by the folder's SDK
  `BuildOutput.TakenBy`; a start reads the projects as written (`ProjectSession.ProjectsAsWrittenAsync`,
  `WorkspaceOfAsync`), never `session.Workspace`; a program's runtime configuration is read only through
  `RuntimeConfig` (its `.dev.json` laid over it), a start's `LaunchPlan.Configured`, and what a build turned off is
  turned on only in a `ConfigurationCopy`, never for Run or Debug (#3547). Every console goes through
  `ConsoleSink.PumpAsync` and `OutputView.ConsoleEditor`, its links `ConsoleLinks`; a Node script runs by its own
  package manager (`ScriptRuns`), never npm for another's package; a solution's launch profiles `SolutionLaunch`; a
  configuration's working folder `RunConfiguration.WorkingFolderOf`; a program's need of a terminal `TerminalNeeds`,
  Run with Hot Reload there attached quietly, never under dotnet watch; a Passenger it launches keeps its state in
  `sandbox/`. Godot: `GodotLaunch`, `GodotGame`; a new C# game targets the newest .NET its Godot builds
  (`GodotEditorDotnet.TargetsOf`), never Passenger's own; the Game window is an owned window, never a child; export
  templates only from a `.tpz` the person picks. Mobile: whether this machine builds Android `AndroidHosts`; every
  workload install through `MainWindow.InstallWorkloadsAsync`; an app on a device a `LaunchPlan.Device`
  (`DeviceLaunches`, `DeviceChoices.InForce`); Android only through the workload's `ComputeAvailableDevices`,
  `DeployToDevice` and `ComputeRunArguments`; an Apple start reads its app only through `AppleBuilds.ReadAsync`, never
  `_ReadAppManifest` (`AppleSimulators`, `MacCatalystApps`).
- **Runs of services.** `ServiceRun` is the one model: Debug, Attach, Restart and Profile written once; one start at a
  time; Stop ends every session and recording before the programs go. A person's Stop is `ProgramStop`,
  which asks through `ChildProcesses.AskToEnd` (a start made askable by `LaunchPlan.Asked`), never `Kill`; `End()` only
  where a window, folder or tab closes. A start that waits for what runs to end goes through
  `BuildRunController.EndsAsync` or `RestartsAsync` (it says so, takes a second press, gives way to a later start), never
  a bare wait on `Ended`.
- **Containers.** The person's `docker` CLI and context only, never the Engine API or a Docker package; a service's name
  always after `--`; Podman both ways; downloaded tools SHA256-checked. A container's state reaches a person only
  through `ContainerStates.Said`, its health `HealthStates.Said`, never the engine's English; a container's page opens
  on an HTTP answer (`BrowserLaunch.AnsweringAsync`). A shared project (.shproj) and a .dcproj are never evaluated:
  their files are text (`SharedProjects`, `ComposeProjectFile`); items go into a project or `.projitems` only through
  `SharedProjects.AddTo` (`ExistingItems`). A run Detach let go of is the folder's, left to the person only through
  `ContainerLabels.LeaveToPersonAsync`. A container publish is judged by the SDK's "Pushed image" line; vulnerabilities
  only when asked.
- **Aspire.** `AspireController` checks bearer tokens first; a resource's state only through `AspireStates`; an AppHost
  of another language only through `AppHostScripts`; the dashboard's page `DashboardAddress.PageFrom`, its token given
  as `ASPIRE_DASHBOARD_FRONTEND_BROWSERTOKEN`, never `AppHost__BrowserToken`, its
  telemetry key as the dashboard's first and second (`AspireVariables.DashboardApiKey`, `DashboardSecondApiKey`), as an
  AppHost keeping no user secrets makes its own first; a Functions app runs through `func start`
  (`FunctionsHost`); deploy logins are read from each tool's files, never by running a cloud CLI; metrics only while
  shown.
- **DB Deck.** Whatever differs by kind of database is its engine's (`Database/Engines`, one class a kind: its words
  part and its `.Driver.cs`; `kind.Engine`), never a switch on `DatabaseKind` (DatabaseRulesTests). A driver
  `HeldReads.Drivers` names moves only with its proof that it sends a text as one statement: its pin is the version
  proven (DatabaseRulesTests). `DatabaseController` reads one thing at a time (`Refusals.DatabaseBusy`), and takes in
  a connection its shared file changed only through `TakeIn`, never under work on it (`Using`); a table's partitions
  are known only through `DatabasePartitions` (the tree, completion's catalog, an agent's `database`, `SchemaReads`),
  a partition standing under its table, never among the tables, and a key one row naming its columns; a cell's value
  `DatabaseClient.Cell` (SQL Server's geography, geometry and hierarchyid read from their bytes by
  `SqlServerClrTypes`, [MS-SSCLRT], never `GetValue`, which loads Microsoft.SqlServer.Types, not open-source and not
  carried); a SQL name `SqlNames`; a found connection string's secrets `DatabaseKinds.MarkFound` (XPO's
  `DatabaseKinds.Xpo`); an in-process database is held to `DatabaseReach`; a host, port or user given to ssh is
  checked by `SshNames` before its configuration is read; a DuckDB path made the folder's by `SqlText.Rooted`, a
  read-only connection through `DatabaseClient.BeginReadOnlyAsync`, never ACCESS_MODE; an agent reads only through
  `database`, read-only (`SqlText.EffectOf`, `SqlText.ReadSurely`, `HeldReads`), connecting only where
  `MainWindow.WhyNotAgentsConnection` lets it; a database file in the folder `DatabaseFiles`; a cloud sign-in is kept
  only in `SystemCredentials`, joined in `CloudSignIns.SignedInAsync`, any login (a kept secret, a cloud's, one the
  system lends) read or sent only past `LoginServers.Check`, which holds it to the server the person saved it for
  (#3181), its SSL `DatabaseSsl.ForSignIn`, Azure SQL's token `SqlEntra.OpenAsync`; an IBM Netezza connection is made
  only by `NetezzaTransfers.Connection`, which refuses its server this machine's files, its driver moved only once
  NetezzaTransfersTests pass on every system.
- **Web apps' data.** The Requests window reads only while someone looks; Migrations runs dotnet ef in the environment
  `MigrationsController.EnvironmentOf` decides, given as ASPNETCORE_ENVIRONMENT and DOTNET_ENVIRONMENT, never
  `--environment`, a run's environment `AspNetCoreVariables.RunEnvironment`; Endpoints sends nothing but on Test or
  Send, asking first where it takes the person's environment; an .http variable `RequestVariables`, from the session's
  memory, never disk; an app's OpenAPI document `OpenApiAddresses`; `.resx` and `.xlf` only through `ResourceFiles`.
- **Debugging.** `DebugController`, `DebugSession`. Every breakpoint goes through one pipeline (`BreakpointHits`): what
  waits for a stop asks `CodeBreakpoint.Stops`, never `Suspend`; a toggle `DebugController.ToggleAt`; a Debug window tab
  is shown only through `MainWindow.ShowDebugTab`; a hover evaluates only inside the stopped frame's method
  (`MethodBounds`), nothing that needs code to run. A row's expression is the debugger's `evaluateName`; a type is
  written through `TypeNames.Short`, a frame `FrameNames` (`FrameRow.IsOwn`), a place `DebugModel.PlaceShown`, a thread
  `ThreadNames`, a value's text `ManagedDebugger_ValueTexts`, a value with its name `InlineValues`, a [DebuggerDisplay]
  `DisplayFormat` (DebuggerRulesTests); own code is `ModuleInfo.IsOwn`; an exception is read from what it stores, a
  getter or `ToString` only where that can't be; a step through a recording goes by `MomentSteps`,
  where Step Back goes said by its tip, over the values only where `QuietFrame.Surprises`, its time by
  `RecorderClock` and `ProgramHolds`; a library's types are shown as `DapTypePresentation` says, never by engine code
  naming a library, a debugger view made through the constructor taking the value (`ManagedDebugger.ConstructorTaking`),
  never the first `.ctor` by name, as the runtime runs a constructor on any object given it; a program's Debug and Trace lines reach its Debug tab only as `DapOutputCategories.ProgramLog`
  (`ConsoleSink.ProgramLogged`); a decompiled document `DecompiledDocuments`; a symbol server only through `SymbolKey`;
  an HTTPS dev certificate is only read; what launch and attach share `SessionArguments`.
- **BDD (Reqnroll, SpecFlow).** A .feature file is read only through `FeatureReading`, its steps matched only through
  `StepMatcher`, an argument converted through `StepConversions` (Reqnroll's own rules, ported: keep them its); bindings
  come from the extension's `StepBindings` with no build, never reflection; a run's step outcomes only from `StepTrace`.
- **Tests window.** Whatever differs by .NET test framework is its record in `TestFrameworks` (Passenger.Workspace),
  never a framework's name or package written elsewhere (TestFrameworkRulesTests). `TestFinder` (`TestFinder.FoundByRunnerAlone` for a framework that lists none before it runs, its tests listed from their
  built assemblies only through `TestController.ListByRunner`, never by a run); a Razor
  component's from the C# Razor's generator makes of it in the server (`TestFinder.Components`), never a Razor reader of
  Passenger's own; tests are keyed by themselves (`TestItem.ById`); `VsTestRunner` is the only file that knows VSTest's object model; run
  settings reach a Testing Platform host through `PlatformRunSettings`, never `--settings`; the person's `GODOT_BIN`
  wins; GUT's tests chosen by `GutRuns.Hook`; a stack shown through `ShownStack`, a tally `RunSummary.Tally`; an
  explicit test runs only where named (`TestController.Choice.Named`).
- **The rest.** `Packages` is every package change's one path, one command of Undo and one Local History set over its
  own files (`LocalHistory.Over`, never `During`); `CentralWrites` under central package management, never dotnet add
  package; the versions a project is offered `OfferedVersions`, never a prerelease flag of one's own; a package a
  project is pinned to moves by its central version alone (`FolderPackages.MoveCentralAsync`); the projects a change
  reaches (`ReachedAsync`) are restored together, locked mode off for that restore alone (`LockUse`); credentials only
  to their host, by URL, never name (`FeedCredentialHosts`), the Windows account only through
  `FeedClient.SignInAsync`, sign-ins and refusals through `FeedSignIns`; a nuget.config read only past
  `NuGetSettings.RefuseTooDeep`; what a package brings in vulnerable `BroughtVulnerabilities` (`TransitiveFix.Of`,
  `NuGetView.WithBrought`). `SolutionEdits`/`ProjectEdits` change files as text, never `dotnet sln`/`add reference`; a
  step that moves a solution on is an `ISolutionStep`, shown by `SolutionStepDialog` and written only by
  `MainWindow.MakeStepAsync`, a classic project converted only by `ClassicConversion`, held to `Differs` over the
  host's `makes` (#3268); templates drive what is offered (`ProjectTemplates`; a template's constraints read only
  through `TemplateConstraints`, a refused one listed greyed saying why; New Item and New Project choose a form
  through one `TemplateList.TypeRow`; no `dotnet new` for a folder not trusted). Updates are checked once, by
  `MainWindow.UpdatesOwner`, the latest release read from its own `Passenger-release.json` (`tools/release-file.py`),
  GitHub's API only where that can't be read, with its ETag and never before GitHub's word (`GitHubListing`), and
  installed through `InPlaceUpdater.Install` or `VelopackUpdater`, only an installed copy updating itself
  (`Updater.OfThisCopy`), as root only as `RootInstalls` decides; What's New from `docs/release-notes/X.Y.Z.md` and
  its languages (`ReleaseNotes`), a machine's translation marked by its first line `<!-- leveraged-mt: … -->`, taken
  out only by a person's review. A graph is a `GraphPicture` (its ground's drag and wheel, zoom keeping the drawing in
  view, keys, tips, Mermaid; UiRulesTests), its edges `GraphEdges` routed by `GraphEdges.WayOf`, a class diagram
  `ClassDiagramFile`.
- **MCP.** `PassengerTools` (every tool on the UI thread), `McpHost`, `McpProxy` (`--mcp-attach`'s relay keeps the
  folder the agent works in, `McpProxy.working`, moved only by its own open, joins a window holding it, else the nearest
  inside it, and sends an open of what another window is on to that window, `McpProxy.Taking`, never a folder open
  twice; a window counted only within the agent's own Git work tree, `WorkspaceTrust.WorkTreeOf`, as `MainWindow.IsOn`;
  its open through `AppSocket` bringing nothing forward, `OpenProject`'s `forward`, a window letting no agent in answering
  `held`; the connection judged ended only through `McpProxy.GoneAsync`), `AgentConnection`; a call
  naming a place (`McpTools.Places`, a new path parameter added there) in another worktree of the open repository is sent
  by `WorktreeRouter` alone, to the person's window there, else to a Passenger of its own (`WorktreePassengers`, claimed in
  `WorktreeClaims`, where only its owner lets one go); what an answer left out or isn't of is `AgentCall.LeftOut`, a tool
  about no folder's code in `McpTools.OfNoFolder`; a tool that changes
  files answers once its saves landed (`SaveLandedAsync`). An agent's setup is its `AgentSurface` entry's
  `AgentSetupShown`, which Settings › Agents lists in order, written from the agent's own documentation, the site's
  agents page held to the entries and its name in the site's `reading.json`; where each agent keeps its servers is `AgentSurface.All` alone, read through `AgentStates`,
  changed only through `AgentPlans` and `AgentConnector`, which asks first and is the person's alone (#2858).
  `engine_editor` acts in the person's Godot or Unity editor (`MainWindow.EditsGodot`, one `EngineEditorAnswer`), each
  change one Undo there; `McpHost.Lean` drops false defaults from the tool list.

A security report is handled by `SECURITY.md`'s steps in its private advisory, never a public issue. Releases: `ci.yml`
and `release.yml` (from a `vX.Y.Z` tag, its body `docs/release-notes/X.Y.Z.md`, refused while a word or a language's
notes are unfinished: `just words --check`, `just words --notes X.Y.Z`) call `test.yml`; a published release is told to
Homebrew, WinGet and the AUR by `tools/package-managers.sh` (#1457). `site/` is passenger-ide.net, plain HTML and CSS
loading only its own files (CSP 'self'), built by `just site` from `site-src` (its words from the `.xlf` files by
`tools/site-words/reading.json`), never `site/*.html` edited by hand, each page with its own title, description,
canonical, Open Graph tags and `sitemap.xml` entry, none scrolling sideways from 320 px up; what it says of agents is
led by plain examples, "MCP" a short note alone (#2836); deployed by the owner by hand.

## Traps

Each names the class that handles it, whose own comments say more.

- **Roslyn's server is carried patched** (`tools/Passenger.RoslynPatch`): until a carried build holds
  dotnet/roslyn#86130 it starts Visual Studio Telemetry's session even with telemetry off (#234); drop the patch then.
  After moving its version, delete `artifacts/bin/*/debug/roslyn*`, or a mixed server won't start. It writes MEF caches
  beside its DLLs, so in a bundle or read-only folder it runs from a copy (`RoslynServerFolder`): nothing Passenger runs
  may write inside the app (#450); a helper's temporary folder is given by `HelperTemporary.Give`, never TMPDIR (#2832).
- **Roslyn's server answers Passenger's extension in its host workspace alone**: a Miscellaneous File's or library code's
  document messages are refused (`LanguageServerFailed.InNoProject`), then refused locally until projects load again
  (`LspDocument.ExtensionAsync`, `LanguageServer.ProjectLoads`). A server's own temporary folder goes as it ends
  (`LanguageServer.LetGoOfTemporary`). Every per-process kind (sockets, the language servers', the SDK's, dotnet's) is
  made through `UserTemporary.OfThisProcess` only when used and swept at the next start (`UserTemporary.LetGoOfLeft`); a
  path is asked whether it lies in one by name alone (`RoslynServerFolder.TemporariesNamed`, `UserTemporary.Found`).
- **Roslyn's server loading.** A C# file opened before its project loads is a Miscellaneous File, so files open only
  once their project loaded (`CSharpService.Arrivals`), a project is loaded again only through `CSharpService.Reload`,
  and an agent's code tool waits for the load, a first restore and the generators' rerun, refusing with what it waited
  for (`Refusals.StillLoading`), never answering as of the load before; references come from
  `CSharpService.ProjectsNow`, never the start-time `workspace`. It takes nothing of a load that met an error
  (`ProjectLoadProblem.FailedLoad`) and restores only what it loaded, after its load batch, in the folder's
  configuration given through its environment (`BuildChoice.Restored`), never a `-c`. It reruns generators 1.5 s after a
  load changes its analyzers, answering from the old code until then: ask the extension
  (`RoslynSession.GeneratorsRunAsync`, `CSharpService.GeneratorsReadAsync`), never a diagnostics refresh.
- **Roslyn's server answering.** It answers Passenger's check on its work threads, so an unanswered check is judged by
  its work (`LanguageServer.Working`): a busy server is waited for, never replaced. StreamJsonRpc drops a faulted answer
  (`LanguageServer.IsDroppedAnswer`); a request nobody waits on goes in a `LanguageServer.NobodyWaits` flow. It runs a
  project's whole analysis again for each NonLocal pull under way at once (#2975), and a type's every file for a code
  action there (`CodeActions.ShowFixes`). Each analysis's copy of a compilation stays alive through the library symbols
  every copy shares, with all its semantic models in Roslyn's process-wide `CachingSemanticModelProvider`
  (dotnet/roslyn#77220): `AsBuilt` lets go of its copy's models as each project's analysis ends, and `IdleCollection`
  empties the cache and collects once the server falls quiet (`ServerNotes.Collected`), as an idle process never collects. `LanguageServer.Changes` moves only for what changes its answers
  (`AnswersMoved`); it refreshes colours, never diagnostics, as an open file changes
  (`CSharpService.OthersMayHaveMoved`); `lsp.log` is written up to 250 ms late. It keeps what it first read of a
  reference (`ReferencesOnDisk`, `CSharpService.Built`), passes over an option answered empty (send the default's value,
  `CSharpService.OwnScope`), cuts a completion list at 1,000 items (`WholeCompletionLists`), gives half of a partial
  member's references and calls (`RoslynSession.ReferencesAsync`, `PartialHalf`), finds a type's subtypes in one of the
  projects compiling its file (the extension's `LinkedSubtypes` asks them all), and writes a Razor component as
  `X_razor.g.cs` and `X_razor.decl.g.cs`.
- **Roslyn's server watching.** It takes file watching all or nothing (`WatchedFiles`, `ServerWatches`): a deleted file
  reaches it only once its projects loaded again without it (`ProjectMethods.Deleted`, dotnet/roslyn#86236). It loads
  every analyzer again, never unloading, whenever one changes at a path it loaded: a solution's own analyzer reaches it
  only as a copy by content (`AnalyzerCopies`, #2820).
- **Roslyn's incremental parser takes no async member from the tree before** (dotnet/roslyn#86760): what is kept per
  member also takes one of the same kind and length (`CognitiveComplexity`, `FoldRegions`).
- **The debugger's engine** (`ManagedDebugger`). The runtime's `DebuggerError` ends a session
  (`ManagedDebugger.HandleDebuggerError`). `EngineLock` is not re-entrant; never decompile under it; never leave
  `_stepper` set but inactive. Abort an evaluation past its time only where the abort takes, never rudely (#238);
  letting threads run voids every value read before, so an evaluation left running returns first
  (`LetAbandonedReturnAsync`): never Continue there. Before letting a program go, run it off patch and step stops (CET
  would fault it). One assembly in two load contexts is two modules at one base address: key by `ICorDebugModule`,
  bindings by `ModuleInfo`. After a Hot Reload update read a method's points, locals and IL at the frame's version. A
  stop's frames come from `EnumerateFramesForThread` and `TopFrame`, never `thread.ActiveFrame`, which may be hidden
  code (#1503). With Just My Code the runtime sends no first-chance event (`ThrownIn`); under load breakpoints and an
  exception's events come late (`RanOnPast`, `CatchFrame`). `Task.NotifyDebuggerOfWaitCompletion`'s breakpoint is no
  GC-safe point. On Windows the runtime asks the debugger of a Ctrl+C the program didn't take: `ControlCTrap` answers
  S_FALSE, or the key is swallowed. `PASSENGER_ENGINE_LOG=FILE` keeps the engine's log. A program asked to end is
  continued only from a stop that is shown; else its event's own handling lets it go.
- **The runtime under the debugger, recorder and profiler.** .NET 9 and 10's debugger reads the bytes before
  Thread.StartCallback's precode, a bus error at times: every program recorded or run with Hot Reload carries
  Passenger's startup hook first (`ThreadStartEntry`, `UpdateHandlerHook.Placing`). The DAC faults uncaught on a method
  table that isn't one, so nothing handed to it is a guess (`OwnTable`). The unwind enters the catching frame but never
  leaves it, so a recorded call closes at ExceptionUnwindFunctionLeave. A runtime-async thunk is passed no continuation
  (#2913). On Linux a continue may answer after the program ran on (`ProgramHolds.Unseen`).
- **Hot Reload**: the server's `EditAndContinueService` from the extension; update handlers through Passenger's hook
  (`UpdateHandlerHook`, by the system's socket calls, never .NET's Socket, #1495), never the runtime's agent, which
  refuses under a debugger. It applies only to a program built as the language server reads the code
  (`HotReload.Builds`); CoreCLR lets no debugger go once Edit and Continue changed a program
  (`DebugController.LetsNoDebuggerGo`); `StaleCallers` blocks an update leaving loaded code calling a deleted body; a
  XAML edit reaches a running app through its inspector after C#'s (`XamlHotReload`). dotnet watch replaces its app's
  `DOTNET_STARTUP_HOOKS`, so an Avalonia or WPF app is attached quietly; it takes `-p` as `--project`
  (`BuildChoice.ArgumentsFor(watched)`) and Ctrl+R only from a console's keys; a save's temporary file ends in `.user`
  (`FileText.SaveSuffix`), or it hears it as added.
- **The inspector** never touches `Dispatcher.UIThread` before the app makes it, never waits on Passenger, and readies
  its wire's types before the app's Main; MAUI's reads a head's own member by name (else `MissingMethodException`) and
  guards every MAUI callback. An app the previewer loads needs `BuildAvaloniaApp()`; nothing is sent HostApp before its
  `StartDesignerSessionMessage`. MAUI's runtime loader makes an element by its constructor (the build's
  InitializeComponent), and 11.0.20's Debug build writes no `ResourceProvider2` fallback into it.
- **MCP's tool list** is paid for by every agent session (held under 60.5 KB by McpDebuggingTests): say each thing once
  (`McpHost.Instructions`, whole within 4,096 characters in either mode, where Claude Code cuts it, `McpRig.Told`), add no tool another covers (`McpTools.Covered`, `AttachedOnly`); a refusal reaches the agent
  in Passenger's words alone (`PassengerTools.RefusalWords`); a long answer goes through `AgentAnswers`, saying what it
  left out; a `Destructive` tool asks the person (`ConnectedTool.Asks`), a question closing unanswered after 2 minutes;
  an allowance lasts until the window closes or leaves its folder, or always in the folder (`AgentToolsAllowedState`,
  taken back in Settings › Agents), given only by the person; a tool or argument a person reads (an agent's question, the
  status bar, Settings) is named only through `ToolsInWords` (`AgentToolWords`, `AgentArgumentWords`), agents keeping the
  tools' titles and parameter names;
  calls send progress every 10 s; `save_all` stays a tool of its own (#278).
- **Agents never open windows on the person's screen**: `--mcp FOLDER`, or a headless screenshot run's `--agent` step;
  never a bare `--mcp-attach`, never `just run`. A window the IDE opens of its own accord shows with `ShowActivated`
  false; an agent's question has no default button.
- **The window's thread.** An await's continuation there runs before work `UiThread.Post` queued earlier; an await of a
  task the window's thread completes continues on the thread pool (an awaited `ContinueWith(…, ExecuteSynchronously)`
  where the answer must land there), and one of work that may have ended continues inline
  (`ConfigureAwaitOptions.ForceYielding`); a closing session's end must not await there (`MainWindow.Ended`); work every
  window shares runs on the thread pool, never the asking thread. A test runner calls the log it is handed on threads of
  its own (VSTest's handlers, a test host's notifications), so it is given `UiThread.Marshal(log)`, never a console's own.
- **.NET.** A lambda shares its method's closure, so a handler outliving a session is a method, and one capturing a
  loop's local allocates at every pass, one that continues at once too, so such work is a method of its own; a record
  whose list member is new each read is never equal; `HashCode` is seeded anew per process; `ArrayPool.Shared` loses a
  thread's arrays at a Gen 2; `GC.GetAllocatedBytesForCurrentThread` counts an allocation context's unused rest at a
  background collection, so the unit tests collect blocking (#1355); on macOS the process culture comes from
  `LANG`/`LC_ALL`, and FileStream's shared flock is refused by a POSIX lock (`DatabaseFiles.KindOf`); DuckDB.NET keeps
  one instance per data source in its first open's configuration; a variable leaves the process's own environment only
  through `OwnEnvironment.Set`, Porta.Pty drops an empty one (`TerminalSession.Unsetting`); a shell's `&` starts a
  program with Ctrl+C's signal ignored, which all it starts inherit, so `ChildProcesses.TakeInterruptBack` stays the
  first thing in `Program.Start` (#3549); iOS has no Unix sockets, and `OperatingSystem.IsMacOS()` is false there.
- **Browsers and the cloud.** Chrome runs a new-document script only once `Page.enable` came, writes no
  DevToolsActivePort for a fixed port, wakes the machine's updater unless `--disable-updater-scheduler`
  (`BrowserRun.Quiet`) and waits on a keychain where HOME has none (`--use-mock-keychain`); .NET's browser proxy drops a
  breakpoint's condition (`BreakpointRequest.Clone`).
- **Aspire and Docker.** A real AppHost's `--operation publish` without the CLI's backchannel runs every step, deploy
  included: never in a probe or a test; the CLI keeps running AppHosts in `$HOME/.aspire/cli/bch` whatever ASPIRE_HOME
  says; replicas share their names, so a start's resource is found by `service.instance.id` (`ServiceRun.KeyOf`). docker
  exec's end ends nothing it started, and a container's first process takes no SIGKILL from inside
  (`ManagedDebugger.Unending`).
- **Unity** loads script assemblies from memory, a package's PDB named relative to the project (`OwnCode.PathsFrom`,
  `BuiltSources`). From 7000.0.0a23 it compiles through MSBuild, writing its own project files (`ProjectFiles.ByUnity`):
  the folder is read in the configuration Unity last compiled in (`UnityProject.CompiledAs`); a start that shows nothing
  takes `UnityPrograms.Windowless`. An imported asset's ids are in nothing of the project's text; a lifecycle method
  of Passenger's package stands in a partial type (UAC0031, caught only by a real editor); an object in Play mode is
  found outside it only by the id its scene gave it as Play began; `-nographics` records no profiler frames.
- **Godot, running.** It starts .NET through hostfxr with no startup hook, so Hot Reload goes through the debugger,
  never dotnet watch; its assembly comes from a stream (no `Location`); its .NET host rolls forward only to released
  runtimes; a pre-release says 4.8 while its SDK is 4.8.0-beta.2: compare versions as numbers. It writes under the
  user's folders: a test gives it HOME/APPDATA of its own and always `--headless` (`GodotExecutables.HidGamepads`).
  Windows' .exe writes to no console (`GodotConsole`). Its editor on macOS builds with /usr/local/share/dotnet/dotnet
  but runs on DOTNET_ROOT's .NET: every start that builds takes `GodotEditorDotnet.For` (#1715). Its headless editor
  writes project.godot and its own files into the project, which `GodotScripts` puts back; without a .sln Godot rewrites
  the csproj as it makes a C# script.
- **Godot's wire** (`GodotGame`, `GodotIdeLink`). `scene:inspect_objects`, `Object.get` and `in` run a script's getters
  (`ClassDB.class_get_property` reads none); its debug peer takes only `[name, thread id 1, data]`, and its JSON reads
  every number as a float; an `evaluate` in a frame with no instance, or a `break` while stopped, lets the game go on.
  Passenger's helper comes in only once the game has run its loop (`GodotGame.LoopedAsync`); Stop ends a game before its
  debug session: wait for both; an agent's call has one limit (`GodotGame.Within`).
- **Godot's packages and addon.** Godot.NET.Sdk reads `GodotProjectDir` in its props (`GodotProject.WhyNotBuiltFor`);
  its GodotSharp packages differ from nuget.org's (NU1403), so `tests/GodotGraphs` never restores one a Godot ships.
  GodotTools' `_Build` runs before any addon's (`SkipBuildBeforePlaying`); an `EditorDebuggerPlugin` never captures
  Godot's own messages; a static function named after an Object virtual fails the whole script.
- **Android**: a framework given to `msbuild -restore` reaches the projects referenced (`AndroidDevices.ListAsync`
  restores with none); adb shell's exit status is the device command's own (`AndroidApp.PutIn`); the installer is given
  `AndroidFolders.Jdk`, never JAVA_HOME's; clear only an `am set-debug-app` of one's own. AndroidDeviceTests needs
  `platforms;android-37.0`, a JDK, an AVD and `just debug-relay android`.
- **Windows.** A plain move over a file another program has open is refused (`AtomicFile.Move`), as is a replace over
  a fresh file another program just opened; a write waits out a reader (`FileText.WhileHeldAsync`); a folder can't be
  renamed while a file under it is open (`MovingFolders`; what holds a file `FileHolders`), nor deleted while a
  process works in it (a worktree's Passenger ends as Git deletes its `.git`, `WorktreePassengers.Gone`), and MSBuild
  nodes outlive their launcher (`ChildProcesses.HoldFamily`). NTFS gives a file made again within 15 s the old
  creation time, and a same-length write within a clock tick keeps its last-write time (`FileSummaries.Rested`).
  Closing a socket with unread input resets it. `DotnetProcesses.Runs(id)` may say of a process just ended that it
  still runs, while a handle to it is held. Passenger.exe has no console, so `Program.Start` sets UTF-8; a layered
  child window needs `src/Passenger.App/app.manifest`, the tests included; ConPTY passes a key's modifiers only by the
  kitty protocol (`TerminalKeys`). WinGet's validation starts every program an install leaves, so it carries only
  programs Passenger starts (`tools/package-win.sh`, #2989).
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
- **Linux**: file systems tell letter case apart; X11 tells a window's state only once its window manager took it
  (`IdeWindow.ShowsIn`, #2891); Ubuntu 26.04's coreutils (uutils) refuse to run under another name, so a stand-in is a
  script; pkexec in a container reaches no polkit daemon (#3081).
- **MSBuild**: a project built on another node comes back with no `Directory`, so an item's path is asked only through
  `DesignTimeBuilds.PathOf` (#2866); a path carries backslashes off Windows too (`BuildReads.Separated`); its locator
  takes DOTNET_ROOT's installation first (`Dotnet.Apart`); a Remove glob is unescaped twice (`ItemPaths`); a build
  through another spelling of a project's path deletes what the first wrote (an inherited PWD, #413, #537), and a
  reused node carries the earlier spelling; it keeps no idle node unless nice is 0; a target another build of the
  round failed is skipped with no error logged. Off Windows a VB build's `/define:` arrives with `/"`
  (`VisualBasicArguments`); a build's runtime configuration is two files with .NET 11's SDK, and a Debug build's
  `.runtimeconfig.dev.json` wins; one published with AOT has its limits in the Debug build too (`RuntimeSwitches`),
  which only a copy lifts (#3544).
- **Build and tools.** `tests/BlazorGraphs`' lock files hold what the SDK implies, so a servicing SDK moves them
  (NU1004, #2671): never commit the two a build rewrites. Rust crates take cargo from CARGO_HOME, `~/.cargo`, else the
  PATH (`FindCargo`, CargoTargetsTests); cargo's `strip = true` can leave an Apple dylib dyld refuses
  (`src/Cargo.targets`). dash gives a `&` command the null device for input (`tools/mcp.sh`). A Python tool runs on
  3.9 and up, sets its output to UTF-8 by the two `reconfigure` lines, puts a module it loads from a file in
  `sys.modules` first, and reads a file's name only from a list it made, a named folder through `tools/unlinked.py`
  (ToolsRulesTests). The carried schemas hold Passenger's patches (`WebServers/schemas`, CarriedSchemasTests). A
  question to MSBuild of what an Apple app needs is a design-time build, or MAUI draws the app's images into `obj`
  beside a build.
- **The terminal** reuses a line once it leaves the screen: nothing keeps a `TerminalLine` past its line number, and
  cells are written only through `TerminalLine.Writing()`. A pseudo-terminal's close on macOS waits 0.6 s for its output
  to be read, then drops it (`IPseudoTerminal.LetRun`, `TerminalSession.HungUp`).
- **Avalonia's lists and input.** Lists re-attach every recycled container and style every row of new items again: rows
  go through `ReusedRows` (UiRulesTests), a search popup's through `SearchPopup`. ListBox takes Enter and Space before a
  bubbling `KeyDown` and re-points its keys' row (`ListKeys.Act`, `TreeKeys.Attach`). An open drop-down's item scrolls
  the page under it (`DropDown.Install`); a Button lets go of its press when it greys; Tapped is raised whatever handled
  the press (`TakenPress`); overlay popups lie outside their window's pointer route and a flipped tooltip keeps its
  offset (`PointerTips`); a run of clicks counts per button, and a control with no background is no pointer target;
  every scrollbar's thumb is a `ScrollThumb` (#2914; Track's own drag still drifts, AvaloniaUI/Avalonia#23103; UiRulesTests); a headless `KeyTextInput`, `KeyPress` or `MouseUp`
  runs the window's queued work first.
- **Avalonia's layout and drawing.** A closed window is still found above its controls by `TopLevel.GetTopLevel`: ask
  `IsAttachedToVisualTree` (#3503). Bounds are set only after `ArrangeOverride` (`OnSizeChanged`); `Measure` returns a
  control's last size while its measure is valid (`PopupPlacement.Measured`, #3042); a visual renders again when its
  Bounds, ZIndex or RenderTransform change, and two invalidated in one frame draw all between them (`FrameApart`); `LayoutUpdated` is raised inside
  the layout pass, so a handler never measures or lays out there but posts it, once (`CodeCompletion.PlaceSoon`);
  `ResourcesChanged` is raised as a control gets another parent, so what moves a control follows the look through one
  that stays put; a
  Skia context of a bitmap above 96 DPI scales a later transform twice (`Pictures.Take`); `FormattedText` lays out again
  at every draw (keep a `TextLayout`); SelectableTextBlock reads its whole text at each inline (`MarkdownText`) and
  shapes it again at every arrange and selection change, as it passes no `TextRunCache` (`MarkdownLines` keeps one); a
  `TextLayout` paragraph's last line counts the end-of-paragraph marker in its length;
  TextBlock breaks a word wider than its line (`WrappingWords`); `BidiReorderer` gives a drawable run the level before
  it (a level-0 `ShapedTextRun`); `SKSvg` disposes its picture.
- **Fonts and accessibility.** Avalonia's font fallback sweeps every loaded font before asking the platform
  (`FallbackFonts` is an `IFontCollection`); HarfBuzz applies a font's 'trak' itself (`FaceTracking`); SkiaSharp and
  HarfBuzzSharp are taken newer than Avalonia names, so a move checks every member Avalonia calls still resolves.
  Avalonia has no text pattern for a screen reader: Passenger bridges each system over Avalonia internals
  (`UiaTextWindow`, `MacTextElements`, held by UiaTextTests and MacTextElementsTests), where an exception out of a
  peer ends Passenger. On Windows its peer for a native window takes the window holding its handle
  (`UiaTextWindow.Inner`), hears no control (`UiaTextElement.Hearing`) and names nothing beside it (`UiaWindowPeer`);
  UiaTreeTests reads the whole window through UI Automation. Avalonia's peer of a control hidden and shown again has
  no parent until its parent's list is read (`PeerPlaces`); Windows' bridge passes on only what a reader asked for
  (`PeerChanges.PassOn`), and a reader drops what is told as it takes a window in (`Announcer.TellOnceStood`).
- **EventPipe.** A session enabling a managed EventSource as a program before .NET 11 RC starts hangs it
  (dotnet/runtime#119014), and .NET 11 answers a session's start before it turns it on: every live session starts
  through `SessionStarts`. .NET 10's LoggingEventSource takes no `:Level` (`LiveRequests.LogsSpec`);
  MetricsEventSource's CollectionStart reaches TraceEvent as `Collection/Start`; a program the debugger holds answers no
  session (`Refusals.PausedInDebugger`); an `EventListener`'s session drops what overflows unsaid.

## Tests

Tests drive the IDE whole, headless (`tests/Passenger.Tests`, xunit v3 on Avalonia's headless platform with real Skia):
a window or an editor, real keys by Rider's macOS keymap (`EditorRig`), typing, clicks, files on disk. Pure logic (no
window, process, network or clock) is unit tested in `tests/Passenger.UnitTests`, each test milliseconds and the same
every run, seeded where random; an end-to-end test that checks only such logic gives way to unit tests. A test's name
says what holds; its failure message names the consequence.
**A test never checks exact wording** (the owner's rule): it checks behavior and structure, which row, refusal, tip or
status is there by its resource key, `Words` member, action id or kind, and where words must be compared, the same
resource the code shows, never an English literal; a wording change never touches a test (#3306).

**Tests must earn their place** (#2095): a new check joins a flow as a step (`Flow`: steps in turn sharing one window,
ended by the first failure or skip; a step dispatching into the headless session deadlocks in an [AvaloniaFact] flow) or
a table as a row (`Cases`). Differential tests hold a port to the program it follows over seeded random inputs:
`VimTests`, `GitDifferentialTests`, `GodotDifferentialTests`, `MauiExpressionsDifferentialTests`, `MSBuildItemsTests`,
`StepMatcherReqnrollTests`, `StepConversionsTests` and `WinFormsDesignEditsTests`.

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

**Runs.** `just test` deals every class outside Alone, the unit tests' too, to N processes by local times and
`TestTimes.json`, then the Alone classes; with no N given it takes `PASSENGER_TEST_PROCESSES`, else half the processors,
at most 20, one per 3 GB of memory and one per 2 GB free past 2 GB. CI deals each system's gate to two shards and its
report lane to its `report_shards`; a report class marked `[SameOnEverySystem]` runs on Linux alone. On CI blame stops a
test after test-shards.py's `HANG` (10 min); locally `test-run.py` ends a process that starts or ends no test for as
long. A test of minutes begins `Limits.BeginHang`. Tests hold to no time budget (the owner's choice). The VMs:
Windows on Arm `~/Documents/passenger-vm/vm-test.sh NAME FILTER` (no Node.js), Ubuntu 26.04 ARM64
`vm-test-linux.sh NAME FILTER`.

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
`Refuse(why, RefusalPlace(action));` in MainWindow.Actions.cs; `StartHold` holds a launched program at its start.

**MCP tests** are agents on the SDK's own client over `McpRig` (`McpTests` and per-area classes on `--mcp`,
`McpWindowTests` and `McpAttachTests` through `--mcp-attach`); a path below the open folder is written with
`Path.Combine`; each checks a tool's answer, leaving the window's steps to the window's tests.

## Code style

- C#: four spaces, file-scoped namespaces, braces on every block, explicit types over `var`, accessibility always
  written; the build fails on each (IDE0161, IDE0011, IDE0008, IDE0040).
- A comment speaks only of what it sits on, never how something else works, and says why, never what the next lines do.
  A file's or type's comment is at most 10 lines, a member's 5, and one inside a body 1 line, there only for a reason
  the code can't show (`just comments`).
- Code is written once: a run Find Code Clones finds again elsewhere (`CodeClonesRulesTests`, 80 tokens) is made one, or
  a copy's member says in its documentation why they are kept apart.
- XAML: four spaces; one style per selector in `Theme/Shell.axaml`, restyling Fluent's states on its
  `PART_ContentPresenter`. Shell.axaml's base styles give every Button, TextBox, ComboBox, NumericUpDown, CheckBox and
  MenuItem its look (`Passenger.ControlHeight`; radii only Tokens.axaml's `Passenger.*Radius`); a class style says only
  how it differs, and code names a class from `StyleClasses`, never as text (UiRulesTests). A style on a template part
  Fluent sets under a property trigger (`^[AllowAutoHide=True]`) needs a trigger of its own.
- A visual inconsistency is fixed once, in a shared place (a token, a base style, a helper), never per control:
  Passenger's own consistency settles a design question. The shared pieces, by name (UiRulesTests holds them): dialogs
  `DialogFooter`, `DialogWidths.Fix`, `DialogSide.Of`, `IdeWindow.FirstKeys` (a dialog's keys as it opens, as by Tab: what it
  names, its default button where its fields come filled as most people take them, its Cancel where Enter must not agree,
  else its first field, its default button, its first tab stop, never an answer that agrees; following the rule until the
  person acts; never a `Focus` of its own; a popup's the same, `KeysRule`), `ConfirmDialog` (`Lasting`), `FormRows` (`Read`, `Asked`),
  `CheckRows`; menus `MenuChoice`, `ListMenus`, `RowMenuItem`, `FilterMenu`, `MenuRows` (a menu's width), `MenuTrimming` (a name in it by `Words.NameIn`, never its quotes), `ChoicePopup`; tabs
  `ToolTabs` (a Strip lays its tabs in `ToolTabs.Row` wherever it stands, a window's pages in its header through `ToolWindow.Tools`, never a bar of their own), `Segments`, `TabStrips` (an editor group's file tabs alone); popups `PopupFrame` (`HoldKeys`; a key it takes is the keymap's,
  `AppActions.Presses`), `PopupHost`, `PopupPlacement.Place` (`SpotOn`, `HideBeside`, `OverWindow`; a card beside the list
  never narrower than its code reads, `InfoCard.CodeLinesBroken`), `InfoCard` (its code `CodeLines`, at the code size in
  force through `.code.atCodeSize`, `CodeFonts.SizeKey`; Parameter Info giving way to its signature, `IGivesWayToItsHead`); rows `ListRow` (`Height` 24, cut only as `ListRow.CutOf` says), `PartsRow` (what a row
  hides goes through its `Show`, out of Tab's and a reader's reach), `ShrinkingRow` (a row's parts side
  by side, never a horizontal StackPanel; a part's least `ShrinkingRow.Least`, never `MinWidth`; `KeptLeast`,
  `Readable`), `ReusedRows`, `RowIcon` and `RowGlyphs` (never `PathIcon`), `ChangedFileRow`, `ChangedFileList`,
  `RunRows`, `MarkedCode`, `FilePlace.Of`, `SymbolBadge`, `Tags`, `FilterChip`, `ChosenMark`; lists `ListKeys` (`Move`,
  `Act`, `Removes`), `ListFilter.Over`, `ColumnTitles`, a tool window's table `CellGrid.Under` its titles over a
  `ListedTable` of `TableColumn`s, never a ListBox under titles (`ListsKeptUnderTitles` says why one keeps its own), `EditableTable`, `ListTable`, `DetailsTables`, `MeasuredTree`,
  `TablePage` in a `GridPlace`; a chart a `ValueChart` on a `ValueScale` (Charts/), a pane's charts sharing one `AxisColumn`; a timeline's time
  `TimeAxis` (`Across`/`Back`, the stretch shown and chosen, `KeyOf`, zoom and pan), its lanes `TimeLanes`, heard through
  `ChartPeer`; `ToolWindow.ExpandAll`/`CollapseAll`; buttons and bars `ToolButtons` (`Of`, `Toggle`,
  `Tip`, `Grey`, `Word`), `RowKeys.Step` (arrows along a row of buttons), `ToolBars` (`Filter` for one alone in its bar), `ToolFlow`, `ToolColumn`, `CopyButton`, `Banner`, `GroupByButton`; fields `SearchBox`,
  `DropDown` (`FormDropDown`, `ToolDropDown`, `CellDropDown`, `DropDownSearch`), `BrowseRow`; words `TypeRamp` (every
  size), `MutedText`, `EmptyState`, `Plural`, `FewNames.Of`, `WrappingWords`, `SelectableWords` (a name broken only at
  its parts, `SelectableWords(breaksAtParts)`); panes `PaneSplit`; pictures `ZoomedPicture`, `ZoomBar`, `FileIcons`,
  `AppIcon`; `ControlThemes.axaml`, `FocusRing`, `ElementOutline`, `FoldPlaceholder`, `Border.box`, `Border.framed`,
  `Passenger.Separator`, `Passenger.Divider`.
- `MainWindow.SmallestWidth` is 960, half a 1920-wide screen: layouts are judged on their looks from there up and
  nothing is out of reach at it; every window is an `IdeWindow`, which fits its owner's screen as it shows and as it is
  rescaled (`IdeWindow.Rescaled`), its least size its content's (`HoldAtLeast`), never set per dialog.
