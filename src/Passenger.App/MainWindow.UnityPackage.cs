using System.Text.Json.Nodes;
using Passenger.App.EditorLinks;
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
/// scripts here at their line, takes Play, Pause, Stop and Refresh from here, and once played from here shows its console
/// in the Run window.</summary>
public partial class MainWindow
{
    private void AddUnityPackage()
    {
        actions!.Add(new IdeAction(A.UnityPackage, ActionTitles.UnityPackage, ActionGroups.Unity, _ => IdeErrors.Observe(InstallUnityPackageAsync()))
        {
            WhyNot = _ => Folder is null ? Refusals.NoFolder : session.Workspace?.Unity is null ? Refusals.NoUnityProject : null,
            Menus = [new MenuPlace("Tools", 2, 7)],
            Words = ["Unity", "Package", "External Script Editor", "Play", "Editor"],
            Works = A.UnityPackage,
        });
    }

    /// <summary>How many Unity editors on the open folder's project their package has linked to this window.</summary>
    public int UnityEditorsLinked => session.UnityEditors.Editors.Count;

    /// <summary>Installs the package once the person agrees, saying what it writes; says what it came to.</summary>
    private async Task InstallUnityPackageAsync()
    {
        UiThread.Check();
        if (work.Begin(A.UnityPackage, UnityWording.ReadingPackages, stoppable: false) is not { } working)
        {
            return;
        }
        using (working)
        {
            (bool done, Words said) = await InstallUnityPackageAsync(working);
            Told(working, done, said);
        }
    }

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

    /// <summary>Listens for the Unity editors on the open folder's Unity project where a person's window keeps it.</summary>
    private void ListenForUnityEditors()
    {
        UiThread.Check();
        if (!keepsWorkspace || session.Workspace?.Unity is not { } project)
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
        link.EditorsChanged += (_, _) =>
        {
            if (session == next)
            {
                status.Text = link.Editors.Count > 0
                    ? UnityWording.Linked(Plural.Listed(Words.Names(link.Editors.Select(e => Path.GetFileName(e.Project)).Distinct(PathNames.Comparer))))
                    : UnityWording.LinkLetGo;
            }
        };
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
            if (session == next && buildRun.ConsoleOf(UnityConsole(peer.Project)) is { } console && JsonMembers.Text(told, "message") is { } said)
            {
                // Unity's errors, exceptions and failed assertions with the stack its console shows under them.
                bool error = JsonMembers.Text(told, "type") is "Error" or "Exception" or "Assert";
                string stack = error ? JsonMembers.Text(told, "stack") ?? string.Empty : string.Empty;
                console.Write($"{said}\n{(stack.Length > 0 ? stack.TrimEnd('\n') + "\n" : string.Empty)}", error ? ConsoleStream.Error : ConsoleStream.Output);
            }
        });
        link.Hear("state", (peer, told) =>
        {
            peer.Playing = JsonMembers.Bool(told, "playing") == true;
            peer.Paused = JsonMembers.Bool(told, "paused") == true;
            if (!peer.Playing)
            {
                unityPlays.Remove(peer.Project);
            }
        });
    }
}
