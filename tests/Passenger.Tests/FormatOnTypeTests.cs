using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input.Platform;
using Passenger.App;
using Passenger.App.Mcp;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>C# formatted as it is typed, on a real project and its language server: the ';' that ends a statement lays out
/// the statement, and the '}' that closes a block, or leaving a block whose '}' Enter wrote, lays out the block, as
/// Reformat Code would, one Undo taking each back with its key or alone; a for loop's header, a string and a comment stay
/// as typed, so does everything with the setting off, and an agent's edit is written as given. In Vim mode the layout
/// joins the insert session's one step, and . types again what the session typed. A doc comment is written as the server
/// writes it once its '///' is typed, and goes on at Enter in it.</summary>
[SameOnEverySystem]
public sealed class FormatOnTypeTests : IClassFixture<FormatOnTypeTests.Project>
{
    /// <summary>A method with an empty line in its body, where each test types at the left margin.</summary>
    private const string Empty = "static class Loop\n{\n    public static void Run()\n    {\n\n    }\n}\n";

    private readonly Project project;

    public FormatOnTypeTests(Project project)
    {
        this.project = project;
        project.Reset();
    }

    /// <summary>The issue's loop as laid out once typed, the method around it as written.</summary>
    private const string Laid = "static class Loop\n{\n    public static void Run()\n    {\n        for (var i = 0; i < 10; i += 1)\n        {\n            var x = i + 1;\n        }\n    }\n}\n";

    /// <summary>C# typed as a person types it is laid out at its ';', its '}' and Enter, each layout one step of Undo
    /// with the key that made it, as the file's .editorconfig puts braces; never in a string or a comment, with the
    /// setting off, or in an agent's edit; and in Vim mode joined to the insert session's one step, which '.' types
    /// again.</summary>
    [AvaloniaFact]
    public void C_sharp_typed_is_laid_out_at_its_semicolon_brace_and_enter_each_one_step_of_undo_and_never_where_it_is_text_or_an_agents()
    {
        MainWindow window = project.Open("Loop.cs");
        Passenger.App.Settings.AppSettings defaults = window.Settings;
        try
        {
            Flow.Step("the issue's loop typed as a person types it is laid out at its semicolon and as the caret leaves its block, each undone alone",
                () => The_issues_loop_typed_as_a_person_types_it_is_laid_out_at_its_semicolon_and_as_the_caret_leaves_its_block_each_undone_alone(window));
            ResetWindow(window, defaults);
            Flow.Step("a brace typed above the one Enter wrote closes the block with one brace laid out, and one Undo takes both back",
                () => A_brace_typed_above_the_one_enter_wrote_closes_the_block_with_one_brace_laid_out_and_one_undo_takes_both_back(window));
            ResetWindow(window, defaults);
            Flow.Step("the issue's initializer has its brace laid out on a line of its own at Enter, and one Undo takes both back",
                () => The_issues_initializer_has_its_brace_laid_out_on_a_line_of_its_own_at_enter_and_one_undo_takes_both_back(window));
            ResetWindow(window, defaults);
            Flow.Step("under an .editorconfig keeping braces on their line, Enter leaves the initializer's brace where it was typed",
                () => Under_an_editorconfig_keeping_braces_on_their_line_enter_leaves_the_initializers_brace_where_it_was_typed(window));
            ResetWindow(window, defaults);
            Flow.Step("a semicolon in a string or a comment, with the setting off, or typed on before the layout came, leaves the text as typed",
                () => A_semicolon_in_a_string_or_a_comment_with_the_setting_off_or_typed_on_before_the_layout_came_leaves_the_text_as_typed(window));
            ResetWindow(window, defaults);
            Flow.Step("three slashes above a method write its doc comment with the caret in its summary, and Enter goes on in it",
                () => Three_slashes_above_a_method_write_its_doc_comment_with_the_caret_in_its_summary_and_enter_goes_on_in_it(window));
            ResetWindow(window, defaults);
            Flow.Step("the issue's chain goes a level in at Enter after its start and back after its semicolon, one Undo taking each with its Enter",
                () => The_issues_chain_goes_a_level_in_at_enter_after_its_start_and_back_after_its_semicolon_one_undo_taking_each_with_its_enter(window));
            ResetWindow(window, defaults);
            Flow.Step("an agent's edit is written as given and never laid out",
                () => An_agents_edit_is_written_as_given_and_never_laid_out(window));
            ResetWindow(window, defaults);
            Flow.Step("a pasted method with no indentation is laid out by C#'s rules, one Undo leaving it as it came and a second taking it",
                () => A_pasted_method_with_no_indentation_is_laid_out_by_c_sharps_rules_one_undo_leaving_it_as_it_came_and_a_second_taking_it(window));
            ResetWindow(window, defaults);
            Flow.Step("in Vim mode the layout joins the insert session's one step, and dot types again what the keys typed",
                () => In_vim_mode_the_layout_joins_the_insert_sessions_one_step_and_dot_types_again_what_the_keys_typed(window));
        }
        finally
        {
            window.ApplySettings(defaults);
            window.Close();
        }
    }

    /// <summary>#3683: a method copied with its indentation lost moves to the class's level and is laid out there by the language
    /// server, both one step of Undo after the paste's.</summary>
    private static void A_pasted_method_with_no_indentation_is_laid_out_by_c_sharps_rules_one_undo_leaving_it_as_it_came_and_a_second_taking_it(MainWindow window)
    {
        const string Flat = "public static void Pasted()\n{\nif (true)\n{\nRun();\n}\n}\n";
        Open(window, "Loop.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string before = editor.Document.Snapshot.ToString();
        editor.Focus();
        Ui.PlaceAfter(editor, "static class Loop\n{\n");
        Ui.Await(window.Clipboard!.SetTextAsync(Flat), "the clipboard to take the method");
        Ui.Run(window, EditorActions.Paste);
        Ui.Settle();
        string laid = before.Replace("{\n    public static void Run", "{\n    public static void Pasted()\n    {\n        if (true)\n        {\n            Run();\n        }\n    }\n    public static void Run", StringComparison.Ordinal);
        Assert.True(editor.Document.Snapshot.ToString() == laid, $"The method pasted with no indentation was not laid out:\n{editor.Document.Snapshot}");
        Ui.Run(window, EditorActions.Undo);
        string came = before.Replace("static class Loop\n{\n", "static class Loop\n{\n" + Flat, StringComparison.Ordinal);
        Assert.True(editor.Document.Snapshot.ToString() == came, $"One Undo did not leave the method as it came:\n{editor.Document.Snapshot}");
        Ui.Run(window, EditorActions.Undo);
        Assert.True(editor.Document.Snapshot.ToString() == before, $"A second Undo did not take the method back:\n{editor.Document.Snapshot}");
    }

    /// <summary>#2014's chain typed in a method as a person types it: Enter after its start goes a level in from the
    /// statement, Enter after a link keeps the chain's level, and Enter after the ';' that ends it goes back to the
    /// statement's. One Undo takes Enter and the indentation it was given back together.</summary>
    private static void The_issues_chain_goes_a_level_in_at_enter_after_its_start_and_back_after_its_semicolon_one_undo_taking_each_with_its_enter(MainWindow window)
    {
        Open(window, "Blocks.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string Line() => editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line);
        void Enter()
        {
            Ui.Press(window, "ESCAPE");
            Ui.Press(window, "ENTER");
            Ui.Settle();
        }
        void AssertAt(string indent, string after)
        {
            Assert.True(Line() == indent && editor.CaretPosition.Column == indent.Length,
                $"Enter after {after} did not put the caret at '{indent}': '{Line()}', the caret at {editor.CaretPosition.Column}\n{editor.Document.Snapshot}");
        }
        Ui.PlaceAfter(editor, "    {\n        ");
        editor.Focus();
        window.KeyTextInput("args");
        Ui.Settle();
        string started = editor.Document.Snapshot.ToString();
        Enter();
        AssertAt("            ", "the chain's start");
        string continued = editor.Document.Snapshot.ToString();

        Ui.Run(window, EditorActions.Undo);
        Assert.True(editor.Document.Snapshot.ToString() == started, $"One Undo did not take Enter and its indentation back together:\n{editor.Document.Snapshot}");
        Ui.Run(window, EditorActions.Redo);
        Assert.True(editor.Document.Snapshot.ToString() == continued, $"Redo did not bring Enter back with its indentation:\n{editor.Document.Snapshot}");

        window.KeyTextInput(".Reverse()");
        Ui.Settle();
        Enter();
        AssertAt("            ", "a link of the chain");
        window.KeyTextInput(".ToArray()");
        Ui.Settle();
        window.KeyTextInput(";");
        Ui.Settle();
        Enter();
        AssertAt("        ", "the chain's ';'");
        Assert.True(editor.Document.Snapshot.ToString() == Blocks.Replace("    {\n        \n", "    {\n        args\n            .Reverse()\n            .ToArray();\n        \n", StringComparison.Ordinal),
            $"The chain was not laid out a level in from its statement:\n{editor.Document.Snapshot}");
    }

    /// <summary>The issue's loop typed at the left margin as a person types it here, '{' and Enter writing its '}': its
    /// header's ';'s change nothing, the body's ';' lays out the statement it ends, the caret after it, and Down, leaving
    /// the block, lays out the loop whole. Each layout is a step of Undo of its own key or move: Undo takes the loop's
    /// back alone, and again the ';' with its statement's.</summary>
    private static void The_issues_loop_typed_as_a_person_types_it_is_laid_out_at_its_semicolon_and_as_the_caret_leaves_its_block_each_undone_alone(MainWindow window)
    {
        Open(window, "Loop.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string Line() => editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line);
        (string beforeSemicolon, string statement) = TypeTheLoop(window, editor);

        Ui.Run(window, EditorActions.Undo);
        Assert.True(editor.Document.Snapshot.ToString() == beforeSemicolon,
            $"One Undo did not take the ';' and its layout back together, to the statement as typed:\n{editor.Document.Snapshot}");
        Ui.Run(window, EditorActions.Redo);
        Assert.True(editor.Document.Snapshot.ToString() == statement, $"Redo did not bring the ';' back laid out:\n{editor.Document.Snapshot}");

        // Down goes past the '}' that '{' and Enter wrote: the block is left.
        Ui.Press(window, "DOWN");
        Assert.True(editor.Document.Snapshot.ToString() == Laid, $"Leaving the loop's block did not lay the loop out:\n{editor.Document.Snapshot}");
        Assert.True(Line() == "        }" && editor.CaretPosition.Column == Line().Length,
            $"The caret did not stay after the block's '}}' it went to: '{Line()}', the caret at {editor.CaretPosition.Column}");

        Ui.Run(window, EditorActions.Undo);
        Assert.True(editor.Document.Snapshot.ToString() == statement, $"One Undo did not take the loop's layout back alone:\n{editor.Document.Snapshot}");
        Ui.Run(window, EditorActions.Undo);
        Assert.True(editor.Document.Snapshot.ToString() == beforeSemicolon, $"A second Undo did not take the ';' and its layout back:\n{editor.Document.Snapshot}");
    }

    /// <summary>A '}' typed on a line of its own above the '}' that '{' and Enter wrote types over that one, the line it was
    /// typed on taken away, so the loop has one brace, and lays the loop out, the caret after it; one Undo takes the brace
    /// and the layout back together, the line typed on with them.</summary>
    private static void A_brace_typed_above_the_one_enter_wrote_closes_the_block_with_one_brace_laid_out_and_one_undo_takes_both_back(MainWindow window)
    {
        Open(window, "Loop.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string Line() => editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line);
        TypeTheLoop(window, editor);
        Ui.Press(window, "ENTER");
        string above = editor.Document.Snapshot.ToString();
        Assert.True(Line().Trim().Length == 0, $"Enter after the statement did not start a line of its own: '{Line()}'");

        window.KeyTextInput("}");
        Ui.Settle();
        Assert.True(editor.Document.Snapshot.ToString() == Laid, $"The '}}' typed above the written one did not close the loop with one brace, laid out:\n{editor.Document.Snapshot}");
        Assert.True(Line() == "        }" && editor.CaretPosition.Column == Line().Length,
            $"The caret did not stay after the '}}' typed: '{Line()}', the caret at {editor.CaretPosition.Column}");

        Ui.Run(window, EditorActions.Undo);
        Assert.True(editor.Document.Snapshot.ToString() == above, $"One Undo did not take the '}}' and the loop's layout back together:\n{editor.Document.Snapshot}");
    }

    /// <summary>Types the issue's loop at the left margin of Run()'s empty line as a person types it: the header in runs
    /// with each ';' alone, Enter, '{' (which writes its '}'), Enter (which pushes it down, the braces indented where the
    /// block's layout has them), the statement and its ';'. Returns the text before that ';' and once it laid its
    /// statement out.</summary>
    private static (string BeforeSemicolon, string Statement) TypeTheLoop(MainWindow window, CodeEditor editor)
    {
        string Line() => editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line);
        Ui.PlaceAfter(editor, "Run()\n    {\n");
        editor.Focus();
        foreach (string typed in (string[])["for (var i=0", ";", "i<10", ";", "i+=1", ")"])
        {
            window.KeyTextInput(typed);
            Ui.Settle();
        }
        Assert.Equal("for (var i=0;i<10;i+=1)", Line());

        Ui.Press(window, "ENTER");
        window.KeyTextInput("{");
        Ui.Settle();
        Ui.Press(window, "ENTER");
        Assert.True(editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line + 1) == "        }", $"'{{' and Enter did not write the block's '}}' below, laid out:\n{editor.Document.Snapshot}");
        window.KeyTextInput("var x=i+1");
        Ui.Settle();
        string beforeSemicolon = editor.Document.Snapshot.ToString();
        window.KeyTextInput(";");
        Ui.Settle();
        // Indented where the statement stands in the method, as Reformat Code would: the loop around it is laid out as its block closes.
        Assert.True(Line() == "            var x = i + 1;" && editor.CaretPosition.Column == Line().Length,
            $"The ';' did not lay out the statement it ends, the caret after it: '{Line()}', the caret at {editor.CaretPosition.Column}\n{editor.Document.Snapshot}");
        return (beforeSemicolon, editor.Document.Snapshot.ToString());
    }

    /// <summary>A ';' typed in a string or a comment changes nothing; turned off in Settings, a statement's ';' leaves it as
    /// typed; and a key typed before the server's layout came leaves the text as the keys made it. A ';' that chooses what
    /// completion offers before it still lays out the statement it ends.</summary>
    private static void A_semicolon_in_a_string_or_a_comment_with_the_setting_off_or_typed_on_before_the_layout_came_leaves_the_text_as_typed(MainWindow window)
    {
        Open(window, "Loop.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string Line() => editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line);
        Ui.PlaceAfter(editor, "Run()\n    {\n");
        editor.Focus();

        void TypeLine(string text, string end)
        {
            window.KeyTextInput(text);
            Ui.Settle();
            window.KeyTextInput(end);
            Ui.Settle();
        }
        TypeLine("var s=\"a=b", ";");
        Assert.Equal("var s=\"a=b;", Line());
        Ui.Press(window, "ENTER");
        TypeLine("// x=1", ";");
        Assert.Equal("// x=1;", Line());
        Ui.Press(window, "ENTER");

        window.ApplySettings(window.Settings with { FormatOnType = false });
        Ui.Settle();
        TypeLine("int y=1", ";");
        Assert.Equal("int y=1;", Line());
        window.ApplySettings(window.Settings with { FormatOnType = true });
        Ui.Settle();

        // The layout's answer held until a key is typed after the ';'.
        Ui.Press(window, "ENTER");
        window.KeyTextInput("int z=2");
        Ui.Settle();
        TaskCompletionSource released = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task held = window.CSharpService!.Session!.Server.HoldNextAnswer(Passenger.Lsp.LspMethods.OnTypeFormatting, _ => true, released.Task);
        try
        {
            window.KeyTextInput(";");
            Ui.PumpUntil(() => held.IsCompleted, "the server's layout of the statement, held");
            window.KeyTextInput(" ");
        }
        finally
        {
            released.SetResult();
        }
        Ui.Settle();
        Assert.Equal("int z=2; ", Line());

        // Typed on its own once more, the same statement is laid out.
        Ui.Press(window, "BACK_SPACE");
        Ui.Press(window, "BACK_SPACE");
        window.KeyTextInput(";");
        Ui.Settle();
        Assert.True(Line().TrimStart() == "int z = 2;", $"A statement's ';' was not laid out once its answer came in time: '{Line()}'");

        // A ';' that chooses the name completion offers lays out the statement it ends all the same.
        Ui.Press(window, "ENTER");
        window.KeyTextInput("int w=z");
        Ui.WaitFor(() => window.Assist.IsCompletionOpen && window.Assist.CompletionLabels.FirstOrDefault() == "z", "the local z offered after the '='");
        window.KeyTextInput(";");
        Ui.Settle();
        Assert.True(Line().TrimStart() == "int w = z;", $"A ';' choosing the completion did not lay out the statement it ends: '{Line()}'");
    }

    /// <summary>An agent's edit writing a statement and a block is written as given: only typing is laid out.</summary>
    private static void An_agents_edit_is_written_as_given_and_never_laid_out(MainWindow window)
    {
        Open(window, "Loop.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        PassengerTools agent = new(window);
        const string Written = "    {\nfor (var i=0;i<10;i+=1)\n{\n    var x=i+1;\n}\n";
        Ui.Await(agent.Edit("Loop.cs", "    {\n\n", Written), "the agent's edit");
        Ui.Settle();
        Assert.True(editor.Document.Snapshot.ToString() == Empty.Replace("    {\n\n", Written, StringComparison.Ordinal),
            $"The agent's edit was not written as given:\n{editor.Document.Snapshot}");
    }

    /// <summary>In Vim mode a statement typed in an insert session is laid out at its ';' within the session's one step of
    /// Undo, and . on another line types again what the session's keys typed, laid out as they were, its indent the
    /// layout's alone.</summary>
    private static void In_vim_mode_the_layout_joins_the_insert_sessions_one_step_and_dot_types_again_what_the_keys_typed(MainWindow window)
    {
        Open(window, "Twice.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        window.ApplySettings(window.Settings with { VimMode = true });
        Ui.Settle();
        Ui.PlaceAfter(editor, "Run()\n    {\n");
        editor.Focus();
        string before = editor.Document.Snapshot.ToString();

        Ui.Type(window, "I", "i");
        window.KeyTextInput("int x=1");
        Ui.Settle();
        window.KeyTextInput(";");
        Ui.Settle();
        Ui.Press(window, "ESCAPE");
        string laid = editor.Document.Snapshot.ToString();
        Assert.True(laid == before.Replace("{\n\n", "{\n        int x = 1;\n", StringComparison.Ordinal), $"The ';' typed in the insert session did not lay out its statement:\n{laid}");

        Ui.Type(window, "U", "u");
        Assert.True(editor.Document.Snapshot.ToString() == before, $"u did not take the insert session back whole, its layout with it:\n{editor.Document.Snapshot}");
        Ui.Press(window, "control R");
        Assert.True(editor.Document.Snapshot.ToString() == laid, $"Ctrl+R did not bring the session back laid out:\n{editor.Document.Snapshot}");

        Ui.Type(window, "J", "j");
        Ui.Type(window, "J", "j");
        Ui.Type(window, "PERIOD", ".");
        Ui.Settle();
        Assert.True(editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line) == "int x = 1;",
            $". did not type again what the session's keys typed, laid out as they were:\n{editor.Document.Snapshot}");
    }

    /// <summary>A method of parameters and a value, the indented empty line above it where its doc comment is typed.</summary>
    private const string Undocumented = "static class Documented\n{\n    \n    public static int Add(int left, int right) => left + right;\n}\n";

    /// <summary>'///' typed above a method, a key at a time, writes its doc comment as the server writes it: a summary, a
    /// param of each parameter and its returns, the caret in the summary; one Undo takes the comment back with the third
    /// '/'. Enter after the summary's words goes on in the comment, its next line's '///' written.</summary>
    private static void Three_slashes_above_a_method_write_its_doc_comment_with_the_caret_in_its_summary_and_enter_goes_on_in_it(MainWindow window)
    {
        Open(window, "Documented.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        string Line() => editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line);
        Ui.PlaceAfter(editor, "{\n    ");
        editor.Focus();
        foreach (string slash in (string[])["/", "/", "/"])
        {
            window.KeyTextInput(slash);
            Ui.Settle();
        }
        string documented = Undocumented.Replace("    \n", "    /// <summary>\n    /// \n    /// </summary>\n    /// <param name=\"left\"></param>\n    /// <param name=\"right\"></param>\n"
            + "    /// <returns></returns>\n", StringComparison.Ordinal);
        Assert.True(editor.Document.Snapshot.ToString() == documented, $"'///' above the method did not write its doc comment:\n{editor.Document.Snapshot}");
        Assert.True(Line() == "    /// " && editor.CaretPosition.Column == Line().Length && editor.CaretPosition.Line == 3,
            $"The caret is not in the summary: line {editor.CaretPosition.Line} '{Line()}', column {editor.CaretPosition.Column}");

        Ui.Run(window, EditorActions.Undo);
        Assert.True(editor.Document.Snapshot.ToString() == Undocumented.Replace("    \n", "    //\n", StringComparison.Ordinal),
            $"One Undo did not take the doc comment back with its third '/':\n{editor.Document.Snapshot}");
        Ui.Run(window, EditorActions.Redo);
        Assert.True(editor.Document.Snapshot.ToString() == documented, $"Redo did not bring the doc comment back:\n{editor.Document.Snapshot}");

        editor.GoTo(new TextPosition(3, 8));
        window.KeyTextInput("Adds two numbers.");
        Ui.Settle();
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Assert.True(Line() == "    /// " && editor.CaretPosition.Column == Line().Length,
            $"Enter in the doc comment did not go on in it: '{Line()}', the caret at {editor.CaretPosition.Column}\n{editor.Document.Snapshot}");
    }

    /// <summary>A class with an indented empty line in its body and one in a method's, where the block tests type.</summary>
    private const string Blocks = "using System;\n\nclass Blocks\n{\n    \n    public static void Run(string[] args)\n    {\n        \n    }\n}\n";

    /// <summary><see cref="Blocks"/> under an .editorconfig that keeps a block's '{' on the line before it.</summary>
    private const string KeptBlocks = "using System;\n\nclass KeptBlocks\n{\n    \n    public static void Run(string[] args)\n    {\n        \n    }\n}\n";

    /// <summary>The issue's initializer typed key by key in a method as a person types it: '{' writes its '}', and Enter
    /// between them lays the '{' out on a line of its own at the statement's indentation, as the file's formatting (C#'s
    /// default, no .editorconfig saying otherwise) puts it, the caret on the empty line between at the block's
    /// indentation. One Undo takes Enter and its layout back together, to the braces as typed.</summary>
    private static void The_issues_initializer_has_its_brace_laid_out_on_a_line_of_its_own_at_enter_and_one_undo_takes_both_back(MainWindow window)
    {
        Open(window, "Blocks.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "    {\n        ");
        editor.Focus();
        string typed = TypeBlock(window, editor, "var item = new", "(", ")", " ");
        Assert.True(typed == Blocks.Replace("    {\n        \n", "    {\n        var item = new() {}\n", StringComparison.Ordinal),
            $"The keys did not type the initializer's braces as a pair:\n{typed}");

        Ui.Press(window, "ENTER");
        AssertOpened(editor, Blocks.Replace("    {\n        \n", "    {\n        var item = new()\n        {\n            \n        }\n", StringComparison.Ordinal),
            "the initializer's");

        Ui.Run(window, EditorActions.Undo);
        Assert.True(editor.Document.Snapshot.ToString() == typed && editor.Document.Snapshot[editor.Selections.Primary.Caret - 1] == '{',
            $"One Undo did not take Enter and its layout back together, to the braces as typed, the caret between:\n{editor.Document.Snapshot}");
    }

    /// <summary>Under an .editorconfig that keeps a block's '{' on its line, Enter between the initializer's braces leaves
    /// the '{' where it was typed, the caret on the empty line between at the block's indentation.</summary>
    private static void Under_an_editorconfig_keeping_braces_on_their_line_enter_leaves_the_initializers_brace_where_it_was_typed(MainWindow window)
    {
        Open(window, "Kept/Blocks.cs");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.PlaceAfter(editor, "    {\n        ");
        editor.Focus();
        TypeBlock(window, editor, "var item = new", "(", ")", " ");
        Ui.Press(window, "ENTER");
        AssertOpened(editor, KeptBlocks.Replace("    {\n        \n", "    {\n        var item = new() {\n            \n        }\n", StringComparison.Ordinal),
            "the initializer's, kept on its line,");
    }

    /// <summary>Opens a project file in the shared window and gives its editor the keys.</summary>
    private static void Open(MainWindow window, string file)
    {
        window.OpenFile(file);
        window.EditorArea.CodeEditor.Focus();
        Ui.Settle();
    }

    /// <summary>Dismisses popups, restores settings and closes open tabs without saving so the next step starts clean.</summary>
    private void ResetWindow(MainWindow window, Passenger.App.Settings.AppSettings defaults)
    {
        window.Assist.Dismiss(window);
        if (window.IsPopupOpen || window.Assist.IsCompletionOpen || window.Assist.HoverText is not null)
        {
            Ui.Press(window, "ESCAPE");
        }
        window.ApplySettings(defaults);
        List<(string Path, string Text)> dirty = [];
        foreach (Passenger.App.Workspace.OpenDocument open in window.EditorArea.Documents.ToList())
        {
            if (open.Text.IsModified && open.Path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
                && PathNames.IsUnder(open.Path, project.Folder) && File.Exists(open.Path))
            {
                dirty.Add((open.Path, File.ReadAllText(open.Path)));
            }
            window.EditorArea.CloseDeleted(open);
        }
        window.EditorArea.CloseAll();
        window.EditorArea.Commands.Clear();
        Ui.Settle();
        if (dirty.Count > 0 && window.CSharpService is { IsReady: true, Session: not null })
        {
            foreach ((string path, string text) in dirty)
            {
                WaitHeld(window, path, text);
            }
        }
    }

    /// <summary>Waits until the language server holds <paramref name="path"/> as <paramref name="text"/>.</summary>
    private static void WaitHeld(MainWindow window, string path, string text)
    {
        string held = Passenger.Roslyn.Extension.TextHash.Of(text);
        string served = PathNames.Canonical(path);
        Task<IReadOnlyList<Passenger.Roslyn.Extension.TextHeld>>? asking = null;
        Ui.WaitFor(() =>
        {
            if (asking is { IsCompletedSuccessfully: true } done && done.Result is [{ Hash: { } hash }] && hash == held)
            {
                return true;
            }
            if (asking is null || asking.IsCompleted)
            {
                asking = window.CSharpService!.Session!.HeldTextsAsync([served], TestContext.Current.CancellationToken);
            }
            return false;
        }, $"the language server to hold {Path.GetFileName(path)} as it was written");
    }

    /// <summary>Types each of <paramref name="keys"/> alone, as a person types them, then '{', which writes its '}'; returns
    /// the text then.</summary>
    private static string TypeBlock(MainWindow window, CodeEditor editor, params string[] keys)
    {
        foreach (string key in (string[])[.. keys, "{"])
        {
            window.KeyTextInput(key);
            Ui.Settle();
        }
        Assert.True(editor.Document.Snapshot[editor.Selections.Primary.Caret] == '}', $"'{{' did not write its '}}' after the caret:\n{editor.Document.Snapshot}");
        return editor.Document.Snapshot.ToString();
    }

    /// <summary>Holds the text to <paramref name="laid"/>, Enter's block laid out, the caret at the end of the empty line
    /// inside it.</summary>
    private static void AssertOpened(CodeEditor editor, string laid, string what)
    {
        string line = editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line);
        string below = editor.Document.Snapshot.GetLineText(editor.CaretPosition.Line + 1);
        Assert.True(editor.Document.Snapshot.ToString() == laid, $"Enter did not lay out {what} block as the file's formatting does:\n{editor.Document.Snapshot}");
        Assert.True(line.Trim().Length == 0 && line.Length == below.Length - below.TrimStart().Length + 4 && editor.CaretPosition.Column == line.Length && below.Trim() == "}",
            $"The caret did not stand on the empty line inside {what} block at its indentation: '{line}', the caret at {editor.CaretPosition.Column}");
    }

    /// <summary>A console project with methods to type in, restored once for every test.</summary>
    public sealed class Project : SharedProject
    {
        public Project()
            : base("ontype-")
        {
            File.WriteAllText(PathOf("Typed.csproj"), TestProjects.Console());
            File.WriteAllText(PathOf("Loop.cs"), Empty);
            File.WriteAllText(PathOf("Twice.cs"), "static class Twice\n{\n    public static void Run()\n    {\n\n        int kept = 0;\n\n    }\n}\n");
            File.WriteAllText(PathOf("Blocks.cs"), Blocks);
            File.WriteAllText(PathOf("Documented.cs"), Undocumented);
            Directory.CreateDirectory(PathOf("Kept"));
            File.WriteAllText(PathOf("Kept/.editorconfig"), "[*.cs]\ncsharp_new_line_before_open_brace = none\n");
            File.WriteAllText(PathOf("Kept/Blocks.cs"), KeptBlocks);
        }
    }
}
