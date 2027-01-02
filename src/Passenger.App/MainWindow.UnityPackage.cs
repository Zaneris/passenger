using System.Text.Json.Nodes;
using Passenger.App.EditorLinks;
using Passenger.App.LiveTree;
using Passenger.App.ToolWindows;
using Passenger.App.Unity;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;
using A = Passenger.App.AppActions;

namespace Passenger.App;

/// <summary>Passenger's package for the Unity Editor (<see cref="UnityPackageFiles"/>): written into the open Unity project's
/// Packages folder as every plugin of Passenger's is installed (<see cref="AskPluginAsync"/>, <see cref="WritePluginAsync"/>),
/// an earlier Passenger's copy updated where it is and a newer one left as it is. A person's
/// window on a Unity project listens for it (<see cref="UnityEditorLink"/>); an editor running it links here, opens its
/// scripts here at their line, takes Play, Pause, Stop and Refresh from here, once played from here shows its console
/// in the Run window, shows its Play mode in the Live Visual Tree (<see cref="UnityPlayMode"/>), and says what a keep asked
/// as it played came to once it stopped.</summary>
public partial class MainWindow
{
    private void AddUnityPackage()
    {
        actions!.Add(new IdeAction(A.UnityPackage, ActionTitles.UnityPackage, ActionGroups.Unity, _ => IdeErrors.Observe(RunToldAsync(A.UnityPackage, UnityWording.ReadingPackages, InstallUnityPackageAsync)))
        {
            WhyNot = _ => Folder is null ? Refusals.NoFolder : session.Workspace?.Unity is null ? Refusals.NoUnityProject : null,
            Menus = [new MenuPlace("Tools", 2, 5)],
            Words = ["Unity", "Package", "External Script Editor", "Play", "Editor"],
            Works = A.UnityPackage,
        });
    }

    /// <summary>How many Unity editors on the open folder's project their package has linked to this window.</summary>
    public int UnityEditorsLinked => session.UnityEditors.Editors.Count;

    /// <summary>Installs the package once the person agrees, saying what it writes; what it came to.</summary>
    private async Task<(bool Done, Words Said)> InstallUnityPackageAsync(Working working)
    {
        if (session.Workspace?.Unity is not { } project)
        {
            return (false, Refusals.NoUnityProject);
        }
        UnityPackageInstall plan = await BackgroundWork.Run(() =>
            UnityPackage.Plan(project, UnityPackageFiles.Carried, path => File.Exists(path) ? FileText.Load(path)?.Text ?? string.Empty : null));
        string shown = PathNames.Shown(plan.Folder, Folder);
        if (plan.Newer is { } newer)
        {
            return (true, UnityWording.NewerPackage(shown, newer));
        }
        if (plan.Done)
        {
            return (true, UnityWording.PackageInstalled(shown));
        }
        string updated = plan.Updated ? "true" : "false";
        working.Say(UnityWording.AskingToInstallPackage);
        if (!await AskPluginAsync(UnityWording.InstallPackageAsked, UnityWording.InstallPackageQuestion(UnityWording.PackageDoes(Path.GetFileName(project))),
            UnityWording.InstallPackageYes(updated), plan.Files, []))
        {
            return (false, UnityWording.PackageNotInstalled);
        }
        Words? refused = await WritePluginAsync(UnityWording.InstallPackageCommand(updated), plan.Files, []);
        return refused is null ? (true, UnityWording.PackageWritten(updated, shown)) : (false, UnityWording.PackageUnwritten(refused));
    }

    /// <summary>Listens for the Unity editors on the open folder's Unity project where the window lists itself for them.</summary>
    private void ListenForUnityEditors()
    {
        UiThread.Check();
        if (!ListsForEditors || session.Workspace?.Unity is not { } project)
        {
            return;
        }
        ProjectSession listening = session;
        IdeErrors.Observe(listening.UnityEditors.ListenAsync([PathNames.Canonical(project)], [project]));
    }

    /// <summary>The handlers of a session's link to Unity editors, wired once as the session is bound: a script the editor
    /// opens taken here as a launch handed over, its console shown once Passenger played it, and its play state followed.</summary>
    private void FollowUnityEditors(ProjectSession next)
    {
        UnityEditorLink link = next.UnityEditors;
        HearUnityTests(link, next);
        link.EditorsChanged += (_, _) => WhileBound(next, () =>
        {
            status.Text = link.Editors.Count > 0
                ? UnityWording.Linked(Plural.Listed(Words.Names(link.Editors.Select(e => Path.GetFileName(e.Project)).Distinct(PathNames.Comparer))))
                : UnityWording.LinkLetGo;
            FollowUnityPlay(next);
        });
        link.Handle("open", (peer, asked) =>
        {
            if (session != next)
            {
                throw new EditorRefused(Refusals.SolutionClosed);
            }
            string? file = JsonMembers.Text(asked, "file") is { Length: > 0 } named ? PathNames.Canonical(named) : null;
            int line = JsonMembers.Number(asked, "line") ?? 0;
            int column = JsonMembers.Number(asked, "column") ?? 0;
            // As a launch handed over from the command line is taken: the file at its line in front, the window called forward.
            TakeLaunch(file is null ? [] : [file], line > 0 ? new TextPosition(line - 1, Math.Max(column, 1) - 1) : null);
            CallPerson(forward: true);
            return Task.FromResult(new JsonObject { ["folder"] = FolderHeld });
        });
        link.Hear("log", (peer, told) =>
        {
            // Into the Build window while the editor builds the project's player, else the Run window once Passenger played it.
            ConsoleSink? console = unityBuilding.GetValueOrDefault(peer.Project) ?? buildRun.ConsoleOf(UnityConsole(peer.Project));
            if (session == next && console is not null)
            {
                WriteUnityLog(console, told);
            }
        });
        link.Hear("state", (peer, told) =>
        {
            peer.Playing = JsonMembers.Bool(told, "playing") == true;
            peer.Paused = JsonMembers.Bool(told, "paused") == true;
            peer.Muted = JsonMembers.Bool(told, "muted") == true;
            if (!peer.Playing)
            {
                unityPlays.Remove(peer.Project);
            }
            if (session == next)
            {
                FollowUnityPlay(next);
                if (next.UnityPlay is { State: LiveAppState.Connected } play && play.Editor == peer)
                {
                    play.Told();
                }
            }
        });
        link.Hear("unsaved", (peer, told) => peer.Unsaved = [.. JsonMembers.Texts(told, "paths")]);
        link.Hear("compiled", (peer, told) => peer.Compiled(told));
        // A keep asked as the editor played, done once it stopped.
        link.Hear("kept", (peer, told) =>
        {
            if (session == next)
            {
                (Words? done, IReadOnlyList<Words> refusals) = UnityKeeping.Read(told).Said();
                if (done is not null)
                {
                    Say(done);
                }
                foreach (Words why in refusals)
                {
                    Refuse(why);
                }
            }
        });
        link.Hear("hierarchy", (peer, _) =>
        {
            if (session == next && next.UnityPlay is { State: LiveAppState.Connected } play && play.Editor == peer)
            {
                play.Changed();
            }
        });
        link.Hear("picked", (peer, told) =>
        {
            if (session == next && next.UnityPlay is { State: LiveAppState.Connected } play && play.Editor == peer)
            {
                play.PickTold(told);
            }
        });
    }

    /// <summary>The Live Visual Tree's Play mode follows the editors linked: one begun as an editor plays, read through its
    /// latest link while it plays on, ended once none plays.</summary>
    private void FollowUnityPlay(ProjectSession next)
    {
        UnityEditorPeer? playing = next.UnityEditors.Editors.FirstOrDefault(e => e.Playing);
        if (next.UnityPlay is { State: LiveAppState.Connected } play)
        {
            if (playing is null)
            {
                play.End();
            }
            else if (playing != play.Editor)
            {
                play.Relinked(playing);
            }
        }
        else if (playing is not null)
        {
            string project = playing.Project;
            next.TakeUnityPlay(new UnityPlayMode(UnityConsole(project), playing, () => next.UnityEditors.Editors.FirstOrDefault(e => PathNames.Same(e.Project, project))));
        }
    }
}
