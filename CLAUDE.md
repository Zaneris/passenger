# CLAUDE.md

Guidance for Claude Code in this repository: the rules, the commands, where things are and the traps the code doesn't
show. For how something works, read the code; Passenger's own MCP tools (below) are the quickest way. Every session
loads this file, so keep it short: a change adds a rule, a trap or a pointer where one is missing, in a line, never a
description of what the code does.

## What this is

**Passenger** is an IDE for C# and modern .NET (CoreCLR only: no .NET Framework or Mono, Unity's Mono included; Unity on CoreCLR, Unity 7's editor and its players, is in; the one exception,
Blazor's WebAssembly half debugged through the runtime's browser debug proxy, #586), written in C# on .NET 11 with an
Avalonia 12 UI, for Windows, macOS and Linux. v0.3.0 shipped; the Backlog
(https://github.com/Zaneris/passenger/milestone/2) holds what's next. Each issue says **Now:**, **The aim:** and **Done when:**; read it before anything larger than a fix,
and close or tick it when it lands. A new feature is the best Passenger can make it, never a copy of another IDE's; only
its keys follow Rider's keymaps (their files are in the jars of `~/Applications/Rider.app`).

**Consistency is key.** Each thing is done one way, IDE-wide: what several places share is one mechanism, declared
once and applied the same everywhere (a shared helper, base style, token or declaration, held by a rule test), never
written again per place.

## Commands

```sh
just build                 # Debug build of Passenger.slnx; warnings are errors
just run [PATH] [args]     # the IDE on a folder or file (--file F, --caret L:C, --theme T, --run|--debug [NAME])
just screenshot X.png ...  # the main window drawn off-screen to a PNG, after the steps given
just test [filter] [N] [--gate|--report]  # tests whose name matches (one lane, or both), in N processes, then the
                           # Alone classes (tools/test-run.py); results and logs in artifacts/test-results/local;
                           # --plan shows the deal
just test-times RUN...     # rewrite tests/Passenger.Tests/TestTimes.json from CI runs (it deals CI's shards)
just publish RID           # self-contained Release build: osx-arm64, osx-x64, win-x64, win-arm64, linux-x64, linux-arm64
just package-mac [RID]     # the .dmg (osx-arm64, or osx-x64 checked under Rosetta with DOTNET_ROOT_X64's Intel SDK),
                           # signed by PASSENGER_SIGN_IDENTITY and notarized by PASSENGER_NOTARY_PROFILE when set,
                           # else ad hoc (--dry-run needs an identity)
just package-win [RID]     # Velopack's per-user installer; just package-linux [RID]: the .tar.gz with install.sh
just first-start-shots     # the first start's pictures of each carried theme, retaken in a version bump's commit
                           # (FirstStartPicturesTests fails until then)
just debug-relay [android] [apple]  # the debugger's relay into artifacts/debug-relay/<rid>/ (macOS: cargo and rustup's device targets, the Android
                           # workload's linker, Xcode's SDKs); the app carries Android's under debugger/relay/<rid>/
just container-tools [RID] [--archive]  # the in-container tools (linux[-musl]-x64/arm64) into artifacts/container-tools
just notices               # fail naming any carried package the notices miss
just mcp [FOLDER]          # Passenger as an MCP server over a folder, from a clone of the last build
just mcp-call FOLDER TOOL [JSON]  # one MCP tool over a folder (a worktree) from the shell, its server kept
just site-shots [SCENE...] # site/images/<scene>-<dark|light>.webp retaken (macOS, cwebp)
just site [--check]        # passenger-ide.net's pages built into site/ from site-src (Astro, Svelte); --check writes nothing
just words [--check]       # translations brought in step (DesktopWords.resx into tools/linux and tools/mac too); --check, a release's gate, fails on any unfinished,
                           # and on a unit an agent's commit marked as a person's review (tools/words.py's AGENT)
just xlf status|export|import|check  # a translator's units by area (docs/translating/)
just godot-sweep [NAME...] # tools/godot-projects.json's Godot projects swept by a headless Passenger (report.md),
                           # cloned outside any repository, whose Directory.*.props MSBuild would take in
just icons | file-icons | themes | unicode-widths | unicode-identifiers | aspire-protocol | app-icon  # regenerate
just godot-shader-types | godot-theme                                          # regenerate
```

The app icons, generated themes, icon sets, terminal widths, Aspire's protocol code, and Godot's shader table and
default theme come only from their recipes.

**Use Passenger on itself.** `.mcp.json` starts Passenger's MCP server over this repository (`tools/mcp.sh`, an APFS
clone of the last Debug build: reconnect to pick up a new one). Ask Roslyn with `diagnostics`, `find_symbol`, `outline`
and `usages`, debug the IDE's projects, and look at the window with `app_screenshot` (`app` ide). Lines and columns
count from 1. Anything it gets wrong is a Passenger bug.

**Look at UI changes** with a headless screenshot at `--scale 2` before calling them done (real Skia and real input,
never a window or the focus; it waits for background work):

```sh
artifacts/bin/Passenger.App/debug/Passenger . --file src/Passenger.App/App.axaml.cs --caret 12:5 \
    --key enter --type "var x = 1;" --key "shift+meta+left" --click 400,300 \
    --screenshot out.png --size 1400x880 --scale 2 --crop 320,76,900,500 --theme light
```

Steps: `--key` (as a US keyboard types it: `shift+4` is `$`), `--type` (one input, so completion opens only on a trigger typed alone), `--click`, `--right-click`,
`--hover X,Y` (logical units), `--click-name NAME` (exit 2 if none), `--drag[-hold]`, `--wait MS`, `--window-buttons`, `--untrusted` (the folder held to the person's answer),
`--agent COMMAND` (an agent in the Terminal's Agent tab, every tool allowed); a step after one that opens a dialog goes
to the dialog. State is kept only where PASSENGER_SETTINGS names a folder, whose settings.json a screenshot or `--mcp`
Passenger opens on, keeping no change (short on macOS: a socket path holds 103 bytes). Headless, dispatcher timers fire only inside a running frame (`Screenshot.Pump`, `Ui.WaitFor`).

**Build facts.** Everything builds under `artifacts/`. Package versions live only in `Directory.Packages.props` (each
kept pin saying why), shared properties only in `Directory.Build.props` (the version too). Packages come from nuget.org
alone, as it signed them, at what each `packages.lock.json` pins: CI restores locked, so commit a rewritten lock file
with its change; every lock file holds all eight `RuntimeIdentifiers`, even a Windows-only project's (a publish's RID
reaches every referenced project's restore). Every recipe and CI set `AVALONIA_TELEMETRY_OPTOUT=1`. The App and the
tests run with a 4 MB `System.GC.Gen0MaxBudget`, so a young collection fits a 144 Hz frame.

## Rules

- **Native code is Rust** (the owner's rule): a cdylib or program per target, panic=abort, no third-party crate without saying why, built by cargo from its project's MSBuild target; C only where it absolutely has to be (one build for every crate: `src/Cargo.targets`).
- **Never Microsoft's debugger (vsdbg) or anything of C# Dev Kit**, including its pieces inside VS Code's C# extension
  (`.debugger`, `.roslynDevKit`, `.testDiscovery`), nor `VSCodeDebugProtocol`; nothing is copied out of an installed
  extension. Roslyn's server comes from NuGet; `Passenger.Dap` is the protocol.
- **No Avalonia Accelerate** (TreeDataGrid, DevTools: `DeveloperTools.TakeOut` removes what `dotnet new avalonia.app`
  adds); Avalonia.Controls.WebView, MIT since it left Accelerate, is allowed (#1078).
- **Every dependency, icon or asset has an open-source licence and an entry in `THIRD_PARTY_NOTICES.md`** in the same
  change (`just notices` and CI fail on a package missed): a package by NuGet id with its licence and copyright as
  stated, copied source by file and origin, assets after the marker line, a new SPDX text in
  `tools/Passenger.Notices/Licenses`, a package inside Roslyn's server in its table. MIT first. The owner's exceptions:
  Visual Studio Telemetry and Utilities.Internal inside Roslyn's server (Razor needs them), and the TextMate bundle
  licence.
- **Every program Passenger starts goes through `ChildProcesses`**, so none outlives the IDE (`Lifeline`, its watchdog outside Passenger's process tree, so a tree kill leaves it to end what the system started for Passenger, a Catalyst or simulator app adopted once found, and runs each key's end command, `ChildProcesses.AtIdeEnd`; `ChildProcesses.WatchdogOf`): `Command`,
  `DotnetCommand`, `HelperCommand` (Passenger's helpers on Passenger's runtime, never the machine's), `ConservingMemory`
  for Roslyn's server and the project host but never the debug adapter, whose program would inherit it, `DotnetQuestion`
  for the .NET CLI's questions (no telemetry, so it lets go of its folder), `Kill` for it and all it started (a group killed again until empty: a kill passes over a process forked as it kills); a .cmd or .bat runs through cmd.exe there and in the Terminal (`WindowsCommandLine.ThroughCmd`), never a cmd.exe line of a caller's own. Give each
  its folder as the disk names it, PWD too; an SDK command for a folder not trusted, or under a global.json in one not trusted (`Dotnet.TakesOnlyTrusted`), works outside it (`DotnetFolder`, as the muxer runs the SDK a global.json's `sdk.paths` names), so its arguments name the folder (`--output`). On Windows every child shares the IDE's UTF-8 console (`SharedConsole`).
  Read a child through `ChildProcesses.Output`/`Errors`/`Hear`, never `Begin*ReadLine` (banned: its disposal faults a
  read under it); a .NET program it ends has its runtime's socket and pipes taken by `RuntimeFiles`, by id and start, never a pattern, and one its children started apart from their group (DCP's dashboard, carrying `PASSENGER_LINEAGE`) by `Lifeline` once gone, never killed. Started elsewhere: the terminal's shell (Porta.Pty; on macOS `MacPseudoTerminal`, held until its reader reads, through dash to take its terminal), vstest.console, Velopack's Update.exe, an agent's
  `--mcp-attach` Passenger (`StartApart`), the system web view's helpers; a program run in the terminal is `Adopt`ed.
  Passenger's own standard input is taken at its start (`StandardInput`), so nothing it starts reads it. It works in the person's home once its command line is read (`Program.LeaveStartingFolder`; `--mcp-attach` keeps its folder), so no program it starts by name is taken from a repository.
- **A folder's code runs only once it is trusted** (`WorkspaceTrust.Trusts`, Core; a parent covers its children, kept in `StateStore.Trust`): the project host refuses an untrusted folder, git runs there without the repository's programs, nor any hook a configuration declares, nor any filter in any scope (git-lfs's included), a file git stores through a filter committed, stashed or written out by git only once trusted (`Git.UnfilteredAsync`, `FileChange.Filter`), an inherited GIT_CONFIG_PARAMETERS or GIT_CONFIG never reaching its git (`UntrustedGit.Give`), reaching no remote, on the folder's own files (`UntrustedGit.FitAsync`: settings through GIT_CONFIG_COUNT, never `-c`, which splits a key at '='; each checked-out submodule's own config too; the working tree by GIT_WORK_TREE, never GIT_DIR, which skips safe.directory, as git takes `core.worktree` only from the repository's file; a clone or init fitted to none), and TypeScript, ESLint, Prettier, headless Godot, previewers, a global.json's dotnet, BuildKit checks and restores ask first; an action that would run its code greys with `Refusals.Untrusted`, an attached agent's tool through `McpTools.Untrusted` (each tool an untrusted folder refuses, with why); trusting starts what was held back (`ProjectSession.Trust`), never a restart, a folder in a Git repository trusting the repository's top (`WorkspaceTrust.FolderToTrust`, a walk of Passenger's own, never git; what Passenger makes, New Solution or Clone, trusted as made only where `TrustsAlone`; a kept trust below a repository's top forgotten as a window takes it in), trust given only by the person, never by an agent's input into the window (`AgentAsks.PersonsAlone`, `KeptFromAgents`; as every action only the person does, an install, a change of their shell, Restart to Update, Quit and the last window's Close, and the question for each, `ConfirmDialog.PersonsAlone`: refused to an agent's input through `MainWindow.RefusedToAgentsInput` and in an agent's own Passenger through `AskedByAgent`, never `ByAgent` alone, as an agent's own Passenger's ide_action runs unmarked), trust taken back only through `WorkspaceTrust.TakeBack` (Settings › Trusted Folders), each window following it through `ProjectSession.Untrust` (`ProjectHosts.EndServingAsync` ends a folder's hosts), a trusted solution's outside projects through `WorkspaceTrust.Lend` (never a disk's root, the home folder or a folder above the open one, `Lends`; a solution an agent's call wrote never widening it, `AgentReach.WroteFor`); every MSBuild question and target run passes `WorkspaceTrust.Check` (a file-based program's through `MSBuildQuestions.AskOfProgramAsync`); every build, container run and restart of a run is refused untrusted at its one start through `BuildRunController.Untrusted`, never by an action's greying alone; an untrusted folder's HTML page is withheld from the preview. A Passenger nobody sees and a test run trust every folder; a test holds one to the person's answer with `WorkspaceTrust.Ask`, a screenshot with `--untrusted`.
- **No secret on a command line** (any process can read it): give it through the environment, or don't make it. Secrets
  are masked everywhere (Details, logs, consoles, hints, agents' answers, `ChildProcesses.Shown`, an agent's answer carrying a program's, terminal's, build's or container's words through `PassengerTools.Masked`) by one rule,
  `ContainerSecrets`, a value a fix asks for as a secret marked from then on (`ValueAsked.MadeFrom`).
- **Containers are ended by label** (`ContainerLabels`; what this process made of a Compose project only through `ContainerLabels.Ours(project, folder)`), never by `down` or `--remove-orphans`, which take the person's
  own; Aspire's unlabelled DCP containers and network through `AspireContainerOwnership`; persistent containers and the
  person's own never.
- **Colours are tokens** (`Passenger.*` in `Theme/Tokens.axaml`, the default theme every other is laid over), given in
  every theme (dark and light; the others live in Zaneris/passenger-themes, the tests' copy in
  `tests/Passenger.Tests/Themes`, Harbour's and Reef by hand, the rest by `just themes FOLDER`; Cubicle, carried in `Theme/BuiltIn`, by
  `tools/themes.py`'s `BUILT_IN`, the themes' pictures by `tools/theme-pictures.py`, `ThemeSource.Carried` naming what is carried); a theme file is read
  only through `ThemeFiles` (format 1, `docs/themes.md`; its JSON `ThemeJson.Read`; one kept over a VS Code theme through `KeptThemes.KeepOver`, its base, by id or by file, kept under `vscode/` (`KeptThemes.BaseBeside`), its name `ThemeFiles.NameOf`, its description in a language `ThemeFile.DescribedIn`, a carried theme's from `ThemeDescriptions.resx`, written in by `just words`) and laid through `ThemeResources`, so a token added to
  Tokens.axaml is one a theme may give. A theme is a `SourcedTheme`; a source is read only through `ThemeSourceReads` and
  `ThemeListing`, never at a start whose themes are kept (`KeptThemes`); `PASSENGER_THEMES` names the repository's place; a theme's picture is drawn only through `ThemeBackdrop`
  (`ThemeBackdrops`), its colours by language reach an editor only through `ThemeLanguages.Follow`, the colour-blind palette laid over it only through `StateColours`; a VS Code colour theme is read as data only (`VsCodeThemes`, a `.vsix` as a zip, nothing of it run), mapped by `VsCodeColours`, a theme's base by `VsCodeBases`, and Open VSX reached only through `OpenVsx` while the explorer is open or a theme is picked, never Microsoft's Marketplace; a token a theme may leave out is in `ThemeFiles.Optional`; the code's size in force
  is `AppSettings.CodeSize()`, never `EditorFontSize`, the person's own and null until set;
  Fluent's keys are mapped once in `Theme/FluentKeys.axaml`. The window's typeface
  is the resource `WindowFonts.Key` (macOS tracking `WindowTracking`), the code's `CodeFonts.Key`; a control drawing its
  own words takes `TextElement.GetFontFamily`, never a named family. Passenger carries no font for a language's script (Inter and JetBrains Mono are its own design): a language no installed face draws (`ScriptFonts.Lacking`, the one check; its distribution's package from `LinuxFonts`, each checked in that distribution's own index) is never in force: Settings greys it, `settings_set` refuses it, `--language` refuses it once Avalonia is set up (`Program.Refused`; a person's start ends through its lifetime before any window), and `LanguageSetting.InForce` passes over it, the system's or English in its place, said once. AppKit's language is set only through `AppKitLanguage`, before Avalonia starts; the language Settings keeps, read at a start, is `LanguageSetting.Kept`. UiRulesTests fails on a colour or non-zero
  CornerRadius written outside `Theme/` (but the content's own) and on an unmapped Fluent key, and holds every colour to WCAG AA by what Tokens.axaml declares it is read on (`read:Text`, `Mark`, `Edge`, `None`), a colour a list's row draws declared read on `RowSelected` too (UiRulesTests reads the rows' code, `RowsCode`), as `tools/themes.py` writes by. No access keys:
  `Shell.axaml`'s ContentPresenter style shows words as written, a native menu item's through `MainWindow.NativeWords`.
- **Words a person reads come from resources**: a `.resx` beside its home class makes them `Words` (`.Shown` for the
  person, `.English` for agents, logs and comparisons; PSG0012–PSG0017, the last following a string to where it becomes
  words, which another program's own words, a command line, code or a name pass only where `[VerbatimWords(why)]` marks
  the place keeping them); a control's words only through `ShownWords` (in
  markup `editor:ShownWords.Tip="{x:Static app:WindowWords.Minimize}"`, held by UiRulesTests), words kept in state through
  `KeptWords`, a console's own line through `OutputView.Say` (an agent reads it in English, `ForAgents`), a failure a person reads a `RefusedException` or `IWordedFailure` (Core's `MalformedException`, `RefusedOperationException`, `DiskRefusedException`; .NET's own through `SystemFailures.Of`, never its `.Message`; a command line's refusal through `Program.SaidAtStart`), words crossing a process keyed (the
  debugger's `DapMessage`, the extension's `Wording`, Passenger's container tools' `InContainer.LineOf`, the Windows Forms designer's `DesignerSaid`, made only through `DesignerSays`; an app inspector's (the Live Visual Tree's sources, styles, why-nots, NoSource) `InspectorSaid`, made only through `InspectorSays`, keyed in the App's `LiveTree/InspectorWords`, the window's own through `InspectorSaid.Of`, a wire record compared for sameness comparing its lists item by item; a place in the window (a menu item, a Settings page, another program's menu) written only through `PlacePath.Of` (`MainMenu.PlaceOf`, `SettingsDialog.PlaceOf`), never a separator by hand; a tip given only through `ShownWords` or `TrimmedTip`; a .NET failure's `Message` never through `Words.Verbatim`, PSG0012's messages sweep refusing it, but through `SystemFailures.Of`/`RefusedException.Of`; a card in a window's own editor no server reads through `CodeAssist.CardsIn`; the empty-state rule following words through variables, `WordsGiven`); a number, while, size or moment a person reads `Numbers.Words` (`Column`, `Percent`), `Durations.Words`, `Sizes.Words`, `Moments.Words`, their `Said` forms for agents and logs alone (`[EnglishOnly]`); a list a person reads sorts by `Collation.Shown` and their search matches through `WordsMatch`; an enum's name `Words.Named`, code shown as code `Words.Code`. UiRulesTests' pseudo-locale run fails on English shown in any window. An ICU message writes a literal apostrophe beside a brace as `''`:
  a single `'` before `{` quotes the argument into text.
- **An identifier is named from its home** (`[IdentifierHome]`: action and tool window ids, DAP and LSP names,
  `McpTools`, each `PASSENGER_` variable, `TokenKeys`, `IconKeys`, `StyleClasses`, `VimKeys`): PSG0001 (`Rules.cs`) fails its text
  written anywhere else, a plain word only where a member marked `[IdentifierOf]` its home takes it.
- **Async is awaited**: no async void (PSG0002), no async lambda given to a void delegate (PSG0003), no blocking wait on
  a task (PSG0004, through `AsyncWaitHandle` too; a read where the task has certainly ended passes); a caller that must
  stay synchronous goes through `Synchronously.Run` (the App) or, in a library, Core's `Blocking.Until` for a task no thread
  it holds ends, saying why.
- **Thread-pool work goes through `BackgroundWork`** (`Run`; `Debounce`, not a `DispatcherTimer`), so screenshots and
  tests wait for it; `Unheld`/`UnheldThread` for work that mustn't hold them, saying why (PSG0006; a test's own through
  `Waiting.Apart`). A synchronous Parallel loop runs through `ApartScheduler.ForEach`, on threads of its own (PSG0010), and a stream whose reads block for a session's life through `ApartStream`.
- **A catch-all is a boundary** that passes on what it caught (PSG0005); a catch around the runtime's interop takes what
  it can throw, `Failures.OfRuntime` (`OfReading` for files and metadata).
- **A malformed flag or environment value is fatal**, never a silent default (`LaunchOptions.cs`).
- **A warning is fixed at its cause.** NoWarn, a pragma, a lowered severity, a suppression, an analyzer's baseline, or a
  raised budget or limit does not count as fixing it.
- **Work nothing awaits goes to `IdeErrors.Observe`** (`Core.UnawaitedWork.Observe` below the App), a fault no one is to
  hear to `UnawaitedWork.Dismiss`, a wait however it ended through `task.Ended()`; never a bare `_ =`, `ContinueWith` or
  a call left as a statement (IdeErrorsTests reads the built IL).
- **One threading rule.** Controls, documents, the window's `ProjectSession` and its parts, controllers and views belong
  to the UI thread (`UiThread.Check()` in entry points). Text, Vcs, Workspace, Packages, Lsp, Dap, Debugger and Profiler
  never reference Avalonia and raise events on any thread; Editor, Languages and Terminal on the UI thread. The App
  crosses from another thread only through `UiThread` (`Post`, `Marshal`, `InvokeAsync`).
- **A path read out of a program's or a file's text** (a frame, a compiler's message, a link, a PDB's document) is asked of the disk only where `FoundPaths.Askable` lets it: never a share's, a device's or one under an automount root, a window's open folder held through `FoundPaths.Reach`, a path a project's own assets, project file or nuget.config names held to it too (`ProjectInputs`), an include's or asset's Source in a folder's XAML through `XamlProject.ResolveSource`, a place for packages a folder's text names through `PackagePlaces` (at or inside the person's own cache, `NuGetSettings.PersonsPackageCache`, theirs wherever it lies), `Askable(path, folders)` taking the folder itself as reached; a file address through `FoundPaths.OfFileAddress`; `ConsoleLinks` asks off the window's thread, and a test reads a line's links through `Ui.LinksIn`.
- **Paths are canonical** (`PathNames.Canonical`, symlinks resolved, as MSBuild and Roslyn report them); compare with
  `PathNames.Comparer`/`Same`/`IsUnder`, names in one folder with `NamesIn(folder)`, never `Comparison` for a path; walk
  a project's folders with `FoldersUnder`, the open folder's files with `FilesUnder`; show one with `PathNames.Shown`; a path below a folder in forward slashes is `PathNames.Relative` (out by `..` only through `Route`), never `GetRelativePath(…).Replace`; where one is once files moved `PathNames.AfterMoves` (the moves in turn; back `BeforeMoves`).
- **Lines differ by reader.** Roslyn ends a line at a lone '\r', U+0085, U+2028 and U+2029, an XML reader (XAML's
  compilers, BAML, XamlIl) at a lone '\r' only. Every place crossing to a server, compiler, PDB or running app goes
  through `ServerLines`/`ServerPlaces`, never `new TextPosition(line, character)`; the debugger's lines through
  `Debugging/BuiltLines`. MCP's places are the editor's.
- **Writes go one way.** Every write first passes `EditorArea.ClearAsync`, the gate for what the person's Godot editor
  holds unsaved (an agent refused, `Refusals.HeldInGodot`); `TrySave` refuses a held file unless explicit or let
  through; a command writing outside its recording asks first (`Recording.ClearAsync`). A workspace file:
  `FileText.Save` (atomic, metadata kept, a hard-linked file in place, a read-only one refused, Local History given the
  old bytes); a file made anew in a folder only its owner enters made theirs alone, and every file written in a store of secrets (`SecretStores`: user secrets, Aspire's) made the person's alone, a folder made there 0700 (`FileText.ModeOf`, `FileText.Secret`), a nuget.config written for NuGet the person's alone as NuGet leaves it (`ownersAlone`), a secrets file Passenger may not make a folder for watched with `makesFolder: false` (`SecretsWatch`); a file the IDE makes `SaveNew` (its .editorconfig's end_of_line and charset), only where none is yet `SaveNewOnly` (`AtomicFile.MoveNew`), again `SaveOver`; one the
  window changes itself `MainWindow.ChangeFileAsync`, an export over a file the person names `MainWindow.ExportAsync` (streamed, `FileText.WriteAsync`), a write past `FileText.KeptLimit` kept as a delete keeps files (`MainWindow.ReplaceWholeAsync`: the old file to the Trash, the new through `Recording.CopiedAsync`) or the person asked first where the Trash can't take it; a file landed byte for byte (a publisher's output) `LandedFiles`;
  a file handed to git for one call (a commit's message, a private index, the data Passenger's gpg signs: `CommitFile.Signed`, beside the operation's socket, deleted at its end) `CommitFile`, never `GetTempFileName` and a replace; any other whole file `AtomicFile.Write`, a written file put in another's place `AtomicFile.Move`, never `File.Move(…, overwrite: true)` (PSG0009), a replaced Windows file keeping its own access list, owner and label (`WindowsFileAccess`), a file that may be a link (a shell's startup file) written to the file it
  names (`AtomicFile.Target`); a state file only the person may read `OwnFiles` (the state folder, logs and Local History the person's alone: `StateStore.Own` at start, `OwnFiles.Made`/`Append`/`Write`, an earlier one put right once by `OwnFiles.Tree`); never `File.WriteAll*`. An open
  project, solution, filter, nuget.config or Directory.Packages.props is saved before Passenger writes it and loaded
  after (`SaveBeforeWriting`). A save's final line break is `.editorconfig`'s `insert_final_newline`, else the setting's (`OpenDocument.EnsuresFinalLineBreak`), in `TextEditing.Saving`'s one plan. Server edits pass `LineEndings.Fit` then `Indentation.Fit`. A formatter of Passenger's own that writes the file's indentation passes `LineEndings.Fit` alone (`GherkinAssist.LineEdits`); a closed file with no line break yet takes its .editorconfig's end_of_line (`WorkspaceEdits.Edited`).
- **A change of several files, or a move, is one command of global undo** (`EditorArea.Commands.Record`; `RecordWrites`
  for one that waits between writes; moves through `Recording.Move`, never a bare `EditorArea.MoveFile`; Undo of a file a command made removing the folders made for it that it leaves empty (`CommandHistory.Creation.Folders`); deletes kept, each moved to the Trash as where it went through `CommandHistory.Recording.Deleted(path, Trash.Move(path))`, never its bytes, a window's delete for a command through `DeleteAsync`/`TrashAsync` with it (`within`), Git's files no commit has through `VcsController.MoveToTrash`, never deleted in Vcs; a copy through `Recording.CopiedAsync`, which Undo moves to the Trash while it is as copied and Redo brings back; a paste failing partway taken back, `Recording.PutBack` for what it replaced, two of one name refused before any goes, `MainWindow.PutAsync`).
  A closed file changes through `Recording.Change`, written off the window's thread, every write of closed files in turn
  (`CommandHistory.InTurnAsync`); Undo and Redo put them back off it, a `Part` saying why it could not be put, one the
  disk may refuse going `First`, one refused partway taking back what it did. The window follows only what a change
  made, moved or deleted (`ProjectSession.CameOrWent`), never a whole re-read of the folder; one that may make or delete
  a file runs in `AssistContext.ChangeFilesAsync` (`MainWindow.Following`): the watcher hears the IDE's own writes as
  saves (`FileText.Writing`), and Roslyn's server takes a file heard changed into no project.
- **Saves land in order.** A save Windows refuses while another program holds the file lands in the background
  (`FileText.Landed`); what hands files to another program (a build, Git, a restore, an agent) waits for it
  (`SaveAllLandedAsync`); a change writing closed files is done only once its own writes landed
  (`WorkspaceEdits.LandedAsync`, `Recording.LandedAsync`).
- **A file shown read-only refuses every change** (`TextDocument.IsReadOnly`, set only by `OpenDocument`; every file in
  a package folder an evaluation names, `PackageFolders`; a file read-only by where it lies refuses every write, open or not, `ReadOnlyFiles`); an action on it greys with `Refusals.ReadOnly` (CodeAssist's code actions by their `writes`; an editor action changing text, `EditorActions.IsChange`, by the editor it goes to, `MainWindow.ChangeRefused`, its keys saying why, a text box with the keys taking its own, `MainWindow.TextBoxEdits`; an agent's refactor, rename and code action refused up front; every read-only `CodeEditor` gives its `ReadOnlyWhy` in `Refusals`' words, typed text refused through `CodeEditor.TypingRefusedEvent`, a console's program input taking the menu's Paste, Backspace and New Line, `OutputView.TakesEdit`).
- **State is a `StateDocument`** in the one `StateStore` (versioned, `Clamped`, debounced, merged, a bad file set aside
  as `.bad`, a change still waiting written as Passenger ends, `StateStore.LandWaiting`), read off the UI thread, never a file of its own; a path in the state's cache `StateStore.Cache`/`CacheIn` (canonical, `CacheFolder`); per-folder state under `workspaces/<name>-<hash>/`, held
  by each window with it open; reads and writes hold a lock every process honours (`StateFile.Hold`, a read through `StateFile.ReadHeld`); a renamed key moves in
  `IStateDocument.Renamed`; a value of the wrong kind is passed over alone. Every number box is made through `NumberBoxes` (`Counting` for a quantity in the person's number format, `Naming` for a port's plain digits). A Settings row is an `OptionRow` (its label above its editor on a narrow page), an editor narrowing by `MaxWidth` (`OptionRow.EditorWidth`, a number box `OptionRow.NumberWidth`; a note wraps where `OptionRow` lays it) and a field with what follows it (a button, a unit) through `NarrowingField`, never a fixed `Width` (UiRulesTests). A process nobody sees reads PASSENGER_SETTINGS's settings once as it starts (`SettingsStore.KeptWhereNamed`, any thread), their logs' switches in force before anything begins (`SettingsStore.LogsInForce`), and its window opens on that read. A new setting: an `AppSettings` property,
  its row and range in `Declared` at its place among its page's rows, which Settings adds in `Declared`'s order (a row
  the dialog builds itself through `AddOptions`' one table) (refused values `Refused`, which Settings and `settings_set` ask), a line in `MainWindow.Follow` or `SettingsStore.InForce`, a look's in `SettingsPreview.Over` and
  `MainWindow.OnPreviewChanged` (`VisualsInForce`) instead, so Settings shows it before Apply; a row another setting
  voids says so (`SettingRow.When`; a hand-built row through `SettingsDialog.Following`); a row a file's .editorconfig says over declares its keys (`SettingRow.Over`), from which its note's words, the live line under it (`FolderEditorConfigs`) and `settings`' `editorConfig` come, never words of its own. A setting a theme may default is a `ThemedChoiceSetting`, its `AppSettings` value
  nullable and read through an in-force method (as `CodeSize()`).
- **Every action is an `IdeAction`** in the window's `ActionRegistry` (ids and keymaps in `AppActions.cs`): keys, menus,
  Find Action, context menus and MCP's `ide_action` all run it; `WhyNot` greys it with why; an action's file is `ActionContext.File` (the file shown, `EditorArea.ActiveFile`), a tab of no file reached only through `ActionContext.Shown` (`Refusals.NeedsTab`); titles come from the
  registry (`TitleWhere`), one that asks more ending in "…"; what's missing is said in `Refusals`' words (RefusalsTests
  fails a copy). Work that takes a while holds a `Working` (`ActionWork.Begin`, a second ask told the work's `Busy(id)`) from its first moment to its hand-over,
  saying each stage, honouring `Stopping`, and tells what it came to (`Working.Tell`), which `ide_action` answers and the status bar shows in its stage's place (`Working.Told`, `StatusBar.ShowWork`);
  toolbar buttons bind with `ActionButtons.Bind`.
- **An agent's paths are the open folder's** and, trusted, its solution's projects beside it (`ProjectSession.Reached`, the one list `WorkspaceTrust.Lend` takes): every tool's project goes through `PassengerTools.NamedProject` (`NamedProjects.Of`: its shown name, its file's name or its path), every tool's path through `PassengerTools.Resolve` (`AgentReach`, `Refusals.OutOfReach`), a tool writing the file it names with `changes: true`, refused as read-only by where the file lies, outside them only reading what Go to Declaration leads to; only `open`'s folder or solution and the debugger's places take any path (`Named`), never a share's (`FoundPaths`), a breakpoint outside reach telling nothing of its file; a setting naming a program or a server it asks is the person's (`AppSettings.PersonsAlone`); the consent question shows each argument whole (`AskedArguments`).
- **An agent never takes the person's keys or brings a window forward** (`ActionRegistry.RunForAgent`,
  `DockHost.ShowBehind`); `AgentAsks` cancels an attached agent's focus moves and refuses its popups and modal dialogs
  (`Refusals.AsksThePerson`; a popup host asks `AgentAsks.Refused`); a file it opens comes in a tab behind.
- **One way out to the system:** a browser only through `MainWindow.Browse`, the file manager only through
  `ShowInFileManager` (both recorded for tests), the system's panel for a folder or file only through `Pickers`, the
  clipboard only through `ClipboardText`.
- **Shortcuts follow Rider's** Visual Studio (Windows) or Visual Studio OSX (macOS) keymap, and its VS Code and IntelliJ
  (`$default`, `Mac OS X 10.5+`) keymaps for those presets, resolved as IntelliJ does (own list, plugins' descriptors,
  the parent); a keypad key Rider binds beside a main key is bound too; a modifier tapped twice is a shortcut. A key
  IntelliJ gives two actions by place goes to one, said where it's bound (`AppActions.KeysIn`). Mouse gestures:
  `Keymap.Bind` takes Rider's notation (`meta shift button1`); an editor asks its window's keymap and names no IDE
  action; the side buttons run window-wide; an action's `shortcuts` list gives exactly its keys and gestures; a gesture
  gives one click (run on release where pressed) and one drag (`EditorActions.IsDrag`).
- **Workflows run only by hand** (the owner's choice): never `gh workflow run` unless the owner says. Commit messages go
  through a file (`git commit -F msg.txt`): backticks in a `-m` string are zsh command substitution.

## Where things are

Projects in `src/`; `find_symbol` finds the rest from the names here. A pointer's "never" is a rule.
- `Passenger.Core` (no UI), where each of these is the one way: a command's program `Programs.Command`/`CommandIn` (never a Windows `.exe` or `.cmd` name spelled by hand), a file on the PATH `OnPath`; .NET's folder
  `Dotnet.Root`, never `Dotnet.Host()`'s folder, for a folder's work `Dotnet.Root(folder)`/`Host(folder)` (the first installation holding the SDK its global.json takes, its `sdk.paths` searched as the muxer does, `Dotnet.Find(folder)`), which `DotnetCommand(args, folder)` and `NamingDotnet(start, folder)` take; a request of a host `OutboundHttp` (an answer read whole `OutboundHttp.ReadAsync`, a stream held to a limit `Streams.Bounded`); a Unix socket `SocketFolders`, the user's own temporary folder on the startup disk whatever TMPDIR says `UserTemporary` (a state's own folder in it `Of`, made the user's own `Own`); a C
  call made in more than one place `Libc`, a Windows one `Kernel32` (a process's program `ExecutableOf`, never `Process.MainModule`, empty until its loader ran); whether a process runs `DotnetProcesses.Runs`, a `Process` held too, never
  `HasExited` (PSG0007): ended, one Passenger started has an `ExitCode` to read, one found by id none; a PASSENGER_*_MS
  `EnvironmentValues.Milliseconds`; a wait's limit `Deadline`, a time between the IDE's own moments `Stopwatch.GetElapsedTime`, never `DateTime.UtcNow` or `Environment.TickCount64` (WallClockTests, over all of `src`; the wall clock only for a moment shown, kept, or set against a file's or another program's time); a PASSENGER_* stand-in for a host `EnvironmentValues.Address` (read in Program.Main's checks); a Windows command line `WindowsCommandLine`; git's environment variables `GitVariables`; the version `Product`, Passenger's own program `Product.Program`; a while, size or count for agents and logs `Durations.Said`, `Sizes.Said`, `Numbers.Said` (a person's `.Words`), a signed number a program or an agent reads written in the invariant culture (PSG0011: .NET writes U+2212 under sv-SE); the XDG folders `XdgFolders`; a file name of a text's hash, or one every file system takes, `FileNames`; a log below the
  App `PassengerLog`, never `IdeLog`; an MSBuild name Passenger writes `MSBuildNames`, a property on a dotnet or MSBuild command line `PropertySwitch.Of`, never a `-p:` by hand (PropertySwitchTests); another program's or a person's
  JSON `JsonMembers` (`Value` for a member of any kind), never a bare `TryGetProperty`/`GetProperty` (PSG0008); a search
  by halving `Sorted`, never a loop of your own; the newest of folders named by versions `VersionOrder.Newest`; a primitive `PrimitiveTypes`; a tree depth first `Trees.DepthFirst`; a PDB's Source Link map `SourceLinkMaps`; an attribute's type in metadata `AssemblyFacts.AttributeType`/`TypeOf`; a file's stamp (length, last write, through its links) `FileStamp`; where a path leads through its links `FileLinks.End`, one link at a time, never `ResolveLinkTarget(…, true)` (PSG0018); an SDK into an installation
  `DotnetMerge`; a path in a project file `ItemPaths`, which files an MSBuild value names `ItemPaths.Matches` (its parts `ItemPaths.Parts`), a project file's items `ProjectItems`; a Mac program's slices and what it links `MachOFile`; whether this process runs translated `Dotnet.Translated`, a program's processors
  `ProgramProcessors`; work any thread asks for by
  key (a download), begun once however many ask, an ask that stops waiting never letting it go, `SharedWork` (`unheld` where any window asks, saying why); a folder first on a PATH `Programs.FirstOnPath`; the system's command key `CommandKey` (Passenger's keymaps through `Keystroke.Command`, an agent's `primary` through `HeldModifiers.Held`, an unseen app's hotkeys), never `OperatingSystem.IsMacOS()` for it; a walk up a folder's parents `FoldersUp.From`, what it finds there only through `FoldersUp.Found` (ending at a folder another user owns or a root-owned one every user may write, passing over what another put there; a test's stand-in `HeldByAnother`), never a `GetDirectoryName` loop of its own; a shell's kind `ShellKinds.Of`, a word quoted for sh `ShellKinds.QuotedAsSh` (each shell's own through Terminal's `ShellWords`); a name written in C#, a reserved word's @, `CSharpNames.Written`; a text cut short with its "…" at a whole character `TextCuts.To`; a macOS app bundle from a path `MacBundles`; requests to a peer answered by number `PendingRequests` (one asked after its end fails at once), never a table of one's own; the person's own Windows environment (Path, a variable) `UserEnvironment`, never the registry by hand; a Linux process's stat `ProcStat`, a group's processes `DotnetProcesses.InGroup`.
- `Passenger.Text`: the rope, `TextDocument`, editing commands as pure functions to an `EditPlan`, `FileText`; an XML
  value through `XmlEntities`, never `SecurityElement.Escape` or a hand Replace; a place in the text held by an anchor
  (`AnchorAt`), never your own `TextEditing.Map*`; an end tag typed over by hand `EndTagTyping`, never a caret jump; a line's start, end and the next line's start in a string `TextNavigation.LineStart`/`LineEnd`/`NextLineStart` (its indent `IndentOf`, `IndentBefore`); a range trimmed of white space `TextRange.Trimmed`; edits made in a string `TextEdit.Applied`.
- `Passenger.Editor`: `CodeEditor`, `Keymap`, `EditorActions`; the code font is `CodeFonts.Key`, never a `FontFamily`
  written elsewhere; a family code or the window's words are drawn in is named through `FallbackFonts` (`Carry`, `Of`), an emoji's fallback asked in
  `und-Zsye` (`FallbackFonts.LanguageOf`), never the culture's, or fontconfig names a text face,
  so what it lacks takes the platform's own fallback; a view drawing its own text takes the input method through `ViewInputMethod` (CodeEditor, TerminalView); the editor names no debugger, test or VCS concept (`IGutterColumn`, EditorRulesTests); a file's
  editors draw its one `DocumentDecorations`, never fed per split. Vim mode: `Vim` decides a key's meaning purely over the editor's
  `IVimView` (`Vim.Commands`, `Vim.Operators`, `VimMotions`, `VimTextObjects`) and `CodeEditor.PressVim` takes it before
  any keymap; z commands run the editor's folding actions through `IVimView.RunFolding` (`FoldActions`), never a fold model of Vim's own, and where insert mode stops is the mark ^ (`Vim.LandStop`); an operator forced by v, V or CTRL-V takes its motion's ends from `Vim.Unforced`, a block through `OperateBlock` over visual block's path; insert and replace mode open the fold at their carets (`Vim.OpenAtCarets`); an insert session is one `EditKind.Joined` step, `.`'s edits one too (`FollowVim`); normal-mode carets
  settle in `SetSelections`; a closed fold is one line to Vim mode (`IVimView.Folded`, `TextEditing.ShownLine`), a move opening one only as `'foldopen'` does (`Vim.OpenLanded`), word, paragraph and search steps begun in one going on from its edge (`VimMotions.OutOfFold`); registers are each window's own (`CodeEditor.VimRegisters`), `+`/`*` the clipboard; visual mode's stretches are the editor's selections, a selection made
  otherwise entering it (`Vim.FollowSelections`); macros are pressed again by `CodeEditor.ReplayVim`; Vim's key names are `VimKeys`, J's and gq's join `Vim.JoinSpace`; mappings come from the state folder's vimrc (`VimMappings`, read through `VimMappingsFile`), `gq` wraps through `VimWrapping`, `=` lays out through `CodeActions.ReformatLinesAsync`, its Ctrl keys go to Vim or the keymap by `Declared.VimKeysToKeymap`, a read-only file refuses through `IVimView.Refuses` (`CodeEditor.ReadOnlyWhy`), a mapping's key waits `timeoutlen` through `CodeEditor.FollowVimTimeout`, and a command line of several commands (`Vim.Bars`) or one run in each file or place (`:bufdo`, `:windo`, `:argdo`, `:cdo`, `:cfdo`) runs only through `MainWindow.RunVimAsync`, one command of global undo, each file's steps joined by `TextDocument.JoinUndoSince`; whether a final line break ends the file or begins an empty last line is the file's, as Vim's 'eol' (`IVimView.KeepsFinalLineBreak`, of what was last read or saved), passed to every `LastLine`/`Settled`; a key that types on the command line goes to the platform and comes back as text input, and text the command line takes without a key of its own (an input method's, a dead key's) goes through `CodeEditor.TypeOnVimCommandLine`, the input method's window at the end the host gives (`VimCommandLineEnd`, `StatusBar.EndIn`); search and the ex command line are Vim's own (`Vim.Search`, `Vim.Ex`,
  `VimPatterns`) over `TextSearch`, and what only the window can do comes as a `VimRequest` (`MainWindow.Vim.cs`);
  a count cut short fails the operator but leaves the caret where it ran out (`Vim.ranOutAt`); Vim mode is written from Vim's observed behaviour and help alone, never its source; `VimTests` holds it to tools/vim.sh's pinned Vim (`just vim`). A pattern made from a repository's or a person's text runs on `RegexOptions.NonBacktracking`, a person's own regex through `TextSearch.IsWrittenMatch`; a regex's time limit is `TextSearch`'s (`AtOnce` on the window's thread, `Apart` off it), never its own, and one stopped is said as `TextSearch.RegexStopped` wherever it cuts an answer short. A word's characters are `WordCharacters` (moves, whole words, Find's Words, Vim's motions and `\<`, `\>`, `\k`), never `char.IsLetterOrDigit` or .NET's `\w`; a character's columns `WideCharacters.Cells`, counted through `TextNavigation.ColumnAfter`/`VisualColumn` (Passenger.Text).
- **A key costs what it changed, not the file's size**: keep it so. Wraps, rows, folds, hints and built lines move only
  where an edit reaches; a highlighter keeps colours an edit didn't reach (`KeptColours`, `ChangedWithin`); a row is a
  retained visual (`CodeEditor.Rows.cs`) drawn again only where its key changed, the caret's blink only the overlay;
  shapes are made at the origin and drawn through a translation (`CodeEditor.DrawShape`; FlingTests, ScrollingTests, RetainedRowsTests).
- `Passenger.Languages`: C# by Roslyn's parser in-process, each open file's one syntax (`OpenDocument.Syntax`), never a
  fresh parse, every parse's options from `CSharpParsing`, never its own; the rest by TextMate grammars through Tint
  (`TextMateHighlighter`, `ScopeColours`). A new language: one `Language` entry, its grammar and a notices entry;
  compare entries, never names. A finder never tells its answer inside a document's `Changed`. A run of line comments folds only through `CommentRun`, each language's own reading saying which lines are comments; a fold whose code is commented out is kept by `FoldList.Refolded`. A recursive reader of a
  person's text goes through `DeepestNesting` and checks the stack at each level (`StackLeft`), as a level's cost is the
  platform's: no text ends the IDE. Roslyn's parser recurses unchecked,
  so every in-process parse goes through `CSharpParsing.Parse`/`Changed` (`DeepText`), never `ParseText`; its depth is
  read as Roslyn's lexer reads strings, comments and a condition's branches (`Brackets.ReadCode`), a key's around what it changed
  (`TypedMayGoDeep`), and a `?[` is read ahead to its expression's end, so 11 of them at once are too deep.
- `Passenger.Xaml`: Passenger's own XAML core (a library's own XAML, a Source Link entry, read for a project referencing the library, `XamlProjectBuilder.ForLibrary`, marking no problems and previewing nothing, `XamlDocument.IsLibrary`) (a XAML file's URI in its assembly only `XamlProject.UriOf`/`PathIn`, never a pack:// or avares:// string built elsewhere; a theme dictionary's variant only `ThemeVariants.VariantOf`) (no Avalonia; WPF shares it; not Avalonia.Ide.CompletionEngine); Reformat Code's one layout of XAML and XML is `XmlFormatter` (XML's result held to `XmlContent.FirstChange`, refused past whitespace), the file's .editorconfig read again first (`XamlAssist.ReformatMarkupAsync`); a library's file an include names is `XamlProject.LibraryFileOf`, had only through `XamlAssist.LibraryFileAsync` (`ILibraryFiles`, its Source Link), never a fetch of its own; a
  binding's path is read once (`BindingPath`) for the check, Go to Declaration, uses and completion. MAUI's XAML is a
  dialect of it (`MauiDialect`, its implied namespaces in `XamlFile`); a `{…}` a dialect reads as a C# expression is the
  compiler's to check (`XamlDialect.IsExpression`), its places in the value and the code mapped only through `MauiExpressionCode.CodeAt`/`WrittenOver`, never halved (an attached property's read reorders them), its hover the server's own through the extension's `MauiExpressionHover`, an agent's question in one waiting through `PassengerTools.ServerSettledAsync`, the wait every C# question takes. A MAUI expression is answered through the extension's `MauiExpressionDocument`, written from the editor's text as MAUI's generator writes it, never from its `.xsg.cs`; MAUI's runtime loader reads only the namespaces a file writes and takes a merged dictionary's Source from the build, so the preview sends both written in (`MauiPreviewText`); the live check reruns the generator in a fork (`MauiXamlChecks`), asked again as the server loads projects (`XamlService.ServerLoaded`), never only as the file opens; a namespace whose `targetPlatform=` names another platform is passed over (`XamlDialect.TargetPlatformOf`, `BuildsFor`), and a framework's reference pack is the one the SDK's `KnownFrameworkReference` names (`FrameworkDependencies.TargetingPacks`), never `<framework>.Ref` built by hand.
- `Passenger.Lsp`: the LSP client (StreamJsonRpc, whose types never leave the project), `LspDocument` (never a change
  between a "\r\n"'s halves), Roslyn's server (`RoslynServer.targets`), the web servers under `web/` (to move a pin:
  edit `WebServers/package.json`, `npm install --package-lock-only --ignore-scripts`, the notices' "Inside web/").
- `Passenger.Roslyn.Extension`: Passenger's handlers inside Roslyn's server (`src/Publicize.targets`); a handler reads
  the solution, never changes it; a document's root and semantic model are read together through `SyntaxReads.BoundAsync`.
- `Passenger.Host`: MSBuild in a process per SDK and global.json (`ProjectHosts`); a design-time build's global properties reach every build it runs, so none is one such a build refuses (never `UseAppHost=false`; the apphost kept unmade by `ComputeNETCoreBuildOutputFiles=false`), and what any of them logs is the built project's, said from the logging project's file (`DesignTimeBuilds`); Inspect's answers kept through `KeptAnswers`, checked outside its lock; `hold` keeps design-time builds off
  while Passenger builds (Windows lets one writer have a file); a round of design-time builds ends once the processes its session started are gone (`SessionProcesses`), and a folder let go of for a move or delete holds back every project that reaches it (`FolderBuilds.Reaches`). File-based programs `ProgramFiles`; `dotnet run-api`
  decodes a directive's text once and writes it unescaped: `#:ref`'s metadata is the real file, a Compile's Include is
  read again by MSBuild.
- `Passenger.Vcs`, `Passenger.Workspace`, `Passenger.Packages`: UI-free Git, folder and NuGet code. A JSON text edited in place is read through `JsonText.Read`/`TryRead`, a YAML scalar written or read through `YamlScalars`, a C# literal written where Roslyn is not through `CSharpLiterals` (linked into the inspector and the designer). A revision's text
  `Git.BytesAtAsync` in the open file's encoding, never `git show` decoded as UTF-8; a git asked for in a folder that is gone answers `Git.Gone`, never "git is not installed"; whether git stores LF and CRLF alike `Git.BreaksStoredAlikeAsync`, never a rule of autocrlf or attributes; an operation writing the working tree tells its files first (`Git.Writing`), Local History reading them (`LookBeforeAsync`); every git call but a clone through
  `Git.RunAsync<T>`; paths on git's input, never its command line; git's questions only through `GitAskPass`, GPG's
  through Passenger's own gpg (`GpgLoopback`; gpgsm's for X.509; Git for Windows' MSYS gpg given its home as MSYS reads
  one, `MsysGpg`, its agent inheriting none of Passenger's handles, `StandardHandles.NotInherited`; every gpg found by
  `GpgPrograms`); signatures read for the rows shown, never by `%G?` in a read; a git that may ask ends with its folder
  (`GitQuestions`); the status bar's Git reads `VcsController.Upstream` and `Divergence`, counted only when the branch, upstream or refs move; an agent's `vcs_commit` lines go through `PartialCommit.Touched`, a file committed in part keeping what the index staged with the commit taken in (`PartialCommit.Restaged`), never reset to the commit, and a failed whole-file commit putting the index back (`Git.PutBackAsync`); moves reach the index only through `VcsController.Moved`, batched (`Git.MoveInIndexAsync`, `IndexMoves`), never one git per file; a commit's own index is `Git.PrivateIndexAsync`, which starts from `read-tree -m -i --index-output` (without `-i` a staged file changed since is refused) (the real index's stats), never
  a plain `read-tree`, which reads every file again.
- `Passenger.Dap`, `Passenger.Debugger`, `Passenger.DebugAdapter`: Passenger's own debugger behind its own DAP. On a
  device it runs through `Passenger.DebugRelay` (Rust, core and alloc over the C library), loaded by the Debug app as its profiler, which knows only the
  callbacks' argument kinds: `Passenger.Debugger/Relay` plans each interface from the interop declarations, keeps answers
  in `RelayAnswers` keyed by the interface declaring the method (ICorDebug's interfaces reuse slot numbers), those naming a method's version only until an update (`RelayAnswers.ForTheCode`, `RelaySession.NewCode`), and answers
  or refuses a raw pointer no plan can size on the host; the relay's answers held to what was asked (`RelayConnection.Call`, `RelaySession.Misread`), anything else ending the session (`IRelayLink.Broken`), a value's size kept per object (`RemoteObject.Size`), an in-memory module's image read only through `ModuleImages.Read`, never at the size the module claims, a generic value written only through `CorDebugValueExtensions.SetValue(ReadOnlySpan<byte>)`, refused shorter than its size, metadata from an app's memory opened only past `DeviceMetadata.Refused` (the runtime's reader widens every column under `#JTD` after checking the tables' sizes); a Hot Reload update through it first has the app's debugger make its own copy of the module's metadata (`RelaySession.AppMetadataMade`), which its ApplyChanges assumes, and an update the app took is applied to the host's copy of the module's metadata too (`DeviceModules.Updated`), one scope per module.
  `Passenger.ContainerTools` runs inside a Linux container, carried only in the release's archives.
- `Passenger.Profiler`: EventPipe and ClrMD (its Azure packages stay carried; its DAC stays loaded once used: unloading
  it crashed on Linux); recording in a container trusts nothing in a frame. A TraceEvent read's failures are `TraceFailures`, a trace cut short `Snapshot.CutShort`, a trace file reaching TraceEvent only as a stream Passenger opened (`Snapshot.Opened`), never by its path, whose constructor holds the file when it throws; Profile's program is ended through `ProfiledProgram.Kill`. A heap dump is Passenger's own (`DumpTool`):
  the runtime's createdump writes into the program's stdout, and Windows' dumps only its parent.
- `Passenger.UpdateHandlers`, `Passenger.Inspector` (+`.Wpf`, `.Maui`; `Protocol.cs` in every end; a MAUI app read only through MAUI's own API, `IVisualTreeElement`, Android's views only through `AndroidViews`, UIKit's through `AppleViews`, an element's place on UIKit its own, `AppleViews.InWindow`, never MAUI's frames), `Passenger.WpfPreview`,
  `Passenger.MauiPreview` (their wire Core's `PreviewWire` and `PreviewRequests`, linked into each, a JSON-lines peer's options `PeerJson`; Avalonia.Controls.Maui, its Skia and HarfBuzz natives its own folder's, `OwnNatives`; hosts share
  `ChildPreviewHost`; a project of platforms alone previews from `MauiPreviewHost.PlainBuild`), `Passenger.TestFrames`, `Passenger.Terminal` (Porta.Pty; a shell's command marks (OSC 133) only through `ShellMarks`; a program's own link (OSC 8) read through `TerminalLine.LinkOf` and `TerminalView.LinkTo`, told from its address alone by `MainWindow.ProgramLink` (a `file://` only with no host or localhost, never a share's or device's path), the disk asked only on a click, off the window's thread; block elements drawn from `BlockElements`, never the font; a key's bytes from `TerminalKeys`, one table of function keys, `Functional`, both protocols read; Avalonia's X11 map has no KP_Begin, so the keypad's 5 with Num Lock off comes as NumPad5 with no KeySymbol, read as Begin off Windows (`TerminalKeys.Of`); a folder's shell finds its dotnet first through `FirstOnPath`, given again after the startup files, as a login shell's reorder PATH, the folder put first only through `Dotnet.PathFolder`: the installation's own where it `HoldsLayoutAlone`, else a private one holding its dotnet alone, `HostAlone`); `Passenger.Analyzers` (`Rules.cs`; a rule goes on only where
  nothing it flags is left); `tools/` (notices, the test runner, packaging, site shots).

`src/Passenger.App`, by area:
- **Shell.** A new state's first start asks the theme and dark or light (`MainWindow.ShowFirstStartOnce`,
  `Welcome/FirstStartView`), never in a window nobody sees; a carried theme needs its first-start pictures.
  `KeepWorkspace` writes `WorkspaceState` whole, so a field added to it is added there too. The `passenger-ide` command is `PassengerCommand`; on Windows it lives in `bin\` in the install's root, never inside `current\` (an update renames `current\`, refused while anything watching the Path holds a folder in it), its folder `PassengerCommand.Carried`, put on the Path by the install and update hooks (`PutOnPath`). The person's window opens where the last stood (`MainWindow.OpenWherePlaced`, one place for every folder, `StateStore.Placement`), its normal bounds taken only once settled (`KeepPlacement`). Every open through
  `PassengerApp.OpenProject`, a folder of one top .csproj and no solution opened as that project (`WorkspaceModel.LoneProject`); a `.slnf`'s left-out projects are never saved as the
  person's; a handler acts only while its session is bound (`MainWindow.WhileBound`). An Avalonia app is one beside Avalonia.Controls (`DesktopPrograms.AvaloniaAssembly`), never Avalonia.Base, which a library's tool takes alone; the inspector's hook ends or replaces the Main of an app nobody sees only where it carries a screen platform (`AppAvaloniaContext.CarriesScreenPlatform`); the program a plan's start hands the inspector to is `LiveApp.Inspected` (`LaunchPlan.DesktopApp`), and an inspector waits for the app to set itself up through `Looking`, never a fixed sleep. A Passenger nobody sees
  (`ShowsNoWindow`) runs Godot and browsers headless, a desktop app where nobody sees it (`UnseenApps`, a Windows app package refused there; what a start
  runs read by `DesktopPrograms`, never `Built` alone), and plays no sound; a start where fontconfig lists no font takes the carried Inter as Avalonia's default (`NoSystemFont.Checked`, on every AppBuilder); an exception that ends Passenger is kept in `logs/crash.log` (`CrashFile`, watched from Main's start) and said once by the person's first window and a screenshot's (`MainWindow.SaysLastCrash`); a Linux display is taken by `NoDisplay`,
  never by unsetting `WAYLAND_DISPLAY`: a client named no socket connects to the session's `wayland-0`. A toolbar widget that may go at the narrowest takes `ShrinkingRow.GoesWhole`, its menu opening elsewhere once it has (`ShrinkingRow.HasGone`). Anything new on
  the toolbar goes inside `ToolbarStart` or `ToolbarEnd`, or Windows takes a press for the caption's. Windows' jump list, macOS's Dock menu and freedesktop's recently used list (`LinuxRecentlyUsed`, an install.sh copy alone; GLib refuses a list with two bookmarks of one href or an unknown attribute, and GNOME Files never lists a folder) follow the recent list only through `RecentShortcuts`, a repeated name told apart by `RecentShortcut.ToldApart`, and the installer's `--aumid` (package-win.sh) stays the AppUserModelID Velopack gives the process. The display scale is
  one `InterfaceScale` transform per window, which its popups take from it. What a window tells the person is heard only through its `Announcer` (`Tell`, `TellStage`; a refusal `MainWindow.Refuse`), live words a `LiveText`, never a control's own LiveSetting; a popup placed at a line takes its role and name through `IHeardPopup` (`PopupPlacement.Add`/`Place`) and speaks only through `PopupPlacement.Tell`, words about what changes (a list's choice) passing `about` so only the latest is heard; a control drawing its own text gives a screen reader `AccessibleText` through `AccessibleTextPeer`, which each system's bridge reads (words as readers step: a run of one kind with its white space after it, `ReadingUnits`): Windows' UI Automation text pattern only through `UiaTextElement`/`UiaTextRange` (Passenger.Editor.UiAutomation, its peer from `AccessibleTextPeer.For`, its element holding the control weakly and its window taken down once the control is collected, `UiaTextWindow.LetGo`; a reader's question of any range reads only what is on screen or asked), VoiceOver's text attributes only through `MacTextElements` (found by the peer's automation id, `AccessibleTextPeer.Find`; what a change removed `AccessibleText.ReadRemoved`). A peer tells a reader of a change only through `PeerChanges.Tell`, a pattern's only while it gives it (Avalonia's macOS bridge asks the peer unchecked; a throw there ends Passenger). Every tree is a `TreeList`, which `TreeKeys.Attach` takes, a row's rows shown as it opens or closes through `TreeRows.Follow`, its rows' peer saying level, place and open state (in the row's words too, as Avalonia's bridges pass a set's place only to AT-SPI and a level to none); the window's regions are `MainWindow.Regions` (Next/Previous Region), keys given as by Tab so the ring is drawn. What the system asks of motion and carets is read only through `SystemMotion` (at start and as a window comes in front; `PASSENGER_SYSTEM_MOTION` stands in, the test run's `full,blink=530`), of contrast through `SystemContrast` (High Contrast in the chosen theme's place only where `Themes.InHighContrast`), whether a screen reader runs through `ScreenReaders`, and a cue plays only through `MainWindow.Cue`; every caret's blink and width come from `Carets`' resources, and what moves by itself stands still under `StillMotion`. A window calls the person (in front, or their attention asked) only through `MainWindow.CallPerson`.
- **Editors.** `EditorArea` (a file in two windows is one `OpenDocument`; tabs of one name told apart only through `EditorArea.ToldApart`/`NameOf`; every editor through `ForEachEditor`; the one
  close `CloseTab`; a closed window lets go of its files, `LetGoOfFiles`; the open files' texts off the window's thread `Texts`, an `OpenTexts`). A highlighter's work lands on the thread that asked, never a context captured when it was made, holding the quiet through a Scope its `Dispose` lets go. An open file's conventions follow the .editorconfig files they were read from through `ConventionsWatch` (inside the folder its watcher hears them, outside a `WatchedFile` each, every place looked at again as the window comes in front), and a layout reads them again first (`OpenDocument.ReadConventions`). A pause after a key or a caret move is declared only in `TypingPauses`; code shown to read (a card's, a Markdown page's) is a `ColouredCode`, coloured by a server's spans where it gives them. A diff is an `OpenDocument.OfDiff` of no file, never in `Documents`, every one through
  `MainWindow.ShowDiff`. The Commit window's diff tab follows its choice until pinned or edited in (`DiffTab.Follows`). A file Git has in conflict says so in its banner (`OpenDocument.InConflict`, followed by `MainWindow.FollowConflicts`), its Merge… through `EditorArea.MergeRequested`; a commit's refusals are `VcsController.WhyNotCommit`, which greys the Commit window's buttons. A tool window as an editor tab is an `OpenDocument.OfTool` of no file, never in `Documents`,
  shown in one place at a time (splitting refused), opened and closed only through `DockHost.EditorTabs`; code treating
  `Editors.Active` as a file takes `EditorArea.ActiveFile`, a tab of no file (a diff, a tool, a DB Deck table or diagram) being `OpenDocument.OfNoFile`. A Markdown preview follows the editor and leads it only after the person's own input in it
  (`MarkdownPreview.Lead`), never because of a layout. A view beside the editor that a program of its own draws (a preview, a form's design) rests and wakes only through `RestingViews`, the one keep-alive policy. An SVG preview is a drawing (`ZoomedPicture`), never a bitmap; an HTML preview's page never leaves itself (`HtmlPreview.Leaving`, its banner's Open), on Windows only its own folder served (`ServedPage.WhyNotServed`, `Git.LeftOutUnderAsync`); an HTML preview is never made in
  a window nobody sees (WebView2 refuses a non-STA thread), on Windows is served (`ServedPage`, `WebView2Pages`),
  `NavigateToString` only where WebView2 refuses, and its white is the web view's own (`DrawGround`), never CSS: a
  background on html stops a body's reaching the canvas. Convert Indentation has one refusal
  (`OpenDocument.WhyNotConverted`), a language's literals beyond its strings go in `Language.Literals`, Python's blocks
  through `Indentation.FirstBlockAtRisk`, `Language.BlockWords` and `Language.Continued`.
- **Docking.** A tool window's tab, atop a pane or along an edge, is `WindowTabs`', what follows a window while it shows `ToolWindow.FollowShown`. A theme's default layout is the dock's default (`DockHost.UseDefault`/`Default`, `Themes.Layout`): what a
  window with no kept layout opens on and what Restore Default Layout goes to, never laid over a kept layout. A window
  closed off its stripe (`ToolWindow.IsClosed`, set only through `DockHost.SetOnStripe`: Close and the stripe's checklist, `DockHost.StripeMenu`; `ClosesOffStripe` governs only ×) is kept in the saved layout; the stripes and titled tabs list only
  `OnStripes`. A stripe with no icon folds away, but not while a window of its places is off it (`ToolWindow.IsClosed`), so its checklist stays reachable, and shows while a tool window is dragged (`DockHost.Dragging`, fed by
  `DragGesture.DraggingChanged`); drop places are measured on the editors and the open areas (`DockDrag.Target`), never the frame's quarters. A running app's element chosen in the Live Visual Tree is listed in the Properties window too (`LiveDetailsView`), the Live Tree window the tree alone; a window asks its side's split only through `ToolWindow.Half`/`HalfDragged`, never a split of its own; a place's least is its header's and its view's MinWidth (`ToolPane.LeastWidth`), the Properties window's its widest name (`PropertyColumns.Least`); a form's design given room through `DockHost.EditorsNeed`, and `Offer` never hiding a window docked open in its place. A window that comes by itself when what it serves first appears (a design's Toolbox and Properties) goes through `DockHost.Offer`, once per layout (`DockedWindow.Offered`), never a show of its own; a design's chosen element lists its properties only in the Properties window (`MainWindow.ShowProperties`/`LetGoOfProperties`, `PropertiesView`), every property list a `PropertyList<T>` (one filter, Defaults toggle, row menu `PropertyActs` and keys), its rows `PropertyRow`s laid out by their list's `PropertyColumns` in its own font, a value's source through `PropertyRow.ShowSource`; a design's header `DesignHeader` (its status only over a drawing); an outline whose rows hold no line names its chosen row through `FileOutline.Chosen`. A kept layout records windows by `ToolWindowIds`, so a value never changes; one `Dock.Add` per window. A
  view is built when first shown: what the IDE writes while it's hidden lives in a model, reached only through a
  property that builds the view for a person's action. A view letting go on `DetachedFromVisualTree` shows itself again
  on attach (a split rebuilds the frame).
- **C#.** `CSharpService`, `CodeAssist`; a check of Passenger's own on an open file derives from `OpenFileChecks` (an edit it keeps heard through `Edited`), a reformat ends through `CodeActions.Reformatted.Apply`/`Refused` (Reformat on save `CodeActions.ReformatOnSaveAsync`, after a language's own on-save formatter, never two on one file) (a read-only file refused through `Reformatted.ReadOnly`), C# formatted as typed through `CodeEditor.FormatTyped`, joined to the key's step of Undo, asked only where `TypedFormatting` reads the file's parse off the window's thread (`CSharpHighlighter.ParsedAsync`), a block a line break split as the caret leaves it (`CodeEditor.LeftBlock`), a C# file's colours through the extension's `Colours` (`LspDocument.ColoursMethod`; the server's legend calls a name it can't bind a local's `variable`), a type's short name is `TypeNames.Short`, where a declaration is named `DeclaredNames.Of`; a C# name's characters are Roslyn's (`SyntaxFacts`; in the App `AssistContext.IsIdentifierChar`, `IsIdentifierStart`, `StartsName`; where Roslyn is not, Core's `CSharpNames`), never `char.IsLetterOrDigit` or a regex's `\w`, but a MAUI expression's names are MAUI's source generator's patterns (`MauiExpressionCode`); Passenger's own C# findings carry their fixes' data through `CSharpDocument.OwnOn<T>`, an app's settings files are named by `AppSettingsFiles` (Passenger.Workspace); Parameter Info's card is a `SignatureCard` (giving way in height, its signature kept whole, the active parameter's words else the method's first paragraph), `SignatureFits` reading an unclosed call only up to the caret; a Rename box opens only through `CodeActions.AskRename`, a rename of edits Passenger placed itself finishes through `PlacedRename`, its refusals `Refusals.NotRenamed`; a refactoring's check of what it is asked (names, types, values, file names, namespaces, members chosen) is the extension's `RefactoringChecks`, compiled into Languages, which a dialog checks by, never a copy; completion ranks through `CompletionRanking` (how well an item fits from Roslyn's `MatchPriority` through the extension's `passenger/completion`, `CompletionPriorities` runs beside the items, ranked within a way of matching, `FuzzyMatch.LabelWay`); a C# list comes in two parts, what is in scope then the types of namespaces not imported (`CompletionParts`, `LaterCompletions`, the later part's sort texts after the first's by `CompletionOrder.Later`, a list waiting for it open with no row, `Completion.Coming`), and the popup is laid out ahead as the window opens (`CompletionPopup.LayOutAhead`) and held to the editor's width (`CompletionPopup.Within`), its rows ten places made once that it scrolls itself, never a virtualizing list, open from `Open`/`Made` whether its first rows have shown or not (a key's meaning reads `open`, never `IsVisible`), one still asked for let go by an Escape or the caret moved out of its name (`CodeCompletion.asking`, cancelling the language's `Asking()`), as every popup placed at a line is (`PopupPlacement.Place` through `IHeldToEditor.Within`: a card, the colour picker, closed from the layer it was placed in through `CodeAssist.PlaceAtLine`'s close) and a value card (`QuickInfo.PlaceValues`) (its order held equal to scoring
  afresh by `CompletionRankingTests`) and reads an answer once (`CompletionAnswer`, list defaults by `WithDefaults`); a method chosen from completion is written at once, its brackets after the extension's `CompletionCall` answers, joined to the name's step of Undo; each language's answers a `LanguageAssist` in `LanguageAssists`' one order. A
  server's edit to a file written moments before waits for the server to read it (`WorkspaceEdits`); one written as it
  worked is refused. Passenger's own copies of a library's code (`LibrarySources`' entries: the debugger's decompiled and Source Link files) are held by the server as its own copies through the extension's `LibraryFiles`, never as Miscellaneous Files, and a framework's code is written from the runtime's own assemblies (`RuntimeAssemblies`), never the reference pack's, documented by the pack's XML (`PackDocumentation`; a declaration a copy holds itself carded as its assembly documents it, `LibraryCode.DocumentedAsync`), the debugger's entries named after their assembly (`DapSource.Assembly`). A generated document is never opened in the server (it would freeze its text into the compilation):
  its file (`RoslynSession.WrittenAsync`) or a read-only copy (`GeneratedCode`), asked about through
  `RoslynSession.Unopened`; a generator's symbols reach `find_symbol` and Go to Symbol through `WorkspaceSymbols.Kept` and `NamedSymbol.Generated`, after the person's own but the name asked first, landing in its copy; a solution-wide find_symbol answers after its wait, naming the files still unloaded (`UntakenAsync`). Whether a place is in generated code is Roslyn's own check, asked through the extension
  (`GeneratedCode.SetApartAsync`), never a file-name or comment rule of Passenger's. The server finds a partial member's callers only at its declaring half and callees only at
  its body half (`PartialHalf`). Its Go to Declaration leaves out a type's generated parts once the person wrote one
  (`GeneratedParts`); an extension's document handler refuses a file that's no C# document, a `.razor`, so a handler
  asked of any file is a workspace one. C# in XAML has one finder (`XamlService.UsesAsync`). A multi-targeted project's
  framework is one choice (`TargetFrameworkChoices`), never a framework's output taken by its newest write; the
  solution-wide analysis pulls in it through the extension (`ChosenFrameworksHandler`), its reports kept by project:
  Roslyn's own `workspace/diagnostic`, pulled only without the extension, analyses every framework and names no
  project. A C# file no tab shows is pulled when shown or asked, never at a refresh. Edits added to a server's edit join
  that file's entry (`TypeRename.With`): `documentChanges` apply in order. A whole-project read in the extension keeps each document's result through `DocumentReadsKept` (its text, parse options and the project's dependent semantic version), never the project's version alone, a reader binding only what its syntax and the compilation's references allow. A server's own command runs through
  `ServerCommands`, its `workspace/applyEdit` one command of Undo; a code action's edit through
  `CodeActions.ApplyEditAsync`, so a type it renames takes its files along as Rename's (`TypeRename.RenamedByAsync`).
- **Godot code.** `GodotScenes`, `GodotSceneIndex` (never a walk of every file on the window's thread; an autoload by
  uid, never project.godot's text), the extension's `GodotChecks` and `GodotKinds` (the projects' strings only through
  `GodotKinds.WritesAsync`); the open scenes', shaders' and scripts' checks are told together (`ProjectSession.GodotFilesChanged`). GDScript is Godot's parser and analyzer, ported (`GDScriptTree`, `GDScriptAnalyzer`), a name its tokenizer's rule (Unicode's XID tables as Godot reads them, `UnicodeIdentifiers.Starts`/`Continues` from `just unicode-identifiers`; a whole name `GDScriptTokenizer.IsIdentifier`; never `WordCharacters` or `char.IsLetterOrDigit`), a light read of a script's comments, strings, words and calls `GDScriptScan`; a
  newer Godot's warning or error is gated on `GodotEngineApi.Version`; an error is said only where the class is read
  whole and both types are sure (`GDScriptAnalyzer.Knows`, `Sure`); a GDScript session starts no Godot editor, its
  headless one only when asked (`WebLanguages.AskGodot`; a test of Godot's own server opens with
  `MainWindow.GodotHeadlessAtOpen`); a function's argument count only `GodotScriptDeclared.Takes`; what stands before a dot only
  `GDScriptAnalysis.ValueBefore`, never `NodeAt(dot - 1)`; `GDScriptFormatter`
  refuses unless `Differs` finds the same tokens, comments and tree, and Reformat Code never runs `OrderParts`. Godot's
  generator assigns every field in generated code, so a field's values come from the code's own documents. An engine's companion files (Godot's `.uid`/`.import`, Unity's `.meta`) go with their file on every move, copy and delete, in its command, only through `CompanionFiles` (`ProjectSession.CompanionsOf`, `CSharpAssist.MovesFollowAsync`, `CompanionsCopiedAsync`, `DeletesFollow`). Every move in a Godot project (the Explorer's, a rename's, a code action's) then follows only through `CSharpAssist.GodotFollowAsync`: texts, binary scenes and resources (`GodotScenes.MovedBinary`) and Godot's uid cache (`GodotUids.CacheMoved`), as Godot loads a known uid's cached path without checking it is there. A copy in a Godot project is left as Godot's Duplicate leaves it, new uids and copies repointed (`CSharpAssist.GodotCopiedAsync`, `GodotUids.Copied`), never a second reader of .uid files; a binary scene's or resource's uid and external resources are read and written only through `GodotBinaryResource` (formats 1–6, RSCC through .NET's own Zstandard). Edits placed
  in text Passenger read carry that text (`PlacedEdits`), checked before anything is written. A GDScript refactoring
  moving code asks `GDScriptEffects`: a call's arguments run before what it is called on, and an object's script
  variable with no getter is read only as what takes it runs. Text typed for a scene is checked by `GodotVariantText`
  and `GodotVariantBounds`, never `GodotFile`, which keeps what it doesn't know; values kept together go through
  `GodotKeeping`. Shader marks are Passenger's port of Godot's front end (`GodotShaderChecker`). The person's Godot
  editor is asked through IDE messaging (`GodotIdeLink`), never Passenger's headless editors.
- **Web languages.** A web server's rename keeps a stylesheet name's sigil (`CodeActions.SigilOf`). `WebLanguages`: one Node.js server per kind but GDScript's (Godot's editor over TCP, one per Godot
  project: `ServerPlace`), every per-kind switch naming each kind; a schema's file is read only through `JsonSchemas.ContentAsync` (`FoundPaths.OfFileAddress`), the JSON server fetching none itself, the YAML server's reads handed to it by Passenger's preload (`module.registerHooks`, Node.js 22.15+/23.5+, `NodeServer.PreloadNeeds`); `JsonSchemas` and `PageStylesheets` reach the web
  only while Settings allows; a page's `<base href>` says nothing of the app's mount, so a link is the browser's address
  first, `LinkedSheet.Mounted` second; in a macOS bundle the servers live under `Contents/Resources/web`. One tsserver,
  always named its tsserver.js (`WebLanguages.OwnTypeScript`; a project on TypeScript 7, which carries none, runs its own `tsc --lsp`, `ProjectTypeScript.Native`, its settings and each file's indentation told it through `NativeTypeScriptSettings` before a code action, `LspDocument.Laying`; where it can't serve, no program for this system or Yarn Plug'n'Play, the banner says why, `ProjectTypeScript.Unserved`, and an install restarts it, `WebLanguages.FollowTypeScript`), never `useSyntaxServer` (it answers rename and usages from the open files alone); `typescript` stays on 6.x (7 carries
  no `tsserver`); typescript-language-server keeps a file's first `formattingOptions`, so each open file tells tsserver
  its indent. what an HTML server holds of Razor's files changes only in a send's turn (`RazorHtmlCopies`); the SDK
  writes no scoped CSS bundle once a project has no sheet left. Razor forwards `_vs_onAutoInsert` to the client's HTML
  only for `=`: its `>` is Razor's own answer, its `</` closed over its HTML.
- **Build and run.** An XML reader's or XAML compiler's message loses the place it repeats only through `BuildOutput.Unplaced`, a plan's program started held for Hot Reload `BuildRunController.StartOf`. The build configuration and platform are one choice (`BuildConfigurationChoices`, `WorkspaceModel.Build`):
  an MSBuild question of a project goes through `MSBuildQuestions.AskAsync` (a target run `MSBuildQuestions.Command`) (its answer `MSBuildAnswer`, a JSON object among other lines `JsonMembers.ObjectIn`), never a `-getProperty` of one's own, and a framework's platform is `FrameworkNames.PlatformOf`;
  command lines take it through `WorkspaceModel.BuildArgumentsFor` (a publish building as the folder builds through `PublishArgumentsFor`), evaluations through `ProjectModels.Properties`/`Each`, a project's build told what the solution maps its references to where one would take another from its referrer (`BuildChoice.ToldOf`, MSBuild's CurrentSolutionConfigurationContents), projects built together each with its own and one told list (`WorkspaceModel.BuiltTogetherWith`), and the default a choice wherever it maps a project otherwise than Debug|AnyCPU (`BuildConfigurations.MapsAsGivenNone`);
  never a `-c` written anywhere else; a kept choice is dropped only once the workspace read has projects each evaluated (`BuildConfigurationChoices.ReadAsync`); what reads the projects right after a write takes them as written (`ProjectSession.ProjectsAsWrittenAsync`, in every MCP tool's `OnUi`, every start's `ResolvePlanAsync` and a person's Build; a solution written read again by `WorkspaceModel.ReadFrom`'s stamp), never the model as the watcher last heard it; a run configuration's own is read only through `ProjectSession.WorkspaceOfAsync`, the plan's `LaunchPlan.Workspace` carrying it to its build, dotnet watch and device install, never `session.Workspace` in a start's path. A Node package's script runs by its own package manager through `ScriptRuns` (whether it runs a script's pre and post scripts `NodeProjects.RunsHooks`) (never npm for a pnpm, Yarn or Bun package), packages read by `NodeProjects` from the files the index lists (`NodeFiles`), never a walk of their own. Godot runs only a game's Debug build (`GodotLaunch.RunsConfiguration`); a new C# game targets the newest .NET its Godot's editor builds and runs, started through Passenger and on its own (`GodotEditorDotnet.TargetsOf`, `GodotGames.Default`), never Passenger's own, and an export Godot would build none of is refused as its dialog opens (`GodotExportPlan.BuildsOf`).
  `BuildRunController` (the Build window's builds keep MSBuild's nodes their own off Windows, `ProcessRunner`'s builds, which Stop kills with what they run, `ChildProcesses.KillLeft`; a start ends what runs of its configuration first, one still starting too, `EndRunningAsync`), every console through `ConsoleSink.PumpAsync`, `LaunchPlan` (one resolution
  for Run, Debug, Profile, Hot Reload and a debugged test host; whether it builds a MAUI app `LaunchPlan.BuildsMaui`), `UpToDate`; a Passenger it launches keeps its state in
  `sandbox/`; `PASSENGER_DOTNET_RELEASES` is dead in tests. Godot: `GodotLaunch`, `GodotGame`; the Game window is an
  owned window, never a child; a GDScript-only game is never in `Projects`; export templates only from a `.tpz` the
  person picks. On Windows a build first lets go of the Avalonia previewers holding its output. A solution's build gives
  each project the configuration and platform it maps it to (bin/x64/…), a project's own build neither: what reads the
  solution build's output is evaluated with them (the host's `SolutionBuild`, `WorkspaceModel.BuiltSolution`). A
  solution's multi-project launch profiles live only in Visual Studio's `.slnLaunch`/`.slnLaunch.user` beside it
  (`SolutionLaunch`, written as text where each stands), each project started as its own configuration
  (`RunConfigurations.ProjectOf`). Whether this machine builds Android apps is `AndroidHosts` (Linux on any processor but x64 builds none; an installed pack's aapt2 answers for itself); a workload install's downloads and words go through `WorkloadInstalls`, every install, Install Workloads' and New Project's, through `MainWindow.InstallWorkloadsAsync`, and New Project offers a workload only where `AndroidHosts` builds it (`TemplatePack.Unbuilt`). What a mobile project needs is asked of its own workloads (`MobileQuestions`, said by `MobileBanner`; every mobile head's edits for its SDK `MobileHeads`, made by Make the Mobile Edits, a Catalyst Debug build's trimming by Keep .NET's Assemblies Whole in Debug, offered where its run finds it, Info.plist read and written only through `AppManifests`; an Apple project's simulator runtimes of the workload's own Xcode's `simctl`), and a workload
  installed reloads every project (`ProjectHosts.EndUnderAsync`, `ProjectModels.EvaluateAll`). An app on a device is a `LaunchPlan.Device` (`DeviceLaunches`; the inspector and relay put in `files/.passenger` by `PutInspectorAsync`/`PutRelayAsync`, never over the app's own assemblies, reached through `adb forward`, the steps after the files are in each running to its end, a stop taken between them, `DeviceLaunches.PutInAsync`; each start held from its first step there by `ProjectSession.StartsOnDevice` (`DeviceStart`), its end handed over through `DeviceStart.EndsWith`, never left to a session's end event, Stop and Passenger's end waiting for it, `EndedOnDevicesAsync`, `DeviceLaunches.EndLimit`, a signal's end too, `DeviceStart.EveryOut`; a stopped start never runs its program; every start first takes out what an earlier end left, `AndroidApp.TakeOutLeft`, and the build's environment goes back once the relay says hello, `DeviceStart.Started`), where a project runs one answer (`DeviceChoices.InForce`), an iOS simulator's app a `SimulatorApp` (`AppleSimulators`: the workload's `ComputeAvailableDevices`, its Xcode's simctl; every Apple start, a simulator's or Mac Catalyst's, reads its built app only through `AppleBuilds.ReadAsync`: MSBuild's `_GenerateBundleName` alone, then the program and identifier from the built bundle's Info.plist (`MacBundles.Info`, at an iOS bundle's top), never `_ReadAppManifest` or ComputeRunArguments, whose Xcode detection and `tty` shell a loaded Mac can hold without end; its process found by its start's token, `AppProcess`; the relay, inspector and hook copied into its data container's `tmp/passenger` for each start and taken out at its end (`SimulatorApp.Carried`; a simulator's app can't read a folder macOS keeps private, Documents or Desktop) and named through simctl's `SIMCTL_CHILD_` variables, the relay and inspector on loopback ports; a simulator a folder booted shut down at its end, `ProjectSession.Booted`, and by the watchdog however Passenger ends, `AppleSimulators.Booting`; its window opened in the background (`open -g`) only for a start someone sees, by its Xcode's Simulator app, else Device Hub's `devices://` link (`AppleSimulators.WindowOpening`), never by a Passenger nobody sees; devices through `IDeviceApp`), a Mac Catalyst head this machine on a Mac (the system opens it through `MacCatalystApps.Opener`, `-g -j` where nobody sees it, skipping the windows it would reopen, `MacCatalystApps.IgnoringKeptWindows`, as an app ended while reopening them next asks, hidden, and connects no scene until answered, found by its start's own token (`AppProcess`, `PASSENGER_APP_START`, read back through `DotnetProcesses.VariableOf`) and that process kept and ended with its run, never looked up again by its program, its opener's FIFOs in `MacCatalystApp.Pipes`; its DBI and DAC load only into a Catalyst process, so a debugger reaches it only through the relay, which listens at a path, PASSENGER_DEBUG_SOCKET, in a folder of each start in its sandbox container's tmp, `MacCatalystApp.Carried`, `CarriedIn` (each level it makes 0700, as `Directory.CreateDirectory`'s mode reaches only the last), where the default diagnostic socket name is cut short; its template's Debug build trims and ReadyToRun-compiles the framework, so a startup hook can't load and Passenger, never changing a build, says so), Run with Hot Reload there attaching quietly through the relay (`DebugController.AttachForHotReloadThroughRelayAsync`), never dotnet watch; a generated run configuration runs in the terminal where its project, or one it references, draws with a terminal package (`ProjectModel.DrawsWith`, `RunConfiguration.DrawingPackage`), and a program's need of one is read from what .NET writes of its exception (`TerminalNeeds`, `BuildRunController.HearNeeds`; at a debugger's stop `TerminalNeeds.Thrown`, a profiled run's console `HearProfiled`, the Debugger tab and Profiler showing a console's offer through `OutputView.OfferChanged`), never its source, Run or Debug in the Terminal setting Use external console through `RunConfigurations.UseConsole`; a launch profile naming one platform belongs to it (`DeviceTargets.TiedTo`), taken by the project's configuration where that platform is the target, never a configuration of its own;
  Android's only through the workload's `ComputeAvailableDevices`, `DeployToDevice` and `ComputeRunArguments`, adb through
  `ChildProcesses`.
- **Runs of services.** `ServiceRun` is the one model: Debug, Attach, Restart and Profile written once; one start at a
  time; Stop ends every session and recording before the programs go.
- **Containers.** A published port takes connections from the container's start, before its program listens, so a
  container's page opens on an HTTP answer (`BrowserLaunch.AnsweringAsync`), never a connection. An address a container's program names links where the container publishes it (`ContainerSnapshot.Reaching`), never as this machine's. A shared project (.shproj) is never evaluated or loaded: its files are its `.projitems`' items read as text (`SharedProjects`), an importer's items from it marked `EvaluatedItem.Shared`, its `.projitems` edited only through `SharedProjects` (`WithAdded`, `WithRemoved`, `WithExcluded`: a wildcard's file gets no item, a list keeps its other names) and moves in any project file through `ProjectEdits.MoveItems` (a list's name followed, one a wildcard of its type takes dropped), and the Explorer writes into it through `MainWindow.SharedProjects` (`IntoShared`, `OutOfShared`, `FollowMoved`); an importer takes or drops it through `ProjectEdits.AddSharedImport`/`RemoveSharedImport`, and a test project's code includes what it compiles from elsewhere (`TestFinder.Elsewhere`). A .dcproj written is followed by the watcher (`ComposeProjectsWritten`), never a re-read of the solution. A .dcproj is MSBuild's
  file in the editor but never evaluated (its SDK is Visual Studio's); its properties are read as text (`ComposeProjectFile`). Its Solution-view files come from that text
  (`ContainerConfigurations.ItemsOf`), never its folder. A compose service's project is the person's choice, else Visual
  Studio's project-name label, else what its Dockerfile builds with the build's arguments filled in
  (`DockerfileStages.Expanded`). A run Detach let go of (`ContainerRun.LetGo`) is the folder's: Stop
  passes it over, and leaving the folder asks whether to stop its containers or leave them running, those left the
  person's from then on (`containers.json`'s `Left`, written before the quit carries on, `ContainerLabels.LeaveToPersonAsync`, merged as a set, passed over by the clean-up); a Passenger nobody sees never asks.
  The person's `docker` CLI and context only, never the Engine API or a Docker package (how it runs x86-64 images, `EngineEmulation`, reads Docker Desktop's Rosetta choice from its own settings file, the one file of Docker's Passenger reads); a service's name
  always after `--`; Compose's own model is the plan, Passenger's override in the state; downloaded tools
  SHA256-checked; Podman both ways. A container publish (`-t:PublishContainer`; several platforms need
  `RuntimeIdentifiers` too, NETSDK1047 otherwise, and containerd's image store) is judged by the SDK's "Pushed image"
  line: an unreachable base image is only a warning while dotnet exits 0, and its registry client tries HTTPS first even
  on localhost; a push takes the logins the SDK reads (`RegistryLogins`, server names only), refused only on the
  registry's own 401 (`AsksForLoginAsync`). Vulnerabilities only when
  asked: without the plugin docker answers `scout … --format` with "unknown flag", so find it by `docker scout version`.
  docker exec's end ends nothing it started, only closing its standard input; a container's first process takes no
  SIGKILL from inside it, so Stop lets one attached to go (`ManagedDebugger.Unending`).
- **Aspire.** An AppHost of another language is read only through `AppHostScripts`, by the SDK the CLI generated beside it (`.aspire/modules`), its marks shown beside its server's (`AppHostChecks`, `WebDocument.ShowBeside`); a name an AppHost adds a resource by is checked only by `AspireServices.AddedNameProblems`, in every language (C# through the extension's `AspireNames`, a refused name left to Aspire's own ASPIRE006 where the AppHost carries it); a C# service of such an AppHost helped by the graph Passenger reads of it (`AppHostChecks.GraphOf`), handed to the extension as `AspireGivenGraph`, never a second reader, that AppHost's reference fix, parameters and rename the App's (`AppHostAssist`, `AspireSecrets`); the CLI keeps a non-C# AppHost's secrets in `~/.aspire/secrets/aspire-<the first 32 hex of sha256(lower-cased full path)>/<Environment>.json`. DCP always dials `localhost:{port}`, so the execution server holds both loopbacks; a launch's code-loading variables are judged only through `LoadingVariables`. `AspireController` checks bearer tokens first; a resource's state is read only through `AspireStates` (`HasEnded`, `IsStopped`, `IsBetween`, `IsFailed`), the protocol's run modes `AspireRunModes`; a Functions app, its own or an AppHost's, runs through `func start`, the debugger attached to the worker func starts (`FunctionsHost`; Debug through `DebugController.StartThroughAsync`, func ending with its session, `DebugTab.FollowedStarts`); func's host restarts a held worker every 60 s, so one no debugger reaches is never let go and func is started again unheld (`AspireController.UnheldFunctionsAsync`; `DebugController.RefuseNextAttach` in tests); deploy logins are read from each tool's files, never by
  running a cloud CLI; metrics only while shown. MetricsEventSource's CollectionStart and Stop reach TraceEvent as
  `Collection/Start` and `Collection/Stop`, and a histogram's count is the interval's.
- **DB Deck.** A value a cell holds is read only through `DatabaseClient.Cell` (a SQL Server vector a `DatabaseVector`, an array, list, struct or map a `DatabaseComposite` in its engine's notation), a value whose text is JSON an `IJsonValue` every row writer writes as JSON; Npgsql and DuckDB.NET throw on an array or list holding a NULL unless it is read as a nullable type; SQL Server 2025 sends a float16 vector as varchar JSON, and `sys.columns`' `vector_*` columns exist only from 2025.
- **Web apps' data.** The Requests window reads only while someone looks; Migrations takes connection strings by
  environment only, and runs dotnet ef in the environment `MigrationsController.EnvironmentOf` decides (the window's choice per startup project, `EfEnvironmentChoices`, else the run configuration's), given as ASPNETCORE_ENVIRONMENT and DOTNET_ENVIRONMENT, never `--environment`, and finds a context's migrations by their attributes (`EfProjectRead.Migrations`), never by a folder; Endpoints sends nothing but on Test or Send, and a send taking the person's environment asks first.
  An app's OpenAPI document is asked only at its origin (`OpenApiAddresses`), and what's made from one with no app asked
  comes from `AppDocuments`, never a process-wide cache. `ResourceFiles` is the one reader and writer of `.resx` and
  `xlf/*.xlf`, a table's change one edit of the open text. A configuration read is checked against the programs running
  its code (`ProjectSession.ConfiguredCodeOf`, `ProjectModel.ProgramsRunning`), never its own library's folder, checked again as evaluations change what configures it (`ProjectSession.OnEvaluated`).
- **DB Deck.** A connection string's secrets are marked through `DatabaseKinds.MarkSecrets`. An in-process database's connection (SQLite's, DuckDB's) is held as it opens only through `DatabaseReach` (the open folder once trusted, nothing before), whoever asks; an agent's `database` tool runs only what `SqlText.EffectOf` calls a read, each engine's statements and side-effecting calls named; an agent connects a found connection only where `MainWindow.WhyNotAgentsConnection` lets it (a string an agent wrote, `AgentReach.WroteAnew`, only once the person connected it, `DatabaseController.PersonConnected`); a DuckDB statement's relative file paths are made the folder's (`SqlText.Rooted`), never through file_search_path, and a DuckDB connection marked read-only, an agent's read too, runs in DuckDB's read-only transaction (`DatabaseClient.BeginReadOnlyAsync`, a manual-commit console's each run in its own), never ACCESS_MODE but for a file it can't open to write; connections are found again quietly as their files change (`DatabaseController.Follow`, `MainWindow.DatabaseFilesChanged`), one written anew keeping its id by `FoundKey`, explorer rows reading through a connection's current mark (`DatabaseExplorer.Remark`); what an agent's `terminal_run` command changes in the folder is the agent's as the watcher hears it (`AgentReach.CommandAsync`, `Heard`). `DatabaseController` reads one thing at a time, each a `Working`, another refused with `Refusals.DatabaseBusy`;
  an action on the explorer's chosen row runs in `MainWindow.DatabaseContext`, its menu item through `RowMenuItem`; a
  cloud sign-in is kept only in `SystemCredentials` under Passenger's own services, which Sign Out alone forgets
  (`AzureSignIn.SignOutAsync`, `AwsSso.SignOut`), the CLIs' own left to them; an agent reads databases only through
  `database`, read-only.
- **Debugging.** `DebugController`, `DebugSession`; Variables and the hover card are one list, a hover evaluating only
  inside the stopped frame's method (`MethodBounds`: a lambda's, a local function's or a query clause's own body where the stop is inside one, a line beginning a clause binding there, `QueryClauseOn`; inline values too), the stop line's value ahead what the line gives as it runs from the stop (an async method's or iterator's state-machine fields read as its locals; decimals, enums and nullables followed; nothing that needs code to run), a read the Debug window shows at a stop holding `BackgroundWork.Scope` until shown (`DescribeStop`, the Timeline's reads); a recorded time the program's own (the program stopped and let go only through `StopProgram`/`ContinueProgram`, `ProgramHolds`; a moment timed through `RecorderClock`; every time shown through `DapMoment.Before` and `RecordedCalls`, a call held marked so, a call recorded while the debugger held the program dropped, `ProgramHolds.HeldAt`; the stop line the program's own time, or the clock's said so, `StopInfo.Ran`/`Held`), a long run of values in ranges only through `ValueRanges`
  (`InProcessAdapter.InRanges`); a Debug window tab is shown only through `MainWindow.ShowDebugTab`, the Timeline
  following the chosen session only through `DebugController.FollowTimeline`. A row's expression is the debugger's `evaluateName`, never built
  in the window. An object's field is read by its name through `FieldNamed`/`OwnField` (CorDebugValueExtensions), the compiler's own fields named by `ModuleMetadataReader`, and what launch and attach share is `SessionArguments` (Passenger.Dap). A type a person or an agent reads (Variables, the Timeline, frames, hovers, an exception's card and rows, agents' answers) is written as C# writes it through `TypeNames.Short` (a type alone in a value's text `TypeNames.Braced`), its full name in a tip and Copy (a value tuple as `(int, string)`), the debugger's protocol keeping full names. A query clause's transparent identifier is listed as its range variables (`ManagedDebugger.AddRangeVariables`, `FrameNames.RangeVariables`); an evaluation with every thread let go, or one left running, holds its own thread alone (`ProgramHolds.WentBut`). A frame's place is written only through `DebugModel.PlaceShown` (an agent's `PassengerTools.Placed`, a line alone `DebugController.LineNow`, Copy Stack `DebugModel.StackCopied`), at the editor's line; the hover card shows a debugger's value only as its Variables row. A frame is named only through `FrameNames` (a lambda or local function by the method it is written in, never the compiler's name; top-level statements as words, `NameWords`; a lambda's short name only through `RecordedCalls.LambdaOf`), the person's own only through `FrameRow.IsOwn` (the window's folding, its dimming and agents' stacks, `FrameRow.Of`), a MAUI page's by its PDB document before `LibraryCode` keeps it (`DebugSession.StackTraceAsync`); the window lists frames and values by the stop they belong to (`DebugController.ListFrames`, `ListValues`), a value a step changed marked only through `ChangedValues`; the recorder copying a pointee only through `platform::copy_readable` (the thread's own stack directly, else the system's safe read; a value it can't read marked Unread), a module's plan keyed by the runtime's ModuleID and dropped at its unload on both sides, a method table from a recording or the program's memory reaching the runtime only through `OwnTable`, the ring read at every module's unload (`RecordingUnloaded`), a value's text, live or recorded, only through `ManagedDebugger_ValueTexts` (`PrimitiveText`, `DecimalText`, `PrintedPrimitive`, `PrintedEnum`), a recorded value type read by the runtime's type of its declaration (`DeclaredLayout`), never its own module's TypeDef alone, a call deeper than a thread's slot holds (512) left out whole, counted once and never against its method's limit (`Threads::deeper`, asked of every call first), a recording following 262,144 functions, one per FunctionID kept across a Hot Reload update (`plans::Functions`), those past it counted in `Header.Unhooked` and said, a frame holding a weak handle only while its run is open (`Threads::let_go_of`), the recorder following a state machine through its run by a weak handle (`Heap::hold`), never its address as the run began, as a collection moves it, a hooked function's entry read only through `FunctionEntry`; a recording's kept moments are shared by method (`RecordedShares`): past the room, the method holding the most lets its oldest go first, never the oldest of all; one way to step back from an exception, the card's `ExceptionCard.Offers` (`ThrowMoments.Steps`); a recorded async return placed by `CompletedInline`, a record printed through `PrintedMembers`; whether a run records `DebugSession.Recordable`, a profiler of the program's own `RecorderRegion.ProfilerNamedStarting`; a breakpoint's log message reaching a console only through `HitReading.SayLogged` (`OutputEvent.LoggedBy`), written by `ConsoleSink.Logged` with its place linked (`BreakpointLink`); an exception's StackTrace as the runtime writes it. A library's types are shown as the App tells the debugger at launch (`DapTypePresentation`), never by
  engine code naming a library. An exception is read from what it stores, a getter or `ToString` only where that can't
  be. An HTTPS page's dev certificate is only read, never made or trusted. Every breakpoint of every debugger through one pipeline and one reconcile (`BreakpointHits`, Passenger.Dap): a hit counts only where its condition held; whatever waits for a stop asks `CodeBreakpoint.Stops`, never `Suspend` (a snapshot point never stops); the in-process adapters share `InProcessAdapter`; Run to Cursor holds a breakpoint (`DapSourceBreakpoint.RunTo`), never edits it. A tracepoint's message and a [DebuggerDisplay] are read only through `DisplayFormat` (`\{` a brace; a `{{` or `}}` refused, `Misread`), each value shown by its specifiers only through `DisplayFormat.Shown`, a debugger telling what it read as a `DisplayValue`. .NET's browser debug proxy drops a breakpoint's condition as the page loads (`BreakpointRequest.Clone`), so the WebAssembly adapter sends none and reads conditions itself. A program attached to in a container maps its paths by its Compose labels' Dockerfile
  (`ContainerReach.PathsAsync`), else back by the engine's own match (`SourcePaths.FileOf`).
  A library's file kept for a frame takes its breakpoints at its document (`LibraryCode.DocumentOf`).
  A decompiled document is named only through `DecompiledDocuments`, its breakpoints bound by its decompiled symbols, read beside a module's others (`ModuleInfo.DecompiledBeside`).
  Every request of a symbol server goes through `SymbolKey`, to `AppSettings.SymbolServersInForce`.
- **BDD (Reqnroll, SpecFlow).** A .feature file is read only through `FeatureReading` (Cucumber's Gherkin package, in its
  project's language, `FeatureLanguage`, a `# language:` line through `GherkinDialects.ReqnrollProvider`, as Reqnroll's reader takes a region Gherkin lacks; a scenario is an outline wherever it has examples, whatever its keyword, as Reqnroll's parser builds it; what Reqnroll's code-behind generator refuses is `GeneratorChecks`, marked only where Gherkin's reader finds no mistake; a file the reader finds no feature in is one mistake, `FeatureError.NoFeature`, worded by `ReqnrollConfig.NoFeatureWhy`, a load problem naming a feature through `FeatureLoadProblems`, the host naming the project's own file in a design-time build's message, `DesignTimeBuilds.Placed`) and its steps matched only through `StepMatcher` (Reqnroll's own rules, ported:
  keep them its); a run's step outcomes come only from the step trace in each test's output (`StepTrace`), an outline's row by `ExampleRows.RowOf` (pickle index first), held by `StepRuns`, the gutter and `tests_run` both through `MainWindow.FeatureRunsAsync`, an agent's feature diagnostics waiting for the bindings' read (`PassengerTools.FeatureMatchedAsync`)); a step argument converted only through `StepConversions` (Reqnroll's converter, ported, held to its 3.3.4 verdicts) in `ReqnrollConfig.BindingCultureOf` (the binding culture, else the file's `# language:` line's, else the project's feature language as written, else en-US, as Reqnroll's runtime takes it) and a table's columns through `TableColumns`, a step refused for an argument alone bound as Reqnroll binds it (`StepMatch.Refused`); the Step Library lists `StepCatalog` through `StepLibrary`, counting uses through `StepUses` only while shown, and writes a phrase through completion's own `GherkinAssist.WriteStep`; bindings come from the extension's `StepBindings` with no build, never reflection, cached in
  `StepCatalog`, unknown (no undefined mark) until read; an open feature's marks and colours come from `FeatureChecks`,
  its commands from `GherkinAssist`; a scenario's test is at its feature line by its code-behind's `#line`
  (`DeclaredTest.Written`, `TestNode.Places`), never the runner's line for mapped code.
- **Tests window.** `TestFinder`; tests are keyed by themselves (`TestItem.ById`), never a key string per test;
  a runner's failure stack goes through `FailureStacks.Once` (NUnit's adapter repeats each stack after its number); `VsTestRunner` is the only file that knows VSTest's object model (VSTest starts a debugged .NET test host itself and
  asks to attach: `LaunchTestHost` is never called for one); the person's `GODOT_BIN` wins; GUT's tests are chosen by
  `GutRuns.Hook`, never `-gunit_test_name` or `-ginner_class`, which take substrings; what a read depends on is taken
  inside `TestFinder.ReadFile`'s parse, never captured by a listing. A case named in place of its method is a row from
  its source (`TestItem.NamedCase`), never by `NUnit.ClassName`, the declaring type; the Testing Platform's VSTest
  bridge says no file or line unless run settings ask, and run settings reach a
  Testing Platform host through `PlatformRunSettings`, never `--settings`. xUnit v3 ids a test by where its assembly lies, so a host over Coverlet's copy is asked what it finds there and run by those ids (`TestingPlatformRunner.CopiedAsync`). VSTest ends a discovery at the first assembly
  whose test host cannot start, so each it did not look through whole is asked again alone; an assembly a runner could
  not look through is an `UnfoundTests`, said wherever its tests are missed. A stack trace (the exception card, a failed test's details) is shown only through `ShownStack`; a run's tally only through `RunSummary.Tally` (continuous testing's round too), what coverage measured only through `CoverageReport.Said`; a line's tests are one menu (`ShowReachMenu`), an editor's menu from the keys opening under the caret's line (`OpenInEditor`); a tool window's menu item for an action through `RowMenuItem`. An explicit test runs only where its choice names it (`TestController.Choice.Named`; `tests_run`'s filter through `TestItem.FilterNames`), asked apart from its project's other tests (`TestController.Requests`), a group's run leaving it out itself (`RunSummary.LeftOut`) but where xUnit v3's own explicit option says otherwise, read where xUnit reads it (`TestAssemblies.ExplicitOf`: testconfig.json or run settings, never xunit.runner.json, which has no such key). A test asked that told no result is told not run, saying why, only through `RunSummary.Accounted` (an explicit test's mark read from its code); a project whose runner told a test not asked is left as told.
- **The rest.** a name made of words with hyphens is `Hyphenated`'s, a graph's edge `GraphEdges`', a session's marks on lines that come off as a line changes `LineMarks`, shown on the open files through `MainWindow.BindLineMarks`, the other Passengers running `Updater.OthersRunning`; a version's deprecation comes from its registration, read only through `FolderPackages.DeprecationsAsync` (`DeprecationsReadAsync` where the sources may be unread), only when asked; a project's transitive packages come from its assets file (`RestoredVersions.Transitive`, `FolderPackages.TransitiveAsync`), never a restore, kept for each framework not referencing the package (`NuGetView.Brought`), and no version is offered to put in while the audit is out (`FolderPackages.IsAuditing`); `Packages` is every package change's one path (one command of Undo and one Local History set named as it, over its own files alone, `LocalHistory.Over`, never `During`, as a restore writes them for a while; put back when it fails; credentials
  only to the host they were stored for, by URL, never name, `FeedCredentialHosts`); under central package management Passenger writes each version where the evaluation keeps
  it (`CentralWrites`), never dotnet add package, which drops a props file's blank lines and turns a property to a literal;
  EF Core's own packages move as one set, another maker's provider only when asked (`MigrationsController.UpdateAsync`);
  `SolutionEdits`/`ProjectEdits` change files as text, never `dotnet sln`/`add reference`, a classic .sln's lines through `SlnLines`;
  templates drive what is offered, Passenger's config only layered on (`ProjectTemplates`; whether a template is offered a service's set-ups is `NewProjectDialog.NotAService`, by its tags then what its projects build, `TemplateVariant.OutputType`, never its name); updates are checked and downloaded once, by the watching window, and said in every window (`MainWindow.UpdatesOwner`); a Mac update's disk image is downloaded and opened only in `DiskImageUpdater.ImageFolder` on the startup disk, never the state folder; an update put in place as Passenger ends goes through `InPlaceUpdater.Install` (macOS, Linux; each system's own steps only, two renames where a volume can't swap folders `InTwoRenames`; Windows' Update.exe hand-off is `VelopackUpdater`'s), one held back said through `Updater.HeldBack`; a Linux install for everyone takes an update only through install.sh's `--archive FILE --sha256 SUM`, staged where only the person writes; only an installed copy
  updates itself, a package manager's left to it; What's New from `docs/release-notes/X.Y.Z.md`, a security release's notes carrying `<!-- Security release -->`, read only through `ReleaseNotes.SecurityOf`.
- **MCP.** `PassengerTools` (every tool on the UI thread), `McpHost`, `McpProxy`, `AgentConnection`. An agent's call after a quiet spell looks again for what the system dropped, as a window coming in front does (`MainWindow.AgentCalling`, the server's watchers too, `ServerWatches.LookAgainAsync`); a test makes a change no watcher hears through `PASSENGER_UNHEARD` (`WatchedTree.UnheardVariable`). An agent's input into a debugged program waits for its answer or the breakpoint it met through `PausedByAsync`. A launching tool picks its configuration through `Choosing`, which puts the window's choice back where the launch is refused. A tool that changes files answers once its saves landed and its moves are in Git's index (`SaveLandedAsync`, `VcsController.MovesIndexed`); a theme an agent names is taken as the picker takes one (`ThemeListing.TakeAsync`). An agent's rename, refactor and code action name their Local History change set (`MainWindow.NameAgentsChange`). A relay follows an
  update or, on Windows, ends, signalling the relay alone, never its agent's process group; `godot_editor` makes each
  change one `EditorUndoRedoManager` action.

A security report is handled by `SECURITY.md`'s steps in its private advisory, never a public issue. Releases and the site: `ci.yml` and `release.yml` (from a `vX.Y.Z` tag, its body `docs/release-notes/X.Y.Z.md`, refused
while it is the stand-in, and before any build while a word under `src/` is unfinished in a language Passenger carries,
`just words --check`) call `test.yml`: the gate on every system in two shards, and for CI the report lane too.
A published release is told to Homebrew, WinGet and the AUR by `release.yml`'s last job, their files written only by
`tools/package-managers.sh` from the release's sums (#1457).
`site/` is passenger-ide.net, plain HTML and CSS loading only its own files (CSP 'self') and carrying no font for a language's script (each page's `lang` picks the system's own); its pages are built by `just site` from `site-src` (Astro, each page written once as a Svelte component, its words from the `.xlf` files by the rules in `tools/site-words/reading.json`, its one script `site-src/src/scripts/site.js`, no hydration, no inline code), never `site/*.html` edited by hand, a page's sitemap date its component's `modified`, deployed by the owner by hand:
each page has its own title, description, canonical, Open Graph tags and `sitemap.xml` entry, a changed share card takes
a new name, and `just site-shots` retakes its images.

## Traps

- **Roslyn's server** is carried patched (`tools/Passenger.RoslynPatch`, `PatchRoslynServer`): until a carried build holds
  dotnet/roslyn#86130, every build since 5.12 starts Visual Studio Telemetry's session even with telemetry off, so its
  `CreateSession` returns null, the assembly is written IL-only, and the build fails on any other session start (#234);
  drop the patch once a carried build has the fix. After moving its version, delete `artifacts/bin/*/debug/roslyn*`, or
  the copy leaves a mixed server that won't start.
- **Roslyn's server 5.13** gives one half of a partial member's references (`RoslynSession.ReferencesAsync` adds both),
  writes a Razor component as `X_razor.g.cs` and `X_razor.decl.g.cs` (`@code`; read both, `SymbolNames.HintsOf`),
  restores after its load batch ends (a failed restore is said as heard), takes a project's assets as seen at load (a
  given build reading what changed since loads it again, `ProjectGiven.Stale`), streams a pull's results as named
  `$/progress`, and registers its watches as one brace of `**/` choices (`FileWatch` matches each alone), every watch
  under a folder it watches with subfolders folded into that folder's one (`ServerWatches` walks it for each project's
  build output).
- **Roslyn's server makes a C# file opened before its project loads a Miscellaneous File** (with no SDK, of no
  references), so a loading project's files open only once it loaded, a file come since once a load that read it ended
  (`CSharpService.Arrivals`), and an agent's code tool waits for every one its file's project and references hold
  (`SeenFrom`), and through a first restore, the load after it of each project it restored, however many batches of others end first (`RestoredStillToLoad`; a solution's restore, naming none, the batch after it), and its generators' rerun (`CSharpService.AwaitsRestore`, `ReloadingRestored`), never its own alone, the server asking for a project's builds a load under way until given (`LanguageServer.ProjectAsked`), and a wait run out refusing saying what it waited for (`Refusals.StillLoading`, `StillComing`), never answering as of the load before, a restore the server never loads again let go for good (`CSharpService.LetGoOfQuietRestores`); a project the IDE asked the server to load again (`CSharpService.Reload`, files written in the last 2 s evaluated first, `ProjectModels.ReadWrittenNowAsync`) is waited for as an arrival keyed by its project file; references come from `CSharpService.ProjectsNow`, never the start-time `workspace`.
  A reload sent while it loads is one more load to wait for: its word that a load ended names none. A server ending
  during its start is started again, and StreamJsonRpc drops a faulted answer (`LanguageServer.IsDroppedAnswer`).
- **Roslyn's server answers Passenger's check on the threads its work runs on**, so a long request or load on few cores leaves it unanswered for minutes while it works: an unanswered check is judged by the server's work meanwhile (`LanguageServer.Working`: processor time, anything sent, a question owed); a server at work is waited for and said (`LanguageServer.Busy`, `CSharpService.Busy`), never replaced, and each replacement of a stuck one waits twice as long.
- **Roslyn's server loads with half the processors** (one on a three-core Mac), so a load asked for while one of the same project runs comes after it in the same batch: a restored project's load report precedes its batch's end, which alone starts the generators' wait (`CSharpService.ReloadingRestored` holds until then).
- **Roslyn's server takes nothing of a load that met an error** ("Error while loading", `ProjectLoadProblem.FailedLoad`,
  never a restore's, `Restoring`) and restores only what it loaded: a file come under such a project is in none until a
  load of it succeeds, so nothing waits for it (`Arrival.Decided`) or for the project's restore (`RestoresNone`).
- **Roslyn's server takes file watching all or nothing**: offered it, it watches nothing itself. A first walk tells it only what no longer stands as it was given it (`WatchedFiles.Given`, `StandsAsGiven`; its walk apart, `GivenWalked`, never on the path that answers projectInfo or sends loadProjects). A deleted file reaches
  it only once its projects loaded again without it (`ProjectMethods.Deleted`): told first, it reads the missing file, a
  second each, before any answer needing the compilation (dotnet/roslyn#86236). A reload adds new files before it drops
  those gone, and the solution finds a path's documents ignoring case: a file renamed in letter case alone loads first
  without it (`Recased`), and a document found by path through `SyntaxReads.DocumentIdsOf`, which checks it with `PathNames.Same`.
- **Roslyn's server reruns a project's generators 1.5 s after a load changes its analyzers**, answering for their code as
  made before until then: whether the queued runs have run is asked of the extension (`RoslynSession.GeneratorsRunAsync`; a load takes a design-time build's documents by their paths, keeping what it read of one the build wrote again, the generated .editorconfig a generator reads and the global usings, until it hears of it, so that answer names those of each project's intermediate output folder it holds otherwise than the disk, waited for until none, `CSharpService.GeneratorsReadAsync`, each told the server by the wait itself, `WatchedFiles.TellFound`, a question whose wait runs out refused, `CSharpService.RanOutReading`),
  never read from a diagnostics refresh, which comes 2 s after a batch's first change and so may be of changes before the
  load. A server taken up from the head start is ready only once what it said before then has landed on the window's
  thread (`CSharpService.Heard`). It reruns every project's generators a second after its projects load and for each 5 s batch of
  `.dll` changes under .NET's packs folders, which moves every project's version, then says its diagnostics may have changed (`LanguageServer.RefreshedNote` in its log, from the server's start where an `--mcp` lsp.log begins only with the window's settings), bringing no pull of a file no tab shows: solution-wide analysis drops a pull
  under way at the server's diagnostic refresh (`CSharpService.SolutionMoved`), and its first round ends at the
  extension's word that it analysed everything, never at the answer (so a test holding an answer holds no round: it holds the pull unsent). A change under such a `**/*.dll` watch reaches the server only for a
  file a project references (`WatchedFiles.ReferencedAsync`, the extension's `ReferencedFiles`).
- **`LanguageServer.Changes` moves only for what changes the server's answers**: a request that changes them counts itself (`AnswersMoved`), a read never does; and `lsp.log` is written up to 250 ms late, so a test counting its lines first waits for a later request to show there. A request nobody waits on (the window's diagnostics pulls) is asked in a flow marked `LanguageServer.NobodyWaits`, past the server's patience said in the log alone unless its check goes unanswered (`LongWait.Told`). The server refreshes colours, never diagnostics, as an open file changes: the other files shown are pulled again as typing pauses (`CSharpService.OthersMayHaveMoved`).
- **Roslyn's server keeps what it first read of a reference**, a failed read too, and waits 5 s after a change:
  references go through `ReferencesOnDisk` (the extension), a build's end through `CSharpService.Built`, which moves
  `LanguageServer.Changes` itself (`AnswersMoved`).
- **Roslyn's server begins a completion item's sort text with its place in four digits**: past 10,000 items the extension widens them (`CompletionOrder`), which a `.razor` list, asked through `textDocument/completion`, doesn't get.
- **Roslyn's server cuts a completion list at 1,000 items and marks it incomplete** (`dotnet_lsp_max_completion_list_size`,
  never asked through `workspace/configuration`): Passenger's extension sets it uncut (`WholeCompletionLists`), so a name
  asks once and each key narrows here; without the extension every key asks again.
- **Roslyn's server passes over an option answered empty**, so an option goes back to its default only as the default's
  value (`CSharpService.OwnScope`), never null; a running server can't take an option left out.
- **Roslyn's server writes its MEF caches beside its DLLs**, so in a macOS bundle (a file added breaks the seal, #450)
  or a read-only folder it runs from a copy in `cache/roslyn/` (`RoslynServerFolder`); nothing a Passenger runs may
  write inside the app. On macOS and Linux each server's TMPDIR is its own (`RoslynServerFolder.TemporaryOf`), NuGet's scratch given it by name (`NuGetScratch`).
- **The debugger's engine.** The runtime's `DebuggerError` ends a session: its process answers nothing after it, so a launched program is ended and nothing more is asked of it (`ManagedDebugger.HandleDebuggerError`, `TerminatedEvent.Failure`; `PASSENGER_ENGINE_FAIL_AT_MODULE` holds it in a test). `EngineLock` is not re-entrant; a read of the stop waits behind continue, steps, pause and
  disconnect. Never leave `_stepper` set but inactive (async stepping reads it as a queued StepComplete). Under load the runtime may hand a stepping thread's breakpoints over only after it ran on past them, in one batch with its step's end: an async step's own breakpoint is told by the breakpoint, never by where its thread stands (`PASSENGER_ENGINE_LATE_YIELD` holds it so in a test). Abort an
  evaluation past its time only where the abort takes, never rudely (one left pending fires later inside a lock, #238).
  Before letting a program go, run it off patch and step stops (CET would fault it) and wait out abandoned evaluations.
  Never decompile under the lock. Returned partway through a statement, a frame's IL offset reads as its start: seek the
  call across the whole statement. One assembly in two load contexts is two modules at one base address: key them by
  `ICorDebugModule`, bindings by `ModuleInfo`, never an address. After a Hot Reload update read a method's points,
  locals and IL at the frame's version. A runtime-async await (.NET 11) steps by a breakpoint a Just My Code stepper
  passes by, so a step over one turns it off. A func-eval's by-ref value with no home is a copy gone when the call
  returns: give a callee that may keep it a home (`PinnedArrayAsync`) or refuse; a struct the evaluation stores is
  its own copy (`OwnAsync`). `Task.NotifyDebuggerOfWaitCompletion`'s breakpoint is no GC-safe point: nothing runs there,
  and a value read there is boxed at its stop. A thread paused in a library method's P/Invoke (`Thread.Sleep`) shows that frame on top: a step from it ends only at
  the thread's next pass through that code, never once tiering replaced it, so it steps out to the user's code (#1359).
  Letting threads run voids every value read before, so an evaluation left
  running returns first (`LetAbandonedReturnAsync`), holding the program at the stop shown: never Continue there. One left
  is held with the rest (`process.Stop(0)`) until the person goes on, so "still running N s later" says nothing of how
  long it ran. ICorDebug walks code marked [DebuggerHidden] with [StackTraceHidden] (compiled code's helpers, a program's
  own; from .NET 11 the exception dispatch and entry-point call too), which the stack leaves out on every runtime: a
  stop's frames and top come from `EnumerateFramesForThread` and `TopFrame`, never a chain's own, and
  `thread.ActiveFrame` may be hidden code (#1503) or an evaluation's left running (`StoppedFrame`). Without Just My Code the runtime's stepper loses a frame's return into
  native code (a static constructor, .NET 11's CallClassConstructor): its step goes out of the hidden frame above the
  next shown one, which guards its other steps (`AboveShownCaller`, #1511). An async method's task completing runs what awaits it on the method's thread above its frame, where a web server may take its next request: a frame past its last line is no user code a step goes back to (`PastItsLastLine`). Only an evaluation the debugger stopped or holds unfinished turns implicit evaluation off (`EvaluationRunning`). A program started to record whose runtime never loaded the recorder says so, told apart from one that recorded nothing yet (`ManagedDebugger.RecorderLoaded`, read at CoreLib's load; `DebugSession.RecordsNothing`; `PASSENGER_ENGINE_RECORDER` stands in for the recorder in a test). An async method's exception the person's catch surely takes past its awaits is decided at the compiler's catch, where its throw's frames stand (`SettledThroughAwaits`, `ModuleMetadataReader.SurelyCaughtAt`), and told once, never at the runtime's rethrow. Under load the runtime at times holds a thread at none of an exception's events: its first chance and catch come together at a later stop, the catch given whatever frame lies at its stack pointer then, its exception let go; such an event (another of its thread's already queued) is placed in no frame (`RanOnPast`), a catch's given frame counts only where its method has that catch (`CatchFrame`), else its catch is found on the stack (`HandlerFrame`), its type kept from the exception's earlier event (`ExceptionTypeOf`), a catch on no frame of the stack deciding no stop (`PASSENGER_ENGINE_UNPLACE_CATCHES` holds it so in a test). An evaluation holds every thread but the runtime's tiering worker, known by its name, on macOS by the routine it started at (`RuntimeThreads`), which held may stand partway through a type's load the evaluation needs; a thread held at its first managed instruction stands where no collection may run, so one in that evaluation never ends: such threads run past their start once the evaluation is let go, then are held (`LetPastThenHoldAsync`), never before, as any Continue makes ICorDebug forget a thread's exception.
- **.NET 9 and 10's debugger reads the bytes before Thread.StartCallback's precode as it traces each new thread's start** (`PrecodeStubManager::DoTraceStub`), a bus error where that precode is first in a fresh reservation, which recording (ReadyToRun off) makes likelier: every program recorded or run with Hot Reload on this machine carries Passenger's startup hook first (`ThreadStartEntry`, `UpdateHandlerHook.Placing`), and a program no hook of Passenger's reaches is never recorded (`DebugSession.FunctionsWorker`), but a Godot game, which the debugger has the hook place as Godot first calls into its .NET (`GodotDebugging.ThreadStarts`, `SessionArguments.FirstCall`).
- **On macOS and Linux the DAC faults uncaught on a method table that isn't one** (GetTypeForTypeID and IsValidObject alike: a null target pointer becomes a null host pointer), so nothing handed to it is a guess (`OwnTable`).
- **The runtime's unwind enters the catching frame but never leaves it**, so a recorded call closes at the unwind's leave of its frame (ExceptionUnwindFunctionLeave), never at its enter.
- **A method compiled with profiler hooks takes one more stack slot per level** (the JIT's single return block and its temp), so a recursion recorded for step back debugging overflows sooner (about a third fewer levels for the smallest value-returning methods); a call past its method's limit opens nothing on its thread (`Threads::passes_unopened`).
- **Cargo's `strip = true` can leave an Apple dylib whose LINKEDIT string pool dyld refuses** ("mis-aligned LINKEDIT string pool"), by what's in it, so the recorder silently loads nothing: `src/Cargo.targets` has the linker strip Apple crates instead (`-C strip=none -C link-arg=-Wl,-x`).
- **Hot Reload**: the server's `EditAndContinueService` from the extension; update handlers through Passenger's hook
  (`UpdateHandlerHook`), never the runtime's agent, which refuses under a debugger; the hook connects by the system's
  socket calls, never .NET's Socket (whose first use starts a thread of .NET's on macOS and Linux), and makes its own
  calls of reading and answering before Main (the program's handlers are first found and called at the first update),
  so a stop between updates finds its thread blocked in recv: a thread caught partway through a first use may hold a
  stop's evaluations (#1495). Hot Reload applies only to a program built as the language server reads the code, the folder's configuration (`HotReload.Builds`, `WorkspaceModel.BuiltUnlike`); a run built as another is refused, saying why. CoreCLR lets no debugger go once
  Edit and Continue changed a program, so neither does Passenger (`DebugController.LetsNoDebuggerGo`: Detach refused, a
  service restarted, leaving the folder asks). A build's edits are kept for each program it starts later; a session
  takes edits only for its loaded modules' projects; `StaleCallers` blocks an update leaving loaded code calling a
  deleted body. A frame in old code is offered a remap at every statement, unstoppable: a running program is held
  through an update, its frames moving only at a statement's start where they hold the new closures (`RemapTarget`). A
  XAML edit reaches a running app through its inspector after C#'s (`XamlHotReload`), what the text before wrote of its
  Styles, Resources and root handlers cleared first (`XamlRoot`; filling adds to them, a duplicate key throws, and the
  app's own stay); C#'s bookkeeping follows `HotReloadOutcome.Code`; a file of an app's source places is told by
  `XamlPlaces.FileOf`, never by name; WPF's `x:Name` fields are found through `IComponentConnector` (its
  `SuppressMessage` is compiled out); an app keeps its build's XAML, so a closed file written on disk reaches it. dotnet
  watch replaces its app's `DOTNET_STARTUP_HOOKS`, so an Avalonia or WPF app's Run with Hot Reload is attached quietly. On a device the hook connects to an abstract socket that adb's reverse carries to a port of Passenger's own, saying its start's token first (`UpdateHandlerHook.OnDevice`).
- **dotnet watch takes `-p` as its `--project`**, so a property goes as `--property:` (`BuildChoice.ArgumentsFor(watched)`). It **takes Ctrl+R only from a console's keys**, never redirected input: the Run window's restart under it is
  Rerun, and a wait after the program ends is said (`BuildRunController.WatchedEnd`). A save's temporary file ends in
  `.user` (`FileText.SaveSuffix`), which `DefaultItemExcludes` leaves out, or dotnet watch hears it as added, reloads
  and loses the next edit.
- **The inspector** never touches `Dispatcher.UIThread` before the app makes it, never waits on Passenger, and readies
  its wire's types before the app's Main (System.Text.Json's lock against a thread the debugger stopped). MAUI's, compiled against MAUI's cross-platform assemblies, reads a member typed as a head's own view (`WindowOverlay.GraphicsView`) by name, or it throws `MissingMethodException` in the head, and guards every MAUI callback it runs in (an overlay's Draw), whose throw ends the app. A library's view previews in a program that runs it (`XamlPreview.ProgramsRunning`). An app the
  previewer loads needs `BuildAvaloniaApp()`, or HostApp aborts; HostApp may lose or reorder what comes before its `StartDesignerSessionMessage`, so nothing is sent before it (`AvaloniaPreviewHost.Begin`).
- **MCP's tool list** is paid for by every agent session (54 KB, held under 62 KB by McpDebuggingTests): say each
  thing once (shared parameters in `McpHost.Instructions`), add no tool another covers; an answer that can run long goes
  through `AgentAnswers` and says what it left out (`MostCharacters`, 40,000: a list through `PassengerTools.Held`, its words after it, an object's in its `more`; `within` and `from` said once in `McpHost.Instructions`; read on by `before` for vcs_log, `within` for usages, hierarchy and workspace, `from` for editor_text, outline, diagnostics, local_history and usages within a file; an answer of several lists sharing its room through `AgentAnswers.Shares`). An agent's query by a type finds what derives from it (`AppTree.Bases`, filled by the inspectors' shared serving and Godot's helper). `save_all` stays a tool of its own, never asked about on a person's
  window (#278). `debug_evaluate`, `debug_input` and `breakpoint_set` are `Destructive`: a `Destructive` tool asks the person
  at each call until allowed for the session (`AgentToolDialog`, `AgentConnection.AllowAsync`), or every tool at once by `request_full_access` (kept and cleared with the same allowance, its Deny holding as long; `ConnectedTool.Asks` the one rule of which tools ask), input into Passenger's
  own windows asked apart (`PassengerTools.OwnWindows`); every question closes unanswered after 2 minutes; calls send progress every 10 s (OpenCode gives up after 60 s).
- **An await's continuation on the window's thread runs before work `UiThread.Post` queued earlier** (Avalonia's context posts at Normal, `UiThread.Post` at Default): take in what's pending first, as `ProjectModels.Land` before `Keep`.
- **On Linux a continue may answer after the program already ran to an event not yet heard**, so the program reads neither running nor stopped: `ProgramHolds.Unseen` ends that hold as the event is heard. A held call's own time keeps the breakpoint's trap and the continue, a few ms under load, so a test bounding it against a hold gives the hold time of its own (a condition that takes it).
- **A closing session's end must not await on the window's thread**, and a part holding nothing ends at once (or every fresh window's open waits a turn and says Opening…): the process waits for `MainWindow.Ended` with the window's loop stopped, so the window's-thread part is done at once and the rest waited for on the pool (`EditorLink.DisposeAsync`, `CSharpService.DisposeAsync`).
- **An await of a task the window's thread completes continues on the thread pool**, even with ConfigureAwait(false):
  what must happen where the answer lands is an awaited `ContinueWith(…, ExecuteSynchronously)`; an await of work that
  may have ended continues inline, so a view filling on its own turn awaits with `ConfigureAwaitOptions.ForceYielding`, and work begun while an object is made may have ended before it is handed over: check what it came to first (`OpenDocument.Load`).
- **Work every window shares** (a cache of tasks, a process-wide gate) runs on the thread pool, never the asking thread:
  a headless window test's thread never runs again once its test is over.
- **A window the IDE opens of its own accord** (a notification, an agent's question) shows with `ShowActivated` false,
  or it takes the keys from what the person types; an agent's question is not waited on as a dialog and has no default
  button, so a stray Enter never answers it. The File Cache Conflict question is answered only by its buttons (Enter and
  Escape are Cancel), and a screenshot run says each file it wrote.
- **Agents never open windows on the person's screen**: `--mcp FOLDER`, or a headless screenshot run's `--agent` step
  for attached behaviour; never a bare `--mcp-attach` (headless, it keeps no settings and asks a person who isn't
  there), never `just run`.
- **Chrome and .NET's browser proxy**: Chrome runs a new-document script only once `Page.enable` came, so a page's
  conversation enables Page first, or nothing binds; an app-hosted `/_framework/debug/ws-proxy` binds once per app
  process to its first browser's port; with a fixed `--remote-debugging-port` Chrome writes no DevToolsActivePort; a
  getter the proxy reads only by itself is called through `Runtime.callFunctionOn` on its object; Chrome's network service, ended as a page fetches its .NET code, fails every fetch until it restarts, so a page whose runtime never came is loaded again (`ChromiumBrowsers.NetworkServiceEnded`). Chrome wakes the machine's updater 19 s after it starts, from the person's own Library whatever HOME says, unless `--disable-updater-scheduler` (`BrowserRun.Quiet`).
- **Aspire's CLI and AppHosts** list pipeline steps only over the CLI's backchannel
  (`--operation inspect --list-steps true`, 13.6+); a real AppHost's `--operation publish` without it runs every step,
  deploy included: never in a probe or a test. They keep running AppHosts in `$HOME/.aspire/cli/bch` whatever
  ASPIRE_HOME says (on Windows in the profile; those tests skip there). Replicas share `OTEL_SERVICE_NAME` and display
  name: find a start's resource by `service.instance.id`, never by name, and key its hold, attach and recording by
  `ServiceRun.KeyOf`. DCP renames replicas every run and never tells their index, so a choice for one replica is every
  replica's next run.
- **Godot, running.** A headless Godot goes without SDL's HID driver (`GodotExecutables.HidGamepads`, given by
  `ChildProcesses.Command`): its search runs the main run loop as Godot ends, after the CameraServer is gone, whose
  observer any `CameraTexture` starts, doc generation included. It starts .NET through hostfxr with no startup hook, so
  Hot Reload, under Run too, goes through the debugger, never dotnet watch; its assembly comes from a stream (no
  `Location`). It writes logs and settings under the user's folders (on macOS whatever XDG says): a test gives it
  HOME/APPDATA of its own and always `--headless`. Windows' Godot .exe writes to no console, so every terminal run goes
  through its wrapper (`GodotConsole`), the debugger taking the game's own process. Its .NET host rolls forward only to
  released runtimes. A pre-release says 4.8 while its Godot.NET.Sdk is 4.8.0-beta.2: compare versions as numbers. A
  launch profile running Godot on the project (`%GODOT%`) is the game's configuration, its `--path` the launch's. A
  macOS export of an arm64 or universal game needs `textures/vram_compression/import_etc2_astc`. A headless game's
  window is 64×64 (the helper sets `display/window/size`); it has no picture, picks no 3D mesh without a collision
  shape, and never pauses again after Next Frame (the helper's `step` ends it).
- **Godot's editor on macOS builds with /usr/local/share/dotnet/dotnet** wherever that is, but runs on DOTNET_ROOT's .NET: lacking a release SDK of that major there, its Microsoft.Build.Locator 1.2.6 names a .NET 11 SDK's folders without their separator and no build finds Microsoft.NET.Sdk: every start of Godot's editor that builds (an editor configuration, a C# export) takes `GodotEditorDotnet.For`, never DOTNET_ROOT as it stands (#1715, #1726); a test naming the editor's .NET names `DOTNET_ROOT_<ARCH>` too, which the test process carries and Godot reads first.
- **Godot's headless editor** writes project.godot (a plugin's `ProjectSettings.save()` writes all it holds),
  `editor_layout.cfg`, `script_editor_cache.cfg` and `ide_messaging_meta.txt` into the project, imports and exports too,
  which `GodotScripts` puts back (a Passenger save meanwhile stays the person's); from 4.5 it runs `--recovery-mode`,
  but with a GDExtension its writes are put back only through its start, never where another program wrote
  (`GodotScripts.FolderChanged`; Godot's safe-save temp is `<file>-XXXXXX`, `<file><digits>.tmp` on Windows, and a
  change to project.godot counts as Godot's only where that temp was heard, `GodotSafeSave`). Run imports a project
  lacking `.import` files first. `script_templates/` is C# the build compiles unless removed; without a .sln Godot
  rewrites the csproj as it makes a C# script. On Windows a test's editor is two processes, both `--editor`.
- **Godot's wire.** `scene:inspect_objects`, `Object.get` and `in` all run a script's getters and `_get`, so the helper
  reads through `ClassDB.class_get_property` and `inst_to_dict`. A scan of Godot's flags stops at its separator
  (`EngineArguments`); a condition's truth is the game's (`GodotScriptBreakpoints.Truth`). Its debug peer takes only
  `[name, thread id 1, data]`; packed strings end with a NUL; `scene:inspect_objects` answers a few objects (inspect one
  at a time); a warning comes as an error with its flag set; its JSON reads every number as a float; from 4.7 an
  embedded game's state is 32 bytes and its pointer in points. Its language server takes whole texts, reads
  `Content-Length` at a fixed offset, needs `rootPath`, has no shutdown, and names a warning by `(NAME): ` to 4.7, by
  `code` from 4.8. Its script debugger: a message to a stopped thread carries its id; an `evaluate` in a frame with no
  instance, or a `break` while stopped, lets the game go on; an evaluation's errors come after its answer
  (`get_stack_dump` after each); `reload_scripts` keeps members by name, an added one null. IDE messaging: `Play` plays
  only the main scene, `DebugPlay`'s debugger fields are dead in Godot 4, `ReloadScripts` reloads the running games'
  scripts (GodotTools' watcher reloads the editor's own assemblies every 0.5 s); its completion kinds lack font sizes,
  so send the engine's numbers; an editor importing as it opens answers no handshake until done (`GodotIdeLink` retries
  after 10 s).
- **Godot's game.** Passenger's helper comes in only once the game has run its loop (`GodotGame.LoopedAsync`): Godot reads messages between a script's lines and at each hit, while a root setting up its children adds no node; only the first busy-parent refusal after the fence's answer and before the helper's `passenger:here` is the helper's (`GodotGame.BringAsync`, `GodotAgent.Unplaced`), add_child's other refusals the game's own, and an evaluation's errors are those between its answer and its fence, sent in one write (`SendTogetherAsync`). Stop ends a game before its debug session: wait for the session too; a session is ended once its
  adapter says so or its process is gone after Exited without Terminated (`ProgramGone`). An agent's call on a game has
  one limit (`GodotGame.Within`); app_ tools wait for the first scene, no evaluation; a game's picture is read only where `GodotPictures.WhyNot` lets it; an answer about a run whose app's inspector ended waits for the run's own end, heard after it; on a device the inspector's hello comes before the activity's view, so app_ tools wait for its first top level (`ViewShownAsync`). The frame counter runs on while
  paused: count the helper's frames. Node selection, once set up, takes the game's clicks until turned off; 4.8 renamed
  `runtime_node_select_set_type` to `set_node_type` and a game passes over one it lacks (`GodotPicks.TypeMessages`); the
  Live tree's follow keeps its own count and never drops a refresh's answer. Godot reads the debugger's messages between
  a script's lines, so the helper comes in only once its live-edit path was sent (`GodotGame.AskAsync`), every call
  waits while its members are made (`asked`, `_made`), and a tree that lacks it brings it in again. A typed member
  refuses an untyped Array or Dictionary: send back the game's element types; a loaded resource comes by path, its id
  from the helper's `held`. A node instancing a scene no text says keeps the names below it unknown; a signal's
  parameters are known only where written and its emits agree; a connection's flags may bind the sender. Godot compiles
  a Shader only at `get_rid()`, with no warnings, stopping at its first error, passing over a failed preprocess: only
  the shader port's comparison test reads it. Godot finds a C# error's `at:` place and backtrace by counting frames,
  which shift once tier 1 inlines GodotSharp's `PushError`: the console keys an entry by `GodotConsoleFold.KeyOf`.
- **Godot's packages.** Godot.NET.Sdk reads `GodotProjectDir` in its props: only a full path set before `<Import …
  Sdk.props>` reaches its generators and output (`GodotProject.WhyNotBuiltFor`). Its own GodotSharp packages differ from
  nuget.org's of the same version, so `tests/GodotGraphs` never restores GodotSharp at a version a Godot ships (NU1403):
  GoDotTest's and GdUnit4's are `PackageDownload`s. 4.8's C# generators can't build a script class whose base an older
  Godot's built (godotengine/godot#124939), so GdUnit4 5.1.0-rc6's runner doesn't build on 4.8 (`GdUnit4Log`).
  `--doctool` writes no descriptions, so engine words come from `--dump-extension-api-with-docs`
  (`GodotClassReference`).
- **Godot's editor and the addon.** GodotTools' `_Build` runs before any addon's, so the addon sets
  `SkipBuildBeforePlaying` while Passenger builds. A game the editor's Play starts inherits its environment, names it by
  `--editor-pid`, is headless only through `editor/run/main_run_args`, and on Windows writes nothing to its stdout. An
  `EditorDebuggerPlugin` never captures Godot's own messages (`debug_data` does); `set_pid` comes before `started`;
  `var_to_bytes` writes an editor-held object as its holder's id (send `{"passenger:object": id}`); a script shows no
  progress while `_build` blocks. Match a session to its `ScriptEditorDebugger` by its tab (`add_session_tab`), never
  its place in the tree; relayed data stays a `List<object?>`; live-edit ids are negative, the editor's count from one.
  `get_unsaved_scenes` exists only from 4.7 (an older Godot's open scenes may be unsaved), and an inspected resource
  counts as held; reload only a scene Godot has open and saved. A static function named after an Object virtual (`_set`)
  fails the whole script; `remove_child` clears owners outside the branch, so a move or undone remove sets them again.
  `PASSENGER_ADDON_TRACE` prints each scene act.
- **Android**: a framework given to `msbuild -restore` reaches the projects referenced, restoring a shared library for the app's platform alone (its desktop build then fails): `AndroidDevices.ListAsync` restores with none, then lists with it. .NET for Android turns an app's OutputType Exe into Library (`AndroidApplication` true, which runnability
  reads); its Debug host reads `files/.__override__/<abi>/environment`, where a Debug start puts the relay's variables
  through run-as and puts the build's link back after; `am set-debug-app` (kept only in the activity manager: clear only
  your own) keeps a long stop of the main thread from ending the app; the relay calls the DBI's `DllMain` itself, or
  `ICorDebug::Initialize` hangs; without the workload's platform (`platforms;android-37.0`) its device listing fails with
  XA5207. adb shell's exit status is the device command's own and its errors come apart from its output, so a put is judged by both, its staged files removed only once the status is taken (`AndroidApp.PutIn`, `DeviceLaunches.Unput`). A start Passenger couldn't end leaves its own environment file in place of fast deployment's link: the build's is the one beside what the assembly links point to (`AndroidApp.PutIn`). The installer is given its JDK folder (`AndroidFolders.Jdk`), never JAVA_HOME's, and `AndroidInstallJavaDependencies=false` where no JDK lacks; the workload's JDK installer, given no folder, puts it where the workload's search finds it again on macOS and Windows but has none on Linux. AndroidDeviceTests needs that platform, a JDK in `JAVA_HOME`, an AVD (booted `-no-window`; the tests name their device in every adb call, `ANDROID_SERIAL` first, through `MauiApp.Target` and `AndroidSerials.Of`)
  and the relays a build carries only after `just debug-relay android`.
- **Windows**: its watcher names a folder changed as a file in it is first read since it was written, so Local History walks only a folder that came (`FolderChanges.ComeOrGone`); a plain move over a file another program has open is refused however it shares it, so a written file is put in place through `AtomicFile.Move` (a rename with POSIX semantics, refused only by a holder sharing no deletion, a state change then landing as Passenger ends, `StateStore.LandWaiting`; a plain move where the file system has none, FAT or a share). A fresh file another program opens a moment after it is written refuses a replace over it and its deletion, so such a file is written once and its deletion never fails what was done. A folder a process works in can't be deleted, and MSBuild nodes start in their launcher's folder and
  outlive it, so hold a child whose descendants must end with it with `ChildProcesses.HoldFamily`; a write waits out a
  reader that shares no writes for up to 2 s, off the window's thread (`FileText.WhileHeldAsync`); closing a socket with
  unread input resets it, losing what was written (servers shut their side and drain first); the diagnostics library
  leaves a profiler pipe open after its listener goes (`ProfilingSession.CloseLeftListener`); a folder can't be renamed
  while any file under it is open, however it is shared, where a file opened sharing deletion can be (`DotnetMerge`
  moves what others may read file by file), so no watcher reads under a folder the IDE moves (`MovingFolders`); what holds a file is `FileHolders`; the shell's Recycle Bin delete (through `Trash`, told to show no UI) never says where it put an item, found by the `$I` record it wrote (`RecycleBin.Find`). NTFS gives a file made again under a name within 15 s the old file's creation time, so a creation time never tells a file is new.
- **macOS's Gatekeeper rejects a notarized, stapled app carrying another platform's Mach-O among its code** (an iOS
  simulator's relay in `Contents/MacOS`: "Unnotarized Developer ID") though the notary accepts it: what the app carries
  for others to load lives in the bundle's Resources, found through `CarriedFiles` (#1869).
- **macOS**: `hdiutil detach` of a mount point can unmount yet leave the disk attached while a process holds its device,
  the image's helper keeping the file locked (a convert then fails "Resource temporarily unavailable"): detach by the disk
  until `hdiutil info` lists the image no more (`package-mac.sh`, `AttachedImages.DetachAsync`, never by its mount point); hdiutil's helper checks the disk a mount point is on before it mounts, so an image on an external drive may be refused "Permission denied" where the startup disk is not (a disk image's own volume reads as internal, so no test reaches it); a disk whose device is held refuses every detach, forced too, and Parallels Desktop attaches each image a moment at a temporary mount. `diskutil image attach` (the update's, from macOS 26) opens an image another program holds, answers one already attached with exit 0 and its existing mount point, and says its errors as "Error: …" in the Mac's language. Avalonia takes the application's menu once, as setup ends and before any window, showing its own About where none is set: App sets the one menu in `Initialize`, windows only fill it (`MainWindow.FollowApplicationMenu`); each of its macOS menu exporters (a window's menu bar, the Dock's) refuses any NativeMenu after its first (AvaloniaUI/Avalonia#22287), so a menu is given its owner only through `NativeMenus`, then changed in its items. A `DispatcherTimer` or `Stopwatch` counts only time awake on macOS and Linux, so a wait of hours or days is measured on the wall clock (`MainWindow.UpdateClock`). An x64 Passenger under Rosetta loads MSBuild only from an x64 SDK (`DOTNET_ROOT_X64`,
  `/usr/local/share/dotnet/x64`), and MSBuildLocator finds its SDK by DOTNET_ROOT, so the host is given the chosen root;
  a zombie gives no process info (`DotnetProcesses.Runs` counts it gone); dbgshim and a starting runtime try a startup FIFO's open again only after 500 ms, so `StartupPipe` opens their read ends first, spinning, never yielding (a yielding thread is set aside 10 ms); `SystemFonts` lists the hidden
  `.AppleSystemUIFont` only once loaded and `TryGetGlyphTypeface` answers an unknown name with Helvetica (`WindowFonts`
  checks the face); Chrome waits for good on a keychain where HOME has none (`--use-mock-keychain`); a hardened-runtime
  program without `get-task-allow` (Godot's release build) can't be dumped, so its snapshot comes from its GC heap dump;
  a variadic libc call through P/Invoke (`fcntl`, `ioctl` with an argument) loses its variadic arguments on arm64;
  `poll` never says a named pipe's writer has gone (`select`); a Unix socket path holds 104 bytes; `Screen.Scaling` is 1
  on Retina, so a pixel size goes with `RenderScaling`, and Avalonia's `PointToScreen` is in points whatever its
  `PixelPoint` says; `codesign` takes a dotted folder under `Contents/MacOS` for a bundle (so the web servers live in
  Resources); TMPDIR goes through the /var link, so build or restore a test's project by its real path (a restore by /var writes an assets file with no projectReferences) (two spellings restored at
  once collide).
- **.NET's watcher on macOS passes over FSEvents' word that it dropped events** (dotnet/runtime#136577), which a stream
  read late gets under load, so `WatchedTree` reads macOS's events through a stream of Passenger's own (`SharedWatch`,
  a drop its overflow; fseventsd gives a process 512 streams and every program 1,024, so macOS's and Windows' watchers are shared, past 16 one over the deepest folder they share, `FolderEvents.Shared`, and Linux keeps an inotify watch a folder; a drop within `WatchedTree.DropReach` of a new record reads the folder again), and a folder is watched only through `WatchedTree`, never a bare `FileSystemWatcher` (#607, #609);
  a file watched alone (settings.json, vimrc) only through `WatchedFile` (WatcherRulesTests refuses either named
  elsewhere; a test deafens one through `Deaf`), each read again on its watcher's error and, through `LookAgain`, as a
  window comes in front (settings.json, vimrc, `ProjectTemplates.LookAgain`, the open folder's and Git's watchers through
  `MainWindow.AddLookingAgain`). FSEvents also falls minutes behind for every stream, saying nothing: `WatchLag`'s beat
  has the watchers look for themselves meanwhile, and the folder's watcher takes the IDE's own saves as they land.
- **FSEvents keeps a file's made flag on its later changes until fseventsd flushes its history** (tens of seconds apart),
  so a file written soon after it was made is said made again: only `WatchedTree.WrittenThoughMade` takes it as written
  (its record held it, a file now, nothing else of it in the batch, made before the watch began or handed over as come),
  and a renamed path standing there is moved in whatever its flags (`FolderEvents.Read`) (#2450).
- **macOS's "damaged" dialog** comes from reading or starting a Passenger.app whose seal no longer holds: a mounted disk
  image whose file was replaced (`just package-mac` ejects one first) or a bundle written into (#450). Tests never start
  a program inside an unsigned bundle, and a run's folder ends in `.noindex`, so Spotlight reads none of it.
- **Linux**: file systems tell letter case apart, so a test of another letter case skips there.
- **MSBuild**: on Windows it takes the SDK through DOTNET_ROOT's links as they stand (its packs the link folder's), where off Windows the locator resolves the link. Its locator takes DOTNET_ROOT's installation, then a process named dotnet, before DOTNET_HOST_PATH, and lists SDKs only of the first holding any: a helper loading another installation's MSBuild is given it as DOTNET_ROOT (`Dotnet.Apart`). A Remove glob (by its source an Include's or Update's too) is unescaped twice, an Exclude's or Import's
  once, and an escaped wildcard beside one written makes a whole glob a plain name fitting no file, one alone a wildcard only in an Exclude (`ItemPaths`); a build through another
  spelling of a project's path deletes what the first wrote (IncrementalClean; a shell or MSBuild takes an inherited PWD
  for its folder, #413, #537), and a reused node carries a project's earlier spelling and NuGet home into the next
  build. It keeps no idle node unless the process's nice value is 0.
- **A state folder inside the open folder** is heard by its watcher, which names paths canonically: whatever writes state on
  hearing a change passes over the state folder by its canonical path (`LocalHistory.Open`), or each write is heard and
  written again.
- **Local History's `changes.log` is shared by every Passenger on the same state**: a store takes in the others' lines
  under `Hold` before it keeps anything, and a change logged twice lists once; nothing is written to it without the hold, however long another holds it (`LocalHistory.HoldToChange`), as a line written beside a prune's rewrite is lost with the log it replaces.
- **.NET on iOS has no Unix sockets** (PlatformNotSupportedException), and `OperatingSystem.IsMacOS()` is false there: Darwin code takes `IsIOS()` too. simctl writes its own words only at its end unless `NSUnbufferedIO=YES`, and a killed `simctl launch --console` leaves its app running.
- **A variable taken out of a process's own environment goes through `OwnEnvironment.Set`**: on macOS and Linux
  `SetEnvironmentVariable` never changes the process's own, from which Porta.Pty forks the shell. Porta.Pty drops an
  empty value, so a removed variable (an outer tmux's or screen's too) is unset through `env -u`
  (`TerminalSession.Unsetting`), which on macOS loses `DYLD_*` (SIP), so those go under `TerminalSession.KeptPrefix` for
  sh to set again, never as env operands.
- **The carried schemas hold Passenger's patches** (`WebServers/schemas`, MSBuild's xsd), listed in the notices and each
  file's `$comment`: a fresh upstream copy loses them (CarriedSchemasTests checks defaults).
- **The terminal reuses a line** once it leaves the screen and a full scrollback: nothing keeps a `TerminalLine` past
  its line number, which a reflow changes; cells are written only through `TerminalLine.Writing()`. A pseudo-terminal's last close on macOS waits at most 0.6 s for its output to be read, then drops it, so a program
  there never runs before its reader reads (`IPseudoTerminal.LetRun`); posix_spawn opens a session leader's terminal
  before its session (dash's redirection takes it, zsh's doesn't), and Darwin's waitid tells of a held program as ended.
  A pseudo-terminal's close on macOS waits for
  a write in flight, and an exiting session leader waits for its output to be read, about 0.6 s, then drops it and hangs the terminal up
  (Linux once nothing holds it): `TerminalSession` reads to the end and closes off the window's thread, a run's end waiting
  for the read's end where poll says hung up (`TerminalSession.HungUp`), the quiet guess only where the terminal stays open. macOS's bash 3.2 sometimes prints "child setpgid (N to N): Operation not
  permitted", so a test reading a shell's lines allows others between them.
- **ConPTY** (Porta.Pty's OpenConsole and Windows' own) passes a program's kitty keyboard requests out and CSI u keys in
  as written, but gives a VT-input program a win32-input-mode key (`?9001h`) as xterm's bytes, Shift+Enter a bare `\r`:
  a key's modifiers reach a program by the kitty protocol (`TerminalKeys`).
- **Avalonia 12's lists** re-attach, and so re-style, every recycled container and never reuse a `DataTemplate`'s
  content: rows go through `ReusedRows`, made once with their containers (UiRulesTests).
- **Avalonia's Button lets go of its press when it greys**, and a headless `MouseUp` runs queued work before the release:
  a list listed again greys nothing its choice enables until the choice is taken again (`BranchesPanel.listing`).
- **Avalonia stamps headless input with when it is handled**, and its velocity tracker takes a move more than 40 ms after the last, or a release 40 ms after it, for a finger at rest: a test's touch fling goes through `Ui.Fling`, stamped a frame apart with no frame between. The inspector of Passenger's own windows answers on its UI thread's current dispatcher, as each headless test makes a new one.
- **Avalonia's headless `KeyTextInput` and `KeyPress` run the window's queued work before the key**, so a count taken around one includes what came due before it: count from the key's change.
- **Avalonia 12.1 counts a run of clicks per button**: a press of another button starts a new run (`ClickCount` 1); a
  control with no background is no pointer target.
- **Windows makes a layered child window only for a program whose manifest names Windows 8 or later** (refusing it with error 0 otherwise), so every program hosting the editor carries `src/Passenger.App/app.manifest`, the tests included.
- **Avalonia 12 has no text pattern for a screen reader**, so Passenger bridges each system over Avalonia internals, held by tests: on Windows the peer is Avalonia's internal `InteropAutomationPeer` over Passenger's child window (`UiaTextWindow`), whose element names its neighbours through Avalonia's internal `AutomationNode.GetOrCreate` (or UIA lists the window again under the top level), owns SetFocus and hands WM_SETFOCUS back (or UIA gives the child window the keys), and an exception out of OnCreateAutomationPeer ends Passenger (UiaTextTests); on macOS libAvaloniaNative's `AvnAccessibilityElement`, `initWithPeer:`, `raisePropertyChanged:` and `ValueProvider_Value` = 5 (MacTextElementsTests), whose element calls super for `accessibilityIsAttributeSettable:`, which NSAccessibilityElement lacks, so a test never sends the legacy name-based AX selectors. With the screen locked the accessibility API shows an app's windows as the application, so an AX probe needs an unlocked screen.
- **Avalonia 12's ListBox takes Enter and Space before a bubbling `KeyDown`** on the list: a list's keys and double click go only through `ListKeys.Act` (`ListActs`, its `Enter` where a stray double click must not do it; `TreeKeys.Attach` for a tree), held by UiRulesTests.
- **Avalonia 12's ListBox re-points its keys' row by the chosen row's new index before moving rows**, so a focused row
  loses the keys when rows come above it, and moves a Shift range's anchor only with its first chosen row: every tree
  goes through `TreeKeys.Attach`.
- **DuckDB.NET keeps one database instance per data source for the process, in its first open's configuration** (read-only or not, its settings): a connection opened after another to the same file takes the first's.
- **A record compared by value whose list member is a new list each read is never equal**: compare its list by value (`FoundString`), or a view keyed by it rebuilds at every read.
- **`HashCode` is seeded anew in each process**: a table placed by it meets two keys in some runs only, so a cache of one place a hash thrashes there (`SharedNames` keeps two).
- **`GC.GetAllocatedBytesForCurrentThread` counts the unused rest of a thread's allocation context** when a background
  collection's mark ends, up to 8 KB never allocated, so the unit tests run every collection blocking (#1355).
- **`ArrayPool.Shared` loses a thread's arrays at a Gen 2 once load reaches 81% of memory**, so a `Rent` on a path held
  to 0 bytes can allocate: such a path keeps a per-thread array (`FuzzyMatch`), a conversation its own message buffers
  (`ContiguousReader`).
- **`FormattedText` lays its lines out again at every draw**: text drawn frame after frame is kept as a `TextLayout` or
  `TextLine` until what it says or its width changes. Avalonia's text formatter returns the pooled arrays of runs it
  shapes together only when finalized, so runs of one line are taken from two copies of its text in turn.
- **Avalonia 12.2's TextBlock breaks a word wider than its line inside it**, under WrapWithOverflow a paragraph's last
  (its text source's end-of-paragraph run): words a person reads wrap only as `WrappingWords` (UiRulesTests).
- **Avalonia's font fallback sweeps every loaded font in name order before asking the platform** (AvaloniaUI#22464), and
  never calls a `FontCollectionBase`'s own `TryMatchCharacter`: `FallbackFonts` is an `IFontCollection`. Apple's fonts
  shape by `morx`, which `CanShapeScript` doesn't count.
- **SkiaSharp and HarfBuzzSharp are taken newer than Avalonia names** (Passenger.App and Passenger.MauiPreview reference
  both and the Linux natives; the tests' Avalonia apps keep Avalonia's, `tests/AvaloniaGraphs/Avalonia12`): a move checks
  that every member Avalonia.Skia, Avalonia.HarfBuzz and Avalonia.Controls.Maui call still resolves. Svg.Skia's `SKSvg`
  disposes its picture, so a picture is never let go while a frame may still draw it.
- **HarfBuzz applies a font's 'trak' itself** where the face has `STAT` too, at 12 pt whatever the size (Avalonia gives it none), a lone track too; macOS, by name, applies only a `STAT` face's normal track at the size (harfbuzz/harfbuzz#6671): each face `FallbackFonts` gives has HarfBuzz's tracking taken off its advances (`FaceTracking.Set`, the hook `FallbackFonts.Install` takes), and the window's letter spacing is the normal track alone (`FaceTracking.SpacingAt`). Avalonia 12 lets no app implement its text shaper (`ITextShaperImpl` is not client-implementable).
- **Avalonia's Skia context of a bitmap above 96 DPI** reads its transform back with the DPI in it once a clip or layer
  is popped (AvaloniaUI#20693), so a transform pushed after (every text run's) is scaled twice: an immediate drawing at a
  scale goes into a 96-DPI bitmap under a scale transform (`Pictures.Take`).
- **Avalonia renders a visual again when its Bounds, ZIndex or RenderTransform change**, and on `InvalidateArrange`:
  retained content moves through its parent layer. Two visuals invalidated in one frame draw again all that lies between
  them: invalidate only what changed (`CodeEditor.RefreshStripe`), and what follows a key far from its row (the status bar's caret words) a frame later (`FrameApart`).
- **EventPipe from a program's start**: .NET 10's LoggingEventSource misreads its `FilterSpecs`, so a category takes no
  `:Level` there (`LiveRequests.LogsSpec`). Its sampler takes a thread only where it can stop it, so a test program's
  method that must own its samples spins in a loop that calls nothing. A program the debugger holds answers no session's
  start or stop and gives no heap, so the profiler refuses it (`Refusals.PausedInDebugger`). A session enabling a managed
  EventSource as a program before .NET 11 RC starts hangs it for good (dotnet/runtime#119014): every live session starts
  through `SessionStarts`, which waits out `ProgramStarts`. .NET 11 answers a session's start before it turns the session on: one that must hear a program from its start goes through `SessionStarts.OnAsync`, and on Windows a stop whose stream nobody reads holds the port's other requests (`SessionStarts.NoProviderAsync` reads it).
- **A runtime's events heard in-process**: an `EventListener`'s session holds 10 MB and drops what overflows unsaid, and
  the GC keyword at Verbose bursts at every collection, so a test that must hear every event opens a session of its own,
  sized and filtered by event id, and fails on TraceEvent's `EventsLost` (`FlingTests`). TraceEvent holds a thread's last
  events of a flush until a later one the runtime marks oldest comes: a wait on the last event makes one on a new thread.

## Tests

Tests drive the IDE whole, headless (`tests/Passenger.Tests`, xunit v3 on Avalonia's headless platform with real Skia):
a window or an editor, real keys by Rider's macOS keymap (`EditorRig`), typing, clicks, files on disk. Pure logic (no
window, process, network or clock; a temporary folder only where it is about paths) is unit tested in
`tests/Passenger.UnitTests`, each test milliseconds and the same every run, seeded where random; an end-to-end test that
checks only such logic gives way to unit tests. A test's name says what holds; its failure message names the
consequence.

**Tests must earn their place** (#2095): a new
check joins a flow as a step (`Flow`: steps in turn sharing one window, ended by the first failure or skip, so a step
skipping on a system goes with steps needing the same; a step dispatching into the headless session deadlocks in an
[AvaloniaFact] flow) or a table as a row (`Cases`: a few rows, each the surest catch of its rule's regression).
Differential tests hold a port to the program it follows over seeded random inputs, a difference shrunk and named with
its seed: `VimTests`, `GitDifferentialTests`, `GodotDifferentialTests`, `MauiExpressionsDifferentialTests`,
`MSBuildItemsTests`, `StepMatcherReqnrollTests` and `StepConversionsTests`.

**The gate** (`[Gate]`, and every unit test) blocks CI and a release: a test enters it only with a clean record on CI on
all three systems, no measured time or allocation bound and no container, real-Aspire or Node.js need, guarding a core
flow; one that fails there for a test's reason leaves it until rewritten. Every other test is in the report lane, whose
failures never fail a run but each become a `ci-report` issue. `BannedSymbols.txt` bans driving internals directly (the
terminal's emulator, a hand-started Roslyn or profiling session, a lone `TextDocument`, `LineDiff`, `CommitGraph`,
`Snippet.Parse`; `Rig.cs` excepted), raising Click events (`Ui.Click` instead), fixed sleeps (`Thread.Sleep`,
`Task.Delay`, `Screenshot.Pump`) outside `Waiting` and `Ui`, and the process's heap total (`GC.GetTotalMemory`, which
counts what classes beside let go of: what an object keeps is `HeldBytes.Of` it), and `Process.Kill` (a process the test
started ends through `ChildProcesses.Kill`, one found by its id through `OwnProcess`, taken while it is known to be the
test's own: a dead program's id may be another's). The long random editing session checks
every key against a string model, soft wrap too: keep it passing, never narrow it. Performance is held by what the UI
thread allocates in a small case against a large one, never by a time (attach the profiler to the test process to see
its time, `ProfilingSession.AttachAsync(Environment.ProcessId, …)`). Tests that press thousands of keys draw a small
window (a headless frame is GC pressure); a measure of a key's bytes collects first (LongTextTests).

**Waits (#237).** A test waits for what it checks, however slow the machine. `Ui.Settle` (and `Press`, `Landed`,
`WaitFor` on it) waits until the IDE is quiet: `BackgroundWork` landed, nothing in `InFlight` but Roslyn's held
workspace pull, due timers fired, the last layout drawn. Not waited for: a running program, the state store's 0.5 s
write delay (flush to read a state file), templates read ahead, the watcher's delay (wait for its `Changed`). Words
describing the window as a wait gave up are a `Func<string>`; a unit test waits with the test's token alone, never a time of its own (WaitLimitsTests). Wait with `Ui.WaitFor`, `Ui.PumpUntil` (the loop run, not
settled), or `Waiting.Until`/`Within` off the UI thread; read a task's answer once it ended (`Ui.Await`, `Landed(task,
what)`; `Ui.Idle` only where the window must run nothing); start a test's own work through `Waiting.Apart`; time that
must pass is `Ui.Hold(time, why)`, `Ui.Stall` or `Waiting.For`. Every limit is a `Deadline` (its clock stops while the
machine sleeps), never the wall clock, of a developer machine's time scaled by `TestRun.TimeScale`
(`PASSENGER_TEST_TIME_SCALE`; CI 2 on macOS, 2.5 on Windows, 2 on Linux); the IDE's own waits scale by
`PASSENGER_WAIT_SCALE`. A timed wait the window's thread runs ends with what it waits on (a game's or a program's end),
or it runs out once its test's dispatcher stopped and fails a later test as it is collected. `FLAKES.md` records each
CI failure's cause.

**Isolation.** A run keeps to its own folder (`TestRun`): state, logs, sockets, test folders, shells' history, an empty
Git configuration (no ssh-agent; its own GnuPG home and keys), NuGet's home on macOS and Linux, MSBuild's node salt,
container labels, user secrets, dotnet new's templates, Aspire's HOME and CLI, Godot's user folders
(`PASSENGER_GODOT_HOME`); `PersonsGodot` fails a run that writes the person's Godot folders. Its themes come from the tests' copy (`PASSENGER_THEMES`). It never reaches nuget.org
(local feeds, the run folder's feedless nuget.config `TestRun.Feedless`, the restore-only `tests/*Graphs`, which name
every package their test apps resolve, at its version: a CI cache restored by key prefix hides one missing), GitHub
(`PASSENGER_RELEASES` dead), Open VSX (`PASSENGER_OPEN_VSX` dead), registries (`PASSENGER_BUILDKIT_CHECKS=off`), Docker Hub, symbol servers (`PASSENGER_SYMBOLS=none`), Discord, the
person's Passenger (`PASSENGER_START=headless`), or a host a browser asks of its own accord (`PASSENGER_BROWSER_PROXY`).
It shortens `PASSENGER_EVAL_TIMEOUT_MS`, `PASSENGER_WATCH_LATER_MS` (3 s each), `PASSENGER_MCP_PROGRESS_MS` and
`PASSENGER_REGEX_TIMEOUT_MS` (1 s each), and `PASSENGER_TYPING_PAUSE_MS` to 100 ms; a test holding a server to not answering sets that server's limits, never the
run's. After each window test its windows close and what they started is waited out (`TestsLeaveNothingBehind`); each
takes its own dispatcher (`UiThread.Own`). A plain `[Fact]` using `HeadlessUnitTestSession.Dispatch` must not end on the
session's thread (`await Task.Yield()` before throwing). `just test` keeps the Mac awake for its run.

**Collections and shared projects** (`Collections.cs`). Window tests run one at a time on the session's thread; beside
them only `DebugSession.Collection` and `Beside` classes (no window, nothing shared changed, nothing held to a time). A
class with a test held to a time, that debugs through the window, or that counts every thread's allocations
(`GC.GetTotalAllocatedBytes`: a Beside class's are counted as its own), is `[Collection(Alone.Name)]`, run last alone (CollectionRulesTests), as is a unit test class unloading a load context, which empties the runtime's cast cache for the next thread to rebuild. A
class sharing one project derives from `SharedProject` (one warm server; a new file through `project.Write`, which ends
the server unless `loadsAgain`; `PrepareAsync(restore: false)` where nothing reads a restore, `byRealPath: true` where
projects name each other by real path). xunit v3 calls only `DisposeAsync` on a class with both. `RestoredFolders` hands
a later test the folder the first taker's `write` made: every test of a class writes the same. A test asking nothing of
C# opens without the language server (`languageServer: false`).

**Runs.** `just test` deals the classes outside Alone to N processes by `TestTimes.json`, then the Alone classes; CI
deals each system's gate to two shards and its report lane to five, two of them in the gate's jobs once their tests end
(test.yml); a report class marked `[SameOnEverySystem]` runs on Linux alone. Blame stops a test after test-shards.py's
`HANG` (10 min): a flow ends well within it, and a test of minutes begins `Limits.BeginHang`, so its waits fail first,
naming themselves. Tests hold to no time budget (the owner's choice): a class taking far longer than its work needs is a
bug, never held to a limit. A test needing an MSBuild node waits for `Processes.MSBuildNodesCounted` or skips saying
why. The VMs: Windows on Arm `~/Documents/passenger-vm/vm-test.sh NAME FILTER` (no Node.js; it can't see dot folders),
Ubuntu 26.04 ARM64 `vm-test-linux.sh NAME FILTER`.

**Helpers** (`Ui`, `Waiting`, `TestProjects`, `TestFolders`, `McpRig`, `Docker`, `ReqnrollProjects`): a click is `Ui.Click` (a real press on
a control shown, enabled and hit); a chord one `Ui.Press(window, "control M , control S")` (its first key forgotten
after 2 s); multi-line edits `Typing.Replace` (`KeyTextInput` drops `\n`); a server's request or answer held
`LanguageServer.HoldNext`/`HoldNextAnswer` (the next answer to come, whatever request it answers), a container run's `up` `BuildRunController.HoldNextUp`; a log the IDE may be
writing `Ui.Shared`; a typing pause held open `Debounce.HoldOpen`, the server's word that its diagnostics changed `CSharpService.HoldRefreshes`. A terminal test points at a line, acts on the screen or types its next command once the shell's prompt is below
it (`WaitForPromptBelow`; a command typed ahead is echoed, then drawn again a row lower with the prompt): cmd's prompt comes in a later ConPTY frame and scrolls a full screen. A dialog is held to `DialogButtonsTests.Check`, the window to UiRulesTests. A test never assumes a setting's value: a diff is found, read and keyed through `OpenDiffs` wherever Settings opens it, `OpenDiffsIn` set only where the setting or the diff's window is the subject. A drag whose drawing a test checks goes through `Ui.DragDrawn`: `Ui.Drag` and a screenshot's `--drag` draw no frame between moves. A helper that runs a
program waits on the UI thread with its loop running; a fixture or windowless test awaits its `…Async` form. A stand-in
leaves files a target writes as it found them (a new one makes MSBuild skip the target). A stand-in's record a test reads while Passenger may run it again is written beside and moved into place (`McpTests.EnvironmentGitAsync`), never `> file`. A headless click runs queued
work and draws after itself, so a status during a click is read from what it showed throughout; a count of a key's
frames sets aside the caret's blinks.

**What a test needs, or skips saying why without:** a Linux container engine (label everything with `Docker.RunLabel`,
remove dead runs' leftovers, never prune or start or stop Docker Desktop, pull nothing large: a test needing an image
the engine lacks names it and skips), Node.js (web languages), Postgres's image, `PassengerAspireRuntime=true` (real
AppHosts, about 900 MB), Windows (WPF's preview and inspector, data breakpoints on x64). A new SDK fails WpfXamlTests
naming the `WindowsDesktopRefVersion` to pin.

**Debuggees** (`tests/Debuggees`): tests find their lines by code (`Debuggees.Line`), so changing a line's code means
changing the tests that name it (a breakpoint binds the statement that starts first on its line, inside a lambda only
where the line starts in one: give the lambda's column). `SelfDebuggingTests` finds its breakpoint by the code `Refuse(why,
RefusalPlace(action));` in MainWindow.Actions.cs. `StartHold` holds a launched program at its start;
`PASSENGER_ENGINE_LOG=FILE` keeps the engine's log. A thread a debuggee starts just before a stop can hold that stop's
evaluations: stop once it has run a round (#599). An evaluation past its time logs `WhereThreadsStand`, and a test of
one passes `mayStand`.

**MCP tests** are agents on the SDK's own client over `McpRig` (`McpTests` and per-area classes on `--mcp`,
`McpWindowTests` and `McpAttachTests` through `--mcp-attach`); each checks a tool's answer, leaving the window's steps
to the window's tests.

## Code style

- C#: four spaces, file-scoped namespaces, braces on every block, explicit types over `var`, accessibility always
  written; the build fails on each (IDE0161, IDE0011, IDE0008, IDE0040).
- A comment speaks only of what it sits on, never how something else works, and says why, never what the next lines do.
  A file's or type's comment is at most 10 lines, a member's 5, and one inside a body 1 line, there only for a reason
  the code can't show (`just comments`).
- Code is written once: a run Find Code Clones finds again elsewhere (`CodeClonesRulesTests`, 80 tokens)
  is made one, or a copy's member says in its documentation why they are kept apart.
- XAML: four spaces; one style per selector in `Theme/Shell.axaml`, restyling Fluent's states on its
  `PART_ContentPresenter`. Shell.axaml's base styles give every Button, TextBox, ComboBox, NumericUpDown, CheckBox and
  MenuItem its look (`Passenger.ControlHeight`; radii only Tokens.axaml's `Passenger.*Radius`); a class
  style says only how it differs, and code names a class from `StyleClasses`, never as text or as a marker no style
  takes (UiRulesTests). A style on a template part Fluent sets under a property trigger (`^[AllowAutoHide=True]`) needs
  a trigger of its own, or it ranks below Fluent's.
- A visual inconsistency is fixed once, in a shared place (a token, a base style, a helper), never per control:
  Passenger's own consistency settles a design question. The shared pieces: `DialogFooter` (`Of`, `Listed`, `Answers`,
  `Bar`, `Page`, `Default`, `Cancel`, `OkCancel`, `Headed`, `Popup`) in a `Border.footerBar`; a dialog of a fixed size `DialogWidths.Fix`; `Border.framed`;
  `Passenger.Separator`, `Passenger.Divider`; `MenuChoice` (`Holding`); `ListMenus` (every menu's items; `PlaceForKeys`); `ToolTabs.Strip` (a window's tabs; one with its state `Stated`); `Segments`;
  `PopupFrame` (`Framed`; `Scrolled`, a card's scroller as it gives way in height, its words clear of the bar); `TypeRamp` (every size words take); a popup placed through `PopupPlacement.Place` (laid out first), a card beside a list narrowed by `InfoCard.Within`; `ListRow.Height` (24); `TextBlock.emptyText`, `EmptyState`;
  `ToolButtons.Of`/`Toggle` (never focusable; an icon in a colour of its own `Coloured`; work waiting for it `Waits`), `Tip` (an icon's tip and its accessible name), `Grey` (greyed, its tip saying why); `ColumnTitles.Of`/`Row`/`Ruled` (a fixed column widened to its title in any language `Fitting`; a table edited in place an `EditableTable`, a row's × `EditableTable.Remover`, a Settings list a person takes names off a `ListTable`; every list of frames `FrameRow.View`); a form's label rows `FormRows` (`Of`, `Scope`; a `BrowseRow`'s field is the one named); `ToolBars.OverEditor`; `Banner` (a window's banner wrapping through `Banner.Wraps`, its one Hide `MainWindow.HideLink`, kept for every window); `CheckRows`;
  `MutedText`; `ListKeys.Move`, `ListKeys.Act`; every tool window's filter `ListFilter.Over` (Down, Enter, Escape and typing on its list one way, its empty state when nothing fits) in `ToolBars.Filter`/`Flow`; a tree's indent `ListRow.Indent`, a detail beside a name `ListRow.BesideText`, a code symbol's kind `SymbolBadge`; `Plural.Of`/`Listed`/`Either` (a choice); `Tags` (a tag, a kind's badge, initials), `FilterChip`, `Border.box`;
  `RunRows`; `ShrinkingRow.KeepsWidth` (a row's version and tags kept whole, its name cut first), a row's parts side by side a `ShrinkingRow`, never a horizontal StackPanel (UiRulesTests); `ChangedFileRow` (`Show` of a `FileChange`, every list of changed files), a revision's files `ChangedFileList`; `ChosenMark` (`Rows`, `Choices`, `Template`, `Hold`: a chosen row, tab, stripe button, segment or on toolbar toggle shows the mark beside its ground, never its ground alone); `DetailsTables`; `MergedLog` (`OutputView.Find`); `ZoomedPicture`, its zoom bar and keys `ZoomBar` (`IZoomed`) for every zoomed view; a drag's start `DragGesture.Drags`; a Find-key filter renamed only through `SearchBox.Rename`; a fold's placeholder `FoldPlaceholder`; a list's summary at its top `MutedText.Summary`, never a line at a pane's foot repeating the status bar; an editor tab's grid `TablePage`; a kind's mark in the Timeline's rows and lanes `DebugView.KindMark`; `ElementOutline` (a designer's chosen element), `DesignEdge` (its picture's edge); `ToolWindow.ExpandAll`/`CollapseAll`;
  `SearchBox` (every search field); `FilterMenu` (a list's Sort and Filter, placed in its search); `DropDownSearch` (every ComboBox's search, never per control); `FormDropDown` (a form's, at most `Passenger.DropDownWidth`); `MenuTrimming` (a menu item's words; a menu at most `Passenger.MenuWidth`); `CopyButton`; `ToolFlow` (it and `ShrinkingRow` measure a part again only through `RoomGiven`); `PaneSplit` (a tool window's two panes and an editor's own pane, `EditorGroup.Side`; a pane's least height `FirstLeastHigh`/`SecondLeastHigh`, the person's drag standing); `ToolColumn`; `ControlThemes.axaml`; `FocusRing`; `AppIcon`;
  `ReusedRows` (`Use`, `Showing`; `Resource` lets go of the binding it made); `RowIcon` and `RowGlyphs`, drawn as `PathIcon` draws for a fraction of its cost,
  never `PathIcon` (UiRulesTests). A row hears its item only while shown (`ReusedRows.Showing`).
- `MainWindow.SmallestWidth` is 640: the layout works at half a 1366-wide screen, its least size that times the display
  scale (`IdeWindow.HoldAtLeast`); every window is an `IdeWindow`, which fits its owner's screen as it shows and as it is
  rescaled (`IdeWindow.Rescaled`).
