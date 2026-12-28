using System.Text.Json;
using Passenger.App.EditorLinks;
using Passenger.App.Packages;
using Passenger.App.Unity;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.App;

/// <summary>The window's Unity Packages: its tool window over the folder's Unity project's packages
/// (<see cref="ToolWindows.UnityPackagesView"/>), served only where the folder is or lies in a Unity project; a change of
/// its manifest taken into the editors, then resolved by the Unity editor linked to the window, if one is (its package's
/// <c>resolve</c>), else left for the editor to take as it next refreshes, as said.</summary>
public partial class MainWindow
{
    private ToolWindows.UnityPackagesView? unityPackages;

    /// <summary>The Unity Packages tool window, built as it is first shown, by a person's action, or as a test asks for it.</summary>
    public ToolWindows.UnityPackagesView UnityPackages => unityPackages ?? (ToolWindows.UnityPackagesView)Dock[ToolWindowIds.UnityPackages].Content;

    private void AddUnityPackages()
    {
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.UnityPackages, ToolWindowTitles.UnityPackages, IconKeys.UnityPackages, () =>
        {
            ToolWindows.UnityPackagesView view = unityPackages = new ToolWindows.UnityPackagesView(session.Packages);
            view.ActionRequested += (_, action) => Request(action);
            return view;
        }, Docking.ToolAnchor.BottomLeft)
        {
            Purpose = ToolWindowPurposes.UnityPackages,
            Serves = ToolWindowServes.UnityProjects,
            Comes = Docking.ToolWindowComes.AtFirst,
            Leaves = Docking.ToolWindowLeaves.WithSession,
            Action = AppActions.ShowUnityPackages,
            Tools = () => unityPackages?.Tabs,
            TabNames = ToolWindows.UnityPackagesView.TabNames,
            Menus = [new MenuPlace("Tools", 2, 7)],
        });
        Func<ActionContext, Words?> none = _ => Folder is null ? Refusals.NoFolder : session.Workspace?.Unity is null ? Refusals.NoUnityProject : null;
        actions!.Add(new IdeAction(AppActions.UnityPackagesRefresh, ActionTitles.UnityPackagesRefresh, ActionGroups.Unity, _ => IdeErrors.Observe(UnityPackages.RefreshAskedAsync()))
        {
            WhyNot = none,
        });
        actions.Add(new IdeAction(AppActions.UnityPackagesUpdateAll, ActionTitles.UnityPackagesUpdateAll, ActionGroups.Unity, _ => IdeErrors.Observe(UnityPackages.UpdateAllAsync()))
        {
            WhyNot = c => none(c) ?? Untrusted() ?? (unityPackages is { } shown ? shown.UpdateAllWhyNot : Refusals.UpdatesNotShown),
        });
    }

    /// <summary>By Unity project, the manifest's text the linked editor was last asked to resolve, so a write heard of what
    /// it resolved already asks nothing again.</summary>
    private readonly Dictionary<string, string> unityResolved = new(PathNames.Comparer);

    /// <summary>The Unity project's manifest or lock file written, made or deleted (by Unity as it resolves, by the person,
    /// by Undo): the Unity Packages window, while shown, lists again as they now stand, and a manifest written otherwise
    /// than the editor last resolved is resolved by the editor linked, as its own window would on coming in front.</summary>
    private void UnityManifestsChanged(FolderChanges changes)
    {
        if (session.Workspace?.Unity is not { } project)
        {
            return;
        }
        bool manifest = changes.Paths.Any(p => PathNames.Same(p, UnityManifest.PathIn(project)));
        if (unityPackages is { IsShown: true } view && (changes.Lost || manifest || changes.Paths.Any(p => PathNames.Same(p, UnityManifest.LockIn(project)))))
        {
            IdeErrors.Observe(view.FilesChangedAsync());
        }
        if (manifest)
        {
            IdeErrors.Observe(ResolveWrittenAsync(session, project));
        }
    }

    /// <summary>A manifest written by other than a package change (Undo, the person, Git) resolved by the editor linked, where
    /// it differs from what the editor last resolved; what became of it told in the Unity Packages window.</summary>
    private async Task ResolveWrittenAsync(ProjectSession at, string project)
    {
        if (await ResolveUnityAsync(at, project, again: false) is { } said && session == at)
        {
            unityPackages?.Told(said);
        }
    }

    /// <summary>A change of a Unity project's manifest ended: the window takes the manifest written, then the Unity editor
    /// linked on the project resolves it; what became of it said in the status bar and the Unity Packages window.</summary>
    private async Task UnityManifestChangedAsync(ProjectSession at, PackageOutcome outcome)
    {
        FollowWritten(outcome.Written);
        Words said = at.Workspace?.Unity is { } project && await ResolveUnityAsync(at, project, again: true) is { } resolved ? resolved : UnityPackagesWords.TakenAtRefresh;
        if (session == at)
        {
            Say(Clauses.Then(PackagesWords.ChangeDone(outcome.Name), said));
            unityPackages?.Told(said);
        }
    }

    /// <summary>The project's manifest resolved by the Unity editor linked on it, which an older package of Passenger's that
    /// takes no resolve does as it refreshes: what came of it, or null where no editor is linked, or, unless
    /// <paramref name="again"/>, where the editor was asked of this text already.</summary>
    private async Task<Words?> ResolveUnityAsync(ProjectSession at, string project, bool again)
    {
        if (at.UnityEditors.Editors.FirstOrDefault(e => PathNames.Same(e.Project, project)) is not { } editor)
        {
            return null;
        }
        string manifest = UnityManifest.PathIn(project);
        string? text = await BackgroundWork.Run(() => File.Exists(manifest) ? FileText.Load(manifest)?.Text : null);
        if (text is null || (!again && unityResolved.GetValueOrDefault(project) == text))
        {
            return null;
        }
        unityResolved[project] = text;
        try
        {
            await editor.RequestAsync("resolve", [], UnityEditorLink.Answering);
            return UnityPackagesWords.Resolved;
        }
        catch (EditorRefused)
        {
            return await RefreshedInsteadAsync(editor);
        }
        catch (Exception unresolved) when (unresolved is EditorUnanswered or EditorBroke)
        {
            return UnityPackagesWords.ResolveRefused(((IWordedFailure)unresolved).Why);
        }
    }

    /// <summary>A refresh asked of a linked editor whose package takes no resolve, in which Unity reads the manifest again.</summary>
    private static async Task<Words> RefreshedInsteadAsync(UnityEditorPeer editor)
    {
        try
        {
            JsonElement _ = await editor.RequestAsync("refresh", [], UnityEditorLink.Answering);
            return UnityPackagesWords.TakenAtRefresh;
        }
        catch (Exception unresolved) when (unresolved is EditorRefused or EditorUnanswered or EditorBroke)
        {
            return UnityPackagesWords.ResolveRefused(((IWordedFailure)unresolved).Why);
        }
    }
}
