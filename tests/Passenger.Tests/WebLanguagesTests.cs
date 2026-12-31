using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.Navigation;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>JavaScript, TypeScript, HTML, CSS and JSON through the window, on an ASP.NET Core app (<c>dotnet new
/// blazor</c>) with a script under wwwroot, TypeScript under a tsconfig.json, a stylesheet, a package.json and a
/// component with its own &lt;style&gt; and &lt;script&gt;: each gets completion, a problem, go to declaration and
/// rename from the language servers Passenger carries under web/ (TypeScript's, and VS Code's for HTML, CSS and JSON),
/// run on the machine's Node.js, a Razor file's through Razor's own forwarding to the HTML server. A server that ends
/// as it starts is started again. Each test opens its own window, with web servers of its own, on the app as written
/// (<see cref="SharedProject"/>): with no C# language server, which the scripts, stylesheets and JSON ask nothing of,
/// but for the component's, whose Razor is Roslyn's, on the warm one the class shares; a test that cannot find Node.js
/// skips, saying so.</summary>
public sealed class WebLanguagesTests : IClassFixture<BlazorShop>
{
    private readonly BlazorShop app;

    public WebLanguagesTests(BlazorShop app)
    {
        this.app = app;
        app.Reset();
    }

    /// <summary>TypeScript and a script beside a tsconfig complete, check, refactor and rename through the project's
    /// own TypeScript.</summary>
    [AvaloniaFact]
    public void TypeScript_completes_checks_refactors_and_renames_by_its_own_server()
    {
        app.Reset();
        Flow.Step(nameof(TypeScript_under_a_tsconfig_and_a_script_beside_it_complete_mark_errors_go_to_declarations_and_rename_across_their_files),
            TypeScript_under_a_tsconfig_and_a_script_beside_it_complete_mark_errors_go_to_declarations_and_rename_across_their_files);
        OpenWindows.CloseAll();
        app.Reset();
        Flow.Step(nameof(TypeScripts_refactorings_extract_a_function_offering_its_name_and_move_a_declaration_to_a_new_file_that_undo_takes_back),
            TypeScripts_refactorings_extract_a_function_offering_its_name_and_move_a_declaration_to_a_new_file_that_undo_takes_back);
        OpenWindows.CloseAll();
        app.Reset();
        app.Reset();
        Flow.Step(nameof(A_TypeScript_rename_at_an_imported_name_or_a_use_of_one_renames_it_where_it_is_declared_and_everywhere_it_is_used),
            A_TypeScript_rename_at_an_imported_name_or_a_use_of_one_renames_it_where_it_is_declared_and_everywhere_it_is_used);
        OpenWindows.CloseAll();
        app.Reset();
        Flow.Step(nameof(A_project_with_its_own_typescript_is_read_by_it), A_project_with_its_own_typescript_is_read_by_it);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_project_on_TypeScript_7_is_checked_completed_renamed_and_laid_out_by_its_own_language_server),
            A_project_on_TypeScript_7_is_checked_completed_renamed_and_laid_out_by_its_own_language_server);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_project_on_TypeScript_7_without_its_program_for_this_system_is_checked_by_Passengers_TypeScript_saying_why_until_it_is_installed),
            A_project_on_TypeScript_7_without_its_program_for_this_system_is_checked_by_Passengers_TypeScript_saying_why_until_it_is_installed);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_Yarn_Plug_n_Play_project_on_TypeScript_7_is_checked_by_Passengers_TypeScript_saying_why),
            A_Yarn_Plug_n_Play_project_on_TypeScript_7_is_checked_by_Passengers_TypeScript_saying_why);
    }

    /// <summary>Stylesheets, SCSS, Less, a component's style and script and JSON files complete, check and rename
    /// through their servers, one ending as it starts started again.</summary>
    [AvaloniaFact]
    public void Stylesheets_and_json_are_served_by_their_language_servers()
    {
        Flow.Step(nameof(The_web_servers_unpack_once_into_a_fresh_cache_saying_so_and_a_second_window_starts_its_server_from_that_copy),
            The_web_servers_unpack_once_into_a_fresh_cache_saying_so_and_a_second_window_starts_its_server_from_that_copy);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_stylesheet_completes_a_property_warns_of_an_unknown_one_shows_its_colours_goes_to_a_custom_propertys_declaration_and_renames_it),
            A_stylesheet_completes_a_property_warns_of_an_unknown_one_shows_its_colours_goes_to_a_custom_propertys_declaration_and_renames_it);
        OpenWindows.CloseAll();
        app.Reset();
        app.Reset();
        Flow.Step(nameof(An_SCSS_and_a_Less_stylesheet_complete_and_are_checked_by_the_CSS_server_as_their_own_languages),
            An_SCSS_and_a_Less_stylesheet_complete_and_are_checked_by_the_CSS_server_as_their_own_languages);
        OpenWindows.CloseAll();
        app.Reset();
        Flow.Step(nameof(A_stylesheets_class_and_variables_renamed_by_the_name_shown_keep_their_dot_and_sigil),
            A_stylesheets_class_and_variables_renamed_by_the_name_shown_keep_their_dot_and_sigil);
        OpenWindows.CloseAll();
        app.Reset();
        Flow.Step(nameof(A_web_server_still_being_configured_as_its_folder_closes_ends),
            A_web_server_still_being_configured_as_its_folder_closes_ends);
        OpenWindows.CloseAll();
        app.Reset();
        Flow.Step(nameof(File_structure_lists_a_JSON_files_keys_and_goes_to_the_one_chosen),
            File_structure_lists_a_JSON_files_keys_and_goes_to_the_one_chosen);
        OpenWindows.CloseAll();
        app.Reset();
        Flow.Step(nameof(In_a_JSON_file_of_one_line_the_navigation_bar_names_the_element_the_caret_is_in_by_its_column_following_it_along_the_line),
            In_a_JSON_file_of_one_line_the_navigation_bar_names_the_element_the_caret_is_in_by_its_column_following_it_along_the_line);
        OpenWindows.CloseAll();
        app.Reset();
        app.Reset();
        Flow.Step(nameof(Package_json_completes_and_checks_by_its_schema_goes_from_a_dependency_to_its_package_and_renames_a_script_with_its_runs),
            Package_json_completes_and_checks_by_its_schema_goes_from_a_dependency_to_its_package_and_renames_a_script_with_its_runs);
        OpenWindows.CloseAll();
        app.Reset();
        Flow.Step(nameof(A_components_style_and_script_complete_check_go_to_declaration_and_rename_through_the_HTML_server),
            A_components_style_and_script_complete_check_go_to_declaration_and_rename_through_the_HTML_server);
        OpenWindows.CloseAll();
        app.Reset();
        Flow.Step(nameof(A_components_elements_fold_with_its_code_block_and_members_and_stay_folded_as_it_is_typed_in),
            A_components_elements_fold_with_its_code_block_and_members_and_stay_folded_as_it_is_typed_in);
        OpenWindows.CloseAll();
        app.Reset();
        Flow.Step(nameof(A_stylesheet_a_script_and_a_pages_style_and_script_fold_each_block_to_its_closer_as_their_servers_answer),
            A_stylesheet_a_script_and_a_pages_style_and_script_fold_each_block_to_its_closer_as_their_servers_answer);
        OpenWindows.CloseAll();
        Flow.Step(nameof(A_stylesheets_language_server_that_ends_as_it_starts_is_started_again_saying_so_and_checks_the_file),
            A_stylesheets_language_server_that_ends_as_it_starts_is_started_again_saying_so_and_checks_the_file);
        OpenWindows.CloseAll();
        app.Reset();
    }

    private void TypeScript_under_a_tsconfig_and_a_script_beside_it_complete_mark_errors_go_to_declarations_and_rename_across_their_files()
    {
        SkipWithoutNode(typescript: true);
        MainWindow window = app.Open("Scripts/items.ts", languageServer: false);
        OpenDocument items = window.EditorArea.Active!;
        window.OpenFile(app.PathOf("Scripts/cart.ts"));
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument cart = window.EditorArea.Active!;
        Ui.WaitFor(() => cart.Markers.Any(m => m.Kind == MarkerKind.Error), "the squiggle under the number given to a string");
        Marker error = Assert.Single(cart.Markers, m => m.Kind == MarkerKind.Error);
        Assert.Equal("label", editor.Document.Snapshot.GetText(error.Range.Start, error.Range.Length));
        Assert.StartsWith("TS2322: Type 'number' is not assignable to type 'string'", error.Message, StringComparison.Ordinal);

        Ui.PlaceAfter(editor, "console.log(label);");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("sum");
        window.KeyTextInput(".");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("toFixed"), "a number's members after its dot");
        window.KeyTextInput("toF");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "toFixed", "the list narrowed to toFixed");
        Ui.Press(window, "ESCAPE");

        Ui.PlaceAfter(editor, "const sum: number = tot");
        Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
        Ui.WaitFor(() => window.EditorArea.Active == items, "items.ts opened at the function cart.ts imports");
        Assert.Equal(new TextPosition(5, "export function ".Length), window.EditorArea.CodeEditor.CaretPosition);

        Ui.Run(window, AppActions.Rename);
        Ui.WaitFor(() => window.Assist.Renaming == "total", "the rename box on the function");
        window.KeyTextInput("sumOf");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => cart.Text.Snapshot.ToString().Contains("const sum: number = sumOf(items);", StringComparison.Ordinal),
            "the importing file's call renamed with the function");
        Assert.Contains("import { Item, sumOf } from \"./items\";", cart.Text.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Contains("export function sumOf(items: Item[]): number", items.Text.Snapshot.ToString(), StringComparison.Ordinal);

        CodeEditor shown = window.EditorArea.CodeEditor;
        shown.ApplyEdits([new TextEdit(shown.Document.Snapshot.Length, 0, "export const  spaced=sumOf( []);\n")]);
        Ui.Run(window, AppActions.Reformat);
        Ui.WaitFor(() => shown.Document.Snapshot.ToString().Contains("export const spaced = sumOf([]);", StringComparison.Ordinal),
            "the statement laid out by TypeScript's formatter");

        // A caret at rest on a name highlights its uses, as in C#: here its declaration and the call written above (#3802).
        Ui.PlaceAfter(shown, "export function sumO");
        Ui.WaitFor(() => shown.UsageHighlights.Count == 2, () => $"sumOf's uses highlighted in items.ts, {shown.UsageHighlights.Count} of its 2");
        Assert.All(shown.UsageHighlights, use => Assert.False(use.ByText));
        Ui.FindUsagesAtCaret(window);
        Passenger.App.ToolWindows.FindView find = window.Find;
        Ui.WaitFor(() => find.Rows.Count(r => r.Usage is not null) >= 4, "the function's usages, in both files, in the Find window");
        string[] usages = [.. find.Rows.Where(r => r.Usage is not null).Select(r => r.Label)];
        Assert.Contains("const sum: number = sumOf(items);", usages);
        Assert.Contains("import { Item, sumOf } from \"./items\";", usages);

        // A script outside the tsconfig, read by the same TypeScript.
        window.OpenFile(app.PathOf("wwwroot/js/site.js"));
        Ui.Settle();
        editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        editor.Focus();
        Ui.WaitFor(() => window.LanguageShown?.StartsWith("JavaScript · TypeScript ", StringComparison.Ordinal) == true,
            "the status bar to name the TypeScript the script is read by");
        Assert.EndsWith("(Passenger's)", window.LanguageShown, StringComparison.Ordinal);

        Ui.PlaceAfter(editor, "console.log(message);");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("console");
        window.KeyTextInput(".");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("log"), "console's members after its dot");
        window.KeyTextInput("war");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "warn", "the list narrowed to warn");
        Ui.Press(window, "ENTER");
        Assert.Equal("console.warn", editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line));

        editor.ApplyEdits([new TextEdit(editor.Document.Snapshot.Length, 0, "\nlet broken = ;\n")]);
        int semicolon = editor.Document.Snapshot.ToString().LastIndexOf(" = ;", StringComparison.Ordinal) + " = ".Length;
        // The text before's marks (console. lacked its member) stay, carried, until TypeScript has read the text now.
        Ui.WaitFor(() => document.Markers.Any(m => m.Kind == MarkerKind.Error && m.Range.Start == semicolon), "the squiggle under the statement that is not JavaScript");
        Marker broken = Assert.Single(document.Markers, m => m.Kind == MarkerKind.Error);
        Assert.StartsWith("TS1109: Expression expected", broken.Message, StringComparison.Ordinal);
        Assert.Equal(";", editor.Document.Snapshot.GetText(broken.Range.Start, Math.Max(1, broken.Range.Length)));

        Ui.PlaceAfter(editor, "const message = gre");
        Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
        Ui.WaitFor(() => editor.CaretPosition.Line == 1, "the caret at the function's declaration");
        Assert.Equal(new TextPosition(1, "function ".Length), editor.CaretPosition);
        // Asked on the declaration, the other way (#3871): to the one call.
        Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
        Ui.WaitFor(() => editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line).StartsWith("const message = ", StringComparison.Ordinal), () => $"the function's one call ({window.Status})");
        Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
        Ui.WaitFor(() => editor.CaretPosition.Line == 1, "the caret at the function's declaration again");

        Ui.Run(window, AppActions.Rename);
        Ui.WaitFor(() => window.Assist.Renaming == "greet", "the rename box on the function");
        window.KeyTextInput("welcome");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("const message = welcome(\"Ada\");", StringComparison.Ordinal),
            "the call renamed with the function");
        Assert.Contains("function welcome(name)", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>TypeScript's refactorings, which its server makes by commands of its own that hand the window their edits:
    /// Extract to function writes the function, its new name then offered to rename, and Move to a new file makes the file
    /// and imports from it in both files, one command that Undo takes back whole, the new file with it. C#'s own
    /// refactorings grey there, saying the file is not C#.</summary>
    private void TypeScripts_refactorings_extract_a_function_offering_its_name_and_move_a_declaration_to_a_new_file_that_undo_takes_back()
    {
        SkipWithoutNode(typescript: true);
        MainWindow window = app.Open("Scripts/cart.ts", languageServer: false);
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument cart = window.EditorArea.Active!;
        Ui.WaitFor(() => window.Session.Web?.For(cart) is { Lsp: not null }, "TypeScript's document of cart.ts");
        ActionContext context = window.Actions.Context();
        string[] offered = [.. ((string[])[AppActions.ChangeSignature, AppActions.ExtractInterface, AppActions.Move, AppActions.SafeDelete, AppActions.PullMembersUp, AppActions.PushMembersDown])
            .Where(id => window.Actions.WhyNot(id, context)?.Shown != Refusals.NotCSharp.Shown).Select(id => $"{id} ({window.Actions.WhyNot(id, context)?.Shown ?? "enabled"})")];
        Assert.True(offered.Length == 0, $"In a TypeScript file these refactorings of C# alone, which fail there, are not greyed as C#'s: {string.Join(", ", offered)}");
        int call = BlazorShop.Cart.IndexOf("total(items)", StringComparison.Ordinal);
        editor.Selections = SelectionSet.Single(new Selection(call, call + "total(items)".Length));
        Ui.Run(window, AppActions.QuickFix);
        ChooseOffered(window, "Extract to function in module scope");
        Ui.WaitFor(() => window.Assist.Renaming == "newFunction", () => $"the rename box on the function TypeScript wrote; the status bar said: {window.Status}\n{cart.Text.Snapshot}");
        window.KeyTextInput("totalOfItems");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => cart.Text.Snapshot.ToString().Contains("function totalOfItems()", StringComparison.Ordinal), () => $"the function renamed as typed:\n{cart.Text.Snapshot}");
        string extracted = cart.Text.Snapshot.ToString();
        Assert.True(extracted.Contains("const sum: number = totalOfItems();", StringComparison.Ordinal) && extracted.Contains("    return total(items);\n", StringComparison.Ordinal),
            $"The call was not extracted into the function:\n{extracted}");

        window.OpenFile(app.PathOf("Scripts/items.ts"));
        Ui.Settle();
        OpenDocument items = window.EditorArea.Active!;
        Ui.WaitFor(() => window.Session.Web?.For(items) is { Lsp: not null }, "TypeScript's document of items.ts");
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "export interface It");
        Ui.WaitFor(() => window.Assist.FixMark is { Lit: false }, () => $"the light bulb unlit beside the interface, where TypeScript has refactorings alone, not {window.Assist.FixMark}");
        Ui.Run(window, AppActions.QuickFix);
        ChooseOffered(window, "Move to a new file");
        string moved = app.PathOf("Scripts/Item.ts");
        Ui.WaitFor(() => File.Exists(moved) && File.ReadAllText(moved).Contains("export interface Item", StringComparison.Ordinal),
            () => $"the interface in a file of its own; the status bar said: {window.Status}");
        Ui.WaitFor(() => cart.Text.Snapshot.ToString().Contains("from \"./Item\"", StringComparison.Ordinal), () => $"cart.ts importing the interface from its new file:\n{cart.Text.Snapshot}");
        Assert.DoesNotContain("export interface Item", items.Text.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Contains("from \"./Item\"", items.Text.Snapshot.ToString(), StringComparison.Ordinal);

        List<string> asked = [];
        window.Confirm = (_, question, _) =>
        {
            asked.Add(question);
            return Task.FromResult(true);
        };
        Ui.Settle();
        Ui.Run(window, EditorActions.Undo);
        Ui.WaitFor(() => !File.Exists(moved), () => $"Undo to take the new file away; it asked [{string.Join(" | ", asked)}], the status bar said: {window.Status}");
        Assert.True(asked is [{ } question] && question.StartsWith("Undo Move to a new file? It changes ", StringComparison.Ordinal)
            && new[] { "items.ts", "cart.ts", "Item.ts" }.All(f => question.Contains(f, StringComparison.Ordinal)), $"Undo asked: {string.Join(" | ", asked)}");
        Assert.Equal(BlazorShop.Items, items.Text.Snapshot.ToString());
        Assert.Equal(extracted, cart.Text.Snapshot.ToString());
        window.Close();
    }

    /// <summary>A TypeScript rename at an imported name, or at a use of one, renames the name where it is declared and
    /// everywhere it is used, as a rename from its declaration does: the file that declares it changed on disk while it is
    /// not open, and in its editor once it is, the importing file never given an alias in its place.</summary>
    private void A_TypeScript_rename_at_an_imported_name_or_a_use_of_one_renames_it_where_it_is_declared_and_everywhere_it_is_used()
    {
        SkipWithoutNode(typescript: true);
        MainWindow window = app.Open("Scripts/cart.ts", languageServer: false);
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument cart = window.EditorArea.Active!;
        Ui.WaitFor(() => window.Session.Web?.For(cart) is { Lsp: not null }, "TypeScript's document of cart.ts");
        string items = app.PathOf("Scripts/items.ts");

        Ui.PlaceAfter(editor, "import { Item, tot");
        Ui.Run(window, AppActions.Rename);
        Ui.WaitFor(() => window.Assist.Renaming == "total", "the rename box on the imported function");
        window.KeyTextInput("sumOf");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => File.ReadAllText(items).Contains("export function sumOf(items: Item[]): number", StringComparison.Ordinal),
            () => $"the function renamed where items.ts declares it; the status bar said: {window.Status}\n{cart.Text.Snapshot}");
        string renamed = cart.Text.Snapshot.ToString();
        Assert.True(renamed.Contains("import { Item, sumOf } from \"./items\";", StringComparison.Ordinal) && renamed.Contains("const sum: number = sumOf(items);", StringComparison.Ordinal),
            $"The importing file was not renamed with the function:\n{renamed}");

        window.OpenFile(items);
        Ui.Settle();
        OpenDocument declaring = window.EditorArea.Active!;
        window.OpenFile(app.PathOf("Scripts/cart.ts"));
        Ui.Settle();
        Ui.PlaceAfter(window.EditorArea.CodeEditor, "const items: It");
        Ui.Run(window, AppActions.Rename);
        Ui.WaitFor(() => window.Assist.Renaming == "Item", "the rename box on a use of the imported interface");
        window.KeyTextInput("Product");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => declaring.Text.Snapshot.ToString().Contains("export interface Product {", StringComparison.Ordinal),
            () => $"the interface renamed where items.ts declares it; the status bar said: {window.Status}\n{declaring.Text.Snapshot}");
        Assert.Contains("export function sumOf(items: Product[]): number", declaring.Text.Snapshot.ToString(), StringComparison.Ordinal);
        renamed = cart.Text.Snapshot.ToString();
        Assert.True(renamed.Contains("import { Product, sumOf } from \"./items\";", StringComparison.Ordinal) && renamed.Contains("const items: Product[] = ", StringComparison.Ordinal),
            $"The importing file was not renamed with the interface:\n{renamed}");
        window.Close();
    }

    /// <summary>Chooses one of the actions offered by its words, with the keys a person would press.</summary>
    private static void ChooseOffered(MainWindow window, string title)
    {
        Ui.WaitFor(() => window.Assist.Offered.Contains(title), () => $"'{title}' among the actions offered: {string.Join("; ", window.Assist.Offered)}; the status bar said: {window.Status}");
        for (int down = window.Assist.Offered.ToList().IndexOf(title); down > 0; down--)
        {
            Ui.Press(window, "DOWN");
        }
        Ui.Press(window, "ENTER");
    }

    private void A_stylesheet_completes_a_property_warns_of_an_unknown_one_shows_its_colours_goes_to_a_custom_propertys_declaration_and_renames_it()
    {
        SkipWithoutNode();
        MainWindow window = app.Open("wwwroot/css/site.css", languageServer: false);
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        Ui.WaitFor(() => document.Swatches.Count == 2, "a swatch before each colour the stylesheet writes");
        Assert.Equal(["#FF1B6EC2", "#FFFFFFFF"], document.Swatches.Select(s => s.Label));

        Ui.PlaceAfter(editor, "background-color: #ffffff;");
        Ui.Press(window, "ENTER");
        TypeEach(window, "bord");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("border-radius"), "CSS's properties as one is typed");
        window.KeyTextInput("er-ra");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "border-radius", "the list narrowed to border-radius");
        Ui.Press(window, "ENTER");
        int line = editor.CaretPosition.Line;
        Assert.StartsWith("    border-radius: ", editor.Document.Snapshot.GetLineText(line), StringComparison.Ordinal);
        window.KeyTextInput("4px");
        Assert.Equal("    border-radius: 4px;", editor.Document.Snapshot.GetLineText(line));

        Ui.Press(window, "END");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("display");
        window.KeyTextInput(":");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("flex"), "display's values after its colon");
        for (int down = window.Assist.CompletionLabels.ToList().IndexOf("flex"); down > 0; down--)
        {
            Ui.Press(window, "DOWN");
        }
        Ui.Press(window, "ENTER");
        window.KeyTextInput(";");
        Assert.Equal("    display:flex;", editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line));

        Ui.PlaceAfter(editor, "border-radius: 4px;");
        editor.ApplyEdits([new TextEdit(editor.Selections.Primary.Caret, 0, "\n    colr: red;")]);
        Ui.WaitFor(() => document.Markers.Any(m => m.Kind == MarkerKind.Warning), "the warning under the property CSS has not");
        Marker warning = Assert.Single(document.Markers, m => m.Kind == MarkerKind.Warning);
        Assert.Equal("colr", editor.Document.Snapshot.GetText(warning.Range.Start, warning.Range.Length));
        Assert.Contains("Unknown property: 'colr'", warning.Message, StringComparison.Ordinal);

        Ui.PlaceAfter(editor, "color: var(--acc");
        Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
        Ui.WaitFor(() => editor.CaretPosition.Line == 1, "the caret at the custom property's declaration");
        Assert.Equal(new TextPosition(1, 4), editor.CaretPosition);
        Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
        Ui.WaitFor(() => editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line).Contains("var(--accent)", StringComparison.Ordinal), () => $"the custom property's one use ({window.Status})");
        Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
        Ui.WaitFor(() => editor.CaretPosition.Line == 1, "the caret at the custom property's declaration again");

        Ui.Run(window, AppActions.Rename);
        Ui.WaitFor(() => window.Assist.Renaming == "--accent", "the rename box on the whole custom property's name");
        window.KeyTextInput("--brand");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("color: var(--brand);", StringComparison.Ordinal), "its use renamed with it");
        Assert.Contains("--brand: #1b6ec2;", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

        editor.ApplyEdits([new TextEdit(editor.Document.Snapshot.Length, 0, ".card{margin:0;padding:4px;}\n")]);
        Ui.Run(window, AppActions.Reformat);
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains(".card {\n    margin: 0;\n    padding: 4px;\n}", StringComparison.Ordinal),
            "the rule laid out by CSS's formatter, in the file's own indent");

        // A line of three colours, each in its own form: each its own swatch, each picked written in its own form, a name as hex.
        Ui.PlaceAfter(editor, "padding: 4px;");
        editor.ApplyEdits([new TextEdit(editor.Selections.Primary.Caret, 0, "\n    background: linear-gradient(#ff6b6b, rgb(72, 219, 251), seagreen);")]);
        Avalonia.Point[] swatches = [Ui.Swatch(editor, "#ff6b6b"), Ui.Swatch(editor, "rgb(72"), Ui.Swatch(editor, "seagreen")];
        Assert.True(swatches[0].X < swatches[1].X && swatches[1].X < swatches[2].X && swatches.All(s => s.Y == swatches[0].Y),
            $"The line's swatches stand at {string.Join(", ", swatches)}, not one before each colour along the line");
        foreach ((string colour, string was) in (IEnumerable<(string, string)>)[("rgb(72", "#48DBFB"), ("seagreen", "#2E8B57")])
        {
            Ui.Click(editor, Ui.Swatch(editor, colour));
            Assert.Equal(was, window.PickingColour);
            window.KeyTextInput("#AA0000");
            Ui.Press(window, "ENTER");
            Ui.Settle();
        }
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("linear-gradient(#ff6b6b, rgb(170, 0, 0), #aa0000);", StringComparison.Ordinal),
            () => $"each colour written in its own form, the name as hex: {editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line)}");
        window.Close();
    }

    /// <summary>An SCSS and a Less stylesheet go to the CSS server as their own languages, the status bar naming each: a
    /// property completes in either, one the server does not know is warned of, and their variables, mixins and nesting
    /// are no error, as CSS's own reading would mark them.</summary>
    private void An_SCSS_and_a_Less_stylesheet_complete_and_are_checked_by_the_CSS_server_as_their_own_languages()
    {
        SkipWithoutNode();
        MainWindow window = app.Open("wwwroot/css/theme.scss", languageServer: false);
        foreach ((string file, string language) in (IEnumerable<(string, string)>)[("wwwroot/css/theme.scss", "SCSS"), ("wwwroot/css/theme.less", "Less")])
        {
            window.OpenFile(app.PathOf(file));
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            OpenDocument document = window.EditorArea.Active!;
            Ui.PlaceAfter(editor, "padding: 12px;");
            Ui.Press(window, "ENTER");
            TypeEach(window, "bord");
            Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("border-radius"), $"CSS's properties as one is typed in {file}");
            Assert.Equal(language, window.LanguageShown);
            Ui.Press(window, "ESCAPE");
            int typed = editor.Selections.Primary.Caret;
            editor.ApplyEdits([new TextEdit(typed - "bord".Length, "bord".Length, "colr: red;")]);
            Ui.WaitFor(() => document.Markers.Any(m => m.Kind == MarkerKind.Warning), $"the warning under the property CSS has not in {file}");
            Marker warning = Assert.Single(document.Markers, m => m.Kind == MarkerKind.Warning);
            Assert.Equal("colr", editor.Document.Snapshot.GetText(warning.Range.Start, warning.Range.Length));
            Assert.True(!document.Markers.Any(m => m.Kind == MarkerKind.Error),
                $"{file} was read as plain CSS, its {language} marked as errors: {string.Join("; ", document.Markers.Select(m => m.Message))}");
        }
        window.Close();
    }

    /// <summary>A stylesheet's class and an SCSS and a Less variable are renamed by the name the rename box shows, without
    /// its '.', '$' or '@', and keep it where declared and used: the rule stays a class's, the variable a variable. The class
    /// stands in a stylesheet no page links, so the components writing it are asked about first.</summary>
    private void A_stylesheets_class_and_variables_renamed_by_the_name_shown_keep_their_dot_and_sigil()
    {
        SkipWithoutNode();
        MainWindow window = app.Open("wwwroot/css/site.css", languageServer: false);
        List<string> asked = [];
        window.Confirm = (_, text, _) =>
        {
            asked.Add(text);
            return Task.FromResult(true);
        };
        foreach ((string file, string at, string shown, string name, string[] renamed) in (IEnumerable<(string, string, string, string, string[])>)[
            ("wwwroot/css/site.css", ".btn-pri", "btn-primary", "btn-main", [".btn-main {"]),
            ("wwwroot/css/theme.scss", "solid $acc", "accent", "brand", ["$brand: #1b6ec2;", "solid $brand;", "darken($brand, 10%)"]),
            ("wwwroot/css/theme.less", "solid @acc", "accent", "brand", ["@brand: #1b6ec2;", "solid @brand;", "darken(@brand, 10%)"])])
        {
            window.OpenFile(app.PathOf(file));
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            Ui.PlaceAfter(editor, at);
            Ui.Run(window, AppActions.Rename);
            Ui.WaitFor(() => window.Assist.Renaming == shown, $"the rename box on {shown} in {file}");
            window.KeyTextInput(name);
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => renamed.All(r => editor.Document.Snapshot.ToString().Contains(r, StringComparison.Ordinal)),
                () => $"{shown} renamed to {name} keeping what goes before it in {file}; the status bar said: {window.Status}\n{editor.Document.Snapshot}");
        }
        Assert.Contains("Tally.razor:7 btn-primary", Assert.Single(asked), StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>The web language servers, carried as one archive, are unpacked into a fresh cache the first time one is
    /// wanted, the status bar saying so, and the CSS server answers from that copy, which no edit may change; a second
    /// window, the copy found on disk rather than known to the process (as a second Passenger finds it), starts its server
    /// from it without unpacking again.</summary>
    private void The_web_servers_unpack_once_into_a_fresh_cache_saying_so_and_a_second_window_starts_its_server_from_that_copy()
    {
        SkipWithoutNode();
        string cache = PathNames.Canonical(TestFolders.Create("web-servers-"));
        string folder = TestFolders.Create("css-unpacked-");
        File.WriteAllText(Path.Combine(folder, "site.css"), Unknown);
        int Unpacks() => Ui.IdeLog().Split('\n').Count(line => line.Contains($" unpacked into {cache}", StringComparison.Ordinal));
        foreach (string open in (string[])["first", "second"])
        {
            // Each window's servers ask anew, as another Passenger's would.
            using IDisposable given = Passenger.App.Web.WebServerPackages.Give(cache);
            MainWindow window = Ui.OpenFolder(folder, languageServer: false, autosaves: false);
            List<string?> shown = [];
            window.Session.Web!.StateChanged += (_, _) => shown.Add(window.LanguageShown);
            try
            {
                window.OpenFile(Path.Combine(PathNames.Canonical(folder), "site.css"));
                OpenDocument document = window.EditorArea.Active!;
                Ui.WaitFor(() => document.Markers.Any(Warned),
                    () => $"the {open} window's CSS server's warning, its servers in {cache} ({window.LanguageShown}; the status bar says {window.Status})");
                string lib = Path.Combine(Passenger.App.Web.WebLanguages.Modules, "typescript", "lib", "lib.dom.d.ts");
                Assert.True(PathNames.IsUnder(lib, cache) && File.Exists(lib), $"The servers run from {Passenger.App.Web.WebLanguages.Modules}, not from their copy in {cache}");
                Assert.True(Passenger.App.Workspace.ReadOnlyFiles.Holds(lib), $"{lib}, a file of the copy the servers run from, may be edited, which would change them");
                Assert.True(open == "first" ? shown.Contains("CSS · unpacking the servers…") : !shown.Contains("CSS · unpacking the servers…"),
                    $"As the {open} window's server started the status bar said {string.Join(" | ", shown)}");
            }
            finally
            {
                window.Close();
            }
            Assert.True(Unpacks() == 1, $"After the {open} window the IDE's log names {Unpacks()} unpacks of the servers into {cache}, where the first was to unpack them and the second to find them there");
        }
    }

    /// <summary>A web language server still being configured as its folder closes is never installed for it: the JSON
    /// server's configuring held while package.json opens, the window closed, then let go, its process ends.</summary>
    private void A_web_server_still_being_configured_as_its_folder_closes_ends()
    {
        SkipWithoutNode();
        MainWindow window = app.Open("Program.cs", languageServer: false);
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        int server;
        try
        {
            Task<int> held = window.Session.Web!.HoldNextConfigure(release.Task);
            window.OpenFile(app.PathOf("package.json"));
            server = Ui.AwaitPumped(held, "the JSON server's configuring to be held", TimeSpan.FromMinutes(1));
            Assert.True(Processes.IsRunning(server), "The JSON server held at its configuring is not running");
        }
        finally
        {
            window.Close();
            release.SetResult();
        }
        Ui.PumpUntil(() => !Processes.IsRunning(server), "the JSON server, configured after its folder closed, to end", TimeSpan.FromSeconds(30));
    }

    /// <summary>File Structure on a JSON file lists its keys, nested under the objects they are in, as its server outlines
    /// them, each with the badge of its value's kind, and a key chosen is where the caret goes.</summary>
    private void File_structure_lists_a_JSON_files_keys_and_goes_to_the_one_chosen()
    {
        SkipWithoutNode();
        MainWindow window = app.Open("package.json", languageServer: false);
        OpenDocument document = window.EditorArea.Active!;
        Ui.WaitFor(() => window.Session.Web?.For(document) is { Lsp: not null }, "the JSON server's document of package.json");
        Ui.Run(window, AppActions.FileStructure);
        SymbolPopup structure = window.Popup as SymbolPopup
            ?? throw new Xunit.Sdk.XunitException($"File Structure on package.json opened {window.Popup?.GetType().Name ?? "nothing"}; the status bar said: {window.Status}");
        Ui.WaitFor(() => structure.IsSettled && structure.Rows.Any(r => r.Name == "build"), "package.json's outline, its scripts' keys among it");
        SymbolRow scripts = structure.Rows.First(r => r.Name == "scripts");
        Assert.Equal(0, scripts.Depth);
        SymbolRow build = structure.Rows.First(r => r.Name == "build");
        Assert.Equal(1, build.Depth);
        Assert.True(SymbolPopup.Badge(build.Kind) != SymbolPopup.Badge(SymbolRow.HeadingKind),
            $"The build script's key, a string, wears a Markdown heading's badge ({SymbolPopup.Badge(build.Kind).Letter}) in File Structure and the navigation bar");
        window.KeyTextInput("build");
        Ui.WaitFor(() => structure.IsSettled && structure.Rows.Select(r => r.Name).SequenceEqual(["scripts", "build"]), () => $"the outline filtered to the build script in its object, not [{string.Join(", ", structure.Rows.Select(r => r.Name))}]");
        Ui.Press(window, "DOWN");
        Assert.Equal("build", structure.Selected?.Name);
        Ui.Press(window, "ENTER");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Assert.Contains("\"build\"", editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line), StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>A minified JSON file, its two hundred objects on one line: the navigation bar names the object and key the
    /// caret is in, found by the caret's column, and follows it to another along the line (#2691), read from the file's own
    /// tokens with no server (#2692); an object's part lists its fellow items, read as the list opens, on its own.</summary>
    private static void In_a_JSON_file_of_one_line_the_navigation_bar_names_the_element_the_caret_is_in_by_its_column_following_it_along_the_line()
    {
        string folder = PathNames.Canonical(TestFolders.Create("json-one-line-"));
        string json = "[" + string.Join(",", Enumerable.Range(0, 200).Select(i => $"{{\"k\":{i},\"v\":\"w{i}\"}}")) + "]\n";
        string path = Path.Combine(folder, "items.json");
        File.WriteAllText(path, json);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            Assert.Null(window.OpenFile(path));
            CodeEditor editor = window.EditorArea.CodeEditor;
            NavigationBar bar = window.EditorArea.ActiveGroup.Navigation;
            editor.Focus();
            editor.Selections = SelectionSet.Single(json.IndexOf("\"w120\"", StringComparison.Ordinal) + 2);
            Ui.WaitFor(() => bar.Shown.SequenceEqual(["120", "v"]),
                () => $"the bar naming the 121st object's v, where the caret is on its one line, not {string.Join(" › ", bar.Shown)}: the bar names what holds the caret's line, not the caret");
            editor.Selections = SelectionSet.Single(json.IndexOf("\"k\":7,", StringComparison.Ordinal) + 5);
            Ui.WaitFor(() => bar.Shown.SequenceEqual(["7", "k"]), () => $"the bar following the caret along the line to the 8th object's k, not {string.Join(" › ", bar.Shown)}");
            Ui.Click(bar.Buttons[0]);
            SymbolPopup items = Assert.IsType<SymbolPopup>(window.Popup);
            Ui.WaitFor(() => items.IsSettled, "the file's items");
            Assert.True(items.Selected?.Name == "7" && items.Rows.Count == 200, $"The items' list opened on {items.Selected?.Name} of {items.Rows.Count}, not on the 8th of 200");
            Ui.Press(window, "Escape");
        }
        finally
        {
            window.Close();
        }
    }

    private void Package_json_completes_and_checks_by_its_schema_goes_from_a_dependency_to_its_package_and_renames_a_script_with_its_runs()
    {
        SkipWithoutNode();
        MainWindow window = app.Open("package.json", languageServer: false);
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;
        int value = editor.Document.Snapshot.ToString().IndexOf("\"private\": true", StringComparison.Ordinal) + "\"private\": ".Length;
        editor.ApplyEdits([new TextEdit(value, "true".Length, "\"yes\"")]);
        Ui.WaitFor(() => document.Markers.Any(m => m.Kind == MarkerKind.Warning), "the warning where the value is not what the schema says");
        Marker warning = Assert.Single(document.Markers, m => m.Kind == MarkerKind.Warning);
        Assert.Equal("\"yes\"", editor.Document.Snapshot.GetText(warning.Range.Start, warning.Range.Length));
        Assert.Contains("Incorrect type. Expected \"boolean\"", warning.Message, StringComparison.Ordinal);

        Ui.PlaceAfter(editor, "\"version\": \"1.0.0\",");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("\"");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("description"), "package.json's properties, from its schema");
        window.KeyTextInput("descr");
        Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "description", "the list narrowed to description");
        Ui.Press(window, "ENTER");
        Assert.StartsWith("  \"description\": \"", editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line), StringComparison.Ordinal);

        Ui.PlaceAfter(editor, "\"left-p");
        Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
        Ui.WaitFor(() => window.EditorArea.Active?.Path == app.Named("node_modules/left-pad/package.json"), "the installed package's own package.json");

        window.OpenFile(app.PathOf("package.json"));
        Ui.Settle();
        editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "\"bui");
        Ui.Run(window, AppActions.Rename);
        Ui.WaitFor(() => window.Assist.Renaming == "build", "the rename box on the script's name");
        // As typed, a letter outside ASCII and a + included, both of which a JSON serializer's default encoder escapes.
        window.KeyTextInput("compile+über");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("\"tsc -p .\"", StringComparison.Ordinal) && !editor.Document.Snapshot.ToString().Contains("\"build\"", StringComparison.Ordinal),
            "the script renamed");
        string renamed = editor.Document.Snapshot.ToString();
        Assert.True(renamed.Contains("\"compile+über\": \"tsc -p .\"", StringComparison.Ordinal) && renamed.Contains("\"watch\": \"npm run compile+über -- --watch\"", StringComparison.Ordinal),
            $"The script and its npm run were not renamed as typed:\n{renamed}");
        window.Close();
    }

    private void A_components_style_and_script_complete_check_go_to_declaration_and_rename_through_the_HTML_server()
    {
        SkipWithoutNode();
        MainWindow window = app.Open("Components/Pages/Styled.razor");
        CodeEditor editor = window.EditorArea.CodeEditor;
        OpenDocument document = window.EditorArea.Active!;

        Ui.PlaceAfter(editor, "color: #1b6ec2;");
        Ui.Press(window, "ENTER");
        TypeEach(window, "bord");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("border-radius"), "CSS's properties in the component's <style>");
        Ui.Press(window, "ESCAPE");
        int typed = editor.Selections.Primary.Caret;
        editor.ApplyEdits([new TextEdit(typed - "bord".Length, "bord".Length, "border: 1px solid;\n        colr: red;")]);
        Ui.WaitFor(() => document.Markers.Any(m => m.Message.Contains("Unknown property: 'colr'", StringComparison.Ordinal)),
            "the warning under the property CSS has not, in the component's <style>");
        Marker warning = document.Markers.First(m => m.Message.Contains("colr", StringComparison.Ordinal));
        Assert.Equal("colr", editor.Document.Snapshot.GetText(warning.Range.Start, warning.Range.Length));
        // Razor's @@ is the @ it compiles to: @@media is CSS's @media, nothing to mark.
        Assert.True(document.Markers.All(m => !editor.Document.Snapshot.GetLineText(editor.Document.Snapshot.GetLineFromOffset(m.Range.Start)).Contains("@@", StringComparison.Ordinal)),
            $"The component's <style> marks {string.Join(", ", document.Markers.Select(m => m.Message))}, where its @@media is CSS's @media");

        int call = editor.Document.Snapshot.ToString().IndexOf("    shout(\"hi\")", StringComparison.Ordinal) + 6;
        editor.Selections = SelectionSet.Single(call);
        Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
        int declared = editor.Document.Snapshot.ToString().IndexOf("function shout", StringComparison.Ordinal) + "function ".Length;
        Ui.WaitFor(() => editor.Selections.Primary.Caret == declared, "the caret at the script's function");

        Ui.Run(window, AppActions.Rename);
        Ui.WaitFor(() => window.Assist.Renaming == "shout", "the rename box on the script's function");
        window.KeyTextInput("yell");
        Ui.Press(window, "ENTER");
        Ui.WaitFor(() => editor.Document.Snapshot.ToString().Contains("    yell(\"hi\");", StringComparison.Ordinal), "the call renamed with the function");
        Assert.Contains("function yell(text)", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

        Ui.PlaceAfter(editor, "        return text");
        window.KeyTextInput(".");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("toUpperCase"), "a string's members in the component's <script>");
        window.Close();
    }

    /// <summary>A component's element over several lines folds at its start tag, its end tag in its placeholder, with its
    /// code block and method folding as C#'s own, in one list from Razor's answer; the element folded stays folded as the code
    /// block is typed in, which folds the block typed once Razor answers again, and the code block folded stays folded as the
    /// element is typed in (#2947).</summary>
    private void A_components_elements_fold_with_its_code_block_and_members_and_stay_folded_as_it_is_typed_in()
    {
        SkipWithoutNode();
        MainWindow window = app.Open("Components/Pages/Bell.razor");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.WaitFor(() => Folds(editor).Length == 3, () => $"the element, the code block and its method folding as Razor answers: {string.Join(", ", Folds(editor))}");
        Assert.Equal([(3, 5, "…</div>", FoldKind.Tag), (7, 20, "…}", FoldKind.Code), (11, 19, "{…}", FoldKind.Body)], Folds(editor));
        double codeBlock = editor.PointOf(editor.Document.Snapshot.GetLineStart(7)).Y;

        editor.GoTo(new TextPosition(4, 8));
        editor.Focus();
        Ui.Press(window, "control M , control S");
        Assert.Equal("…</div>", Assert.Single(editor.FoldRegions, r => r.Folded).Placeholder);
        Assert.Equal(codeBlock - (2 * editor.LineHeight), editor.PointOf(editor.Document.Snapshot.GetLineStart(7)).Y, 1);

        int statement = editor.Document.Snapshot.GetLine(18).End;
        editor.ApplyEdits([new TextEdit(statement, 0, "\n        if (module is null)\n        {\n            return;\n        }")]);
        Ui.WaitFor(() => Folds(editor).Length == 4, () => $"the if typed in the method folding once Razor answers again: {string.Join(", ", Folds(editor))}");
        Assert.Equal([(3, 5, "…</div>", FoldKind.Tag), (7, 24, "…}", FoldKind.Code), (11, 23, "{…}", FoldKind.Body), (19, 22, "{…}", FoldKind.Code)], Folds(editor));
        Assert.Equal(3, editor.Document.Snapshot.GetLineFromOffset(Assert.Single(editor.FoldRegions, r => r.Folded).Start));

        Ui.Press(window, "control M , control E");
        Assert.DoesNotContain(editor.FoldRegions, r => r.Folded);
        Assert.Equal(codeBlock, editor.PointOf(editor.Document.Snapshot.GetLineStart(7)).Y, 1);
        editor.GoTo(new TextPosition(8, 4));
        Ui.Press(window, "control M , control S");
        Assert.Equal("…}", Assert.Single(editor.FoldRegions, r => r.Folded).Placeholder);

        int element = editor.Document.Snapshot.GetLine(4).End;
        editor.ApplyEdits([new TextEdit(element, 0, "\n    <p class=\"chime\">\n        Chime\n    </p>")]);
        Ui.WaitFor(() => Folds(editor).Length == 5, () => $"the paragraph typed in the element folding once Razor answers again: {string.Join(", ", Folds(editor))}");
        Assert.Equal([(3, 8, "…</div>", FoldKind.Tag), (5, 7, "…</p>", FoldKind.Tag), (10, 27, "…}", FoldKind.Code), (14, 26, "{…}", FoldKind.Body),
            (22, 25, "{…}", FoldKind.Code)], Folds(editor));
        Assert.Equal(10, editor.Document.Snapshot.GetLineFromOffset(Assert.Single(editor.FoldRegions, r => r.Folded).Start));
        window.Close();
    }

    /// <summary>A stylesheet's rules, a script's region, class, method and object and a page's elements, style rule and script
    /// function fold as their servers answer, each block to its closer whether the server ends it on the line before (CSS's,
    /// TypeScript's) or on the closer's own (the page's script), and the script's run of line comments once, as its grammar
    /// reads it, though its server folds it too, short of the region beginning under it (#2949).</summary>
    private void A_stylesheet_a_script_and_a_pages_style_and_script_fold_each_block_to_its_closer_as_their_servers_answer()
    {
        SkipWithoutNode(typescript: true);
        string folder = PathNames.Canonical(TestFolders.Create("web-folds-"));
        File.WriteAllText(Path.Combine(folder, "site.css"), ".button {\n  color: red;\n}\n@media (min-width: 600px) {\n  .button {\n    color: green;\n  }\n}\n");
        File.WriteAllText(Path.Combine(folder, "shapes.ts"), "// one\n// two\n// #region Shapes\nexport class Square {\n  area(side: number): number {\n    return side * side;\n  }\n}\n"
            + "// #endregion\nconst point = {\n  x: 1,\n};\n");
        File.WriteAllText(Path.Combine(folder, "page.html"), "<html>\n<head>\n  <style>\n    .card {\n      color: red;\n    }\n  </style>\n</head>\n<body>\n  <script>\n"
            + "    function shout(text) {\n      return text;\n    }\n  </script>\n</body>\n</html>\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false, autosaves: false);
        try
        {
            foreach ((string file, (int, int, string, FoldKind)[] folds) in new (string, (int, int, string, FoldKind)[])[]
            {
                ("site.css", [(0, 2, FoldPlaceholder.BeforeBrace, FoldKind.Code), (3, 7, FoldPlaceholder.BeforeBrace, FoldKind.Code), (4, 6, FoldPlaceholder.BeforeBrace, FoldKind.Code)]),
                ("shapes.ts", [(0, 1, FoldPlaceholder.Hidden, FoldKind.Comment), (2, 8, FoldPlaceholder.Hidden, FoldKind.Region), (3, 7, FoldPlaceholder.BeforeBrace, FoldKind.Code),
                    (4, 6, FoldPlaceholder.BeforeBrace, FoldKind.Code), (9, 11, FoldPlaceholder.BeforeBrace, FoldKind.Code)]),
                ("page.html", [(0, 15, "…</html>", FoldKind.Tag), (1, 7, "…</head>", FoldKind.Tag), (2, 6, "…</style>", FoldKind.Tag), (3, 5, FoldPlaceholder.BeforeBrace, FoldKind.Code),
                    (8, 14, "…</body>", FoldKind.Tag), (9, 13, "…</script>", FoldKind.Tag), (10, 12, FoldPlaceholder.BeforeBrace, FoldKind.Code)]),
            })
            {
                window.OpenFile(Path.Combine(folder, file));
                CodeEditor editor = window.EditorArea.CodeEditor;
                Ui.WaitFor(() => Folds(editor).SequenceEqual(folds), () => $"{file} folding as its server answers: {string.Join(", ", Folds(editor))} ({window.LanguageShown}; {window.Status})");
            }
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>An editor's regions by the lines they start and end on, with their placeholders and kinds.</summary>
    private static (int First, int Last, string Placeholder, FoldKind Kind)[] Folds(CodeEditor editor) =>
        [.. editor.FoldRegions.Select(r => (editor.Document.Snapshot.GetLineFromOffset(r.Start), editor.Document.Snapshot.GetLineFromOffset(r.End), r.Placeholder, r.Kind))];

    /// <summary>A web language server whose process ends during its own start, before it has answered, is started again as
    /// one that ends later is, the status bar saying so, and its language comes back for the file open.</summary>
    private void A_stylesheets_language_server_that_ends_as_it_starts_is_started_again_saying_so_and_checks_the_file()
    {
        SkipWithoutNode();
        string folder = TestFolders.Create("css-ending-");
        File.WriteAllText(Path.Combine(folder, "site.css"), Unknown);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false, autosaves: false);
        List<string> said = [];
        using IDisposable following = Ui.FollowStatus(window, said);
        try
        {
            using (EndingAsTheyStart ending = new(CssServer, times: 1))
            {
                window.OpenFile(Path.Combine(PathNames.Canonical(folder), "site.css"));
                OpenDocument document = window.EditorArea.Active!;
                Ui.WaitFor(() => document.Markers.Any(Warned), () => $"the CSS server's warning once it was started again ({window.LanguageShown}; the status bar says {window.Status})");
                Assert.True(ending.Ended.Count == 1, $"The CSS language server was ended {ending.Ended.Count} times as it started, not once");
            }
            Assert.True(said.Contains("The CSS language server ended as it started; starting it again"),
                $"The status bar never said the server that ended as it started was started again; it said: {string.Join(" | ", said)}");
            Assert.Contains($"The CSS language server ended as it started for {window.Folder}", Ui.IdeLog());
            Assert.Equal("CSS", window.LanguageShown);
            Assert.Null(window.EditorArea.ActiveGroup.BannerText);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>What the CSS language server's command line names it by.</summary>
    private const string CssServer = "cssServerMain.js";

    /// <summary>A stylesheet with a property CSS has not, which its server warns of.</summary>
    private const string Unknown = ".card {\n    colr: red;\n}\n";

    private static bool Warned(Marker marker) => marker.Kind == MarkerKind.Warning && marker.Message.Contains("Unknown property: 'colr'", StringComparison.Ordinal);

    private void A_project_with_its_own_typescript_is_read_by_it()
    {
        SkipWithoutNode(typescript: true);
        string folder = TestFolders.Create("own-typescript-");
        CopyFolder(Path.Combine(Passenger.App.Web.WebLanguages.Modules, "typescript"), Path.Combine(folder, "node_modules", "typescript"));
        File.WriteAllText(Path.Combine(folder, "tsconfig.json"), "{ \"compilerOptions\": { \"strict\": true } }\n");
        File.WriteAllText(Path.Combine(folder, "main.ts"), "const n: number = 1;\n");
        MainWindow window = Ui.OpenFolder(folder, autosaves: false);
        try
        {
            window.OpenFile(Path.Combine(PathNames.Canonical(folder), "main.ts"));
            Ui.Settle();
            // The language said once, its TypeScript's version beside it.
            Ui.WaitFor(() => window.LanguageShown is { } shown && System.Text.RegularExpressions.Regex.IsMatch(shown, @"^TypeScript \d"),
                () => $"the status bar to name the TypeScript in use, saying the language once ({window.LanguageShown})");
            Assert.DoesNotContain("Passenger's", window.LanguageShown, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A project on TypeScript 7 (the tests' own, installed as npm lays it out, its program for this system beside
    /// it), which carries no tsserver.js: its own language server checks it, the status bar naming its version, completes a
    /// member, goes to a function's declaration in another file, renames it there and where it is imported, never aliasing
    /// the import, lays a file out in its own indent, and writes a quick fix's members in the indent of the file it writes
    /// in, one of two spaces and one of four open together; the refactorings it has none of grey, saying so.</summary>
    private void A_project_on_TypeScript_7_is_checked_completed_renamed_and_laid_out_by_its_own_language_server()
    {
        SkipWithoutNode();
        string folder = TypeScript7Project("typescript7-", withProgram: true);
        File.WriteAllText(Path.Combine(folder, ".editorconfig"), "root = true\n\n[items.ts]\nindent_style = space\nindent_size = 2\n\n[cart.ts]\nindent_style = space\nindent_size = 4\n");
        File.WriteAllText(Path.Combine(folder, "items.ts"),
            "export interface Item {\n  name: string;\n  price: number;\n}\n\nexport function total(items: Item[]): number {\n  return items.reduce((sum, item) => sum + item.price, 0);\n}\n");
        File.WriteAllText(Path.Combine(folder, "cart.ts"), "import { Item, total } from \"./items\";\n\nconst items: Item[] = [{ name: \"tea\", price: 3 }];\n"
            + "const sum: number = total(items);\nconst label: string = sum;\nconsole.log(label);\n");
        MainWindow window = Ui.OpenFolder(folder, autosaves: false);
        try
        {
            window.OpenFile(Path.Combine(PathNames.Canonical(folder), "cart.ts"));
            OpenDocument cart = window.EditorArea.Active!;
            CodeEditor editor = window.EditorArea.CodeEditor;
            Ui.WaitFor(() => window.LanguageShown == $"TypeScript {TypeScript7Version}",
                () => $"the status bar to name the project's TypeScript 7 as what checks cart.ts ({window.LanguageShown})");
            Ui.WaitFor(() => cart.Markers.Any(m => m.Kind == MarkerKind.Error),
                () => $"TypeScript 7's own language server to mark the number given to a string ({window.LanguageShown})");
            Marker error = Assert.Single(cart.Markers, m => m.Kind == MarkerKind.Error);
            Assert.Equal("label", cart.Text.Snapshot.GetText(error.Range.Start, error.Range.Length));
            Assert.StartsWith("TS2322: Type 'number' is not assignable to type 'string'", error.Message, StringComparison.Ordinal);
            Assert.Equal($"TypeScript {TypeScript7Version}'s language server offers no refactorings", window.Actions.WhyNot(AppActions.ExtractMethod, window.Actions.Context())?.Shown);

            Ui.PlaceAfter(editor, "console.log(label);");
            Ui.Press(window, "ENTER");
            window.KeyTextInput("sum");
            window.KeyTextInput(".");
            Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("toFixed"), "a number's members after its dot, from TypeScript 7");
            window.KeyTextInput("toF");
            Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "toFixed", "the list narrowed to toFixed");
            Ui.Press(window, "ENTER");
            Assert.Equal("sum.toFixed", editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line));

            Ui.PlaceAfter(editor, "const sum: number = tot");
            Ui.Press(window, Ui.Shortcut(AppActions.GoToDeclaration));
            Ui.WaitFor(() => window.EditorArea.Active != cart, () => $"items.ts opened at the function cart.ts imports; the status bar said: {window.Status}");
            OpenDocument items = window.EditorArea.Active!;
            Assert.Equal("items.ts", items.Name);
            Assert.Equal(new TextPosition(5, "export function ".Length), window.EditorArea.CodeEditor.CaretPosition);

            Ui.Run(window, AppActions.Rename);
            Ui.WaitFor(() => window.Assist.Renaming == "total", "the rename box on the function");
            window.KeyTextInput("sumOf");
            Ui.Press(window, "ENTER");
            Ui.WaitFor(() => cart.Text.Snapshot.ToString().Contains("const sum: number = sumOf(items);", StringComparison.Ordinal),
                () => $"the importing file's call renamed with the function; the status bar said: {window.Status}\n{cart.Text.Snapshot}");
            Assert.Contains("import { Item, sumOf } from \"./items\";", cart.Text.Snapshot.ToString(), StringComparison.Ordinal);
            Assert.Contains("export function sumOf(items: Item[]): number", items.Text.Snapshot.ToString(), StringComparison.Ordinal);

            CodeEditor shown = window.EditorArea.CodeEditor;
            shown.ApplyEdits([new TextEdit(shown.Document.Snapshot.Length, 0, "export const  spaced=sumOf( []);\nif (spaced) {\nconsole.log(spaced);\n}\n")]);
            Ui.Run(window, AppActions.Reformat);
            Ui.WaitFor(() => items.Text.Snapshot.ToString().Contains("export const spaced = sumOf([]);\nif (spaced) {\n  console.log(spaced);\n}", StringComparison.Ordinal),
                () => $"the statements laid out by TypeScript 7 in items.ts's two spaces; the status bar said: {window.Status}\n{items.Text.Snapshot}");

            // cart.ts, opened first, then items.ts, told TypeScript 7 their indents: each quick fix writes in its own file's.
            ImplementItem(window, items, "Basket", "  ");
            window.OpenFile(cart.Path);
            Ui.Settle();
            ImplementItem(window, cart, "Shelf", "    ");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A class implementing Item added to a file, its members written by TypeScript's quick fix, each at the indent given.</summary>
    private static void ImplementItem(MainWindow window, OpenDocument file, string name, string indent)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.ApplyEdits([new TextEdit(editor.Document.Snapshot.Length, 0, $"export class {name} implements Item {{\n}}\n")]);
        Ui.WaitFor(() => file.Markers.Any(m => m.Message.StartsWith("TS2420:", StringComparison.Ordinal)),
            () => $"the class marked as not implementing Item in {file.Name}: {string.Join("; ", file.Markers.Select(m => m.Message))}");
        Ui.PlaceAfter(editor, $"export class {name[..2]}");
        Ui.ShowFixes(window);
        ChooseOffered(window, "Implement interface 'Item'");
        string written = $"export class {name} implements Item {{\n{indent}name: string;\n{indent}price: number;\n}}";
        Ui.WaitFor(() => file.Text.Snapshot.ToString().Contains(written, StringComparison.Ordinal),
            () => $"Item's members written in {file.Name}'s own indent; the status bar said: {window.Status}\n{file.Text.Snapshot}");
    }

    /// <summary>A project on TypeScript 7 whose node_modules lacks its program for this system, as an install made elsewhere
    /// leaves it: Passenger's own TypeScript checks it, the banner saying so and why and offering the install that brings
    /// it, and once the program is there and the lockfile written, the project's own server checks it.</summary>
    private void A_project_on_TypeScript_7_without_its_program_for_this_system_is_checked_by_Passengers_TypeScript_saying_why_until_it_is_installed()
    {
        SkipWithoutNode(typescript: true);
        string folder = TypeScript7Project("typescript7-programless-", withProgram: false);
        File.WriteAllText(Path.Combine(folder, "package.json"), $"{{\n  \"name\": \"programless\",\n  \"private\": true,\n  \"devDependencies\": {{\n    \"typescript\": \"{TypeScript7Version}\"\n  }}\n}}\n");
        File.WriteAllText(Path.Combine(folder, "main.ts"), "const label: string = 1;\nconsole.log(label);\n");
        string program = Path.GetFileName(Assert.Single(Directory.GetDirectories(Path.Combine(TestPackages, "@typescript"))));
        MainWindow window = Ui.OpenFolder(folder, autosaves: false);
        try
        {
            window.OpenFile(Path.Combine(PathNames.Canonical(folder), "main.ts"));
            OpenDocument main = window.EditorArea.Active!;
            string said = $"The project's TypeScript {TypeScript7Version} cannot run here: its program for this system, @typescript/{program}, is not installed, so Passenger's own TypeScript checks this file.";
            Ui.WaitFor(() => window.EditorArea.ActiveGroup.BannerText == said,
                () => $"the banner to say why Passenger's TypeScript checks main.ts, not \"{window.EditorArea.ActiveGroup.BannerText}\" ({window.LanguageShown})");
            Assert.Equal("Run 'npm install'", window.EditorArea.ActiveGroup.BannerLink);
            Assert.EndsWith("(Passenger's)", window.LanguageShown, StringComparison.Ordinal);
            Ui.WaitFor(() => main.Markers.Any(m => m.Kind == MarkerKind.Error), "Passenger's TypeScript to mark the number given to a string");

            CopyFolder(Path.Combine(TestPackages, "@typescript"), Path.Combine(folder, "node_modules", "@typescript"));
            File.WriteAllText(Path.Combine(folder, "package-lock.json"), "{\n  \"name\": \"programless\",\n  \"lockfileVersion\": 3,\n  \"requires\": true,\n  \"packages\": {}\n}\n");
            Ui.WaitFor(() => window.LanguageShown == $"TypeScript {TypeScript7Version}" && window.EditorArea.ActiveGroup.BannerText is null,
                () => $"the project's TypeScript 7 to check main.ts once its program is installed ({window.LanguageShown}; the banner said \"{window.EditorArea.ActiveGroup.BannerText}\")");
            Ui.WaitFor(() => main.Markers.Any(m => m.Kind == MarkerKind.Error), "TypeScript 7 to mark the number given to a string");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A Yarn Plug'n'Play project on TypeScript 7, whose server reads no such layout: Passenger's own TypeScript
    /// checks it, the banner saying so and why, offering no install, which would change nothing.</summary>
    private void A_Yarn_Plug_n_Play_project_on_TypeScript_7_is_checked_by_Passengers_TypeScript_saying_why()
    {
        SkipWithoutNode(typescript: true);
        string folder = PathNames.Canonical(TestFolders.Create("typescript7-pnp-"));
        string typescript = System.Text.Json.JsonSerializer.Serialize("link:" + PathNames.Canonical(Path.Combine(TestPackages, "typescript7")).Replace('\\', '/'));
        File.WriteAllText(Path.Combine(folder, "package.json"), $"{{\n  \"name\": \"pnp-typescript7\",\n  \"private\": true,\n  \"devDependencies\": {{\n    \"typescript\": {typescript}\n  }}\n}}\n");
        EslintPrettierTests.Project.InstalledByYarn(folder);
        File.WriteAllText(Path.Combine(folder, "tsconfig.json"), "{ \"compilerOptions\": { \"strict\": true } }\n");
        File.WriteAllText(Path.Combine(folder, "main.ts"), "const label: string = 1;\nconsole.log(label);\n");
        MainWindow window = Ui.OpenFolder(folder, autosaves: false);
        try
        {
            window.OpenFile(Path.Combine(folder, "main.ts"));
            string said = $"The project's TypeScript {TypeScript7Version} cannot read a Yarn Plug'n'Play project's packages, so Passenger's own TypeScript checks this file.";
            Ui.WaitFor(() => window.EditorArea.ActiveGroup.BannerText == said,
                () => $"the banner to say why Passenger's TypeScript checks main.ts, not \"{window.EditorArea.ActiveGroup.BannerText}\" ({window.LanguageShown})");
            Assert.Null(window.EditorArea.ActiveGroup.BannerLink);
            Assert.EndsWith("(Passenger's)", window.LanguageShown, StringComparison.Ordinal);
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>The tests' own node packages, TypeScript 7 among them (as typescript7) with its program for this system.</summary>
    private static string TestPackages => Path.Combine(AppContext.BaseDirectory, "node-packages", "node_modules");

    /// <summary>The version of the tests' TypeScript 7, as its own package.json names it.</summary>
    private static string TypeScript7Version
    {
        get
        {
            using System.Text.Json.JsonDocument package = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(TestPackages, "typescript7", "package.json")));
            return JsonMembers.Value(package.RootElement, "version")?.GetString()
                ?? throw new InvalidOperationException("The tests' TypeScript 7 names no version in its package.json");
        }
    }

    /// <summary>A folder holding a project on the tests' TypeScript 7, installed as npm lays it out, with its program for this
    /// system or without it, and a tsconfig.json of strict checks.</summary>
    private static string TypeScript7Project(string prefix, bool withProgram)
    {
        string folder = TestFolders.Create(prefix);
        CopyFolder(Path.Combine(TestPackages, "typescript7"), Path.Combine(folder, "node_modules", "typescript"));
        if (withProgram)
        {
            CopyFolder(Path.Combine(TestPackages, "@typescript"), Path.Combine(folder, "node_modules", "@typescript"));
        }
        File.WriteAllText(Path.Combine(folder, "tsconfig.json"), "{ \"compilerOptions\": { \"strict\": true } }\n");
        return folder;
    }

    /// <summary>A folder's files copied into another, its folders made as they come.</summary>
    internal static void CopyFolder(string from, string to)
    {
        foreach (string file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    /// <summary>Text typed a key at a time, as a person types it: a name's first letter is what opens completion.</summary>
    private static void TypeEach(MainWindow window, string text)
    {
        foreach (char c in text)
        {
            window.KeyTextInput(c.ToString());
        }
    }

    /// <summary>Skips a test that needs the web language servers where there is no Node.js to run them, or, for one that
    /// needs the TypeScript server (<paramref name="typescript"/>), one older than it needs.</summary>
    internal static void SkipWithoutNode(bool typescript = false)
    {
        Assert.SkipWhen(Programs.Node() is null, NoNode);
        if (typescript)
        {
            string? old = TooOld();
            Assert.SkipWhen(old is not null, $"The TypeScript language server cannot run here: {old}");
        }
    }

    /// <inheritdoc cref="SkipWithoutNode"/>
    internal static async Task SkipWithoutNodeAsync(bool typescript = false)
    {
        Assert.SkipWhen(Programs.Node() is null, NoNode);
        if (typescript)
        {
            string? old = await TooOldAsync();
            Assert.SkipWhen(old is not null, $"The TypeScript language server cannot run here: {old}");
        }
    }

    private const string NoNode = "Node.js is not on the PATH, and the web language servers run on it";

    /// <summary><see cref="TooOldAsync"/> from the UI thread, the window's loop running meanwhile.</summary>
    private static string? TooOld() => Ui.Await(Waiting.Apart(() => TooOldAsync()), "the PATH's Node.js to say its version");

    /// <summary>Why the PATH's Node.js cannot run the TypeScript server, or null when it can, by the server's package as it
    /// is unpacked.</summary>
    private static async Task<string?> TooOldAsync()
    {
        Passenger.App.Web.NodeRuntime node = await Passenger.App.Web.NodeRuntime.FindAsync(null);
        await Passenger.App.Web.WebServerPackages.ReadyAsync(TestContext.Current.CancellationToken);
        return (node.Problem ?? node.TooOldFor(Path.Combine(Passenger.App.Web.WebLanguages.Modules, "typescript-language-server", "package.json"), "the TypeScript language server"))?.English;
    }
}
