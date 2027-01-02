# Unity

- **Unity.** Text assets are read only through `UnityAssetFile`, held by `UnityAssetIndex` (rereads shared with
  Godot's scenes, `ReadInTurn`) and asked through `UnityAssets`; the extension's `UnityNames`, `UnityStored` and
  `UnityMember` say what code they reach. ShaderLab is `ShaderLabFile`, its words `ShaderLabCommands`. A project is
  made by `UnityNewProjects`, a script by `UnityScripts` with its `.meta` (`CompanionFiles.UnityMade`), packages
  changed through `UnityManifest.With`, registries asked through `UnityRegistries`, players exported through
  `BuildRunController.ExportUnityAsync` where `UnityPlatforms.Judge` finds CoreCLR's. Kept Play-mode values, counters
  and property pickers are one mechanism with Godot's (`ITunedGame`, `IMonitoredGame`, `GodotResourcePicker`); a
  change in the person's editor is one named Undo (`PassengerEditing`). An editor is found only through
  `UnityEditors.Installed` (Unity Hub's folders, and what the Hub keeps, `UnityHub`), Unity's user folders through
  `UnityUserFolders`. A registry's login is Unity's own (`UnityLogins`), given to a request of that registry alone and
  told to nobody; a Git package's address is `UnityGitAddress`; the manifest's registries, pins and testables are
  changed only through `FolderPackages.UnityChangeAsync`. A shader's property is found across its includes by
  `UnityShaderNames`, HLSL's names by `HlslText`; what ShaderLab a Unity takes is asked of its own compiler, in batch
  mode, never of a page.
- **Unity** loads script assemblies from memory, a package's PDB named relative to the project (`OwnCode.PathsFrom`,
  `BuiltSources`). From 7000.0.0a23 it compiles through MSBuild, writing its own project files
  (`ProjectFiles.ByUnity`): the folder is read in the configuration Unity last compiled in
  (`UnityProject.CompiledAs`); a start that shows nothing takes `UnityPrograms.Windowless`. An imported asset's ids
  are in nothing of the project's text; a lifecycle method of Passenger's package stands in a partial type (UAC0031)
  and a type of it with statics takes `[NoAutoStaticsCleanup]`, cleaning up by hand (UAL0010), both caught only by a
  real editor; an object in Play mode is found outside it only by the id its scene gave it as Play began;
  `-nographics` records no profiler frames. Unity's profiler is turned on only by the package's `PassengerFrames` and
  `PassengerCounters`, each letting go by itself once nobody reads, the person's own recording left as it was.
