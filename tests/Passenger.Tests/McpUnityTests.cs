using System.Text.Json;
using System.Text.Json.Nodes;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>An agent's own Passenger (--mcp) on a Unity project with a Godot game beside it, its state folder named: it lists
/// itself there for both engines' editors, so an editor started on that state links to it, and Passenger's package in a
/// Unity Editor, stood in for here (no Unity needed), is then the agent's to play, and its Play mode the agent's app_ tools
/// read as a Godot game's: the scenes' GameObjects, and one GameObject's components' properties with its script, read on
/// as the editor links again while it plays. Its Passenger is a process of its own, so it runs beside the window tests.</summary>
[Collection(Beside.Name)]
public sealed class McpUnityTests : McpRig
{
    [Fact]
    public async Task An_agents_own_passenger_links_an_editor_started_on_its_state_and_reads_the_scenes_it_plays()
    {
        string project = PathNames.Canonical(TestFolders.Create("unity-mcp-"));
        try
        {
            Directory.CreateDirectory(Path.Combine(project, UnityProject.Assets, "Scripts"));
            Directory.CreateDirectory(Path.Combine(project, UnityProject.Packages));
            TestFolders.Write(project, UnityProject.VersionFile, "m_EditorVersion: 7000.0.0a22\n");
            string mover = TestFolders.Write(project, "Assets/Scripts/Mover.cs", "using UnityEngine;\n\npublic class Mover : MonoBehaviour\n{\n    public int Frames;\n}\n");
            string game = Path.Combine(project, "Game");
            TestFolders.Write(game, "project.godot", "config_version=5\n\n[application]\n\nconfig/name=\"Ticker\"\n");
            await using McpClient client = await Start(["--mcp", project], languageServer: false);
            await Until(() => UnityEditorStandIn.ListingOf(project, OwnState) is not null, "the agent's Passenger to list itself in its state for the Unity project's editors");
            await Until(() => Listed(Path.Combine(OwnState, "godot-editors"), game), "the agent's Passenger to list itself in its state for the Godot project's editors");

            UnityEditorStandIn editor = await UnityEditorStandIn.ConnectAsync(UnityEditorStandIn.ListingOf(project, OwnState)!.Value, project);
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
            editor.Results["object"] = () => new JsonObject
            {
                ["name"] = "Mover",
                ["type"] = "Mover",
                ["script"] = mover,
                ["properties"] = new JsonArray(
                    new JsonObject { ["name"] = "Position", ["owner"] = "Transform", ["type"] = "Vector3", ["value"] = "(1.00, 2.00, 0.00)" },
                    new JsonObject { ["name"] = "Frames", ["owner"] = "Mover", ["type"] = "int", ["value"] = "12" }),
            };
            await editor.TellAsync("state", new JsonObject { ["playing"] = true, ["paused"] = false });
            string tree = string.Empty;
            await Until(async () => (tree = Text(await Result(client, McpTools.AppTree))).Contains("Wheel", StringComparison.Ordinal), $"app_tree to read the scenes the editor plays: {tree}");
            Assert.Contains("Mover#Mover.Transform.Mover @", tree, StringComparison.Ordinal);
            Assert.Contains("MeshRenderer#Wheel.Transform.MeshRenderer @77 [hidden]", tree, StringComparison.Ordinal);
            Assert.Contains("Wheel", Text(await Call(client, McpTools.AppTree, new() { ["filter"] = ".MeshRenderer" })), StringComparison.Ordinal);

            JsonElement details = await Call(client, McpTools.AppDetails, new() { ["control"] = "#Mover", ["properties"] = "Frames" });
            Assert.True(JsonMembers.Text(details, "xaml") is { } script && script.EndsWith("Mover.cs", StringComparison.Ordinal), $"app_details named no script of the GameObject's: {details}");
            Assert.True(JsonMembers.Items(details, "properties") is [{ } frames] && JsonMembers.Text(frames, "value") == "12" && JsonMembers.Text(frames, "source") == "Mover",
                $"app_details did not give the Mover's Frames by its component: {details}");
            Assert.True(editor.Params.TryGetValue("object", out JsonElement asked) && JsonMembers.Text(asked, "id") == "18446744073709551000",
                $"The editor was asked {asked} for the GameObject, not its entity id whole");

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

    /// <summary>Whether a listing in the folder names the project among its folders.</summary>
    private static bool Listed(string listings, string project) => Directory.Exists(listings) && Directory.EnumerateFiles(listings, "*.json").Any(file =>
    {
        using JsonDocument read = JsonDocument.Parse(File.ReadAllText(file));
        return JsonMembers.Texts(read.RootElement, "folders").Any(f => PathNames.Same(f, project));
    });
}
