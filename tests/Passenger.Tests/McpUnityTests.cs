using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.App.State;
using Passenger.Core;
using Passenger.Workspace;
using SkiaSharp;

namespace Passenger.Tests;

/// <summary>An agent's own Passenger (--mcp) on a Unity project with a Godot game beside it, its state folder named: it lists
/// itself there for both engines' editors, so an editor started on that state links to it, and Passenger's package in a
/// Unity Editor, stood in for here (no Unity needed), is then the agent's to play, and its Play mode the agent's app_ tools
/// read as a Godot game's: the scenes' GameObjects, one GameObject's components' properties with its script, one of them
/// set, a picture of its Game view and input given the game, read on as the editor links again while it plays; nothing listed
/// where a person's editors look, nor in the person's own state folder were the agent's named it, and the editor the person's
/// to play until one links. Its Passenger is a process of its own, so it runs beside the window tests.</summary>
[Collection(Beside.Name)]
[AboutMacOS]
public sealed class McpUnityTests : McpRig
{
    /// <summary>Each step in an instance of its own: the editor started on the agent's state linked and its scenes read, and
    /// the person's own state folder named to the agent's Passenger left with no listing.</summary>
    [Fact]
    public async Task An_agents_own_passenger_links_only_an_editor_started_on_its_state_and_reads_the_scenes_it_plays()
    {
        await Flow.StepApartAsync("an agents own passenger links an editor started on its state and reads the scenes it plays", () => new McpUnityTests(), t => t.An_agents_own_passenger_links_an_editor_started_on_its_state_and_reads_the_scenes_it_plays());
        await Flow.StepApartAsync("an agents own passenger named the persons state folder lists itself for no editor", () => new McpUnityTests(), t => t.An_agents_own_passenger_named_the_persons_state_folder_lists_itself_for_no_editor());
        await Flow.StepApartAsync("a unity projects code is read as unity compiled it and a packages type declared in its source", () => new McpUnityTests(),
            t => t.A_Unity_projects_code_is_read_as_Unity_compiled_it_and_a_packages_type_declared_in_its_source());
        await Flow.StepApartAsync("a project unity compiles itself declares a packages type in its source", () => new McpUnityTests(),
            t => t.A_project_Unity_compiles_itself_declares_a_packages_type_in_its_source());
        await Flow.StepApartAsync("an agents usages of a script list the objects a scene runs it on by its metas guid", () => new McpUnityTests(),
            t => t.An_agents_usages_of_a_script_list_the_objects_a_scene_runs_it_on_by_its_metas_guid());
        await Flow.StepApartAsync("an agents package tools search a unity projects registries and set its manifests line", () => new McpUnityTests(),
            t => t.An_agents_package_tools_search_a_Unity_projects_registries_and_set_its_manifests_line());
        await Flow.StepApartAsync("an agents diagnostics and outline of a shader read its ShaderLab", () => new McpUnityTests(),
            t => t.An_agents_diagnostics_and_outline_of_a_shader_read_its_ShaderLab());
    }

    /// <summary>In a Unity project, nuget_search asks the registries its manifest names (a scoped one stood in for here) and
    /// nuget_install writes the package's line of Packages/manifest.json alone, at the newest version the project's editor
    /// takes where none is named, and takes it out with remove.</summary>
    private async Task An_agents_package_tools_search_a_Unity_projects_registries_and_set_its_manifests_line()
    {
        await using StandInHttp registry = new(exchange => exchange.Path switch
        {
            "/-/v1/search?text=kit&size=50" => exchange.ReplyAsync(200, "application/json",
                """{ "objects": [ { "package": { "name": "com.example.kit", "version": "2.0.0", "displayName": "Kit", "description": "Tools" } } ], "total": 1 }"""),
            "/com.example.kit" => exchange.ReplyAsync(200, "application/json", """
                { "name": "com.example.kit", "dist-tags": { "latest": "3.0.0" },
                  "versions": { "1.0.0": { "unity": "2022.3" }, "2.0.0": { "unity": "7000.0" }, "3.0.0": { "unity": "7001.0" } } }
                """),
            _ => exchange.ReplyAsync(404, "text/plain", "not found"),
        });
        string project = PathNames.Canonical(TestFolders.Create("unity-mcp-packages-"));
        Directory.CreateDirectory(Path.Combine(project, UnityProject.Assets));
        TestFolders.Write(project, UnityProject.VersionFile, $"m_EditorVersion: {SupportedVersions.Unity.Tested}\n");
        string manifest = TestFolders.Write(project, "Packages/manifest.json",
            $$"""{ "dependencies": { "com.unity.modules.ui": "1.0.0" }, "scopedRegistries": [ { "name": "Example", "url": "{{registry.Root}}", "scopes": [ "com.example" ] } ] }""");
        await using McpClient client = await Start(["--mcp", project], languageServer: false);
        JsonElement found = Assert.Single((await Call(client, McpTools.NugetSearch, new() { ["query"] = "kit", ["feed"] = "Example" })).EnumerateArray());
        Assert.True(JsonMembers.Text(found, "id") == "com.example.kit" && JsonMembers.Texts(found, "feeds").SequenceEqual(["Example"]),
            $"nuget_search did not find the kit on the Unity project's Example registry: {found}");
        JsonElement installed = await Call(client, McpTools.NugetInstall, new() { ["project"] = "Assembly-CSharp", ["id"] = "com.example.kit" });
        Assert.True(JsonMembers.Text(installed, "version") == "2.0.0" && JsonMembers.Texts(installed, "changed").SequenceEqual([Path.Combine("Packages", "manifest.json")])
            && File.ReadAllText(manifest).Contains("\"com.example.kit\": \"2.0.0\"", StringComparison.Ordinal),
            $"nuget_install did not write the kit's line at 2.0.0, the newest Unity {SupportedVersions.Unity.Tested} takes: {installed}\n{File.ReadAllText(manifest)}");
        await Call(client, McpTools.NugetInstall, new() { ["project"] = "Assembly-CSharp", ["id"] = "com.example.kit", ["remove"] = true });
        Assert.DoesNotContain("com.example.kit", File.ReadAllText(manifest), StringComparison.Ordinal);
    }

    /// <summary>A Unity shader with a misspelt command (no Unity needed): an agent's diagnostics of it give Passenger's mark of
    /// the word at its line, and its outline the Shader, its properties, SubShader and Pass.</summary>
    internal async Task An_agents_diagnostics_and_outline_of_a_shader_read_its_ShaderLab()
    {
        string project = PathNames.Canonical(TestFolders.Create("unity-mcp-shader-"));
        try
        {
            string shader = Path.Combine(UnityProject.Assets, "Ripple.shader");
            TestFolders.Write(project, shader, "Shader \"Custom/Ripple\"\n{\n    Properties\n    {\n        _Tint (\"Tint\", Color) = (1, 1, 1, 1)\n    }\n"
                + "    SubShader\n    {\n        Pass\n        {\n            Name \"Ripple\"\n            Cul Back\n        }\n    }\n}\n");
            await using McpClient client = await Start(["--mcp", project], environment: new() { [StateStore.Variable] = FreshState() });
            JsonElement marked = Assert.Single((await Call(client, McpTools.CodeProblems, new() { ["path"] = shader })).EnumerateArray());
            Assert.True(JsonMembers.Text(marked, "message") == "ShaderLab has no command Cul" && JsonMembers.Value(marked, "line")?.GetInt32() == 12,
                $"An agent's diagnostics of the shader did not give the misspelt command's mark at its line: {marked}");
            string outline = (await Call(client, McpTools.CodeOutline, new() { ["path"] = shader })).GetString()!;
            Assert.True(new[] { "Custom/Ripple", "Properties", "_Tint Color", "SubShader", "Ripple" }.All(row => outline.Contains(row, StringComparison.Ordinal)),
                $"An agent's outline of the shader did not give its Shader, property, SubShader and Pass: {outline}");
        }
        finally
        {
            TestFolders.Delete(project);
        }
    }

    /// <summary>A Unity project of one script and a scene running it, as Unity 7 writes them (no Unity needed): an agent's
    /// usages of the script's class list the scene's object running it, where its m_Script names the script's .meta's guid,
    /// and of its field the key the scene stores it under.</summary>
    internal async Task An_agents_usages_of_a_script_list_the_objects_a_scene_runs_it_on_by_its_metas_guid()
    {
        string project = PathNames.Canonical(TestFolders.Create("unity-mcp-uses-"));
        try
        {
            TestFolders.Write(project, UnityProject.VersionFile, $"m_EditorVersion: {SupportedVersions.Unity.Tested}\n");
            TestFolders.Write(project, "Assembly-CSharp.csproj", $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>{TestProjects.Framework}</TargetFramework>
                    <EnableDefaultItems>false</EnableDefaultItems>
                  </PropertyGroup>
                  <ItemGroup>
                    <Compile Include="Assets/**/*.cs" />
                  </ItemGroup>
                </Project>
                """);
            TestFolders.Write(project, "Assets/Mover.cs", "public class Mover\n{\n    public int speed;\n}\n");
            TestFolders.Write(project, "Assets/Mover.cs.meta", "fileFormatVersion: 2\nguid: 17d3ec1c2fd9541fba4eb0331ef754dd");
            TestFolders.Write(project, "Assets/Main.unity", "%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!1 &655319629\nGameObject:\n  m_Component:\n  - component: {fileID: 655319630}\n  m_Name: Player\n"
                + "--- !u!114 &655319630\nMonoBehaviour:\n  m_GameObject: {fileID: 655319629}\n  m_Script: {fileID: 11500000, guid: 17d3ec1c2fd9541fba4eb0331ef754dd, type: 3}\n"
                + "  m_Name: \n  m_EditorClassIdentifier: Assembly-CSharp::Mover\n  speed: 3\n");
            await Restore.RunAsync(project);
            await using McpClient client = await Start(["--mcp", project], environment: new() { [StateStore.Variable] = FreshState() });
            foreach ((string symbol, string place) in ((string, string)[])[("Mover", "11:38"), ("Mover.speed", "14:3")])
            {
                JsonElement used = await Call(client, McpTools.CodeUsages, new() { ["symbol"] = symbol });
                string[] places = [.. JsonMembers.Items(used, "files").SelectMany(file => JsonMembers.Texts(file, "places").Select(p => $"{JsonMembers.Text(file, "path")} {p.Split(' ')[0]}"))];
                Assert.True(places.Contains($"{Path.Combine(UnityProject.Assets, "Main.unity")} {place}", StringComparer.Ordinal),
                    $"An agent's usages of {symbol} did not list where the scene stores it, by the script's .meta's guid: {used}");
            }
        }
        finally
        {
            TestFolders.Delete(project);
        }
    }

    /// <summary>Keeps the editor up until the stop file is there or the time passes, takes one step of Unity's Undo each time
    /// the undo file comes beside it, writing the name of each step undone to the undone file, and opens the scene, made
    /// at first with a camera alone beside an empty prefab.</summary>
    private const string EditKeep = """
        using System;
        using System.IO;
        using Unity.Scripting.LifecycleManagement;
        using UnityEditor;
        using UnityEditor.SceneManagement;
        using UnityEngine;

        public static partial class EditKeep
        {
            [OnCodeInitializing]
            private static void Keep()
            {
                string stop = Environment.GetEnvironmentVariable("EDIT_KEEP_STOP") ?? "";
                long until = long.TryParse(Environment.GetEnvironmentVariable("EDIT_KEEP_UNTIL"), out long given) ? given : 0;
                if (stop.Length == 0)
                {
                    return;
                }
                string folder = Path.GetDirectoryName(stop);
                Undo.undoRedoEvent += (in UndoRedoInfo undone) => File.AppendAllText(Path.Combine(folder, "undone"), undone.undoName + "\n");
                EditorApplication.update += () =>
                {
                    if (File.Exists(stop) || DateTimeOffset.UtcNow.ToUnixTimeSeconds() > until)
                    {
                        EditorApplication.Exit(0);
                    }
                    string undo = Path.Combine(folder, "undo");
                    if (File.Exists(undo))
                    {
                        File.Delete(undo);
                        Undo.PerformUndo();
                    }
                };
            }

            public static void Open()
            {
                const string path = "Assets/Scenes/Main.unity";
                if (File.Exists(path))
                {
                    EditorSceneManager.OpenScene(path);
                    return;
                }
                Directory.CreateDirectory("Assets/Scenes");
                Directory.CreateDirectory("Assets/Prefabs");
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                GameObject crate = new GameObject("Crate");
                PrefabUtility.SaveAsPrefabAsset(crate, "Assets/Prefabs/Crate.prefab");
                UnityEngine.Object.DestroyImmediate(crate);
                new GameObject("Main Camera").AddComponent<Camera>();
                EditorSceneManager.SaveScene(scene, path);
            }
        }
        """;

    /// <summary>The Unity 7 editor installed here, windowless on a project of the test's own and on the agent's state, so its
    /// package links there (else skipped): engine_edit, refused while none links, reads the scene, adds a GameObject with the
    /// project's script and sets its property, each one step of Unity's Undo, the file as it was; Unity's undo takes the set
    /// back, save writes the scene as held, and a prefab in Prefab Mode takes a GameObject and is saved. While the editor
    /// plays it is refused, the app_ tools reaching the scene.</summary>
    [Fact]
    public async Task An_agent_changes_the_Unity_Editors_scene_through_Unitys_undo_and_saves_it()
    {
        UnityEditor unity = UnityLiveTests.Installed();
        using IDisposable hang = Limits.BeginHang();
        string project = PathNames.Canonical(TestFolders.Create("unity-mcp-edit-"));
        string keep = TestFolders.Create("unity-mcp-edit-keep-");
        string stop = Path.Combine(keep, "stop");
        string log = Path.Combine(project, "Logs", "live.log");
        string scene = Path.Combine(project, "Assets", "Scenes", "Main.unity");
        System.Diagnostics.Process? editor = null;
        try
        {
            TestFolders.Write(project, UnityProject.VersionFile, $"m_EditorVersion: {unity.Version}\n");
            TestFolders.Write(project, "ProjectSettings/ProjectSettings.asset", UnityLiveTests.Settings + "\n");
            TestFolders.Write(project, "ProjectSettings/EditorSettings.asset", UnityLiveTests.OwnCompilation + "\n");
            TestFolders.Write(project, "Packages/manifest.json", """{ "dependencies": { "com.unity.ide.visualstudio": "2.0.30" } }""");
            foreach ((string file, string text) in App.Unity.UnityPackageFiles.Carried)
            {
                TestFolders.Write(UnityPackage.FolderIn(project), file, text);
            }
            TestFolders.Write(project, "Assets/Scripts/Spinner.cs", "using UnityEngine;\n\npublic class Spinner : MonoBehaviour\n{\n    public float Speed = 1;\n    public Gears Turns = Gears.Low | Gears.High;\n}\n\n"
                + "[System.Flags]\npublic enum Gears\n{\n    None = 0,\n    Low = 1,\n    High = 2,\n    Back = 4,\n}\n");
            TestFolders.Write(project, "Assets/Editor/EditKeep.cs", EditKeep + "\n");
            await using McpClient client = await Start(["--mcp", project], languageServer: false);
            await Until(() => UnityEditorStandIn.ListingOf(project, OwnState) is not null, "the agent's Passenger to list itself in its state for the Unity project's editors");
            CallToolResult unlinked = await Result(client, McpTools.EngineEdit, new() { ["action"] = "read" });
            Assert.True(unlinked.IsError == true && Text(unlinked).Contains(Refusals.UnityEditorOfPerson.English, StringComparison.Ordinal),
                $"engine_edit, with no editor linked to the agent's own Passenger, did not refuse as the person's editor: {Text(unlinked)}");

            System.Diagnostics.ProcessStartInfo start = ChildProcesses.Command(unity.Executable,
                [.. UnityPrograms.Windowless, UnityPrograms.ProjectFlag, project, "-executeMethod", "EditKeep.Open", "-logFile", log], project);
            start.Environment[UnityLiveTests.FixedHome] = TestFolders.Create("unity-mcp-edit-home-");
            start.Environment[StateStore.Variable] = OwnState;
            start.Environment["EDIT_KEEP_STOP"] = stop;
            start.Environment["EDIT_KEEP_UNTIL"] = DateTimeOffset.UtcNow.AddMinutes(30).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
            editor = await ChildProcesses.StartAsync(start);
            // Unity imports the project first, a minute or more, and its package links once the editor loaded its code.
            string said = string.Empty;
            bool linked = await Waiting.UntilAsync(async () => !DotnetProcesses.Runs(editor)
                || (said = Text(await Result(client, McpTools.EngineEdit, new() { ["action"] = "read" }))).Contains("Main Camera", StringComparison.Ordinal),
                TimeSpan.FromMinutes(10), Cancel, TimeSpan.FromSeconds(2));
            Assert.True(linked && DotnetProcesses.Runs(editor), $"The Unity Editor did not link and read its scene ({said}): "
                + string.Join('\n', File.Exists(log) ? File.ReadLines(log).Where(l => l.Contains("error", StringComparison.Ordinal)).Distinct().Take(5) : []));
            JsonElement read = await Call(client, McpTools.EngineEdit, new() { ["action"] = "read" });
            Assert.True(JsonMembers.Text(read, "scene") == "Assets/Scenes/Main.unity" && JsonMembers.Bool(read, "unsaved") != true
                && JsonMembers.Items(read, "objects").Any(o => JsonMembers.Text(o, "path") == "Main Camera" && JsonMembers.Texts(o, "components").Contains("Camera")),
                $"engine_edit's read did not give the open scene's camera with its components, saved: {read}");

            JsonElement added = await Call(client, McpTools.EngineEdit, new() { ["action"] = "add", ["object"] = "Wheel", ["type"] = "Spinner" });
            Assert.Equal("Wheel", JsonMembers.Text(added, "object"));
            Assert.Equal("1", Speed(await Call(client, McpTools.EngineEdit, new() { ["action"] = "read", ["object"] = "Wheel" })));
            // Two flags together are read as their number, which set again leaves them (#4130).
            foreach ((int given, string wanted) in ((int, string)[])[(4, "\"Back\""), (3, "3")])
            {
                await Call(client, McpTools.EngineEdit, new() { ["action"] = "set", ["object"] = "Wheel", ["properties"] = new Dictionary<string, object?> { ["Spinner.Turns"] = given } });
                Assert.Equal(wanted, Spinner(await Call(client, McpTools.EngineEdit, new() { ["action"] = "read", ["object"] = "Wheel" }), "Turns"));
            }
            await Call(client, McpTools.EngineEdit, new() { ["action"] = "set", ["object"] = "Wheel", ["properties"] = new Dictionary<string, object?> { ["Spinner.Speed"] = 5 } });
            JsonElement set = await Call(client, McpTools.EngineEdit, new() { ["action"] = "read", ["object"] = "Wheel" });
            Assert.True(Speed(set) == "5" && JsonMembers.Bool(set, "unsaved") == true && !File.ReadAllText(scene).Contains("Wheel", StringComparison.Ordinal),
                $"The Spinner's Speed was not set in the scene as the editor holds it, unsaved, its file as it was: {set}");

            // The scene's file, which the editor holds unsaved, is the person's to write over (#4260).
            string held = Refusals.HeldInUnity(App.Unity.UnityWording.UnsavedIn("Main.unity")).English;
            await Until(async () => (said = Text(await Result(client, McpTools.CodeEdit, new() { ["path"] = "Assets/Scenes/Main.unity", ["oldText"] = "m_Name: Main Camera", ["newText"] = "m_Name: Camera" })))
                .Contains(held, StringComparison.Ordinal), $"an edit of the scene Unity holds unsaved to be refused: {said}");

            // One undo in Unity takes back the property alone, the step the agent's set made.
            string undone = Path.Combine(keep, "undone");
            File.WriteAllText(Path.Combine(keep, "undo"), "undo\n");
            await Until(() => File.Exists(undone) && File.ReadAllText(undone).Contains("Passenger: set Spinner.Speed of Wheel", StringComparison.Ordinal),
                $"Unity's undo to take back the agent's set as one step: it undid '{(File.Exists(undone) ? File.ReadAllText(undone) : string.Empty)}'");
            Assert.Equal("1", Speed(await Call(client, McpTools.EngineEdit, new() { ["action"] = "read", ["object"] = "Wheel" })));

            await Call(client, McpTools.EngineEdit, new() { ["action"] = "save" });
            string saved = File.ReadAllText(scene);
            Assert.True(saved.Contains("m_Name: Wheel", StringComparison.Ordinal) && saved.Contains("Speed: 1", StringComparison.Ordinal),
                $"The scene's file, saved, does not hold the Wheel added with its Speed as undone:\n{saved}");

            // A prefab reached in Prefab Mode: a GameObject added under its root, saved to its file, then the scene opened again.
            Assert.Equal("Assets/Prefabs/Crate.prefab", JsonMembers.Text(await Call(client, McpTools.EngineEdit, new() { ["action"] = "open", ["scene"] = "Assets/Prefabs/Crate.prefab" }), "scene"));
            await Call(client, McpTools.EngineEdit, new() { ["action"] = "add", ["object"] = "Crate/Lid", ["type"] = "Light" });
            await Call(client, McpTools.EngineEdit, new() { ["action"] = "save" });
            string prefab = File.ReadAllText(Path.Combine(project, "Assets", "Prefabs", "Crate.prefab"));
            Assert.True(prefab.Contains("m_Name: Lid", StringComparison.Ordinal), $"The prefab's file, saved in Prefab Mode, does not hold the Lid added:\n{prefab}");
            Assert.Equal("Assets/Scenes/Main.unity", JsonMembers.Text(await Call(client, McpTools.EngineEdit, new() { ["action"] = "open", ["scene"] = "Assets/Scenes/Main.unity" }), "scene"));

            // Play mode's scenes are the app_ tools': engine_edit is refused until the editor stops.
            await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.UnityPlay });
            string plays = Refusals.UnityEditorPlays(Path.GetFileName(project)).English;
            await Until(async () => (said = Text(await Result(client, McpTools.EngineEdit, new() { ["action"] = "read" }))).Contains(plays, StringComparison.Ordinal),
                $"engine_edit to be refused while the editor plays: {said}");
            await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.UnityStop });
        }
        finally
        {
            File.WriteAllText(stop, "stop");
            if (editor is not null)
            {
                if (!await Waiting.Within(editor.WaitForExitAsync(Cancel), TimeSpan.FromMinutes(2), Cancel))
                {
                    ChildProcesses.Kill(editor);
                }
                editor.Dispose();
            }
        }
        UnityLiveTests.PackageSaidNothing(project);
        TestFolders.Delete(project);
    }

    /// <summary>An agent's build on a Unity 7 project no editor has open (else skipped): Android's player refused in Passenger's
    /// words, as Unity builds no CoreCLR player of it, and this machine's exported by Unity headless through Passenger's
    /// package to the folder the agent names.</summary>
    [Fact]
    public async Task An_agents_build_exports_a_Unity_player_where_Unity_builds_it_on_CoreCLR_and_refuses_one_it_does_not()
    {
        UnityEditor unity = UnityLiveTests.Installed();
        using IDisposable hang = Limits.BeginHang();
        string project = PathNames.Canonical(TestFolders.Create("unity-mcp-export-"));
        try
        {
            TestFolders.Write(project, UnityProject.VersionFile, $"m_EditorVersion: {unity.Version}\n");
            TestFolders.Write(project, "ProjectSettings/ProjectSettings.asset", UnityLiveTests.Settings + "\n");
            TestFolders.Write(project, "Packages/manifest.json", """{ "dependencies": {} }""");
            foreach ((string file, string text) in App.Unity.UnityPackageFiles.Carried)
            {
                TestFolders.Write(UnityPackage.FolderIn(project), file, text);
            }
            TestFolders.Write(project, "Assets/Scripts/Spinner.cs", "using UnityEngine;\n\npublic class Spinner : MonoBehaviour\n{\n    public float Speed = 1;\n}\n");
            UnityLiveTests.WriteScenes(project);
            Dictionary<string, string?> home = new() { [UnityLiveTests.FixedHome] = TestFolders.Create("unity-mcp-export-home-") };
            await using McpClient client = await Start(["--mcp", project], environment: home, languageServer: false);
            UnityPlatformSupport android = UnityPlatforms.Of(unity).First(p => p.Platform.Name == "Android");
            JsonElement refused = await Call(client, McpTools.ProjectBuild, new() { ["preset"] = "Android" });
            Assert.True(!refused.GetProperty("succeeded").GetBoolean() && refused.GetProperty("outcome").GetString()!
                .Contains(Refusals.UnityPlayerRefused(android, unity.Version)!.English, StringComparison.Ordinal), $"build's export of Android's player was not refused as Unity builds it: {refused}");
            UnityPlatform here = UnityPlatforms.All.First(p => p.RunsHere);
            JsonElement exported = await Call(client, McpTools.ProjectBuild, new() { ["preset"] = here.Name, ["exportPath"] = "Builds/Agent" });
            string agent = Path.Combine(project, "Builds", "Agent");
            Assert.True(exported.GetProperty("succeeded").GetBoolean() && PathNames.Same(exported.GetProperty("folder").GetString()!, agent)
                && Path.Exists(UnityPlatforms.OutputIn(agent, here, Path.GetFileName(project))), $"build did not export {here.Name}'s player to Builds/Agent: {exported}");
        }
        finally
        {
            TestFolders.Delete(project);
        }
    }

    /// <summary>The Spinner's Speed as engine_edit read it of a GameObject.</summary>
    private static string? Speed(JsonElement read) => Spinner(read, "Speed");

    /// <summary>A property of the Spinner's as engine_edit read it of a GameObject.</summary>
    private static string? Spinner(JsonElement read, string property) => JsonMembers.Items(read, "components").Where(c => JsonMembers.Text(c, "type") == "Spinner")
        .SelectMany(c => JsonMembers.Items(c, "properties")).Where(p => JsonMembers.Text(p, "path") == property)
        .Select(p => JsonMembers.Value(p, "value")?.GetRawText()).FirstOrDefault();

    /// <summary>The folder Unity fetches the stand-in package into, under a project's Library/PackageCache.</summary>
    private const string Kit = "com.example.kit@1.2.0";

    /// <summary>The stand-in package's sources and the project building it as Unity builds a package, its symbols naming its
    /// sources from the Unity project's folder (./Library/PackageCache/…); the project's file.</summary>
    private static string WriteKit(string project)
    {
        TestFolders.Write(project, $"Library/PackageCache/{Kit}/Kit.cs", "namespace Example.Kit\n{\n    public sealed class Wheel\n    {\n        public Hub Centre;\n    }\n}\n");
        TestFolders.Write(project, $"Library/PackageCache/{Kit}/Hub.cs", "namespace Example.Kit\n{\n    public sealed class Hub\n    {\n    }\n}\n");
        TestFolders.Write(project, "Assets/Mover.cs", "using Example.Kit;\n\npublic class Mover\n{\n    public Wheel Front;\n}\n");
        return TestFolders.Write(project, $"Library/PackageCache/{Kit}/Kit.gen.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>{TestProjects.Framework}</TargetFramework>
                <AssemblyName>Kit</AssemblyName>
                <PathMap>$([System.IO.Path]::GetFullPath('$(MSBuildProjectDirectory)/../../..'))=.</PathMap>
              </PropertyGroup>
            </Project>
            """);
    }

    /// <summary>The package's source opened before any Go to Declaration led there, as Go to File opens it, read as the
    /// package's code: Go to Declaration in it lands in the package's other source.</summary>
    private async Task PackageSourceReadsOnAsync(McpClient client)
    {
        JsonElement onward = await Call(client, McpTools.CodeDefinition, new() { ["path"] = Path.Combine(UnityProject.PackageCache, Kit, "Kit.cs"), ["line"] = 5, ["column"] = 16 });
        Assert.True(onward.EnumerateArray().ToArray() is [{ } hub] && JsonMembers.Text(hub, "path") == Path.Combine(UnityProject.PackageCache, Kit, "Hub.cs")
            && JsonMembers.Number(hub, "line") == 3 && JsonMembers.Number(hub, "column") == 25,
            $"Go to Declaration in a Unity package's source opened first did not land in the package's other source, as if the file were in no project: {onward}");
    }

    /// <summary>The package's type, from a script using it, declared where the package's build says its source is.</summary>
    private async Task PackageTypeDeclaredInItsSourceAsync(McpClient client)
    {
        JsonElement declared = await Call(client, McpTools.CodeDefinition, new() { ["path"] = "Assets/Mover.cs", ["line"] = 5, ["column"] = 12 });
        Assert.True(declared.EnumerateArray().ToArray() is [{ } place] && JsonMembers.Text(place, "path") == Path.Combine(UnityProject.PackageCache, Kit, "Kit.cs")
            && JsonMembers.Number(place, "line") == 3 && JsonMembers.Number(place, "column") == 25,
            $"Go to Declaration on a Unity package's type did not land on it in the package's source under Library/PackageCache, as its build's symbols name it: {declared}");
    }

    /// <summary>A Unity project Unity compiles itself (its MSBuild compilation off), stood in for as Unity compiled it (no
    /// Unity needed): its project, as the Visual Studio Editor package writes one, compiles against the package's assembly as
    /// Unity built it into Library/ScriptAssemblies, whose symbols name its sources from the project's folder, and the package
    /// folder holds its sources alone. The package's source, opened first, reads on into its other source, and the package's
    /// type is declared in its source.</summary>
    internal async Task A_project_Unity_compiles_itself_declares_a_packages_type_in_its_source()
    {
        string project = PathNames.Canonical(TestFolders.Create("unity-mcp-own-"));
        try
        {
            TestFolders.Write(project, UnityProject.VersionFile, $"m_EditorVersion: {SupportedVersions.Unity.Tested}\n");
            string kit = WriteKit(project);
            string own = TestFolders.Write(project, "Assembly-CSharp.csproj", $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>{TestProjects.Framework}</TargetFramework>
                    <EnableDefaultItems>false</EnableDefaultItems>
                  </PropertyGroup>
                  <ItemGroup>
                    <Compile Include="Assets/Mover.cs" />
                    <Reference Include="Kit">
                      <HintPath>Library/ScriptAssemblies/Kit.dll</HintPath>
                    </Reference>
                  </ItemGroup>
                </Project>
                """);
            TestFolders.Write(project, "own.slnx", "<Solution>\n  <Project Path=\"Assembly-CSharp.csproj\" />\n</Solution>\n");
            foreach (string[] build in (string[][])[["build", kit, "-o", Path.Combine(project, "Library", "ScriptAssemblies")], ["build", own]])
            {
                ChildResult built = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand([.. build, "-nologo", "-v:q"], project), limit: Restore.Limit.Scaled());
                Assert.True(built.Succeeded, $"The package and the project compiling against it could not be built as Unity builds them:\n{built.Output}{built.Error}");
            }
            File.Delete(kit);
            TestFolders.Delete(Path.Combine(Path.GetDirectoryName(kit)!, "obj"));

            await using McpClient client = await Start(["--mcp", project], environment: new() { [StateStore.Variable] = FreshState() });
            await PackageSourceReadsOnAsync(client);
            await PackageTypeDeclaredInItsSourceAsync(client);
        }
        finally
        {
            TestFolders.Delete(project);
        }
    }

    /// <summary>A Unity project of Unity's MSBuild compilation, stood in for as Unity compiled it (no Unity needed): its own
    /// project references a package's under Library/PackageCache, in a folder named as Unity names one, both built in Release
    /// as its compilation data says. Each fresh start reads it in one round of design-time builds, in Release alone, its script
    /// clean; the package's source, opened first, reads on into its other source; the package's type is declared in its source,
    /// its usages each listed once, and no agent may change that file, from a window on the project or on the folder above it.</summary>
    internal async Task A_Unity_projects_code_is_read_as_Unity_compiled_it_and_a_packages_type_declared_in_its_source()
    {
        string outer = PathNames.Canonical(TestFolders.Create("unity-mcp-compiled-"));
        string project = Path.Combine(outer, "Game");
        try
        {
            TestFolders.Write(project, UnityProject.VersionFile, $"m_EditorVersion: {SupportedVersions.Unity.Tested}\n");
            WriteKit(project);
            string own = TestFolders.Write(project, "Assets/Assembly-CSharp.gen.csproj", $$"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>{{TestProjects.Framework}}</TargetFramework>
                  </PropertyGroup>
                  <ItemGroup>
                    <ProjectCapability Include="Unity" />
                    <ProjectReference Include="../Library/PackageCache/{{Kit}}/Kit.gen.csproj" />
                  </ItemGroup>
                </Project>
                """);
            TestFolders.Write(project, "compiled.slnx", "<Solution>\n  <Project Path=\"Assets/Assembly-CSharp.gen.csproj\" />\n</Solution>\n");
            ChildResult built = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", own, "-c", "Release", "-nologo", "-v:q"], project), limit: Restore.Limit.Scaled());
            Assert.True(built.Succeeded, $"The project and its package could not be built in Release as Unity builds them:\n{built.Output}{built.Error}");
            TestFolders.Write(project, Path.Combine(UnityProject.CompilationData, "EditorRelease.json"), "{}\n");

            McpClient? client = null;
            for (int start = 1; start <= 3; start++)
            {
                if (client is not null)
                {
                    await client.DisposeAsync();
                }
                string state = FreshState();
                client = await Start(["--mcp", project], environment: new() { [StateStore.Variable] = state });
                JsonElement[] found = [.. (await Call(client, McpTools.CodeProblems, new() { ["path"] = "Assets/Mover.cs" })).EnumerateArray()];
                Assert.True(!found.Any(d => JsonMembers.Text(d, "severity") == "error"),
                    $"Start {start}: a script using a package's type was read with errors, as if Unity had compiled the package in another configuration: {string.Join("; ", found.Select(d => d.ToString()))}");
                string logged = Path.Combine(state, "logs", "passenger.log");
                string log = string.Empty;
                await Until(() => (log = Ui.Shared(logged)).Contains(") loaded ", StringComparison.Ordinal), $"start {start}'s log to say the language server loaded the project");
                string[] configured = [.. Directory.GetDirectories(Path.Combine(project, "Assets", "obj")).Select(Path.GetFileName).OfType<string>()];
                Assert.True(log.Contains("at design time ahead of its window", StringComparison.Ordinal) && !log.Contains("at design time in", StringComparison.Ordinal)
                    && configured.SequenceEqual(["Release"]),
                    $"Start {start} of a Unity project compiled in Release built it at design time in another round, or in another configuration (obj holds {string.Join(", ", configured)}):\n{log}");
            }

            await PackageSourceReadsOnAsync(client!);
            await PackageTypeDeclaredInItsSourceAsync(client!);
            string source = Path.Combine(UnityProject.PackageCache, Kit, "Kit.cs");
            CallToolResult changed = await Result(client!, McpTools.CodeEdit, new() { ["path"] = source, ["oldText"] = "Wheel", ["newText"] = "Tyre" });
            Assert.True(changed.IsError == true && Text(changed).Contains(Refusals.OfUnityPackage("Kit.cs", "com.example.kit").English, StringComparison.Ordinal)
                && File.ReadAllText(Path.Combine(project, source)).Contains("class Wheel", StringComparison.Ordinal),
                $"A file of a package Unity fetched was changed by an agent, or its refusal did not say whose it is: {Text(changed)}");

            // Its usages, asked from the package's source or from a script, list each place once, the declaration in that source.
            string[] both = [$"{source} 3:25", $"{Path.Combine(UnityProject.Assets, "Mover.cs")} 5:12"];
            foreach ((string path, int line, int column) in ((string, int, int)[])[(source, 3, 25), ("Assets/Mover.cs", 5, 12)])
            {
                JsonElement used = await Call(client!, McpTools.CodeUsages, new() { ["path"] = path, ["line"] = line, ["column"] = column });
                string[] places = [.. JsonMembers.Items(used, "files").SelectMany(file => JsonMembers.Texts(file, "places")
                    .Select(place => $"{JsonMembers.Text(file, "path")} {place.Split(' ')[0]}"))];
                Assert.True(places.Order(StringComparer.Ordinal).SequenceEqual(both.Order(StringComparer.Ordinal)),
                    $"Usages of a Unity package's type asked from {path} did not list its declaration in the package's source and its use, each once: {used}");
            }
            await client!.DisposeAsync();

            // A Unity project's fetched packages are read-only to a window whose folder only holds it, as to one opened on it.
            await using McpClient above = await Start(["--mcp", outer], languageServer: false, environment: new() { [StateStore.Variable] = FreshState() });
            CallToolResult held = await Result(above, McpTools.CodeEdit, new() { ["path"] = Path.Combine("Game", source), ["oldText"] = "Wheel", ["newText"] = "Tyre" });
            Assert.True(held.IsError == true && Text(held).Contains(Refusals.OfUnityPackage("Kit.cs", "com.example.kit").English, StringComparison.Ordinal)
                && File.ReadAllText(Path.Combine(project, source)).Contains("class Wheel", StringComparison.Ordinal),
                $"A file of a package Unity fetched into a project below the open folder was changed by an agent, or its refusal did not say whose it is: {Text(held)}");
        }
        finally
        {
            TestFolders.Delete(outer);
        }
    }

    internal async Task An_agents_own_passenger_links_an_editor_started_on_its_state_and_reads_the_scenes_it_plays()
    {
        string project = PathNames.Canonical(TestFolders.Create("unity-mcp-"));
        try
        {
            Directory.CreateDirectory(Path.Combine(project, UnityProject.Assets, "Scripts"));
            Directory.CreateDirectory(Path.Combine(project, UnityProject.Packages));
            TestFolders.Write(project, UnityProject.VersionFile, $"m_EditorVersion: {SupportedVersions.Unity.Tested}\n");
            string mover = TestFolders.Write(project, "Assets/Scripts/Mover.cs", "using UnityEngine;\n\npublic class Mover : MonoBehaviour\n{\n    public int Frames;\n}\n");
            string game = Path.Combine(project, "Game");
            TestFolders.Write(game, "project.godot", "config_version=5\n\n[application]\n\nconfig/name=\"Ticker\"\n");
            await using McpClient client = await Start(["--mcp", project], languageServer: false);
            await Until(() => UnityEditorStandIn.ListingOf(project, OwnState) is not null, "the agent's Passenger to list itself in its state for the Unity project's editors");
            await Until(() => Listed(Path.Combine(OwnState, "godot-editors"), game), "the agent's Passenger to list itself in its state for the Godot project's editors");
            // A person's editor looks in the person's state, standing here as this process's, where nothing names the agent's Passenger.
            Assert.True(UnityEditorStandIn.ListingOf(project, StateStore.DefaultRoot) is null && !Listed(Path.Combine(StateStore.DefaultRoot, "godot-editors"), game),
                "The agent's own Passenger listed itself where a person's editors look");
            CallToolResult unlinked = await Result(client, McpTools.IdeAction, new() { ["action"] = AppActions.UnityPlay });
            Assert.True(unlinked.IsError == true && Text(unlinked).Contains(Refusals.UnityEditorIsPersons.English, StringComparison.Ordinal),
                $"Play in Unity Editor, with no editor linked to the agent's own Passenger, did not refuse as the person's editor: {Text(unlinked)}");

            UnityEditorStandIn editor = await UnityEditorStandIn.ConnectAsync(UnityEditorStandIn.ListingOf(project, OwnState)!.Value, project, batch: true);
            Assert.DoesNotContain("person's own", Text(await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.UnityPlay })), StringComparison.Ordinal);
            await Until(() => editor.Asked.Contains("play"), $"Play in Unity Editor to reach the editor linked to the agent's own Passenger; it heard {string.Join(", ", editor.Asked)}");

            Func<JsonObject> scene = () => new JsonObject
            {
                ["nodes"] = new JsonArray(
                    new JsonObject { ["scene"] = "Assets/Scenes/Main.unity", ["name"] = "Main", ["children"] = 2 },
                    new JsonObject { ["id"] = "18446744073709551000", ["name"] = "Mover", ["type"] = "Mover", ["components"] = new JsonArray("Transform", "Mover"), ["active"] = true, ["children"] = 1 },
                    new JsonObject { ["id"] = "77", ["name"] = "Wheel", ["type"] = "MeshRenderer", ["components"] = new JsonArray("Transform", "MeshRenderer"), ["active"] = false, ["children"] = 0 },
                    new JsonObject { ["id"] = "78", ["name"] = "Main Camera", ["type"] = "Camera", ["components"] = new JsonArray("Transform", "Camera"), ["active"] = true, ["children"] = 0 }),
            };
            editor.Results["scene"] = scene;
            string frames = "12";
            editor.Results["object"] = () => new JsonObject
            {
                ["name"] = "Mover",
                ["type"] = "Mover",
                ["script"] = mover,
                ["properties"] = new JsonArray(
                    new JsonObject { ["name"] = "Position", ["owner"] = "Transform", ["type"] = "Vector3", ["value"] = "(1.00, 2.00, 0.00)" },
                    new JsonObject { ["name"] = "Frames", ["owner"] = "Mover", ["type"] = "int", ["value"] = frames, ["component"] = 1, ["path"] = "Frames", ["kind"] = "Integer" }),
            };
            editor.Told["set"] = asked =>
            {
                frames = JsonMembers.Value(asked, "value")?.GetRawText() ?? frames;
                return [];
            };
            await editor.TellAsync("state", new JsonObject { ["playing"] = true, ["paused"] = false });
            string tree = string.Empty;
            await Until(async () => (tree = Text(await Result(client, McpTools.UiTree))).Contains("Wheel", StringComparison.Ordinal), $"ui_tree to read the scenes the editor plays: {tree}");
            Assert.Contains("Mover#Mover.Transform.Mover @", tree, StringComparison.Ordinal);
            Assert.Contains("MeshRenderer#Wheel.Transform.MeshRenderer @77 [hidden]", tree, StringComparison.Ordinal);
            Assert.Contains("Wheel", Text(await Call(client, McpTools.UiTree, new() { ["filter"] = ".MeshRenderer" })), StringComparison.Ordinal);

            JsonElement details = await Call(client, McpTools.UiElement, new() { ["control"] = "#Mover", ["properties"] = "Frames" });
            Assert.True(JsonMembers.Text(details, "xaml") is { } script && script.EndsWith("Mover.cs", StringComparison.Ordinal), $"ui_element named no script of the GameObject's: {details}");
            Assert.True(JsonMembers.Items(details, "properties") is [{ } read] && JsonMembers.Text(read, "value") == "12" && JsonMembers.Text(read, "source") == "Mover",
                $"ui_element did not give the Mover's Frames by its component: {details}");
            Assert.True(editor.Params.TryGetValue("object", out JsonElement asked) && JsonMembers.Text(asked, "id") == "18446744073709551000",
                $"The editor was asked {asked} for the GameObject, not its entity id whole");
            string set = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["text"] = "40", ["control"] = "#Mover", ["property"] = "Frames" }));
            Assert.True(set.Contains("it holds 40 now", StringComparison.Ordinal) && editor.Params.TryGetValue("set", out JsonElement sent) && JsonMembers.Text(sent, "path") == "Frames",
                $"ui_use's property did not set the Mover's Frames in the editor: {set}");
            CallToolResult unset = await Result(client, McpTools.UiUse, new() { ["action"] = "type", ["text"] = "(0, 0, 0)", ["control"] = "#Mover", ["property"] = "Position" });
            Assert.True(unset.IsError == true && Text(unset).Contains(App.Unity.UnityWording.NotSetFromHere("Position", "Vector3").English, StringComparison.Ordinal),
                $"ui_use's property set a property the package gives no way to set, or did not say why: {Text(unset)}");

            // The Game view's picture made from the package's pixels, and input given the game by the Input System's names.
            editor.Results["picture"] = () => new JsonObject
            {
                ["width"] = 1,
                ["height"] = 2,
                ["viewWidth"] = 2,
                ["viewHeight"] = 4,
                // Unity reads its pixels from the bottom row up: red below, blue above.
                ["rgba"] = Convert.ToBase64String([255, 0, 0, 255, 0, 0, 255, 255]),
            };
            CallToolResult picture = await Result(client, McpTools.UiShow);
            using (SKBitmap drawn = SKBitmap.Decode(Assert.Single(picture.Content.OfType<ImageContentBlock>()).DecodedData.ToArray()))
            {
                Assert.True((drawn.Width, drawn.Height, drawn.GetPixel(0, 0), drawn.GetPixel(0, 1)) == (1, 2, SKColors.Blue, SKColors.Red)
                    && Text(picture).Contains("1x2 pixels, of its 2x4", StringComparison.Ordinal),
                    $"ui_show did not give the Game view the editor drew, its top row first: {drawn.Width}x{drawn.Height} {drawn.GetPixel(0, 0)} above {drawn.GetPixel(0, 1)}; {Text(picture)}");
            }
            editor.Results["click"] = () => new JsonObject { ["x"] = 320, ["y"] = 240, ["on"] = "Mover", ["width"] = 640, ["height"] = 480 };
            string clicked = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["control"] = "#Mover", ["button"] = "right", ["modifiers"] = new JsonArray("shift") }));
            Assert.True(clicked.StartsWith("Right-clicked Mover at 320,240", StringComparison.Ordinal) && editor.Params.TryGetValue("click", out JsonElement click)
                && JsonMembers.Text(click, "id") == "18446744073709551000" && JsonMembers.Number(click, "button") == 1 && JsonMembers.Texts(click, "modifiers").SequenceEqual(["LeftShift"]),
                $"ui_use did not ask the editor to right-click the Mover with Shift held: {clicked}");
            await Call(client, McpTools.UiUse, new() { ["action"] = "key", ["keys"] = "ctrl+Left 1" });
            Assert.True(editor.Params.TryGetValue("key", out JsonElement keys) && JsonMembers.Items(keys, "keys") is [{ } left, { } one]
                && JsonMembers.Text(left, "key") == "LeftArrow" && JsonMembers.Texts(left, "modifiers").SequenceEqual(["LeftCtrl"])
                && JsonMembers.Text(one, "key") == "Digit1" && JsonMembers.Text(one, "text") == "1", $"ui_use named keys the Input System has none of: {keys}");
            await Call(client, McpTools.UiUse, new() { ["action"] = "type", ["text"] = "hi" });
            Assert.True(editor.Params.TryGetValue("type", out JsonElement typed) && JsonMembers.Text(typed, "text") == "hi", $"ui_use did not give the game its text: {typed}");

            // With Select Element on, a click picks the GameObject drawn at its point, which the game never reads, and the tree chooses it.
            string picking = Text(await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.SelectElement }));
            Assert.True(picking.Contains(McpTools.UiUse, StringComparison.Ordinal) && editor.Params.TryGetValue("pick", out JsonElement pick) && JsonMembers.Bool(pick, "on") == true,
                $"Select Element in an editor in batch mode did not have it pick, saying ui_use picks: {picking}");
            editor.Results["pickAt"] = () => new JsonObject { ["id"] = "18446744073709551000", ["name"] = "Mover", ["type"] = "Mover" };
            string picked = Text(await Call(client, McpTools.UiUse, new() { ["action"] = "click", ["x"] = 100, ["y"] = 50 }));
            Assert.True(picked.Contains("Select Element picked Mover#Mover", StringComparison.Ordinal) && picked.EndsWith("which the Live Visual Tree chose", StringComparison.Ordinal) && editor.Params.TryGetValue("pickAt", out JsonElement at)
                && JsonMembers.Number(at, "x") == 100 && JsonMembers.Number(at, "y") == 50 && editor.Asked.Count(m => m == "click") == 1,
                $"ui_use with Select Element on did not pick the Mover at its point, or gave the game the click: {picked}");

            // Unity's reload as it plays links the editor again, which reads on through its new link.
            await editor.DisposeAsync();
            editor = await UnityEditorStandIn.ConnectAsync(UnityEditorStandIn.ListingOf(project, OwnState)!.Value, project, playing: true);
            editor.Results["scene"] = scene;
            await Until(async () => (tree = Text(await Result(client, McpTools.UiTree))).Contains("Wheel", StringComparison.Ordinal) && editor.Asked.Contains("scene"),
                $"ui_tree to read the scenes through the editor's new link: {tree}");

            await editor.TellAsync("state", new JsonObject { ["playing"] = false, ["paused"] = false });
            await Until(async () => Text(await Result(client, McpTools.UiTree)).Contains("stopped playing", StringComparison.Ordinal), "ui_tree to say the editor stopped playing");
            await editor.DisposeAsync();
        }
        finally
        {
            TestFolders.Delete(project);
        }
    }

    internal async Task An_agents_own_passenger_named_the_persons_state_folder_lists_itself_for_no_editor()
    {
        string project = PathNames.Canonical(TestFolders.Create("unity-mcp-persons-"));
        string home = PathNames.Canonical(TestFolders.Create("unity-mcp-home-"));
        try
        {
            Directory.CreateDirectory(Path.Combine(project, UnityProject.Assets));
            TestFolders.Write(project, UnityProject.VersionFile, $"m_EditorVersion: {SupportedVersions.Unity.Tested}\n");
            // Where the engines' plugins look for the person's state with this home, as an editor started with no PASSENGER_SETTINGS does.
            (string persons, Dictionary<string, string?> asPersons) = PersonsStateIn(home);
            await using McpClient client = await Start(["--mcp", project], languageServer: false, environment: asPersons);
            string workspace = string.Empty;
            await Until(async () => (workspace = Text(await Call(client, McpTools.IdeWorkspace))).Contains(App.Run.RunConfiguration.UnityEditorName, StringComparison.Ordinal),
                $"the agent's Passenger to read the Unity project: {workspace}");
            Assert.True(UnityEditorStandIn.ListingOf(project, persons) is null, "An agent's own Passenger named the person's own state folder listed itself there, where the person's editors look");
        }
        finally
        {
            TestFolders.Delete(project);
            TestFolders.Delete(home);
        }
    }

    /// <summary>Whether a listing in the folder names the project among its folders.</summary>
    private static bool Listed(string listings, string project) => Directory.Exists(listings) && Directory.EnumerateFiles(listings, "*.json").Any(file =>
    {
        using JsonDocument read = JsonDocument.Parse(File.ReadAllText(file));
        return JsonMembers.Texts(read.RootElement, "folders").Any(f => PathNames.Same(f, project));
    });
}
