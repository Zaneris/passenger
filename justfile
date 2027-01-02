# Passenger's recipes. `just --list` shows them all.

set windows-shell := ["powershell.exe", "-NoLogo", "-Command"]

app := "src/Passenger.App"

# Avalonia's build task sends usage data from every build of an Avalonia project unless this is in the environment.
export AVALONIA_TELEMETRY_OPTOUT := "1"

# No MSBuild server for a recipe's dotnet (the SDK's switch, MSBuild's own): it outlives its build, keeping its nodes.
export DOTNET_CLI_USE_MSBUILD_SERVER := "0"
export MSBUILDUSESERVER := "0"

# The checkout as the disk names it, for recipes' shells and dotnet, which take a PWD naming their folder as its path.
export PWD := justfile_directory()

# Build everything (Debug). Warnings are errors. Its MSBuild nodes end with it, as several worktrees' idle ones held
# gigabytes between builds.
build:
    dotnet build -nodeReuse:false

# The suite dealt to several test processes at once (ProcessAlone and unit tests too), then Alone in one
# (tools/test-run.py; artifacts/test-results/local). PROCESSES is PASSENGER_TEST_PROCESSES, else half the processors
# (at most 20, 1 per 3 GB, 1 per 2 GB free past 2 GB; 1 runs one dotnet test). --gate or --report picks a lane; --no-build
# skips the build; --plan shows the deal.
# Every test, headless: just test [FILTER] [PROCESSES] [--gate | --report] [--no-build] [--plan]
test filter="" processes="" *args:
    python3 -I tools/test-run.py {{ quote(filter) }} {{ quote(processes) }} {{args}}

# Every comment held to its limit, a file's or type's 10 lines, a member's 5, a body's 1: just comments [PATH...]
comments *paths:
    python3 -I tools/check-comments.py {{paths}}

# Rewrite TestTimes.json, by which CI deals each system's tests to its shards, from CI runs: just test-times NEWEST [RUN...]
test-times +runs:
    python3 -I tools/test-shards.py update {{runs}}

# Each argument reaches the IDE whole, a path with a space or a $(…) as it was typed.
# Run the IDE (Debug, JIT): just run [--theme dark|light|system]
[unix]
[positional-arguments]
run *args:
    dotnet run --project {{app}} -- "$@"

# Run the IDE (Debug, JIT), its arguments read again by PowerShell: just run [--theme dark|light|system]
[windows]
run *args:
    dotnet run --project {{app}} -- {{args}}

# --window-buttons draws in macOS's traffic lights, which the off-screen window lacks (Windows' and Linux's are the bar's).
# Draw the main window off-screen to a PNG: just screenshot out.png [--size 1600x1000] [--scale 2] [--theme light] [--window-buttons]
[unix]
[positional-arguments]
screenshot path *args:
    dotnet run --project {{app}} -- --screenshot "$@"

# Draw the main window off-screen to a PNG, its arguments read again by PowerShell: just screenshot out.png [...]
[windows]
screenshot path *args:
    dotnet run --project {{app}} -- --screenshot {{path}} {{args}}

# As the packages publish it, at the release's version (tools/release-common.sh): precompiled with ReadyToRun for startup,
# only the packages the lock files pin. The inner sh is named publish, which its failures say.
# A self-contained Release build for one platform: just publish osx-arm64 | osx-x64 | win-x64 | win-arm64 | linux-x64 | linux-arm64
[unix]
publish rid:
    sh -c '. tools/release-common.sh && version=$(release_version .) && publish_app . "$1" "$version"' publish {{ quote(rid) }}

# A self-contained Release build for one platform, by Git's sh: just publish win-x64 | win-arm64 | ...
[windows]
publish rid:
    $sh = (Get-Command sh -ErrorAction SilentlyContinue).Source; if (-not $sh) { $sh = Join-Path (Split-Path (Split-Path (Get-Command git).Source)) 'bin\sh.exe' }; & $sh -c '. tools/release-common.sh && version=$(release_version .) && publish_app . $1 $version' publish {{rid}}

# The package Passenger.WindowsForms into artifacts/package, with the native entries this machine builds: just pack-forms [a folder of the other systems', by <rid>/]
pack-forms entries="":
    dotnet pack src/Passenger.FormsPackage -c Release -o artifacts/package -p:ContinuousIntegrationBuild=true {{ if entries == "" { "" } else { "-p:EntriesFolder=" + absolute_path(entries) } }}

# Passenger's container tools (its debug adapter and process lister, run inside a Linux container) self-contained for one
# system into artifacts/container-tools/<rid>/, where a dev build finds them; --archive also packs the release's
# Passenger-container-tools-<rid>.tar.gz. No RID: the glibc one for the container engine's processor.
# just container-tools [linux-x64|linux-arm64|linux-musl-x64|linux-musl-arm64] [--archive]
[unix]
container-tools *args:
    tools/container-tools.sh {{args}}

# The container tools, by Git's sh: just container-tools [RID] [--archive]
[windows]
container-tools *args:
    $sh = (Get-Command sh -ErrorAction SilentlyContinue).Source; if (-not $sh) { $sh = Join-Path (Split-Path (Split-Path (Get-Command git).Source)) 'bin\sh.exe' }; & $sh tools/container-tools.sh {{args}}

# The Vim that VimTests compares Vim mode with, built from its release into artifacts/vim/<version>/ (tools/vim.sh).
[unix]
vim:
    tools/vim.sh

# Passenger's debug relay (Rust) for Android (arm64, x64), iOS (devices, Apple Silicon simulators) and Mac Catalyst into
# artifacts/debug-relay/<rid>/, which the app carries under debugger/relay/; macOS with Xcode, the Android workload and
# rustup's targets for each (tools/debug-relay.sh names them).
# just debug-relay [android] [apple]
[unix]
debug-relay *args:
    tools/debug-relay.sh {{args}}

# The app signed ad hoc, or with PASSENGER_SIGN_IDENTITY and then, with PASSENGER_NOTARY_PROFILE, the app and the image
# notarized and stapled, and checked mounted; --dry-run writes what those two would run instead.
# The macOS disk image, artifacts/package/Passenger-macos-arm64.dmg (Apple Silicon) or -x64.dmg (Intel, checked under
# Rosetta on Apple Silicon), its app zipped beside it as the portable build, and Passenger-duckdb-osx-arm64.tar.gz (or
# -x64), DuckDB's engine a release downloads: just package-mac [osx-arm64|osx-x64] [--dry-run]
package-mac *args:
    tools/package-mac.sh {{args}}

# Passenger's Windows installer, packed by Velopack's vpk: per user, no administrator, a Start menu entry, Open With
# for .sln, .slnx and .csproj, uninstalled from Settings > Apps, signed as tools/package-win.sh says. Beside it the
# portable build, Passenger-duckdb-win-x64.zip (or -arm64) and the debugger's host for another processor
# (win-x64's Passenger-debugger-win-x86.zip, win-arm64's -win-x64.zip), the two a release downloads: just package-win [win-x64|win-arm64]
[unix]
package-win rid="win-x64":
    tools/package-win.sh {{rid}}

# The Windows installer, by Git's sh: just package-win [win-x64|win-arm64]
[windows]
package-win rid="win-x64":
    $sh = (Get-Command sh -ErrorAction SilentlyContinue).Source; if (-not $sh) { $sh = Join-Path (Split-Path (Split-Path (Get-Command git).Source)) 'bin\sh.exe' }; & $sh tools/package-win.sh {{rid}}

# Passenger for Linux: one passenger/ folder (the app, its launcher, install.sh and the desktop entry with its icon) in
# artifacts/package/Passenger-linux-x64.tar.gz or -arm64.tar.gz, unpacked and checked, as installed and as a portable copy,
# with Passenger-duckdb-linux-x64.tar.gz (or -arm64), DuckDB's engine a release downloads.
# On Linux or macOS: just package-linux [linux-x64|linux-arm64]
[unix]
package-linux rid="linux-x64":
    tools/package-linux.sh {{rid}}

# Passenger's own icons (Passenger.icns, passenger.png, Passenger.ico) from Assets/passenger.svg; macOS, by sips.
app-icon:
    tools/app-icon.sh

# Rewrite the generated themes (Sorbet.json and the rest) from the palettes in tools/themes.py, contrast checked, into a
# source's folder, their pictures too: a checkout of Zaneris/passenger-themes, or the tests' copy (tests/Passenger.Tests/Themes);
# and the themes Passenger carries (Cubicle) into its built-in source.
themes folder="tests/Passenger.Tests/Themes":
    python3 -I tools/themes.py {{ quote(folder) }}
    python3 -I tools/theme-pictures.py {{ quote(folder) }}
    python3 -I tools/themes.py src/Passenger.App/Theme/BuiltIn

# Rewrite src/Passenger.Workspace/GodotShaderTypes.json, Godot's shading language as its sources at one commit say it
# (tools/godot-shader-types.py).
godot-shader-types:
    python3 -I tools/godot-shader-types.py

# Rewrite src/Passenger.Workspace/GodotDefaultTheme.json, Godot's default theme as its sources at one commit say it
# (tools/godot-theme.py).
godot-theme:
    python3 -I tools/godot-theme.py

# Rewrite src/Passenger.Workspace/GDScript/GodotRenames.json, the Godot 3 names Godot 4's GDScript analyzer hints at, as
# its sources at one commit say them (tools/godot-renames.py).
godot-renames:
    python3 -I tools/godot-renames.py

# Rewrite tests/Passenger.Tests/RiderKeymaps.json, the keys Rider's keymaps give the actions RiderKeymaps.cs names, from
# an installed Rider (tools/rider-keymaps.py): just rider-keymaps [RIDER.app]
rider-keymaps rider="":
    python3 -I tools/rider-keymaps.py {{ quote(rider) }}

# Rewrite Theme/Icons.axaml from the list in tools/icons.py (fetches any icon not yet cached).
icons:
    python3 -I tools/icons.py

# Rewrite what of WebView2's members nobody answers off Windows (src/Passenger.WebView2/Face.g.cs), and the list its tests hold
# them to, from Microsoft's package as restored.
webview2-face:
    python3 -I tools/webview2-face.py

# Rewrite Theme/FileIconSet.axaml, the File Icons set's shapes, from the list in tools/file-icons.py.
file-icons:
    python3 -I tools/file-icons.py

# Rewrite the C# of Aspire's resource service protocol (src/Passenger.App/Aspire/Protocol) from its .proto, with protoc
# from a pinned Grpc.Tools fetched into artifacts/aspire-protocol (tools/aspire-protocol.py).
aspire-protocol:
    python3 -I tools/aspire-protocol.py

# Fail naming any package the solution restores, Roslyn's server carries or dotnet-tools.json pins that the notices miss.
notices:
    python3 -I tools/check-notices.py

# What Windows told tests/Win32Asks of its theme and its faces, as the Windows Forms layer carries it (tools/win32-facts.py).
win32-facts folder:
    python3 -I tools/win32-facts.py {{folder}}

# Every pin against its newest release on its channel, held or not and why (tools/versions.py, tools/versions.json):
# --check fails on a newer release no hold covers, a hold past its date or a vulnerable version; --pins asks nothing.
versions *args:
    python3 -I tools/versions.py {{args}}

# Rewrite where modern .NET has each type of .NET Framework's, from both's reference assemblies (tools/framework-types.py).
framework-types:
    python3 -I tools/framework-types.py

# Rewrite the terminal's table of wide characters from the Unicode Character Database (tools/unicode-widths.py).
unicode-widths:
    python3 -I tools/unicode-widths.py

# Rewrite the tables a GDScript identifier is read by, its characters and its spoof check, from Unicode's security and
# character data (tools/unicode-identifiers.py).
unicode-identifiers:
    python3 -I tools/unicode-identifiers.py

# Rewrite the table of how each letter of a cursive script joins its neighbours, by which the terminal places the kashidas
# that widen an Arabic word, from the Unicode Character Database (tools/unicode-joining.py).
unicode-joining:
    python3 -I tools/unicode-joining.py

# Rewrite each language's plural rules, the script each language is likely written in, and how each language Passenger
# carries joins a list and writes a while's and a size's units, from the Unicode CLDR (tools/cldr.py).
cldr:
    python3 -I tools/cldr.py

# Bring every translation (xlf/Name.<culture>.xlf beside each .resx) in step with its English, write the desktop's words
# into tools/linux and tools/mac, and count what each language lacks (tools/words.py); --check writes nothing and fails
# as a release does, naming each word unfinished, review an agent's commit marked and desktop file out of step; --notes
# X.Y.Z fails as X.Y.Z's release does, naming each language whose notes are unfinished or of an earlier English, --stamp
# saying the languages named follow it: just words [--add LANGUAGE | --check | --notes X.Y.Z [--stamp LANGUAGE...]]
words *args:
    python3 -I tools/words.py {{args}}

# A translator's tool (tools/xlf.py, docs/translating/README.md): each area's units by state, a language's units to
# translate as JSON and written back, and the checks of a translation the build and the guide make:
# just xlf [status LANG | export LANG [--file NAME | --area AREA] | import LANG FILE [--reviewed] | check LANG [--notes]]
xlf *args:
    python3 -I tools/xlf.py {{args}}

# Run from a clone of the last build, so rebuilding Passenger never changes the files under it (tools/mcp.sh).
# Passenger as an MCP server over a folder, its tools on standard input and output: just mcp [FOLDER]
mcp folder="":
    @tools/mcp.sh {{ quote(folder) }}

# Its server is kept for the folder's next calls, so the language server loads once; it ends after 20 idle minutes or at
# just mcp-call FOLDER --stop, and just mcp-call FOLDER lists the tools.
# One MCP tool called over a folder from the shell (tools/mcp-call.py): just mcp-call FOLDER TOOL ['{"name": value}' | -]
[unix]
mcp-call folder tool="" arguments="":
    @python3 -I tools/mcp-call.py --from {{ quote(invocation_directory()) }} {{ quote(folder) }} {{ quote(tool) }} {{ quote(arguments) }}

# Windows Forms' own unit tests, fetched at their commits into artifacts, run over Passenger's layer, and what is worse or
# better than the base of today named (tools/forms-own-tests/run.py): by hand alone, as no workflow, release or test runs it
[unix]
forms-own-tests *args:
    @python3 -I tools/forms-own-tests/run.py {{args}}

# Clones the real Godot projects of tools/godot-projects.json outside the repository and sweeps each through a headless
# Passenger after just build, writing a report (tools/godot-sweep.py): just godot-sweep [--godot GODOT] [NAME...]
[unix]
godot-sweep *args:
    @python3 -I tools/godot-sweep.py {{args}}

# Retake the site's pictures after just build (macOS; tools/site-shots/shots.py), several scenes at once, a page's main one
# in English and every language of the site (site/images/TAG/), or in the languages named alone; it ends naming those that
# show another thing than the committed ones, which alone it changes. --compare-starts lists what a window changed to a
# theme or language draws otherwise: just site-shots [--language TAG]... [--at-once N] [--compare-starts] [SCENE...]
[unix]
site-shots *args:
    python3 -I tools/site-shots/shots.py {{args}}

# passenger-ide.net built into site/ (tools/site.py) from site-src, in each language from tools/site-words/site.<lang>.xlf,
# brought in step first, its packages restored locked by npm ci; --check writes nothing and fails naming each file of
# site/ the build makes otherwise, each unit or card out of step, any script but the site's own, each link leading
# nowhere and each page wider than a phone's screen (Chrome, 320, 360 and 390 wide, macOS); --widths measures site/ as
# it stands, at those widths or the ones given, building nothing: just site [--check | --widths [WIDTH...]]
site *args:
    python3 -I tools/site.py {{args}}

# The site's words in each language Passenger carries (tools/site-words.py): each language's tools/site-words/site.<lang>.xlf
# in step with the English pages just site built, untranslated units listed and put, the share cards drawn; --check writes
# nothing and fails naming each unit or card out of step and each translation whose markup is not its English's:
# just site-words [--check | todo LANG | put LANG FILE | cards]
site-words *args:
    python3 -I tools/site-words.py {{args}}

# Retake the first start's pictures of each theme Passenger carries, src/Passenger.App/Assets/FirstStart, after just build
# (macOS), as the version moves: just first-start-shots
[unix]
first-start-shots:
    python3 -I tools/site-shots/shots.py first-start
