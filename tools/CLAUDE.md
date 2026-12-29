# Tools, builds, releases and the site

- **A supported program's version is written once**, in `tools/supported-versions.json` (code reads the generated
  `SupportedVersions`; ToolsRulesTests holds every other place to it); Aspire's lines through `AspireVersions`
  (`SupportedVersions.Aspire`), its pins held to `tested`; holds stay in `tools/versions.json`, one until right after
  a release naming it in `after`.
- **Every dependency, icon or asset has an open-source licence and an entry in `THIRD_PARTY_NOTICES.md`** in the same
  change (`just notices`; a new SPDX text in `tools/Passenger.Notices/Licenses`; a package inside Roslyn's server in
  its table). MIT first. The owner's exceptions: Visual Studio Telemetry and Utilities.Internal inside Roslyn's
  server, and the TextMate bundle licence.
- **Build and tools.** `tests/BlazorGraphs`' lock files hold what the SDK implies, so a servicing SDK moves them
  (NU1004, #2671): never commit the two a build rewrites. Rust crates take cargo from CARGO_HOME, `~/.cargo`, else the
  PATH (`FindCargo`, CargoTargetsTests); cargo's `strip = true` can leave an Apple dylib dyld refuses
  (`src/Cargo.targets`). dash gives a `&` command the null device for input (`tools/mcp.sh`). A Python tool runs on
  3.9 and up, sets its output to UTF-8 by the two `reconfigure` lines, puts a module it loads from a file in
  `sys.modules` first, and reads a file's name only from a list it made, a named folder through `tools/unlinked.py`
  (ToolsRulesTests). The carried schemas hold Passenger's patches (`WebServers/schemas`, CarriedSchemasTests). A
  question to MSBuild of what an Apple app needs is a design-time build, or MAUI draws the app's images into `obj`
  beside a build.

## Commands

Each recipe's comment in the `justfile` says what it does and takes. What it doesn't say:

- `just icons`, `file-icons`, `themes`, `cldr`, the `unicode-` ones, `aspire-protocol`, `godot-shader-types`,
  `godot-theme`, `win32-facts`, `framework-types` (a new .NET is a line of its `RELEASES`) and `app-icon` regenerate: what each makes comes only from its recipe, never by hand.
- `just words --check` is a release's gate: it fails on any unfinished word, on a unit an agent marked as a person's
  review, and on one left in English. `just notices` and `just versions --check` are gates too.
- `just first-start-shots` is retaken in a version bump's commit (FirstStartPicturesTests); `just test-times` deals CI's shards.
- `just package-mac` signs by PASSENGER_SIGN_IDENTITY and notarizes by PASSENGER_NOTARY_PROFILE when set, else ad hoc.

## Builds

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

## Releases and the site

A security report is handled by `SECURITY.md`'s steps in its private advisory, never a public issue. Releases: `ci.yml`
and `release.yml` (from a `vX.Y.Z` tag, its body `docs/release-notes/X.Y.Z.md`, refused while a word or a language's
notes are unfinished: `just words --check`, `just words --notes X.Y.Z`) call `test.yml`; a published release is told to
Homebrew, WinGet and the AUR by `tools/package-managers.sh` (#1457). A preview is the tag `vX.Y.Z-preview.N` alone
(`release_kind` in `tools/release-common.sh`; #3845): the same files, notes in English only, a pre-release that no
package manager is told of; a stable security release needs a new preview the same day, as one never gets it otherwise.
`site/` is passenger-ide.net, plain HTML and CSS
loading only its own files (CSP 'self'), built by `just site` from `site-src` (its words from the `.xlf` files by
`tools/site-words/reading.json`), never `site/*.html` edited by hand, each page with its own title, description,
canonical, Open Graph tags and `sitemap.xml` entry, none scrolling sideways from 320 px up; what it says of agents is
led by plain examples, "MCP" a short note alone (#2836); deployed by hand (the Site workflow).
