# CLAUDE.md

What every session needs, and where the rest is. Each area's own rules and traps stand in a `CLAUDE.md` beside its code
(the list below): **read an area's notes before changing it.** Claude Code loads them as its Read tool opens a file
there; whoever reads through a shell opens them first. A change adds a rule, a trap or a pointer where one is missing,
in a line, to the notes of its area, never here unless every session needs it. Only models read these: leave out what one
knows already or sees on opening the file. NotesRulesTests holds this file and the list.

## What this is

**Passenger** is an IDE for C# and .NET: CoreCLR, and .NET Framework 4.7 and up on Windows, never needing Visual Studio
(#3772; an older 4.x is not blocked). No Mono, so Unity is Unity 7 alone; the one exception is Blazor's WebAssembly
half, debugged through the runtime's browser debug proxy, #586. No C++. It is written in C# on .NET 11 with an Avalonia
12 UI, for Windows, macOS and Linux. Milestones say what comes when; each issue says **Now:**, **The aim:** and **Done
when:**, often with a **Decided** line on top. Read it with its comments before anything larger than a fix, and close or
tick it when it lands. A new feature is the best Passenger can make it, never a copy of another IDE's; only its keys
follow Rider's.

**Consistency is key.** Each thing is done one way, IDE-wide: what several places share is one mechanism, declared once,
held by a rule test, never written again per place. Look for it before making anything (`code_find_symbol`, the area's notes).

## Commands

```sh
just build                 # Debug build of Passenger.slnx; warnings are errors
just test [filter] [N]     # matching tests in N processes; results and logs in artifacts/test-results/local
just screenshot X.png ...  # the main window drawn off-screen to a PNG, after the steps given (src/Passenger.App/CLAUDE.md)
just mcp-call FOLDER TOOL [JSON]  # one of Passenger's own tools over a folder (a worktree) from the shell
just comments | words --check | notices  # comment lengths; translations in step; licences of what is carried
```

The rest is in `just --list` and `tools/CLAUDE.md`. Everything builds under `artifacts/`. Package versions live only in
`Directory.Packages.props`, shared properties and the version only in `Directory.Build.props`; a rewritten lock file is
committed with its change.

**Use Passenger on itself.** `.mcp.json` starts its MCP server over this repository (a clone of the main checkout's last
Debug build, which a landing in a worktree never rebuilds). Ask Roslyn with `diagnostics`, `code_find_symbol`, `outline` and
`code_usages`. Lines and columns count from 1. Anything it gets wrong is a Passenger bug.

**Look at UI changes** with a headless screenshot at `--scale 2`, dark and light, before calling them done.

## The owner's rules

- **Native code is Rust**: a cdylib or program per target, panic=abort, no third-party crate without saying why, built by
  cargo from its project's MSBuild target (`src/Cargo.targets`); C only where it absolutely has to be.
- **Never Microsoft's debugger (vsdbg) or anything of C# Dev Kit**, its pieces inside VS Code's C# extension
  (`.debugger`, `.roslynDevKit`, `.testDiscovery`) and `VSCodeDebugProtocol` included; nothing is copied out of an
  installed extension. Roslyn's server comes from NuGet; `Passenger.Dap` is the protocol.
- **Everything carried has an open-source licence** and an entry in `THIRD_PARTY_NOTICES.md` in the same change, MIT
  first; nothing is ported from code under another licence (never Wine or ReactOS, nor Vim's source).
- **No link to or download of software Passenger doesn't make**: a missing SDK or program is named with the version
  needed, never an install, a download or a download page's link. Passenger runs the ecosystem's own commands (`dotnet
  workload install`, a package's own manager, NuGet restore), downloads its own pieces and reads data as data (Open VSX
  themes, JSON schemas, symbol servers); RefusalsTests holds sources, site and README to it (#3000).
- **Workflows run only by hand**: never `gh workflow run` unless the owner says; the exceptions are `versions.yml`'s
  weekly `just versions --check` and `classes.yml`, named test classes of a landed commit on Ubuntu and Windows, which
  the session the owner talks to starts as needed, never a subagent.
- **A test never checks exact wording** (#3306), and a test must earn its place (#2095).
- **A warning is fixed at its cause**, never silenced, and no budget or limit is raised to pass.
- **Agents never open windows on the person's screen**: `--mcp FOLDER` or a headless screenshot, never a bare
  `--mcp-attach` or `just run`. A security report is handled in its private advisory (`SECURITY.md`).

## What every change meets

In a line each; the notes named hold the whole rule.

- A folder's code runs only once it is trusted (`WorkspaceTrust`), every program starts through `ChildProcesses`, and no
  secret stands on a command line or goes unmasked (`ContainerSecrets`): `src/CLAUDE.md`.
- Async is awaited, background work goes through `BackgroundWork`, work nothing awaits to `IdeErrors.Observe`, and
  controls belong to the UI thread (`UiThread`): `src/CLAUDE.md`.
- Paths are canonical (`PathNames`), a file is written only through the one way for its kind (`FileText.Save`,
  `MainWindow.ChangeFileAsync`, `AtomicFile`), and a change of several files is one command of Undo: `src/CLAUDE.md`,
  `src/Passenger.App/CLAUDE.md`.
- Words a person reads come from a `.resx` as `Words`, in every language carried; an identifier is named from its home;
  colours are tokens; a control is made from the shared pieces: `src/Passenger.App/CLAUDE.md`, `.../Theme/CLAUDE.md`.
- Every action is an `IdeAction`, greyed with why; an agent never does what only the person may, takes their keys or
  brings a window forward: `src/Passenger.App/CLAUDE.md`, `.../Mcp/CLAUDE.md`.
- Commit messages go through a file (`git commit -F msg.txt`): backticks in a `-m` string are zsh command substitution.

## Where the notes are

| Working on | Read first |
|---|---|
| any code | `src/CLAUDE.md` |
| the window, its actions, state, words, packages, templates, updates, class diagrams | `src/Passenger.App/CLAUDE.md` |
| anything a person sees: controls, dialogs, colours, fonts, layout | `src/Passenger.App/Theme/CLAUDE.md` |
| tool windows, tabs of them, the layout kept | `src/Passenger.App/Docking/CLAUDE.md` |
| files, tabs, previews, diffs | `src/Passenger.App/Editors/CLAUDE.md` |
| the editor, its text, Vim mode, what a key costs | `src/Passenger.Editor/CLAUDE.md` |
| C# help: completion, usages, fixes, refactorings, analysis | `src/Passenger.App/CSharp/CLAUDE.md` |
| Roslyn's server, its extension, any language server | `src/Passenger.Lsp/CLAUDE.md` |
| highlighting, a new language; XAML | `src/Passenger.Languages/CLAUDE.md`, `src/Passenger.Xaml/CLAUDE.md` |
| TypeScript, CSS, HTML, JSON, Razor's HTML; browsers | `src/Passenger.App/Web/CLAUDE.md` |
| Godot; Unity | `src/Passenger.App/Godot/CLAUDE.md`, `src/Passenger.App/Unity/CLAUDE.md` |
| building, running, launch plans, devices | `src/Passenger.App/Run/CLAUDE.md` |
| evaluating projects, MSBuild | `src/Passenger.Host/CLAUDE.md` |
| Git, commits, the workspace's model, NuGet's files | `src/Passenger.Vcs/CLAUDE.md` |
| breakpoints, values, Hot Reload in the window | `src/Passenger.App/Debugging/CLAUDE.md` |
| the debugger's engine, the recorder, devices' relay | `src/Passenger.Debugger/CLAUDE.md` |
| the live trees, previewers, what goes into other programs | `src/Passenger.Inspector/CLAUDE.md` |
| the profiler | `src/Passenger.Profiler/CLAUDE.md` |
| Windows Forms: the designer, and apps off Windows | `src/Passenger.Win32/CLAUDE.md` |
| the Unit Tests window, BDD | `src/Passenger.App/Testing/CLAUDE.md` |
| containers and Compose; Aspire | `src/Passenger.App/Containers/CLAUDE.md`, `src/Passenger.App/Aspire/CLAUDE.md` |
| DB Deck; endpoints, requests, migrations, app settings | `src/Passenger.App/Database/CLAUDE.md`, `src/Passenger.App/Endpoints/CLAUDE.md` |
| the terminal | `src/Passenger.Terminal/CLAUDE.md` |
| MCP's tools, agents beside the person | `src/Passenger.App/Mcp/CLAUDE.md` |
| files, processes, paths, and what Windows, macOS and Linux each do | `src/Passenger.Core/CLAUDE.md` |
| writing or running tests | `tests/CLAUDE.md` |
| recipes, versions, licences, packaging, releases, the site | `tools/CLAUDE.md` |
