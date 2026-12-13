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
                JsonElement used = await Call(client, McpTools.Usages, new() { ["symbol"] = symbol });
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
        JsonElement onward = await Call(client, McpTools.Definition, new() { ["path"] = Path.Combine(UnityProject.PackageCache, Kit, "Kit.cs"), ["line"] = 5, ["column"] = 16 });
        Assert.True(onward.EnumerateArray().ToArray() is [{ } hub] && JsonMembers.Text(hub, "path") == Path.Combine(UnityProject.PackageCache, Kit, "Hub.cs")
            && JsonMembers.Number(hub, "line") == 3 && JsonMembers.Number(hub, "column") == 25,
            $"Go to Declaration in a Unity package's source opened first did not land in the package's other source, as if the file were in no project: {onward}");
    }

    /// <summary>The package's type, from a script using it, declared where the package's build says its source is.</summary>
    private async Task PackageTypeDeclaredInItsSourceAsync(McpClient client)
    {
        JsonElement declared = await Call(client, McpTools.Definition, new() { ["path"] = "Assets/Mover.cs", ["line"] = 5, ["column"] = 12 });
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
                JsonElement[] found = [.. (await Call(client, McpTools.Diagnostics, new() { ["path"] = "Assets/Mover.cs" })).EnumerateArray()];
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
            CallToolResult changed = await Result(client!, McpTools.Edit, new() { ["path"] = source, ["oldText"] = "Wheel", ["newText"] = "Tyre" });
            Assert.True(changed.IsError == true && Text(changed).Contains(Refusals.OfUnityPackage("Kit.cs", "com.example.kit").English, StringComparison.Ordinal)
                && File.ReadAllText(Path.Combine(project, source)).Contains("class Wheel", StringComparison.Ordinal),
                $"A file of a package Unity fetched was changed by an agent, or its refusal did not say whose it is: {Text(changed)}");

            // Its usages, asked from the package's source or from a script, list each place once, the declaration in that source.
            string[] both = [$"{source} 3:25", $"{Path.Combine(UnityProject.Assets, "Mover.cs")} 5:12"];
            foreach ((string path, int line, int column) in ((string, int, int)[])[(source, 3, 25), ("Assets/Mover.cs", 5, 12)])
            {
                JsonElement used = await Call(client!, McpTools.Usages, new() { ["path"] = path, ["line"] = line, ["column"] = column });
                string[] places = [.. JsonMembers.Items(used, "files").SelectMany(file => JsonMembers.Texts(file, "places")
                    .Select(place => $"{JsonMembers.Text(file, "path")} {place.Split(' ')[0]}"))];
                Assert.True(places.Order(StringComparer.Ordinal).SequenceEqual(both.Order(StringComparer.Ordinal)),
                    $"Usages of a Unity package's type asked from {path} did not list its declaration in the package's source and its use, each once: {used}");
            }
            await client!.DisposeAsync();

            // A Unity project's fetched packages are read-only to a window whose folder only holds it, as to one opened on it.
            await using McpClient above = await Start(["--mcp", outer], languageServer: false, environment: new() { [StateStore.Variable] = FreshState() });
            CallToolResult held = await Result(above, McpTools.Edit, new() { ["path"] = Path.Combine("Game", source), ["oldText"] = "Wheel", ["newText"] = "Tyre" });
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
            await Until(async () => (tree = Text(await Result(client, McpTools.AppTree))).Contains("Wheel", StringComparison.Ordinal), $"app_tree to read the scenes the editor plays: {tree}");
            Assert.Contains("Mover#Mover.Transform.Mover @", tree, StringComparison.Ordinal);
            Assert.Contains("MeshRenderer#Wheel.Transform.MeshRenderer @77 [hidden]", tree, StringComparison.Ordinal);
            Assert.Contains("Wheel", Text(await Call(client, McpTools.AppTree, new() { ["filter"] = ".MeshRenderer" })), StringComparison.Ordinal);

            JsonElement details = await Call(client, McpTools.AppDetails, new() { ["control"] = "#Mover", ["properties"] = "Frames" });
            Assert.True(JsonMembers.Text(details, "xaml") is { } script && script.EndsWith("Mover.cs", StringComparison.Ordinal), $"app_details named no script of the GameObject's: {details}");
            Assert.True(JsonMembers.Items(details, "properties") is [{ } read] && JsonMembers.Text(read, "value") == "12" && JsonMembers.Text(read, "source") == "Mover",
                $"app_details did not give the Mover's Frames by its component: {details}");
            Assert.True(editor.Params.TryGetValue("object", out JsonElement asked) && JsonMembers.Text(asked, "id") == "18446744073709551000",
                $"The editor was asked {asked} for the GameObject, not its entity id whole");
            string set = Text(await Call(client, McpTools.AppType, new() { ["text"] = "40", ["control"] = "#Mover", ["property"] = "Frames" }));
            Assert.True(set.Contains("it holds 40 now", StringComparison.Ordinal) && editor.Params.TryGetValue("set", out JsonElement sent) && JsonMembers.Text(sent, "path") == "Frames",
                $"app_type's property did not set the Mover's Frames in the editor: {set}");
            CallToolResult unset = await Result(client, McpTools.AppType, new() { ["text"] = "(0, 0, 0)", ["control"] = "#Mover", ["property"] = "Position" });
            Assert.True(unset.IsError == true && Text(unset).Contains(App.Unity.UnityWording.NotSetFromHere("Position", "Vector3").English, StringComparison.Ordinal),
                $"app_type's property set a property the package gives no way to set, or did not say why: {Text(unset)}");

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
            CallToolResult picture = await Result(client, McpTools.AppScreenshot);
            using (SKBitmap drawn = SKBitmap.Decode(Assert.Single(picture.Content.OfType<ImageContentBlock>()).DecodedData.ToArray()))
            {
                Assert.True((drawn.Width, drawn.Height, drawn.GetPixel(0, 0), drawn.GetPixel(0, 1)) == (1, 2, SKColors.Blue, SKColors.Red)
                    && Text(picture).Contains("1x2 pixels, of its 2x4", StringComparison.Ordinal),
                    $"app_screenshot did not give the Game view the editor drew, its top row first: {drawn.Width}x{drawn.Height} {drawn.GetPixel(0, 0)} above {drawn.GetPixel(0, 1)}; {Text(picture)}");
            }
            editor.Results["click"] = () => new JsonObject { ["x"] = 320, ["y"] = 240, ["on"] = "Mover", ["width"] = 640, ["height"] = 480 };
            string clicked = Text(await Call(client, McpTools.AppClick, new() { ["control"] = "#Mover", ["button"] = "right", ["modifiers"] = new JsonArray("shift") }));
            Assert.True(clicked.StartsWith("Right-clicked Mover at 320,240", StringComparison.Ordinal) && editor.Params.TryGetValue("click", out JsonElement click)
                && JsonMembers.Text(click, "id") == "18446744073709551000" && JsonMembers.Number(click, "button") == 1 && JsonMembers.Texts(click, "modifiers").SequenceEqual(["LeftShift"]),
                $"app_click did not ask the editor to right-click the Mover with Shift held: {clicked}");
            await Call(client, McpTools.AppKey, new() { ["keys"] = "ctrl+Left 1" });
            Assert.True(editor.Params.TryGetValue("key", out JsonElement keys) && JsonMembers.Items(keys, "keys") is [{ } left, { } one]
                && JsonMembers.Text(left, "key") == "LeftArrow" && JsonMembers.Texts(left, "modifiers").SequenceEqual(["LeftCtrl"])
                && JsonMembers.Text(one, "key") == "Digit1" && JsonMembers.Text(one, "text") == "1", $"app_key named keys the Input System has none of: {keys}");
            await Call(client, McpTools.AppType, new() { ["text"] = "hi" });
            Assert.True(editor.Params.TryGetValue("type", out JsonElement typed) && JsonMembers.Text(typed, "text") == "hi", $"app_type did not give the game its text: {typed}");

            // With Select Element on, a click picks the GameObject drawn at its point, which the game never reads, and the tree chooses it.
            string picking = Text(await Call(client, McpTools.IdeAction, new() { ["action"] = AppActions.SelectElement }));
            Assert.True(picking.Contains(McpTools.AppClick, StringComparison.Ordinal) && editor.Params.TryGetValue("pick", out JsonElement pick) && JsonMembers.Bool(pick, "on") == true,
                $"Select Element in an editor in batch mode did not have it pick, saying app_click picks: {picking}");
            editor.Results["pickAt"] = () => new JsonObject { ["id"] = "18446744073709551000", ["name"] = "Mover", ["type"] = "Mover" };
            string picked = Text(await Call(client, McpTools.AppClick, new() { ["x"] = 100, ["y"] = 50 }));
            Assert.True(picked.Contains("Select Element picked Mover#Mover", StringComparison.Ordinal) && picked.EndsWith("which the Live Visual Tree chose", StringComparison.Ordinal) && editor.Params.TryGetValue("pickAt", out JsonElement at)
                && JsonMembers.Number(at, "x") == 100 && JsonMembers.Number(at, "y") == 50 && editor.Asked.Count(m => m == "click") == 1,
                $"app_click with Select Element on did not pick the Mover at its point, or gave the game the click: {picked}");

            // Unity's reload as it plays links the editor again, which reads on through its new link.
            await editor.DisposeAsync();
            editor = await UnityEditorStandIn.ConnectAsync(UnityEditorStandIn.ListingOf(project, OwnState)!.Value, project, playing: true);
            editor.Results["scene"] = scene;
            await Until(async () => (tree = Text(await Result(client, McpTools.AppTree))).Contains("Wheel", StringComparison.Ordinal) && editor.Asked.Contains("scene"),
                $"app_tree to read the scenes through the editor's new link: {tree}");

            await editor.TellAsync("state", new JsonObject { ["playing"] = false, ["paused"] = false });
            await Until(async () => Text(await Result(client, McpTools.AppTree)).Contains("stopped playing", StringComparison.Ordinal), "app_tree to say the editor stopped playing");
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
            await Until(async () => (workspace = Text(await Call(client, McpTools.Workspace))).Contains(App.Run.RunConfiguration.UnityEditorName, StringComparison.Ordinal),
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
