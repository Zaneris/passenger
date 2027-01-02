# The App

What the window, its actions, its state and its words keep to.

- **No Avalonia Accelerate** (TreeDataGrid, DevTools: `DeveloperTools.TakeOut`); Avalonia.Controls.WebView, MIT, is
  allowed (#1078).
- **Words a person reads come from resources**: a `.resx` beside its home class makes them `Words` (`.Shown` for the
  person, `.English` for agents, logs and comparisons; PSG0012–PSG0017, another program's words passing only where
  `[VerbatimWords(why)]` marks the place); a control's or tip's through `ShownWords`/`TrimmedTip`, a view making its
  own words following the language through `ShownWords.Follow`, never `UiLanguage.Changed` (LiveChangesTests), kept in
  state `KeptWords`, a console's own line `OutputView.Say`; a failure a `RefusedException` or `IWordedFailure` (.NET's
  own through `SystemFailures.Of`, never its `.Message`); words crossing a process are keyed (`DapMessage`, the
  extension's `Wording`, `InContainer.LineOf`, `DesignerSays`, `InspectorSays`); a place in the window `PlacePath.Of`;
  a number, while, size or moment `Numbers.Words`, `Durations.Words`, `Sizes.Words`, `Moments.Words`; an enum's name
  `Words.Named`, code `Words.Code`; a list sorted by `Collation.Shown`, searched through `WordsMatch`, a filter's typed words by `TypedWords` alone, Settings by everyday
  words through `WordSearch` (a row's `…Words` hold them, in each language its own). A generated
  words method takes its arguments in the English's order, so a call passes them by name; an ICU message writes a
  literal apostrophe beside a brace as `''`.
- **Writes go one way.** Every write first passes `EditorArea.ClearAsync` (what the person's Godot or Unity editor holds
  unsaved). A workspace file: `FileText.Save`; a file the IDE makes `SaveNew`/`SaveNewOnly`/`SaveOver`; one the window
  changes itself `MainWindow.ChangeFileAsync`, an export `MainWindow.ExportAsync`; a file landed byte for byte
  `LandedFiles`; one handed to git for a call `CommitFile`, never `GetTempFileName`; any other whole file
  `AtomicFile.Write`, one put in another's place `AtomicFile.Move`, never `File.Move(…, overwrite: true)` (PSG0009); a
  state file only the person may read `OwnFiles`, a file in a store of secrets the person's alone (`SecretStores`); An
  open project, solution, nuget.config or props file is saved before Passenger writes it and loaded after
  (`SaveBeforeWriting`). Server edits pass `LineEndings.Fit` then `Indentation.Fit`.
- **A change of several files, or a move, is one command of global undo** (`EditorArea.Commands.Record`;
  `RecordWrites` for one that waits between writes): moves through `Recording.Move`, never a bare
  `EditorArea.MoveFile`; a delete kept by its move to the Trash (`Recording.Deleted`, `Trash.MoveAsync`/`PutBackAsync`
  across drives), never its bytes, and Git's files no commit has through `VcsController.MoveToTrash`, never deleted in
  Vcs; a copy `Recording.CopiedAsync`, a paste `MainWindow.PutAsync` (`Recording.PutBackAsync`); a closed file
  `Recording.Change`; a file opened for the change alone lent with `EditorArea.Lend(path, goes: true)`. The window
  follows only what a change made, moved or deleted (`ProjectSession.CameOrWent`), never a re-read of the folder; a
  change that may make or delete a file runs in `AssistContext.ChangeFilesAsync`.
- **Saves land in order.** A save Windows refuses while another program holds the file lands in the background
  (`FileText.Landed`); what hands files to another program (a build, Git, a restore, an agent) waits for it
  (`SaveAllLandedAsync`), and for what a save has the IDE make (`EditorArea.MakesOnSave`); a change writing closed files is done once its writes landed (`WorkspaceEdits.LandedAsync`).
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
  `PassengerFolder`, a member that is a path marked `[KeptPath]` and written from the top through `KeptPaths`, one by a project's path carried as it moves by `ProjectSession.CarryChoices`, any other text as typed, KeptPathRulesTests), written only by a window on the person's own state
  (`StateStore.KeepsInFoldersAt`), made and moved into only by one the person sees (`StateStore.MovesIntoFoldersAt`), as it opens trusted or is
  trusted open (`StateStore.PlaceAsync`), each document joined by its own `IStateDocument.Joined`, never passed over;
  consent, secrets, caches and what a program made stay in the state folder (`RunSecretsState`, `DatabaseState.Split`,
  `EndpointDocuments`; the Commit window's holds wherever `ProjectState.CommitOf` says). Every new setting is
  classified in `AppSettings.ByRepository` or `NotByRepository`, one saying what Passenger keeps, sends or fetches
  declared `[KeepsOrSends]`; a repository's are read only through `RepositorySettings` (after .editorconfig, before
  the person's) and let go by `MainWindow.LetGoOfRepository`, an action changing one named by its `IdeAction.Sets`, which
  greys it where the repository sets it; team files only through `TeamFiles.Of`. On a Settings
  row a refusal is `OptionRow.Refusal`, its label's level `OptionRow.FirstLine`, Restore Defaults through
  `SettingMembers`.
- **What is typed in place and not entered** (a form's item, a table's cell) is made before the person's next action, a
  tab's close and the window's, through `MainWindow.TakeTyped` alone, never for an agent.
- **Which project, and what a list went without, are answered once.** An action taking a project from where the person
  is asks `MainWindow.ProjectsMeant` (the Explorer's rows while it has the keys, else the file shown's) and names it by
  `Naming`; words naming a project alone take `ProjectModel.Shown` or `ProjectSession.ProjectShown`, never its bare
  name; one unloaded is said by `ProjectSession.WhyNotLoaded`; an agent's name is `AgentProjects.Named`; a list that
  couldn't see every project says `ProjectLeftOut.Without`.
- **Every action is an `IdeAction`** in the window's `ActionRegistry` (ids and keymaps in `AppActions.cs`): keys,
  menus, Find Action, context menus and MCP's `ide_action` all run it. `WhyNot` greys it with why, in `Refusals`'
  words (RefusalsTests fails a copy); titles come from the registry, one that asks more ending in "…", a menu item's
  keys only through `ActionRegistry.ShowKeys`; a menu opened from the keys only through `MenuKeys.Open`, Avalonia's
  own menu keys staying taken from the platform (`MenuKeys.TakeFrom`), as it closes a menu when they are let go; an
  action's file is `ActionContext.File`, a tab of no file `ActionContext.Shown`, a tool window's context
  `MainWindow.ToolContext`. What acts on the code at the caret greys by `ActionContext.WhyNotOnCode`, so with the keys on a
  row it never reaches the code behind (#3804): a list's rows take the editor's actions by `ListKeys.Edits` (Copy what
  `ListActs.Copied` says a row names), another control its own by `ITakesEdits`, Rename by `ToolWindow.Renames`; in a list of a symbol's, Rename, Safe Delete, Move, Change Signature and Find Usages act on that symbol (`ToolWindow.Symbol`). Work that takes a while holds a `Working` (`ActionWork.Begin`), saying each stage,
  honouring `Stopping`, and tells what it came to (`Working.Tell`). Toolbar buttons bind with `ActionButtons.Bind`, a
  tool button greying through `ActionButtons.Greys` (UiRulesTests); the open folder is named by
  `MainWindow.FolderNamed`. Run, Debug, Profile and the gutter grey by one refusal,
  `RunConfigurations.ChosenWhyNotHere`.
- **One way out to the system:** a browser only through `MainWindow.Browse`, a problem report
  `MainWindow.ReportProblem` (masked by `ReportPrivacy`), the file manager `ShowInFileManager`, the system's panel for
  a folder or file `Pickers`, the clipboard `ClipboardText`.
- **Shortcuts follow Rider's** Visual Studio (Windows) or Visual Studio OSX (macOS) keymap, and its VS Code and
  IntelliJ (`$default`, `Mac OS X 10.5+`) keymaps for those presets, resolved as IntelliJ does; a keypad key Rider
  binds beside a main key is bound too; a key IntelliJ gives two actions by place goes to one (`AppActions.KeysIn`).
  A key one place takes for itself whatever it runs elsewhere is `Keymap.InPlace`'s (a diff's F7). Mouse gestures take Rider's notation (`Keymap.Bind`); an editor asks its window's keymap and names no IDE action.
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
  `HeadlessPlatform` (UiRulesTests); what a folder shows first where it kept no tab is one file, chosen by `FirstFiles`
  and opened by `MainWindow.ShowFirst` or `ShowMain`; the system's request to end (SIGTERM) is taken only through
  `SystemEnd`, whose
  `Asked` means nothing is asked; a Linux display is taken by `NoDisplay`, never by unsetting `WAYLAND_DISPLAY`.
  Anything new on the toolbar goes inside `ToolbarStart` or `ToolbarEnd`, or Windows takes a press for the caption's,
  and into the toolbar's row (`MainWindow.FillTools`); what comes and goes with a run stands in a `PassingTool`, so
  nothing before it moves; what a button that starts, ends or holds a program shows and says is a `ProgramButton`, on the
  toolbar given through `ActionButtons.Shows`, so a press never does another thing than it showed as it began. The `passenger-ide` command is `PassengerCommand` (on Windows in `bin\`, never inside `current\`).
  The code a build writes is `BuiltProject.Made`, never a walk of `obj`; an inspected app is waited for through
  `Looking`, never a fixed sleep. A window tells the person only through its `Announcer` (live words a `LiveText`;
  what changes by itself `TellOnceStood`, a list open at the code `ListHearing`, a list's choice moved from its field
  `ListKeys.ChosenSaid`; a dialog has its own), what takes the keys, a press or a choice has a name (`HeardFaults`), a
  field's its `FormRows.Label`, a row's box is said by `RowPeer.Ticks`, a control drawing its own text through
  `AccessibleTextPeer`, a peer's change through `PeerChanges.Tell`; every tree is a `TreeList` taken by
  `TreeKeys.Attach`; a row that matters stays in sight as its view shrinks by `HeldInSight` (a list's by
  `ChosenInSight`), and a tree on the rows it shows as others come or go above (`TreeList`); what says a theme's
  default follows `Themes.FollowDefaults`; motion, contrast and screen readers are read only through `SystemMotion`,
  `SystemContrast` and `ScreenReaders`, the system's dark or light stood in for by `SystemTheme` alone; the person is called only through `MainWindow.CallPerson`; a question
  Passenger asks of its own accord goes only through `UnpromptedQuestion`, one at a time, in a `QuestionPlace` over
  what it is about. A recent one's menu is `RecentMenu.Of`, a filter's opened rows `FilterOpenings`, a menu row of a
  name and a muted detail `MenuChoice.Detailed`.
- **The rest.** `Packages` is every package change's one path, one command of Undo and one Local History set over its
  own files (`LocalHistory.Over`, never `During`); a version that is a framework's own `FrameworkVersions`, never a
  condition read as text; `CentralWrites` under central package management, never dotnet add
  package; the versions a project is offered `OfferedVersions`, never a prerelease flag of one's own; a package a
  project is pinned to moves by its central version alone (`FolderPackages.MoveCentralAsync`); the projects a change
  reaches (`ReachedAsync`) are restored together, locked mode off for that restore alone (`LockUse`); credentials only
  to their host, by URL, never name (`FeedCredentialHosts`), a feed only a folder names waits for its trust
  (`FeedSource.WaitsFor`), the Windows account only through
  `FeedClient.SignInAsync`, sign-ins and refusals through `FeedSignIns`; a nuget.config read only past
  `NuGetSettings.RefuseTooDeep`; whether a feed can be reached `FeedReach`, what a restore takes while one can't
  `RestoreTurn.Unreached`; packages.config's only through `PackagesFolderRestores`; what a package brings in vulnerable `BroughtVulnerabilities` (`TransitiveFix.Of`,
  `NuGetView.WithBrought`); a central version goes only where `PackageNamings` finds nothing below that
  names it, solution or not (`FolderPackages.UnreferencedAsync`, #3769); a package with no native library for a system only through `RestoredVersions.WithoutNative`, silent wherever it isn't
  sure (`NativeLibraries`, `MissingNatives`; measured over every restore here, #3757), as a false warning costs more
  than a missed one; one that doesn't say it works with AOT or trimmed only a quiet mark (`UnstatedPackages`), as most
  that say nothing do work; its own icon only through `PackageIcons` (its file from the cache or the feed that listed
  it, never the nuspec's `iconUrl`); a press in a package window leaves the keys on its list by `PackageKeys`, and a
  button of an update shows only where no other does the same (`PackageBar.ShowUpdateAll`).
  What a version states of its license, pages, release notes and dependencies (`PackageDetails`) comes only through
  `FolderPackages.DetailsAsync`, a page a link only where https (`PackagePage`).
  `SolutionEdits`/`ProjectEdits` change files as text, never `dotnet sln`/`add
  reference`; a project's Properties is a `ProjectSetting` a row, read by `ProjectSettings` from the evaluation and
  checked by another before it is written; what a file says over a row is a `SaidOver`, whose line leads there; a step that moves a solution on is an `ISolutionStep`, shown by `SolutionStepDialog` and written only by
  `MainWindow.MakeStepAsync`, a classic project converted only by `ClassicConversion`, held to `Differs` over the
  host's `makes` (#3268), one of .NET Framework or of an older .NET
  moved on only by `FrameworkUpgrade` (`Takes`; never one another program loads), to a release `ModernTypes.Knows` alone (one
  without a table of what it lacks would find nothing missing), what is left for a person kept in `UpgradeNotes`
  (#3541); templates drive what is offered (`ProjectTemplates`; a template's constraints read only through
  `TemplateConstraints`, a refused one listed greyed saying why; New Item and New Project choose a form through one
  `TemplateList.TypeRow`; no `dotnet new` for a folder not trusted). Updates are checked once, by
  `MainWindow.UpdatesOwner`, the latest release read from its own `Passenger-release.json` (`tools/release-file.py`),
  a preview for a copy that gets them (`AppSettings.PreviewsFor`, never the version's label by itself) from the releases'
  feed, which only names candidates, and that one's own file (#3881), GitHub's API only where those can't be read, with its ETag and never before GitHub's word (`GitHubListing`), and
  installed through `InPlaceUpdater.Install` or `VelopackUpdater`, only an installed copy updating itself
  (`Updater.OfThisCopy`), as root only as `RootInstalls` decides; What's New from `docs/release-notes/X.Y.Z.md` and
  its languages (`ReleaseNotes`), a machine's translation marked by its first line `<!-- leveraged-mt: … -->`, taken
  out only by a person's review. A graph is a `GraphPicture`, its edges `GraphEdges` routed by `GraphEdges.WayOf`.
- **The window's thread.** An await's continuation there runs before work `UiThread.Post` queued earlier; an await of
  a task the window's thread completes continues on the thread pool (an awaited `ContinueWith(…,
  ExecuteSynchronously)` where the answer must land there), and one of work that may have ended continues inline
  (`ConfigureAwaitOptions.ForceYielding`); a closing session's end must not await there (`MainWindow.Ended`); work
  every window shares runs on the thread pool, never the asking thread. A test runner calls the log it is handed on
  threads of its own (VSTest's handlers, a test host's notifications), so it is given `UiThread.Marshal(log)`, never a
  console's own.

## Looking at it

**Look at UI changes** with a headless screenshot at `--scale 2` before calling them done:

```sh
artifacts/bin/Passenger.App/debug/Passenger . --file src/Passenger.App/App.axaml.cs --caret 12:5 \
    --key enter --type "var x = 1;" --key "shift+meta+left" --click 400,300 \
    --screenshot out.png --size 1400x880 --scale 2 --crop 320,76,900,500 --theme light
```

Steps: `--key` (as a US keyboard types it: `shift+4` is `$`), `--type` (one input, so completion opens only on a trigger
typed alone), `--click`, `--right-click`, `--middle-click`, `--hover X,Y` (logical units), `--scroll X,Y,NOTCHES` (down, or up below 0), `--click-name NAME` (a
control's name, else an action's id run as Find Action runs it; exit 2 if neither, naming the nearest ids), `--drag[-hold]`, `--wait MS`,
`--wait-for still|paused|ELEMENT` (what a step brings, `no ELEMENT`, `ELEMENT{Property>=N}`), `--picture PATH` (a picture partway),
`--set-language TAG`, `--set-theme T`, `--set-look`, `--set-scheme`, `--window-buttons`, `--untrusted`,
`--agent COMMAND` (an agent in the Terminal's Agent tab), `--offer-agents`; a step after one that opens a dialog goes to
the dialog. State is kept only where PASSENGER_SETTINGS names a folder (short on macOS: a socket path holds 103 bytes);
a Passenger with no state of its own reads the person's kept caches only through `StateDocument.KeptUnwritten`, never
`KeptNow` (#2851). Headless, dispatcher timers fire only inside a running frame (`Screenshot.Pump`, `Ui.WaitFor`).
