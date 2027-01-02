using System.Collections.Concurrent;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Run;
using Passenger.App.Unity;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>A Unity project and Passenger's package in its Unity Editor, stood in for here as the package speaks its link (no
/// Unity needed): Install Passenger's Unity Package writes the package into the project's Packages folder; the editor links
/// to the window, which then plays, pauses and stops it from the actions and from the toolbar's Unity Editor configuration,
/// shows its console in the Run window once it played it and whenever asked, refuses to profile that configuration, builds
/// and runs the project's player through it, runs the project's tests in it, shows the scenes it plays in the Live Visual
/// Tree, takes Hot Reload by its own reload, and opens a script the editor asks it to at its line.</summary>
public sealed class UnityEditorLinkTests
{
    [AvaloniaFact]
    public void The_Unity_Editor_linked_through_Passengers_package_plays_pauses_and_stops_from_here_and_opens_its_scripts_here()
    {
        string project = PathNames.Canonical(TestFolders.Create("unity-link-"));
        Directory.CreateDirectory(Path.Combine(project, UnityProject.Assets, "Scripts"));
        Directory.CreateDirectory(Path.Combine(project, UnityProject.Packages));
        TestFolders.Write(project, UnityProject.VersionFile, $"m_EditorVersion: {SupportedVersions.Unity.Tested}\n");
        TestFolders.Write(project, "Assets/Scripts/Mover.cs", "using UnityEngine;\n\npublic class Mover : MonoBehaviour\n{\n    private void Update()\n    {\n    }\n}\n");
        // A test assembly of the editor's as Unity's Visual Studio Editor package writes its project.
        TestFolders.Write(project, "Assets/Tests/Probe.Tests.asmdef", """{ "name": "Probe.Tests", "precompiledReferences": ["nunit.framework.dll"], "includePlatforms": ["Editor"] }""");
        TestFolders.Write(project, "Assets/Tests/MoverTests.cs",
            "using NUnit.Framework;\n\npublic class MoverTests\n{\n    [Test]\n    public void Moves()\n    {\n    }\n\n    [Test]\n    public void Stops()\n    {\n    }\n}\n");
        TestFolders.Write(project, "Probe.Tests.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <ProjectCapability Include="Unity" />
              </ItemGroup>
              <PropertyGroup>
                <TargetFramework>netstandard2.1</TargetFramework>
                <EnableDefaultItems>false</EnableDefaultItems>
                <DefineConstants>UNITY_EDITOR;UNITY_EDITOR_ONLY_COMPILATION</DefineConstants>
              </PropertyGroup>
              <ItemGroup>
                <Compile Include="Assets/Tests/MoverTests.cs" />
                <None Include="Assets/Tests/Probe.Tests.asmdef" />
              </ItemGroup>
            </Project>
            """);
        // A Play Mode test assembly as Unity's MSBuild mode writes its project, beside its sources, saying itself it holds tests.
        TestFolders.Write(project, "Assets/PlayTests/SpawnerTests.cs", "using NUnit.Framework;\n\npublic class SpawnerTests\n{\n    [Test]\n    public void Spawns()\n    {\n    }\n}\n");
        TestFolders.Write(project, "Assets/PlayTests/Probe.PlayTests.gen.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <ProjectCapability Include="Unity" />
              </ItemGroup>
              <PropertyGroup>
                <TargetFramework>netstandard2.1</TargetFramework>
                <EnableDefaultItems>false</EnableDefaultItems>
                <IsUnityTestAssembly>true</IsUnityTestAssembly>
              </PropertyGroup>
              <ItemGroup>
                <Compile Include="SpawnerTests.cs" />
              </ItemGroup>
            </Project>
            """);
        // An editor test assembly of that mode read before Unity writes the imports its symbols come from: its own word runs it in Edit Mode.
        TestFolders.Write(project, "Assets/EditorTests/BuilderTests.cs", "using NUnit.Framework;\n\npublic class BuilderTests\n{\n    [Test]\n    public void Builds()\n    {\n    }\n}\n");
        TestFolders.Write(project, "Assets/EditorTests/Probe.EditorTests.gen.csproj", """
            <Project Sdk="Microsoft.NET.Sdk">
              <ItemGroup>
                <ProjectCapability Include="Unity" />
              </ItemGroup>
              <PropertyGroup>
                <TargetFramework>netstandard2.1</TargetFramework>
                <EnableDefaultItems>false</EnableDefaultItems>
                <IsUnityTestAssembly>true</IsUnityTestAssembly>
                <UnityPlatformInclude>Editor</UnityPlatformInclude>
              </PropertyGroup>
              <ItemGroup>
                <Compile Include="BuilderTests.cs" />
              </ItemGroup>
            </Project>
            """);
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = TestFolders.Create("unity-link-state-"), Autosaves = false, StartsLanguageServer = false };
        window.Show();
        window.Confirm = (_, _, _) => Task.FromResult(true);
        window.KeepLayout();
        window.OpenFolder(project);
        Ui.Settle();
        try
        {
            Ui.WaitFor(() => window.Session.Workspace?.Unity is { } unity && PathNames.Same(unity, project) && window.Session.Workspace.Projects.Count == 3,
                () => $"the folder to be read as a Unity project with its three test projects ({window.Session.Workspace?.Unity ?? "none"}): {Ui.Said(window)}");
            // Unity compiles every project of both its ways of writing them: Passenger builds none and offers none's configurations.
            Assert.Equal(Refusals.UnityCompiles.Shown, window.Actions.WhyNot(AppActions.Build, window.Actions.Context())?.Shown);
            Ui.WaitFor(() => window.Session.Workspace?.Projects.All(p => p.IsEvaluated) == true, () => $"the Unity projects to be evaluated: {Ui.Said(window)}");
            Assert.True(window.Session.BuildChoices.Offered.Count == 0 && !Avalonia.Controls.ControlExtensions.FindControl<Avalonia.Controls.Button>(window, "BuildConfigButton")!.IsVisible,
                $"The Unity project offers [{string.Join(", ", window.Session.BuildChoices.Offered.Select(o => o.Key))}] to build as, where Unity compiles its code");
            Assert.Equal(Refusals.UnityCompiles.Shown, window.Actions.WhyNot(AppActions.ChooseBuildConfiguration, window.Actions.Context())?.Shown);
            Assert.Null(Ui.Await(new App.Mcp.PassengerTools(window).GetWorkspace(), "the agent's workspace").BuildConfiguration);
            // Settings' Unity page offers the install as the action's link while the project lacks the package.
            Assert.True(UnityPackageRow(window, row => row.Editor.IsVisible), "Settings' Unity page offered no link to install Passenger's package the project lacks");
            Assert.Null(window.Actions.Run(AppActions.UnityPackage)?.Shown);
            string package = UnityPackage.FolderIn(project);
            Ui.WaitFor(() => UnityPackageFiles.Carried.All(f => File.Exists(Path.Combine(package, f.Name))),
                () => $"Install Passenger's Unity Package to write every file it carries into {package}: {Ui.Said(window)}");
            // With the package in, no link: the row's note stands at its label's line, as a row's first line does.
            Assert.True(UnityPackageRow(window, row => !row.Editor.IsVisible && row.Note is { } note && Math.Abs(note.Bounds.Top - row.Label.Bounds.Top) < 1),
                "Settings' Unity page, the package in, kept its link or stood its note below its label's line");
            Assert.Contains("PassengerCodeEditor", File.ReadAllText(Path.Combine(package, "Editor", "PassengerCodeEditor.cs")), StringComparison.Ordinal);

            Ui.WaitFor(() => UnityEditorStandIn.ListingOf(project) is not null, () => $"the window to list itself for the Unity project's editors: {Ui.Said(window)}");
            using UnityEditorStandIn editor = Ui.Await(Waiting.Apart(() => UnityEditorStandIn.ConnectAsync(UnityEditorStandIn.ListingOf(project)!.Value, project)), "the Unity Editor's package to link");
            Ui.WaitFor(() => window.UnityEditorsLinked == 1, () => $"the Unity Editor to be taken: {Ui.Said(window)}");

            // Its Play mode is the one thing Pause Game Loop pauses, so before it plays there is nothing to pause.
            Assert.Equal(App.LiveTree.LiveTreeWords.NoGameRunning.Shown, window.Actions.WhyNot(AppActions.PauseGameLoop, window.Actions.Context())?.Shown);

            string configuration = $"{Path.GetFileName(project)}: {App.Run.RunConfiguration.UnityEditorName}";
            Ui.WaitFor(() => window.Configurations.Any(c => c.Name == configuration),
                () => $"the Unity Editor configuration to be made; there are {string.Join(", ", window.Configurations.Select(c => c.Name))}");
            Assert.True(window.SelectConfiguration(configuration));
            Assert.Equal(Refusals.UnityEditorProfiled(configuration).Shown, window.Actions.WhyNot(AppActions.Profile, window.Actions.Context())?.Shown);
            Assert.Null(window.Actions.Run(AppActions.RunProgram)?.Shown);
            Ui.WaitFor(() => editor.Asked.Contains("play") && window.Actions.WhyNot(AppActions.Stop, window.Actions.Context()) is null,
                () => $"Run of {configuration} to play the editor and Stop to stop it; it heard {string.Join(", ", editor.Asked)}: {Ui.Said(window)}");
            Ui.Await(Waiting.Apart(() => editor.TellAsync("log", new JsonObject { ["type"] = "Error", ["message"] = "Mover broke", ["stack"] = "Mover.Update () (at Assets/Scripts/Mover.cs:6)\n" })),
                "the editor to tell its console's error");
            Ui.WaitFor(() => Output(window).Contains("Mover broke\nMover.Update () (at Assets/Scripts/Mover.cs:6)", StringComparison.Ordinal),
                () => $"the editor's console error to show in the Run window with its stack: {Output(window)}");
            // Its Play mode in the Live Visual Tree: the scene's GameObjects, one's properties with its script, and the tree again as it changes.
            string mover = Path.Combine(project, "Assets", "Scripts", "Mover.cs");
            editor.Results["scene"] = () => Scene("Mover");
            string frames = "12";
            editor.Results["object"] = () => new JsonObject
            {
                ["name"] = "Mover",
                ["type"] = "Mover",
                ["script"] = mover,
                ["properties"] = new JsonArray(new JsonObject
                {
                    ["name"] = "Active", ["owner"] = "GameObject", ["type"] = "bool", ["value"] = "True", ["component"] = -1, ["path"] = "m_IsActive", ["kind"] = "Boolean", ["held"] = true,
                }, new JsonObject
                {
                    ["name"] = "Frames", ["owner"] = "Mover", ["type"] = "int", ["value"] = frames, ["component"] = 1, ["path"] = "Frames", ["kind"] = "Integer",
                    ["held"] = long.Parse(frames, System.Globalization.CultureInfo.InvariantCulture),
                }, new JsonObject
                {
                    ["name"] = "Tint", ["owner"] = "Mover", ["type"] = "Color", ["value"] = "RGBA(1.000, 0.000, 0.000, 1.000)", ["component"] = 1, ["path"] = "Tint", ["kind"] = "Color",
                    ["held"] = new JsonArray(1.0, 0.0, 0.0, 1.0),
                }, new JsonObject
                {
                    ["name"] = "Where", ["owner"] = "Mover", ["type"] = "Enum", ["value"] = "World", ["component"] = 1, ["path"] = "Where", ["kind"] = "Enum",
                    ["choices"] = new JsonArray("World", "Self"), ["held"] = 0,
                }),
            };
            editor.Told["set"] = asked =>
            {
                frames = JsonMembers.Value(asked, "value")?.GetRawText() ?? frames;
                return [];
            };
            Ui.Await(Waiting.Apart(() => editor.TellAsync("state", new JsonObject { ["playing"] = true, ["paused"] = false })), "the editor to tell it plays");
            Ui.WaitFor(() => window.Session.LiveSource is App.LiveTree.ILiveScene { Name: var shown } && shown == configuration && window.LiveTree.Rows.Any(r => r.Element.Name == "Mover"),
                () => $"the Live Visual Tree to show the scene the editor plays: {string.Join(", ", window.LiveTree.Rows.Select(r => r.Element.Name))}; {window.LiveTree.StatusLine}");
            window.LiveTree.Tree.SelectedItem = window.LiveTree.Rows.First(r => r.Element.Name == "Mover");
            Ui.WaitFor(() => window.LiveDetails.Details?.Name == "Mover" && window.LiveDetails.PropertyRows.Any(p => p.Name == "Frames" && p.Value == "12"),
                () => $"the Live Visual Tree to show the Mover's Frames: {string.Join(", ", window.LiveDetails.PropertyRows.Select(p => $"{p.Name}={p.Value}"))}");
            Assert.True(window.LiveDetails.Details?.Source is { } script && PathNames.Same(script.File, mover), "The Live Visual Tree named no script of the Mover's");
            // A value typed for it, set through the package as it plays; one its kind does not read refused, saying what it takes.
            SetFrames(window, "twenty");
            string refused = App.LiveTree.LiveTreeWords.NotSet("Mover Mover", "Frames", App.LiveTree.LiveTreeWords.PropertyTakesValue("Frames", App.LiveTree.LiveTreeWords.AWholeNumber)).Shown;
            Ui.WaitFor(() => Ui.Said(window).Contains(refused, StringComparison.Ordinal), () => $"Frames typed as twenty to be refused as no whole number: {Ui.Said(window)}");
            Assert.DoesNotContain("set", editor.Asked);
            SetFrames(window, "40");
            Ui.WaitFor(() => window.LiveDetails.PropertyRows.Any(p => p.Name == "Frames" && p.Value == "40"),
                () => $"Frames typed as 40 to be set in the editor and shown; it heard {string.Join(", ", editor.Asked)}: {Ui.Said(window)}");
            Assert.True(editor.Params.TryGetValue("set", out JsonElement set) && JsonMembers.Text(set, "id") == "4242" && JsonMembers.Number(set, "component") == 1
                && JsonMembers.Text(set, "path") == "Frames", $"The editor was asked to set {set}, not the Mover's Frames by its component and path");
            // A color and an enum take the typed editors Godot's values take, as the package says their kinds; a choice made is set as it is made.
            Ui.WaitFor(() => Shown<Avalonia.Controls.TextBlock>(window).Any(t => t.Text == "#FF0000") && Shown<ToolDropDown>(window).Count == 1
                    && Shown<Avalonia.Controls.CheckBox>(window) is [{ IsChecked: true }],
                () => $"the Tint to show its colour's swatch and the Where its choices: {string.Join(", ", window.LiveDetails.PropertyRows.Select(p => $"{p.Name}={p.Value}"))}");
            Shown<ToolDropDown>(window)[0].SelectedIndex = 1;
            Ui.WaitFor(() => editor.Params.TryGetValue("set", out JsonElement chosen) && JsonMembers.Text(chosen, "path") == "Where" && JsonMembers.Number(chosen, "value") == 1
                    && JsonMembers.Bool(chosen, "settles") == true,
                () => $"Self chosen for the Mover's Where to be set in the editor as the enum's second name; it was asked {(editor.Params.TryGetValue("set", out JsonElement last) ? last : default)}");
            editor.Results["scene"] = () => Scene("Spawned");
            Ui.Await(Waiting.Apart(() => editor.TellAsync("hierarchy", [])), "the editor to tell its hierarchy changed");
            Ui.WaitFor(() => window.LiveTree.Rows.Any(r => r.Element.Name == "Spawned"), () => $"the Live Visual Tree to follow the hierarchy: {string.Join(", ", window.LiveTree.Rows.Select(r => r.Element.Name))}");
            // The GameObject chosen outlined in the Game view; Select Element's click there picks the one drawn, which the tree chooses.
            Ui.WaitFor(() => editor.Params.TryGetValue("outline", out JsonElement outlined) && JsonMembers.Text(outlined, "id") == "4242",
                () => $"the Mover chosen in the tree to be outlined in the Game view; the editor heard {string.Join(", ", editor.Asked)}");
            Assert.Null(window.Actions.Run(AppActions.SelectElement)?.Shown);
            Ui.WaitFor(() => window.LiveTree.SelectElement.IsChecked == true && Ui.Said(window).Contains(UnityWording.PickInGameView(configuration).Shown, StringComparison.Ordinal)
                    && editor.Params.TryGetValue("pick", out JsonElement pick) && JsonMembers.Bool(pick, "on") == true,
                () => $"Select Element to have the editor pick at a click in its Game view, saying how; it heard {string.Join(", ", editor.Asked)}: {Ui.Said(window)}");
            Ui.Await(Waiting.Apart(() => editor.TellAsync("picked", [])), "the editor to tell a click picked nothing");
            Ui.WaitFor(() => Ui.Said(window).Contains(UnityWording.NoGameObjectPicked(configuration).Shown, StringComparison.Ordinal),
                () => $"a click that picked nothing to be said, Select Element left on: {Ui.Said(window)}");
            Assert.True(window.LiveTree.SelectElement.IsChecked, "Select Element went off with a click that picked nothing");
            Ui.Await(Waiting.Apart(() => editor.TellAsync("picked", new JsonObject { ["id"] = "4243", ["name"] = "Spawned", ["type"] = "GameObject" })), "the editor to tell a click picked Spawned");
            Ui.WaitFor(() => window.LiveTree.SelectElement.IsChecked == false && window.LiveTree.Tree.SelectedItem is App.LiveTree.LiveTreeRow { Element.Name: "Spawned" },
                () => $"the tree to choose the Spawned picked, Select Element off: {(window.LiveTree.Tree.SelectedItem as App.LiveTree.LiveTreeRow)?.Element.Name}; {Ui.Said(window)}");

            // Its loop paused, run a frame and let go on by the Live Visual Tree's own actions, as the editor's Pause and Step do.
            editor.Results["pause"] = () => new JsonObject { ["paused"] = true, ["frame"] = 120 };
            editor.Results["step"] = () => new JsonObject { ["frame"] = 121 };
            editor.Results["unpause"] = () => new JsonObject { ["paused"] = false, ["frame"] = 121 };
            Assert.Equal(App.LiveTree.LiveTreeWords.LoopRuns(configuration).Shown, window.Actions.WhyNot(AppActions.NextFrame, window.Actions.Context())?.Shown);
            foreach ((string action, string request, string said) in ((string, string, string)[])[(AppActions.PauseGameLoop, "pause", App.LiveTree.LiveTreeWords.LoopPausedAt(configuration, 120).Shown),
                (AppActions.NextFrame, "step", App.LiveTree.LiveTreeWords.RanOneFrame(configuration, 121).Shown), (AppActions.PauseGameLoop, "unpause", App.LiveTree.LiveTreeWords.LoopRunsFrom(configuration, 121).Shown)])
            {
                Assert.Null(window.Actions.Run(action)?.Shown);
                Ui.WaitFor(() => editor.Asked.Contains(request) && Ui.Said(window).Contains(said, StringComparison.Ordinal),
                    () => $"{action} to ask the editor to {request} and say '{said}'; it heard {string.Join(", ", editor.Asked)}: {Ui.Said(window)}");
            }

            // Hot Reload by Unity's own reload: the editor asked to refresh, its compile error said.
            editor.Results["refresh"] = () => new JsonObject { ["compiling"] = true, ["playing"] = true };
            editor.Told["refresh"] = _ => [("compiled", new JsonObject
            {
                ["errors"] = new JsonArray(new JsonObject { ["file"] = "Assets/Scripts/Mover.cs", ["line"] = 6, ["column"] = 9, ["message"] = "CS1002: ; expected" }),
            })];
            Assert.Null(window.Actions.Run(AppActions.ApplyHotReloadChanges)?.Shown);
            string failed = UnityWording.ReloadFailed(Path.GetFileName(project), 1, "Assets/Scripts/Mover.cs(6,9): CS1002: ; expected").Shown;
            Ui.WaitFor(() => editor.Asked.Contains("refresh") && Ui.Said(window).Contains(failed, StringComparison.Ordinal),
                () => $"Apply Hot Reload Changes to ask the editor to refresh and say its compile error; it heard {string.Join(", ", editor.Asked)}: {Ui.Said(window)}");
            Assert.Null(window.Actions.Run(AppActions.Stop)?.Shown);
            Ui.WaitFor(() => editor.Asked.Contains("stop"), () => $"Stop to stop the editor's Play; it heard {string.Join(", ", editor.Asked)}: {Ui.Said(window)}");
            Ui.Await(Waiting.Apart(() => editor.TellAsync("state", new JsonObject { ["playing"] = false, ["paused"] = false })), "the editor to tell it stopped");
            Ui.WaitFor(() => window.Session.LiveSource is { State: App.LiveTree.LiveAppState.Ended }, () => $"the Live Visual Tree to say the Play mode ended: {window.LiveTree.StatusLine}");

            // The editor's console in the Run window whenever asked: its last messages, then each as it comes.
            editor.Results["console"] = () => new JsonObject { ["messages"] = new JsonArray(new JsonObject { ["type"] = "Log", ["message"] = "Mover woke" }) };
            Assert.Null(window.Actions.Run(AppActions.UnityConsole)?.Shown);
            Ui.WaitFor(() => Output(window).Contains("Mover woke", StringComparison.Ordinal),
                () => $"Show Unity Editor Console to show the editor's last messages in the Run window: {Output(window)}: {Ui.Said(window)}");
            Ui.Await(Waiting.Apart(() => editor.TellAsync("log", new JsonObject { ["type"] = "Warning", ["message"] = "Mover slowed" })), "the editor to tell its console's warning");
            Ui.WaitFor(() => Output(window).Contains("Mover slowed", StringComparison.Ordinal), () => $"the editor's next message to follow in the Run window: {Output(window)}");

            // Its player built by the editor, then run with its log in the Run window.
            string player = Player(project);
            editor.Results["buildPlayer"] = () => new JsonObject { ["program"] = player, ["backend"] = "CoreCLR" };
            string players = $"{Path.GetFileName(project)}: {App.Run.RunConfiguration.UnityPlayerName}";
            Assert.True(window.SelectConfiguration(players), $"no {players} among {string.Join(", ", window.Configurations.Select(c => c.Name))}");
            Assert.Null(window.Actions.Run(AppActions.RunProgram)?.Shown);
            Ui.WaitFor(() => Output(window).Contains("player ran: -logFile -", StringComparison.Ordinal),
                () => $"Run of {players} to build the player in the editor and run it, its log to its output; the editor heard {string.Join(", ", editor.Asked)}: "
                    + $"{Output(window)}: {window.BottomPanel.Build.Document.Snapshot}: {Ui.Said(window)}");
            Assert.True(editor.Params.TryGetValue("buildPlayer", out JsonElement asked) && JsonMembers.Text(asked, "output") is { } output
                && PathNames.IsUnder(output, Path.Combine(project, UnityPlayers.Folder)), $"The player was not asked into {UnityPlayers.Folder}");
            Assert.Contains(BuildWords.UnityPlayerBuilt(Path.GetFileName(project), player).Shown, window.BottomPanel.Build.Document.Snapshot.ToString(), StringComparison.Ordinal);

            // The project's tests, found from its code, run by the editor in each assembly's mode: each case's end lands on its test.
            ConcurrentQueue<string> runs = new();
            editor.Told["runTests"] = asked =>
            {
                string mode = JsonMembers.Text(asked, "mode") ?? string.Empty;
                runs.Enqueue($"{mode}: {string.Join(' ', JsonMembers.Texts(asked, "names").Order(StringComparer.Ordinal))}");
                return mode == "PlayMode"
                    ? [("testFinished", new JsonObject { ["name"] = "SpawnerTests.Spawns", ["status"] = "Passed" }), ("runFinished", new JsonObject { ["status"] = "Passed" })]
                    : JsonMembers.Texts(asked, "names").Contains("BuilderTests.Builds")
                    ? [("testFinished", new JsonObject { ["name"] = "BuilderTests.Builds", ["status"] = "Passed" }), ("runFinished", new JsonObject { ["status"] = "Passed" })]
                    : [
                        ("testFinished", new JsonObject { ["name"] = "MoverTests.Moves", ["status"] = "Passed", ["duration"] = 0.01 }),
                        ("testFinished", new JsonObject { ["name"] = "MoverTests.Stops", ["status"] = "Failed", ["message"] = "Mover did not stop", ["stack"] = "at MoverTests.Stops () [0x0] in Assets/Tests/MoverTests.cs:12" }),
                        ("runFinished", new JsonObject { ["status"] = "Failed" })];
            };
            Ui.WaitFor(() => window.Tests.Tree.Methods.Count(m => m.FullName?.StartsWith("MoverTests.", StringComparison.Ordinal) == true) == 2
                    && window.Tests.Tree.Methods.Any(m => m.FullName == "SpawnerTests.Spawns") && window.Tests.Tree.Methods.Any(m => m.FullName == "BuilderTests.Builds"),
                () => $"the Unity tests to be found from the code: {string.Join(", ", window.Tests.Tree.Methods.Select(m => m.FullName))}; {window.Tests.Tree.EmptyText}", TimeSpan.FromMinutes(2));
            Assert.True(window.Perform(AppActions.RunAllTests));
            Ui.WaitFor(() => !window.Tests.IsBusy && window.Tests.Tree.Methods.FirstOrDefault(m => m.FullName == "MoverTests.Stops")?.State == Passenger.App.Testing.TestState.Failed,
                () => $"the run to tell each test as the editor told it ({window.BottomPanel.Tests.Status}; heard {string.Join(", ", editor.Asked)}): {Ui.Said(window)}", TimeSpan.FromMinutes(2));
            Assert.True(window.Tests.Tree.Methods.First(m => m.FullName == "MoverTests.Moves").State == Passenger.App.Testing.TestState.Passed, "The passing Unity test was not told passed");
            Assert.Contains("Mover did not stop", window.Tests.Tree.Methods.First(m => m.FullName == "MoverTests.Stops").Details, StringComparison.Ordinal);
            Assert.True(window.Tests.Tree.Methods.First(m => m.FullName == "SpawnerTests.Spawns").State == Passenger.App.Testing.TestState.Passed,
                $"The Play Mode test of a project Unity's MSBuild mode writes beside its sources was not run in the project's editor: {Ui.Said(window)}");
            Assert.True(runs.Order(StringComparer.Ordinal).SequenceEqual(["EditMode: BuilderTests.Builds", "EditMode: MoverTests.Moves MoverTests.Stops", "PlayMode: SpawnerTests.Spawns"]),
                $"The editor was asked {string.Join("; ", runs)}, not each assembly's tests by name in its mode (an MSBuild-mode assembly of the editor's alone in Edit Mode "
                + "by its project's word, as Unity's symbols for it may not be there yet)");

            // A player on IL2CPP, which no .NET debugger reaches, is refused to Debug, saying why.
            editor.Results["buildPlayer"] = () => new JsonObject { ["program"] = player, ["backend"] = "IL2CPP" };
            Assert.Null(window.Actions.Run(AppActions.Debug)?.Shown);
            Ui.WaitFor(() => Ui.Said(window).Contains(Refusals.UnityPlayerUndebuggable(players, "IL2CPP").Shown, StringComparison.Ordinal),
                () => $"Debug of an IL2CPP player to be refused, saying why: {Ui.Said(window)}");

            JsonElement? taken = Ui.Await(Waiting.Apart(() => editor.AskAsync("open", new JsonObject { ["file"] = mover, ["line"] = 5, ["column"] = 18 })),
                "the window to answer the editor's open");
            Assert.True(taken is { ValueKind: JsonValueKind.Object }, "The window refused the editor's open of a script");
            Ui.WaitFor(() => window.EditorArea.Active?.Path is { } shown && PathNames.Same(shown, mover) && window.EditorArea.CodeEditor.CaretPosition.Line == 4,
                () => $"Mover.cs to show at line 5, as the editor asked; {window.EditorArea.Active?.Path} shows at line {window.EditorArea.CodeEditor.CaretPosition.Line + 1}");
        }
        finally
        {
            window.Close();
        }
    }

    private static string Output(MainWindow window) => window.BottomPanel.Run.Document.Snapshot.ToString();

    /// <summary>Whether Settings' Unity page, opened on the window, comes to show Passenger's package row as <paramref name="holds"/>
    /// says once the row has read the project; the dialog closed again.</summary>
    private static bool UnityPackageRow(MainWindow window, Func<App.Settings.OptionRow, bool> holds)
    {
        App.Settings.SettingsDialog settings = window.ShowSettings();
        settings.Page = App.Settings.SettingsDialog.UnityPage;
        Ui.Settle();
        bool Holds() => Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(settings).OfType<App.Settings.OptionRow>()
            .FirstOrDefault(r => r.Label.Text == App.Settings.SettingsWords.UnityPackageLabel.Shown) is { } row && holds(row);
        try
        {
            Ui.WaitFor(Holds, "Settings' Unity page to read the project's package");
            return true;
        }
        catch (TimeoutException)
        {
            return false;
        }
        finally
        {
            settings.Close();
            Ui.Settle();
        }
    }

    /// <summary>The controls of a kind the Live Visual Tree's properties show now.</summary>
    private static List<T> Shown<T>(MainWindow window) where T : Avalonia.Controls.Control =>
        [.. Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(window.LiveDetails.PropertyList).OfType<T>().Where(c => c.IsEffectivelyVisible)];

    /// <summary>The Mover's Frames typed in the Live Visual Tree, as a person sets it: its value made a box, the text typed, Enter.</summary>
    private static void SetFrames(MainWindow window, string text)
    {
        window.LiveDetails.PropertyList.SelectedItem = window.LiveDetails.PropertyRows.First(p => p.Name == "Frames");
        window.LiveDetails.Edit(window.LiveDetails.PropertyRows.First(p => p.Name == "Frames"));
        Ui.WaitFor(() => window.LiveDetails.Editing is { IsVisible: true }, "the Frames' value to become a box to type in");
        window.LiveDetails.Editing!.Focus();
        window.LiveDetails.Editing.SelectAll();
        window.KeyTextInput(text);
        Ui.Press(window, "ENTER");
    }

    /// <summary>Play in the Unity Editor of what was just typed (#4259): it's saved and the editor asked to take it in first; where it doesn't
    /// compile, nothing is played and the error is said; once it does, the editor plays as it links again with the code loaded, and
    /// nothing typed since, at once.</summary>
    [AvaloniaFact]
    public void Play_in_the_Unity_Editor_saves_what_was_typed_and_waits_for_it_to_compile()
    {
        string project = PathNames.Canonical(TestFolders.Create("unity-play-"));
        string mover = TestFolders.Write(project, Path.Combine("Assets", "Scripts", "Mover.cs"), "using UnityEngine;\n\npublic class Mover : MonoBehaviour\n{\n}\n");
        Directory.CreateDirectory(Path.Combine(project, UnityProject.Packages));
        TestFolders.Write(project, UnityProject.VersionFile, $"m_EditorVersion: {SupportedVersions.Unity.Tested}\n");
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = TestFolders.Create("unity-play-state-"), Autosaves = false, StartsLanguageServer = false };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(project);
        Ui.Settle();
        UnityEditorStandIn? editor = null;
        try
        {
            Ui.WaitFor(() => UnityEditorStandIn.ListingOf(project) is not null, () => $"the window to list itself for the Unity project's editors: {Ui.Said(window)}");
            editor = Linked();
            window.OpenFile(mover);
            Ui.Settle();
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "MonoBehaviour\n{");
            window.EditorArea.CodeEditor.Focus();
            window.KeyTextInput("int speed");

            string on = File.ReadAllText(mover);
            bool savedBefore = false;
            editor.Results["refresh"] = () =>
            {
                savedBefore = File.ReadAllText(mover) != on;
                return new JsonObject { ["compiling"] = true, ["playing"] = false };
            };
            editor.Told["refresh"] = _ => [("compiled", new JsonObject
            {
                ["errors"] = new JsonArray(new JsonObject { ["file"] = "Assets/Scripts/Mover.cs", ["line"] = 4, ["column"] = 11, ["message"] = "CS1002: ; expected" }),
            })];
            Play();
            string failed = UnityWording.NotPlayed(Path.GetFileName(project), 1, "Assets/Scripts/Mover.cs(4,11): CS1002: ; expected").Shown;
            Ui.WaitFor(() => Ui.Said(window).Contains(failed, StringComparison.Ordinal), () => $"Play to say the code doesn't compile; the editor heard {string.Join(", ", editor.Asked)}: {Ui.Said(window)}");
            Assert.True(savedBefore && !editor.Asked.Contains("play"), $"What was typed was {(savedBefore ? "saved" : "not saved")} as the editor was asked to take it in, which heard {string.Join(", ", editor.Asked)}");

            window.EditorArea.CodeEditor.Focus();
            window.KeyTextInput(";");
            editor.Told["refresh"] = _ => [("compiled", new JsonObject { ["errors"] = new JsonArray() })];
            int refreshed = editor.Asked.Count(asked => asked == "refresh");
            Play();
            UnityEditorStandIn before = editor;
            Ui.PumpUntil(() => before.Asked.Count(asked => asked == "refresh") > refreshed, "the editor to be asked again to take in what is saved");
            Assert.False(before.Asked.Contains("play"), "The editor was played before it loaded the code it compiled");
            // Its code loaded again, the package links anew.
            before.Dispose();
            editor = Linked();
            Ui.WaitFor(() => editor.Asked.Contains("play"), () => $"the editor to play once it loaded the code; it heard {string.Join(", ", editor.Asked)}: {Ui.Said(window)}");
            Assert.False(editor.Asked.Contains("refresh"), "The editor that had just loaded the code was asked to take it in again before it played");

            // Nothing typed since: the editor is asked to take in what is there, and plays without a wait for a compilation that won't come.
            editor.Results["refresh"] = () => new JsonObject { ["compiling"] = false, ["playing"] = false };
            int plays = editor.Asked.Count(asked => asked == "play");
            Play();
            Ui.WaitFor(() => editor.Asked.Count(asked => asked == "play") > plays, () => $"the editor to play again; it heard {string.Join(", ", editor.Asked)}: {Ui.Said(window)}");
            Assert.Equal(["refresh", "play"], editor.Asked.TakeLast(2));
        }
        finally
        {
            editor?.Dispose();
            window.Close();
        }

        // The play before it says what it came to a moment before its work ends.
        void Play() => Ui.WaitFor(() => window.Actions.Run(AppActions.UnityPlay) is null, () => $"Play in Unity Editor to start ({Ui.Said(window)})");

        UnityEditorStandIn Linked()
        {
            UnityEditorStandIn made = Ui.Await(Waiting.Apart(() => UnityEditorStandIn.ConnectAsync(UnityEditorStandIn.ListingOf(project)!.Value, project)), "the Unity Editor's package to link");
            Ui.PumpUntil(() => window.UnityEditorsLinked > 0, "the Unity Editor to be taken");
            return made;
        }
    }

    /// <summary>A scene as the package answers it, flat: the scene, its Mover, and another GameObject beside it.</summary>
    private static JsonObject Scene(string other) => new()
    {
        ["nodes"] = new JsonArray(
            new JsonObject { ["scene"] = "Assets/Scenes/Main.unity", ["name"] = "Main", ["children"] = 2 },
            new JsonObject { ["id"] = "4242", ["name"] = "Mover", ["type"] = "Mover", ["components"] = new JsonArray("Transform", "Mover"), ["active"] = true, ["children"] = 0 },
            new JsonObject { ["id"] = "4243", ["name"] = other, ["type"] = "GameObject", ["components"] = new JsonArray("Transform"), ["active"] = true, ["children"] = 0 }),
    };

    /// <summary>An editor installed away from Unity Hub's own folders and added to the Hub's list: Settings' Unity page says it
    /// is the one New Project uses, where it says nothing of it while the list lacks it. Its version is one Unity never
    /// made, newer than any of this machine's.</summary>
    [AvaloniaFact]
    public void An_editor_added_to_Unity_Hub_from_elsewhere_is_the_one_Settings_says_New_Project_uses()
    {
        const string version = "7000.99.0f1";
        string installed = PathNames.Canonical(TestFolders.Create("unity-elsewhere-"));
        string editor = TestFolders.StandIn(installed, UnityPrograms.EditorExecutable, "exit /b 0", "exit 0");
        string used = App.Settings.SettingsWords.UnityEditorChosen(version, editor).Shown;
        string list = Path.Combine(Directory.CreateDirectory(UnityUserFolders.Hub[0]).FullName, UnityHub.ListFile);
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = TestFolders.Create("unity-elsewhere-state-"), Autosaves = false, StartsLanguageServer = false };
        try
        {
            window.Show();
            Assert.DoesNotContain(used, EditorNote(window, _ => true), StringComparison.Ordinal);
            File.WriteAllText(list, JsonSerializer.Serialize(new { schema_version = "v2", data = new[] { new { version, location = new[] { editor }, manual = true } } }));
            string said = EditorNote(window, note => note.Contains(used, StringComparison.Ordinal));
            Assert.Contains(used, said, StringComparison.Ordinal);
        }
        finally
        {
            File.Delete(list);
            window.Close();
        }
    }

    /// <summary>What the Unity editor's row of Settings' Unity page, opened on the window, says under it once it has looked for
    /// the editors and holds; the dialog closed again.</summary>
    private static string EditorNote(MainWindow window, Func<string, bool> holds)
    {
        App.Settings.SettingsDialog settings = window.ShowSettings();
        try
        {
            settings.Page = App.Settings.SettingsDialog.UnityPage;
            Ui.Settle();
            string Said() => string.Join('\n', Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(settings).OfType<App.Settings.OptionRow>()
                .Where(r => r.Label.Text == App.Settings.SettingsWords.UnityEditorLabel.Shown)
                .SelectMany(Avalonia.VisualTree.VisualExtensions.GetVisualDescendants).OfType<Avalonia.Controls.TextBlock>().Select(t => t.Text));
            Ui.WaitFor(() => holds(Said()), () => $"Settings' Unity page to say the editor it found: {Said()}");
            return Said();
        }
        finally
        {
            settings.Close();
            Ui.Settle();
        }
    }

    /// <summary>A stand-in for the project's player, which says the arguments it was run with.</summary>
    private static string Player(string project)
    {
        if (OperatingSystem.IsWindows())
        {
            return TestFolders.Write(project, "StandIn/player.cmd", "@echo player ran: %*\r\n");
        }
        string script = TestFolders.Write(project, "StandIn/player.sh", "#!/bin/sh\necho \"player ran: $*\"\n");
        File.SetUnixFileMode(script, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        return script;
    }
}
