using System.Text.RegularExpressions;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.LiveTree;
using Passenger.App.Run;
using Passenger.App.Settings;
using Passenger.App.State;
using Passenger.App.ToolWindows;
using Passenger.App.WinForms;
using Passenger.App.Xaml;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Languages.WinForms;
using Passenger.Workspace.WinForms;
using static Passenger.Tests.XamlTests;
using Debuggees = Passenger.Tests.Debugging.Helpers.Debuggees;

namespace Passenger.Tests;

/// <summary>Windows Forms' designer through the window: tests/Debuggees/FormsTreeApp's form (a menu, a button, labels, a
/// name box, a panel and a list) written into a folder of its own with a project file for the tests' own target. Its code
/// file and its designer file show its design by the form layout, drawn by Windows Forms itself from the designer code as it
/// is typed; its edits (the Toolbox, the arrows, Delete,
/// the Properties window's properties and events, (Name)) written into the code as the designer writes it, Undo taking each
/// back.</summary>
public sealed partial class WinFormsDesignerTests : IClassFixture<WinFormsDesignerTests.Forms>
{
    private const string OnlyOnWindows = "Only Windows runs a 32-bit x86 process";

    private readonly Forms app;

    public WinFormsDesignerTests(Forms app)
    {
        this.app = app;
        app.Reset();
    }

    /// <summary>A form's design: shown alone in place of its code, drawn by Windows Forms, View Code and View Designer switching;
    /// a hand edit of its designer code drawn, what it cannot make of a statement said at the statement's line; and a component
    /// chosen by a click, then by Tab and Escape.</summary>
    [AvaloniaFact]
    public void A_forms_design_is_drawn_from_its_designer_code_follows_its_edits_and_chooses_its_components()
    {
        Flow.StepApart("a forms code shows its design by the form layout and view code and view designer switch it", () => new WinFormsDesignerTests(app), t => t.A_forms_code_shows_its_design_by_the_form_layout_and_view_code_and_view_designer_switch_it());
        Flow.StepApart("a form opened whole shows its design one opened at a line its code and settings can open it as code", () => new WinFormsDesignerTests(app),
            t => t.A_form_opened_whole_shows_its_design_one_opened_at_a_line_its_code_and_settings_can_open_it_as_code());
        Flow.StepApart("a click chooses the component under it and tab and escape go from one to another", () => new WinFormsDesignerTests(app), t => t.A_click_chooses_the_component_under_it_and_tab_and_escape_go_from_one_to_another());
        Flow.StepApart("a design brings its toolbox and properties beside it lists the chosen controls properties whole at the least size and keeps it chosen as structure opens", () => new WinFormsDesignerTests(app),
            t => t.A_design_brings_its_toolbox_and_properties_beside_it_lists_the_chosen_controls_properties_whole_at_the_least_size_and_keeps_it_chosen_as_structure_opens());
        Flow.StepApart("a toolbox item added by enter is written where the designer writes it and undo takes it back", () => new WinFormsDesignerTests(app), t => t.A_toolbox_item_added_by_enter_is_written_where_the_designer_writes_it_and_undo_takes_it_back());
        Flow.StepApart("the arrows move and size the chosen control a unit a line and delete takes it with its lines", () => new WinFormsDesignerTests(app), t => t.The_arrows_move_and_size_the_chosen_control_a_unit_a_line_and_delete_takes_it_with_its_lines());
        Flow.StepApart("keys pressed quickly in a design are each made in turn from what the one before left", () => new WinFormsDesignerTests(app),
            t => t.Keys_pressed_quickly_in_a_design_are_each_made_in_turn_from_what_the_one_before_left());
        Flow.StepApart("the structure window lists the components and a property typed or reset there is written", () => new WinFormsDesignerTests(app), t => t.The_structure_window_lists_the_components_and_a_property_typed_or_reset_there_is_written());
        Flow.StepApart("a double click goes to the default events handler and an event chosen is hooked and declared in the code", () => new WinFormsDesignerTests(app), t => t.A_double_click_goes_to_the_default_events_handler_and_an_event_chosen_is_hooked_and_declared_in_the_code());
        Flow.StepApart("a name given as (Name) renames the components field its uses its Name and its section", () => new WinFormsDesignerTests(app), t => t.A_name_given_as_Name_renames_the_components_field_its_uses_its_Name_and_its_section());
        Flow.StepApart("a control named anew takes its texts along in every language as does an edit after an older rename", () => new WinFormsDesignerTests(app),
            t => t.A_control_named_anew_takes_its_texts_along_in_every_language_as_does_an_edit_after_an_older_rename());
        Flow.StepApart("a hand edit of the designer code is drawn and what it cannot draw is said at its line", () => new WinFormsDesignerTests(app), t => t.A_hand_edit_of_the_designer_code_is_drawn_and_what_it_cannot_draw_is_said_at_its_line());
        Flow.StepApart("only what the code sets is bold and a values part a flag and a colour are written", () => new WinFormsDesignerTests(app), t => t.Only_what_the_code_sets_is_bold_and_a_values_part_a_flag_and_a_colour_are_written());
        Flow.StepApart("a form given a font is refused nothing for a line that failed before", () => new WinFormsDesignerTests(app), t => t.A_form_given_a_font_is_refused_nothing_for_a_line_that_failed_before());
        Flow.StepApart("a timer from the toolbox goes to the tray and is chosen there", () => new WinFormsDesignerTests(app), t => t.A_timer_from_the_toolbox_goes_to_the_tray_and_is_chosen_there());
        Flow.StepApart("a lists items are written a line an item and a menu item is added under the help menu", () => new WinFormsDesignerTests(app), t => t.A_lists_items_are_written_a_line_an_item_and_a_menu_item_is_added_under_the_help_menu());
        Flow.StepApart("a split container from the toolbox takes a button into its second panel", () => new WinFormsDesignerTests(app), t => t.A_split_container_from_the_toolbox_takes_a_button_into_its_second_panel());
        Flow.StepApart("a menu is typed on the form item by item", () => new WinFormsDesignerTests(app), t => t.A_menu_is_typed_on_the_form_item_by_item());
        Flow.StepApart("what is typed on the form and not entered is in the code a save a build and a close leave", () => new WinFormsDesignerTests(app),
            t => t.What_is_typed_on_the_form_and_not_entered_is_in_the_code_a_save_a_build_and_a_close_leave());
        Flow.StepApart("a value typed in the properties and left is written to the control it was typed for", () => new WinFormsDesignerTests(app),
            t => t.A_value_typed_in_the_properties_and_left_is_written_to_the_control_it_was_typed_for());
        Flow.StepApart("what is typed with a control chosen on the form is typed for its property chosen in the properties else its text", () => new WinFormsDesignerTests(app),
            t => t.What_is_typed_with_a_control_chosen_on_the_form_is_typed_for_its_property_chosen_in_the_properties_else_its_text());
        Flow.StepApart("a tab page chosen in the outline is shown and takes a button", () => new WinFormsDesignerTests(app), t => t.A_tab_page_chosen_in_the_outline_is_shown_and_takes_a_button());
        Flow.StepApart("a picture chosen for a picture box goes into a resx made for the form and a timers place in the tray goes there too", () => new WinFormsDesignerTests(app),
            t => t.A_picture_chosen_for_a_picture_box_goes_into_a_resx_made_for_the_form_and_a_timers_place_in_the_tray_goes_there_too());
        Flow.StepApart("a control dragged near another snaps to its edge", () => new WinFormsDesignerTests(app), t => t.A_control_dragged_near_another_snaps_to_its_edge());
        Flow.StepApart("controls chosen by a frame or with shift are lined up made alike spaced and moved together", () => new WinFormsDesignerTests(app),
            t => t.Controls_chosen_by_a_frame_or_with_shift_are_lined_up_made_alike_spaced_and_moved_together());
        Flow.StepApart("a value and a handler given with several controls chosen are given to each of them and one undo takes them back", () => new WinFormsDesignerTests(app),
            t => t.A_value_and_a_handler_given_with_several_controls_chosen_are_given_to_each_of_them_and_one_undo_takes_them_back());
        Flow.StepApart("a control of the projects own is in the toolbox as it is written saying it waits for a build and is added once built", () => new WinFormsDesignerTests(app),
            t => t.A_control_of_the_projects_own_is_in_the_toolbox_as_it_is_written_saying_it_waits_for_a_build_and_is_added_once_built());
        Flow.StepApart("several controls are cut copied and pasted as one group in its form and another", () => new WinFormsDesignerTests(app),
            t => t.Several_controls_are_cut_copied_and_pasted_as_one_group_in_its_form_and_another());
        Flow.StepApart("the tab order is shown on the controls and given by pressing them in turn as one step of undo", () => new WinFormsDesignerTests(app),
            t => t.The_tab_order_is_shown_on_the_controls_and_given_by_pressing_them_in_turn_as_one_step_of_undo());
        Flow.StepApart("a form made localizable keeps its values in its resx and a text given in french goes to its french resx", () => new WinFormsDesignerTests(app),
            t => t.A_form_made_localizable_keeps_its_values_in_its_resx_and_a_text_given_in_french_goes_to_its_french_resx());
        Flow.StepApart("a forms design in a folder not trusted runs no designer saying so and draws once the folder is trusted", () => new WinFormsDesignerTests(app),
            t => t.A_forms_design_in_a_folder_not_trusted_runs_no_designer_saying_so_and_draws_once_the_folder_is_trusted());
        Flow.StepApart("a control its own code stops says why in its place and the rest of the form is drawn and edited", () => new WinFormsDesignerTests(app),
            t => t.A_control_its_own_code_stops_says_why_in_its_place_and_the_rest_of_the_form_is_drawn_and_edited());
        Flow.StepApart("a press takes what is drawn there never a strips item that has no room on it", () => new WinFormsDesignerTests(app),
            t => t.A_press_takes_what_is_drawn_there_never_a_strips_item_that_has_no_room_on_it());
        Flow.StepApart("a form opened before its folder is drawn once the folder has opened", () => new WinFormsDesignerTests(app),
            t => t.A_form_opened_before_its_folder_is_drawn_once_the_folder_has_opened());
        Flow.StepApart("a form opened before its projects evaluation lands is drawn from its build once it lands", () => new WinFormsDesignerTests(app),
            t => t.A_form_opened_before_its_projects_evaluation_lands_is_drawn_from_its_build_once_it_lands());
    }

    /// <summary>A build for 32-bit x86, drawn by a 32-bit designer: of the runtime it carries, and of the machine's.</summary>
    [AvaloniaFact]
    public void A_form_built_for_x86_is_designed_by_a_32_bit_designer()
    {
        Flow.StepApart("a self contained x86 build is designed on the runtime it carries with no x86 net", () => new WinFormsDesignerTests(app),
            t => t.A_self_contained_x86_build_is_designed_on_the_runtime_it_carries_with_no_x86_net());
        Flow.StepApart("a form of a project built for x86 is drawn from its build by a 32 bit designer", () => new WinFormsDesignerTests(app),
            t => t.A_form_of_a_project_built_for_x86_is_drawn_from_its_build_by_a_32_bit_designer());
    }

    /// <summary>What the design's model writes of a form, whole and after each of its edits, held line for line to the code
    /// Windows Forms' own serializers write of it.</summary>
    [AvaloniaFact]
    public void The_design_model_writes_a_form_as_windows_forms_own_serializers_write_it()
    {
        using IDisposable hang = Limits.BeginHang();
        Flow.StepApart("the code windows forms writes of a form is the code its design model writes", () => new WinFormsDesignerTests(app),
            t => t.The_code_windows_forms_writes_of_a_form_is_the_code_its_design_model_writes());
        Flow.StepApart("holders and layout panels take controls and laid out values tool tips and references are written as windows forms writes them",
            () => new WinFormsDesignerTests(app), t => t.Holders_and_layout_panels_take_controls_and_laid_out_values_tool_tips_and_references_are_written_as_windows_forms_writes_them());
        Flow.StepApart("a flows and tables controls dragged and a forms font and scale mode are written as windows forms writes them", () => new WinFormsDesignerTests(app),
            t => t.A_flows_and_tables_controls_dragged_and_a_forms_font_and_scale_mode_are_written_as_windows_forms_writes_them());
    }

    /// <summary>Every kind the design's model makes added to one form, written each time as Windows Forms' own serializers write it:
    /// some eighty edits of a form that grows to as many controls, minutes of their own.</summary>
    [AvaloniaFact]
    public void Each_toolbox_kind_added_to_a_form_is_written_as_windows_forms_own_serializers_write_it()
    {
        using IDisposable hang = Limits.BeginHang();
        Each_toolbox_kind_the_design_model_makes_is_written_as_windows_forms_writes_it();
    }

    /// <summary>What the design's model writes of a localizable form and of values, design-only properties and moves into layout
    /// panels, held so too.</summary>
    [AvaloniaFact]
    public void The_design_model_writes_a_localizable_form_and_its_values_as_windows_forms_own_serializers_write_them()
    {
        using IDisposable hang = Limits.BeginHang();
        Flow.StepApart("a localizable forms edits in its default language and in french are written as windows forms writes them", () => new WinFormsDesignerTests(app),
            t => t.A_localizable_forms_edits_in_its_default_language_and_in_french_are_written_as_windows_forms_writes_them());
        Flow.StepApart("values design only properties and moves into layout panels are written as windows forms writes them", () => new WinFormsDesignerTests(app),
            t => t.Values_design_only_properties_and_moves_into_layout_panels_are_written_as_windows_forms_writes_them());
    }

    /// <summary>A form opened before its folder, as a file named beside its folder on the command line is while the window
    /// takes in the folder's kept trust, is drawn once the folder has opened: its design made again for the folder, where the
    /// one made before it ended with the window still showing it, "Starting the designer…" for good.</summary>
    private void A_form_opened_before_its_folder_is_drawn_once_the_folder_has_opened()
    {
        MainWindow window = new() { Width = 1200, Height = 800, Autosaves = false, StartsLanguageServer = false };
        window.Show();
        window.OpenFile(app.PathOf("MainForm.cs"));
        Ui.WaitFor(() => window.EditorArea.ActiveGroup.Side is FormDesignPane, "the form's design to show before its folder opens");
        FormDesignPane before = (FormDesignPane)window.EditorArea.ActiveGroup.Side!;
        window.OpenFolder(app.Folder);
        Ui.Settle();
        FormDesignPane shown = Assert.IsType<FormDesignPane>(window.EditorArea.ActiveGroup.Side);
        Assert.True(shown != before && window.DesignPaneOf(window.EditorArea.Active!) == shown,
            $"Once the folder opened the window showed {(shown == before ? "the design made before it, which the folder's session ended" : "a design it does not hold")}, saying \"{shown.Design.Status}\"");
        Drawn(window);
        window.Close();
    }

    /// <summary>A form opened before its project's evaluation lands, the evaluation held, is drawn without the project's build,
    /// which the project names none of yet; once the evaluation lands it is drawn from the build, with no Build asked for.</summary>
    private void A_form_opened_before_its_projects_evaluation_lands_is_drawn_from_its_build_once_it_lands()
    {
        string project = PathNames.Canonical(app.PathOf("FormsTreeApp.csproj"));
        string built = Built(app.Folder);
        MainWindow window = new() { Width = 1200, Height = 800, Autosaves = false, StartsLanguageServer = false };
        window.Show();
        TaskCompletionSource evaluated = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            Task? held = null;
            // Held as the folder's session begins, before its first round asks MSBuild, and the form opened then.
            window.OpenFolder(app.Folder, opened: () =>
            {
                held = window.Session.Models.HoldEvaluation(project, evaluated.Task);
                window.OpenFile(app.PathOf("MainForm.cs"));
            });
            // Pumped, not settled: the round held keeps the window's background work going.
            Ui.PumpUntil(() => held is { IsCompleted: true }, "the project's evaluation to be held");
            Ui.PumpUntil(() => window.EditorArea.ActiveGroup.Side is FormDesignPane, "the form's design to show while its project's evaluation is held");
            FormDesignPane pane = (FormDesignPane)window.EditorArea.ActiveGroup.Side!;
            Ui.PumpUntil(() => pane.Design.Frame is not null, "the form to be drawn while its project's evaluation is held", TimeSpan.FromMinutes(2));
            Assert.True(pane.Design.DrawnFrom is null, $"The form was drawn from {pane.Design.DrawnFrom} while its project's evaluation, which names its build, was held");
            evaluated.SetResult();
            Ui.WaitFor(() => pane.Design.DrawnFrom is { } drawn && PathNames.Same(drawn, built),
                () => $"the design to be drawn from the project's build {built} once its evaluation landed, not {pane.Design.DrawnFrom ?? "without it"} (\"{pane.Design.Status}\")", TimeSpan.FromMinutes(2));
            Drawn(window);
        }
        finally
        {
            evaluated.TrySetResult();
            window.Close();
        }
    }

    /// <summary>A form of FormsTreeApp built self-contained for 32-bit x86 is drawn from its build on the runtime the build
    /// carries, where no x86 .NET is named (the folder the x86 apphost reads first, empty): Windows needs none to run such a
    /// build, nor does the designer. Its restore takes the x86 runtime packs from nuget.org, as X86ProgramTests' does.</summary>
    private void A_self_contained_x86_build_is_designed_on_the_runtime_it_carries_with_no_x86_net()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        string folder = PathNames.Canonical(TestFolders.Create("winformsdesigner-x86-carried-"));
        foreach (string file in Directory.GetFiles(Debuggees.Source("FormsTreeApp")))
        {
            File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
        }
        WpfApp.Project(folder, "FormsTreeApp", forms: true, "<PlatformTarget>x86</PlatformTarget>", "<RuntimeIdentifier>win-x86</RuntimeIdentifier>", "<SelfContained>true</SelfContained>");
        TestFolders.Write(folder, "nuget.config", TestRun.FromNuGetOrg);
        Restore.Run(Path.Combine(folder, "FormsTreeApp.csproj"));
        string none = Directory.CreateDirectory(Path.Combine(folder, "no-x86-dotnet")).FullName;
        string? named = Environment.GetEnvironmentVariable(RuntimeVariables.RootFor(AppHosts.X86));
        Environment.SetEnvironmentVariable(RuntimeVariables.RootFor(AppHosts.X86), none);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.Build(BuildKind.Build);
            Ui.WaitFor(() => !window.IsBuilding, "the self-contained x86 project's build", TimeSpan.FromMinutes(4));
            string built = Path.Combine(folder, "bin", "Debug", $"{WpfApp.Framework}-windows", "win-x86", "FormsTreeApp.dll");
            Assert.True(File.Exists(built) && X86Programs.Requires(built) && File.Exists(Path.ChangeExtension(built, ".exe")),
                $"The build made no self-contained assembly requiring a 32-bit process, with its apphost, at {built}: {Ui.Said(window)}");
            window.OpenFile(Path.Combine(folder, "MainForm.cs"));
            FormDesignPane pane = Drawn(window);
            Assert.True(pane.Design.DrawnFrom is { } drawn && PathNames.Same(drawn, built),
                $"The self-contained x86 build {built} was not designed on the runtime it carries, its design drawn from {pane.Design.DrawnFrom ?? "no build"}");
        }
        finally
        {
            window.Close();
            Environment.SetEnvironmentVariable(RuntimeVariables.RootFor(AppHosts.X86), named);
        }
    }

    /// <summary>The project in <paramref name="folder"/> built as the window's Build builds it; its assembly.</summary>
    private static string Built(string folder)
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.Build(BuildKind.Build);
            Ui.WaitFor(() => !window.IsBuilding, "the project's build", TimeSpan.FromMinutes(4));
            string built = Path.Combine(PathNames.Canonical(folder), "bin", "Debug", $"{WpfApp.Framework}-windows", "FormsTreeApp.dll");
            Assert.True(File.Exists(built), $"The build made no assembly at {built}: {Ui.Said(window)}");
            return built;
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A form of a project built for 32-bit x86 is drawn from its build by the designer on the x86 .NET, a 32-bit
    /// process, as only one loads the build. The project has no apphost, whose x86 pack the run's feed lacks; the step needs
    /// an x86 .NET running the project's framework (where the apphost finds one, or DOTNET_ROOT_X86 names it).</summary>
    private void A_form_of_a_project_built_for_x86_is_drawn_from_its_build_by_a_32_bit_designer()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Skip(OnlyOnWindows);
            return;
        }
        string folder = PathNames.Canonical(TestFolders.Create("winformsdesigner-x86-"));
        foreach (string file in Directory.GetFiles(Debuggees.Source("FormsTreeApp")))
        {
            File.Copy(file, Path.Combine(folder, Path.GetFileName(file)));
        }
        Restore.Run(WpfApp.Project(folder, "FormsTreeApp", forms: true, "<PlatformTarget>x86</PlatformTarget>", "<UseAppHost>false</UseAppHost>"));
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.Build(BuildKind.Build);
            Ui.WaitFor(() => !window.IsBuilding, "the x86 project's build", TimeSpan.FromMinutes(4));
            string built = Path.Combine(folder, "bin", "Debug", $"{WpfApp.Framework}-windows", "FormsTreeApp.dll");
            Assert.True(File.Exists(built) && X86Programs.Requires(built), $"The build made no assembly requiring a 32-bit process at {built}: {Ui.Said(window)}");
            string root = X86Programs.Root(new Dictionary<string, string>());
            IReadOnlyList<(string Installer, string Version)> lacking = File.Exists(Path.Combine(root, Dotnet.HostName))
                ? X86Programs.Lacking(root, built, new Dictionary<string, string>()) : [(".NET Desktop Runtime (x86)", WpfApp.Framework["net".Length..])];
            Assert.SkipWhen(lacking.Count > 0, $"The x86 .NET in {root} lacks {string.Join(", ", lacking.Select(l => $"{l.Installer} {l.Version}"))}, which the designer of a project "
                + "built for x86 runs on: install it there, or name one with DOTNET_ROOT_X86");
            window.OpenFile(Path.Combine(folder, "MainForm.cs"));
            FormDesignPane pane = Drawn(window);
            Assert.True(pane.Design.DrawnFrom is { } drawn && PathNames.Same(drawn, built),
                $"The design of the x86 project was drawn by a designer not loading its build {built}, which only a 32-bit one can, but {pane.Design.DrawnFrom ?? "no build"}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A form's design in a folder not trusted runs no designer, which would load the project's built controls,
    /// and says why in its place, where the Toolbox and Properties lead to; Trust Folder draws it, both saying that it starts until then.</summary>
    private void A_forms_design_in_a_folder_not_trusted_runs_no_designer_saying_so_and_draws_once_the_folder_is_trusted()
    {
        using IDisposable asked = WorkspaceTrust.Ask(PathNames.Canonical(app.Folder));
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        Ui.WaitFor(() => window.AskingTrust is { IsVisible: true }, "the trust question");
        Ui.ClickButton(window.AskingTrust!, WindowWords.OpenWithoutTrusting.English);
        FormDesignPane pane = Assert.IsType<FormDesignPane>(window.EditorArea.ActiveGroup.Side);
        Assert.True(pane.Design is { Running: false, Frame: null } && pane.Design.Status.English == Refusals.Untrusted.English && Said(pane) == Refusals.Untrusted.English,
            $"The design of a folder not trusted {(pane.Design.Running ? "runs a designer" : "runs none")}, saying \"{pane.Design.Status}\" in its place, not that the folder is not trusted");
        window.Perform(AppActions.ShowToolbox);
        window.Perform(AppActions.ShowProperties);
        Ui.Settle();
        string why = FormWords.DesignSaysWhy.Shown, starts = FormWords.Starting.Shown;
        Assert.True(Beside() == (why, why), $"Beside a design that isn't drawn the Toolbox and Properties say {Beside()}");
        List<(string? Toolbox, string? Properties)> starting = [];
        // Looked at once the change has reached both, each of which hears it in its turn.
        pane.Design.Changed += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (pane.Design is { Frame: null, Status.Key: nameof(FormWords.StartingOn) or nameof(FormWords.StartingWithoutBuild) })
            {
                starting.Add(Beside());
            }
        }, Avalonia.Threading.DispatcherPriority.Send);
        Ui.ClickButton(window, window.Actions[AppActions.TrustFolder]!.Title.English);
        Drawn(window);
        Assert.True(starting.Count > 0 && starting.All(s => s == (starts, starts)), $"While a form's designer starts, the Toolbox and Properties say {string.Join("; ", starting)}, which reads as an error");
        window.Close();

        (string? Toolbox, string? Properties) Beside() => (window.ToolboxWindow.Said, window.FormProperties?.Said ?? window.PropertiesWindow.Said);
    }

    /// <summary>A control whose code needs a library that is not there, one that fails as its window is made, one that fails as
    /// its form shows it, which stops the form too, and two that fail as they are painted, one of them in a control of its own
    /// making, and an ActiveX control that is not registered: each a box in its place saying why, the label beside them drawn and another form still opened, a
    /// property only the control's type has passed over unsaid, and a move of one written. A .NET Framework menu, which today's
    /// Windows Forms keeps by name alone, is said once, not at each line that names it.</summary>
    private void A_control_its_own_code_stops_says_why_in_its_place_and_the_rest_of_the_form_is_drawn_and_edited()
    {
        File.WriteAllText(app.PathOf("Stopping.cs"), """
            using System;
            using System.Runtime.InteropServices;
            using System.Windows.Forms;
            namespace FormsTreeApp;
            public class Deck : Panel;
            public class Tabs : TabControl;
            public class Hand : Panel
            {
                protected override void OnControlAdded(ControlEventArgs e) => throw new InvalidOperationException("Cards alone go in a hand");
            }
            public class Dealer : Control
            {
                private int level = 1;
                [System.ComponentModel.DefaultValue(1)]
                public int Level
                {
                    get => level;
                    set => level = value <= 10 ? value : throw new InvalidOperationException("A dealer has ten levels");
                }
                private int depth;
                [System.ComponentModel.DefaultValue(0)]
                public int Depth
                {
                    get => depth;
                    set => depth = Dig(value);
                }
                private static int Dig(int deeper) => deeper == 0 ? 0 : Dig(deeper + 1) + 1;
                // Converters that count on what only the running app has (#4080).
                [System.ComponentModel.TypeConverter(typeof(Tables)), System.ComponentModel.DefaultValue("Green")]
                public string Table { get; set; } = "Green";
                [System.ComponentModel.TypeConverter(typeof(Paces)), System.ComponentModel.DefaultValue(2)]
                public int Pace { get; set; } = 2;
                [System.ComponentModel.TypeConverter(typeof(Loose)), System.ComponentModel.DefaultValue(3)]
                public int Loosely { get; set; } = 3;
            }
            public class Tables : System.ComponentModel.StringConverter
            {
                private static readonly string[] Open = null;
                public override bool GetStandardValuesSupported(System.ComponentModel.ITypeDescriptorContext context) => true;
                public override StandardValuesCollection GetStandardValues(System.ComponentModel.ITypeDescriptorContext context) => new(Open.Clone() as string[]);
            }
            public class Paces : System.ComponentModel.Int32Converter
            {
                public override object ConvertTo(System.ComponentModel.ITypeDescriptorContext context, System.Globalization.CultureInfo culture, object value, Type to) => throw new NullReferenceException();
            }
            public class Loose : System.ComponentModel.Int32Converter
            {
                public override bool CanConvertFrom(System.ComponentModel.ITypeDescriptorContext context, Type from) => throw new NullReferenceException();
                public override bool GetPropertiesSupported(System.ComponentModel.ITypeDescriptorContext context) => throw new NullReferenceException();
            }
            public class AcmeGrid : Control
            {
                [DllImport("acmegrid64.dll")] private static extern int AcmeInit(int version);
                public AcmeGrid() => AcmeInit(3);
                [System.ComponentModel.DefaultValue(0)]
                public int Columns { get; set; }
            }
            public class Meter : Control
            {
                protected override void OnHandleCreated(EventArgs e) => throw new InvalidOperationException("No sound card");
            }
            // As aximp writes one: of a control that is on no system, and of the web browser's class, which is.
            public class Player : AxHost
            {
                public Player() : base("3f1c9b52-7a44-4e0e-9c1b-5d2a8e6f7b10") { }
            }
            public class Page : AxHost
            {
                public Page() : base("8856f961-340a-11d0-a96b-00c04fd705a2") { }
            }
            public class Leaver : Control
            {
                protected override void Dispose(bool disposing) => throw new InvalidOperationException("It won't go");
            }
            public class Worker : Control
            {
                public Worker() => new System.Threading.Thread(() => throw new InvalidOperationException("No work")).Start();
                ~Worker() => throw new InvalidOperationException("No end");
            }
            public class Viewer : Control
            {
                protected override void OnVisibleChanged(EventArgs e) => throw new InvalidOperationException("No viewer");
            }
            public class Gauge : Control
            {
                protected override void OnPaint(PaintEventArgs e) => throw new InvalidOperationException("No gauge");
            }
            public class Dial : UserControl
            {
                public Dial() => Controls.Add(new Needle { Dock = DockStyle.Fill });
                private sealed class Needle : Control
                {
                    protected override void OnPaint(PaintEventArgs e) => throw new InvalidOperationException("No needle");
                }
            }
            public class Talker : Control
            {
                public Talker()
                {
                    for (int line = 0; line < 4000; line++)
                    {
                        Console.WriteLine($"Line {line} of what this control says to the console as it is made");
                    }
                }
            }
            """);
        string held = HeldForm();
        File.WriteAllText(app.PathOf("Stopped.cs"), "namespace FormsTreeApp;\n\npublic partial class Stopped : System.Windows.Forms.Form\n{\n    public Stopped() => InitializeComponent();\n}\n");
        string file = app.PathOf("Stopped.Designer.cs");
        static string Placed(string field, int y, string more = "") =>
            $"            this.{field}.Location = new System.Drawing.Point(12, {y});\n            this.{field}.Name = \"{field}\";\n            this.{field}.Size = new System.Drawing.Size(200, 40);\n{more}";
        File.WriteAllText(file, "namespace FormsTreeApp\n{\n    partial class Stopped\n    {\n        private void InitializeComponent()\n        {\n"
            + "            this.player1 = new FormsTreeApp.Player();\n            this.grid1 = new FormsTreeApp.AcmeGrid();\n            this.meter1 = new FormsTreeApp.Meter();\n            this.viewer1 = new FormsTreeApp.Viewer();\n            this.gauge1 = new FormsTreeApp.Gauge();\n            this.dial1 = new FormsTreeApp.Dial();\n"
            + "            this.talker1 = new FormsTreeApp.Talker();\n            this.page1 = new FormsTreeApp.Page();\n            this.leaver1 = new FormsTreeApp.Leaver();\n            this.worker1 = new FormsTreeApp.Worker();\n            ((System.ComponentModel.ISupportInitialize)(this.player1)).BeginInit();\n            ((System.ComponentModel.ISupportInitialize)(this.page1)).BeginInit();\n            this.label1 = new System.Windows.Forms.Label();\n            this.mainMenu1 = new System.Windows.Forms.MainMenu();\n            this.SuspendLayout();\n"
            + Placed("grid1", 12, "            this.grid1.Columns = 4;\n") + Placed("meter1", 60) + Placed("viewer1", 108) + Placed("label1", 156, "            this.label1.Text = \"Drawn\";\n") + Placed("talker1", 204) + Placed("gauge1", 252) + Placed("dial1", 300) + Placed("player1", 350) + Placed("page1", 400) + Placed("leaver1", 450) + Placed("worker1", 500)
            + "            this.ClientSize = new System.Drawing.Size(224, 554);\n            this.Controls.Add(this.dial1);\n            this.Controls.Add(this.player1);\n            this.Controls.Add(this.page1);\n            this.Controls.Add(this.leaver1);\n            this.Controls.Add(this.worker1);\n            ((System.ComponentModel.ISupportInitialize)(this.player1)).EndInit();\n            ((System.ComponentModel.ISupportInitialize)(this.page1)).EndInit();\n            this.Controls.Add(this.gauge1);\n            this.Controls.Add(this.talker1);\n            this.Controls.Add(this.label1);\n            this.Controls.Add(this.viewer1);\n"
            + "            this.Controls.Add(this.meter1);\n            this.Controls.Add(this.grid1);\n            this.Menu = this.mainMenu1;\n            this.Name = \"Stopped\";\n"
            + "            this.ResumeLayout(false);\n        }\n\n        private FormsTreeApp.AcmeGrid grid1;\n        private FormsTreeApp.Meter meter1;\n        private FormsTreeApp.Viewer viewer1;\n        private FormsTreeApp.Gauge gauge1;\n        private FormsTreeApp.Dial dial1;\n        private FormsTreeApp.Player player1;\n        private FormsTreeApp.Page page1;\n        private FormsTreeApp.Leaver leaver1;\n        private FormsTreeApp.Worker worker1;\n        private FormsTreeApp.Talker talker1;\n"
            + "        private System.Windows.Forms.Label label1;\n        private System.Windows.Forms.MainMenu mainMenu1;\n    }\n}\n");
        Built(app.Folder);
        MainWindow window = app.Open(app.PathOf("Stopped.cs"), languageServer: false);
        // Drawn first with no build where its project's evaluation has yet to name one, its own types then not found.
        Ui.WaitFor(() => window.EditorArea.ActiveGroup.Side is FormDesignPane { Design: { Frame: not null, DrawnFrom: not null } design } && design.Components.Any(c => c.Stopped is not null)
            && !design.Components.Any(c => c.Stopped?.Key == nameof(DesignerSays.NotFoundUntilBuilt)),
            () => window.EditorArea.ActiveGroup.Side is FormDesignPane { Design: { } waited } ? $"the form of stopped controls to be drawn from its build, not \"{waited.Status}\" from {waited.DrawnFrom ?? "no build"}, its controls [{string.Join(" | ", waited.Components.Select(c => $"{c.Field} {c.Stopped?.English}"))}]" : "the form's design to show",
            TimeSpan.FromMinutes(2));
        FormDesignPane pane = (FormDesignPane)window.EditorArea.ActiveGroup.Side!;
        Assert.Equal(FormWords.LiveNeitherDrawn(controls: 6, statements: 1).English, pane.Design.Status.English);
        Assert.Equal([DesignerSays.NeedsLibrary("AcmeGrid", "acmegrid64.dll").English, DesignerSays.Failed("Meter", "No sound card").English, DesignerSays.Failed("Viewer", "No viewer").English,
            DesignerSays.Failed("Gauge", "No gauge").English, DesignerSays.Failed("Dial", "No needle").English, (OperatingSystem.IsWindows() ? DesignerSays.NeedsComponent("Player") : DesignerSays.ActiveX("Player")).English],
            pane.Design.Components.Where(c => c.Stopped is not null).OrderBy(c => c.Y).Select(c => c.Stopped!.English));
        Assert.Equal(pane.Design.Components.Where(c => c.Stopped is not null).Select(c => c.Stopped!.English).Order(), pane.StoppedShown.Order());
        int menu = Array.FindIndex(File.ReadAllLines(file), l => l.Contains("new System.Windows.Forms.MainMenu()", StringComparison.Ordinal)) + 1;
        Assert.Equal([FormWords.AtLine(Numbers.Words(menu), DesignerSays.Gone("MainMenu", "MenuStrip").Said).English], pane.Design.Notes.Select(n => n.English));
        Assert.True(Component(pane, "talker1") is { Stopped: null, Width: 200 }, $"The control that fills the console is drawn as {Component(pane, "talker1")}");
        Assert.All(new[] { "leaver1", "worker1" }, field => Assert.True(Component(pane, field) is { Stopped: null, Width: 200 }, $"{field} is drawn as {Component(pane, field)}"));
        Assert.True(Component(pane, "page1") is { Stopped: null, Width: 300, Height: 150 }, $"The web browser's class, which is never smaller than that, is drawn as {Component(pane, "page1")}");
        Assert.True(Component(pane, "label1") is { Stopped: null, Width: 200, Height: 40 }, $"The label beside the stopped controls is drawn as {Component(pane, "label1")}");
        DesignedBox grid = Component(pane, "grid1");
        Assert.True(grid is { Type: "AcmeGrid", Width: 200, Height: 40 }, $"The stopped grid's place is {grid}");
        Ui.Click(pane.GetVisualDescendants().OfType<Border>().Single(b => b.IsVisible && b.Child is TextBlock { Text: { } said } && said.StartsWith("AcmeGrid", StringComparison.Ordinal)));
        Assert.Equal("grid1", pane.Chosen?.Field);
        Ui.Press(window, "RIGHT");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("this.grid1.Location = new System.Drawing.Point(13, 12);", StringComparison.Ordinal), () => $"Right to move the stopped grid a unit, where the status bar says {window.Status}");
        window.OpenFile(app.PathOf("MainForm.cs"));
        Ui.WaitFor(() => window.EditorArea.ActiveGroup.Side is FormDesignPane { Design: { Frame: not null } other } && other.Components.Any(c => c.Field == "Count" && c.Stopped is null),
            () => $"another form to be drawn beside the one whose controls fail, where the status bar says {window.Status}", TimeSpan.FromMinutes(1));
        window.Close();
        What_a_control_throws_at_is_refused_with_what_it_said(held);
    }

    /// <summary>A form of a container of the project's own, a tab control, a container that takes nothing and a control that takes
    /// some values alone, each of a type of the project's, with a button beside them.</summary>
    private string HeldForm()
    {
        File.WriteAllText(app.PathOf("Held.cs"), "namespace FormsTreeApp;\n\npublic partial class Held : System.Windows.Forms.Form\n{\n    public Held() => InitializeComponent();\n}\n");
        string held = app.PathOf("Held.Designer.cs");
        (string Type, string Name, int Y)[] controls = [("Deck", "deck1", 10), ("Tabs", "tabs1", 80), ("Hand", "hand1", 150), ("Dealer", "dealer1", 220), ("System.Windows.Forms.Button", "button1", 290)];
        File.WriteAllText(held, "namespace FormsTreeApp;\n\npartial class Held\n{\n    private void InitializeComponent()\n    {\n" + string.Concat(controls.Select(c => $"        {c.Name} = new {c.Type}();\n")) + "        SuspendLayout();\n"
            + string.Concat(controls.Select(c => $"        // \n        // {c.Name}\n        // \n        {c.Name}.Location = new System.Drawing.Point(12, {c.Y});\n        {c.Name}.Name = \"{c.Name}\";\n        {c.Name}.Size = new System.Drawing.Size(200, 60);\n"))
            + "        // \n        // Held\n        // \n        ClientSize = new System.Drawing.Size(224, 360);\n" + string.Concat(Enumerable.Reverse(controls).Select(c => $"        Controls.Add({c.Name});\n"))
            + "        Name = \"Held\";\n        ResumeLayout(false);\n    }\n\n" + string.Concat(controls.Select(c => $"    private {c.Type} {c.Name};\n")) + "}\n");
        return held;
    }

    /// <summary>A line an edit brings that throws as the designer tries it, as it would when the form's app starts, is not written,
    /// whichever edit brings it, and the refusal says what was thrown; what the project's own container takes is. One that ends
    /// the designer by a stack overflow is said where its code stands.</summary>
    private void What_a_control_throws_at_is_refused_with_what_it_said(string held)
    {
        MainWindow window = app.Open(app.PathOf("Held.cs"), languageServer: false);
        Ui.WaitFor(() => window.EditorArea.ActiveGroup.Side is FormDesignPane { Design: { Frame: not null, DrawnFrom: not null } drawn } && drawn.Components.Any(c => c.Type == "Dealer"),
            "the form of the project's own controls to be drawn from its build", TimeSpan.FromMinutes(2));
        FormDesignPane pane = (FormDesignPane)window.EditorArea.ActiveGroup.Side!;
        Assert.True(pane.Design.Notes.Count == 0 && pane.Design.Components.All(c => c.Stopped is null), $"The form is not drawn whole: {string.Join(" | ", pane.Design.Notes.Select(n => n.English))}");
        void Refused(string what, string? thrown, Action edit)
        {
            string before = File.ReadAllText(held);
            edit();
            string said = Refusals.ChangeFailed(Words.Verbatim(thrown ?? string.Empty)).Shown;
            Ui.WaitFor(() => thrown is null ? window.Status?.StartsWith(said, StringComparison.Ordinal) == true : window.Status == said, () => $"{what} to be refused with what was thrown, where the status bar says {window.Status}");
            Ui.Settle();
            Assert.Equal(before, File.ReadAllText(held));
        }
        void Chosen(string field)
        {
            pane.Choose(field);
            pane.Focus();
            Ui.Settle();
        }
        // Chosen, it is listed whole, each property without what its converter threw at.
        TypedIn(window, pane, "dealer1", "Level", null);
        Dictionary<string, DesignProperty> listed = pane.Design.Properties.ToDictionary(p => p.Name, StringComparer.Ordinal);
        Assert.True(pane.Design.Running && listed.ContainsKey("Level"), $"A control whose type converters throw ended the designer: {pane.Design.Status.English}");
        Assert.True(listed["Table"] is { Text: "Green", Choices: null, ReadOnly: false } && listed["Pace"] is { ReadOnly: false } && listed["Loosely"] is { Text: "3", ReadOnly: true, Parts: null },
            $"What a converter threw at cost its property more than that: {listed["Table"]}, {listed["Pace"]}, {listed["Loosely"]}");
        // No two in turn throw the same words, so each is known by its own.
        void Tabbed() => Refused("a button added to a tab control of the project's", null, () =>
        {
            Chosen("tabs1");
            AddFromToolbox(window, "Button");
        });
        Tabbed();
        Refused("a button added to a container that takes none", "Cards alone go in a hand", () =>
        {
            Chosen("hand1");
            AddFromToolbox(window, "Button");
        });
        Refused("a value its property throws at", "A dealer has ten levels", () => TypedIn(window, pane, "dealer1", "Level", "11"));
        Refused("a button dragged into a container that takes none", "Cards alone go in a hand", () => DraggedTo(window, pane, "button1", new Point(100, 200)));
        Tabbed();
        Chosen("button1");
        Ui.Press(window, Ui.Shortcut(EditorActions.Copy));
        Refused("a button pasted into a container that takes none", "Cards alone go in a hand", () =>
        {
            Chosen("hand1");
            Ui.Press(window, Ui.Shortcut(EditorActions.Paste));
        });
        TypedIn(window, pane, "dealer1", "Level", "7");
        Ui.WaitFor(() => File.ReadAllText(held).Contains("dealer1.Level = 7;", StringComparison.Ordinal), () => $"a value the property takes to be written, where the status bar says {window.Status}");
        Chosen("deck1");
        AddFromToolbox(window, "Button");
        Ui.WaitFor(() => File.ReadAllText(held).Contains("deck1.Controls.Add(button2);", StringComparison.Ordinal), () => $"a button to go into the project's own container, where the status bar says {window.Status}");
        // Nothing can catch a stack overflow: the designer ends, and its end names the control's code that never does.
        TypedIn(window, pane, "dealer1", "Depth", "1");
        Ui.WaitFor(() => pane.Design is { Running: false } ended && ended.Status.English.Contains("Stack overflow. at FormsTreeApp.Dealer.Dig", StringComparison.Ordinal),
            () => $"the pane to say where the designer's stack overflowed, not \"{pane.Design.Status.English}\"", TimeSpan.FromMinutes(1));
        window.Close();
    }

    /// <summary>The code Windows Forms' own serializers write of a form as drawn, read into the design's model, is written
    /// again by the model's serializer line for line, FormsTreeApp's form in .NET's designer's style, a form of every kind of
    /// control and layout panel in .NET Framework's, and one whose list's items and tree's nodes are its code's locals, each
    /// designer file what Windows Forms writes of it; and a control the model moves into a panel is written as it writes it.</summary>
    private void The_code_windows_forms_writes_of_a_form_is_the_code_its_design_model_writes()
    {
        File.WriteAllText(app.PathOf("EveryControl.cs"), DesignedForms.EveryCode);
        File.WriteAllText(app.PathOf("EveryControl.Designer.cs"), DesignedForms.Every);
        File.WriteAllText(app.PathOf("EveryControl.resx"), DesignedForms.EveryResources);
        File.WriteAllText(app.PathOf("Items.cs"), DesignedForms.Blank("Items").Code);
        File.WriteAllText(app.PathOf("Items.Designer.cs"), DesignedForms.Items);
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        List<string> unlike = [];
        foreach ((string form, string cls) in (ReadOnlySpan<(string, string)>)[("MainForm", "FormsTreeApp.MainForm"), ("EveryControl", "Shop.EveryControl"), ("Items", "FormsTreeApp.Items")])
        {
            string code = PathNames.Canonical(app.PathOf($"{form}.cs"));
            window.OpenFile(code);
            Ui.WaitFor(() => window.EditorArea.ActiveGroup.Side is FormDesignPane shown && PathNames.Same(shown.Design.Files.Code, code),
                () => $"{form}'s design to show, not {window.EditorArea.ActiveGroup.Side?.GetType().Name ?? "nothing"}");
            FormDesignPane pane = Drawn(window);
            pane.Design.AskWritten();
            Ui.WaitFor(() => pane.Design.WindowsFormsWrote is not null, () => $"the designer to write {form}'s code, not \"{pane.Design.Status}\"", TimeSpan.FromMinutes(1));
            (IReadOnlyList<string> lines, IReadOnlyList<string> fields, _) = pane.Design.WindowsFormsWrote!.Value;
            string text = File.ReadAllText(app.PathOf($"{form}.Designer.cs"));
            DesignerSource source = DesignerCode.Read(text, cls) ?? throw new Xunit.Sdk.XunitException($"{form}'s designer code was not read");
            // Windows Forms' own code, read again, as the model's serializer writes it.
            string space = cls[..cls.LastIndexOf('.')];
            string again = $"namespace {space};\n\npartial class {cls[(space.Length + 1)..]}\n{{\n    private void InitializeComponent()\n    {{\n"
                + string.Concat(lines.Select(l => $"        {l}\n")) + "    }\n\n" + string.Concat(fields.Select(f => $"    {f}\n")) + "}\n";
            DesignerSource reread = DesignerCode.Read(again, cls) ?? throw new Xunit.Sdk.XunitException($"Windows Forms' code of {form} was not read:\n{again}");
            FormModel model = new(reread.Statements, reread.Fields, source.Layout.Qualified);
            IReadOnlyList<string> rewritten = model.Code.Method(reread.Statements) ?? [];
            if ((Unlike(rewritten, lines) ?? Unlike([.. reread.Fields.Select(FormCode.Field)], fields)) is { } otherwise)
            {
                unlike.Add($"the model writes Windows Forms' own code of {form} otherwise: {otherwise}");
            }
            IReadOnlyList<string> ours = new FormModel(source.Statements, source.Fields, source.Layout.Qualified).Code.Method(source.Statements) ?? [];
            if ((Unlike(ours, lines) ?? Unlike([.. source.Fields.Where(f => f.Name != FormModel.Container).Select(FormCode.Field)], fields)) is { } differing)
            {
                unlike.Add($"Windows Forms writes {form} otherwise than its designer file: {differing}:\n{string.Join("\n", lines)}\n{string.Join("\n", fields)}");
            }
        }
        // A list and a tree whose items and nodes are locals, each pasted beside itself.
        FormDesignPane items = Drawn(window);
        foreach (string held in (string[])["files", "nodes"])
        {
            items.Choose(held);
            items.Focus();
            Ui.Settle();
            Ui.Press(window, Ui.Shortcut(EditorActions.Copy));
            items.Choose(string.Empty);
            Ui.Settle();
            Judged(window, items, app.PathOf("Items.Designer.cs"), "FormsTreeApp.Items", $"{held} pasted", () => Ui.Press(window, Ui.Shortcut(EditorActions.Paste)), unlike);
        }
        // A control dragged into a panel, as the model moves it.
        window.OpenFile(PathNames.Canonical(app.PathOf("MainForm.cs")));
        Ui.WaitFor(() => window.EditorArea.ActiveGroup.Side is FormDesignPane shown && shown.Design.Files.Code.EndsWith("MainForm.cs", StringComparison.Ordinal), "MainForm's design to show");
        FormDesignPane main = Drawn(window);
        string designer = app.PathOf("MainForm.Designer.cs");
        DesignedBox bold = Component(main, "Bold");
        Judged(window, main, designer, "FormsTreeApp.MainForm", "Count dragged into Bold", () => DraggedTo(window, main, "Count", new Point(bold.X + 150, bold.Y + 20)), unlike);
        window.Close();
        Assert.True(unlike.Count == 0, string.Join("\n\n", unlike));
    }

    /// <summary>A panel's only control dragged out of it, each Toolbox kind the design's model makes itself added to a form (the
    /// strips and the tray's among them), then a panel's first control into it, the panel copied and pasted, a button cut and
    /// pasted back, a grid's and a list view's columns and a tab page added, a page moved up, a menu's first item, a picture,
    /// and deletes of the item, the picture box and a timer, and a split container filling a form with a menu then over it,
    /// each made by the model and written as Windows Forms' own serializers write the form and its .resx, line for line.</summary>
    private void Each_toolbox_kind_the_design_model_makes_is_written_as_windows_forms_writes_it()
    {
        (string designer, string code) = DesignedForms.Blank("Blank");
        string file = app.PathOf("Blank.Designer.cs");
        File.WriteAllText(file, designer);
        File.WriteAllText(app.PathOf("Blank.cs"), code);
        MainWindow window = app.Open(app.PathOf("Blank.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        List<string> unlike = [];
        void Made(string what, Action edit) => Judged(window, pane, file, "FormsTreeApp.Blank", what, edit, unlike);
        // A panel's only control dragged out of it, which the panel then holds nothing of, before any other stands over them.
        pane.Choose(string.Empty);
        Made("Panel in ''", () => AddFromToolbox(window, "Panel"));
        pane.Choose("panel1");
        Made("TextBox in 'panel1'", () => AddFromToolbox(window, "TextBox"));
        Made("textBox1 dragged out of panel1", () => DraggedTo(window, pane, "textBox1", new Point(300, 250)));
        foreach ((string kind, string holder) in FormKinds.All.Keys.Select(k => (k[(k.LastIndexOf('.') + 1)..], string.Empty)).Append(("TextBox", "panel1")))
        {
            pane.Choose(holder);
            Made($"{kind} in '{holder}'", () => AddFromToolbox(window, kind));
        }
        void Pressed(string component, string action)
        {
            pane.Choose(component);
            pane.Focus();
            Ui.Settle();
            Ui.Press(window, Ui.Shortcut(action));
        }
        Pressed("panel1", EditorActions.Copy);
        Made("panel1 pasted", () => Pressed(string.Empty, EditorActions.Paste));
        Made("button1 cut", () => Pressed("button1", EditorActions.Cut));
        Made("button1 pasted back", () => Pressed(string.Empty, EditorActions.Paste));
        // A grid's and a list view's columns, as their lists' editors add them, and a tab control's second page moved up.
        Made("a grid's column", () => ItemAdded(window, pane, "dataGridView1", "Columns", "System.Windows.Forms.DataGridViewTextBoxColumn"));
        foreach (string kind in (string[])["ButtonColumn", "CheckBoxColumn", "ComboBoxColumn", "ImageColumn", "LinkColumn"])
        {
            Made($"a grid's {kind}", () => ItemAdded(window, pane, "dataGridView1", "Columns", $"System.Windows.Forms.DataGridView{kind}"));
        }
        foreach (string kind in (string[])["Button", "ComboBox", "DropDownButton", "Label", "SplitButton"])
        {
            Made($"a tool strip's {kind}", () => ItemAdded(window, pane, "toolStrip1", "Items", $"System.Windows.Forms.ToolStrip{kind}"));
        }
        Made("a status strip's label", () => ItemAdded(window, pane, "statusStrip1", "Items", "System.Windows.Forms.ToolStripStatusLabel"));
        Made("a status strip's progress bar", () => ItemAdded(window, pane, "statusStrip1", "Items", "System.Windows.Forms.ToolStripProgressBar"));
        Made("a list view's column", () => ItemAdded(window, pane, "listView1", "Columns", "System.Windows.Forms.ColumnHeader"));
        Made("tabPage2 moved up", () =>
        {
            pane.Choose("tabPage2");
            MovedUp(window, pane);
        });
        Made("a tab page", () => ItemAdded(window, pane, "tabControl1", "TabPages", "System.Windows.Forms.TabPage"));
        // A strip's first item and a picture, each then taken out with what they hold; a timer taken out of the tray.
        Made("a menu's first item", () => ItemAdded(window, pane, "menuStrip1", "Items", "System.Windows.Forms.ToolStripMenuItem"));
        void Deleted(string component)
        {
            pane.Choose(component);
            pane.Focus();
            Ui.Settle();
            Ui.Press(window, "DELETE");
        }
        Made("the menu's item deleted", () => Deleted("toolStripMenuItem1"));
        string picture = app.PathOf("Dot.png");
        File.WriteAllBytes(picture, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg=="));
        window.PickFiles = (_, _, _) => Task.FromResult<IReadOnlyList<string>>([picture]);
        Made("a picture box's picture", () => Inspected(window, pane, "pictureBox1", "Image", editor => Ui.Click(editor)));
        string whole = Written(file);
        foreach ((string unread, string missing, Words said) in new[]
        {
            (app.PathOf("Words.png"), "words", Refusals.NotAPicture(Words.Verbatim("Words.png"))),
            (app.PathOf("Gone.png"), string.Empty, Refusals.PictureUnread(Words.Verbatim("Gone.png"), SystemFailures.Of(Assert.Throws<FileNotFoundException>(() => File.ReadAllBytes(app.PathOf("Gone.png")))))),
        })
        {
            if (missing.Length > 0)
            {
                File.WriteAllText(unread, missing);
            }
            picture = unread;
            window.PickFiles = (_, _, _) => Task.FromResult<IReadOnlyList<string>>([unread]);
            Inspected(window, pane, "pictureBox1", "Image", editor => Ui.Click(editor));
            Ui.WaitFor(() => window.Status == said.English, () => $"{Path.GetFileName(unread)} to be refused by its name and why, not \"{window.Status}\"");
        }
        Assert.Equal(whole, Written(file));
        Made("pictureBox1 deleted", () => Deleted("pictureBox1"));
        Made("timer1 deleted", () => Deleted("timer1"));
        Made("the form's Size typed", () => TypedIn(window, pane, string.Empty, "Size", "640, 520"));
        window.Close();
        // A split container filling a form that holds nothing, its splitter where Windows Forms lays it.
        (string filled, string filledCode) = DesignedForms.Blank("Filled");
        string filledFile = app.PathOf("Filled.Designer.cs");
        File.WriteAllText(filledFile, filled);
        File.WriteAllText(app.PathOf("Filled.cs"), filledCode);
        MainWindow split = app.Open(app.PathOf("Filled.cs"), languageServer: false);
        FormDesignPane splitPane = Drawn(split);
        splitPane.Choose(string.Empty);
        Judged(split, splitPane, filledFile, "FormsTreeApp.Filled", "SplitContainer filling the form", () => AddFromToolbox(split, "SplitContainer"), unlike);
        // A menu over it, the split moving down for it.
        splitPane.Choose(string.Empty);
        Judged(split, splitPane, filledFile, "FormsTreeApp.Filled", "MenuStrip over the filling split", () => AddFromToolbox(split, "MenuStrip"), unlike);
        split.Close();
        Assert.True(unlike.Count == 0, string.Join("\n\n", unlike));
    }

    /// <summary>An edit made in a design (<paramref name="edit"/>), which the design's model is to make, held to what Windows
    /// Forms' own serializers write of the form it makes, line for line, fields too; what differs said in <paramref name="unlike"/>.</summary>
    private static void Judged(MainWindow window, FormDesignPane pane, string file, string cls, string what, Action edit, List<string> unlike)
    {
        string before = Written(file);
        edit();
        Ui.WaitFor(() => Written(file) != before, () => $"{what} to be written, where the status bar says {window.Status}");
        Compared(pane, file, cls, what, unlike);
    }

    /// <summary>A form's designer file and its .resx files (a localizable form's edit may change those alone), as they stand.</summary>
    private static string Written(string file)
    {
        string stem = file[..^".Designer.cs".Length];
        return string.Concat(Directory.GetFiles(Path.GetDirectoryName(file)!, $"{Path.GetFileName(stem)}*.resx").Order(StringComparer.Ordinal).Append(file)
            .Select(f => $"{f}\n{File.ReadAllText(f)}\n"));
    }

    /// <summary>A form's designer file and .resx files held to what Windows Forms' own serializers write of the form drawn,
    /// line for line, fields too, a .resx element by element, a picture by its pixels; what differs said in <paramref name="unlike"/>.</summary>
    private static void Compared(FormDesignPane pane, string file, string cls, string what, List<string> unlike)
    {
        pane.Design.AskWritten();
        Ui.WaitFor(() => pane.Design.WindowsFormsWrote is not null, () => $"the designer to write the form after {what}, not \"{pane.Design.Status}\"", TimeSpan.FromMinutes(1));
        (IReadOnlyList<string> lines, IReadOnlyList<string> fields, IReadOnlyList<DesignResourceFile> resources) = pane.Design.WindowsFormsWrote!.Value;
        DesignerSource source = DesignerCode.Read(File.ReadAllText(file), cls) ?? throw new Xunit.Sdk.XunitException($"The form after {what} was not read");
        IReadOnlyList<string> ours = new FormModel(source.Statements, source.Fields, source.Layout.Qualified).Code.Method(source.Statements) ?? [];
        IReadOnlyList<string> declared = [.. source.Fields.Where(f => f.Name != FormModel.Container).Select(FormCode.Field)];
        // A language's edit leaves the code's lines where they are, where Windows Forms moves every ApplyResources and adds tool tips.
        bool speaking = pane.Design.Language is not null and not "(Default)";
        if (speaking)
        {
            ours = [.. ours.Order(StringComparer.Ordinal)];
            lines = [.. lines.Where(l => ours.Contains(l) || !l.Contains(".SetToolTip(", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
        }
        if (Unlike(ours, lines) is { } line)
        {
            unlike.Add($"{what}: {line}; Windows Forms writes:\n{string.Join("\n", lines)}");
        }
        if (Unlike(declared, fields) is { } field)
        {
            unlike.Add($"{what}, its fields: {field}");
        }
        string stem = file[..^".Designer.cs".Length];
        foreach (string culture in resources.Select(r => r.Culture).Append(string.Empty).Distinct())
        {
            string resx = culture.Length == 0 ? $"{stem}.resx" : $"{stem}.{culture}.resx";
            if (ResxDiffers(File.Exists(resx) ? File.ReadAllText(resx) : null, resources.FirstOrDefault(r => r.Culture == culture)?.Text, speaking, changes: culture.Length > 0) is { } differs)
            {
                unlike.Add($"{what}: {Path.GetFileName(resx)} {differs}");
            }
        }
    }

    /// <summary>Where lines written first differ from Windows Forms', both as they stand there; null where they are the same.</summary>
    private static string? Unlike(IReadOnlyList<string> ours, IReadOnlyList<string> theirs)
    {
        int at = ours.Zip(theirs).TakeWhile(p => p.First == p.Second).Count();
        return at == ours.Count && at == theirs.Count ? null : $"line {at + 1} is \"{ours.ElementAtOrDefault(at)}\", where Windows Forms writes \"{theirs.ElementAtOrDefault(at)}\"";
    }

    /// <summary>What a form's .resx holds otherwise than Windows Forms writes (its values, metadata and assemblies, a picture by
    /// its pixels), none of either counting as no file; designed in a language (<paramref name="speaking"/>), the empty tool tips it
    /// gives every control aside, and of a language's file, only what Windows Forms would change (<paramref name="changes"/>), which is all
    /// it writes of one. Null where they hold the same.</summary>
    private static string? ResxDiffers(string? ours, string? theirs, bool speaking, bool changes)
    {
        Dictionary<(string, string), XElement> mine = Elements(ours);
        Dictionary<(string, string), XElement> written = Elements(theirs);
        foreach ((string Kind, string Name) key in mine.Keys.Union(written.Keys))
        {
            if (!mine.TryGetValue(key, out XElement? own))
            {
                if (speaking && key.Name.EndsWith(".ToolTip", StringComparison.Ordinal) && written[key].Element("value")?.Value.Length == 0)
                {
                    continue;
                }
                return $"lacks {key.Kind} {key.Name}, which Windows Forms writes as {written[key]}";
            }
            if (!written.TryGetValue(key, out XElement? its))
            {
                if (changes)
                {
                    continue;
                }
                return $"holds {key.Kind} {key.Name}, which Windows Forms writes none of: {own}";
            }
            bool pictures = own.Attribute("mimetype")?.Value == "application/x-microsoft.net.object.bytearray.base64" && own.Attribute("type")?.Value == its.Attribute("type")?.Value;
            if (pictures ? !Pixels(own.Value).SequenceEqual(Pixels(its.Value)) : own.ToString(SaveOptions.DisableFormatting) != its.ToString(SaveOptions.DisableFormatting))
            {
                return $"writes {key.Kind} {key.Name} as {own}, Windows Forms as {its}";
            }
        }
        return null;

        static Dictionary<(string, string), XElement> Elements(string? resx) => resx is null ? []
            : XDocument.Parse(resx.ReplaceLineEndings("\n"), LoadOptions.PreserveWhitespace).Root!.Elements().Where(e => e.Name.LocalName is "data" or "metadata" or "assembly")
                .ToDictionary(e => (e.Name.LocalName, e.Attribute(e.Name.LocalName == "assembly" ? "alias" : "name")?.Value ?? string.Empty));
    }

    /// <summary>A picture's pixels, its size first, from its bytes in base64.</summary>
    private static int[] Pixels(string base64)
    {
        using MemoryStream bytes = new(Convert.FromBase64String(string.Concat(base64.Where(c => !char.IsWhiteSpace(c)))));
        using Avalonia.Media.Imaging.Bitmap picture = new(bytes);
        int[] pixels = new int[(picture.PixelSize.Width * picture.PixelSize.Height) + 2];
        System.Runtime.InteropServices.GCHandle pinned = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            picture.CopyPixels(new PixelRect(picture.PixelSize), pinned.AddrOfPinnedObject() + 8, (pixels.Length - 2) * 4, picture.PixelSize.Width * 4);
        }
        finally
        {
            pinned.Free();
        }
        pixels[0] = picture.PixelSize.Width;
        pixels[1] = picture.PixelSize.Height;
        return pixels;
    }

    /// <summary>A control dragged by its middle to a point of the frame.</summary>
    private static void DraggedTo(MainWindow window, FormDesignPane pane, string field, Point to)
    {
        DesignedBox box = Component(pane, field);
        Point from = new(box.X + (box.Width / 2), box.Y + (box.Height / 2));
        Ui.Drag(window, pane.Frame.TranslatePoint(from, window)!.Value, pane.Frame.TranslatePoint(to, window)!.Value);
    }

    private void A_lists_items_are_written_a_line_an_item_and_a_menu_item_is_added_under_the_help_menu()
    {
        string file = app.PathOf("MainForm.Designer.cs");
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        window.ShowToolWindow(ToolWindowIds.Structure);
        DesignedBox list = Component(pane, "List");
        Ui.Click(pane.Frame, new Point(list.X + (list.Width / 2), list.Y + (list.Height / 2)));
        FormProperties properties = window.FormProperties ?? throw new Xunit.Sdk.XunitException("The Properties window shows no properties of the chosen component");
        Ui.WaitFor(() => properties.Rows.Any(r => r.Property is { Name: "Items", Lines: not null }), () => $"List's Items to be offered a line an item, not \"{properties.Said}\"");
        Ui.Click(properties.EditorOf("Items") ?? throw new Xunit.Sdk.XunitException("List's Items show no button to edit them"));
        ItemsPopup popup = properties.EditingItems ?? throw new Xunit.Sdk.XunitException("Edit Items opened no popup");
        Ui.WaitFor(() => popup.Lines.IsFocused, "the items' box to take the keys");
        window.KeyTextInput("One");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("Two");
        Ui.ClickButton(popup, "OK");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("List.Items.AddRange(new object[] { \"One\", \"Two\" });", StringComparison.Ordinal),
            () => $"List's items to be written, where the status bar says {window.Status}");
        List<string> unlike = [];
        Compared(pane, file, "FormsTreeApp.MainForm", "List's items", unlike);
        Assert.True(unlike.Count == 0, $"List's items: {string.Join("\n", unlike)}");
        // A text box completes with words alone: its list takes no array of objects.
        DesignedBox box = Component(pane, "NameBox");
        Ui.Click(pane.Frame, new Point(box.X + (box.Width / 2), box.Y + (box.Height / 2)));
        const string Completes = "AutoCompleteCustomSource";
        Ui.WaitFor(() => properties.Rows.Any(r => r.Property is { Name: Completes, Lines: not null }), () => $"NameBox's {Completes} to be offered a line a word, not \"{properties.Said}\"");
        Ui.Click(properties.EditorOf(Completes) ?? throw new Xunit.Sdk.XunitException($"NameBox's {Completes} shows no button to edit it"));
        ItemsPopup words = properties.EditingItems ?? throw new Xunit.Sdk.XunitException("Edit Items opened no popup for a text box's words");
        Ui.WaitFor(() => words.Lines.IsFocused, "the words' box to take the keys");
        window.KeyTextInput("apple");
        Ui.ClickButton(words, "OK");
        Ui.WaitFor(() => File.ReadAllText(file).Contains($"NameBox.{Completes}.AddRange(new string[] {{ \"apple\" }});", StringComparison.Ordinal),
            () => $"NameBox's words to be written, where the status bar says {window.Status}");
        DesignedBox help = Component(pane, "HelpItem");
        Ui.Click(pane.Frame, new Point(help.X + (help.Width / 2), help.Y + (help.Height / 2)));
        Ui.WaitFor(() => properties.EditorOf("DropDownItems") is ComboBox, () => $"HelpItem's DropDownItems to offer items to add, not \"{properties.Said}\", {pane.Chosen?.Field} chosen, "
            + $"its row {properties.Rows.FirstOrDefault(r => r.Name == "DropDownItems")?.Property?.ToString() ?? "missing"} among [{string.Join(", ", properties.Rows.Select(r => r.Name))}]");
        Judged(window, pane, file, "FormsTreeApp.MainForm", "a menu item under Help", () => Pick(properties, "DropDownItems", "System.Windows.Forms.ToolStripMenuItem,"), unlike);
        string added = File.ReadAllText(file).ReplaceLineEndings("\n");
        Assert.Contains("        HelpItem.DropDownItems.AddRange(new ToolStripItem[] { toolStripMenuItem1 });\n", added);
        Assert.Contains("        toolStripMenuItem1 = new ToolStripMenuItem();\n", added);
        Assert.Contains("        toolStripMenuItem1.Text = \"toolStripMenuItem1\";\n", added);
        Ui.WaitFor(() => window.StructureView.Rows.Any(r => r is { Name: "toolStripMenuItem1", Depth: 3 }),
            () => $"the new menu item to be outlined under Help, not [{string.Join(", ", window.StructureView.Rows.Select(r => $"{r.Name}@{r.Depth}"))}]");
        Ui.WaitFor(() => pane.Chosen?.Field == "toolStripMenuItem1", () => $"the new menu item to be chosen, not {pane.Chosen?.Field ?? "nothing"}");
        Judged(window, pane, file, "FormsTreeApp.MainForm", "a second menu item under Help", () => ItemAdded(window, pane, "HelpItem", "DropDownItems", "System.Windows.Forms.ToolStripMenuItem"), unlike);
        Assert.Contains("HelpItem.DropDownItems.AddRange(new ToolStripItem[] { toolStripMenuItem1, toolStripMenuItem2 });", File.ReadAllText(file));
        Assert.Equal("toolStripMenuItem2", pane.Chosen?.Field);
        Judged(window, pane, file, "FormsTreeApp.MainForm", "the second menu item moved up", () => MovedUp(window, pane), unlike);
        Assert.Contains("HelpItem.DropDownItems.AddRange(new ToolStripItem[] { toolStripMenuItem2, toolStripMenuItem1 });", File.ReadAllText(file));
        // A text box on the strip makes it and its other items taller.
        Judged(window, pane, file, "FormsTreeApp.MainForm", "a text box on the strip", () => ItemAdded(window, pane, "Strip", "Items", "System.Windows.Forms.ToolStripTextBox"), unlike);
        Judged(window, pane, file, "FormsTreeApp.MainForm", "a separator under Help", () => ItemAdded(window, pane, "HelpItem", "DropDownItems", "System.Windows.Forms.ToolStripSeparator"), unlike);
        window.Close();
        Assert.True(unlike.Count == 0, string.Join("\n\n", unlike));
    }

    /// <summary>A group box's, a split container's panels', a flow's and a table's controls added, a label's text and a button's
    /// dock laid out, a tool tip's text on a button and the button's context menu, the tool tip's icon, and kinds the model makes
    /// only as the Toolbox makes them (a property grid, a splitter, a tool strip container, two navigators, a scrollable control),
    /// each made by the model and written as Windows Forms' own serializers write the form, line for line.</summary>
    private void Holders_and_layout_panels_take_controls_and_laid_out_values_tool_tips_and_references_are_written_as_windows_forms_writes_them()
    {
        (string designer, string code) = DesignedForms.Blank("Holders");
        string file = app.PathOf("Holders.Designer.cs");
        File.WriteAllText(file, designer);
        File.WriteAllText(app.PathOf("Holders.cs"), code);
        MainWindow window = app.Open(app.PathOf("Holders.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        List<string> unlike = [];
        void Made(string what, Action edit) => Judged(window, pane, file, "FormsTreeApp.Holders", what, edit, unlike);
        foreach ((string holder, string kind) in (IEnumerable<(string, string)>)[("", "GroupBox"), ("groupBox1", "Button"), ("", "SplitContainer"), ("splitContainer1.Panel2", "Label"),
            ("splitContainer1.Panel1", "Button"), ("", "FlowLayoutPanel"), ("flowLayoutPanel1", "Button"), ("flowLayoutPanel1", "Label"), ("", "TableLayoutPanel"),
            ("tableLayoutPanel1", "Button"), ("tableLayoutPanel1", "Button"), ("", "PropertyGrid"), ("", "Splitter"), ("", "ToolTip"), ("", "ContextMenuStrip")])
        {
            pane.Choose(holder);
            Made($"{kind} in '{holder}'", () => AddFromToolbox(window, kind));
        }
        void Typed(string component, string property, string text) => Made($"{component}'s {property} typed", () => TypedIn(window, pane, component, property, text));
        Typed("label1", "Text", "A label that is longer");
        Typed("button1", "ToolTip", "Press me");
        Made("button1's context menu", () => Inspected(window, pane, "button1", "ContextMenuStrip", _ => Pick(window.FormProperties!, "ContextMenuStrip", "contextMenuStrip1")));
        Made("button2 docked", () => Inspected(window, pane, "button2", "Dock", _ => Pick(window.FormProperties!, "Dock", "Fill")));
        Made("toolTip1's icon", () => Inspected(window, pane, "toolTip1", "ToolTipIcon", _ => Pick(window.FormProperties!, "ToolTipIcon", "Info")));
        foreach (string kind in (string[])["ToolStripContainer", "BindingNavigator", "BindingNavigator", "ScrollableControl"])
        {
            pane.Choose(string.Empty);
            Made($"{kind} on the form", () => AddFromToolbox(window, kind));
        }
        window.Close();
        Assert.True(unlike.Count == 0, string.Join("\n\n", unlike));
    }

    /// <summary>Two docked navigators with more items than they have room for, over a flow of two buttons: each item drawn lies on
    /// its strip, one that isn't has no place, chosen or not, so a press below the strips takes the button drawn there, and a
    /// drag moves it.</summary>
    private void A_press_takes_what_is_drawn_there_never_a_strips_item_that_has_no_room_on_it()
    {
        (string designer, string code) = DesignedForms.Blank("Crowded");
        string file = app.PathOf("Crowded.Designer.cs");
        File.WriteAllText(file, designer.Replace("new Size(400, 300)", "new Size(180, 220)", StringComparison.Ordinal));
        File.WriteAllText(app.PathOf("Crowded.cs"), code);
        MainWindow window = app.Open(app.PathOf("Crowded.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        void Added(string holder, string kind)
        {
            string before = File.ReadAllText(file);
            pane.Choose(holder);
            AddFromToolbox(window, kind);
            Ui.WaitFor(() => File.ReadAllText(file) != before && !pane.Design.Editing, () => $"a {kind} to be written, where the status bar says {window.Status}");
            Ui.Settle();
        }
        Added(string.Empty, "BindingNavigator");
        Added(string.Empty, "BindingNavigator");
        Added(string.Empty, "FlowLayoutPanel");
        TypedIn(window, pane, "flowLayoutPanel1", "Location", "4, 70");
        Ui.WaitFor(() => Component(pane, "flowLayoutPanel1").Laid is { Y: 70 }, "the flow to be moved below the navigators");
        Added("flowLayoutPanel1", "Button");
        Added("flowLayoutPanel1", "Button");

        IReadOnlyList<DesignedBox> all = pane.Design.Components;
        string[] twice = [.. all.GroupBy(c => c.Field).Where(g => g.Count() > 1).Select(g => g.Key)];
        Assert.True(twice.Length == 0, $"Listed twice, as a strip's item and as the control in it: {string.Join(", ", twice)}");
        foreach (DesignedBox strip in all.Where(c => c.Type == "BindingNavigator"))
        {
            List<DesignedBox> items = [.. all.Where(c => c.Parent == strip.Field)];
            Assert.Contains(items, i => i.Width == 0);
            string[] astray = [.. items.Where(i => i.Width > 0 && (i.X < strip.X || i.Y < strip.Y || i.X + i.Width > strip.X + strip.Width || i.Y + i.Height > strip.Y + strip.Height)).Select(i => $"{i.Field} at {i.X},{i.Y}")];
            Assert.True(astray.Length == 0, $"Items are placed off {strip.Field}, which lies at {strip.X},{strip.Y}, {strip.Width} by {strip.Height}: {string.Join(", ", astray)}");
        }
        foreach (string item in all.Where(c => c.Width == 0 && c.Parent?.StartsWith("bindingNavigator", StringComparison.Ordinal) == true).Select(c => c.Field).ToList())
        {
            pane.Choose(item);
            Assert.Equal("button2", pane.ComponentAt(Middle(Component(pane, "button2")))?.Field);
        }
        DesignedBox first = Component(pane, "button1");
        DraggedTo(window, pane, "button2", new Point(first.X + 5, first.Y + (first.Height / 2)));
        Ui.WaitFor(() => File.ReadAllText(file) is var now && now.IndexOf("flowLayoutPanel1.Controls.Add(button2);", StringComparison.Ordinal) is > 0 and var second
            && second < now.IndexOf("flowLayoutPanel1.Controls.Add(button1);", StringComparison.Ordinal), () => $"button2 dragged before button1 in the flow, where the status bar says {window.Status} and {pane.Chosen?.Field} is chosen");
        window.Close();

        static Point Middle(DesignedBox box) => new(box.X + (box.Width / 2), box.Y + (box.Height / 2));
    }

    /// <summary>A flow's control dragged before another and a table's into a free cell, then a form's font and its scale mode
    /// changed with a button, a label and a menu on it, and a panel's font with a text box in it, each written as Windows Forms'
    /// own serializers write the form, line for line.</summary>
    private void A_flows_and_tables_controls_dragged_and_a_forms_font_and_scale_mode_are_written_as_windows_forms_writes_them()
    {
        (string designer, string code) = DesignedForms.Blank("Scaled");
        string file = app.PathOf("Scaled.Designer.cs");
        File.WriteAllText(file, designer);
        File.WriteAllText(app.PathOf("Scaled.cs"), code);
        MainWindow window = app.Open(app.PathOf("Scaled.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        List<string> unlike = [];
        void Made(string what, Action edit) => Judged(window, pane, file, "FormsTreeApp.Scaled", what, edit, unlike);
        void Added(params (string Holder, string Kind)[] kinds)
        {
            foreach ((string holder, string kind) in kinds)
            {
                pane.Choose(holder);
                Made($"{kind} in '{holder}'", () => AddFromToolbox(window, kind));
            }
        }
        void Typed(string component, string property, string text) => Made($"{component}'s {property} typed", () => TypedIn(window, pane, component, property, text));
        Added(("", "FlowLayoutPanel"), ("", "TableLayoutPanel"));
        Typed("tableLayoutPanel1", "Location", "200, 150");
        Added(("flowLayoutPanel1", "Button"), ("flowLayoutPanel1", "Button"), ("flowLayoutPanel1", "Label"), ("tableLayoutPanel1", "Button"), ("tableLayoutPanel1", "Button"));
        DesignedBox first = Component(pane, "button1");
        Made("label1 dragged before button1", () => DraggedTo(window, pane, "label1", new Point(first.X + 5, first.Y + (first.Height / 2))));
        DesignedBox table = Component(pane, "tableLayoutPanel1");
        Made("button4 dragged into the table's free cell", () => DraggedTo(window, pane, "button4", new Point(table.X + (table.Width * 3 / 4), table.Y + (table.Height * 3 / 4))));
        Added(("", "Button"), ("", "Label"), ("", "MenuStrip"), ("", "Panel"), ("panel1", "TextBox"));
        Typed("panel1", "Font", "Consolas, 11pt");
        Typed(string.Empty, "Font", "Segoe UI, 12pt");
        foreach ((string what, string mode) in new[] { ("the form scaled by its screen's", "Dpi"), ("the form scaled by nothing", "None"), ("the form scaled by its font's again", "Font") })
        {
            Made(what, () => Inspected(window, pane, string.Empty, "AutoScaleMode", _ => Pick(window.FormProperties!, "AutoScaleMode", mode)));
        }
        window.Close();
        Assert.True(unlike.Count == 0, string.Join("\n\n", unlike));
    }

    /// <summary>A form made localizable and edited in its default language (components added, a menu's item, a move and a
    /// resize by the keys, texts, a colour, an anchor, a tool tip, a reset, a delete, Bring to Front), then in French (texts, a
    /// move, a resize, a tool tip, a colour), each made by the model and written as Windows Forms' own serializers write the form
    /// and every .resx of it; in French a component added is refused, and a text reset takes French's own out, the neutral
    /// one's shown again; back in the default language a text goes to the neutral .resx, and the form is made plain again.</summary>
    private void A_localizable_forms_edits_in_its_default_language_and_in_french_are_written_as_windows_forms_writes_them()
    {
        (string designer, string blank) = DesignedForms.Blank("Local");
        string file = app.PathOf("Local.Designer.cs");
        File.WriteAllText(file, designer);
        File.WriteAllText(app.PathOf("Local.cs"), blank);
        MainWindow window = app.Open(app.PathOf("Local.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        List<string> unlike = [];
        void Made(string what, Action edit) => Judged(window, pane, file, "FormsTreeApp.Local", what, edit, unlike);
        void Added(string holder, string kind)
        {
            pane.Choose(holder);
            Made($"{kind} in '{holder}'", () => AddFromToolbox(window, kind));
        }
        void Typed(string component, string property, string text) => Made($"{component}'s {property} typed", () => TypedIn(window, pane, component, property, text));
        void Keyed(string component, string keys) => Made($"{component} {keys}", () =>
        {
            pane.Choose(component);
            pane.Focus();
            Ui.Settle();
            Ui.Press(window, keys);
        });
        void Reset(string component, string property) => Made($"{component}'s {property} reset", () =>
        {
            Outlined(window, component);
            Ui.WaitFor(() => pane.Chosen?.Field == component && pane.Design.Inspected == component && window.FormProperties?.Rows.Any(r => r.Name == property) == true,
                () => $"{component}'s {property} to be listed, {pane.Chosen?.Field} chosen, {pane.Design.Inspected} listed");
            window.FormProperties!.Choose(property);
            Ui.ChooseFromMenu(window.FormProperties.GetVisualDescendants().OfType<ListBox>().First(), "Reset");
        });
        void Spoken(string language)
        {
            Outlined(window, string.Empty);
            Ui.WaitFor(() => window.FormProperties?.Rows.Any(r => r.Name == "Language") == true, "the form's Language to be listed");
            Type(window, window.FormProperties!, "Language", language);
            Ui.WaitFor(() => pane.Design.Language == language && !pane.Design.Editing, () => $"the form to be designed in {language}, not {pane.Design.Language}");
            Ui.Settle();
        }
        try
        {
            foreach (string kind in (string[])["Button", "Label", "MenuStrip", "ToolTip"])
            {
                Added(string.Empty, kind);
            }
            Typed("button1", "ToolTip", "Press it");
            Made("the form made localizable", () => Inspected(window, pane, string.Empty, "Localizable", _ => Pick(window.FormProperties!, "Localizable", "True")));
            Added(string.Empty, "TextBox");
            Added(string.Empty, "Panel");
            Added("panel1", "CheckBox");
            Made("a menu's first item", () => ItemAdded(window, pane, "menuStrip1", "Items", "System.Windows.Forms.ToolStripMenuItem"));
            Keyed("button1", "RIGHT");
            Keyed("button1", "shift DOWN");
            Typed("button1", "Text", "Press");
            Typed("button1", "BackColor", "Red");
            Typed("button1", "Anchor", "Top, Right");
            Reset("label1", "Text");
            Typed("button1", "ToolTip", "Again");
            Keyed("textBox1", "DELETE");
            Made("label1 brought to the front", () =>
            {
                pane.Choose("label1");
                pane.Focus();
                Ui.Settle();
                Assert.True(window.Perform(AppActions.FormBringToFront), "Bring to Front did not run on label1");
            });
            Spoken("French");
            string code = File.ReadAllText(file);
            string neutral = File.ReadAllText(app.PathOf("Local.resx"));
            Typed("button1", "Text", "Appuyer");
            Keyed("button1", "RIGHT");
            Keyed("button1", "shift DOWN");
            Typed("label1", "Text", "Une étiquette");
            Typed("button1", "ToolTip", "Appuyez");
            Assert.True(code == File.ReadAllText(file), $"French's texts and places changed the form's code, which was:\n{code}\nand is:\n{File.ReadAllText(file)}");
            Assert.True(neutral == File.ReadAllText(app.PathOf("Local.resx")), "French's texts and places changed the neutral .resx");
            Typed("button1", "BackColor", "Blue");
            // French's own text taken out, which shows the neutral one again where Windows Forms' own designer changes nothing.
            string french = app.PathOf("Local.fr.resx");
            Reset("button1", "Text");
            Assert.DoesNotContain("Appuyer", File.ReadAllText(french));
            // A component is added only in the default language: the Toolbox offers none, saying why, and a menu's item is refused.
            string before = Written(file);
            window.ShowToolWindow(ToolWindowIds.Toolbox);
            Ui.WaitFor(() => window.ToolboxWindow.Said == Refusals.AddedInDefaultLanguage.Shown, () => $"the Toolbox to say why it offers nothing in French, not \"{window.ToolboxWindow.Said}\"");
            ItemAdded(window, pane, "menuStrip1", "Items", "System.Windows.Forms.ToolStripMenuItem");
            Ui.WaitFor(() => window.Status == Refusals.AddedInDefaultLanguage.Shown, () => $"a menu's item to be refused in French, where the status bar says {window.Status}");
            Assert.Equal(before, Written(file));
            Spoken("(Default)");
            Typed("button1", "Text", "Push");
            Assert.Contains("<value>Push</value>", File.ReadAllText(app.PathOf("Local.resx")));
            Made("the form made plain again", () => Inspected(window, pane, string.Empty, "Localizable", _ => Pick(window.FormProperties!, "Localizable", "False")));
        }
        catch (Exception failed) when (unlike.Count > 0)
        {
            // What Windows Forms wrote otherwise before the step failed is said with its failure.
            throw new Xunit.Sdk.XunitException($"{failed.Message}\n\nBefore it:\n{string.Join("\n\n", unlike)}");
        }
        window.Close();
        Assert.True(unlike.Count == 0, string.Join("\n\n", unlike));
    }

    /// <summary>A text box's password character, a button's cursor, tag, a part of its font and of its flat look, a moment, its
    /// colour given and reset, its modifiers and lock, and a member made a local; controls dragged into a flow, a table, a split
    /// container's panel and a panel of another font, one resized in its flow; each made by the model and written as Windows
    /// Forms' own serializers write the form and its .resx, line for line; then a text box's password character and a button's
    /// bold font on a localizable form, and Bring to Front and Send to Back where the form adds its controls in one AddRange.</summary>
    private void Values_design_only_properties_and_moves_into_layout_panels_are_written_as_windows_forms_writes_them()
    {
        (string designer, string code) = DesignedForms.Blank("Valued");
        string file = app.PathOf("Valued.Designer.cs");
        File.WriteAllText(file, designer);
        File.WriteAllText(app.PathOf("Valued.cs"), code);
        MainWindow window = app.Open(app.PathOf("Valued.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        List<string> unlike = [];
        void Made(string what, Action edit) => Judged(window, pane, file, "FormsTreeApp.Valued", what, edit, unlike);
        void Added(string holder, string kind)
        {
            pane.Choose(holder);
            Made($"{kind} in '{holder}'", () => AddFromToolbox(window, kind));
        }
        void Typed(string component, string property, string text) => Made($"{component}'s {property} {text}", () => Given(window, pane, component, property, text));
        void Reset(string component, string property) => Made($"{component}'s {property} reset", () =>
        {
            TypedIn(window, pane, component, property, null);
            window.FormProperties!.Choose(property);
            Ui.ChooseFromMenu(window.FormProperties.GetVisualDescendants().OfType<ListBox>().First(), "Reset");
        });
        void Dragged(string component, string into) => Made($"{component} dragged into {into}", () =>
        {
            DesignedBox holder = Component(pane, into);
            DraggedTo(window, pane, component, new Point(holder.X + (holder.Width / 2), holder.Y + (holder.Height / 2)));
        });
        try
        {
            Added(string.Empty, "TextBox");
            Typed("textBox1", "PasswordChar", "*");
            Added(string.Empty, "Button");
            Typed("button1", "Cursor", "Hand");
            Typed("button1", "Tag", "shelf");
            Typed("button1", "Font.Bold", "True");
            Typed("button1", "FlatAppearance.BorderSize", "0");
            Typed("button1", "BackColor", "Red");
            Reset("button1", "BackColor");
            Typed("button1", "Modifiers", "Public");
            Typed("button1", "Locked", "True");
            Added(string.Empty, "DateTimePicker");
            Typed("dateTimePicker1", "Value", new DateTime(2026, 1, 2).ToString("d", System.Globalization.CultureInfo.CurrentCulture));
            Added(string.Empty, "Label");
            Typed("label1", "GenerateMember", "False");
            // Four holders apart in the form's 400 by 300, under what the form holds at its corner.
            Added(string.Empty, "FlowLayoutPanel");
            Typed("flowLayoutPanel1", "Location", "0, 60");
            Added(string.Empty, "TableLayoutPanel");
            Typed("tableLayoutPanel1", "Location", "200, 60");
            Added(string.Empty, "SplitContainer");
            Typed("splitContainer1", "Location", "0, 170");
            Added(string.Empty, "Panel");
            Typed("panel1", "Location", "200, 170");
            Typed("panel1", "Font", "Consolas, 11pt");
            Added(string.Empty, "Button");
            Dragged("button2", "flowLayoutPanel1");
            Added(string.Empty, "Button");
            Dragged("button3", "tableLayoutPanel1");
            Added(string.Empty, "Button");
            Dragged("button4", "splitContainer1.Panel1");
            Added(string.Empty, "CheckBox");
            Dragged("checkBox1", "panel1");
            Made("button2 widened in its flow", () =>
            {
                pane.Choose("button2");
                pane.Focus();
                Ui.Settle();
                Ui.Press(window, "shift RIGHT");
            });
            window.Close();
            // On a localizable form, a character and a font's part kept in its .resx, a lock in its metadata.
            (string spoken, string spokenCode) = DesignedForms.Blank("Spoken");
            file = app.PathOf("Spoken.Designer.cs");
            File.WriteAllText(file, spoken);
            File.WriteAllText(app.PathOf("Spoken.cs"), spokenCode);
            window = app.Open(app.PathOf("Spoken.cs"), languageServer: false);
            pane = Drawn(window);
            void Spoken(string what, Action edit) => Judged(window, pane, file, "FormsTreeApp.Spoken", what, edit, unlike);
            void Said(string component, string property, string text) => Spoken($"{component}'s {property} {text}", () => Given(window, pane, component, property, text));
            pane.Choose(string.Empty);
            Spoken("TextBox", () => AddFromToolbox(window, "TextBox"));
            pane.Choose(string.Empty);
            Spoken("Button", () => AddFromToolbox(window, "Button"));
            Said(string.Empty, "Localizable", "True");
            Said("textBox1", "PasswordChar", "#");
            Said("button1", "Font.Italic", "True");
            Said("button1", "Locked", "True");
            window.Close();
            // A form adding its controls at once in a qualified file, a control brought to the front and one sent to the back.
            file = app.PathOf("Ranged.Designer.cs");
            File.WriteAllText(file, DesignedForms.Ranged);
            File.WriteAllText(app.PathOf("Ranged.cs"), DesignedForms.RangedCode);
            window = app.Open(app.PathOf("Ranged.cs"), languageServer: false);
            pane = Drawn(window);
            void Ordered(string component, string action) => Judged(window, pane, file, "FormsTreeApp.Ranged", $"{component} {action}", () =>
            {
                pane.Choose(component);
                pane.Focus();
                Ui.Settle();
                Assert.True(window.Perform(action), $"{action} did not run on {component}");
            }, unlike);
            Ordered("button1", AppActions.FormBringToFront);
            Ordered("button1", AppActions.FormSendToBack);
            window.Close();
            // An item of a kind of the project's own, which its collection's editor makes.
            File.WriteAllText(app.PathOf("Shelf.cs"), DesignedForms.Shelf);
            Built(app.Folder);
            (string shelved, string shelvedCode) = DesignedForms.Blank("Shelved");
            file = app.PathOf("Shelved.Designer.cs");
            File.WriteAllText(file, shelved);
            File.WriteAllText(app.PathOf("Shelved.cs"), shelvedCode);
            window = app.Open(app.PathOf("Shelved.cs"), languageServer: false);
            pane = Drawn(window);
            pane.Choose(string.Empty);
            Judged(window, pane, file, "FormsTreeApp.Shelved", "Shelf", () => AddFromToolbox(window, "Shelf"), unlike);
            Judged(window, pane, file, "FormsTreeApp.Shelved", "a book on the shelf", () => ItemAdded(window, pane, "shelf1", "Books", "FormsTreeApp.Book"), unlike);
            Judged(window, pane, file, "FormsTreeApp.Shelved", "a second book on the shelf", () => ItemAdded(window, pane, "shelf1", "Books", "FormsTreeApp.Book"), unlike);
        }
        catch (Exception failed) when (unlike.Count > 0)
        {
            throw new Xunit.Sdk.XunitException($"{failed.Message}\n\nBefore it:\n{string.Join("\n\n", unlike)}");
        }
        window.Close();
        Assert.True(unlike.Count == 0, string.Join("\n\n", unlike));
    }

    /// <summary>A property given a value in the Properties window: chosen from its row's list where it offers one, else typed;
    /// a part's row under its value's, opened first.</summary>
    private static void Given(MainWindow window, FormDesignPane pane, string component, string property, string text)
    {
        int dot = property.IndexOf('.');
        TypedIn(window, pane, component, dot < 0 ? property : property[..dot], null);
        FormProperties properties = window.FormProperties!;
        if (dot > 0 && properties.Rows.All(r => r.Name != property))
        {
            properties.Toggle(properties.Rows.First(r => r.Name == property[..dot]));
        }
        properties.Choose(property);
        Ui.Settle();
        if (properties.EditorOf(property) is ComboBox)
        {
            Pick(properties, property, text);
            return;
        }
        Type(window, properties, property, text);
    }

    /// <summary>A component chosen in the design and a value typed into one of its properties' rows.</summary>
    private static void TypedIn(MainWindow window, FormDesignPane pane, string component, string property, string? text)
    {
        Outlined(window, component);
        window.ShowToolWindow(ToolWindowIds.Properties);
        Ui.WaitFor(() => pane.Chosen?.Field == component && pane.Design.Inspected == component && window.FormProperties?.Rows.Any(r => r.Name == property) == true,
            () => $"{component}'s {property} to be listed, {pane.Chosen?.Field} chosen, {pane.Design.Inspected} listed");
        if (text is not null)
        {
            Type(window, window.FormProperties!, property, text);
        }
    }

    /// <summary>A component (the form's empty) chosen by a click on its row in the Structure window's outline.</summary>
    private static void Outlined(MainWindow window, string component)
    {
        window.ShowToolWindow(ToolWindowIds.Structure);
        Ui.WaitFor(() => window.StructureView.Rows.Any(r => (component.Length == 0 ? r.Depth == 0 : r.Name == component)), () => $"the outline to list {component}");
        window.StructureView.ChooseRow(r => (component.Length == 0 ? r.Depth == 0 : r.Name == component));
        ListBox outline = window.StructureView.GetVisualDescendants().OfType<ListBox>().First();
        Ui.Click((Control)outline.ContainerFromItem(window.StructureView.Rows.First(r => (component.Length == 0 ? r.Depth == 0 : r.Name == component)))!);
    }

    /// <summary>An item of a type added to a component's collection, from that component's properties chosen in the outline.</summary>
    private static void ItemAdded(MainWindow window, FormDesignPane pane, string component, string collection, string type) =>
        Inspected(window, pane, component, collection, _ => Pick(window.FormProperties!, collection, type + ","));

    /// <summary>A component chosen in the outline and one of its properties' editors used, once the Properties window shows it.</summary>
    private static void Inspected(MainWindow window, FormDesignPane pane, string component, string property, Action<Control> use)
    {
        Outlined(window, component);
        Ui.WaitFor(() => pane.Chosen?.Field == component && window.FormProperties?.EditorOf(property) is ComboBox or Button,
            () => $"{component}'s {property} to offer an editor, {pane.Chosen?.Field} chosen");
        use(window.FormProperties!.EditorOf(property)!);
    }

    /// <summary>The chosen item moved up its list by Move Up.</summary>
    private static void MovedUp(MainWindow window, FormDesignPane pane)
    {
        pane.Focus();
        Ui.Settle();
        Assert.True(window.Perform(AppActions.FormMoveUp), $"Move Up did not run on the chosen {pane.Chosen?.Field}");
    }

    /// <summary>A row's drop-down item chosen by its words, else by their start, as a person chooses it: a click on the
    /// row's list opens it, the item is chosen there and the list closes.</summary>
    private static void Pick(FormProperties properties, string row, string start)
    {
        ComboBox box = (ComboBox)properties.EditorOf(row)!;
        object item = box.Items.Cast<object>().FirstOrDefault(i => i is string words && words == start)
            ?? box.Items.Cast<object>().FirstOrDefault(i => i is string words && words.StartsWith(start, StringComparison.Ordinal))
            ?? throw new Xunit.Sdk.XunitException($"The list offers nothing of {start}: [{string.Join(", ", box.Items.Cast<object>())}]");
        Ui.Click(box);
        Assert.True(box.IsDropDownOpen && (box.DataContext as FormPropertyRow)?.Name == row,
            $"A click on {row}'s list left it {(box.IsDropDownOpen ? "open" : "closed")}, the list then {(box.DataContext as FormPropertyRow)?.Name ?? "no row"}'s");
        box.SelectedItem = item;
        box.IsDropDownOpen = false;
        Ui.Settle();
    }

    private void A_split_container_from_the_toolbox_takes_a_button_into_its_second_panel()
    {
        string file = app.PathOf("MainForm.Designer.cs");
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        window.ShowToolWindow(ToolWindowIds.Structure);
        window.ShowToolWindow(ToolWindowIds.Toolbox);
        AddFromToolbox(window, "SplitContainer");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("splitContainer1 = new SplitContainer();", StringComparison.Ordinal), () => $"the SplitContainer to be written, where the status bar says {window.Status}");
        string written = File.ReadAllText(file).ReplaceLineEndings("\n");
        Assert.True(written.Contains("        ((System.ComponentModel.ISupportInitialize)splitContainer1).BeginInit();\n", StringComparison.Ordinal),
            $"The SplitContainer's set-up was not begun as the SDK's designer begins it, its lines: [{string.Join(" | ", written.Split('\n').Where(l => l.Contains("splitContainer1", StringComparison.Ordinal)))}]");
        Ui.WaitFor(() => pane.Design.Components.Any(c => c is { Field: "splitContainer1.Panel2", Holds: true, Parent: "splitContainer1" }),
            () => $"the SplitContainer's second panel to be drawn as a place to hold controls, not [{string.Join(", ", pane.Design.Components.Select(c => c.Field))}]");
        DesignedBox panel = Component(pane, "splitContainer1.Panel2");
        Ui.Click(pane.Frame, new Point(panel.X + (panel.Width / 2), panel.Y + (panel.Height / 2)));
        Assert.Equal("splitContainer1.Panel2", pane.Chosen?.Field);
        AddFromToolbox(window, "Button");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("splitContainer1.Panel2.Controls.Add(button1);", StringComparison.Ordinal),
            () => $"the Button to be written into the second panel, where the status bar says {window.Status}");
        Ui.WaitFor(() => pane.Design.Components.Any(c => c is { Field: "button1", Parent: "splitContainer1.Panel2" }), "the Button to be drawn in the second panel");
        window.Close();
    }

    private void A_picture_chosen_for_a_picture_box_goes_into_a_resx_made_for_the_form_and_a_timers_place_in_the_tray_goes_there_too()
    {
        string file = app.PathOf("MainForm.Designer.cs");
        string resx = app.PathOf("MainForm.resx");
        // A form with no .resx yet, which the picture makes.
        File.Delete(resx);
        string picture = app.PathOf("Dot.png");
        // A PNG of one red pixel.
        File.WriteAllBytes(picture, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg=="));
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        window.ShowToolWindow(ToolWindowIds.Structure);
        AddFromToolbox(window, "PictureBox");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("pictureBox1 = new PictureBox();", StringComparison.Ordinal), () => $"the PictureBox to be written, where the status bar says {window.Status}");
        window.ShowToolWindow(ToolWindowIds.Structure);
        Ui.WaitFor(() => window.FormProperties is not null, "the Properties window to show the PictureBox's properties");
        FormProperties properties = window.FormProperties!;
        Ui.WaitFor(() => properties.EditorOf("Image") is Button, () => $"the PictureBox's Image to offer a picture to choose, not \"{properties.Said}\", {pane.Chosen?.Field} chosen");
        window.PickFiles = (_, _, _) => Task.FromResult<IReadOnlyList<string>>([picture]);
        Ui.Click(properties.EditorOf("Image")!);
        Ui.WaitFor(() => File.Exists(resx) && File.ReadAllText(file).Contains("pictureBox1.Image = (Image)resources.GetObject(\"pictureBox1.Image\");", StringComparison.Ordinal),
            () => $"the picture to be read from a .resx made for the form, where the status bar says {window.Status}");
        string code = File.ReadAllText(file).ReplaceLineEndings("\n");
        Assert.True(code.Contains("    {\n        System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(MainForm));\n", StringComparison.Ordinal),
            $"The form's resource manager is not made first in InitializeComponent as the SDK's designer makes it: [{string.Join(" | ", code[code.IndexOf("InitializeComponent()", StringComparison.Ordinal)..].Split('\n').Take(6))}]");
        string kept = File.ReadAllText(resx);
        Assert.StartsWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>", kept);
        Assert.True(kept.Contains("<data name=\"pictureBox1.Image\" type=\"System.Drawing.Bitmap, System.Drawing\" mimetype=\"application/x-microsoft.net.object.bytearray.base64\">", StringComparison.Ordinal),
            $"The picture is not kept as the SDK's designer keeps it: [{string.Join(" | ", kept.Split('\n').Where(l => l.Contains("<data", StringComparison.Ordinal) || l.Contains("<assembly", StringComparison.Ordinal) || l.Contains("<metadata", StringComparison.Ordinal) || l.Contains("<resheader", StringComparison.Ordinal)))}]");
        Ui.WaitFor(() => pane.Design.Notes.Count == 0 && pane.Design.Components.Any(c => c.Field == "pictureBox1"),
            () => $"the design to draw the picture from the .resx, not \"{pane.Design.Status}\" ({string.Join(" | ", pane.Design.Notes)})");
        AddFromToolbox(window, "Timer");
        Ui.WaitFor(() => File.ReadAllText(resx).Contains("<metadata name=\"timer1.TrayLocation\"", StringComparison.Ordinal),
            () => $"the Timer's place in the tray to be kept in the .resx, where the status bar says {window.Status}");
        kept = File.ReadAllText(resx);
        Assert.True(kept.IndexOf("<metadata name=\"timer1.TrayLocation\"", StringComparison.Ordinal) < kept.IndexOf("<data name=\"pictureBox1.Image\"", StringComparison.Ordinal),
            "The Timer's place was written after the picture, where Windows Forms' resource writer puts metadata first");
        window.Close();
    }

    private void A_control_dragged_near_another_snaps_to_its_edge()
    {
        string file = app.PathOf("MainForm.Designer.cs");
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        DesignedBox bold = Component(pane, "Bold");
        Assert.True(bold.Snaps is { Count: > 0 }, "The designer gave Bold no snap lines");
        // Bold's left edge dropped 5 pixels short of Counter's, at 119 where Counter's is at 124; taken by a corner its label leaves free.
        Point from = new(bold.X + bold.Width - 20, bold.Y + bold.Height - 6);
        Assert.Equal("Bold", pane.ComponentAt(from)?.Field);
        // A panel moves by a drag once it is chosen, which draws a frame in it before.
        Ui.Click(pane.Frame, from);
        Ui.Drag(window, pane.Frame.TranslatePoint(from, window)!.Value, pane.Frame.TranslatePoint(from + new Vector(107, 0), window)!.Value);
        Ui.WaitFor(() => File.ReadAllText(file).Contains("Bold.Location = new Point(124, ", StringComparison.Ordinal),
            () => $"Bold's left edge to snap to Counter's, not [{string.Join(" | ", File.ReadAllLines(file).Where(l => l.Contains("Bold.Location", StringComparison.Ordinal)))}], where the status bar says {window.Status}");
        window.Close();
    }

    /// <summary>A drag from a container's ground draws a frame that chooses what it touches there, Shift and a click adds one or
    /// takes it out, and Select All takes a container's every control; the last chosen is the one the others are lined up with,
    /// made as large as and spaced between, each one step of Undo, and they move and go into a container together, their code
    /// what Windows Forms' own serializers write.</summary>
    private void Controls_chosen_by_a_frame_or_with_shift_are_lined_up_made_alike_spaced_and_moved_together()
    {
        string file = app.PathOf("Scattered.Designer.cs");
        File.WriteAllText(file, DesignedForms.Scattered);
        File.WriteAllText(app.PathOf("Scattered.cs"), DesignedForms.Blank("Scattered").Code);
        MainWindow window = app.Open(app.PathOf("Scattered.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        DesignedBox form = Component(pane, string.Empty);
        List<string> unlike = [];
        string Chosen() => string.Join(", ", pane.AllChosen.Select(c => c.Field));
        Point Client(double x, double y) => new(form.ClientX!.Value + x, form.ClientY!.Value + y);
        void Drag(Point from, Point to) => Ui.Drag(window, pane.Frame.TranslatePoint(from, window)!.Value, pane.Frame.TranslatePoint(to, window)!.Value);
        void Click(string field, RawInputModifiers held = RawInputModifiers.None)
        {
            DesignedBox box = Component(pane, field);
            Ui.Click(pane.Frame, new Point(box.X + (box.Width / 2), box.Y + box.Height - 4), held);
        }
        string Places(string property) => string.Join(" ", new[] { "one", "two", "three", "note", "inside" }.Select(c =>
            File.ReadAllLines(file).Single(l => l.TrimStart().StartsWith($"{c}.{property} = ", StringComparison.Ordinal)).Split('(')[1].Split(')')[0].Replace(", ", ",", StringComparison.Ordinal)));
        void Asked(string action, string property, string places)
        {
            string before = File.ReadAllText(file);
            string chosen = Chosen();
            Assert.True(window.Perform(action), $"{action} did not run with {chosen} chosen");
            Ui.WaitFor(() => File.ReadAllText(file) != before && !pane.Design.Editing, () => $"{action} to be written, where the status bar says {window.Status}");
            Assert.Equal(places, Places(property));
            Assert.Equal(chosen, Chosen());
            Compared(pane, file, "FormsTreeApp.Scattered", action, unlike);
            Ui.Press(window, Ui.Shortcut(EditorActions.Undo));
            Ui.WaitFor(() => File.ReadAllText(file) == before && !pane.Design.Editing, () => $"one Undo to take {action} back, where the status bar says {window.Status}");
        }

        // From the form's ground over the three buttons, the label under them left out; the one nearest the top left is the last.
        Drag(Client(5, 5), Client(300, 100));
        Assert.Equal("three, two, one", Chosen());
        Asked(AppActions.FormAlignTops, "Location", "20,20 127,20 290,20 33,120 10,110");
        Asked(AppActions.FormAlignBottoms, "Location", "20,20 127,13 290,3 33,120 10,110");
        Asked(AppActions.FormSameSize, "Size", "75,23 75,23 75,23 33,15 80,24");
        Asked(AppActions.FormSpaceAcross, "Location", "20,20 148,31 290,45 33,120 10,110");
        Click("two");
        Assert.Equal("three, one, two", Chosen());
        Assert.Equal(["three", "one", "two"], pane.Design.InspectedTogether);
        Asked(AppActions.FormAlignCenters, "Location", "135,20 127,31 142,45 33,120 10,110");

        // An auto-sized label follows its text, whatever size the others are made.
        Click("note", RawInputModifiers.Shift);
        Click("three", RawInputModifiers.Shift);
        Click("two", RawInputModifiers.Shift);
        Click("two", RawInputModifiers.Shift);
        Assert.Equal("one, note, two", Chosen());
        Asked(AppActions.FormSameWidth, "Size", "90,23 90,30 60,40 33,15 80,24");

        Click("three");
        Assert.Equal("three", Chosen());
        Assert.False(window.Perform(AppActions.FormAlignLefts), "Align ran with one control chosen");
        Ui.Press(window, Ui.Shortcut(EditorActions.SelectAll));
        Assert.Equal("box, note, three, two, one", Chosen());

        // Backspace deletes them all as Delete does, whose keys the menu shows, and one Undo brings them back.
        Assert.Equal(window.Actions.Shortcut(EditorActions.Delete), window.Actions.Shortcut(AppActions.FormDelete));
        string whole = File.ReadAllText(file);
        Ui.Press(window, "BACK_SPACE");
        Ui.WaitFor(() => !File.ReadAllText(file).Contains("new Button()", StringComparison.Ordinal) && !pane.Design.Editing, () => $"Backspace to delete all that is chosen, where the status bar says {window.Status}");
        Ui.Press(window, Ui.Shortcut(EditorActions.Undo));
        Ui.WaitFor(() => File.ReadAllText(file) == whole && !pane.Design.Editing && pane.Design.Components.Any(c => c is { Field: "one", Width: > 0 }), () => $"one Undo to bring them back, where the status bar says {window.Status}");
        pane.Choose(string.Empty);
        Ui.Press(window, Ui.Shortcut(EditorActions.SelectAll));

        // A click on one of those chosen keeps them all, that one the last; Escape goes to the container that holds them.
        Click("three");
        Assert.Equal("box, note, two, one, three", Chosen());
        Ui.Press(window, "ESCAPE");
        Assert.Equal(string.Empty, Chosen());

        // A frame begun on a panel that isn't chosen is of what it holds; the arrows move all that is chosen.
        Drag(Client(160, 130), Client(200, 260));
        Assert.Equal("inside", Chosen());
        Drag(Client(5, 5), Client(150, 50));
        Assert.Equal("two, one", Chosen());
        Ui.Press(window, "DOWN");
        Ui.WaitFor(() => Places("Location") == "20,21 127,32 290,45 33,120 10,110" && !pane.Design.Editing && Component(pane, "one").Y == form.ClientY + 21,
            () => $"the arrow to move both, not {Places("Location")}, where the status bar says {window.Status}");

        // Dragged by one, both go into the panel, as they stood to one another.
        Drag(Client(50, 38), Client(190, 170));
        Ui.WaitFor(() => File.ReadAllText(file) is var text && text.Contains("box.Controls.Add(one);", StringComparison.Ordinal) && text.Contains("box.Controls.Add(two);", StringComparison.Ordinal) && !pane.Design.Editing,
            () => $"both buttons to go into the panel, where the status bar says {window.Status}");
        int[] at = [.. Places("Location").Split(' ').Take(2).SelectMany(p => p.Split(',')).Select(int.Parse)];
        Assert.Equal((107, 11), (at[2] - at[0], at[3] - at[1]));
        Assert.Equal("two, one", Chosen());
        Compared(pane, file, "FormsTreeApp.Scattered", "two buttons dragged into a panel", unlike);
        Assert.True(unlike.Count == 0, string.Join("\n\n", unlike));
        window.Close();
    }

    /// <summary>With three buttons chosen, two of them alike, Properties lists what they share under how many of what kind they
    /// are, a value they differ in told from an empty one, to a screen reader too; a font, a part of one, a flag, a colour, its
    /// reset, a handler and a picture are given to each, written as Windows Forms writes them, one step of Undo each; a label
    /// chosen with them leaves what both kinds have (#3773).</summary>
    private void A_value_and_a_handler_given_with_several_controls_chosen_are_given_to_each_of_them_and_one_undo_takes_them_back()
    {
        string file = app.PathOf("Shared.Designer.cs");
        string code = app.PathOf("Shared.cs");
        File.WriteAllText(file, DesignedForms.Scattered.Replace("Scattered", "Shared", StringComparison.Ordinal)
            .Replace("two.Location =", "two.Anchor = AnchorStyles.Top | AnchorStyles.Right;\n        two.Font = new Font(\"Consolas\", 12F);\n        two.Location =", StringComparison.Ordinal));
        File.WriteAllText(code, DesignedForms.Blank("Shared").Code);
        MainWindow window = app.Open(code, languageServer: false);
        FormDesignPane pane = Drawn(window);
        window.ShowToolWindow(ToolWindowIds.Properties);
        List<string> unlike = [];
        void Chosen(params string[] fields)
        {
            // A press on one of several chosen keeps the rest.
            pane.Choose(string.Empty);
            foreach (string field in fields)
            {
                DesignedBox box = Component(pane, field);
                Ui.Click(pane.Frame, new Point(box.X + (box.Width / 2), box.Y + box.Height - 4), field == fields[0] ? RawInputModifiers.None : RawInputModifiers.Shift);
            }
            Ui.WaitFor(() => pane.Design.InspectedTogether.SequenceEqual(fields) && window.FormProperties is { Waits: false } listed && listed.Rows.Count > 5,
                () => $"what {string.Join(", ", fields)} share to be listed, not {string.Join(", ", pane.Design.InspectedTogether)}'s, \"{window.FormProperties?.Said}\"");
        }
        // Open in its tab, the form's code is not saved.
        string Code() => window.EditorArea.TextOf(code)!.ToString();
        string plain = Code();
        string[] Lines(string member) => [.. File.ReadAllLines(file).Select(l => l.Trim()).Where(l => new[] { "one", "two", "three", "note" }.Any(c => l.StartsWith($"{c}.{member} ", StringComparison.Ordinal)))];
        void Given(string what, Action ask, Func<bool> done)
        {
            (string before, string codeBefore) = (File.ReadAllText(file), Code());
            string chosen = string.Join(", ", pane.AllChosen.Select(c => c.Field));
            ask();
            Ui.WaitFor(() => done() && !pane.Design.Editing, () => $"{what} to be given to each, where the status bar says {window.Status} and the form says:\n{File.ReadAllText(file)}");
            Assert.Equal(chosen, string.Join(", ", pane.AllChosen.Select(c => c.Field)));
            Compared(pane, file, "FormsTreeApp.Shared", what, unlike);
            pane.Focus();
            Ui.Press(window, Ui.Shortcut(EditorActions.Undo));
            Ui.WaitFor(() => File.ReadAllText(file) == before && Code() == codeBefore && !pane.Design.Editing, () => $"one Undo to take {what} back, where the status bar says {window.Status}");
            Ui.WaitFor(() => !window.FormProperties!.Waits && window.FormProperties.Rows.Count > 5, "what they share to be listed again");
        }

        Chosen("three", "two", "one");
        FormProperties properties = window.FormProperties!;
        FormPropertyRow Row(string name) => properties.Rows.FirstOrDefault(r => r.Name == name) ?? throw new Xunit.Sdk.XunitException($"No {name} is listed, but {string.Join(", ", properties.Rows.Select(r => r.Name))}");
        Assert.Contains(properties.GetVisualDescendants().OfType<TextBlock>(), t => t.Classes.Contains(StyleClasses.PaneTitle) && t.Text == FormWords.ControlsOfKind(count: 3, kind: Words.Verbatim("Button")).Shown);
        Assert.DoesNotContain(properties.Rows, r => r.Naming || r.Name is "TabIndex" or "DataBindings");
        Assert.Equal((true, true, true, false), (Row("Text").Property!.Differs, Row("Font").Property!.Differs, Row("Anchor").Property!.Differs, Row("FlatStyle").Property!.Differs));

        // A value that differs says so in its place and to a reader, where one that is empty says nothing.
        ListBox rows = properties.GetVisualDescendants().OfType<ListBox>().First();
        (string? Value, string? Help) Heard(string name)
        {
            properties.Choose(name);
            Ui.Settle();
            Control container = rows.ContainerFromItem(Row(name))!;
            return (container.GetVisualDescendants().OfType<PropertyRow>().First().Value.Text, Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(container).GetHelpText());
        }
        (string? Value, string? Help) differs = Heard("Text");
        (string? Value, string? Help) empty = Heard("AccessibleName");
        Assert.Equal(FormWords.Differs.Shown, differs.Value);
        Assert.Contains(FormWords.DiffersTip.Shown, differs.Help);
        Assert.True(string.IsNullOrEmpty(empty.Value) && empty.Help?.Contains(FormWords.DiffersTip.Shown, StringComparison.Ordinal) != true, $"An empty value reads {empty}");

        Given("a font", () => Type(window, properties, "Font", "Arial, 10pt"), () => Lines("Font").Length == 3 && Lines("Font").All(l => l.EndsWith("new Font(\"Arial\", 10F);", StringComparison.Ordinal)));
        properties.Toggle(Row("Font"));
        Given("a font's Bold", () => Pick(properties, "Font.Bold", "True"),
            () => Lines("Font").Length == 3 && Lines("Font").All(l => l.Contains("FontStyle.Bold", StringComparison.Ordinal) && l.Contains("\"Consolas\", 12F", StringComparison.Ordinal) == l.StartsWith("two.", StringComparison.Ordinal)));
        ToggleButton[] flags = [.. properties.EditorOf("Anchor")!.GetVisualDescendants().OfType<ToggleButton>().Where(t => t.IsVisible)];
        Assert.Equal([("Top", true), ("Bottom", false), ("Left", null), ("Right", null)], flags.Select(f => ((string)f.Content!, f.IsChecked)).OrderBy(f => Array.IndexOf(["Top", "Bottom", "Left", "Right"], f.Item1)));
        Given("the bottom to be anchored", () => Ui.Click(flags.Single(f => f.Content is "Bottom")),
            () => Lines("Anchor") is { Length: 3 } all && all.All(l => l.Contains("Bottom", StringComparison.Ordinal) && l.Contains("Right", StringComparison.Ordinal) == l.StartsWith("two.", StringComparison.Ordinal)));
        Given("a colour", () => Type(window, properties, "BackColor", "Red"), () => Lines("BackColor").Length == 3 && Lines("UseVisualStyleBackColor").All(l => l.EndsWith("false;", StringComparison.Ordinal)));
        Given("the font to be reset", () =>
        {
            properties.Choose("Font");
            Ui.ChooseFromMenu(rows, "Reset");
        }, () => Lines("Font").Length == 0);
        string picture = app.PathOf("Shared.png");
        File.WriteAllBytes(picture, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg=="));
        window.PickFiles = (_, _, _) => Task.FromResult<IReadOnlyList<string>>([picture]);
        Given("a picture", () => Ui.Click(properties.EditorOf("Image")!), () => Lines("Image").Length == 3);

        // Entered with nothing typed, a value that differs stays each one's own.
        string stood = File.ReadAllText(file);
        properties.Choose("Text");
        Keyed(rows, properties.Chosen!);
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => properties.Typing is { IsFocused: true }, "Enter to open Text to type");
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Assert.Equal(stood, File.ReadAllText(file));

        properties.ShowsEvents = true;
        Given("a handler", () =>
        {
            properties.Choose("Click");
            Keyed(rows, properties.Chosen!);
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => window.FocusManager?.GetFocusedElement() is TextBox { IsFocused: true }, "Enter to open Click to type");
            window.KeyTextInput("Pressed");
            pane.Focus();
        }, () => Lines("Click").Length == 3 && Lines("Click").All(l => l.EndsWith("+= Pressed;", StringComparison.Ordinal)) && Code().Split("void Pressed(").Length == 2);
        Assert.Equal(plain, Code());
        properties.ShowsEvents = false;

        Chosen("one", "note");
        Assert.Contains(properties.GetVisualDescendants().OfType<TextBlock>(), t => t.Classes.Contains(StyleClasses.PaneTitle) && t.Text == FormWords.ControlsCounted(2).Shown);
        Assert.Contains(properties.Rows, r => r.Name == "Font");
        Assert.DoesNotContain(properties.Rows, r => r.Name is "UseVisualStyleBackColor" or "DialogResult");
        Given("the text of a button and a label", () => Type(window, properties, "Text", "Both"), () => Lines("Text").Count(l => l.EndsWith("= \"Both\";", StringComparison.Ordinal)) == 2);
        window.Close();
        Assert.True(unlike.Count == 0, string.Join("\n\n", unlike));
    }

    /// <summary>A user control written while the form is designed is in its Toolbox, muted, before any build holds it; added, it
    /// says to build; built, it goes into the form as any other.</summary>
    private void A_control_of_the_projects_own_is_in_the_toolbox_as_it_is_written_saying_it_waits_for_a_build_and_is_added_once_built()
    {
        string file = app.PathOf("Taking.Designer.cs");
        File.WriteAllText(file, DesignedForms.Blank("Taking").Designer);
        File.WriteAllText(app.PathOf("Taking.cs"), DesignedForms.Blank("Taking").Code);
        MainWindow window = app.Open(app.PathOf("Taking.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        window.ShowToolWindow(ToolWindowIds.Toolbox);
        ToolboxView tools = window.ToolboxWindow;
        Ui.WaitFor(() => tools.Rows.Any(r => r.Entry?.Name == "Button"), () => $"the Toolbox to list Windows Forms' controls, not \"{tools.Said}\"");
        Assert.DoesNotContain(tools.Rows, r => r.Entry?.Name == "OrderLine");
        File.WriteAllText(app.PathOf("OrderLine.cs"), "namespace FormsTreeApp;\n\npublic class OrderLine : UserControl\n{\n}\n");
        // One as an older editor saved it, 8-bit with no mark, is named by its letters (#4280).
        string eight = app.PathOf("Zaehler.cs");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(eight)!, ".editorconfig"), "[Zaehler.cs]\ncharset = latin1\n");
        File.WriteAllBytes(eight, System.Text.Encoding.Latin1.GetBytes("namespace FormsTreeApp;\n\npublic class Zähler : UserControl\n{\n}\n"));
        ToolboxEntry? Listed() => tools.Rows.FirstOrDefault(r => r.Entry?.Name == "OrderLine")?.Entry;
        Ui.WaitFor(() => Listed() is { Unbuilt: true }, "the control just written to be in the Toolbox, waiting for a build");
        Ui.WaitFor(() => tools.Rows.Any(r => r.Entry is { Name: "Zähler", Unbuilt: true }), "the control of an 8-bit file by its name");
        File.Delete(eight);
        string before = File.ReadAllText(file);
        AddFromToolbox(window, "OrderLine");
        Ui.WaitFor(() => window.Status == FormWords.BuildToUse("OrderLine").Shown, () => $"the control to say it waits for a build, not \"{window.Status}\"");
        Assert.Equal(before, File.ReadAllText(file));

        window.Build(BuildKind.Build);
        Ui.WaitFor(() => !window.IsBuilding, "the project's build", TimeSpan.FromMinutes(4));
        Ui.WaitFor(() => Listed() is { Unbuilt: false } && pane.Design is { Frame: not null, DrawnFrom: not null }, () => $"the control to be in the Toolbox as built, not {Listed()}: {Ui.Said(window)}", TimeSpan.FromMinutes(1));
        AddFromToolbox(window, "OrderLine");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("orderLine1 = new OrderLine();", StringComparison.Ordinal), () => $"the control to be written into the form, where the status bar says {window.Status}");

        // One dropped has the keys with it: the arrows move it, Delete takes it out.
        ListBox items = tools.GetVisualDescendants().OfType<TreeList>().Single();
        tools.Choose("CheckBox");
        Ui.Settle();
        Control row = items.ContainerFromItem(tools.Rows.First(r => r.Entry?.Name == "CheckBox"))!;
        Ui.Drag(window, row.TranslatePoint(new Point(60, row.Bounds.Height / 2), window)!.Value, pane.Frame.TranslatePoint(new Point(200, 200), window)!.Value);
        Ui.WaitFor(() => pane.Chosen is { Field: "checkBox1", Width: > 0 } && !pane.Design.Editing, () => $"the check box dropped to be made and chosen, where the status bar says {window.Status}");
        Assert.True(pane.IsKeyboardFocusWithin, "The keys stayed in the Toolbox as a control was dropped on the form");
        double left = pane.Chosen!.X;
        Ui.Press(window, "RIGHT");
        Ui.WaitFor(() => pane.Chosen?.X == left + 1 && !pane.Design.Editing, () => $"the arrow to move the check box dropped, where the status bar says {window.Status}");
        Ui.Press(window, "DELETE");
        Ui.WaitFor(() => !File.ReadAllText(file).Contains("checkBox1", StringComparison.Ordinal), () => $"Delete to take the check box out, where the status bar says {window.Status}");
        window.Close();
    }

    /// <summary>Controls framed and copied are pasted into the container chosen as they stood to one another, under names of
    /// their own, in their Tab order after what is there, chosen together, one step of Undo; cut, they are one step too, and
    /// pasted into another form they keep their names; each as Windows Forms' own serializers write it.</summary>
    private void Several_controls_are_cut_copied_and_pasted_as_one_group_in_its_form_and_another()
    {
        string file = app.PathOf("Scattered.Designer.cs");
        string other = app.PathOf("Taking.Designer.cs");
        File.WriteAllText(file, DesignedForms.Scattered);
        File.WriteAllText(app.PathOf("Scattered.cs"), DesignedForms.Blank("Scattered").Code);
        File.WriteAllText(other, DesignedForms.Blank("Taking").Designer);
        File.WriteAllText(app.PathOf("Taking.cs"), DesignedForms.Blank("Taking").Code);
        MainWindow window = app.Open(app.PathOf("Scattered.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        List<string> unlike = [];
        string Chosen() => string.Join(", ", pane.AllChosen.Select(c => c.Field));
        int[] Numbers(string at, string line) => [.. File.ReadAllLines(at).Single(l => l.TrimStart().StartsWith($"{line} = ", StringComparison.Ordinal)).Split(" = ")[1]
            .Split([' ', '(', ')', ',', ';'], StringSplitOptions.RemoveEmptyEntries).Select(w => int.TryParse(w, out int n) ? n : (int?)null).OfType<int>()];
        void Written(string at, string cls, string what, Action act)
        {
            string before = File.ReadAllText(at);
            act();
            Ui.WaitFor(() => File.ReadAllText(at) != before && !pane.Design.Editing, () => $"{what} to be written, where the status bar says {window.Status}");
            Compared(pane, at, cls, what, unlike);
            string after = File.ReadAllText(at);
            Ui.Press(window, Ui.Shortcut(EditorActions.Undo));
            Ui.WaitFor(() => File.ReadAllText(at) == before && !pane.Design.Editing, () => $"one Undo to take {what} back, where the status bar says {window.Status}");
            Ui.Press(window, Ui.Shortcut(EditorActions.Redo));
            Ui.WaitFor(() => File.ReadAllText(at) == after && !pane.Design.Editing, () => $"Redo to make {what} again, where the status bar says {window.Status}");
        }

        DesignedBox form = Component(pane, string.Empty);
        Point Client(double x, double y) => pane.Frame.TranslatePoint(new Point(form.ClientX!.Value + x, form.ClientY!.Value + y), window)!.Value;
        Ui.Drag(window, Client(5, 5), Client(300, 25));
        Assert.Equal("one", Chosen());
        Ui.Drag(window, Client(5, 5), Client(250, 40));
        Assert.Equal("two, one", Chosen());
        Ui.Press(window, Ui.Shortcut(EditorActions.Copy));
        pane.Choose("box");
        pane.Focus();
        Written(file, "FormsTreeApp.Scattered", "two buttons pasted into the panel", () => Ui.Press(window, Ui.Shortcut(EditorActions.Paste)));
        string[] pasted = [.. pane.Design.Components.Where(c => c.Parent == "box" && c.Type == "Button").Select(c => c.Field).Order(StringComparer.Ordinal)];
        Assert.Equal(["button1", "button2"], pasted);
        (string first, string second) = Numbers(file, "button1.TabIndex")[0] < Numbers(file, "button2.TabIndex")[0] ? ("button1", "button2") : ("button2", "button1");
        Assert.Equal((1, 2), (Numbers(file, $"{first}.TabIndex")[0], Numbers(file, $"{second}.TabIndex")[0]));
        Assert.Equal((107, 11), (Numbers(file, $"{second}.Location")[0] - Numbers(file, $"{first}.Location")[0], Numbers(file, $"{second}.Location")[1] - Numbers(file, $"{first}.Location")[1]));
        Assert.Equal([75, 23], Numbers(file, $"{first}.Size"));
        Assert.True(Numbers(file, $"{first}.Location") is [>= 0 and <= 20, >= 0], $"The group stands outside the panel: {string.Join(", ", Numbers(file, $"{first}.Location"))}");

        // Pasted again, the group is chosen whole, and the arrows move it at once.
        Ui.WaitFor(() => pane.Design.Components.Count(c => c.Parent == "box") == 3, "the group to be drawn in the panel");
        pane.Choose("box");
        pane.Focus();
        Ui.Press(window, Ui.Shortcut(EditorActions.Paste));
        Ui.WaitFor(() => pane.AllChosen.Count == 2 && !pane.Design.Editing && pane.AllChosen.All(c => c.Width > 0), () => $"the group pasted to be chosen, not {Chosen()}, where the status bar says {window.Status}");
        string[] again = [.. pane.AllChosen.Select(c => c.Field)];
        Assert.Empty(again.Intersect(pasted));
        int[] stood = [.. again.SelectMany(c => Numbers(file, $"{c}.Location"))];
        Ui.Press(window, "RIGHT");
        Ui.WaitFor(() => again.SelectMany(c => Numbers(file, $"{c}.Location")).SequenceEqual([stood[0] + 1, stood[1], stood[2] + 1, stood[3]]), () => $"the arrow to move the group, where the status bar says {window.Status}");

        // Cut from here and pasted into another form, whose names are free, they keep theirs.
        Ui.Drag(window, Client(5, 5), Client(250, 40));
        Assert.Equal("two, one", Chosen());
        Written(file, "FormsTreeApp.Scattered", "two buttons cut", () => Ui.Press(window, Ui.Shortcut(EditorActions.Cut)));
        Assert.DoesNotContain("one.Name", File.ReadAllText(file));
        window.OpenFile(app.PathOf("Taking.cs"));
        pane = Drawn(window);
        pane.Choose(string.Empty);
        pane.Focus();
        Written(other, "FormsTreeApp.Taking", "two buttons pasted into another form", () => Ui.Press(window, Ui.Shortcut(EditorActions.Paste)));
        Assert.Equal((107, 11), (Numbers(other, "two.Location")[0] - Numbers(other, "one.Location")[0], Numbers(other, "two.Location")[1] - Numbers(other, "one.Location")[1]));
        Assert.True(unlike.Count == 0, string.Join("\n\n", unlike));
        window.Close();
    }

    /// <summary>Tab Order shows each control's number on it, a container's own after its; a press gives the next number and Undo
    /// takes it back, Space the chosen one's, those not pressed following as they were; Escape writes them as one step of Undo, as
    /// Windows Forms' own serializers write them, and closing the tab writes them too.</summary>
    private void The_tab_order_is_shown_on_the_controls_and_given_by_pressing_them_in_turn_as_one_step_of_undo()
    {
        string file = app.PathOf("Scattered.Designer.cs");
        File.WriteAllText(file, DesignedForms.Scattered);
        File.WriteAllText(app.PathOf("Scattered.cs"), DesignedForms.Blank("Scattered").Code);
        MainWindow window = app.Open(app.PathOf("Scattered.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        string Shown() => string.Join(", ", new[] { "one", "two", "three", "note", "box", "inside" }.Select(c => pane.NumbersShown.GetValueOrDefault(c)));
        string Written() => string.Join(", ", new[] { "one", "two", "three", "note", "box", "inside" }.Select(c =>
            File.ReadAllLines(file).Single(l => l.TrimStart().StartsWith($"{c}.TabIndex = ", StringComparison.Ordinal)).Split(" = ")[1].TrimEnd(';')));
        void Press(string field)
        {
            DesignedBox box = Component(pane, field);
            Ui.Click(pane.Frame, new Point(box.X + (box.Width / 2), box.Y + box.Height - 4));
        }
        Button order = pane.GetVisualDescendants().OfType<Button>().Single(b => b.Name == AppActions.FormTabOrder);

        Ui.Click(order);
        Assert.Equal("0, 1, 2, 3, 4, 4.0", Shown());
        Press("three");
        Press("one");
        Assert.Equal("1, 2, 0, 3, 4, 4.0", Shown());
        Press("box");
        Ui.Press(window, Ui.Shortcut(EditorActions.Undo));
        Assert.Equal("1, 2, 0, 3, 4, 4.0", Shown());
        Press("box");
        Assert.Equal("1, 3, 0, 4, 2, 2.0", Shown());
        string before = File.ReadAllText(file);
        Ui.Press(window, "ESCAPE");
        Assert.False(pane.Ordering, "Escape did not end the numbering");
        Ui.WaitFor(() => Written() == "1, 3, 0, 4, 2, 0" && !pane.Design.Editing, () => $"the numbers to be written, not {Written()}, where the status bar says {window.Status}");
        List<string> unlike = [];
        Compared(pane, file, "FormsTreeApp.Scattered", "the Tab order given", unlike);
        Assert.True(unlike.Count == 0, string.Join("\n\n", unlike));
        Ui.Press(window, Ui.Shortcut(EditorActions.Undo));
        Ui.WaitFor(() => File.ReadAllText(file) == before && !pane.Design.Editing, () => $"one Undo to take the numbers back, where the status bar says {window.Status}");

        // Ended by the button with nothing pressed it writes nothing; Space numbers the chosen control, and the tab's close writes it.
        Ui.Click(order);
        Ui.Click(order);
        Ui.Settle();
        Assert.True(!pane.Ordering && File.ReadAllText(file) == before, "Numbering ended with nothing pressed changed the file");
        Press("note");
        Ui.Click(order);
        Ui.Press(window, "SPACE");
        Assert.Equal("1, 2, 3, 0, 4, 4.0", Shown());
        Ui.Press(window, Ui.Shortcut(AppActions.CloseTab));
        Ui.WaitFor(() => window.EditorArea.Active is null && Written() == "1, 2, 3, 0, 4, 0", () => $"the numbers to be written as the tab closed, not {Written()}, where the status bar says {window.Status}");
        window.Close();
    }

    private void A_form_made_localizable_keeps_its_values_in_its_resx_and_a_text_given_in_french_goes_to_its_french_resx()
    {
        string file = app.PathOf("MainForm.Designer.cs");
        string resx = app.PathOf("MainForm.resx");
        string french = app.PathOf("MainForm.fr.resx");
        // Each file has line ends of its own, which what is written in it takes, whatever the Windows Forms that wrote it ends a line with.
        File.WriteAllText(file, File.ReadAllText(file).ReplaceLineEndings("\r\n"));
        File.WriteAllText(resx, Xaml.Localization.ResourceFiles.Made([], "\n"));
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        window.ShowToolWindow(ToolWindowIds.Structure);
        Ui.Click(pane.Frame, new Point(400, 200));
        Ui.WaitFor(() => pane.Chosen?.Field == string.Empty && window.FormProperties?.EditorOf("Localizable") is ComboBox,
            () => $"the form's Localizable to offer True and False, {(pane.Chosen is { } chosen ? $"'{chosen.Field}'" : "nothing")} chosen, its rows [{string.Join(", ", window.FormProperties?.Rows.Select(r => r.Name).Take(12) ?? [])} …]");
        FormProperties properties = window.FormProperties!;
        Pick(properties, "Localizable", "True");
        Ui.WaitFor(() => File.Exists(resx) && File.ReadAllText(file).Contains("resources.ApplyResources(Count, \"Count\");", StringComparison.Ordinal),
            () => $"Count's values to be read from a .resx made for the form, where the status bar says {window.Status}");
        string kept = File.ReadAllText(resx);
        Assert.Contains("<metadata name=\"$this.Localizable\"", kept);
        Assert.Contains("<data name=\"Count.Text\" xml:space=\"preserve\">", kept);
        Assert.DoesNotContain("Count.Text = ", File.ReadAllText(file));
        Ui.WaitFor(() => pane.Design.Notes.Count == 0 && pane.Design.Components.Any(c => c is { Field: "Count", Width: 100 }),
            () => $"the form to be drawn from its .resx, not \"{pane.Design.Status}\" ({string.Join(" | ", pane.Design.Notes)})");
        // Language takes any culture, its list but a help, so it is typed as a person types one.
        Ui.WaitFor(() => properties.Rows.FirstOrDefault(r => r.Name == "Language")?.Property is { ReadOnly: false },
            () => $"the form's Language to take a language, not {properties.Rows.FirstOrDefault(r => r.Name == "Language")?.Property?.ToString() ?? "missing"}");
        Type(window, properties, "Language", "French");
        Ui.WaitFor(() => pane.Design.Language == "French" && properties.Rows.FirstOrDefault(r => r.Name == "Language")?.Property?.Text == "French",
            () => $"the form to be designed in French, its Language showing {properties.Rows.FirstOrDefault(r => r.Name == "Language")?.Property?.Text}");
        DesignedBox count = Component(pane, "Count");
        Ui.Click(pane.Frame, new Point(count.X + (count.Width / 2), count.Y + (count.Height / 2)));
        Ui.WaitFor(() => pane.Chosen?.Field == "Count" && properties.Rows.Any(r => r.Name == "Text"), () => $"Count's properties to be listed, not \"{properties.Said}\"");
        string? said = Type(window, properties, "Text", "Compter");
        Ui.WaitFor(() => File.Exists(french) && File.ReadAllText(french).Contains("<value>Compter</value>", StringComparison.Ordinal),
            () => $"Count's French text to be kept in a French .resx made for the form, where the status bar said \"{said}\", the design \"{pane.Design.Status}\" "
                + $"({string.Join(" | ", pane.Design.Notes)}), [{string.Join(", ", Directory.GetFiles(app.Folder, "MainForm*"))}], Compter in the code "
                + $"[{string.Join(" | ", File.ReadAllLines(file).Where(l => l.Contains("Compter", StringComparison.Ordinal)))}] and the .resx "
                + $"[{string.Join(" | ", File.ReadAllLines(resx).Where(l => l.Contains("Compter", StringComparison.Ordinal)))}]");
        Assert.DoesNotContain("Compter", File.ReadAllText(resx));
        Assert.DoesNotContain("Compter", File.ReadAllText(file));
        Assert.Equal(["\r\n"], Ends(file));
        Assert.Equal(["\n"], Ends(resx));
        // One made new takes the ends the project gives a new file, all of them one.
        Assert.Single(Ends(french));
        // What changed a .resx alone is taken back on the design and made again, the designer file closed or open in a tab, whose own steps stay.
        string code = File.ReadAllText(file);
        foreach (bool isOpen in new[] { false, true })
        {
            if (isOpen)
            {
                window.OpenFile(file);
                Ui.Settle();
                window.OpenFile(app.PathOf("MainForm.cs"));
                pane = Drawn(window);
                count = Component(pane, "Count");
            }
            Ui.Click(pane.Frame, new Point(count.X + (count.Width / 2), count.Y + (count.Height / 2)));
            Ui.Press(window, Ui.Shortcut(EditorActions.Undo));
            Ui.WaitFor(() => !Spoken() && !pane.Design.Editing, () => $"one Undo to take the French text back with the designer file {(isOpen ? "open" : "closed")}, where the status bar says {window.Status}");
            Ui.Press(window, Ui.Shortcut(EditorActions.Redo));
            Ui.WaitFor(() => Spoken() && !pane.Design.Editing, () => $"Redo to give it again with the designer file {(isOpen ? "open" : "closed")}, where the status bar says {window.Status}");
            Assert.Equal(code, File.ReadAllText(file));
        }
        window.Close();

        bool Spoken() => File.Exists(french) && File.ReadAllText(french).Contains("<value>Compter</value>", StringComparison.Ordinal);
    }

    /// <summary>The line ends a file has, each once.</summary>
    private static string[] Ends(string path) => [.. LineEnd().Matches(File.ReadAllText(path)).Select(end => end.Value).Distinct()];

    [System.Text.RegularExpressions.GeneratedRegex("\r\n|\n|\r")]
    private static partial System.Text.RegularExpressions.Regex LineEnd();

    /// <summary>Counter where the code names the control, and not where a text says it.</summary>
    [System.Text.RegularExpressions.GeneratedRegex("(?<!\")\\bCounter\\b")]
    private static partial System.Text.RegularExpressions.Regex Counted();

    /// <summary>A menu strip chosen on the form has a field with the keys, where each text and Enter makes the next item, one typed
    /// before the last is made among them, named from it; a chosen item its menu open with the field at its foot, two deep; the
    /// arrows walk them, F2 types a text over, Delete takes an item out, and a press elsewhere closes the menus. What was
    /// typed is the code Windows Forms' own serializers write.</summary>
    private void A_menu_is_typed_on_the_form_item_by_item()
    {
        (string designer, string code) = DesignedForms.Blank("Typed");
        string file = app.PathOf("Typed.Designer.cs");
        File.WriteAllText(file, designer);
        File.WriteAllText(app.PathOf("Typed.cs"), code);
        MainWindow window = app.Open(app.PathOf("Typed.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        AddFromToolbox(window, "MenuStrip");
        Ui.WaitFor(() => pane.Design.Components.Any(c => c is { Field: "menuStrip1", Width: > 0 }), () => $"the menu strip to be drawn, where the status bar says {window.Status}");
        string Items(string owner) => string.Join(", ", pane.Design.Components.Where(c => c.Parent == owner && c.Place is not null).OrderBy(c => c.Place).Select(c => c.Field));
        void Waits(string owner, string items) => Ui.WaitFor(() => Items(owner) == items && !pane.Design.Editing, () => $"{owner} to hold {items}, not {Items(owner)}, where the status bar says {window.Status}");
        void Chosen(string named, params string[] opened) => Ui.WaitFor(() => pane.Chosen?.Field == named && pane.Opened.SequenceEqual(opened),
            () => $"{named} to be chosen with the menus of [{string.Join(", ", opened)}] open, not {pane.Chosen?.Field} with [{string.Join(", ", pane.Opened)}]");
        void Written(string text)
        {
            Assert.True(pane.Field is { IsKeyboardFocusWithin: true }, $"The field after {pane.Chosen?.Field}'s last item has not the keys, so \"{text}\" would go elsewhere");
            window.KeyTextInput(text);
            Ui.Press(window, "ENTER");
        }

        DesignedBox strip = Component(pane, "menuStrip1");
        Ui.Click(pane.Frame, new Point(strip.X + strip.Width - 5, strip.Y + (strip.Height / 2)));
        // Laid out by Windows Forms as an item is, in the strip's own colours and font whatever the theme, and as wide as what is typed.
        Ui.WaitFor(() => pane.Design.Next is { Owner: "menuStrip1" }, "the drawing to keep room for the next item");
        DesignField next = pane.Design.Next!;
        TextBox field = pane.Field ?? throw new Xunit.Sdk.XunitException("The chosen strip has no field for its next item");
        Assert.Equal((next.At.X, next.At.Y, next.At.Height), ((int)Canvas.GetLeft(field), (int)Canvas.GetTop(field), (int)field.Height));
        Assert.Equal((next.Look.Text, next.Look.Size), (((ISolidColorBrush)field.Foreground!).Color.ToUInt32(), field.FontSize));
        double empty = field.Width;
        window.KeyTextInput("A text wider than what the empty field says");
        Ui.Settle();
        Assert.True(field.Width > empty + 50, $"The field stays {field.Width} wide, {empty} while empty, whatever is typed");
        Ui.Press(window, "ESCAPE");
        Assert.Equal(empty, field.Width);
        Written("File");
        Written("Edit");
        // A word composed by an input method, its first letter the field's too.
        TextInputMethodClientRequestedEventArgs asked = new() { RoutedEvent = InputElement.TextInputMethodClientRequestedEvent };
        field.RaiseEvent(asked);
        TextInputMethodClient composing = asked.Client ?? throw new Xunit.Sdk.XunitException("The field gives the input method no client, so it composes nothing there");
        composing.SetPreeditText("いんさつ");
        Ui.Settle();
        composing.SetPreeditText(null);
        Written("印刷");
        Waits("menuStrip1", "fileToolStripMenuItem, editToolStripMenuItem, 印刷ToolStripMenuItem");
        Chosen("menuStrip1");
        Assert.Equal(string.Empty, pane.Field?.Text ?? string.Empty);
        // Backspace once too often, as a word is erased, leaves the strip; its items' own is Delete, or Backspace on one just chosen.
        window.KeyTextInput("No");
        Ui.Press(window, "BACK_SPACE");
        Ui.Press(window, "BACK_SPACE");
        Ui.Press(window, "BACK_SPACE");
        Waits("menuStrip1", "fileToolStripMenuItem, editToolStripMenuItem, 印刷ToolStripMenuItem");
        Chosen("menuStrip1");

        foreach ((string key, string reached) in new[] { ("LEFT", "印刷ToolStripMenuItem"), ("LEFT", "editToolStripMenuItem"), ("LEFT", "fileToolStripMenuItem") })
        {
            Ui.Press(window, key);
            Chosen(reached, reached);
        }
        Written("Save &As...");
        Written("-");
        Written("Recent");
        Waits("fileToolStripMenuItem", "saveAsToolStripMenuItem, toolStripSeparator1, recentToolStripMenuItem");
        Chosen("fileToolStripMenuItem", "fileToolStripMenuItem");
        Ui.Press(window, "UP");
        Chosen("recentToolStripMenuItem", "fileToolStripMenuItem", "recentToolStripMenuItem");
        Written("One");
        Written("Two");
        Waits("recentToolStripMenuItem", "oneToolStripMenuItem, twoToolStripMenuItem");
        Ui.Press(window, "RIGHT");
        Chosen("oneToolStripMenuItem", "fileToolStripMenuItem", "recentToolStripMenuItem", "oneToolStripMenuItem");
        Ui.Press(window, "F2");
        Assert.Equal("One", pane.Field?.Text);
        window.KeyTextInput("First");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("oneToolStripMenuItem.Text = \"First\";", StringComparison.Ordinal), () => $"the item's text to be typed over, where the status bar says {window.Status}");
        Ui.WaitFor(() => !pane.Design.Editing && pane.Design.Components.Any(c => c.Text == "First"), "the item to be drawn with its new text");
        List<string> unlike = [];
        Compared(pane, file, "FormsTreeApp.Typed", "a menu typed on the form", unlike);
        Assert.True(unlike.Count == 0, string.Join("\n\n", unlike));

        // What is typed and left by a press elsewhere is made, that chosen after it.
        window.KeyTextInput("Left");
        DesignedBox edit = Component(pane, "editToolStripMenuItem");
        Ui.Click(pane.Frame, new Point(edit.X + (edit.Width / 2), edit.Y + (edit.Height / 2)));
        Ui.WaitFor(() => File.ReadAllText(file).Contains("leftToolStripMenuItem.Text = \"Left\";", StringComparison.Ordinal), () => $"what was typed to be made as it was left, where the status bar says {window.Status}");
        Chosen("editToolStripMenuItem", "editToolStripMenuItem");
        Ui.Press(window, "LEFT");
        Chosen("fileToolStripMenuItem", "fileToolStripMenuItem");
        Ui.Press(window, "UP");
        Chosen("recentToolStripMenuItem", "fileToolStripMenuItem", "recentToolStripMenuItem");

        // A press on an item of an open menu chooses it, Delete takes it out, and one on the form closes the menus.
        ScrollViewer open = pane.GetVisualDescendants().OfType<ScrollViewer>().Single(v => v.IsVisible && v.Tag is "fileToolStripMenuItem");
        DesignBounds row = pane.Design.Menus.Single(m => m.Menu.Owner == "fileToolStripMenuItem").Menu.Items.Single(i => i.Field == "saveAsToolStripMenuItem").At;
        Ui.Click(open, new Point(row.X + (row.Width / 2), row.Y + (row.Height / 2)));
        Chosen("saveAsToolStripMenuItem", "fileToolStripMenuItem", "saveAsToolStripMenuItem");
        Ui.Press(window, "DELETE");
        Waits("fileToolStripMenuItem", "toolStripSeparator1, recentToolStripMenuItem");
        DesignedBox form = Component(pane, string.Empty);
        Ui.Click(pane.Frame, new Point(form.Width - 10, form.Height - 10));
        Chosen(string.Empty);
        Assert.Null(pane.Field);
        window.Close();
    }

    /// <summary>An item typed on the form and not entered is made before what the keys ask next: Save writes it with the open
    /// designer file, Build builds it, and the tab and the window close once the code has it. One that can't be made is back in
    /// the field, those typed after it made once it is.</summary>
    private void What_is_typed_on_the_form_and_not_entered_is_in_the_code_a_save_a_build_and_a_close_leave()
    {
        (string designer, string code) = DesignedForms.Blank("Kept");
        (string file, string form) = (app.PathOf("Kept.Designer.cs"), app.PathOf("Kept.cs"));
        File.WriteAllText(file, designer);
        File.WriteAllText(form, code);
        MainWindow window = app.Open(file, languageServer: false);
        window.OpenFile(form);
        FormDesignPane pane = Drawn(window);
        AddFromToolbox(window, "MenuStrip");
        string Text() => window.EditorArea.TextOf(file)!.ToString();
        bool Holds(string within, string item) => within.Contains($"ToolStripMenuItem.Text = \"{item}\";", StringComparison.Ordinal);
        void Typed(string text)
        {
            Ui.WaitFor(() => pane.Design.Components.Any(c => c is { Field: "menuStrip1", Width: > 0 }) && !pane.Design.Editing, () => $"the menu strip to be drawn, where the status bar says {window.Status}");
            DesignedBox strip = Component(pane, "menuStrip1");
            Ui.Click(pane.Frame, new Point(strip.X + strip.Width - 5, strip.Y + (strip.Height / 2)));
            Ui.WaitFor(() => pane.Field is { IsKeyboardFocusWithin: true }, "the strip's field to have the keys");
            window.KeyTextInput(text);
            Assert.Equal(text, pane.Field?.Text);
        }

        Typed("Saved");
        Assert.False(Holds(Text(), "Saved"), "The item was made before anything asked for it");
        Ui.Press(window, Ui.Shortcut(AppActions.Save));
        Ui.WaitFor(() => Holds(File.ReadAllText(file), "Saved"), () => $"Save to write the item typed, where the status bar says {window.Status}");

        bool? had = null;
        window.Actions.Running += (_, running) => had = running.Action.Id == AppActions.Build ? Holds(Text(), "Built") : had;
        Typed("Built");
        Ui.Press(window, Ui.Shortcut(AppActions.Build));
        Ui.WaitFor(() => had is not null, () => $"Build to begin, where the status bar says {window.Status}");
        Assert.True(had, "Build began before the item typed was in the code");

        // Typed on while the first is made, which can't be: it is back in the field, the others behind it.
        Func<DesignEdit, string, Task<bool>> makes = pane.Typed!;
        TaskCompletionSource<bool> first = new();
        pane.Typed = (_, _) => first.Task;
        Typed("One");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("Two");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("Three");
        Ui.Press(window, "ENTER");
        pane.Typed = makes;
        first.SetResult(false);
        Ui.WaitFor(() => pane.Field?.Text == "One", () => $"the item not made to be back in the field, not \"{pane.Field?.Text}\"");
        Assert.False(Holds(Text(), "Two"), "An item was made before the one typed ahead of it");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => Holds(Text(), "Three") && !pane.Design.Editing, () => $"the items typed after it to be made once it is, where the status bar says {window.Status}");
        Assert.Equal(["Saved", "Built", "One", "Two", "Three"], pane.Design.Components.Where(c => c.Parent == "menuStrip1" && c.Place is not null).OrderBy(c => c.Place).Select(c => c.Text));

        Typed("Tab");
        Ui.Press(window, Ui.Shortcut(AppActions.CloseTab));
        Ui.WaitFor(() => window.EditorArea.Documents.All(d => !PathNames.Same(d.Path, form)), () => $"the form's tab to close, where the status bar says {window.Status}");
        Assert.True(Holds(Text(), "Tab"), "The item typed was gone with its tab");
        window.OpenFile(form);
        pane = Drawn(window);
        // The class's windows leave open files unsaved; a person's saves them as it closes.
        window.Autosaves = true;
        Typed("Window");
        window.Close();
        Ui.WaitFor(() => !window.IsVisible, () => $"the window to close, where the status bar says {window.Status}");
        string left = File.ReadAllText(file);
        Assert.True(Holds(left, "Tab"), "The open designer file was not saved as the window closed");
        Assert.True(Holds(left, "Window"), "What was typed was gone with its window");

        // With the designer file open in no tab, as it mostly is, the item is in the file on disk before the tab, and the window, are gone.
        window = app.Open(form, languageServer: false);
        pane = Drawn(window);
        Typed("Shut");
        Ui.Press(window, Ui.Shortcut(AppActions.CloseTab));
        Ui.WaitFor(() => window.EditorArea.Active is null, () => $"the form's tab to close, where the status bar says {window.Status}");
        Assert.True(Holds(File.ReadAllText(file), "Shut"), "The item typed was gone with its tab, its designer file open in none");
        window.OpenFile(form);
        pane = Drawn(window);
        Typed("Gone");
        window.Close();
        bool there = false;
        window.Closed += (_, _) => there = Holds(File.ReadAllText(file), "Gone");
        Ui.WaitFor(() => !window.IsVisible, () => $"the window to close, where the status bar says {window.Status}");
        Assert.True(there, "What was typed was not in the file as the window went, its designer file open in no tab");
    }

    /// <summary>A value typed in the Properties and left with no Enter is written to the control and the property it was typed for:
    /// by a press on another control, by Save, by the tab's and the window's close. Escape lets go of it, and one that is no
    /// value says why (#3725).</summary>
    private void A_value_typed_in_the_properties_and_left_is_written_to_the_control_it_was_typed_for()
    {
        string file = app.PathOf("MainForm.Designer.cs");
        string form = app.PathOf("MainForm.cs");
        MainWindow window = app.Open(form, languageServer: false);
        FormDesignPane pane = Drawn(window);
        window.ShowToolWindow(ToolWindowIds.Structure);
        bool Written(string line) => (window.EditorArea.TextOf(file)?.ToString() ?? File.ReadAllText(file)).Contains(line, StringComparison.Ordinal);
        void Press(string component)
        {
            DesignedBox box = Component(pane, component);
            Ui.Click(pane.Frame, new Point(box.X + 5, box.Y + 5));
        }
        void Typed(string component, string property, string text)
        {
            Ui.WaitFor(() => !pane.Design.Editing, "the design to be done with the edit before");
            Press(component);
            Ui.WaitFor(() => pane.Design.Inspected == component && window.FormProperties?.Rows.Any(r => r.Name == property) == true,
                () => $"{component}'s {property} to be listed, {pane.Design.Inspected} listed");
            FormProperties properties = window.FormProperties!;
            properties.Choose(property);
            Keyed(properties.GetVisualDescendants().OfType<ListBox>().First(), properties.Chosen!);
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => properties.Typing is { IsFocused: true }, $"Enter to open {property} to type");
            window.KeyTextInput(text);
            Assert.Equal(text, properties.Typing?.Text);
        }

        // Filtered letter by letter the list keeps old rows' containers, whose fields open too: at this size, as the first thing done.
        (window.Width, window.Height) = (1176, 735);
        Ui.Settle();
        Press("Count");
        Ui.WaitFor(() => pane.Design.Inspected == "Count" && window.FormProperties?.Rows.Any(r => r.Name == "Text") == true, "Count's properties to be listed");
        TextBox filter = window.FormProperties!.List.Filter;
        filter.Focus();
        foreach (char letter in "text")
        {
            window.KeyTextInput(letter.ToString());
            Ui.Settle();
        }
        Assert.Equal("text", filter.Text);
        Ui.Press(window, "DOWN");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => window.FormProperties.Typing is { IsFocused: true }, "Enter in the filter to open Text to type");
        window.KeyTextInput("Filtered");
        Press("NameBox");
        Ui.WaitFor(() => Written("Count.Text = \"Filtered\";"), () => $"a press on another control to write the Text typed among filtered rows, where the status bar says {window.Status}");
        Typed("Count", "Text", "Entered");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => Written("Count.Text = \"Entered\";"), () => $"Enter to write the Text typed among filtered rows, where the status bar says {window.Status}");
        filter.Text = string.Empty;
        Ui.Settle();

        Typed("Count", "Text", "Left");
        Press("NameBox");
        Ui.WaitFor(() => Written("Count.Text = \"Left\";"), () => $"a press on another control to write the Text typed for Count, where the status bar says {window.Status}");
        Assert.False(Written("NameBox.Text = "), "The Text typed for Count was written on the control pressed");
        Ui.WaitFor(() => !pane.Design.Editing && pane.Design.Inspected == "NameBox", () => $"the control pressed to stay chosen, not {pane.Design.Inspected}");
        Assert.Equal("NameBox", pane.Chosen?.Field);

        Typed("Count", "Text", "Dropped");
        Ui.Press(window, "ESCAPE");
        Press("NameBox");
        Typed("Count", "TabIndex", "many");
        Press("NameBox");
        Ui.WaitFor(() => window.Status == Refusals.NoValueFor(Words.Verbatim("many"), Words.Verbatim("TabIndex")).Shown, () => $"why the TabIndex typed isn't written to be said, not {window.Status}");
        Assert.True(Written("Count.TabIndex = 1;"), "A value that is none was written");
        Assert.False(Written("Dropped"), "What Escape let go of was written");

        // A handler named and left is hooked, the design staying in sight: only Enter goes to its code.
        Press("Count");
        FormProperties events = window.FormProperties!;
        events.ShowsEvents = true;
        Ui.WaitFor(() => pane.Design.Inspected == "Count" && events.Rows.Any(r => r.Name == "MouseEnter"), () => $"Count's events to be listed, not \"{events.Said}\"");
        events.Choose("MouseEnter");
        Keyed(events.GetVisualDescendants().OfType<ListBox>().First(), events.Chosen!);
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => events.Typing is { IsFocused: true }, "Enter to open MouseEnter's handler to type");
        window.KeyTextInput("Entered");
        // The first press may only close the list of handlers.
        Press("NameBox");
        Press("NameBox");
        Ui.WaitFor(() => Written("Count.MouseEnter += Entered;"), () => $"the handler named for Count to be hooked, where the status bar says {window.Status}");
        Ui.WaitFor(() => !pane.Design.Editing, "the design to be done with the hook");
        Assert.Equal(PaneView.Preview, window.EditorArea.LayoutOf(PaneKind.Form).View);
        events.ShowsEvents = false;

        Typed("Count", "Text", "Saved");
        Ui.Press(window, Ui.Shortcut(AppActions.Save));
        Ui.WaitFor(() => File.ReadAllText(file).Contains("Count.Text = \"Saved\";", StringComparison.Ordinal), () => $"Save to write the Text typed, where the status bar says {window.Status}");

        // One press of Undo takes back a value left by a press elsewhere, the control pressed still chosen.
        Typed("Count", "Text", "Undone");
        Press("NameBox");
        Ui.WaitFor(() => Written("Count.Text = \"Undone\";") && !pane.Design.Editing, () => $"the Text left to be written, where the status bar says {window.Status}");
        Ui.Press(window, Ui.Shortcut(EditorActions.Undo));
        Ui.WaitFor(() => Written("Count.Text = \"Saved\";"), () => $"one Undo to put the Text back, where the status bar says {window.Status}");
        Assert.Equal(("NameBox", "NameBox"), (pane.Chosen?.Field, pane.Design.Inspected));

        // A value that is none holds back neither a save of the rest nor a close.
        window.OpenFile(file);
        window.OpenFile(form);
        pane = Drawn(window);
        Typed("Count", "Text", "Rest");
        Press("NameBox");
        Ui.WaitFor(() => Written("Count.Text = \"Rest\";"), () => $"the Text left to be in the open designer file, where the status bar says {window.Status}");
        Typed("Count", "TabIndex", "many");
        Ui.Press(window, Ui.Shortcut(AppActions.Save));
        Ui.WaitFor(() => File.ReadAllText(file).Contains("Count.Text = \"Rest\";", StringComparison.Ordinal), () => $"Save to write the rest, where the status bar says {window.Status}");
        string Why(string typed) => Refusals.NoValueFor(Words.Verbatim(typed), Words.Verbatim("TabIndex")).Shown;
        Ui.WaitFor(() => window.Status == Why("many"), () => $"why the TabIndex typed was not saved to stay said, not {window.Status}");
        Typed("Count", "TabIndex", "none");
        Ui.Press(window, Ui.Shortcut(AppActions.Save));
        Ui.WaitFor(() => window.Status == Why("none"), () => $"a save with nothing else to write to say why the TabIndex typed was not taken, not {window.Status}");
        Typed("Count", "TabIndex", "many");
        Ui.Press(window, Ui.Shortcut(AppActions.CloseTab));
        Ui.WaitFor(() => window.EditorArea.Documents.All(d => !PathNames.Same(d.Path, form)), () => $"the tab to close at one press, where the status bar says {window.Status}");
        window.Close();
        window = app.Open(form, languageServer: false);
        pane = Drawn(window);
        window.ShowToolWindow(ToolWindowIds.Structure);
        Typed("Count", "TabIndex", "many");
        window.Close();
        Ui.WaitFor(() => !window.IsVisible, () => $"the window to close at one press, where the status bar says {window.Status}");
        Assert.True(File.ReadAllText(file).Contains("Count.TabIndex = 1;", StringComparison.Ordinal), "A value that is none was written as its window went");
        window = app.Open(form, languageServer: false);
        pane = Drawn(window);
        window.ShowToolWindow(ToolWindowIds.Structure);

        Typed("Count", "Text", "Shut");
        Ui.Press(window, Ui.Shortcut(AppActions.CloseTab));
        Ui.WaitFor(() => window.EditorArea.Active is null, () => $"the form's tab to close, where the status bar says {window.Status}");
        Assert.True(Written("Count.Text = \"Shut\";"), "The Text typed was gone with its tab");
        window.OpenFile(form);
        pane = Drawn(window);
        Typed("Count", "Text", "Gone");
        window.Close();
        bool there = false;
        window.Closed += (_, _) => there = File.ReadAllText(file).Contains("Count.Text = \"Gone\";", StringComparison.Ordinal);
        Ui.WaitFor(() => !window.IsVisible, () => $"the window to close, where the status bar says {window.Status}");
        Assert.True(there, "The Text typed was not in the file as the window went");
    }

    private void A_tab_page_chosen_in_the_outline_is_shown_and_takes_a_button()
    {
        string file = app.PathOf("MainForm.Designer.cs");
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        window.ShowToolWindow(ToolWindowIds.Structure);
        AddFromToolbox(window, "TabControl");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("tabControl1.Controls.Add(tabPage2);", StringComparison.Ordinal), () => $"the TabControl and its two pages to be written, where the status bar says {window.Status}");
        Ui.WaitFor(() => pane.Design.Components.Any(c => c is { Field: "tabPage2", Width: 0 }), "the second page to be outlined, not shown");
        window.ShowToolWindow(ToolWindowIds.Structure);
        Ui.WaitFor(() => window.StructureView.Rows.Any(r => r.Name == "tabPage2"), "the Structure window to outline the second page");
        ListBox outline = window.StructureView.GetVisualDescendants().OfType<ListBox>().First();
        Ui.Click((Control)outline.ContainerFromItem(window.StructureView.Rows.First(r => r.Name == "tabPage2"))!);
        Ui.WaitFor(() => pane.Design.Components.Any(c => c is { Field: "tabPage2", Width: > 0 }) && pane.Chosen?.Field == "tabPage2",
            () => $"the second page to be shown and chosen, not {pane.Chosen?.Field ?? "nothing"}");
        AddFromToolbox(window, "Button");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("tabPage2.Controls.Add(button1);", StringComparison.Ordinal),
            () => $"the Button to be written into the second page, where the status bar says {window.Status}");

        // A click on a tab brings its page and chooses the tab control; a double click does no more, and neither writes a thing.
        Ui.Settle();
        string written = File.ReadAllText(file);
        string code = File.ReadAllText(app.PathOf("MainForm.cs"));
        void Shows(string page, Action<Point> press)
        {
            DesignBounds tab = pane.Design.Components.First(c => c.Field == page).Tab ?? throw new InvalidOperationException($"{page}'s tab is drawn nowhere");
            press(new Point(tab.X + (tab.Width / 2), tab.Y + (tab.Height / 2)));
            Ui.WaitFor(() => pane.Design.Components.Any(c => c.Field == page && c.Width > 0) && pane.Chosen?.Field == "tabControl1", () => $"{page} to be shown and its tab control chosen, not {pane.Chosen?.Field ?? "nothing"}");
            Ui.Settle();
        }
        Shows("tabPage1", at => Ui.Click(pane.Frame, at));
        Shows("tabPage2", at => Ui.DoubleClick(pane.Frame, at));
        Assert.Equal(written, File.ReadAllText(file));
        Assert.Equal(code, File.ReadAllText(app.PathOf("MainForm.cs")));
        Assert.Same(pane, window.EditorArea.ActiveGroup.Side);
        AddFromToolbox(window, "CheckBox");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("tabPage2.Controls.Add(checkBox1);", StringComparison.Ordinal),
            () => $"a CheckBox added with the tab control chosen to go into the page shown, where the status bar says {window.Status}");

        // Find Usages on its row asks at its field in the designer file, no longer at the file's first line (#3802).
        Outlined(window, "checkBox1");
        Ui.ChooseFromRowMenu(outline, outline.ContainerFromItem(outline.SelectedItem!)!, ActionTitles.FindUsages.Shown);
        Ui.WaitFor(() => window.EditorArea.Active?.Path == PathNames.Canonical(file), () => $"the designer file shown for the CheckBox's field, not {window.EditorArea.Active?.Path}");
        CodeEditor shown = window.EditorArea.CodeEditor;
        Assert.EndsWith(" checkBox1;", shown.Document.Snapshot.GetLineText(shown.CaretPosition.Line), StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>A Toolbox item added by Enter on its row, into the container chosen in the design.</summary>
    internal static void AddFromToolbox(MainWindow window, string item)
    {
        window.ShowToolWindow(ToolWindowIds.Toolbox);
        ToolboxView tools = window.ToolboxWindow;
        Ui.WaitFor(() => tools.Rows.Any(r => r.Entry?.Name == "Button"), () => $"the Toolbox to list Windows Forms' controls, not \"{tools.Said}\"");
        tools.Choose(item);
        TreeList list = tools.GetVisualDescendants().OfType<TreeList>().Single();
        Ui.Settle();
        Assert.True(ListKeys.Hold(list), $"The Toolbox's {item} row could not take the keys");
        Ui.Press(window, "ENTER");
    }

    private void Only_what_the_code_sets_is_bold_and_a_values_part_a_flag_and_a_colour_are_written()
    {
        string file = app.PathOf("MainForm.Designer.cs");
        string before = File.ReadAllText(file);
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        DesignedBox count = Component(pane, "Count");
        window.ShowToolWindow(ToolWindowIds.Structure);
        Ui.Click(pane.Frame, new Point(count.X + (count.Width / 2), count.Y + (count.Height / 2)));
        FormProperties properties = window.FormProperties ?? throw new Xunit.Sdk.XunitException("The Properties window shows no properties of the chosen component");
        Ui.WaitFor(() => properties.Rows.Any(r => r.Name == "Location"), () => $"Count's properties to be listed, not \"{properties.Said}\"");
        Assert.True(properties.Rows.First(r => r.Name == "DataBindings").Property is { Set: false }, "(DataBindings) shows set though the code sets nothing of it");
        Assert.True(properties.Rows.First(r => r.Name == "Text").Property is { Set: true }, "Count's Text shows unset though the code sets it");
        properties.Toggle(properties.Rows.First(r => r.Name == "Location"));
        Assert.Equal(["Location.X", "Location.Y"], properties.Rows.Where(r => r.Name.StartsWith("Location.", StringComparison.Ordinal)).Select(r => r.Name));
        Type(window, properties, "Location.X", "20");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("Count.Location = new Point(20, 36);", StringComparison.Ordinal), () => $"Location's X to be written, where the status bar says {window.Status}");
        Ui.WaitFor(() => properties.Rows.Any(r => r.Property is { Name: "Location", Text: "20, 36" }), "the properties to show Count's new Location");
        properties.Choose("Anchor");
        Ui.Settle();
        Ui.WaitFor(() => properties.EditorOf("Anchor") is WrapPanel, "Anchor's flags to show as toggles");
        WrapPanel anchor = (WrapPanel)properties.EditorOf("Anchor")!;
        Assert.Equal(["Top", "Left"], anchor.Children.OfType<ToggleButton>().Where(t => t.IsChecked == true).Select(t => (string)t.Content!));
        ToggleButton bottom = anchor.Children.OfType<ToggleButton>().First(t => (string?)t.Content == "Bottom");
        Ui.Click(bottom);
        string? said = window.Status;
        Ui.WaitFor(() => File.ReadAllText(file).Contains("Count.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;", StringComparison.Ordinal),
            () => $"Anchor's Bottom to be written with Top and Left, where the status bar said \"{said}\" as it was pressed and says \"{window.Status}\" now, Bottom "
                + $"{(bottom.IsChecked == true ? "on" : "off")}, Anchor {properties.Rows.FirstOrDefault(r => r.Name == "Anchor")?.Property?.Text}");
        Ui.WaitFor(() => properties.Rows.Any(r => r.Property is { Name: "Anchor", Text: "Top, Bottom, Left" }), "the properties to show Count's new Anchor");
        Assert.IsType<Button>(properties.EditorOf("BackColor"));
        string? typed = Type(window, properties, "BackColor", "255, 128, 1");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("Count.BackColor = ", StringComparison.Ordinal),
            () => $"BackColor to be written, where the status bar said \"{typed}\" as it was typed, its row reading {properties.Rows.FirstOrDefault(r => r.Name == "BackColor")?.Property?.Text}");
        Assert.Equal("        Count.BackColor = Color.FromArgb(255, 128, 1);", File.ReadAllText(file).ReplaceLineEndings("\n").Split('\n').First(l => l.Contains("Count.BackColor", StringComparison.Ordinal)));
        // A button given a colour of its own stops drawing the system's, as Windows Forms has it: that line is written again too.
        Assert.Equal(["        Count.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left;", "        Count.BackColor = Color.FromArgb(255, 128, 1);",
            "        Count.Location = new Point(20, 36);", "        Count.UseVisualStyleBackColor = false;"],
            File.ReadAllText(file).ReplaceLineEndings("\n").Split('\n').Except(before.ReplaceLineEndings("\n").Split('\n')));
        // What the filter's words name whole comes first, whatever its place by name.
        properties.List.Filter.Text = "text";
        Ui.WaitFor(() => properties.Rows.Count > 1 && properties.Rows[0].Name == "Text", () => $"Text to be the first the filter finds of text, not {string.Join(", ", properties.Rows.Take(3).Select(r => r.Name))}");
        properties.List.Filter.Text = string.Empty;
        // The filter and the rows stand where they stood, and the window as wide, whichever component is chosen.
        Rect Standing(string field)
        {
            pane.Choose(field);
            pane.Design.Inspect(field);
            Ui.WaitFor(() => pane.Design.Inspected == field && properties.Rows.Count > 5, () => $"\"{field}\"'s properties to be listed");
            Ui.Settle();
            return new Rect(properties.List.Filter.TranslatePoint(default, window)!.Value, new Size(properties.Bounds.Width, properties.List.Columns.NameColumn));
        }
        Rect standing = Standing("Count");
        foreach (string other in pane.Design.Components.Where(c => c.Control && c.Width > 0).Select(c => c.Field).Append(string.Empty))
        {
            Assert.True(Standing(other) == standing, $"The Properties window's filter or rows move from {standing} to {Standing(other)} as \"{other}\" is chosen after Count");
        }
        Standing("Count");
        // A row the filter finds opens to all its parts, a size's across before down as its value reads.
        properties.List.Filter.Text = "Size";
        Ui.WaitFor(() => properties.Rows.Any(r => r.Name == "Size") && properties.Rows.All(r => r.Name != "Text"), "the properties to be filtered by Size");
        properties.Toggle(properties.Rows.First(r => r.Name == "Size"));
        Assert.Equal(["Size.Width", "Size.Height"], properties.Rows.Where(r => r.Name.StartsWith("Size.", StringComparison.Ordinal)).Select(r => r.Name));
        properties.List.Filter.Text = string.Empty;
        window.Close();
    }

    private void A_timer_from_the_toolbox_goes_to_the_tray_and_is_chosen_there()
    {
        string file = app.PathOf("MainForm.Designer.cs");
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        window.ShowToolWindow(ToolWindowIds.Structure);
        window.ShowToolWindow(ToolWindowIds.Toolbox);
        ToolboxView tools = window.ToolboxWindow;
        Ui.WaitFor(() => tools.Rows.Any(r => r.Entry?.Name == "Button"), () => $"the Toolbox to list Windows Forms' controls, not \"{tools.Said}\"");
        tools.Choose("Timer");
        TreeList list = tools.GetVisualDescendants().OfType<TreeList>().Single();
        Ui.Settle();
        Assert.True(ListKeys.Hold(list), "The Toolbox's Timer row could not take the keys");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("timer1 = new System.Windows.Forms.Timer(components);", StringComparison.Ordinal),
            () => $"the Timer to be written by its full name, Timer being System.Threading's too, where the status bar says {window.Status}");
        string added = File.ReadAllText(file).ReplaceLineEndings("\n");
        Assert.Contains("        components = new System.ComponentModel.Container();\n", added);
        Assert.Contains("    private System.Windows.Forms.Timer timer1;\n", added);
        Ui.WaitFor(() => pane.Chosen?.Field == "timer1", () => $"the Timer to be chosen, not {pane.Chosen?.Field ?? "nothing"}");
        Assert.True(tools.Chosen?.Name == "Timer", $"The Toolbox lost its chosen row, now {tools.Chosen?.Name ?? "none"}, as the design was drawn again with the Timer");
        ToggleButton held = pane.GetVisualDescendants().OfType<ToggleButton>().Single(t => t.Tag as string == "timer1");
        Assert.True(held.IsChecked == true && held.IsEffectivelyVisible, "The Timer is not shown chosen in the component tray");
        Ui.WaitFor(() => window.FormProperties?.Rows.Any(r => r.Name == "Interval") == true, () => $"the Timer's properties to be listed, not \"{window.FormProperties?.Said}\"");
        window.ShowToolWindow(ToolWindowIds.Structure);
        // A timer is off unless its code turns it on, so its Enabled set true is written, as a control's never is.
        Ui.WaitFor(() => window.FormProperties?.EditorOf("Enabled") is ComboBox, "the Timer's Enabled to offer True and False");
        Pick(window.FormProperties!, "Enabled", "True");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("timer1.Enabled = true;", StringComparison.Ordinal),
            () => $"the Timer's Enabled to be written, where the status bar says {window.Status}");
        Ui.WaitFor(() => window.StructureView.Rows.Any(r => r is { Name: "timer1", Depth: 1 }),
            () => $"the Structure window to outline the Timer under the form, not [{string.Join(", ", window.StructureView.Rows.Select(r => $"{r.Name}@{r.Depth}"))}]");
        window.Close();
    }

    /// <summary>Text typed with the form's keys on it goes to the chosen control's row in the Properties window, Enter writing it as one
    /// step of Undo and giving the form its keys again (#3724): the property chosen there, else its Text; what an input method
    /// composes once it is whole; and with several chosen, the property of each (#3773).</summary>
    private void What_is_typed_with_a_control_chosen_on_the_form_is_typed_for_its_property_chosen_in_the_properties_else_its_text()
    {
        string file = app.PathOf("MainForm.Designer.cs");
        string before = File.ReadAllText(file);
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        void Press(string component, RawInputModifiers with = RawInputModifiers.None)
        {
            Ui.WaitFor(() => !pane.Design.Editing, "the design to be done with the edit before");
            DesignedBox box = Component(pane, component);
            Point at = pane.Frame.TranslatePoint(new Point(box.X + 5, box.Y + 5), window)!.Value;
            window.MouseDown(at, MouseButton.Left, with);
            window.MouseUp(at, MouseButton.Left, with);
        }
        void Opened(string text) => Ui.WaitFor(() => window.FormProperties?.Typing is { IsFocused: true } box && box.Text == text,
            () => $"\"{text}\" typed in its row, not \"{window.FormProperties?.Typing?.Text}\", {window.FormProperties?.Chosen?.Name ?? "no row"} chosen and the keys in {window.FocusManager?.GetFocusedElement()}");
        void Written(string line)
        {
            Ui.WaitFor(() => File.ReadAllText(file).Contains(line, StringComparison.Ordinal) && !pane.Design.Editing, () => $"\"{line}\" to be written, where the status bar says {window.Status}");
            Assert.True(pane.IsFocused, $"The keys are in {window.FocusManager?.GetFocusedElement()} once the value was entered, not on the form");
        }
        void Undone()
        {
            Ui.Press(window, Ui.Shortcut(EditorActions.Undo));
            Ui.WaitFor(() => File.ReadAllText(file) == before && !pane.Design.Editing, () => $"one Undo to take back what was typed, where the status bar says {window.Status}");
        }

        // Typed at once, before the control's properties are listed, in a window that isn't shown.
        window.DockHost.Close(ToolWindowIds.Properties);
        Press("Count");
        window.KeyTextInput("S");
        window.KeyTextInput("a");
        Opened("Sa");
        window.KeyTextInput("ve all");
        Ui.Press(window, "ENTER");
        Written("Count.Text = \"Save all\";");
        FormProperties properties = window.FormProperties!;

        // The keys that arrange the control are the form's still.
        Ui.Press(window, "RIGHT");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("Count.Location = new Point(13, 36);", StringComparison.Ordinal) && !pane.Design.Editing, () => $"the arrow to move the button, where the status bar says {window.Status}");
        Ui.Press(window, Ui.Shortcut(EditorActions.Undo));
        Ui.WaitFor(() => File.ReadAllText(file).Contains("Count.Location = new Point(12, 36);", StringComparison.Ordinal) && !pane.Design.Editing, "the move taken back");
        Undone();

        // The property chosen in the list, for the next control too.
        properties.Choose("TabIndex");
        Press("NameBox");
        window.KeyTextInput("7");
        Opened("7");
        Ui.Press(window, "ENTER");
        Written("NameBox.TabIndex = 7;");
        Undone();

        // Composed by an input method: shown at the control meanwhile, in the row once whole; and let go of by Escape.
        Press("Count");
        Ui.WaitFor(() => pane.Design.Inspected == "Count" && properties.Rows.Any(r => r.Name == "Text"), "Count's properties to be listed");
        properties.Choose("Text");
        Avalonia.Input.TextInput.TextInputMethodClientRequestedEventArgs asked = new() { RoutedEvent = InputElement.TextInputMethodClientRequestedEvent };
        pane.RaiseEvent(asked);
        Avalonia.Input.TextInput.TextInputMethodClient client = asked.Client ?? throw new Xunit.Sdk.XunitException("The form takes no input method's text");
        client.SetPreeditText("にほん");
        Assert.Equal(("にほん", null), (pane.Composing, properties.Typing?.Text));
        window.KeyTextInput("日本");
        Assert.Null(pane.Composing);
        Opened("日本");
        Ui.Press(window, "ESCAPE");
        Ui.Settle();
        Assert.True(pane.IsFocused && properties.Typing is null && File.ReadAllText(file) == before, $"Escape left what was typed in the row or the code, the keys in {window.FocusManager?.GetFocusedElement()}");

        // Several chosen, of two kinds: each one's.
        Press("NameBox");
        Press("Count", RawInputModifiers.Shift);
        Assert.Equal(["NameBox", "Count"], pane.AllChosen.Select(c => c.Field));
        window.KeyTextInput("Both");
        Opened("Both");
        Ui.Press(window, "ENTER");
        Written("Count.Text = \"Both\";");
        Assert.Contains("NameBox.Text = \"Both\";", File.ReadAllText(file), StringComparison.Ordinal);
        Undone();
        window.Close();
    }

    /// <summary>A property's row given the keys, its value typed and Enter pressed to write it; what the status bar says then.</summary>
    internal static string? Type(MainWindow window, FormProperties properties, string property, string text)
    {
        properties.Choose(property);
        ListBox rows = properties.GetVisualDescendants().OfType<ListBox>().First();
        Keyed(rows, properties.Chosen!);
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => properties.Typing is { IsFocused: true }, $"Enter to open {property} to type");
        window.KeyTextInput(text);
        Assert.Equal(text, properties.Typing?.Text);
        Ui.Press(window, "ENTER");
        return window.Status;
    }

    private void The_structure_window_lists_the_components_and_a_property_typed_or_reset_there_is_written()
    {
        string file = app.PathOf("MainForm.Designer.cs");
        string before = File.ReadAllText(file);
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        window.ShowToolWindow(ToolWindowIds.Structure);
        StructureView structure = window.StructureView;
        Ui.WaitFor(() => structure.Rows.Any(r => r.Name == "Inside" && r.Depth == 2), () => $"the Structure window to outline the form's components, not [{string.Join(", ", structure.Rows.Select(r => $"{r.Name}{r.Detail}@{r.Depth}"))}]");
        Assert.Equal(("MainForm", ": Form", 0), (structure.Rows[0].Name, structure.Rows[0].Detail?.English, structure.Rows[0].Depth));
        ListBox outline = structure.GetVisualDescendants().OfType<ListBox>().First();
        Ui.Click((Control)outline.ContainerFromItem(structure.Rows.First(r => r.Name == "Count"))!);
        Assert.Equal("Count", pane.Chosen?.Field);
        FormProperties properties = window.FormProperties ?? throw new Xunit.Sdk.XunitException("The Properties window shows no properties of the chosen component");
        Ui.WaitFor(() => properties.Rows.Any(r => r.Name == "Text"), () => $"Count's properties to be listed, not \"{properties.Said}\"");
        Assert.Contains("(Name)", properties.Rows.TakeWhile(r => r.Property!.Parenthesized).Select(r => r.Shown));
        Assert.True(properties.Rows.First(r => r.Name == "Text").Property is { Text: "Count", Set: true }, "Count's Text is not shown as the code sets it");
        Assert.True(properties.Rows.First(r => r.Name == "Dock").Property is { Set: false, Exclusive: true, Choices.Count: > 1 }, "Count's Dock offers no choices at its default");
        A_property_chosen_stays_chosen_from_control_to_control_where_it_stood(window, pane, properties);
        properties.Choose("Text");
        ListBox rows = properties.GetVisualDescendants().OfType<ListBox>().First();
        Keyed(rows, properties.Chosen!);
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => properties.Typing is { IsFocused: true }, "Enter to open Text's value to type");
        window.KeyTextInput("Add");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("Count.Text = \"Add\";", StringComparison.Ordinal), () => $"the typed Text to be written, where the status bar says {window.Status}");
        Assert.Equal(before.Replace("Count.Text = \"Count\";", "Count.Text = \"Add\";", StringComparison.Ordinal), File.ReadAllText(file));
        Ui.WaitFor(() => properties.Rows.Any(r => r.Property is { Name: "Text", Text: "Add" }), "the properties to show Count's new Text");

        // Half typed, it stays in its box as the code changes from elsewhere and the form is read again, and is written whole.
        properties.Choose("Text");
        Keyed(rows, properties.Chosen!);
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => properties.Typing is { IsFocused: true }, "Enter to open Text's value to type again");
        TextBox typing = properties.Typing!;
        window.KeyTextInput("Mo");
        string added = File.ReadAllText(file);
        File.WriteAllText(file, added.Replace("Count.Text = \"Add\";", "Count.Text = \"Add\";\n        Count.TabStop = false;", StringComparison.Ordinal));
        Ui.WaitFor(() => pane.Design.Properties.Any(p => p is { Name: "TabStop", Set: true }), () => $"the form to be read again with Count's TabStop set, where the status bar says {window.Status}");
        void Stands(string after)
        {
            Ui.Settle();
            string now = File.ReadAllText(file);
            Assert.True(properties.Typing == typing && typing is { IsFocused: true, Text: "Mo" } && !now.Contains("\"Mo\"", StringComparison.Ordinal),
                $"{after}, Text being typed is {(properties.Typing is null ? "closed" : $"open, saying '{properties.Typing.Text}' {(properties.Typing.IsFocused ? "with" : "without")} the keys")}, its box saying '{typing.Text}', "
                    + $"and the code says {now.Split('\n').FirstOrDefault(l => l.Contains("Count.Text", StringComparison.Ordinal))?.Trim()}; the status bar says {window.Status}");
        }
        Stands("As the form was read again");
        properties.List.ShowsDefaults = false;
        Stands("As the rows at their defaults went");
        properties.List.ShowsDefaults = true;
        window.KeyTextInput("re");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("Count.Text = \"More\";", StringComparison.Ordinal), () => $"the Text typed across the reading to be written whole, where the status bar says {window.Status}");
        File.WriteAllText(file, added);
        Ui.WaitFor(() => properties.Rows.Any(r => r.Property is { Name: "Text", Text: "Add" }), "the properties to show Count's Text as it was");
        properties.Choose("Text");
        Ui.ChooseFromMenu(rows, "Reset");
        Ui.WaitFor(() => !File.ReadAllText(file).Contains("Count.Text", StringComparison.Ordinal), () => $"Reset to take Count's Text line out, where the status bar says {window.Status}");
        Assert.Equal(before.Replace("        Count.Text = \"Count\";\n", string.Empty, StringComparison.Ordinal).ReplaceLineEndings("\n"), File.ReadAllText(file).ReplaceLineEndings("\n"));
        window.Close();
    }

    /// <summary>A property given to one control after another: its row stays chosen, where it stood, the rows before staying in
    /// sight, asking for nothing, until the next control's are there; and never one control's values under another's name (#3723).</summary>
    private static void A_property_chosen_stays_chosen_from_control_to_control_where_it_stood(MainWindow window, FormDesignPane pane, FormProperties properties)
    {
        ListBox rows = properties.GetVisualDescendants().OfType<ListBox>().First();
        List<string> wrong = [];
        List<string> asked = [];
        void Seen(object? sender, EventArgs e)
        {
            string? named = pane.Design.Properties.FirstOrDefault(p => p is { Name: "Name", Parenthesized: true })?.Text;
            if (named is not null && named != pane.Design.Inspected)
            {
                wrong.Add($"{named}'s as {pane.Design.Inspected}'s");
            }
            if (properties.Said is { } said)
            {
                wrong.Add($"no rows but \"{said}\"");
            }
        }
        ComboBox stops = Assert.IsAssignableFrom<ComboBox>(properties.EditorOf("TabStop"));
        properties.Choose("TabIndex");
        Ui.Settle();
        double stood = Stands() ?? throw new Xunit.Sdk.XunitException("Count's TabIndex, chosen, is out of sight");
        using (properties.HoldReading())
        {
            pane.Design.Changed += Seen;
            properties.SetRequested += Asked;
            Choose("Inside");
            Assert.True(properties.Waits && rows.IsVisible && rows.ItemCount > 0, "Count's rows went before Inside's were there");
            stops.IsDropDownOpen = true;
            stops.SelectedItem = "False";
            stops.IsDropDownOpen = false;
            Listed("Inside");
            Assert.Equal("TabIndex", properties.Chosen?.Name);
            Assert.Equal(stood, Stands() ?? double.NaN, 1.0);
            // One with no TabIndex leaves the place to the next that has one.
            Choose("HelpItem");
            Listed("HelpItem");
            Assert.DoesNotContain(properties.Rows, r => r.Name == "TabIndex");
            // Another chosen while one is read: the later one's are listed, however the answers fall.
            for (int passes = 0; passes < 24; passes++)
            {
                Choose("Count");
                int passed = 0;
                Ui.PumpUntil(() => passed++ >= passes, "the design to be asked for Count's properties");
                Choose("NameBox");
                Listed("NameBox");
            }
            properties.SetRequested -= Asked;
            pane.Design.Changed -= Seen;
        }
        Assert.Equal("TabIndex", properties.Chosen?.Name);
        Assert.Equal(stood, Stands() ?? double.NaN, 1.0);
        Assert.True(wrong.Count == 0, $"The list showed {string.Join(", ", wrong.Distinct())}");
        Assert.True(asked.Count == 0, $"The rows of the control before asked for {string.Join(", ", asked)}");
        // With the row chosen out of sight, the list stays scrolled as it was.
        rows.Scroll!.Offset = rows.Scroll.Offset.WithY(200);
        Ui.Settle();
        Choose("HelpItem");
        Listed("HelpItem");
        Assert.Equal(200, rows.Scroll.Offset.Y, 1.0);
        Choose("Count");
        Listed("Count");

        // As the outline's row does, with nothing let run in between.
        void Choose(string component)
        {
            pane.Choose(component);
            pane.Design.Inspect(component);
        }
        void Asked(object? sender, (string Property, string Text) set) => asked.Add(set.Property);
        void Listed(string component) => Ui.WaitFor(() => pane.Design.Inspected == component && properties.Rows.Any(r => r.Naming && r.Property!.Text == component),
            () => $"{component}'s properties to be listed, not \"{properties.Said}\"");
        double? Stands() => properties.Chosen is { } row ? rows.ContainerFromItem(row)?.TranslatePoint(default, rows)?.Y : null;
    }

    private void A_double_click_goes_to_the_default_events_handler_and_an_event_chosen_is_hooked_and_declared_in_the_code()
    {
        string designer = app.PathOf("MainForm.Designer.cs");
        // As the window names it, the disk's own path (macOS's temporary folder lies behind a link).
        string code = PathNames.Canonical(app.PathOf("MainForm.cs"));
        (string designed, string written) before = (File.ReadAllText(designer), File.ReadAllText(code));
        MainWindow window = app.Open(code, languageServer: false);
        FormDesignPane pane = Drawn(window);
        DesignedBox count = Component(pane, "Count");
        Ui.DoubleClick(pane.Frame, new Point(count.X + (count.Width / 2), count.Y + (count.Height / 2)));
        Ui.WaitFor(() => window.EditorArea.LayoutOf(PaneKind.Form).View == PaneView.Editor, () => $"a double click on Count to show its handler's code, where the status bar says {window.Status}");
        int onCount = Array.FindIndex(before.written.Split('\n'), l => l.Contains("void OnCount(", StringComparison.Ordinal));
        Assert.Equal(onCount + 2, window.EditorArea.CodeEditor.CaretPosition.Line);
        Assert.Equal(before, (File.ReadAllText(designer), File.ReadAllText(code)));
        Ui.Press(window, "shift F7");
        pane = Drawn(window);
        window.ShowToolWindow(ToolWindowIds.Structure);
        Ui.Click(pane.Frame, new Point(count.X + (count.Width / 2), count.Y + (count.Height / 2)));
        FormProperties properties = window.FormProperties ?? throw new Xunit.Sdk.XunitException("The Properties window shows no properties of the chosen component");
        properties.ShowsEvents = true;
        Ui.WaitFor(() => properties.Rows.Any(r => r.Name == "MouseEnter"), () => $"Count's events to be listed, not \"{properties.Said}\"");
        Assert.Equal("OnCount", properties.Rows.First(r => r.Name == "Click").Event?.Handler);
        Assert.Equal(["Count_MouseEnter", "OnCount", "OnHelp"], pane.Design.HandlersOf(properties.Rows.First(r => r.Name == "MouseEnter").Event!));
        properties.Choose("MouseEnter");
        ListBox rows = properties.GetVisualDescendants().OfType<ListBox>().First();
        Keyed(rows, properties.Chosen!);
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => properties.Typing is { IsFocused: true }, "Enter to open MouseEnter's handler to type");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => File.ReadAllText(designer).Contains("Count.MouseEnter += Count_MouseEnter;", StringComparison.Ordinal), () => $"MouseEnter's handler to be hooked, where the status bar says {window.Status}");
        Assert.Contains("        Count.Click += OnCount;\n        Count.MouseEnter += Count_MouseEnter;\n", File.ReadAllText(designer).ReplaceLineEndings("\n"));
        string handled = window.EditorArea.TextOf(code)!.ToString().ReplaceLineEndings("\n");
        Assert.True(handled.Contains("    private void Count_MouseEnter(object? sender, EventArgs e)\n    {\n        \n    }\n}", StringComparison.Ordinal),
            $"MouseEnter's handler is not declared at MainForm's end, which reads:\n{handled[Math.Max(0, handled.Length - 400)..]}");
        Ui.WaitFor(() => window.EditorArea.LayoutOf(PaneKind.Form).View == PaneView.Editor, "the new handler's code to be shown");

        // A handler the code has already, typed for another event, is hooked by its name.
        Ui.Press(window, "shift F7");
        pane = Drawn(window);
        window.ShowToolWindow(ToolWindowIds.Structure);
        Ui.Click(pane.Frame, new Point(count.X + (count.Width / 2), count.Y + (count.Height / 2)));
        properties = window.FormProperties ?? throw new Xunit.Sdk.XunitException("The Properties window shows no properties of the chosen component");
        properties.ShowsEvents = true;
        Ui.WaitFor(() => properties.Rows.Any(r => r.Name == "MouseLeave"), () => $"Count's events to be listed again, not \"{properties.Said}\"");
        Type(window, properties, "MouseLeave", "OnCount");
        Ui.WaitFor(() => File.ReadAllText(designer).Contains("Count.MouseLeave += OnCount;", StringComparison.Ordinal), () => $"MouseLeave to be hooked to OnCount, where the status bar says {window.Status}");

        // One taken from the list its row opens is hooked too, and a double click on a row makes the one it names.
        Ui.Press(window, "shift F7");
        pane = Drawn(window);
        Ui.Click(pane.Frame, new Point(count.X + (count.Width / 2), count.Y + (count.Height / 2)));
        properties.ShowsEvents = true;
        Ui.WaitFor(() => properties.Rows.Any(r => r.Name == "MouseHover"), () => $"Count's events to be listed, not \"{properties.Said}\"");
        properties.Choose("MouseHover");
        rows = properties.GetVisualDescendants().OfType<ListBox>().First();
        Keyed(rows, properties.Chosen!);
        Ui.Press(window, "ENTER");
        ComboBox handlers = rows.GetVisualDescendants().OfType<ComboBox>().First(c => c is { IsEditable: true, IsVisible: true });
        Ui.WaitFor(() => handlers.IsDropDownOpen && handlers.ContainerFromItem("OnCount") is not null, "the handlers that fit MouseHover to be listed");
        Ui.Click((Control)handlers.ContainerFromItem("OnCount")!);
        Ui.WaitFor(() => File.ReadAllText(designer).Contains("Count.MouseHover += OnCount;", StringComparison.Ordinal), () => $"MouseHover to be hooked to OnCount from the list, where the status bar says {window.Status}");
        Ui.Press(window, "shift F7");
        pane = Drawn(window);
        Ui.Click(pane.Frame, new Point(count.X + (count.Width / 2), count.Y + (count.Height / 2)));
        properties.ShowsEvents = true;
        Ui.WaitFor(() => properties.Rows.Any(r => r.Name == "MouseMove"), () => $"Count's events to be listed, not \"{properties.Said}\"");
        properties.Choose("MouseMove");
        Ui.Settle();
        Ui.DoubleClick((Control)rows.ContainerFromItem(properties.Chosen!)!, new Point(20, 8));
        Ui.WaitFor(() => File.ReadAllText(designer).Contains("Count.MouseMove += Count_MouseMove;", StringComparison.Ordinal), () => $"a double click on MouseMove to make its handler, where the status bar says {window.Status}");

        // A handler that another file of the class declares is hooked and gone to there, and declared no second time.
        string events = Path.Combine(Path.GetDirectoryName(code)!, "MainForm.Events.cs");
        File.WriteAllText(events, "namespace FormsTreeApp;\n\npartial class MainForm\n{\n    private void Count_MouseUp(object? sender, System.Windows.Forms.MouseEventArgs e)\n    {\n    }\n}\n");
        Ui.Press(window, "shift F7");
        pane = Drawn(window);
        Ui.Click(pane.Frame, new Point(count.X + (count.Width / 2), count.Y + (count.Height / 2)));
        properties.ShowsEvents = true;
        Ui.WaitFor(() => properties.Rows.Any(r => r.Name == "MouseUp"), () => $"Count's events to be listed, not \"{properties.Said}\"");
        properties.Choose("MouseUp");
        Ui.Settle();
        Ui.DoubleClick((Control)rows.ContainerFromItem(properties.Chosen!)!, new Point(20, 8));
        Ui.WaitFor(() => File.ReadAllText(designer).Contains("Count.MouseUp += Count_MouseUp;", StringComparison.Ordinal), () => $"MouseUp to be hooked to the handler there is, where the status bar says {window.Status}");
        Ui.WaitFor(() => window.EditorArea.ActiveFile is { } shown && PathNames.Same(shown.Path, events), () => $"the handler to be gone to where it is declared, not {window.EditorArea.ActiveFile?.Path}");
        Assert.DoesNotContain("Count_MouseUp", window.EditorArea.TextOf(code)!.ToString(), StringComparison.Ordinal);
        window.OpenFile(code);
        Ui.Settle();

        // A double click on a label no event of which is hooked: its events read as the Properties window lists them, its Click hooked.
        Ui.Press(window, "shift F7");
        pane = Drawn(window);
        DesignedBox counter = Component(pane, "Counter");
        List<string> unlike = [];
        Judged(window, pane, designer, "FormsTreeApp.MainForm", "a double click on Counter", () => Ui.DoubleClick(pane.Frame, new Point(counter.X + (counter.Width / 2), counter.Y + (counter.Height / 2))), unlike);
        Assert.Contains("        Counter.Click += Counter_Click;\n", File.ReadAllText(designer).ReplaceLineEndings("\n"));
        Assert.Contains("    private void Counter_Click(object? sender, EventArgs e)\n", window.EditorArea.TextOf(code)!.ToString().ReplaceLineEndings("\n"));
        window.Close();
        Assert.True(unlike.Count == 0, string.Join("\n\n", unlike));
    }

    private void A_name_given_as_Name_renames_the_components_field_its_uses_its_Name_and_its_section()
    {
        string designer = app.PathOf("MainForm.Designer.cs");
        // As the window names it, the disk's own path (macOS's temporary folder lies behind a link).
        string code = PathNames.Canonical(app.PathOf("MainForm.cs"));
        string wasDesigned = File.ReadAllText(designer);
        string wasCode = File.ReadAllText(code);
        MainWindow window = app.Open(code);
        FormDesignPane pane = Drawn(window);
        DesignedBox counter = Component(pane, "Counter");
        window.ShowToolWindow(ToolWindowIds.Structure);
        Ui.Click(pane.Frame, new Point(counter.X + 2, counter.Y + 2));
        Named(window, "Counter", "Tally");
        Ui.WaitFor(() => window.EditorArea.TextOf(code)?.ToString().Contains("Tally.Text = clicks == 1", StringComparison.Ordinal) == true,
            () => $"the rename to reach the form's code, where the status bar says {window.Status}", TimeSpan.FromMinutes(3));
        string renamed = (window.EditorArea.TextOf(designer)?.ToString() ?? File.ReadAllText(designer)).ReplaceLineEndings("\n");
        Assert.Contains("        // \n        // Tally\n        // \n        Tally.AutoSize = true;", renamed);
        Assert.Contains("        Tally.Name = \"Tally\";\n", renamed);
        Assert.Contains("        Controls.Add(Tally);\n", renamed);
        Assert.DoesNotContain("Counter", renamed, StringComparison.Ordinal);
        Ui.WaitFor(() => pane.Chosen?.Field == "Tally", () => $"the renamed component to stay chosen, not {pane.Chosen?.Field ?? "nothing"}");

        // Undo in the design takes a rename back, of a component the form's code uses and of one only the designer file names.
        void Undone(string what)
        {
            pane.Focus();
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => (window.EditorArea.TextOf(designer)?.ToString() ?? File.ReadAllText(designer)) == wasDesigned && window.EditorArea.TextOf(code)?.ToString() == wasCode,
                () => $"Undo to take back the rename of {what}, where the status bar says {window.Status}");
            Ui.WaitFor(() => !pane.Design.Editing && pane.Design.Components.Any(c => c.Field == what), () => $"{what} to be drawn again under its name");
        }
        Undone("Counter");
        window.StructureView.ChooseRow(r => r.Name == "Bold");
        Ui.Click((Control)window.StructureView.GetVisualDescendants().OfType<ListBox>().First().ContainerFromItem(window.StructureView.Rows.First(r => r.Name == "Bold"))!);
        Named(window, "Bold", "Flank");
        Ui.WaitFor(() => (window.EditorArea.TextOf(designer)?.ToString() ?? File.ReadAllText(designer)).Contains("Flank.Name = \"Flank\"", StringComparison.Ordinal),
            () => $"Bold to be renamed, where the status bar says {window.Status}", TimeSpan.FromMinutes(3));
        Undone("Bold");
        window.Close();
    }

    private void A_control_named_anew_takes_its_texts_along_in_every_language_as_does_an_edit_after_an_older_rename()
    {
        string designer = app.PathOf("MainForm.Designer.cs"), resx = app.PathOf("MainForm.resx"), code = PathNames.Canonical(app.PathOf("MainForm.cs"));
        string[] languages = [app.PathOf("MainForm.fr.resx"), app.PathOf("MainForm.de.resx")];
        MainWindow window = app.Open(code);
        FormDesignPane pane = Drawn(window);
        window.ShowToolWindow(ToolWindowIds.Structure);
        Ui.Click(pane.Frame, new Point(400, 200));
        Ui.WaitFor(() => pane.Chosen?.Field == string.Empty && window.FormProperties?.EditorOf("Localizable") is ComboBox, "the form's Localizable to offer True and False");
        Pick(window.FormProperties!, "Localizable", "True");
        Ui.WaitFor(() => File.Exists(resx) && Now(designer).Contains("resources.ApplyResources(Counter, \"Counter\");", StringComparison.Ordinal), () => $"the form to be localizable, where the status bar says {window.Status}");
        // A translator's own files, each with what they noted, one of a text another component gives.
        foreach (string language in languages)
        {
            File.WriteAllText(language, Xaml.Localization.ResourceFiles.Made(
            [
                ("data", $"<data name=\"Counter.Text\" xml:space=\"preserve\">\n    <value>{Path.GetFileName(language)}</value>\n    <comment>Kept short.</comment>\n  </data>"),
                ("data", "<data name=\"Counter.ToolTip\" xml:space=\"preserve\">\n    <value>Tip</value>\n  </data>"),
            ], "\n"));
        }
        string[] files = [designer, resx, code, .. languages];
        string[] before = [.. files.Select(Now)];
        Ui.WaitFor(() => !pane.Design.Editing && pane.Design.Components.Any(c => c.Field == "Counter"), "the form to be drawn from its .resx");
        Chosen("Counter");
        Named(window, "Counter", "Tally");
        Ui.WaitFor(() => pane.Chosen?.Field == "Tally" && languages.All(l => Now(l).Contains("\"Tally.Text\"", StringComparison.Ordinal)),
            () => $"every language's texts to go with the name, where the status bar says {window.Status} and French has\n{Now(languages[0])}", TimeSpan.FromMinutes(3));
        Assert.Contains("resources.ApplyResources(Tally, \"Tally\");", Now(designer));
        Assert.All([designer, resx, .. languages], file => Assert.DoesNotContain("Counter", Now(file), StringComparison.Ordinal));
        pane.Focus();
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => files.Select(Now).SequenceEqual(before), () => $"one Undo to take the name back in every file, where the status bar says {window.Status}");

        // A form whose control was renamed without them, as a preview left it: the next edit, of another control, takes them along.
        Ui.WaitFor(() => !pane.Design.Editing && pane.Design.Components.Any(c => c.Field == "Counter"), "Counter to be drawn again under its name");
        Ui.Run(window, AppActions.SaveAll);
        Ui.WaitFor(() => !window.EditorArea.Documents.Any(d => d.IsModified), "every file to be saved");
        File.WriteAllText(designer, Counted().Replace(before[0], "Tally").Replace("Name = \"Counter\"", "Name = \"Tally\"", StringComparison.Ordinal));
        Ui.WaitFor(() => pane.Design.Components.Any(c => c.Field == "Tally"), () => $"the renamed control to be drawn, not \"{pane.Design.Status}\"");
        Chosen("Count");
        Ui.Press(window, "RIGHT");
        Ui.WaitFor(() => languages.All(l => Now(l).Contains("\"Tally.Text\"", StringComparison.Ordinal)), () => $"the edit to take every language's texts along, where the status bar says {window.Status}");
        Assert.All(languages, language => Assert.Contains($"<value>{Path.GetFileName(language)}</value>\n    <comment>Kept short.</comment>", Now(language).ReplaceLineEndings("\n")));
        Assert.Contains("resources.ApplyResources(Tally, \"Tally\");", Now(designer));
        window.Close();

        string Now(string path) => window.EditorArea.TextOf(path)?.ToString() ?? File.ReadAllText(path);

        void Chosen(string field)
        {
            DesignedBox box = Component(pane, field);
            Ui.Click(pane.Frame, new Point(box.X + 2, box.Y + 2));
            Ui.WaitFor(() => pane.Chosen?.Field == field, () => $"{field} to be chosen, not {pane.Chosen?.Field ?? "nothing"}");
        }
    }

    /// <summary>A component's (Name) typed in the Properties window, over the one it has.</summary>
    private static void Named(MainWindow window, string from, string name)
    {
        FormProperties properties = window.FormProperties ?? throw new Xunit.Sdk.XunitException("The Properties window shows no properties of the chosen component");
        Ui.WaitFor(() => properties.Rows.Any(r => r.Naming && r.Property!.Text == from), () => $"{from}'s (Name) to be listed, not \"{properties.Said}\"");
        properties.Choose("Name");
        Keyed(properties.GetVisualDescendants().OfType<ListBox>().First(), properties.Chosen!);
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => properties.Typing is { IsFocused: true }, $"Enter to open {from}'s (Name) to type");
        window.KeyTextInput(name);
        Ui.Press(window, "ENTER");
    }

    private void A_form_given_a_font_is_refused_nothing_for_a_line_that_failed_before()
    {
        string file = app.PathOf("MainForm.Designer.cs");
        const string Scaled = "        AutoScaleDimensions = new SizeF(7F, 15F);\n";
        string was = File.ReadAllText(file).ReplaceLineEndings("\n");
        Assert.Contains(Scaled, was);
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        // A list has no such row; the line giving the font comes right behind the one that fails.
        File.WriteAllText(file, was.Replace(Scaled, Scaled + "        List.SelectedIndex = 99;\n        Font = new Font(\"Segoe UI\", 9F);\n", StringComparison.Ordinal));
        Ui.WaitFor(() => pane.Design.Notes.Count > 0, "the line that fails to be told of");
        window.ShowToolWindow(ToolWindowIds.Structure);
        Given(window, pane, string.Empty, "Font", "Segoe UI, 12pt");
        Ui.WaitFor(() => (window.EditorArea.TextOf(file)?.ToString() ?? File.ReadAllText(file)).Contains("        Font = new Font(\"Segoe UI\", 12F);", StringComparison.Ordinal),
            () => $"the font to be written, where the status bar says \"{window.Status}\"");
        window.Close();
    }

    private void A_toolbox_item_added_by_enter_is_written_where_the_designer_writes_it_and_undo_takes_it_back()
    {
        string file = app.PathOf("MainForm.Designer.cs");
        string before = File.ReadAllText(file);
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        window.ShowToolWindow(ToolWindowIds.Toolbox);
        ToolboxView tools = window.ToolboxWindow;
        Ui.WaitFor(() => tools.Rows.Any(r => r.Entry?.Name == "Button"), () => $"the Toolbox to list a Button, not \"{tools.Said}\"");
        Assert.Contains(tools.Rows, r => r.Entry is null && r.Group == "Containers");
        // The Toolbox's headings are Passenger's words, said in the pseudo-locale as every other, a project's name apart.
        PseudoEnglish english = new();
        english.Name("FormsTreeApp");
        UiLanguage.Put(UiLanguage.Of(UiLanguage.PseudoTag, LanguageSetting.Carried)!);
        try
        {
            string[] headings = [.. tools.Rows.Where(r => r.Entry is null).Select(r => r.Heading.Shown).Where(h => english.English(h).Length > 0)];
            Assert.True(headings.Length == 0, $"The Toolbox's group headings read in English in the pseudo-locale: {string.Join(" | ", headings)}");
        }
        finally
        {
            UiLanguage.Put(UiLanguage.English);
        }
        // Windows Forms' kinds it describes none of its own of are bases and parts, which the Toolbox leaves out.
        Assert.DoesNotContain(tools.Rows, r => r.Entry?.Name is "UserControl" or "Control" or "DataGridViewTextBoxEditingControl" or "ToolStripPanel");
        // A filter opens a closed group holding its matches, closed again once the filter is cleared.
        ToolboxRow Common() => tools.Rows.First(r => r.Entry is null && r.Group == "Common Controls");
        tools.Toggle(Common());
        Assert.True(!Common().IsExpanded && tools.Rows.All(r => r.Entry?.Name != "Button"), "Common Controls did not close at its chevron");
        tools.Filter = "menustrip";
        Ui.Settle();
        Assert.Equal("MenuStrip", tools.Rows.First(r => r.Entry is not null).Entry!.Name);
        tools.Filter = "date";
        Ui.Settle();
        Assert.True(tools.Rows.Any(r => r.Entry?.Name == "DateTimePicker"), $"A filter over a closed group lists none of its matches: {string.Join(", ", tools.Rows.Select(r => r.Entry?.Name ?? r.Group))}");
        tools.Filter = string.Empty;
        Ui.Settle();
        Assert.True(!Common().IsExpanded && tools.Rows.All(r => r.Entry?.Name != "Button"), "The group the filter opened stayed open once the filter was cleared");
        tools.Choose("Button");
        TreeList list = tools.GetVisualDescendants().OfType<TreeList>().Single();
        Ui.Settle();
        Assert.True(list.ContainerFromItem(tools.Rows.First(r => r.Entry?.Name == "Button"))?.Focus() == true, "The Toolbox's Button row could not take the keys");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("button1", StringComparison.Ordinal), () => $"the Button to be written into the designer file, where the status bar says {window.Status}");
        string added = File.ReadAllText(file);
        Assert.Contains("        List = new ListBox();\n        button1 = new Button();\n", added.ReplaceLineEndings("\n"));
        Assert.Contains("        List.TabIndex = 6;\n        // \n        // button1\n        // \n        button1.Location = ", added.ReplaceLineEndings("\n"));
        Assert.Contains("        button1.Name = \"button1\";\n        button1.Size = new Size(75, 23);\n        button1.TabIndex = 7;\n        button1.Text = \"button1\";\n        button1.UseVisualStyleBackColor = true;\n        // \n        // MainForm\n",
            added.ReplaceLineEndings("\n"));
        Assert.Contains("        ClientSize = new Size(480, 280);\n        Controls.Add(button1);\n        Controls.Add(List);\n", added.ReplaceLineEndings("\n"));
        Assert.Contains("    private ListBox List;\n    private Button button1;\n", added.ReplaceLineEndings("\n"));
        Ui.WaitFor(() => pane.Chosen?.Field == "button1", () => $"the new button to be chosen in the design, not {pane.Chosen?.Field ?? "nothing"}");
        pane.Focus();
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => File.ReadAllText(file) == before, () => $"Undo to take the Button back out of the designer file, where the status bar says {window.Status}");
        Ui.WaitFor(() => pane.Design.Components.All(c => c.Field != "button1"), "the design to draw the form without the Button again");
        window.Close();
    }

    private void The_arrows_move_and_size_the_chosen_control_a_unit_a_line_and_delete_takes_it_with_its_lines()
    {
        string file = app.PathOf("MainForm.Designer.cs");
        string before = File.ReadAllText(file);
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        DesignedBox count = Component(pane, "Count");
        Ui.Click(pane.Frame, new Point(count.X + (count.Width / 2), count.Y + (count.Height / 2)));
        Ui.Press(window, "RIGHT");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("Count.Location = new Point(13, 36);", StringComparison.Ordinal), () => $"Right to move Count a unit, where the status bar says {window.Status}");
        Assert.Equal(before.Replace("Count.Location = new Point(12, 36);", "Count.Location = new Point(13, 36);", StringComparison.Ordinal), File.ReadAllText(file));
        Ui.WaitFor(() => Component(pane, "Count").X == count.X + 1, "the design to draw Count a unit to the right");
        Ui.Press(window, "shift DOWN");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("Count.Size = new Size(100, 31);", StringComparison.Ordinal), () => $"Shift+Down to make Count a unit taller, where the status bar says {window.Status}");
        Ui.WaitFor(() => Component(pane, "Count").Height == count.Height + 1, "the design to draw Count a unit taller");
        Ui.Press(window, "DELETE");
        Ui.WaitFor(() => !System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(file), @"\bCount\b"), () => $"Delete to take Count's every line out, its field and section too, where the status bar says {window.Status}");
        Assert.Contains("        // \n        // Counter\n", File.ReadAllText(file).ReplaceLineEndings("\n"));
        Ui.WaitFor(() => pane.Design.Components.All(c => c.Field != "Count"), "the design to draw the form without Count");
        for (int i = 0; i < 3; i++)
        {
            Ui.Run(window, EditorActions.Undo);
            Ui.Settle();
        }
        Ui.WaitFor(() => File.ReadAllText(file) == before, () => $"three Undos to put Count back as it was, where the status bar says {window.Status}");
        window.Close();
    }

    /// <summary>Each press is a step and a step of Undo, in the order pressed; a key held down stops as it is let go; Undo
    /// pressed at once takes back the last; and where one can't be made, those waiting after it aren't.</summary>
    private void Keys_pressed_quickly_in_a_design_are_each_made_in_turn_from_what_the_one_before_left()
    {
        string file = app.PathOf("MainForm.Designer.cs");
        string before = File.ReadAllText(file);
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        DesignedBox count = Component(pane, "Count");
        Ui.Click(pane.Frame, new Point(count.X + (count.Width / 2), count.Y + (count.Height / 2)));
        foreach (string key in (string[])["RIGHT", "RIGHT", "RIGHT", "DOWN", "shift DOWN", "shift DOWN"])
        {
            Ui.Press(window, key, settle: false);
        }
        Assert.True(pane.Design.Editing, "Six keys were made before the last was pressed, so nothing waited");
        Made("Location = new Point(15, 37)", "Size = new Size(100, 32)");
        foreach (string left in (string[])["100, 31", "100, 30", "15, 36", "14, 36", "13, 36", "12, 36"])
        {
            Ui.Run(window, EditorActions.Undo);
            Made($"({left})");
        }
        Assert.Equal(before, File.ReadAllText(file));
        Ui.WaitFor(() => Component(pane, "Count").X == count.X, "the design to draw Count where it was");

        Ui.HoldKey(window, "RIGHT", 20);
        Made("Location = new Point(32, 36)");
        Ui.Press(window, "DOWN", settle: false);
        Ui.Press(window, "DOWN", settle: false);
        Ui.Run(window, EditorActions.Undo);
        Made("Location = new Point(32, 37)");

        // The first is refused as it is written: those after it are neither written nor said.
        int written = 0;
        DesignEdit down = new(DesignEditKinds.Move) { Components = ["Count"], Y = 1 };
        Task<DesignEdited>[] asked = [.. Enumerable.Range(0, 3).Select(_ => pane.Design.EditAsync(down, FormWords.TheForm, (_, _) =>
        {
            written++;
            return Task.FromResult<Words?>(Refusals.DesignChangeUnwritten);
        }))];
        DesignEdited[] came = Ui.Await(Task.WhenAll(asked), "three edits of which the first is refused");
        Assert.True(written == 1 && came is [{ Refused: not null, Passed: false }, { Passed: true, MayPass: true }, { Passed: true, MayPass: true }], $"{written} were written, and they came to {string.Join(" | ", (object[])came)}");

        Ui.Press(window, "DELETE", settle: false);
        Ui.Press(window, "DELETE", settle: false);
        Ui.WaitFor(() => !Regex.IsMatch(File.ReadAllText(file), @"\bCount\b") && !pane.Design.Editing, () => $"Delete to take Count out, where the status bar says {window.Status}");
        Assert.Contains(pane.Design.Components, c => c.Field == "Strip");
        for (int i = 0; File.ReadAllText(file) != before && i < 30; i++)
        {
            Ui.Run(window, EditorActions.Undo);
            Ui.WaitFor(() => !pane.Design.Editing, "Undo to end");
            Ui.Settle();
        }
        Assert.Equal(before, File.ReadAllText(file));
        window.Close();

        void Made(params string[] expected) => Ui.WaitFor(() => !pane.Design.Editing && File.ReadAllText(file) is var text && expected.All(e => text.Contains(e, StringComparison.Ordinal)),
            () => $"Count to have {string.Join(" and ", expected)}, where the status bar says {window.Status} and the code {string.Join(" ", File.ReadLines(file).Where(l => l.Contains("Count.", StringComparison.Ordinal)))}");
    }

    private void A_forms_code_shows_its_design_by_the_form_layout_and_view_code_and_view_designer_switch_it()
    {
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        EditorGroup group = window.EditorArea.ActiveGroup;
        Assert.Equal(PaneView.Preview, window.EditorArea.LayoutOf(PaneKind.Form).View);
        FormDesignPane pane = Drawn(window);
        Assert.Equal(XamlWords.Live.English, pane.Design.Status.English);
        DesignedBox count = Component(pane, "Count");
        Assert.True(count is { Type: "Button", Width: 100, Height: 30, Parent: "" }, $"The button is drawn as {count}");
        Assert.Contains(pane.Design.Components, c => c is { Field: "HelpItem", Type: "ToolStripMenuItem", Parent: "Strip" });
        Ui.Press(window, "F7");
        Assert.True(window.EditorArea.LayoutOf(PaneKind.Form).View == PaneView.Editor && group.Side is null, "View Code left the design shown");
        Ui.Press(window, "shift F7");
        Assert.True(window.EditorArea.LayoutOf(PaneKind.Form).View == PaneView.Preview && group.Side is FormDesignPane, "View Designer did not show the design");
        window.Close();
    }

    /// <summary>A form opened whole, from the Explorer or Go to File, shows its design with the Toolbox, whatever the layout
    /// stood at, and its designer file its code; a line of its code gone to shows its code there. With Open Forms in the
    /// Designer off, a form opened from the Explorer shows its code.</summary>
    private void A_form_opened_whole_shows_its_design_one_opened_at_a_line_its_code_and_settings_can_open_it_as_code()
    {
        string code = PathNames.Canonical(app.PathOf("MainForm.cs"));
        MainWindow window = app.Open(null, languageServer: false);
        EditorArea area = window.EditorArea;
        try
        {
            Ui.WaitFor(() => window.ExplorerView.Tree.Rows.Any(r => r.Kind == Passenger.App.Explorer.NodeKind.Project), "the Solution view's project");
            // As View Code left it, in a window before.
            area.SetLayout(PaneKind.Form, new PaneLayout(PaneView.Editor));
            Ui.DoubleClick(Ui.Row(window.ExplorerView, ExplorerRow(window, code)));
            Drawn(window);
            Assert.True(area.LayoutOf(PaneKind.Form).View == PaneView.Preview && window.DockHost.IsShown(ToolWindowIds.Toolbox),
                $"A form opened from the Explorer showed {area.LayoutOf(PaneKind.Form).View}, the Toolbox {(window.DockHost.IsShown(ToolWindowIds.Toolbox) ? "shown" : "not shown")}, not its design with the Toolbox");
            int line = Array.FindIndex(File.ReadAllLines(code), l => l.Contains("void OnCount(", StringComparison.Ordinal));
            GoToFile(window, $"MainForm.cs:{line + 1}");
            Assert.True(area.LayoutOf(PaneKind.Form).View == PaneView.Editor && area.ActiveGroup.Side is null && area.CodeEditor.CaretPosition.Line == line,
                $"A line of the form's code gone to showed {area.LayoutOf(PaneKind.Form).View}, the caret on line {area.CodeEditor.CaretPosition.Line + 1}, not the code at line {line + 1}");
            GoToFile(window, "MainForm.cs");
            Assert.True(area.LayoutOf(PaneKind.Form).View == PaneView.Preview && area.ActiveGroup.Side is FormDesignPane, $"The form opened whole from Go to File showed {area.LayoutOf(PaneKind.Form).View}, not its design");
            string designer = PathNames.Canonical(app.PathOf("MainForm.Designer.cs"));
            Ui.DoubleClick(Ui.Row(window.ExplorerView, ExplorerRow(window, designer)));
            Ui.WaitFor(() => area.Active?.Path == designer && area.LayoutOf(PaneKind.Form).View == PaneView.Editor,
                () => $"the form's designer file opened from the Explorer to show its code, not {area.Active?.Name} as {area.LayoutOf(PaneKind.Form).View}");
            window.ApplySettings(window.Settings with { OpenFormsInDesigner = false });
            // As View Designer left it.
            area.SetLayout(PaneKind.Form, new PaneLayout(PaneView.Preview));
            Ui.DoubleClick(Ui.Row(window.ExplorerView, ExplorerRow(window, code)));
            Assert.True(area.Active?.Path == code && area.LayoutOf(PaneKind.Form).View == PaneView.Editor && area.ActiveGroup.Side is null,
                $"With Open Forms in the Designer off, the form opened from the Explorer showed {area.Active?.Name} as {area.LayoutOf(PaneKind.Form).View}, not its code");
        }
        finally
        {
            window.ApplySettings(window.Settings with { OpenFormsInDesigner = true });
            window.Close();
        }
    }

    /// <summary>A file gone to by Go to File as a person types it there: its name, with :line for a line of it.</summary>
    private static void GoToFile(MainWindow window, string typed)
    {
        Ui.Press(window, Ui.Shortcut(AppActions.GoToFile));
        window.KeyTextInput(typed);
        Ui.Settle();
        Ui.Press(window, "ENTER");
    }

    /// <summary>The Explorer's folders opened down to a file, as a person does to get to it, and its row.</summary>
    private static Passenger.App.Explorer.ExplorerNode ExplorerRow(MainWindow window, string path)
    {
        window.ExplorerView.Reveal(path);
        Ui.Settle();
        return window.ExplorerView.Tree.Rows.FirstOrDefault(r => r.Path is { } shown && PathNames.Same(shown, path))
            ?? throw new Xunit.Sdk.XunitException($"The Explorer does not show {path}: [{string.Join(", ", window.ExplorerView.Tree.Rows.Select(r => r.Name))}]");
    }

    private void A_design_brings_its_toolbox_and_properties_beside_it_lists_the_chosen_controls_properties_whole_at_the_least_size_and_keeps_it_chosen_as_structure_opens()
    {
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        Passenger.App.Docking.DockHost dock = window.DockHost;
        Assert.True(dock.IsShown(ToolWindowIds.Toolbox) && dock.IsShown(ToolWindowIds.Properties),
            $"The form's design showed without its Toolbox and Properties beside it: {string.Join(", ", dock.Windows.Where(w => w.IsShown).Select(w => w.Id))} shown");
        // They came by themselves, so they go with the last design, stay as another file shows beside it, and come with the next (#3686).
        window.OpenFile(app.PathOf("Program.cs"));
        Ui.Settle();
        Assert.True(dock.IsShown(ToolWindowIds.Toolbox) && dock.IsShown(ToolWindowIds.Properties), "Another file shown took the Toolbox or Properties away, the form's design open still");
        Assert.True(window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, window.EditorArea.Find(app.PathOf("MainForm.cs"))!), "The form's tab did not close");
        Ui.Settle();
        Assert.True(!dock.IsShown(ToolWindowIds.Toolbox) && !dock.IsShown(ToolWindowIds.Properties), "With no design open the Toolbox or Properties, which came by themselves, stay");
        window.OpenFile(app.PathOf("MainForm.cs"));
        pane = Drawn(window);
        Assert.True(dock.IsShown(ToolWindowIds.Toolbox) && dock.IsShown(ToolWindowIds.Properties), "The form's design opened again came without its Toolbox and Properties");
        DesignedBox count = Component(pane, "Count");
        Ui.Click(pane.Frame, new Point(count.X + (count.Width / 2), count.Y + (count.Height / 2)));
        FormProperties properties = window.FormProperties ?? throw new Xunit.Sdk.XunitException("The Properties window shows no properties of the chosen component");
        Ui.WaitFor(() => window.PropertiesWindow.Shown == properties && properties.Rows.Any(r => r.Property is { Name: "Text", Text: "Count" }),
            () => $"Count's properties to be listed in the Properties window, not \"{properties.Said ?? window.PropertiesWindow.Said}\"");
        Assert.True(window.Perform(AppActions.ShowStructure), "Structure did not open");
        Ui.WaitFor(() => window.StructureView.Rows.Any(r => r.Name == "Count"), "the Structure window to outline the form's components");
        Assert.True(pane.Chosen?.Field == "Count" && window.StructureView.Selected?.Name == "Count",
            $"Structure opened chose {window.StructureView.Selected?.Name ?? "no row"}, the design {pane.Chosen?.Field ?? "nothing"}, where Count was chosen");
        Assert.True(dock.IsShown(ToolWindowIds.Properties) && properties.Rows.Any(r => r.Property is { Name: "Text", Text: "Count" }), "Count's properties left the Properties window as Structure opened");
        // The Toolbox, behind Structure in its place, is brought back from the design's own header.
        Ui.Click(pane.GetLogicalDescendants().OfType<Button>().Single(b => ActionTips.ActionOf(b) == AppActions.ShowToolbox));
        Assert.True(dock.IsShown(ToolWindowIds.Toolbox) && pane.Chosen?.Field == "Count", $"The design's Toolbox button showed it {(dock.IsShown(ToolWindowIds.Toolbox) ? "" : "not ")}and left {pane.Chosen?.Field ?? "nothing"} chosen");
        // At the window's least size the design keeps what room the sides give down to their least; every property name stands whole.
        window.Width = MainWindow.SmallestWidth;
        window.Height = MainWindow.SmallestHeight;
        Ui.Settle();
        ColumnDefinition left = dock.ColumnDefinitions[1];
        ColumnDefinition right = dock.ColumnDefinitions[5];
        Assert.True(pane.Needs > 0 && (pane.Bounds.Width >= pane.Needs - 1 || (left.ActualWidth <= left.MinWidth + 1 && right.ActualWidth <= right.MinWidth + 1)),
            $"At the window's least size the design is {pane.Bounds.Width:0} px across, where its form needs {pane.Needs:0}, the side windows {left.ActualWidth:0} and "
                + $"{right.ActualWidth:0} px across where they could give way to {left.MinWidth:0} and {right.MinWidth:0}");
        ListBox rows = properties.GetVisualDescendants().OfType<ListBox>().First();
        TextBlock[] names = [.. rows.GetVisualDescendants().OfType<Passenger.App.LiveTree.PropertyRow>().Where(r => r.IsEffectivelyVisible).Select(r => r.Label)];
        Assert.True(names.Length > 4, $"The Properties window shows {names.Length} rows at the window's least size");
        Assert.All(names, name => Assert.False(name.TextLayout.TextLines.Any(l => l.HasCollapsed), $"{name.Text} is cut short at the window's least size, {name.Bounds.Width} across"));
        window.Close();
    }

    /// <summary>What a view's empty state says in the place of what it shows none of.</summary>
    private static string? Said(Control view) => view.GetVisualDescendants().OfType<EmptyState>().Single(e => e.IsEffectivelyVisible).Text;

    private void A_hand_edit_of_the_designer_code_is_drawn_and_what_it_cannot_draw_is_said_at_its_line()
    {
        List<int> designers = [];
        void OnStarted(object? sender, ChildStart start)
        {
            if (start.Command.Contains("Passenger.WinFormsDesigner", StringComparison.Ordinal))
            {
                lock (designers)
                {
                    designers.Add(start.ProcessId);
                }
            }
        }
        int[] Designers()
        {
            lock (designers)
            {
                return [.. designers];
            }
        }
        ChildProcesses.Started += OnStarted;
        try
        {
            A_hand_edit_is_drawn_said_at_its_line_and_drawn_again_by_a_new_designer_once_its_designer_ends(Designers);
        }
        finally
        {
            ChildProcesses.Started -= OnStarted;
        }
    }

    /// <summary>A hand edit drawn by the time the window settles, the designer's answer holding its waits as a XAML previewer's
    /// does; what it cannot make of a statement said at its line, in the person's language; and a designer that ends by itself
    /// (a crash, here killed) let go of, the pane saying how and passenger.log keeping it as a previewer's end, the next edit
    /// starting another, which draws it.</summary>
    private void A_hand_edit_is_drawn_said_at_its_line_and_drawn_again_by_a_new_designer_once_its_designer_ends(Func<int[]> designers)
    {
        MainWindow window = app.Open(app.PathOf("MainForm.Designer.cs"), languageServer: false);
        Ui.Click(Ui.Layout(window.EditorArea.ActiveGroup, AppActions.FormCodeAndDesign));
        FormDesignPane pane = Drawn(window);
        CodeEditor editor = window.EditorArea.CodeEditor;
        Replace(editor, "Count.Location = new Point(12, 36);", "Count.Location = new Point(40, 36);");
        Ui.Settle();
        Assert.True(Component(pane, "Count").X == 40,
            $"Once the window settled after the edit the design drew the button at {Component(pane, "Count").X}, not 40 where the code now puts it: a screenshot then shows the design before the edit");
        Replace(editor, "Count.Name = \"Count\";", "Count.Name = \"Count\";\n        Count.Nonsense = 3;");
        int line = Array.FindIndex(editor.Document.Snapshot.ToString().Split('\n'), l => l.Contains("Count.Nonsense", StringComparison.Ordinal)) + 1;
        Ui.WaitFor(() => pane.Design.Notes.Any(n => n.English.StartsWith($"Line {line}: ", StringComparison.Ordinal) && n.English.Contains("Nonsense", StringComparison.Ordinal)),
            $"the design to say at line {line} that a button has no Nonsense, not \"{string.Join(" | ", pane.Design.Notes)}\"", TimeSpan.FromSeconds(30));
        Assert.Equal(40, Component(pane, "Count").X);
        // The designer's own words are said in the person's language: in the pseudo-locale, none but the names reads as English.
        PseudoEnglish english = new();
        foreach (string name in (string[])["Button", "Nonsense"])
        {
            english.Name(name);
        }
        UiLanguage.Put(UiLanguage.Of(UiLanguage.PseudoTag, LanguageSetting.Carried)!);
        try
        {
            Ui.Settle();
            string[] read = [.. pane.Design.Notes.Select(n => n.Shown).Where(n => english.English(n).Length > 0)];
            Assert.True(read.Length == 0, $"The design's notes read in English in the pseudo-locale, said as the designer wrote them: {string.Join(" | ", read)}");
        }
        finally
        {
            UiLanguage.Put(UiLanguage.English);
        }

        int[] started = designers();
        Assert.True(started.Length > 0, "No designer was heard starting for the form drawn");
        OwnProcess.Of(started[^1]).Kill(alone: true);
        Ui.WaitFor(() => pane.Design.Status.English.StartsWith("The designer ended with ", StringComparison.Ordinal), () => $"the pane saying the designer ended, not \"{pane.Design.Status}\"");
        Assert.False(pane.Design.Running, "The design kept the designer that ended as its own");
        IdeErrors.Flush();
        string? logged = Ui.Shared(IdeErrors.LogPath).Split('\n').LastOrDefault(l => l.Contains("The Windows Forms designer of MainForm.cs ended with ", StringComparison.Ordinal));
        Assert.True(logged is not null, "passenger.log has nothing of the designer's end, as it has of a XAML previewer's");
        Replace(editor, "Count.Location = new Point(40, 36);", "Count.Location = new Point(52, 36);");
        Ui.WaitFor(() => designers().Length > started.Length, () => $"a new designer started by the edit after the last ended (the pane says \"{pane.Design.Status}\")", TimeSpan.FromSeconds(30));
        Ui.WaitFor(() => pane.Design.Frame is not null && Component(pane, "Count").X == 52, () => $"the new designer to draw the button where the edit put it (the pane says \"{pane.Design.Status}\")", TimeSpan.FromMinutes(2));
        Assert.True(pane.Design.Running, $"The new designer is not running: the pane says \"{pane.Design.Status}\"");
        window.Close();
    }

    private void A_click_chooses_the_component_under_it_and_tab_and_escape_go_from_one_to_another()
    {
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        DesignedBox count = Component(pane, "Count");
        Ui.Click(pane.Frame, new Point(count.X + (count.Width / 2), count.Y + (count.Height / 2)));
        Assert.Equal("Count", pane.Chosen?.Field);
        Assert.True(pane.IsKeyboardFocusWithin, "A click on the design left the keys elsewhere");
        DesignedBox inside = Component(pane, "Inside");
        Ui.Click(pane.Frame, new Point(inside.X + 2, inside.Y + 2));
        Assert.Equal("Inside", pane.Chosen?.Field);
        Ui.Press(window, "ESCAPE");
        Assert.Equal("Bold", pane.Chosen?.Field);
        Ui.Press(window, "TAB");
        Assert.Equal("Inside", pane.Chosen?.Field);
        window.Close();
    }

    /// <summary>A list given the keys with its row chosen, scrolled into view, as a click on it leaves them.</summary>
    private static void Keyed(ListBox list, object row)
    {
        Assert.Same(row, list.SelectedItem);
        Assert.True(ListKeys.Hold(list), $"The row of {row} could not take the keys ({(list.IsEffectivelyVisible ? $"its list shown at {list.Bounds}" : "its list not shown")})");
        Ui.Settle();
    }

    /// <summary>The design shown beside or in place of the active file, once the designer has drawn it.</summary>
    internal static FormDesignPane Drawn(MainWindow window)
    {
        // A file just opened shows its design only once the window has read it as a form's, the one shown before it until then.
        Ui.WaitFor(() => window.EditorArea.Active is { } shown && window.DesignPaneOf(shown) is { } own && window.EditorArea.ActiveGroup.Side == own,
            () => $"the form's design beside {window.EditorArea.Active?.Name}, not {window.EditorArea.ActiveGroup.Side?.GetType().Name ?? "nothing"}");
        FormDesignPane pane = (FormDesignPane)window.EditorArea.ActiveGroup.Side!;
        Ui.WaitFor(() => pane.Design.Frame is not null, () => $"the designer to draw the form, not \"{pane.Design.Status}\" ({string.Join(" | ", pane.Design.Notes)})", TimeSpan.FromMinutes(2));
        Assert.True(pane.Design.Notes.Count == 0, $"The designer did not draw all of the form: {string.Join(" | ", pane.Design.Notes)}");
        return pane;
    }

    internal static DesignedBox Component(FormDesignPane pane, string field) =>
        pane.Design.Components.FirstOrDefault(c => c.Field == field) ?? throw new Xunit.Sdk.XunitException($"The design has no {field}: {string.Join(", ", pane.Design.Components.Select(c => c.Field))}");

    /// <summary>FormsTreeApp, written into the class's folder and restored.</summary>
    public sealed class Forms : SharedProject
    {
        public Forms()
            : base("winformsdesigner-")
        {
            foreach (string file in Directory.GetFiles(Debuggees.Source("FormsTreeApp")))
            {
                File.Copy(file, PathOf(Path.GetFileName(file)));
            }
            WpfApp.Project(Folder, "FormsTreeApp", forms: true);
        }

        public override async ValueTask InitializeAsync() => await PrepareAsync(restore: true);
    }
}
