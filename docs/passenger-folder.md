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
| `commit.json` | The Commit window's sign-off and grouping, its recent messages, and the stashes a checkout keeps to bring back. |
| `godot.json` | Whether Godot games start muted. |
| `endpoints.json` | The OpenAPI documents named for web projects. |
| `database.json` | DB Deck's connections made by hand (no secrets), its consoles, their marks and diagrams. |
| `consoles/` | DB Deck's consoles. |
| `publish.json` | The publish profile each project last published with. |
| `folders/<path>/` | The same documents for a folder you open below the top, at its path from the top. |

Paths below the top are written from it (`"./src/App/Program.cs"`), so the folder can move and a clone can use what is
shared.

## What stays in Passenger's state folder

Passenger's state folder keeps two kinds of thing, never `.passenger`:

- What a program measured or made: the projects' evaluations and design-time builds, test results and which tests run
  which lines, Local History, profiler snapshots, exported certificates, build glue, browser profiles and the MAUI preview
  build.
- What is a secret, or your consent to send something off your computer:
  - what an `.http` request may send, and to which host;
  - SSH host keys you trusted;
  - DB Deck's run history and the values given its consoles' parameters;
  - the values of run configurations' secret variables. A shared configuration keeps such a variable with an empty value.

## When it is made

- **Only once trusted.** Passenger reads nothing from `.passenger` and writes nothing into it until you trust the folder.
  Until then, its state stays in Passenger's state folder.
- **Moving in.** As you open a trusted folder, what an earlier Passenger kept for it moves in once. The old files are
  marked as moved and left in place, so an earlier Passenger still opens on them.
- **Where it can't be made.** A disk's root, your home folder, a package's folder, or a folder Passenger cannot write
  keeps its state in the state folder.
- **Only on your own state.** An agent's `--mcp` Passenger, a test's, or a Passenger launched from Passenger keeps its own
  state and never writes `.passenger`.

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
