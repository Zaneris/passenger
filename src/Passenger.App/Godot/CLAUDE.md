# Godot

- **Godot code.** `GodotScenes`, `GodotSceneIndex` (never a walk of every file on the window's thread), the
  extension's `GodotChecks` and `GodotKinds`. GDScript is Godot's parser and analyzer, ported (`GDScriptTree`,
  `GDScriptAnalyzer`; a name `GDScriptTokenizer.IsIdentifier`, a light read `GDScriptScan`): a newer Godot's warning
  is gated on `GodotEngineApi.Version`, an error said only where sure (`GDScriptAnalyzer.Knows`, `Sure`); a GDScript
  session starts no Godot editor (`WebLanguages.AskGodot`); `GDScriptFormatter` refuses unless `Differs` finds the
  same tokens, and Reformat never runs `OrderParts`; moved code asks `GDScriptEffects`. An engine's companion files
  (`.uid`, `.import`, Unity's `.meta`) go with their file only through `CompanionFiles`; a move in a Godot project
  follows through `CSharpAssist.GodotFollowAsync`, a copy `GodotCopiedAsync`; binary scenes `GodotBinaryResource`;
  text typed for a scene `GodotVariantText`, never `GodotFile`; shader marks `GodotShaderChecker`; the person's Godot
  editor is asked through `GodotIdeLink`, never Passenger's headless editors.
- **Godot, running.** It starts .NET through hostfxr with no startup hook, so Hot Reload goes through the debugger,
  never dotnet watch; its assembly comes from a stream (no `Location`); its .NET host rolls forward only to released
  runtimes; a pre-release says 4.8 while its SDK is 4.8.0-beta.2: compare versions as numbers. It writes under the
  user's folders: a test gives it HOME/APPDATA of its own and always `--headless` (`GodotExecutables.HidGamepads`).
  Windows' .exe writes to no console (`GodotConsole`). Its editor on macOS builds with /usr/local/share/dotnet/dotnet
  but runs on DOTNET_ROOT's .NET: every start that builds takes `GodotEditorDotnet.For` (#1715). Its headless editor
  writes project.godot and its own files into the project, which `GodotScripts` puts back; without a .sln Godot
  rewrites the csproj as it makes a C# script.
- **Godot's wire** (`GodotGame`, `GodotIdeLink`). `scene:inspect_objects`, `Object.get` and `in` run a script's
  getters (`ClassDB.class_get_property` reads none); its debug peer takes only `[name, thread id 1, data]`, and its
  JSON reads every number as a float; an `evaluate` in a frame with no instance, or a `break` while stopped, lets the
  game go on. Passenger's helper comes in only once the game has run its loop (`GodotGame.LoopedAsync`); Stop ends a
  game before its debug session: wait for both; an agent's call has one limit (`GodotGame.Within`).
- **Godot's packages and addon.** Godot.NET.Sdk reads `GodotProjectDir` in its props (`GodotProject.WhyNotBuiltFor`);
  its GodotSharp packages differ from nuget.org's (NU1403), so `tests/GodotGraphs` never restores one a Godot ships.
  GodotTools' `_Build` runs before any addon's (`SkipBuildBeforePlaying`); an `EditorDebuggerPlugin` never captures
  Godot's own messages; a static function named after an Object virtual fails the whole script.
