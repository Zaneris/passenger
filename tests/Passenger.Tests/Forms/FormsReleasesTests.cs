using Passenger.Core;
using Passenger.Tests.Debugging.Helpers;

namespace Passenger.Tests.Forms;

/// <summary>What a person does in an app's windows, in an app of the oldest .NET the package serves: tests/FormsApp built for it with the package alone, on that .NET's own
/// Windows Forms. The tests are those of passenger-forms, which has the newest (<see cref="FormsWindowsTests"/> and their like).</summary>
[AboutMacOS("an app's windows as the package shows them on a Mac, by its own keys and menus")]
[Collection(Beside.Name)]
public sealed class FormsReleasesTests
{
    [Fact]
    public async Task An_app_of_the_oldest_release_is_used_as_one_of_the_newest()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows shows its own windows");
        FormsAppRun.Packaged.Value = await BuiltAsync(PathNames.Canonical(TestFolders.Create("forms-releases-")));
        (string What, Func<Task> Holds)[] held =
        [
            ("its windows", () => new FormsWindowsTests().A_windows_forms_app_runs_in_windows_of_the_system(seen: false)),
            ("its windows of an X server", () => new FormsWindowsTests().A_windows_forms_app_runs_in_windows_of_the_system(seen: true)),
            ("a form once Main has ended", () => new FormsWindowsTests().A_form_a_thread_opens_once_main_has_ended_is_shown_and_used(seen: false)),
            ("color modes", new FormsWindowsTests().An_app_that_sets_its_color_mode_goes_on_in_each_of_them),
            ("functions nobody answers", new FormsWindowsTests().A_windows_function_nobody_answers_is_named_once_with_who_called_it_and_the_program_goes_on),
            ("paths", new FormsWindowsTests().What_windows_forms_itself_opens_is_found_by_a_path_written_for_windows),
            ("colors and fonts", new FormsWindowsTests().A_person_chooses_a_color_and_a_font),
            ("dates and tabs", new FormsWindowsTests().A_person_chooses_a_date_a_tab_and_a_number),
            ("combo boxes", new FormsWindowsTests().A_person_chooses_in_combo_boxes_and_lists),
            ("lists, trees and grids", new FormsWindowsTests().A_person_goes_through_lists_trees_and_grids),
            ("text boxes", new FormsWindowsTests().A_person_types_in_text_boxes_with_the_systems_own_keys),
            ("the clipboard", new FormsWindowsTests().What_a_program_copies_besides_text_is_the_systems_and_the_other_way_round),
            ("rich text", new FormsWindowsTests().A_person_writes_in_a_rich_text_box),
            ("dragging", new FormsWindowsTests().A_person_drags_within_a_program_and_to_it_from_another),
            ("the notification area", new FormsWindowsTests().A_program_is_reached_by_its_icon_and_where_none_is_shown_by_its_window),
            ("files and folders", new FormsWindowsTests().A_person_chooses_files_and_folders_in_the_systems_own_panel),
            ("windows inside windows", () => new FormsInsideTests().Windows_inside_an_apps_window_go_by_the_mouse_and_the_keys(seen: false)),
            ("pages", new WebPageTests().A_page_is_shown_where_its_control_is_and_leaves_for_nowhere_the_app_refuses),
            ("a page that calls the app", new WebPageTests().A_page_calls_the_apps_object_which_may_look_into_the_page_meanwhile_and_no_other_may),
            ("printing", new FormsPrintingTests().A_document_becomes_a_pdf_goes_to_a_queue_and_is_seen_before),
            ("screen readers", new FormsReadersTests().Who_reads_the_screen_hears_what_an_apps_controls_are_and_what_happens_in_them),
            ("screen readers in long lists", new FormsReadersTests().Who_reads_the_screen_hears_the_rows_that_show_of_a_long_list_a_grid_and_a_tree_and_where_the_keys_are),
            ("a menu's keys", new FormsReadersTests().A_menus_keys_are_drawn_whole_and_told_as_the_system_writes_them),
        ];
        await Cases.EachAsync(held, each => each.Holds(), each => each.What);
    }

    /// <summary>The app's own program, once built.</summary>
    private static async Task<string> BuiltAsync(string folder)
    {
        string app = Path.Combine(folder, "FormsApp"), sources = Path.Combine(Debuggees.Root, "tests", "FormsApp");
        string version = await FormsPackage.PackAsync(folder);
        Directory.CreateDirectory(app);
        File.WriteAllText(Path.Combine(app, "FormsApp.csproj"), FormsPackage.Project(version, FormsPackage.Oldest, "<AllowUnsafeBlocks>true</AllowUnsafeBlocks><LangVersion>preview</LangVersion>",
            $"<Compile Include=\"{sources}/*.cs\" /><Reference Include=\"System.Management\" HintPath=\"{FormsAppRun.Built("Passenger.Management").Replace("Passenger.Management.dll", "System.Management.dll", StringComparison.Ordinal)}\" />"));
        ChildResult built = await ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["build", app, "-nologo"], folder), cancel: TestContext.Current.CancellationToken);
        Assert.True(built.ExitCode == 0, built.Output + built.Error);
        return Path.Combine(app, "bin", "Debug", FormsPackage.Oldest, "FormsApp");
    }
}
