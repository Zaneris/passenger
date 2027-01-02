using Passenger.App.Editors;
using Passenger.App.Godot;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>The one gate every write of files takes (<see cref="EditorArea.ClearAsync"/>), for what the person's
/// Godot or Unity editor holds of them, as Passenger's addon (<see cref="GodotHolds"/>) or package there says: a person's
/// change that would write over it asks first, saying what the editor holds; an agent's is refused; an autosave passes such a file by. Once Passenger has written a scene Godot has open and saved, the addon has Godot read
/// it again, so no "newer on disk" question comes.</summary>
public partial class MainWindow
{
    /// <summary>What a Godot editor on the file's own project holds of it that a write of it would go over, in words, or null.</summary>
    private string? HeldInGodot(string path)
    {
        if (session.GodotEditors.Editors is not [_, ..] editors || GodotOfFile(path) is not { } folder || GodotResPaths.Of(folder, path) is not { } res)
        {
            return null;
        }
        foreach (GodotEditorPeer peer in editors.Where(e => PathNames.Same(e.Project, folder)))
        {
            if (Passenger.Workspace.GodotHolds.Of(res, peer.OpenScenes, peer.UnsavedScenes, peer.SaysUnsaved, peer.Inspected) is { } hold)
            {
                return Passenger.Workspace.GodotHolds.Said(Path.GetFileName(path), hold);
            }
        }
        return null;
    }

    /// <summary>What Godot's editor holds of a file, as the gate sees it: why a write would ask, or null.</summary>
    public string? HeldByGodot(string path) => HeldInGodot(PathNames.Canonical(path));

    /// <summary>Whether a Godot editor on the scene's own project has it open, as its addon last said.</summary>
    public bool GodotHasOpen(string path) => PathNames.Canonical(path) is var file && GodotOfFile(file) is { } folder && GodotResPaths.Of(folder, file) is { } res
        && session.GodotEditors.Editors.Any(e => PathNames.Same(e.Project, folder) && e.OpenScenes.Contains(res, StringComparer.Ordinal));

    /// <summary>What an engine's editor holds of a file that a write of it would go over, or null.</summary>
    private HeldEdits? HeldInEngine(string path) => HeldInGodot(path) is { } held ? new HeldEdits(GameEngine.Godot, Words.Verbatim(held), Refusals.HeldInGodot(held))
        : HeldInUnity(path) ? HeldByUnity([path]) : null;

    /// <summary>Whether a Unity Editor on the file's own project holds changes of it that aren't saved (#4260).</summary>
    private bool HeldInUnity(string path) => session.UnityEditors.Editors.Any(e => e.Unsaved.Any(held => PathNames.Same(Path.GetFullPath(held, e.Project), path)));

    private static HeldEdits HeldByUnity(IReadOnlyList<string> paths)
    {
        Words said = Unity.UnityWording.UnsavedIn(Plural.Listed(Words.Names(paths.Select(p => Path.GetFileName(p)))));
        return new HeldEdits(GameEngine.Unity, said, Refusals.HeldInUnity(said));
    }

    /// <summary>The gate's answer to a write of files an engine's editor holds: null where the person lets it go over them, else
    /// why not, an agent's refused unasked.</summary>
    private async Task<Words?> WritingOverEnginesAsync(IReadOnlyList<string> paths)
    {
        UiThread.Check();
        bool agents = Mcp.AgentCall.Current is not null || AgentAsks.Beside || AgentsOwn;
        foreach (IGrouping<GameEngine, (string Path, HeldEdits Held)> engine in paths.Select(p => (Path: p, Held: Editors.HeldElsewhere(p))).Where(h => h.Held is not null)
            .Select(h => (h.Path, h.Held!)).GroupBy(h => h.Item2.Engine))
        {
            (bool unity, int count) = (engine.Key == GameEngine.Unity, engine.Count());
            string inGodot = string.Join("; ", engine.Select(h => h.Held.Said.Shown));
            HeldEdits held = unity ? HeldByUnity([.. engine.Select(h => h.Path)]) : new HeldEdits(engine.Key, Words.Verbatim(inGodot), Refusals.HeldInGodot(inGodot));
            if (agents)
            {
                return held.ToAgent;
            }
            bool over = unity ? await ConfirmAsync(Unity.UnityWording.WriteOverAsked, Unity.UnityWording.WriteOverQuestion(held.Said, count), GodotWording.WriteAnyway, null, lasting: true)
                : await ConfirmAsync(GodotWording.WriteOverAsked, GodotWording.WriteOverQuestion(inGodot, count), GodotWording.WriteAnyway, null, lasting: true);
            if (!over)
            {
                return GodotWording.WriteOverLeft(held.Said, count);
            }
        }
        return null;
    }

    /// <summary>A file Passenger wrote, from any thread: a scene Godot's editor has open and saved is read there again.</summary>
    private void WroteForGodot(string path)
    {
        if (!GodotFileKinds.IsScene(path))
        {
            return;
        }
        UiThread.Post(() =>
        {
            if (GodotOfFile(path) is not { } folder || GodotResPaths.Of(folder, path) is not { } res)
            {
                return;
            }
            foreach (GodotEditorPeer peer in session.GodotEditors.Editors.Where(p => PathNames.Same(p.Project, folder)
                && Passenger.Workspace.GodotHolds.Reloads(res, p.OpenScenes, p.UnsavedScenes, p.SaysUnsaved)))
            {
                IdeErrors.Observe(peer.AskAsync("reload", new System.Text.Json.Nodes.JsonObject { ["path"] = res }, TimeSpan.FromSeconds(10)));
            }
        });
    }

    /// <summary>A node a Godot editor selected in its scene dock, while Settings has it shown here: its scene of the editor's
    /// project shown at the node's section, which the outline follows, and the node's script open behind at its class, the
    /// keys left where they are.</summary>
    private void ShowGodotSelection(string folder, string? scene, string? node)
    {
        UiThread.Check();
        if (!settings.GodotSelectionFollows || scene is null || node is null || GodotResPaths.FileOf(folder, scene) is not { } named)
        {
            return;
        }
        string file = PathNames.Canonical(named);
        if (Text.FileText.Load(file) is not { } read || GodotFile.Parse(read.Text) is not { } parsed
            || parsed.Nodes.FirstOrDefault(n => n.PathInScene == node) is not { } selected)
        {
            return;
        }
        if (parsed.External(selected.Script)?.Path is { } res && GodotResPaths.FileOf(folder, res) is { } attached)
        {
            string script = PathNames.Canonical(attached);
            if (Editors.Find(script) is null && Editors.Open(script, focus: false) is null && Editors.Find(script) is { } opened)
            {
                opened.Selections = Passenger.Text.SelectionSet.Single(ClassAt(opened.Text.Snapshot, Path.GetFileNameWithoutExtension(script)));
            }
        }
        if (Editors.Open(file, focus: false) is null && Editors.Active is { } shown && PathNames.Same(shown.Path, file))
        {
            Editors.CodeEditor.GoTo(new Passenger.Text.TextPosition(selected.Section.Line + 1, 1));
        }
    }

    /// <summary>Where a script declares its class (C#'s class of the file's name), else its start.</summary>
    private static int ClassAt(Passenger.Text.TextSnapshot text, string name)
    {
        System.Text.RegularExpressions.Match found = System.Text.RegularExpressions.Regex.Match(text.ToString(), $@"\bclass\s+{System.Text.RegularExpressions.Regex.Escape(name)}\b");
        return found.Success ? found.Index : 0;
    }
}
