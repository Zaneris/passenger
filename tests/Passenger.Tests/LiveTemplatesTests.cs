using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.CSharp;
using Passenger.App.Settings;
using Passenger.Editor;
using Passenger.Languages.CSharp;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>The Live Templates and Postfix Completion pages in Settings, and what Tab and completion then do in the
/// editor on a real project with its language server: a template turned off stays the word typed, one whose text is
/// edited writes its new text, one added fills in its variables as their macros say, and all of it is there again after
/// a restart; a postfix template that could wrap more than one expression asks which, and one turned off is offered no
/// more.</summary>
public sealed class LiveTemplatesTests : IClassFixture<LiveTemplatesTests.Project>, IDisposable
{
    private readonly Project project;
    private readonly string settings = TestFolders.Create("settings-");

    public LiveTemplatesTests(Project project)
    {
        this.project = project;
        project.Reset();
    }

    public void Dispose() => TestFolders.Delete(settings);

    /// <summary>Live and postfix templates as a person uses them: new's postfix makes an instance in an expression and
    /// Undo puts the suffix back, a postfix offered in completion and turned off, one asking which expression to wrap,
    /// and templates turned off, edited and added in Settings, every change there after a restart.</summary>
    [AvaloniaFact]
    public void Live_and_postfix_templates_expand_ask_which_expression_and_keep_their_settings_after_a_restart()
    {
        Flow.StepApart("new's postfix creates an instance and Undo restores the suffix", () => new LiveTemplatesTests(project), t => t.New_postfix_creates_an_instance_in_an_expression_and_undo_restores_the_suffix("Pair.new", "new Pair()"));
        Flow.StepApart("new's postfix creates an instance of a nested generic type", () => new LiveTemplatesTests(project), t => t.New_postfix_creates_an_instance_in_an_expression_and_undo_restores_the_suffix("System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<int>>.new", "new System.Collections.Generic.Dictionary<string, System.Collections.Generic.List<int>>()"));
        Flow.StepApart("new's postfix is offered in completion and can be turned off", () => new LiveTemplatesTests(project), t => t.New_postfix_is_offered_in_completion_and_can_be_turned_off());
        Flow.StepApart("a postfix template asks which expression to wrap when more than one fits, and Settings turn one or all off", () => new LiveTemplatesTests(project), t => t.A_postfix_template_asks_which_expression_to_wrap_when_more_than_one_fits_and_Settings_turn_one_or_all_off());
        Flow.StepApart("templates turned off, edited and added in Settings type as changed, and every change is there after a restart", () => new LiveTemplatesTests(project), t => t.Templates_turned_off_edited_and_added_in_Settings_type_as_changed_and_every_change_is_there_after_a_restart());
        Flow.StepApart("a template's variable used in several places completes where a type goes and its item fills every place", () => new LiveTemplatesTests(project), t => t.A_templates_variable_used_in_several_places_completes_where_a_type_goes_and_its_item_fills_every_place());
    }

    /// <summary>A template's variable used in several places, its places filled at once, is completed as a type is anywhere
    /// else it goes: the list opens as its name is typed, at its first place, and the item chosen goes in at every place,
    /// the template then going on to its next variable.</summary>
    private void A_templates_variable_used_in_several_places_completes_where_a_type_goes_and_its_item_fills_every_place()
    {
        MainWindow window = Open("Pair.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        window.ApplySettings(window.Settings with
        {
            LiveTemplates = new()
            {
                ["held"] = new TemplateChange
                {
                    Abbreviation = "held",
                    Text = "private readonly System.Collections.Generic.List<$TYPE$> $NAME$ = new System.Collections.Generic.List<$TYPE$>();\n\npublic $TYPE$ First$NAME$ => $NAME$[0];$END$",
                    Contexts = [TemplateScope.Member],
                },
            },
        });
        NewLine(window, "public int First;");
        window.KeyTextInput("held");
        Ui.Settle();
        Ui.Press(window, "ESCAPE");
        Ui.Press(window, "TAB");
        Assert.True(editor.IsInSnippet && editor.Selections.Count == 3, $"held filled in {editor.Selections.Count} places of its TYPE, where it fills its three at once");
        window.KeyTextInput("P");
        Ui.Settle();
        window.KeyTextInput("ai");
        Ui.WaitFor(() => window.Assist.CompletionChosen == "Pair",
            () => $"the list of types at TYPE's first place, Pair chosen, where it {(window.Assist.IsCompletionOpen ? $"chose {window.Assist.CompletionChosen}" : "did not open")}");
        Ui.Press(window, "ENTER");
        Assert.True(editor.IsInSnippet && editor.Selections.Count == 3 && !window.Assist.IsCompletionOpen,
            $"Pair went in with {editor.Selections.Count} carets, the template {(editor.IsInSnippet ? "going on" : "ended")}, where it goes in at TYPE's three places and the template goes on");
        Ui.Press(window, "TAB");
        window.KeyTextInput("Held");
        Ui.Press(window, "TAB");
        Assert.False(editor.IsInSnippet);
        Assert.True(Text(editor).Contains("    private readonly System.Collections.Generic.List<Pair> Held = new System.Collections.Generic.List<Pair>();\n", StringComparison.Ordinal)
            && Text(editor).Contains("    public Pair FirstHeld => Held[0];\n", StringComparison.Ordinal),
            $"The template wrote\n{Text(editor)}\nwhere Pair stands at TYPE's three places and Held at NAME's");
        window.Close();
    }

    /// <summary>A template turned off stays the word typed and one whose text is edited expands to its new text; a template
    /// added fills in its variables as their macros say; and every change is there after a restart.</summary>
    private void Templates_turned_off_edited_and_added_in_Settings_type_as_changed_and_every_change_is_there_after_a_restart()
    {
        MainWindow window = Open("Sum.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        SettingsDialog dialog = LiveTemplates(window);
        LiveTemplatesPane page = dialog.Templates;
        Assert.True(page.Choose("cw"), "The Live Templates page does not list cw");
        Ui.Settle();
        Assert.Equal("Console.WriteLine($END$);", page.TextBox.Text);
        Ui.Click(page.EnabledBox("cw")!);
        Assert.False(page.Chosen?.Enabled, "cw's check box did not turn it off");
        Assert.True(page.Choose("thr"), "The Live Templates page does not list thr");
        Type(page.TextBox, "throw new $EXCEPTION$(\"$MESSAGE$\");");
        dialog.Ok();
        Ui.Settle();

        NewLine(window, "int total = 0;");
        window.KeyTextInput("c");
        Ui.Settle();
        window.KeyTextInput("w");
        Ui.Settle();
        Assert.DoesNotContain("cw", window.Assist.CompletionLabels);
        Ui.Press(window, "ESCAPE");
        Ui.Press(window, "TAB");
        Assert.False(editor.IsInSnippet, "cw, turned off, still expanded");
        Assert.DoesNotContain("Console.WriteLine", Text(editor), StringComparison.Ordinal);

        NewLine(window, "int total = 0;");
        window.KeyTextInput("thr");
        Ui.Settle();
        Ui.Press(window, "ESCAPE");
        Ui.Press(window, "TAB");
        Assert.Contains("        throw new InvalidOperationException(\"\");\n", Text(editor), StringComparison.Ordinal);
        Assert.Equal("InvalidOperationException", Selected(editor));
        Ui.Press(window, "TAB");
        window.KeyTextInput("Not yet");
        Ui.Press(window, "TAB");
        Assert.False(editor.IsInSnippet);
        Assert.Contains("        throw new InvalidOperationException(\"Not yet\");\n", Text(editor), StringComparison.Ordinal);

        dialog = LiveTemplates(window);
        page = dialog.Templates;
        Ui.Click(page.NewButton);
        Assert.True(page.ShortcutBox.IsFocused, "A template just added does not have its shortcut ready to type");
        Type(page.ShortcutBox, "hello");
        Type(page.DescriptionBox, "Says hello");
        Type(page.TextBox, "Console.WriteLine(\"Hello from $TYPE$, $WHO$!\");$END$");
        Assert.Equal("C# statements", page.AvailabilityText.Text);
        Assert.True(page.GenerationButton.IsChecked == true, "A template added is not typed by its shortcut");

        // Edit variables: TYPE is the containing type's name, not to be typed over; WHO is the constant "world".
        Ui.Click(page.EditVariablesButton);
        TemplateVariablesDialog variables = DialogButtonsTests.Check(Assert.Single(dialog.OwnedWindows.OfType<TemplateVariablesDialog>()));
        Assert.Equal(["TYPE", "WHO"], variables.Variables.Select(v => v.Name));
        Assert.Equal("No macro selected", variables.MacroText);
        Choose(variables, "Containing type name");
        Ui.Click(variables.EditableBox);
        Assert.True(variables.Choose("WHO"));
        Choose(variables, "Constant value");
        Type(variables.ParameterBox, "world");
        Ui.Click(variables.DoneButton);
        Assert.Equal([new TemplateVariable("TYPE", "typeName", string.Empty, Editable: false), new TemplateVariable("WHO", "constant", "world")],
            page.Chosen?.Variables ?? []);

        // Its variables outlast a '$' before them, which pairs every later one anew until it has its own, and one taken away and put back (#4131).
        string hello = page.TextBox.Text!;
        TemplateVariable[] set = [.. page.Chosen!.Variables];
        foreach ((int start, string keys) in ((int, string)[])[(0, "$$"), (hello.IndexOf("$WHO", StringComparison.Ordinal), "")])
        {
            page.TextBox.Focus();
            page.TextBox.SelectionStart = page.TextBox.SelectionEnd = start + (keys.Length == 0 ? 1 : 0);
            if (keys.Length == 0)
            {
                Ui.Press(dialog, "BACK_SPACE");
                Assert.DoesNotContain("WHO", page.Chosen.VariablesInText().Select(v => v.Name));
                dialog.KeyTextInput("$");
            }
            foreach (char key in keys)
            {
                dialog.KeyTextInput(key.ToString());
            }
            Ui.Settle();
            Assert.Equal(set, page.Chosen.Variables);
            Type(page.TextBox, hello);
            Assert.Equal(set, page.Chosen.Variables);
        }

        // XAML's Surround With templates are among them, offered around more elements as their availability says.
        Assert.True(page.Choose("Border"), "The Live Templates page does not list XAML's Border");
        Assert.True(page.AvailabilityText.Text == SettingsWords.PlaceXamlOneElement.Shown && page.SurroundButton.IsChecked == true, $"Border is offered in '{page.AvailabilityText.Text}'");
        Ui.Click(page.AvailabilityButton);
        AvailabilityDialog places = DialogButtonsTests.Check(Assert.Single(dialog.OwnedWindows.OfType<AvailabilityDialog>()));
        Ui.Click(places.Box(TemplateAvailability.XamlElements));
        Ui.Click(places.OkButton);
        Assert.Equal(SurroundScope.Elements | SurroundScope.OneElement, page.Chosen?.Surround);

        // A template chosen by a click keeps the keys in the list, so Down chooses the one listed after it.
        int at = page.Rows.ToList().FindIndex(t => t.Abbreviation == "while");
        Assert.True(page.Choose("while"));
        Ui.Settle();
        ListBoxItem above = page.EnabledBox(page.Rows[at - 1].Abbreviation)!.FindAncestorOfType<ListBoxItem>()!;
        Ui.Click(above, new Point(above.Bounds.Width - 12, above.Bounds.Height / 2));
        Ui.Press(dialog, "DOWN");
        Assert.True(page.Chosen?.Abbreviation == "while", $"Down after a click on {page.Rows[at - 1].Abbreviation} chose {page.Chosen?.Abbreviation ?? "nothing"}, not while below it");
        Assert.True(page.Choose("while"));
        Ui.Settle();
        Ui.Click(page.EnabledBox("while")!);
        dialog.Ok();
        Ui.Settle();

        NewLine(window, "int total = 0;");
        window.KeyTextInput("h");
        Ui.Settle();
        window.KeyTextInput("ello");
        Ui.Settle();
        Assert.Contains("hello", window.Assist.CompletionLabels);
        Ui.Press(window, "ESCAPE");
        Ui.Press(window, "TAB");
        Assert.Contains("        Console.WriteLine(\"Hello from Sum, world!\");\n", Text(editor), StringComparison.Ordinal);
        Assert.True(Selected(editor) == "world", $"Tab went first to '{Selected(editor)}', not to WHO with TYPE passed over");
        window.KeyTextInput("you");
        Ui.Press(window, "TAB");
        Assert.False(editor.IsInSnippet);
        Assert.Contains("        Console.WriteLine(\"Hello from Sum, you!\");\n", Text(editor), StringComparison.Ordinal);
        window.Close();

        // Kept with the settings, a built-in one as what differs from it: after a restart all of it is as it was left.
        string kept = File.ReadAllText(Path.Combine(settings, "settings.json"));
        Assert.Contains("\"enabled\": false", kept, StringComparison.Ordinal);
        Assert.DoesNotContain("while ($CONDITION$)", kept, StringComparison.Ordinal);
        window = Open("Sum.cs");
        editor = window.EditorArea.CodeEditor;
        NewLine(window, "int total = 0;");
        window.KeyTextInput("hello");
        Ui.Settle();
        Ui.Press(window, "ESCAPE");
        Ui.Press(window, "TAB");
        Assert.Contains("        Console.WriteLine(\"Hello from Sum, world!\");\n", Text(editor), StringComparison.Ordinal);
        Ui.Press(window, "TAB");
        NewLine(window, "int total = 0;");
        window.KeyTextInput("while");
        Ui.Settle();
        Ui.Press(window, "ESCAPE");
        Ui.Press(window, "TAB");
        Assert.DoesNotContain("while (true)", Text(editor), StringComparison.Ordinal);
        dialog = LiveTemplates(window);
        Assert.True(dialog.Templates.Choose("hello"), "The template added is not listed after a restart");
        Assert.Equal("Says hello", dialog.Templates.DescriptionBox.Text);
        Assert.True(dialog.Templates.Choose("while"));
        Assert.False(dialog.Templates.Chosen?.Enabled, "while, turned off, is on again after a restart");
        Assert.True(dialog.Templates.Choose("Border"));
        Assert.Equal(SurroundScope.Elements | SurroundScope.OneElement, dialog.Templates.Chosen?.Surround);
        dialog.Close();
        window.Close();
    }

    /// <summary>Creating an instance leaves the caret ready for arguments, preserves the surrounding code, and undoes
    /// in one step.</summary>
    private void New_postfix_creates_an_instance_in_an_expression_and_undo_restores_the_suffix(string typed, string expanded)
    {
        MainWindow window = Open("Pair.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        NewLine(window, "int count = 2;");
        int start = editor.Selections.Primary.Caret;
        window.KeyTextInput(typed);
        Ui.Settle();
        Ui.Press(window, "ESCAPE");
        editor.Selections = SelectionSet.Single(start + typed.IndexOf(".new", StringComparison.Ordinal) + 4);
        string before = Text(editor);

        Ui.Press(window, "TAB");
        Assert.Equal(before[..start] + expanded + before[(start + typed.Length)..], Text(editor));
        Assert.True(editor.Selections.Primary.IsEmpty);
        Assert.Equal(start + expanded.IndexOf(')', StringComparison.Ordinal), editor.Selections.Primary.Caret);
        Ui.Run(window, EditorActions.Undo);
        Assert.Equal(before, Text(editor));
        window.Close();
    }

    /// <summary>The new postfix is offered with members, commits from completion, and obeys its Settings switch.</summary>
    private void New_postfix_is_offered_in_completion_and_can_be_turned_off()
    {
        MainWindow window = Open("Pair.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        NewLine(window, "int count = 2;");
        window.KeyTextInput("System.Text.StringBuilder");
        window.KeyTextInput(".");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("new"), "the new postfix after a type");
        window.KeyTextInput("new");
        Ui.Settle();
        Ui.Press(window, "TAB");
        Assert.Contains("new System.Text.StringBuilder()", Text(editor), StringComparison.Ordinal);

        SettingsDialog dialog = window.ShowSettings();
        Ui.Settle();
        dialog.Page = SettingsDialog.PostfixPage;
        Ui.Settle();
        Assert.True(dialog.Postfix.Choose("new"));
        Ui.Click(dialog.Postfix.EnabledBox("new")!);
        dialog.Ok();
        Ui.Settle();

        NewLine(window, "int count = 2;");
        window.KeyTextInput("System.Text.Encoding");
        window.KeyTextInput(".");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("UTF8"), "the type's static members");
        Assert.DoesNotContain("new", window.Assist.CompletionLabels);
        window.KeyTextInput("new");
        Ui.Settle();
        Ui.Press(window, "ESCAPE");
        Ui.Press(window, "TAB");
        Assert.Contains("System.Text.Encoding.new", Text(editor), StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>A postfix template that could wrap more than one expression asks which and wraps the one chosen, one that
    /// fits only one wraps it at once; one turned off in Settings is offered no more, postfix templates kept out of the
    /// list still expand on Tab, and postfix completion turned off leaves Tab a tab.</summary>
    private void A_postfix_template_asks_which_expression_to_wrap_when_more_than_one_fits_and_Settings_turn_one_or_all_off()
    {
        MainWindow window = Open("Pair.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        NewLine(window, "int count = 2;");
        window.KeyTextInput("int both = other.First + count.par");
        Ui.Settle();
        Ui.Press(window, "ESCAPE");
        Ui.Press(window, "TAB");

        // The innermost first, the one chosen highlighted in the editor.
        Assert.Equal("Select expression to parenthesize", window.Assist.OfferedTitle);
        Assert.Equal(["count", "other.First + count"], window.Assist.Offered);
        string text = Text(editor);
        int start = text.IndexOf("other.First + count.par", StringComparison.Ordinal);
        Assert.Equal([new TextRange(start + "other.First + ".Length, "count".Length)], editor.Highlights);
        Ui.Press(window, "DOWN");
        Assert.Equal([new TextRange(start, "other.First + count".Length)], editor.Highlights);
        Ui.Press(window, "ENTER");
        Assert.Contains("        int both = (other.First + count)\n", Text(editor), StringComparison.Ordinal);
        Assert.Empty(editor.Highlights);

        NewLine(window, "int count = 2;");
        window.KeyTextInput("count.not");
        Ui.Settle();
        Ui.Press(window, "ESCAPE");
        Ui.Press(window, "TAB");
        Assert.Empty(window.Assist.Offered);
        Assert.Contains("        !count\n", Text(editor), StringComparison.Ordinal);

        NewLine(window, "int count = 2;");
        window.KeyTextInput("count.");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("par"), "the postfix templates after the dot");
        Ui.Press(window, "ESCAPE");

        SettingsDialog dialog = window.ShowSettings();
        Ui.Settle();
        dialog.Query = "postfix";
        Ui.Settle();
        Assert.Equal([SettingsDialog.PostfixPage], dialog.Pages);
        Assert.True(dialog.Postfix.Choose("par"), "The Postfix Completion page does not list par");
        Ui.Settle();
        Ui.Click(dialog.Postfix.EnabledBox("par")!);
        dialog.Ok();
        Ui.Settle();

        NewLine(window, "int count = 2;");
        window.KeyTextInput("count.");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("not"), "the postfix templates after the dot");
        Assert.DoesNotContain("par", window.Assist.CompletionLabels);
        window.KeyTextInput("par");
        Ui.Settle();
        Ui.Press(window, "ESCAPE");
        Ui.Press(window, "TAB");
        Assert.DoesNotContain("(count)", Text(editor), StringComparison.Ordinal);

        dialog = window.ShowSettings();
        Ui.Settle();
        dialog.Page = SettingsDialog.PostfixPage;
        Ui.Settle();
        Ui.Click(dialog.Postfix.AutopopupBox);
        dialog.Ok();
        Ui.Settle();
        int negated = Text(editor).Split("        !count\n").Length;
        NewLine(window, "int count = 2;");
        window.KeyTextInput("count.");
        Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("ToString"), "count's members after the dot");
        Assert.DoesNotContain("not", window.Assist.CompletionLabels);
        window.KeyTextInput("not");
        Ui.Settle();
        Ui.Press(window, "ESCAPE");
        Ui.Press(window, "TAB");
        Assert.True(Text(editor).Split("        !count\n").Length == negated + 1, $"Tab after not, with postfix templates kept out of the list, did not expand it:\n{Text(editor)}");

        dialog = window.ShowSettings();
        Ui.Settle();
        dialog.Page = SettingsDialog.PostfixPage;
        Ui.Settle();
        Ui.Click(dialog.Postfix.EnableBox);
        Assert.True(dialog.Postfix.AutopopupBox is { IsEnabled: false } box && ToolTip.GetTip(box) as string == SettingsWords.PostfixOff.Shown,
            $"With postfix completion off, its autopopup box is not greyed saying why, its tip {ToolTip.GetTip(dialog.Postfix.AutopopupBox)}");
        dialog.Ok();
        Ui.Settle();
        NewLine(window, "int count = 2;");
        window.KeyTextInput("count.notnull");
        Ui.Settle();
        Ui.Press(window, "ESCAPE");
        Ui.Press(window, "TAB");
        Assert.DoesNotContain("if (count != null)", Text(editor), StringComparison.Ordinal);
        window.Close();
    }

    /// <summary>Settings opened on its Live Templates page, found by searching for it.</summary>
    private static SettingsDialog LiveTemplates(MainWindow window)
    {
        SettingsDialog dialog = window.ShowSettings();
        Ui.Settle();
        dialog.Query = "live templates";
        Ui.Settle();
        Assert.Equal(SettingsDialog.LiveTemplatesPage, dialog.Page);
        return dialog;
    }

    /// <summary>Edit variables' Change macro, choosing a macro by what Choose macro calls it.</summary>
    private static void Choose(TemplateVariablesDialog variables, string macro)
    {
        Ui.Click(variables.ChangeMacroButton);
        ChooseMacroDialog macros = DialogButtonsTests.Check(Assert.Single(variables.OwnedWindows.OfType<ChooseMacroDialog>()));
        Assert.True(macros.Choose(macro), $"Choose macro does not offer {macro}");
        Ui.Click(macros.OkButton);
        Assert.Equal(macro, variables.MacroText);
    }

    /// <summary>A new line after the first occurrence of some code, the editor focused.</summary>
    private static void NewLine(MainWindow window, string after)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        int at = Text(editor).IndexOf(after, StringComparison.Ordinal);
        Assert.True(at >= 0, $"'{after}' is not in the file");
        editor.Selections = SelectionSet.Single(at + after.Length);
        editor.Focus();
        Ui.Press(window, "ENTER");
    }

    private static string Text(CodeEditor editor) => editor.Document.Snapshot.ToString();

    private static string Selected(CodeEditor editor) => editor.Document.Snapshot.GetText(editor.Selections.Primary.Start, editor.Selections.Primary.Length);

    /// <summary>A field's text replaced, as typing over it does, and the dialog having heard it.</summary>
    private static void Type(TextBox box, string text)
    {
        box.Text = text;
        Ui.Settle();
    }

    /// <summary>A window that keeps its settings in the test's own folder, on the project with a file open once C# is ready,
    /// on the server the class's last window left running.</summary>
    private MainWindow Open(string file) => project.Open(Path.Combine(project.Folder, file), state: settings);

    /// <summary>A small console project on disk, restored once for every test, and the warm server they share on it; a
    /// window never saves what its test typed.</summary>
    public sealed class Project : SharedProject
    {
        public Project()
            : base("templates-")
        {
            File.WriteAllText(PathOf("Templates.csproj"),
                TestProjects.Console());
            File.WriteAllText(PathOf("Program.cs"), "class Program\n{\n    static void Main()\n    {\n        int sum = Sum.Of();\n    }\n}\n");
            File.WriteAllText(PathOf("Sum.cs"), "using System;\n\nstatic class Sum\n{\n    public static int Of()\n    {\n        int total = 0;\n        return total;\n    }\n}\n");
            File.WriteAllText(PathOf("Pair.cs"), "class Pair\n{\n    public int First;\n\n    public int Both(Pair other)\n    {\n        int count = 2;\n        return count;\n    }\n}\n");
        }
    }
}
