# A folder's .passenger

Passenger keeps what is specific to a folder in a `.passenger` folder. It sits at the top of the Git working tree that
holds the folder you open, or at the folder itself where no working tree holds it. It holds your open editors and
breakpoints, your run configurations and the other choices you made in the folder.

Passenger makes `.passenger` with a `.gitignore` of `*`, so Git leaves all of it out. A team that wants to share some of
it edits or removes that file and commits what it chooses.

## What is in it

| File | What it keeps |
|---|---|
| `workspace.json` | The editors and editor windows you had open, recent files, unloaded projects, the frameworks and build configuration chosen, devices, folds, migration choices, and the Explorer's view and rows. |
| `breakpoints.json` | Line, method and exception breakpoints, and pinned values. |
| `bookmarks.json` | Bookmarks. |
| `runConfigurations.json` | Your own run configurations, your changes to the generated ones, and the one chosen. |
| `find.json` | Find in Files' scope. |
| `unitTests.json` | How the Unit Tests window groups and filters tests, and its sessions. |
| `firstTimeAnswers.json` | Your answers to the questions Passenger asks once per repository. |
| `gitBranches.json` | Favorite branches. |
| `commit.json` | The Commit window's sign-off and grouping, its recent messages, the files and changes you hold back (a change by its hash alone), and the stashes a checkout keeps to bring back. |
| `godot.json` | Whether Godot games start muted. |
| `endpoints.json` | The OpenAPI documents named for web projects. |
| `database.json` | DB Deck's connections made by hand (no secrets), its consoles, their marks and diagrams. |
| `consoles/` | DB Deck's consoles. |
| `publish.json` | The publish profile each project last published with. |
| `passenger-runs.json` | The folder's runs of several parts ([runs](runs.md)). |
| `passenger-layers.json` | The folder's layer rules ([layers](layers.md)). |
| `settings.json` | The repository's settings, below. |
| `folders/<path>/` | The same documents for a folder you open below the top, at its path from the top. |

Paths below the top are written from it (`"./src/App/Program.cs"`), so the folder can move and a clone can use what is
shared.

## A repository's settings

`.passenger/settings.json` at the top sets some of Passenger's settings for every folder of the repository, over your own.
It uses the names your own `settings.json` gives them:

```json
{ "reformatOnSave": true, "optimizeImportsOnSave": true, "solutionWideAnalysis": false }
```

A repository may set:

- what a save or Reformat Code does: `reformatOnSave`, `optimizeImportsOnSave`, `ensureFinalLineBreak`, `cSharpFormatter`,
  `xamlFormat`, `gdScriptFormat`, `gdScriptFormatOnSave`, `sqlKeywords`, `eslintFiles`, `eslintFixOnSave`, `prettierFiles`,
  `prettierOnReformat` and `prettierOnSave`;
- how its code is checked: `solutionWideAnalysis`, and the complexity bands `signpostComplexityMinimum`,
  `signpostComplexityYellowFrom` and `signpostComplexityRedFrom`;
- how your Run, Debug and Profile run its programs: `hotReload`, `hotReloadWhileDebugging`, `hotReloadOnSave`,
  `justMyCode`, `recordCalls`, `recordedCallsASecond` and `profileAsyncOperations`;
- `liveTemplates`, each template on its own.

Every other setting is yours alone. Where the file sets one, Passenger passes it over and says so once. That covers:

- your look, language and keys;
- your layout;
- how you see and type code;
- what Passenger asks you or calls your attention to;
- any program, server or host;
- what agents may do.

A file's `.editorconfig` comes first, then the repository's settings, then your own, then Passenger's default.

**In Settings:**

- Under each row the repository sets, Settings says what it sets: `./.passenger/settings.json sets reformatOnSave = true`.
- **You · This repository**, at Settings' top, chooses whose settings the pages show and change. Under This repository, a
  setting the repository may not set is greyed, saying why, and Apply writes what you changed into `.passenger/settings.json`.

## What stays in Passenger's state folder

Passenger's state folder keeps two kinds of thing, never `.passenger`:

- What a program measured or made: the projects' evaluations and design-time builds, the tests a runner found, their results
  and the lines they run, Local History, profiler snapshots, exported certificates, build glue, browser profiles and the MAUI preview
  build.
- What is a secret, your consent, or what you ran:
  - what an `.http` request may send, and to which host;
  - SSH host keys you trusted;
  - the server each cloud sign-in of DB Deck's goes to;
  - the tools you always allow agents in the folder;
  - what you last looked for in Find in Files, and the directory you looked in where that is on a network share;
  - which files on a network share you opened here. Only those tabs come back when the folder opens: a share that
    `.passenger` alone names is never asked for anything.
  - DB Deck's run history, the consoles last used and the values given their parameters;
  - the values of run configurations' secret variables. A shared configuration keeps such a variable with an empty value.

## When it is made

- **Only once trusted.** Passenger reads nothing from `.passenger` and writes nothing into it until you trust the folder.
  Until then, its state stays in Passenger's state folder.
- **As you trust it.** Trusting a folder takes in what its `.passenger` holds at once, in the open window, beside what you
  set there before.
- **Moving in.** What an earlier Passenger kept for a folder, and what you set in one before you trusted it, is joined with
  what its `.passenger` holds, as you trust it or open it trusted:
  - breakpoints and bookmarks by file and line, run configurations by name, connections and consoles each by itself, and
    the folder's open files after yours;
  - where both have one of the same name, yours stays as it was, and the folder's is beside it as `Shop (shared)`;
  - where two can't stand beside each other, as two breakpoints on one line, yours stays. The status bar says so.

  The old files are left in place, so an earlier Passenger still opens on them. What changes there later moves in the same
  way the next time, and what has moved in once doesn't come back after you remove it.
- **Where it can't be made.** A disk's root, your home folder, a package's folder, or a folder Passenger cannot write
  keeps its state in the state folder.
- **Only on your own state.** An agent's `--mcp` Passenger, a test's, or a Passenger launched from Passenger keeps its own
  state and never writes `.passenger`. Any Passenger on a trusted folder reads its repository's settings; one that answers
  an agent about a worktree leaves `solutionWideAnalysis` off, whatever the repository sets, until the agent asks for the
  solution's problems.
- **Team files.** An earlier Passenger kept `passenger-runs.json` and `passenger-layers.json` at the folder's top.
  - One Git doesn't track moves in as the folder opens.
  - One Git tracks stays where it is: moving it would delete it from everyone's checkout at the next pull. Passenger
    reads it there and offers **Move Team Files into .passenger**, one command of Undo.

## Worktrees

Each worktree has its own `.passenger`. New Worktree… carries over, from the worktree it was made from:

- the run configurations, with their secret values;
- the unloaded projects;
- the chosen frameworks and build configuration;
- Find in Files' scope;
- the Unit Tests window's view;
- the publish profiles.

It carries no editors or breakpoints.

## Things to know

- **Hidden from searches.** Find in Files, Go to File and the folder's watcher pass `.passenger` over, as they pass over
  `.vs` and `.idea`. The Explorer shows it dimmed.
- **Builds and engines.** .NET's default items leave out folders whose names begin with a dot, and so do Godot and Unity.
  A project's own glob of every file may still take it in.
- **`git clean -x`** deletes `.passenger` as it deletes `.vs`.
