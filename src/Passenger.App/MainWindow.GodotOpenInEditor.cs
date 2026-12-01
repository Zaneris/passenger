using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Passenger.App.Godot;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.App.EditorLinks;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;
using Passenger.Workspace.GDScript;

namespace Passenger.App;

/// <summary>Open in Godot Editor: Godot's editor on the scene at hand, at its node: a scene's node the caret is in, the node
/// a script open is on, or the node the caret's node path names (a GetNode string in C#; <c>$Path</c>, <c>%Unique</c> or a
/// get_node string in GDScript, read by its parser). An editor connected through Passenger's addon opens the scene and selects the node itself, in front, so no
/// second editor starts. With none open, the folder's Godot Editor configuration starts one on the scene, Godot's command
/// line naming the scene alone: the node is selected once the addon there connects, and only so. An editor open without the
/// addon is left alone, since its command line would start a second.</summary>
public partial class MainWindow
{
    /// <summary>A C# GetNode path around the caret on its line: the path's own characters.</summary>
    private static readonly Regex NodePathCall = new(@"GetNode(?:OrNull)?\s*(?:<[^()]*>)?\s*\(\s*(?:new\s+NodePath\s*\(\s*)?""(?<path>[^""]*)""",
        RegexOptions.CultureInvariant);

    /// <summary>The project, scene and node a launch from here asked an editor to open, which the first editor on that project
    /// to connect through the addon then selects; null for none.</summary>
    private (string Folder, string Scene, string Node)? selectOnConnect;

    private void AddGodotOpenInEditor()
    {
        actions!.Add(new IdeAction(AppActions.GodotOpenInEditor, ActionTitles.GodotOpenInEditor, ActionGroups.Godot, _ => IdeErrors.Observe(OpenInGodotEditorAsync()))
        {
            WhyNot = _ => Folder is null ? Refusals.NoFolder : Untrusted() is { } untrusted ? untrusted : GodotAtHand() is null ? Refusals.NoGodotProject
                : Editors.Active?.Path is { } path && GodotOfFile(path) is not null && (GodotFileKinds.IsScene(path) || IsGodotScript(path)) ? null : Refusals.NoGodotScene,
            Menus = [new MenuPlace("Tools", 0, 13)],
            Words = ["Godot", "scene", "node", "editor", "select"],
            Works = AppActions.GodotOpenInEditor,
        });
    }

    private static bool IsGodotScript(string path) =>
        path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || GodotFileKinds.IsScript(path);

    private async Task OpenInGodotEditorAsync()
    {
        UiThread.Check();
        if (work.Begin(AppActions.GodotOpenInEditor, GodotWording.FindingSceneAtHand, stoppable: false) is not { } working)
        {
            return;
        }
        using (working)
        {
            (bool done, Words said) = await OpenInGodotEditorAsync(working);
            Told(working, done, said);
        }
    }

    private async Task<(bool Done, Words Said)> OpenInGodotEditorAsync(Working working)
    {
        if (Editors.Active is not { } shown || GodotOfFile(shown.Path) is not { } folder)
        {
            return (false, GodotAtHand() is null ? Refusals.NoGodotProject : Refusals.NoGodotScene);
        }
        int caret = Editors.CodeEditor.Document == shown.Text ? Editors.CodeEditor.Selections.Primary.Caret : shown.Selections.Primary.Caret;
        (string? scene, string node, Words? why) = await GodotPlaceAtAsync(folder, shown, caret);
        if (scene is null)
        {
            return (false, why ?? Refusals.NoGodotScene);
        }
        string name = Path.GetFileName(folder);
        Words place = node == "." ? Words.Verbatim(Path.GetFileName(scene)) : GodotWording.NodeInScene(node, Path.GetFileName(scene));
        Words addonAction = actions?[AppActions.GodotAddon]?.Title ?? Words.Verbatim(AppActions.GodotAddon);
        if (session.GodotEditors.Editors.FirstOrDefault(e => PathNames.Same(e.Project, folder) && e.Addon >= AddonActs) is { } editor)
        {
            working.Say(GodotWording.AskingEditorToShow(place));
            editor.SelectionAsked = (scene, node);
            try
            {
                await editor.RequestAsync("scene_select", new JsonObject { ["scene"] = scene, ["node"] = node, ["front"] = !AgentAsks.Beside }, Waits.Of(TimeSpan.FromSeconds(30)));
            }
            catch (Exception refused) when (refused is EditorRefused or TimeoutException)
            {
                editor.SelectionAsked = null;
                return (false, GodotWording.EditorDidNotShow(name, place, RefusedException.Of(refused)));
            }
            return (true, why is null ? GodotWording.EditorShows(name, place) : GodotWording.EditorShowsSaying(name, place, why));
        }
        if (session.GodotEditors.Editors.FirstOrDefault(e => PathNames.Same(e.Project, folder)) is { } older)
        {
            return (false, GodotWording.AddonTooOld(name, older.Addon, addonAction));
        }
        working.Say(GodotWording.LookingForEditor);
        if (await session.GodotIde.IsOpenAsync(folder))
        {
            return (false, GodotWording.EditorWithoutAddon(name, addonAction));
        }
        if (session.RunProjects.FirstOrDefault(p => p.GodotFolder is { } at && PathNames.Same(at, folder)) is not { } project
            || session.Configurations.All.FirstOrDefault(c => c.GodotEditor && PathNames.Same(c.Project, project.Path)) is not { } configuration)
        {
            return (false, GodotWording.EditorNotOpen(name));
        }
        bool addon = await BackgroundWork.Run(() => FileText.Load(Path.Combine(folder, GodotProject.FileName)) is { } text
            && GodotPlugins.Read(folder, GodotAddon.Enabled(text.Text)).Any(p => GodotAddon.Is(p) && p.Enabled));
        working.Say(GodotWording.StartingEditorOn(Path.GetFileName(scene)));
        selectOnConnect = addon && node != "." ? (folder, scene, node) : null;
        string kept = session.Configurations.Chosen?.Name ?? configuration.Name;
        session.Configurations.Select(configuration.Name);
        // Godot's command line opens a scene in its editor, which it names after --editor, and no node in it.
        Words? refusedRun = await buildRun.RunAsync(arguments: scene);
        session.Configurations.Select(kept);
        if (refusedRun is not null)
        {
            selectOnConnect = null;
            return (false, GodotWording.EditorCouldNotOpen(name, refusedRun));
        }
        return (true, node == "." ? GodotWording.EditorOpensAt(name, Path.GetFileName(scene))
            : addon ? GodotWording.EditorOpensSelecting(name, Path.GetFileName(scene), node)
            : GodotWording.EditorOpensWithoutNode(name, Path.GetFileName(scene), node, addonAction));
    }

    /// <summary>The scene (res://) and node path in it a file at a caret leads to, with words where it says more (a node path
    /// the scenes do not know); no scene, saying why, where there is none.</summary>
    private async Task<(string? Scene, string Node, Words? Why)> GodotPlaceAtAsync(string folder, OpenDocument shown, int caret)
    {
        TextSnapshot text = shown.Text.Snapshot;
        if (GodotResPaths.Of(folder, shown.Path) is not { } res)
        {
            return (null, ".", null);
        }
        if (GodotFileKinds.IsScene(shown.Path))
        {
            int line = text.GetLineFromOffset(Math.Min(caret, text.Length));
            Passenger.Workspace.GodotNode? at = GodotFile.Parse(text.ToString()) is { } parsed ? parsed.Nodes.LastOrDefault(n => n.Section.Line <= line) : null;
            return (res, at?.PathInScene ?? ".", null);
        }
        GodotScenes scenes = await session.GodotScenes.ScenesAsync(folder);
        string? main = await BackgroundWork.Run(() => GodotProject.Read(folder)?.MainScene);
        IReadOnlyList<(string Scene, GodotTreeNode Node)> attached = scenes.AttachedOf(res) is { Count: > 0 } own ? own : scenes.RunsOf(res);
        if (attached.Count == 0)
        {
            return (null, ".", GodotWording.NoSceneRuns(shown.Name));
        }
        (string scene, GodotTreeNode node) = attached.FirstOrDefault(a => a.Scene == main) is { Node: not null } first ? first : attached[0];
        int offset = Math.Min(caret, text.Length);
        int row = text.GetLineFromOffset(offset);
        int column = offset - text.GetLineStart(row);
        // A GDScript's own parser reads its $Path, %Unique and get_node strings.
        string? path = GodotFileKinds.IsScript(shown.Path)
            ? await BackgroundWork.Run(() => GDScriptNodePaths.At(GDScriptTree.Parse(text.ToString()), offset))
            : NodePathCall.Matches(text.GetLineText(row)).FirstOrDefault(m => m.Index <= column && column <= m.Index + m.Length)?.Groups["path"].Value;
        if (path is null)
        {
            return (scene, node.Path, null);
        }
        if (GodotScenes.Resolve(node, path).Found is not { } target)
        {
            return (scene, node.Path, GodotWording.NoNodeAtPath(Path.GetFileName(scene), path, node.Name));
        }
        // A node of a scene this one instances opens in the scene that declares it.
        return target == target.Root || target.Owner == target.Root ? (scene, target.Path, null) : (target.Declared.Scene, target.Declared.Node.PathInScene, null);
    }

    /// <summary>An editor connected through the addon: the node a launch from here asked for selected there, once.</summary>
    private void SelectOnConnect(GodotEditorPeer editor)
    {
        if (selectOnConnect is not (string folder, string scene, string node) || !PathNames.Same(editor.Project, folder) || editor.Addon < AddonActs)
        {
            return;
        }
        selectOnConnect = null;
        editor.SelectionAsked = (scene, node);
        IdeErrors.Observe(editor.AskAsync("scene_select", new JsonObject { ["scene"] = scene, ["node"] = node, ["front"] = true }, Waits.Of(TimeSpan.FromSeconds(30))));
    }
}
