# MSBuild

- `Passenger.Host` runs a process per SDK and global.json: a design-time build's global properties reach every build
  it runs, so never `UseAppHost=false`; a load problem crosses the server only through
  `ProjectDiagnostic.Logged`/`Read`; `hold` keeps design-time builds off while Passenger builds; a stale analyzer
  project's build is offered, never run (`AnalyzerBuilds.Stale`); file-based programs `ProgramFiles`; whether MSBuild
  reaches its nodes is `ProjectHosts.Nodes`, a round's left nodes ended only by `SessionProcesses`. It is compiled
  against a newer MSBuild than it may load: a member an old SDK's lacks (down to `HostWords.LeastSdk`) is named in
  `SaidByNewer` alone (HostMSBuildTests), and an exception out of a logger leaves a session's other builds waiting for
  ever, so its events go through `Hear`; MSBuild before 17 speaks with its nodes through BinaryFormatter, which the
  host's runtime has no more, so it builds without them (`DesignTimeBuilds.Formats`, #3698).
- **MSBuild**: a project built on another node comes back with no `Directory`, so an item's path is asked only through
  `DesignTimeBuilds.PathOf` (#2866); a path carries backslashes off Windows too (`BuildReads.Separated`); its locator
  takes DOTNET_ROOT's installation first (`Dotnet.Apart`); a Remove glob is unescaped twice (`ItemPaths`); a build
  through another spelling of a project's path deletes what the first wrote (an inherited PWD, #413, #537), and a
  reused node carries the earlier spelling; it keeps no idle node unless nice is 0; a target another build of the
  round failed is skipped with no error logged. Off Windows a VB build's `/define:` arrives with `/"`
  (`VisualBasicArguments`); a build's runtime configuration is two files with .NET 11's SDK, and a Debug build's
  `.runtimeconfig.dev.json` wins; one published with AOT has its limits in the Debug build too (`RuntimeSwitches`),
  which only a copy lifts (#3544).
