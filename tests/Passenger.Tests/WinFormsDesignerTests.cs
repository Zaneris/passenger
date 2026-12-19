using System.Xml.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Editors;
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
/// file and its designer file show its design by the form layout, drawn on Windows by Windows Forms itself from the
/// designer code as it is typed, and elsewhere by its stand-ins, close to Windows' drawing; its edits (the Toolbox, the arrows, Delete,
/// the Properties window's properties and events, (Name)) written into the code as the designer writes it, Undo taking each
/// back.</summary>
public sealed class WinFormsDesignerTests : IClassFixture<WinFormsDesignerTests.Forms>
{
    private const string OnlyOnWindows = "Windows Forms' own designer, the judge of what the model writes, runs only on Windows";

    private const string RestoredOnWindows = "The form's project is restored only where Windows Forms runs, and the language server renames only in a restored project";

    private readonly Forms app;

    public WinFormsDesignerTests(Forms app)
    {
        this.app = app;
        app.Reset();
    }

    /// <summary>A form's design: shown alone in place of its code, drawn by Windows Forms on Windows and by its stand-ins
    /// elsewhere, View Code and View Designer switching; a hand edit of its designer code drawn, what it cannot
    /// make of a statement said at the statement's line; and a component chosen by a click, then by Tab and Escape.</summary>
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
        Flow.StepApart("the structure window lists the components and a property typed or reset there is written", () => new WinFormsDesignerTests(app), t => t.The_structure_window_lists_the_components_and_a_property_typed_or_reset_there_is_written());
        Flow.StepApart("a double click goes to the default events handler and an event chosen is hooked and declared in the code", () => new WinFormsDesignerTests(app), t => t.A_double_click_goes_to_the_default_events_handler_and_an_event_chosen_is_hooked_and_declared_in_the_code());
        Flow.StepApart("a name given as (Name) renames the components field its uses its Name and its section", () => new WinFormsDesignerTests(app), t => t.A_name_given_as_Name_renames_the_components_field_its_uses_its_Name_and_its_section());
        Flow.StepApart("a hand edit of the designer code is drawn and what it cannot draw is said at its line", () => new WinFormsDesignerTests(app), t => t.A_hand_edit_of_the_designer_code_is_drawn_and_what_it_cannot_draw_is_said_at_its_line());
        Flow.StepApart("only what the code sets is bold and a values part a flag and a colour are written", () => new WinFormsDesignerTests(app), t => t.Only_what_the_code_sets_is_bold_and_a_values_part_a_flag_and_a_colour_are_written());
        Flow.StepApart("a timer from the toolbox goes to the tray and is chosen there", () => new WinFormsDesignerTests(app), t => t.A_timer_from_the_toolbox_goes_to_the_tray_and_is_chosen_there());
        Flow.StepApart("a lists items are written a line an item and a menu item is added under the help menu", () => new WinFormsDesignerTests(app), t => t.A_lists_items_are_written_a_line_an_item_and_a_menu_item_is_added_under_the_help_menu());
        Flow.StepApart("a split container from the toolbox takes a button into its second panel", () => new WinFormsDesignerTests(app), t => t.A_split_container_from_the_toolbox_takes_a_button_into_its_second_panel());
        Flow.StepApart("a tab page chosen in the outline is shown and takes a button", () => new WinFormsDesignerTests(app), t => t.A_tab_page_chosen_in_the_outline_is_shown_and_takes_a_button());
        Flow.StepApart("a picture chosen for a picture box goes into a resx made for the form and a timers place in the tray goes there too", () => new WinFormsDesignerTests(app),
            t => t.A_picture_chosen_for_a_picture_box_goes_into_a_resx_made_for_the_form_and_a_timers_place_in_the_tray_goes_there_too());
        Flow.StepApart("a grid column of each kind is written as windows forms writes it", () => new WinFormsDesignerTests(app),
            t => t.A_grid_column_of_each_kind_is_written_as_windows_forms_writes_it());
        Flow.StepApart("a picture file that cannot be read is refused naming it and a cancel leaves the picture as it was", () => new WinFormsDesignerTests(app),
            t => t.A_picture_file_that_cannot_be_read_is_refused_naming_it_and_a_cancel_leaves_the_picture_as_it_was());
        Flow.StepApart("the forms client size typed in properties is written undone and redone", () => new WinFormsDesignerTests(app),
            t => t.The_forms_client_size_typed_in_properties_is_written_undone_and_redone());
        Flow.StepApart("a control dragged near another snaps to its edge", () => new WinFormsDesignerTests(app), t => t.A_control_dragged_near_another_snaps_to_its_edge());
        Flow.StepApart("a form made localizable keeps its values in its resx and a text given in french goes to its french resx", () => new WinFormsDesignerTests(app),
            t => t.A_form_made_localizable_keeps_its_values_in_its_resx_and_a_text_given_in_french_goes_to_its_french_resx());
        Flow.StepApart("the code windows forms writes of a form is the code its design model writes", () => new WinFormsDesignerTests(app),
            t => t.The_code_windows_forms_writes_of_a_form_is_the_code_its_design_model_writes());
        Flow.StepApart("each toolbox kind the design model makes is written as windows forms writes it", () => new WinFormsDesignerTests(app),
            t => t.Each_toolbox_kind_the_design_model_makes_is_written_as_windows_forms_writes_it());
        Flow.StepApart("the stand ins answer each toolbox kind as windows forms designer does", () => new WinFormsDesignerTests(app),
            t => t.The_stand_ins_answer_each_toolbox_kind_as_windows_forms_designer_does());
        Flow.StepApart("the stand ins size autosized labels as windows forms does over seeded random labels", () => new WinFormsDesignerTests(app),
            t => t.The_stand_ins_size_autosized_labels_as_windows_forms_does_over_seeded_random_labels());
        Flow.StepApart("the stand ins size autosized check boxes and radio buttons as windows forms does over seeded random ones", () => new WinFormsDesignerTests(app),
            t => t.The_stand_ins_size_autosized_check_boxes_and_radio_buttons_as_windows_forms_does_over_seeded_random_ones());
        Flow.StepApart("the stand ins size text boxes and combo boxes by their fonts as windows forms does over seeded random ones", () => new WinFormsDesignerTests(app),
            t => t.The_stand_ins_size_text_boxes_and_combo_boxes_by_their_fonts_as_windows_forms_does_over_seeded_random_ones());
        Flow.StepApart("the stand ins lay out docked and anchored controls as windows forms does over seeded random forms", () => new WinFormsDesignerTests(app),
            t => t.The_stand_ins_lay_out_docked_and_anchored_controls_as_windows_forms_does_over_seeded_random_forms());
        Flow.StepApart("holders and layout panels take controls and laid out values tool tips and references are written as windows forms writes them",
            () => new WinFormsDesignerTests(app), t => t.Holders_and_layout_panels_take_controls_and_laid_out_values_tool_tips_and_references_are_written_as_windows_forms_writes_them());
        Flow.StepApart("a flows and tables controls dragged and a forms font and scale mode are written as windows forms writes them", () => new WinFormsDesignerTests(app),
            t => t.A_flows_and_tables_controls_dragged_and_a_forms_font_and_scale_mode_are_written_as_windows_forms_writes_them());
        Flow.StepApart("a localizable forms edits in its default language and in french are written as windows forms writes them", () => new WinFormsDesignerTests(app),
            t => t.A_localizable_forms_edits_in_its_default_language_and_in_french_are_written_as_windows_forms_writes_them());
        Flow.StepApart("values design only properties and moves into layout panels are written as windows forms writes them", () => new WinFormsDesignerTests(app),
            t => t.Values_design_only_properties_and_moves_into_layout_panels_are_written_as_windows_forms_writes_them());
        Flow.StepApart("a forms design in a folder not trusted runs no designer saying so and draws once the folder is trusted", () => new WinFormsDesignerTests(app),
            t => t.A_forms_design_in_a_folder_not_trusted_runs_no_designer_saying_so_and_draws_once_the_folder_is_trusted());
        Flow.StepApart("a form opened before its folder is drawn once the folder has opened", () => new WinFormsDesignerTests(app),
            t => t.A_form_opened_before_its_folder_is_drawn_once_the_folder_has_opened());
        Flow.StepApart("a form opened before its projects evaluation lands is drawn from its build once it lands", () => new WinFormsDesignerTests(app),
            t => t.A_form_opened_before_its_projects_evaluation_lands_is_drawn_from_its_build_once_it_lands());
        Flow.StepApart("a self contained x86 build is designed on the runtime it carries with no x86 net", () => new WinFormsDesignerTests(app),
            t => t.A_self_contained_x86_build_is_designed_on_the_runtime_it_carries_with_no_x86_net());
        Flow.StepApart("a form of a project built for x86 is drawn from its build by a 32 bit designer", () => new WinFormsDesignerTests(app),
            t => t.A_form_of_a_project_built_for_x86_is_drawn_from_its_build_by_a_32_bit_designer());
    }

    /// <summary>A form opened before its folder, as a file named beside its folder on the command line is while the window
    /// takes in the folder's kept trust, is drawn once the folder has opened: its design made again for the folder, where the
    /// one made before it ended with the window still showing it, "Starting the designer…" for good.</summary>
    private void A_form_opened_before_its_folder_is_drawn_once_the_folder_has_opened()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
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
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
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
    /// and says why in its place; Trust Folder draws it.</summary>
    private void A_forms_design_in_a_folder_not_trusted_runs_no_designer_saying_so_and_draws_once_the_folder_is_trusted()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        using IDisposable asked = WorkspaceTrust.Ask(app.Folder);
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        Ui.WaitFor(() => window.AskingTrust is { IsVisible: true }, "the trust question");
        Ui.ClickButton(window.AskingTrust!, WorkspaceTrustDialog.Untrusted);
        FormDesignPane pane = Assert.IsType<FormDesignPane>(window.EditorArea.ActiveGroup.Side);
        Assert.True(pane.Design is { Running: false, Frame: null } && pane.Design.Status.English == Refusals.Untrusted.English && Said(pane) == Refusals.Untrusted.English,
            $"The design of a folder not trusted {(pane.Design.Running ? "runs a designer" : "runs none")}, saying \"{pane.Design.Status}\" in its place, not that the folder is not trusted");
        Ui.ClickButton(window, window.Actions[AppActions.TrustFolder]!.Title.English);
        Drawn(window);
        window.Close();
    }

    /// <summary>The code Windows Forms' own serializers write of a form as drawn, read into the design's model, is written
    /// again by the model's serializer line for line, FormsTreeApp's form in .NET's designer's style and a form of every kind
    /// of control and layout panel in .NET Framework's, each designer file what Windows Forms writes of it; and a control the
    /// model moves into a panel is written as Windows Forms writes it.</summary>
    private void The_code_windows_forms_writes_of_a_form_is_the_code_its_design_model_writes()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        File.WriteAllText(app.PathOf("EveryControl.cs"), DesignedForms.EveryCode);
        File.WriteAllText(app.PathOf("EveryControl.Designer.cs"), DesignedForms.Every);
        File.WriteAllText(app.PathOf("EveryControl.resx"), DesignedForms.EveryResources);
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        List<string> unlike = [];
        foreach ((string form, string cls) in (ReadOnlySpan<(string, string)>)[("MainForm", "FormsTreeApp.MainForm"), ("EveryControl", "Shop.EveryControl")])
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
            if (!rewritten.SequenceEqual(lines) || !reread.Fields.Select(FormCode.Field).SequenceEqual(fields))
            {
                unlike.Add($"the model writes Windows Forms' own code of {form} otherwise, first at line {rewritten.Zip(lines).TakeWhile(p => p.First == p.Second).Count() + 1}");
            }
            IReadOnlyList<string> ours = new FormModel(source.Statements, source.Fields, source.Layout.Qualified).Code.Method(source.Statements) ?? [];
            if (!ours.SequenceEqual(lines) || !source.Fields.Where(f => f.Name != FormModel.Container).Select(FormCode.Field).SequenceEqual(fields))
            {
                unlike.Add($"Windows Forms writes {form} otherwise than its designer file, first at line {ours.Zip(lines).TakeWhile(p => p.First == p.Second).Count() + 1}:\n"
                    + $"{string.Join("\n", lines)}\n{string.Join("\n", fields)}");
            }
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
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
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
        Made("pictureBox1 deleted", () => Deleted("pictureBox1"));
        Made("timer1 deleted", () => Deleted("timer1"));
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

    /// <summary>Where Windows Forms does not run, its stand-ins (src/Passenger.FormStandIns) answer from its facts as carried
    /// (just winforms-data): held here, where it runs, to its own designer's answers to the same requests, the Toolbox's items,
    /// and for each kind the Toolbox makes on a blank form how it is made and what a localizable form keeps of it, and each
    /// component that making holds listed with its properties and events as the property grid lists them.</summary>
    private void The_stand_ins_answer_each_toolbox_kind_as_windows_forms_designer_does()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        using BothDesigners both = new();
        List<string> unlike = [];
        (FormDesignReply Windows, FormDesignReply StandIns) Both(FormDesignRequest request) => both.Ask(request);
        FormDesignRequest blank = Blank(DesignedForms.Blank("Blank").Designer);
        (FormDesignReply listed, FormDesignReply listedToo) = Both(blank with { Toolbox = true });
        Differs("the Toolbox's items", listed.Toolbox, listedToo.Toolbox, unlike);
        // Every kind of Windows Forms' the stand-ins carry: the Toolbox's, then those it lists none of (a base, a part).
        List<(string Name, string Type)> kinds = [.. (listed.Toolbox ?? []).Where(e => e.Type.Contains("System.Windows.Forms,", StringComparison.Ordinal)).Select(e => (e.Name, e.Type))];
        kinds.AddRange(NewestCarried().Kinds.Where(k => k.Making is not null && kinds.All(l => l.Type != k.Type)).Select(k => (k.Type.Split(',')[0].Split('.')[^1], k.Type)));
        Assert.Contains(kinds, k => k.Name == "UserControl");
        foreach ((string name, string type) in kinds)
        {
            (FormDesignReply made, FormDesignReply madeToo) = Both(blank with { Trial = true, Making = type });
            Differs($"{name} as the Toolbox makes it", made.Making, madeToo.Making, unlike);
            if (made.Making is not { } making)
            {
                continue;
            }
            FormDesignRequest holding = Blank(Holding(making));
            foreach (string field in holding.Fields.Select(f => f.Name).Prepend(string.Empty))
            {
                (FormDesignReply inspected, FormDesignReply inspectedToo) = Both(holding with { Trial = true, Inspect = field });
                bool trayed = inspected.Components?.FirstOrDefault(c => c.Field == field)?.Tray is not null;
                Differs($"{name}'s {(field.Length == 0 ? "form" : field)} properties", Unread(inspected.Properties, trayed), Unread(inspectedToo.Properties, trayed), unlike);
                Differs($"{name}'s {(field.Length == 0 ? "form" : field)} events", inspected.Events, inspectedToo.Events, unlike);
            }
            (FormDesignReply kept, FormDesignReply keptToo) = Both(blank with { Trial = true, Localizing = [type.Split(',')[0]] });
            Differs($"{name} on a localizable form", kept.Localized, keptToo.Localized, unlike);
        }
        Assert.True(unlike.Count == 0, $"{unlike.Count} answers differ:\n" + string.Join("\n\n", unlike.Take(40)));
    }

    /// <summary>Seeded random AutoSize labels (their words, mnemonics and lines, face, size and style, padding, border, mnemonic
    /// use and least size) laid out by Windows Forms and by the stand-ins: each label's size the same.</summary>
    private void The_stand_ins_size_autosized_labels_as_windows_forms_does_over_seeded_random_labels()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        SizedAlike(("System.Windows.Forms.Label", random => RandomTexted(random, bordered: true)));
    }

    /// <summary>Seeded random AutoSize check boxes and radio buttons (their words, mnemonics and lines, face, size and style,
    /// check alignment, padding, mnemonic use and least size) laid out by Windows Forms and by the stand-ins: each one's size the same.</summary>
    private void The_stand_ins_size_autosized_check_boxes_and_radio_buttons_as_windows_forms_does_over_seeded_random_ones()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        string[] aligned = ["TopLeft", "TopCenter", "TopRight", "MiddleLeft", "MiddleCenter", "MiddleRight", "BottomLeft", "BottomCenter", "BottomRight"];
        List<string> Checked(Random random) => [.. RandomTexted(random, bordered: false), $"CheckAlign = System.Drawing.ContentAlignment.{aligned[random.Next(aligned.Length)]};"];
        SizedAlike(("System.Windows.Forms.CheckBox", Checked), ("System.Windows.Forms.RadioButton", Checked));
    }

    /// <summary>Seeded random text boxes, masked text boxes, up-down boxes and combo boxes (their text, face, size and style,
    /// border, lines, AutoSize, drop-down style and written size) laid out by Windows Forms and by the stand-ins: each one's size the same.</summary>
    private void The_stand_ins_size_text_boxes_and_combo_boxes_by_their_fonts_as_windows_forms_does_over_seeded_random_ones()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        string[] borders = ["None", "FixedSingle", "Fixed3D"];
        List<string> Boxed(Random random)
        {
            List<string> settings = [.. RandomTexted(random, bordered: false).Where(l => !l.StartsWith("UseMnemonic", StringComparison.Ordinal)
                && !l.StartsWith("Padding", StringComparison.Ordinal) && !l.StartsWith("AutoSize", StringComparison.Ordinal))];
            settings.Insert(random.Next(settings.Count + 1), string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"Size = new System.Drawing.Size({random.Next(20, 200)}, {random.Next(10, 60)});"));
            settings.Add($"BorderStyle = System.Windows.Forms.BorderStyle.{borders[random.Next(borders.Length)]};");
            if (random.Next(5) == 0)
            {
                settings.Add("Multiline = true;");
            }
            if (random.Next(5) == 0)
            {
                settings.Add("AutoSize = false;");
            }
            return settings;
        }
        string[] styles = ["DropDown", "DropDownList", "Simple"];
        SizedAlike(("System.Windows.Forms.TextBox", Boxed),
            ("System.Windows.Forms.MaskedTextBox", random => [.. Boxed(random).Where(l => !l.StartsWith("Multiline", StringComparison.Ordinal))]),
            ("System.Windows.Forms.NumericUpDown", random => [.. Boxed(random).Where(l => l.StartsWith("Font", StringComparison.Ordinal)
                || l.StartsWith("Size", StringComparison.Ordinal) || l.StartsWith("BorderStyle", StringComparison.Ordinal))]),
            ("System.Windows.Forms.ComboBox", random => [.. Boxed(random).Where(l => l.StartsWith("Font", StringComparison.Ordinal) || l.StartsWith("Size", StringComparison.Ordinal)),
                $"DropDownStyle = System.Windows.Forms.ComboBoxStyle.{styles[random.Next(styles.Length)]};"]));
    }

    /// <summary>Seeded random forms of docked and anchored controls, written at random fonts and screens, laid out by the
    /// stand-ins and by Windows Forms' design surface as the form's running app lays them out at 96 DPI (the judge), on .NET 11
    /// and 8: every control's bounds and the client area. With the second anchor layout only plain forms are held, nothing in
    /// them scaled or sized by its text, an edit's trial laid out alike by the two. A difference is named with its seed and its
    /// code, shrunk to the fewest settings still unlike.</summary>
    private void The_stand_ins_lay_out_docked_and_anchored_controls_as_windows_forms_does_over_seeded_random_forms()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        string folder = TestFolders.Create("winformslayout-");
        List<string> unlike = [];
        List<int> lacking = [];
        foreach ((int major, bool second) in ((int, bool)[])[(11, false), (8, false), (11, true)])
        {
            string runtimes = Path.Combine(Dotnet.Root(), "shared", FrameworkNames.WindowsDesktop);
            if (!Directory.Exists(runtimes) || !Directory.EnumerateDirectories(runtimes, $"{major}.*").Any())
            {
                lacking.Add(major);
                continue;
            }
            using BothDesigners both = new(major, folder, second);
            string layout = $".NET {major}{(second ? " with AnchorLayoutV2" : string.Empty)}";
            const int Seeds = 200;
            int differing = 0;
            for (int seed = 1; seed <= Seeds; seed++)
            {
                List<FormPart> parts = RandomForm(new Random(seed), plain: second);
                string? Unlike() => second ? TriedUnlike(both, parts) : LaidUnlike(both, parts);
                if (Unlike() is null)
                {
                    continue;
                }
                differing++;
                foreach ((FormPart part, string setting) in parts.SelectMany(p => p.Settings.Select(l => (p, l))).Reverse().ToList())
                {
                    part.Settings.Remove(setting);
                    if (Unlike() is null)
                    {
                        part.Settings.Add(setting);
                    }
                }
                if (differing <= 5)
                {
                    unlike.Add($"{layout}, seed {seed}: {Unlike()}\n{RandomFormCode(parts, performed: !second)}");
                }
            }
            if (differing > 0)
            {
                unlike.Insert(0, $"{differing} of {Seeds} forms on {layout} are laid out {(second ? "otherwise by the stand-ins than by Windows Forms" : "otherwise than their app lays them out")}");
            }
        }
        Assert.True(unlike.Count == 0, string.Join("\n", unlike));
        Assert.SkipWhen(lacking.Count > 0, $"The forms were laid out alike, but not on .NET {string.Join(" or ", lacking.Distinct())}, whose Windows Desktop runtime {Dotnet.Root()} lacks");
    }

    /// <summary>A control of a random form: its field, its type, the control holding it (none: the form), and its settings,
    /// each one line of its code after <c>this.field.</c>, the form's own under the empty field.</summary>
    private sealed record FormPart(string Field, string Type, string? Holder, List<string> Settings);

    /// <summary>A random form: its client size, then its controls in the order the code makes them, each holder before what
    /// it holds, each holder's in its Controls' order; a <paramref name="plain"/> one with nothing to scale and no label
    /// sized by its text.</summary>
    private static List<FormPart> RandomForm(Random random, bool plain = false)
    {
        System.Globalization.CultureInfo invariant = System.Globalization.CultureInfo.InvariantCulture;
        List<FormPart> parts = [new FormPart(string.Empty, "Form", null, [string.Create(invariant, $"ClientSize = new System.Drawing.Size({random.Next(150, 600)}, {random.Next(120, 450)});")])];
        // The form written at another font's or screen's scale, which its app scales as it loads.
        string[] fonts = ["6F, 13F", "7F, 15F", "8F, 16F", "10F, 25F", "7F, 17F"];
        string[] screens = ["96F, 96F", "120F, 120F", "144F, 144F", "192F, 192F"];
        switch (plain ? -1 : random.Next(3))
        {
            case 0:
                parts[0].Settings.AddRange([$"AutoScaleDimensions = new System.Drawing.SizeF({fonts[random.Next(fonts.Length)]});", "AutoScaleMode = System.Windows.Forms.AutoScaleMode.Font;"]);
                break;
            case 1:
                parts[0].Settings.AddRange([$"AutoScaleDimensions = new System.Drawing.SizeF({screens[random.Next(screens.Length)]});", "AutoScaleMode = System.Windows.Forms.AutoScaleMode.Dpi;"]);
                break;
        }
        string[] docks = ["Top", "Bottom", "Left", "Right", "Fill"];
        string[] edges = ["Top", "Bottom", "Left", "Right"];
        string[] borders = ["None", "FixedSingle", "Fixed3D"];
        void Add(string? holder, int depth)
        {
            int count = random.Next(holder is null ? 1 : 0, holder is null ? 6 : 4);
            for (int i = 0; i < count; i++)
            {
                string[] types = depth < 2 ? ["Button", "TextBox", "Label", "ComboBox", "Panel", "GroupBox"] : ["Button", "TextBox", "Label", "ComboBox"];
                string type = types[random.Next(types.Length)];
                string field = $"{char.ToLowerInvariant(type[0])}{type[1..]}{parts.Count(p => p.Type == type) + 1}";
                List<string> settings =
                [
                    string.Create(invariant, $"Location = new System.Drawing.Point({random.Next(0, 300)}, {random.Next(0, 250)});"),
                    string.Create(invariant, $"Size = new System.Drawing.Size({random.Next(20, 260)}, {random.Next(15, 200)});"),
                ];
                // A holder docked more often, so what it holds is laid out again at another size, a control centred as often as not.
                if (random.Next(type is "Panel" or "GroupBox" ? 2 : 3) == 0)
                {
                    settings.Add($"Dock = System.Windows.Forms.DockStyle.{docks[random.Next(docks.Length)]};");
                }
                else if (random.Next(2) == 0)
                {
                    string[] anchored = random.Next(4) == 0 ? [] : [.. edges.Where(_ => random.Next(2) == 0)];
                    settings.Add($"Anchor = {(anchored.Length == 0 ? "System.Windows.Forms.AnchorStyles.None" : string.Join(" | ", anchored.Select(e => $"System.Windows.Forms.AnchorStyles.{e}")))};");
                }
                if (type == "TextBox" && random.Next(2) == 0)
                {
                    settings.Add("Multiline = true;");
                }
                if (type == "Label" && !plain && random.Next(2) == 0)
                {
                    settings.AddRange(["AutoSize = true;", $"Text = \"{field}\";"]);
                }
                if (type == "Panel" && random.Next(2) == 0)
                {
                    settings.Add($"BorderStyle = System.Windows.Forms.BorderStyle.{borders[random.Next(borders.Length)]};");
                }
                if (type is "Panel" or "GroupBox" && random.Next(3) == 0)
                {
                    settings.Add(string.Create(invariant, $"Padding = new System.Windows.Forms.Padding({random.Next(8)}, {random.Next(8)}, {random.Next(8)}, {random.Next(8)});"));
                }
                parts.Add(new FormPart(field, type, holder, settings));
                if (type is "Panel" or "GroupBox")
                {
                    Add(field, depth + 1);
                }
            }
        }
        Add(null, 0);
        return parts;
    }

    /// <summary>A random form's designer code as Windows Forms' designer writes it: its controls made, its holders' layouts
    /// suspended, each control's section (its properties and the controls it adds in its Controls' order, by name), the
    /// form's own, then the layouts resumed, each holder of an AutoSize control's <paramref name="performed"/>.</summary>
    private static string RandomFormCode(IReadOnlyList<FormPart> parts, bool performed = true)
    {
        IEnumerable<FormPart> controls = parts.Where(p => p.Field.Length > 0);
        // A holder of an AutoSize control (a text box is one unless its code says not) has its layout performed, as the designer writes it.
        bool HoldsAutoSized(string holder) => performed && controls.Any(p => (p.Holder ?? string.Empty) == holder
            && (p.Settings.Contains("AutoSize = true;") || (p.Type == "TextBox" && !p.Settings.Contains("AutoSize = false;"))));
        IEnumerable<FormPart> holders = controls.Where(h => parts.Any(p => p.Holder == h.Field));
        string Section(FormPart part, string target)
        {
            IEnumerable<string> adds = parts.Where(p => p.Field.Length > 0 && p.Holder == (part.Field.Length == 0 ? null : part.Field)).Select(p => $"Controls.Add(this.{p.Field});");
            return string.Concat(part.Settings.Append(part.Field.Length == 0 ? "Name = \"Blank\";" : $"Name = \"{part.Field}\";")
                .Concat(adds).OrderBy(l => l[..l.IndexOfAny([' ', '.'])], StringComparer.Ordinal)
                .Select(l => $"            {target}.{l}\n"));
        }
        return "namespace FormsTreeApp\n{\n    partial class Blank\n    {\n        private void InitializeComponent()\n        {\n"
            + string.Concat(controls.Select(p => $"            this.{p.Field} = new System.Windows.Forms.{p.Type}();\n"))
            + string.Concat(holders.Select(h => $"            this.{h.Field}.SuspendLayout();\n")) + "            this.SuspendLayout();\n"
            + string.Concat(controls.Select(p => Section(p, $"this.{p.Field}"))) + Section(parts[0], "this")
            + string.Concat(holders.Select(h => $"            this.{h.Field}.ResumeLayout(false);\n" + (HoldsAutoSized(h.Field) ? $"            this.{h.Field}.PerformLayout();\n" : string.Empty)))
            + "            this.ResumeLayout(false);\n" + (HoldsAutoSized(string.Empty) ? "            this.PerformLayout();\n" : string.Empty) + "        }\n\n"
            + string.Concat(controls.Select(p => $"        private System.Windows.Forms.{p.Type} {p.Field};\n")) + "    }\n}\n";
    }

    /// <summary>How a random form's controls, and the form's client area, are drawn otherwise than its app lays them out at 96
    /// DPI (the judge), by the stand-ins and by Windows Forms' own design surface: the first few of each; none where alike.</summary>
    private static string? LaidUnlike(BothDesigners both, IReadOnlyList<FormPart> parts)
    {
        FormDesignRequest request = Blank(RandomFormCode(parts));
        (FormDesignReply surface, FormDesignReply stood) = both.Ask(request);
        FormDesignReply running = both.AskWindows(request with { Running = true });
        DesignBounds? ClientOf(FormDesignReply reply) => reply.Components?.FirstOrDefault(c => c.Field.Length == 0) is { } root
            ? new DesignBounds(0, 0, (int)(root.ClientWidth ?? 0), (int)(root.ClientHeight ?? 0)) : null;
        IEnumerable<string> Unlike(FormDesignReply laid, string by) => parts.Select(p => (Field: p.Field.Length == 0 ? "the form's client area" : p.Field,
                Judged: p.Field.Length == 0 ? ClientOf(running) : running.Components?.FirstOrDefault(c => c.Field == p.Field)?.Laid,
                Laid: p.Field.Length == 0 ? ClientOf(laid) : laid.Components?.FirstOrDefault(c => c.Field == p.Field)?.Laid))
            .Where(c => c.Judged is null || c.Laid is null || (c.Judged.X, c.Judged.Y, c.Judged.Width, c.Judged.Height) != (c.Laid.X, c.Laid.Y, c.Laid.Width, c.Laid.Height))
            .Take(3).Select(c => $"{c.Field}: the app {Bounds(c.Judged)}, {by} {Bounds(c.Laid)}");
        string[] differing = [.. Unlike(stood, "the stand-ins"), .. Unlike(surface, "Windows Forms' design surface")];
        return differing.Length == 0 ? null : string.Join("; ", differing);
    }

    /// <summary>How an edit's trial of a plain random form is laid out differently by the two with the second anchor layout: the
    /// first few whose bounds differ; none where alike.</summary>
    private static string? TriedUnlike(BothDesigners both, IReadOnlyList<FormPart> parts)
    {
        (FormDesignReply windows, FormDesignReply stood) = both.Ask(Blank(RandomFormCode(parts, performed: false)) with { Trial = true, AnchorLayoutV2 = true });
        string[] differing = [.. parts.Where(p => p.Field.Length > 0).Select(p => (p.Field, Theirs: windows.Components?.FirstOrDefault(c => c.Field == p.Field)?.Laid,
                Ours: stood.Components?.FirstOrDefault(c => c.Field == p.Field)?.Laid))
            .Where(c => c.Theirs is null || c.Ours is null || (c.Theirs.X, c.Theirs.Y, c.Theirs.Width, c.Theirs.Height) != (c.Ours.X, c.Ours.Y, c.Ours.Width, c.Ours.Height))
            .Select(c => $"{c.Field}: Windows Forms {Bounds(c.Theirs)}, the stand-ins {Bounds(c.Ours)}")];
        return differing.Length == 0 ? null : string.Join("; ", differing.Take(4));
    }

    private static string Bounds(DesignBounds? bounds) => bounds is null ? "none" : $"{bounds.X},{bounds.Y} {bounds.Width}x{bounds.Height}";

    /// <summary>Controls of each type, made with seeded random settings, sized alike by Windows Forms and the stand-ins;
    /// a difference named with its seed and its settings, shrunk to the fewest still unlike.</summary>
    private static void SizedAlike(params (string Type, Func<Random, List<string>> Make)[] kinds)
    {
        using BothDesigners both = new();
        const int Seeds = 300;
        List<string> unlike = [.. kinds.Select(k => Unlike(both, k.Type, k.Make, Seeds)).Where(u => u.Length > 0)];
        Assert.True(unlike.Count == 0, string.Join("\n", unlike));
    }

    /// <summary>How the controls of a type made from seeds are sized unlike Windows Forms sizes them; empty where none is.</summary>
    private static string Unlike(BothDesigners both, string type, Func<Random, List<string>> make, int seeds)
    {
        List<string> unlike = [];
        for (int seed = 1; seed <= seeds; seed++)
        {
            List<string> settings = make(new Random(seed));
            if (UnlikeSize(both, type, settings) is null)
            {
                continue;
            }
            for (int at = settings.Count - 1; at >= 0; at--)
            {
                List<string> fewer = [.. settings.Where((_, i) => i != at)];
                if (UnlikeSize(both, type, fewer) is not null)
                {
                    settings = fewer;
                }
            }
            unlike.Add($"seed {seed}: {UnlikeSize(both, type, settings)}\n  {string.Join("\n  ", settings)}");
        }
        return unlike.Count == 0 ? string.Empty : $"{unlike.Count} of {seeds} of {type} are sized otherwise than Windows Forms sizes them:\n{string.Join("\n", unlike.Take(10))}";
    }

    /// <summary>A random AutoSize control's settings of its text, each one line of its code after <c>this.control1.</c>.</summary>
    private static List<string> RandomTexted(Random random, bool bordered)
    {
        string[] words = ["label1", "Name:", "&File", "Total", "a", "Hello, World!", "AV Wa To", "fi ff", "(none)", "R&&D", "100%", "Ok?", "Wide WWW", "illicit"];
        string text = string.Join(random.Next(5) == 0 ? "\\r\\n" : " ", Enumerable.Range(0, random.Next(1, 4)).Select(_ => words[random.Next(words.Length)]));
        List<string> settings = ["AutoSize = true;", $"Text = \"{text}\";"];
        if (random.Next(2) == 0)
        {
            string[] faces = ["Segoe UI", "Tahoma", "Microsoft Sans Serif"];
            float[] points = [8F, 8.25F, 9F, 9.75F, 10F, 11F, 12F, 14F];
            string[] styles = ["Regular", "Bold", "Italic", "Bold | System.Drawing.FontStyle.Italic"];
            settings.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"Font = new System.Drawing.Font(\"{faces[random.Next(faces.Length)]}\", {points[random.Next(points.Length)]}F, System.Drawing.FontStyle.{styles[random.Next(styles.Length)]}, System.Drawing.GraphicsUnit.Point);"));
        }
        if (random.Next(3) == 0)
        {
            settings.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Padding = new System.Windows.Forms.Padding({random.Next(6)}, {random.Next(6)}, {random.Next(6)}, {random.Next(6)});"));
        }
        if (bordered && random.Next(3) == 0)
        {
            settings.Add($"BorderStyle = System.Windows.Forms.BorderStyle.{(random.Next(2) == 0 ? "FixedSingle" : "Fixed3D")};");
        }
        if (random.Next(4) == 0)
        {
            settings.Add("UseMnemonic = false;");
        }
        if (random.Next(5) == 0)
        {
            settings.Add(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"MinimumSize = new System.Drawing.Size({random.Next(80)}, {random.Next(40)});"));
        }
        return settings;
    }

    /// <summary>How the two designers size a control of a type and these settings differently; none where alike.</summary>
    private static string? UnlikeSize(BothDesigners both, string type, IReadOnlyList<string> settings)
    {
        // Its properties in the order Windows Forms' designer writes them, by name.
        IEnumerable<string> written = settings.Concat(["Location = new System.Drawing.Point(12, 12);", "Name = \"control1\";"])
            .OrderBy(l => l[..l.IndexOf(' ', StringComparison.Ordinal)], StringComparer.Ordinal);
        string code = "namespace FormsTreeApp\n{\n    partial class Blank\n    {\n        private void InitializeComponent()\n        {\n"
            + $"            this.control1 = new {type}();\n"
            + string.Concat(written.Select(l => $"            this.control1.{l}\n"))
            + $"            this.Controls.Add(this.control1);\n        }}\n\n        private {type} control1;\n    }}\n}}\n";
        (FormDesignReply windows, FormDesignReply stood) = both.Ask(Blank(code) with { Trial = true });
        DesignBounds? theirs = windows.Components?.FirstOrDefault(c => c.Field == "control1")?.Laid;
        DesignBounds? ours = stood.Components?.FirstOrDefault(c => c.Field == "control1")?.Laid;
        return theirs is not null && ours is not null && (theirs.Width, theirs.Height) == (ours.Width, ours.Height) ? null
            : $"Windows Forms {theirs?.Width}x{theirs?.Height}, the stand-ins {ours?.Width}x{ours?.Height}";
    }

    /// <summary>The facts of Windows Forms the stand-ins carry for the newest .NET, which they take where none is named.</summary>
    private static FormFacts NewestCarried()
    {
        string newest = Directory.GetFiles(Path.Combine(Debugging.Helpers.Debuggees.Root, "src", "Passenger.FormStandIns", "Facts"), "WinForms.*.json.gz")
            .MaxBy(f => int.Parse(Path.GetFileName(f).Split('.')[1], System.Globalization.CultureInfo.InvariantCulture))!;
        using FileStream packed = File.OpenRead(newest);
        using System.IO.Compression.GZipStream facts = new(packed, System.IO.Compression.CompressionMode.Decompress);
        return System.Text.Json.JsonSerializer.Deserialize(facts, FormFactsWire.Facts)!;
    }

    /// <summary>Properties as listed, but what the stand-ins do not read yet: a picture's parts, which its bytes give, and the
    /// size Windows Forms lays a strip in the tray out at; and but the fonts installed, Windows 11's own in the facts.</summary>
    private static IReadOnlyList<DesignProperty>? Unread(IReadOnlyList<DesignProperty>? listed, bool trayed) =>
        listed?.Select(p => p.Picture ? p with { Parts = null } : trayed && p.Name is "Size" or "Location" ? p with { Text = string.Empty, Parts = null }
            : p with { Choices = p.Name.EndsWith("Font.Name", StringComparison.Ordinal) ? null : p.Choices, Parts = Unread(p.Parts, trayed: false) }).ToList();

    /// <summary>A blank form's request (FormsTreeApp.Blank, a form, in a qualified file) of its designer code.</summary>
    private static FormDesignRequest Blank(string designer)
    {
        DesignerSource source = DesignerCode.Read(designer, "FormsTreeApp.Blank") ?? throw new Xunit.Sdk.XunitException($"A blank form's code was not read:\n{designer}");
        return new FormDesignRequest
        {
            Sequence = 0, Class = "FormsTreeApp.Blank", Base = "System.Windows.Forms.Form", Usings = source.Usings, Fields = source.Fields, Statements = source.Statements,
            Qualified = source.Layout.Qualified,
        };
    }

    /// <summary>A blank form's designer code holding what a making writes: its InitializeComponent's lines and its fields.</summary>
    private static string Holding(ToolboxMaking making) =>
        "namespace FormsTreeApp\n{\n    partial class Blank\n    {\n        private System.ComponentModel.IContainer components = null;\n\n        private void InitializeComponent()\n        {\n"
        + string.Concat(making.Lines.Select(l => $"            {l}\n")) + "        }\n\n" + string.Concat(making.Fields.Select(f => $"        {f}\n")) + "    }\n}\n";

    /// <summary>What two designers answered of one thing, said in <paramref name="unlike"/> where it differs, item by item.</summary>
    private static void Differs<T>(string what, IReadOnlyList<T>? windows, IReadOnlyList<T>? standIns, List<string> unlike)
    {
        string[] theirs = [.. (windows ?? []).Select(i => System.Text.Json.JsonSerializer.Serialize(i, PeerJson.Options))];
        string[] ours = [.. (standIns ?? []).Select(i => System.Text.Json.JsonSerializer.Serialize(i, PeerJson.Options))];
        if ((windows is null) != (standIns is null) || !theirs.SequenceEqual(ours))
        {
            int first = theirs.Zip(ours).TakeWhile(p => p.First == p.Second).Count();
            unlike.Add($"{what} ({theirs.Length} by Windows Forms, {ours.Length} by the stand-ins), first unlike at {first}:\n  Windows Forms: {theirs.ElementAtOrDefault(first)}\n  stand-ins:     {ours.ElementAtOrDefault(first)}");
        }
    }

    private static void Differs(string what, ToolboxMaking? windows, ToolboxMaking? standIns, List<string> unlike) =>
        Differs(what, windows is null ? null : [windows], standIns is null ? null : (IReadOnlyList<ToolboxMaking>)[standIns], unlike);

    /// <summary>Windows Forms' own designer and the stand-ins, each in a process of its own, asked the same requests in turn.</summary>
    private sealed class BothDesigners : IDisposable
    {
        private readonly Answering windows;
        private readonly Answering stood;
        private int sequence;

        /// <summary>Both designers, Windows Forms' own on the newest .NET installed, else on a major's (its runtime's
        /// configuration in a folder, its second anchor layout on where asked), the stand-ins carrying the facts of the same.</summary>
        public BothDesigners(int? major = null, string? configured = null, bool anchorLayoutV2 = false)
        {
            string standIns = Directory.GetFiles(Path.Combine(Debugging.Helpers.Debuggees.Root, "artifacts", "bin", "Passenger.FormStandIns"), "Passenger.FormStandIns.dll", SearchOption.AllDirectories)
                .FirstOrDefault() ?? throw new Xunit.Sdk.XunitException("The stand-ins are not built");
            string designer = Path.Combine(AppContext.BaseDirectory, "winformsdesigner", "Passenger.WinFormsDesigner.dll");
            windows = new(ChildProcesses.DotnetCommand(major is int on && configured is not null ? ["exec", "--runtimeconfig", RuntimeOf(on, configured, anchorLayoutV2), designer] : ["exec", designer]));
            stood = new(ChildProcesses.HelperCommand(standIns, major is int carried ? ["--windows-forms", carried.ToString(System.Globalization.CultureInfo.InvariantCulture)] : []));
        }

        /// <summary>A runtime configuration running a program on a major's newest .NET and Windows Desktop, and with Windows
        /// Forms' second anchor layout where asked, written in a folder.</summary>
        private static string RuntimeOf(int major, string folder, bool anchorLayoutV2)
        {
            string path = Path.Combine(folder, $"net{major}{(anchorLayoutV2 ? "-v2" : string.Empty)}.runtimeconfig.json");
            string version = $"{major}.0.0";
            string switched = anchorLayoutV2 ? "true" : "false";
            AtomicFile.Write(path, System.Text.Encoding.UTF8.GetBytes($$$"""
                {"runtimeOptions": {"tfm": "net{{{major}}}.0", "rollForward": "LatestPatch", "frameworks": [
                {"name": "Microsoft.NETCore.App", "version": "{{{version}}}"}, {"name": "{{{FrameworkNames.WindowsDesktop}}}", "version": "{{{version}}}"}],
                "configProperties": {"{{{WindowsFormsSwitches.AnchorLayoutV2}}}": {{{switched}}} } } }
                """));
            return path;
        }

        public (FormDesignReply Windows, FormDesignReply StandIns) Ask(FormDesignRequest request)
        {
            FormDesignRequest asked = request with { Sequence = ++sequence };
            return (windows.Ask(asked), stood.Ask(asked));
        }

        /// <summary>Windows Forms' own designer alone asked.</summary>
        public FormDesignReply AskWindows(FormDesignRequest request) => windows.Ask(request with { Sequence = ++sequence });

        public void Dispose()
        {
            windows.Dispose();
            stood.Dispose();
        }
    }

    /// <summary>A designer of Passenger's own in a process of its own, each request a JSON line, its answer to it waited for.</summary>
    private sealed class Answering : IDisposable
    {
        private readonly System.Diagnostics.Process process;
        private readonly System.Collections.Concurrent.ConcurrentDictionary<int, TaskCompletionSource<FormDesignReply>> waiting = new();

        public Answering(System.Diagnostics.ProcessStartInfo start)
        {
            start.RedirectStandardInput = true;
            start.RedirectStandardOutput = true;
            start.RedirectStandardError = true;
            process = ChildProcesses.Start(start);
            IdeErrors.Observe(ChildProcesses.Hear(process, line =>
            {
                if (line.StartsWith('{') && System.Text.Json.JsonSerializer.Deserialize(line, FormDesignWire.Reply) is { } reply)
                {
                    Of(reply.Sequence).TrySetResult(reply);
                }
            }, _ => { }));
        }

        private TaskCompletionSource<FormDesignReply> Of(int sequence) =>
            waiting.GetOrAdd(sequence, _ => new TaskCompletionSource<FormDesignReply>(TaskCreationOptions.RunContinuationsAsynchronously));

        public FormDesignReply Ask(FormDesignRequest request)
        {
            process.StandardInput.WriteLine(System.Text.Json.JsonSerializer.Serialize(request, PeerJson.Options));
            process.StandardInput.Flush();
            return Ui.Await(Of(request.Sequence).Task, $"the designer's answer to request {request.Sequence}", TimeSpan.FromMinutes(1));
        }

        public void Dispose() => ChildProcesses.Kill(process);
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
        // The judge is Windows Forms' own serializers, which run only on Windows.
        if (!OperatingSystem.IsWindows())
        {
            return;
        }
        pane.Design.AskWritten();
        Ui.WaitFor(() => pane.Design.WindowsFormsWrote is not null, () => $"the designer to write the form after {what}, not \"{pane.Design.Status}\"", TimeSpan.FromMinutes(1));
        (IReadOnlyList<string> lines, IReadOnlyList<string> fields, IReadOnlyList<DesignResourceFile> resources) = pane.Design.WindowsFormsWrote!.Value;
        DesignerSource source = DesignerCode.Read(File.ReadAllText(file), cls) ?? throw new Xunit.Sdk.XunitException($"The form after {what} was not read");
        IReadOnlyList<string> ours = new FormModel(source.Statements, source.Fields, source.Layout.Qualified).Code.Method(source.Statements) ?? [];
        if (!ours.SequenceEqual(lines) || !source.Fields.Where(f => f.Name != FormModel.Container).Select(FormCode.Field).SequenceEqual(fields))
        {
            unlike.Add($"{what}, first at line {ours.Zip(lines).TakeWhile(p => p.First == p.Second).Count() + 1}; Windows Forms writes:\n{string.Join("\n", lines)}\n{string.Join("\n", fields)}");
        }
        string stem = file[..^".Designer.cs".Length];
        foreach (string culture in resources.Select(r => r.Culture).Append(string.Empty).Distinct())
        {
            string resx = culture.Length == 0 ? $"{stem}.resx" : $"{stem}.{culture}.resx";
            if (ResxDiffers(File.Exists(resx) ? File.ReadAllText(resx) : null, resources.FirstOrDefault(r => r.Culture == culture)?.Text) is { } differs)
            {
                unlike.Add($"{what}: {Path.GetFileName(resx)} {differs}");
            }
        }
    }

    /// <summary>What a form's .resx holds otherwise than Windows Forms writes (its values, metadata and assemblies, a picture by
    /// its pixels), none of either counting as no file; null where they hold the same.</summary>
    private static string? ResxDiffers(string? ours, string? theirs)
    {
        Dictionary<(string, string), XElement> mine = Elements(ours);
        Dictionary<(string, string), XElement> written = Elements(theirs);
        foreach ((string Kind, string Name) key in mine.Keys.Union(written.Keys))
        {
            if (!mine.TryGetValue(key, out XElement? own))
            {
                return $"lacks {key.Kind} {key.Name}, which Windows Forms writes as {written[key]}";
            }
            if (!written.TryGetValue(key, out XElement? its))
            {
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
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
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
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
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

    /// <summary>A flow's control dragged before another and a table's into a free cell, then a form's font and its scale mode
    /// changed with a button, a label and a menu on it, and a panel's font with a text box in it, each written as Windows Forms'
    /// own serializers write the form, line for line.</summary>
    private void A_flows_and_tables_controls_dragged_and_a_forms_font_and_scale_mode_are_written_as_windows_forms_writes_them()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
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
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        (string designer, string code) = DesignedForms.Blank("Local");
        string file = app.PathOf("Local.Designer.cs");
        File.WriteAllText(file, designer);
        File.WriteAllText(app.PathOf("Local.cs"), code);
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
            Typed("button1", "Text", "Appuyer");
            Keyed("button1", "RIGHT");
            Keyed("button1", "shift DOWN");
            Typed("label1", "Text", "Une étiquette");
            Typed("button1", "ToolTip", "Appuyez");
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
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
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

    /// <summary>The column kinds the Properties window offers for a grid's Columns, each its type's full name, in the list's order.</summary>
    private static string[] ColumnsOffered(MainWindow window, FormDesignPane pane)
    {
        string[]? offered = null;
        Inspected(window, pane, "dataGridView1", "Columns", editor =>
        {
            offered = [.. ((ComboBox)editor).Items.Cast<string>().Select(t => t.Split(',')[0])];
        });
        return offered ?? [];
    }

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
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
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

    /// <summary>Each DataGridView column kind the Properties window offers (TextBox via ItemOf; Image, CheckBox, Button,
    /// ComboBox and Link via MakingItem; and a second TextBox for naming) is written as Windows Forms' own serializers write
    /// the form, line for line; the form reopened still holds them.</summary>
    private void A_grid_column_of_each_kind_is_written_as_windows_forms_writes_it()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        (string designer, string code) = DesignedForms.Blank("Columns");
        string file = app.PathOf("Columns.Designer.cs");
        File.WriteAllText(file, designer);
        File.WriteAllText(app.PathOf("Columns.cs"), code);
        MainWindow window = app.Open(app.PathOf("Columns.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        List<string> unlike = [];
        void Made(string what, Action edit) => Judged(window, pane, file, "FormsTreeApp.Columns", what, edit, unlike);
        pane.Choose(string.Empty);
        Made("DataGridView on the form", () => AddFromToolbox(window, "DataGridView"));
        string[] offered = ColumnsOffered(window, pane);
        string[] judged =
        [
            "System.Windows.Forms.DataGridViewButtonColumn", "System.Windows.Forms.DataGridViewCheckBoxColumn",
            "System.Windows.Forms.DataGridViewComboBoxColumn", "System.Windows.Forms.DataGridViewImageColumn",
            "System.Windows.Forms.DataGridViewLinkColumn", "System.Windows.Forms.DataGridViewTextBoxColumn",
        ];
        Assert.Equal(judged, offered);
        Made("a TextBox column", () => ItemAdded(window, pane, "dataGridView1", "Columns", "System.Windows.Forms.DataGridViewTextBoxColumn"));
        Made("an Image column", () => ItemAdded(window, pane, "dataGridView1", "Columns", "System.Windows.Forms.DataGridViewImageColumn"));
        Made("a CheckBox column", () => ItemAdded(window, pane, "dataGridView1", "Columns", "System.Windows.Forms.DataGridViewCheckBoxColumn"));
        Made("a Button column", () => ItemAdded(window, pane, "dataGridView1", "Columns", "System.Windows.Forms.DataGridViewButtonColumn"));
        Made("a ComboBox column", () => ItemAdded(window, pane, "dataGridView1", "Columns", "System.Windows.Forms.DataGridViewComboBoxColumn"));
        Made("a Link column", () => ItemAdded(window, pane, "dataGridView1", "Columns", "System.Windows.Forms.DataGridViewLinkColumn"));
        Made("a second TextBox column", () => ItemAdded(window, pane, "dataGridView1", "Columns", "System.Windows.Forms.DataGridViewTextBoxColumn"));
        string held = File.ReadAllText(file);
        window.Close();
        MainWindow again = app.Open(app.PathOf("Columns.cs"), languageServer: false);
        Drawn(again);
        Assert.Equal(held, File.ReadAllText(file));
        again.Close();
        Assert.True(unlike.Count == 0, string.Join("\n\n", unlike));
    }

    /// <summary>A picture that cannot be read is refused naming the file and why, in Passenger's words; a quiet cancel and a
    /// missing file leave the previous picture, code and .resx intact; a valid picture afterwards is kept.</summary>
    private void A_picture_file_that_cannot_be_read_is_refused_naming_it_and_a_cancel_leaves_the_picture_as_it_was()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        string file = app.PathOf("MainForm.Designer.cs");
        string resx = app.PathOf("MainForm.resx");
        File.Delete(resx);
        string good = app.PathOf("Dot.png");
        File.WriteAllBytes(good, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8DwHwAFBQIAX8jx0gAAAABJRU5ErkJggg=="));
        string bad = app.PathOf("NotAPicture.png");
        File.WriteAllText(bad, "not a picture");
        string missing = app.PathOf("Gone.png");
        File.Delete(missing);
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        AddFromToolbox(window, "PictureBox");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("pictureBox1 = new PictureBox();", StringComparison.Ordinal), () => $"the PictureBox to be written, where the status bar says {window.Status}");
        window.ShowToolWindow(ToolWindowIds.Properties);
        Ui.WaitFor(() => window.FormProperties?.EditorOf("Image") is Button, () => $"the PictureBox's Image to offer a picture to choose, not \"{window.FormProperties?.Said}\"");
        // The Image button's tip stays open under the rig's pointer, which jumps without moving, and covers the next click.
        void ChoosePicture()
        {
            window.MouseMove(new Point(1, 1));
            Ui.Settle();
            Ui.Click(window.FormProperties!.EditorOf("Image")!);
        }
        window.PickFiles = (_, _, _) => Task.FromResult<IReadOnlyList<string>>([good]);
        ChoosePicture();
        Ui.WaitFor(() => File.Exists(resx) && File.ReadAllText(file).Contains("pictureBox1.Image = (Image)resources.GetObject(\"pictureBox1.Image\");", StringComparison.Ordinal),
            () => $"the first picture to be kept, where the status bar says {window.Status}");
        string code = File.ReadAllText(file);
        string kept = File.ReadAllText(resx);
        string? status = window.Status;
        window.PickFiles = (_, _, _) => Task.FromResult<IReadOnlyList<string>>([]);
        ChoosePicture();
        Ui.Settle();
        Assert.Equal(code, File.ReadAllText(file));
        Assert.Equal(kept, File.ReadAllText(resx));
        Assert.Equal(status, window.Status);
        window.PickFiles = (_, _, _) => Task.FromResult<IReadOnlyList<string>>([missing]);
        ChoosePicture();
        string refused = Refusals.PictureFileUnread(Words.Verbatim("Gone.png"), SystemFailures.Of(new FileNotFoundException(null, missing))).Shown;
        Ui.WaitFor(() => window.Status == refused,
            () => $"a missing picture to be refused as {refused}, where the status bar says {window.Status}");
        Assert.Equal(code, File.ReadAllText(file));
        Assert.Equal(kept, File.ReadAllText(resx));
        window.PickFiles = (_, _, _) => Task.FromResult<IReadOnlyList<string>>([bad]);
        ChoosePicture();
        Ui.WaitFor(() => window.Status == Refusals.NoPictureRead(Words.Verbatim("NotAPicture.png"), Refusals.NotABitmapOrIcon).Shown,
            () => $"a file of no picture to be refused naming NotAPicture.png, where the status bar says {window.Status}");
        Assert.Equal(code, File.ReadAllText(file));
        Assert.Equal(kept, File.ReadAllText(resx));
        pane.Focus();
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => !File.Exists(resx) || !File.ReadAllText(file).Contains("pictureBox1.Image", StringComparison.Ordinal),
            () => $"Undo of the first picture to take it back, where the status bar says {window.Status}");
        pane.Focus();
        Ui.Run(window, EditorActions.Redo);
        Ui.WaitFor(() => File.Exists(resx) && File.ReadAllText(file).Contains("pictureBox1.Image = (Image)resources.GetObject(\"pictureBox1.Image\");", StringComparison.Ordinal),
            () => $"Redo to put the first picture back, where the status bar says {window.Status}");
        string other = app.PathOf("Other.png");
        // A different PNG of one blue pixel, so the .resx's bytes change.
        File.WriteAllBytes(other, Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg=="));
        string afterRedo = File.ReadAllText(resx);
        window.PickFiles = (_, _, _) => Task.FromResult<IReadOnlyList<string>>([other]);
        ChoosePicture();
        Ui.WaitFor(() => File.Exists(resx) && File.ReadAllText(resx) != afterRedo,
            () => $"a later valid picture to replace the first, where the status bar says {window.Status}");
        Assert.Contains("pictureBox1.Image = (Image)resources.GetObject(\"pictureBox1.Image\");", File.ReadAllText(file), StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>The form's ClientSize listed and typed in Properties as 640, 360: written into InitializeComponent, the design's
    /// client area following, Undo and Redo taking it back and again, a save and reopen keeping it; invalid input leaves the
    /// last valid; on a scaled form ClientSize alone is written, with no duplicate Size and no unrelated layout change.</summary>
    private void The_forms_client_size_typed_in_properties_is_written_undone_and_redone()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        (string designer, string code) = DesignedForms.Blank("Sized");
        string file = app.PathOf("Sized.Designer.cs");
        File.WriteAllText(file, designer);
        File.WriteAllText(app.PathOf("Sized.cs"), code);
        MainWindow window = app.Open(app.PathOf("Sized.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        Outlined(window, string.Empty);
        window.ShowToolWindow(ToolWindowIds.Properties);
        Ui.WaitFor(() => window.FormProperties?.Rows.Any(r => r.Name == "ClientSize") == true,
            () => $"the form's ClientSize to be listed, not [{string.Join(", ", window.FormProperties?.Rows.Select(r => r.Name) ?? [])}]");
        string before = File.ReadAllText(file);
        Type(window, window.FormProperties!, "ClientSize", "640, 360");
        Ui.WaitFor(() => File.ReadAllText(file).Contains("ClientSize = new Size(640, 360);", StringComparison.Ordinal),
            () => $"ClientSize 640, 360 to be written, where the status bar says {window.Status}");
        Assert.DoesNotContain("\n        Size = new Size(640, 360);", File.ReadAllText(file));
        Ui.WaitFor(() => pane.Design.Components.FirstOrDefault(c => c.Field.Length == 0) is { ClientWidth: 640, ClientHeight: 360 },
            () => $"the design's client area to be 640×360, not {pane.Design.Components.FirstOrDefault(c => c.Field.Length == 0)}");
        Assert.Equal("640, 360", window.FormProperties!.Rows.First(r => r.Name == "ClientSize").Property!.Text.Replace("; ", ", ", StringComparison.Ordinal));
        pane.Focus();
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => File.ReadAllText(file) == before, () => $"Undo to put ClientSize back, where the status bar says {window.Status}");
        pane.Focus();
        Ui.Run(window, EditorActions.Redo);
        Ui.WaitFor(() => File.ReadAllText(file).Contains("ClientSize = new Size(640, 360);", StringComparison.Ordinal),
            () => $"Redo to write ClientSize again, where the status bar says {window.Status}");
        string invalid = File.ReadAllText(file);
        Type(window, window.FormProperties!, "ClientSize", "no size");
        Ui.Settle();
        Assert.Equal(invalid, File.ReadAllText(file));
        window.Close();
        MainWindow again = app.Open(app.PathOf("Sized.cs"), languageServer: false);
        Drawn(again);
        Assert.Contains("ClientSize = new Size(640, 360);", File.ReadAllText(file), StringComparison.Ordinal);
        again.Close();
        (string scaledDesigner, string scaledCode) = DesignedForms.Blank("ScaledSize");
        string scaledFile = app.PathOf("ScaledSize.Designer.cs");
        File.WriteAllText(scaledFile, scaledDesigner.Replace("AutoScaleDimensions = new SizeF(7F, 15F);", "AutoScaleDimensions = new SizeF(14F, 30F);", StringComparison.Ordinal));
        File.WriteAllText(app.PathOf("ScaledSize.cs"), scaledCode);
        MainWindow scaled = app.Open(app.PathOf("ScaledSize.cs"), languageServer: false);
        FormDesignPane scaledPane = Drawn(scaled);
        string scaledBefore = File.ReadAllText(scaledFile);
        TypedIn(scaled, scaledPane, string.Empty, "ClientSize", "640, 360");
        Ui.WaitFor(() => File.ReadAllText(scaledFile).Contains("ClientSize = new Size(640, 360);", StringComparison.Ordinal),
            () => $"a scaled form's ClientSize to be written, where the status bar says {scaled.Status}");
        string scaledNow = File.ReadAllText(scaledFile);
        Assert.Equal(1, scaledNow.Split(["ClientSize = new Size(640, 360);"], StringSplitOptions.None).Length - 1);
        Assert.DoesNotContain("\n        Size = new Size(640, 360);", scaledNow);
        Assert.Equal(scaledBefore.Replace("ClientSize = new Size(400, 300);", "ClientSize = new Size(640, 360);", StringComparison.Ordinal), scaledNow);
        scaled.Close();
    }

    private void A_picture_chosen_for_a_picture_box_goes_into_a_resx_made_for_the_form_and_a_timers_place_in_the_tray_goes_there_too()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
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
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        string file = app.PathOf("MainForm.Designer.cs");
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        FormDesignPane pane = Drawn(window);
        DesignedBox bold = Component(pane, "Bold");
        Assert.True(bold.Snaps is { Count: > 0 }, "The designer gave Bold no snap lines");
        // Bold's left edge dropped 5 pixels short of Counter's, at 119 where Counter's is at 124; taken by a corner its label leaves free.
        Point from = new(bold.X + bold.Width - 20, bold.Y + bold.Height - 6);
        Assert.Equal("Bold", pane.ComponentAt(from)?.Field);
        Ui.Drag(window, pane.Frame.TranslatePoint(from, window)!.Value, pane.Frame.TranslatePoint(from + new Vector(107, 0), window)!.Value);
        Ui.WaitFor(() => File.ReadAllText(file).Contains("Bold.Location = new Point(124, ", StringComparison.Ordinal),
            () => $"Bold's left edge to snap to Counter's, not [{string.Join(" | ", File.ReadAllLines(file).Where(l => l.Contains("Bold.Location", StringComparison.Ordinal)))}], where the status bar says {window.Status}");
        window.Close();
    }

    private void A_form_made_localizable_keeps_its_values_in_its_resx_and_a_text_given_in_french_goes_to_its_french_resx()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
        string file = app.PathOf("MainForm.Designer.cs");
        string resx = app.PathOf("MainForm.resx");
        string french = app.PathOf("MainForm.fr.resx");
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
        window.Close();
    }

    private void A_tab_page_chosen_in_the_outline_is_shown_and_takes_a_button()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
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
        window.Close();
    }

    /// <summary>A Toolbox item added by Enter on its row, into the container chosen in the design.</summary>
    private static void AddFromToolbox(MainWindow window, string item)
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
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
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
        window.Close();
    }

    private void A_timer_from_the_toolbox_goes_to_the_tray_and_is_chosen_there()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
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
        properties.Choose("Text");
        Ui.ChooseFromMenu(rows, "Reset");
        Ui.WaitFor(() => !File.ReadAllText(file).Contains("Count.Text", StringComparison.Ordinal), () => $"Reset to take Count's Text line out, where the status bar says {window.Status}");
        Assert.Equal(before.Replace("        Count.Text = \"Count\";\n", string.Empty, StringComparison.Ordinal).ReplaceLineEndings("\n"), File.ReadAllText(file).ReplaceLineEndings("\n"));
        window.Close();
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
        properties.Choose("MouseEnter");
        ListBox rows = properties.GetVisualDescendants().OfType<ListBox>().First();
        Keyed(rows, properties.Chosen!);
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => properties.Typing is { IsFocused: true }, "Enter to open MouseEnter's handler to type");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => File.ReadAllText(designer).Contains("Count.MouseEnter += Count_MouseEnter;", StringComparison.Ordinal), () => $"MouseEnter's handler to be hooked, where the status bar says {window.Status}");
        Assert.Contains("        Count.Click += OnCount;\n        Count.MouseEnter += Count_MouseEnter;\n", File.ReadAllText(designer).ReplaceLineEndings("\n"));
        string handled = window.EditorArea.TextOf(code)!.ToString().ReplaceLineEndings("\n");
        Assert.True(handled.Contains("    private void Count_MouseEnter(object? sender, EventArgs e)\n    {\n\n    }\n}", StringComparison.Ordinal),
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
        Assert.SkipUnless(OperatingSystem.IsWindows(), RestoredOnWindows);
        string designer = app.PathOf("MainForm.Designer.cs");
        string code = app.PathOf("MainForm.cs");
        string wasDesigned = File.ReadAllText(designer);
        string wasCode = File.ReadAllText(code);
        MainWindow window = app.Open(code);
        FormDesignPane pane = Drawn(window);
        DesignedBox counter = Component(pane, "Counter");
        window.ShowToolWindow(ToolWindowIds.Structure);
        Ui.Click(pane.Frame, new Point(counter.X + 2, counter.Y + 2));
        FormProperties properties = window.FormProperties ?? throw new Xunit.Sdk.XunitException("The Properties window shows no properties of the chosen component");
        Ui.WaitFor(() => properties.Rows.Any(r => r.Naming && r.Property!.Text == "Counter"), () => $"Counter's (Name) to be listed, not \"{properties.Said}\"");
        properties.Choose("Name");
        ListBox rows = properties.GetVisualDescendants().OfType<ListBox>().First();
        Keyed(rows, properties.Chosen!);
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => properties.Typing is { IsFocused: true }, "Enter to open (Name) to type");
        window.KeyTextInput("Tally");
        Ui.Press(window, "ENTER");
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
        Ui.WaitFor(() => properties.Rows.Any(r => r.Naming && r.Property!.Text == "Bold"), () => $"Bold's (Name) to be listed, not \"{properties.Said}\"");
        properties.Choose("Name");
        Keyed(properties.GetVisualDescendants().OfType<ListBox>().First(), properties.Chosen!);
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => properties.Typing is { IsFocused: true }, "Enter to open Bold's (Name) to type");
        window.KeyTextInput("Flank");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => (window.EditorArea.TextOf(designer)?.ToString() ?? File.ReadAllText(designer)).Contains("Flank.Name = \"Flank\"", StringComparison.Ordinal),
            () => $"Bold to be renamed, where the status bar says {window.Status}", TimeSpan.FromMinutes(3));
        Undone("Bold");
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

    private void A_forms_code_shows_its_design_by_the_form_layout_and_view_code_and_view_designer_switch_it()
    {
        MainWindow window = app.Open(app.PathOf("MainForm.cs"), languageServer: false);
        EditorGroup group = window.EditorArea.ActiveGroup;
        Assert.Equal(PaneView.Preview, window.EditorArea.LayoutOf(PaneKind.Form).View);
        FormDesignPane pane = Drawn(window);
        // Off Windows each control is an outline with its name, as the status says, the pointer's named whole in a tip.
        Assert.Equal(OperatingSystem.IsWindows() ? XamlWords.Live.English : FormWords.LiveOutlined.English, pane.Design.Status.English);
        DesignedBox count = Component(pane, "Count");
        Assert.True(count is { Type: "Button", Width: 100, Height: 30, Parent: "" }, $"The button is drawn as {count}");
        if (!OperatingSystem.IsWindows())
        {
            Point over = pane.Frame.TranslatePoint(new Point(count.X + (count.Width / 2), count.Y + (count.Height / 2)), window)!.Value;
            window.MouseMove(over);
            Ui.Settle();
            Assert.Equal(FormWords.TrayTip(Words.Verbatim("Count"), Words.Verbatim("Button")).English, Ui.WordsOf(pane.Frame, ToolTip.TipProperty));
        }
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
        Assert.SkipUnless(OperatingSystem.IsWindows(), OnlyOnWindows);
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
        // A file just opened shows its design only once the window has read it as a form's.
        Ui.WaitFor(() => window.EditorArea.ActiveGroup.Side is FormDesignPane,
            () => $"the form's design beside {window.EditorArea.Active?.Name}, not {window.EditorArea.ActiveGroup.Side?.GetType().Name ?? "nothing"}");
        FormDesignPane pane = (FormDesignPane)window.EditorArea.ActiveGroup.Side!;
        Ui.WaitFor(() => pane.Design.Frame is not null, () => $"the designer to draw the form, not \"{pane.Design.Status}\" ({string.Join(" | ", pane.Design.Notes)})", TimeSpan.FromMinutes(2));
        Assert.True(pane.Design.Notes.Count == 0, $"The designer did not draw all of the form: {string.Join(" | ", pane.Design.Notes)}");
        return pane;
    }

    internal static DesignedBox Component(FormDesignPane pane, string field) =>
        pane.Design.Components.FirstOrDefault(c => c.Field == field) ?? throw new Xunit.Sdk.XunitException($"The design has no {field}: {string.Join(", ", pane.Design.Components.Select(c => c.Field))}");

    /// <summary>FormsTreeApp, written into the class's folder and restored where Windows Forms draws it.</summary>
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

        public override async ValueTask InitializeAsync() => await PrepareAsync(restore: OperatingSystem.IsWindows());
    }
}
