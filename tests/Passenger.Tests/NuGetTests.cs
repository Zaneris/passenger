using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Packages;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>Shared read-only stand-in NuGet feed for <see cref="NuGetTests"/> steps that do not mutate feed state.
/// Disposed asynchronously so xUnit fixture teardown never pumps Avalonia's dispatcher outside a window test.</summary>
public sealed class NuGetFeedFixture : IAsyncDisposable
{
    public const string Id = "Passenger.Vulnerable";
    public const string Advisory = "https://github.com/advisories/GHSA-pass-nuget-test";

    /// <summary>A package bringing in Passenger.Other 1.0.0, one bringing in 1.1.0, and one one of EF Core's.</summary>
    public const string Kit = "Passenger.Kit";
    public const string Gear = "Passenger.Gear";
    public const string Store = "Passenger.Store";

    /// <summary>A package of prereleases alone.</summary>
    public const string Early = "Passenger.Early";

    public StandInFeed Feed { get; }

    public NuGetFeedFixture()
    {
        Feed = new StandInFeed();
        Feed.Add(Id, "1.0.0");
        Feed.Add(Id, "1.0.1");
        Feed.Add(Id, "1.1.0");
        Feed.Advise(Id, 1, Advisory, "[1.0.0, 1.0.1)");

        Feed.Add("Passenger.Other", "1.0.0");
        Feed.Add("Passenger.Other", "1.1.0");
        Feed.Add("Passenger.Other", "1.2.0");
        Feed.Add("Passenger.Third", "1.0.0");
        Feed.Add("Passenger.Third", "1.5.0");
        Feed.Add(Early, "1.0.0-beta.1");
        Feed.Add(Early, "1.0.0-beta.2");
        Feed.Add("Passenger.Charts", "1.0.0", (Id, "1.0.0"));
        Feed.Add(Kit, "1.0.0", ("Passenger.Other", "1.0.0"));
        Feed.Add(Gear, "1.0.0", ("Passenger.Other", "1.1.0"));
        Feed.Add(Store, "1.0.0", ("Microsoft.EntityFrameworkCore.Relational", "10.0.0"));

        foreach (string ef in (string[])["InMemory", "Relational", "Sqlite", "SqlServer"])
        {
            Feed.Add($"Microsoft.EntityFrameworkCore.{ef}", "10.0.0");
            Feed.Add($"Microsoft.EntityFrameworkCore.{ef}", "11.0.0");
        }
        Feed.Add("Passenger.Linq2Db.ClickHouse", "1.0.0");
        Feed.Add("Passenger.Linq2Db.ClickHouse", "1.1.0");
        Feed.Add("Passenger.Linq2Db.PostgreSQL", "1.0.0");
        Feed.Add("Passenger.Linq2Db.PostgreSQL", "1.1.0");
        Feed.Add("Passenger.Linq2Db.SqlServer", "1.0.0");

        Feed.Add("Passenger.Shared", "1.0.0");
        Feed.Add("Passenger.Shared", "1.0.1");
        Feed.Advise("Passenger.Shared", 2, "https://github.com/advisories/GHSA-pass-shared", "[1.0.0, 1.0.1)");
        Feed.Add("Passenger.Left", "1.0.0", ("Passenger.Shared", "1.0.0"));
        Feed.Add("Passenger.Right", "1.0.0", ("Passenger.Shared", "1.0.0"));
        Feed.Add("Passenger.Doomed", "1.0.0");
        Feed.Advise("Passenger.Doomed", 1, "https://github.com/advisories/GHSA-pass-doomed", "[0.0.0, 2.0.0)");
        Feed.Add("Passenger.DoomedParent", "1.0.0", ("Passenger.Doomed", "1.0.0"));
        Feed.Add("Passenger.Safe", "1.0.0");
    }

    public ValueTask DisposeAsync() => Feed.DisposeAsync();
}

/// <summary>The NuGet window over two projects and a stand-in feed whose VulnerabilityInfo the audit reads, so nothing
/// reaches nuget.org: a package is shown, compared and audited at each of a project's frameworks' versions, a range at the
/// version its restore resolved, else its least, and a change of a pinned version keeps it pinned; a change runs one at a
/// time, the projects' actions disabled meanwhile, one refused says why, and one that failed says so until the person
/// next asks for a list; a version its owner deprecated is marked with why and what to use instead.</summary>
public sealed class NuGetTests : IClassFixture<NuGetFeedFixture>, IDisposable
{
    private const string Id = NuGetFeedFixture.Id;

    private const string Advisory = NuGetFeedFixture.Advisory;

    /// <summary>The framework of the SDK the tests run on, whose targeting pack it carries, so a project of it restores
    /// from the stand-in alone.</summary>
    private const string Restorable = "net11.0";

    private readonly NuGetFeedFixture sharedFeed;
    private readonly string folder = TestFolders.Create("nuget-");
    private readonly List<string> extraFolders = [];
    private readonly StandInFeed feed;
    private readonly bool ownsFeed;
    private readonly string lib;

    public NuGetTests(NuGetFeedFixture sharedFeed) : this(sharedFeed, ownFeed: false)
    {
    }

    private NuGetTests(NuGetFeedFixture sharedFeed, bool ownFeed)
    {
        this.sharedFeed = sharedFeed;
        ownsFeed = ownFeed;
        if (ownFeed)
        {
            feed = new StandInFeed();
            feed.Add(Id, "1.0.0");
            feed.Add(Id, "1.0.1");
            feed.Add(Id, "1.1.0");
            feed.Advise(Id, 1, Advisory, "[1.0.0, 1.0.1)");
        }
        else
        {
            feed = sharedFeed.Feed;
        }
        // Only the stand-in, for packages and for the audit, and restores kept out of the person's package cache.
        File.WriteAllText(Path.Combine(folder, "nuget.config"), $"""
            <?xml version="1.0" encoding="utf-8"?>
            <configuration>
              <packageSources>
                <clear />
                <add key="stand-in" value="{feed.Index}" protocolVersion="3" allowInsecureConnections="true" />
              </packageSources>
              <auditSources>
                <clear />
                <add key="stand-in" value="{feed.Index}" allowInsecureConnections="true" />
              </auditSources>
              <config>
                <add key="globalPackagesFolder" value="packages" />
              </config>
            </configuration>
            """);
        lib = Project("Lib", TestProjects.Framework, string.Empty);
        Project("App", TestProjects.Framework, string.Empty);
    }

    public void Dispose()
    {
        if (ownsFeed)
        {
            feed.Dispose();
        }
        TestFolders.Delete(folder);
        foreach (string extra in extraFolders)
        {
            TestFolders.Delete(extra);
        }
    }

    private static void RestoreGroupsParallel(params string[][] groups)
    {
        if (groups.Length == 0)
        {
            return;
        }
        CancellationToken cancel = TestContext.Current.CancellationToken;
        Ui.AwaitPumped(Waiting.Apart(async () =>
        {
            using SemaphoreSlim limit = new(4, 4);
            await Task.WhenAll(groups.Select(async group =>
            {
                await limit.WaitAsync(cancel);
                try
                {
                    foreach (string target in group)
                    {
                        await Restore.RunAsync(target);
                    }
                }
                finally
                {
                    limit.Release();
                }
            }));
        }, cancel), "restoring the NuGet test projects", Restore.Limit * Math.Max(1, (groups.Length + 3) / 4) + TestFolders.Spare);
    }

    private MainWindow OpenOrSwitch(ref MainWindow? shared, string? target = null, bool showNuGet = true)
    {
        string path = target ?? folder;
        if (shared is null || File.Exists(path))
        {
            shared?.Close();
            shared = Ui.OpenFolder(path, languageServer: false);
            if (showNuGet)
            {
                shared.Perform(AppActions.ShowNuGet);
                Ui.Settle();
            }
            return shared;
        }
        shared.NuGet.BeforeInstall = null;
        shared.NuGet.Query = string.Empty;
        shared.NuGet.UsedBy = null;
        if (shared.NuGet.Filters.Button.IsChecked == true)
        {
            Ui.Click(shared.NuGet.Filters.Button);
            Ui.Choose(shared.NuGet.Filters.OpenMenu, "Clear Filters");
        }
        if (shared.NuGet.GetLogicalDescendants().OfType<CheckBox>().FirstOrDefault(b => Equals(b.Content, "Prerelease")) is { IsChecked: true } preview)
        {
            Ui.Click(preview);
        }
        shared.NuGet.Kinds = PackageKinds.Referenced;
        if (shared.NuGet.ShowsUpdates)
        {
            ShowTab(shared.NuGet, "Packages");
        }
        if (!showNuGet)
        {
            shared.DockHost.Hide(ToolWindowIds.NuGet);
        }
        MainWindow window = shared;
        Ui.ResetPrompts(window);
        window.EditorArea.CloseAll();
        Ui.SwitchFolder(window, path, "the next NuGet folder to open");
        if (showNuGet)
        {
            window.Perform(AppActions.ShowNuGet);
            Ui.Settle();
        }
        return window;
    }

    private static void DisposeAll(List<NuGetTests> created)
    {
        foreach (NuGetTests instance in created)
        {
            instance.Dispose();
        }
    }

    /// <summary>The NuGet window's lists, sorting, filtering, version ranges, publish age, solution menu and
    /// Explorer Dependencies tree.</summary>
    [AvaloniaFact]
    public void Packages_are_browsed_sorted_filtered_and_checked_for_updates()
    {
        List<NuGetTests> toDispose = [];
        NuGetTests Make(bool ownFeed = false)
        {
            NuGetTests instance = new(sharedFeed, ownFeed);
            toDispose.Add(instance);
            return instance;
        }
        MainWindow? shared = null;
        try
        {
            NuGetTests rangeStep = Make(ownFeed: true);
            NuGetTests publishAgeStep = Make(ownFeed: true);
            NuGetTests sortFilterStep = Make();
            NuGetTests depsStep = Make(ownFeed: true);

            List<string[]> restoreGroups = [];
            bool rangeRestored = TestProjects.OwnFeedWhyNot is null;
            if (rangeRestored)
            {
                rangeStep.SetupRangeAndFloating();
                restoreGroups.Add([rangeStep.lib]);
            }
            publishAgeStep.SetupPublishAge();
            restoreGroups.Add([publishAgeStep.lib]);
            string sortFilterApp = sortFilterStep.SetupSortAndFilter();
            restoreGroups.Add([PathNames.Canonical(sortFilterApp)]);
            string depsProject = depsStep.SetupExplorerDeps();
            restoreGroups.Add([PathNames.Canonical(depsProject)]);
            RestoreGroupsParallel([.. restoreGroups]);

            Flow.Step("updates checks on entry filters locally and selects the latest version", () =>
                Make(ownFeed: true).Updates_checks_on_entry_filters_locally_and_selects_the_latest_version(ref shared));
            Flow.Step("updates offers only what a references range or floating version takes and says what it holds back", () =>
                rangeStep.Updates_offers_only_what_a_references_range_or_floating_version_takes_and_says_what_it_holds_back(ref shared, rangeRestored));
            Flow.Step("updates holds back a version published within the feeds minimum publish age saying why and offers an excepted packages", () =>
                publishAgeStep.Updates_holds_back_a_version_published_within_the_feeds_minimum_publish_age_saying_why_and_offers_an_excepted_packages(ref shared));
            Flow.Step("the package list sorts and filters and lists transitive packages with what brings them in", () =>
                sortFilterStep.The_package_list_sorts_and_filters_and_lists_transitive_packages_with_what_brings_them_in(ref shared));
            Flow.Step("the solution rows menu manages the solution's packages across every project", () =>
                Make().The_solution_rows_menu_manages_the_solutions_packages_across_every_project());
            Flow.Step("a package under the explorer's dependencies opens to the packages it brings as its restore resolved them", () =>
                depsStep.A_package_under_the_explorers_dependencies_opens_to_the_packages_it_brings_as_its_restore_resolved_them(depsProject, ref shared));
        }
        finally
        {
            shared?.Close();
            OpenWindows.CloseAll();
            DisposeAll(toDispose);
        }
    }

    /// <summary>Update All and Update Selected across projects, partial feed failures, refusals, Stop, provider checks
    /// and switching folders with the NuGet window open.</summary>
    [AvaloniaFact]
    public void Update_all_updates_projects_and_stops_on_refusals_or_provider_failures()
    {
        List<NuGetTests> toDispose = [];
        NuGetTests Make(bool ownFeed = false)
        {
            NuGetTests instance = new(sharedFeed, ownFeed);
            toDispose.Add(instance);
            return instance;
        }
        MainWindow? shared = null;
        try
        {
            Flow.Step("update all updates every project even when search hides results and one undo restores them", () =>
                Make().Update_all_updates_every_project_even_when_search_hides_results_and_one_undo_restores_them(ref shared));
            Flow.Step("update in all projects moves one package in every project referencing an older version and one undo restores them", () =>
                Make().Update_in_all_projects_moves_one_package_in_every_project_referencing_an_older_version_and_one_undo_restores_them(ref shared));
            Flow.Step("update selected moves the updates chosen alone in every project and one undo restores them", () =>
                Make().Update_selected_moves_the_updates_chosen_alone_in_every_project_and_one_undo_restores_them(ref shared));
            Flow.Step("a project with a prerelease of a package is offered its newer versions, a stable one first, with Prerelease off", () =>
                Make(ownFeed: true).A_project_with_a_prerelease_of_a_package_is_offered_its_newer_versions_with_prerelease_off(ref shared));
            Flow.Step("updates reports partial feed failure instead of claiming every package is current", () =>
                Make().Updates_reports_partial_feed_failure_instead_of_claiming_every_package_is_current(ref shared));
            Flow.Step("update all stops on a refused project and undo restores the earlier success", () =>
                Make().Update_all_stops_on_a_refused_project_and_undo_restores_the_earlier_success(ref shared));
            Flow.Step("stopping update all prevents the held package commands from starting", () =>
                Make().Stopping_update_all_prevents_the_held_package_commands_from_starting(ref shared));
            Flow.Step("update all stops when a provider check handles an update that fails", () =>
                Make().Update_all_stops_when_a_provider_check_handles_an_update_that_fails(ref shared));
            Flow.Step("another folder opened with the NuGet window shown lists that folder's packages", () =>
                Make(ownFeed: true).Another_folder_opened_with_the_nuget_window_shown_lists_that_folders_packages(ref shared));
        }
        finally
        {
            shared?.Close();
            OpenWindows.CloseAll();
            DisposeAll(toDispose);
        }
    }

    /// <summary>Package changes avoid downgrades after final saves, restore moved versions, lock concurrent actions,
    /// keep concurrent edits and record Local History entries.</summary>
    [AvaloniaFact]
    public void Package_changes_preserve_edits_avoid_downgrades_and_record_local_history()
    {
        List<NuGetTests> toDispose = [];
        NuGetTests Make(bool ownFeed = false)
        {
            NuGetTests instance = new(sharedFeed, ownFeed);
            toDispose.Add(instance);
            return instance;
        }
        MainWindow? shared = null;
        try
        {
            NuGetTests noDowngradeVersionStep = Make();
            NuGetTests noDowngradeRangeStep = Make();
            noDowngradeVersionStep.SetupNoDowngrade();
            noDowngradeRangeStep.SetupNoDowngrade();
            RestoreGroupsParallel([noDowngradeVersionStep.lib], [noDowngradeRangeStep.lib]);

            Flow.Step("update all does not downgrade a reference the final save changed to a version", () =>
                noDowngradeVersionStep.Update_all_does_not_downgrade_a_reference_changed_by_the_final_save("9.0.0", ref shared));
            Flow.Step("update all does not downgrade a reference the final save changed to a range", () =>
                noDowngradeRangeStep.Update_all_does_not_downgrade_a_reference_changed_by_the_final_save("[9.0.0,10.0.0)", ref shared));
            Flow.Step("update all restores a project whose versions it moved and says when it does not restore", () =>
                Make().Update_all_restores_a_project_whose_versions_it_moved_and_says_when_it_does_not_restore(ref shared));
            Flow.Step("a package installed from the search stands as installed with its projects at the top the log hidden and undo taking it back at once", () =>
                Make().A_package_installed_from_the_search_stands_so_with_the_log_hidden_and_Undo_takes_it_back_at_once(ref shared));
            Flow.Step("the updates tab offers one update once and only to the project that has the package", () =>
                Make().The_updates_tab_offers_one_update_once_and_only_to_the_project_that_has_the_package(ref shared));
            Flow.Step("while a package change runs the project's actions are disabled and one asked meanwhile is refused saying why", () =>
                Make().While_a_package_change_runs_the_projects_actions_are_disabled_and_one_asked_meanwhile_is_refused_saying_why(ref shared));
            Flow.Step("a failed change keeps an edit saved to the project while it ran", () =>
                Make().A_failed_change_keeps_an_edit_saved_to_the_project_while_it_ran(ref shared));
            Flow.Step("a change refused as an open file would not save says why and leaves the actions enabled", () =>
                Make().A_change_refused_as_an_open_file_would_not_save_says_why_and_leaves_the_actions_enabled(ref shared));
            Flow.Step("an install dotnet writes is named in local history and a save made as it runs stays the person's", () =>
                Make().An_install_dotnet_writes_is_named_in_local_history_and_a_save_made_as_it_runs_stays_the_persons(ref shared));
        }
        finally
        {
            shared?.Close();
            OpenWindows.CloseAll();
            DisposeAll(toDispose);
        }
    }

    /// <summary>Under central package management a package's version moves where the evaluation keeps it (a property,
    /// a nested Directory.Packages.props), every other character kept, as one change set of Local History and one
    /// command of Undo; an edit the person makes to the central file meanwhile stops Update All, which names it, and
    /// Undo never takes it back.</summary>
    [AvaloniaFact]
    public void A_central_version_is_moved_where_its_file_keeps_it_one_command_of_Undo_never_absorbing_the_persons_edit()
    {
        List<NuGetTests> toDispose = [];
        NuGetTests Make()
        {
            NuGetTests instance = new(sharedFeed);
            toDispose.Add(instance);
            return instance;
        }
        MainWindow? shared = null;
        try
        {
            Flow.Step("update all rechecks shared central versions and preserves one undo", () =>
                Make().Update_all_rechecks_shared_central_versions_and_preserves_one_undo(ref shared));
            Flow.Step("update all undo takes back each of its writes of an open central file, and a failed install leaves none", () =>
                Make().Update_all_undo_takes_back_each_of_its_writes_of_an_open_central_file_and_a_failed_install_leaves_none(ref shared));
            Flow.Step("update all stops before absorbing a user edit to an open central file", () =>
                Make().Update_all_stops_before_absorbing_a_user_edit_to_an_open_central_file(ref shared));
            Flow.Step("update all undo does not absorb a later user save to a shared central file", () =>
                Make().Update_all_undo_does_not_absorb_a_later_user_save_to_a_shared_central_file(ref shared));
            Flow.Step("update all over nested central files moves every package through its property and keeps the file's text", () =>
                Make().Update_all_over_nested_central_files_moves_every_package_through_its_property_and_keeps_the_files_text(ref shared));
            Flow.Step("update all stopped by an edit to a central file names it and leaves EF Core's set whole", () =>
                Make().Update_all_stopped_by_an_edit_to_a_central_file_names_it_and_leaves_ef_cores_set_whole(ref shared));
            Flow.Step("updating a package whose central version is a property moves the property and keeps the file's text", () =>
                Make().Updating_a_package_whose_central_version_is_a_property_moves_the_property_and_keeps_the_files_text(ref shared));
            Flow.Step("updating a reference whose version is a property moves the property and leaves the project as it was", () =>
                Make().Updating_a_reference_whose_version_is_a_property_moves_the_property_and_leaves_the_project_as_it_was(ref shared));

            shared?.Close();
            shared = null;
            OpenWindows.CloseAll();

            Flow.StepApart("an install under central management is one change set of local history named as the install", () => new NuGetTests(sharedFeed), t =>
            {
                t.An_install_under_central_management_is_one_change_set_of_local_history_named_as_the_install();
                OpenWindows.CloseAll();
            });
        }
        finally
        {
            shared?.Close();
            OpenWindows.CloseAll();
            DisposeAll(toDispose);
        }
    }

    /// <summary>Auditing pinned, ranged, multi-targeted, transitive, 404, unanswered, deprecated and pre-install
    /// vulnerable package versions.</summary>
    [AvaloniaFact]
    public void A_vulnerable_or_deprecated_version_is_audited_as_its_project_gets_it()
    {
        List<NuGetTests> toDispose = [];
        NuGetTests Make(bool ownFeed = false)
        {
            NuGetTests instance = new(sharedFeed, ownFeed);
            toDispose.Add(instance);
            return instance;
        }
        MainWindow? shared = null;
        try
        {
            NuGetTests rangeAuditStep = Make();
            NuGetTests oneFrameworkStep = Make(ownFeed: true);

            List<string[]> restoreGroups = [];
            bool rangeRestored = TestProjects.OwnFeedWhyNot is null;
            if (rangeRestored)
            {
                rangeAuditStep.SetupRangeAudit();
                restoreGroups.Add([rangeAuditStep.lib]);
            }
            oneFrameworkStep.SetupOneFrameworkThroughAnother();
            restoreGroups.Add([PathNames.Canonical(oneFrameworkStep.lib)]);
            RestoreGroupsParallel([.. restoreGroups]);

            Flow.Step("a pinned version is shown audited and compared as that version and an update keeps it pinned", () =>
                Make().A_pinned_version_is_shown_audited_and_compared_as_that_version_and_an_update_keeps_it_pinned(ref shared));
            Flow.Step("a range is shown and audited as the version its restore resolved", () =>
                rangeAuditStep.A_range_is_shown_and_audited_as_the_version_its_restore_resolved(ref shared, rangeRestored));
            Flow.Step("a package whose version differs by framework shows each and is marked vulnerable when any is", () =>
                Make().A_package_whose_version_differs_by_framework_shows_each_and_is_marked_vulnerable_when_any_is(ref shared));
            Flow.Step("a version one framework gets through another package is audited though the project references it in another", () =>
                oneFrameworkStep.A_version_one_framework_gets_through_another_package_is_audited_though_the_project_references_it_in_another(ref shared));
            Flow.Step("a vulnerability page the feed lists but answers 404 for is said as an audit not read", () =>
                Make(ownFeed: true).A_vulnerability_page_the_feed_lists_but_answers_404_for_is_said_as_an_audit_not_read(ref shared));

            shared?.Close();
            shared = null;
            OpenWindows.CloseAll();

            Flow.StepApart("while the audit is unanswered install and update are greyed saying why until it answers", () => new NuGetTests(sharedFeed, ownFeed: true), t =>
            {
                t.While_the_audit_is_unanswered_install_and_update_are_greyed_saying_why_until_it_answers();
                OpenWindows.CloseAll();
            });
            Flow.StepApart("a deprecated version is marked with why and what to use instead and found by its filter", () => new NuGetTests(sharedFeed, ownFeed: true), t =>
            {
                t.A_deprecated_version_is_marked_with_why_and_what_to_use_instead_and_found_by_its_filter();
                OpenWindows.CloseAll();
            });
            Flow.StepApart("a package's license project page release notes and dependencies by framework are in its details", () => new NuGetTests(sharedFeed, ownFeed: true), t =>
            {
                t.A_packages_license_project_page_release_notes_and_dependencies_by_framework_are_in_its_details();
                OpenWindows.CloseAll();
            });
            Flow.StepApart("a vulnerable version chosen before install is said in the details", () => new NuGetTests(sharedFeed, ownFeed: true), t =>
            {
                t.A_vulnerable_version_chosen_before_install_is_said_in_the_details();
                OpenWindows.CloseAll();
            });
            Flow.StepApart("a package's own icon is drawn from the cache when installed else from its feed and the generic icon stays otherwise", () => new NuGetTests(sharedFeed, ownFeed: true), t =>
            {
                t.A_packages_own_icon_is_drawn_from_the_cache_when_installed_else_from_its_feed_and_the_generic_icon_stays_otherwise();
                OpenWindows.CloseAll();
            });
            Flow.StepApart("scrolling packages that draw their own icons allocates no more than packages with none", () => new NuGetTests(sharedFeed, ownFeed: true), t =>
            {
                t.Scrolling_packages_that_draw_their_own_icons_allocates_no_more_than_packages_with_none();
                OpenWindows.CloseAll();
            });
        }
        finally
        {
            shared?.Close();
            OpenWindows.CloseAll();
            DisposeAll(toDispose);
        }
    }

    /// <summary>Audit fixes on project lines, central package files, the Updates tab, referenced parents and shared
    /// dependencies.</summary>
    [AvaloniaFact]
    public void Audit_fixes_update_vulnerable_transitive_and_shared_dependencies_in_place()
    {
        List<NuGetTests> toDispose = [];
        NuGetTests Make(bool ownFeed = false)
        {
            NuGetTests instance = new(sharedFeed, ownFeed);
            toDispose.Add(instance);
            return instance;
        }
        MainWindow? shared = null;
        try
        {
            NuGetTests fixLineStep = Make();
            NuGetTests centralFixStep = Make();
            NuGetTests updatesFixStep = Make();
            NuGetTests updatesTransitiveStep = Make();
            NuGetTests referencedMarkedStep = Make(ownFeed: true);
            NuGetTests sharedDepStep = Make();

            string fixOwn = fixLineStep.SetupFixOnProjectLine();
            (string centralProps, string centralCharted) = centralFixStep.SetupCentralFix();
            updatesFixStep.SetupUpdatesTabFix();
            updatesTransitiveStep.SetupUpdatesTabTransitive();
            (string refLibFile, string refAppFile) = referencedMarkedStep.SetupReferencedMarked();
            (string sharedLibFile, string sharedApiFile) = sharedDepStep.SetupSharedDependency();
            RestoreGroupsParallel(
                [PathNames.Canonical(fixLineStep.lib)],
                [PathNames.Canonical(centralFixStep.lib)],
                [PathNames.Canonical(updatesFixStep.lib)],
                [PathNames.Canonical(updatesTransitiveStep.lib)],
                [PathNames.Canonical(refLibFile), PathNames.Canonical(refAppFile)],
                [PathNames.Canonical(sharedLibFile), PathNames.Canonical(sharedApiFile)]);

            Flow.Step("fix on a project's line references the fixed version in the framework that gets the vulnerable one alone", () =>
                fixLineStep.Fix_on_a_projects_line_references_the_fixed_version_in_the_framework_that_gets_the_vulnerable_one_alone(ref shared, fixOwn));
            Flow.Step("under central management the fix at a project file's mark puts the central version in and references it in that framework alone", () =>
                centralFixStep.Under_central_management_the_fix_at_a_project_files_mark_puts_the_central_version_in_and_references_it_in_that_framework_alone(ref shared, centralProps, centralCharted));
            Flow.Step("the updates tab lists a vulnerable version brought in with its fix and update all makes the fix", () =>
                updatesFixStep.The_updates_tab_lists_a_vulnerable_version_brought_in_with_its_fix_and_update_all_makes_the_fix(ref shared));
            Flow.Step("the updates tab lists a fix of a package no project references only with transitive packages", () =>
                updatesTransitiveStep.The_updates_tab_lists_a_fix_of_a_package_no_project_references_only_with_transitive_packages(ref shared));
            Flow.Step("a referenced package is marked for the vulnerable package it brings in on both tabs and its fix references that package", () =>
                referencedMarkedStep.A_referenced_package_is_marked_for_the_vulnerable_package_it_brings_in_on_both_tabs_and_its_fix_references_that_package(refLibFile, refAppFile));
            Flow.Step("a shared dependency is marked on each parent and a fix stays in the framework and project that get it", () =>
                sharedDepStep.A_shared_dependency_is_marked_on_each_parent_and_a_fix_stays_in_the_framework_and_project_that_get_it(ref shared, sharedLibFile, sharedApiFile));
        }
        finally
        {
            shared?.Close();
            OpenWindows.CloseAll();
            DisposeAll(toDispose);
        }
    }

    /// <summary>Where projects pin what they get only through others to its central version (transitive pinning), that
    /// version moves it: from any such project's line, by Update All, and from its file's own line where no project
    /// references it, written once with every lock file it reaches, though the repository restores in locked mode, one
    /// command of Undo; without pinning, Install stays.</summary>
    [AvaloniaFact]
    public void A_central_version_moves_the_packages_projects_get_only_through_others_with_every_lock_file_it_reaches()
    {
        List<NuGetTests> toDispose = [];
        NuGetTests Make(bool pins, string version, string tool, params string[] central)
        {
            NuGetTests instance = new(sharedFeed);
            toDispose.Add(instance);
            instance.SetupPinned(pins, version, tool, central);
            return instance;
        }
        MainWindow? shared = null;
        try
        {
            NuGetTests pinned = Make(pins: true, "1.0.0", string.Empty, $"{NuGetFeedFixture.Early}\" Version=\"1.0.0-beta.1");
            NuGetTests unpinned = Make(pins: false, "1.0.0", string.Empty);
            NuGetTests held = Make(pins: true, "1.1.0", $"<PackageReference Include=\"{NuGetFeedFixture.Gear}\" />");
            NuGetTests stored = Make(pins: true, "1.0.0", $"<PackageReference Include=\"{NuGetFeedFixture.Store}\" />",
                $"{NuGetFeedFixture.Store}\" Version=\"1.0.0", "Microsoft.EntityFrameworkCore.InMemory\" Version=\"10.0.0", "Microsoft.EntityFrameworkCore.Relational\" Version=\"10.0.0");
            RestoreGroupsParallel([.. toDispose.Select(t => new[] { Path.Combine(t.folder, "App", "App.csproj"), Path.Combine(t.folder, "Tool", "Tool.csproj") })]);
            Flow.Step("a package projects are pinned to is updated from the line of one that references none of it and undone as one", () =>
                pinned.A_pinned_package_is_updated_from_the_line_of_a_project_that_references_none_of_it(ref shared));
            Flow.Step("update all moves a pinned package and one no project references each once", () =>
                pinned.Update_all_moves_a_pinned_package_and_one_no_project_references_each_once(ref shared));
            Flow.Step("a package taken out leaves the lock files of its project and those referencing it without it", () =>
                pinned.A_package_taken_out_leaves_the_lock_files_of_its_project_and_those_referencing_it_without_it(ref shared));
            Flow.Step("without transitive pinning install stays and the central version moves from its files own line", () =>
                unpinned.Without_transitive_pinning_install_stays_and_the_central_version_moves_from_its_files_own_line(ref shared));
            Flow.Step("a project a central version reaches that does not restore with it is named", () =>
                held.A_project_a_central_version_reaches_that_does_not_restore_with_it_is_named(ref shared));
            Flow.Step("one of EF Core's packages a project is pinned to moves with the others' central versions", () =>
                stored.One_of_EF_Cores_packages_a_project_is_pinned_to_moves_with_the_others_central_versions(ref shared));
        }
        finally
        {
            shared?.Close();
            OpenWindows.CloseAll();
            DisposeAll(toDispose);
        }
    }

    /// <summary>Central package management in locked mode, once a first restore made the lock files, by NuGet's static
    /// graph: Lib references the kit that brings in Passenger.Other, App references Lib alone, Tool references
    /// <paramref name="tool"/>, and Passenger.Other has a central version, as has Passenger.Third, which no project gets, and
    /// each id with its version in <paramref name="central"/>.</summary>
    private void SetupPinned(bool pins, string version, string tool, string[] central)
    {
        File.WriteAllText(CentralFile, $"""
            <Project>
              <PropertyGroup>
                <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>
                <CentralPackageTransitivePinningEnabled>{(pins ? "true" : "false")}</CentralPackageTransitivePinningEnabled>
              </PropertyGroup>
              <ItemGroup>
                <PackageVersion Include="{NuGetFeedFixture.Gear}" Version="1.0.0" />
                <PackageVersion Include="{NuGetFeedFixture.Kit}" Version="1.0.0" />
                <PackageVersion Include="Passenger.Other" Version="{version}" />
                <PackageVersion Include="Passenger.Third" Version="1.0.0" />
                {string.Concat(central.Select(c => $"<PackageVersion Include=\"{c}\" />"))}
              </ItemGroup>
            </Project>

            """);
        File.WriteAllText(Path.Combine(folder, "Directory.Build.props"), """
            <Project>
              <PropertyGroup>
                <RestoreUseStaticGraphEvaluation>true</RestoreUseStaticGraphEvaluation>
                <RestorePackagesWithLockFile>true</RestorePackagesWithLockFile>
                <RestoreLockedMode Condition="Exists('$(MSBuildProjectDirectory)/packages.lock.json')">true</RestoreLockedMode>
              </PropertyGroup>
            </Project>

            """);
        Project("Lib", Restorable, $"  <ItemGroup>\n    <PackageReference Include=\"{NuGetFeedFixture.Kit}\" />\n  </ItemGroup>\n");
        Project("App", Restorable, "  <ItemGroup>\n    <ProjectReference Include=\"../Lib/Lib.csproj\" />\n  </ItemGroup>\n");
        Project("Tool", Restorable, $"  <ItemGroup>{tool}</ItemGroup>\n");
    }

    private string CentralFile => Path.Combine(folder, "Directory.Packages.props");

    /// <summary>The files a package change may write in <see cref="SetupPinned"/>'s folder, with their texts.</summary>
    private Dictionary<string, string> PackageTexts() => new[] { "Lib", "App", "Tool" }
        .SelectMany(p => new[] { Path.Combine(folder, p, $"{p}.csproj"), Path.Combine(folder, p, "packages.lock.json") }).Append(CentralFile)
        .ToDictionary(p => PathNames.Relative(p, folder)!, File.ReadAllText);

    /// <summary>The names of the files whose texts are not those read before.</summary>
    private string[] Changed(Dictionary<string, string> before) => [.. PackageTexts().Where(f => before[f.Key] != f.Value).Select(f => f.Key).Order(StringComparer.Ordinal)];

    /// <summary>Whether a project's lock file holds a package at a version.</summary>
    private bool Locks(string project, string id, string version) =>
        Assets(project).Of(null, id) == version && File.ReadAllText(Path.Combine(folder, project, "packages.lock.json")) is { } locked
            && locked.Contains($"\"{id}\"", StringComparison.Ordinal) && locked.Contains($"\"resolved\": \"{version}\"", StringComparison.Ordinal);

    private void A_pinned_package_is_updated_from_the_line_of_a_project_that_references_none_of_it(ref MainWindow? shared)
    {
        const string Other = "Passenger.Other";
        Dictionary<string, string> before = PackageTexts();
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        ChoosePackage(nuget, Other);
        string update = ToolWindowWords.UpdatePackage.English;
        Ui.WaitFor(() => Action(nuget, "App", update) is { IsEnabled: true }, () => $"App's Update of {Other}: [{string.Join(", ", Labels(nuget, "App"))}] {nuget.Status}");
        Assert.True(Labels(nuget, "Lib").SequenceEqual([update]) && Labels(nuget, "App").SequenceEqual([update]) && Labels(nuget, "Tool").SequenceEqual([ToolWindowWords.InstallPackage.English])
            && ShownVersion(nuget, "App") == "1.0.0" && Tag(Line(nuget, "App")!, "Directory.Packages.props") is not null,
            $"Lib, App and Tool offer [{string.Join(", ", Labels(nuget, "Lib"))}], [{string.Join(", ", Labels(nuget, "App"))}] and [{string.Join(", ", Labels(nuget, "Tool"))}], App at "
            + $"\"{ShownVersion(nuget, "App")}\": the two that get {Other} only through others, pinned to Directory.Packages.props, move it by Update alone, and only Tool, which gets none, by Install");
        Ui.Click(Action(nuget, "App", update)!, settle: false);
        Ui.Landed(() => !nuget.IsBusy && Changed(before).Length > 0, $"the update of {Other}: {nuget.Status}\n{nuget.Log}");
        Assert.True(Changed(before).SequenceEqual(["App/packages.lock.json", "Directory.Packages.props", "Lib/packages.lock.json"]),
            $"The update changed [{string.Join(", ", Changed(before))}], not the central version with the lock files of the two projects that get it: {nuget.Status}\n{nuget.Log}");
        Assert.Equal(before["Directory.Packages.props"].Replace($"\"{Other}\" Version=\"1.0.0\"", $"\"{Other}\" Version=\"1.2.0\"", StringComparison.Ordinal), File.ReadAllText(CentralFile));
        Assert.True(Locks("Lib", Other, "1.2.0") && Locks("App", Other, "1.2.0"), $"A lock file or a restore is left at the version before, so the next build in locked mode fails (NU1004):\n{nuget.Log}");
        Restore.Run(Path.Combine(folder, "App", "App.csproj"));
        Ui.WaitFor(() => ShownVersion(nuget, "App") == "1.2.0" && Action(nuget, "App", update) is null, () => $"App's line once updated: \"{ShownVersion(nuget, "App")}\" [{string.Join(", ", Labels(nuget, "App"))}]");
        MigrationsTests.UndoFromExplorer(window, lib);
        Assert.True(Changed(before).Length == 0, $"One Undo of the update left [{string.Join(", ", Changed(before))}] changed");
    }

    private void Update_all_moves_a_pinned_package_and_one_no_project_references_each_once(ref MainWindow? shared)
    {
        Dictionary<string, string> before = PackageTexts();
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        PackageRow alone = nuget.Rows.Single(r => r.Id == "Passenger.Third");
        Assert.True(alone is { Version: "1.0.0", IsUnused: true } && Tag(Ui.Row(nuget.PackageList, alone), ToolWindowWords.NotReferencedTag.English) is { IsVisible: true },
            $"Passenger.Third, which only Directory.Packages.props names, is listed as {alone.Version}, not tagged as one no project references");
        ShowTab(nuget, ToolWindowWords.UpdatesTab.English);
        Ui.WaitFor(() => nuget.CanUpdateAll, () => $"the Updates tab's check: [{string.Join(", ", nuget.Rows.Select(r => r.Id))}] {nuget.Status}");
        Assert.Equal(["Passenger.Early 1.0.0-beta.2", "Passenger.Other 1.2.0", "Passenger.Third 1.5.0"], nuget.Rows.Select(r => $"{r.Id} {r.MovesTo}"));
        Ui.Click(nuget.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, ToolWindowWords.UpdateAll.English)));
        Assert.True(Changed(before).SequenceEqual(["App/packages.lock.json", "Directory.Packages.props", "Lib/packages.lock.json"]) && nuget.Rows.Count == 0
            && File.ReadAllText(CentralFile) == before["Directory.Packages.props"].Replace("\"Passenger.Other\" Version=\"1.0.0\"", "\"Passenger.Other\" Version=\"1.2.0\"", StringComparison.Ordinal)
                .Replace("\"Passenger.Third\" Version=\"1.0.0\"", "\"Passenger.Third\" Version=\"1.5.0\"", StringComparison.Ordinal)
                .Replace("1.0.0-beta.1", "1.0.0-beta.2", StringComparison.Ordinal) && Locks("App", "Passenger.Other", "1.2.0"),
            $"Update All changed [{string.Join(", ", Changed(before))}] and left [{string.Join(", ", nuget.Rows.Select(r => r.Id))}] to update: {nuget.Status}\n{nuget.Log}\n{File.ReadAllText(CentralFile)}");
        MigrationsTests.UndoFromExplorer(window, lib);
        Assert.True(Changed(before).Length == 0, $"One Undo of Update All left [{string.Join(", ", Changed(before))}] changed");
    }

    private void A_package_taken_out_leaves_the_lock_files_of_its_project_and_those_referencing_it_without_it(ref MainWindow? shared)
    {
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        PackageOutcome outcome = Ui.Landed(nuget.Packages.RemoveAsync(Named(window, "Lib"), NuGetFeedFixture.Kit), $"{NuGetFeedFixture.Kit} taken out of Lib");
        Assert.True(outcome is { Done: true, Unrestored: null }, $"The removal came to: {outcome.Failure(Words.Verbatim("failed")) ?? outcome.Unrestored}\n{nuget.Log}");
        Assert.True(!new[] { "Lib", "App" }.Any(p => File.ReadAllText(Path.Combine(folder, p, "packages.lock.json")).Contains(NuGetFeedFixture.Kit, StringComparison.Ordinal)),
            $"A lock file still holds the package taken out, so the next build in locked mode fails (NU1004):\n{nuget.Log}");
        Restore.Run(Path.Combine(folder, "App", "App.csproj"));
    }

    private void Without_transitive_pinning_install_stays_and_the_central_version_moves_from_its_files_own_line(ref MainWindow? shared)
    {
        const string Other = "Passenger.Other";
        Dictionary<string, string> before = PackageTexts();
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        ChoosePackage(nuget, Other);
        string update = ToolWindowWords.UpdatePackage.English;
        Ui.WaitFor(() => Action(nuget, "Directory.Packages.props", update) is { IsEnabled: true }, () => $"the lines of {Other}: [{string.Join(", ", nuget.ProjectNames)}] {nuget.Status}");
        Assert.True(Labels(nuget, "Lib").SequenceEqual([ToolWindowWords.InstallPackage.English]) && Labels(nuget, "App").SequenceEqual([ToolWindowWords.InstallPackage.English]),
            $"Lib and App offer [{string.Join(", ", Labels(nuget, "Lib"))}] and [{string.Join(", ", Labels(nuget, "App"))}], though no central version moves what they get only through others");
        Ui.Click(Action(nuget, "Directory.Packages.props", update)!, settle: false);
        Ui.Landed(() => !nuget.IsBusy && Changed(before).Length > 0, $"the update of {Other}'s central version: {nuget.Status}\n{nuget.Log}");
        Assert.True(Changed(before).SequenceEqual(["App/packages.lock.json", "Directory.Packages.props", "Lib/packages.lock.json"]) && Assets("App").Of(null, Other) == "1.0.0",
            $"The update changed [{string.Join(", ", Changed(before))}], App getting {Other} {Assets("App").Of(null, Other)}: {nuget.Status}\n{nuget.Log}");
        Restore.Run(Path.Combine(folder, "App", "App.csproj"));
    }

    private void A_project_a_central_version_reaches_that_does_not_restore_with_it_is_named(ref MainWindow? shared)
    {
        const string Other = "Passenger.Other";
        Dictionary<string, string> before = PackageTexts();
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        ChoosePackage(nuget, Other);
        Ui.WaitFor(() => Line(nuget, "Lib") is not null && nuget.Versions.Count > 0, () => $"{Other}'s versions: {nuget.Status}");
        Choose(nuget, "1.0.0");
        Ui.Click(Action(nuget, "Lib", ToolWindowWords.DowngradePackage.English)!, settle: false);
        Ui.Landed(() => !nuget.IsBusy && nuget.Status.Contains(Unrestored("Tool"), StringComparison.Ordinal), $"Tool, whose {NuGetFeedFixture.Gear} asks for {Other} 1.1.0, named: {nuget.Status}\n{nuget.Log}");
        Assert.True(Locks("Lib", Other, "1.0.0") && Locks("App", Other, "1.0.0"), $"The projects that do restore with {Other} 1.0.0 were not left with it:\n{nuget.Log}");
        MigrationsTests.UndoFromExplorer(window, lib);
        Assert.True(Changed(before).Length == 0, $"One Undo of the change left [{string.Join(", ", Changed(before))}] changed");
    }

    private void One_of_EF_Cores_packages_a_project_is_pinned_to_moves_with_the_others_central_versions(ref MainWindow? shared)
    {
        const string Relational = "Microsoft.EntityFrameworkCore.Relational";
        string before = File.ReadAllText(CentralFile);
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        nuget.BeforeInstall = window.Migrations.WeighUpdateAsync;
        ChoosePackage(nuget, Relational);
        string update = ToolWindowWords.UpdatePackage.English;
        Ui.WaitFor(() => Action(nuget, "Tool", update) is { IsEnabled: true }, () => $"Tool's Update of {Relational}: [{string.Join(", ", Labels(nuget, "Tool"))}] {nuget.Status}");
        Ui.Click(Action(nuget, "Tool", update)!, settle: false);
        Ui.Landed(() => !nuget.IsBusy && File.ReadAllText(CentralFile) != before, $"the update of {Relational}: {nuget.Status}\n{nuget.Log}");
        Assert.True(File.ReadAllText(CentralFile) == before.Replace("10.0.0", "11.0.0", StringComparison.Ordinal) && Locks("Tool", Relational, "11.0.0"),
            $"EF Core's packages were left at two versions, which do not build together:\n{File.ReadAllText(CentralFile)}\n{nuget.Log}");
    }

    private void Updates_checks_on_entry_filters_locally_and_selects_the_latest_version(ref MainWindow? shared)
    {
        const string Other = "Passenger.Current";
        feed.Add(Other, "2.0.0");
        feed.Add(Id, "2.0.0-preview.1");
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.0\" /><PackageReference Include=\"{Other}\" Version=\"2.0.0\" /></ItemGroup>");
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Assert.DoesNotContain(feed.Requests, r => r.Path == "/flat/passenger.vulnerable/index.json");
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().SingleOrDefault(b => Equals(b.Content, "Updates"))
            ?? throw new Xunit.Sdk.XunitException("NuGet has no Updates tab"));
        Assert.True(nuget.Rows is [{ Id: Id }] && nuget.ChosenVersion == "1.1.0",
            $"Updates lists [{string.Join(", ", nuget.Rows.Select(r => r.Id))}] and selects {nuget.ChosenVersion}, rather than the latest stable update");
        int asked = feed.Requests.Count;
        nuget.Query = "no-match";
        Ui.Settle();
        Assert.Empty(nuget.Rows);
        Assert.Equal(asked, feed.Requests.Count);
        nuget.Query = string.Empty;
        Ui.Settle();
        Assert.Single(nuget.Rows);
        CheckBox preview = nuget.GetLogicalDescendants().OfType<CheckBox>().Single(b => Equals(b.Content, "Prerelease"));
        Ui.Click(preview);
        Assert.Equal("2.0.0-preview.1", nuget.ChosenVersion);
    }

    private void SetupRangeAndFloating()
    {
        const string Pinned = "Passenger.Pinned";
        const string Floating = "Passenger.Floating";
        feed.Add(Pinned, "1.0.0");
        feed.Add(Pinned, "2.0.0");
        feed.Add(Floating, "1.0.0");
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Pinned}\" Version=\"[1.0.0]\" /><PackageReference Include=\"{Floating}\" Version=\"1.*\" /></ItemGroup>");
    }

    /// <summary>The Updates tab reads a reference's version as NuGet does: a pin ("[1.0.0]") is offered nothing newer and a
    /// floating version ("1.*", restored as 1.0.0) the newest its star lets vary, 1.2.0, never 2.0.0; each row says on its
    /// "held back" tag which range keeps 2.0.0 out, the count and Update All take the floating one's update alone, and the
    /// pinned package chosen offers its pin, nothing to update.</summary>
    private void Updates_offers_only_what_a_references_range_or_floating_version_takes_and_says_what_it_holds_back(ref MainWindow? shared, bool preRestored)
    {
        TestProjects.NeedsOwnFeedPacks();
        const string Pinned = "Passenger.Pinned";
        const string Floating = "Passenger.Floating";
        if (!preRestored)
        {
            SetupRangeAndFloating();
            Restore.Run(lib);
        }
        feed.Add(Floating, "1.2.0");
        feed.Add(Floating, "2.0.0");
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().SingleOrDefault(b => Equals(b.Content, "Updates"))
            ?? throw new Xunit.Sdk.XunitException("NuGet has no Updates tab"));
        Ui.Landed(() => nuget.CanUpdateAll || nuget.Status.StartsWith("No updates", StringComparison.Ordinal), $"the check for updates: {nuget.Status}");
        string Said(PackageRow row) => $"{row.Id} {row.Version} -> {row.MovesTo ?? "none"} ({row.HeldBack?.English ?? "nothing held back"})";
        Assert.Equal([$"{Floating} 1.0.0 -> 1.2.0 (2.0.0 is outside 1.* in Lib)", $"{Pinned} 1.0.0 -> none (2.0.0 is outside [1.0.0] in Lib)"],
            nuget.Rows.Select(Said));
        Assert.True(nuget.Status == "1 update available" && nuget.CanUpdateAll,
            $"With 1.* able to move to 1.2.0 and [1.0.0] to nothing, the Updates tab says \"{nuget.Status}\" and Update All is {(nuget.CanUpdateAll ? "on" : "off")}");

        PackageRow pinned = nuget.Rows.Single(r => r.Id == Pinned);
        Border? held = Tag(Ui.Row(nuget.PackageList, pinned), "held back");
        Assert.True(held is { IsVisible: true } && ToolTip.GetTip(held) as string == pinned.HeldBack?.Shown,
            $"{Pinned}'s row is {(held?.IsVisible == true ? $"tagged held back, telling \"{ToolTip.GetTip(held)}\"" : "not tagged held back")}");
        ChoosePackage(nuget, pinned);
        Assert.True(nuget.ChosenVersion == "1.0.0" && Labels(nuget, "Lib").SequenceEqual(["Remove"]),
            $"The pinned package chosen offers {nuget.ChosenVersion} as [{string.Join(", ", Labels(nuget, "Lib"))}], not its pin with nothing to update");

        // Update All keeps 1.* as written, its restore taking 1.2.0, and the pin as it was.
        string before = File.ReadAllText(lib);
        UpdateAll(window);
        Ui.Landed(() => !nuget.IsBusy && nuget.Rows.Count == 2 && nuget.Rows.All(r => r.MovesTo is null), $"the floating version's update: {nuget.Status}\n{nuget.Log}");
        Assert.True(File.ReadAllText(lib) == before, $"Update All rewrote 1.* or [1.0.0]:\n{File.ReadAllText(lib)}\n{nuget.Log}");
        Assert.Equal([$"{Floating} 1.2.0 -> none (2.0.0 is outside 1.* in Lib)", $"{Pinned} 1.0.0 -> none (2.0.0 is outside [1.0.0] in Lib)"],
            nuget.Rows.Select(Said));
    }

    private void SetupPublishAge()
    {
        const string Young = "Passenger.Young";
        const string Excepted = "Passenger.Excepted";
        foreach (string id in (string[])[Young, Excepted])
        {
            feed.Add(id, "1.0.0");
            feed.Add(id, "1.1.0");
            feed.Publish(id, "1.1.0", DateTimeOffset.UtcNow - TimeSpan.FromHours(2));
        }
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Young}\" Version=\"1.0.0\" /><PackageReference Include=\"{Excepted}\" Version=\"1.0.0\" /></ItemGroup>");
        string config = Path.Combine(folder, "nuget.config");
        File.WriteAllText(config, File.ReadAllText(config)
            .Replace("protocolVersion=\"3\" allowInsecureConnections=\"true\" />", "protocolVersion=\"3\" allowInsecureConnections=\"true\" minPublishAgeHours=\"72\" />", StringComparison.Ordinal)
            .Replace("</packageSources>", $"</packageSources>\n  <minPublishAgeExceptions>\n    <package pattern=\"{Excepted}\" />\n  </minPublishAgeExceptions>", StringComparison.Ordinal));
    }

    /// <summary>A feed of a minimum publish age (nuget.config's minPublishAgeHours, 72 hours here) has a search list and the
    /// Updates tab hold back a version it published two hours ago, the row's "held back" tag saying when and the feed's age,
    /// and the package chosen offering what the project has, while a package its minPublishAgeExceptions name is offered
    /// that new version at once, as NuGet's own choice of a version reads them.</summary>
    private void Updates_holds_back_a_version_published_within_the_feeds_minimum_publish_age_saying_why_and_offers_an_excepted_packages(ref MainWindow? shared)
    {
        const string Young = "Passenger.Young";
        const string Excepted = "Passenger.Excepted";
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        const string YoungHeld = "1.1.0 was published 2 hours ago, within stand-in's minimum publish age of 72 hours";

        // Searched for, each is listed at the newest version it may be given, the young one's 1.1.0 held back saying why.
        nuget.Query = "Passenger.";
        Task searched = nuget.RefreshAsync();
        Ui.Landed(() => searched.IsCompleted && nuget.Rows.Any(r => r.Id == Young), $"the search of the feed: {nuget.Status}");
        string Listed(string id) => nuget.Rows.Single(r => r.Id == id) is var row ? $"{row.Version} ({row.HeldBack?.English ?? "nothing held back"})" : string.Empty;
        Assert.Equal(($"1.0.0 ({YoungHeld})", "1.1.0 (nothing held back)"), (Listed(Young), Listed(Excepted)));
        nuget.Query = string.Empty;
        Ui.Settle();

        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().SingleOrDefault(b => Equals(b.Content, "Updates"))
            ?? throw new Xunit.Sdk.XunitException("NuGet has no Updates tab"));
        Ui.Landed(() => nuget.CanUpdateAll || nuget.Status.StartsWith("No updates", StringComparison.Ordinal), $"the check for updates: {nuget.Status}");
        string Said(PackageRow row) => $"{row.Id} {row.Version} -> {row.MovesTo ?? "none"} ({row.HeldBack?.English ?? "nothing held back"})";
        Assert.Equal([$"{Excepted} 1.0.0 -> 1.1.0 (nothing held back)",
            $"{Young} 1.0.0 -> none ({YoungHeld})"], nuget.Rows.Select(Said));
        Assert.True(nuget.Status == "1 update available", $"With {Young} 1.1.0 too new and {Excepted} excepted, the Updates tab says \"{nuget.Status}\"");

        PackageRow young = nuget.Rows.Single(r => r.Id == Young);
        Border? held = Tag(Ui.Row(nuget.PackageList, young), "held back");
        Assert.True(held is { IsVisible: true } && ToolTip.GetTip(held) as string == young.HeldBack?.Shown,
            $"{Young}'s row is {(held?.IsVisible == true ? $"tagged held back, telling \"{ToolTip.GetTip(held)}\"" : "not tagged held back")}");
        ChoosePackage(nuget, young);
        Assert.True(nuget.ChosenVersion == "1.0.0", $"{Young} chosen picks {nuget.ChosenVersion}, not the 1.0.0 it has, 1.1.0 being too new for the feed");
    }

    /// <summary>The solution's row offers Manage NuGet Packages for Solution, which a project's row does not: it shows the
    /// NuGet window over every project, a project it was narrowed to let go. A project's Manage NuGet Packages shows that
    /// project's alone, whatever the window was left on.</summary>
    private void The_solution_rows_menu_manages_the_solutions_packages_across_every_project()
    {
        const string Other = "Passenger.Other";
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.1.0\" /></ItemGroup>");
        Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Other}\" Version=\"1.0.0\" /></ItemGroup>");
        File.WriteAllText(Path.Combine(folder, "Shop.slnx"), "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"Lib/Lib.csproj\" />\n</Solution>\n");
        MainWindow window = Ui.OpenFolder(Path.Combine(folder, "Shop.slnx"), languageServer: false);
        try
        {
            ExplorerNode solution = window.ExplorerView.Tree.Rows.First(r => r.Kind == NodeKind.Solution);
            ExplorerNode project = window.ExplorerView.Tree.Rows.First(r => r.Kind == NodeKind.Project && r.Name == "Lib");
            Ui.RightClick(Ui.Row(window.ExplorerView, project));
            string[] offered = [.. window.ExplorerView.OpenMenu!.Items.OfType<MenuItem>().Select(i => i.Header).OfType<string>()];
            window.ExplorerView.OpenMenu.Close();
            Assert.Contains("Manage NuGet Packages", offered);
            Assert.DoesNotContain("Manage NuGet Packages for Solution", offered);
            Ui.ChooseFromRowMenu(window, solution, "Manage NuGet Packages for Solution");
            NuGetView nuget = window.NuGet;
            Assert.True(nuget.IsShown, "Manage NuGet Packages for Solution left the NuGet window hidden");
            Assert.Equal([Other, Id], nuget.Rows.Select(r => r.Id));
            nuget.UsedBy = Named(window, "Lib").Path;
            Ui.Settle();
            Assert.Equal([Id], nuget.Rows.Select(r => r.Id));
            Ui.ChooseFromRowMenu(window, solution, "Manage NuGet Packages for Solution");
            Assert.True(nuget.UsedBy is null && nuget.Rows.Select(r => r.Id).SequenceEqual([Other, Id]),
                $"The solution's packages are [{string.Join(", ", nuget.Rows.Select(r => r.Id))}], narrowed to {nuget.UsedBy}, rather than every project's");

            nuget.UsedBy = Named(window, "App").Path;
            nuget.Query = Other;
            ShowTab(nuget, "Updates");
            Ui.ChooseFromRowMenu(window, project, ActionTitles.ManageNuGet.Shown);
            Ui.WaitFor(() => nuget.Rows.Select(r => r.Id).SequenceEqual([Id]), () => $"Lib's packages: [{string.Join(", ", nuget.Rows.Select(r => r.Id))}]");
            Assert.True(!nuget.ShowsUpdates && nuget.UsedBy == Named(window, "Lib").Path && nuget.Query.Length == 0,
                $"Lib's packages are listed {(nuget.ShowsUpdates ? "in Updates" : "in Packages")}, for {nuget.UsedBy}, searched for \"{nuget.Query}\"");
        }
        finally
        {
            window.Close();
        }
    }

    private string SetupSortAndFilter()
    {
        const string Charts = "Passenger.Charts";
        const string Other = "Passenger.Other";
        Project("Lib", Restorable, $"<ItemGroup><PackageReference Include=\"{Charts}\" Version=\"1.0.0\" /></ItemGroup>");
        return Project("App", Restorable,
            $"<ItemGroup><PackageReference Include=\"{Other}\" Version=\"1.0.0\" /><ProjectReference Include=\"../Lib/Lib.csproj\" /></ItemGroup>");
    }

    private void The_package_list_sorts_and_filters_and_lists_transitive_packages_with_what_brings_them_in(ref MainWindow? shared)
    {
        const string Charts = "Passenger.Charts";
        const string Other = "Passenger.Other";
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        string libPath = Named(window, "Lib").Path;
        string appPath = Named(window, "App").Path;
        Assert.Equal([Charts, Other], nuget.Rows.Select(r => r.Id));
        int asked = feed.Requests.Count;

        Ui.Click(nuget.Filters.Button);
        Ui.Choose(nuget.Filters.OpenMenu, "Referenced and Transitive Packages");
        Assert.Equal([Charts, Other, Id], nuget.Rows.Select(r => r.Id));
        PackageRow brought = nuget.Rows.Single(r => r.Id == Id);
        Assert.True(brought.IsTransitive, $"{Id} was listed as referenced, though only Passenger.Charts brings it in");
        Assert.Equal(["Passenger.Charts"], Assert.Single(brought.Transitive[libPath]).BroughtBy);
        Assert.Equal(["Lib"], Assert.Single(brought.Transitive[appPath]).BroughtBy);
        Assert.Equal("1.0.0", brought.Transitive[appPath][0].Version);
        Assert.True(brought.IsVulnerable, $"The transitive {Id} 1.0.0 was not audited: {nuget.Status}");
        Assert.True(nuget.Filters.Button.IsChecked == true, "The Sort and Filter button does not show the list narrowed");
        Assert.Contains("1 transitive", nuget.Status, StringComparison.Ordinal);

        Ui.Click(nuget.Filters.Button);
        Ui.Choose(nuget.Filters.OpenMenu, "Vulnerable Only");
        Assert.True(nuget.Rows.Select(r => r.Id).SequenceEqual([Charts, Id]),
            $"Vulnerable Only lists [{string.Join(", ", nuget.Rows.Select(r => r.Id))}], not {Charts}, marked for the vulnerable {Id} it brings in, beside {Id}");
        Assert.Contains("2 of 3 shown: vulnerable", nuget.Status, StringComparison.Ordinal);
        Ui.Click(nuget.Filters.Button);
        Ui.Choose(nuget.Filters.OpenMenu, "Vulnerable Only");
        Ui.Click(nuget.Filters.Button);
        Ui.Choose(nuget.Filters.OpenMenu, "Used By", "App");
        Assert.Equal([Charts, Other, Id], nuget.Rows.Select(r => r.Id));
        Ui.Click(nuget.Filters.Button);
        Ui.Choose(nuget.Filters.OpenMenu, "Sort by Name, Z to A");
        Assert.Equal([Id, Other, Charts], nuget.Rows.Select(r => r.Id));
        Ui.Click(nuget.Filters.Button);
        Ui.Choose(nuget.Filters.OpenMenu, "Transitive Packages Only");
        Assert.Equal([Id], nuget.Rows.Select(r => r.Id));
        Ui.Click(nuget.Filters.Button);
        Ui.Choose(nuget.Filters.OpenMenu, "Referenced Packages");
        Assert.Equal([Other], nuget.Rows.Select(r => r.Id));
        Assert.Contains("used by App", nuget.Status, StringComparison.Ordinal);
        Assert.DoesNotContain(feed.Requests.Skip(asked), r => r.Path.StartsWith("/query", StringComparison.Ordinal) || r.Path.StartsWith("/vulnerabilities", StringComparison.Ordinal));

        Ui.Click(nuget.Filters.Button);
        Ui.Choose(nuget.Filters.OpenMenu, "Clear Filters");
        Assert.Equal([Charts, Other], nuget.Rows.Select(r => r.Id));
        Assert.False(nuget.Filters.Button.IsChecked == true, "Clear Filters left the Sort and Filter button pressed");
    }

    /// <summary>A package icon in the Packages list, the Updates list, and the details. An installed package is read from the
    /// package cache and sends no request. A found package is asked once of the feed that listed it, at its <c>icon</c> path in
    /// the flat container, and the list is shown before the feed answers. No icon, a non-picture, or an oversized picture is
    /// drawn as the generic icon.</summary>
    private void A_packages_own_icon_is_drawn_from_the_cache_when_installed_else_from_its_feed_and_the_generic_icon_stays_otherwise()
    {
        const string Installed = "Passenger.Pictured";
        const string Found = "Passenger.Pictured.Found";
        const string Plain = "Passenger.Pictured.Plain";
        const string Broken = "Passenger.Pictured.Broken";
        const string Vast = "Passenger.Pictured.Vast";
        const string Fifth = "Passenger.Pictured.Fifth";
        Avalonia.Media.Color ofInstalled = Avalonia.Media.Color.FromRgb(200, 30, 120);
        Avalonia.Media.Color ofFound = Avalonia.Media.Color.FromRgb(20, 140, 220);
        Avalonia.Media.Color ofVast = Avalonia.Media.Color.FromRgb(240, 200, 10);
        feed.Add(Installed, "1.0.0", TestPictures.Png(64, 64, ofInstalled.R, ofInstalled.G, ofInstalled.B));
        feed.Add(Installed, "1.1.0", TestPictures.Png(64, 64, ofInstalled.R, ofInstalled.G, ofInstalled.B));
        feed.Add(Found, "1.0.0", TestPictures.Png(64, 64, ofFound.R, ofFound.G, ofFound.B));
        feed.Add(Plain, "1.0.0");
        // A PNG's signature, then nothing a decoder can read.
        feed.Add(Broken, "1.0.0", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, .. "no picture"u8]);
        feed.Add(Vast, "1.0.0", TestPictures.Png(4096, 8, ofVast.R, ofVast.G, ofVast.B));
        feed.Add(Fifth, "1.0.0", TestPictures.Png(64, 64, ofFound.R, ofFound.G, ofFound.B));
        string project = Project("Lib", Restorable, $"<ItemGroup><PackageReference Include=\"{Installed}\" Version=\"1.0.0\" /></ItemGroup>");
        static bool IsIcon(string path) => path.EndsWith("/icon", StringComparison.Ordinal);

        // The package is not restored, so the cache has no icon. The list is read again after the restore.
        MainWindow window = Open();
        NuGetView nuget = window.NuGet;
        Assert.Equal([Installed], nuget.Rows.Select(r => r.Id));
        Assert.True(IconOf(window, nuget, Installed) != ofInstalled, $"{Installed} is not restored, yet its row draws its own icon");
        Restore.Run(Passenger.Core.PathNames.Canonical(project));
        Assert.True(File.Exists(Path.Combine(folder, "packages", "passenger.pictured", "1.0.0", "icon.png")), "The restore left no icon in the folder's package cache");
        Task restored = nuget.RefreshAsync();
        Ui.Landed(() => restored.IsCompleted, $"the packages listed again after the restore: {nuget.Status}");
        Ui.WaitFor(() => IconOf(window, nuget, Installed) == ofInstalled,
            () => $"the installed {Installed}'s row to draw its own icon from the package cache: its icon's centre is {IconOf(window, nuget, Installed)}, the icon {ofInstalled}");
        ChoosePackage(nuget, Installed);
        Control detailed = nuget.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == "PackageIcon")
            ?? throw new Xunit.Sdk.XunitException($"The details of {Installed} show no icon of the package");
        Ui.WaitFor(() => Ui.Pixel(window, Ui.Centre(detailed, window)) == ofInstalled, $"the details of {Installed} to draw its own icon");
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().SingleOrDefault(b => Equals(b.Content, "Updates"))
            ?? throw new Xunit.Sdk.XunitException("NuGet has no Updates tab"));
        Assert.Equal([Installed], nuget.Rows.Select(r => r.Id));
        Ui.WaitFor(() => IconOf(window, nuget, Installed) == ofInstalled, $"the Updates tab's row of {Installed} to draw its own icon");
        Assert.DoesNotContain(feed.Requests, r => IsIcon(r.Path));

        // The list is shown while the feed still holds every icon.
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().Single(b => Equals(b.Content, "Packages")));
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        feed.HoldIcons(answer.Task);
        nuget.Query = "pictured";
        Task searched = nuget.RefreshAsync();
        try
        {
            Ui.PumpUntil(() => searched.IsCompleted && feed.Requests.Count(r => IsIcon(r.Path)) >= PackageIcons.AtOnce,
                $"the search to list its packages and ask the feed for {PackageIcons.AtOnce} icons: {nuget.Status}, asked [{string.Join(", ", feed.Requests.Where(r => IsIcon(r.Path)).Select(r => r.Path))}]");
            Assert.Equal([Installed, Broken, Fifth, Found, Plain, Vast], nuget.Rows.Select(r => r.Id).Order(StringComparer.Ordinal));
            Assert.NotEqual(ofFound, IconOf(window, nuget, Found));
        }
        finally
        {
            answer.SetResult();
        }
        Ui.WaitFor(() => IconOf(window, nuget, Found) == ofFound,
            () => $"the found {Found}'s row to draw the icon its feed gave: its icon's centre is {IconOf(window, nuget, Found)}, the icon {ofFound}");
        Assert.Equal(ofInstalled, IconOf(window, nuget, Installed));

        // The installed package is chosen after the rows are drawn again, so no compared row is chosen or under the pointer.
        Ui.Settle();
        ChoosePackage(nuget, Installed);
        Avalonia.Media.Color generic = IconOf(window, nuget, Plain);
        Assert.True(generic != ofInstalled && generic != ofFound, $"{Plain}, which has no icon, draws a package's icon: {generic}");
        Assert.True(IconOf(window, nuget, Broken) == generic, $"{Broken}'s icon is no picture, yet its row draws {IconOf(window, nuget, Broken)} where the generic icon is {generic}");
        Assert.True(IconOf(window, nuget, Vast) == generic, $"{Vast}'s picture is 4096 wide, yet its row draws {IconOf(window, nuget, Vast)} where the generic icon is {generic}");

        // Each icon is asked once from the feed's flat container. The installed package is not asked, and a new list asks for nothing more.
        string[] asked = [.. feed.Requests.Select(r => r.Path).Where(IsIcon).Order(StringComparer.Ordinal)];
        Assert.Equal(["/flat/passenger.pictured.broken/1.0.0/icon", "/flat/passenger.pictured.fifth/1.0.0/icon", "/flat/passenger.pictured.found/1.0.0/icon",
            "/flat/passenger.pictured.plain/1.0.0/icon", "/flat/passenger.pictured.vast/1.0.0/icon"], asked);
        Assert.True(feed.MostIconsHeldAtOnce == PackageIcons.AtOnce, $"Five listed packages asked the feed for {feed.MostIconsHeldAtOnce} icons at once, where {PackageIcons.AtOnce} are the most");
        Task again = nuget.RefreshAsync();
        Ui.Landed(() => again.IsCompleted && nuget.Rows.Count == 6, $"the search made again: {nuget.Status}");
        Ui.WaitFor(() => IconOf(window, nuget, Found) == ofFound, $"{Found}'s icon to be drawn again in the list made again");
        Assert.Equal(asked, feed.Requests.Select(r => r.Path).Where(IsIcon).Order(StringComparer.Ordinal));
        window.Close();
    }

    /// <summary>A list is scrolled between its ends, and each row is shown again. When every icon is stored, or known to be missing,
    /// the window thread allocates no more for rows that draw their own pictures than for rows that draw the shared package icon.
    /// A row that is never shown does not ask the feed.</summary>
    private void Scrolling_packages_that_draw_their_own_icons_allocates_no_more_than_packages_with_none()
    {
        const int Each = 40;
        for (int i = 0; i < Each; i++)
        {
            feed.Add($"Passenger.Scrolled.Pictured.N{i:00}", "1.0.0", TestPictures.Png(64, 64, (byte)(40 + (i * 5)), 90, 200));
            feed.Add($"Passenger.Scrolled.Plain.N{i:00}", "1.0.0");
        }
        Project("Lib", Restorable, string.Empty);
        MainWindow window = Open();
        NuGetView nuget = window.NuGet;
        long Scrolled(string query)
        {
            nuget.Query = query;
            Task searched = nuget.RefreshAsync();
            Ui.Landed(() => searched.IsCompleted && nuget.Rows.Count == Each, $"the {Each} packages of {query}: {nuget.Status}");
            long least = long.MaxValue;
            for (int i = 0; i < 6; i++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                nuget.PackageList.ScrollIntoView(nuget.Rows[^1]);
                Ui.Settle();
                nuget.PackageList.ScrollIntoView(nuget.Rows[0]);
                Ui.Settle();
                // The first pass shows the rows and asks for their icons.
                least = i == 0 ? least : Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
            }
            return least;
        }

        long plain = Scrolled("scrolled.plain");
        Avalonia.Media.Color generic = IconOf(window, nuget, nuget.Rows[1].Id);
        long pictured = Scrolled("scrolled.pictured");
        Assert.True(IconOf(window, nuget, nuget.Rows[1].Id) != generic, "The scrolled packages with icons of their own draw the icon every package has, so nothing was compared");
        int asked = feed.Requests.Count(r => r.Path.EndsWith("/icon", StringComparison.Ordinal) && r.Path.Contains(".pictured.", StringComparison.Ordinal));
        Assert.True(asked is > 0 and < Each, $"A list of {Each} packages scrolled between its ends asked the feed for {asked} icons: only the rows shown ask");
        // The same scroll varies by a few hundred bytes between runs, so 100 bytes a row are allowed.
        Assert.True(pictured <= plain + (100 * Each), $"Scrolling {Each} packages that draw their own icons allocated {pictured} bytes on the window's thread, "
            + $"where {Each} that draw the icon every package has allocated {plain}: an icon here costs its row something each time it is shown");
        window.Close();
    }

    /// <summary>The colour at the centre of a listed package's icon, from the window's last draw. The row is found without waiting
    /// for the IDE to go quiet, so the read can see a list whose icons the feed still holds.</summary>
    private static Avalonia.Media.Color IconOf(MainWindow window, NuGetView nuget, string id)
    {
        PackageRow row = nuget.Rows.FirstOrDefault(r => r.Id == id) ?? throw new Xunit.Sdk.XunitException($"NuGet lists no {id}: [{string.Join(", ", nuget.Rows.Select(r => r.Id))}]");
        Control shown = nuget.PackageList.ContainerFromItem(row) ?? throw new Xunit.Sdk.XunitException($"The list shows no row of {id}");
        RowIcon icon = shown.GetVisualDescendants().OfType<RowIcon>().FirstOrDefault() ?? throw new Xunit.Sdk.XunitException($"The row of {id} has no icon");
        return Ui.Pixel(window, Ui.Centre(icon, window));
    }

    private string SetupExplorerDeps()
    {
        const string Charts = "Passenger.Charts";
        const string Drawing = "Passenger.Drawing";
        feed.Add(Drawing, "1.0.0", (Id, "1.0.0"));
        feed.Add(Charts, "1.0.0", (Drawing, "1.0.0"), (Id, "1.0.0"));
        string references = $"<ItemGroup><PackageReference Include=\"{Charts}\" Version=\"1.0.0\" /><PackageReference Include=\"{Id}\" Version=\"1.1.0\" /></ItemGroup>";
        return Project("Lib", Restorable, references);
    }

    /// <summary>The Explorer's Dependencies of a project, read from its restore with no restore of their own: a package opens
    /// to the packages it brings, by the versions resolved, those in turn, one reached twice shown each time, one resolved
    /// newer than its package asks saying what was asked; and a restore written later, by whatever ran it, shows anew in
    /// the rows open, which stay open.</summary>
    private void A_package_under_the_explorers_dependencies_opens_to_the_packages_it_brings_as_its_restore_resolved_them(string project, ref MainWindow? shared)
    {
        const string Charts = "Passenger.Charts";
        const string Drawing = "Passenger.Drawing";
        File.WriteAllText(Path.Combine(folder, "Shop.slnx"), "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"Lib/Lib.csproj\" />\n</Solution>\n");
        int restoring = feed.Requests.Count;
        MainWindow window = OpenOrSwitch(ref shared, Path.Combine(folder, "Shop.slnx"), showNuGet: false);
        string owner = Named(window, "Lib").Path;
        ExplorerNode dependencies = window.ExplorerView.Tree.Rows.FirstOrDefault(r => r.Kind == NodeKind.Dependencies && r.Owner == owner)
            ?? OpenedRow(window, window.ExplorerView.Tree.Rows.Single(r => r.Kind == NodeKind.Project && r.Name == "Lib")).Single(r => r.Kind == NodeKind.Dependencies);
        List<ExplorerNode> referenced = OpenedRow(window, dependencies);
        ExplorerNode charts = referenced.Single(r => r.Name == Charts);
        Assert.True(referenced.Single(r => r.Name == Id) is { Detail.English: "1.1.0", HasChildren: false } && charts.HasChildren,
            $"Lib's packages are [{string.Join(", ", referenced.Select(r => $"{r.Name} {r.Detail}{(r.HasChildren ? " >" : "")}"))}], where {Charts} opens to what it brings: {Shown(window, dependencies, owner, Charts)}");
        List<ExplorerNode> brought = OpenedRow(window, charts);
        Assert.Equal([(Drawing, "1.0.0", true), (Id, "1.1.0 · asked ≥ 1.0.0", false)], brought.Select(r => (r.Name, r.Detail?.English, r.HasChildren)));
        Assert.Equal($"{Charts} asks for 1.0.0 or later; the restore resolved 1.1.0", brought[1].Tip?.English);
        ExplorerNode again = Assert.Single(OpenedRow(window, brought[0]));
        Assert.True(again is { Name: Id, Detail.English: "1.1.0 · asked ≥ 1.0.0" }, $"{Drawing} brings {again.Name} {again.Detail}, where it brings {Id} as {Charts} does");
        Assert.Equal(restoring, feed.Requests.Count);
        Assert.Equal([], charts.Through);
        Assert.Equal([Charts, Drawing], again.Through);

        // One another package brings is changed there, but shown.
        Ui.ClickRow(window, again);
        foreach (string id in (string[])[AppActions.UpdatePackage, EditorActions.Delete])
        {
            Assert.Equal(Refusals.PackageBroughtThrough(Id, $"{Charts} → {Drawing}").Shown, window.Actions.WhyNot(id, window.Actions.Context())?.Shown);
        }
        Ui.ChooseFromRowMenu(window, again, ActionTitles.ShowInNuGet.Shown);
        Ui.WaitFor(() => window.NuGet.Selected?.Id == Id, () => $"{Id} chosen in the NuGet window, which has {window.NuGet.Selected?.Id ?? "none"}");
        Assert.Equal(owner, window.NuGet.UsedBy);

        File.WriteAllText(project, File.ReadAllText(project).Replace("1.1.0", "1.0.1", StringComparison.Ordinal));
        Restore.Run(Passenger.Core.PathNames.Canonical(project));
        Ui.WaitFor(() => window.ExplorerView.Tree.Rows.Count(r => r.Name == Id && r.Detail?.English == "1.0.1 · asked ≥ 1.0.0") == 2,
            () => $"the open rows to show the restore written since: [{string.Join(", ", window.ExplorerView.Tree.Rows.Select(r => $"{r.Name} {r.Detail}"))}]");
        Assert.True(window.ExplorerView.Tree.Rows.Where(r => r.Name is Charts or Drawing).All(r => r.IsExpanded),
            $"Reading the restore again closed {Charts} or {Drawing}");

        // Its own menu moves a package the project references to its newest version, and takes it out once asked.
        ExplorerNode Own() => window.ExplorerView.Tree.Rows.Single(r => r.Kind == NodeKind.Package && r.Name == Id && r.Through.Count == 0 && r.Owner == owner);
        Ui.ChooseFromRowMenu(window, Own(), ActionTitles.UpdatePackage.Shown);
        Ui.WaitFor(() => File.ReadAllText(project).Contains($"\"{Id}\" Version=\"1.1.0\"", StringComparison.Ordinal) && !window.NuGet.IsBusy,
            () => $"{Id} moved to 1.1.0 ({window.Status}): {File.ReadAllText(project)}", Restore.Limit);
        window.Confirm = (_, _, _) => Task.FromResult(true);
        Ui.WaitFor(() => window.ExplorerView.Tree.Rows.Count(r => r.Kind == NodeKind.Package && r.Name == Id && r.Through.Count == 0) == 1, "the package's row after its update");
        Ui.ChooseFromRowMenu(window, Own(), ActionTitles.RemoveRow.Shown);
        Ui.WaitFor(() => !File.ReadAllText(project).Contains($"\"{Id}\"", StringComparison.Ordinal), () => $"{Id} taken out ({window.Status}): {File.ReadAllText(project)}", Restore.Limit);
        Assert.Contains(Charts, File.ReadAllText(project), StringComparison.Ordinal);
    }

    /// <summary>What the Explorer shows of a project's Dependencies a test opened, for a failure's words: whether its rows are
    /// still the tree's, how a package's row stands there now, whether the tree read the project's restore, and the IDE's errors.</summary>
    private static string Shown(MainWindow window, ExplorerNode dependencies, string owner, string package)
    {
        IReadOnlyList<ExplorerNode> rows = window.ExplorerView.Tree.Rows;
        ExplorerNode? now = rows.FirstOrDefault(r => r.Kind == NodeKind.Package && r.Name == package && r.Owner == owner);
        return $"the tree {(rows.Contains(dependencies) ? "still shows" : "no longer shows")} the Dependencies row opened, its {package} row now "
            + $"{(now is null ? "not shown" : now.HasChildren ? "opening to what it brings" : "opening to nothing")}, the project's restore "
            + $"{(window.ExplorerView.Tree.RestoresShown.Contains(owner) ? "read" : "never read")}, IDE errors [{string.Join("; ", IdeErrors.Errors.Select(e => e.Message))}]";
    }

    /// <summary>An Explorer row opened as a person opens it, chosen then Right, and the rows under it.</summary>
    private static List<ExplorerNode> OpenedRow(MainWindow window, ExplorerNode row)
    {
        Ui.ClickRow(window, row);
        Ui.Press(window, "RIGHT");
        Assert.True(row.IsExpanded, $"Right on {row.Name} left it closed");
        return row.Children ?? [];
    }

    /// <summary>A package of the list chosen as a person clicks its row, its versions and projects shown.</summary>
    internal static void ChoosePackage(NuGetView nuget, PackageRow row)
    {
        Ui.Click(Ui.Row(nuget.PackageList, row));
        Ui.Settle();
        Assert.Equal(row.Id, nuget.Selected?.Id);
    }

    private static void ChoosePackage(NuGetView nuget, string id) =>
        ChoosePackage(nuget, nuget.Rows.FirstOrDefault(r => r.Id == id) ?? throw new Xunit.Sdk.XunitException($"NuGet lists no {id}: [{string.Join(", ", nuget.Rows.Select(r => r.Id))}]"));

    private void Update_all_updates_every_project_even_when_search_hides_results_and_one_undo_restores_them(ref MainWindow? shared)
    {
        const string Other = "Passenger.Other";
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"[1.0.0, 2.0.0)\" /></ItemGroup>");
        string app = Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Other}\" Version=\"1.0.0\" /></ItemGroup>");
        string beforeLib = File.ReadAllText(lib);
        string beforeApp = File.ReadAllText(app);
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().SingleOrDefault(b => Equals(b.Content, "Updates"))
            ?? throw new Xunit.Sdk.XunitException("NuGet has no Updates tab"));
        Assert.Equal(2, nuget.Rows.Count);
        nuget.Query = "vulnerable";
        Ui.Settle();
        Assert.Single(nuget.Rows);
        Ui.Click(nuget.GetLogicalDescendants().OfType<Button>().SingleOrDefault(b => Equals(b.Content, "Update All"))
            ?? throw new Xunit.Sdk.XunitException("Updates has no Update All button"));
        Ui.Landed(() => !nuget.IsBusy && nuget.Rows.Count == 0, $"all packages updated: {nuget.Status}\n{nuget.Log}");
        Ui.WaitFor(() => nuget.ListSays == "Every package is up to date",
            () => $"The Updates tab's list says \"{nuget.ListSays}\" beside \"{nuget.Status}\" once Update All left every package at its newest");
        Assert.True(File.ReadAllText(lib).Contains("Version=\"[1.1.0, 2.0.0)\"", StringComparison.Ordinal), $"Lib was not updated within its range: {nuget.Status}\n{nuget.Log}");
        Assert.Contains("1.2.0", File.ReadAllText(app), StringComparison.Ordinal);
        MigrationsTests.UndoFromExplorer(window, lib);
        Assert.Equal(beforeLib, File.ReadAllText(lib));
        Assert.Equal(beforeApp, File.ReadAllText(app));
    }

    /// <summary>Update in All Projects, from a package's row menu in the Packages tab: the version picked put in Lib and
    /// App, which reference older ones, Tools, which has it, and Lib's other package left as they were, one Undo taking
    /// both back; its button then greyed, saying every project has it.</summary>
    private void Update_in_all_projects_moves_one_package_in_every_project_referencing_an_older_version_and_one_undo_restores_them(ref MainWindow? shared)
    {
        const string Other = "Passenger.Other";
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.0\" /><PackageReference Include=\"{Other}\" Version=\"1.0.0\" /></ItemGroup>");
        string app = Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.1\" /></ItemGroup>");
        string tools = Project("Tools", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.1.0\" /></ItemGroup>");
        (string Lib, string App, string Tools) before = (File.ReadAllText(lib), File.ReadAllText(app), File.ReadAllText(tools));
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        ChoosePackage(nuget, Id);
        Choose(nuget, "1.1.0");
        Button everywhere = nuget.GetLogicalDescendants().OfType<Button>().SingleOrDefault(b => Equals(b.Content, "Update in All Projects"))
            ?? throw new Xunit.Sdk.XunitException($"{Id}'s details have no Update in All Projects");
        Assert.True(everywhere.IsEnabled && Equals(ToolTip.GetTip(everywhere), $"Moves {Id} to 1.1.0 in App and Lib, as one step of Undo; Tools has it or a newer version"),
            $"Update in All Projects is {(everywhere.IsEnabled ? "enabled" : "greyed")}, saying {ToolTip.GetTip(everywhere)}");
        Ui.RightClick(Ui.Row(nuget.PackageList, nuget.Selected!));
        ContextMenu menu = nuget.PackageList.ContextMenu ?? throw new Xunit.Sdk.XunitException($"{Id}'s row has no menu");
        Ui.WaitFor(() => menu.IsOpen, $"{Id}'s row menu to open");
        Ui.Choose(menu, "Update in All Projects");
        Ui.Landed(() => !nuget.IsBusy && nuget.Status.StartsWith("Updated", StringComparison.Ordinal), $"the update in every project: {nuget.Status}\n{nuget.Log}");
        Assert.True(nuget.Status == "Updated 2 package references" && File.ReadAllText(lib).Contains($"\"{Id}\" Version=\"1.1.0\"", StringComparison.Ordinal)
            && File.ReadAllText(app).Contains($"\"{Id}\" Version=\"1.1.0\"", StringComparison.Ordinal),
            $"Update in All Projects left Lib and App as\n{File.ReadAllText(lib)}\n{File.ReadAllText(app)}\nsaying {nuget.Status}\n{nuget.Log}");
        Assert.True(File.ReadAllText(lib).Contains($"\"{Other}\" Version=\"1.0.0\"", StringComparison.Ordinal) && File.ReadAllText(tools) == before.Tools,
            $"Update in All Projects moved more than {Id} where it was older:\n{File.ReadAllText(lib)}\n{File.ReadAllText(tools)}");
        ChoosePackage(nuget, Id);
        Choose(nuget, "1.1.0");
        everywhere = nuget.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, "Update in All Projects"));
        Assert.True(!everywhere.IsEnabled && Equals(ToolTip.GetTip(everywhere), Refusals.UpdatedEverywhere(Id, "1.1.0").Shown),
            $"Update in All Projects with every project at 1.1.0 is {(everywhere.IsEnabled ? "enabled" : "greyed")}, saying {ToolTip.GetTip(everywhere)}");
        MigrationsTests.UndoFromExplorer(window, lib);
        Assert.Equal((before.Lib, before.App, before.Tools), (File.ReadAllText(lib), File.ReadAllText(app), File.ReadAllText(tools)));
    }

    /// <summary>Update Selected in the Updates tab: two of its three updates chosen by a click and a Shift-click, each moved
    /// in every project referencing it, the third left in both, one Undo taking both projects back.</summary>
    private void Update_selected_moves_the_updates_chosen_alone_in_every_project_and_one_undo_restores_them(ref MainWindow? shared)
    {
        const string Other = "Passenger.Other";
        const string Third = "Passenger.Third";
        Project("Lib", TestProjects.Framework,
            $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.1\" /><PackageReference Include=\"{Other}\" Version=\"1.0.0\" /><PackageReference Include=\"{Third}\" Version=\"1.0.0\" /></ItemGroup>");
        string app = Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.1\" /><PackageReference Include=\"{Other}\" Version=\"1.0.0\" /></ItemGroup>");
        (string Lib, string App) before = (File.ReadAllText(lib), File.ReadAllText(app));
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().Single(b => Equals(b.Content, "Updates")));
        Assert.Equal([Other, Third, Id], nuget.Rows.Select(r => r.Id));
        Ui.Click(Ui.Row(nuget.PackageList, nuget.Rows[0]));
        Ui.Click(Ui.Row(nuget.PackageList, nuget.Rows[1]), modifiers: Avalonia.Input.RawInputModifiers.Shift);
        Assert.Equal([Other, Third], nuget.ChosenUpdates.Select(r => r.Id));
        Button selected = nuget.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, "Update Selected"));
        Assert.True(selected.IsEnabled && Equals(ToolTip.GetTip(selected), $"Update {Other} and {Third} across their projects, as one step of Undo"),
            $"Update Selected is {(selected.IsEnabled ? "enabled" : "greyed")}, saying {ToolTip.GetTip(selected)}");
        Ui.Click(selected);
        Ui.Landed(() => !nuget.IsBusy && nuget.Rows.Select(r => r.Id).SequenceEqual([Id]), $"the updates chosen made: {nuget.Status}\n{nuget.Log}");
        string libNow = File.ReadAllText(lib);
        string appNow = File.ReadAllText(app);
        Assert.True(nuget.Status == "Updated 3 package references" && libNow.Contains($"\"{Other}\" Version=\"1.2.0\"", StringComparison.Ordinal)
            && libNow.Contains($"\"{Third}\" Version=\"1.5.0\"", StringComparison.Ordinal) && appNow.Contains($"\"{Other}\" Version=\"1.2.0\"", StringComparison.Ordinal),
            $"Update Selected left Lib and App as\n{libNow}\n{appNow}\nsaying {nuget.Status}\n{nuget.Log}");
        Assert.True(libNow.Contains($"\"{Id}\" Version=\"1.0.1\"", StringComparison.Ordinal) && appNow.Contains($"\"{Id}\" Version=\"1.0.1\"", StringComparison.Ordinal),
            $"Update Selected moved {Id}, which was not chosen:\n{libNow}\n{appNow}");
        MigrationsTests.UndoFromExplorer(window, lib);
        Assert.Equal((before.Lib, before.App), (File.ReadAllText(lib), File.ReadAllText(app)));
    }

    /// <summary>With Prerelease off, a project's prerelease is offered the newest stable version above it, else its newest
    /// prerelease, by Update All, its line, the versions to pick from and Update in All Projects; a project with a stable
    /// version of the same package stays on it until the person picks a prerelease for it; a package of prereleases alone
    /// already at its newest says nothing, and one the feed has no version of still leaves the check incomplete.</summary>
    private void A_project_with_a_prerelease_of_a_package_is_offered_its_newer_versions_with_prerelease_off(ref MainWindow? shared)
    {
        const string Early = "Passenger.Early";
        const string Gone = "Passenger.Gone";
        const string Mixed = "Passenger.Mixed.Extensions.DependencyInjection.Abstractions";
        const string Newest = "Passenger.Newest";
        const string Released = "Passenger.Released";
        const string Steady = "Passenger.Steady";
        foreach ((string id, string[] versions) in (ReadOnlySpan<(string, string[])>)[(Early, ["1.0.0-beta.1", "1.0.0-beta.2"]), (Mixed, ["1.0.0", "1.1.0-beta.1", "1.1.0-beta.2"]),
            (Newest, ["1.0.0-beta.2", "1.0.0-beta.3"]), (Released, ["1.0.0-rc.1", "1.0.0", "1.1.0-beta.1"]), (Steady, ["1.0.0", "2.0.0-beta.1"])])
        {
            foreach (string version in versions)
            {
                feed.Add(id, version);
            }
        }
        static string Items(params (string Id, string Version)[] packages) =>
            $"<ItemGroup>{string.Concat(packages.Select(p => $"<PackageReference Include=\"{p.Id}\" Version=\"{p.Version}\" />"))}</ItemGroup>";
        Project("Lib", Restorable, Items((Early, "1.0.0-beta.1"), (Mixed, "1.1.0-beta.1"), (Newest, "1.0.0-beta.3"), (Released, "1.0.0-rc.1")));
        string app = Project("App", Restorable, Items((Mixed, "1.0.0"), (Steady, "1.0.0")));
        Project("Tool", Restorable, Items((Gone, "1.0.0-beta.1")));
        Project("Kit", Restorable, Items((Gone, "1.0.0-beta.2")));
        (string Lib, string App) before = (File.ReadAllText(lib), File.ReadAllText(app));
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        ShowTab(nuget, ToolWindowWords.UpdatesTab.English);
        Ui.WaitFor(() => nuget.CanUpdateAll, () => $"the Updates tab's check: [{string.Join(", ", nuget.Rows.Select(r => r.Id))}] {nuget.Status}");
        Assert.Equal([$"{Early} Lib 1.0.0-beta.2", $"{Mixed} Lib 1.1.0-beta.2", $"{Released} Lib 1.0.0"],
            nuget.Rows.Select(r => $"{r.Id} {string.Join(", ", r.Moves.Select(m => $"{Path.GetFileNameWithoutExtension(m.Key)} {m.Value}"))}"));
        Words incomplete = ToolWindowWords.CheckIncomplete(ToolWindowWords.NoVersionsFrom(Words.Verbatim(Gone), Words.Verbatim(nuget.Feed.Name)));
        Assert.Equal(Clauses.Then(ToolWindowWords.UpdatesFound(3), incomplete).Shown, nuget.Status);
        TextBlock shown = VersionsLabel(nuget, Mixed);
        Assert.True(shown.Text!.Contains("1.0.0", StringComparison.Ordinal) && shown.Text.Contains("1.1.0-beta.1", StringComparison.Ordinal),
            $"{Mixed}'s row in Updates shows {shown.Text}, not both projects' versions");
        double wide = window.Width;
        window.Width = MainWindow.SmallestWidth;
        Ui.Settle();
        Assert.True(TrimmedTip.IsCutShort(VersionsLabel(nuget, Mixed)), $"At {window.Width} wide {Mixed}'s versions stand whole, its name alone giving way to them");
        window.Width = wide;
        Ui.Settle();

        // App, on a stable version, is offered no move to the prerelease Lib's update chose, until the person picks one.
        string update = ToolWindowWords.UpdatePackage.English;
        string remove = ToolWindowWords.RemovePackage.English;
        ChoosePackage(nuget, Mixed);
        Assert.Equal(("1.1.0-beta.2", "1.1.0-beta.2, 1.1.0-beta.1, 1.0.0"), (nuget.ChosenVersion, string.Join(", ", nuget.Versions)));
        Assert.True(Labels(nuget, "Lib").SequenceEqual([update, remove]) && Labels(nuget, "App").SequenceEqual([remove]),
            $"At {nuget.ChosenVersion}, Lib offers [{string.Join(", ", Labels(nuget, "Lib"))}] and App, on 1.0.0, [{string.Join(", ", Labels(nuget, "App"))}]");
        Button everywhere = nuget.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, ToolWindowWords.UpdateInAllProjects.English));
        Words kept = ToolWindowWords.KeptStable(1, Words.Verbatim("App"), ToolWindowWords.Prerelease);
        Assert.True(everywhere.IsEnabled && ToolTip.GetTip(everywhere) is string tip && tip.EndsWith(kept.Shown, StringComparison.Ordinal),
            $"Update in All Projects is {(everywhere.IsEnabled ? "enabled" : "greyed")}, saying {ToolTip.GetTip(everywhere)}, not that App stays on stable versions");
        Choose(nuget, "1.1.0-beta.1");
        Assert.True(Labels(nuget, "App").SequenceEqual([update, remove]), $"With 1.1.0-beta.1 picked, App offers [{string.Join(", ", Labels(nuget, "App"))}]");

        Ui.Click(nuget.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, ToolWindowWords.UpdateAll.English)));
        Ui.Landed(() => !nuget.IsBusy && nuget.Rows.Count == 0, $"Update All: {nuget.Status}\n{nuget.Log}");
        Assert.True(File.ReadAllText(lib) == Moved(before.Lib, ("1.0.0-beta.1", "1.0.0-beta.2"), ("1.1.0-beta.1", "1.1.0-beta.2"), ("1.0.0-rc.1", "1.0.0")) && File.ReadAllText(app) == before.App,
            $"Update All left Lib and App as\n{File.ReadAllText(lib)}\n{File.ReadAllText(app)}\nsaying {nuget.Status}\n{nuget.Log}");

        // Every project at its newest, the Packages tab's row shows each version, and its details choose Lib's prerelease and say why App keeps its own.
        ShowTab(nuget, ToolWindowWords.PackagesTab.English);
        Ui.Settle();
        Assert.Equal(["1.0.0", "1.1.0-beta.2"], VersionsLabel(nuget, Mixed).Text!.Split(PackageRow.Between).Order(StringComparer.Ordinal));
        Assert.Equal("1.0.0", VersionsLabel(nuget, Steady).Text);
        ChoosePackage(nuget, Mixed);
        everywhere = nuget.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, ToolWindowWords.UpdateInAllProjects.English));
        Assert.True(nuget.ChosenVersion == "1.1.0-beta.2" && Labels(nuget, "Lib").SequenceEqual([remove]) && Labels(nuget, "App").SequenceEqual([remove])
            && !everywhere.IsEnabled && Equals(ToolTip.GetTip(everywhere), kept.Shown),
            $"{Mixed} at its newest in both chooses {nuget.ChosenVersion}, Lib offering [{string.Join(", ", Labels(nuget, "Lib"))}], App [{string.Join(", ", Labels(nuget, "App"))}] "
            + $"and Update in All Projects {(everywhere.IsEnabled ? "enabled" : "greyed")}, saying {ToolTip.GetTip(everywhere)}");
        ChoosePackage(nuget, Steady);
        Assert.Equal(("1.0.0", "1.0.0"), (nuget.ChosenVersion, string.Join(", ", nuget.Versions)));

        // No feed gives a version of it: the one chosen is the newest a project has, never the row's whole list.
        ChoosePackage(nuget, Gone);
        Assert.Equal("1.0.0-beta.2", nuget.ChosenVersion);
        MigrationsTests.UndoFromExplorer(window, lib);
        Assert.Equal((before.Lib, before.App), (File.ReadAllText(lib), File.ReadAllText(app)));
    }

    private void Updates_reports_partial_feed_failure_instead_of_claiming_every_package_is_current(ref MainWindow? shared)
    {
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.1.0\" /></ItemGroup>");
        string config = Path.Combine(folder, "nuget.config");
        File.WriteAllText(config, File.ReadAllText(config).Replace("</packageSources>",
            "<add key=\"unavailable\" value=\"http://127.0.0.1:1/v3/index.json\" allowInsecureConnections=\"true\" /></packageSources>", StringComparison.Ordinal));
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().SingleOrDefault(b => Equals(b.Content, "Updates"))
            ?? throw new Xunit.Sdk.XunitException("NuGet has no Updates tab"));
        Assert.Empty(nuget.Rows);
        Assert.Contains("unavailable", nuget.Status, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("No updates found", nuget.Status, StringComparison.OrdinalIgnoreCase);
        Assert.True(nuget.ListSays == "No updates found",
            $"The Updates tab's list says \"{nuget.ListSays}\" once a check a feed left incomplete ended, beside \"{nuget.Status}\"");
    }

    private void Update_all_rechecks_shared_central_versions_and_preserves_one_undo(ref MainWindow? shared)
    {
        TestProjects.NeedsOwnFeedPacks();
        File.WriteAllText(Path.Combine(folder, "Directory.Packages.props"), $"<Project><PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally></PropertyGroup><ItemGroup><PackageVersion Include=\"{Id}\" Version=\"[1.0.0, 2.0.0)\" /></ItemGroup></Project>");
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" /></ItemGroup>");
        Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" /></ItemGroup>");
        string props = Path.Combine(folder, "Directory.Packages.props");
        string original = File.ReadAllText(props);
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().Single(b => Equals(b.Content, "Updates")));
        UpdateAll(window);
        Assert.True(File.ReadAllText(props).Contains("Version=\"[1.1.0, 2.0.0)\"", StringComparison.Ordinal),
            $"Central version was not updated within its range: {nuget.Status}\n{nuget.Log}\n{File.ReadAllText(props)}");
        Assert.Empty(nuget.Rows);
        MigrationsTests.UndoFromExplorer(window, lib);
        Assert.Equal(original, File.ReadAllText(props));
    }

    private void Update_all_stops_on_a_refused_project_and_undo_restores_the_earlier_success(ref MainWindow? shared)
    {
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.0\" /></ItemGroup>");
        string app = Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.0\" /></ItemGroup>");
        string originalLib = File.ReadAllText(lib);
        string originalApp = File.ReadAllText(app);
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().Single(b => Equals(b.Content, "Updates")));
        int saves = 0;
        nuget.Packages.SaveFirst = (_, _) => Task.FromResult<Words?>(++saves == 3 ? Words.Verbatim("Lib could not be saved") : null);
        UpdateAll(window);
        Assert.True(File.ReadAllText(app).Contains("1.1.0", StringComparison.Ordinal), $"App was not updated: {nuget.Status}\n{nuget.Log}");
        Assert.Equal(originalLib, File.ReadAllText(lib));
        Assert.Contains("Lib could not be saved", nuget.Status, StringComparison.Ordinal);
        MigrationsTests.UndoFromExplorer(window, app);
        Assert.Equal(originalApp, File.ReadAllText(app));
    }

    private void Stopping_update_all_prevents_the_held_package_commands_from_starting(ref MainWindow? shared)
    {
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.0\" /></ItemGroup>");
        string original = File.ReadAllText(lib);
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().Single(b => Equals(b.Content, "Updates")));
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task reached = nuget.Packages.HoldNextChange(release.Task);
        Button all = nuget.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, "Update All"));
        Assert.True(window.Perform(AppActions.NuGetUpdateAll), $"Update All could not run: {nuget.UpdateAllWhyNot}");
        try
        {
            Ui.PumpUntil(() => reached.IsCompleted, "Update All waiting before its first command");
            Assert.False(all.IsEnabled);
            window.Perform(AppActions.StopWork);
        }
        finally
        {
            release.TrySetResult();
        }
        Ui.Settle();
        Assert.Equal(original, File.ReadAllText(lib));
        Assert.Contains("Stopped", nuget.Status, StringComparison.OrdinalIgnoreCase);
    }

    private void Update_all_stops_when_a_provider_check_handles_an_update_that_fails(ref MainWindow? shared)
    {
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.0\" /></ItemGroup>");
        Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.0\" /></ItemGroup>");
        string original = File.ReadAllText(lib);
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().Single(b => Equals(b.Content, "Updates")));
        nuget.BeforeInstall = async (project, id, version, recording, _) =>
        {
            await nuget.Packages.InstallSetAsync(project, [(id, version), ("Passenger.Missing", "1.0.0")], recording);
            return false;
        };
        UpdateAll(window);
        Assert.Equal(original, File.ReadAllText(lib));
        Assert.Contains("failed", nuget.Status, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Lib…", nuget.Log, StringComparison.Ordinal);
    }

    private void SetupNoDowngrade()
    {
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.0\" /></ItemGroup>");
    }

    private void Update_all_does_not_downgrade_a_reference_changed_by_the_final_save(string changedVersion, ref MainWindow? shared)
    {
        Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.0\" /></ItemGroup>");
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().Single(b => Equals(b.Content, "Updates")));
        int saves = 0;
        nuget.Packages.SaveFirst = (_, _) =>
        {
            if (++saves == 3)
            {
                File.WriteAllText(lib, File.ReadAllText(lib).Replace("1.0.0", changedVersion, StringComparison.Ordinal));
            }
            return Task.FromResult<Words?>(null);
        };
        UpdateAll(window);
        Assert.True(File.ReadAllText(lib).Contains(changedVersion, StringComparison.Ordinal), $"The final save's newer version was overwritten: {nuget.Status}\n{nuget.Log}");
    }

    /// <summary>A Directory.Packages.props open in a tab, which Update All writes once for each project: one Undo takes back both, where
    /// it took back the last alone (#4238), and an install that fails, its writes put back, is no command of Undo.</summary>
    private void Update_all_undo_takes_back_each_of_its_writes_of_an_open_central_file_and_a_failed_install_leaves_none(ref MainWindow? shared)
    {
        const string Other = "Passenger.Other";
        string props = Path.Combine(folder, "Directory.Packages.props");
        string original = $"<Project>\n  <PropertyGroup>\n    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>\n  </PropertyGroup>\n  <ItemGroup>\n    <PackageVersion Include=\"{Id}\" Version=\"1.0.0\" />\n    <PackageVersion Include=\"{Other}\" Version=\"1.0.0\" />\n  </ItemGroup>\n</Project>\n";
        File.WriteAllText(props, original);
        string app = Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" /></ItemGroup>");
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Other}\" /></ItemGroup>");
        MainWindow window = OpenOrSwitch(ref shared);
        Assert.Null(window.OpenFile(app));
        Assert.Null(window.OpenFile(props));
        Ui.Settle();
        Passenger.App.Workspace.OpenDocument open = window.EditorArea.Find(props)!;
        NuGetView nuget = window.NuGet;

        PackageOutcome failed = Ui.Landed(nuget.Packages.InstallAsync(Named(window, "App"), "Passenger.Missing", "1.0.0"), "the install of a package no feed holds");
        Ui.Settle();
        Assert.True(!failed.Done && File.ReadAllText(props) == original && open.Text.Snapshot.ToString() == original, $"The failed install was done, or not put back: {nuget.Log}");
        Assert.True(window.EditorArea.Commands.ToUndo(null) is null, "An install that failed and was put back is a command, whose Undo brings it back");

        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().Single(b => Equals(b.Content, "Updates")));
        UpdateAll(window);
        string updated = File.ReadAllText(props);
        Assert.True(updated.Contains($"\"{Id}\" Version=\"1.1.0\"", StringComparison.Ordinal) && !updated.Contains($"\"{Other}\" Version=\"1.0.0\"", StringComparison.Ordinal) && open.Text.Snapshot.ToString() == updated,
            $"Update All did not move both, so this shows nothing: {nuget.Status}\n{updated}");
        // With no other file changed it is the open one's own step.
        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, Passenger.Editor.EditorActions.Undo);
        Ui.Landed(() => open.Text.Snapshot.ToString() == original, () => $"one Undo to take back both versions' moves: {window.Status}\n{open.Text.Snapshot}");
        Ui.Run(window, Passenger.Editor.EditorActions.Redo);
        Ui.Landed(() => open.Text.Snapshot.ToString() == updated, "Redo of Update All to move both again");
    }

    private void Update_all_stops_before_absorbing_a_user_edit_to_an_open_central_file(ref MainWindow? shared)
    {
        const string Other = "Passenger.Other";
        string props = Path.Combine(folder, "Directory.Packages.props");
        File.WriteAllText(props, $"<Project><PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally><Description>Before</Description></PropertyGroup><ItemGroup><PackageVersion Include=\"{Id}\" Version=\"1.0.0\" /><PackageVersion Include=\"{Other}\" Version=\"1.0.0\" /></ItemGroup></Project>");
        Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" /></ItemGroup>");
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Other}\" /></ItemGroup>");
        MainWindow window = OpenOrSwitch(ref shared);
        Assert.Null(window.OpenFile(props));
        Ui.Settle();
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().Single(b => Equals(b.Content, "Updates")));
        int saves = 0;
        nuget.Packages.SaveFirst = async (working, cancel) =>
        {
            if (++saves == 3)
            {
                Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
                editor.Focus();
                editor.Select(new Passenger.Text.TextRange(editor.Document.Snapshot.ToString().IndexOf("Before", StringComparison.Ordinal), "Before".Length));
                Avalonia.Headless.HeadlessWindowExtensions.KeyTextInput(window, "Kept");
            }
            return await window.EditorArea.SaveAllLandedAsync(working, cancel);
        };
        Ui.Click(nuget.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, "Update All")));
        Assert.Contains("<Description>Kept</Description>", File.ReadAllText(props), StringComparison.Ordinal);
        Assert.Contains("changed during Update All", nuget.Status, StringComparison.Ordinal);
        Assert.Contains($"Include=\"{Other}\" Version=\"1.0.0\"", File.ReadAllText(props), StringComparison.Ordinal);
    }

    private void Update_all_undo_does_not_absorb_a_later_user_save_to_a_shared_central_file(ref MainWindow? shared)
    {
        string props = Path.Combine(folder, "Directory.Packages.props");
        File.WriteAllText(props, $"<Project><PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally></PropertyGroup><ItemGroup><PackageVersion Include=\"{Id}\" Version=\"1.0.0\" /></ItemGroup></Project>");
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" /></ItemGroup>");
        Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" /></ItemGroup>");
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().Single(b => Equals(b.Content, "Updates")));
        int saves = 0;
        nuget.Packages.SaveFirst = (_, _) =>
        {
            if (++saves == 3)
            {
                File.WriteAllText(props, File.ReadAllText(props).Replace("1.1.0", "9.0.0", StringComparison.Ordinal));
            }
            return Task.FromResult<Words?>(null);
        };
        UpdateAll(window);
        Assert.Contains("9.0.0", File.ReadAllText(props), StringComparison.Ordinal);
        Passenger.App.Editors.CommandHistory.Command command = window.EditorArea.Commands.ToUndo(null)
            ?? throw new Xunit.Sdk.XunitException("Update All recorded no Undo command");
        Passenger.Core.Words? blocked = Ui.Landed(window.EditorArea.Commands.BlockedAsync(command, redo: false), "whether Undo preserves the later user save");
        Assert.NotNull(blocked);
    }

    /// <summary>Update All over a folder whose examples keep a Directory.Packages.props of their own importing the root's
    /// (<see cref="Nested"/>): a project under the examples' file moves versions the root's holds, which never stops the run
    /// as an edit of the person's; a version kept in a property moves the property, so the packages sharing it move with
    /// it; each file is as it was but for the versions moved, its blank lines and final newline kept; and Lib, whose
    /// versions App's change moved, is restored with them as the run reaches it.</summary>
    private void Update_all_over_nested_central_files_moves_every_package_through_its_property_and_keeps_the_files_text(ref MainWindow? shared)
    {
        (string root, string examples) = Nested();
        string rootBefore = File.ReadAllText(root);
        string examplesBefore = File.ReadAllText(examples);
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().Single(b => Equals(b.Content, "Updates")));
        Ui.Click(nuget.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, "Update All")));
        Assert.True(!nuget.Status.Contains("changed during Update All", StringComparison.Ordinal) && nuget.Rows.Count == 0,
            $"Update All stopped on a file it wrote itself, or left updates behind ({nuget.Rows.Count} listed): {nuget.Status}\n{nuget.Log}");
        Assert.True(File.ReadAllText(root) == Moved(rootBefore, ($"\"{Id}\" Version=\"1.0.0\"", $"\"{Id}\" Version=\"1.1.0\""), ("10.0.0", "11.0.0")),
            $"The root's Directory.Packages.props is not as it was but for its versions moved:\n{File.ReadAllText(root)}");
        Assert.True(File.ReadAllText(examples) == Moved(examplesBefore, (">1.0.0<", ">1.1.0<"), ("\"Passenger.Other\" Version=\"1.0.0\"", "\"Passenger.Other\" Version=\"1.2.0\"")),
            $"The examples' Directory.Packages.props is not as it was but for Linq2DbVersion and Passenger.Other moved:\n{File.ReadAllText(examples)}");
        string assets = Path.Combine(folder, "Lib", "obj", "project.assets.json");
        Assert.True(File.Exists(assets) && File.ReadAllText(assets).Contains("Microsoft.EntityFrameworkCore.Relational/11.0.0", StringComparison.Ordinal),
            $"Lib, whose EF Core packages App's change moved, was {(File.Exists(assets) ? "restored, but not with them" : "never restored")}, so a break would show only at the next build:\n{nuget.Log}");
        MigrationsTests.UndoFromExplorer(window, lib);
        Assert.True(File.ReadAllText(root) == rootBefore && File.ReadAllText(examples) == examplesBefore,
            $"One Undo of Update All left the central files as:\n{File.ReadAllText(root)}\n{File.ReadAllText(examples)}");
    }

    /// <summary>The person's edit of a central file Update All wrote stops the run before the next project, naming that
    /// file among the folder's two of the name; EF Core's packages moved before it are the whole set, those of a project the
    /// run never reached among them, never half at the new version.</summary>
    private void Update_all_stopped_by_an_edit_to_a_central_file_names_it_and_leaves_ef_cores_set_whole(ref MainWindow? shared)
    {
        (string root, string examples) = Nested();
        string unwritten = File.ReadAllText(examples);
        const string Edit = "  <!-- the person's -->\r\n</Project>";
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().Single(b => Equals(b.Content, "Updates")));
        bool edited = false;
        Func<Passenger.App.Working?, CancellationToken, Task<Words?>>? save = nuget.Packages.SaveFirst;
        nuget.Packages.SaveFirst = (working, cancel) =>
        {
            // The next project's save once the run wrote the examples' file: an edit before that is the file it starts from.
            string now = File.ReadAllText(examples);
            if (!edited && now != unwritten)
            {
                edited = true;
                File.WriteAllText(examples, now.Replace("</Project>", Edit, StringComparison.Ordinal));
            }
            return save!(working, cancel);
        };
        Ui.Click(nuget.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, "Update All")));
        string named = Path.Combine("Examples", "Directory.Packages.props");
        Assert.True(nuget.Status.Contains($"{named} changed during Update All", StringComparison.Ordinal),
            $"Update All, the examples' central file edited as it ran, says \"{nuget.Status}\", not that {named} changed:\n{nuget.Log}");
        Assert.Contains(Edit, File.ReadAllText(examples), StringComparison.Ordinal);
        Assert.True(nuget.Status.Contains("Lib not restored", StringComparison.Ordinal),
            $"Update All reached Lib before the edit stopped it, so nothing shows EF Core's set moved whole for a project it never reached: {nuget.Status}\n{nuget.Log}");
        string[] ef = [.. System.Xml.Linq.XDocument.Load(root).Descendants("PackageVersion")
            .Where(v => ((string?)v.Attribute("Include"))!.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal))
            .Select(v => $"{(string?)v.Attribute("Include")} {(string?)v.Attribute("Version")}")];
        Assert.True(ef.Length == 4 && ef.All(v => v.EndsWith(" 11.0.0", StringComparison.Ordinal)),
            $"Stopped before Lib, EF Core's packages are [{string.Join(", ", ef)}], a set half moved that does not build: {nuget.Status}\n{nuget.Log}");
    }

    /// <summary>A single package's update, of one whose version the examples' file keeps in a property, moves the property,
    /// so the package sharing it moves too, and leaves every other byte of the file as it was.</summary>
    private void Updating_a_package_whose_central_version_is_a_property_moves_the_property_and_keeps_the_files_text(ref MainWindow? shared)
    {
        (string root, string examples) = Nested();
        string rootBefore = File.ReadAllText(root);
        string examplesBefore = File.ReadAllText(examples);
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        PackageOutcome outcome = Ui.Landed(nuget.Packages.InstallAsync(Named(window, "One"), "Passenger.Linq2Db.ClickHouse", "1.1.0"), "One's update of Passenger.Linq2Db.ClickHouse");
        Assert.True(outcome.Done, $"The update failed: {outcome.Failure("failed")}\n{nuget.Log}");
        Assert.True(File.ReadAllText(examples) == Moved(examplesBefore, (">1.0.0<", ">1.1.0<")),
            $"The update did not move Linq2DbVersion alone, leaving the examples' Directory.Packages.props as:\n{File.ReadAllText(examples)}");
        Assert.Equal(rootBefore, File.ReadAllText(root));
    }

    /// <summary>Update All moving Linq2DbVersion, which Examples/Three's only package shares at a version no feed holds,
    /// restores Three at the run's end though no update names it, and says it does not restore, rather than leave that
    /// for the next build.</summary>
    private void Update_all_restores_a_project_whose_versions_it_moved_and_says_when_it_does_not_restore(ref MainWindow? shared)
    {
        (_, string examples) = Nested();
        File.WriteAllText(examples, File.ReadAllText(examples).Replace("    <PackageVersion Include=\"Passenger.Other\"",
            "    <PackageVersion Include=\"Passenger.Linq2Db.SqlServer\" Version=\"$(Linq2DbVersion)\" />\r\n    <PackageVersion Include=\"Passenger.Other\"", StringComparison.Ordinal));
        Project(Path.Combine("Examples", "Three"), "net11.0", "  <ItemGroup>\n    <PackageReference Include=\"Passenger.Linq2Db.SqlServer\" />\n  </ItemGroup>\n");
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().Single(b => Equals(b.Content, "Updates")));
        Ui.Click(nuget.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, "Update All")));
        Assert.True(nuget.Status.Contains(Unrestored("Three"), StringComparison.Ordinal),
            $"Update All, having moved Linq2DbVersion to a version Passenger.Linq2Db.SqlServer lacks, says \"{nuget.Status}\", not that Three does not restore:\n{nuget.Log}");
    }

    /// <summary>Without central package management, an update of a package whose reference's version is a property of
    /// Directory.Build.props moves the property where it is set, never writing a version into the project, so the other
    /// project's package sharing it moves too; every other character of both files is as it was.</summary>
    private void Updating_a_reference_whose_version_is_a_property_moves_the_property_and_leaves_the_project_as_it_was(ref MainWindow? shared)
    {
        const string Other = "Passenger.Other";
        string build = Path.Combine(folder, "Directory.Build.props");
        File.WriteAllText(build, "<Project>\r\n\r\n  <PropertyGroup>\r\n    <SharedVersion>1.0.0</SharedVersion>\r\n  </PropertyGroup>\r\n\r\n</Project>\r\n");
        Project("Lib", "net11.0", $"\n  <ItemGroup>\n    <PackageReference Include=\"{Id}\" Version=\"$(SharedVersion)\" />\n  </ItemGroup>\n\n");
        Project("App", "net11.0", $"  <ItemGroup>\n    <PackageReference Include=\"{Other}\" Version=\"$(SharedVersion)\" />\n  </ItemGroup>\n");
        string buildBefore = File.ReadAllText(build);
        string libBefore = File.ReadAllText(lib);
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        PackageOutcome outcome = Ui.Landed(nuget.Packages.InstallAsync(Named(window, "Lib"), Id, "1.1.0"), $"Lib's update of {Id}");
        Assert.True(outcome.Done, $"The update failed: {outcome.Failure("failed")}\n{nuget.Log}");
        Assert.True(File.ReadAllText(lib) == libBefore, $"The update wrote into Lib.csproj, where its version is $(SharedVersion):\n{File.ReadAllText(lib)}");
        Assert.True(File.ReadAllText(build) == Moved(buildBefore, (">1.0.0<", ">1.1.0<")),
            $"The update did not move SharedVersion alone, leaving Directory.Build.props as:\n{File.ReadAllText(build)}");
    }

    /// <summary>A project pinning the vulnerable 1.0.0 ("[1.0.0]") has it shown as 1.0.0 and marked, is offered the fix as
    /// an Update and nothing for 1.0.0 itself, and the Update pins 1.0.1, never turning the pin into a minimum. At the
    /// window's least width each project's name stands whole over what its line holds, that in one column under them all.</summary>
    private void A_pinned_version_is_shown_audited_and_compared_as_that_version_and_an_update_keeps_it_pinned(ref MainWindow? shared)
    {
        Project("Lib", TestProjects.Framework, $"  <ItemGroup>\n    <PackageReference Include=\"{Id}\" Version=\"[1.0.0]\" />\n  </ItemGroup>\n");
        string[] alike = ["Greenhouse.AccessControl.Contracts.Abstractions", "Greenhouse.AccessControl.Controllers.Abstractions"];
        foreach (string named in alike)
        {
            Project(named, TestProjects.Framework, string.Empty);
        }
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Ui.Landed(() => nuget.Selected?.Id == Id && nuget.Versions.Count == 3, $"{Id} listed as installed, and its versions: {nuget.Status}");
        Assert.True(nuget.Selected!.IsVulnerable && ShownVersion(nuget, "Lib") == "1.0.0",
            $"Lib's pinned [1.0.0] is shown as {ShownVersion(nuget, "Lib")}, {(nuget.Selected.IsVulnerable ? "marked" : "unmarked")}, not as the vulnerable 1.0.0");
        Assert.True(nuget.ChosenVersion == "1.0.1" && Labels(nuget, "Lib").SequenceEqual(["Update", "Remove"]),
            $"The window offers {nuget.ChosenVersion} as [{string.Join(", ", Labels(nuget, "Lib"))}], not 1.0.1, which fixes 1.0.0, as an Update");
        // App's line, which installs it, stands in Lib's columns: its version where Lib's is, its Install where Lib's Update is.
        Button install = Action(nuget, "App", "Install") ?? throw new Xunit.Sdk.XunitException("App's line offers no Install");
        TextBlock appVersion = Line(nuget, "App")!.Children.OfType<TextBlock>().First();
        TextBlock libVersion = Line(nuget, "Lib")!.Children.OfType<TextBlock>().First();
        Assert.True(LeftOf(nuget, install) == LeftOf(nuget, Action(nuget, "Lib", "Update")!) && LeftOf(nuget, appVersion) == LeftOf(nuget, libVersion),
            $"App's Install starts at {LeftOf(nuget, install)} and its version at {LeftOf(nuget, appVersion)}, Lib's Update at {LeftOf(nuget, Action(nuget, "Lib", "Update")!)} "
            + $"and its version at {LeftOf(nuget, libVersion)}, so the project lines' versions and buttons stand in no one column");

        double wide = window.Width;
        window.Width = MainWindow.SmallestWidth;
        Ui.Settle();
        foreach (string named in (string[])["App", "Lib", .. alike])
        {
            Control name = Line(nuget, named)!.Children[0];
            TextBlock version = Line(nuget, named)!.Children.OfType<TextBlock>().First();
            Assert.False(TrimmedTip.IsCutShort(name.GetVisualDescendants().OfType<TextBlock>().Single(t => t.IsVisible)), $"At {window.Width} wide {named}'s name is cut {name.Bounds.Width:0} wide in its line's {Line(nuget, named)!.Bounds.Width:0}");
            Assert.True(version.Bounds.Top >= name.Bounds.Bottom && LeftOf(nuget, version) == LeftOf(nuget, libVersion),
                $"At {window.Width} wide {named}'s version stands at {version.Bounds}, not under its name at {name.Bounds} in the column of Lib's, at {LeftOf(nuget, libVersion)}");
        }
        window.Width = wide;
        Ui.Settle();

        Choose(nuget, "1.0.0");
        Assert.True(Labels(nuget, "Lib").SequenceEqual(["Remove"]), $"The version Lib pins is offered as [{string.Join(", ", Labels(nuget, "Lib"))}]");
        Choose(nuget, "1.0.1");
        Ui.Click(Action(nuget, "Lib", "Update")!, settle: false);
        Ui.Landed(() => !nuget.IsBusy && ShownVersion(nuget, "Lib") == "1.0.1",
            () => $"Lib updated to 1.0.1: its line shows {ShownVersion(nuget, "Lib")}, {(nuget.IsBusy ? "the change still under way" : "no change under way")}, the window saying \"{nuget.Status}\" and the status bar \"{window.Status}\"\n{File.ReadAllText(lib)}\n{nuget.Log}");
        Assert.True(File.ReadAllText(lib).Contains($"Include=\"{Id}\" Version=\"[1.0.1]\"", StringComparison.Ordinal),
            $"The update of a pinned version did not pin the new one:\n{File.ReadAllText(lib)}");
        Assert.False(nuget.Selected?.IsVulnerable, "The package pinned to 1.0.1, which fixes 1.0.0, is still marked vulnerable");
    }

    private void SetupRangeAudit()
    {
        Project("Lib", TestProjects.Framework, $"  <ItemGroup>\n    <PackageReference Include=\"{Id}\" Version=\"[0.9.0, 2.0.0)\" />\n  </ItemGroup>\n");
    }

    /// <summary>A range whose least no feed holds ("[0.9.0, 2.0.0)") is shown and audited as the 1.0.0 its restore
    /// resolved, read from the project's project.assets.json, and offered the fix as an Update.</summary>
    private void A_range_is_shown_and_audited_as_the_version_its_restore_resolved(ref MainWindow? shared, bool preRestored)
    {
        TestProjects.NeedsOwnFeedPacks();
        if (!preRestored)
        {
            SetupRangeAudit();
            Restore.Run(lib);
        }
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Ui.Landed(() => nuget.Selected?.Id == Id && nuget.Versions.Count == 3, $"{Id} listed as installed, and its versions: {nuget.Status}");
        Assert.True(ShownVersion(nuget, "Lib") == "1.0.0" && nuget.Selected!.IsVulnerable,
            $"Lib's [0.9.0, 2.0.0), restored as 1.0.0, is shown as {ShownVersion(nuget, "Lib")}, {(nuget.Selected!.IsVulnerable ? "marked" : "unmarked")}");
        Assert.True(nuget.ChosenVersion == "1.0.1" && Action(nuget, "Lib", "Update") is not null,
            $"The window offers {nuget.ChosenVersion} as [{string.Join(", ", Labels(nuget, "Lib"))}], not 1.0.1 as an Update");
    }

    /// <summary>A project built for two frameworks, the package at 1.1.0 for its first and at a vulnerable 1.0.0 for its
    /// second, shows both versions on its line, marked, the package's row and the status counting it vulnerable, and
    /// offers the version that fixes it as what it is for every framework, whose references move together: a downgrade
    /// naming net11.0, which it takes down from 1.1.0, never a plain Update.</summary>
    private void A_package_whose_version_differs_by_framework_shows_each_and_is_marked_vulnerable_when_any_is(ref MainWindow? shared)
    {
        Project("Lib", $"net11.0;{TestProjects.Framework}",
            $"  <ItemGroup Condition=\"'$(TargetFramework)' == 'net11.0'\">\n    <PackageReference Include=\"{Id}\" Version=\"1.1.0\" />\n  </ItemGroup>\n"
            + $"  <ItemGroup Condition=\"'$(TargetFramework)' == '{TestProjects.Framework}'\">\n    <PackageReference Include=\"{Id}\" Version=\"1.0.0\" />\n  </ItemGroup>\n");
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Ui.Landed(() => nuget.Selected?.Id == Id && nuget.Versions.Count == 3, $"{Id} listed as installed, and its versions: {nuget.Status}");
        Assert.True(nuget.Selected!.IsVulnerable && nuget.Status == "1 package installed, 1 vulnerable",
            $"With {TestProjects.Framework}'s 1.0.0 vulnerable, the package's row is {(nuget.Selected.IsVulnerable ? "marked" : "unmarked")} and the status says \"{nuget.Status}\"");
        Assert.True(ShownVersion(nuget, "Lib") == "1.1.0, 1.0.0", $"Lib's line shows {ShownVersion(nuget, "Lib")}, not each framework's version");
        Assert.True(nuget.ChosenVersion == "1.0.1" && Labels(nuget, "Lib").SequenceEqual(["Downgrade net11.0", "Remove"]),
            $"The window offers {nuget.ChosenVersion} as [{string.Join(", ", Labels(nuget, "Lib"))}], not 1.0.1, which fixes {TestProjects.Framework}'s 1.0.0 "
            + "and takes net11.0's 1.1.0 down, as a downgrade naming net11.0");

        // The second framework's version alone changed on disk, as a person edits the project.
        File.WriteAllText(lib, File.ReadAllText(lib).Replace("Version=\"1.0.0\"", "Version=\"1.0.1\"", StringComparison.Ordinal));
        Ui.WaitFor(() => ShownVersion(nuget, "Lib") == "1.1.0, 1.0.1",
            () => $"Lib's line to show {TestProjects.Framework}'s 1.0.1 written on disk once the project is evaluated again (it shows {ShownVersion(nuget, "Lib")})");
        Assert.False(nuget.Selected?.IsVulnerable, $"With {TestProjects.Framework} at 1.0.1, which fixes 1.0.0, the package is still marked vulnerable");
    }

    /// <summary>A package found by typing and installed by a press (#3607): its projects and their buttons stand over what is
    /// said of it; once in, its project's line offers Remove, NuGet's log stays hidden behind Show Log, and the keys, which
    /// were in the search, are on the package's row, so Undo takes the install back, not what was typed. A change that
    /// fails shows the log, gone again with the next, unless the person showed it.</summary>
    private void A_package_installed_from_the_search_stands_so_with_the_log_hidden_and_Undo_takes_it_back_at_once(ref MainWindow? shared)
    {
        Project("Lib", TestProjects.Framework, string.Empty);
        string before = File.ReadAllText(lib);
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        TextBox search = nuget.GetVisualDescendants().OfType<TextBox>().First();
        TextBox log = nuget.GetLogicalDescendants().OfType<TextBox>().Single(b => b is { IsReadOnly: true, AcceptsReturn: true });
        Button logShows = nuget.GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "ShowLog");
        Ui.Click(search);
        Search(nuget);
        Assert.True(search.IsKeyboardFocusWithin, $"The search has no keys as it is typed in: {window.FocusManager?.GetFocusedElement()}");
        StackPanel projects = nuget.GetVisualDescendants().OfType<StackPanel>().Single(p => p.Name == "projects");
        TextBlock[] under = [.. nuget.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.FindAncestorOfType<StackPanel>() == projects.Parent && t.FindAncestorOfType<WrapPanel>() is null)];
        Assert.True(under.Length > 0 && under.All(t => Placed(window, t).Top >= Placed(window, projects).Bottom),
            $"Over the projects at {Placed(window, projects)} stand {string.Join(", ", under.Where(t => Placed(window, t).Top < Placed(window, projects).Bottom).Select(t => $"\"{t.Text}\""))}, pushing their buttons down");

        Ui.Click(Action(nuget, "Lib", ToolWindowWords.InstallPackage.Shown)!);
        Ui.Landed(() => !nuget.IsBusy && Action(nuget, "Lib", ToolWindowWords.RemovePackage.Shown) is not null, $"{Id} installed in Lib: {nuget.Status}\n{nuget.Log}");
        Assert.True(!log.IsVisible && logShows.IsEffectivelyVisible && nuget.Log.Length > 0, $"With the install done the log is {(log.IsVisible ? "shown over the projects" : "hidden")}, Show Log {(logShows.IsVisible ? "there" : "not there")}");
        Assert.True(nuget.PackageList.IsKeyboardFocusWithin, $"The install left the keys on {window.FocusManager?.GetFocusedElement()}, not on the package's row");
        List<string> asked = [];
        window.Confirm = (_, question, _) =>
        {
            asked.Add(question);
            return Task.FromResult(true);
        };
        Ui.Press(window, Ui.Shortcut(Passenger.Editor.EditorActions.Undo));
        Ui.WaitFor(() => File.ReadAllText(lib) == before, () => $"Undo to take the install back, asked {asked.Count} questions: {window.Status}\n{File.ReadAllText(lib)}");
        Assert.Equal((1, "vulnerable"), (asked.Count, nuget.Query));

        Ui.Click(logShows);
        double pane = log.FindAncestorOfType<Grid>()!.Bounds.Height;
        Assert.True(log.IsEffectivelyVisible && log.Bounds.Height > 0 && log.Bounds.Height <= (pane / 3) + 1, $"Show Log gives the log {log.Bounds.Height:0} of the pane's {pane:0}{(log.IsVisible ? "" : ", hidden")}, not at most a third");
        Ui.Click(logShows);
        Assert.False(log.IsVisible, "Hide Log left the log shown");
        Assert.False(Ui.Landed(nuget.Packages.InstallAsync(Named(window, "Lib"), "Passenger.Missing", "1.0.0"), "an install of a package no feed holds").Done);
        Assert.True(log.IsEffectivelyVisible, $"The log stayed hidden as a change failed: {nuget.Status}");
        Assert.True(Ui.Landed(nuget.Packages.InstallAsync(Named(window, "Lib"), Id, "1.1.0"), "Lib's install").Done, nuget.Log);
        Assert.False(log.IsVisible, "A failure's log stayed as the next change went well");
        Ui.Click(logShows);
        Assert.True(Ui.Landed(nuget.Packages.RemoveAsync(Named(window, "Lib"), Id), "Lib's removal").Done, nuget.Log);
        Assert.True(log.IsEffectivelyVisible, "The log the person showed went as a change was made");
        Ui.Click(logShows);
    }

    /// <summary>One update, of a package Lib alone has: Lib's line alone, App offered no Install, and one button to press for
    /// it, Update on that line, where Update Selected, Update All and Update in All Projects did the same (#3607). With App
    /// on it too, Update in All Projects moves both; with a second package's update, Update All, and Update Selected only for
    /// some of three.</summary>
    private void The_updates_tab_offers_one_update_once_and_only_to_the_project_that_has_the_package(ref MainWindow? shared)
    {
        const string Other = "Passenger.Other";
        const string Third = "Passenger.Third";
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.1\" /></ItemGroup>");
        Project("App", TestProjects.Framework, string.Empty);
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        ShowTab(nuget, "Updates");
        Assert.Equal([Id], nuget.Rows.Select(r => r.Id));
        Assert.Equal(["Lib"], nuget.ProjectNames);
        Assert.Equal([ToolWindowWords.UpdatePackage.Shown], Updating());

        Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.1\" /></ItemGroup>");
        Listed(1, "App on it too");
        Assert.Equal(["App", "Lib"], nuget.ProjectNames);
        Assert.Equal([ToolWindowWords.UpdateInAllProjects.Shown, ToolWindowWords.UpdatePackage.Shown, ToolWindowWords.UpdatePackage.Shown], Updating());

        Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Other}\" Version=\"1.0.0\" /><PackageReference Include=\"{Third}\" Version=\"1.0.0\" /></ItemGroup>");
        Listed(3, "three updates");
        Assert.Equal([ToolWindowWords.UpdateAll.Shown, ToolWindowWords.UpdatePackage.Shown], Updating());
        Ui.Click(Ui.Row(nuget.PackageList, nuget.Rows[0]));
        Ui.Click(Ui.Row(nuget.PackageList, nuget.Rows[1]), modifiers: Avalonia.Input.RawInputModifiers.Shift);
        Assert.Contains(ToolWindowWords.UpdateSelectedPackages.Shown, Updating());
        Ui.Click(Ui.Row(nuget.PackageList, nuget.Rows[2]), modifiers: Avalonia.Input.RawInputModifiers.Shift);
        Assert.DoesNotContain(ToolWindowWords.UpdateSelectedPackages.Shown, Updating());

        void Listed(int updates, string what)
        {
            window.ReloadSolution();
            Ui.Settle();
            Ui.Await(nuget.RefreshAskedAsync(), $"the updates listed again with {what}");
            Ui.WaitFor(() => nuget.Rows.Count == updates, () => $"{updates} updates with {what}: [{string.Join(", ", nuget.Rows.Select(r => r.Id))}] {nuget.Status}");
            Ui.Settle();
        }

        // The buttons in sight that make an update, in their order across the window.
        string[] Updating()
        {
            string[] words = [ToolWindowWords.UpdateAll.Shown, ToolWindowWords.UpdateSelectedPackages.Shown, ToolWindowWords.UpdateInAllProjects.Shown, ToolWindowWords.UpdatePackage.Shown, ToolWindowWords.InstallPackage.Shown];
            return [.. nuget.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Content is string said && words.Contains(said))
                .OrderBy(b => Placed(window, b).Top).Select(b => (string)b.Content!)];
        }
    }

    /// <summary>While another asker's change of Lib (an agent's, Migrations') runs, the NuGet window's Install on App is
    /// disabled, and a change the window asks for meanwhile is refused saying what is under way, not dropped unsaid; once
    /// the first change ends, App's Install is enabled again.</summary>
    private void While_a_package_change_runs_the_projects_actions_are_disabled_and_one_asked_meanwhile_is_refused_saying_why(ref MainWindow? shared)
    {
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Search(nuget);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task reached = nuget.Packages.HoldNextChange(release.Task);
        Task<PackageOutcome> first = nuget.Packages.InstallAsync(Named(window, "Lib"), Id, "1.1.0");
        try
        {
            Ui.PumpUntil(() => reached.IsCompleted, "Lib's install to be under way");
            Button install = Action(nuget, "App", "Install") ?? throw new Xunit.Sdk.XunitException("The NuGet window offers no Install on App's line");
            Assert.True(!install.IsEnabled && nuget.Status == "Working…",
                $"While Lib's install runs, App's Install is {(install.IsEnabled ? "enabled" : "disabled")} and the status says \"{nuget.Status}\"");
            Task<bool> second = nuget.InstallAsync(Named(window, "App"));
            Assert.False(Ui.AwaitPumped(second, "the window's install asked meanwhile"), "The window's install of App ran while Lib's was under way");
            Assert.True(nuget.Status == $"Already under way: Installing {Id} 1.1.0 in Lib…",
                $"The window's install refused while Lib's ran says \"{nuget.Status}\", not what is under way");
        }
        finally
        {
            release.TrySetResult();
        }
        Assert.True(Ui.Landed(first, "Lib's install").Done, nuget.Log);
        Ui.Landed(() => Action(nuget, "App", "Install") is { IsEnabled: true }, "App's Install enabled again once Lib's install ended");
        Assert.Contains(Id, File.ReadAllText(lib), StringComparison.Ordinal);
    }

    /// <summary>A change that fails puts back only what it wrote: an edit to Lib.csproj typed and saved while the change
    /// waited is kept, never written over by the bytes read before the change, and the change's words say it was left as
    /// saved.</summary>
    private void A_failed_change_keeps_an_edit_saved_to_the_project_while_it_ran(ref MainWindow? shared)
    {
        Project("Lib", TestProjects.Framework, "  <PropertyGroup>\n    <Description>Before</Description>\n  </PropertyGroup>\n");
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task reached = nuget.Packages.HoldNextChange(release.Task);
        Task<PackageOutcome> change = nuget.Packages.InstallAsync(Named(window, "Lib"), "Passenger.Missing", "1.0.0");
        try
        {
            // Pumped, not settled: the held change keeps the window's work from landing.
            Ui.PumpUntil(() => reached.IsCompleted, "Lib's install to be under way");
            Assert.Null(window.OpenFile(lib));
            Ui.PumpUntil(() => window.EditorArea.Active?.Path == Passenger.Core.PathNames.Canonical(lib), "Lib.csproj open in the editor");
            Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
            editor.Focus();
            editor.Select(new Passenger.Text.TextRange(editor.Document.Snapshot.ToString().IndexOf("Before", StringComparison.Ordinal), "Before".Length));
            Avalonia.Headless.HeadlessWindowExtensions.KeyTextInput(window, "Kept");
            Ui.Run(window, AppActions.SaveAll, settle: false);
            Ui.PumpUntil(() => File.ReadAllText(lib).Contains("<Description>Kept</Description>", StringComparison.Ordinal), "the edit to Lib.csproj saved");
        }
        finally
        {
            release.TrySetResult();
        }
        PackageOutcome outcome = Ui.Landed(change, "Lib's install of a package no feed holds");
        Assert.True(!outcome.Done && File.ReadAllText(lib).Contains("<Description>Kept</Description>", StringComparison.Ordinal),
            $"The install of a package no feed holds {(outcome.Done ? "was done" : "failed")}, leaving Lib.csproj as:\n{File.ReadAllText(lib)}\n{nuget.Log}");
        Assert.True(outcome.Failure("failed")?.English.EndsWith("Lib.csproj saved meanwhile, left as saved", StringComparison.Ordinal) == true,
            $"The failed install said \"{outcome.Failure("failed")}\", not that the project saved meanwhile was left as saved");
        Assert.True(window.EditorArea.Active?.Text.Snapshot.ToString().Contains("<Description>Kept</Description>", StringComparison.Ordinal) == true,
            "The open project no longer shows the edit saved while the change ran");
    }

    /// <summary>An install under central package management, which Passenger writes into the project and its
    /// Directory.Packages.props and then restores, is one change set of Local History named as the install, holding both
    /// files, as Undo takes it back as one.</summary>
    private void An_install_under_central_management_is_one_change_set_of_local_history_named_as_the_install()
    {
        Project("Lib", Restorable, string.Empty);
        Project("App", Restorable, string.Empty);
        File.WriteAllText(Path.Combine(folder, "Directory.Packages.props"),
            "<Project>\n  <PropertyGroup>\n    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>\n  </PropertyGroup>\n  <ItemGroup>\n  </ItemGroup>\n</Project>\n");
        MainWindow window = Open();
        NuGetView nuget = window.NuGet;
        Search(nuget);
        Choose(nuget, "1.1.0");
        Ui.Click(Action(nuget, "Lib", "Install") ?? throw new Xunit.Sdk.XunitException("The NuGet window offers no Install on Lib's line"));
        Ui.Landed(() => !nuget.IsBusy, "Lib's install");
        DateTimeOffset installed = DateTimeOffset.Now;
        Assert.True(File.ReadAllText(lib).Contains(Id, StringComparison.Ordinal), $"The install left Lib.csproj without {Id}: {nuget.Status}\n{nuget.Log}");

        string install = $"Install {Id} 1.1.0 in Lib";
        Passenger.App.History.HistoryTab history = window.ShowLocalHistory(folder) ?? throw new Xunit.Sdk.XunitException($"No history of the folder: {window.Status}");
        Ui.WaitFor(() => history.Rows.Any(r => r.Title.English == install), () => $"the install in the folder's history, which keeps:\n{Kept(window, installed)}");
        Assert.True(history.Rows.Select(r => r.Title.English).SequenceEqual([install]),
            $"The folder's history lists [{string.Join(", ", history.Rows.Select(r => r.Title))}], not the install as one change set; it keeps:\n{Kept(window, installed)}");
        history.Select(history.Rows[0]);
        Ui.Settle();
        Assert.Equal(["Directory.Packages.props", "Lib.csproj"], history.Files.Select(f => Path.GetFileName(f.Path)).Order(StringComparer.Ordinal));
        window.Close();
    }

    /// <summary>What a window's Local History keeps of its folder, a line a change: its set's name, what it did to which file,
    /// and when it was heard against a moment the test saw.</summary>
    private string Kept(MainWindow window, DateTimeOffset against)
    {
        string root = Passenger.Core.PathNames.Canonical(folder);
        return string.Join("\n", window.LocalHistory!.Snapshot().Events.Select(e => $"  set {e.Set} {e.Name ?? "(no name)"}: {e.Kind} {Path.GetRelativePath(root, e.Path ?? root)}"
            + $"{(e.To is { } to ? $" to {Path.GetRelativePath(root, to)}" : string.Empty)}, heard {(e.Time - against).TotalMilliseconds:+0;-0} ms from {against:HH:mm:ss.fff}"));
    }

    /// <summary>An install dotnet add package writes, of a project open in the editor, is named as the install in the
    /// project's Local History, while a save the person makes of another file as it runs stays their own change.</summary>
    private void An_install_dotnet_writes_is_named_in_local_history_and_a_save_made_as_it_runs_stays_the_persons(ref MainWindow? shared)
    {
        Project("Lib", Restorable, string.Empty);
        Project("App", Restorable, string.Empty);
        string notes = Path.Combine(folder, "Notes.txt");
        File.WriteAllText(notes, "a note\n");
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Assert.Null(window.OpenFile(lib));
        Assert.Null(window.OpenFile(notes));
        Ui.Settle();
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task reached = nuget.Packages.HoldNextChange(release.Task);
        Task<PackageOutcome> change = nuget.Packages.InstallAsync(Named(window, "Lib"), Id, "1.1.0");
        try
        {
            // Pumped, not settled: the held change keeps the window's work from landing.
            Ui.PumpUntil(() => reached.IsCompleted, "Lib's install to be under way");
            Passenger.Editor.CodeEditor editor = window.EditorArea.CodeEditor;
            Ui.PumpUntil(() => window.EditorArea.Active?.Path == Passenger.Core.PathNames.Canonical(notes), "Notes.txt in front");
            editor.Focus();
            Avalonia.Headless.HeadlessWindowExtensions.KeyTextInput(window, "saved meanwhile, ");
            Ui.Run(window, AppActions.Save, settle: false);
            Ui.PumpUntil(() => File.ReadAllText(notes).StartsWith("saved meanwhile, ", StringComparison.Ordinal), "the edit to Notes.txt saved");
        }
        finally
        {
            release.TrySetResult();
        }
        PackageOutcome outcome = Ui.Landed(change, "Lib's install");
        Assert.True(outcome.Done, $"The install failed: {outcome.Failure("failed")}\n{nuget.Log}");

        Passenger.App.History.HistoryTab project = window.ShowLocalHistory(lib) ?? throw new Xunit.Sdk.XunitException($"No history of Lib.csproj: {window.Status}");
        Ui.Landed(() => project.Rows.Count > 0, "the install in Lib.csproj's history");
        Assert.True(project.Rows[0].Title.English == $"Install {Id} 1.1.0 in Lib", $"dotnet's write of Lib.csproj is kept as \"{project.Rows[0].Title}\", not as the install");
        Passenger.App.History.HistoryTab saved = window.ShowLocalHistory(notes) ?? throw new Xunit.Sdk.XunitException($"No history of Notes.txt: {window.Status}");
        Ui.Landed(() => saved.Rows.Count > 0, "the save of Notes.txt");
        Assert.True(saved.Rows[0].Title.English == "Change", $"The save of Notes.txt made as the install ran is kept as \"{saved.Rows[0].Title}\", not as the person's own change");
    }

    /// <summary>Another folder opened in the window while the NuGet window is shown has that folder's packages listed in
    /// place of the last folder's, whose rows never stay to be acted on against the new folder's projects.</summary>
    private void Another_folder_opened_with_the_nuget_window_shown_lists_that_folders_packages(ref MainWindow? shared)
    {
        const string Other = "Passenger.Other";
        feed.Add(Other, "2.0.0");
        Project("Lib", TestProjects.Framework, $"  <ItemGroup>\n    <PackageReference Include=\"{Id}\" Version=\"1.0.1\" />\n  </ItemGroup>\n");
        string second = TestFolders.Create("nuget-other-");
        extraFolders.Add(second);
        File.Copy(Path.Combine(folder, "nuget.config"), Path.Combine(second, "nuget.config"));
        Directory.CreateDirectory(Path.Combine(second, "Tool"));
        File.WriteAllText(Path.Combine(second, "Tool", "Tool.csproj"), $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n"
            + $"  </PropertyGroup>\n  <ItemGroup>\n    <PackageReference Include=\"{Other}\" Version=\"2.0.0\" />\n  </ItemGroup>\n</Project>\n");
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Ui.Landed(() => nuget.Rows is [{ Id: Id }], $"{Id}, the first folder's package, listed");

        window.OpenFolder(second);
        Ui.Settle();
        Assert.True(window.NuGet == nuget && nuget.Rows is [{ Id: Other }] && nuget.Status == "1 package installed",
            $"With the other folder open the NuGet window lists [{string.Join(", ", nuget.Rows.Select(r => r.Id))}] saying \"{nuget.Status}\", not {Other}, its own package");
        Assert.True(ShownVersion(nuget, "Tool") == "2.0.0" && Line(nuget, "Lib") is null,
            $"{Other}'s projects are listed as Tool at {ShownVersion(nuget, "Tool") ?? "nothing"}{(Line(nuget, "Lib") is null ? string.Empty : " and the last folder's Lib")}");
    }

    /// <summary>A change refused because an open file would not save (Windows refuses a write to a file another program
    /// holds, stood in for here) says why in the window's status, never "Working…" left unexplained, and leaves the
    /// projects' actions enabled and the project as it was.</summary>
    private void A_change_refused_as_an_open_file_would_not_save_says_why_and_leaves_the_actions_enabled(ref MainWindow? shared)
    {
        const string Unsaved = "Program.cs could not be saved: The process cannot access the file because it is being used by another process.";
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Search(nuget);
        string before = File.ReadAllText(lib);
        Func<Passenger.App.Working?, CancellationToken, Task<Words?>>? saves = nuget.Packages.SaveFirst;
        nuget.Packages.SaveFirst = (_, _) => Task.FromResult<Words?>(Words.Verbatim(Unsaved));

        Ui.Click(Action(nuget, "Lib", "Install") ?? throw new Xunit.Sdk.XunitException("The NuGet window offers no Install on Lib's line"), settle: false);
        Ui.Landed(() => !nuget.IsBusy, "the refused install's end");
        Assert.True(nuget.Status == Unsaved, $"The install refused as a file would not save says \"{nuget.Status}\", not why");
        Assert.True(Action(nuget, "Lib", "Install") is { IsEnabled: true }, "Lib's Install is left disabled after the refused install");
        Assert.Equal(before, File.ReadAllText(lib));
        nuget.Packages.SaveFirst = saves;
    }

    /// <summary>A feed whose VulnerabilityInfo lists a page of advisories it answers 404 for has its audit read as failed,
    /// never as no advisories: the window's status says the vulnerabilities are unknown, naming the feed, rather than count
    /// the vulnerable 1.0.0 as safe.</summary>
    private void A_vulnerability_page_the_feed_lists_but_answers_404_for_is_said_as_an_audit_not_read(ref MainWindow? shared)
    {
        feed.AdvisoriesGone = true;
        Project("Lib", TestProjects.Framework, $"  <ItemGroup>\n    <PackageReference Include=\"{Id}\" Version=\"1.0.0\" />\n  </ItemGroup>\n");
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        const string Said = "1 package installed; vulnerabilities unknown: stand-in did not answer";
        Ui.Landed(() => nuget.Selected?.Id == Id, $"{Id} listed as installed");
        Assert.True(nuget.Status == Said, $"With the feed's page of advisories not there, the status says \"{nuget.Status}\", not that the vulnerabilities are unknown");
        Assert.True(feed.Requests.Any(r => r.Path.EndsWith("/vulnerabilities/base.json", StringComparison.Ordinal)), "The audit never asked for the page the feed lists");
        Assert.False(nuget.Selected!.IsVulnerable, "A package was marked from advisories that were never read");
    }

    /// <summary>A version its owner deprecated, as the stand-in's registration says, is marked so in the list, on the line of
    /// the project that has it (never of one with a later version) and in the package's details, with why, the owner's
    /// words and the package to use instead, which a click searches for; Deprecated Only lists it alone. Nothing asks the
    /// registrations before the window is shown.</summary>
    private void A_deprecated_version_is_marked_with_why_and_what_to_use_instead_and_found_by_its_filter()
    {
        const string Legacy = "Passenger.Legacy";
        const string Modern = "Passenger.Modern";
        const string Words = "Kept no more: Passenger.Modern does all it did.";
        feed.Add(Legacy, "1.0.0");
        feed.Add(Legacy, "2.0.0");
        feed.Add(Modern, "2.0.0");
        feed.Deprecate(Legacy, "1.0.0", ["Legacy", "CriticalBugs"], Words, Modern, "[2.0.0, )");
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Legacy}\" Version=\"1.0.0\" /></ItemGroup>");
        Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Legacy}\" Version=\"2.0.0\" /><PackageReference Include=\"{Modern}\" Version=\"2.0.0\" /></ItemGroup>");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        Assert.DoesNotContain(feed.Requests, r => r.Path.StartsWith("/registrations/", StringComparison.Ordinal));
        window.Perform(AppActions.ShowNuGet);
        Ui.Settle();
        NuGetView nuget = window.NuGet;
        const string Why = "1.0.0 is deprecated: legacy, no longer maintained, critical bugs";
        string told = $"{Why}\nUse {Modern} 2.0.0 or later instead\n{Words}";

        PackageRow legacy = nuget.Rows.Single(r => r.Id == Legacy);
        Border? tag = Tag(Ui.Row(nuget.PackageList, legacy), "deprecated");
        Assert.True(tag is { IsVisible: true } && ToolTip.GetTip(tag) as string == told,
            $"{Legacy}'s row is {(tag?.IsVisible == true ? $"tagged deprecated, telling \"{ToolTip.GetTip(tag)}\"" : "not tagged deprecated")}: {nuget.Status}");
        Assert.False(Tag(Ui.Row(nuget.PackageList, nuget.Rows.Single(r => r.Id == Modern)), "deprecated")?.IsVisible == true, $"{Modern}, which nothing deprecates, is tagged deprecated");
        Assert.Equal("2 packages installed, 1 deprecated", nuget.Status);

        ChoosePackage(nuget, legacy);
        Border? onLib = Line(nuget, "Lib")?.Children.OfType<Border>().FirstOrDefault(b => b.Child is TextBlock { Text: "deprecated" });
        Assert.True(onLib is not null && ToolTip.GetTip(onLib) as string == told, $"Lib's line for its deprecated 1.0.0 is {(onLib is null ? "untagged" : $"tagged telling \"{ToolTip.GetTip(onLib)}\"")}");
        Assert.DoesNotContain(Line(nuget, "App")!.Children.OfType<Border>(), b => b.Child is TextBlock { Text: "deprecated" });
        string[] words = [.. Said(nuget).GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).OfType<string>()];
        Assert.True(words.Contains($"{Why}.") && words.Contains(Words) && words.Contains("2.0.0 or later"),
            $"{Legacy}'s details say [{string.Join(" | ", words)}], not why it is deprecated, its owner's words and the versions of {Modern} to use");

        Ui.Click(nuget.Filters.Button);
        Ui.Choose(nuget.Filters.OpenMenu, "Deprecated Only");
        Assert.Equal([Legacy], nuget.Rows.Select(r => r.Id));
        Assert.Contains("1 of 2 shown: deprecated", nuget.Status, StringComparison.Ordinal);
        Ui.Click(nuget.Filters.Button);
        Ui.Choose(nuget.Filters.OpenMenu, "Deprecated Only");
        Assert.Equal([Legacy, Modern], nuget.Rows.Select(r => r.Id));

        Ui.Click(Said(nuget).GetLogicalDescendants().OfType<Button>().Single(b => b.Name == "Alternative"));
        Ui.Landed(() => nuget.Query == Modern && nuget.Rows.Any(r => r.Id == Modern && r.Feeds.Contains("stand-in")), $"{Modern} searched for: {nuget.Status}");
        window.Close();

        static Border Said(NuGetView nuget) => nuget.GetLogicalDescendants().OfType<Border>().SingleOrDefault(b => b.Name == "Deprecation")
            ?? throw new Xunit.Sdk.XunitException($"{nuget.Selected?.Id}'s details say nothing of a deprecated version");
    }

    /// <summary>A package version's own metadata, from a local feed, is in its details under its projects: its license, its
    /// project page (opened in the browser, but only words where it is http) and release notes, long ones by their first lines
    /// until all are asked for; its dependencies of the framework the projects take, a vulnerable one marked, the other
    /// frameworks folded until asked, by the keys too; a version stating none says so, and one whose feed is gone says why.</summary>
    private void A_packages_license_project_page_release_notes_and_dependencies_by_framework_are_in_its_details()
    {
        const string Rich = "Passenger.Rich";
        const string Plain = "Passenger.Plain";
        const string Gone = "Passenger.Gone";
        const string Old = "Passenger.Old";
        const string Page = "https://passenger.invalid/rich";
        const string Insecure = "http://passenger.invalid/old";
        string notes = string.Join('\n', Enumerable.Range(1, 30).Select(i => $"Change {i} of many."));
        string local = Path.Combine(folder, "local-feed");
        string gone = Path.Combine(folder, "gone-feed");
        Directory.CreateDirectory(local);
        Directory.CreateDirectory(gone);
        File.WriteAllBytes(Path.Combine(local, $"{Rich}.1.0.0.nupkg"), StandInFeed.Package(Rich, "1.0.0", metadata: $"""
            <license type="expression">MIT OR Apache-2.0</license><projectUrl>{Page}</projectUrl><releaseNotes>Faster reads.</releaseNotes>
            <dependencies>
              <group targetFramework="{TestProjects.Framework}"><dependency id="{Id}" version="1.0.0" /><dependency id="Passenger.Helper" version="[2.0.0]" /></group>
              <group targetFramework=".NETStandard2.0"><dependency id="Passenger.Helper" version="[1.0.0, 2.0.0)" /></group>
              <group targetFramework=".NETFramework4.6.2" />
            </dependencies>
            """));
        File.WriteAllBytes(Path.Combine(local, $"{Old}.1.0.0.nupkg"), StandInFeed.Package(Old, "1.0.0", metadata: $"<projectUrl>{Insecure}</projectUrl><releaseNotes>{notes}</releaseNotes>"));
        File.WriteAllBytes(Path.Combine(local, $"{Plain}.1.0.0.nupkg"), StandInFeed.Package(Plain, "1.0.0"));
        File.WriteAllBytes(Path.Combine(gone, $"{Gone}.1.0.0.nupkg"), StandInFeed.Package(Gone, "1.0.0"));
        File.WriteAllBytes(Path.Combine(gone, $"{Gone}.2.0.0.nupkg"), StandInFeed.Package(Gone, "2.0.0"));
        string config = Path.Combine(folder, "nuget.config");
        File.WriteAllText(config, File.ReadAllText(config).Replace("</packageSources>",
            $"  <add key=\"local\" value=\"{local}\" />\n    <add key=\"gone\" value=\"{gone}\" />\n  </packageSources>", StringComparison.Ordinal));
        MainWindow window = Open();
        NuGetView nuget = window.NuGet;

        Find(nuget, Rich);
        Ui.WaitFor(() => Named<Panel>(nuget, "About") is { IsVisible: true } && Named<Panel>(nuget, "Dependencies") is { IsVisible: true },
            () => $"{Rich}'s details say nothing of its metadata: [{string.Join(" | ", Texts(nuget.GetLogicalDescendants()))}]");
        Panel about = Named<Panel>(nuget, "About")!;
        Assert.Equal([ToolWindowWords.LicenseLabel.Shown, "MIT OR Apache-2.0"], Texts(Named<Panel>(about, "License")!.GetLogicalDescendants()));
        Assert.Equal([ToolWindowWords.ReleaseNotesLabel.Shown, "Faster reads."], Texts(Named<Panel>(about, "ReleaseNotes")!.GetLogicalDescendants()));
        Button page = Named<Panel>(about, "ProjectPage")!.GetLogicalDescendants().OfType<Button>().Single();
        Assert.Equal([Page], Texts(page.GetLogicalDescendants()));
        Ui.Click(page);
        Assert.Equal(Page, Assert.Single(window.Browsed).AbsoluteUri.TrimEnd('/'));

        Panel requires = Named<Panel>(nuget, "Dependencies")!;
        Panel folded = Named<Panel>(requires, "OtherFrameworks")!;
        string[] shown = [.. Texts(requires.GetLogicalDescendants().Where(c => !folded.IsLogicalAncestorOf(c) && c != folded))];
        Assert.True(shown.SequenceEqual([ToolWindowWords.DependenciesTitle.Shown, TestProjects.Framework, Id, Passenger.Packages.VersionRange.Said("1.0.0").Shown, "Passenger.Helper", "2.0.0", ToolWindowWords.ShowOtherFrameworks(2).Shown]) && !folded.IsVisible,
            $"{Rich}'s dependencies show [{string.Join(" | ", shown)}], other frameworks {(folded.IsVisible ? "open" : "folded")}");
        Ui.WaitFor(() => Named<Panel>(nuget, "Dependencies")!.GetLogicalDescendants().OfType<RowIcon>().Any(i => i.IsVisible && ToolTip.GetTip(i) is string tip && tip.Contains(Advisory, StringComparison.Ordinal)),
            () => $"{Id} 1.0.0, a dependency the audit knows vulnerable, is unmarked: {nuget.Status}");
        requires = Named<Panel>(nuget, "Dependencies")!;
        // By the keys: the link takes them as any button does, and Space opens what it folds.
        Button unfold = Named<Button>(requires, "ShowOtherFrameworks")!;
        Assert.True(page.Focusable && KeyboardNavigation.GetIsTabStop(page) && KeyboardNavigation.GetIsTabStop(unfold) && unfold.Focus(NavigationMethod.Tab), "The keys reach no link of the details");
        Ui.Press(window, "SPACE");
        folded = Named<Panel>(requires, "OtherFrameworks")!;
        Assert.True(folded.IsVisible && Texts(folded.GetLogicalDescendants()).SequenceEqual(["netstandard2.0", "Passenger.Helper", Passenger.Packages.VersionRange.Said("[1.0.0, 2.0.0)").Shown, "net462", ToolWindowWords.NoDependencies.Shown]),
            $"The other frameworks show [{string.Join(" | ", Texts(folded.GetLogicalDescendants()))}] once opened");
        Assert.Equal(ToolWindowWords.HideOtherFrameworks.Shown, Named<Button>(requires, "ShowOtherFrameworks")!.Content);
        Panel projects = Named<Panel>(nuget, "projects")!;
        Assert.True(Placed(window, projects).Bottom <= Placed(window, about).Top && Placed(window, about).Bottom <= Placed(window, requires).Top,
            $"The projects stand at {Placed(window, projects)}, what the version states at {Placed(window, about)} and its dependencies at {Placed(window, requires)}, not one under the other");

        // An audit that could not be read is said, as dependencies without a mark would read as safe.
        Assert.Null(Named<TextBlock>(nuget, "VulnerabilitiesUnknown"));
        feed.AdvisoriesGone = true;
        Ui.Await(nuget.RefreshAskedAsync(), "the sources and their audit read again");
        Ui.WaitFor(() => Named<TextBlock>(nuget, "VulnerabilitiesUnknown") is { IsVisible: true }, () => $"{Rich}'s dependencies, their audit unread, say nothing of it: [{string.Join(" | ", Texts(nuget.GetLogicalDescendants()))}]");

        Find(nuget, Old);
        Ui.WaitFor(() => Named<Button>(nuget, "ShowReleaseNotes") is not null, () => $"{Old}'s long release notes to be folded: [{string.Join(" | ", Texts(nuget.GetLogicalDescendants()))}]");
        about = Named<Panel>(nuget, "About")!;
        Panel insecure = Named<Panel>(about, "ProjectPage")!;
        Assert.True(Texts(insecure.GetLogicalDescendants()).Contains(Insecure) && !insecure.GetLogicalDescendants().OfType<Button>().Any(),
            $"An http page shows as [{string.Join(" | ", Texts(insecure.GetLogicalDescendants()))}], {(insecure.GetLogicalDescendants().OfType<Button>().Any() ? "a link" : "no link")}");
        string Notes() => Texts(Named<Panel>(about, "ReleaseNotes")!.GetLogicalDescendants()).Last();
        string first = Notes();
        Assert.True(first.Length < notes.Length && first.StartsWith("Change 1 of many.", StringComparison.Ordinal), $"The release notes' first lines are: {first}");
        Ui.Click(Named<Button>(about, "ShowReleaseNotes")!);
        Assert.Equal(notes, Notes());
        Ui.Click(Named<Button>(about, "ShowReleaseNotes")!);
        Assert.Equal(first, Notes());

        Find(nuget, Plain);
        Ui.WaitFor(() => Named<TextBlock>(nuget, "StatesNothing") is { IsVisible: true }, () => $"{Plain}'s details don't say it states nothing: [{string.Join(" | ", Texts(nuget.GetLogicalDescendants()))}]");
        Assert.Equal(ToolWindowWords.StatesNoDetails.Shown, Named<TextBlock>(nuget, "StatesNothing")!.Text);
        Assert.False(Named<Panel>(nuget, "Dependencies") is { IsVisible: true }, $"{Plain}, depending on nothing, shows a Dependencies title");

        Find(nuget, Gone);
        TestFolders.Delete(gone);
        Choose(nuget, "1.0.0");
        Ui.WaitFor(() => Named<TextBlock>(nuget, "DetailsUnread") is { IsVisible: true }, () => $"{Gone} 1.0.0's details, its feed gone, say nothing of why: [{string.Join(" | ", Texts(nuget.GetLogicalDescendants()))}]");
        Assert.StartsWith(ToolWindowWords.DetailsUnreadFrom(Words.Verbatim("gone"), Words.Verbatim(string.Empty)).Shown.TrimEnd(), Named<TextBlock>(nuget, "DetailsUnread")!.Text, StringComparison.Ordinal);
        window.Close();

        static T? Named<T>(ILogical within, string name) where T : Control => within.GetLogicalDescendants().OfType<T>().FirstOrDefault(c => c.Name == name);
        static IEnumerable<string> Texts(IEnumerable<ILogical> controls) => controls.OfType<TextBlock>().Where(t => t.IsVisible && t.Text is { Length: > 0 }).Select(t => t.Text!);
    }

    /// <summary>A package searched for by its id, found and chosen, its details shown.</summary>
    private static void Find(NuGetView nuget, string id)
    {
        nuget.Query = id;
        Task searched = nuget.RefreshAsync();
        Ui.Landed(() => searched.IsCompleted && nuget.Selected?.Id == id, $"{id} found and chosen: {nuget.Status}");
    }

    /// <summary>The version chosen in a package's details is said vulnerable there before it is put in, as the stand-in's
    /// audit says, with its advisories, the gravest first and each linked, and the version that fixes them: of a package no
    /// project has, the audit read as the details ask, nothing listed having asked for it; of one a project has, in the
    /// word on its vulnerable version where the same advisories affect both, in a word of its own where others do, and not
    /// at all where none does.</summary>
    private void A_vulnerable_version_chosen_before_install_is_said_in_the_details()
    {
        const string Leaky = "Passenger.Leaky";
        const string Moderate = "https://github.com/advisories/GHSA-pass-leak-mild";
        const string Critical = "https://github.com/advisories/GHSA-pass-leak-grave";
        const string Low = "https://github.com/advisories/GHSA-pass-leak-slight";
        const string Known = "Known security vulnerability in";
        const string Details = "It could be exploited in certain scenarios. See the advisories below for details.";
        foreach (string version in new[] { "1.0.0", "1.2.0", "1.5.0", "2.0.0" })
        {
            feed.Add(Leaky, version);
        }
        feed.Advise(Leaky, 1, Moderate, "[1.0.0, 1.5.0)");
        feed.Advise(Leaky, 0, Low, "[2.0.0, )");
        feed.Advise(Leaky, 3, Critical, "[2.0.0, )");
        MainWindow window = Open();
        NuGetView nuget = window.NuGet;
        Search(nuget);
        Assert.Equal("1.1.0", nuget.ChosenVersion);
        Assert.Empty(Said(nuget));
        Choose(nuget, "1.0.0");
        Ui.WaitFor(() => Said(nuget).Count == 1, () => $"{Id}'s chosen 1.0.0, which no project has, to be said vulnerable: [{string.Join(" | ", Said(nuget))}]");
        Assert.Equal([$"{Known} 1.0.0. {Details}"], Said(nuget));
        Assert.Equal("Fixed in 1.0.1", Fix(nuget, "Vulnerability"));
        Assert.True(Tag(nuget, ToolWindowWords.VulnerableTag.Shown) is { IsVisible: true }, "No tag beside the version says that 1.0.0, chosen, is vulnerable");
        Assert.True(Action(nuget, "Lib", "Install") is not null, "Lib's line offers no Install of the package it lacks");
        Choose(nuget, "1.1.0");
        Assert.Empty(Said(nuget));

        // Lib takes Leaky's vulnerable 1.0.0, as a person edits the project.
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Leaky}\" Version=\"1.0.0\" /></ItemGroup>");
        nuget.Query = string.Empty;
        Ui.WaitFor(() => nuget.Rows.Any(r => r.Id == Leaky && r.IsVulnerable), () => $"Lib's {Leaky} listed as vulnerable: {nuget.Status}");
        ChoosePackage(nuget, Leaky);
        Ui.WaitFor(() => nuget.Versions.Count == 4 && Said(nuget).Count == 1, () => $"{Leaky}'s details to say Lib's vulnerable 1.0.0: [{string.Join(" | ", Said(nuget))}]");
        Assert.Equal("1.5.0", nuget.ChosenVersion);
        Assert.Equal([$"{Known} 1.0.0. {Details}"], Said(nuget));
        Assert.Equal("Fixed in 1.5.0", Fix(nuget, "Vulnerability"));
        Assert.True(Tag(nuget, ToolWindowWords.VulnerableTag.Shown) is { IsVisible: false }, "The tag beside 1.5.0, which fixes Lib's 1.0.0, says that 1.5.0 is vulnerable");

        Choose(nuget, "1.2.0");
        Assert.Equal([$"{Known} 1.0.0 and 1.2.0. {Details}"], Said(nuget));
        Assert.Equal("Fixed in 1.5.0", Fix(nuget, "Vulnerability"));

        Choose(nuget, "2.0.0");
        Assert.Equal([$"{Known} 1.0.0. {Details}", $"{Known} 2.0.0. {Details}"], Said(nuget));
        Border chosen = nuget.GetLogicalDescendants().OfType<Border>().Single(b => b.Name == "ChosenVulnerability");
        Assert.Equal([Critical, Low], chosen.GetLogicalDescendants().OfType<Button>().Select(b => b.Content as string));
        Assert.Equal(["(Severity: Critical)", "(Severity: Low)"],
            chosen.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).Where(t => t?.StartsWith("(Severity", StringComparison.Ordinal) == true));
        Assert.Equal("No version without a known vulnerability is offered", Fix(nuget, "ChosenVulnerability"));
        // At the window's least width each advisory's line wraps, its severity whole under its address.
        window.Width = MainWindow.SmallestWidth;
        Ui.Settle();
        List<string> cut = LayoutFaults.Of(window, chosen, "At the window's least width, the chosen version's advisories");
        Assert.True(cut.Count == 0, $"An advisory's line is cut at the details' edge, its severity unread:\n{string.Join("\n", cut)}");
        Assert.True(Action(nuget, "App", "Install") is not null, "App's line offers no Install of the package it lacks");
        Ui.Click(chosen.GetLogicalDescendants().OfType<Button>().First(), settle: false);
        Assert.True(window.Browsed.Contains(new Uri(Critical)), $"The chosen version's gravest advisory's link opened [{string.Join(", ", window.Browsed)}]");

        Choose(nuget, "1.5.0");
        Assert.Equal([$"{Known} 1.0.0. {Details}"], Said(nuget));
        window.Close();

        // The first line of each word the details say on vulnerable versions.
        static List<string> Said(NuGetView nuget) =>
            [.. nuget.GetLogicalDescendants().OfType<Border>().Where(b => b.Name is "Vulnerability" or "ChosenVulnerability")
                .Select(b => b.GetLogicalDescendants().OfType<TextBlock>().First().Text ?? string.Empty)];

        // The last line of a word, the version that fixes what it names.
        static string? Fix(NuGetView nuget, string word) =>
            nuget.GetLogicalDescendants().OfType<Border>().Single(b => b.Name == word).GetLogicalDescendants().OfType<TextBlock>().Last().Text;
    }

    private void SetupOneFrameworkThroughAnother()
    {
        const string Charts = "Passenger.Charts";
        feed.Add(Charts, "1.0.0", (Id, "1.0.0"));
        feed.Deprecate(Id, "1.0.0", ["CriticalBugs"], "Take 1.0.1.");
        Project("Lib", $"{Restorable};{TestProjects.Framework}",
            $"  <ItemGroup>\n    <PackageReference Include=\"{Charts}\" Version=\"1.0.0\" />\n  </ItemGroup>\n"
            + $"  <ItemGroup Condition=\"'$(TargetFramework)' == '{Restorable}'\">\n    <PackageReference Include=\"{Id}\" Version=\"1.0.1\" />\n  </ItemGroup>\n");
    }

    /// <summary>A project built for two frameworks that references the package at the safe 1.0.1 in one and gets the
    /// vulnerable, deprecated 1.0.0 through Passenger.Charts in the other has that 1.0.0 audited and its deprecation read:
    /// the package's row is marked and tagged, the status counts it, the project's line shows both versions, its mark naming
    /// the framework and what brings 1.0.0 in, and the details say the advisory and the version that fixes it, chosen.</summary>
    private void A_version_one_framework_gets_through_another_package_is_audited_though_the_project_references_it_in_another(ref MainWindow? shared)
    {
        const string Charts = "Passenger.Charts";
        const string Known = "Known security vulnerability in 1.0.0. It could be exploited in certain scenarios. See the advisories below for details.";
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        ChoosePackage(nuget, Id);
        Ui.WaitFor(() => nuget.Versions.Count == 3, () => $"{Id}'s versions: {nuget.Status}");
        PackageRow row = nuget.Selected!;
        Assert.True(row.IsVulnerable && row.Deprecated?.Version == "1.0.0" && nuget.Status == "2 packages installed, 1 vulnerable, 1 deprecated",
            $"With {TestProjects.Framework}'s 1.0.0 brought in by {Charts}, {Id}'s row is {(row.IsVulnerable ? "marked" : "unmarked")}, "
            + $"{(row.IsDeprecated ? $"tagged deprecated at {row.Deprecated?.Version}" : "untagged")}, and the status says \"{nuget.Status}\"");
        Assert.True(ShownVersion(nuget, "Lib") == "1.0.1, 1.0.0", $"Lib's line shows {ShownVersion(nuget, "Lib")}, not {Restorable}'s 1.0.1 and {TestProjects.Framework}'s 1.0.0");
        string? marked = Line(nuget, "Lib")!.Children.OfType<Panel>().Where(p => p is not ProjectLabel).SelectMany(p => p.Children).OfType<RowIcon>()
            .Select(i => ToolTip.GetTip(i) as string).FirstOrDefault();
        Assert.True(marked == $"Known security vulnerability in 1.0.0 for {TestProjects.Framework}, brought in by {Charts}: Moderate severity ({Advisory})",
            $"Lib's line is marked \"{marked}\", not with {TestProjects.Framework}'s vulnerable 1.0.0 and what brings it in");

        Border? said = nuget.GetLogicalDescendants().OfType<Border>().FirstOrDefault(b => b.Name == "Vulnerability");
        string[] words = [.. said?.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text).OfType<string>() ?? []];
        Assert.True(words.Length > 0 && words[0] == Known && words[^1] == "Fixed in 1.0.1" && nuget.ChosenVersion == "1.0.1",
            $"{Id}'s details say [{string.Join(" | ", words)}] with {nuget.ChosenVersion} chosen, not the advisory on 1.0.0 and 1.0.1, which fixes it");
    }

    /// <summary>While the audit's feed has not answered, no version is offered to put in as though it were known safe: App's
    /// Install and Lib's Update are greyed, each saying why, Lib's Remove is not, the details say the feed is being asked,
    /// and the window's own install is refused saying why; once the feed answers, Lib's 1.0.0 is marked, the 1.0.1 that
    /// fixes it chosen, and Install and Update act again.</summary>
    private void While_the_audit_is_unanswered_install_and_update_are_greyed_saying_why_until_it_answers()
    {
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.0\" /></ItemGroup>");
        string app = File.ReadAllText(Path.Combine(folder, "App", "App.csproj"));
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        feed.HoldAdvisories(answer.Task);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.Perform(AppActions.ShowNuGet);
        NuGetView nuget = window.NuGet;
        try
        {
            Ui.PumpUntil(() => nuget.Selected?.Id == Id && nuget.Versions.Count == 3 && Action(nuget, "App", "Install") is not null,
                $"{Id} listed, chosen and its projects shown while the feed holds its advisories: {nuget.Status}");
            Button install = Action(nuget, "App", "Install")!;
            Button? update = Action(nuget, "Lib", "Update");
            Assert.True(!install.IsEnabled && ToolTip.GetTip(install) as string == Refusals.VulnerabilitiesUnread.Shown,
                $"With the audit unanswered, App's Install is {(install.IsEnabled ? "enabled" : "greyed")}, telling \"{ToolTip.GetTip(install)}\"");
            Assert.True(update is { IsEnabled: false } && ToolTip.GetTip(update) as string == Refusals.VulnerabilitiesUnread.Shown,
                $"With the audit unanswered, Lib's line offers [{string.Join(", ", Labels(nuget, "Lib"))}], its Update {(update?.IsEnabled == true ? "enabled" : "greyed")}");
            Assert.True(Action(nuget, "Lib", "Remove") is { IsEnabled: true }, "Lib's Remove, which puts no version in, is greyed while the audit is unanswered");
            TextBlock? asking = nuget.GetLogicalDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "Auditing");
            Assert.True(asking is { IsEffectivelyVisible: true, Text: "Asking stand-in which versions have known vulnerabilities…" },
                $"With the audit unanswered, {Id}'s details say \"{asking?.Text}\", not that the feed is being asked");
            Assert.False(Ui.AwaitPumped(nuget.InstallAsync(Named(window, "App")), "the window's install asked meanwhile"), "The window's install ran with the audit unanswered");
            Assert.True(nuget.Status == Refusals.VulnerabilitiesUnread.Shown && File.ReadAllText(Path.Combine(folder, "App", "App.csproj")) == app,
                $"The window's install refused with the audit unanswered says \"{nuget.Status}\"");
        }
        finally
        {
            answer.TrySetResult();
        }
        Ui.WaitFor(() => nuget.Selected is { IsVulnerable: true } && Action(nuget, "App", "Install") is { IsEnabled: true },
            () => $"{Id} marked vulnerable and App's Install enabled once the feed answered: {nuget.Status}");
        Assert.True(nuget.ChosenVersion == "1.0.1" && Action(nuget, "Lib", "Update") is { IsEnabled: true },
            $"Once the feed answered, the window offers {nuget.ChosenVersion} as [{string.Join(", ", Labels(nuget, "Lib"))}], not 1.0.1, which fixes Lib's 1.0.0, as an Update");
        Assert.DoesNotContain(nuget.GetLogicalDescendants().OfType<TextBlock>(), t => t.Name == "Auditing");
        window.Close();
    }

    private string SetupFixOnProjectLine()
    {
        const string Charts = "Passenger.Charts";
        string own = $"  <ItemGroup Condition=\"'$(TargetFramework)' == '{Restorable}'\">\n    <PackageReference Include=\"{Id}\" Version=\"1.1.0\" />\n  </ItemGroup>\n";
        Project("Lib", $"{Restorable};{TestProjects.Framework}", $"  <ItemGroup>\n    <PackageReference Include=\"{Charts}\" Version=\"1.0.0\" />\n  </ItemGroup>\n" + own);
        return own;
    }

    /// <summary>A project built for two frameworks that references the package at 1.1.0 in net11.0 and gets the vulnerable
    /// 1.0.0 through Passenger.Charts in the other has Fix on its line beside the mark: one click references 1.0.1, which
    /// fixes it, in that framework alone, where Downgrade would move net11.0's reference, and the restore it ends with
    /// resolves 1.0.1 there, net11.0's 1.1.0 and its reference as they were; the package is no longer marked.</summary>
    private void Fix_on_a_projects_line_references_the_fixed_version_in_the_framework_that_gets_the_vulnerable_one_alone(ref MainWindow? shared, string own)
    {
        const string Charts = "Passenger.Charts";
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        ChoosePackage(nuget, Id);
        Ui.WaitFor(() => nuget.Versions.Count == 3 && Action(nuget, "Lib", "Fix") is { IsEnabled: true },
            () => $"Lib's line to offer Fix for {TestProjects.Framework}'s 1.0.0 once the audit answered: [{string.Join(", ", Labels(nuget, "Lib"))}], {nuget.Status}");
        Button fix = Action(nuget, "Lib", "Fix")!;
        Assert.True(Labels(nuget, "Lib").SequenceEqual(["Fix", "Downgrade", "Remove"])
            && ToolTip.GetTip(fix) as string == $"References 1.0.1 for {TestProjects.Framework}, in place of the vulnerable 1.0.0 brought in by {Charts}",
            $"Lib's line offers [{string.Join(", ", Labels(nuget, "Lib"))}], its Fix telling \"{ToolTip.GetTip(fix)}\"");

        Ui.Click(fix, settle: false);
        Ui.Landed(() => !nuget.IsBusy, "Lib's fix");
        string text = File.ReadAllText(lib);
        Assert.True(text.Contains(own, StringComparison.Ordinal)
            && text.Contains($"  <ItemGroup Condition=\"'$(TargetFramework)' == '{TestProjects.Framework}'\">\n    <PackageReference Include=\"{Id}\" Version=\"1.0.1\" />\n  </ItemGroup>\n", StringComparison.Ordinal),
            $"The fix left Lib.csproj without a reference at 1.0.1 for {TestProjects.Framework} alone, or moved {Restorable}'s ({nuget.Status}):\n{text}\n{nuget.Log}");
        Passenger.Packages.RestoredVersions restored = Assets("Lib");
        Assert.True(restored.Of(TestProjects.Framework, Id) == "1.0.1" && restored.Of(Restorable, Id) == "1.1.0",
            $"The fix's restore resolved {restored.Of(TestProjects.Framework, Id)} for {TestProjects.Framework} and {restored.Of(Restorable, Id)} for {Restorable}, "
            + "not 1.0.1 and the 1.1.0 it had");
        Ui.WaitFor(() => nuget.Selected is { Id: Id, IsVulnerable: false } && Action(nuget, "Lib", "Fix") is null,
            () => $"{Id} no longer marked, and Fix gone from Lib's line, once fixed: [{string.Join(", ", Labels(nuget, "Lib"))}], {nuget.Status}");
    }

    private (string Props, string Charted) SetupCentralFix()
    {
        const string Charts = "Passenger.Charts";
        string props = Path.Combine(folder, "Directory.Packages.props");
        File.WriteAllText(props, "<Project>\n  <PropertyGroup>\n    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>\n  </PropertyGroup>\n"
            + $"  <ItemGroup>\n    <PackageVersion Include=\"{Charts}\" Version=\"1.0.0\" />\n  </ItemGroup>\n</Project>\n");
        string charted = $"  <ItemGroup Condition=\"'$(TargetFramework)' == '{TestProjects.Framework}'\">\n    <PackageReference Include=\"{Charts}\" />\n  </ItemGroup>\n";
        Project("Lib", $"{Restorable};{TestProjects.Framework}", charted);
        Project("App", Restorable, string.Empty);
        return (props, charted);
    }

    /// <summary>Under central package management, a project built for two frameworks that gets the vulnerable 1.0.0 through
    /// Passenger.Charts in the one that references Charts is marked on that reference in its file, and the code action there
    /// references the package in that framework alone, its 1.0.1 a PackageVersion in Directory.Packages.props; the restore
    /// resolves 1.0.1 there, the other framework getting none, and the mark goes.</summary>
    private void Under_central_management_the_fix_at_a_project_files_mark_puts_the_central_version_in_and_references_it_in_that_framework_alone(ref MainWindow? shared, string props, string charted)
    {
        const string Charts = "Passenger.Charts";
        MainWindow window = OpenOrSwitch(ref shared);
        window.OpenFile(lib);
        Ui.Settle();
        Passenger.App.Workspace.OpenDocument document = window.EditorArea.Active!;
        string said = $"NU1902: Package '{Id}' 1.0.0, which {Charts} brings in for {TestProjects.Framework}, has a known moderate severity vulnerability, {Advisory}";
        Ui.WaitFor(() => document.Markers.Any(m => m.Message == said),
            () => $"the vulnerable version {Charts} brings in marked on its reference: [{string.Join("; ", document.Markers.Select(m => m.Message))}]");
        Assert.Equal(Charts, document.Text.Snapshot.ToString().Substring(document.Markers.First(m => m.Message == said).Range.Start, Charts.Length));

        string fix = $"Reference {Id}'s fixed version for {TestProjects.Framework}";
        Ui.PlaceAfter(window.EditorArea.CodeEditor, $"Include=\"{Charts[..4]}");
        Ui.Run(window, AppActions.QuickFix);
        Ui.WaitFor(() => window.Assist.Offered.Contains(fix), () => $"\"{fix}\" offered at the mark: [{string.Join("; ", window.Assist.Offered)}]");
        int index = window.Assist.Offered.ToList().IndexOf(fix);
        for (int i = 0; i < index; i++)
        {
            Ui.Press(window, "DOWN");
        }
        Ui.Press(window, "ENTER");
        NuGetView nuget = window.NuGet;
        Ui.WaitFor(() => File.ReadAllText(props).Contains($"Include=\"{Id}\"", StringComparison.Ordinal), () => $"the fix to write {Id}'s central version: {window.Status}\n{nuget.Log}");
        Ui.Landed(() => !nuget.IsBusy, "the fix's restore");
        Assert.True(File.ReadAllText(props).Contains($"<PackageVersion Include=\"{Id}\" Version=\"1.0.1\" />", StringComparison.Ordinal),
            $"The fix wrote no PackageVersion of {Id} at 1.0.1:\n{File.ReadAllText(props)}");
        string text = File.ReadAllText(lib);
        Assert.True(text.Contains(charted.Replace($"<PackageReference Include=\"{Charts}\" />\n", $"<PackageReference Include=\"{Charts}\" />\n    <PackageReference Include=\"{Id}\" />\n",
            StringComparison.Ordinal), StringComparison.Ordinal), $"The fix left Lib.csproj without a reference of {Id} for {TestProjects.Framework} alone, under its central version:\n{text}");
        Passenger.Packages.RestoredVersions restored = Assets("Lib");
        Assert.True(restored.Of(TestProjects.Framework, Id) == "1.0.1" && restored.Of(Restorable, Id) is null,
            $"The fix's restore resolved {restored.Of(TestProjects.Framework, Id)} for {TestProjects.Framework} and {restored.Of(Restorable, Id) ?? "none"} for {Restorable}, not 1.0.1 and none");
        Ui.WaitFor(() => !document.Markers.Any(m => m.Message.StartsWith("NU1902", StringComparison.Ordinal)),
            () => $"the mark gone once fixed: [{string.Join("; ", document.Markers.Select(m => m.Message))}]");
    }

    private void SetupUpdatesTabFix()
    {
        const string Charts = "Passenger.Charts";
        Project("Lib", $"{Restorable};{TestProjects.Framework}", $"  <ItemGroup>\n    <PackageReference Include=\"{Charts}\" Version=\"1.0.0\" />\n  </ItemGroup>\n"
            + $"  <ItemGroup Condition=\"'$(TargetFramework)' == '{Restorable}'\">\n    <PackageReference Include=\"{Id}\" Version=\"1.1.0\" />\n  </ItemGroup>\n");
    }

    /// <summary>The Updates tab lists a vulnerable version a project's framework gets only through another package beside the
    /// updates, with the version that fixes it, though the project's own references are current, tagged as a vulnerability
    /// fix under every kind of package listed; Update All takes what the filters leave, nothing where Used By names a project
    /// with no fix, else references it there, and the tab then lists no fix, the reference made at 1.0.1 at most an update
    /// to 1.1.0 like any other.</summary>
    private void The_updates_tab_lists_a_vulnerable_version_brought_in_with_its_fix_and_update_all_makes_the_fix(ref MainWindow? shared)
    {
        const string Charts = "Passenger.Charts";
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().Single(b => Equals(b.Content, "Updates")));
        Ui.WaitFor(() => nuget.Status == "1 vulnerable transitive version to fix", () => $"the Updates tab's check: {nuget.Status}");
        PackageRow row = nuget.Rows.Single(r => r.Id == Id);
        Assert.True(row is { Id: Id, Version: "1.0.0", MovesTo: "1.0.1", IsVulnerable: true } && row.Fixes.Single().Value.Frameworks.SequenceEqual([TestProjects.Framework]),
            $"Updates lists {row.Id} {row.Version} → {row.MovesTo} ({(row.IsVulnerable ? "marked" : "unmarked")}), not {TestProjects.Framework}'s 1.0.0 brought in, fixed by 1.0.1 there");
        PackageRow charts = nuget.Rows.Single(r => r.Id == Charts);
        Assert.True(charts is { Version: "1.0.0", MovesTo: null, UpdateVersion: null },
            $"Updates shows {Charts} {charts.Version} → {charts.MovesTo ?? "none"} (update {charts.UpdateVersion ?? "none"}), inventing a newer {Charts}");
        Assert.True(WarningTip(nuget, Charts) is { } chartsTip && chartsTip.Contains(Id, StringComparison.Ordinal) && chartsTip.Contains("1.0.1", StringComparison.Ordinal),
            $"{Charts}'s warning tells \"{WarningTip(nuget, Charts)}\", not that it brings in {Id}, fixed in 1.0.1");
        ChoosePackage(nuget, row);
        Assert.Equal("1.0.1", nuget.ChosenVersion);
        Border? fixing = Tag(Ui.Row(nuget.PackageList, row), "vulnerability fix");
        Assert.True(nuget.Kinds == PackageKinds.Referenced && fixing is { IsVisible: true } && ToolTip.GetTip(fixing) is string told
            && told.StartsWith("Lib: references 1.0.1", StringComparison.Ordinal) && told.EndsWith("in place of the vulnerable 1.0.0 brought in by Passenger.Charts", StringComparison.Ordinal),
            $"The fix, listed under {nuget.Kinds}, is {(fixing?.IsVisible == true ? $"tagged as a vulnerability fix telling \"{ToolTip.GetTip(fixing)}\"" : "not tagged as a vulnerability fix")}");

        // Update All takes what the filters leave: Used By a project with no such fix, nothing.
        nuget.Kinds = PackageKinds.TransitiveOnly;
        Assert.Same(row, Assert.Single(nuget.Rows));
        nuget.UsedBy = Named(window, "App").Path;
        Assert.True(nuget.Rows.Count == 0 && !nuget.CanUpdateAll && nuget.UpdateAllWhyNot?.English == "The filters leave no update",
            $"Used By App, which has nothing to fix, the Updates tab lists {nuget.Rows.Count} and Update All is {(nuget.CanUpdateAll ? "on" : $"off: {nuget.UpdateAllWhyNot}")}");
        nuget.UsedBy = null;
        nuget.Kinds = PackageKinds.Referenced;

        UpdateAll(window);
        Ui.Landed(() => !nuget.IsBusy && nuget.Rows.All(r => r.Fixes.Count == 0 && r.UpdateVersion == "1.1.0"),
            $"the fix made and no fix left to list: {nuget.Status}\n{nuget.Log}");
        Assert.True(nuget.Status == "Updated 1 package reference" && Assets("Lib").Of(TestProjects.Framework, Id) == "1.0.1" && Assets("Lib").Of(Restorable, Id) == "1.1.0",
            $"Update All says \"{nuget.Status}\", {TestProjects.Framework} resolving {Assets("Lib").Of(TestProjects.Framework, Id)} and {Restorable} "
            + $"{Assets("Lib").Of(Restorable, Id)}:\n{File.ReadAllText(lib)}\n{nuget.Log}");
    }

    private void SetupUpdatesTabTransitive()
    {
        const string Charts = "Passenger.Charts";
        Project("Lib", Restorable, $"  <ItemGroup>\n    <PackageReference Include=\"{Charts}\" Version=\"1.0.0\" />\n  </ItemGroup>\n");
    }

    /// <summary>A package a project references that brings in a vulnerable version no project references is listed on
    /// the Updates tab's referenced packages, at the version it has, with a warning naming that dependency and the
    /// version that fixes it; the dependency stays out of that list, and listing transitive packages too shows it,
    /// tagged as a vulnerability fix (#3051, #3080).</summary>
    private void The_updates_tab_lists_a_fix_of_a_package_no_project_references_only_with_transitive_packages(ref MainWindow? shared)
    {
        const string Charts = "Passenger.Charts";
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().Single(b => Equals(b.Content, "Updates")));
        Ui.WaitFor(() => nuget.Status.StartsWith("1 vulnerable transitive version to fix", StringComparison.Ordinal) && nuget.Rows.Any(r => r.Id == Charts),
            () => $"the Updates tab's check: [{string.Join(", ", nuget.Rows.Select(r => r.Id))}] {nuget.Status}");
        PackageRow charts = nuget.Rows.Single(r => r.Id == Charts);
        Assert.True(nuget.Kinds == PackageKinds.Referenced && !nuget.Rows.Any(r => r.Id == Id) && charts is { Version: "1.0.0", MovesTo: null, UpdateVersion: null }
            && WarningTip(nuget, Charts) is { } tip && tip.Contains(Id, StringComparison.Ordinal) && tip.Contains("1.0.1", StringComparison.Ordinal)
            && nuget.Status.Contains("referenced", StringComparison.Ordinal),
            $"Listing referenced packages alone, the Updates tab lists [{string.Join("; ", nuget.Rows.Select(r => $"{r.Id} {r.Version} → {r.MovesTo ?? "none"}: {WarningTip(nuget, r.Id) ?? "no warning"}"))}] "
            + $"saying \"{nuget.Status}\", not {Charts} 1.0.0 marked for {Id} fixed in 1.0.1, with {Id} itself left out");

        nuget.Kinds = PackageKinds.WithTransitive;
        PackageRow row = nuget.Rows.Single(r => r.Id == Id);
        Assert.True(row is { Id: Id, Version: "1.0.0", MovesTo: "1.0.1", IsVulnerable: true, IsTransitive: true }
            && Tag(Ui.Row(nuget.PackageList, row), "vulnerability fix") is { IsVisible: true },
            $"With transitive packages the Updates tab lists {row.Id} {row.Version} → {row.MovesTo} ({(row.IsVulnerable ? "marked" : "unmarked")}), "
            + $"not the vulnerable {Id} 1.0.0 {Charts} brings in, tagged as fixed by 1.0.1");
    }

    private (string LibFile, string AppFile) SetupReferencedMarked()
    {
        const string Parent = "Microsoft.Extensions.Configuration.Json";
        const string Child = "System.Text.Json";
        const string Safe = "Passenger.Safe";
        const string Fixed = "8.0.4";
        const string VulnerableAt = "8.0.0";
        feed.Add(Child, VulnerableAt);
        feed.Add(Child, Fixed);
        feed.Advise(Child, 1, "https://github.com/advisories/GHSA-pass-json", "[8.0.0, 8.0.4)");
        feed.Add(Parent, VulnerableAt, (Child, VulnerableAt));
        feed.Add(Safe, "1.0.0");
        string libFile = Project("Lib", Restorable, $"  <ItemGroup>\n    <PackageReference Include=\"{Parent}\" Version=\"{VulnerableAt}\" />\n    <PackageReference Include=\"{Safe}\" Version=\"1.0.0\" />\n  </ItemGroup>\n");
        File.WriteAllText(libFile, File.ReadAllText(libFile).Replace("<TargetFramework>", "<RestoreEnablePackagePruning>false</RestoreEnablePackagePruning>\n    <TargetFramework>", StringComparison.Ordinal));
        string appFile = Project("App", Restorable, $"  <ItemGroup>\n    <PackageReference Include=\"{Safe}\" Version=\"1.0.0\" />\n  </ItemGroup>\n");
        return (libFile, appFile);
    }

    /// <summary>A project on Microsoft.Extensions.Configuration.Json 8.0.0, which brings in the vulnerable System.Text.Json
    /// 8.0.0, marks Configuration.Json on both tabs with System.Text.Json and the version that fixes it, nothing written
    /// until Lib's Fix references System.Text.Json 8.0.4 beside it (#3080).</summary>
    private void A_referenced_package_is_marked_for_the_vulnerable_package_it_brings_in_on_both_tabs_and_its_fix_references_that_package(string libFile, string appFile)
    {
        const string Parent = "Microsoft.Extensions.Configuration.Json";
        const string Child = "System.Text.Json";
        const string Safe = "Passenger.Safe";
        const string Fixed = "8.0.4";
        const string VulnerableAt = "8.0.0";
        string libBefore = File.ReadAllText(libFile);
        string appBefore = File.ReadAllText(appFile);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.Perform(AppActions.ShowNuGet);
            Ui.Settle();
            NuGetView nuget = window.NuGet;
        Ui.WaitFor(() => WarningTip(nuget, Parent) is { } tip && tip.Contains(Child, StringComparison.Ordinal) && tip.Contains(Fixed, StringComparison.Ordinal)
            && BroughtSaid(nuget) is { } said && said.Contains(Child, StringComparison.Ordinal) && said.Contains(Fixed, StringComparison.Ordinal),
            () => $"{Parent}'s mark under Referenced: [{string.Join("; ", nuget.Rows.Select(r => $"{r.Id}: {WarningTip(nuget, r.Id) ?? "no warning"}"))}] details \"{BroughtSaid(nuget)}\" {nuget.Status}");
        string parentTip = WarningTip(nuget, Parent)!;
        Assert.True(parentTip.Contains(Child, StringComparison.Ordinal) && parentTip.Contains(VulnerableAt, StringComparison.Ordinal) && parentTip.Contains(Fixed, StringComparison.Ordinal),
            $"{Parent}'s warning tells \"{parentTip}\", not that it brings in {Child} {VulnerableAt}, fixed in {Fixed}");
        Assert.True(BroughtSaid(nuget) is { } said && said.Contains(Child, StringComparison.Ordinal) && said.Contains(Fixed, StringComparison.Ordinal),
            $"The warning on {Parent} says \"{BroughtSaid(nuget)}\", not that {Child} is affected and fixed in {Fixed}");
        Assert.DoesNotContain(nuget.Rows, r => r.Id.Equals(Child, StringComparison.OrdinalIgnoreCase));
        Assert.Null(WarningTip(nuget, Safe));
        Assert.Equal(libBefore, File.ReadAllText(libFile));
        Assert.Equal(appBefore, File.ReadAllText(appFile));
        ChoosePackage(nuget, Parent);
        Ui.WaitFor(() => Action(nuget, "Lib", "Fix") is { IsEnabled: true },
            () => $"Lib's line to offer Fix for {Child}: [{string.Join(", ", Labels(nuget, "Lib"))}] {nuget.Status}");
        Assert.Null(Action(nuget, "App", "Fix"));
        Button fix = Action(nuget, "Lib", "Fix")!;
        string fixTold = ToolTip.GetTip(fix) as string ?? string.Empty;
        Assert.True(fixTold.Contains(Child, StringComparison.Ordinal) && fixTold.Contains(Fixed, StringComparison.Ordinal),
            $"Lib's Fix tells \"{fixTold}\", not that it references {Child} {Fixed}");
        Assert.Equal(libBefore, File.ReadAllText(libFile));

        // The list waits for no feed: listed again while the feed holds System.Text.Json's versions, it shows what the audit knows.
        TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        feed.Hold(Child, answer.Task);
        try
        {
            nuget.Kinds = PackageKinds.WithTransitive;
            Ui.PumpUntil(() => nuget.Rows.Any(r => r.Id == Child) && nuget.Rows.FirstOrDefault(r => r.Id == Parent)?.Brings is [{ Dependency: Child, VersionsRead: false }],
                $"the transitive packages listed and {Parent} marked for {Child} while the feed holds its versions, not waiting for them");
        }
        finally
        {
            answer.TrySetResult();
        }
        // Listed again with the fix before a row is looked for, as the rows it lists take the place of those listed first.
        Ui.Settle();
        Ui.WaitFor(() => WarningTip(nuget, Parent) is { } tip && tip.Contains(Fixed, StringComparison.Ordinal),
            () => $"{Parent}'s mark to name {Fixed} once the feed gives {Child}'s versions: \"{WarningTip(nuget, Parent)}\" {nuget.Status}");
        nuget.Kinds = PackageKinds.Referenced;
        Ui.Settle();
        Ui.WaitFor(() => !nuget.Rows.Any(r => r.Id == Child) && WarningTip(nuget, Parent) is { } tip && tip.Contains(Fixed, StringComparison.Ordinal),
            () => $"the referenced packages alone again: [{string.Join(", ", nuget.Rows.Select(r => r.Id))}] \"{WarningTip(nuget, Parent)}\" {nuget.Status}");

        ShowTab(nuget, "Updates");
        Ui.WaitFor(() => nuget.ShowsUpdates && WarningTip(nuget, Parent) is { } tip && tip.Contains(Child, StringComparison.Ordinal) && tip.Contains(Fixed, StringComparison.Ordinal),
            () => $"Updates under Referenced to mark {Parent}: [{string.Join("; ", nuget.Rows.Select(r => $"{r.Id} {r.Version} → {r.MovesTo ?? "none"}: {WarningTip(nuget, r.Id) ?? "no warning"}"))}] {nuget.Status}");
        PackageRow parent = nuget.Rows.Single(r => r.Id == Parent);
        Assert.True(parent.MovesTo is null && parent.UpdateVersion is null && parent.Version == VulnerableAt,
            $"Updates shows {Parent} {parent.Version} → {parent.MovesTo ?? "none"} (update {parent.UpdateVersion ?? "none"}), inventing a newer {Parent} where it has none");
        Assert.DoesNotContain(nuget.Rows, r => r.Id.Equals(Child, StringComparison.OrdinalIgnoreCase));
        ChoosePackage(nuget, Parent);
        Ui.WaitFor(() => Action(nuget, "Lib", "Fix") is { IsEnabled: true },
            () => $"Updates' Lib line to offer Fix: [{string.Join(", ", Labels(nuget, "Lib"))}]");
        Assert.Null(Action(nuget, "App", "Fix"));
        Ui.Click(Action(nuget, "Lib", "Fix")!, settle: false);
        Ui.Landed(() => !nuget.IsBusy && File.ReadAllText(libFile).Contains($"Include=\"{Child}\"", StringComparison.Ordinal),
            $"the fix of {Child}: {nuget.Status}\n{nuget.Log}");
        string written = File.ReadAllText(libFile);
        Assert.True(written.Contains($"<PackageReference Include=\"{Parent}\" Version=\"{VulnerableAt}\" />", StringComparison.Ordinal)
            && written.Contains($"<PackageReference Include=\"{Child}\" Version=\"{Fixed}\" />", StringComparison.Ordinal)
            && written.Contains($"<PackageReference Include=\"{Safe}\" Version=\"1.0.0\" />", StringComparison.Ordinal),
            $"The fix rewrote {Parent} or left out {Child} {Fixed}:\n{written}\n{nuget.Log}");
        Assert.Equal(appBefore, File.ReadAllText(appFile));
        Assert.Equal(Fixed, Assets("Lib").Of(null, Child));
        ShowTab(nuget, "Packages");
        Ui.WaitFor(() => nuget.Rows.Any(r => r.Id == Parent) && WarningTip(nuget, Parent) is null,
            () => $"{Parent}'s mark once {Child} is referenced at {Fixed}: \"{WarningTip(nuget, Parent)}\" {nuget.Status}");
        }
        finally
        {
            window.Close();
        }
    }

    private (string LibFile, string ApiFile) SetupSharedDependency()
    {
        const string Left = "Passenger.Left";
        const string Right = "Passenger.Right";
        const string DoomedParent = "Passenger.DoomedParent";
        const string Charts = "Passenger.Charts";
        const string Safe = "Passenger.Safe";
        string libFile = Project("Lib", $"{TestProjects.Framework};{Restorable}",
            "  <ItemGroup>\n"
            + $"    <PackageReference Include=\"{Left}\" Version=\"1.0.0\" />\n"
            + $"    <PackageReference Include=\"{Right}\" Version=\"1.0.0\" />\n"
            + $"    <PackageReference Include=\"{DoomedParent}\" Version=\"1.0.0\" />\n"
            + "  </ItemGroup>\n"
            + $"  <ItemGroup Condition=\"'$(TargetFramework)' == '{TestProjects.Framework}'\">\n"
            + $"    <PackageReference Include=\"{Charts}\" Version=\"1.0.0\" />\n"
            + "  </ItemGroup>\n"
            + $"  <ItemGroup Condition=\"'$(TargetFramework)' == '{Restorable}'\">\n"
            + $"    <PackageReference Include=\"{Safe}\" Version=\"1.0.0\" />\n"
            + "  </ItemGroup>\n");
        string apiFile = Project("Api", Restorable, $"  <ItemGroup>\n    <PackageReference Include=\"{Id}\" Version=\"1.0.0\" />\n  </ItemGroup>\n");
        return (libFile, apiFile);
    }

    /// <summary>Each package bringing in a vulnerable one is marked, one no version fixes said so with no Fix, and a Fix
    /// references the package in the project and framework that get it through the package chosen alone (#3080).</summary>
    private void A_shared_dependency_is_marked_on_each_parent_and_a_fix_stays_in_the_framework_and_project_that_get_it(ref MainWindow? shared, string libFile, string apiFile)
    {
        const string Left = "Passenger.Left";
        const string Right = "Passenger.Right";
        const string Shared = "Passenger.Shared";
        const string DoomedParent = "Passenger.DoomedParent";
        const string Doomed = "Passenger.Doomed";
        const string Charts = "Passenger.Charts";
        const string Safe = "Passenger.Safe";
        string apiBefore = File.ReadAllText(apiFile);
        MainWindow window = OpenOrSwitch(ref shared);
        NuGetView nuget = window.NuGet;
        Ui.WaitFor(() => WarningTip(nuget, Left) is { } left && left.Contains(Shared, StringComparison.Ordinal) && left.Contains("1.0.1", StringComparison.Ordinal)
            && WarningTip(nuget, Right) is { } right && right.Contains(Shared, StringComparison.Ordinal) && right.Contains("1.0.1", StringComparison.Ordinal),
            () => $"the parents of {Shared}: {WarningTip(nuget, Left) ?? "Left unmarked"}; {WarningTip(nuget, Right) ?? "Right unmarked"}; {nuget.Status}");
        Assert.Null(WarningTip(nuget, Safe));
        Assert.DoesNotContain(nuget.Rows, r => r.Id.Equals(Shared, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(nuget.Rows, r => r.Id.Equals(Doomed, StringComparison.OrdinalIgnoreCase));
        PackageRow direct = nuget.Rows.Single(r => r.Id == Id);
        string? directTip = WarningTip(nuget, Id);
        Assert.True(direct.IsInstalled && directTip is not null && directTip.Contains("Known security vulnerability", StringComparison.Ordinal) && directTip.Contains(Advisory, StringComparison.Ordinal),
            $"{Id}, referenced by Api, is {(direct.IsInstalled ? "listed" : "missing")} with \"{directTip}\", not its own vulnerability warning");

        ChoosePackage(nuget, DoomedParent);
        Ui.WaitFor(() => WarningTip(nuget, DoomedParent) is { } tip && tip.Contains(Doomed, StringComparison.Ordinal) && tip.Contains("No version without a known vulnerability is offered", StringComparison.Ordinal),
            () => $"{DoomedParent}'s mark where nothing fixes {Doomed}: \"{WarningTip(nuget, DoomedParent)}\"");
        Assert.Null(Action(nuget, "Lib", "Fix"));
        string doomedBefore = File.ReadAllText(libFile);

        ChoosePackage(nuget, Charts);
        Ui.WaitFor(() => WarningTip(nuget, Charts) is { } tip && tip.Contains(Id, StringComparison.Ordinal) && tip.Contains("1.0.1", StringComparison.Ordinal)
            && Action(nuget, "Lib", "Fix") is { IsEnabled: true },
            () => $"{Charts}'s mark and Lib's Fix: \"{WarningTip(nuget, Charts)}\" [{string.Join(", ", Labels(nuget, "Lib"))}]");
        string chartsFix = ToolTip.GetTip(Action(nuget, "Lib", "Fix")!) as string ?? string.Empty;
        Assert.True(chartsFix.Contains(Id, StringComparison.Ordinal) && chartsFix.Contains("1.0.1", StringComparison.Ordinal) && chartsFix.Contains(TestProjects.Framework, StringComparison.Ordinal),
            $"Lib's Fix on {Charts} tells \"{chartsFix}\", not a reference of {Id} 1.0.1 for {TestProjects.Framework}");
        Assert.Null(Action(nuget, "Api", "Fix"));
        Assert.Equal(doomedBefore, File.ReadAllText(libFile));
        Ui.Click(Action(nuget, "Lib", "Fix")!, settle: false);
        Ui.Landed(() => !nuget.IsBusy && File.ReadAllText(libFile).Contains($"Include=\"{Id}\"", StringComparison.Ordinal),
            $"the fix of {Id} from {Charts}: {nuget.Status}\n{nuget.Log}");
        string charted = File.ReadAllText(libFile);
        Assert.True(charted.Contains($"  <ItemGroup Condition=\"'$(TargetFramework)' == '{TestProjects.Framework}'\">\n    <PackageReference Include=\"{Charts}\" Version=\"1.0.0\" />\n    <PackageReference Include=\"{Id}\" Version=\"1.0.1\" />\n  </ItemGroup>\n", StringComparison.Ordinal)
            && charted.Contains($"  <ItemGroup Condition=\"'$(TargetFramework)' == '{Restorable}'\">\n    <PackageReference Include=\"{Safe}\" Version=\"1.0.0\" />\n  </ItemGroup>\n", StringComparison.Ordinal)
            && charted.Contains($"<PackageReference Include=\"{Left}\" Version=\"1.0.0\" />", StringComparison.Ordinal)
            && charted.Contains($"<PackageReference Include=\"{Right}\" Version=\"1.0.0\" />", StringComparison.Ordinal),
            $"The fix from {Charts} did not reference {Id} 1.0.1 for {TestProjects.Framework} alone:\n{charted}\n{nuget.Log}");
        Assert.Equal(apiBefore, File.ReadAllText(apiFile));
        Assert.Equal("1.0.1", Assets("Lib").Of(TestProjects.Framework, Id));
        Assert.Null(Assets("Lib").Of(Restorable, Id));
        Assert.Equal("1.0.0", Assets("Api").Of(null, Id));

        ShowTab(nuget, "Packages");
        Ui.WaitFor(() => WarningTip(nuget, Left) is { } left && left.Contains(Shared, StringComparison.Ordinal) && WarningTip(nuget, Right) is { } right && right.Contains(Shared, StringComparison.Ordinal),
            () => $"the parents of {Shared} after {Charts} was fixed: {WarningTip(nuget, Left) ?? "Left unmarked"}; {WarningTip(nuget, Right) ?? "Right unmarked"}");
        ChoosePackage(nuget, Left);
        Ui.WaitFor(() => Action(nuget, "Lib", "Fix") is { IsEnabled: true },
            () => $"Lib's Fix for {Shared}: [{string.Join(", ", Labels(nuget, "Lib"))}]");
        string leftFix = ToolTip.GetTip(Action(nuget, "Lib", "Fix")!) as string ?? string.Empty;
        Assert.True(leftFix.Contains(Shared, StringComparison.Ordinal) && leftFix.Contains("1.0.1", StringComparison.Ordinal),
            $"Lib's Fix on {Left} tells \"{leftFix}\", not a reference of {Shared} 1.0.1");
        Ui.Click(Action(nuget, "Lib", "Fix")!, settle: false);
        Ui.Landed(() => !nuget.IsBusy && File.ReadAllText(libFile).Contains($"Include=\"{Shared}\"", StringComparison.Ordinal),
            $"the fix of {Shared}: {nuget.Status}\n{nuget.Log}");
        string sharedText = File.ReadAllText(libFile);
        Assert.True(sharedText.Contains($"<PackageReference Include=\"{Shared}\" Version=\"1.0.1\" />", StringComparison.Ordinal)
            && sharedText.Contains($"<PackageReference Include=\"{Left}\" Version=\"1.0.0\" />", StringComparison.Ordinal)
            && sharedText.Contains($"<PackageReference Include=\"{Right}\" Version=\"1.0.0\" />", StringComparison.Ordinal),
            $"The fix from {Left} moved {Left} or {Right}, or left out {Shared} 1.0.1:\n{sharedText}\n{nuget.Log}");
        Ui.WaitFor(() => WarningTip(nuget, Left) is null && WarningTip(nuget, Right) is null,
            () => $"the parents once {Shared} is referenced: {Left} \"{WarningTip(nuget, Left)}\", {Right} \"{WarningTip(nuget, Right)}\"");

        ShowTab(nuget, "Updates");
        Ui.WaitFor(() => nuget.ShowsUpdates && !nuget.Status.StartsWith("Checking", StringComparison.Ordinal), () => $"the Updates tab's check: {nuget.Status}");
        Assert.True(!nuget.Rows.Any(r => r.Id is DoomedParent or Left or Right),
            $"Updates lists [{string.Join(", ", nuget.Rows.Select(r => r.Id))}], {DoomedParent}'s {Doomed} fixed by no version and {Shared} fixed already, so neither leaves anything to update");
    }

    /// <summary>Update All run as Find Action runs it: for one update the window shows no button of it beside the package's own.</summary>
    private static void UpdateAll(MainWindow window)
    {
        Assert.True(window.Perform(AppActions.NuGetUpdateAll), $"Update All could not run: {window.NuGet.UpdateAllWhyNot}");
        Ui.Settle();
    }

    /// <summary>The label after a package's id in its row: its versions, and in Updates the one it moves to.</summary>
    private static TextBlock VersionsLabel(NuGetView nuget, string id) =>
        Ui.Row(nuget.PackageList, nuget.Rows.Single(r => r.Id == id)).GetLogicalDescendants().OfType<ShrinkingRow>().Single().Children.OfType<TextBlock>().ElementAt(1);

    private static string? WarningTip(NuGetView nuget, string id)
    {
        PackageRow? row = nuget.Rows.FirstOrDefault(r => r.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (row is null)
        {
            return null;
        }
        Control line = Ui.Row(nuget.PackageList, row);
        RowIcon? warning = line.GetLogicalDescendants().OfType<RowIcon>().FirstOrDefault(icon => icon.IsVisible && icon.DataKey == IconKeys.Problems);
        return warning is null ? null : ToolTip.GetTip(warning) as string;
    }

    private static string? BroughtSaid(NuGetView nuget)
    {
        Border? box = nuget.GetLogicalDescendants().OfType<Border>().FirstOrDefault(border => border.Name == "BroughtVulnerability" && border.IsVisible);
        return box?.GetLogicalDescendants().OfType<TextBlock>().Select(block => block.Text).FirstOrDefault(text => !string.IsNullOrEmpty(text));
    }

    private static void ShowTab(NuGetView nuget, string name) =>
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().Single(button => Equals(button.Content, name)));

    /// <summary>What a project of the folder's last restore resolved, read from its project.assets.json.</summary>
    private Passenger.Packages.RestoredVersions Assets(string project)
    {
        using FileStream stream = File.OpenRead(Path.Combine(folder, project, "obj", "project.assets.json"));
        return Passenger.Packages.RestoredVersions.Read(stream);
    }

    /// <summary>A tag of a package's row shown in the list, by its words.</summary>
    private static Rect Placed(Visual window, Visual control) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    private static Border? Tag(Control row, string words) =>
        row.GetLogicalDescendants().OfType<Border>().FirstOrDefault(b => b.Child is TextBlock { Text: { } text } && text == words);

    /// <summary>A project of the folder's own for its frameworks, with the item groups given, in the folder of its path from
    /// the folder's, named as that folder is.</summary>
    private string Project(string name, string frameworks, string items)
    {
        Directory.CreateDirectory(Path.Combine(folder, name));
        string path = Path.Combine(folder, name, $"{Path.GetFileName(name)}.csproj");
        string property = frameworks.Contains(';', StringComparison.Ordinal) ? "TargetFrameworks" : "TargetFramework";
        File.WriteAllText(path, $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <{property}>{frameworks}</{property}>\n  </PropertyGroup>\n{items}</Project>\n");
        return path;
    }

    /// <summary>Central package management in two files, as a repository whose examples keep their own: the root's holds
    /// the stand-in and EF Core's four packages; the examples', importing it, a property two packages share and
    /// Passenger.Other, its lines ending in CRLF, each file with blank lines and a final newline. App takes two of EF Core's
    /// packages, Examples/One a package of the property and the root's stand-in, Examples/Two Passenger.Other and the
    /// property's other package, Lib the other two, in that order of their paths whether case counts or not.</summary>
    private (string Root, string Examples) Nested()
    {
        if (ownsFeed)
        {
            (string Id, string From, string To)[] versions = [.. new[] { "InMemory", "Relational", "Sqlite", "SqlServer" }.Select(e => ($"Microsoft.EntityFrameworkCore.{e}", "10.0.0", "11.0.0")),
                ("Passenger.Linq2Db.ClickHouse", "1.0.0", "1.1.0"), ("Passenger.Linq2Db.PostgreSQL", "1.0.0", "1.1.0"), ("Passenger.Other", "1.0.0", "1.2.0")];
            foreach ((string id, string from, string to) in versions)
            {
                feed.Add(id, from);
                feed.Add(id, to);
            }
        }
        // The framework of the SDK the build runs on, whose targeting pack is there to restore with, which the feed lacks.
        const string Built = "net11.0";
        string root = Path.Combine(folder, "Directory.Packages.props");
        File.WriteAllText(root, "<Project>\n\n  <PropertyGroup>\n    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>\n  </PropertyGroup>\n\n"
            + $"  <ItemGroup>\n    <PackageVersion Include=\"{Id}\" Version=\"1.0.0\" />\n\n"
            + "    <PackageVersion Include=\"Microsoft.EntityFrameworkCore.InMemory\" Version=\"10.0.0\" />\n"
            + "    <PackageVersion Include=\"Microsoft.EntityFrameworkCore.Relational\" Version=\"10.0.0\" />\n"
            + "    <PackageVersion Include=\"Microsoft.EntityFrameworkCore.Sqlite\" Version=\"10.0.0\" />\n"
            + "    <PackageVersion Include=\"Microsoft.EntityFrameworkCore.SqlServer\" Version=\"10.0.0\" />\n  </ItemGroup>\n\n</Project>\n");
        string examples = Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "Examples")).FullName, "Directory.Packages.props");
        File.WriteAllText(examples, "<Project>\r\n\r\n"
            + "  <Import Project=\"$([MSBuild]::GetPathOfFileAbove(Directory.Packages.props, $(MSBuildThisFileDirectory)..))\" />\r\n\r\n"
            + "  <PropertyGroup>\r\n    <Linq2DbVersion>1.0.0</Linq2DbVersion>\r\n  </PropertyGroup>\r\n\r\n"
            + "  <ItemGroup>\r\n    <PackageVersion Include=\"Passenger.Linq2Db.ClickHouse\" Version=\"$(Linq2DbVersion)\" />\r\n"
            + "    <PackageVersion Include=\"Passenger.Linq2Db.PostgreSQL\" Version=\"$(Linq2DbVersion)\" />\r\n\r\n"
            + "    <PackageVersion Include=\"Passenger.Other\" Version=\"1.0.0\" />\r\n  </ItemGroup>\r\n\r\n</Project>\r\n");
        Project("App", Built, References("Microsoft.EntityFrameworkCore.InMemory", "Microsoft.EntityFrameworkCore.Sqlite"));
        Project(Path.Combine("Examples", "One"), Built, References("Passenger.Linq2Db.ClickHouse", Id));
        Project(Path.Combine("Examples", "Two"), Built, References("Passenger.Other", "Passenger.Linq2Db.PostgreSQL"));
        Project("Lib", Built, References("Microsoft.EntityFrameworkCore.Relational", "Microsoft.EntityFrameworkCore.SqlServer"));
        return (root, examples);

        static string References(params string[] ids) => $"  <ItemGroup>\n{string.Concat(ids.Select(id => $"    <PackageReference Include=\"{id}\" />\n"))}  </ItemGroup>\n";
    }

    /// <summary>What a change says of one project it reached that does not restore with it, but why.</summary>
    private static string Unrestored(string project) => PackagesWords.DoNotRestore(Words.Verbatim(project), 1, Words.Verbatim(string.Empty)).English.TrimEnd();

    /// <summary>A file's text with each of its versions moved, every other character as it was.</summary>
    private static string Moved(string text, params (string From, string To)[] moves) =>
        moves.Aggregate(text, (moved, move) => moved.Replace(move.From, move.To, StringComparison.Ordinal));

    /// <summary>A window on the folder with the NuGet window shown; without the C# language server, which nothing here asks
    /// of, so none starts and restores the projects.</summary>
    private MainWindow Open()
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.Perform(AppActions.ShowNuGet);
        Ui.Settle();
        return window;
    }

    /// <summary>The stand-in's package found and chosen, its versions read.</summary>
    private static void Search(NuGetView nuget)
    {
        nuget.Query = "vulnerable";
        Task searched = nuget.RefreshAsync();
        Ui.Landed(() => searched.IsCompleted && nuget.Selected?.Id == Id && nuget.Versions.Count == 3, $"{Id} and its versions: {nuget.Status}");
    }

    /// <summary>A version chosen in the package's version picker, as a person picks it.</summary>
    internal static void Choose(NuGetView nuget, string version)
    {
        ComboBox picker = nuget.GetLogicalDescendants().OfType<ComboBox>().Single(c => c.Name == "Versions");
        picker.SelectedItem = version;
        Ui.Settle();
    }

    private static ProjectModel Named(MainWindow window, string name) => window.Projects.Single(p => p.Name == name);

    /// <summary>A project's line among the chosen package's projects.</summary>
    internal static Panel? Line(NuGetView nuget, string project) => nuget.GetLogicalDescendants().OfType<Panel>()
        .FirstOrDefault(line => line.Children.FirstOrDefault() is ProjectLabel { Text: { } text } && text == project);

    /// <summary>The button of a label on a project's line.</summary>
    internal static Button? Action(NuGetView nuget, string project, string label) =>
        Line(nuget, project)?.GetLogicalDescendants().OfType<Button>().FirstOrDefault(button => (string?)button.Content == label);

    /// <summary>The words on a project's line's buttons, in their columns' order.</summary>
    private static IEnumerable<string> Labels(NuGetView nuget, string project) =>
        Line(nuget, project)?.GetLogicalDescendants().OfType<Button>().Select(b => b.Content).OfType<string>() ?? [];

    /// <summary>Where a part of a project's line starts across the window.</summary>
    private static double LeftOf(NuGetView nuget, Control part) => part.TranslatePoint(default, nuget)?.X ?? double.NaN;

    /// <summary>The version a project's line shows for the chosen package: the one in force there, or nothing.</summary>
    internal static string? ShownVersion(NuGetView nuget, string project) => Line(nuget, project)?.Children.OfType<TextBlock>().FirstOrDefault()?.Text;
}
