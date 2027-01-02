using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App.Editors;
using Passenger.App;
using Passenger.App.CSharp;
using Passenger.App.Debugging;
using Passenger.App.Navigation;
using Passenger.App.Settings;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Dap;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Razor through the window, on a Blazor app made by <c>dotnet new blazor</c> with components of its own (one
/// with its code in a code-behind, Tally.razor.cs, and no <c>@code</c>) and a Razor Page: a component's colours and its
/// errors, completion of components, their parameters, HTML's elements and the C#, its tags closed as they are typed,
/// go to declaration from a tag, rename across markup and code, the code-behind's members completed, checked, found and
/// renamed from the markup and back, a JS interop call going to its JavaScript, and a Razor Page's errors and
/// completion. Each test opens its own window, on the server the last one left running, warm, and on the app as written
/// (<see cref="SharedProject"/>).</summary>
public sealed class RazorTests : IClassFixture<BlazorShop>
{
    private readonly BlazorShop app;

    public RazorTests(BlazorShop app)
    {
        this.app = app;
        app.Reset();
    }

    /// <summary>A component's markup and code are coloured, its tags described and completed, and an end tag written
    /// once however fast the keys come.</summary>
    [AvaloniaFact]
    public void A_components_markup_colours_completes_and_closes_its_tags()
    {
        MainWindow window = app.Open("Components/Pages/Counter.razor");
        AppSettings defaults = window.Settings;
        try
        {
            Flow.Step(nameof(A_component_shows_its_markup_and_code_in_their_colours_a_name_mistyped_in_its_code_block_as_an_error_and_reformat_lays_out_its_csharp), () =>
            {
                A_component_shows_its_markup_and_code_in_their_colours_a_name_mistyped_in_its_code_block_as_an_error_and_reformat_lays_out_its_csharp(window);
                ResetWindow(window, defaults);
            });
            Flow.Step(nameof(A_components_tag_is_described_and_goes_to_its_file_and_completion_offers_elements_components_parameters_and_the_code_blocks_members), () =>
            {
                A_components_tag_is_described_and_goes_to_its_file_and_completion_offers_elements_components_parameters_and_the_code_blocks_members(window);
                ResetWindow(window, defaults);
            });
            Flow.Step(nameof(A_start_tags_close_in_a_components_markup_writes_its_end_tag_and_a_generics_in_its_code_block_writes_none), () =>
            {
                A_start_tags_close_in_a_components_markup_writes_its_end_tag_and_a_generics_in_its_code_block_writes_none(window);
                ResetWindow(window, defaults);
            });
            Flow.Step(nameof(An_end_tag_typed_key_by_key_over_the_one_Razor_wrote_leaves_one_end_tag_however_fast_the_keys_come), () =>
                An_end_tag_typed_key_by_key_over_the_one_Razor_wrote_leaves_one_end_tag_however_fast_the_keys_come(window));
        }
        finally
        {
            RestoreSettings(window, defaults);
            window.Close();
            OpenWindows.CloseAll();
        }
    }

    /// <summary>A Razor file's outline is what the person wrote, wherever one is read: Structure lists its directives, the
    /// parameters it takes, its markup and its code, the code-behind's under its file; the bar over the code, or with it off the
    /// status bar's path, follows the caret through the markup; an agent's outline has the same; and a file half written, or one
    /// with no language server, shows nothing .NET makes of it.</summary>
    [AvaloniaFact]
    public void A_Razor_files_outline_is_what_the_person_wrote_wherever_it_is_read()
    {
        MainWindow window = app.Open("Components/Pages/Outlined.razor");
        AppSettings defaults = window.Settings;
        try
        {
            Flow.Step(nameof(Structure_lists_the_component_as_written), () => Structure_lists_the_component_as_written(window));
            Flow.Step(nameof(The_line_over_the_code_follows_the_markup), () => The_line_over_the_code_follows_the_markup(window));
            Flow.Step(nameof(What_a_code_block_declares_has_its_usages_counted_once), () => What_a_code_block_declares_has_its_usages_counted_once(window));
            Flow.Step(nameof(A_page_lists_its_model_and_its_handlers), () => A_page_lists_its_model_and_its_handlers(window));
        }
        finally
        {
            RestoreSettings(window, defaults);
            window.Close();
            OpenWindows.CloseAll();
        }
        Flow.Step(nameof(With_no_language_server_Structure_says_why), With_no_language_server_Structure_says_why);
    }

    private static IEnumerable<(int, string)> Outlined(MainWindow window) => window.StructureView.Rows.Select(static r => (r.Depth, r.Name));

    private void Structure_lists_the_component_as_written(MainWindow window)
    {
        window.ShowToolWindow(ToolWindowIds.Structure);
        Ui.WaitFor(() => window.StructureView.Rows.Count > 0, () => $"the component's outline, where Structure says {window.StructureView.Said}");
        (int, string)[] whole =
        [
            (0, "@page"), (0, "@rendermode"), (0, "Id"), (0, "Kind"), (0, "PageTitle"), (0, "div.grid"), (1, "if (apples is null)"), (1, "else"), (2, "foreach (string apple in apples)"),
            (3, "Greeting"), (0, "section#tail"), (1, "h2"), (0, "apples"), (0, "Pick(string)"), (0, "Outlined.razor.cs"), (1, "Picked()"),
        ];
        Assert.Equal(whole, Outlined(window));
        SymbolRow kind = window.StructureView.Rows.Single(static r => r.Name == "Kind");
        Assert.True(Path.GetFileName(kind.Path) == "Outlined.razor.cs" && kind.Where?.Shown == "Outlined.razor.cs", $"A parameter of the code-behind is said to be in {kind.Path}, {kind.Where?.Shown}");
        string said = Ui.Await(new Passenger.App.Mcp.PassengerTools(window).Outline(app.PathOf("Components/Pages/Outlined.razor")), "an agent's outline");
        Assert.Equal(whole.Select(static w => w.Item2), said.Split('\n').Select(l => whole.Select(static w => w.Item2).FirstOrDefault(n => l.TrimStart().StartsWith(n, StringComparison.Ordinal)) ?? l));

        // Half written, it is still the person's: what is whole stays, and nothing .NET's comes in.
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "<h2>The tail</h2>");
        window.KeyTextInput("<div class=\"half\"");
        Ui.Settle();
        Assert.True(whole[..12].All(w => Outlined(window).Contains(w)) && Outlined(window).Contains((0, "Pick(string)")) && !Outlined(window).Any(static r => r.Item2.StartsWith("BuildRenderTree", StringComparison.Ordinal)),
            $"With a tag half written, Structure lists {string.Join(", ", Outlined(window))}");
        Ui.Run(window, EditorActions.Undo);
        Ui.Settle();
    }

    private void The_line_over_the_code_follows_the_markup(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "<Greeting Na");
        string[] path = ["div.grid", "else", "foreach (string apple in apples)", "Greeting"];
        Ui.WaitFor(() => window.EditorArea.ActiveGroup.Navigation.Shown.SequenceEqual(path), () => $"the bar to follow the caret, where it shows {string.Join(" › ", window.EditorArea.ActiveGroup.Navigation.Shown)}");
        Ui.PlaceAfter(editor, "apples = [app");
        Ui.WaitFor(() => window.EditorArea.ActiveGroup.Navigation.Shown is ["Pick(string)"], () => $"the bar to name the method, where it shows {string.Join(" › ", window.EditorArea.ActiveGroup.Navigation.Shown)}");
        window.ApplySettings(window.Settings with { ShowNavigationBar = false });
        Ui.PlaceAfter(editor, "<Greeting Na");
        Ui.WaitFor(() => window.Breadcrumbs.TakeLast(4).SequenceEqual(path), () => $"the status bar's path to follow the caret, where it shows {string.Join(" › ", window.Breadcrumbs)}");
        window.ApplySettings(window.Settings with { ShowNavigationBar = true });
    }

    private void What_a_code_block_declares_has_its_usages_counted_once(MainWindow window)
    {
        // The markup, the block itself and the code-behind each use the field; a member's count is one, whichever half asks.
        window.OpenFile(app.PathOf("Components/Pages/Outlined.razor"));
        CodeEditor editor = window.EditorArea.CodeEditor;
        Counted("string[]? apples", 4);
        Counted("void Pick(", 0);
        Ui.PlaceAfter(editor, "<h2>The tail");
        window.KeyTextInput(" @apples");
        Counted("string[]? apples", 5);
        Ui.Run(window, EditorActions.Undo);
        Counted("string[]? apples", 4);
        window.OpenFile(app.PathOf("Components/Pages/Outlined.razor.cs"));
        editor = window.EditorArea.CodeEditor;
        Counted("int Picked(", 0);

        void Counted(string declared, int usages)
        {
            string said = Passenger.Languages.CSharp.SignpostDeclarations.Usages(usages, 0, false).Shown;
            Ui.WaitFor(() => Above(declared).Contains(said), () => $"{usages} usages over '{declared}', where the row over it says [{string.Join(", ", Above(declared))}]");
        }

        IEnumerable<string> Above(string declared)
        {
            TextSnapshot text = editor.Document.Snapshot;
            int line = text.GetLineFromOffset(text.ToString().IndexOf(declared, StringComparison.Ordinal));
            return editor.RowsAbove.Where(r => text.GetLineFromOffset(r.Offset) == line).SelectMany(static r => r.Words).Select(static w => w.Text);
        }
    }

    private void A_page_lists_its_model_and_its_handlers(MainWindow window)
    {
        window.OpenFile(app.PathOf("Pages/Hello.cshtml"));
        (int, string)[] whole = [(0, "@page"), (0, "@model"), (0, "h1"), (0, "Hello.cshtml.cs"), (1, "Greeting"), (1, "Count"), (1, "OnGet()")];
        Ui.WaitFor(() => Outlined(window).SequenceEqual(whole), () => $"the page's outline, where Structure lists {string.Join(", ", Outlined(window))}");
    }

    private void With_no_language_server_Structure_says_why()
    {
        MainWindow window = Ui.OpenFolder(app.Folder, languageServer: false);
        try
        {
            window.OpenFile(app.PathOf("Components/Pages/Outlined.razor"));
            window.ShowToolWindow(ToolWindowIds.Structure);
            Ui.WaitFor(() => window.StructureView.Said == Refusals.NoCSharp.Shown, () => $"Structure to say why it lists nothing, where it says {window.StructureView.Said} and lists {string.Join(", ", Outlined(window))}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A component's markup and code behind lead to, complete and rename each other's members, a JS interop call
    /// leads to its function, and Change Signature changes a component's calls.</summary>
    [AvaloniaFact]
    public void A_components_code_leads_to_and_renames_what_its_markup_names()
    {
        MainWindow window = app.Open("Pages/Hello.cshtml");
        AppSettings defaults = window.Settings;
        try
        {
            Flow.Step(nameof(A_razor_page_shows_a_mistyped_member_of_its_model_as_an_error_and_completes_the_models_members), () =>
            {
                A_razor_page_shows_a_mistyped_member_of_its_model_as_an_error_and_completes_the_models_members(window);
                ResetWindow(window, defaults);
            });
            Flow.Step(nameof(A_components_markup_goes_to_its_code_behinds_members_completes_them_and_its_parameters_and_shows_one_misspelt_as_an_error), () =>
            {
                A_components_markup_goes_to_its_code_behinds_members_completes_them_and_its_parameters_and_shows_one_misspelt_as_an_error(window);
                ResetWindow(window, defaults);
            });
            Flow.Step(nameof(Renaming_a_parameter_or_a_code_behinds_member_renames_it_in_the_markup_and_renaming_it_in_the_markup_renames_it_in_the_code_behind), () =>
            {
                Renaming_a_parameter_or_a_code_behinds_member_renames_it_in_the_markup_and_renaming_it_in_the_markup_renames_it_in_the_code_behind(window);
                ResetWindow(window, defaults);
            });
            Flow.Step(nameof(Go_to_declaration_from_a_js_interop_call_goes_to_its_function_in_the_collocated_script_the_apps_scripts_or_its_module), () =>
            {
                Go_to_declaration_from_a_js_interop_call_goes_to_its_function_in_the_collocated_script_the_apps_scripts_or_its_module(window);
                ResetWindow(window, defaults);
            });
            Flow.Step(nameof(Change_signature_of_a_method_a_component_calls_changes_each_call_in_its_markup_and_code_block_and_undo_puts_them_back), () =>
            {
                Change_signature_of_a_method_a_component_calls_changes_each_call_in_its_markup_and_code_block_and_undo_puts_them_back(window);
                ResetWindow(window, defaults);
            });
            Flow.Step(nameof(Introduce_parameter_passes_the_value_in_a_components_calls_and_call_hierarchy_names_the_programs_top_level_statements), () =>
            {
                Introduce_parameter_passes_the_value_in_a_components_calls_and_call_hierarchy_names_the_programs_top_level_statements(window);
                ResetWindow(window, defaults);
            });
            Flow.Step(nameof(Move_to_namespace_gives_a_component_using_the_type_a_using_of_its_new_namespace_and_its_written_namespace), () =>
                Move_to_namespace_gives_a_component_using_the_type_a_using_of_its_new_namespace_and_its_written_namespace(window));
        }
        finally
        {
            RestoreSettings(window, defaults);
            window.Close();
            OpenWindows.CloseAll();
            app.Reset();
        }
    }

    /// <summary>A component's markup and code in their colours, a name mistyped in its code block an error; and once put
    /// right, Reformat Code lays out the code block's C# and leaves the markup as it was.</summary>
    private void A_component_shows_its_markup_and_code_in_their_colours_a_name_mistyped_in_its_code_block_as_an_error_and_reformat_lays_out_its_csharp(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        Ui.WaitFor(() => KindOf(editor, "PageTitle") == TokenKind.Class, "the PageTitle component's tag in a type's colour, from Razor's colours");
        Assert.Equal(TokenKind.Tag, KindOf(editor, "<h1>"));
        Assert.Equal(TokenKind.AttributeName, KindOf(editor, "role"));
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "@code"));
        Assert.Equal(TokenKind.Keyword, KindOf(editor, "@onclick"));
        Assert.Equal(TokenKind.Field, KindOf(editor, "currentCount"));
        Assert.Equal(TokenKind.Method, KindOf(editor, "IncrementCount"));
        Assert.DoesNotContain(document.Markers, m => m.Kind == MarkerKind.Error);
        // The route @page gives is not named as the attribute parameter Razor's generated code passes it to.
        Assert.DoesNotContain(document.InlayHints, h => editor.Document.Snapshot.GetLineFromOffset(h.Offset) == 0);
        string text = editor.Document.Snapshot.ToString();
        int start = text.IndexOf("<button", StringComparison.Ordinal) + 1;
        editor.Selections = SelectionSet.Single(start + 3);
        Ui.Settle();
        Assert.Equal(text.IndexOf("</button>", StringComparison.Ordinal) + 2, editor.MatchedBraces?.Matching.Start);

        int typo = editor.Document.Snapshot.ToString().IndexOf("currentCount++", StringComparison.Ordinal);
        editor.ApplyEdits([new TextEdit(typo, "currentCount".Length, "currentCont")]);
        Ui.WaitFor(() => document.Markers.Any(m => m.Kind == MarkerKind.Error), "the squiggle under the name mistyped in @code");
        Marker error = Assert.Single(document.Markers, m => m.Kind == MarkerKind.Error);
        Assert.Equal("currentCont", editor.Document.Snapshot.GetText(error.Range.Start, error.Range.Length));
        Assert.StartsWith("CS0103:", error.Message, StringComparison.Ordinal);
        editor.ApplyEdits([new TextEdit(typo, "currentCont".Length, "currentCount")]);
        Ui.WaitFor(() => !document.Markers.Any(m => m.Kind == MarkerKind.Error), "the squiggle to go once the name is put right");

        string before = editor.Document.Snapshot.ToString();
        string field = "    private int currentCount = 0;";
        int at = before.IndexOf(field, StringComparison.Ordinal);
        editor.ApplyEdits([new TextEdit(at, field.Length, "private   int currentCount=0;")]);
        Ui.Settle();
        Ui.Run(window, AppActions.Reformat);
        Ui.WaitFor(() => editor.Document.Snapshot.ToString() == before, "the code block laid out again as the template had it");
    }

    /// <summary>Resting on a component's tag describes it and Go to Declaration opens its razor file; completion offers the
    /// elements and components after a tag's bracket, a component's parameters and the code block's members.</summary>
    private void A_components_tag_is_described_and_goes_to_its_file_and_completion_offers_elements_components_parameters_and_the_code_blocks_members(MainWindow window)
    {
        Open(window, "Components/Pages/Home.razor");
        CodeEditor editor = window.EditorArea.CodeEditor;
        int tag = editor.Document.Snapshot.ToString().IndexOf("<Greeting", StringComparison.Ordinal) + 3;
        Ui.RestOn(editor, tag);
        Ui.WaitFor(() => window.Assist.HoverText is not null, "the hover card on the component's tag");
        Assert.Contains("Shop.Components.Greeting", window.Assist.HoverText, StringComparison.Ordinal);

        Ui.PlaceAfter(editor, "<Gree");
        Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
        Ui.Settle();
        Assert.Equal("Greeting.razor", window.EditorArea.Active?.Name);

        window.OpenFile(app.PathOf("Components/Pages/Home.razor"));
        Ui.Settle();
        editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "<PageTitle>Home</PageTitle>\n");
        window.KeyTextInput("<");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Greeting"), "the app's own component among what a '<' offers");
        Assert.Contains("div", window.Assist.CompletionLabels);
        Assert.Contains("PageTitle", window.Assist.CompletionLabels);
        window.KeyTextInput("Gree");
        Ui.Settle();
        Assert.Equal("Greeting", window.Assist.CompletionLabels.FirstOrDefault());
        Ui.Press(window, "ENTER");
        Assert.Equal("<Greeting", editor.Document.Snapshot.GetLineText(3));

        window.KeyTextInput(" ");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Times"), "the component's parameters");
        Assert.Contains("Name", window.Assist.CompletionLabels);
        window.KeyTextInput("Ti");
        Ui.Settle();
        Assert.Equal("Times", window.Assist.CompletionLabels.FirstOrDefault());
        Ui.Press(window, "ENTER");
        Assert.Equal("<Greeting Times=\"\"", editor.Document.Snapshot.GetLineText(3));
        Assert.Equal(new TextPosition(3, "<Greeting Times=\"".Length), editor.CaretPosition);

        window.KeyTextInput("2");
        Ui.PlaceAfter(editor, "Times=\"2\"");
        window.KeyTextInput(" @");
        Ui.Settle();
        window.KeyTextInput("ke");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "@key", "Razor's directive attributes, narrowed by what is typed");
        Ui.Press(window, "ENTER");
        Assert.Equal("<Greeting Times=\"2\" @key=\"\"", editor.Document.Snapshot.GetLineText(3));
        Assert.Equal(new TextPosition(3, "<Greeting Times=\"2\" @key=\"".Length), editor.CaretPosition);

        // Each name in a tag's list is a component's or an element's own, found by its words, its namespace beside it.
        Ui.PlaceAfter(editor, "@key=\"");
        window.KeyTextInput("1\" />\n<");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("button"), "HTML's elements among what a '<' offers");
        Assert.True(window.Assist.CompletionLabels.All(l => !l.Contains('.', StringComparison.Ordinal) && !l.Contains(' ', StringComparison.Ordinal)),
            $"A tag's list shows more than names: {string.Join(", ", window.Assist.CompletionLabels.Where(l => l.Contains('.', StringComparison.Ordinal) || l.Contains(' ', StringComparison.Ordinal)))}");
        window.KeyTextInput("bu");
        Ui.Settle();
        Assert.True(window.Assist.CompletionLabels.FirstOrDefault() == "button" && !window.Assist.CompletionLabels.Contains("Router"), $"'bu' finds {string.Join(", ", window.Assist.CompletionLabels)}");
        Ui.Press(window, "ENTER");

        // The events people handle come before the rest, which follow by name.
        window.KeyTextInput(" @");
        Ui.Settle();
        window.KeyTextInput("onc");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("@oncut"), "the events that start so");
        List<string> events = [.. window.Assist.CompletionLabels.Where(l => l.StartsWith("@onc", StringComparison.Ordinal))];
        Assert.Equal(["@onclick", "@onchange"], events.Take(2));
        Assert.Equal(events.Skip(2).Order(StringComparer.Ordinal), events.Skip(2));
        Ui.Press(window, "ESCAPE");

        window.OpenFile(app.PathOf("Components/Pages/Counter.razor"));
        Ui.Settle();
        editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "currentCount++;");
        window.KeyTextInput(" c");
        Ui.Settle();
        window.KeyTextInput("urr");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "currentCount", "the code block's field, completed in C#");
    }

    /// <summary>Typed a key at a time, as a person types: a start tag's '>' in a component's markup writes its end tag
    /// after the caret, which one Undo takes away; "&lt;/" then writes the open element's name; a void element closes
    /// itself; a generic's '>' in the code block writes nothing; and the setting that closes tags turns it off.</summary>
    private void A_start_tags_close_in_a_components_markup_writes_its_end_tag_and_a_generics_in_its_code_block_writes_none(MainWindow window)
    {
        Open(window, "Components/Greeting.razor");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "<p>Hello, @Name!</p>\n");
        TypeEach(window, "<section>");
        Ui.WaitFor(() => XamlTests.CaretLine(editor) == "<section>|</section>", () => $"Razor's end tag after the caret; the line reads {XamlTests.CaretLine(editor)}");
        Ui.Run(window, EditorActions.Undo);
        Ui.Settle();
        Assert.Equal("<section>|", XamlTests.CaretLine(editor));
        TypeEach(window, "</");
        Ui.WaitFor(() => XamlTests.CaretLine(editor) == "<section></section>|", () => $"the open element's name after its \"</\"; the line reads {XamlTests.CaretLine(editor)}");
        TypeEach(window, "<br>");
        Ui.WaitFor(() => XamlTests.CaretLine(editor) == "<section></section><br />|", () => $"the void element closed in itself; the line reads {XamlTests.CaretLine(editor)}");

        Ui.PlaceAfter(editor, "public int Times { get; set; }");
        editor.ApplyEdits([new TextEdit(editor.Selections.Primary.Caret, 0, "\n\n    private readonly List")], SelectionSet.Single(editor.Selections.Primary.Caret + "\n\n    private readonly List".Length));
        Ui.Settle();
        TypeEach(window, "<int>");
        Assert.Equal("    private readonly List<int>|", XamlTests.CaretLine(editor));

        window.ApplySettings(window.Settings with { CloseTags = false });
        Ui.PlaceAfter(editor, "<br />");
        TypeEach(window, "<b>");
        Assert.Equal("<section></section><br /><b>|", XamlTests.CaretLine(editor));
    }

    /// <summary>Typed without a pause, so no answer of Razor's lands between the keys: the end tag Razor wrote is passed all
    /// the same, its text left one end tag with the caret after it.</summary>
    private void An_end_tag_typed_key_by_key_over_the_one_Razor_wrote_leaves_one_end_tag_however_fast_the_keys_come(MainWindow window)
    {
        Open(window, "Components/Greeting.razor");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "<p>Hello, @Name!</p>\n");
        TypeEach(window, "<section>");
        Ui.WaitFor(() => XamlTests.CaretLine(editor) == "<section>|</section>", () => $"Razor's end tag after the caret; the line reads {XamlTests.CaretLine(editor)}");
        foreach (char c in "x</section>")
        {
            window.KeyTextInput(c.ToString());
        }
        Ui.Settle();
        Assert.Equal("<section>x</section>|", XamlTests.CaretLine(editor));
    }

    private static void TypeEach(MainWindow window, string text)
    {
        foreach (char c in text)
        {
            window.KeyTextInput(c.ToString());
        }
        Ui.Settle();
    }

    private void A_razor_page_shows_a_mistyped_member_of_its_model_as_an_error_and_completes_the_models_members(MainWindow window)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        Ui.WaitFor(() => document.Markers.Any(m => m.Kind == MarkerKind.Error), "the squiggle under the model's member mistyped");
        Marker error = Assert.Single(document.Markers, m => m.Kind == MarkerKind.Error);
        Assert.Equal("Cont", editor.Document.Snapshot.GetText(error.Range.Start, error.Range.Length));
        Assert.StartsWith("CS1061:", error.Message, StringComparison.Ordinal);

        Ui.PlaceAfter(editor, "<h1>@Model.");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Count"), "the model's members after @Model.");
        Assert.Contains("Greeting", window.Assist.CompletionLabels);
    }

    /// <summary>Go to Declaration from a component's markup opens its code-behind at the member; the markup completes the
    /// code-behind's members and parameters and shows one misspelt as an error; the code-behind's counts list its uses in
    /// markup, a component's its tags, as Show Usages does.</summary>
    private void A_components_markup_goes_to_its_code_behinds_members_completes_them_and_its_parameters_and_shows_one_misspelt_as_an_error(MainWindow window)
    {
        Open(window, "Components/Pages/Tally.razor");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.WaitFor(() => KindOf(editor, "AddClick") == TokenKind.Method, "the server's colours on the markup");
        Ui.PlaceAfter(editor, "@onclick=\"AddC");
        Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
        Ui.WaitFor(() => window.EditorArea.Active?.Name == "Tally.razor.cs", "the code-behind opened at the method");
        Assert.Equal(new TextPosition(11, "    private void ".Length), window.EditorArea.CodeEditor.CaretPosition);

        editor = window.EditorArea.CodeEditor;
        Ui.WaitFor(() => editor.RowAbovePoint(11, 0, 0) is not null, "AddClick's usage count");
        Ui.Click(editor, editor.RowAbovePoint(11, 0, 0)!.Value);
        Ui.WaitFor(() => window.Assist.AtLine is UsagesPopup, "the uses of AddClick from its signpost");
        Usage usage = Assert.Single(((UsagesPopup)window.Assist.AtLine!).Rows);
        Assert.Equal(app.Named("Components/Pages/Tally.razor"), usage.Path);
        Assert.False(usage.Generated);
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => window.EditorArea.Active?.Name == "Tally.razor", "the signpost leading back to the markup");
        Assert.Equal(new TextPosition(6, "<button class=\"btn btn-primary\" @onclick=\"".Length), window.EditorArea.CodeEditor.CaretPosition);
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "@cli");
        Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
        Ui.WaitFor(() => window.EditorArea.Active?.Name == "Tally.razor.cs", "the code-behind opened at the field");
        Assert.Equal(new TextPosition(9, "    private int ".Length), window.EditorArea.CodeEditor.CaretPosition);

        window.OpenFile(app.PathOf("Components/Pages/Tally.razor"));
        Ui.Settle();
        editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        Ui.WaitFor(() => KindOf(editor, "clicks") == TokenKind.Field, "the code-behind's field in the markup coloured as a field");
        Assert.Equal(TokenKind.Method, KindOf(editor, "AddClick"));
        Assert.Equal(TokenKind.Property, KindOf(editor, "Start"));
        Assert.DoesNotContain(document.Markers, m => m.Kind == MarkerKind.Error);

        int used = editor.Document.Snapshot.ToString().IndexOf("@clicks", StringComparison.Ordinal) + 1;
        editor.ApplyEdits([new TextEdit(used, "clicks".Length, "clciks")]);
        Ui.WaitFor(() => document.Markers.Any(m => m.Kind == MarkerKind.Error), "the squiggle under the code-behind's field misspelt in the markup");
        Marker error = Assert.Single(document.Markers, m => m.Kind == MarkerKind.Error);
        Assert.Equal("clciks", editor.Document.Snapshot.GetText(error.Range.Start, error.Range.Length));
        Assert.StartsWith("CS0103:", error.Message, StringComparison.Ordinal);
        editor.ApplyEdits([new TextEdit(used, "clciks".Length, "clicks")]);
        Ui.WaitFor(() => !document.Markers.Any(m => m.Kind == MarkerKind.Error), "the squiggle to go once the field's name is put right");

        Ui.PlaceAfter(editor, "<p>Clicks: @clicks</p>\n");
        window.KeyTextInput("<p>@");
        Ui.Settle();
        window.KeyTextInput("cli");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "clicks", "the code-behind's field among what the markup's C# offers");
        Ui.Press(window, "ENTER");
        Assert.Equal("<p>@clicks", editor.Document.Snapshot.GetLineText(5));
        window.KeyTextInput(" @");
        Ui.Settle();
        window.KeyTextInput("Add");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "AddClick", "the code-behind's method among what the markup's C# offers");
        Ui.Press(window, "ESCAPE");

        window.OpenFile(app.PathOf("Components/Pages/Home.razor"));
        Ui.Settle();
        editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "<Greeting Name=\"Ada\" />\n");
        window.KeyTextInput("<Tally ");
        Ui.Run(window, AppActions.Complete);
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Start"), "the code-behind's [Parameter] among the component's attributes");
        Ui.Press(window, "ESCAPE");
        window.KeyTextInput("Start=\"3\" />");

        // The parameter set by the tag is used by code Razor writes of it: its count lists Show Usages' places but its declaration.
        window.OpenFile(app.PathOf("Components/Pages/Tally.razor.cs"));
        editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "public int Sta");
        Ui.Run(window, AppActions.ShowUsages);
        Ui.WaitFor(() => window.Assist.AtLine is UsagesPopup popup && popup.Rows.Count == 4, () => $"Show Usages of Start, the tag's among them ({window.Status})");
        string[] shown = [.. Listed().Where(place => place != "Tally.razor.cs:8")];
        Ui.Press(window, "ESCAPE");
        Ui.WaitFor(() => editor.RowAbovePoint(6, 0, 0) is not null, "Start's usage count");
        Ui.Click(editor, editor.RowAbovePoint(6, 0, 0)!.Value);
        Ui.WaitFor(() => window.Assist.AtLine is UsagesPopup, () => $"the uses of Start from its count ({window.Status})");
        string[] counted = Listed();
        Assert.True(counted.SequenceEqual(shown), $"Start's count lists [{string.Join(", ", counted)}], where Show Usages lists [{string.Join(", ", shown)}]");
        Ui.Press(window, "ESCAPE");

        // The component's count takes its tags, hidden code as Razor writes them (#3229), one typed elsewhere as it shows again (#3230).
        Ui.WaitFor(() => Said(4) == "1 usage", () => $"Tally's count of its tag in Home, where it says '{Said(4)}'");
        window.OpenFile(app.PathOf("Components/Pages/Styled.razor"));
        Ui.Settle();
        editor = window.EditorArea.CodeEditor;
        editor.ApplyEdits([new TextEdit(editor.Document.Snapshot.Length, 0, "\n<Tally />\n")]);
        Ui.Settle();
        window.OpenFile(app.PathOf("Components/Pages/Tally.razor.cs"));
        editor = window.EditorArea.CodeEditor;
        Ui.WaitFor(() => Said(4) == "2 usages", () => $"Tally's count once its tag was typed in Styled too, where it says '{Said(4)}'");
        Ui.Click(editor, editor.RowAbovePoint(4, 0, 0)!.Value);
        Ui.WaitFor(() => window.Assist.AtLine is UsagesPopup, () => $"the uses of Tally from its count ({window.Status})");
        counted = Listed();
        Assert.True(counted.Select(place => place.Split(':')[0]).Order(StringComparer.Ordinal).SequenceEqual(["Home.razor", "Styled.razor"]),
            $"Tally's count lists [{string.Join(", ", counted)}], where its tags in Home and Styled use it");

        string[] Listed() => [.. ((UsagesPopup)window.Assist.AtLine!).Rows.Select(r => $"{Path.GetFileName(r.Path)}:{r.Line + 1}{(r.Generated ? " generated" : "")}")];

        string Said(int line) => string.Join(" / ", editor.RowsAbove.Where(r => editor.Document.Snapshot.GetLineFromOffset(r.Offset) == line).SelectMany(r => r.Words).Select(w => w.Text));
    }

    /// <summary>Renaming a component's parameter renames it where the markup sets it; renaming a code-behind's member renames
    /// it in the markup, and renaming one in the markup renames it in the code-behind.</summary>
    private void Renaming_a_parameter_or_a_code_behinds_member_renames_it_in_the_markup_and_renaming_it_in_the_markup_renames_it_in_the_code_behind(MainWindow window)
    {
        Open(window, "Components/Pages/Home.razor");
        OpenDocument page = window.EditorArea.Active!;
        window.OpenFile(app.PathOf("Components/Greeting.razor"));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "public string Na");
        Ui.Run(window, AppActions.Rename);
        Ui.WaitFor(() => window.Assist.Renaming == "Name", "the rename box on the parameter");
        window.KeyTextInput("Person");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => page.Text.Snapshot.ToString().Contains("<Greeting Person=\"Ada\"", StringComparison.Ordinal),
            "the page that sets the parameter to set it by its new name");
        string renamed = editor.Document.Snapshot.ToString();
        Assert.Contains("public string Person { get; set; }", renamed, StringComparison.Ordinal);
        Assert.Contains("Hello, @Person!", renamed, StringComparison.Ordinal);

        window.OpenFile(app.PathOf("Components/Pages/Tally.razor"));
        Ui.Settle();
        OpenDocument markup = window.EditorArea.Active!;
        window.OpenFile(app.PathOf("Components/Pages/Tally.razor.cs"));
        Ui.Settle();
        editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "private int cli");
        Ui.Run(window, AppActions.Rename);
        Ui.WaitFor(() => window.Assist.Renaming == "clicks", "the rename box on the field");
        window.KeyTextInput("taps");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => markup.Text.Snapshot.ToString().Contains("<p>Clicks: @taps</p>", StringComparison.Ordinal),
            "the markup that shows the field to show it by its new name");
        Assert.Contains("taps++;", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

        window.OpenFile(app.PathOf("Components/Pages/Tally.razor"));
        Ui.Settle();
        OpenDocument code = window.EditorArea.Documents.First(d => d.Name == "Tally.razor.cs");
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "@onclick=\"AddC");
        Ui.Run(window, AppActions.Rename);
        Ui.WaitFor(() => window.Assist.Renaming == "AddClick", "the rename box on the method in the markup");
        window.KeyTextInput("Tap");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => code.Text.Snapshot.ToString().Contains("private void Tap()", StringComparison.Ordinal),
            "the code-behind to declare the method by the name given in the markup");
        Assert.Contains("@onclick=\"Tap\"", markup.Text.Snapshot.ToString(), StringComparison.Ordinal);
    }

    /// <summary>Change Signature of a C# method a component calls, in its markup, in its code block and inside another call's
    /// argument, changes each call in the .razor as it does a C# file's, the status bar counting the component, and one Undo
    /// puts them back: left as they were, the component would no longer build, with nothing said.</summary>
    private void Change_signature_of_a_method_a_component_calls_changes_each_call_in_its_markup_and_code_block_and_undo_puts_them_back(MainWindow window)
    {
        string priced = app.PathOf("Components/Pages/Priced.razor");
        Open(window, "Components/Rates.cs");
        List<(string Title, string Text)> asked = RefactoringDialogsTests.Answer(window);
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "int O");
        Ui.Run(window, AppActions.ChangeSignature);
        ChangeSignatureDialog dialog = RefactoringDialogsTests.Shown<ChangeSignatureDialog>(window, "Change Signature");
        Ui.Click(dialog.Parameters[1].NameBox);
        Ui.Click(dialog.UpButton);
        Assert.Equal("public static int Of(int rate, int amount)", dialog.Preview);
        RefactoringDialogsTests.Next(dialog);

        Assert.Equal(BlazorShop.PricedMarkup.Replace("Rates.Of(2, 3)", "Rates.Of(3, 2)", StringComparison.Ordinal).Replace("Rates.Of(Rates.Of(1, 2), 2)", "Rates.Of(2, Rates.Of(2, 1))", StringComparison.Ordinal),
            File.ReadAllText(priced));
        Assert.StartsWith("Changed the signature of Rates.Of in 2 files", window.Status, StringComparison.Ordinal);
        window.EditorArea.CodeEditor.Focus();
        Ui.Run(window, EditorActions.Undo);
        Assert.Equal([("Undo", "Undo Change Signature? It changes Rates.cs and Priced.razor.")], asked);
        Assert.Equal(BlazorShop.PricedMarkup, File.ReadAllText(priced));
        string ratesPath = app.PathOf("Components/Rates.cs");
        if (File.ReadAllText(ratesPath) != BlazorShop.RatesCode)
        {
            File.WriteAllText(ratesPath, BlazorShop.RatesCode);
        }
    }

    /// <summary>Introduce Parameter, the calls passing the value, changes a component's calls in its markup and code block as
    /// it does the program's, in the .razor the code Razor makes of it maps them to, where it waited and refused naming a file
    /// of that code no disk holds; and Call Hierarchy names the program's top-level statements as the debugger does.</summary>
    private void Introduce_parameter_passes_the_value_in_a_components_calls_and_call_hierarchy_names_the_programs_top_level_statements(MainWindow window)
    {
        const string Priced = "@page \"/priced\"\n\n<p>@Rates.Of(2)</p>\n\n@code {\n    private int Twice() => Rates.Of(4);\n}\n";
        const string IntroRates = "namespace Shop.Components;\n\npublic static class Rates\n{\n    public static int Of(int amount) => amount * 3;\n}\n";
        string ratesPath = app.PathOf("Components/Rates.cs");
        string priced = app.PathOf("Components/Pages/Priced.razor");
        string programPath = app.PathOf("Program.cs");
        string originalRates = File.ReadAllText(ratesPath);
        string originalPriced = File.ReadAllText(priced);
        string originalProgram = File.ReadAllText(programPath);
        string program = originalProgram + "\nConsole.WriteLine(Shop.Components.Rates.Of(5));\n";
        try
        {
            File.WriteAllText(ratesPath, IntroRates);
            File.WriteAllText(priced, Priced);
            File.WriteAllText(programPath, program);
            ProblemsTests.WaitHeld(window, [(ratesPath, IntroRates), (priced, Priced), (programPath, program)]);
            Open(window, "Components/Rates.cs");
            CodeEditor editor = window.EditorArea.CodeEditor;
            editor.Focus();
            CodeEditsTests.Choose(editor, "3;", length: 1);
            Ui.Run(window, AppActions.IntroduceParameter);
            Ui.WaitFor(() => window.Assist.Offered.Count > 0, "Introduce Parameter's choices");
            CodeEditsTests.PickTitled(window, "Introduce parameter for '3'");
            Ui.WaitFor(() => window.Assist.Offered.Any(o => o.Contains("call sites", StringComparison.Ordinal)), "how the parameter is to be passed");
            CodeEditsTests.PickTitled(window, window.Assist.Offered.First(o => o.Contains("call sites", StringComparison.Ordinal)));
            Ui.WaitFor(() => File.ReadAllText(priced) != Priced, () => $"Introduce Parameter to change Priced.razor's calls; the status bar says {window.Status}");
            Assert.Equal(Priced.Replace("Rates.Of(2)", "Rates.Of(2, 3)", StringComparison.Ordinal).Replace("Rates.Of(4)", "Rates.Of(4, 3)", StringComparison.Ordinal), File.ReadAllText(priced));
            Assert.Contains("Console.WriteLine(Shop.Components.Rates.Of(5, 3));", File.ReadAllText(programPath), StringComparison.Ordinal);

            Ui.PlaceAfter(editor, "int O");
            Assert.Null(Ui.Await(window.ShowCallHierarchyAsync(), "the call hierarchy"));
            List<string> callers = [.. window.Hierarchy.Rows.Where(r => r.Depth == 1).Select(r => r.Node.Name.English)];
            Assert.True(callers.Contains("Program (top-level statements)") && !callers.Any(c => c.Contains("<top-level", StringComparison.Ordinal)),
                $"Call Hierarchy's callers of Rates.Of: {string.Join("; ", callers)}");
        }
        finally
        {
            foreach (OpenDocument open in window.EditorArea.Documents.ToList())
            {
                window.EditorArea.CloseDeleted(open);
            }
            window.EditorArea.CloseAll();
            File.WriteAllText(ratesPath, originalRates);
            File.WriteAllText(priced, originalPriced);
            File.WriteAllText(programPath, originalProgram);
            ProblemsTests.WaitHeld(window, [(ratesPath, originalRates), (priced, originalPriced), (programPath, originalProgram)]);
        }
    }

    /// <summary>Move to Namespace of a type a component names gives the component a using of the namespace it moves to beside
    /// the one it had, and its name written with its namespace the new namespace: left as they were, the component would no
    /// longer build, with nothing said. Go to Declaration from the component's use still reaches the type.</summary>
    private void Move_to_namespace_gives_a_component_using_the_type_a_using_of_its_new_namespace_and_its_written_namespace(MainWindow window)
    {
        string sale = app.PathOf("Components/Pages/Sale.razor");
        Open(window, "Components/Coupon.cs");
        List<(string Title, string Text)> asked = RefactoringDialogsTests.Answer(window);
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "class Coup");
        Ui.Run(window, AppActions.Move);
        Ui.Press(window, "DOWN");
        Ui.Press(window, "ENTER");
        MoveTypeDialog dialog = RefactoringDialogsTests.Shown<MoveTypeDialog>(window, "Move to Namespace");
        dialog.TargetBox.Focus();
        dialog.TargetBox.SelectAll();
        dialog.KeyTextInput("Shop.Deals");
        RefactoringDialogsTests.Next(dialog);

        Assert.Equal(BlazorShop.SaleMarkup.Replace("@using Shop.Models\n", "@using Shop.Models\n@using Shop.Deals\n", StringComparison.Ordinal)
            .Replace("new Shop.Models.Coupon()", "new Shop.Deals.Coupon()", StringComparison.Ordinal), File.ReadAllText(sale));
        Assert.StartsWith("Moved class Coupon to namespace Shop.Deals", window.Status, StringComparison.Ordinal);
        window.OpenFile(sale);
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "readonly Coup");
        Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
        Ui.WaitFor(() => window.EditorArea.Active?.Path == app.Named("Components/Coupon.cs"), () => $"Go to Declaration from the component's Coupon to reach the type "
            + $"in its new namespace; the window shows {window.EditorArea.Active?.Path} and the status bar said: {window.Status}");
        Assert.Contains("namespace Shop.Deals;", window.EditorArea.Active!.Text.Snapshot.ToString(), StringComparison.Ordinal);
    }

    /// <summary>Go to Declaration from a JS interop call's identifier in a component lands on the JavaScript function: one
    /// its collocated script declares there first, one only the app's scripts declare in them; from a call on a module
    /// imported by its path, in that module, whichever overload imported it; and from the import's path, on the module's file.</summary>
    private void Go_to_declaration_from_a_js_interop_call_goes_to_its_function_in_the_collocated_script_the_apps_scripts_or_its_module(MainWindow window)
    {
        Open(window, "Components/Pages/Bell.razor");
        string bell = app.Named("Components/Pages/Bell.razor");
        string script = app.Named("Components/Pages/Bell.razor.js");
        Goes(window, bell, "InvokeVoidAsync(\"ri", script, "export function ring(times) {", "the collocated script's ring");
        Goes(window, bell, "InvokeVoidAsync(\"gr", app.Named("wwwroot/js/site.js"), "function greet(name) {", "site.js's greet, which no collocated script declares");
        Goes(window, bell, "InvokeVoidAsync(\"hu", script, "export function hush() {", "the imported module's hush");
        Goes(window, bell, "\"./Components/Pa", script, "// Rings the bell, and hushes it.", "the module the import's path names");
        Goes(window, bell, "tower.InvokeVoidAsync(\"ri", app.Named("wwwroot/js/tower.js"), "export function ring(times) {", "the ring of the module imported with a cancellation token");

        static void Goes(MainWindow window, string from, string after, string to, string line, string what)
        {
            window.OpenFile(from);
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            Ui.PlaceAfter(editor, after);
            Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
            Ui.WaitFor(() => window.EditorArea.Active?.Path == to, () => $"Go to Declaration to reach {what}; the window shows {window.EditorArea.Active?.Path} and the status bar said: {window.Status}");
            editor = window.EditorArea.CodeEditor;
            Assert.Equal(line, editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line));
        }
    }

    /// <summary>With analyzers told to read generated code as a person's, a component's hints are those about what is written in it:
    /// its own needless suppression, cast and value, and the one using neither half of its C# needs; never the directives and suppressions
    /// Razor writes of its own, nor a using only its markup, its code or a component's tag needs (#4354).</summary>
    [AvaloniaFact]
    public void Hints_about_the_csharp_made_of_a_component_stay_out_of_it_where_generated_code_is_analysed()
    {
        string folder = TestFolders.Create("razor-hints-");
        TestFolders.Write(folder, "Shop.csproj", "<Project Sdk=\"Microsoft.NET.Sdk.Web\">\n  <PropertyGroup>\n    <TargetFramework>net11.0</TargetFramework>\n    <Nullable>enable</Nullable>\n"
            + "    <ImplicitUsings>enable</ImplicitUsings>\n  </PropertyGroup>\n</Project>\n");
        TestFolders.Write(folder, "Program.cs", "WebApplication.CreateBuilder(args).Build().Run();\n");
        TestFolders.Write(folder, ".globalconfig", "is_global = true\ngenerated_code = false\n");
        TestFolders.Write(folder, "Parts/Basket.razor", "<p>Basket</p>\n");
        string[] lines =
        [
            "@using System.Globalization", "@using System.Text.Json", "@using Microsoft.AspNetCore.Components.Web", "@using Shop.Parts", "@inject NavigationManager Navigation", "",
            "<button @onclick=\"Add\">@JsonSerializer.Serialize(count)</button>", "<p>@Navigation.Uri</p>", "<Basket />", "",
            "@code {", "    private int count;", "", "    private void Add(MouseEventArgs args)", "    {",
            "#pragma warning disable CS0168", "        string said = (string)\"a\";", "#pragma warning restore CS0168", "        count += said.Length;", "    }", "}", "",
        ];
        TestFolders.Write(folder, "Asked.razor", string.Join('\n', lines));
        string[] block = ["<p>Spare</p>", "@{", "    int spare = 3;", "}", ""];
        TestFolders.Write(folder, "Spare.razor", string.Join('\n', block));
        MainWindow window = Ui.OpenFolder(folder);
        try
        {
            Passenger.App.Mcp.PassengerTools agent = new(window);
            string answer = string.Empty;
            (string Code, string Line)[] Said(string file, string[] written)
            {
                answer = System.Text.Json.JsonSerializer.Serialize(Ui.Await(agent.Diagnostics(file), $"{file}'s problems", TimeSpan.FromMinutes(2)), System.Text.Json.JsonSerializerOptions.Web);
                return [.. System.Text.Json.JsonDocument.Parse(answer).RootElement.EnumerateArray().Select(p => (p.GetProperty("code").GetString()!, written[p.GetProperty("line").GetInt32() - 1].Trim()))];
            }
            (string Code, string Line)[] said = Said("Asked.razor", lines);
            Assert.Contains(("IDE0004", "string said = (string)\"a\";"), said);
            Assert.Contains(("IDE0079", "#pragma warning disable CS0168"), said);
            Assert.Contains(("IDE0005", "@using System.Globalization"), said);
            Assert.True(said.All(p => p.Code != "IDE0005" || p.Line == lines[0]) && said.All(p => p.Code != "IDE0079" || p.Line.StartsWith("#pragma", StringComparison.Ordinal))
                && said.All(p => p.Code != "IDE0241"), $"A component whose generated code is analysed is told of what Razor wrote, or of a using it needs: {answer}");
            said = Said("Spare.razor", block);
            Assert.True(said.Any(p => p.Code == "IDE0059") && said.All(p => p.Line == block[2].Trim()), $"A component with a value nothing reads in a block of its markup is told: {answer}");
        }
        finally
        {
            window.Close();
        }
    }

    private void Open(MainWindow window, string file)
    {
        Assert.Null(window.OpenFile(app.PathOf(file)));
        window.EditorArea.CodeEditor.Focus();
        Ui.Settle();
    }

    /// <summary>Dismisses popups, restores settings and discards unsaved tabs on the shared window between steps.</summary>
    private void ResetWindow(MainWindow window, AppSettings defaults)
    {
        Ui.ResetPrompts(window);
        window.MouseMove(new Point(1, 1), Avalonia.Input.RawInputModifiers.None);
        window.Assist.Dismiss(window);
        for (int i = 0; i < 4 && (window.IsPopupOpen || window.OpenContextMenu is not null || window.Assist.IsCompletionOpen
            || window.Assist.HoverCard is not null || window.Assist.SignatureCard is not null || window.Assist.Offered.Count > 0 || window.Assist.Renaming is not null); i++)
        {
            Ui.Press(window, "ESCAPE");
        }
        window.DockHost.Hide(ToolWindowIds.Hierarchy);
        window.DockHost.Hide(ToolWindowIds.Problems);
        window.DockHost.Hide(ToolWindowIds.Find);
        List<(string Path, string Text)> dirty = [];
        foreach (OpenDocument open in window.EditorArea.Documents.ToList())
        {
            if (open.Text.IsModified && (open.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) || RazorFiles.Is(open.Path))
                && PathNames.IsUnder(open.Path, app.Folder) && File.Exists(open.Path))
            {
                dirty.Add((open.Path, File.ReadAllText(open.Path)));
            }
            window.EditorArea.CloseDeleted(open);
        }
        window.EditorArea.CloseAll();
        window.EditorArea.Commands.Clear();
        RestoreSettings(window, defaults);
        Ui.Settle();
        if (dirty.Count > 0 && window.CSharpService is { IsReady: true, Session: not null })
        {
            ProblemsTests.WaitHeld(window, dirty);
        }
    }

    private static void RestoreSettings(MainWindow window, AppSettings defaults)
    {
        if (window.Settings != defaults)
        {
            window.ApplySettings(defaults);
        }
    }

    /// <summary>The one kind a stretch of the text is coloured as, its spaces aside; null when its parts differ.</summary>
    private static TokenKind? KindOf(CodeEditor editor, string stretch)
    {
        TextSnapshot text = editor.Document.Snapshot;
        int start = text.ToString().IndexOf(stretch, StringComparison.Ordinal);
        Assert.True(start >= 0, $"'{stretch}' is not in the text");
        TokenKind?[] kinds = new TokenKind?[stretch.Length];
        Array.Fill(kinds, TokenKind.Text);
        foreach (SyntaxSpan span in editor.Highlighter!.GetSpans(text, start, stretch.Length))
        {
            for (int i = Math.Max(span.Start, start); i < Math.Min(span.End, start + stretch.Length); i++)
            {
                kinds[i - start] = span.Kind;
            }
        }
        TokenKind?[] seen = [.. kinds.Where((_, i) => !char.IsWhiteSpace(stretch[i])).Distinct()];
        return seen.Length == 1 ? seen[0] : null;
    }
}

/// <summary>A Blazor app debugged from the window: breakpoints in a page's <c>@code</c> block and on the C# in its markup
/// bind through the line directives Razor's generated C# carries, and one in a component's code-behind binds as any C#
/// does, each stopping the app when the page is asked for. Debugged, so run alone.</summary>
[Collection(ProcessAlone.Name)]
public sealed class RazorDebuggingTests : IDisposable
{
    private readonly string folder = TestFolders.Create("razor-debug-");

    /// <summary>The app's port, held until the app, started, waits at its gate.</summary>
    private readonly HeldPort held = new();
    private readonly int port;

    public RazorDebuggingTests()
    {
        port = held.Port;
        TestFolders.Prepare(() =>
        {
            BlazorApp.Create(folder);
            string program = Path.Combine(folder, "Program.cs");
            File.WriteAllText(program, HeldPort.Gated(File.ReadAllText(program)));
            File.WriteAllText(Path.Combine(folder, "Components/Pages/Visits.razor"),
                "@page \"/visits\"\n\n<p>Visits: @visits</p>\n\n@code {\n    private int visits;\n\n    protected override void OnInitialized()\n    {\n        visits = 41 + 1;\n    }\n}\n");
            File.WriteAllText(Path.Combine(folder, "Components/Pages/Tally.razor"), BlazorApp.TallyMarkup);
            File.WriteAllText(Path.Combine(folder, "Components/Pages/Tally.razor.cs"), BlazorApp.TallyCode);
            File.WriteAllText(Path.Combine(folder, "Properties/launchSettings.json"),
                $"{{ \"profiles\": {{ \"http\": {{ \"commandName\": \"Project\", \"launchBrowser\": true, \"applicationUrl\": \"http://127.0.0.1:{port}\", "
                + $"\"environmentVariables\": {{ \"ASPNETCORE_ENVIRONMENT\": \"Development\", {HeldPort.GateMember(HeldPort.GateIn(folder))} }} }} }} }}");
            Restore.Run(folder);
        }, folder);
    }

    public void Dispose()
    {
        held.Dispose();
        TestFolders.Delete(folder);
    }

    /// <summary>A breakpoint in a page's <c>@code</c> block stops the app as the page is asked for, one set on the markup's C#
    /// while it is stopped there stops it as the page is drawn, and the page comes once it goes on; then one in another
    /// component's code-behind, set before the app started, stops it as that page is asked for. One app, debugged once, with
    /// no C# language server: the breakpoints bind through the build's PDB, which the debugger reads.</summary>
    [AvaloniaFact]
    public void Breakpoints_in_a_pages_code_block_and_markup_and_in_a_components_code_behind_stop_the_app_as_each_page_is_asked_for()
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        string code = Path.Combine(PathNames.Canonical(folder), "Components", "Pages", "Tally.razor.cs");
        string visits = Path.Combine(PathNames.Canonical(folder), "Components/Pages/Visits.razor");
        window.OpenFile(code);
        Ui.Settle();
        window.EditorArea.CodeEditor.GoTo(new TextPosition(18, 8));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        Assert.Contains(new LineMark(18, LineMarkKind.Breakpoint), window.EditorArea.CodeEditor.LineMarks);
        window.OpenFile(visits);
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.GoTo(new TextPosition(9, 8));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        Assert.Contains(new LineMark(9, LineMarkKind.Breakpoint), editor.LineMarks);

        Ui.Run(window, AppActions.Debug);
        Ui.WaitFor(() => window.BottomPanel.Debug.Console.Document.Snapshot.ToString().Contains(HeldPort.AtGate, StringComparison.Ordinal),
            "the app to start under the debugger", TimeSpan.FromMinutes(4));
        held.LetGo(HeldPort.GateIn(folder));
        Ui.WaitFor(() => window.Browsed.Count > 0, "the app to listen at its launch profile's address", TimeSpan.FromMinutes(1));
        using HttpClient client = new() { Timeout = TimeSpan.FromMinutes(3) };
        Task<string> page = Waiting.Apart(() => client.GetStringAsync($"http://127.0.0.1:{port}/visits"));
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused, "the app to stop at the breakpoint in @code as the page is asked for");
        Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(9, LineMarkKind.ExecutionPoint)), "the stop shown on the breakpoint's line");
        Assert.Contains(new LineMark(9, LineMarkKind.BreakpointBound), editor.LineMarks);
        DapStackFrame top = window.BottomPanel.Debug.Frames[0];
        Assert.Contains("OnInitialized", top.Name, StringComparison.Ordinal);
        Assert.False(page.IsCompleted, "The page came back while the app was stopped at the breakpoint");

        editor.GoTo(new TextPosition(2, 14));
        Ui.Run(window, AppActions.ToggleBreakpoint);
        Ui.Run(window, AppActions.Resume);
        Ui.WaitFor(() => editor.LineMarks.Contains(new LineMark(2, LineMarkKind.ExecutionPoint)), "the stop on the markup's @visits as the page is drawn");
        Assert.Contains("BuildRenderTree", window.BottomPanel.Debug.Frames[0].Name, StringComparison.Ordinal);
        Assert.False(page.IsCompleted, "The page came back while the app was stopped in its markup");

        Ui.Run(window, AppActions.Resume);
        string html = Ui.Await(page, "the page once the app goes on");
        Assert.Contains("Visits: 42", html, StringComparison.Ordinal);

        Task<string> tally = Waiting.Apart(() => client.GetStringAsync($"http://127.0.0.1:{port}/tally"));
        Ui.WaitFor(() => window.Debugger.Session?.State == DebugState.Paused && window.EditorArea.Active?.Path == code,
            "the app to stop at the breakpoint in the code-behind as the page is asked for");
        Ui.WaitFor(() => window.EditorArea.CodeEditor.LineMarks.Contains(new LineMark(18, LineMarkKind.ExecutionPoint)), "the stop shown on the code-behind's line");
        Assert.Contains(new LineMark(18, LineMarkKind.BreakpointBound), window.EditorArea.CodeEditor.LineMarks);
        Assert.Contains("OnInitialized", window.BottomPanel.Debug.Frames[0].Name, StringComparison.Ordinal);
        Assert.False(tally.IsCompleted, "The page came back while the app was stopped in its code-behind");

        Ui.Run(window, AppActions.Resume);
        Assert.Contains("Clicks: 42", Ui.Await(tally, "the page once the app goes on"), StringComparison.Ordinal);

        Ui.Run(window, AppActions.Stop);
        Ui.WaitFor(() => !window.Debugger.IsDebugging, "the session to end");
        window.Close();
    }
}

/// <summary>A Blazor Web App as <c>dotnet new blazor</c> makes it (named Shop, for .NET 10, without HTTPS), in a folder, its
/// nuget.config naming the folder's own feed alone: it restores from the package cache tests/BlazorGraphs fills, never
/// nuget.org.</summary>
internal static class BlazorApp
{
    /// <summary>A component whose code is all in its code-behind, Tally.razor.cs, its markup without <c>@code</c>.</summary>
    public const string TallyMarkup = "@page \"/tally\"\n\n<h1>Tally from @Start</h1>\n\n<p>Clicks: @clicks</p>\n\n<button class=\"btn btn-primary\" @onclick=\"AddClick\">Add</button>\n";

    /// <summary>The component's partial class: a parameter, a field and a method the markup uses, and its initialization.</summary>
    public const string TallyCode = "using Microsoft.AspNetCore.Components;\n\nnamespace Shop.Components.Pages;\n\npublic partial class Tally\n{\n"
        + "    [Parameter]\n    public int Start { get; set; }\n\n    private int clicks;\n\n    private void AddClick()\n    {\n        clicks++;\n    }\n\n"
        + "    protected override void OnInitialized()\n    {\n        clicks = Start + 41 + 1;\n    }\n}\n";

    /// <summary>The longest dotnet new may take.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(3);

    /// <summary><see cref="CreateAsync"/> from the UI thread (a window test's constructor), run on the thread pool and waited
    /// for with the window's loop running (<see cref="Ui.AwaitPumped{T}"/>), never for its work to land.</summary>
    public static void Create(string folder) =>
        Ui.AwaitPumped(Waiting.Apart(() => CreateAsync(folder)), "dotnet new blazor to make the test's app", Limit + TestFolders.Spare);

    public static async Task CreateAsync(string folder)
    {
        ChildResult made = await ChildProcesses.RunAsync(
            ChildProcesses.DotnetCommand(["new", "blazor", "--output", folder, "--name", "Shop", "--framework", TestProjects.Framework, "--no-https", "--no-restore"]),
            limit: Limit);
        Assert.True(made.Succeeded, $"dotnet new blazor did not make the test's app (exit code {made.ExitCode}):\n{made.Output}{made.Error}");
        TestFolders.Write(folder, "nuget.config", "<configuration>\n  <packageSources><clear /><add key=\"local\" value=\"feed\" /></packageSources>\n</configuration>\n");
        Directory.CreateDirectory(Path.Combine(folder, "feed"));
    }
}

/// <summary>The Blazor app the Razor and web tests open, restored once a class and never built, its warm server shared
/// (<see cref="SharedProject"/>): for Razor, a component that takes parameters and a page that sets them, a component whose
/// code is all in its code-behind, a component calling JavaScript with its collocated script and scoped stylesheet, and a
/// Razor Page whose markup misnames a member of its model; for the web languages,
/// the files a web project carries beside its C#: wwwroot/js/site.js, TypeScript under Scripts/ with its tsconfig.json,
/// wwwroot/css/site.css and an SCSS and a Less stylesheet beside it, a package.json with a dependency installed in
/// node_modules, a component with a &lt;style&gt; and a &lt;script&gt;, and VS Code's settings and a dev container, each
/// with a comment.</summary>
public sealed class BlazorShop : SharedProject
{
    public const string Script = "// Greets whoever opens the page.\nfunction greet(name) {\n    return \"Hello, \" + name;\n}\n\nconst message = greet(\"Ada\");\nconsole.log(message);\n";

    public const string Items = "export interface Item {\n    name: string;\n    price: number;\n}\n\nexport function total(items: Item[]): number {\n"
        + "    return items.reduce((sum, item) => sum + item.price, 0);\n}\n";

    public const string Cart = "import { Item, total } from \"./items\";\n\nconst items: Item[] = [{ name: \"tea\", price: 3 }];\nconst sum: number = total(items);\n"
        + "const label: string = sum;\nconsole.log(label);\n";

    public const string Config = "{\n  // The scripts compile to wwwroot/js.\n  \"compilerOptions\": {\n    \"target\": \"ES2022\",\n    \"module\": \"ES2022\",\n"
        + "    \"strict\": true,\n    \"outDir\": \"wwwroot/js/out\"\n  },\n  \"include\": [\"Scripts/**/*.ts\"]\n}\n";

    public const string Style = ":root {\n    --accent: #1b6ec2;\n}\n\n.btn-primary {\n    color: var(--accent);\n    background-color: #ffffff;\n}\n";

    /// <summary>A variable, a mixin and nesting: what CSS's own reading would mark as errors.</summary>
    public const string Sass = "$accent: #1b6ec2;\n\n@mixin framed($width) {\n    border: $width solid $accent;\n}\n\n.card {\n    padding: 12px;\n"
        + "    &:hover {\n        color: darken($accent, 10%);\n    }\n    @include framed(1px);\n}\n";

    public const string Less = "@accent: #1b6ec2;\n\n.framed(@width) {\n    border: @width solid @accent;\n}\n\n.card {\n    padding: 12px;\n"
        + "    &:hover {\n        color: darken(@accent, 10%);\n    }\n    .framed(1px);\n}\n";

    public const string Package = "{\n  \"name\": \"shop-client\",\n  \"version\": \"1.0.0\",\n  \"private\": true,\n  \"scripts\": {\n"
        + "    \"build\": \"tsc -p .\",\n    \"watch\": \"npm run build -- --watch\"\n  },\n  \"devDependencies\": {\n    \"left-pad\": \"^1.3.0\"\n  }\n}\n";

    public const string Component = "@page \"/styled\"\n\n<h1 class=\"title\">Styled</h1>\n\n<style>\n    .title {\n        color: #1b6ec2;\n    }\n\n"
        + "    @@media (max-width: 900px) {\n        .title {\n            margin: 0;\n        }\n    }\n</style>\n\n"
        + "<script>\n    function shout(text) {\n        return text.toUpperCase();\n    }\n    shout(\"hi\");\n</script>\n";

    /// <summary>A component calling JavaScript through JS interop: a function of the app's scripts, one of its collocated script,
    /// and one of that script imported as a module.</summary>
    public const string Bell = "@page \"/bell\"\n@inject IJSRuntime JS\n\n<div class=\"bell ringing\" id=\"chime\">\n    <button @onclick=\"RingAsync\">Ring</button>\n</div>\n\n@code {\n"
        + "    private IJSObjectReference? module;\n    private IJSObjectReference? tower;\n\n    private async Task RingAsync()\n    {\n        await JS.InvokeVoidAsync(\"greet\", \"Ada\");\n"
        + "        await JS.InvokeVoidAsync(\"ring\", 3);\n        module = await JS.InvokeAsync<IJSObjectReference>(\"import\", \"./Components/Pages/Bell.razor.js\");\n"
        + "        await module.InvokeVoidAsync(\"hush\");\n"
        + "        tower = await JS.InvokeAsync<IJSObjectReference>(\"import\", System.Threading.CancellationToken.None, \"./js/tower.js\");\n"
        + "        await tower.InvokeVoidAsync(\"ring\", 1);\n    }\n}\n";

    /// <summary>The component's scoped stylesheet: a rule through <c>::deep</c>, and an empty one, which the CSS server warns of.</summary>
    public const string BellStyle = ".bell ::deep button {\n    color: #1b6ec2;\n}\n\n#chime {\n}\n";

    /// <summary>The component's collocated script.</summary>
    public const string BellScript = "// Rings the bell, and hushes it.\nexport function ring(times) {\n    console.log(\"ring \".repeat(times));\n}\n\n"
        + "export function hush() {\n    console.log(\"hush\");\n}\n";

    /// <summary>A module of the app's own, its ring another than the collocated script's.</summary>
    public const string TowerScript = "// Rings the tower's bell.\nexport function ring(times) {\n    console.log(\"toll \".repeat(times));\n}\n";

    /// <summary>VS Code's settings, a comment in them as VS Code writes one, and a comma missing: the error a check finds.</summary>
    public const string VsCodeSettings = "{\n  // Laid out on save, as the team's editors do.\n  \"editor.formatOnSave\": true\n  \"files.trimTrailingWhitespace\": true\n}\n";

    /// <summary>A dev container, its comment as the Dev Containers templates write one, and a comma missing.</summary>
    public const string DevContainer = "{\n  \"name\": \"Shop\",\n  // Features to add to the dev container.\n  \"image\": \"mcr.microsoft.com/devcontainers/dotnet\"\n"
        + "  \"forwardPorts\": [5000]\n}\n";

    public const string RatesCode = "namespace Shop.Components;\n\npublic static class Rates\n{\n    public static int Of(int amount, int rate) => amount * rate;\n}\n";

    public const string PricedMarkup = "@page \"/priced\"\n\n<p>@Rates.Of(2, 3)</p>\n\n@code {\n    private int Twice() => Rates.Of(Rates.Of(1, 2), 2);\n}\n";

    public const string CouponCode = "namespace Shop.Models;\n\npublic class Coupon\n{\n    public int Off { get; set; } = 5;\n}\n";

    public const string VoucherCode = "namespace Shop.Models;\n\npublic class Voucher\n{\n}\n";

    public const string OutlinedMarkup = "@page \"/outlined/{Id:int}\"\n@rendermode InteractiveServer\n\n<PageTitle>Outlined</PageTitle>\n<div>\n    <div class=\"grid\">\n"
        + "        @if (apples is null)\n        {\n            <p>None { yet</p>\n        }\n        else\n        {\n            foreach (string apple in apples)\n            {\n"
        + "                <Greeting Name=\"@apple\" />\n            }\n        }\n    </div>\n</div>\n<section id=\"tail\">\n    <h2>The tail</h2>\n</section>\n\n"
        + "@code {\n    private string[]? apples = [\"Gala\"];\n\n    [Parameter]\n    public int Id { get; set; }\n\n    private void Pick(string apple)\n    {\n        apples = [apple];\n    }\n}\n";

    public const string OutlinedCode = "using Microsoft.AspNetCore.Components;\n\nnamespace Shop.Components.Pages;\n\npublic partial class Outlined\n{\n    [Parameter]\n    public string? Kind { get; set; }\n\n"
        + "    private int Picked() => apples?.Length ?? 0;\n}\n";

    public const string SaleMarkup = "@page \"/sale\"\n@using Shop.Models\n\n<p>@coupon.Off off, @(new Shop.Models.Coupon().Off) for all</p>\n\n"
        + "@code {\n    private readonly Coupon coupon = new();\n}\n";

    private static readonly (string Path, string Text)[] Files =
    [
        ("Components/Greeting.razor",
            "<p>Hello, @Name!</p>\n\n@code {\n    [Parameter]\n    public string Name { get; set; } = \"\";\n\n    [Parameter]\n    public int Times { get; set; }\n}\n"),
        ("Components/Pages/Home.razor", "@page \"/\"\n\n<PageTitle>Home</PageTitle>\n\n<Greeting Name=\"Ada\" />\n"),
        ("Components/Pages/Tally.razor", BlazorApp.TallyMarkup),
        ("Components/Pages/Tally.razor.cs", BlazorApp.TallyCode),
        ("Pages/Hello.cshtml", "@page\n@model Shop.Pages.HelloModel\n\n<h1>@Model.Greeting</h1>\n<p>@Model.Cont</p>\n"),
        ("Pages/Hello.cshtml.cs", "using Microsoft.AspNetCore.Mvc.RazorPages;\n\nnamespace Shop.Pages;\n\npublic class HelloModel : PageModel\n{\n"
            + "    public string Greeting { get; set; } = \"Hi\";\n\n    public int Count { get; set; }\n\n    public void OnGet()\n    {\n        Count = 3;\n    }\n}\n"),
        ("wwwroot/js/site.js", Script),
        ("wwwroot/js/tower.js", TowerScript),
        ("Scripts/items.ts", Items),
        ("Scripts/cart.ts", Cart),
        ("tsconfig.json", Config),
        ("wwwroot/css/site.css", Style),
        ("wwwroot/css/theme.scss", Sass),
        ("wwwroot/css/theme.less", Less),
        ("package.json", Package),
        ("node_modules/left-pad/package.json", "{\n  \"name\": \"left-pad\",\n  \"version\": \"1.3.0\",\n  \"main\": \"index.js\"\n}\n"),
        ("node_modules/left-pad/index.js", "module.exports = (text, length) => text.padStart(length);\n"),
        ("Components/Pages/Styled.razor", Component),
        ("Components/Pages/Bell.razor", Bell),
        ("Components/Pages/Bell.razor.js", BellScript),
        ("Components/Pages/Bell.razor.css", BellStyle),
        ("Components/Rates.cs", RatesCode),
        ("Components/Pages/Priced.razor", PricedMarkup),
        ("Components/Pages/Outlined.razor", OutlinedMarkup),
        ("Components/Pages/Outlined.razor.cs", OutlinedCode),
        ("Components/Coupon.cs", CouponCode),
        ("Components/Voucher.cs", VoucherCode),
        ("Components/Pages/Sale.razor", SaleMarkup),
        (".vscode/settings.json", VsCodeSettings),
        (".devcontainer/devcontainer.json", DevContainer),
    ];

    public BlazorShop()
        : base("blazor-")
    {
    }

    public override async ValueTask InitializeAsync()
    {
        await TestFolders.PrepareAsync(async () =>
        {
            await BlazorApp.CreateAsync(Folder);
            foreach ((string path, string text) in Files)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(PathOf(path))!);
                File.WriteAllText(PathOf(path), text);
            }
            // The first window's design-time build makes bin, which a reset would take for a file the test added: made now, it stays.
            Directory.CreateDirectory(PathOf("bin"));
        }, Folder);
        await PrepareAsync();
    }

    /// <summary>A file's path as the IDE names it: canonical, its '/' Windows' '\' there, so it compares with an open file's.</summary>
    public string Named(string relative) => PathNames.Canonical(PathOf(relative));
}
