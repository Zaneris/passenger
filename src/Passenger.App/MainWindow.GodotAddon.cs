using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Avalonia.Controls;
using Passenger.App.Debugging;
using Passenger.App.Godot;
using Passenger.App.Run;
using Passenger.App.EditorLinks;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>Passenger's addon for Godot's editor (<see cref="GodotAddonFiles"/>): written into the open Godot project and
/// enabled in its project.godot as every plugin of Passenger's is installed (<see cref="AskPluginAsync"/>), an earlier
/// Passenger's copy updated where it is. A person's window on a Godot project listens for it (<see cref="GodotEditorLink"/>); an editor running it then
/// builds through this window as Play begins, the build's errors in Problems and an up-to-date build skipped; each game
/// Play starts is relayed here as a game of the window's (Live Visual Tree, error pins, live values), and while Settings
/// debugs what Godot plays it is held at its runtime's start, taken by the process it says, and attached to in a Debug tab
/// of its own, which Stop lets go of, the game running on in Godot.</summary>
public partial class MainWindow
{
    private void AddGodotAddon()
    {
        Editors.HeldElsewhere = HeldInEngine;
        Editors.WritingOver = WritingOverEnginesAsync;
        // Saves come from any window of the process: each takes those of its own folder's scenes.
        Action<string, byte[]?, byte[]?> wrote = (path, _, _) => WroteForGodot(path);
        Text.FileText.Wrote += wrote;
        Closed += (_, _) => Text.FileText.Wrote -= wrote;
        actions!.Add(new IdeAction(AppActions.GodotAddon, ActionTitles.GodotAddon, ActionGroups.Godot, _ => IdeErrors.Observe(InstallGodotAddonAsync()))
        {
            WhyNot = _ => Folder is null ? Refusals.NoFolder : GodotAtHand() is null ? Refusals.NoGodotProject : null,
            Menus = [new MenuPlace("Tools", 0, 12)],
            Words = ["Godot", "Addon", "Plugin", "Play", "Debug", "Editor"],
            Works = AppActions.GodotAddon,
        });
    }

    /// <summary>How many Godot editors on the open folder's projects their addon has connected to this window.</summary>
    public int GodotEditorsConnected => session.GodotEditors.Editors.Count;

    /// <summary>Installs the addon once the person agrees, saying what it writes; says what it came to.</summary>
    private async Task InstallGodotAddonAsync()
    {
        UiThread.Check();
        if (work.Begin(AppActions.GodotAddon, GodotWording.ReadingAddons, stoppable: false) is not { } working)
        {
            return;
        }
        using (working)
        {
            await InstallGodotAddonAsync(working, ask: true);
        }
    }

    /// <summary>The install's plan, asked about where <paramref name="ask"/> (else agreed to already, beside the script
    /// editor's settings), then written as one command of Undo. Null once installed, else why not.</summary>
    private async Task<Words?> InstallGodotAddonAsync(Working working, bool ask)
    {
        if (GodotAtHand() is not { } folder)
        {
            return Said(working, false, Refusals.NoGodotProject);
        }
        string file = Path.Combine(folder, GodotProject.FileName);
        if (SaveBeforeWriting([file]) is { } unsaved)
        {
            return Said(working, false, GodotWording.NotSaved(GodotProject.FileName, unsaved));
        }
        GodotAddonInstall? plan = await BackgroundWork.Run<GodotAddonInstall?>(() =>
        {
            if (FileText.Load(file) is not { } project)
            {
                return null;
            }
            IReadOnlyList<GodotPlugin> plugins = GodotPlugins.Read(folder, GodotAddon.Enabled(project.Text));
            // A file there that cannot be read is no file of the addon's, and no gap to write into.
            return GodotAddon.Plan(folder, GodotAddonFiles.Carried, plugins, project.Text, path => File.Exists(path) ? FileText.Load(path)?.Text ?? string.Empty : null);
        });
        if (plan is null)
        {
            return Said(working, false, GodotWording.NotRead(PathNames.Shown(file, Folder)));
        }
        string shown = PathNames.Shown(plan.Folder, Folder);
        if (plan.Newer is { } newer)
        {
            return Said(working, true, GodotWording.NewerAddon(shown, newer.ToString()));
        }
        if (plan.Done)
        {
            return Said(working, true, GodotWording.AddonInstalled(shown, GodotProject.FileName));
        }
        string updated = plan.Updated ? "true" : "false";
        if (ask)
        {
            working.Say(GodotWording.AskingToInstallAddon);
            if (!await AskPluginAsync(GodotWording.InstallAddonAsked, GodotWording.InstallAddonQuestion(AddonDoes(folder)), GodotWording.InstallAddonYes(updated),
                plan.Files, plan.Project is null ? [] : [GodotWording.AddonEnabledIn(PathNames.Shown(file, Folder))]))
            {
                return Said(working, false, GodotWording.AddonNotInstalled);
            }
        }
        // project.godot as it is once the gate is passed, with what Godot's editor or the person saved while asked.
        FileText? settings = null;
        Words? refused = await WritePluginAsync(GodotWording.InstallAddonCommand(updated), plan.Files, plan.Project is null ? [] : [file],
            () => plan.Project is not null && (settings = FileText.Load(file)) is null ? GodotWording.NotRead(PathNames.Shown(file, Folder)) : null,
            () =>
            {
                if (settings is not null && GodotAddon.Enabling(settings.Text, plan.Res) is { } enabled)
                {
                    _ = FileText.SaveOver(file, settings, enabled);
                }
            });
        if (refused is not null)
        {
            return Said(working, false, GodotWording.AddonUnwritten(refused));
        }
        Editors.GodotPages?.Refresh();
        return Said(working, true, GodotWording.AddonWritten(updated, shown, GodotProject.FileName));

        // Asked beside the script editor's settings, the words are that action's to tell.
        Words? Said(Working work, bool succeeded, Words said)
        {
            if (ask)
            {
                Told(work, succeeded, said);
            }
            return succeeded ? null : said;
        }
    }

    /// <summary>What the addon gives, said before it is written.</summary>
    private static Words AddonDoes(string folder) => GodotWording.AddonDoes(Path.GetFileName(folder));

    /// <summary>Listens for Godot's editors on each of the open folder's Godot projects where the window lists itself for them.</summary>
    private void ListenForGodotEditors()
    {
        UiThread.Check();
        if (!ListsForEditors || GodotProjectFolders() is not [_, ..] godot)
        {
            return;
        }
        ProjectSession listening = session;
        IdeErrors.Observe(listening.GodotEditors.ListenAsync([.. godot.Select(PathNames.Canonical)], godot));
    }

    /// <summary>The handlers of a session's link to Godot's editors, wired once as the session is bound: Play's build, and each
    /// game the editor plays relayed into the session as a game of its own (<see cref="GodotGame.Relay"/>).</summary>
    private void FollowGodotEditors(ProjectSession next)
    {
        GodotEditorLink link = next.GodotEditors;
        link.EditorsChanged += (_, _) => WhileBound(next, () =>
        {
            foreach (GodotEditorPeer editor in link.Editors)
            {
                SelectOnConnect(editor);
            }
            status.Text = (link.Editors.Count > 0
                ? GodotWording.EditorConnected(Plural.Listed(Words.Names(link.Editors.Select(e => Path.GetFileName(e.Project)).Distinct(PathNames.Comparer))))
                : GodotWording.EditorLetGo);
        });
        link.Handle("build", (peer, _) => session == next ? GodotPlayBuildAsync(peer) : throw new EditorRefused(Refusals.SolutionClosed));
        link.Hear("started", (peer, told) =>
        {
            if (session == next && JsonMembers.Number(told, "session") is int id)
            {
                RelayGodotGame(next, peer, id, JsonMembers.Bool(told, "held") == true);
                peer.PlaysForPassenger |= peer.PlayAsked;
                peer.PlayAsked = false;
            }
        });
        link.Hear("game", (peer, told) =>
        {
            if (JsonMembers.Number(told, "session") is int id && peer.Games.GetValueOrDefault(id) is { } game && JsonMembers.Text(told, "message") is { } message)
            {
                game.Take(Convert.FromBase64String(message));
            }
        });
        link.Hear("stopped", (peer, told) =>
        {
            if (JsonMembers.Number(told, "session") is int id && peer.Games.Remove(id, out GodotGame? game))
            {
                game.RelayEnded();
            }
            peer.PlaysForPassenger &= peer.Games.Count > 0 || peer.PlayAsked;
        });
        link.Hear("scenes", (peer, told) =>
        {
            peer.OpenScenes = JsonMembers.Texts(told, "open");
            peer.UnsavedScenes = JsonMembers.Texts(told, "unsaved");
            peer.SaysUnsaved = JsonMembers.Bool(told, "sure") == true;
            peer.Inspected = JsonMembers.Text(told, "inspected") is { Length: > 0 } inspected ? inspected : null;
        });
        link.Hear("selected", (peer, told) =>
        {
            string? scene = JsonMembers.Text(told, "scene");
            string? node = JsonMembers.Text(told, "node");
            // What Passenger asked the editor to select is no selection of the person's to follow here.
            if (peer.SelectionAsked is (string asked, string at) && asked == scene && at == node)
            {
                peer.SelectionAsked = null;
                return;
            }
            if (session == next)
            {
                ShowGodotSelection(peer.Project, scene, node);
            }
        });
        link.Hear("scene", (peer, told) =>
        {
            peer.EditedScene = JsonMembers.Text(told, "path") ?? string.Empty;
            foreach (GodotGame game in peer.Games.Values)
            {
                game.EditorScene = peer.EditedScene;
            }
        });
        link.EditorGone += (_, peer) =>
        {
            foreach (GodotGame game in peer.Games.Values)
            {
                game.RelayEnded();
            }
            peer.Games.Clear();
            peer.Kept?.Dispose();
            peer.Kept = null;
            peer.Recorder?.Dispose();
            peer.Recorder = null;
        };
    }

    /// <summary>The name of a Godot project's game: its C# project's, else its folder's.</summary>
    private string GodotGameName(string folder) => GodotGameProject(folder)?.Name ?? Path.GetFileName(folder);

    private ProjectModel? GodotGameProject(string folder) => Projects.FirstOrDefault(p => p.GodotFolder is { } game && PathNames.Same(game, folder));

    /// <summary>Godot's Play built here: the game's project built for its chosen framework as a launch builds it (saved first,
    /// skipped while its last build stands), answered with whether it built and, while Settings debugs what Godot plays, the
    /// variables that hold each game at its start until the debugger takes it, the edits since the build kept for it.</summary>
    private async Task<JsonObject> GodotPlayBuildAsync(GodotEditorPeer peer)
    {
        UiThread.Check();
        string name = GodotGameName(peer.Project);
        if (GodotGameProject(peer.Project) is not { } project)
        {
            // A game of GDScript alone runs no .NET to hold.
            return new JsonObject { ["built"] = true, ["said"] = GodotWording.NoCSharpToBuild(name).Shown, ["variables"] = new JsonObject() };
        }
        BuiltEdits? edits = null;
        BuildOutcome built;
        bool builds = peer.Builds ?? true;
        peer.Builds = null;
        if (!builds)
        {
            // A configuration Passenger played that builds nothing first: the game runs as it was last built.
            edits = session.Debug.Kept();
            built = new BuildOutcome(BuildStatus.Succeeded, GodotWording.NotBuiltNothingFirst(project.Name));
        }
        else
        {
            using Working? working = work.Begin(AppActions.GodotAddon, GodotWording.BuildingForPlay(project.Name));
            BuildStep step = new(project.Path, session.Frameworks.DotnetOf(project));
            void Reading()
            {
                edits?.Dispose();
                edits = session.Debug.Kept();
            }
            built = working is null ? await buildRun.BuildForAsync(step, CancellationToken.None, Reading) : await buildRun.BuildForAsync(step, working, Reading);
            working?.Tell(built.Succeeded, built.Succeeded ? GodotWording.BuiltForPlay(project.Name) : built.Message);
        }
        peer.Kept?.Dispose();
        peer.Kept = null;
        if (!built.Succeeded)
        {
            edits?.Dispose();
            status.Text = GodotWording.PlayStopped(built.Message);
            return new JsonObject { ["built"] = false, ["said"] = built.Message.Shown };
        }
        JsonObject variables = [];
        bool debugs = peer.Debugs ?? settings.GodotDebugPlays;
        peer.Debugs = null;
        peer.Recorder?.Dispose();
        peer.Recorder = null;
        if (debugs)
        {
            peer.Kept = edits;
            foreach ((string variable, string value) in HeldStart.Variables(changeable: true))
            {
                variables[variable] = value;
            }
            // Recorded from its start where recording is on, as a game Debug starts is.
            if (session.Debug.RecorderFor(new Dictionary<string, string>()) is { } recording)
            {
                peer.Recorder = recording.Region;
                foreach ((string variable, string value) in recording.Variables)
                {
                    variables[variable] = value;
                }
            }
        }
        else
        {
            edits?.Dispose();
        }
        return new JsonObject { ["built"] = true, ["said"] = built.Message.Shown, ["variables"] = variables };
    }

    /// <summary>A game the editor's session began with, relayed into the window's session as a game of its own, named after
    /// the project ("Spinner in Godot", then "Spinner in Godot #2" beside it); one Play started held is attached to once it
    /// says its process (<see cref="TakeHeldGameAsync"/>).</summary>
    private void RelayGodotGame(ProjectSession into, GodotEditorPeer peer, int id, bool held)
    {
        UiThread.Check();
        if (peer.Games.Remove(id, out GodotGame? before))
        {
            before.RelayEnded();
        }
        // A run is named once, in the words the person reads as it starts.
        string named = GodotWording.GameInGodot(Words.Verbatim(GodotGameName(peer.Project))).Shown;
        string name = peer.Games.Count == 0 ? named : string.Create(CultureInfo.InvariantCulture, $"{named} #{peer.Games.Count + 1}");
        GodotGame game = GodotGame.Relay(name, peer.Project, peer.Godot,
            (body, _) => peer.TellAsync("send", new JsonObject { ["session"] = id, ["message"] = Convert.ToBase64String(body) }));
        game.EditorScene = peer.EditedScene;
        peer.Games[id] = game;
        if (held)
        {
            void Found(object? sender, int process)
            {
                game.ProcessFound -= Found;
                IdeErrors.Observe(TakeHeldGameAsync(into, peer, id, game, process));
            }
            game.ProcessFound += Found;
        }
        into.TakeGame(game);
        game.RelayConnected();
    }

    /// <summary>The region made for the recorder of the game Play starts held, which the first game it starts takes.</summary>
    private static RecorderRegion? TakeRecorder(GodotEditorPeer peer)
    {
        RecorderRegion? taken = peer.Recorder;
        peer.Recorder = null;
        return taken;
    }

    /// <summary>A game held at its start for the debugger, taken by its process as it said it: attached to in a Debug tab of its
    /// own, or, where its runtime turns the debugger off or the attach is refused, let go to run on undebugged, saying why.
    /// Either way the addon is told it was released, so it stops no Play for it.</summary>
    private async Task TakeHeldGameAsync(ProjectSession into, GodotEditorPeer peer, int id, GodotGame game, int process)
    {
        UiThread.Check();
        Words? undebugged = null;
        try
        {
            if (await BackgroundWork.Run(() => HeldStart.DebuggerOffAsync(process)) is { } off)
            {
                undebugged = off;
            }
            else if (await into.Debug.AttachAsync(process, game.Name, hotReload: true, edits: peer.Kept is { } kept ? into.Debug.Copied(kept) : null,
                startedElsewhere: GodotWording.PlayedByGodotEditor(game.Name), own: into.Debug.OwnOfGodot(game.Folder), heldForDebugger: true,
                recorder: TakeRecorder(peer), firstCall: GodotDebugging.ThreadStarts) is { } refused)
            {
                undebugged = refused;
            }
            else
            {
                game.Debugged = into.Debug.SessionNamed(game.Name);
                BuildRunController.EndsWithGame(game);
            }
            if (undebugged is not null)
            {
                game.Undebugged = undebugged.English;
                // Held at its start, it would wait for good for a debugger that is not coming.
                await HeldStart.LetGoAsync(process);
                if (session == into)
                {
                    status.Text = GodotWording.RunsUndebugged(game.Name, undebugged);
                }
            }
        }
        finally
        {
            await peer.TellAsync("released", new JsonObject { ["session"] = id, ["said"] = undebugged is null ? string.Empty : GodotWording.RunsUndebugged(game.Name, undebugged).Shown });
        }
    }
}
