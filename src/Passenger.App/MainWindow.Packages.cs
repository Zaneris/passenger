using System.Net.NetworkInformation;
using Avalonia.Controls;
using Passenger.App.Packages;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Packages;

namespace Passenger.App;

/// <summary>The window's NuGet: its tool window over the session's packages (<see cref="ProjectSession.Packages"/>), the
/// solution read again after a project's packages change, and the sources again after a nuget.config does.</summary>
public partial class MainWindow
{
    private ToolWindows.NuGetView? nuget;

    /// <summary>The NuGet tool window, built as it is first shown, by a person's action, or as a test asks for it.</summary>
    public ToolWindows.NuGetView NuGet => nuget ?? (ToolWindows.NuGetView)Dock[ToolWindowIds.NuGet].Content;

    /// <summary>The NuGet window's order and filters as the folder keeps them, until its view is built.</summary>
    private ToolWindows.KeptNuGetView nugetKept = new();

    private void AddPackages()
    {
        Dock.Add(new Docking.ToolWindow(ToolWindowIds.NuGet, ToolWindowTitles.NuGet, IconKeys.Package, () =>
        {
            ToolWindows.NuGetView view = nuget = new ToolWindows.NuGetView(session.Packages);
            view.LinkClicked += (_, link) => Browse(link);
            view.ActionRequested += (_, action) => Request(action);
            // The NuGet window's update of one of EF Core's packages moves its set, weighed against the project's provider first.
            view.BeforeInstall = migrations is { } weighs ? weighs.WeighUpdateAsync : null;
            view.Unstated = id => session.UnstatedPackages.Named(id);
            view.Take(nugetKept);
            view.KeptChanged += (_, _) => KeepWorkspace();
            return view;
        }, Docking.ToolAnchor.BottomLeft)
        {
            Purpose = ToolWindowPurposes.NuGet,
            Serves = ToolWindowServes.EveryFolder,
            Comes = Docking.ToolWindowComes.AtFirst,
            Leaves = Docking.ToolWindowLeaves.WithSession,
            Action = AppActions.ShowNuGet,
            Tools = () => nuget?.Tabs,
            TabNames = ToolWindows.NuGetView.TabNames,
            Menus = [new MenuPlace("Tools", 0, 0)],
        });
        actions!.Add(new IdeAction(AppActions.NuGetRefresh, ActionTitles.NuGetRefresh, ActionGroups.NuGet, _ => IdeErrors.Observe(NuGet.RefreshAskedAsync())) { WhyNot = NeedsFolder });
        actions.Add(new IdeAction(AppActions.NuGetUpdateAll, ActionTitles.NuGetUpdateAll, ActionGroups.NuGet, _ => IdeErrors.Observe(NuGet.UpdateAllAsync()))
        {
            WhyNot = c => NeedsFolder(c) ?? NuGet.UpdateAllWhyNot,
        });
        // The NuGet window's chosen package, so asked of its view only once built: no package is chosen before.
        actions.Add(new IdeAction(AppActions.NuGetUpdateEverywhere, ActionTitles.NuGetUpdateEverywhere, ActionGroups.NuGet, _ => IdeErrors.Observe(NuGet.UpdateEverywhereAsync()))
        {
            WhyNot = c => NeedsFolder(c) ?? (nuget is { } shown ? shown.UpdateEverywhereWhyNot : Refusals.NoPackageChosen),
            Words = ["Update Package Everywhere", "Update in Every Project"],
        });
        actions.Add(new IdeAction(AppActions.NuGetUpdateSelected, ActionTitles.NuGetUpdateSelected, ActionGroups.NuGet, _ => IdeErrors.Observe(NuGet.UpdateSelectedAsync()))
        {
            WhyNot = c => NeedsFolder(c) ?? (nuget is { } shown ? shown.UpdateSelectedWhyNot : Refusals.UpdatesNotShown),
        });
        actions.Add(new IdeAction(AppActions.NuGetRemoveUnreferenced, ActionTitles.NuGetRemoveUnreferenced, ActionGroups.NuGet, _ => IdeErrors.Observe(RemoveUnreferencedAsync()))
        {
            WhyNot = c => NeedsFolder(c) ?? (nuget is { } shown ? shown.RemoveUnreferencedWhyNot : Refusals.NoUnreferencedPackages),
            Words = ["Clean Up Packages", "Remove Unused Packages", "Directory.Packages.props"],
        });
    }

    /// <summary>Remove Unreferenced…, its work held from the look through the folder's files to what it came to.</summary>
    private async Task RemoveUnreferencedAsync()
    {
        if (BeginWork(AppActions.NuGetRemoveUnreferenced, PackagesWords.LookingForUses) is not { } working)
        {
            return;
        }
        using (working)
        {
            if (await NuGet.RemoveUnreferencedAsync(AgreesToRemoveAsync) is (bool done, { } said))
            {
                working.Tell(done, said);
            }
        }
    }

    /// <summary>Asks over the packages whose central versions go, each with its version, and those that stay, each with what
    /// names it.</summary>
    private Task<bool> AgreesToRemoveAsync(UnreferencedVersions found)
    {
        StackPanel lists = new() { Spacing = FormRows.Between, Children = { FormRows.Asked(found.Goes.Select(g => new AskedRow(Words.Verbatim(g.Id), Words.Verbatim(g.At.At.Shown ?? string.Empty)))) } };
        if (found.Stays.Count > 0)
        {
            lists.Children.Add(DialogFooter.Paragraph(PackagesWords.UnreferencedStay(found.Stays.Count)));
            lists.Children.Add(FormRows.Asked(found.Stays.Select(s => new AskedRow(Words.Verbatim(s.Id), Words.Verbatim(PathNames.Shown(s.By.File, session.Packages.Root)), StyleClasses.Muted))));
        }
        return ConfirmAsync(PackagesWords.RemoveUnreferencedTitle, PackagesWords.RemoveUnreferencedAsked(found.Goes.Count, PackageOutcome.Named(found.From)),
            ToolWindows.ToolWindowWords.RemovePackage, new ScrollViewer { MaxHeight = 320, Content = lists }, lasting: false);
    }

    /// <summary>Manage NuGet Packages of a project, or of the solution (null), and a package's Show in NuGet: the NuGet window
    /// shown (behind, for an agent) over those packages alone (<see cref="ToolWindows.NuGetView.ShowPackagesOf"/>).</summary>
    private void ShowPackagesOf(ActionContext context, string? project, string? package = null, bool brought = false)
    {
        if (context.ByAgent)
        {
            Dock.ShowBehind(ToolWindowIds.NuGet);
        }
        else
        {
            Dock.Show(ToolWindowIds.NuGet);
        }
        NuGet.ShowPackagesOf(project, package, brought);
    }

    /// <summary>Update Package on a package under a project's Dependencies: moved there to the newest version the folder's feeds
    /// offer it, as the NuGet window's Update moves it, one of EF Core's weighed first; said where there is none.</summary>
    private async Task UpdatePackageAsync(string project, string id)
    {
        FolderPackages packages = session.Packages;
        IReadOnlyList<PackageUpdate> updates;
        if (work.Begin(AppActions.UpdatePackage, PackagesWords.FindingUpdate(id)) is not { } working)
        {
            status.Text = work.Busy(AppActions.UpdatePackage);
            return;
        }
        using (working)
        {
            if (packages.Projects.FirstOrDefault(p => PathNames.Same(p.Path, project)) is not { } model)
            {
                working.Tell(false, PackagesWords.ProjectGone(Path.GetFileName(project)));
                return;
            }
            try
            {
                updates = await packages.UpdatesOfAsync(model, id, working.Stopping);
            }
            catch (OperationCanceledException) when (working.IsStopped)
            {
                working.Tell(false, PackagesWords.Stopped);
                return;
            }
            catch (Exception failed) when (FeedSet.IsFeedFailure(failed))
            {
                working.Tell(false, PackagesWords.UpdateNotFound(id, RefusedException.Of(failed)));
                return;
            }
            if (updates.Count == 0)
            {
                working.Tell(true, PackagesWords.NoNewerOffered(package: id, project: model.Shown));
                return;
            }
        }
        Words named = Words.Verbatim(id);
        await packages.UpdateAsync(updates, migrations is { } weighs ? weighs.WeighUpdateAsync : null,
            new UpdateRun(ToolWindows.ToolWindowWords.UpdateNamed(named), ToolWindows.ToolWindowWords.UpdatingNamed(named), AppActions.UpdatePackage));
    }

    /// <summary>Remove on a package under a project's Dependencies, once asked: the project's reference to it taken out, as the
    /// NuGet window's Remove takes it.</summary>
    private async Task RemovePackageAsync(string project, string id)
    {
        if (session.Projects.FirstOrDefault(p => PathNames.Same(p.Path, project)) is { } model
            && await ConfirmAsync(WindowWords.RemoveReferenceTitle, WindowWords.RemoveReferenceAsked(id, model.Shown), Passenger.App.Vcs.VcsWords.RemoveAnswer, null, lasting: false))
        {
            await session.Packages.RemoveAsync(model, id);
        }
    }

    /// <summary>The session's packages followed while it is the window's: a change's end said in the status bar, its files
    /// taken from disk and the solution read again before whoever asked for the change is answered, the nuget.config files
    /// the Sources tab wrote taken too, wherever they are; and the NuGet window, once built, shows them.</summary>
    private void BindPackages(ProjectSession next)
    {
        next.Packages.EvaluationProperties = project => Passenger.App.Workspace.ProjectModels.Properties(next.Workspace, project);
        next.Packages.GiveSolution = start => next.Workspace?.GiveSolution(start);
        next.Packages.Changed += (_, outcome) =>
        {
            if (session != next)
            {
                return;
            }
            if (outcome.Manifest is not null && outcome.Done)
            {
                IdeErrors.Observe(UnityManifestChangedAsync(next, outcome));
                return;
            }
            SayChanged(outcome);
            if (outcome.Refused is null)
            {
                // dotnet add package wrote the project, its lock file, and Directory.Packages.props under central management.
                FollowWritten(outcome.Written);
                if (outcome.Manifest is null)
                {
                    ReloadSolution();
                }
            }
        };
        next.Packages.ConfigsWritten += (_, configs) => WhileBound(next, () => FollowWritten(configs));
        nuget?.Bind(next.Packages);
        unityPackages?.Bind(next.Packages);
    }

    /// <summary>How a package change ended, in the status bar in place of its stage: one that failed with what became of
    /// its files, or one done that left projects it reached unrestored, a click opening the NuGet window, or the Unity
    /// Packages window for a Unity project's.</summary>
    private void SayChanged(PackageOutcome outcome)
    {
        StatusPlace? shows = outcome.Refused is not null || outcome is { Done: true, Unrestored: null } ? null
            : StatusPlace.Window(Dock, outcome.Manifest is null ? ToolWindowIds.NuGet : ToolWindowIds.UnityPackages);
        Say(outcome.Ending, shows);
    }

    /// <summary>A transitive fix's title: the package's central version moved where the project is pinned to it, else the
    /// package referenced at its fixed version, in the frameworks named where it goes in only some of the project's.</summary>
    private static Words FixTitle(Passenger.Workspace.ProjectModel project, string package, IReadOnlyList<string> frameworks) =>
        FolderPackages.MayPin(project, package) ? PackagesWords.MoveFixedVersion(Words.Verbatim(package), MSBuild.CentralPackages.PlacesOf(project)[package].Named)
        : frameworks.Count == 0
        ? PackagesWords.ReferenceFixedVersion(Words.Verbatim(package))
        : PackagesWords.ReferenceFixedVersionFor(Words.Verbatim(package), Words.Verbatim(string.Join(", ", frameworks)));

    /// <summary>On a project file's mark of a package with no native library for this system, or of a vulnerable version it gets
    /// only through others, the fix Show Fixes and Refactorings and an agent's code_fixes find: the version that has the
    /// library (<see cref="FolderPackages.MoveToNativeAsync"/>), or a reference of the project's own at the least version that fixes it, in the frameworks
    /// that get it (<see cref="FolderPackages.TransitiveFixAsync"/>), written as the NuGet window's Fix writes it.</summary>
    private IReadOnlyList<CSharp.EditorFix> PackageFixes(OpenDocument file, int offset)
    {
        if (session.MSBuild.For(file) is not { } document || session.Projects.FirstOrDefault(p => PathNames.Same(p.Path, file.Path)) is not { } project)
        {
            return [];
        }
        ProjectSession at = session;
        return [.. document.ExposedAt(offset).Select(e => new CSharp.EditorFix(FixTitle(project, e.Id, TransitiveFix.FrameworksOf(e.Uses,
                [.. FolderPackages.References(project).Where(r => r.Id.Equals(e.Id, StringComparison.OrdinalIgnoreCase)).Select(r => r.Version)], project.TargetFrameworks)),
            PackagesWords.BroughtInVulnerable(Plural.Listed(Words.Names(e.Uses.Select(u => u.Version).Distinct(StringComparer.OrdinalIgnoreCase))),
                Plural.Listed(Words.Names(e.Uses.SelectMany(u => u.BroughtBy).Distinct(StringComparer.OrdinalIgnoreCase)))),
            new Text.TextRange(offset, 0), string.Empty)
        {
            Elsewhere = async (_, _) =>
            {
                if (at != session)
                {
                    return CSharp.RefactorOutcome.Refused(Refusals.SolutionClosed);
                }
                TransitiveFix? fix;
                try
                {
                    fix = await at.Packages.TransitiveFixAsync(project, e.Id, CancellationToken.None);
                }
                catch (Exception failed) when (FeedSet.IsFeedFailure(failed))
                {
                    return CSharp.RefactorOutcome.Refused(PackagesWords.FixVersionsUnread(Words.Verbatim(e.Id), RefusedException.Of(failed)));
                }
                if (fix is null)
                {
                    return CSharp.RefactorOutcome.Refused(PackagesWords.NoFixedVersion(Words.Verbatim(e.Id)));
                }
                return Fixed(await at.Packages.InstallAsync(project, fix.Id, fix.Version, frameworks: fix.Frameworks));
            },
        }), .. document.NativesMissing.Where(m => offset >= m.Mark.Range.Start && offset <= m.Mark.Range.End && m.Shown.Newer is not null)
            .Select(m => new CSharp.EditorFix(PackagesWords.MoveToNative(Words.Verbatim(m.Shown.Missing.Id), Words.Verbatim(m.Shown.Newer!.Version)), m.Shown.Said, new Text.TextRange(offset, 0), string.Empty)
            {
                Elsewhere = async (_, _) => at != session ? CSharp.RefactorOutcome.Refused(Refusals.SolutionClosed) : Fixed(await at.Packages.MoveToNativeAsync(m.Shown.Missing, m.Shown.Newer!)),
            })];
    }

    /// <summary>What a fix that changed a project's packages came to.</summary>
    private static CSharp.RefactorOutcome Fixed(PackageOutcome outcome) => outcome.Done
        ? new CSharp.RefactorOutcome(outcome.Unrestored is { } unrestored ? Clauses.Then(PackagesWords.ChangeDone(outcome.Name), unrestored) : PackagesWords.ChangeDone(outcome.Name), null, [.. outcome.Changed.Select(f => new CSharp.RefactoredFile(f, CSharp.RefactoredChange.Changed, []))], [])
        : CSharp.RefactorOutcome.Refused(outcome.Failure(PackagesWords.ChangeFailed(outcome.Name)) ?? PackagesWords.ChangeFailed(outcome.Name));

    private void BindMissingNatives(ProjectSession next) => next.MissingNatives.Changed += (_, _) => WhileBound(next, () =>
    {
        ShowProjectProblems();
        next.MSBuild.MarksChanged();
    });

    private void BindUnstatedPackages(ProjectSession next) => next.UnstatedPackages.Changed += (_, _) => WhileBound(next, () =>
    {
        next.MSBuild.MarksChanged();
        nuget?.ShowUnstated();
    });

    private void BindPackagesFolders(ProjectSession next)
    {
        next.PackagesFolders.Changed += (_, _) => WhileBound(next, ShowProjectProblems);
        next.UncheckedPackages.Changed += (_, _) => WhileBound(next, ShowProjectProblems);
    }

    /// <summary>A network come back (a VPN's) may reach the feed a look for known vulnerabilities is still to be made up for.</summary>
    private void AddNetworkComingBack()
    {
        NetworkAddressChangedEventHandler changed = (_, _) => UiThread.Post(() => session.UncheckedPackages.LookAgain());
        NetworkChange.NetworkAddressChanged += changed;
        Closed += (_, _) => NetworkChange.NetworkAddressChanged -= changed;
    }

    /// <summary>Problems' Toolset row where packages were restored without the look for known vulnerabilities: none said reads as none found.</summary>
    private IEnumerable<Problem> UncheckedPackageProblems() => session.UncheckedPackages.Now.Select(feed => (Feed: feed, Said: PackagesWords.VulnerabilitiesUnchecked(feed: feed)))
        .Select(left => new Problem(ProblemSeverity.Warning, left.Said.English, "NU1900", session.Solution?.Path ?? session.Folder, new Text.TextPosition(0, 0), null)
        {
            Worded = left.Said, Unplaced = true,
        });

    /// <summary>Problems' Toolset rows of packages.config: what its restore couldn't bring, and a script nothing here runs.</summary>
    private IEnumerable<Problem> PackagesFolderProblems() => session.PackagesFolders.Now.Select(said => new Problem(said.Failed ? ProblemSeverity.Error : ProblemSeverity.Message, said.Said.English, null,
        said.List, new Text.TextPosition(0, 0), Path.GetFileNameWithoutExtension(said.Project))
    {
        Worded = said.Said, Unplaced = true,
    });

    /// <summary>Problems' Toolset rows of the packages with no native library for this system, each where its project's file
    /// names it or what brings it in, whose Show Fixes moves it to the version that has one.</summary>
    private IEnumerable<Problem> MissingNativeProblems() => session.MissingNatives.Now.Select(shown => new Problem(ProblemSeverity.Warning, shown.Said.English, null,
        shown.Missing.Project.Path, shown.At ?? new Text.TextPosition(0, 0), shown.Missing.Project.Name)
    {
        Worded = shown.Said, Unplaced = shown.At is null, Fixable = shown.At is not null && shown.Newer is not null,
        Framework = shown.Missing.Frameworks is [{ } only] ? only : null,
    });

    /// <summary>A project's restore read off the window's thread for the Explorer, whose packages then open to the packages
    /// each brings (<see cref="Explorer.ExplorerTree.ShowRestored"/>), never inside the load of the rows that asked for it;
    /// never a restore of its own.</summary>
    private async Task ShowRestoredAsync(string project)
    {
        ProjectSession at = session;
        if (at.Projects.FirstOrDefault(p => PathNames.Same(p.Path, project)) is not { } model)
        {
            return;
        }
        // Held until the rows show it, landing on a turn of its own: a read done before its await would land inside the load that asked.
        using IDisposable showing = BackgroundWork.Scope();
        RestoredVersions read = await BackgroundWork.Run(() => at.Packages.RestoredSince(model))
            .ConfigureAwait(ConfigureAwaitOptions.ContinueOnCapturedContext | ConfigureAwaitOptions.ForceYielding);
        if (session == at)
        {
            Explorer.Tree.ShowRestored(project, read);
        }
    }

    /// <summary>A restore written, by whatever ran it, or changes lost: each restore the Explorer shows read again, which a
    /// file not written since costs only a look at its time and length, and what the packages lack found anew.</summary>
    private void RestoresWritten(FolderChanges changes)
    {
        if (changes.Restored.Count > 0 || changes.Lost)
        {
            session.LookAtPackagesAgain();
            foreach (string project in Explorer.Tree.RestoresShown.ToList())
            {
                IdeErrors.Observe(ShowRestoredAsync(project));
            }
        }
    }

    /// <summary>A nuget.config written, made or deleted on disk: the folder's sources are read again.</summary>
    private void PackageSourcesChanged(FolderChanges changes)
    {
        if (changes.Paths.Any(p => Path.GetFileName(p).Equals("nuget.config", StringComparison.OrdinalIgnoreCase)))
        {
            ReadPackageSourcesAgain();
        }
    }

    /// <summary>The folder's package sources read again, once they have been, and listed again in the NuGet window when it is
    /// built: a nuget.config changed, or the folder's trust, which the feeds only the folder names wait for.</summary>
    private void ReadPackageSourcesAgain()
    {
        if (session.Packages.Sources != PackageSourceSet.None)
        {
            IdeErrors.Observe(nuget is { } view ? view.ReloadSourcesAsync() : session.Packages.ReloadSourcesAsync());
        }
    }
}
