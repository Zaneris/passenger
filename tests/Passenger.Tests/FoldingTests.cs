using System.Text;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Passenger.App;
using Passenger.App.Settings;
using Passenger.Editor;
using Passenger.Languages.CSharp;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>Code folding through the window, as a person folds: Rider's Ctrl+M chords, the gutter's chevrons, and a
/// caret that goes into folded code unfolding it. The regions come from the file's own parse.</summary>
[SameOnEverySystem]
public sealed class FoldingTests : IDisposable
{
    private const string Source =
        "using System;\nusing System.Linq;\n\nclass Shapes\n{\n    int Area(int w, int h)\n    {\n        int area = w * h;\n        return area;\n    }\n\n    int Twice(int x) => x * 2;\n}\n";

    private readonly string folder = TestFolders.Create("fold-");

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>Folds hide what the person chose and keep it whole: a method folds to its signature, the caret steps past it,
    /// stands after it from a click past its placeholder, and going into it unfolds it, line commands take a folded method
    /// whole, keys among three hundred folded methods carry every region to where the parse finds it, a file opens folded as
    /// it last closed and as Collapse to Definitions folds, collapsing with the view wheeled down draws the rows, a project
    /// file, a JSON file and a run of line comments fold as typing goes on, and a method commented out stays folded.</summary>
    [AvaloniaFact]
    public void Folds_hide_what_the_person_chose_and_keep_it_whole_as_they_edit_and_come_back()
    {
        Flow.StepApart<FoldingTests>("a method folds to its signature the caret steps past it and going into it unfolds it", t => t.A_method_folds_to_its_signature_the_caret_steps_past_it_and_going_into_it_unfolds_it());
        Flow.StepApart<FoldingTests>("line commands take a folded method whole and step over one whole leaving every body whole", t => t.Line_commands_take_a_folded_method_whole_and_step_over_one_whole_leaving_every_body_whole());
        Flow.StepApart<FoldingTests>("keys among three hundred folded methods carry every region to where the parse finds it", t => t.Keys_among_three_hundred_folded_methods_carry_every_region_to_where_the_parse_finds_it());
        Flow.StepApart<FoldingTests>("a selection and a block the person folds stay folded through edits and a reopen and Expand takes them away", t => t.A_selection_and_a_block_the_person_folds_stay_folded_through_edits_and_a_reopen_and_expand_takes_them_away());
        Flow.StepApart<FoldingTests>("a file opens folded as it last closed and so does its folder after a restart", t => t.A_file_opens_folded_as_it_last_closed_and_so_does_its_folder_after_a_restart());
        Flow.StepApart<FoldingTests>("a large file opened at a member keeps it on its row as its regions and kept folds land", t => t.A_large_file_opened_at_a_member_keeps_it_on_its_row_as_its_regions_and_kept_folds_land());
        Flow.StepApart<FoldingTests>("a file opens with its header usings and regions folded and Collapse to Definitions folds every member and doc comment", t => t.A_file_opens_with_its_header_usings_and_regions_folded_and_Collapse_to_Definitions_folds_every_member_and_doc_comment());
        Flow.StepApart<FoldingTests>("collapsing with the view wheeled down past where the folded rows end draws them", t => t.Collapsing_with_the_view_wheeled_down_past_where_the_folded_rows_end_draws_them());
        Flow.StepApart<FoldingTests>("Expand and Collapse Recursively and Expand to Level fold by how deep each region is nested", t => t.Expand_and_collapse_recursively_and_expand_to_level_fold_by_how_deep_each_region_is_nested());
        Flow.StepApart<FoldingTests>("statement blocks fold by their braces open at first and Collapse takes the innermost", t => t.Statement_blocks_fold_by_their_braces_open_at_first_and_collapse_takes_the_innermost());
        Flow.StepApart<FoldingTests>("a project file folds by its elements and a JSON file by its braces and typing keeps their folds", t => t.A_project_file_folds_by_its_elements_and_a_JSON_file_by_its_braces_and_typing_keeps_their_folds());
        Flow.StepApart<FoldingTests>("a run of line comments folds as one in C# a script and JSON and a folded method commented out stays folded", t => t.A_run_of_line_comments_folds_as_one_in_CSharp_a_script_and_JSON_and_a_folded_method_commented_out_stays_folded());
    }

    /// <summary>Typing in a large file reads only what each key changed: below five thousand folded lines it colours
    /// only the lines on screen, in twenty thousand lines it parses what each key changed and the folds stay those of
    /// the whole text, and twenty thousand lines of XML are scanned off the window's thread.</summary>
    [AvaloniaFact]
    public void Typing_in_a_large_file_reads_and_folds_only_what_each_key_changed()
    {
        Flow.StepApart<FoldingTests>("typing below five thousand folded lines colours only the lines on screen", t => t.Typing_below_five_thousand_folded_lines_colours_only_the_lines_on_screen());
        Flow.StepApart<FoldingTests>("typing in twenty thousand lines parses what each key changed and the folds stay those of the whole text", t => t.Typing_in_twenty_thousand_lines_parses_what_each_key_changed_and_the_folds_stay_those_of_the_whole_text());
        Flow.StepApart<FoldingTests>("typing in twenty thousand lines of XML scans it off the UI thread and its folds stay those of the whole text", t => t.Typing_in_twenty_thousand_lines_of_XML_scans_it_off_the_UI_thread_and_its_folds_stay_those_of_the_whole_text());
    }

    private void A_method_folds_to_its_signature_the_caret_steps_past_it_and_going_into_it_unfolds_it()
    {
        string path = Path.Combine(folder, "Shapes.cs");
        File.WriteAllText(path, Source);
        MainWindow window = Ui.OpenFolder(folder, width: 1000, height: 700);
        window.OpenFile(path);
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        // The usings, the class and the method; the usings open folded.
        Ui.WaitFor(() => editor.FoldRegions.Count == 3, "the file's regions");
        Assert.Equal(FoldKind.Imports, Assert.Single(editor.FoldRegions, r => r.Folded).Kind);
        editor.Focus();
        Ui.Press(window, "control M , control X");
        Assert.DoesNotContain(editor.FoldRegions, r => r.Folded);
        int twice = Source.IndexOf("int Twice", StringComparison.Ordinal);
        double before = editor.PointOf(twice).Y;

        editor.GoTo(new TextPosition(7, 8));
        editor.Focus();
        Ui.Press(window, "control M , control S");
        FoldRegion method = Assert.Single(editor.FoldRegions, r => r.Folded);
        Assert.Equal(Source.IndexOf("int h)", StringComparison.Ordinal) + "int h)".Length, method.Start);
        Assert.Equal("{…}", method.Placeholder);
        Assert.Equal(new TextPosition(5, "    int Area(int w, int h)".Length), editor.CaretPosition);
        Assert.Equal(before - (4 * editor.LineHeight), editor.PointOf(twice).Y, 3);
        Assert.Equal(editor.FoldRegions, window.EditorArea.Active!.FoldRegions);

        Ui.Press(window, "DOWN");
        Assert.Equal(10, editor.CaretPosition.Line);
        Ui.Press(window, "UP");
        Assert.Equal(5, editor.CaretPosition.Line);

        Ui.Press(window, "control M , control M");
        Assert.DoesNotContain(editor.FoldRegions, r => r.Folded);
        Assert.Equal(before, editor.PointOf(twice).Y, 3);

        Ui.Press(window, "control M , control A");
        Assert.All(editor.FoldRegions, r => Assert.True(r.Folded));
        editor.GoTo(new TextPosition(8, 8));
        Ui.Settle();
        Assert.Single(editor.FoldRegions, r => r.Folded);
        Assert.Equal(new TextPosition(8, 8), editor.CaretPosition);

        Point chevron = editor.TranslatePoint(editor.FoldPoint(5), window)!.Value;
        window.MouseDown(chevron, MouseButton.Left);
        window.MouseUp(chevron, MouseButton.Left);
        Ui.Settle();
        Assert.Equal(method.Start, Assert.Single(editor.FoldRegions, r => r.Folded && r.Start != editor.FoldRegions[0].Start).Start);

        // A click past the placeholder puts the caret after what the fold hides, drawn past the placeholder on its row.
        TextPosition after = new(9, "    }".Length);
        TextPosition signature = new(5, "    int Area(int w, int h)".Length);
        bool MethodFolded() => editor.FoldRegions.Any(r => r.Folded && r.Start == method.Start);
        void Stands(string what, TextPosition expected)
        {
            Assert.True(expected == editor.CaretPosition && MethodFolded(), $"After {what} the caret is at {editor.CaretPosition} and Area is {(MethodFolded() ? "folded" : "unfolded")}, not at {expected} with Area folded");
        }
        Point header = editor.PointOf(method.Start);
        Point past = editor.TranslatePoint(new Point(header.X + 300, header.Y + (editor.LineHeight / 2)), window)!.Value;
        window.MouseDown(past, MouseButton.Left);
        window.MouseUp(past, MouseButton.Left);
        Ui.Settle();
        Stands("a click past the placeholder", after);
        Point drawn = editor.PointOf(Source.IndexOf("return area;\n    }", StringComparison.Ordinal) + "return area;\n    }".Length);
        Assert.True(drawn.Y == header.Y && drawn.X > header.X, $"The caret after the fold is drawn at {drawn}, not past the signature's end on its row at {header}");
        Ui.Press(window, "LEFT");
        Stands("Left", signature);
        Ui.Press(window, "RIGHT");
        Stands("Right", after);
        Ui.Press(window, "HOME");
        Stands("Home", new TextPosition(5, 4));
        Ui.Press(window, "END");
        Stands("End", after);
        Ui.Press(window, "UP");
        Ui.Press(window, "DOWN");
        Stands("Up and Down", after);

        // A line break typed there opens a line below the fold, which stays folded; a key typed there opens it to show it.
        Ui.Press(window, "ENTER");
        Assert.True(MethodFolded() && editor.CaretPosition == new TextPosition(10, 4), $"Enter after the fold left the caret at {editor.CaretPosition} with Area {(MethodFolded() ? "folded" : "unfolded")}:\n{editor.Document.Snapshot}");
        Assert.Equal(Source.Insert(Source.IndexOf("\n\n    int Twice", StringComparison.Ordinal), "\n    "), editor.Document.Snapshot.ToString());
        Ui.Run(window, EditorActions.Undo);
        Ui.Settle();
        Stands("Undo", after);
        window.KeyTextInput("x");
        Ui.Settle();
        Assert.True(!MethodFolded() && editor.Document.Snapshot.GetLineText(9) == "    }x", $"A key typed after the fold left Area {(MethodFolded() ? "folded" : "unfolded")} and its last line '{editor.Document.Snapshot.GetLineText(9)}'");
        Ui.Run(window, EditorActions.Undo);
        window.Close();
    }

    /// <summary>A folded method is one line to every line command: Move Line takes it whole and steps whole over a folded
    /// method beside it, both staying folded, and Duplicate, Copy, Cut, Delete Line and Cut to Line End take its body with
    /// its signature. From the caret after its placeholder as from its signature, Comment Line comments it whole, Outdent
    /// takes it a level back folded, a whole line pasted goes above it, Move Line takes it whole and Delete to Line Start
    /// deletes it to its signature's start. Each command leaves every method whole.</summary>
    private void Line_commands_take_a_folded_method_whole_and_step_over_one_whole_leaving_every_body_whole()
    {
        const string Area = "    int Area(int w, int h)\n    {\n        int area = w * h;\n        return area;\n    }\n";
        const string Perimeter = "    int Perimeter(int w, int h)\n    {\n        return 2 * (w + h);\n    }\n";
        const string Twice = "    int Twice(int x) => x * 2;\n";
        static string Shapes(params string[] members) => "class Shapes\n{\n" + string.Concat(members) + "}\n";
        string path = Path.Combine(folder, "Shapes.cs");
        File.WriteAllText(path, Shapes(Area, Perimeter, Twice));
        MainWindow window = Ui.OpenFolder(folder, width: 1000, height: 700);
        window.OpenFile(path);
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.WaitFor(() => editor.FoldRegions.Count == 3, "the file's regions");
        editor.Focus();
        Ui.Run(window, EditorActions.FoldToDefinitions);

        // Each command at a member's signature, the caret's column kept; then the text, the caret and the folded methods.
        void At(string member, int nth, string action)
        {
            string text = editor.Document.Snapshot.ToString();
            int found = -1;
            for (int i = 0; i <= nth; i++)
            {
                found = text.IndexOf(member.Split('\n')[0], found + 1, StringComparison.Ordinal);
            }
            Assert.True(found >= 0, $"The text has no {nth + 1}. '{member.Split('\n')[0].Trim()}' to run {action} at");
            editor.Selections = SelectionSet.Single(found + 8);
            Ui.Run(window, action);
            Ui.Settle();
        }
        void Shows(string what, string expected, string[] folded, string caretOn)
        {
            TextSnapshot text = editor.Document.Snapshot;
            Assert.True(expected == text.ToString(), $"After {what} the text is not the members whole:\n{text}");
            string Named(FoldRegion r) => text.GetLineText(text.GetLineFromOffset(r.Start)).Trim();
            string[] shown = [.. Folded(editor).Select(Named)];
            Assert.True(folded.SequenceEqual(shown), $"After {what} the folded methods are [{string.Join(", ", shown)}], not [{string.Join(", ", folded)}]");
            string on = text.GetLineText(editor.CaretPosition.Line).Trim();
            Assert.True(caretOn == on && editor.CaretPosition.Column == 8, $"After {what} the caret is on '{on}' at {editor.CaretPosition.Column}, not on '{caretOn}' at 8");
        }

        At(Area, 0, EditorActions.MoveLineDown);
        Shows("Move Line Down on folded Area", Shapes(Perimeter, Area, Twice), ["int Perimeter(int w, int h)", "int Area(int w, int h)"], "int Area(int w, int h)");
        At(Area, 0, EditorActions.MoveLineUp);
        Shows("Move Line Up on folded Area", Shapes(Area, Perimeter, Twice), ["int Area(int w, int h)", "int Perimeter(int w, int h)"], "int Area(int w, int h)");
        At(Twice, 0, EditorActions.MoveLineUp);
        Shows("Move Line Up past folded Perimeter", Shapes(Area, Twice, Perimeter), ["int Area(int w, int h)", "int Perimeter(int w, int h)"], "int Twice(int x) => x * 2;");
        At(Twice, 0, EditorActions.MoveLineDown);
        Shows("Move Line Down past folded Perimeter", Shapes(Area, Perimeter, Twice), ["int Area(int w, int h)", "int Perimeter(int w, int h)"], "int Twice(int x) => x * 2;");

        At(Perimeter, 0, EditorActions.Copy);
        Assert.Equal(Perimeter, Ui.Clipboard(window));
        At(Area, 0, EditorActions.Duplicate);
        Shows("Duplicate on folded Area", Shapes(Area, Area, Perimeter, Twice), ["int Area(int w, int h)", "int Perimeter(int w, int h)"], "int Area(int w, int h)");
        Assert.Equal(7, editor.CaretPosition.Line);
        At(Area, 0, EditorActions.DeleteLine);
        Shows("Delete Line on folded Area", Shapes(Area, Perimeter, Twice), ["int Perimeter(int w, int h)"], "int Area(int w, int h)");
        At(Perimeter, 0, EditorActions.Cut);
        Assert.Equal(Perimeter, Ui.Clipboard(window));
        Shows("Cut on folded Perimeter", Shapes(Area, Twice), [], "int Twice(int x) => x * 2;");
        At(Area, 0, EditorActions.Paste);
        Shows("Paste of the cut method above Area", Shapes(Perimeter, Area, Twice), [], "int Area(int w, int h)");

        // From the place after folded Area's placeholder, the end of the last line it hides, as from its signature.
        Ui.Run(window, EditorActions.FoldToDefinitions);
        string Commented(string member) => string.Concat(member.Split('\n')[..^1].Select(line => line[..4] + "// " + line[4..] + "\n"));
        string Outdented(string member) => string.Concat(member.Split('\n')[..^1].Select(line => line[4..] + "\n"));
        void After(string member, string action)
        {
            string text = editor.Document.Snapshot.ToString();
            int found = text.IndexOf(member, StringComparison.Ordinal);
            Assert.True(found >= 0, $"The text has no '{member.Split('\n')[0].Trim()}' whole to run {action} after:\n{text}");
            editor.Selections = SelectionSet.Single(found + member.Length - 1);
            if (AppActions.Keymap().ShortcutsFor(action).Count > 0)
            {
                Ui.Run(window, action);
            }
            else
            {
                // Delete to Line Start has keys in the VS Code keymap alone.
                Assert.True(editor.TryExecute(action), $"The editor ran no {action}");
            }
            Ui.Settle();
        }
        void Kept(string what, string expected, string[]? folded, string? after)
        {
            TextSnapshot text = editor.Document.Snapshot;
            Assert.True(expected == text.ToString(), $"After {what} the text is not as the folded method taken as one line leaves it:\n{text}");
            string[] shown = [.. Folded(editor).Select(r => text.GetLineText(text.GetLineFromOffset(r.Start)).Trim())];
            Assert.True(folded is null || folded.SequenceEqual(shown), $"After {what} the folded methods are [{string.Join(", ", shown)}], not [{string.Join(", ", folded ?? [])}]");
            int end = after is null ? -1 : text.ToString().IndexOf(after, StringComparison.Ordinal) + after.Length - 1;
            Assert.True(after is null || editor.Selections.Primary.Caret == end, $"After {what} the caret is at {editor.CaretPosition}, not after the fold it stood after");
        }
        // Commented, the method is a method no more, and its region goes with it.
        After(Area, EditorActions.ToggleLineComment);
        Kept("Comment Line after folded Area", Shapes(Perimeter, Commented(Area), Twice), null, Commented(Area));
        Ui.Run(window, EditorActions.Undo);
        Ui.Run(window, EditorActions.FoldToDefinitions);
        At(Area, 0, EditorActions.ToggleLineComment);
        Kept("Comment Line on folded Area's signature", Shapes(Perimeter, Commented(Area), Twice), null, null);
        Ui.Run(window, EditorActions.Undo);
        Ui.Run(window, EditorActions.FoldToDefinitions);
        After(Area, EditorActions.Outdent);
        Kept("Outdent after folded Area", Shapes(Perimeter, Outdented(Area), Twice), ["int Perimeter(int w, int h)", "int Area(int w, int h)"], Outdented(Area));
        Ui.Run(window, EditorActions.Undo);
        At(Twice, 0, EditorActions.Copy);
        After(Area, EditorActions.Paste);
        Kept("a whole line pasted after folded Area", Shapes(Perimeter, Twice, Area, Twice), ["int Perimeter(int w, int h)", "int Area(int w, int h)"], Area);
        Ui.Run(window, EditorActions.Undo);
        After(Area, EditorActions.MoveLineUp);
        Kept("Move Line Up after folded Area", Shapes(Area, Perimeter, Twice), ["int Area(int w, int h)", "int Perimeter(int w, int h)"], Area);
        After(Area, EditorActions.DeleteToLineStart);
        Kept("Delete to Line Start after folded Area", Shapes("\n", Perimeter, Twice), ["int Perimeter(int w, int h)"], null);
        // Cut to Line End on folded Area's signature takes the rest of the row it shows on, its body with it.
        Ui.Run(window, EditorActions.Undo);
        Ui.Run(window, EditorActions.FoldToDefinitions);
        editor.Selections = SelectionSet.Single(editor.Document.Snapshot.ToString().IndexOf(Area, StringComparison.Ordinal) + 8);
        if (AppActions.Keymap().ShortcutsFor(EditorActions.CutToLineEnd).Count > 0)
        {
            Ui.Run(window, EditorActions.CutToLineEnd);
        }
        else
        {
            Assert.True(editor.TryExecute(EditorActions.CutToLineEnd), $"The editor ran no {EditorActions.CutToLineEnd}");
            Ui.Settle();
        }
        Kept("Cut to Line End on folded Area's signature", Shapes("    int \n", Perimeter, Twice), ["int Perimeter(int w, int h)"], null);
        Assert.Equal(Area[8..^1], Ui.Clipboard(window));
        window.Close();
    }

    /// <summary>Folding is what makes a long method cheap to scroll past: with its 5,000 lines folded, a key typed below it
    /// colours the lines on screen, never the folded ones between them, and a frame with nothing new (a caret's blink)
    /// colours nothing.</summary>
    private void Typing_below_five_thousand_folded_lines_colours_only_the_lines_on_screen()
    {
        StringBuilder text = new("class Big\n{\n    void Long()\n    {\n");
        for (int i = 0; i < 5000; i++)
        {
            text.Append("        int x").Append(i).Append(" = ").Append(i).Append(" * Math.Max(1, 2);\n");
        }
        text.Append("    }\n\n    void Short()\n    {\n        int y = 0;\n    }\n}\n");
        string source = text.ToString();
        EditorRig rig = new(source);
        using CSharpHighlighter csharp = new(rig.Document);
        Asking asking = new(csharp);
        rig.Editor.Highlighter = asking;
        Ui.WaitFor(() => csharp.Folds.Count == 3, "the file's regions");
        int body = source.IndexOf("Long()", StringComparison.Ordinal) + "Long()".Length;
        int below = source.IndexOf("int y", StringComparison.Ordinal);
        TextSnapshot snapshot = rig.Document.Snapshot;
        // The body's lines, from its brace to its closer, all hidden behind the signature.
        int hiddenStart = snapshot.GetLineStart(3);
        int hiddenEnd = snapshot.GetLineStart(5005);

        long unfolded = ColouredPerKey(rig, asking, below, hiddenStart, hiddenEnd, folded: false);
        rig.Editor.SetFoldRegions([.. csharp.Folds.Select(r => r with { Folded = r.Start == body })]);
        Assert.True(rig.Editor.FoldRegions.Single(r => r.Folded).Start == body, "The method's body should be the region folded.");
        long folded = ColouredPerKey(rig, asking, below, hiddenStart, hiddenEnd, folded: true);
        Assert.True(folded <= unfolded, $"A key below the fold had {folded} characters coloured, more than the {unfolded} it has unfolded.");

        asking.Asked.Clear();
        for (int i = 0; i < 5; i++)
        {
            rig.Editor.InvalidateVisual();
            Ui.Settle();
        }
        Assert.True(asking.Asked.Count == 0, $"A frame with nothing changed asked for colours again: {string.Join(", ", asking.Asked)}.");
    }

    /// <summary>A key in a file of 20,000 lines costs its parse what the key changed: each key here (in a method or in
    /// the usings), and each member pasted in, deleted or wrapped in a #region, allocates on the parsing worker under a
    /// twentieth of what opening the file did, and after each the folds are those the same text has opened
    /// afresh.</summary>
    private void Typing_in_twenty_thousand_lines_parses_what_each_key_changed_and_the_folds_stay_those_of_the_whole_text()
    {
        string source = Members(200);
        string path = Path.Combine(folder, "Members.cs");
        File.WriteAllText(path, source);
        MainWindow window = Ui.OpenFolder(folder);
        window.OpenFile(path);
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Passenger.App.Workspace.OpenDocument document = window.EditorArea.Active!;
        CSharpHighlighter syntax = document.Syntax!;
        Ui.WaitFor(() => document.FoldRegions.Count > 1400, "the file's regions");
        (long opened, int parses) = syntax.Worked;
        Assert.Equal(1, parses);
        long most = 0;
        string worst = string.Empty;
        int fresh = 0;

        void Measured(string what, Action edit)
        {
            (long bytes, int count) = syntax.Worked;
            edit();
            Ui.Parsed(syntax);
            (long after, int counted) = syntax.Worked;
            long each = (after - bytes) / Math.Max(1, counted - count);
            if (each > most)
            {
                most = each;
                worst = what;
            }
        }

        void SameAsOpenedAfresh(string after)
        {
            string again = Path.Combine(folder, $"Fresh{++fresh}.cs");
            File.WriteAllText(again, document.Text.Snapshot.ToString());
            window.OpenFile(again);
            Ui.Settle();
            Passenger.App.Workspace.OpenDocument opened = window.EditorArea.Active!;
            Assert.NotSame(document, opened);
            string Regions(Passenger.App.Workspace.OpenDocument of) => string.Join(", ", of.FoldRegions.Select(r => $"{r.Start}-{r.End} {r.Placeholder}"));
            string expected = Regions(opened);
            string actual = Regions(document);
            Assert.True(expected == actual, $"After {after} the folds are not those of the same text opened afresh:\nafresh {expected}\nkept   {actual}");
            window.EditorArea.Close(opened);
            window.EditorArea.Activate(document);
            Ui.Settle();
        }

        int Find(string text, string what, int from = 0)
        {
            int found = text.IndexOf(what, from, StringComparison.Ordinal);
            Assert.True(found >= 0, $"'{what}' is not in the text, so the edit that was to put it there did not happen");
            return found;
        }

        void TypeAt(string after, string text)
        {
            int at = Find(document.Text.Snapshot.ToString(), after) + after.Length;
            editor.Selections = SelectionSet.Single(at);
            editor.Focus();
            foreach (char c in text)
            {
                Measured($"'{c}' typed after '{after}'", () => window.KeyTextInput(c.ToString()));
            }
        }

        void Replace(string what, string from, string to, string with)
        {
            string text = document.Text.Snapshot.ToString();
            int start = Find(text, from);
            int end = Find(text, to, start) + to.Length;
            editor.Selections = SelectionSet.Single(new Selection(start, end));
            editor.Focus();
            Measured(what, () =>
            {
                if (with.Length == 0)
                {
                    Ui.Press(window, "BACK");
                }
                else
                {
                    Task copied = window.Clipboard!.SetTextAsync(with);
                    Ui.WaitFor(() => copied.IsCompleted, "the clipboard to take the text");
                    Ui.Press(window, Ui.Shortcut(EditorActions.Paste));
                }
            });
        }

        TypeAt("int value0 = seed + 100;", " int added = value0 * 2;");
        SameAsOpenedAfresh("a statement typed in a method");
        TypeAt("using System", ".IO");
        SameAsOpenedAfresh("a using typed");
        Replace("a method pasted in", "        public int Property120", "        public int Property120",
            "        /// <summary>\n        /// Pasted.\n        /// </summary>\n        public void Pasted()\n        {\n            int x = 0;\n        }\n\n        public int Property120");
        TypeAt("int x = 0", "1");
        SameAsOpenedAfresh("a method pasted in");
        Replace("a method deleted", "        /// <summary>\n        /// Method 150.", "return Local(value89);\n        }\n\n", string.Empty);
        SameAsOpenedAfresh("a method deleted");
        Replace("a #region begun", "        /// <summary>\n        /// Method 60.", "        /// <summary>\n        /// Method 60.",
            "        #region Sixty\n        /// <summary>\n        /// Method 60.");
        Replace("a #region ended", "        public int Property61", "        public int Property61", "        #endregion\n\n        public int Property61");
        SameAsOpenedAfresh("two members wrapped in a #region");
        TypeAt("                value0 += 1;", " value0 *= 3;");
        SameAsOpenedAfresh("a statement typed in an if's block");
        Replace("an else taken away", "            else\n            {\n                value0 -= 1;\n            }\n", "            }\n", string.Empty);
        Replace("a catch put on a line of its own", "            } catch (OverflowException) {", "            } catch (OverflowException) {",
            "            }\n            catch (OverflowException) {");
        SameAsOpenedAfresh("an else taken away and a catch put on a line of its own");
        TypeAt("int value1 = value0 * 3 + \"10:1\".Length;", " Func<int> made = () => { return 1; };");
        TypeAt("int value2 = value1 * 3 + \"30:2\".Length;", " /*");
        SameAsOpenedAfresh("a block comment left open");
        TypeAt("int value3 = value2 * 3 + \"30:3\".Length;", " */");
        TypeAt("int value4 = value3 * 3 + \"40:4\".Length;", " }");
        SameAsOpenedAfresh("a brace that ends a method early");

        Assert.True(most < opened / 20,
            $"An edit ({worst}) allocated {most / 1024:N0} KB on the parsing worker, a twentieth or more of the {opened / 1024:N0} KB opening the file did: its parse walked the whole tree");
        window.Close();
    }

    /// <summary>The open file carries its regions through a key in runs, moving region by region only those the key reaches
    /// and shifting those past it whole: through keys typed in the names of methods above, among and below 300 folded ones,
    /// Enter between two of them, a key typed at two carets far apart and its undo, the regions the file carried as each
    /// key landed are those its parse then finds, and every method stays folded.</summary>
    private void Keys_among_three_hundred_folded_methods_carry_every_region_to_where_the_parse_finds_it()
    {
        StringBuilder text = new("class Many\n{\n");
        for (int i = 0; i < 300; i++)
        {
            text.Append(System.Globalization.CultureInfo.InvariantCulture, $"    int Member{i}()\n    {{\n        return {i};\n    }}\n\n");
        }
        string source = text.Append("}\n").ToString();
        string path = Path.Combine(folder, "Folded.cs");
        File.WriteAllText(path, source);
        MainWindow window = Ui.OpenFolder(folder, width: 1000, height: 700);
        window.OpenFile(path);
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Passenger.App.Workspace.OpenDocument document = window.EditorArea.Active!;
        CSharpHighlighter syntax = document.Syntax!;
        Ui.WaitFor(() => document.FoldRegions.Count == 301, "the file's regions");
        editor.Focus();
        Ui.Run(window, EditorActions.FoldToDefinitions);
        Assert.Equal(300, document.FoldRegions.Count(r => r.Folded));

        static string Spans(IReadOnlyList<FoldRegion> regions) => string.Join(", ", regions.Select(r => $"{r.Start}-{r.End} {r.Placeholder}"));
        int At(string after) => document.Text.Snapshot.ToString().IndexOf(after, StringComparison.Ordinal) + after.Length;
        void Carried(string what, Action key)
        {
            key();
            string carried = Spans(document.FoldRegions);
            Ui.Parsed(syntax);
            string found = Spans(syntax.Folds);
            Assert.True(carried == found, $"After {what} the regions the file carried are not those its parse finds:\nfound   {found}\ncarried {carried}");
            int folded = document.FoldRegions.Count(r => r.Folded);
            Assert.True(folded == 300, $"After {what} {folded} of the 300 methods are folded");
        }

        foreach (int member in new[] { 0, 150, 299, 62, 63, 127 })
        {
            editor.Selections = SelectionSet.Single(At($"int Member{member}"));
            Carried($"a key in Member{member}'s name", () => window.KeyTextInput("x"));
        }
        editor.Selections = SelectionSet.Single(At("return 200;\n    }\n"));
        Carried("Enter between two methods", () => Ui.Press(window, "ENTER"));
        editor.Selections = SelectionSet.Create([Selection.At(At("int Member10")), Selection.At(At("int Member290"))], 0);
        Carried("a key at two carets", () => window.KeyTextInput("y"));
        Carried("its undo", () => Ui.Run(window, EditorActions.Undo));
        window.Close();
    }

    private void A_file_opens_folded_as_it_last_closed_and_so_does_its_folder_after_a_restart()
    {
        string settings = TestFolders.Create("fold-settings-");
        try
        {
            string path = Path.Combine(folder, "Members.cs");
            File.WriteAllText(path, Defined);
            MainWindow first = Keeping(settings);
            first.OpenFile(path);
            Ui.Settle();
            CodeEditor editor = first.EditorArea.CodeEditor;
            Passenger.App.Workspace.OpenDocument document = first.EditorArea.Active!;
            Ui.WaitFor(() => document.FoldsFound, "the file's regions");
            Assert.Equal([FoldKind.FileHeader, FoldKind.Imports, FoldKind.Region], Folded(editor).Select(r => r.Kind));

            editor.Focus();
            editor.GoTo(new TextPosition(2, 0));
            Ui.Press(first, "control M , control E");
            editor.GoTo(new TextPosition(15, 8));
            Ui.Press(first, "control M , control S");
            editor.GoTo(new TextPosition(27, 8));
            Ui.Press(first, "control M , control S");
            FoldRegion[] folded = Folded(editor);
            Assert.Equal([FoldKind.FileHeader, FoldKind.DocComment, FoldKind.Body], folded.Select(r => r.Kind));

            Assert.True(first.EditorArea.Close(document), "The file did not close");
            first.OpenFile(path);
            Ui.Settle();
            Ui.WaitFor(() => first.EditorArea.Active!.FoldsFound, "the reopened file's regions");
            Assert.Equal(folded, Folded(first.EditorArea.CodeEditor));
            first.Close();

            MainWindow second = Keeping(settings);
            second.OpenFolder(folder);
            Ui.Settle();
            Assert.True(second.EditorArea.Active?.Path == Passenger.Core.PathNames.Canonical(path), "The folder did not open its file again");
            Ui.WaitFor(() => second.EditorArea.Active!.FoldsFound, "the regions of the file the folder opened again");
            Assert.Equal(folded, Folded(second.EditorArea.CodeEditor));
            second.Close();
        }
        finally
        {
            TestFolders.Delete(settings);
        }
    }

    /// <summary>Going to a member of a large file that is not open (Go to Implementation, a usage, a stack's link) puts it a
    /// third of the way down the view before the parse has found the file's folds; its #regions and the folds it last
    /// closed with then take thousands of lines away above it, and the member stays on the row it was put on (#2413).</summary>
    private void A_large_file_opened_at_a_member_keeps_it_on_its_row_as_its_regions_and_kept_folds_land()
    {
        string path = Path.Combine(folder, "Long.cs");
        string source = Members(200);
        File.WriteAllText(path, source);
        string shapes = Path.Combine(folder, "Shapes.cs");
        File.WriteAllText(shapes, Source);
        MainWindow window = Ui.OpenFolder(folder, width: 1000, height: 700, languageServer: false);
        window.OpenFile(shapes);
        window.OpenFile(path);
        Ui.Settle();
        Passenger.App.Workspace.OpenDocument document = window.EditorArea.Active!;
        Ui.WaitFor(() => document.FoldsFound, "the long file's regions");
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Focus();
        Ui.Run(window, EditorActions.FoldToDefinitions);
        Assert.True(window.EditorArea.Close(document), "The long file did not close");
        Ui.Settle();

        int member = source.IndexOf("public static int Method150(", StringComparison.Ordinal) + "public static int ".Length;
        TextPosition at = new(source[..member].Count(c => c == '\n'), "        public static int ".Length);
        window.NavigateTo(path, at);
        Passenger.App.Workspace.OpenDocument reopened = window.EditorArea.Active!;
        Assert.False(reopened.FoldsFound, "The long file's folds were found before the view went to the member, so landing they move nothing");
        double put = editor.PointOf(member).Y;
        Assert.True(editor.ScrollOffset.Y > 0 && put > 0 && put < editor.Bounds.Height, $"Going to the member put it {put:0} down a view {editor.Bounds.Height:0} high");
        Ui.WaitFor(() => reopened.FoldsFound, "the reopened long file's regions");
        Ui.Settle();
        TextSnapshot text = editor.Document.Snapshot;
        Assert.True(Folded(editor).Count(r => r.Kind == FoldKind.Region && r.End < member) == 7,
            $"The #regions above the member are not all folded as the file closed: [{string.Join(", ", Folded(editor).Where(r => r.Kind == FoldKind.Region).Select(r => text.GetLineFromOffset(r.Start)))}]");
        Assert.Equal(at, editor.CaretPosition);
        Assert.True(Math.Abs(editor.PointOf(member).Y - put) < 1,
            $"The member went to stood {put:0} down the view and {editor.PointOf(member).Y:0} once the file's folds landed: the view kept its height, not the member's row");
        window.Close();
    }

    /// <summary>Rider's keys for the folds by nesting: Expand All to Level 3 leaves the three outer levels open, Expand
    /// Recursively opens the property at the caret and its accessor, Collapse Recursively folds the class and all it holds,
    /// and Expand to Level 2 opens the class and its #region alone (#2312).</summary>
    private void Expand_and_collapse_recursively_and_expand_to_level_fold_by_how_deep_each_region_is_nested()
    {
        string path = Path.Combine(folder, "Nested.cs");
        File.WriteAllText(path, Defined);
        MainWindow window = Ui.OpenFolder(folder, width: 1000);
        window.OpenFile(path);
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.WaitFor(() => window.EditorArea.Active!.FoldsFound, "the file's regions");
        editor.Focus();
        TextSnapshot text = editor.Document.Snapshot;
        int[] FoldedLines() => [.. Folded(editor).Select(r => text.GetLineFromOffset(r.Start))];
        // Levels: header, usings and namespace 1; class (10) 2; #region (13) 3; members (14, 17, 26) 4; lambda, getter 5.
        Ui.Run(window, EditorActions.UnfoldAllToLevel3);
        Assert.Equal([14, 17, 19, 26, 28], FoldedLines());
        editor.Selections = SelectionSet.Single(text.GetLineStart(26));
        Ui.Run(window, EditorActions.UnfoldRecursively);
        Assert.Equal([14, 17, 19], FoldedLines());
        editor.Selections = SelectionSet.Single(text.GetLineStart(10));
        Ui.Run(window, EditorActions.FoldRecursively);
        Assert.Equal([10, 13, 14, 17, 19, 26, 28], FoldedLines());
        Ui.Run(window, EditorActions.UnfoldToLevel2);
        Assert.Equal([14, 17, 19, 26, 28], FoldedLines());
        Ui.Run(window, EditorActions.UnfoldAllToLevel5);
        Assert.Empty(FoldedLines());
        Assert.Equal("Expand All to Level 5", window.Actions[EditorActions.UnfoldAllToLevel5]!.Title.English);
        window.Close();
    }

    /// <summary>Every statement's braces over several lines fold, each in its own way: an if's, an else's, a loop's, a try's,
    /// a catch's and a finally's, a lock's, a switch's, a case's block and a block standing alone; none folded as the file
    /// opens, Collapse folds the innermost at the caret and then the one holding it, and a block whose closing brace a
    /// <c>} catch {</c> goes on from leaves that line showing (#2414).</summary>
    private void Statement_blocks_fold_by_their_braces_open_at_first_and_collapse_takes_the_innermost()
    {
        const string Statements = "class Flow\n{\n    int Run(int[] items, object gate)\n    {\n        int sum = 0;\n"
            + "        if (items.Length > 0)\n        {\n            foreach (int item in items)\n            {\n                sum += item;\n            }\n        }\n"
            + "        else\n        {\n            sum = -1;\n        }\n"
            + "        try {\n            lock (gate)\n            {\n                sum++;\n            }\n        } catch (InvalidOperationException) {\n"
            + "            sum = 0;\n        } finally {\n            sum--;\n        }\n"
            + "        switch (sum)\n        {\n            case 1:\n            {\n                return 1;\n            }\n        }\n"
            + "        {\n            sum *= 2;\n        }\n        return sum;\n    }\n}\n";
        string path = Path.Combine(folder, "Flow.cs");
        File.WriteAllText(path, Statements);
        MainWindow window = Ui.OpenFolder(folder, width: 1000, height: 900, languageServer: false);
        window.OpenFile(path);
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.WaitFor(() => window.EditorArea.Active!.FoldsFound, "the file's regions");
        Assert.Equal(
            [(0, "{…}"), (2, "{…}"), (5, "{…}"), (7, "{…}"), (12, "{…}"), (16, "…"), (17, "{…}"), (21, "…"), (23, "…}"),
                (26, "{…}"), (28, "{…}"), (33, "…}")],
            Regions(editor));
        Assert.All(editor.FoldRegions.Where(r => r.Kind != FoldKind.Body), r => Assert.Equal(FoldKind.Code, r.Kind));
        Assert.Empty(Folded(editor));

        TextSnapshot text = editor.Document.Snapshot;
        int[] FoldedLines() => [.. Folded(editor).Select(r => text.GetLineFromOffset(r.Start))];
        double Top(int line) => editor.PointOf(text.GetLineStart(line)).Y;
        editor.Focus();
        editor.Selections = SelectionSet.Single(text.GetLineStart(9) + 16);
        Ui.Run(window, EditorActions.Fold);
        Assert.Equal([7], FoldedLines());
        Ui.Run(window, EditorActions.Fold);
        Assert.Equal([5, 7], FoldedLines());
        Assert.Equal(Top(5) + editor.LineHeight, Top(12), 1);
        editor.Selections = SelectionSet.Single(text.GetLineStart(22) + 12);
        Ui.Run(window, EditorActions.Fold);
        Assert.Equal([5, 7, 21], FoldedLines());
        // The catch's closing brace goes on to the finally, whose line stays under the catch's.
        Assert.Equal(Top(21) + editor.LineHeight, Top(23), 1);
        Ui.Run(window, EditorActions.UnfoldAll);
        Assert.Empty(Folded(editor));
        window.Close();
    }

    private void A_file_opens_with_its_header_usings_and_regions_folded_and_Collapse_to_Definitions_folds_every_member_and_doc_comment()
    {
        string path = Path.Combine(folder, "Members.cs");
        File.WriteAllText(path, Defined);
        MainWindow window = Ui.OpenFolder(folder, width: 1000);
        window.OpenFile(path);
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Passenger.App.Workspace.OpenDocument document = window.EditorArea.Active!;
        Ui.WaitFor(() => document.FoldsFound, "the file's regions");
        // Every region of its kind: the namespace's, the class's and the lambda's braces are code, a member's its body.
        Assert.Equal(
            [(0, FoldKind.FileHeader), (2, FoldKind.Imports), (5, FoldKind.Code), (7, FoldKind.DocComment), (10, FoldKind.Code),
                (13, FoldKind.Region), (14, FoldKind.DocComment), (17, FoldKind.Body), (19, FoldKind.Code), (26, FoldKind.Body), (28, FoldKind.Body)],
            editor.FoldRegions.Select(r => (editor.Document.Snapshot.GetLineFromOffset(r.Start), r.Kind)));
        Assert.Equal([FoldKind.FileHeader, FoldKind.Imports, FoldKind.Region], Folded(editor).Select(r => r.Kind));

        editor.Focus();
        Ui.Press(window, "control M , control X");
        Assert.Empty(Folded(editor));
        Ui.Press(window, "control M , control O");
        Assert.All(editor.FoldRegions, r => Assert.True(r.Folded == r.Kind is FoldKind.Body or FoldKind.DocComment,
            $"Collapse to Definitions left the {r.Kind} region at line {editor.Document.Snapshot.GetLineFromOffset(r.Start)} {(r.Folded ? "folded" : "open")}"));
        // Each member is its signature alone, under the first line of its doc comment.
        TextSnapshot text = editor.Document.Snapshot;
        Assert.Equal(editor.PointOf(text.GetLineStart(14)).Y + editor.LineHeight, editor.PointOf(text.GetLineStart(17)).Y, 1);
        Assert.Equal(editor.PointOf(text.GetLineStart(17)).Y + (2 * editor.LineHeight), editor.PointOf(text.GetLineStart(26)).Y, 1);

        Assert.Equal("Collapse to Definitions", window.Actions[EditorActions.FoldToDefinitions]!.Title.English);
        Assert.Contains("M, O", window.Actions.Shortcut(EditorActions.FoldToDefinitions)?.Shown, StringComparison.Ordinal);

        SettingsDialog dialog = window.ShowSettings();
        Ui.Settle();
        dialog.Query = "fold by default";
        Ui.Settle();
        Assert.Equal([SettingsDialog.CodeFoldingPage], dialog.Pages);
        Assert.Equal(["File header", "Imports", "Documentation comments", "Method bodies", "Preprocessor regions", "Line and block comments", "XML tags"], dialog.Shown);
        dialog.Change(s => s with { FoldImports = false, FoldDocComments = true, FoldMethodBodies = true });
        dialog.Ok();
        Ui.Settle();
        string other = Path.Combine(folder, "Other.cs");
        File.WriteAllText(other, Defined);
        window.OpenFile(other);
        Ui.Settle();
        Ui.WaitFor(() => window.EditorArea.Active!.FoldsFound, "the other file's regions");
        Assert.Equal([FoldKind.FileHeader, FoldKind.DocComment, FoldKind.Region, FoldKind.DocComment, FoldKind.Body, FoldKind.Body, FoldKind.Body],
            Folded(window.EditorArea.CodeEditor).Select(r => r.Kind));
        window.Close();
    }

    /// <summary>Collapse All and Collapse to Definitions with the view wheeled down to the file's end and the caret left on
    /// its first line: the rows left are far fewer, and the view comes back within them, where it stood past the last of
    /// them, blank, gutter and all, until scrolled.</summary>
    private void Collapsing_with_the_view_wheeled_down_past_where_the_folded_rows_end_draws_them()
    {
        StringBuilder text = new("class Many\n{\n");
        for (int i = 0; i < 60; i++)
        {
            text.Append($"    int Method{i}()\n    {{\n        int value = {i};\n        return value;\n    }}\n\n");
        }
        text.Append("}\n");
        string path = Path.Combine(folder, "Many.cs");
        File.WriteAllText(path, text.ToString());
        MainWindow window = Ui.OpenFolder(folder, width: 1000, height: 700);
        window.OpenFile(path);
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.WaitFor(() => window.EditorArea.Active!.FoldsFound && editor.FoldRegions.Count == 61, "the file's regions");
        editor.Focus();
        foreach (string collapse in new[] { EditorActions.FoldAll, EditorActions.FoldToDefinitions })
        {
            Point middle = editor.TranslatePoint(new Point(editor.Bounds.Width / 2, editor.Bounds.Height / 2), window)!.Value;
            window.MouseWheel(middle, new Vector(0, -1000));
            Ui.Settle();
            Assert.True(editor.ScrollOffset.Y >= (editor.RowsShown - 2) * editor.LineHeight, $"The wheel left the view {editor.ScrollOffset.Y / editor.LineHeight:0.#} rows down a text of {editor.RowsShown}");
            Assert.Equal(0, editor.Selections.Primary.Caret);
            Ui.Run(window, collapse);
            Assert.Contains(editor.FoldRegions, r => r.Folded);
            Ui.DrawsText(window, editor, $"{window.Actions[collapse]!.Title.English} with the view wheeled down to the end");
            Ui.Run(window, EditorActions.UnfoldAll);
        }
        window.Close();
    }

    private void A_project_file_folds_by_its_elements_and_a_JSON_file_by_its_braces_and_typing_keeps_their_folds()
    {
        string project = Path.Combine(folder, "Sample.csproj");
        File.WriteAllText(project, """
            <Project Sdk="Microsoft.NET.Sdk">
              <!-- The build:
                   an executable. -->
              <PropertyGroup>
                <OutputType>Exe</OutputType>
                <Description>Shapes &amp; their "areas" > 0</Description>
              </PropertyGroup>

              <ItemGroup>
                <PackageReference Include="Serilog"
                                  Version="4.0.0" />
                <Compile Include="Shapes.cs" Label="a > b" />
              </ItemGroup>
            </Project>

            """);
        // No C# language server, which folds nothing here and would restore the project's package.
        MainWindow window = Ui.OpenFolder(folder, width: 1000, height: 700, languageServer: false);
        window.OpenFile(project);
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Passenger.App.Workspace.OpenDocument document = window.EditorArea.Active!;
        Ui.WaitFor(() => document.FoldsFound, "the project file's regions");
        // Each element and comment over several lines folds after its first line's end, its end tag in its placeholder.
        Assert.Equal([(0, "…</Project>"), (1, "…-->"), (3, "…</PropertyGroup>"), (8, "…</ItemGroup>"), (9, "… />")], Regions(editor));
        Assert.All(editor.FoldRegions, r => Assert.Equal(editor.Document.Snapshot.GetLine(editor.Document.Snapshot.GetLineFromOffset(r.Start)).End, r.Start));

        editor.Focus();
        editor.GoTo(new TextPosition(11, 8));
        Ui.Press(window, "control M , control S");
        Assert.Equal("…</ItemGroup>", Assert.Single(editor.FoldRegions, r => r.Folded).Placeholder);
        Assert.Equal(editor.PointOf(editor.Document.Snapshot.GetLineStart(8)).Y + editor.LineHeight, editor.PointOf(editor.Document.Snapshot.GetLineStart(13)).Y, 1);
        editor.GoTo(new TextPosition(4, editor.Document.Snapshot.GetLine(4).Length));
        Ui.Press(window, "ENTER");
        window.KeyTextInput("<Nullable>");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("enable</Nullable>");
        Ui.Settle();
        Assert.Contains("<Nullable>\n", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Assert.Equal([(0, "…</Project>"), (1, "…-->"), (3, "…</PropertyGroup>"), (5, "…</Nullable>"), (10, "…</ItemGroup>"), (11, "… />")], Regions(editor));
        Assert.Equal("…</ItemGroup>", Assert.Single(editor.FoldRegions, r => r.Folded).Placeholder);

        string json = Path.Combine(folder, "settings.json");
        File.WriteAllText(json, """
            {
              "name": "sample",
              "brace": "{ [ in a string \" ]",
              "scripts": {
                "build": "dotnet build",
                "test": "dotnet test"
              },
              "files": [
                "a.cs",
                "b.cs"
              ],
              /* A comment
                 over two lines. */
              "inline": { "a": [1, 2] }
            }

            """);
        window.OpenFile(json);
        Ui.Settle();
        Passenger.App.Workspace.OpenDocument settings = window.EditorArea.Active!;
        Ui.WaitFor(() => settings.FoldsFound, "the JSON file's regions");
        Assert.Equal([(0, "…}"), (3, "…}"), (7, "…]"), (11, "…*/")], Regions(editor));

        editor.GoTo(new TextPosition(4, 8));
        Ui.Press(window, "control M , control S");
        Assert.Equal("…}", Assert.Single(editor.FoldRegions, r => r.Folded).Placeholder);
        editor.GoTo(new TextPosition(1, editor.Document.Snapshot.GetLine(1).Length));
        Ui.Press(window, "ENTER");
        window.KeyTextInput("\"version\": [1,");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("2],");
        Ui.Settle();
        Assert.Equal([(0, "…}"), (2, "…]"), (5, "…}"), (9, "…]"), (13, "…*/")], Regions(editor));
        Assert.Equal(5, editor.Document.Snapshot.GetLineFromOffset(Assert.Single(editor.FoldRegions, r => r.Folded).Start));

        // A brace or bracket alone on its line under a header folds onto it, as C#'s do; one under a sibling, a blank or a comment, with code after it, or on one line, never does.
        (string File, string Text, (int, string)[] Folds)[] alone =
        [
            ("data.json", "{\n    \"name\": \"glow\",\n    \"passes\":\n    [\n        { \"name\": \"ForwardLit\", \"cull\": \"Back\" },\n"
                + "        { \"name\": \"ShadowCaster\", \"cull\": \"Off\" }\n    ],\n    \"tags\":\n    {\n        \"RenderType\": \"Opaque\",\n"
                + "        \"Queue\": \"Geometry\"\n    },\n    \"inline\": {\n        \"a\": 1,\n        \"b\": 2\n    }\n}\n",
                [(0, "…}"), (2, "[…]"), (7, "{…}"), (12, "…}")]),
            ("Inline.shader", "Shader \"Fable/Inline\"\n{\n    SubShader\n    {\n        Tags\n        { \"RenderType\" = \"Opaque\" }\n        Pass\n        {\n"
                + "            Name \"A\"\n            Cull Back\n        }\n    }\n}\n",
                [(0, "{…}"), (2, "{…}"), (6, "{…}")]),
            ("items.json", "{\n  \"name\": \"items\",\n  \"configurations\": [\n    {\n      \"name\": \"Run\",\n      \"type\": \"coreclr\"\n    },\n    {\n"
                + "      \"name\": \"Debug\",\n      \"type\": \"coreclr\"\n    },\n    {\n      \"name\": \"Attach\",\n      \"type\": \"coreclr\"\n    }\n  ],\n"
                + "  \"version\": \"0.2.0\"\n}\n",
                [(0, "…}"), (2, "…]"), (3, "…}"), (7, "…}"), (11, "…}")]),
            ("edges.jsonc", "{\n    \"blank\":\n\n    {\n        \"a\": 1\n    },\n    \"commented\": // why\n    {\n        \"b\": 2\n    },\n    \"above\":\n"
                + "    // a comment line\n    {\n        \"c\": 3\n    },\n    \"pair\":\n    [\n        {\n            \"d\": 4\n        },\n        {\n            \"e\": 5\n"
                + "        }\n    ],\n    \"closer\": [\n        1\n    ], \"after\":\n    {\n        \"f\": 6\n    }\n}\n",
                [(0, "…}"), (3, "…}"), (6, "{…}"), (12, "…}"), (15, "[…]"), (17, "…}"), (20, "…}"), (24, "…]"), (26, "{…}")]),
            ("nested.json", "{\n    \"matrix\":\n    [\n        [\n            { \"x\": 1 },\n            { \"x\": 3 }\n        ],\n        [\n            {\n"
                + "                \"x\": 5\n            }\n        ]\n    ]\n}\n",
                [(0, "…}"), (1, "[…]"), (3, "…]"), (7, "…]"), (8, "…}")]),
            ("Wave.hlsl", "float Wave(float x)\n{\n    float y = x;\n    {\n        y += 1;\n    }\n    return y;\n}\n", [(0, "{…}"), (3, "…}")]),
        ];
        foreach ((string file, string text, (int, string)[] folds) in alone)
        {
            File.WriteAllText(Path.Combine(folder, file), text);
            window.OpenFile(Path.Combine(folder, file));
            Ui.Settle();
            Passenger.App.Workspace.OpenDocument opened = window.EditorArea.Active!;
            Ui.WaitFor(() => opened.FoldsFound && Regions(window.EditorArea.CodeEditor).SequenceEqual(folds),
                () => $"{file} to fold only what stands alone onto its header: {string.Join(", ", Regions(window.EditorArea.CodeEditor))}");
        }
        window.Close();
    }

    /// <summary>Two line comments or more in a row, each alone on its line, fold as one region after the first, which shows, in
    /// C#, in a Python script (whose lines inside a string are none) and in JSON with comments, a comment after code no part
    /// of one; a method folded then commented out with the comment above it stays folded as the commented code it is, and
    /// commented in again stays folded as the method.</summary>
    private void A_run_of_line_comments_folds_as_one_in_CSharp_a_script_and_JSON_and_a_folded_method_commented_out_stays_folded()
    {
        const string Notes = "class Notes\n{\n    // What Area does:\n    // it multiplies.\n    int Area(int w, int h)\n    {\n        return w * h;\n    }\n\n"
            + "    int Twice(int x) => x * 2; // after code\n    // alone\n}\n";
        string path = Path.Combine(folder, "Notes.cs");
        File.WriteAllText(path, Notes);
        MainWindow window = Ui.OpenFolder(folder, width: 1000, height: 700, languageServer: false);
        window.OpenFile(path);
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Ui.WaitFor(() => window.EditorArea.Active!.FoldsFound, "the file's regions");
        Assert.Equal([(0, "{…}"), (2, "…"), (4, "{…}")], Regions(editor));
        Assert.Equal(FoldKind.Comment, editor.FoldRegions[1].Kind);
        double Top(int line) => editor.PointOf(editor.Document.Snapshot.GetLineStart(line)).Y;

        editor.Focus();
        editor.GoTo(new TextPosition(2, 8));
        Ui.Press(window, "control M , control M");
        Assert.Equal(2, editor.Document.Snapshot.GetLineFromOffset(Assert.Single(Folded(editor)).Start));
        Assert.Equal(Top(2) + editor.LineHeight, Top(4), 1);
        Ui.Press(window, "control M , control M");
        Assert.Empty(Folded(editor));
        Assert.Equal(Top(2) + (2 * editor.LineHeight), Top(4), 1);

        // The method folded, then commented out from its folded line: its lines join the comments above it, and stay hidden.
        editor.GoTo(new TextPosition(6, 8));
        Ui.Press(window, "control M , control S");
        Ui.Press(window, Ui.Shortcut(EditorActions.ToggleLineComment));
        Ui.Settle();
        Assert.StartsWith("    // int Area(int w, int h)\n    // {\n    //     return w * h;\n    // }\n", editor.Document.Snapshot.ToString()[editor.Document.Snapshot.GetLineStart(4)..], StringComparison.Ordinal);
        Ui.WaitFor(() => Regions(editor).Length == 3 && editor.FoldRegions[1].End == editor.Document.Snapshot.GetLine(7).End,
            () => $"the comments to run from line 3 to line 8, where the regions are {string.Join(", ", Regions(editor))}");
        FoldRegion commented = Assert.Single(Folded(editor));
        Assert.True(commented.Kind == FoldKind.Comment && editor.Document.Snapshot.GetLineFromOffset(commented.Start) == 4,
            $"The method commented out folded is {commented.Kind} on line {editor.Document.Snapshot.GetLineFromOffset(commented.Start) + 1}, not commented code folded on its line, 5");
        Assert.Equal(Top(4) + editor.LineHeight, Top(8), 1);

        Ui.Press(window, Ui.Shortcut(EditorActions.ToggleLineComment));
        Ui.Settle();
        Ui.WaitFor(() => Regions(editor) is [(0, "{…}"), (2, "…"), (4, "{…}")] && editor.FoldRegions[2].Kind == FoldKind.Body,
            () => $"the method to be code again, where the regions are {string.Join(", ", Regions(editor))}");
        Assert.True(editor.FoldRegions[2].Folded, "The method commented in again opened");
        Assert.Equal(Top(4) + editor.LineHeight, Top(8), 1);

        string script = Path.Combine(folder, "notes.py");
        File.WriteAllText(script, "# Greets\n# the person.\nNOTE = \"\"\"\n# inside a string\n# still inside\n\"\"\"\n\n\ndef greet(name):  # after code\n    # one\n    # two\n    return name\n");
        window.OpenFile(script);
        Ui.Settle();
        Ui.WaitFor(() => window.EditorArea.Active!.FoldsFound, "the script's regions");
        Assert.Equal([(0, "…"), (9, "…")], Regions(editor));
        Assert.All(editor.FoldRegions, r => Assert.Equal(FoldKind.Comment, r.Kind));

        string json = Path.Combine(folder, "tsconfig.json");
        File.WriteAllText(json, "{\n  // The compiler's\n  // options.\n  \"compilerOptions\": { \"strict\": true }, // after code\n  // alone\n  \"files\": []\n}\n");
        window.OpenFile(json);
        Ui.Settle();
        Ui.WaitFor(() => window.EditorArea.Active!.FoldsFound, "the JSON file's regions");
        Assert.Equal([(0, "…}"), (1, "…")], Regions(editor));
        window.Close();
    }

    /// <summary>XML has no parse of its own, so a key scans the whole file again, off the UI thread: in 20,000 lines each
    /// key costs one scan, which reads the rope in place and allocates the list of the regions it finds and nothing more
    /// (no copy of the text, no string for a tag), and after each edit the folds are those of the same text opened
    /// afresh.</summary>
    private void Typing_in_twenty_thousand_lines_of_XML_scans_it_off_the_UI_thread_and_its_folds_stay_those_of_the_whole_text()
    {
        StringBuilder xml = new("<Project Sdk=\"Microsoft.NET.Sdk\">\n");
        for (int i = 0; i < 1000; i++)
        {
            xml.Append(System.Globalization.CultureInfo.InvariantCulture, $"  <!-- Group {i}:\n       its items. -->\n  <ItemGroup Condition=\"'$(Group)' == '{i}' &gt; 0\">\n");
            for (int j = 0; j < 10; j++)
            {
                xml.Append(System.Globalization.CultureInfo.InvariantCulture, $"    <Compile Include=\"File{i}_{j}.cs\" Label=\"a > b\" />\n");
            }
            xml.Append(System.Globalization.CultureInfo.InvariantCulture, $"    <PackageReference Include=\"Package{i}\"\n                      Version=\"1.0.{i}\" />\n");
            xml.Append("    <None Update=\"x.json\">\n      <CopyToOutputDirectory>Always</CopyToOutputDirectory>\n    </None>\n  </ItemGroup>\n\n");
        }
        string source = xml.Append("</Project>\n").ToString();
        Assert.True(source.Count(c => c == '\n') > 20_000);
        string path = Path.Combine(folder, "Large.props");
        File.WriteAllText(path, source);
        MainWindow window = Ui.OpenFolder(folder);
        window.OpenFile(path);
        Ui.Settle();
        CodeEditor editor = window.EditorArea.CodeEditor;
        Passenger.App.Workspace.OpenDocument document = window.EditorArea.Active!;
        Passenger.Languages.Markup.FoldScan scan = (Passenger.Languages.Markup.FoldScan)document.FoldFinder!;
        Ui.WaitFor(() => document.FoldRegions.Count == 4001, "the file's regions");
        (long opened, int scans, TimeSpan time) = scan.Worked;
        Assert.Equal(1, scans);
        int fresh = 0;

        void SameAsOpenedAfresh(string after)
        {
            string again = Path.Combine(folder, $"Fresh{++fresh}.props");
            File.WriteAllText(again, document.Text.Snapshot.ToString());
            window.OpenFile(again);
            Ui.Settle();
            Passenger.App.Workspace.OpenDocument opened = window.EditorArea.Active!;
            Ui.WaitFor(() => opened.FoldsFound, "the file opened afresh's regions");
            string Listed(Passenger.App.Workspace.OpenDocument of) => string.Join(", ", of.FoldRegions.Select(r => $"{r.Start}-{r.End} {r.Placeholder}"));
            string expected = Listed(opened);
            string actual = Listed(document);
            Assert.True(expected == actual, $"After {after} the folds are not those of the same text opened afresh");
            window.EditorArea.Close(opened);
            window.EditorArea.Activate(document);
            Ui.Settle();
        }

        int middle = source.IndexOf("File500_3.cs", StringComparison.Ordinal);
        editor.Selections = SelectionSet.Single(middle);
        editor.Focus();
        const int Keys = 10;
        for (int i = 0; i < Keys; i++)
        {
            window.KeyTextInput("x");
            Ui.Settle();
        }
        (long typed, int typedScans, TimeSpan typedTime) = scan.Worked;
        Assert.Equal(1 + Keys, typedScans);
        long each = (typed - opened) / Keys;
        int regions = document.FoldRegions.Count;
        Assert.True(each < (regions * 32) + 16_384,
            $"A key's scan allocated {each / 1024:N0} KB for {regions:N0} regions of 24 bytes in {source.Length / 1024:N0} K characters: more than the regions it found");
        SameAsOpenedAfresh("keys typed in an attribute");

        int after = document.Text.Snapshot.ToString().IndexOf("    <None Update", middle, StringComparison.Ordinal);
        editor.Selections = SelectionSet.Single(after);
        window.KeyTextInput("<Content Include=\"a\">");
        Ui.Press(window, "ENTER");
        window.KeyTextInput("</Content>");
        Ui.Press(window, "ENTER");
        Ui.Settle();
        Assert.Equal(4002, document.FoldRegions.Count);
        SameAsOpenedAfresh("an element typed in");
        string text = document.Text.Snapshot.ToString();
        int end = text.IndexOf("  </ItemGroup>", after, StringComparison.Ordinal);
        editor.Selections = SelectionSet.Single(new Selection(end, end + "  </ItemGroup>".Length));
        Ui.Press(window, "BACK");
        Assert.Equal(4001, document.FoldRegions.Count);
        SameAsOpenedAfresh("an end tag deleted");
        TestContext.Current.TestOutputHelper?.WriteLine(
            $"Opening scan of {source.Length / 1024:N0} K characters, {source.Count(c => c == '\n'):N0} lines: {time.TotalMilliseconds:F1} ms, {opened / 1024:N0} KB; "
            + $"a key's scan: {(typedTime - time).TotalMilliseconds / Keys:F1} ms, {each / 1024:N0} KB.");
        window.Close();
    }

    /// <summary>Collapse Block and Collapse Selection, each from its keys where the keymap in force has some, fold a stretch of
    /// the person's own, which stays folded where its text goes through edits above, inside and below it and through a
    /// reopen of the file; Expand at it takes it away.</summary>
    private void A_selection_and_a_block_the_person_folds_stay_folded_through_edits_and_a_reopen_and_expand_takes_them_away()
    {
        string settings = TestFolders.Create("fold-own-");
        try
        {
            string path = Path.Combine(folder, "Own.cs");
            File.WriteAllText(path, Source);
            MainWindow window = Keeping(settings);
            window.OpenFile(path);
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            Passenger.App.Workspace.OpenDocument document = window.EditorArea.Active!;
            Ui.WaitFor(() => document.FoldsFound, "the file's regions");
            editor.Focus();
            void Run(string action)
            {
                if (window.Actions.Keymap.ShortcutsFor(action) is [var key, ..])
                {
                    Ui.Press(window, key.Notation());
                }
                else
                {
                    Assert.Null(window.Actions.Run(action)?.Shown);
                    Ui.Settle();
                }
            }
            (int, int)[] Own() => [.. editor.FoldRegions.Where(r => r is { Kind: FoldKind.Own, Folded: true }).Select(r => (r.Start, r.End))];
            string Text() => editor.Document.Snapshot.ToString();

            editor.Selections = SelectionSet.Single(Source.IndexOf("int area", StringComparison.Ordinal));
            Run(AppActions.CollapseBlock);
            int twice = Source.IndexOf("    int Twice", StringComparison.Ordinal);
            editor.Selections = SelectionSet.Single(new Selection(twice, Source.Length - 1));
            Run(AppActions.CollapseSelection);
            (int, int)[] Expected() => [(Text().IndexOf("{\n        int area", StringComparison.Ordinal), Text().IndexOf("}\n\n    int Twice", StringComparison.Ordinal) + 1),
                (Text().IndexOf("    int Twice", StringComparison.Ordinal), Text().LastIndexOf('}') + 1)];
            Assert.Equal(Expected(), Own());

            editor.ApplyEdits([new TextEdit(0, 0, "// Shapes.\n")]);
            editor.ApplyEdits([new TextEdit(Text().IndexOf("w * h", StringComparison.Ordinal), 0, "1 * ")]);
            editor.ApplyEdits([new TextEdit(Text().Length, 0, "// End.\n")]);
            Ui.WaitFor(() => Own().SequenceEqual(Expected()), () => $"the folds of the person's own where their text went, not [{string.Join("; ", Own())}]");

            Ui.Press(window, Ui.Command("S"));
            Assert.True(window.EditorArea.Close(document), "The file did not close");
            window.OpenFile(path);
            Ui.Settle();
            editor = window.EditorArea.CodeEditor;
            Ui.WaitFor(() => window.EditorArea.Active!.FoldsFound, "the reopened file's regions");
            Assert.Equal(Expected(), Own());

            editor.Focus();
            editor.Selections = SelectionSet.Single(Text().IndexOf("    int Twice", StringComparison.Ordinal));
            Assert.Null(window.Actions.Run(EditorActions.Unfold)?.Shown);
            Ui.Settle();
            Assert.Equal([Expected()[0]], Own());
            Assert.DoesNotContain(editor.FoldRegions, r => r.Kind == FoldKind.Own && !r.Folded);
            window.Close();
        }
        finally
        {
            TestFolders.Delete(settings);
        }
    }

    /// <summary>A window that keeps its state in a folder of its own, over the test's folder.</summary>
    private MainWindow Keeping(string settings)
    {
        MainWindow window = new() { Width = 1000, Height = 800, StateFolder = settings };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(folder);
        Ui.Settle();
        return window;
    }

    private static FoldRegion[] Folded(CodeEditor editor) => [.. editor.FoldRegions.Where(r => r.Folded)];

    /// <summary>The regions by the line each starts on and its placeholder.</summary>
    private static (int Line, string Placeholder)[] Regions(CodeEditor editor) =>
        [.. editor.FoldRegions.Select(r => (editor.Document.Snapshot.GetLineFromOffset(r.Start), r.Placeholder))];

    /// <summary>A file with every kind of C# region: a header, usings, a namespace, doc comments, a #region, a method with a
    /// lambda's block, and a property's accessors.</summary>
    private const string Defined =
        "// Shapes.\n// MIT licence.\nusing System;\nusing System.Linq;\n\nnamespace Sample\n{\n    /// <summary>\n    /// Shapes.\n    /// </summary>\n"
        + "    class Shapes\n    {\n        private int size;\n        #region Sizes\n        /// <summary>\n        /// The area.\n        /// </summary>\n"
        + "        int Area(int w, int h)\n        {\n            Func<int, int> twice = x =>\n            {\n                return x * 2;\n            };\n"
        + "            return twice(w * h);\n        }\n\n        int Size\n        {\n            get\n            {\n                return size;\n            }\n"
        + "        }\n        #endregion\n    }\n}\n";

    /// <summary>Members of every kind that folds, with a doc comment each, around 130 lines a member.</summary>
    private static string Members(int count)
    {
        StringBuilder text = new("using System;\nusing System.Collections.Generic;\nusing System.Linq;\n\nnamespace Long\n{\n    /// <summary>\n    /// Members of every kind that folds.\n    /// </summary>\n    public class Members\n    {\n        private static int counter;\n\n");
        for (int i = 0; i < count; i++)
        {
            if (i % 20 == 0)
            {
                text.Append(System.Globalization.CultureInfo.InvariantCulture, $"        #region Group {i / 20}\n");
            }
            text.Append(System.Globalization.CultureInfo.InvariantCulture, $"        /// <summary>\n        /// Method {i}.\n        /// </summary>\n        public static int Method{i}(int seed)\n        {{\n            int value0 = seed + {i};\n");
            text.Append("            if (seed > 0)\n            {\n                value0 += 1;\n            }\n            else\n            {\n                value0 -= 1;\n            }\n");
            text.Append("            try {\n                value0 = checked(value0 * 2);\n            } catch (OverflowException) {\n                value0 = 0;\n            }\n");
            text.Append("            Func<int, int> twice = x =>\n            {\n                return x * 2;\n            };\n");
            for (int j = 1; j < 90; j++)
            {
                text.Append(System.Globalization.CultureInfo.InvariantCulture, $"            int value{j} = value{j - 1} * 3 + \"{i}:{j}\".Length;\n");
            }
            text.Append("            /* A block comment\n               over two lines. */\n            int Local(int a)\n            {\n                return a + value0;\n            }\n");
            text.Append("            return Local(value89);\n        }\n\n");
            text.Append(System.Globalization.CultureInfo.InvariantCulture, $"        public int Property{i}\n        {{\n            get\n            {{\n                return counter;\n            }}\n            set {{ counter = value; }}\n        }}\n\n");
            if (i % 20 == 19)
            {
                text.Append("        #endregion\n\n");
            }
        }
        string source = text.Append("    }\n}\n").ToString();
        Assert.True(source.Count(c => c == '\n') > 20_000);
        return source;
    }

    /// <summary>Types ten letters below the folded lines and checks what each frame asked to have coloured, which must
    /// never reach into the hidden lines while they are folded; the characters asked for each key.</summary>
    private static long ColouredPerKey(EditorRig rig, Asking asking, int caret, int hiddenStart, int hiddenEnd, bool folded)
    {
        rig.PlaceCaret(caret);
        // From the top, so the lines above the fold show as well as those below it.
        rig.Editor.ScrollTo(default);
        Ui.Settle();
        asking.Asked.Clear();
        const int Keys = 10;
        for (int i = 0; i < Keys; i++)
        {
            rig.Type("z");
        }
        if (folded)
        {
            foreach ((int start, int length) in asking.Asked)
            {
                Assert.True(start + length <= hiddenStart || start >= hiddenEnd,
                    $"Colours were asked for {start}..{start + length}, which reaches into the {hiddenEnd - hiddenStart} folded characters at {hiddenStart}.");
            }
        }
        return asking.Asked.Sum(a => (long)a.Length) / Keys;
    }

    /// <summary>A highlighter that notes each range it is asked to colour.</summary>
    private sealed class Asking(IHighlighter inner) : IHighlighter
    {
        public List<(int Start, int Length)> Asked { get; } = [];

        public event EventHandler? Changed
        {
            add => inner.Changed += value;
            remove => inner.Changed -= value;
        }

        public IReadOnlyList<SyntaxSpan> GetSpans(TextSnapshot text, int start, int length)
        {
            Asked.Add((start, length));
            return inner.GetSpans(text, start, length);
        }
    }
}
