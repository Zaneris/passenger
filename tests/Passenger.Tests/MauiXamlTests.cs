using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Mobile;
using Passenger.App.Run;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Roslyn.Extension;
using Passenger.Text;
using static Passenger.Tests.XamlTests;

namespace Passenger.Tests;

/// <summary>.NET MAUI's XAML through the window, on the files of the .NET 11 MAUI template's app (which declare no
/// namespace, MAUI's implicit ones standing in) with a page of its own binding a view model through <c>x:DataType</c>,
/// a data template, OnPlatform, OnIdiom and AppThemeBinding: what completion offers, what is marked as typed and after a
/// build (MAUI's source generator's warnings), where names lead, and its pages' preview (<see cref="MauiPreviewTests"/>).
/// The app is a plain net11.0 project on MAUI's controls, which restores and builds without MAUI's workload, from the
/// package cache tests/MauiGraphs fills.</summary>
public sealed class MauiXamlTests : IClassFixture<MauiXamlTests.Gallery>
{
    private readonly Gallery app;

    public MauiXamlTests(Gallery app)
    {
        this.app = app;
        app.Reset();
    }

    /// <summary>MAUI's XAML checked and completed as its compiler and source generator read it: the template's files marked
    /// with nothing and mistakes as typed, completion of its controls, members, values and resources, the generator's
    /// warnings and errors before a build and after it, an expression nested too deep for a parser answered at once, and a
    /// C# extension property set as the generator sets it.</summary>
    [AvaloniaFact]
    public void Mauis_xaml_is_checked_and_completed_as_its_compiler_and_source_generator_read_it()
    {
        MainWindow window = app.Open(app.PathOf("MainPage.xaml"));
        try
        {
            Flow.Step("the template's files are marked with nothing, and a misspelt property, value, resource, handler and binding path are marked as typed", () =>
            {
                The_templates_files_are_marked_with_nothing_and_a_misspelt_property_value_resource_handler_and_binding_path_are_marked_as_typed(window);
                ResetShared(window);
            });
            Flow.Step("completion offers MAUI's controls, their properties, events and values, its markup extensions, resources and a compiled binding's path", () =>
            {
                Completion_offers_mauis_controls_their_properties_events_and_values_its_markup_extensions_resources_and_a_compiled_bindings_path(window);
                ResetShared(window);
            });
            Flow.Step("before any build, MAUI's source generator's error and C#'s in an expression are marked as typed", () =>
            {
                Before_any_build_mauis_source_generators_error_and_csharps_in_an_expression_are_marked_as_typed(window);
                ResetShared(window);
            });
            Flow.Step("completion in an expression nested past what a parser is given offers what its name may become", () =>
            {
                Completion_in_an_expression_nested_past_what_a_parser_is_given_offers_what_its_name_may_become(window);
                ResetShared(window);
            });
            Flow.Step("a C# extension property set on a Label is marked with nothing, offered by completion and leads to its declaration", () =>
                A_csharp_extension_property_set_on_a_label_is_marked_with_nothing_offered_by_completion_and_leads_to_its_declaration(window));
        }
        finally
        {
            window.Close();
            app.Reset();
        }
        Flow.Step("MAUI's source generator's warning is marked on its line before a build, and after it listed with its code", () =>
        {
            try
            {
                Mauis_source_generators_warning_is_marked_on_its_line_before_a_build_and_after_it_listed_with_its_code();
            }
            finally
            {
                app.Reset();
            }
        });
        Flow.Step("a C# extension property a referenced project's source generator declares is marked with nothing, offered by completion and leads to the generator's code",
            A_csharp_extension_property_a_referenced_projects_generator_declares_is_marked_with_nothing_offered_and_leads_to_the_generators_code);
    }

    /// <summary>MAUI's names lead from XAML to C# and back: Go to Declaration from the page, C# expression completion,
    /// declarations, usages and hover cards, prefixed types and attached properties, and x:Code blocks.</summary>
    [AvaloniaFact]
    public void Mauis_names_lead_from_xaml_to_csharp_and_back_with_expressions_and_x_code()
    {
        MainWindow window = app.Open(app.PathOf("MainPage.xaml"));
        try
        {
            Flow.Step("Go to Declaration from MAUI's XAML opens the code-behind, a resource's definition, a bound property, a handler and a data type", () =>
            {
                Go_to_declaration_from_maui_xaml_opens_the_code_behind_a_resources_definition_a_bound_property_a_handler_and_a_data_type(window);
                ResetShared(window);
            });
            Flow.Step("in a C# expression completion offers the data type's members and its names lead to their declarations and usages", () =>
            {
                In_a_csharp_expression_completion_offers_the_data_types_members_and_its_names_lead_to_their_declarations_and_usages(window);
                ResetShared(window);
            });
            Flow.Step("prefixed types, attached properties and char arguments read as MAUI's generator writes them, and Find Usages from C# lists expressions", () =>
            {
                Prefixed_types_attached_properties_and_char_arguments_read_as_mauis_generator_writes_them_and_find_usages_from_csharp_lists_expressions(window);
                ResetShared(window);
            });
            Flow.Step("an x:Code block's C# completes the page's members, is checked where it is written, coloured and carded as C#, leads to its declarations and finds and renames with them", () =>
            {
                An_x_code_blocks_csharp_completes_the_pages_members_is_checked_where_it_is_written_and_leads_to_its_declarations(window);
                ResetShared(window);
            });
            Flow.Step("hover in a C# expression shows the card of the element or member a name reads", () =>
                Hover_in_a_csharp_expression_shows_the_card_of_the_element_or_member_a_name_reads(window));
        }
        finally
        {
            window.Close();
            app.Reset();
        }
    }

    /// <summary>MAUI's code-behind element fields and renames across elements, view model properties, extension
    /// properties and moved C# files.</summary>
    [AvaloniaFact]
    public void Mauis_names_rename_between_xaml_code_behind_view_models_and_extension_properties()
    {
        MainWindow window = app.Open(app.PathOf("MainPage.xaml"));
        try
        {
            Flow.Step("from the code-behind an element's field goes to the element, and its usages list the element and the expressions reading it", () =>
            {
                From_the_code_behind_an_elements_field_goes_to_the_element_and_its_usages_list_the_element_and_the_expressions_reading_it(window);
                ResetShared(window);
            });
            Flow.Step("rename from an element an expression reads renames it, its reads and the code-behind's uses", () =>
            {
                Rename_from_an_element_an_expression_reads_renames_it_its_reads_and_the_code_behinds_uses(window);
                RewriteInWindow(window, ("MainPage.xaml", Gallery.MainPage), ("MainPage.xaml.cs", Gallery.MainPageCode));
            });
            Flow.Step("renaming a view model's property from its C# renames the expressions reading it", () =>
            {
                Renaming_a_view_models_property_from_its_csharp_renames_the_expressions_reading_it(window);
                RewriteInWindow(window, ("ViewModels/MainViewModel.cs", Gallery.MainViewModel), ("PeoplePage.xaml", Gallery.People));
            });
            Flow.Step("a type renamed from its constructor, or from a C# expression making one, renames the page naming it", () =>
            {
                A_type_renamed_from_its_constructor_or_an_expression_making_one_renames_the_page_naming_it(window);
                RewriteInWindow(window, ("ViewModels/MainViewModel.cs", Gallery.MainViewModel), ("PeoplePage.xaml", Gallery.People));
            });
            Flow.Step("Find Usages and Rename from a C# extension property's declaration reach the Label setting it", () =>
            {
                Find_usages_and_rename_from_a_csharp_extension_propertys_declaration_reach_the_label_setting_it(window);
                RewriteInWindow(window, ("MainPage.xaml.cs", Gallery.MainPageCode), ("MainPage.xaml", Gallery.MainPage));
            });
            Flow.Step("rename in an expression asked as a type rename moved the file it calls into waits for the server to take the file in", () =>
                Rename_in_an_expression_asked_as_a_type_rename_moved_the_file_it_calls_into_waits_for_the_server_to_take_the_file_in(window));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A MAUI page's preview, drawn from the project's last build: the caret's element outlined and a click
    /// choosing one, a misspelt property said over the frame, OnPlatform and AppThemeBinding as chosen, what an element
    /// sets itself in the XAML workspace, a dictionary's unsaved colour drawn, and a view it includes as its editor holds it.</summary>
    [AvaloniaFact]
    public void A_maui_page_previews_from_its_build_and_follows_the_caret_the_platform_theme_and_unsaved_resources_and_views()
    {
        MauiPreviewTests preview = new(app);
        MainWindow window = app.Open(app.PathOf("MainPage.xaml"), languageServer: false);
        try
        {
            Flow.Step("the template's page previews from its build, outlines the caret's element, chooses one clicked and says a misspelt property over its frame", () =>
            {
                preview.The_template_page_previews_from_its_build_outlines_the_carets_element_chooses_one_clicked_and_says_a_misspelt_property_over_its_frame(window);
                ResetPreview(window);
            });
            Flow.Step("in the XAML workspace a MAUI page shows what the caret's element sets itself in the Properties window", () =>
            {
                preview.In_the_xaml_workspace_a_maui_page_shows_what_the_carets_element_sets_itself_in_the_Properties_window(window);
                ResetPreview(window);
            });
            Flow.Step("OnPlatform and AppThemeBinding draw the platform and theme chosen, which the next page previews with", () =>
            {
                preview.OnPlatform_and_AppThemeBinding_draw_the_platform_and_theme_chosen_which_the_next_page_previews_with(window);
                ResetPreview(window);
            });
            Flow.Step("an open dictionary's unsaved colour is drawn in the page that takes it through App.xaml", () =>
            {
                preview.An_open_dictionarys_unsaved_colour_is_drawn_in_the_page_that_takes_it_through_app_xaml(window);
                ResetPreview(window);
            });
            Flow.Step("a tabbed page and a Shell show the tab pressed or holding the caret", () =>
            {
                preview.A_tabbed_page_and_a_shell_show_the_tab_pressed_or_holding_the_caret(window);
                ResetPreview(window);
            });
            Flow.Step("a view the page includes is drawn as its editor holds it, unsaved, as it is edited beside the page, and an unedited one as built", () =>
            {
                preview.A_view_the_page_includes_is_drawn_as_its_editor_holds_it_unsaved_as_it_is_edited_beside_the_page_and_an_unedited_one_as_built(window);
                ResetPreview(window);
            });
            Flow.Step("an agent is shown a page by its file, at a size asked, what is bound and blank named, and no tab opens", () => preview.An_agent_is_shown_a_page_by_its_file(window));
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A MAUI page's preview draws C# extension properties (including source-generated ones) and tolerates
    /// previewed code writing to standard output.</summary>
    [AvaloniaFact]
    public void A_maui_page_previews_extension_properties_and_handles_stdout_output()
    {
        MauiPreviewTests preview = new(app);
        Flow.Step("a C# extension property the page sets is drawn, set by the previewer through its class", () =>
        {
            try
            {
                preview.A_csharp_extension_property_the_page_sets_is_drawn_set_by_the_previewer_through_its_class();
            }
            finally
            {
                app.Reset();
            }
        });
        Flow.Step("a page whose code writes to the previewer's standard output is drawn and what it wrote is said as the previewed code's", () =>
        {
            try
            {
                preview.A_page_whose_code_writes_to_the_previewers_standard_output_is_drawn_and_what_it_wrote_is_said_as_the_previewed_codes();
            }
            finally
            {
                app.Reset();
            }
        });
        Flow.Step("a C# extension property a referenced project's source generator declares is drawn, set by the previewer through its class",
            preview.A_csharp_extension_property_a_referenced_projects_generator_declares_is_drawn_set_through_its_class);
    }

    /// <summary>A MAUI project built for Android alone: its views complete and check, iOS's namespace passed over, and its
    /// page previews from a build for no platform. Each step skips, saying why, where such a project does not restore
    /// from the package cache alone.</summary>
    [AvaloniaFact]
    public void A_maui_project_built_for_android_alone_completes_and_checks_its_views_and_previews_from_a_build_for_no_platform()
    {
        Flow.StepApart("in a project built for Android its views complete and check, and a namespace for iOS is passed over", () => new MauiXamlTests(app),
            t => t.In_a_project_built_for_a_platform_its_views_complete_and_check_and_a_namespace_for_another_is_passed_over("android", "TextView", "EditText", "ios", "UILabel"));
        Flow.StepApart("Build for XAML Preview builds a MAUI project of a platform alone for none, and its page previews from that", () => new MauiPreviewTests(app),
            t => t.Build_for_xaml_preview_builds_a_maui_project_of_a_platform_alone_for_none_and_its_page_previews_from_that());
    }

    private void The_templates_files_are_marked_with_nothing_and_a_misspelt_property_value_resource_handler_and_binding_path_are_marked_as_typed(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        Assert.True(window.XamlService.For(document)?.IsLoaded, "MainPage.xaml was not read as MAUI's XAML");
        Assert.True(document.Markers.Count == 0, $"The page, which compiles, is marked: {string.Join("; ", document.Markers.Select(m => m.Message))}");
        foreach (string other in (string[])["App.xaml", "AppShell.xaml", "PeoplePage.xaml", "Resources/Styles/Colors.xaml", "Resources/Styles/Styles.xaml"])
        {
            window.OpenFile(app.PathOf(other));
            Ui.Settle();
            OpenDocument opened = window.EditorArea.Active!;
            Assert.True(window.XamlService.For(opened)?.IsLoaded, $"{other} was not read as MAUI's XAML");
            Assert.True(opened.Markers.Count == 0, $"{other}, which compiles, is marked: {string.Join("; ", opened.Markers.Select(m => m.Message))}");
        }

        window.OpenFile(app.PathOf("MainPage.xaml"));
        Ui.Settle();
        Ui.PlaceAfter(editor, "Text=\"Click me\"");
        window.KeyTextInput(" Foregrund=\"Red\" FontAttributes=\"Bolt\"");
        Replace(editor, "{StaticResource Headline}", "{StaticResource Headlin}");
        Replace(editor, "Clicked=\"OnCounterClicked\"", "Clicked=\"OnCounterClick\"");
        Ui.WaitFor(() => document.Markers.Count == 4, "the four mistakes marked once typing paused");
        Assert.Equal("Cannot resolve property 'Foregrund' on Button", MarkerOn(editor, document, "Foregrund").Message);
        Assert.Equal("'Bolt' is not a value of FontAttributes", MarkerOn(editor, document, "Bolt").Message);
        Assert.Equal("Resource 'Headlin' is not found", MarkerOn(editor, document, "Headlin").Message);
        Assert.Equal("Cannot resolve method 'OnCounterClick' in MainPage", MarkerOn(editor, document, "OnCounterClick").Message);

        window.OpenFile(app.PathOf("PeoplePage.xaml"));
        Ui.Settle();
        editor = window.EditorArea.CodeEditor;
        OpenDocument page = window.EditorArea.Active!;
        // .NET 11's C# expressions are its source generator's to judge: one reading a static type of a global using's too.
        Replace(editor, "<Label Text=\"{Binding Age}\" />", "<Label Text=\"{Binding Age}\" />\n<Label Text=\"{$'{Name} ({Age})'}\" IsVisible=\"{Age GT 17}\" />\n"
            + "<Label Text=\"{string.Concat(Name, string.Empty)}\" FontSize=\"{OnIdiom 18, Phone=14}\" />\n<Label Text=\"{DateTime.Now.ToString()}\" />");
        Replace(editor, "Title=\"{Binding Greeting}\"", "Title=\"{Greeting}\"");
        // Type arguments by {x:Type}, an OnPlatform with no default and x:Array's bare Type, as MAUI 11.0.10 takes them.
        Replace(editor, "<CollectionView.ItemTemplate>", "<CollectionView.Margin>\n<OnPlatform x:TypeArguments=\"{x:Type Thickness}\">\n<On Platform=\"iOS\" Value=\"0,8\" />\n</OnPlatform>\n</CollectionView.Margin>\n<CollectionView.ItemTemplate>");
        Replace(editor, "<Color x:Key=\"Accent\">#512BD4</Color>", "<Color x:Key=\"Accent\">#512BD4</Color>\n<x:Array x:Key=\"Sizes\" Type=\"x:Double\">\n<x:Double>1.5</x:Double>\n</x:Array>");
        Replace(editor, "{Binding Owner.Name}", "{Binding Owner.Nam}");
        Replace(editor, "{Binding Age}", "{Binding Agee}");
        Replace(editor, "Light={StaticResource Primary}", "Light={StaticResource Primry}");
        Ui.WaitFor(() => page.Markers.Count == 3, "the three mistakes marked once typing paused");
        // MAUI's source generator binds a path its x:DataType lacks as the app runs, warning of it.
        Marker path = MarkerOn(editor, page, "Nam");
        Assert.Equal(MarkerKind.Warning, path.Kind);
        Assert.Equal("Cannot resolve property 'Nam' on Person", path.Message);
        Assert.Equal("Cannot resolve property 'Agee' on Person", MarkerOn(editor, page, "Agee").Message);
        Assert.Equal("Resource 'Primry' is not found", MarkerOn(editor, page, "Primry").Message);
        Replace(editor, "x:DataType=\"vm:Person\"", "x:DataType=\"vm:Persn\"");
        Ui.WaitFor(() => page.Markers.Any(m => m.Message == "Cannot resolve symbol 'vm:Persn'"), "a data template's x:DataType nothing resolves");
        // A data template whose type is not known has its bindings left to the compiler.
        Assert.DoesNotContain(page.Markers, m => m.Message.Contains("Agee", StringComparison.Ordinal));
    }

    private void Completion_offers_mauis_controls_their_properties_events_and_values_its_markup_extensions_resources_and_a_compiled_bindings_path(MainWindow window)
    {
        window.OpenFile(app.PathOf("MainPage.xaml"));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "Spacing=\"25\">");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("<");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Button"), "MAUI's controls offered after a tag's '<', in a file that declares no namespace");
        Assert.Contains("CollectionView", window.Assist.CompletionLabels);
        // A type converter is no element.
        Assert.DoesNotContain("ColorTypeConverter", window.Assist.CompletionLabels);
        window.KeyTextInput("Butt");
        Ui.Settle();
        Assert.Equal("Button", window.Assist.CompletionLabels.FirstOrDefault());
        Ui.Press(window, "ENTER");
        Assert.EndsWith("<Button|", CaretLine(editor), StringComparison.Ordinal);

        window.KeyTextInput(" ");
        window.KeyTextInput("C");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Clicked"), "a Button's events among its attributes");
        Assert.Contains("Command", window.Assist.CompletionLabels);
        Assert.Contains("CornerRadius", window.Assist.CompletionLabels);
        // What MAUI keeps out of sight (EditorBrowsable Never) is not offered.
        Assert.DoesNotContain("IsPlatformEnabled", window.Assist.CompletionLabels);
        Ui.Press(window, "ESCAPE");
        Ui.Press(window, "BACK_SPACE");
        window.KeyTextInput("G");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Grid.Row"), "Grid's attached properties by their owner");
        Ui.Press(window, "ESCAPE");
        Ui.Press(window, "BACK_SPACE");
        window.KeyTextInput("F");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("FontAttributes"), "a Button's bindable properties, its bases' included");
        window.KeyTextInput("ontA");
        Ui.Settle();
        Assert.Equal("FontAttributes", window.Assist.CompletionLabels.FirstOrDefault());
        Ui.Press(window, "ENTER");
        Assert.EndsWith("<Button FontAttributes=\"|\"", CaretLine(editor), StringComparison.Ordinal);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Bold"), "the enum's members offered inside the new value's quotes");
        Assert.Equal(["Bold", "Italic", "None"], window.Assist.CompletionLabels.Order());
        Ui.Press(window, "ESCAPE");

        Ui.PlaceAfter(editor, "Style=\"");
        window.KeyTextInput("{");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("StaticResource"), "the markup extensions after a value's brace");
        foreach (string extension in (string[])["DynamicResource", "Binding", "OnPlatform", "OnIdiom", "AppThemeBinding", "x:Static", "x:Type", "x:Reference"])
        {
            Assert.Contains(extension, window.Assist.CompletionLabels);
        }
        Ui.Press(window, "ESCAPE");
        Ui.PlaceAfter(editor, "{StaticResource ");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Headline"), "the styles' keys, merged in by App.xaml");
        Assert.Contains("Primary", window.Assist.CompletionLabels);
        Ui.Press(window, "ESCAPE");

        window.OpenFile(app.PathOf("PeoplePage.xaml"));
        Ui.Settle();
        editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "Title=\"{Binding ");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Greeting"), "the view model's properties, x:DataType's type's");
        Assert.Contains("Owner", window.Assist.CompletionLabels);
        Assert.Contains("Mode=", window.Assist.CompletionLabels);
        Ui.Press(window, "ESCAPE");
        Ui.PlaceAfter(editor, "{Binding Owner.");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Age"), "the path's next step's properties, Person's after Owner.");
        Assert.DoesNotContain("Greeting", window.Assist.CompletionLabels);
        Ui.Press(window, "ESCAPE");
        Ui.PlaceAfter(editor, "Spacing=\"8\">\n                        <Label Text=\"{Binding ");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Age"), "Person's properties, the data template's x:DataType's");
        Assert.DoesNotContain("People", window.Assist.CompletionLabels);
        Ui.Press(window, "ESCAPE");
        Ui.PlaceAfter(editor, "{OnPlatform ");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Android="), "OnPlatform's platforms");
        Assert.Contains("iOS=", window.Assist.CompletionLabels);
        Assert.Contains("Default=", window.Assist.CompletionLabels);
        Ui.Press(window, "ESCAPE");
        Ui.PlaceAfter(editor, "{OnIdiom ");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Tablet="), "OnIdiom's idioms");
        Ui.Press(window, "ESCAPE");
        Ui.PlaceAfter(editor, "{AppThemeBinding ");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Dark="), "AppThemeBinding's themes");
        Assert.Contains("Light=", window.Assist.CompletionLabels);
        Ui.Press(window, "ESCAPE");

        window.OpenFile(app.PathOf("Resources/Styles/Styles.xaml"));
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "<Style TargetType=\"Button\">\n        <Setter Property=\"");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("TextColor"), "the bindable properties of the style's target type");
    }

    private void Go_to_declaration_from_maui_xaml_opens_the_code_behind_a_resources_definition_a_bound_property_a_handler_and_a_data_type(MainWindow window)
    {
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "x:Class=\"MauiApp1.Main");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.Settle();
        Assert.Equal("MainPage.xaml.cs", window.EditorArea.Active?.Name);
        Assert.Contains("public partial class |MainPage", CaretLine(window.EditorArea.CodeEditor), StringComparison.Ordinal);

        window.OpenFile(app.PathOf("MainPage.xaml"));
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "{StaticResource Headl");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.Settle();
        Assert.Equal("Styles.xaml", window.EditorArea.Active?.Name);
        Assert.Contains("x:Key=\"|Headline\"", CaretLine(window.EditorArea.CodeEditor), StringComparison.Ordinal);

        window.OpenFile(app.PathOf("MainPage.xaml"));
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "Clicked=\"OnCou");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.Settle();
        Assert.Equal("MainPage.xaml.cs", window.EditorArea.Active?.Name);
        Assert.Contains("private void |OnCounterClicked(", CaretLine(window.EditorArea.CodeEditor), StringComparison.Ordinal);

        window.OpenFile(app.PathOf("PeoplePage.xaml"));
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "{Binding Gree");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.Settle();
        Assert.Equal("MainViewModel.cs", window.EditorArea.Active?.Name);
        Assert.Contains("public string |Greeting", CaretLine(window.EditorArea.CodeEditor), StringComparison.Ordinal);

        window.OpenFile(app.PathOf("PeoplePage.xaml"));
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "x:DataType=\"vm:Pers");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.Settle();
        Assert.Equal("MainViewModel.cs", window.EditorArea.Active?.Name);
        Assert.Contains("public class |Person", CaretLine(window.EditorArea.CodeEditor), StringComparison.Ordinal);
    }

    /// <summary>A data template given no x:DataType has its bindings compiled against the page's by MAUI's source
    /// generator, which Passenger's own check leaves to it: its warning of each is on the binding's line as the page opens
    /// while the language server loads, the generator run over it once loaded, before any build, and after a build listed
    /// with its code, marked once.</summary>
    private void Mauis_source_generators_warning_is_marked_on_its_line_before_a_build_and_after_it_listed_with_its_code()
    {
        // A server of the window's own, so the page is first checked as it loads: one taken up warm has loaded already.
        app.Drop();
        app.Rewrite("PeoplePage.xaml", Gallery.People.Replace("<DataTemplate x:DataType=\"vm:Person\">", "<DataTemplate>", StringComparison.Ordinal));
        MainWindow window = app.Open(app.PathOf("PeoplePage.xaml"));
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        Ui.WaitFor(() => document.Markers.Any(m => m.Code == "MAUIG2045"), () => $"the generator's warning marked before any build: {string.Join("; ", document.Markers.Select(m => m.Message))}");
        Assert.Contains(document.Markers, m => m.Message.StartsWith("MAUIG2045: Binding: Property \"Name\" not found on", StringComparison.Ordinal));
        Ui.Run(window, AppActions.Build);
        Ui.Settle();
        int line = editor.Document.Snapshot.GetLineFromOffset(editor.Document.Snapshot.ToString().IndexOf("{Binding Name}", StringComparison.Ordinal));
        Problem built = Assert.Single(window.BottomPanel.Problems.Problems, p => p.Code == "MAUIG2045" && p.Position.Line == line);
        Assert.Equal(PathNames.Canonical(app.PathOf("PeoplePage.xaml")), built.Path);
        Assert.Contains("Binding: Property \"Name\" not found on \"global::MauiApp1.ViewModels.MainViewModel\"", built.Message, StringComparison.Ordinal);
        Marker marked = Assert.Single(document.Markers, m => editor.Document.Snapshot.GetLineFromOffset(m.Range.Start) == line);
        Assert.Equal(MarkerKind.Warning, marked.Kind);
        Assert.StartsWith("MAUIG2045: Binding: Property \"Name\" not found on", marked.Message, StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>.NET 11's C# expressions are C# to completion and navigation, as the language server reads the code MAUI's
    /// source generator writes of them: where an expression's name starts, x:DataType's members beside the markup
    /// extensions the name may still become; after a step's dot, its type's members; and Go to Declaration and Find Usages
    /// from a name in one.</summary>
    private void In_a_csharp_expression_completion_offers_the_data_types_members_and_its_names_lead_to_their_declarations_and_usages(MainWindow window)
    {
        window.OpenFile(app.PathOf("PeoplePage.xaml"));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Replace(editor, "Title=\"{Binding Greeting}\"", "Title=\"\"");
        Ui.PlaceAfter(editor, "Title=\"");
        window.KeyTextInput("{");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Greeting"), () => $"x:DataType's members after a value's brace: {string.Join(", ", window.Assist.CompletionLabels.Take(30))}");
        Assert.Contains("Owner", window.Assist.CompletionLabels);
        Assert.Contains("StaticResource", window.Assist.CompletionLabels);
        Assert.DoesNotContain(window.Assist.CompletionLabels, l => l.StartsWith("__", StringComparison.Ordinal));
        Ui.Press(window, "ESCAPE");

        Replace(editor, "Title=\"{\"", "Title=\"{Owner.}\"");
        Ui.PlaceAfter(editor, "{Owner.");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Age"), () => $"Person's members after Owner's dot: {string.Join(", ", window.Assist.CompletionLabels.Take(30))}");
        Assert.Contains("Name", window.Assist.CompletionLabels);
        Assert.DoesNotContain("Greeting", window.Assist.CompletionLabels);
        window.KeyTextInput("Na");
        Ui.Settle();
        Assert.Equal("Name", window.Assist.CompletionLabels.FirstOrDefault());
        Ui.Press(window, "ENTER");
        Assert.Contains("Title=\"{Owner.Name|}\"", CaretLine(editor), StringComparison.Ordinal);

        Replace(editor, "{Owner.Name}", "{Greeting}");
        Ui.PlaceAfter(editor, "{Gree");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.Settle();
        Assert.Equal("MainViewModel.cs", window.EditorArea.Active?.Name);
        Assert.Contains("public string |Greeting", CaretLine(window.EditorArea.CodeEditor), StringComparison.Ordinal);

        window.OpenFile(app.PathOf("PeoplePage.xaml"));
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "{Gree");
        Assert.Contains("MainViewModel.cs:14 public string Greeting { get; set; } = \"Hello\";", FoundUsages(window));
    }

    /// <summary>An x:Code block's C#, which the page's compiler puts in its class, served as C# at its places in the XAML:
    /// completion offers the page's members, a member it names that is not there, a using of no namespace and a method it
    /// declares twice are marked where they are written, its names coloured and the hover card of a method it calls C#'s,
    /// Go to Declaration leads to a method the block declares, in the block, and to a field of the code-behind's, whose
    /// usages list the block's and whose rename renames it; a method the block declares renames from it, call and all.</summary>
    private void An_x_code_blocks_csharp_completes_the_pages_members_is_checked_where_it_is_written_and_leads_to_its_declarations(MainWindow window)
    {
        window.OpenFile(app.PathOf("MainPage.xaml"));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        Replace(editor, "<ContentPage x:Class=\"MauiApp1.MainPage\">\n", """
            <ContentPage x:Class="MauiApp1.MainPage">
                <x:Code><![CDATA[
                    using Nowhere.AtAll;

                    private string Shout() => CounterBtn.Text.ToUpperInvariant();

                    private int Twice() => count * 2 + Shout().Length + Missing;

                    private int Once() => 1;

                    private int Once() => 2;
                ]]></x:Code>

            """);
        string[] names = ["Missing", "Nowhere", "Once"];
        Ui.WaitFor(() => names.All(n => document.Markers.Any(m => m.Message.Contains(n, StringComparison.Ordinal))),
            () => $"C#'s errors for a name the page lacks, a using of no namespace and a method declared twice, marked in the x:Code: {string.Join("; ", document.Markers.Select(m => m.Message))}");
        string text = editor.Document.Snapshot.ToString();
        foreach (string name in names)
        {
            Marker marked = document.Markers.First(m => m.Message.Contains(name, StringComparison.Ordinal));
            Assert.True(text[marked.Range.Start..marked.Range.End] == name, $"The error for {name} is marked on \"{text[marked.Range.Start..marked.Range.End]}\", not the name it is for");
        }
        Assert.True(text.IndexOf("Once", StringComparison.Ordinal) < document.Markers.First(m => m.Message.Contains("Once", StringComparison.Ordinal)).Range.Start,
            "The method declared twice is marked at its first declaration, not its second");
        // MAUI 11.0's own generator refuses x:Code, which its later previews compile: only C#'s marks in the block are asked of.
        int block = text.IndexOf("<![CDATA[", StringComparison.Ordinal);
        int blockEnd = text.IndexOf("]]>", StringComparison.Ordinal);
        Assert.True(document.Markers.Count(m => m.Range.Start > block && m.Range.End < blockEnd) == 3,
            $"The x:Code's other code, which compiles, is marked: {string.Join("; ", document.Markers.Select(m => m.Message))}");
        Ui.WaitFor(() => GDScriptColoursTests.KindAt(editor, "Shout().Length", 5) == TokenKind.Method && GDScriptColoursTests.KindAt(editor, "count * 2", 5) == TokenKind.Field,
            () => $"the x:Code's call and field coloured as C# colours them, not {GDScriptColoursTests.KindAt(editor, "Shout().Length", 5)} and {GDScriptColoursTests.KindAt(editor, "count * 2", 5)}");
        string card = Hover(window, editor, "+ Shout()", "Shout");
        Assert.True(card.Contains("MainPage.Shout()", StringComparison.Ordinal), $"The card on the x:Code's own method is not C#'s of it: {card}");

        Ui.PlaceAfter(editor, "=> cou");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("count") && window.Assist.CompletionLabels.Contains("CounterBtn"),
            () => $"the page's members, its code-behind's and its XAML's, offered in the x:Code: {string.Join(", ", window.Assist.CompletionLabels.Take(30))}");
        Ui.Press(window, "ESCAPE");

        Ui.PlaceAfter(editor, "+ Sho");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.Settle();
        Assert.True(window.EditorArea.Active?.Name == "MainPage.xaml" && CaretLine(editor).Contains("private string |Shout()", StringComparison.Ordinal),
            $"Go to Declaration from a call of the x:Code's own method went to {window.EditorArea.Active?.Name}: {CaretLine(window.EditorArea.CodeEditor)}");
        Ui.PlaceAfter(editor, "=> cou");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.Settle();
        Assert.True(window.EditorArea.Active?.Name == "MainPage.xaml.cs" && CaretLine(window.EditorArea.CodeEditor).Contains("int |count", StringComparison.Ordinal),
            $"Go to Declaration from the code-behind's field went to {window.EditorArea.Active?.Name}: {CaretLine(window.EditorArea.CodeEditor)}");

        IReadOnlyList<string> fieldUses = FoundUsages(window);
        Assert.True(fieldUses.Any(u => u.StartsWith("MainPage.xaml:", StringComparison.Ordinal) && u.Contains("count * 2", StringComparison.Ordinal)),
            $"Find Usages of the code-behind's field does not list the x:Code's use: {string.Join("; ", fieldUses)}");
        RenameInCode(window, "int cou", "clicks");
        Ui.WaitFor(() => document.Text.Snapshot.ToString().Contains("=> clicks * 2 +", StringComparison.Ordinal),
            () => $"the x:Code's use of the code-behind's field renamed with it: {document.Text.Snapshot}");

        window.OpenFile(app.PathOf("MainPage.xaml"));
        Ui.Settle();
        RenameInCode(window, "private string Sho", "Yell");
        Ui.WaitFor(() => document.Text.Snapshot.ToString() is { } renamed && renamed.Contains("private string Yell() =>", StringComparison.Ordinal)
            && renamed.Contains("+ Yell().Length", StringComparison.Ordinal) && !renamed.Contains("Shout", StringComparison.Ordinal),
            () => $"the x:Code's own method renamed from the block where it declares and calls it: {document.Text.Snapshot}");
        Ui.PlaceAfter(editor, "private string Ye");
        IReadOnlyList<string> methodUses = FoundUsages(window);
        Assert.True(methodUses.Any(u => u.StartsWith("MainPage.xaml:", StringComparison.Ordinal) && u.Contains("+ Yell().Length", StringComparison.Ordinal)),
            $"Find Usages of the x:Code's own method does not list its call in the block: {string.Join("; ", methodUses)}");
    }

    /// <summary>An expression nested past what a parser is given, here conditional accesses that a parser reads ahead
    /// through, each doubling its time, is read by the server as nothing: completion where its name starts offers at once
    /// the markup extensions the name may still become, where the server would parse it for days and offer nothing.</summary>
    private void Completion_in_an_expression_nested_past_what_a_parser_is_given_offers_what_its_name_may_become(MainWindow window)
    {
        window.OpenFile(app.PathOf("PeoplePage.xaml"));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        string deep = string.Concat(Enumerable.Repeat("Owner?[", 60)) + "0" + new string(']', 60);
        Replace(editor, "Title=\"{Binding Greeting}\"", $"Title=\"{{{deep}}}\"");
        Ui.PlaceAfter(editor, "Title=\"{");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("StaticResource"),
            () => $"the markup extensions offered where the nested expression's name starts: {string.Join(", ", window.Assist.CompletionLabels.Take(30))}");
    }

    /// <summary>A C# 14 extension property, which MAUI's source generator sets from <see cref="SupportedVersions.Maui.Least"/> (#2919), its class in a namespace
    /// the project maps to MAUI's own: set on the page's Label by its name alone, on a line of its own, it is marked with
    /// nothing once the server's check, which runs the generator over the page, has marked an expression naming nothing,
    /// completion offers it on a Label, and Go to Declaration leads to it.</summary>
    private void A_csharp_extension_property_set_on_a_label_is_marked_with_nothing_offered_by_completion_and_leads_to_its_declaration(MainWindow window)
    {
        RewriteInWindow(window, ("MainPage.xaml.cs", Gallery.ExtendedPageCode),
            ("MainPage.xaml", Gallery.TaggedPage.Replace("Text=\"Click me\"", "Text=\"{Nope}\"", StringComparison.Ordinal)));
        window.OpenFile(app.PathOf("MainPage.xaml"));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        // The page's own check leaves an expression to the server's, which runs the generator over the page and compiles it.
        Ui.WaitFor(() => document.Markers.Any(m => m.Message.Contains("'Nope'", StringComparison.Ordinal)), () => $"the server's error for the expression naming nothing: {string.Join("; ", document.Markers.Select(m => m.Message))}");
        Assert.True(document.Markers.Count == 1, $"Beside the expression's mark, the extension property MAUI's generator sets is marked: {string.Join("; ", document.Markers.Select(m => m.Message))}");

        Ui.PlaceAfter(editor, "Style=\"{StaticResource SubHeadline}\"");
        window.KeyTextInput(" Ta");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Tag"), () => $"the extension property offered among a Label's attributes: {string.Join(", ", window.Assist.CompletionLabels.Take(30))}");
        Ui.Press(window, "ESCAPE");

        Ui.PlaceAfter(editor, "Hello, World!\"\n                Ta");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.Settle();
        Assert.Equal("MainPage.xaml.cs", window.EditorArea.Active?.Name);
        Assert.Contains("public string |Tag", CaretLine(window.EditorArea.CodeEditor), StringComparison.Ordinal);
    }

    /// <summary>A C# extension property a source generator of a project the app references declares, in a static class whose
    /// namespace that generator maps to MAUI's own, as MAUI's generator reads a referenced project's generated code (never
    /// another generator's in its own project): set on a Label by its name before any build, it is marked with nothing once
    /// the server's check has marked an expression naming nothing, completion offers it, and Go to Declaration opens the
    /// generator's code at it.</summary>
    private void A_csharp_extension_property_a_referenced_projects_generator_declares_is_marked_with_nothing_offered_and_leads_to_the_generators_code()
    {
        (string folder, string path) = TaggedApp("{Nope}");
        MainWindow window = Ui.OpenFolder(folder);
        window.OpenFile(path);
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument page = window.EditorArea.Active!;
        // Badge stays marked until the server tells what the tags' generator makes; the server's check, which runs MAUI's generator, marks the expression.
        Ui.WaitFor(() => page.Markers is [{ Message: { } only }] && only.Contains("'Nope'", StringComparison.Ordinal),
            () => $"the server's error for the expression naming nothing alone, the generated extension property unmarked: {string.Join("; ", page.Markers.Select(m => m.Message))}");

        Ui.PlaceAfter(editor, "Text=\"Plain\"");
        window.KeyTextInput(" Ba");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Badge"), () => $"the generated extension property offered among a Label's attributes: {string.Join(", ", window.Assist.CompletionLabels.Take(30))}");
        Ui.Press(window, "ESCAPE");

        Ui.PlaceAfter(editor, "Badge");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.WaitFor(() => window.EditorArea.Active?.Name == "LabelTags.g.cs", () => $"Go to Declaration of the generated extension property to open the generator's code: {window.Status}");
        Assert.True(window.EditorArea.Active!.IsReadOnly, "the generator's code opened as a file to edit");
        Assert.Contains("public string |Badge", CaretLine(window.EditorArea.CodeEditor), StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>A solution of a MAUI app, a plain net11.0 project as <see cref="Gallery"/>'s, and a project of MAUI's controls
    /// it references whose source generator (<see cref="TagsGenerator"/>) declares a static class of an extension block giving
    /// a Label a Badge and a Wide; the app's page has a Label setting Badge, one setting none, and a Button showing
    /// <paramref name="button"/>. Restored from the package cache: its folder and its page's path.</summary>
    internal static (string Folder, string Page) TaggedApp(string button)
    {
        string folder = PathNames.Canonical(TestFolders.Create("maui-tags"));
        string version = AvaloniaApp.Metadata("MauiVersion");
        string generators = Directory.CreateDirectory(Path.Combine(folder, "Generators")).FullName;
        TestProjects.CompileLibrary(Path.Combine(generators, "TagsMaker.dll"), TagsGenerator, "the tags' generator", TestProjects.AnalyzersCompiler);
        File.WriteAllText(Path.Combine(folder, "Tags.slnx"), "<Solution>\n  <Project Path=\"App/App.csproj\" />\n  <Project Path=\"Tags/Tags.csproj\" />\n</Solution>\n");
        File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "Tags")).FullName, "Tags.csproj"), MauiLibrary(version, "<Analyzer Include=\"../Generators/TagsMaker.dll\" />"));
        string app = Directory.CreateDirectory(Path.Combine(folder, "App")).FullName;
        File.WriteAllText(Path.Combine(app, "App.csproj"), MauiLibrary(version, "<ProjectReference Include=\"../Tags/Tags.csproj\" />"));
        File.WriteAllText(Path.Combine(app, "MainPage.xaml"), $"""
            <ContentPage x:Class="App.MainPage">
                <VerticalStackLayout>
                    <Label Text="Tagged"
                           Badge="new" />
                    <Label Text="Plain" />
                    <Button Text="{button}" />
                </VerticalStackLayout>
            </ContentPage>

            """);
        File.WriteAllText(Path.Combine(app, "MainPage.xaml.cs"), "namespace App;\n\npublic partial class MainPage : ContentPage\n{\n    public MainPage()\n    {\n        InitializeComponent();\n    }\n}\n");
        ChildResult restored = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["restore", "Tags.slnx"], folder), limit: Restoring)),
            "the app's and the tags' restore", Restoring);
        Assert.True(restored.Succeeded, $"The app and its tags' project do not restore from the package cache: {restored.Output}");
        return (folder, Path.Combine(app, "MainPage.xaml"));
    }

    /// <summary>A project of MAUI's controls at <paramref name="version"/> for no platform, with an item of its own.</summary>
    private static string MauiLibrary(string version, string item) => $"""
        <Project Sdk="Microsoft.NET.Sdk">
          <PropertyGroup>
            <TargetFramework>net11.0</TargetFramework>
            <ImplicitUsings>enable</ImplicitUsings>
            <Nullable>enable</Nullable>
          </PropertyGroup>
          <ItemGroup>
            <PackageReference Include="Microsoft.Maui.Controls" Version="{version}" />
            {item}
          </ItemGroup>
        </Project>

        """;

    /// <summary>A source generator declaring a static class of an extension block giving a Label a Badge and a Wide, its width,
    /// and mapping its namespace to MAUI's own.</summary>
    private const string TagsGenerator = """"
        using Microsoft.CodeAnalysis;

        [Generator]
        public sealed class Tags : IIncrementalGenerator
        {
            public void Initialize(IncrementalGeneratorInitializationContext context) =>
                context.RegisterPostInitializationOutput(output => output.AddSource("LabelTags.g.cs", """
                    [assembly: global::Microsoft.Maui.Controls.XmlnsDefinition("http://schemas.microsoft.com/dotnet/2021/maui", "Tags")]

                    namespace Tags;

                    public static class LabelTags
                    {
                        extension(global::Microsoft.Maui.Controls.Label label)
                        {
                            public string Badge
                            {
                                get => label.AutomationId ?? string.Empty;
                                set => label.AutomationId = value;
                            }

                            public double Wide
                            {
                                get => label.WidthRequest;
                                set => label.WidthRequest = value;
                            }
                        }
                    }

                    """));
        }
        """";

    /// <summary>MAUI's source generator runs over the page as it is typed, before any build: its error for an expression
    /// naming what neither the page nor its x:DataType has is marked on the expression, and C#'s for a member a step's
    /// type lacks on that member's name, the expression compiled as the generator writes it; each goes once fixed. Forms
    /// the generator writes otherwise than C# reads them are marked as the build marks them: two prefixed types in a hole
    /// (its own error, or C#'s at the second prefix after a member) and one opening parentheses (C#'s tuple).</summary>
    private void Before_any_build_mauis_source_generators_error_and_csharps_in_an_expression_are_marked_as_typed(MainWindow window)
    {
        window.OpenFile(app.PathOf("PeoplePage.xaml"));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument page = window.EditorArea.Active!;
        Assert.True(page.Markers.Count == 0, $"The page, which compiles, is marked: {string.Join("; ", page.Markers.Select(m => m.Message))}");
        Replace(editor, "Title=\"{Binding Greeting}\"", "Title=\"{Greting}\"");
        Replace(editor, "<Label Text=\"{Binding Owner.Name}\"", "<Label Text=\"{Owner.Nam}\"");
        Ui.WaitFor(() => page.Markers.Count == 2, () => $"the two mistakes marked once typing paused: {string.Join("; ", page.Markers.Select(m => m.Message))}");
        Marker generator = MarkerOn(editor, page, "{Greting}");
        Assert.Equal(MarkerKind.Error, generator.Kind);
        Assert.Equal("MAUIX2009: 'Greting' not found on 'PeoplePage' or 'MainViewModel'.", generator.Message);
        Marker member = MarkerOn(editor, page, "Nam");
        Assert.Equal(MarkerKind.Error, member.Kind);
        Assert.StartsWith("CS1061: 'Person' does not contain a definition for 'Nam'", member.Message, StringComparison.Ordinal);
        Replace(editor, "{Greting}", "{Greeting}");
        Replace(editor, "{Owner.Nam}", "{$'{Owner.Name} ({Owner.Age})'}");
        Ui.WaitFor(() => page.Markers.Count == 0, () => $"the fixed expressions' marks gone: {string.Join("; ", page.Markers.Select(m => m.Message))}");

        // What MAUI's generator writes otherwise than the C# reads: a second prefixed type in a hole read as a format, a
        // first in parentheses read as a tuple's element name where its type's name is in scope.
        const string TwoInHole = "{$'{vm:Helper.Shout(Greeting) + vm:Helper.Shout(Greeting)}'}";
        Replace(editor, "Title=\"{Greeting}\"", $"Title=\"{TwoInHole}\" xmlns:local=\"clr-namespace:MauiApp1\"");
        Replace(editor, "<Label Text=\"{$'{Owner.Name} ({Owner.Age})'}\"",
            "<Label Text=\"{Greeting + $'{vm:Helper.Shout(Greeting) + vm:Helper.Shout(Greeting)}'}\" IsVisible=\"{(local:App.Current) != null}\"");
        Ui.WaitFor(() => page.Markers.Count == 3, () => $"the three forms the build refuses marked once typing paused: {string.Join("; ", page.Markers.Select(m => m.Message))}");
        Assert.StartsWith("MAUIX2009: 'vm' not found on 'PeoplePage'", MarkerOn(editor, page, TwoInHole).Message, StringComparison.Ordinal);
        Assert.StartsWith("CS0103: The name 'vm' does not exist", MarkerOn(editor, page, "vm").Message, StringComparison.Ordinal);
        Assert.StartsWith("CS8124: Tuple must contain at least two elements", MarkerOn(editor, page, ")").Message, StringComparison.Ordinal);
    }

    /// <summary>In a page of a project built for a platform, the platform's views are XAML's to write: offered after the
    /// prefix of a namespace for that platform, read as MAUI's own types are (a misspelt view or property marked), from the
    /// reference pack the SDK names for the workload's framework (Android's Microsoft.Android.Ref.37); a namespace for the
    /// other platform is passed over, as MAUI passes it over there. Skips, saying why, where the project does not restore
    /// from the package cache alone (no workload, or MAUI's packages for it never restored here: tests/MauiGraphs).</summary>
    private void In_a_project_built_for_a_platform_its_views_complete_and_check_and_a_namespace_for_another_is_passed_over(string platform, string view,
        string offered, string other, string otherView)
    {
        string folder = PathNames.Canonical(TestFolders.Create($"maui-{platform}"));
        string version = AvaloniaApp.Metadata("MauiVersion");
        File.WriteAllText(Path.Combine(folder, "MauiPlatform.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup>
                <TargetFramework>net{MobilePlatforms.FirstOnCoreClr}.0-{platform}</TargetFramework>
                {(platform == "android" ? "<SupportedOSPlatformVersion>24</SupportedOSPlatformVersion>" : string.Empty)}
                <OutputType>Library</OutputType>
                <RootNamespace>MauiPlatform</RootNamespace>
                <ImplicitUsings>enable</ImplicitUsings>
                <Nullable>enable</Nullable>
              </PropertyGroup>
              <ItemGroup>
                <PackageReference Include="Microsoft.Maui.Controls" Version="{version}" />
              </ItemGroup>
            </Project>

            """);
        File.WriteAllText(Path.Combine(folder, "PlatformPage.xaml"), """
            <ContentPage x:Class="MauiPlatform.PlatformPage"
                         xmlns:android="clr-namespace:Android.Widget;assembly=Mono.Android;targetPlatform=Android"
                         xmlns:ios="clr-namespace:UIKit;assembly=Microsoft.iOS;targetPlatform=iOS">
                <VerticalStackLayout>
                    <Label Text="Shared" />
                    <android:TextView Text="Hello from Android" />
                    <ios:UILabel Text="Hello from iOS" />
                </VerticalStackLayout>
            </ContentPage>

            """);
        File.WriteAllText(Path.Combine(folder, "PlatformPage.xaml.cs"), """
            namespace MauiPlatform;

            public partial class PlatformPage : ContentPage
            {
                public PlatformPage()
                {
                    InitializeComponent();
                }
            }

            """);
        ChildResult restored = Ui.Await(Waiting.Apart(() => ChildProcesses.RunAsync(ChildProcesses.DotnetCommand(["restore", "MauiPlatform.csproj"], folder), limit: Restoring)),
            $"the {platform} project's restore", Restoring);
        if (!restored.Succeeded)
        {
            Assert.Skip($"A MAUI project built for {platform} does not restore here from the package cache alone (its workload, and MAUI's packages for it "
                + $"restored by tests/MauiGraphs): {restored.Output.Split('\n').FirstOrDefault(l => l.Contains(": error ", StringComparison.Ordinal))?.Trim() ?? restored.FirstLine}");
        }
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile(Path.Combine(folder, "PlatformPage.xaml"));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument page = window.EditorArea.Active!;
        Ui.WaitFor(() => window.XamlService.For(page)?.IsLoaded == true, "the page read as MAUI's XAML");
        Ui.WaitFor(() => window.XamlService.For(page)?.DiagnosedVersion == page.Text.Version, "the page checked");
        Assert.True(page.Markers.Count == 0, $"The page, whose {view} is {platform}'s and whose {otherView} its build passes over, is marked: {string.Join("; ", page.Markers.Select(m => m.Message))}");

        Replace(editor, "<Label Text=\"Shared\" />", $"<Label Text=\"Shared\" />\n<{platform}:");
        Ui.PlaceAfter(editor, $"\n<{platform}:");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains(view), () => $"{platform}'s views after its prefix: {string.Join(", ", window.Assist.CompletionLabels.Take(20))}");
        Assert.Contains(offered, window.Assist.CompletionLabels);
        Ui.Press(window, "ESCAPE");
        Replace(editor, $"\n<{platform}:", string.Empty);

        string misspelt = view[..^1];
        Replace(editor, $"<{platform}:{view} Text=", $"<{platform}:{misspelt} Txt=");
        Replace(editor, $"<{other}:{otherView} Text=", $"<{other}:{otherView[..^1]} Txt=");
        Ui.WaitFor(() => page.Markers.Count == 1, () => $"the misspelt view marked once typing paused, the other platform's passed over: {string.Join("; ", page.Markers.Select(m => m.Message))}");
        Assert.Equal($"Cannot resolve symbol '{platform}:{misspelt}'", MarkerOn(editor, page, $"{platform}:{misspelt}").Message);
        Replace(editor, $"<{platform}:{misspelt}", $"<{platform}:{view}");
        Ui.WaitFor(() => page.Markers.Count == 1 && page.Markers[0].Message.Contains("Txt", StringComparison.Ordinal),
            () => $"the misspelt property of {platform}'s view marked: {string.Join("; ", page.Markers.Select(m => m.Message))}");
        Assert.Equal($"Cannot resolve property 'Txt' on {view}", MarkerOn(editor, page, "Txt").Message);
        window.Close();
    }

    /// <summary>How long a project's restore from the package cache may take.</summary>
    private static readonly TimeSpan Restoring = TimeSpan.FromMinutes(4);

    /// <summary>An expression is read as MAUI's source generator writes it: a type named by a XAML prefix is that type, in an
    /// interpolation's hole too (unmarked, carded and reached by Go to Declaration), an attached property read from an
    /// element is its getter's call, and a one-character string given to a char parameter is a char, where a longer one is
    /// marked as C# marks it (CS1503); and Find Usages from the C# lists the expressions that name a member.</summary>
    private void Prefixed_types_attached_properties_and_char_arguments_read_as_mauis_generator_writes_them_and_find_usages_from_csharp_lists_expressions(MainWindow window)
    {
        window.OpenFile(app.PathOf("PeoplePage.xaml"));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument page = window.EditorArea.Active!;
        Replace(editor, "Title=\"{Binding Greeting}\"", "Title=\"{vm:Helper.Shout(Greeting)}\"");
        Replace(editor, "<Label Text=\"{Binding Owner.Name}\"",
            "<Label Text=\"{Repeat('ab', 2)}\" IsVisible=\"{this.(Grid.Row) GT 0}\"\n                           AutomationId=\"{$'{vm:Helper.Shout(Greeting)}!'}\"");
        Ui.WaitFor(() => page.Markers.Count == 1, () => $"the string given to a char marked once typing paused: {string.Join("; ", page.Markers.Select(m => m.Message))}");
        Marker conversion = MarkerOn(editor, page, "'ab'");
        Assert.Equal("CS1503", conversion.Code);
        Replace(editor, "{Repeat('ab', 2)}", "{Repeat('a', 2)}");
        Ui.WaitFor(() => page.Markers.Count == 0, () => $"a character given to a char unmarked: {string.Join("; ", page.Markers.Select(m => m.Message))}");
        Assert.Contains("Helper.Shout(", Hover(window, editor, "'{vm:Helper.Shout", "Shout"), StringComparison.Ordinal);

        foreach (string named in (string[])["{vm:Helper.Sho", "'{vm:Helper.Sho"])
        {
            window.OpenFile(app.PathOf("PeoplePage.xaml"));
            Ui.Settle();
            Ui.PlaceAfter(window.EditorArea.CodeEditor, named);
            Ui.Run(window, AppActions.GoToDeclaration);
            Ui.Settle();
            Assert.Equal("MainViewModel.cs", window.EditorArea.Active?.Name);
            Assert.Contains("public static string |Shout(", CaretLine(window.EditorArea.CodeEditor), StringComparison.Ordinal);
        }

        Ui.PlaceAfter(window.EditorArea.CodeEditor, "public string Repe");
        IReadOnlyList<string> found = FoundUsages(window);
        Assert.Contains(found, u => u.StartsWith("PeoplePage.xaml:9 <Label Text=\"{Repeat('a', 2)}\"", StringComparison.Ordinal));
    }

    /// <summary>The pointer resting on a name in a C# expression shows the card C#'s hover shows, of the code MAUI's source
    /// generator writes there: on an element read by an attached property's getter (<c>label.(Grid.Row)</c>), the field the
    /// generator makes for it; on a member of x:DataType's, that member.</summary>
    private void Hover_in_a_csharp_expression_shows_the_card_of_the_element_or_member_a_name_reads(MainWindow window)
    {
        RewriteInWindow(window, ("MainPage.xaml", Gallery.MainPage.Replace("Text=\"Hello, World!\"", "x:Name=\"label\"\n                Text=\"Hello, World!\"", StringComparison.Ordinal)
            .Replace("Text=\"Click me\"", "Text=\"Click me\"\n                IsVisible=\"{label.(Grid.Row) GT 0}\"", StringComparison.Ordinal)));
        window.OpenFile(app.PathOf("MainPage.xaml"));
        Ui.Settle();
        string card = Hover(window, window.EditorArea.CodeEditor, "{label.(Grid", "label");
        Assert.Contains("Label MainPage.label", card, StringComparison.Ordinal);

        window.OpenFile(app.PathOf("PeoplePage.xaml"));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Replace(editor, "Title=\"{Binding Greeting}\"", "Title=\"{Greeting}\"");
        Assert.Contains("string ViewModels.MainViewModel.Greeting { get; set; }", Hover(window, editor, "{Greeting}", "Greeting"), StringComparison.Ordinal);
    }

    /// <summary>A page's element its code-behind reads through the field MAUI's source generator makes for it: Go to
    /// Declaration from the field lands on the element's name, never in the generator's code, and Find Usages from it lists
    /// the element and the expressions that read it beside the C#.</summary>
    private void From_the_code_behind_an_elements_field_goes_to_the_element_and_its_usages_list_the_element_and_the_expressions_reading_it(MainWindow window)
    {
        RewriteInWindow(window, ("MainPage.xaml", Gallery.MainPage.Replace("Text=\"Hello, World!\"", $"Text=\"Hello, World!\"\n                {ReadsCounter}", StringComparison.Ordinal)));
        window.OpenFile(app.PathOf("MainPage.xaml.cs"));
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "CounterB");
        Ui.Run(window, AppActions.GoToDeclaration);
        Ui.Settle();
        Assert.Equal("MainPage.xaml", window.EditorArea.Active?.Name);
        Assert.Contains("x:Name=\"|CounterBtn\"", CaretLine(window.EditorArea.CodeEditor), StringComparison.Ordinal);

        window.OpenFile(app.PathOf("MainPage.xaml.cs"));
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "CounterB");
        IReadOnlyList<string> found = FoundUsages(window);
        Assert.Contains(found, u => u.StartsWith("MainPage.xaml:", StringComparison.Ordinal) && u.EndsWith(" x:Name=\"CounterBtn\"", StringComparison.Ordinal));
        Assert.Contains(found, u => u.StartsWith("MainPage.xaml:", StringComparison.Ordinal) && u.EndsWith($" {ReadsCounter}", StringComparison.Ordinal));
    }

    /// <summary>Rename from an element's name where an expression reads it renames the element, every expression reading it
    /// and the code-behind's uses, as Rename from its x:Name does.</summary>
    private void Rename_from_an_element_an_expression_reads_renames_it_its_reads_and_the_code_behinds_uses(MainWindow window)
    {
        window.OpenFile(app.PathOf("MainPage.xaml"));
        Ui.Settle();
        RenameInCode(window, "{CounterB", "Counter");
        string page = window.EditorArea.Active!.Text.Snapshot.ToString();
        Assert.True(page.Contains("x:Name=\"Counter\"", StringComparison.Ordinal) && page.Contains("{Counter.(Grid.Row) GT 0}", StringComparison.Ordinal)
            && !page.Contains("CounterBtn", StringComparison.Ordinal), $"the element and its read in an expression not renamed: {page}");
        string behind = app.PathOf("MainPage.xaml.cs");
        Ui.WaitFor(() => File.ReadAllText(behind) is string code && code.Contains("Counter.Text", StringComparison.Ordinal) && !code.Contains("CounterBtn", StringComparison.Ordinal),
            () => $"the code-behind's uses renamed with it: {File.ReadAllText(behind)}");
    }

    /// <summary>C# Rename of a view model's property that a page's C# expression reads renames the read with it, so the
    /// expression still names what it reads and the page still builds.</summary>
    private void Renaming_a_view_models_property_from_its_csharp_renames_the_expressions_reading_it(MainWindow window)
    {
        RewriteInWindow(window, ("PeoplePage.xaml", Gallery.People.Replace("Title=\"{Binding Greeting}\"", "Title=\"{vm:Helper.Shout(Greeting)}\"", StringComparison.Ordinal)));
        window.OpenFile(app.PathOf("ViewModels/MainViewModel.cs"));
        Ui.Settle();
        RenameInCode(window, "public string Gree", "Welcome");
        string page = app.PathOf("PeoplePage.xaml");
        Ui.WaitFor(() => File.ReadAllText(page).Contains("Title=\"{vm:Helper.Shout(Welcome)}\"", StringComparison.Ordinal),
            () => $"the expression reading Greeting renamed with it: {File.ReadAllText(page)}");
    }

    /// <summary>Rename at a constructor's name renames its type (#3750), a data template's x:DataType and an expression making
    /// one with it; and Rename in that expression renames the type from there.</summary>
    private void A_type_renamed_from_its_constructor_or_an_expression_making_one_renames_the_page_naming_it(MainWindow window)
    {
        string people = Gallery.People.Replace("Title=\"{Binding Greeting}\"", "Title=\"{new vm:Person().Name}\"", StringComparison.Ordinal);
        RewriteInWindow(window, ("ViewModels/MainViewModel.cs", Gallery.MainViewModel.Replace("public class Person\n{\n", "public class Person\n{\n    public Person()\n    {\n    }\n\n", StringComparison.Ordinal)),
            ("PeoplePage.xaml", people));
        string page = app.PathOf("PeoplePage.xaml");
        window.OpenFile(app.PathOf("ViewModels/MainViewModel.cs"));
        Ui.Settle();
        RenameInCode(window, "public Per", "Human");
        Ui.WaitFor(() => File.ReadAllText(page) == people.Replace("vm:Person", "vm:Human", StringComparison.Ordinal),
            () => $"the page naming Person to follow its rename from its constructor ({window.Status}): {File.ReadAllText(page)}");

        window.OpenFile(page);
        Ui.Settle();
        RenameInCode(window, "{new vm:Hum", "Being");
        Ui.WaitFor(() => window.EditorArea.Active!.Text.Snapshot.ToString() == people.Replace("vm:Person", "vm:Being", StringComparison.Ordinal),
            () => $"the type renamed from the expression making one ({window.Status}): {window.EditorArea.Active!.Text.Snapshot}");
    }

    /// <summary>A C# extension property's uses in XAML are its declaration's (#2941): Find Usages from where its class
    /// declares it lists the Label setting it by its name alone, and Rename there renames that attribute too.</summary>
    private void Find_usages_and_rename_from_a_csharp_extension_propertys_declaration_reach_the_label_setting_it(MainWindow window)
    {
        RewriteInWindow(window, ("MainPage.xaml.cs", Gallery.ExtendedPageCode), ("MainPage.xaml", Gallery.TaggedPage));
        window.OpenFile(app.PathOf("MainPage.xaml.cs"));
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "public string Ta");
        IReadOnlyList<string> uses = FoundUsages(window);
        Assert.True(uses.Any(u => u.StartsWith("MainPage.xaml:", StringComparison.Ordinal) && u.Contains("Tag=\"greeting\"", StringComparison.Ordinal)),
            $"Find Usages of the extension property does not list the Label setting it: {string.Join("; ", uses)}");
        RenameInCode(window, "public string Ta", "Badge");
        string page = app.PathOf("MainPage.xaml");
        Ui.WaitFor(() => File.ReadAllText(page).Contains("Badge=\"greeting\"", StringComparison.Ordinal), () => $"the Label's attribute renamed with the property: {File.ReadAllText(page)}");
    }

    /// <summary>Rename from a page's C# expression asked right after a type's rename moved the file declaring what the
    /// expression calls (MainViewModel.cs to HomeViewModel.cs, which declares Helper too), the server's load taking in the
    /// moved file held back until then: the rename waits, saying so, until the server has the file in its project, then
    /// renames the method from the expression as from its declaration, never saying the place names nothing.</summary>
    private void Rename_in_an_expression_asked_as_a_type_rename_moved_the_file_it_calls_into_waits_for_the_server_to_take_the_file_in(MainWindow window)
    {
        RewriteInWindow(window, ("PeoplePage.xaml", Gallery.People.Replace("Title=\"{Binding Greeting}\"", "Title=\"{vm:Helper.Shout(Greeting)}\"", StringComparison.Ordinal)));
        window.OpenFile(app.PathOf("ViewModels/MainViewModel.cs"));
        Ui.Settle();
        TaskCompletionSource loading = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "public class MainVie");
            window.EditorArea.CodeEditor.Focus();
            Ui.Run(window, AppActions.Rename);
            // Settled, so the box offers to rename MainViewModel.cs with the type.
            Ui.WaitFor(() => window.Assist.Renaming is not null, "the rename box to open on MainViewModel");
            // Pumped, not settled, from here: the server's load held waits on the window.
            Task loadHeld = window.Session.DesignTimeBuilds.HoldNextAsked(PathNames.Canonical(app.PathOf("MauiApp1.csproj")), loading.Task);
            window.KeyTextInput("HomeViewModel");
            Ui.Press(window, "ENTER", settle: false);
            string moved = PathNames.Canonical(app.PathOf("ViewModels/HomeViewModel.cs"));
            bool held = Ui.Pumped(() => File.Exists(moved) && loadHeld.IsCompleted, TimeSpan.FromMinutes(1));
            Assert.True(held, $"MainViewModel.cs renamed HomeViewModel.cs ({File.Exists(moved)}), and the server's load taking it in held ({loadHeld.IsCompleted}): "
                + $"{window.Status}\n{Ui.IdeLogTail()}\n{Ui.ServerLogTail()}");
            string page = PathNames.Canonical(app.PathOf("PeoplePage.xaml"));
            Assert.Null(window.OpenFile(page));
            Ui.PumpUntil(() => window.EditorArea.Active is { } shown && PathNames.Same(shown.Path, page), "PeoplePage.xaml to open");
            Ui.PlaceAfter(window.EditorArea.CodeEditor, "{vm:Helper.Sho");
            window.EditorArea.CodeEditor.Focus();
            Ui.Run(window, AppActions.Rename, settle: false);
            Ui.PumpUntil(() => window.Assist.Renaming is not null || window.Status is { } said
                && (said.Contains("HomeViewModel.cs", StringComparison.Ordinal) || said.StartsWith("Rename in XAML", StringComparison.Ordinal)),
                "Rename in the expression to wait for the server to take HomeViewModel.cs in, or to say why not");
            Assert.True(window.Assist.Renaming is null && window.Status?.Contains("HomeViewModel.cs", StringComparison.Ordinal) == true,
                $"Rename in the expression, asked as the server's load taking in HomeViewModel.cs was held, did not wait for it: {window.Status}");
            loading.SetResult();
            Ui.WaitFor(() => window.Assist.Renaming is not null, () => $"the rename box to open on Shout once the server took HomeViewModel.cs in: {window.Status}");
            window.KeyTextInput("Cheer");
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => window.EditorArea.Find(moved)?.Text.Snapshot.ToString().Contains("public static string Cheer(string text)", StringComparison.Ordinal) == true,
                () => $"Shout renamed Cheer from the expression: {window.Status}\n{window.EditorArea.Find(moved)?.Text.Snapshot}");
            string expression = window.EditorArea.Active!.Text.Snapshot.ToString();
            Assert.True(expression.Contains("Title=\"{vm:Helper.Cheer(Greeting)}\"", StringComparison.Ordinal), $"the expression not renamed with the method: {expression}");
        }
        finally
        {
            loading.TrySetResult();
        }
    }

    /// <summary>An expression reading the page's button through its name.</summary>
    private const string ReadsCounter = "IsVisible=\"{CounterBtn.(Grid.Row) GT 0}\"";

    /// <summary>The card shown with the pointer resting on a name in some text of the editor's.</summary>
    private static string Hover(MainWindow window, CodeEditor editor, string text, string name)
    {
        Ui.Press(window, "ESCAPE");
        window.MouseMove(new Avalonia.Point(0, 0), Avalonia.Input.RawInputModifiers.None);
        Ui.WaitFor(() => window.Assist.HoverText is null, "the last card to go");
        string written = editor.Document.Snapshot.ToString();
        int at = written.IndexOf(text, StringComparison.Ordinal) + text.IndexOf(name, StringComparison.Ordinal) + 1;
        Ui.RestOn(editor, at);
        Ui.WaitFor(() => window.Assist.HoverText is not null, $"the card on {name} in {text}");
        return window.Assist.HoverText!;
    }

    private static IReadOnlyList<string> FoundUsages(MainWindow window)
    {
        int searches = window.Find.Searches.Count;
        Ui.FindUsagesAtCaret(window);
        Ui.WaitFor(() => window.Find.Searches.Count > searches, "the usages in the Find window");
        return [.. window.Find.Rows.Where(r => r.Usage is not null).Select(r => $"{Path.GetFileName(r.Usage!.Path)}:{r.Usage.Line + 1} {r.Label}")];
    }

    /// <summary>Dismisses popups, hides Find, closes all open tabs without saving and waits for Roslyn to hold disk text.</summary>
    private void ResetShared(MainWindow window)
    {
        window.MouseMove(new Point(1, 1), Avalonia.Input.RawInputModifiers.None);
        window.Assist.Dismiss(window);
        for (int i = 0; i < 4 && (window.IsPopupOpen || window.Assist.IsCompletionOpen || window.Assist.HoverCard is not null
            || window.Assist.SignatureCard is not null || window.Assist.Offered.Count > 0 || window.Assist.Renaming is not null); i++)
        {
            Ui.Press(window, "ESCAPE");
        }
        window.DockHost.Hide(ToolWindowIds.Find);
        List<(string Path, string Text)> dirty = [];
        foreach (OpenDocument open in window.EditorArea.Documents.ToList())
        {
            if (open.Text.IsModified && (open.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || open.Path.EndsWith(".xaml", StringComparison.OrdinalIgnoreCase))
                && PathNames.IsUnder(open.Path, app.Folder) && File.Exists(open.Path))
            {
                dirty.Add((open.Path, File.ReadAllText(open.Path)));
            }
            window.EditorArea.CloseDeleted(open);
        }
        window.EditorArea.CloseAll();
        Ui.Settle();
        if (dirty.Count > 0 && window.CSharpService is { IsReady: true, Session: not null })
        {
            WaitHeld(window, dirty);
        }
    }

    /// <summary>Closes all open tabs on a shared preview window without saving.</summary>
    private static void ResetPreview(MainWindow window)
    {
        foreach (OpenDocument open in window.EditorArea.Documents.ToList())
        {
            window.EditorArea.CloseDeleted(open);
        }
        window.EditorArea.CloseAll();
        Ui.Settle();
    }

    /// <summary>Rewrites project files in place through the shared window's editor, saves, closes tabs and waits for Roslyn.</summary>
    private void RewriteInWindow(MainWindow window, params (string Relative, string Text)[] files)
    {
        ResetShared(window);
        foreach ((string relative, string text) in files)
        {
            window.OpenFile(app.PathOf(relative));
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            string current = editor.Document.Snapshot.ToString();
            if (current != text)
            {
                editor.ApplyEdits([new TextEdit(0, current.Length, text)]);
            }
        }
        Ui.Run(window, AppActions.SaveAll);
        Ui.Settle();
        foreach (OpenDocument open in window.EditorArea.Documents.ToList())
        {
            window.EditorArea.CloseDeleted(open);
        }
        window.EditorArea.CloseAll();
        Ui.Settle();
        if (window.CSharpService is { IsReady: true, Session: not null } service)
        {
            Ui.Await(service.TakeInWrittenAsync(TimeSpan.FromSeconds(30), null, TestContext.Current.CancellationToken),
                "the language server to take in the rewritten files");
            WaitHeld(window, [.. files.Select(f => (app.PathOf(f.Relative), f.Text))]);
        }
    }

    /// <summary>Waits until Roslyn holds each given file at the exact text provided.</summary>
    private static void WaitHeld(MainWindow window, IReadOnlyList<(string Path, string Text)> files)
    {
        Dictionary<string, string> hashes = files.ToDictionary(
            f => PathNames.Canonical(f.Path),
            f => TextHash.Of(f.Text),
            PathNames.Comparer);
        string[] served = [.. hashes.Keys];
        Task<IReadOnlyList<TextHeld>>? asking = null;
        Ui.WaitFor(() =>
        {
            if (asking is { IsCompletedSuccessfully: true } done
                && hashes.All(want => done.Result.FirstOrDefault(h => PathNames.SameFile(h.Path, want.Key))?.Hash == want.Value))
            {
                return true;
            }
            if (asking is null || asking.IsCompleted)
            {
                asking = window.CSharpService!.Session!.HeldTextsAsync(served);
            }
            return false;
        }, $"the language server to hold {string.Join(", ", files.Select(f => Path.GetFileName(f.Path)))} as written");
    }

    /// <summary>The app: the .NET 11 MAUI template's App, AppShell and MainPage with its colours and styles (the styles its
    /// page names and one of each kind the template writes), as a plain net11.0 project on MAUI's controls, with a page of
    /// its own binding a view model.</summary>
    public sealed class Gallery : SharedProject
    {
        public Gallery()
            : base("maui-")
        {
        }

        public override async ValueTask InitializeAsync()
        {
            await TestFolders.PrepareAsync(() => Make(Folder), Folder);
            await PrepareAsync();
        }

        private static Task Make(string folder)
        {
            string version = AvaloniaApp.Metadata("MauiVersion");
            string cached = Path.Combine(AvaloniaApp.Metadata("NuGetPackageRoot"), "microsoft.maui.controls", version.ToLowerInvariant());
            Assert.True(Directory.Exists(cached), $"Microsoft.Maui.Controls {version} is not in the package cache at {cached}: restore the tests first (tests/MauiGraphs)");
            // The first build makes bin, which a reset would take for a file the test added: made now, the folder stays as reset.
            Directory.CreateDirectory(Path.Combine(folder, "bin"));
            Directory.CreateDirectory(Path.Combine(folder, "ViewModels"));
            Directory.CreateDirectory(Path.Combine(folder, "Resources", "Styles"));
            File.WriteAllText(Path.Combine(folder, "MauiApp1.csproj"), $"""
                <Project Sdk="Microsoft.NET.Sdk">
                  <PropertyGroup>
                    <TargetFramework>net11.0</TargetFramework>
                    <RootNamespace>MauiApp1</RootNamespace>
                    <ImplicitUsings>enable</ImplicitUsings>
                    <Nullable>enable</Nullable>
                  </PropertyGroup>
                  <ItemGroup>
                    <PackageReference Include="Microsoft.Maui.Controls" Version="{version}" />
                  </ItemGroup>
                </Project>

                """);
            File.WriteAllText(Path.Combine(folder, "App.xaml"), AppXaml);
            File.WriteAllText(Path.Combine(folder, "App.xaml.cs"), AppCode);
            File.WriteAllText(Path.Combine(folder, "AppShell.xaml"), Shell);
            File.WriteAllText(Path.Combine(folder, "AppShell.xaml.cs"), ShellCode);
            File.WriteAllText(Path.Combine(folder, "MainPage.xaml"), MainPage);
            File.WriteAllText(Path.Combine(folder, "MainPage.xaml.cs"), MainPageCode);
            File.WriteAllText(Path.Combine(folder, "Resources/Styles/Colors.xaml"), Colors);
            File.WriteAllText(Path.Combine(folder, "Resources/Styles/Styles.xaml"), Styles);
            File.WriteAllText(Path.Combine(folder, "ViewModels/MainViewModel.cs"), MainViewModel);
            File.WriteAllText(Path.Combine(folder, "PeoplePage.xaml"), People);
            File.WriteAllText(Path.Combine(folder, "PeoplePage.xaml.cs"), PeopleCode);
            return Task.CompletedTask;
        }

        public const string AppXaml = """
            <Application xmlns:local="clr-namespace:MauiApp1"
                         x:Class="MauiApp1.App">
                <Application.Resources>
                    <ResourceDictionary>
                        <ResourceDictionary.MergedDictionaries>
                            <ResourceDictionary Source="Resources/Styles/Colors.xaml" />
                            <ResourceDictionary Source="Resources/Styles/Styles.xaml" />
                        </ResourceDictionary.MergedDictionaries>
                    </ResourceDictionary>
                </Application.Resources>
            </Application>

            """;

        public const string AppCode = """
            using Microsoft.Extensions.DependencyInjection;

            namespace MauiApp1;

            public partial class App : Application
            {
                public App()
                {
                    InitializeComponent();
                }

                protected override Window CreateWindow(IActivationState? activationState)
                {
                    return new Window(new AppShell());
                }
            }

            """;

        public const string Shell = """
            <Shell
                x:Class="MauiApp1.AppShell"
                xmlns:local="clr-namespace:MauiApp1"
                Title="MauiApp1">

                <ShellContent
                    Title="Home"
                    ContentTemplate="{DataTemplate local:MainPage}"
                    Route="MainPage" />

            </Shell>

            """;

        public const string ShellCode = """
            namespace MauiApp1;

            public partial class AppShell : Shell
            {
                public AppShell()
                {
                    InitializeComponent();
                }
            }

            """;

        public const string MainPage = """
            <ContentPage x:Class="MauiApp1.MainPage">

                <ScrollView>
                    <VerticalStackLayout
                        Padding="30,0"
                        Spacing="25">
                        <Image
                            Source="dotnet_bot.png"
                            HeightRequest="185"
                            Margin="0,20,0,0"
                            Aspect="AspectFit"
                            SemanticProperties.Description="dot net bot riding a rocket" />

                        <Label
                            Text="Hello, World!"
                            Style="{StaticResource Headline}"
                            SemanticProperties.HeadingLevel="Level1" />

                        <Label
                            Text="Welcome to &#10;.NET Multi-platform App UI"
                            Style="{StaticResource SubHeadline}"
                            SemanticProperties.HeadingLevel="Level2"
                            SemanticProperties.Description="Welcome to dot net Multi platform App U I" />

                        <Button
                            x:Name="CounterBtn"
                            Text="Click me"
                            SemanticProperties.Hint="Counts the number of times you click"
                            Clicked="OnCounterClicked"
                            HorizontalOptions="Fill" />
                    </VerticalStackLayout>
                </ScrollView>

            </ContentPage>

            """;

        public const string MainPageCode = """
            namespace MauiApp1;

            public partial class MainPage : ContentPage
            {
                int count = 0;

                public MainPage()
                {
                    InitializeComponent();
                }

                private void OnCounterClicked(object? sender, EventArgs e)
                {
                    count++;

                    if (count == 1)
                        CounterBtn.Text = $"Clicked {count} time";
                    else
                        CounterBtn.Text = $"Clicked {count} times";

                    SemanticScreenReader.Announce(CounterBtn.Text);
                }
            }

            """;

        /// <summary>The page's code-behind with a static class of a C# extension block beside it, in a namespace the
        /// project maps to MAUI's own xmlns: a Label's Tag and the width it asks for.</summary>
        public const string ExtendedPageCode = """
            [assembly: XmlnsDefinition("http://schemas.microsoft.com/dotnet/2021/maui", "MauiApp1.Extensions")]

            namespace MauiApp1
            {
                public partial class MainPage : ContentPage
                {
                    public MainPage()
                    {
                        InitializeComponent();
                    }

                    private void OnCounterClicked(object? sender, EventArgs e)
                    {
                    }
                }
            }

            namespace MauiApp1.Extensions
            {
                public static class LabelExtensions
                {
                    extension(Label label)
                    {
                        public string Tag
                        {
                            get => label.AutomationId ?? string.Empty;
                            set => label.AutomationId = value;
                        }

                        public double Wide
                        {
                            get => label.WidthRequest;
                            set => label.WidthRequest = value;
                        }
                    }
                }
            }

            """;

        /// <summary>The page with its first Label setting the extension property, on a line of its own.</summary>
        public static readonly string TaggedPage = MainPage.Replace("Text=\"Hello, World!\"", "Text=\"Hello, World!\"\n                Tag=\"greeting\"", StringComparison.Ordinal);

        public const string Colors = """
            <ResourceDictionary>

                <!-- Note: For Android please see also Platforms\Android\Resources\values\colors.xml -->

                <Color x:Key="Primary">#512BD4</Color>
                <Color x:Key="PrimaryDark">#ac99ea</Color>
                <Color x:Key="PrimaryDarkText">#242424</Color>
                <Color x:Key="Secondary">#DFD8F7</Color>
                <Color x:Key="SecondaryDarkText">#9880e5</Color>
                <Color x:Key="Tertiary">#2B0B98</Color>

                <Color x:Key="White">White</Color>
                <Color x:Key="Black">Black</Color>
                <Color x:Key="Magenta">#D600AA</Color>
                <Color x:Key="MidnightBlue">#190649</Color>
                <Color x:Key="OffBlack">#1f1f1f</Color>

                <Color x:Key="Gray100">#E1E1E1</Color>
                <Color x:Key="Gray200">#C8C8C8</Color>
                <Color x:Key="Gray300">#ACACAC</Color>
                <Color x:Key="Gray400">#919191</Color>
                <Color x:Key="Gray500">#6E6E6E</Color>
                <Color x:Key="Gray600">#404040</Color>
                <Color x:Key="Gray900">#212121</Color>
                <Color x:Key="Gray950">#141414</Color>

                <SolidColorBrush x:Key="PrimaryBrush" Color="{StaticResource Primary}"/>
                <SolidColorBrush x:Key="SecondaryBrush" Color="{StaticResource Secondary}"/>
                <SolidColorBrush x:Key="TertiaryBrush" Color="{StaticResource Tertiary}"/>
                <SolidColorBrush x:Key="WhiteBrush" Color="{StaticResource White}"/>
                <SolidColorBrush x:Key="BlackBrush" Color="{StaticResource Black}"/>

                <SolidColorBrush x:Key="Gray100Brush" Color="{StaticResource Gray100}"/>
                <SolidColorBrush x:Key="Gray200Brush" Color="{StaticResource Gray200}"/>
                <SolidColorBrush x:Key="Gray300Brush" Color="{StaticResource Gray300}"/>
                <SolidColorBrush x:Key="Gray400Brush" Color="{StaticResource Gray400}"/>
                <SolidColorBrush x:Key="Gray500Brush" Color="{StaticResource Gray500}"/>
                <SolidColorBrush x:Key="Gray600Brush" Color="{StaticResource Gray600}"/>
                <SolidColorBrush x:Key="Gray900Brush" Color="{StaticResource Gray900}"/>
                <SolidColorBrush x:Key="Gray950Brush" Color="{StaticResource Gray950}"/>
            </ResourceDictionary>

            """;

        /// <summary>The template's styles the page names, and one of each kind it writes: visual states named alike in
        /// each style, a page's and a shell's for their derived types, the shell's attached properties and a navigation
        /// page's attached icon colour named as the target's own.</summary>
        public const string Styles = """
            <ResourceDictionary
                >

                <Style TargetType="ActivityIndicator">
                    <Setter Property="Color" Value="{AppThemeBinding Light={StaticResource Primary}, Dark={StaticResource White}}" />
                </Style>

                <Style TargetType="Button">
                    <Setter Property="TextColor" Value="{AppThemeBinding Light={StaticResource White}, Dark={StaticResource PrimaryDarkText}}" />
                    <Setter Property="BackgroundColor" Value="{AppThemeBinding Light={StaticResource Primary}, Dark={StaticResource PrimaryDark}}" />
                    <Setter Property="FontFamily" Value="OpenSansRegular"/>
                    <Setter Property="FontSize" Value="14"/>
                    <Setter Property="BorderWidth" Value="0"/>
                    <Setter Property="CornerRadius" Value="8"/>
                    <Setter Property="Padding" Value="14,10"/>
                    <Setter Property="MinimumHeightRequest" Value="44"/>
                    <Setter Property="MinimumWidthRequest" Value="44"/>
                    <Setter Property="VisualStateManager.VisualStateGroups">
                        <VisualStateGroupList>
                            <VisualStateGroup x:Name="CommonStates">
                                <VisualState x:Name="Normal" />
                                <VisualState x:Name="Disabled">
                                    <VisualState.Setters>
                                        <Setter Property="TextColor" Value="{AppThemeBinding Light={StaticResource Gray950}, Dark={StaticResource Gray200}}" />
                                        <Setter Property="BackgroundColor" Value="{AppThemeBinding Light={StaticResource Gray200}, Dark={StaticResource Gray600}}" />
                                    </VisualState.Setters>
                                </VisualState>
                                <VisualState x:Name="PointerOver" />
                            </VisualStateGroup>
                        </VisualStateGroupList>
                    </Setter>
                </Style>

                <Style TargetType="Label">
                    <Setter Property="TextColor" Value="{AppThemeBinding Light={StaticResource Black}, Dark={StaticResource White}}" />
                    <Setter Property="BackgroundColor" Value="Transparent" />
                    <Setter Property="FontFamily" Value="OpenSansRegular" />
                    <Setter Property="FontSize" Value="14" />
                    <Setter Property="VisualStateManager.VisualStateGroups">
                        <VisualStateGroupList>
                            <VisualStateGroup x:Name="CommonStates">
                                <VisualState x:Name="Normal" />
                                <VisualState x:Name="Disabled">
                                    <VisualState.Setters>
                                        <Setter Property="TextColor" Value="{AppThemeBinding Light={StaticResource Gray300}, Dark={StaticResource Gray600}}" />
                                    </VisualState.Setters>
                                </VisualState>
                            </VisualStateGroup>
                        </VisualStateGroupList>
                    </Setter>
                </Style>

                <Style TargetType="Label" x:Key="Headline">
                    <Setter Property="TextColor" Value="{AppThemeBinding Light={StaticResource MidnightBlue}, Dark={StaticResource White}}" />
                    <Setter Property="FontSize" Value="32" />
                    <Setter Property="HorizontalOptions" Value="Center" />
                    <Setter Property="HorizontalTextAlignment" Value="Center" />
                </Style>

                <Style TargetType="Label" x:Key="SubHeadline">
                    <Setter Property="TextColor" Value="{AppThemeBinding Light={StaticResource MidnightBlue}, Dark={StaticResource White}}" />
                    <Setter Property="FontSize" Value="24" />
                    <Setter Property="HorizontalOptions" Value="Center" />
                    <Setter Property="HorizontalTextAlignment" Value="Center" />
                </Style>

                <Style TargetType="Page" ApplyToDerivedTypes="True">
                    <Setter Property="Padding" Value="0"/>
                    <Setter Property="BackgroundColor" Value="{AppThemeBinding Light={StaticResource White}, Dark={StaticResource OffBlack}}" />
                </Style>

                <Style TargetType="Shell" ApplyToDerivedTypes="True">
                    <Setter Property="Shell.BackgroundColor" Value="{AppThemeBinding Light={StaticResource White}, Dark={StaticResource OffBlack}}" />
                    <Setter Property="Shell.ForegroundColor" Value="{AppThemeBinding Light={StaticResource Black}, Dark={StaticResource SecondaryDarkText}}" />
                    <Setter Property="Shell.NavBarHasShadow" Value="False" />
                </Style>

                <Style TargetType="NavigationPage">
                    <Setter Property="BarBackgroundColor" Value="{AppThemeBinding Light={StaticResource White}, Dark={StaticResource OffBlack}}" />
                    <Setter Property="BarTextColor" Value="{AppThemeBinding Light={StaticResource Gray200}, Dark={StaticResource White}}" />
                    <Setter Property="IconColor" Value="{AppThemeBinding Light={StaticResource Gray200}, Dark={StaticResource White}}" />
                </Style>

            </ResourceDictionary>

            """;

        public const string MainViewModel = """
            using System.Collections.ObjectModel;

            namespace MauiApp1.ViewModels;

            public class Person
            {
                public string Name { get; set; } = "";

                public int Age { get; set; }
            }

            public class MainViewModel
            {
                public string Greeting { get; set; } = "Hello";

                public Person Owner { get; } = new();

                public ObservableCollection<Person> People { get; } = [];

                public string Repeat(char c, int count) => new(c, count);
            }

            public static class Helper
            {
                public static string Shout(string text) => text.ToUpperInvariant();
            }

            """;

        /// <summary>A page of the app's own, compiled bindings through its x:DataType and a data template's, with values
        /// by platform, idiom and theme.</summary>
        public const string People = """
            <ContentPage x:Class="MauiApp1.PeoplePage"
                         xmlns:vm="clr-namespace:MauiApp1.ViewModels"
                         x:DataType="vm:MainViewModel"
                         Title="{Binding Greeting}">
                <ContentPage.Resources>
                    <Color x:Key="Accent">#512BD4</Color>
                </ContentPage.Resources>
                <Grid RowDefinitions="Auto,*" Padding="{OnPlatform iOS='0,20,0,0', Default='0'}">
                    <Label Text="{Binding Owner.Name}"
                           FontSize="{OnIdiom Phone=18, Tablet=24, Default=20}"
                           TextColor="{AppThemeBinding Light={StaticResource Primary}, Dark={StaticResource White}}" />
                    <CollectionView Grid.Row="1" ItemsSource="{Binding People}">
                        <CollectionView.ItemTemplate>
                            <DataTemplate x:DataType="vm:Person">
                                <HorizontalStackLayout Spacing="8">
                                    <Label Text="{Binding Name}" TextColor="{StaticResource Accent}" />
                                    <Label Text="{Binding Age}" />
                                </HorizontalStackLayout>
                            </DataTemplate>
                        </CollectionView.ItemTemplate>
                    </CollectionView>
                </Grid>
            </ContentPage>

            """;

        public const string PeopleCode = """
            namespace MauiApp1;

            public partial class PeoplePage : ContentPage
            {
                public PeoplePage()
                {
                    InitializeComponent();
                }
            }

            """;
    }
}
