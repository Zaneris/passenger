# Building and running

MSBuild itself is src/Passenger.Host.

- **Build and run.** `LaunchPlan` is the one resolution for Run, Debug, Profile, Hot Reload and a debugged test host.
  A list of run configurations takes each row from `MainWindow.Listed` (its name, state, why it can't run), in
  `ListedConfiguration.Ordered`'s order.
  Every start of a configuration goes through `BuildRunController.WithStepsAsync` (what it runs before and after itself);
  a shell command's is worked out by `ShellCommands` over Core's `ShellScripts`, its script always a file; it and a
  package's script run in a console of their own, never the Run window's (`RunsBeside`), the window's tabs shown only
  through `ShowBeside`. A work that starts a program or builds is in `ActionWork.Starts`, which Stop ends, no other.
  The build configuration and platform are one choice (`BuildConfigurationChoices`): command lines take it through
  `WorkspaceModel.BuildArgumentsFor`/`PublishArgumentsFor`, evaluations through `ProjectModels.Properties`/`Each`,
  never a `-c` written elsewhere; an MSBuild question is `MSBuildQuestions.AskAsync`, never a `-getProperty` of one's
  own, a build's switches by the folder's SDK `BuildOutput.TakenBy`; a start reads the projects as written
  (`ProjectSession.ProjectsAsWrittenAsync`, `WorkspaceOfAsync`), never `session.Workspace`; a program's runtime
  configuration is read only through `RuntimeConfig` (its `.dev.json` laid over it), a start's
  `LaunchPlan.Configured`, and what a build turned off is turned on only in a `ConfigurationCopy`, never for Run or
  Debug (#3547). Every console goes through `ConsoleSink.PumpAsync` and `OutputView.ConsoleEditor`, its settings in force for every one by `OutputView.UseLimit`/`UseSize`, following its end only while it stands there (`OutputView.Follows`), its text searched where it stands (`IFindsText`), its links
  `ConsoleLinks`; a Node script runs by its own package manager (`ScriptRuns`), never npm for another's package; a
  configuration's working folder `RunConfiguration.WorkingFolderOf`; a program's need of a terminal `TerminalNeeds`,
  Run with Hot Reload there attached quietly, never under dotnet watch; a Passenger it launches keeps its state in
  `sandbox/`. Godot: `GodotLaunch`, `GodotGame`; a new C# game targets the newest .NET its Godot builds
  (`GodotEditorDotnet.TargetsOf`), never Passenger's own; the Game window is an owned window, never a child; export
  templates only from a `.tpz` the person picks. Mobile: whether this machine builds Android `AndroidHosts`; every
  workload install through `MainWindow.InstallWorkloadsAsync`; an app on a device a `LaunchPlan.Device`
  (`DeviceLaunches`, `DeviceChoices.InForce`); Android only through the workload's `ComputeAvailableDevices`,
  `DeployToDevice` and `ComputeRunArguments`; an Apple start reads its app only through `AppleBuilds.ReadAsync`, never
  `_ReadAppManifest` (`AppleSimulators`, `MacCatalystApps`).
- **ASP.NET on .NET Framework**: a web application project (`ProjectModel.IsWebApplication`) and a web site of no project
  file (`WebSite`) are served by `IisExpress`, their addresses only from `WebServing` and `ServedApp`: IIS Express by a
  configuration of Passenger's own in its cache, never the person's applicationhost.config, else Passenger's own host
  (`WebHost` in src/Passenger.NetFramework, its x86 twin for 32 bits). IIS Express is native, so Debug starts it told that
  it loads .NET Framework (`LaunchArguments.HostsNetFramework`), before its first managed code.
- **Runs of services.** `ServiceRun` is the one model: Debug, Attach, Restart and Profile written once; one start at a
  time; Stop ends every session and recording before the programs go. A person's Stop is `ProgramStop`, which asks
  through `ChildProcesses.AskToEnd` (a start made askable by `LaunchPlan.Asked`), never `Kill`; `End()` only where a
  window, folder or tab closes. A start that waits for what runs to end goes through `BuildRunController.EndsAsync` or
  `RestartsAsync` (it says so, takes a second press, gives way to a later start), never a bare wait on `Ended`.
- **The Run window's Telemetry** follows a start, or the part shown, through `RunTelemetry` (`RunPane.Follow`): its
  metrics read only while seen (`TelemetryPane`), its records by its dashboard. A log, span or metric leads to its code
  by `TelemetryNavigation` alone: the line its record names as the console finds it (`TelemetryView.WrittenAtAsync`),
  else the calls the extension's `TelemetrySites` finds, a file parsed only where Roslyn's name index has a name for it.
- **Android**: a framework given to `msbuild -restore` reaches the projects referenced (`AndroidDevices.ListAsync`
  restores with none); adb shell's exit status is the device command's own (`AndroidApp.PutIn`); the installer is
  given `AndroidFolders.Jdk`, never JAVA_HOME's; clear only an `am set-debug-app` of one's own. AndroidDeviceTests
  needs `platforms;android-37.0`, a JDK, an AVD and `just debug-relay android`.
- **Native AOT**: what the AOT compiler finds in the folder's programs is `AotReadiness`' alone, held in `Now`: looked at
  after a build, one program at a time in the whole process, giving way to every start (`GivenWayTo`). Its arguments come
  from the project host (`AotArguments`) over what the build made, so nothing is compiled, restored or looked for beyond it,
  no linker either; the compiler has no way to analyse alone, so `AotCompiler` ends it once its scan's whole graph was read from a
  `WrittenPipe`, never the disk (a hundred bytes a link, millions of them), in a process that ends with the look
  (`AotReading`, src/Passenger.AotReader), never the IDE's own, whose heap it left hundreds of megabytes larger. What it finds in a package stands at the calls
  that bring it in by the graph's own rules (`AotCalls`: a node of two askers needs both), never by a shortest way or a
  package's name, and what no one call brings at the reference; the text it was found in is the last build's (`AotEntry`). What Problems,
  Publish and an agent are told of it all is `AotProblems`' one list, what the SDK lacks of the system's to publish (`MissingAotTools`, asked of the SDK's own
  target, never a search of one's own; macOS's stand-in clang never started) and an endpoint whose JSON isn't known too
  (`JsonEndpoints`, said only where the app's JSON options are all read). Without
  `_IsPublishing`, ASP.NET's assemblies are missing from them, and the compiler then finds nothing without a word.
  On Windows a publish offers the package Passenger.AotLinker (`BuildRunController.OfferAotLinkerAsync`, `AotLinkerPackage`) on every machine
  alike, never asking whether Visual Studio is there; "without it" is kept by `PublishMemory`. The package itself is `src/Passenger.AotLinker`
  (LLVM's linker, the start-up crate, `names/` for the import libraries) and `tools/Passenger.AotLinker.Build`, held by
  `tests/Passenger.AotLinkerTests` in the workflow aot-linker.yml, which each new .NET is run through: a fault there links without a word.
