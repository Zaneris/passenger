# Passenger

**Debugger, profiler and Hot Reload, built in.** The free IDE for C# and .NET: step back from any stop through what led
to it, read every line's values, change the code while it runs, see where the time and memory go, query and edit your
databases, watch your XAML take shape as you type, and debug every service of a compose file or an Aspire app. Your
coding agent can use all of it too. Built on .NET 11, it reads C# 15 and steps runtime async as written
([.NET 11](#net-11-and-c-15)). Free and open source under MIT, for Windows, macOS and Linux ([installing](#installing)),
in English and eleven more languages ([your language](#in-your-language)).

<p align="center">
  <a href="https://passenger-ide.net">Website</a> •
  <a href="https://passenger-ide.net/#download">Download</a> •
  <a href="docs/release-notes/0.5.12.md">What's new in 0.5.12</a> •
  <a href="#what-it-does">What it does</a> •
  <a href="#installing">Installing</a> •
  <a href="#your-coding-agent-using-the-ide-as-you-do">Your coding agent</a> •
  <a href="#building">Building</a> •
  <a href="CONTRIBUTING.md">Contributing</a>
</p>

<p align="center">
  <a href="https://www.star-history.com/zaneris/passenger">
    <picture><source media="(prefers-color-scheme: light)" srcset="https://api.star-history.com/badge?repo=Zaneris/passenger&type=rank"><img alt="Star History: GitHub top repository, global rank" src="https://api.star-history.com/badge?repo=Zaneris/passenger&type=rank&theme=dark"></picture>
    <picture><source media="(prefers-color-scheme: light)" srcset="https://api.star-history.com/badge?repo=Zaneris/passenger&type=trending"><img alt="Star History: GitHub trending repository of the day" src="https://api.star-history.com/badge?repo=Zaneris/passenger&type=trending&theme=dark"></picture>
  </a>
</p>

<picture>
  <source media="(prefers-color-scheme: light)" srcset="site/images/step-back-light.webp">
  <img src="site/images/step-back-dark.webp" alt="Passenger stopped on an unhandled exception in a C# method: the exception's card under the line that threw it, with its message, Step Back to the Call That Threw and its stack trace, and below it the Debug window's Timeline listing the method's three recorded calls with their arguments and results, beside the frames and the values">
</picture>

Tools like these are usually found in paid IDEs or add-ons. In Passenger they are part of the IDE, free and open source
under MIT, for work and personal projects alike, with no account, no license key and no telemetry:

- **Step back debugging, on from the first session:** every program you debug records as it runs, so from any stop, an
  unhandled exception's included, you step back line by line through what led there, your locals as they were, and see
  which code ahead won't run.
- **Windows Forms on Windows, macOS and Linux:** forms designed on all three, drawn by Windows Forms itself, and your app
  run, debugged and published for all three, most of its code as it is.
- **Old .NET Framework solutions, without Visual Studio:** opened as they are, Web Forms, MVC 5 and WCF among them, built
  on every system, and run and debugged on Windows.
- **A debugger with Hot Reload:** your edits put in the running program, the values methods returned, Smart Step Into,
  snapshot points that don't stop the program, decompiled libraries, and several programs debugged at once.
- **CPU and memory profiling:** call trees, flame graphs, and heap snapshots compared.
- **DB Deck, for your databases:** SQLite, PostgreSQL, SQL Server, MySQL, MongoDB, Redis, DynamoDB, Azure's and AWS's
  and more, browsed, queried with completion from the live schema, and edited, nothing written until you submit.
- **XAML previews and live trees:** Avalonia, WPF and .NET MAUI pages drawn as you type, the running app's Live Visual
  Tree, WinUI's and Windows Forms' too, and XAML Hot Reload.
- **Coverage and continuous testing:** the lines and branches a test run reached, marked in the gutter, and the tests
  your edit reaches rerun as you save.
- **An IDE your AI agent can drive:** Claude Code, Codex, GitHub Copilot, Antigravity or any MCP agent builds, tests,
  debugs and profiles through Passenger, and tries the app or game it builds.
- **Live requests with their SQL,** N+1s marked, and **EF Core migrations** with what would stop `dotnet ef` fixed
  first.
- **Debugging in containers and under Aspire:** every .NET service of a compose file, a Dockerfile or an AppHost
  debugged, reloaded and profiled where it runs, Aspire's metrics charted.
- **Blazor WebAssembly, debugged in the browser,** beside the server's code, Hot Reload keeping the page up.
- **Failed tests, pictured:** a failed Avalonia headless test (xUnit v3) carries a picture of each window as it was, in
  a Unit Tests window that runs xUnit, NUnit, MSTest and TUnit, and Godot's GdUnit4, GUT and GoDotTest.
- **Local History and a three-way merge:** every version of your files Passenger has seen, and Git's conflicts merged.
- **Godot 4 games, in C# and GDScript:** the game run, debugged, profiled and Hot Reloaded, its C# checked against its
  scenes, its GDScript and shaders read as Godot reads them, and the running game's tree and values beside the code.
- **Unity 7 games:** its editor's Play mode run and debugged from Passenger, with help for scenes, prefabs and shaders.

Coming from Visual Studio? Its keys are the default, and VS Code's and IntelliJ IDEA's are a setting away, each as
Rider's keymaps have it. On a Mac, where Visual Studio for Mac was retired in August 2024, Passenger is a full .NET IDE
that runs natively on Apple Silicon and Intel Macs.

What comes next is in the [milestones](https://github.com/Zaneris/passenger/milestones), the release in progress among
them. The pictures here are of sample projects committed to this repository, in your system's light or dark.

## What it does

### .NET 11 and C# 15

Passenger is built on .NET 11 and runs on its own copy of it, carried inside it; your projects can target
.NET 8 or later. C# 15 reads as C# 15: a union is colored where you declare it and shows in the debugger as the value it
holds, a collection expression's `with(…)` arguments build with no preview error, and project files complete `net11.0`
and `LangVersion` 15. Code compiled with .NET 11's runtime async steps as you wrote it: Step Over an `await` stops on
the method's next line once it goes on, whichever thread it goes on, and Step Out stops in the caller that awaited it,
showing the value the method returned. Live metrics, the Requests window and an agent's telemetry read a .NET 11 program
from its start, where an older one is first left a few seconds, and a memory snapshot reads its heap. Under Hot Reload a
debugged web app's open pages follow your edits through the .NET 11 SDK's browser refresh, the Migrations window runs EF
Core 11's `dotnet ef` with the defaults `.config/dotnet-ef.json` names, and a project built for .NET 10 and .NET 11 runs
its tests under each. Open a .NET 11 project without its SDK and Passenger names the one it needs, then takes it up as
soon as you install it.

### Debugging

Every program you debug records as it runs, with nothing to turn on: at any stop, an unhandled exception's included,
Step Back and Step Forward go line by line through what your code did, with your locals as they were, async methods
followed across threads, and the Timeline lists each call of the method you're in. When Did This Change? goes from a value
to where it last changed. The recorder runs inside your program and stops nothing, about 0.27 µs a recorded call, and
Settings turns it off where that counts ([what it records and costs](docs/breakpoints.md#recorded-calls)).
At every stop the editor grays the code ahead that the values say won't run, with the values its locals will take, in
async methods too, and a snapshot point captures a running program's stack and values at a line without stopping it.

Passenger's own debugger (started from SharpDbg and ICorDebugSharp, over ICorDebug): breakpoints with conditions, hit
counts and log messages, exception breakpoints, stepping through async code (.NET 11's runtime async too), Smart Step
Into, the values methods returned, Run to Cursor and Set Next Statement, watches and evaluation, and the values each
line used drawn after it. Several programs debug at once, each in a tab of its own. A frame in a library without symbols
shows its code, decompiled. Data breakpoints work on Windows x64, where the runtime supports them.

Save an edit while debugging and Hot Reload puts it in the program, paused or running. An edit it can't apply is listed
in Problems with why, the restart that takes it a click away. Without the debugger, Hot Reload runs under `dotnet watch`.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="site/images/debugger-light.webp">
  <img src="site/images/debugger-dark.webp" alt="Stopped at a breakpoint: the values after the lines, and the Debug window's frames and variables">
</picture>

Run | Attach to Process (Ctrl+Alt+P, ⌘⌥P on a Mac) lists the .NET programs on your machine and in every running
container, and debugs the one you choose as if Passenger had started it; Reattach to Process (Alt+Shift+P) attaches to
the last one again. On a Mac this needs no setup: no Developer Tools access, no debugger entitlement, no signing. The
debugger reaches a program's runtime through pipes in your temporary folder, so the program has to run as you, with your
`TMPDIR`, and with `DOTNET_EnableDiagnostics` not set to 0.

A Blazor Web App's WebAssembly components debug in the browser as its server's code does: breakpoints, steps, frames and
values, in Chrome, Edge or another Chromium, through .NET's own browser debug proxy, under Aspire and in containers too.
With Hot Reload a component's edit shows at once and a saved stylesheet applies with no reload.

### Profiling

A sampling profiler over the runtime's EventPipe, from a program's first instruction or attached to one already running:
its call tree, hot spots, flame graph, allocations and garbage collections, narrowed to any stretch of the timeline. A
memory snapshot counts the heap by type, with each object's retained size and the shortest paths that keep it alive; two
snapshots compared say which objects are new, which died and which survived.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="site/images/profiler-light.webp">
  <img src="site/images/profiler-dark.webp" alt="A profile of a run: its timeline above the call tree">
</picture>

### Windows Forms, on Windows, macOS and Linux

A form's design shows beside its code on every system, in C# and Visual Basic, drawn by Windows Forms itself: drag
controls in from the Toolbox, place, anchor and dock them, type a menu's items where people will see them, edit
properties and events, and every change is written to the `.Designer.cs` or `.Designer.vb` as Windows Forms' own designer
writes it, one step of Undo.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="site/images/winforms-light.webp">
  <img src="site/images/winforms-dark.webp" alt="A form in Passenger's Windows Forms designer: the Toolbox beside it, its button chosen, and the button's properties in the Properties window">
</picture>

The app runs on macOS and Linux too, with Microsoft's own Windows Forms and the package
[Passenger.WindowsForms](https://www.nuget.org/packages/Passenger.WindowsForms), a preview so far: Run Windows Forms Apps
on macOS and Linux… shows what would change and which code works only on Windows, then changes the project in one step of
Undo. Run, Debug, Hot Reload and the Live Visual Tree work there as on Windows, and Publish makes an app for each system.
On a Mac it is less tried in real windows than on Linux, and nobody has gone through an app with VoiceOver yet.
[Windows Forms apps on macOS and Linux](docs/windows-forms.md) says how it is published, and what works only on Windows.

### .NET Framework solutions

Solutions for .NET Framework 4.7 and later open as they are, with no Visual Studio: project files from before .NET's
SDK, `packages.config`, Web Forms, MVC 5, WCF and web sites with no project file. Passenger adds what Visual Studio's
build did, and the project files stay as they are. They build on every system and run on Windows, a web app there served
by IIS Express where you have it, else by Passenger itself. A build in a terminal still needs what it needed before.

On Windows the same debugger takes its programs, 32-bit and 64-bit, started or attached to, with portable PDBs or Windows
ones. Hot Reload and the Live Visual Tree work while the program is debugged, and profiling and memory snapshots work too.
Step Back and data breakpoints need modern .NET, and Passenger says so where you reach for them. When you want to move
on, Upgrade Projects to a Newer .NET… shows each change before it makes it.
[.NET Framework solutions](docs/net-framework.md) says what works on which system, and what doesn't. Mono isn't
Passenger's.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="site/images/framework-open-light.webp">
  <img src="site/images/framework-open-dark.webp" alt="A .NET Framework 4.8 solution with an old project file and packages.config open in Passenger, one of its Windows Forms shown in the designer">
</picture>

### XAML

`.axaml` files get the help C# gets, from the project's own assemblies and Avalonia's own compiler and previewer:
completion of controls, properties, values, resources, selectors and binding paths checked against `x:DataType`, the
XAML compiler's errors on their lines, Go to Declaration into C#, a rename across C# and XAML either way, Extract
Resource and Extract Style, and a missing property, command or converter made from where it is used. XAML Preview draws
the file beside it as you type, and the XAML workspace sets the file, its preview and the running app's tree side by
side, one selection across them. Properties changes the element you choose, written into the page as one step of Undo. A
saved XAML file reaches the running Avalonia or WPF app with XAML Hot Reload.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="site/images/xaml-light.webp">
  <img src="site/images/xaml-dark.webp" alt="An Avalonia .axaml file with XAML completion open, and XAML Preview drawing it beside the editor">
</picture>

Debug an Avalonia app and the Live Visual Tree shows its controls as they are, and the Properties window the one you
choose, each property with where its value came from and each style with why it applies or not, while the XAML shows
each binding's value after its line. Breakpoints go on an element, one of its attributes, or a property's next change,
and a failed binding is a row in Problems with a fix that can stop the debugger like an exception. The profiler charts
an Avalonia app's frames, and a failed Avalonia.Headless test (xUnit v3) carries a picture of each window as it was.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="site/images/live-tree-light.webp">
  <img src="site/images/live-tree-dark.webp" alt="Debugging an Avalonia app: the Live Visual Tree with an element's details, and binding values after the XAML's lines">
</picture>

WPF projects get the same XAML help on every system, with binding paths checked against the design-time data context. On
Windows, XAML Preview draws WPF files, and a debugged WPF app's Live Visual Tree shows where each value came from and
which styles and triggers set it, with Break When Value Changes and its failed bindings. Elsewhere a WPF
project builds for its code help and says it runs only on Windows.

WinUI's XAML completes and is checked as you type, `{x:Bind}` against the page's code, and its packaged and
unpackaged apps run and debug with Hot Reload. A .NET MAUI page previews as a phone, tablet or desktop on every system,
drawn again as you edit a view it includes, and XAML Hot Reload reaches it running on an Android device or emulator, an
iOS simulator or the Mac. The website's [desktop and phone page](https://passenger-ide.net/designers) has the rest.

### Containers and Aspire

Each compose file (with its override), each project with a Dockerfile or that asks the .NET SDK for its image, each
`.dcproj` and each Aspire AppHost is a run configuration as the solution opens, and every .NET service in it runs under
the debugger, Hot Reload and profiler. Passenger works through your own `docker` command and whatever its context
reaches: Docker Desktop, Colima, OrbStack, Rancher Desktop, Podman or a remote engine. By default it builds the .NET
services itself and runs each from its build, so a code change needs no image rebuild and Rerun restarts only the
services whose build changed. Debug holds each service at its start and attaches inside its container, and one service
can be debugged, restarted or profiled while the others run on. New Solution and New Project write a new service's
Dockerfile, compose file or AppHost, ready to Run or Debug.

The Containers window lists Compose projects with their services, every other container, images, volumes and networks,
with their logs, stats, files and details. Dockerfiles and compose files get language servers, BuildKit's checks and
Compose's own reading as you type. Publish ships the SDK's container image with several tags and platforms, and an
image's known vulnerabilities show through your own Docker Scout when you ask.

Aspire's orchestrator asks Passenger to start each project resource of an AppHost. The Aspire window shows the resources
with their state, health and addresses, their consoles, logs and traces, their references and waits both ways, each
one's metrics charted, and the AppHost as a graph; the containers it makes go with its run. A service that reads a
connection string its AppHost never gives it is marked, with a fix that adds the `WithReference`.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="site/images/aspire-light.webp">
  <img src="site/images/aspire-dark.webp" alt="An Aspire AppHost debugged in Passenger: the API service stopped at a breakpoint with its values after the lines, a Debug tab for each service, and the Aspire window listing both services running with the API's details">
</picture>

### Web apps and their data

The Requests window shows each request a running web app serves and the database commands it ran, with their times and
rows, an N+1 or a slow query marked, for Run, Debug and Profile and for the services of a compose run or an AppHost:
Passenger reads ASP.NET Core's and EF Core's own events, only while you look. The Migrations window lists each
DbContext's migrations and whether the database has them, in the environment you choose (its run's, Staging, one you
type), and fixes what would stop `dotnet ef` (the tool, the Design package, a provider behind) before it runs. The Endpoints window lists your `.http` files' requests and each web
project's routes, read from its code with no build, and makes requests from the app's OpenAPI document. Turn on Collect
logs and traces and a run's OpenTelemetry logs and traces show beside its console.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="site/images/requests-light.webp">
  <img src="site/images/requests-dark.webp" alt="Passenger's Requests window following an Aspire app's ASP.NET Core API as it runs, under the minimal API handler that loops over the plants: each GET /plants/thirsty request marked N+1, its repeated SQL query marked ×6 with its reads and times">
</picture>

### DB Deck

DB Deck is Passenger's database tools: SQLite, PostgreSQL, SQL Server, MySQL and MariaDB, DuckDB, ClickHouse, Snowflake,
Redshift and IBM Netezza, Azure's databases with Entra ID and AWS's with IAM or Secrets Manager, and Cosmos DB, MongoDB,
Redis, DynamoDB and Cassandra, each through a driver Passenger carries. It finds the connections your app, its user
secrets and its Compose or Aspire run already use, and connects only when you ask; SQLite and DuckDB, which run inside
Passenger, reach no file outside your open folder. Browse a schema, write SQL with completion from the live database,
edit rows in a grid and submit them together (MongoDB's and Cosmos DB's documents one by one), read explain plans,
compare schemas, draw a diagram, and reach a database through SSL or an SSH tunnel. The website's [DB Deck
page](https://passenger-ide.net/databases) has the rest.

For Azure SQL, choose SQL Server and, under Cloud sign-in, Microsoft Entra ID. Connect and Test Connection open your
browser when you need to sign in, in the tenant your server belongs to, and go on by themselves once you have. Your
sign-in is kept in your system's credential store, never in a file.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="site/images/db-deck-light.webp">
  <img src="site/images/db-deck-dark.webp" alt="DB Deck in Passenger: the API's SQLite database, found from the connection string in its appsettings.json, open in the tree on the right with its Plants and Waterings tables, and the Plants table's rows in a grid among the editor's tabs, with the grid's tools to add, delete, filter and submit">
</picture>

### Godot 4

A Godot 4 game, in C# or in GDScript alone, runs, debugs, profiles and Hot Reloads on the Godot Settings | Languages and Frameworks | Godot names
or the one found. A breakpoint in C# or GDScript stops the game and a saved script reloads in it; Run Current Scene
plays the scene open, Run Another Copy plays up to 16 copies for multiplayer, and on Windows, macOS and Linux under X11
the game can draw in a pane beside its code. New Project makes a game, Publish exports it through its presets, and
`project.godot` opens as a page of its settings.

The game's C# is read against its scenes: `GetNode<T>` paths and types, `res://` and `uid://` paths, `[Export]` values,
signals and their handlers, and every string Godot takes (input actions, groups, animations, autoloads, shader
parameters, translations, layers, theme items) complete, are checked and rename, and a scene is marked where Godot would
not load it, with fixes. GDScript is read by Passenger's port of Godot's parser and analyzer: Godot's warnings and
errors with their fixes, completion, the hover, Find Usages, refactorings that reach C# and the scenes, and Reformat
Code by Godot's style guide, mostly without starting Godot. Shaders are checked as Godot's compiler checks them, every
error and warning at once.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="site/images/gdscript-light.webp">
  <img src="site/images/gdscript-dark.webp" alt="A GDScript in Passenger with its code help open and a Godot warning marked in Godot's own words, no Godot editor running">
</picture>

While the game runs, the Live Visual Tree shows its scene tree and values, tuned while it plays and kept into the scene,
a node picked by clicking in the game; its members' values show after their lines, and its errors stay pinned to them
after the run. A profile holds GDScript's functions and Godot's frame times beside the C# in one call tree. GdUnit4, GUT
and GoDotTest tests run and debug in the Unit Tests window. Passenger's addon for Godot's editor debugs in Passenger the
game Godot's own Play starts, and Passenger becomes Godot's script editor in one step. The website's
[games page](https://passenger-ide.net/godot) has the rest.

### Unity 7

Unity 7 and later, whose scripts run on modern .NET. With Passenger's package in the project, Play, Debug and Stop work
Unity's own Play mode, its console shows in the Run window, and the Live Visual Tree shows the scene as it plays, a value
changed there kept once you stop. Scenes and prefabs are read with your code: where each uses a script, and a renamed
field that keeps its values. A `.shader`'s ShaderLab completes and is checked, Unity's tests run in the Unit Tests window,
and New Project and Publish make a game and its players on CoreCLR. It has been tried on a Mac only. Earlier Unity
versions run on Mono, which Passenger doesn't debug.

### The editor and C#

A text control of its own over an immutable rope: multiple carets, folding, soft wrap, Extend Selection, live, postfix
and surround templates, inlay hints, and splits and tabs in windows of their own; a key costs what it changed, not the
file's size. C# comes from Roslyn: diagnostics, completion, quick fixes a light bulb points to, refactorings (Change
Signature, Extract Interface, Move, Pull Members Up, Safe Delete and more), Go to Declaration, Implementation and Base
Symbols, Find Usages, call and type hierarchies and decompiled library sources, and Problems lists the whole solution's
without a build. F# and Visual Basic have completion, errors, navigation and renames. The type, member and blocks you're
inside stay at the editor's top, and a code map is a setting away, as Vim mode is. Click the swatch before a color in C#,
XAML or CSS to pick another. A file-based program (`dotnet run app.cs`) opens as a project of its own, and a solution
filter (`.slnf`) loads only the projects it names. In an app for Native AOT, Problems says as you write what won't work in
it, packages included.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="site/images/editor-light.webp">
  <img src="site/images/editor-dark.webp" alt="Passenger's C# editor: completion open after a dot, inlay hints, and the change bars of uncommitted lines">
</picture>

Razor and Blazor files get C# and HTML help together, and a class attribute completes from every stylesheet the page
uses. Properties… changes a project's settings with no XML to write; written by hand, project files complete their
properties, items and package versions, with each property's evaluated value, and
Reformat Code lays them out, `NuGet.config` and any other XML too, by your `.editorconfig`.
JavaScript, TypeScript, HTML, CSS, JSON, Dockerfiles and YAML go through their language servers on Node.js or Bun,
the project's own ESLint, Prettier, Oxlint, Oxfmt and Biome checking, fixing and formatting as it asks. Passenger has
thirteen themes of its own, all but three both dark and light, and every file has an icon in each theme's colors.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="site/images/themes-light.webp">
  <img src="site/images/themes-dark.webp" alt="Passenger's window changing theme every two seconds, each named in its title bar: Passenger, Cubicle, Harbour, Sorbet, Nocturne, Saffron, Bonbon, Ledger, Slate, Orbit, Nightjar, Moss and Phosphor, the light page passing over Nocturne, Slate and Nightjar, which are dark only">
</picture>

### In your language

Passenger speaks German, French, Spanish, Italian, Brazilian Portuguese, Turkish, Russian, Simplified Chinese, Japanese,
Hindi and Punjabi as well as English, following your system's language or the one Settings | General | Language names,
switched at once with no restart. Numbers, dates, sorting and search follow the language too, and .NET's common failures
read in it. The translations were made by machine and stay marked so until someone who speaks the language reads them, as
is happening for German now; [docs/translating](docs/translating/README.md) says how to improve one.

### And the rest

- **Git:** the Commit window, the log with its branch graph, side-by-side diffs with the changed words marked, blame,
  change bars that roll a change back, the history of a file, a folder or a selection, stashes, conflicts resolved in a
  three-way merge, and commits signed with SSH, GPG or X.509, each signature shown in the log.
- **Search:** Search Everywhere, Go to File, Go to Symbol and Find Action, Find and Replace in Files, Find Usages and
  Show Usages, Recent Files and Recent Locations, bookmarks and File Structure; a click with a modifier, or a mouse
  button of its own, runs any action you bind to it.
- **Build, run and publish:** a Solution view as MSBuild evaluates it, builds with their errors in Problems, run
  configurations from your launch profiles, consoles whose stack frames link to their lines, and Publish to a folder, a
  container image or an Aspire AppHost's own publishers and deploy steps, and with Native AOT for Windows without Visual
  Studio's C++ tools, by a package that is a preview so far.
- **Unit tests:** xUnit, NUnit, MSTest and TUnit, through VSTest or Microsoft.Testing.Platform, and a Godot game's
  GdUnit4, GUT and GoDotTest tests, found from the code before any build, bUnit's in `.razor` files too, any test
  debugged, and each test's last results kept across restarts; Run with Coverage marks the lines a run reached, and
  continuous testing reruns the tests your edit reaches as you save.
- **NuGet:** your `nuget.config`'s feeds, packages installed, updated and removed, central package management, and
  vulnerable versions marked with the lowest that fixes them.
- **Local History, a terminal, tables and previews:** every version of your files Passenger has seen; a terminal
  emulator of its own; CSV, TSV, Excel, `.resx` and XLIFF files as tables, and images, fonts, SVG, HTML and
  Markdown files previewed, Mermaid diagrams drawn.
- **Updates** that install themselves on Windows, macOS and Linux, then show what's new.

<picture>
  <source media="(prefers-color-scheme: light)" srcset="site/images/git-light.webp">
  <img src="site/images/git-dark.webp" alt="The Git window's log with its branch graph and a commit's details">
</picture>

## Installing

[passenger-ide.net](https://passenger-ide.net/#download) has each system's download:

- **macOS:** a disk image for Macs with Apple Silicon, or one for Intel Macs. Drag Passenger onto Applications. For its
  command, choose Tools | Add the passenger-ide Command…: it links `~/.local/bin/passenger-ide`, with no administrator,
  and where your shell's PATH lacks `~/.local/bin`, adds it in your shell's startup file (`~/.zshrc` for zsh), saying
  which before it asks. Tools | Remove the passenger-ide Command… takes the link away. Or install it with Homebrew,
  `brew install passenger-ide`, which puts the `passenger-ide` command on your PATH too.
- **Windows:** an installer for x64 or Arm64, which installs for you alone, with no administrator, and puts the
  `passenger-ide` command on your Path; uninstalling takes it off. A terminal opened after the install finds it; one
  already open keeps the Path it started with, so open a new one. Or install it with WinGet,
  `winget install PassengerIDE.Passenger`, which runs the same installer.
  If an install was broken off, run the installer again and choose Repair, though it says Passenger is already
  installed.
- **Linux:** an archive for x64 or Arm64. Unpack it and run its `install.sh`, for you alone or with `--system` for
  everyone, which links `passenger-ide` in `~/.local/bin` (`/usr/local/bin` for everyone). Its
  [Linux page](https://passenger-ide.net/linux) names the libraries it needs; `install.sh` names your distribution's
  font package where it finds no font, and refreshes fontconfig's cache where it lists none of those installed.
- **Portable:** a zip for Windows (x64 or Arm64) or macOS (Apple Silicon or Intel), or Linux's archive. Unpack it
  anywhere, a USB stick included, and make a folder named `data` in the Passenger folder it gives: that copy keeps its
  settings, layout, trusted folders and history there, never in your own folders, and says when a release is out
  without replacing itself.

From 1.0.0 on, `gh attestation verify FILE --repo Zaneris/passenger` (GitHub's command line) shows that a download is the
file Passenger's release workflow published, and from which commit; `SHA256SUMS` beside each release shows that it came
whole.

In a terminal, `passenger-ide [folder, solution or file]` opens it in Passenger, handing it to the Passenger already
running if one is, and `passenger-ide . --file Program.cs --caret 12:5` opens a file of the folder at a line.
`passenger-ide --worktree NAME`, run inside a Git repository, opens its worktree on the branch, or in the folder, named
NAME, on the solution a window of the repository shows, as Open Worktree… does. The command is the same on every
system, and never `passenger`, which is Phusion Passenger's.

A copy the installer, the disk image or `install.sh` put in place updates itself, then shows what's new. Passenger
needs:

- **a .NET SDK** for the projects you open (.NET 8 or later), which it builds and runs them with. Without one,
  Passenger names the one that is missing; its own language server, project host and debugger run on the .NET it
  carries, whatever the machine has;
- **Git**, for version control;
- **Node.js**, or **Bun** for a folder that uses it, for JavaScript, TypeScript, HTML, CSS, JSON,
  Dockerfiles and YAML; C#, XAML, GDScript and shaders do without them;
- for Godot games, **Godot 4** (its .NET build for C#), found from `GODOT`, the PATH or your applications, or named in
  Settings | Languages and Frameworks | Godot; Passenger is tested on Godot 4.7 and 4.8;
- for Blazor's WebAssembly debugging, **Chrome, Edge or another Chromium browser**;
- for containers, **a container engine running Linux containers** (Docker Desktop, Colima, OrbStack, Rancher Desktop,
  Podman or a remote engine).


## Your coding agent, using the IDE as you do

<picture>
  <source media="(prefers-color-scheme: light)" srcset="site/images/agent-light.webp">
  <img src="site/images/agent-dark.webp" alt="An agent in Passenger's terminal driving the Avalonia app being built over MCP: it starts the app under the debugger, finds its Water button, clicks it and reads the plants' moisture back, while the Live Visual Tree shows the button it clicked, now focused">
</picture>

Connect an AI coding agent such as Claude Code, Codex, GitHub Copilot or Antigravity to Passenger and it works through
the IDE, not just your files. It finds where things are declared and used, reads the warnings, and renames, fixes and
formats code as the IDE does. It builds, runs and tests, sets breakpoints, steps, reads and changes variables, applies
Hot Reload and profiles a run. It starts, debugs and stops a compose service or an Aspire resource and reads its logs,
traces and metrics, reads a web app's routes and live requests, runs the EF Core migrations, commits, resolves conflicts
and adds packages. When the program is an Avalonia or Windows Forms app, a Godot game, or a WPF or WinUI app on Windows,
it sees and drives it as a person testing it would, without taking your focus or your pointer, and through Passenger's
addon it changes scenes in your Godot editor, each change one step of Godot's Undo. As it connects, Passenger tells it
which tool does what, so you have nothing to explain.

There are two ways in, each a flag on Passenger's own executable:

- **`--mcp-attach`** joins the window you have open over the folder the agent works in, or on a folder inside it
  (`--mcp-attach PID` chooses one of Passenger's windows), so its breakpoints and stops show in your editor and its runs
  in your Run window; it never brings the window forward. Its first call opens the folder in Passenger, starting it if
  need be, and it never joins a window on an unrelated folder.

  The window asks you before it lets an agent in (Allow, Don't allow, or Always for this folder), unless you have turned
  on Settings | Agents | Enable MCP Server. It asks again before each call of a tool that changes anything, in your
  language: Allow Once for that call, Allow until Close for that tool until you close the window or open another folder
  in it, or Allow Always for that tool in this folder, which Settings | Agents takes back. An agent about to make several
  changes can ask once for every tool: Allow Once then lasts until it disconnects, and Deny keeps each tool asking. A
  question not answered within two minutes comes back to the agent as nobody having answered.
- **`--mcp FOLDER`** starts a Passenger of the agent's own with no window, over a folder or solution, for work it does
  alone. It asks nothing, so it suits an agent you leave to work while you are away.

Helpers of one agent that share its connection can each work in a Git worktree of its own: a question that names a file
or folder in another worktree of the repository is answered about that worktree's code, by a Passenger with no window
that ends once nobody asks it for a while, or by your own window if you have one there. Beside you, it reads only: a
change there needs a window of yours on that worktree to ask you in. A build or a test run is always of the folder that
is open, and says so.

Passenger finds the AI agents installed on your computer and offers once to connect them in one click, for this project
or everywhere; Settings | Agents lists each with Connect and Disconnect, and shows exactly what it changes first. If you
wrote rules for Passenger's tools in an agent, see [the names they have now](docs/agents.md#the-names-of-the-tools), and
above them [what an agent can see](docs/agents.md). To set one up by hand, the same page shows each agent's setup with
this copy's path filled in, each with a Copy button, and the website's [agents
page](https://passenger-ide.net/agents#setup) has the same setups: Claude Code, Claude Desktop, Codex,
GitHub Copilot, Antigravity, Grok Build, OpenCode, Pi and T3 Code. Passenger is
`/Applications/Passenger.app/Contents/MacOS/Passenger` on a Mac, `%LOCALAPPDATA%\PassengerIDE\current\Passenger.exe` on
Windows, and `~/.local/bin/passenger-ide` on Linux (`/usr/local/bin/passenger-ide` when installed for everyone). A
repository's `.mcp.json` gives it to everyone who works there with Claude Code or GitHub Copilot:

```json
{
  "mcpServers": {
    "passenger": {
      "command": "/Applications/Passenger.app/Contents/MacOS/Passenger",
      "args": ["--mcp-attach"]
    }
  }
}
```

Or add it for yourself:

```sh
# Claude Code
claude mcp add passenger -- /Applications/Passenger.app/Contents/MacOS/Passenger --mcp-attach
# Codex CLI
codex mcp add passenger -- /Applications/Passenger.app/Contents/MacOS/Passenger --mcp-attach
```

A call that takes a while (a build, a test run, a debug session waiting for a stop) tells the agent what it is doing
every 10 seconds when the agent asks for progress. With Settings | General | Diagnostics | Trace protocol messages on, `mcp.log`
in the logs folder has each agent's call, what it waited on and for how long.

This repository's own [`.mcp.json`](.mcp.json) runs [`tools/mcp.sh`](tools/mcp.sh), the script `just mcp` runs too: the
last Debug build with `--mcp` over this folder, run from a clone of the build so rebuilding Passenger never changes the
files under the agent's IDE.

## Building

Building needs the .NET 11 SDK (11.0.101 or a later 11.0 SDK, as [`global.json`](global.json) asks) and
`just`, the command runner. The tests need more:

- **the .NET 10 SDK** beside it, since the programs the debugger's tests debug ([`tests/Debuggees`](tests/Debuggees))
  and most projects the tests write run on .NET 10;
- **Git**, which the IDE runs for its Git features and the tests for theirs;
- on Linux, **the X11 and fontconfig libraries** [Passenger's Linux page](https://passenger-ide.net/linux) names, which
  the headless tests draw their text with too;
- **Node.js**, for the web languages' tests, which skip without it, saying why;
- **a container engine running Linux containers** (Docker Desktop, Docker Engine, Colima, OrbStack), for the container
  tests, which skip without one, saying why.

**Python 3** runs `just test` and the recipes that write or check generated files (`just icons`, `just file-icons`, `just themes`,
`just unicode-widths`, `just notices`, `just test-times`) and some of the macOS ones (`just app-icon`,
`just package-mac`, `just site-shots`). To use what you build, Passenger needs what a release needs
([installing](#installing)).

```sh
just build                 # Debug build; warnings are errors
just run [PATH]            # run it on a folder or solution (--theme dark|light, --look passenger, cubicle, harbour… or SOURCE::NAME)
just test [FILTER]         # every test, the IDE driven whole on Avalonia's headless platform, or those matching;
                           # the results in artifacts/test-results
just screenshot shell.png  # draw the main window to a PNG off-screen (--size 1600x1000 --scale 2)
just mcp [FOLDER]          # Passenger as an MCP server over a folder, from a clone of the last build
just publish osx-arm64     # a self-contained Release build (osx-x64, win-x64, win-arm64, linux-x64, linux-arm64 too)
just package-mac           # the macOS disk image, Apple Silicon (or osx-x64, Intel); signed with
                           # PASSENGER_SIGN_IDENTITY, else ad hoc
just package-win win-x64   # the Windows installer (or win-arm64), unsigned unless tools/package-win.sh's variables sign it
just package-linux         # the Linux archive with its install.sh (linux-x64, or linux-arm64), as site/linux.html uses it
just container-tools       # the tools Passenger debugs and profiles with inside a Linux container, where a build finds them
just notices               # fail naming any package THIRD_PARTY_NOTICES.md does not name
```

Every recipe sets `AVALONIA_TELEMETRY_OPTOUT=1`. Avalonia's build task (Avalonia.BuildServices, which every Avalonia
package brings) otherwise sends AvaloniaUI a record of each build: a machine id it keeps, hashes of the machine and
user names and of the project's name, the system, the IDE and the CI it ran under. It reads its opt-out only from the
environment, so set the variable yourself for a build outside `just` (`dotnet build`, an IDE's).

Packages come only from nuget.org (`nuget.config`), at the versions and content each project's `packages.lock.json`
pins, and on Windows and Linux only as nuget.org signed them (NuGet checks no signatures on macOS). A restore on your
machine updates a lock file when you add or change a package; commit it with the change, since CI restores only what
the lock files name.

The website is [`site/`](site), plain HTML and CSS that `just site` builds from [`site-src/`](site-src) (Astro pages
written once as Svelte components, each language's words from `tools/site-words`), deployed to
[passenger-ide.net](https://passenger-ide.net) when the Site workflow is run by hand.

## Contributing

Reporting a problem helps most. [`CONTRIBUTING.md`](CONTRIBUTING.md) says how, which issues welcome a pull request
(`help wanted`), and what working on Passenger needs.

## License

MIT (`LICENSE`). Third-party code and assets keep their own licenses, listed in `THIRD_PARTY_NOTICES.md`.
