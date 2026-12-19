using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Explorer;
using Passenger.App.Packages;
using Passenger.App.ToolWindows;
using Passenger.Core;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>The NuGet window over two projects and a stand-in feed whose VulnerabilityInfo the audit reads, so nothing
/// reaches nuget.org: a package is shown, compared and audited at each of a project's frameworks' versions, a range at the
/// version its restore resolved, else its least, and a change of a pinned version keeps it pinned; a change runs one at a
/// time, the projects' actions disabled meanwhile, one refused says why, and one that failed says so until the person
/// next asks for a list; a version its owner deprecated is marked with why and what to use instead.</summary>
public sealed class NuGetTests : IDisposable
{
    private const string Id = "Passenger.Vulnerable";

    private const string Advisory = "https://github.com/advisories/GHSA-pass-nuget-test";

    /// <summary>The framework of the SDK the tests run on, whose targeting pack it carries, so a project of it restores
    /// from the stand-in alone.</summary>
    private const string Restorable = "net11.0";

    private readonly string folder = TestFolders.Create("nuget-");
    private readonly StandInFeed feed = new();
    private readonly string lib;

    public NuGetTests()
    {
        feed.Add(Id, "1.0.0");
        feed.Add(Id, "1.0.1");
        feed.Add(Id, "1.1.0");
        feed.Advise(Id, 1, Advisory, "[1.0.0, 1.0.1)");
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
        feed.Dispose();
        TestFolders.Delete(folder);
    }

    /// <summary>The NuGet window's lists and Update All across a solution's projects, each change one command of Undo:
    /// a feed that fails partway said, never every package current, a refused project or Stop ending the run with what
    /// was done undoable, a version the final save changed never taken down, a change refused while another runs, and
    /// an edit saved meanwhile kept.</summary>
    [AvaloniaFact]
    public void Packages_are_browsed_and_updated_across_every_project_and_a_change_that_fails_or_is_stopped_loses_no_work()
    {
        Flow.StepApart<NuGetTests>("updates checks on entry filters locally and selects the latest version", t =>
        {
            t.Updates_checks_on_entry_filters_locally_and_selects_the_latest_version();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("updates offers only what a references range or floating version takes and says what it holds back", t =>
        {
            t.Updates_offers_only_what_a_references_range_or_floating_version_takes_and_says_what_it_holds_back();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("updates holds back a version published within the feeds minimum publish age saying why and offers an excepted packages", t =>
        {
            t.Updates_holds_back_a_version_published_within_the_feeds_minimum_publish_age_saying_why_and_offers_an_excepted_packages();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("the solution rows menu manages the solution's packages across every project", t =>
        {
            t.The_solution_rows_menu_manages_the_solutions_packages_across_every_project();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("the package list sorts and filters and lists transitive packages with what brings them in", t =>
        {
            t.The_package_list_sorts_and_filters_and_lists_transitive_packages_with_what_brings_them_in();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("a package under the explorer's dependencies opens to the packages it brings as its restore resolved them", t =>
        {
            t.A_package_under_the_explorers_dependencies_opens_to_the_packages_it_brings_as_its_restore_resolved_them();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("another folder opened with the NuGet window shown lists that folder's packages", t =>
        {
            t.Another_folder_opened_with_the_nuget_window_shown_lists_that_folders_packages();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("update all updates every project even when search hides results and one undo restores them", t =>
        {
            t.Update_all_updates_every_project_even_when_search_hides_results_and_one_undo_restores_them();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("update in all projects moves one package in every project referencing an older version and one undo restores them", t =>
        {
            t.Update_in_all_projects_moves_one_package_in_every_project_referencing_an_older_version_and_one_undo_restores_them();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("update selected moves the updates chosen alone in every project and one undo restores them", t =>
        {
            t.Update_selected_moves_the_updates_chosen_alone_in_every_project_and_one_undo_restores_them();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("updates reports partial feed failure instead of claiming every package is current", t =>
        {
            t.Updates_reports_partial_feed_failure_instead_of_claiming_every_package_is_current();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("update all stops on a refused project and undo restores the earlier success", t =>
        {
            t.Update_all_stops_on_a_refused_project_and_undo_restores_the_earlier_success();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("stopping update all prevents the held package commands from starting", t =>
        {
            t.Stopping_update_all_prevents_the_held_package_commands_from_starting();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("update all stops when a provider check handles an update that fails", t =>
        {
            t.Update_all_stops_when_a_provider_check_handles_an_update_that_fails();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("update all does not downgrade a reference the final save changed to a version", t =>
        {
            t.Update_all_does_not_downgrade_a_reference_changed_by_the_final_save("9.0.0");
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("update all does not downgrade a reference the final save changed to a range", t => t.Update_all_does_not_downgrade_a_reference_changed_by_the_final_save("[9.0.0,10.0.0)"));
        Flow.StepApart<NuGetTests>("update all restores a project whose versions it moved and says when it does not restore", t =>
        {
            t.Update_all_restores_a_project_whose_versions_it_moved_and_says_when_it_does_not_restore();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("while a package change runs the project's actions are disabled and one asked meanwhile is refused saying why", t =>
        {
            t.While_a_package_change_runs_the_projects_actions_are_disabled_and_one_asked_meanwhile_is_refused_saying_why();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("a failed change keeps an edit saved to the project while it ran", t =>
        {
            t.A_failed_change_keeps_an_edit_saved_to_the_project_while_it_ran();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("a change refused as an open file would not save says why and leaves the actions enabled", t =>
        {
            t.A_change_refused_as_an_open_file_would_not_save_says_why_and_leaves_the_actions_enabled();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("an install dotnet writes is named in local history and a save made as it runs stays the person's", t =>
        {
            t.An_install_dotnet_writes_is_named_in_local_history_and_a_save_made_as_it_runs_stays_the_persons();
            OpenWindows.CloseAll();
        });
    }

    /// <summary>Under central package management a package's version moves where the evaluation keeps it (a property,
    /// a nested Directory.Packages.props), every other character kept, as one change set of Local History and one
    /// command of Undo; an edit the person makes to the central file meanwhile stops Update All, which names it, and
    /// Undo never takes it back.</summary>
    [AvaloniaFact]
    public void A_central_version_is_moved_where_its_file_keeps_it_one_command_of_Undo_never_absorbing_the_persons_edit()
    {
        Flow.StepApart<NuGetTests>("update all rechecks shared central versions and preserves one undo", t =>
        {
            t.Update_all_rechecks_shared_central_versions_and_preserves_one_undo();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("update all stops before absorbing a user edit to an open central file", t =>
        {
            t.Update_all_stops_before_absorbing_a_user_edit_to_an_open_central_file();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("update all undo does not absorb a later user save to a shared central file", t =>
        {
            t.Update_all_undo_does_not_absorb_a_later_user_save_to_a_shared_central_file();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("update all over nested central files moves every package through its property and keeps the file's text", t =>
        {
            t.Update_all_over_nested_central_files_moves_every_package_through_its_property_and_keeps_the_files_text();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("update all stopped by an edit to a central file names it and leaves EF Core's set whole", t =>
        {
            t.Update_all_stopped_by_an_edit_to_a_central_file_names_it_and_leaves_ef_cores_set_whole();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("updating a package whose central version is a property moves the property and keeps the file's text", t =>
        {
            t.Updating_a_package_whose_central_version_is_a_property_moves_the_property_and_keeps_the_files_text();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("updating a reference whose version is a property moves the property and leaves the project as it was", t =>
        {
            t.Updating_a_reference_whose_version_is_a_property_moves_the_property_and_leaves_the_project_as_it_was();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("an install under central management is one change set of local history named as the install", t =>
        {
            t.An_install_under_central_management_is_one_change_set_of_local_history_named_as_the_install();
            OpenWindows.CloseAll();
        });
    }

    /// <summary>The audit and its fixes: a version audited as each framework has it in force, referenced or brought in, an
    /// audit page the feed fails said as not read, install and update greyed until the audit answers, a deprecated version
    /// marked with why, a vulnerable one said before install, a fix referencing the fixed version in the framework that gets
    /// the vulnerable one, under central management too, or by Update All, and a referenced package marked for the
    /// vulnerable one it brings in, its fix one click away.</summary>
    [AvaloniaFact]
    public void A_vulnerable_or_deprecated_version_is_audited_as_its_project_gets_it_and_fixed_where_it_is_got()
    {
        Flow.StepApart<NuGetTests>("a pinned version is shown audited and compared as that version and an update keeps it pinned", t =>
        {
            t.A_pinned_version_is_shown_audited_and_compared_as_that_version_and_an_update_keeps_it_pinned();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("a range is shown and audited as the version its restore resolved", t =>
        {
            t.A_range_is_shown_and_audited_as_the_version_its_restore_resolved();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("a package whose version differs by framework shows each and is marked vulnerable when any is", t =>
        {
            t.A_package_whose_version_differs_by_framework_shows_each_and_is_marked_vulnerable_when_any_is();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("a version one framework gets through another package is audited though the project references it in another", t =>
        {
            t.A_version_one_framework_gets_through_another_package_is_audited_though_the_project_references_it_in_another();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("a vulnerability page the feed lists but answers 404 for is said as an audit not read", t =>
        {
            t.A_vulnerability_page_the_feed_lists_but_answers_404_for_is_said_as_an_audit_not_read();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("while the audit is unanswered install and update are greyed saying why until it answers", t =>
        {
            t.While_the_audit_is_unanswered_install_and_update_are_greyed_saying_why_until_it_answers();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("a deprecated version is marked with why and what to use instead and found by its filter", t =>
        {
            t.A_deprecated_version_is_marked_with_why_and_what_to_use_instead_and_found_by_its_filter();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("a package's license project page release notes and dependencies by framework are in its details", t =>
        {
            t.A_packages_license_project_page_release_notes_and_dependencies_by_framework_are_in_its_details();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("a vulnerable version chosen before install is said in the details", t =>
        {
            t.A_vulnerable_version_chosen_before_install_is_said_in_the_details();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("fix on a project's line references the fixed version in the framework that gets the vulnerable one alone", t =>
        {
            t.Fix_on_a_projects_line_references_the_fixed_version_in_the_framework_that_gets_the_vulnerable_one_alone();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("under central management the fix at a project file's mark puts the central version in and references it in that framework alone", t =>
        {
            t.Under_central_management_the_fix_at_a_project_files_mark_puts_the_central_version_in_and_references_it_in_that_framework_alone();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("the updates tab lists a vulnerable version brought in with its fix and update all makes the fix", t =>
        {
            t.The_updates_tab_lists_a_vulnerable_version_brought_in_with_its_fix_and_update_all_makes_the_fix();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("the updates tab lists a fix of a package no project references only with transitive packages", t =>
        {
            t.The_updates_tab_lists_a_fix_of_a_package_no_project_references_only_with_transitive_packages();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("a referenced package is marked for the vulnerable package it brings in on both tabs and its fix references that package", t =>
        {
            t.A_referenced_package_is_marked_for_the_vulnerable_package_it_brings_in_on_both_tabs_and_its_fix_references_that_package();
            OpenWindows.CloseAll();
        });
        Flow.StepApart<NuGetTests>("a shared dependency is marked on each parent and a fix stays in the framework and project that get it", t =>
        {
            t.A_shared_dependency_is_marked_on_each_parent_and_a_fix_stays_in_the_framework_and_project_that_get_it();
            OpenWindows.CloseAll();
        });
    }

    private void Updates_checks_on_entry_filters_locally_and_selects_the_latest_version()
    {
        const string Other = "Passenger.Current";
        feed.Add(Other, "2.0.0");
        feed.Add(Id, "2.0.0-preview.1");
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.0\" /><PackageReference Include=\"{Other}\" Version=\"2.0.0\" /></ItemGroup>");
        MainWindow window = Open();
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
        window.Close();
    }

    /// <summary>The Updates tab reads a reference's version as NuGet does: a pin ("[1.0.0]") is offered nothing newer and a
    /// floating version ("1.*", restored as 1.0.0) the newest its star lets vary, 1.2.0, never 2.0.0; each row says on its
    /// "held back" tag which range keeps 2.0.0 out, the count and Update All take the floating one's update alone, and the
    /// pinned package chosen offers its pin, nothing to update.</summary>
    private void Updates_offers_only_what_a_references_range_or_floating_version_takes_and_says_what_it_holds_back()
    {
        TestProjects.NeedsOwnFeedPacks();
        const string Pinned = "Passenger.Pinned";
        const string Floating = "Passenger.Floating";
        feed.Add(Pinned, "1.0.0");
        feed.Add(Pinned, "2.0.0");
        feed.Add(Floating, "1.0.0");
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Pinned}\" Version=\"[1.0.0]\" /><PackageReference Include=\"{Floating}\" Version=\"1.*\" /></ItemGroup>");
        Restore.Run(lib);
        feed.Add(Floating, "1.2.0");
        feed.Add(Floating, "2.0.0");
        MainWindow window = Open();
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
        Ui.Click(nuget.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, "Update All")));
        Ui.Landed(() => !nuget.IsBusy && nuget.Rows.Count == 2 && nuget.Rows.All(r => r.MovesTo is null), $"the floating version's update: {nuget.Status}\n{nuget.Log}");
        Assert.True(File.ReadAllText(lib) == before, $"Update All rewrote 1.* or [1.0.0]:\n{File.ReadAllText(lib)}\n{nuget.Log}");
        Assert.Equal([$"{Floating} 1.2.0 -> none (2.0.0 is outside 1.* in Lib)", $"{Pinned} 1.0.0 -> none (2.0.0 is outside [1.0.0] in Lib)"],
            nuget.Rows.Select(Said));
        window.Close();
    }

    /// <summary>A feed of a minimum publish age (nuget.config's minPublishAgeHours, 72 hours here) has a search list and the
    /// Updates tab hold back a version it published two hours ago, the row's "held back" tag saying when and the feed's age,
    /// and the package chosen offering what the project has, while a package its minPublishAgeExceptions name is offered
    /// that new version at once, as NuGet's own choice of a version reads them.</summary>
    private void Updates_holds_back_a_version_published_within_the_feeds_minimum_publish_age_saying_why_and_offers_an_excepted_packages()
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
        Restore.Run(lib);
        MainWindow window = Open();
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
        window.Close();
    }

    /// <summary>The solution's row offers Manage NuGet Packages for Solution, which a project's row does not: it shows the
    /// NuGet window over every project, a project it was narrowed to let go.</summary>
    private void The_solution_rows_menu_manages_the_solutions_packages_across_every_project()
    {
        const string Other = "Passenger.Other";
        feed.Add(Other, "1.0.0");
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.1.0\" /></ItemGroup>");
        Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Other}\" Version=\"1.0.0\" /></ItemGroup>");
        File.WriteAllText(Path.Combine(folder, "Shop.slnx"), "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"Lib/Lib.csproj\" />\n</Solution>\n");
        MainWindow window = Ui.OpenFolder(Path.Combine(folder, "Shop.slnx"), languageServer: false);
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
        window.Close();
    }

    private void The_package_list_sorts_and_filters_and_lists_transitive_packages_with_what_brings_them_in()
    {
        const string Charts = "Passenger.Charts";
        const string Other = "Passenger.Other";
        feed.Add(Charts, "1.0.0", (Id, "1.0.0"));
        feed.Add(Other, "1.0.0");
        Project("Lib", Restorable, $"<ItemGroup><PackageReference Include=\"{Charts}\" Version=\"1.0.0\" /></ItemGroup>");
        string app = Project("App", Restorable,
            $"<ItemGroup><PackageReference Include=\"{Other}\" Version=\"1.0.0\" /><ProjectReference Include=\"../Lib/Lib.csproj\" /></ItemGroup>");
        Restore.Run(Passenger.Core.PathNames.Canonical(app));
        MainWindow window = Open();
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
        window.Close();
    }

    /// <summary>The Explorer's Dependencies of a project, read from its restore with no restore of their own: a package opens
    /// to the packages it brings, by the versions resolved, those in turn, one reached twice shown each time, one resolved
    /// newer than its package asks saying what was asked; and a restore written later, by whatever ran it, shows anew in
    /// the rows open, which stay open.</summary>
    private void A_package_under_the_explorers_dependencies_opens_to_the_packages_it_brings_as_its_restore_resolved_them()
    {
        const string Charts = "Passenger.Charts";
        const string Drawing = "Passenger.Drawing";
        feed.Add(Drawing, "1.0.0", (Id, "1.0.0"));
        feed.Add(Charts, "1.0.0", (Drawing, "1.0.0"), (Id, "1.0.0"));
        string references = $"<ItemGroup><PackageReference Include=\"{Charts}\" Version=\"1.0.0\" /><PackageReference Include=\"{Id}\" Version=\"1.1.0\" /></ItemGroup>";
        string project = Project("Lib", Restorable, references);
        Restore.Run(Passenger.Core.PathNames.Canonical(project));
        File.WriteAllText(Path.Combine(folder, "Shop.slnx"), "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"Lib/Lib.csproj\" />\n</Solution>\n");
        int restoring = feed.Requests.Count;
        MainWindow window = Ui.OpenFolder(Path.Combine(folder, "Shop.slnx"), languageServer: false);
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

        File.WriteAllText(project, File.ReadAllText(project).Replace("1.1.0", "1.0.1", StringComparison.Ordinal));
        Restore.Run(Passenger.Core.PathNames.Canonical(project));
        Ui.WaitFor(() => window.ExplorerView.Tree.Rows.Count(r => r.Name == Id && r.Detail?.English == "1.0.1 · asked ≥ 1.0.0") == 2,
            () => $"the open rows to show the restore written since: [{string.Join(", ", window.ExplorerView.Tree.Rows.Select(r => $"{r.Name} {r.Detail}"))}]");
        Assert.True(window.ExplorerView.Tree.Rows.Where(r => r.Name is Charts or Drawing).All(r => r.IsExpanded),
            $"Reading the restore again closed {Charts} or {Drawing}");
        window.Close();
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
    private static void ChoosePackage(NuGetView nuget, PackageRow row)
    {
        Ui.Click(Ui.Row(nuget.PackageList, row));
        Ui.Settle();
        Assert.Equal(row.Id, nuget.Selected?.Id);
    }

    private static void ChoosePackage(NuGetView nuget, string id) =>
        ChoosePackage(nuget, nuget.Rows.FirstOrDefault(r => r.Id == id) ?? throw new Xunit.Sdk.XunitException($"NuGet lists no {id}: [{string.Join(", ", nuget.Rows.Select(r => r.Id))}]"));

    private void Update_all_updates_every_project_even_when_search_hides_results_and_one_undo_restores_them()
    {
        const string Other = "Passenger.Other";
        feed.Add(Other, "1.0.0");
        feed.Add(Other, "1.2.0");
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"[1.0.0, 2.0.0)\" /></ItemGroup>");
        string app = Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Other}\" Version=\"1.0.0\" /></ItemGroup>");
        string beforeLib = File.ReadAllText(lib);
        string beforeApp = File.ReadAllText(app);
        MainWindow window = Open();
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
        window.Close();
    }

    /// <summary>Update in All Projects, from a package's row menu in the Packages tab: the version picked put in Lib and
    /// App, which reference older ones, Tools, which has it, and Lib's other package left as they were, one Undo taking
    /// both back; its button then greyed, saying every project has it.</summary>
    private void Update_in_all_projects_moves_one_package_in_every_project_referencing_an_older_version_and_one_undo_restores_them()
    {
        const string Other = "Passenger.Other";
        feed.Add(Other, "1.0.0");
        feed.Add(Other, "1.2.0");
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.0\" /><PackageReference Include=\"{Other}\" Version=\"1.0.0\" /></ItemGroup>");
        string app = Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.1\" /></ItemGroup>");
        string tools = Project("Tools", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.1.0\" /></ItemGroup>");
        (string Lib, string App, string Tools) before = (File.ReadAllText(lib), File.ReadAllText(app), File.ReadAllText(tools));
        MainWindow window = Open();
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
        window.Close();
    }

    /// <summary>Update Selected in the Updates tab: two of its three updates chosen by a click and a Shift-click, each moved
    /// in every project referencing it, the third left in both, one Undo taking both projects back.</summary>
    private void Update_selected_moves_the_updates_chosen_alone_in_every_project_and_one_undo_restores_them()
    {
        const string Other = "Passenger.Other";
        const string Third = "Passenger.Third";
        feed.Add(Other, "1.0.0");
        feed.Add(Other, "1.2.0");
        feed.Add(Third, "1.0.0");
        feed.Add(Third, "1.5.0");
        Project("Lib", TestProjects.Framework,
            $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.1\" /><PackageReference Include=\"{Other}\" Version=\"1.0.0\" /><PackageReference Include=\"{Third}\" Version=\"1.0.0\" /></ItemGroup>");
        string app = Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.1\" /><PackageReference Include=\"{Other}\" Version=\"1.0.0\" /></ItemGroup>");
        (string Lib, string App) before = (File.ReadAllText(lib), File.ReadAllText(app));
        MainWindow window = Open();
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
        window.Close();
    }

    private void Updates_reports_partial_feed_failure_instead_of_claiming_every_package_is_current()
    {
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.1.0\" /></ItemGroup>");
        string config = Path.Combine(folder, "nuget.config");
        File.WriteAllText(config, File.ReadAllText(config).Replace("</packageSources>",
            "<add key=\"unavailable\" value=\"http://127.0.0.1:1/v3/index.json\" allowInsecureConnections=\"true\" /></packageSources>", StringComparison.Ordinal));
        MainWindow window = Open();
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().SingleOrDefault(b => Equals(b.Content, "Updates"))
            ?? throw new Xunit.Sdk.XunitException("NuGet has no Updates tab"));
        Assert.Empty(nuget.Rows);
        Assert.Contains("unavailable", nuget.Status, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("No updates found", nuget.Status, StringComparison.OrdinalIgnoreCase);
        Assert.True(nuget.ListSays == "No updates found",
            $"The Updates tab's list says \"{nuget.ListSays}\" once a check a feed left incomplete ended, beside \"{nuget.Status}\"");
        window.Close();
    }

    private void Update_all_rechecks_shared_central_versions_and_preserves_one_undo()
    {
        TestProjects.NeedsOwnFeedPacks();
        File.WriteAllText(Path.Combine(folder, "Directory.Packages.props"), $"<Project><PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally></PropertyGroup><ItemGroup><PackageVersion Include=\"{Id}\" Version=\"[1.0.0, 2.0.0)\" /></ItemGroup></Project>");
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" /></ItemGroup>");
        Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" /></ItemGroup>");
        string props = Path.Combine(folder, "Directory.Packages.props");
        string original = File.ReadAllText(props);
        MainWindow window = Open();
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().Single(b => Equals(b.Content, "Updates")));
        Ui.Click(nuget.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, "Update All")));
        Assert.True(File.ReadAllText(props).Contains("Version=\"[1.1.0, 2.0.0)\"", StringComparison.Ordinal),
            $"Central version was not updated within its range: {nuget.Status}\n{nuget.Log}\n{File.ReadAllText(props)}");
        Assert.Empty(nuget.Rows);
        MigrationsTests.UndoFromExplorer(window, lib);
        Assert.Equal(original, File.ReadAllText(props));
        window.Close();
    }

    private void Update_all_stops_on_a_refused_project_and_undo_restores_the_earlier_success()
    {
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.0\" /></ItemGroup>");
        string app = Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.0\" /></ItemGroup>");
        string originalLib = File.ReadAllText(lib);
        string originalApp = File.ReadAllText(app);
        MainWindow window = Open();
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().Single(b => Equals(b.Content, "Updates")));
        int saves = 0;
        nuget.Packages.SaveFirst = (_, _) => Task.FromResult<Words?>(++saves == 3 ? Words.Verbatim("Lib could not be saved") : null);
        Ui.Click(nuget.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, "Update All")));
        Assert.True(File.ReadAllText(app).Contains("1.1.0", StringComparison.Ordinal), $"App was not updated: {nuget.Status}\n{nuget.Log}");
        Assert.Equal(originalLib, File.ReadAllText(lib));
        Assert.Contains("Lib could not be saved", nuget.Status, StringComparison.Ordinal);
        MigrationsTests.UndoFromExplorer(window, app);
        Assert.Equal(originalApp, File.ReadAllText(app));
        window.Close();
    }

    private void Stopping_update_all_prevents_the_held_package_commands_from_starting()
    {
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.0\" /></ItemGroup>");
        string original = File.ReadAllText(lib);
        MainWindow window = Open();
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().Single(b => Equals(b.Content, "Updates")));
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task reached = nuget.Packages.HoldNextChange(release.Task);
        Button all = nuget.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, "Update All"));
        Ui.Click(all, settle: false);
        try
        {
            Ui.PumpUntil(() => reached.IsCompleted, "Update All waiting before its first command");
            Assert.False(all.IsEnabled);
            window.Perform(AppActions.Stop);
        }
        finally
        {
            release.TrySetResult();
        }
        Ui.Settle();
        Assert.Equal(original, File.ReadAllText(lib));
        Assert.Contains("Stopped", nuget.Status, StringComparison.OrdinalIgnoreCase);
        window.Close();
    }

    private void Update_all_stops_when_a_provider_check_handles_an_update_that_fails()
    {
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.0\" /></ItemGroup>");
        Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.0\" /></ItemGroup>");
        string original = File.ReadAllText(lib);
        MainWindow window = Open();
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().Single(b => Equals(b.Content, "Updates")));
        nuget.BeforeInstall = async (project, id, version, recording, _) =>
        {
            await nuget.Packages.InstallSetAsync(project, [(id, version), ("Passenger.Missing", "1.0.0")], recording);
            return false;
        };
        Ui.Click(nuget.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, "Update All")));
        Assert.Equal(original, File.ReadAllText(lib));
        Assert.Contains("failed", nuget.Status, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Lib…", nuget.Log, StringComparison.Ordinal);
        window.Close();
    }

    private void Update_all_does_not_downgrade_a_reference_changed_by_the_final_save(string changedVersion)
    {
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.0\" /></ItemGroup>");
        Restore.Run(lib);
        Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" Version=\"1.0.0\" /></ItemGroup>");
        MainWindow window = Open();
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
        Ui.Click(nuget.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, "Update All")));
        Assert.True(File.ReadAllText(lib).Contains(changedVersion, StringComparison.Ordinal), $"The final save's newer version was overwritten: {nuget.Status}\n{nuget.Log}");
        window.Close();
    }

    private void Update_all_stops_before_absorbing_a_user_edit_to_an_open_central_file()
    {
        const string Other = "Passenger.Other";
        feed.Add(Other, "1.0.0");
        feed.Add(Other, "1.2.0");
        string props = Path.Combine(folder, "Directory.Packages.props");
        File.WriteAllText(props, $"<Project><PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally><Description>Before</Description></PropertyGroup><ItemGroup><PackageVersion Include=\"{Id}\" Version=\"1.0.0\" /><PackageVersion Include=\"{Other}\" Version=\"1.0.0\" /></ItemGroup></Project>");
        Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" /></ItemGroup>");
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Other}\" /></ItemGroup>");
        MainWindow window = Open();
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
        window.Close();
    }

    private void Update_all_undo_does_not_absorb_a_later_user_save_to_a_shared_central_file()
    {
        string props = Path.Combine(folder, "Directory.Packages.props");
        File.WriteAllText(props, $"<Project><PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally></PropertyGroup><ItemGroup><PackageVersion Include=\"{Id}\" Version=\"1.0.0\" /></ItemGroup></Project>");
        Project("Lib", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" /></ItemGroup>");
        Project("App", TestProjects.Framework, $"<ItemGroup><PackageReference Include=\"{Id}\" /></ItemGroup>");
        MainWindow window = Open();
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
        Ui.Click(nuget.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, "Update All")));
        Assert.Contains("9.0.0", File.ReadAllText(props), StringComparison.Ordinal);
        Passenger.App.Editors.CommandHistory.Command command = window.EditorArea.Commands.ToUndo(null)
            ?? throw new Xunit.Sdk.XunitException("Update All recorded no Undo command");
        Passenger.Core.Words? blocked = Ui.Landed(window.EditorArea.Commands.BlockedAsync(command, redo: false), "whether Undo preserves the later user save");
        Assert.NotNull(blocked);
        window.Close();
    }

    /// <summary>Update All over a folder whose examples keep a Directory.Packages.props of their own importing the root's
    /// (<see cref="Nested"/>): a project under the examples' file moves versions the root's holds, which never stops the run
    /// as an edit of the person's; a version kept in a property moves the property, so the packages sharing it move with
    /// it; each file is as it was but for the versions moved, its blank lines and final newline kept; and Lib, whose
    /// versions App's change moved, is restored with them as the run reaches it.</summary>
    private void Update_all_over_nested_central_files_moves_every_package_through_its_property_and_keeps_the_files_text()
    {
        (string root, string examples) = Nested();
        string rootBefore = File.ReadAllText(root);
        string examplesBefore = File.ReadAllText(examples);
        MainWindow window = Open();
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
        window.Close();
    }

    /// <summary>The person's edit of a central file Update All wrote stops the run before the next project, naming that
    /// file among the folder's two of the name; EF Core's packages moved before it are the whole set, those of a project the
    /// run never reached among them, never half at the new version.</summary>
    private void Update_all_stopped_by_an_edit_to_a_central_file_names_it_and_leaves_ef_cores_set_whole()
    {
        (string root, string examples) = Nested();
        string unwritten = File.ReadAllText(examples);
        const string Edit = "  <!-- the person's -->\r\n</Project>";
        MainWindow window = Open();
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
        window.Close();
    }

    /// <summary>A single package's update, of one whose version the examples' file keeps in a property, moves the property,
    /// so the package sharing it moves too, and leaves every other byte of the file as it was.</summary>
    private void Updating_a_package_whose_central_version_is_a_property_moves_the_property_and_keeps_the_files_text()
    {
        (string root, string examples) = Nested();
        string rootBefore = File.ReadAllText(root);
        string examplesBefore = File.ReadAllText(examples);
        MainWindow window = Open();
        NuGetView nuget = window.NuGet;
        PackageOutcome outcome = Ui.Landed(nuget.Packages.InstallAsync(Named(window, "One"), "Passenger.Linq2Db.ClickHouse", "1.1.0"), "One's update of Passenger.Linq2Db.ClickHouse");
        Assert.True(outcome.Done, $"The update failed: {outcome.Failure("failed")}\n{nuget.Log}");
        Assert.True(File.ReadAllText(examples) == Moved(examplesBefore, (">1.0.0<", ">1.1.0<")),
            $"The update did not move Linq2DbVersion alone, leaving the examples' Directory.Packages.props as:\n{File.ReadAllText(examples)}");
        Assert.Equal(rootBefore, File.ReadAllText(root));
        window.Close();
    }

    /// <summary>Update All moving Linq2DbVersion, which Examples/Three's only package shares at a version no feed holds,
    /// restores Three at the run's end though no update names it, and says it does not restore, rather than leave that
    /// for the next build.</summary>
    private void Update_all_restores_a_project_whose_versions_it_moved_and_says_when_it_does_not_restore()
    {
        (_, string examples) = Nested();
        feed.Add("Passenger.Linq2Db.SqlServer", "1.0.0");
        File.WriteAllText(examples, File.ReadAllText(examples).Replace("    <PackageVersion Include=\"Passenger.Other\"",
            "    <PackageVersion Include=\"Passenger.Linq2Db.SqlServer\" Version=\"$(Linq2DbVersion)\" />\r\n    <PackageVersion Include=\"Passenger.Other\"", StringComparison.Ordinal));
        Project(Path.Combine("Examples", "Three"), "net11.0", "  <ItemGroup>\n    <PackageReference Include=\"Passenger.Linq2Db.SqlServer\" />\n  </ItemGroup>\n");
        MainWindow window = Open();
        NuGetView nuget = window.NuGet;
        Ui.Click(nuget.Tabs.GetLogicalDescendants().OfType<ToggleButton>().Single(b => Equals(b.Content, "Updates")));
        Ui.Click(nuget.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, "Update All")));
        Assert.True(nuget.Status.Contains("Three does not restore with the versions the run moved", StringComparison.Ordinal),
            $"Update All, having moved Linq2DbVersion to a version Passenger.Linq2Db.SqlServer lacks, says \"{nuget.Status}\", not that Three does not restore:\n{nuget.Log}");
        window.Close();
    }

    /// <summary>Without central package management, an update of a package whose reference's version is a property of
    /// Directory.Build.props moves the property where it is set, never writing a version into the project, so the other
    /// project's package sharing it moves too; every other character of both files is as it was.</summary>
    private void Updating_a_reference_whose_version_is_a_property_moves_the_property_and_leaves_the_project_as_it_was()
    {
        const string Other = "Passenger.Other";
        feed.Add(Other, "1.0.0");
        feed.Add(Other, "1.1.0");
        string build = Path.Combine(folder, "Directory.Build.props");
        File.WriteAllText(build, "<Project>\r\n\r\n  <PropertyGroup>\r\n    <SharedVersion>1.0.0</SharedVersion>\r\n  </PropertyGroup>\r\n\r\n</Project>\r\n");
        Project("Lib", "net11.0", $"\n  <ItemGroup>\n    <PackageReference Include=\"{Id}\" Version=\"$(SharedVersion)\" />\n  </ItemGroup>\n\n");
        Project("App", "net11.0", $"  <ItemGroup>\n    <PackageReference Include=\"{Other}\" Version=\"$(SharedVersion)\" />\n  </ItemGroup>\n");
        string buildBefore = File.ReadAllText(build);
        string libBefore = File.ReadAllText(lib);
        MainWindow window = Open();
        NuGetView nuget = window.NuGet;
        PackageOutcome outcome = Ui.Landed(nuget.Packages.InstallAsync(Named(window, "Lib"), Id, "1.1.0"), $"Lib's update of {Id}");
        Assert.True(outcome.Done, $"The update failed: {outcome.Failure("failed")}\n{nuget.Log}");
        Assert.True(File.ReadAllText(lib) == libBefore, $"The update wrote into Lib.csproj, where its version is $(SharedVersion):\n{File.ReadAllText(lib)}");
        Assert.True(File.ReadAllText(build) == Moved(buildBefore, (">1.0.0<", ">1.1.0<")),
            $"The update did not move SharedVersion alone, leaving Directory.Build.props as:\n{File.ReadAllText(build)}");
        window.Close();
    }

    /// <summary>A project pinning the vulnerable 1.0.0 ("[1.0.0]") has it shown as 1.0.0 and marked, is offered the fix as
    /// an Update and nothing for 1.0.0 itself, and the Update pins 1.0.1, never turning the pin into a minimum.</summary>
    private void A_pinned_version_is_shown_audited_and_compared_as_that_version_and_an_update_keeps_it_pinned()
    {
        Project("Lib", TestProjects.Framework, $"  <ItemGroup>\n    <PackageReference Include=\"{Id}\" Version=\"[1.0.0]\" />\n  </ItemGroup>\n");
        MainWindow window = Open();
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

        Choose(nuget, "1.0.0");
        Assert.True(Labels(nuget, "Lib").SequenceEqual(["Remove"]), $"The version Lib pins is offered as [{string.Join(", ", Labels(nuget, "Lib"))}]");
        Choose(nuget, "1.0.1");
        Ui.Click(Action(nuget, "Lib", "Update")!, settle: false);
        Ui.Landed(() => !nuget.IsBusy && ShownVersion(nuget, "Lib") == "1.0.1", $"Lib updated to 1.0.1:\n{nuget.Log}");
        Assert.True(File.ReadAllText(lib).Contains($"Include=\"{Id}\" Version=\"[1.0.1]\"", StringComparison.Ordinal),
            $"The update of a pinned version did not pin the new one:\n{File.ReadAllText(lib)}");
        Assert.False(nuget.Selected?.IsVulnerable, "The package pinned to 1.0.1, which fixes 1.0.0, is still marked vulnerable");
        window.Close();
    }

    /// <summary>A range whose least no feed holds ("[0.9.0, 2.0.0)") is shown and audited as the 1.0.0 its restore
    /// resolved, read from the project's project.assets.json, and offered the fix as an Update.</summary>
    private void A_range_is_shown_and_audited_as_the_version_its_restore_resolved()
    {
        TestProjects.NeedsOwnFeedPacks();
        Project("Lib", TestProjects.Framework, $"  <ItemGroup>\n    <PackageReference Include=\"{Id}\" Version=\"[0.9.0, 2.0.0)\" />\n  </ItemGroup>\n");
        Restore.Run(lib);
        MainWindow window = Open();
        NuGetView nuget = window.NuGet;
        Ui.Landed(() => nuget.Selected?.Id == Id && nuget.Versions.Count == 3, $"{Id} listed as installed, and its versions: {nuget.Status}");
        Assert.True(ShownVersion(nuget, "Lib") == "1.0.0" && nuget.Selected!.IsVulnerable,
            $"Lib's [0.9.0, 2.0.0), restored as 1.0.0, is shown as {ShownVersion(nuget, "Lib")}, {(nuget.Selected!.IsVulnerable ? "marked" : "unmarked")}");
        Assert.True(nuget.ChosenVersion == "1.0.1" && Action(nuget, "Lib", "Update") is not null,
            $"The window offers {nuget.ChosenVersion} as [{string.Join(", ", Labels(nuget, "Lib"))}], not 1.0.1 as an Update");
        window.Close();
    }

    /// <summary>A project built for two frameworks, the package at 1.1.0 for its first and at a vulnerable 1.0.0 for its
    /// second, shows both versions on its line, marked, the package's row and the status counting it vulnerable, and
    /// offers the version that fixes it as what it is for every framework, whose references move together: a downgrade
    /// naming net11.0, which it takes down from 1.1.0, never a plain Update.</summary>
    private void A_package_whose_version_differs_by_framework_shows_each_and_is_marked_vulnerable_when_any_is()
    {
        Project("Lib", $"net11.0;{TestProjects.Framework}",
            $"  <ItemGroup Condition=\"'$(TargetFramework)' == 'net11.0'\">\n    <PackageReference Include=\"{Id}\" Version=\"1.1.0\" />\n  </ItemGroup>\n"
            + $"  <ItemGroup Condition=\"'$(TargetFramework)' == '{TestProjects.Framework}'\">\n    <PackageReference Include=\"{Id}\" Version=\"1.0.0\" />\n  </ItemGroup>\n");
        MainWindow window = Open();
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
        window.Close();
    }

    /// <summary>While another asker's change of Lib (an agent's, Migrations') runs, the NuGet window's Install on App is
    /// disabled, and a change the window asks for meanwhile is refused saying what is under way, not dropped unsaid; once
    /// the first change ends, App's Install is enabled again.</summary>
    private void While_a_package_change_runs_the_projects_actions_are_disabled_and_one_asked_meanwhile_is_refused_saying_why()
    {
        MainWindow window = Open();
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
        window.Close();
    }

    /// <summary>A change that fails puts back only what it wrote: an edit to Lib.csproj typed and saved while the change
    /// waited is kept, never written over by the bytes read before the change, and the change's words say it was left as
    /// saved.</summary>
    private void A_failed_change_keeps_an_edit_saved_to_the_project_while_it_ran()
    {
        Project("Lib", TestProjects.Framework, "  <PropertyGroup>\n    <Description>Before</Description>\n  </PropertyGroup>\n");
        MainWindow window = Open();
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
        window.Close();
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
    private void An_install_dotnet_writes_is_named_in_local_history_and_a_save_made_as_it_runs_stays_the_persons()
    {
        Project("Lib", Restorable, string.Empty);
        Project("App", Restorable, string.Empty);
        string notes = Path.Combine(folder, "Notes.txt");
        File.WriteAllText(notes, "a note\n");
        MainWindow window = Open();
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
        window.Close();
    }

    /// <summary>Another folder opened in the window while the NuGet window is shown has that folder's packages listed in
    /// place of the last folder's, whose rows never stay to be acted on against the new folder's projects.</summary>
    private void Another_folder_opened_with_the_nuget_window_shown_lists_that_folders_packages()
    {
        const string Other = "Passenger.Other";
        feed.Add(Other, "2.0.0");
        Project("Lib", TestProjects.Framework, $"  <ItemGroup>\n    <PackageReference Include=\"{Id}\" Version=\"1.0.1\" />\n  </ItemGroup>\n");
        string second = TestFolders.Create("nuget-other-");
        try
        {
            File.Copy(Path.Combine(folder, "nuget.config"), Path.Combine(second, "nuget.config"));
            Directory.CreateDirectory(Path.Combine(second, "Tool"));
            File.WriteAllText(Path.Combine(second, "Tool", "Tool.csproj"), $"<Project Sdk=\"Microsoft.NET.Sdk\">\n  <PropertyGroup>\n    <TargetFramework>{TestProjects.Framework}</TargetFramework>\n"
                + $"  </PropertyGroup>\n  <ItemGroup>\n    <PackageReference Include=\"{Other}\" Version=\"2.0.0\" />\n  </ItemGroup>\n</Project>\n");
            MainWindow window = Open();
            NuGetView nuget = window.NuGet;
            Ui.Landed(() => nuget.Rows is [{ Id: Id }], $"{Id}, the first folder's package, listed");

            window.OpenFolder(second);
            Ui.Settle();
            Assert.True(window.NuGet == nuget && nuget.Rows is [{ Id: Other }] && nuget.Status == "1 package installed",
                $"With the other folder open the NuGet window lists [{string.Join(", ", nuget.Rows.Select(r => r.Id))}] saying \"{nuget.Status}\", not {Other}, its own package");
            Assert.True(ShownVersion(nuget, "Tool") == "2.0.0" && Line(nuget, "Lib") is null,
                $"{Other}'s projects are listed as Tool at {ShownVersion(nuget, "Tool") ?? "nothing"}{(Line(nuget, "Lib") is null ? string.Empty : " and the last folder's Lib")}");
            window.Close();
        }
        finally
        {
            TestFolders.Delete(second);
        }
    }

    /// <summary>A change refused because an open file would not save (Windows refuses a write to a file another program
    /// holds, stood in for here) says why in the window's status, never "Working…" left unexplained, and leaves the
    /// projects' actions enabled and the project as it was.</summary>
    private void A_change_refused_as_an_open_file_would_not_save_says_why_and_leaves_the_actions_enabled()
    {
        const string Unsaved = "Program.cs could not be saved: The process cannot access the file because it is being used by another process.";
        MainWindow window = Open();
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
        window.Close();
    }

    /// <summary>A feed whose VulnerabilityInfo lists a page of advisories it answers 404 for has its audit read as failed,
    /// never as no advisories: the window's status says the vulnerabilities are unknown, naming the feed, rather than count
    /// the vulnerable 1.0.0 as safe.</summary>
    private void A_vulnerability_page_the_feed_lists_but_answers_404_for_is_said_as_an_audit_not_read()
    {
        feed.AdvisoriesGone = true;
        Project("Lib", TestProjects.Framework, $"  <ItemGroup>\n    <PackageReference Include=\"{Id}\" Version=\"1.0.0\" />\n  </ItemGroup>\n");
        MainWindow window = Open();
        NuGetView nuget = window.NuGet;
        const string Said = "1 package installed; vulnerabilities unknown: stand-in did not answer";
        Ui.Landed(() => nuget.Selected?.Id == Id, $"{Id} listed as installed");
        Assert.True(nuget.Status == Said, $"With the feed's page of advisories not there, the status says \"{nuget.Status}\", not that the vulnerabilities are unknown");
        Assert.True(feed.Requests.Any(r => r.Path.EndsWith("/vulnerabilities/base.json", StringComparison.Ordinal)), "The audit never asked for the page the feed lists");
        Assert.False(nuget.Selected!.IsVulnerable, "A package was marked from advisories that were never read");
        window.Close();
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

    /// <summary>A package version's own metadata, from a local feed, is in its details: its license, project page (opened in
    /// the browser) and release notes; its dependencies of the framework the projects take, a vulnerable one marked, the
    /// other frameworks folded until asked; a version stating none says so, and one whose feed is gone says why.</summary>
    private void A_packages_license_project_page_release_notes_and_dependencies_by_framework_are_in_its_details()
    {
        const string Rich = "Passenger.Rich";
        const string Plain = "Passenger.Plain";
        const string Gone = "Passenger.Gone";
        const string Page = "https://passenger.invalid/rich";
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
        Assert.Equal(["License:", "MIT OR Apache-2.0"], Texts(Named<Panel>(about, "License")!.GetLogicalDescendants()));
        Assert.Equal(["Release notes:", "Faster reads."], Texts(Named<Panel>(about, "ReleaseNotes")!.GetLogicalDescendants()));
        Button page = Named<Panel>(about, "ProjectPage")!.GetLogicalDescendants().OfType<Button>().Single();
        Assert.Equal([Page], Texts(page.GetLogicalDescendants()));
        Ui.Click(page);
        Assert.Equal(Page, Assert.Single(window.Browsed).AbsoluteUri.TrimEnd('/'));

        Panel requires = Named<Panel>(nuget, "Dependencies")!;
        Panel folded = Named<Panel>(requires, "OtherFrameworks")!;
        string[] shown = [.. Texts(requires.GetLogicalDescendants().Where(c => !folded.IsLogicalAncestorOf(c) && c != folded))];
        Assert.True(shown.SequenceEqual(["Dependencies", TestProjects.Framework, Id, "1.0.0 or later", "Passenger.Helper", "2.0.0", "Show 2 other frameworks"]) && !folded.IsVisible,
            $"{Rich}'s dependencies show [{string.Join(" | ", shown)}], other frameworks {(folded.IsVisible ? "open" : "folded")}");
        Ui.WaitFor(() => Named<Panel>(nuget, "Dependencies")!.GetLogicalDescendants().OfType<RowIcon>().Any(i => i.IsVisible && ToolTip.GetTip(i) is string tip && tip.StartsWith("Known security vulnerability in 1.0.0", StringComparison.Ordinal)),
            () => $"{Id} 1.0.0, a dependency the audit knows vulnerable, is unmarked: {nuget.Status}");
        requires = Named<Panel>(nuget, "Dependencies")!;
        Ui.Click(Named<Button>(requires, "ShowOtherFrameworks")!);
        folded = Named<Panel>(requires, "OtherFrameworks")!;
        Assert.True(folded.IsVisible && Texts(folded.GetLogicalDescendants()).SequenceEqual(["netstandard2.0", "Passenger.Helper", "[1.0.0, 2.0.0)", "net462", "No dependencies"]),
            $"The other frameworks show [{string.Join(" | ", Texts(folded.GetLogicalDescendants()))}] once opened");
        Assert.Equal("Hide other frameworks", Named<Button>(requires, "ShowOtherFrameworks")!.Content);

        Find(nuget, Plain);
        Ui.WaitFor(() => Named<TextBlock>(nuget, "StatesNothing") is { IsVisible: true }, () => $"{Plain}'s details don't say it states nothing: [{string.Join(" | ", Texts(nuget.GetLogicalDescendants()))}]");
        Assert.Equal("This version states no license, project page, release notes or dependencies.", Named<TextBlock>(nuget, "StatesNothing")!.Text);
        Assert.False(Named<Panel>(nuget, "Dependencies") is { IsVisible: true }, $"{Plain}, depending on nothing, shows a Dependencies title");

        Find(nuget, Gone);
        TestFolders.Delete(gone);
        Choose(nuget, "1.0.0");
        Ui.WaitFor(() => Named<TextBlock>(nuget, "DetailsUnread") is { IsVisible: true }, () => $"{Gone} 1.0.0's details, its feed gone, say nothing of why: [{string.Join(" | ", Texts(nuget.GetLogicalDescendants()))}]");
        Assert.StartsWith("Its license and dependencies couldn't be read from gone: ", Named<TextBlock>(nuget, "DetailsUnread")!.Text, StringComparison.Ordinal);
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

    /// <summary>A project built for two frameworks that references the package at the safe 1.0.1 in one and gets the
    /// vulnerable, deprecated 1.0.0 through Passenger.Charts in the other has that 1.0.0 audited and its deprecation read:
    /// the package's row is marked and tagged, the status counts it, the project's line shows both versions, its mark naming
    /// the framework and what brings 1.0.0 in, and the details say the advisory and the version that fixes it, chosen.</summary>
    private void A_version_one_framework_gets_through_another_package_is_audited_though_the_project_references_it_in_another()
    {
        const string Charts = "Passenger.Charts";
        const string Known = "Known security vulnerability in 1.0.0. It could be exploited in certain scenarios. See the advisories below for details.";
        feed.Add(Charts, "1.0.0", (Id, "1.0.0"));
        feed.Deprecate(Id, "1.0.0", ["CriticalBugs"], "Take 1.0.1.");
        Project("Lib", $"{Restorable};{TestProjects.Framework}",
            $"  <ItemGroup>\n    <PackageReference Include=\"{Charts}\" Version=\"1.0.0\" />\n  </ItemGroup>\n"
            + $"  <ItemGroup Condition=\"'$(TargetFramework)' == '{Restorable}'\">\n    <PackageReference Include=\"{Id}\" Version=\"1.0.1\" />\n  </ItemGroup>\n");
        // By its real path, as the window reads it: a restore through TMPDIR's /var link writes another assets file.
        Restore.Run(Passenger.Core.PathNames.Canonical(lib));
        MainWindow window = Open();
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
        window.Close();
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

    /// <summary>A project built for two frameworks that references the package at 1.1.0 in net11.0 and gets the vulnerable
    /// 1.0.0 through Passenger.Charts in the other has Fix on its line beside the mark: one click references 1.0.1, which
    /// fixes it, in that framework alone, where Downgrade would move net11.0's reference, and the restore it ends with
    /// resolves 1.0.1 there, net11.0's 1.1.0 and its reference as they were; the package is no longer marked.</summary>
    private void Fix_on_a_projects_line_references_the_fixed_version_in_the_framework_that_gets_the_vulnerable_one_alone()
    {
        const string Charts = "Passenger.Charts";
        feed.Add(Charts, "1.0.0", (Id, "1.0.0"));
        string own = $"  <ItemGroup Condition=\"'$(TargetFramework)' == '{Restorable}'\">\n    <PackageReference Include=\"{Id}\" Version=\"1.1.0\" />\n  </ItemGroup>\n";
        Project("Lib", $"{Restorable};{TestProjects.Framework}", $"  <ItemGroup>\n    <PackageReference Include=\"{Charts}\" Version=\"1.0.0\" />\n  </ItemGroup>\n" + own);
        // By its real path, as the window reads it: a restore through TMPDIR's /var link writes another assets file.
        Restore.Run(Passenger.Core.PathNames.Canonical(lib));
        MainWindow window = Open();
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
        window.Close();
    }

    /// <summary>Under central package management, a project built for two frameworks that gets the vulnerable 1.0.0 through
    /// Passenger.Charts in the one that references Charts is marked on that reference in its file, and the code action there
    /// references the package in that framework alone, its 1.0.1 a PackageVersion in Directory.Packages.props; the restore
    /// resolves 1.0.1 there, the other framework getting none, and the mark goes.</summary>
    private void Under_central_management_the_fix_at_a_project_files_mark_puts_the_central_version_in_and_references_it_in_that_framework_alone()
    {
        const string Charts = "Passenger.Charts";
        feed.Add(Charts, "1.0.0", (Id, "1.0.0"));
        string props = Path.Combine(folder, "Directory.Packages.props");
        File.WriteAllText(props, "<Project>\n  <PropertyGroup>\n    <ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally>\n  </PropertyGroup>\n"
            + $"  <ItemGroup>\n    <PackageVersion Include=\"{Charts}\" Version=\"1.0.0\" />\n  </ItemGroup>\n</Project>\n");
        string charted = $"  <ItemGroup Condition=\"'$(TargetFramework)' == '{TestProjects.Framework}'\">\n    <PackageReference Include=\"{Charts}\" />\n  </ItemGroup>\n";
        Project("Lib", $"{Restorable};{TestProjects.Framework}", charted);
        Project("App", Restorable, string.Empty);
        Restore.Run(Passenger.Core.PathNames.Canonical(lib));
        MainWindow window = Open();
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
        window.Close();
    }

    /// <summary>The Updates tab lists a vulnerable version a project's framework gets only through another package beside the
    /// updates, with the version that fixes it, though the project's own references are current, tagged as a vulnerability
    /// fix under every kind of package listed; Update All takes what the filters leave, nothing where Used By names a project
    /// with no fix, else references it there, and the tab then lists no fix, the reference made at 1.0.1 at most an update
    /// to 1.1.0 like any other.</summary>
    private void The_updates_tab_lists_a_vulnerable_version_brought_in_with_its_fix_and_update_all_makes_the_fix()
    {
        const string Charts = "Passenger.Charts";
        feed.Add(Charts, "1.0.0", (Id, "1.0.0"));
        Project("Lib", $"{Restorable};{TestProjects.Framework}", $"  <ItemGroup>\n    <PackageReference Include=\"{Charts}\" Version=\"1.0.0\" />\n  </ItemGroup>\n"
            + $"  <ItemGroup Condition=\"'$(TargetFramework)' == '{Restorable}'\">\n    <PackageReference Include=\"{Id}\" Version=\"1.1.0\" />\n  </ItemGroup>\n");
        Restore.Run(Passenger.Core.PathNames.Canonical(lib));
        MainWindow window = Open();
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

        Ui.Click(nuget.GetLogicalDescendants().OfType<Button>().Single(b => Equals(b.Content, "Update All")));
        Ui.Landed(() => !nuget.IsBusy && nuget.Rows.All(r => r.Fixes.Count == 0 && r.UpdateVersion == "1.1.0"),
            $"the fix made and no fix left to list: {nuget.Status}\n{nuget.Log}");
        Assert.True(nuget.Status == "Updated 1 package reference" && Assets("Lib").Of(TestProjects.Framework, Id) == "1.0.1" && Assets("Lib").Of(Restorable, Id) == "1.1.0",
            $"Update All says \"{nuget.Status}\", {TestProjects.Framework} resolving {Assets("Lib").Of(TestProjects.Framework, Id)} and {Restorable} "
            + $"{Assets("Lib").Of(Restorable, Id)}:\n{File.ReadAllText(lib)}\n{nuget.Log}");
        window.Close();
    }

    /// <summary>A package a project references that brings in a vulnerable version no project references is listed on
    /// the Updates tab's referenced packages, at the version it has, with a warning naming that dependency and the
    /// version that fixes it; the dependency stays out of that list, and listing transitive packages too shows it,
    /// tagged as a vulnerability fix (#3051, #3080).</summary>
    private void The_updates_tab_lists_a_fix_of_a_package_no_project_references_only_with_transitive_packages()
    {
        const string Charts = "Passenger.Charts";
        feed.Add(Charts, "1.0.0", (Id, "1.0.0"));
        Project("Lib", Restorable, $"  <ItemGroup>\n    <PackageReference Include=\"{Charts}\" Version=\"1.0.0\" />\n  </ItemGroup>\n");
        Restore.Run(Passenger.Core.PathNames.Canonical(lib));
        MainWindow window = Open();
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
        window.Close();
    }

    /// <summary>A project on Microsoft.Extensions.Configuration.Json 8.0.0, which brings in the vulnerable System.Text.Json
    /// 8.0.0, marks Configuration.Json on both tabs with System.Text.Json and the version that fixes it, nothing written
    /// until Lib's Fix references System.Text.Json 8.0.4 beside it (#3080).</summary>
    private void A_referenced_package_is_marked_for_the_vulnerable_package_it_brings_in_on_both_tabs_and_its_fix_references_that_package()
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
        string libBefore = File.ReadAllText(libFile);
        string appBefore = File.ReadAllText(appFile);
        Restore.Run(Passenger.Core.PathNames.Canonical(libFile));
        Restore.Run(Passenger.Core.PathNames.Canonical(appFile));
        MainWindow window = Open();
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
        window.Close();
    }

    /// <summary>Each package bringing in a vulnerable one is marked, one no version fixes said so with no Fix, and a Fix
    /// references the package in the project and framework that get it through the package chosen alone (#3080).</summary>
    private void A_shared_dependency_is_marked_on_each_parent_and_a_fix_stays_in_the_framework_and_project_that_get_it()
    {
        const string Left = "Passenger.Left";
        const string Right = "Passenger.Right";
        const string Shared = "Passenger.Shared";
        const string DoomedParent = "Passenger.DoomedParent";
        const string Doomed = "Passenger.Doomed";
        const string Charts = "Passenger.Charts";
        const string Safe = "Passenger.Safe";
        feed.Add(Shared, "1.0.0");
        feed.Add(Shared, "1.0.1");
        feed.Advise(Shared, 2, "https://github.com/advisories/GHSA-pass-shared", "[1.0.0, 1.0.1)");
        feed.Add(Left, "1.0.0", (Shared, "1.0.0"));
        feed.Add(Right, "1.0.0", (Shared, "1.0.0"));
        feed.Add(Doomed, "1.0.0");
        feed.Advise(Doomed, 1, "https://github.com/advisories/GHSA-pass-doomed", "[0.0.0, 2.0.0)");
        feed.Add(DoomedParent, "1.0.0", (Doomed, "1.0.0"));
        feed.Add(Charts, "1.0.0", (Id, "1.0.0"));
        feed.Add(Safe, "1.0.0");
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
        string apiBefore = File.ReadAllText(apiFile);
        Restore.Run(Passenger.Core.PathNames.Canonical(libFile));
        Restore.Run(Passenger.Core.PathNames.Canonical(apiFile));
        MainWindow window = Open();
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
        string shared = File.ReadAllText(libFile);
        Assert.True(shared.Contains($"<PackageReference Include=\"{Shared}\" Version=\"1.0.1\" />", StringComparison.Ordinal)
            && shared.Contains($"<PackageReference Include=\"{Left}\" Version=\"1.0.0\" />", StringComparison.Ordinal)
            && shared.Contains($"<PackageReference Include=\"{Right}\" Version=\"1.0.0\" />", StringComparison.Ordinal),
            $"The fix from {Left} moved {Left} or {Right}, or left out {Shared} 1.0.1:\n{shared}\n{nuget.Log}");
        Ui.WaitFor(() => WarningTip(nuget, Left) is null && WarningTip(nuget, Right) is null,
            () => $"the parents once {Shared} is referenced: {Left} \"{WarningTip(nuget, Left)}\", {Right} \"{WarningTip(nuget, Right)}\"");

        ShowTab(nuget, "Updates");
        Ui.WaitFor(() => nuget.ShowsUpdates && !nuget.Status.StartsWith("Checking", StringComparison.Ordinal), () => $"the Updates tab's check: {nuget.Status}");
        Assert.True(!nuget.Rows.Any(r => r.Id is DoomedParent or Left or Right),
            $"Updates lists [{string.Join(", ", nuget.Rows.Select(r => r.Id))}], {DoomedParent}'s {Doomed} fixed by no version and {Shared} fixed already, so neither leaves anything to update");
        window.Close();
    }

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
        (string Id, string From, string To)[] versions = [.. new[] { "InMemory", "Relational", "Sqlite", "SqlServer" }.Select(e => ($"Microsoft.EntityFrameworkCore.{e}", "10.0.0", "11.0.0")),
            ("Passenger.Linq2Db.ClickHouse", "1.0.0", "1.1.0"), ("Passenger.Linq2Db.PostgreSQL", "1.0.0", "1.1.0"), ("Passenger.Other", "1.0.0", "1.2.0")];
        foreach ((string id, string from, string to) in versions)
        {
            feed.Add(id, from);
            feed.Add(id, to);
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
