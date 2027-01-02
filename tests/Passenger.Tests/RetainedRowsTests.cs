using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Rendering.Composition;
using Avalonia.Threading;
using Passenger.App;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>The rows on screen are each drawn once and moved by the compositor as the view scrolls, and drawn again only
/// where a key changed them: what a scrolled or typed-into view shows is, pixel for pixel, what the same view shows with
/// every row drawn afresh.</summary>
public sealed class RetainedRowsTests
{
    /// <summary>The editor's retained rows show what rows drawn afresh show, scrolled by the wheel, where lines were
    /// deleted, put back, pasted and worked on, and typed into after scrolling away, and with the guides of blocks a key
    /// opened and closed; and a key draws again only the rows it changed and those the caret left or entered, never a row
    /// above a line it did not change, the caret leaving a block for another none for the guides, under relative line
    /// numbers only the numbers a move changed, and Vim mode's change of the caret's shape only the carets' layer.</summary>
    [AvaloniaFact]
    public void Retained_rows_show_what_rows_drawn_afresh_show_and_a_key_draws_again_only_what_it_changed()
    {
        Flow.StepApart<RetainedRowsTests>("a view the wheel scrolled shows every row as the rows drawn afresh there do", t => t.A_view_the_wheel_scrolled_shows_every_row_as_the_rows_drawn_afresh_there_do());
        Flow.StepApart<RetainedRowsTests>("a key draws again only the rows it changed and those the caret left or entered", t => t.A_key_draws_again_only_the_rows_it_changed_and_those_the_caret_left_or_entered());
        Flow.StepApart<RetainedRowsTests>("rows above lines said again draw no row of text, and one come above a line draws only the rows it moved, their chips and annotations with them",
            t => t.Rows_above_lines_said_again_draw_no_row_of_text_and_one_come_draws_only_the_rows_it_moved());
        Flow.StepApart<RetainedRowsTests>("an editor whose window closed lays out nothing, and one put in a window shows at once what came meanwhile", t => t.An_editor_whose_window_closed_lays_out_nothing_and_one_put_in_a_window_shows_at_once_what_came_meanwhile());
        Flow.StepApart<RetainedRowsTests>("relative line numbers count from the caret and a move draws again only the numbers it changed, laying out no line", t => t.Relative_line_numbers_count_from_the_caret_and_a_move_draws_again_only_the_numbers_it_changed_laying_out_no_line());
        Flow.StepApart<RetainedRowsTests>("a host's control standing in the gutter comes, moves, scrolls with its line and goes with no row drawn again", t => t.A_hosts_control_standing_in_the_gutter_comes_moves_scrolls_with_its_line_and_goes_with_no_row_drawn_again());
        Flow.StepApart<RetainedRowsTests>("rows where lines were deleted or put back show what an editor opened on the text shows", t => t.Rows_where_lines_were_deleted_or_put_back_show_what_an_editor_opened_on_the_text_shows());
        Flow.StepApart<RetainedRowsTests>("rows where lines were pasted and worked on show what an editor opened on the text shows", t => t.Rows_where_lines_were_pasted_and_worked_on_show_what_an_editor_opened_on_the_text_shows());
        Flow.StepApart<RetainedRowsTests>("a line typed into after rows scrolled away shows what was typed", t => t.A_line_typed_into_after_rows_scrolled_away_shows_what_was_typed());
        Flow.StepApart<RetainedRowsTests>("the guides of blocks keys opened and closed show what guides drawn afresh show, the caret crossing blocks drawing no row for them", t => t.The_guides_of_blocks_keys_opened_and_closed_show_what_guides_drawn_afresh_show_the_caret_crossing_blocks_drawing_no_row_for_them());
        Flow.StepApart<RetainedRowsTests>("deep in a long C# file each block's guide stands at its closing line's indent in its opening bracket's colour", t => t.Deep_in_a_long_file_each_blocks_guide_stands_at_its_closing_lines_indent_in_its_opening_brackets_colour());
        Flow.StepApart<RetainedRowsTests>("below a Python docstring longer than a reading looks back over the blocks keep their guides", t => t.Below_a_docstring_longer_than_a_reading_looks_back_over_the_blocks_keep_their_guides());
        Flow.StepApart<RetainedRowsTests>("Vim mode's caret takes Neovim's shape for each mode, a change of shape drawing the carets' layer alone", t => t.Vim_modes_caret_takes_neovims_shape_for_each_mode_drawing_the_carets_layer_alone());
    }

    /// <summary>An editor with a frame waiting as its window closes, and whose text goes on changing after (a console whose
    /// program still writes), formats no line for a frame nobody sees, whose window's fonts may be gone; put in another
    /// window, or moved to one with a frame waiting, it shows what an editor opened on the text shows.</summary>
    private void An_editor_whose_window_closed_lays_out_nothing_and_one_put_in_a_window_shows_at_once_what_came_meanwhile()
    {
        EditorRig rig = Steady("the first line\n");
        CodeEditor editor = rig.Editor;
        editor.Document.Append("written as the window closed\n");
        (long frames, long formatted) = (editor.Frames, editor.CharactersFormatted);
        rig.Window.Close();
        Ui.Draw();
        editor.Document.Append("written once it had closed\n");
        Ui.Settle();
        Assert.True(editor.Frames == frames && editor.CharactersFormatted == formatted, $"With its window closed the editor prepared {editor.Frames - frames} frames, laying out "
            + $"{editor.CharactersFormatted - formatted} characters that no one sees, by fonts that may have gone with the window");

        rig.Window.Content = null;
        ShownIn(editor, "put in a window after the one it stood in closed");
        editor.Document.Append("written as it moved\n");
        ((Window)TopLevel.GetTopLevel(editor)!).Content = null;
        ShownIn(editor, "moved to another window with a frame waiting");
    }

    /// <summary>The editor put in a window of its own, the size of <see cref="EditorRig"/>'s, showing what an editor opened on
    /// its text shows.</summary>
    private static void ShownIn(CodeEditor editor, string how)
    {
        Window window = new() { Width = 900, Height = 700, Content = editor };
        window.Show();
        editor.Focus();
        Ui.Settle();
        AssertDrawnAsAfresh(new Seen($"An editor {how}", Pixels(window, editor), editor.Document.Snapshot.ToString(), editor.Selections, editor.ScrollOffset));
    }

    /// <summary>Vim mode's caret takes the shape Neovim's default 'guicursor' gives each mode: a block in normal mode, a
    /// line under its character while an operator waits for its motion and in replace mode, a bar in insert mode; each
    /// change of shape draws the carets' layer again and no row (#3350).</summary>
    private void Vim_modes_caret_takes_neovims_shape_for_each_mode_drawing_the_carets_layer_alone()
    {
        EditorRig rig = Steady("one two\nthree\n");
        CodeEditor editor = rig.Editor;
        editor.UsesVim = true;
        Ui.Settle();
        Assert.Equal(CodeEditor.CaretShape.Block, editor.CaretDrawn);
        foreach ((string key, CodeEditor.CaretShape shape) in new[]
        {
            ("D", CodeEditor.CaretShape.Underline), ("ESCAPE", CodeEditor.CaretShape.Block), ("I", CodeEditor.CaretShape.Bar),
            ("ESCAPE", CodeEditor.CaretShape.Block), ("shift R", CodeEditor.CaretShape.Underline), ("ESCAPE", CodeEditor.CaretShape.Block),
        })
        {
            (long rows, long overlays) = (editor.RowsDrawn, editor.OverlaysDrawn);
            rig.Press(key);
            Ui.Settle();
            Assert.True(editor.CaretDrawn == shape && editor.RowsDrawn == rows && editor.OverlaysDrawn > overlays,
                $"{key} left the caret drawn as {editor.CaretDrawn}, where Neovim's default draws {shape}, drawing {editor.RowsDrawn - rows} rows and the carets' layer {editor.OverlaysDrawn - overlays} times, where a shape alone draws the layer and no row");
        }
    }

    /// <summary>In a Python file, below a docstring of two hundred lines whose words end in colons, the code's blocks keep
    /// their guides, the function's own begun above the docstring too: the reading that begins inside the docstring takes
    /// its lines for the string's, as the grammar colours them, and looks up past it for the blocks that hold its lines.</summary>
    private void Below_a_docstring_longer_than_a_reading_looks_back_over_the_blocks_keep_their_guides()
    {
        string source = "def first():\n    \"\"\"Says what it does.\n\n" + string.Concat(Enumerable.Repeat("    Args:\n        each: one of them\n", 100))
            + "    \"\"\"\n    for each in range(3):\n        if each:\n            work(each)\n    return 0\n";
        InWindow("long.py", source, editor =>
        {
            editor.GoTo(new TextRange(source.IndexOf("work(each)", StringComparison.Ordinal), 0));
            Ui.Settle();
            int work = editor.Document.Snapshot.GetLineFromOffset(source.IndexOf("work(each)", StringComparison.Ordinal));
            (int Column, string Whose)[] guides = [(0, "its function's, begun above the docstring"), (4, "its loop's"), (8, "its if's")];
            string[] missing = [.. guides.Where(guide => editor.GuideDepthAt(work, guide.Column) is null).Select(guide => guide.Whose)];
            Assert.True(missing.Length == 0, $"Below the docstring, the line of work(each) lacks a guide: {string.Join(", ", missing)}; "
                + "the reading began inside the docstring and took the code after it for the string's text, or looked no further up than the docstring for the blocks that hold it");
        });
    }

    /// <summary>A file of the given text opened in a window's editor, guides by level and rainbow braces on as they are at
    /// first, for <paramref name="check"/>; the settings put back and the window closed after it.</summary>
    private static void InWindow(string name, string source, Action<CodeEditor> check)
    {
        string folder = TestFolders.Create("guides-");
        File.WriteAllText(Path.Combine(folder, name), source);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.ApplySettings(window.Settings with { IndentGuides = GuideStyle.Levels, RainbowBraces = true });
            window.OpenFile(name);
            Ui.Settle();
            check(window.EditorArea.CodeEditor);
        }
        finally
        {
            window.ApplySettings(new Passenger.App.Settings.AppSettings());
            window.Close();
        }
    }

    /// <summary>Deep in a long C# file, past more blocks than a reading looks back over and a string of brackets over several
    /// lines, each block's guide stands at its closing line's indent in the colour its opening bracket is drawn in: the
    /// type's own, a method's under a heading of two lines, a lambda's in a call's brackets, an if's inside it, the second
    /// of two lambdas given to one call, and a collection's.</summary>
    private void Deep_in_a_long_file_each_blocks_guide_stands_at_its_closing_lines_indent_in_its_opening_brackets_colour()
    {
        StringBuilder written = new("namespace Demo;\n\npublic sealed class Long\n{\n");
        for (int i = 0; i < 150; i++)
        {
            written.Append(CultureInfo.InvariantCulture, $"    private int M{i}(int value)\n    {{\n        if (value > {i})\n        {{\n            value++;\n        }}\n\n        return value;\n    }}\n\n");
        }
        written.Append("    private const string Raw = \"\"\"\n        {\n            \"open\": [\n        \"\"\";\n\n");
        written.Append("    public void Deep(List<int> items,\n        int count)\n    {\n        items.ForEach(item =>\n        {\n            if (item > count)\n            {\n                Use(item);\n            }\n        });\n");
        written.Append("        Run(first =>\n        {\n            Use(first);\n        }, second =>\n        {\n            Use(second);\n        });\n        int[] table =\n        [\n            1,\n            2,\n        ];\n    }\n}\n");
        string source = written.ToString();
        InWindow("Long.cs", source, editor =>
        {
            int At(string code) => source.IndexOf(code, StringComparison.Ordinal);
            int After(string code) => At(code) + code.Length;
            editor.GoTo(new TextRange(At("Use(second);"), 0));
            Ui.Settle();
            TextSnapshot text = editor.Document.Snapshot;
            TokenKind? Bracket(int offset) => editor.Highlighter!.GetSpans(text, offset, 1).Where(s => s.Start <= offset && offset < s.End).Cast<SyntaxSpan?>().FirstOrDefault()?.Kind;
            TokenKind? Guide(string on, int column) =>
                editor.GuideDepthAt(text.GetLineFromOffset(At(on)), column) is int depth ? BraceLevels.Kinds[BraceLevels.Of(depth, BraceLevels.InForce)] : null;
            Cases.Each(new (string Whose, string On, int Column, int Opening)[]
            {
                ("the type's, begun more blocks above than a reading looks back over", "Use(item);", 0, After("class Long\n")),
                ("the method's under a heading of two lines", "Use(item);", 4, After("int count)\n    ")),
                ("the lambda's in a call's brackets", "Use(item);", 8, After("item =>\n        ")),
                ("the if's inside the lambda", "Use(item);", 12, After("> count)\n            ")),
                ("the second lambda's of two given to one call", "Use(second);", 8, After("second =>\n        ")),
                ("the collection's", "            1,", 8, After("table =\n        ")),
            }, row =>
            {
                TokenKind? bracket = Bracket(row.Opening);
                Assert.True(bracket is >= TokenKind.Brace1 and <= TokenKind.Brace6, $"The character at {row.Opening} ('{source[row.Opening]}') is coloured {bracket}, no bracket coloured by its depth");
                Assert.True(Guide(row.On, row.Column) == bracket,
                    $"The guide at column {row.Column} beside '{row.On.Trim()}' is {Guide(row.On, row.Column)?.ToString() ?? "not drawn"}, where its block's opening bracket is {bracket}: the block's line is missing, or in another level's colour than its brackets");
            }, row => row.Whose);
        });
    }

    /// <summary>The indentation guides, by level, and the line length guide at column 40, below the text too: drawn, each
    /// level in its brackets' colour; the caret leaving the innermost block for another draws again only the two rows it
    /// left and entered, its block's stronger line standing apart; a letter typed in a block only its row; and after keys
    /// that open a block, undo it and join a block's last line to the one above, the view shows what an editor opened on
    /// the text shows.</summary>
    private void The_guides_of_blocks_keys_opened_and_closed_show_what_guides_drawn_afresh_show_the_caret_crossing_blocks_drawing_no_row_for_them()
    {
        EditorRig rig = Steady(string.Join('\n', Nested));
        CodeEditor editor = rig.Editor;
        Guided(editor);
        int At(string code) => rig.Text.IndexOf(code, StringComparison.Ordinal);
        rig.PlaceCaret(At("Work(i);"));
        Ui.Settle();
        byte[] levels = Pixels(rig, editor);
        editor.SetGuides(GuideStyle.Plain, 40);
        Ui.Settle();
        byte[] plain = Pixels(rig, editor);
        editor.SetGuides(GuideStyle.Off, -1);
        Ui.Settle();
        byte[] none = Pixels(rig, editor);
        Assert.False(levels.AsSpan().SequenceEqual(none), "Guides by level drew nothing: the editor shows no guide down its blocks or at the line length");
        Assert.False(levels.AsSpan().SequenceEqual(plain), "Guides by level look as guides in one colour do: no level takes its brackets' colour");
        Guided(editor);
        Ui.Settle();
        long before = editor.RowsDrawn;
        rig.PlaceCaret(At("Reset();"));
        Ui.Settle();
        Assert.True(editor.RowsDrawn - before == 2,
            $"The caret leaving the innermost block for another drew {editor.RowsDrawn - before} rows, where only the two lines it left and entered changed: the guides drew rows again");
        before = editor.RowsDrawn;
        rig.Type("x");
        Ui.Settle();
        Assert.True(editor.RowsDrawn - before == 1, $"A letter typed in a block drew {editor.RowsDrawn - before} rows: rows whose guides it did not move were drawn again");
        List<Seen> seen = [];
        rig.PlaceCaret(At("Work(i);") + "Work(i);".Length);
        rig.Press("enter");
        rig.Type("if (i > 2)");
        rig.Press("enter");
        rig.Type("{");
        rig.Press("enter");
        rig.Type("Done(i);");
        See(seen, rig, "A block opened under Work(i) and typed into");
        rig.Press("meta Z");
        See(seen, rig, "The last of it undone");
        rig.PlaceCaret(rig.Document.Snapshot.GetLineStart(rig.Document.Snapshot.GetLineFromOffset(At("Reset();")) + 1));
        rig.Press("BACK_SPACE");
        See(seen, rig, "The brace closing Clear joined to its last line");
        editor.ScrollTo(new Vector(0, 9 * editor.LineHeight));
        rig.PlaceCaret(At("Next(i);"));
        rig.Type("y");
        See(seen, rig, "A letter typed below the lines pinned at the view's top");
        editor.Selections = SelectionSet.Single(new Selection(At("int count"), At("int count") + 3));
        rig.Type("long");
        editor.ScrollTo(new Vector(0, 9 * editor.LineHeight));
        See(seen, rig, "A pinned line's own words changed");
        Assert.True(editor.StickyLines.Count > 0, "No line is pinned over the blocks scrolled past");
        foreach (Seen one in seen)
        {
            AssertDrawnAsAfresh(one, Guided);
        }
    }

    /// <summary>Guides by level down the blocks of C#, the line length guide at column 40, three sticky lines.</summary>
    private static void Guided(CodeEditor editor)
    {
        editor.SetGuideSource(BlockReading.Brackets, "40");
        editor.SetGuides(GuideStyle.Levels, 0);
        editor.StickyLineLimit = 3;
    }

    private static readonly string[] Nested =
    [
        "namespace Demo", "{", "    public class Shapes", "    {", "        public void Draw(int count)", "        {",
        "            for (int i = 0; i < count; i++)", "            {", "                if (i % 2 == 0)", "                {",
        "                    Work(i);", "                }", "", "                Next(i);", "            }", "        }", "",
        "        public void Clear()", "        {", "            Reset();", "        }", "    }", "}",
    ];

    /// <summary>A control the host stands in a column of the gutter (the mark of fixes at the caret's line) is laid out alone:
    /// put beside a line, moved to another and taken away, it has no row drawn again, and it goes with its line as the view
    /// scrolls.</summary>
    private void A_hosts_control_standing_in_the_gutter_comes_moves_scrolls_with_its_line_and_goes_with_no_row_drawn_again()
    {
        EditorRig rig = Steady(string.Join('\n', Enumerable.Range(0, 400).Select(Line)));
        CodeEditor editor = rig.Editor;
        Passenger.App.Navigation.BookmarkColumn strip = new(editor);
        editor.SetGutterColumns([strip], []);
        Border mark = new();
        Ui.Settle();
        (long drawn, int frames) = (editor.RowsDrawn, 0);
        foreach (int? line in (int?[])[3, 9, null, 5])
        {
            editor.Stand(mark, strip, line);
            Ui.Draw();
            frames++;
            Assert.True(mark.IsVisible == line is not null && (line is null || Off(line.Value) < 1), $"The control stands {(mark.IsVisible ? "shown" : "hidden")}, {(line is null ? 0 : Off(line.Value))} off line {line}'s middle");
        }
        Assert.True(editor.RowsDrawn == drawn, $"A control put, moved and taken away in {frames} frames had {editor.RowsDrawn - drawn} rows drawn again, where it is laid out alone");
        editor.ScrollTo(new Vector(0, editor.LineHeight * 2.5));
        Ui.Draw();
        Assert.True(Off(5) < 1, $"Scrolled, the control stands {Off(5)} off its line's middle");

        double Off(int line) => Math.Abs(mark.TranslatePoint(new Point(0, mark.Bounds.Height / 2), editor)!.Value.Y - (editor.PointOf(editor.Document.Snapshot.GetLineStart(line)).Y + (editor.LineHeight / 2)));
    }

    private void A_view_the_wheel_scrolled_shows_every_row_as_the_rows_drawn_afresh_there_do()
    {
        EditorRig rig = Steady(string.Join('\n', Enumerable.Range(0, 400).Select(Line)));
        CodeEditor editor = rig.Editor;
        TextSnapshot text = rig.Document.Snapshot;
        int Find(int line, string what) => text.GetLineStart(line) + text.GetLine(line).ToString().IndexOf(what, StringComparison.Ordinal);
        int[] lines = [.. Enumerable.Range(0, 400)];
        editor.SetMarkers([.. lines.Where(i => i % 5 == 1).Select(i => new Marker(new TextRange(Find(i, "unused"), Find(i, " =")), MarkerKind.Warning, "never read"))]);
        editor.SetInlayHints([.. lines.Where(i => i % 5 == 0).Select(i => new InlayHint(Find(i, "3,"), "width:", PadRight: true))]);
        editor.SetLineAnnotations([.. lines.Where(i => i % 7 == 3).Select(i => new LineAnnotation(i, $"total: {i * 3}", LineAnnotationLook.Muted))]);
        editor.SetHighlights([.. lines.Where(i => i % 3 == 2 && i % 10 != 9).Select(i => new TextRange(Find(i, "total"), Find(i, "total") + 5))], 1);
        editor.SetUsageHighlights([.. lines.Where(i => i % 11 == 4 && i % 10 != 9).Select(i => new UsageHighlight(new TextRange(Find(i, "total"), Find(i, "total") + 5), IsWrite: i % 2 == 0))]);
        editor.SetFoldRegions([new FoldRegion(text.GetLineStart(120) + text.GetLine(120).Length, text.GetLineStart(130), "{...}", Folded: true)]);
        editor.SetRowsAbove([.. lines.Where(i => i % 6 == 3).Select(i => new RowAbove(Find(i, "int"), [new RowAboveWord($"{i} usages"), new RowAboveWord("Ada Lovelace")]))]);
        editor.ShowWhitespaces = true;
        Ui.Settle();
        Point over = editor.TranslatePoint(new Point(editor.Bounds.Width / 2, editor.Bounds.Height / 2), rig.Window)!.Value;
        int rowsOnScreen = (int)(editor.Bounds.Height / editor.LineHeight);
        foreach (bool wrapped in new[] { false, true })
        {
            editor.SoftWrap = wrapped;
            editor.ScrollTo(new Vector(0, 0));
            Ui.Settle();
            long mostDrawn = 0;
            for (int step = 0; step < 40; step++)
            {
                // Wheel steps down, steps of a screen and more, then wheel steps back up, the caret on the first line out of view.
                double delta = step < 24 ? -1 : step < 30 ? -6 : 1;
                long drawn = editor.RowsDrawn;
                rig.Window.MouseWheel(over, new Vector(0, delta));
                Ui.Draw();
                if (Math.Abs(delta) == 1)
                {
                    mostDrawn = Math.Max(mostDrawn, editor.RowsDrawn - drawn);
                }
                if (step % 4 != 3)
                {
                    continue;
                }
                byte[] scrolled = Pixels(rig, editor);
                // Every row drawn again where it stands.
                editor.ShowWhitespaces = true;
                Ui.Draw();
                byte[] fresh = Pixels(rig, editor);
                int differs = scrolled.AsSpan().CommonPrefixLength(fresh);
                Assert.True(differs == scrolled.Length,
                    $"{(wrapped ? "Soft-wrapped" : "Not wrapped")}, scrolled to line {editor.LinesShown.First + 1}: the view differs from its rows drawn afresh at {differs / 4 % PixelWidth(rig, editor)}, "
                    + $"{differs / 4 / PixelWidth(rig, editor)} (pixels): a row kept through the scroll stands elsewhere or shows what it showed before");
            }
            Assert.True(mostDrawn < rowsOnScreen / 2,
                $"{(wrapped ? "Soft-wrapped" : "Not wrapped")}, a wheel's step drew as many as {mostDrawn} rows of the {rowsOnScreen} on screen: the rows on screen were drawn again, not moved");
        }
    }

    /// <summary>The signposts' counts land while a person scrolls: other words above lines change no row of text, and a row
    /// more above one moves those below it, what a click finds on them moved too, and leaves those above it as drawn.</summary>
    private void Rows_above_lines_said_again_draw_no_row_of_text_and_one_come_draws_only_the_rows_it_moved()
    {
        EditorRig rig = Steady(string.Join('\n', Enumerable.Range(0, 200).Select(Line)));
        CodeEditor editor = rig.Editor;
        TextSnapshot text = rig.Document.Snapshot;
        editor.SetFoldRegions([new FoldRegion(text.GetLineStart(20) + text.GetLine(20).Length, text.GetLineStart(25), "{...}", Folded: true)]);
        editor.SetLineAnnotations([new LineAnnotation(20, "five lines", LineAnnotationLook.Muted)]);
        editor.SetRowsAbove(Above("usages", line => line % 6 == 3));
        editor.ScrollTo(new Vector(0, 4 * editor.LineHeight));
        Ui.Settle();
        (long rows, long above) = (editor.RowsDrawn, editor.RowsAboveDrawn);

        editor.SetRowsAbove(Above("uses", line => line % 6 == 3));
        Ui.Settle();
        Assert.True(editor.RowsDrawn == rows && editor.RowsAboveDrawn > above,
            $"Other words above lines drew {editor.RowsDrawn - rows} rows of text and {editor.RowsAboveDrawn - above} rows above lines, where only the words above changed");

        Rect stood = editor.AnnotationBox(20, "five lines")!.Value;
        editor.SetRowsAbove(Above("uses", line => line % 6 == 3 || line == 17));
        Ui.Settle();
        Rect stands = editor.AnnotationBox(20, "five lines")!.Value;
        // At least fifteen rows stand between the view's top, at line 4, and line 18, none of them moved.
        int below = (int)(editor.Bounds.Height / editor.LineHeight) + 1 - 15;
        Assert.True(editor.RowsDrawn - rows <= below, $"A row come above line 18 drew {editor.RowsDrawn - rows} rows of text, where at most {below} stand below it: rows above it were drawn again");
        Assert.True(Math.Abs(stands.Y - stood.Y - editor.LineHeight) < 0.5, $"A row come above line 18, line 21's annotation is found at {stands.Y:0.#}, where it was at {stood.Y:0.#} and the row is {editor.LineHeight:0.#} high");
        byte[] shown = Pixels(rig, editor);
        editor.ShowWhitespaces = editor.ShowWhitespaces;
        Ui.Settle();
        Assert.True(shown.AsSpan().SequenceEqual(Pixels(rig, editor)), "A row come above a line, the view differs from its rows drawn afresh: a row kept stands elsewhere or shows what it showed before");

        editor.SetRowsAbove(Above("uses", line => line % 6 == 3));
        Ui.Settle();
        // The fold's chip stands a space before the words after it.
        Point chip = editor.AnnotationBox(20, "five lines")!.Value.Center.WithX(stands.X - editor.LineHeight);
        Ui.Click(editor, chip);
        Assert.True(!Assert.Single(editor.FoldRegions).Folded, "A click on a fold's chip whose row had moved did not unfold it");

        RowAbove[] Above(string said, Func<int, bool> at) =>
            [.. Enumerable.Range(0, 200).Where(at).Select(line => new RowAbove(text.GetLineStart(line) + 8, [new RowAboveWord($"{line} {said}")]))];
    }

    private void A_key_draws_again_only_the_rows_it_changed_and_those_the_caret_left_or_entered()
    {
        EditorRig rig = Steady(string.Join('\n', Enumerable.Range(0, 200).Select(Line)));
        CodeEditor editor = rig.Editor;
        TextSnapshot text = rig.Document.Snapshot;
        int Find(int line, string what) => text.GetLineStart(line) + text.GetLine(line).ToString().IndexOf(what, StringComparison.Ordinal);
        editor.SetMarkers([.. Enumerable.Range(0, 200).Where(i => i % 5 == 1).Select(i => new Marker(new TextRange(Find(i, "unused"), Find(i, " =")), MarkerKind.Warning, "never read"))]);
        editor.SetInlayHints([.. Enumerable.Range(0, 200).Where(i => i % 5 == 0).Select(i => new InlayHint(Find(i, "3,"), "width:", PadRight: true))]);
        editor.SetRowsAbove([.. Enumerable.Range(0, 200).Where(i => i % 6 == 3).Select(i => new RowAbove(Find(i, "int"), [new RowAboveWord($"{i} usages")]))]);
        editor.Selections = SelectionSet.Single(text.GetLineStart(12) + 8);
        Ui.Settle();
        int rowsOnScreen = (int)(editor.Bounds.Height / editor.LineHeight);

        long Drawn(string key, Action press)
        {
            long before = editor.RowsDrawn;
            long bytes = GC.GetAllocatedBytesForCurrentThread();
            press();
            Ui.Settle();
            long drawn = editor.RowsDrawn - before;
            TestContext.Current.TestOutputHelper?.WriteLine($"{key}: {drawn} rows drawn of {rowsOnScreen} on screen, {(GC.GetAllocatedBytesForCurrentThread() - bytes) / 1024} KB on the UI thread");
            return drawn;
        }

        Drawn("every row drawn again", () => editor.ShowWhitespaces = editor.ShowWhitespaces);

        long grounds = editor.GroundsDrawn;
        long above = editor.RowsAboveDrawn;
        long typed = Drawn("a letter typed", () => rig.Window.KeyTextInput("x"));
        Assert.True(typed == 1, $"A letter typed in a line drew {typed} rows: rows it did not change were drawn again");
        Assert.True(editor.RowsAboveDrawn == above, $"A letter typed in a line drew {editor.RowsAboveDrawn - above} rows above lines it did not change again");
        Assert.True(editor.GroundsDrawn == grounds,
            "A letter typed in a line drew the editor's ground again, which has the compositor draw every row on screen again, where one changed");
        long down = Drawn("Down", () => Ui.Press(rig.Window, "down"));
        Assert.True(down == 2, $"Down drew {down} rows, where only the line the caret left and the one it entered changed");
        Assert.True(editor.RowsAboveDrawn == above, $"Down drew {editor.RowsAboveDrawn - above} rows above lines again, where none changed");
        long selected = Drawn("Shift+Down", () => Ui.Press(rig.Window, "shift down"));
        Assert.True(selected == 2, $"Shift+Down drew {selected} rows, where only the line it selected and the one the caret entered changed");
        long unselected = Drawn("Escape", () => Ui.Press(rig.Window, "escape"));
        Assert.True(unselected == 2, $"Escape drew {unselected} rows, where only the two lines the selection left changed");
        long deleted = Drawn("Backspace", () => Ui.Press(rig.Window, "BACK_SPACE"));
        Assert.True(deleted == 1, $"Backspace in a line drew {deleted} rows: rows it did not change were drawn again");
        Assert.True(editor.GroundsDrawn == grounds,
            $"Keys that left the line count drew the editor's ground again {editor.GroundsDrawn - grounds} times, each having the compositor draw every row on screen again");
        int line = editor.CaretPosition.Line;
        long split = Drawn("Enter", () => Ui.Press(rig.Window, "enter"));
        // The line split and those below it, each numbered one more; none above it.
        int below = editor.LinesShown.Last - line + 1;
        Assert.True(split <= below, $"Enter on line {line + 1} drew {split} rows, where the {below} from it down changed: the lines above it were drawn again");
        byte[] typedInto = Pixels(rig, editor);
        editor.ShowWhitespaces = editor.ShowWhitespaces;
        Ui.Settle();
        byte[] fresh = Pixels(rig, editor);
        int differs = typedInto.AsSpan().CommonPrefixLength(fresh);
        Assert.True(differs == typedInto.Length,
            $"After the keys the view differs from its rows drawn afresh at {differs / 4 % PixelWidth(rig, editor)}, {differs / 4 / PixelWidth(rig, editor)} (pixels): a row kept through a key shows what it showed before");
    }

    /// <summary>Under relative line numbers each line's first row shows how far the line stands from the caret's, a closed
    /// fold counting as one line and a wrapped line as one, and the caret's line its own number, as Vim's number and
    /// relativenumber draw them. A move to another line draws again the rows whose number changed, every line's first on
    /// screen and none of a wrapped line's others, lays out no line's text (only a number it had not drawn) and draws no
    /// ground, its pixels what rows drawn afresh show; a move along the line draws the caret's row alone.</summary>
    private void Relative_line_numbers_count_from_the_caret_and_a_move_draws_again_only_the_numbers_it_changed_laying_out_no_line()
    {
        EditorRig rig = Steady(string.Join('\n', Enumerable.Range(0, 200).Select(Line)));
        CodeEditor editor = rig.Editor;
        TextSnapshot text = rig.Document.Snapshot;
        editor.SoftWrap = true;
        // Lines 16 to 18 hidden in line 15's fold.
        editor.SetFoldRegions([new FoldRegion(text.GetLine(14).End, text.GetLine(17).End, "{...}", Folded: true)]);
        editor.LineNumbers = LineNumbering.Relative;
        editor.Selections = SelectionSet.Single(text.GetLineStart(12) + 8);
        Ui.Settle();

        void Numbered(string where, params (int Line, int Shown)[] expected)
        {
            string[] wrong = [.. expected.Where(e => editor.NumberShown(e.Line) != e.Shown).Select(e => $"line {e.Line + 1} shows {editor.NumberShown(e.Line)}, not {e.Shown}")];
            Assert.True(wrong.Length == 0, $"With the caret {where}, relative numbering counts otherwise than Vim's j and k: {string.Join("; ", wrong)}");
        }

        Numbered("on line 13", (12, 13), (11, 1), (0, 12), (13, 1), (14, 2), (18, 3), (19, 4), (20, 5));
        Assert.True(text.GetLine(19).Length > 100, "The text's line 20 is no longer one that wraps, so the step shows nothing of wrapped lines");
        List<(int First, int Last)> shown = [];
        editor.AddLinesShown(0, shown);
        int linesOnScreen = shown.Sum(run => run.Last - run.First + 1);
        long drawn = editor.RowsDrawn;
        long formatted = editor.CharactersFormatted;
        long grounds = editor.GroundsDrawn;
        Ui.Press(rig.Window, "down");
        Ui.Settle();
        Numbered("moved down to line 14", (13, 14), (12, 1), (0, 13), (14, 1), (18, 2), (19, 3));
        Assert.True(editor.RowsDrawn - drawn == linesOnScreen,
            $"Down drew {editor.RowsDrawn - drawn} rows, where the {linesOnScreen} lines on screen each show a new number on their first row alone");
        Assert.True(editor.CharactersFormatted - formatted <= 6,
            $"Down formatted {editor.CharactersFormatted - formatted} characters, where at most the numbers of the two lines it left and entered are new: it laid out a line's text again");
        Assert.True(editor.GroundsDrawn == grounds, "Down under relative numbers drew the editor's ground again, which has the compositor draw every row again");
        drawn = editor.RowsDrawn;
        Ui.Press(rig.Window, "right");
        Ui.Settle();
        Assert.True(editor.RowsDrawn - drawn == 1, $"Right along the caret's line drew {editor.RowsDrawn - drawn} rows, where only the caret's own row changed and no number");
        byte[] moved = Pixels(rig, editor);
        editor.ShowWhitespaces = editor.ShowWhitespaces;
        Ui.Settle();
        byte[] fresh = Pixels(rig, editor);
        int differs = moved.AsSpan().CommonPrefixLength(fresh);
        Assert.True(differs == moved.Length,
            $"After the moves the view differs from its rows drawn afresh at {differs / 4 % PixelWidth(rig, editor)}, {differs / 4 / PixelWidth(rig, editor)} (pixels): a row kept through a move shows the number it showed before");
    }

    /// <summary>The most rows of an editor a frame drew again since <see cref="Most"/> was set: those whose middle the
    /// frame's clip reaches. A visual over the whole window, which the compositor draws in every frame, clipped to what it
    /// changed.</summary>
    private sealed class RowsRedrawn(Rect[] middles) : CompositionCustomVisualHandler
    {
        public int Most { get; set; }

        public override void OnRender(ImmediateDrawingContext drawingContext)
        {
            int drawn = middles.Count(RenderClipIntersectes);
            Most = Math.Max(Most, drawn);
        }

        /// <summary>Laid over a window, reading the rows of its editor showing lines <paramref name="first"/> to
        /// <paramref name="last"/>, once the frame drawing it is drawn.</summary>
        public static RowsRedrawn Over(TopLevel window, CodeEditor editor, int first, int last)
        {
            TextSnapshot text = editor.Document.Snapshot;
            Point origin = editor.TranslatePoint(default, window)!.Value;
            Rect[] middles = [.. Enumerable.Range(first, last - first + 1).Select(line => editor.PointOf(text.GetLineStart(line)).Y + (editor.LineHeight / 2))
                .Where(middle => middle > 0 && middle < editor.Bounds.Height)
                .Select(middle => new Rect(origin.X, origin.Y + middle - 0.5, editor.Bounds.Width, 1))];
            RowsRedrawn rows = new(middles);
            CompositionCustomVisual visual = ElementComposition.GetElementVisual(window)!.Compositor.CreateCustomVisual(rows);
            visual.Size = new Vector(window.Bounds.Width, window.Bounds.Height);
            ElementComposition.SetElementChildVisual(window, visual);
            Ui.Settle();
            return rows;
        }
    }

    private void Rows_where_lines_were_deleted_or_put_back_show_what_an_editor_opened_on_the_text_shows()
    {
        // A file shorter than the view, as a new console project's Program.cs is.
        EditorRig small = Steady(string.Join('\n', SmallFile));
        int LineStart(EditorRig rig, int line) => rig.Document.Snapshot.GetLineStart(line);
        List<Seen> seen = [];
        small.PlaceCaret(LineStart(small, 5));
        small.Press("BACK_SPACE");
        See(seen, small, "Backspace at the start of line 6");
        small.PlaceCaret(LineStart(small, 2));
        small.Press("shift DOWN");
        small.Press("shift DOWN");
        small.Press("shift DOWN");
        small.Press("DELETE");
        See(seen, small, "Lines 3 to 5 selected and deleted");
        small.PlaceCaret(LineStart(small, 3) + 2);
        small.Press("meta X");
        See(seen, small, "Line 4 cut");
        small.Press("meta Z");
        See(seen, small, "The cut undone");
        small.Press("meta A");
        small.Press("DELETE");
        See(seen, small, "Every line selected and deleted");
        small.Press("meta Z");
        See(seen, small, "Every line put back");

        // A file longer than the view, seen at its end, where no row comes into view in place of those deleted.
        EditorRig large = Steady(string.Join('\n', Enumerable.Range(1, 120).Select(i => string.Create(CultureInfo.InvariantCulture, $"Console.WriteLine(\"line {i}\");"))));
        large.Editor.ScrollToEnd();
        large.PlaceCaret(LineStart(large, 115));
        large.Press("shift DOWN");
        large.Press("shift DOWN");
        large.Press("DELETE");
        See(seen, large, "Lines 116 and 117 of 120 selected and deleted at the file's end");
        large.Press("BACK_SPACE");
        See(seen, large, "Backspace at the start of line 116 at the file's end");

        foreach (Seen one in seen)
        {
            AssertDrawnAsAfresh(one);
        }
    }

    private void Rows_where_lines_were_pasted_and_worked_on_show_what_an_editor_opened_on_the_text_shows()
    {
        EditorRig rig = Steady(string.Join('\n', SmallFile));
        int LineStart(int line) => rig.Document.Snapshot.GetLineStart(line);
        List<Seen> seen = [];
        rig.PlaceCaret(LineStart(1));
        rig.Press("shift DOWN");
        rig.Press("shift DOWN");
        rig.Press("shift DOWN");
        rig.Press("meta C");
        rig.PlaceCaret(LineStart(7));
        rig.Press("meta V");
        See(seen, rig, "Lines 2 to 4 copied and pasted at line 8");
        rig.PlaceCaret(LineStart(7) + 3);
        rig.Type("x");
        See(seen, rig, "A letter typed into the first pasted line");
        rig.PlaceCaret(LineStart(9));
        rig.Press("BACK_SPACE");
        See(seen, rig, "Backspace at the start of the third pasted line");
        rig.PlaceCaret(rig.Document.Snapshot.GetLine(7).End);
        rig.Press("DELETE");
        See(seen, rig, "Delete at the end of the first pasted line");
        Ui.Await(rig.Window.Clipboard!.SetTextAsync("\tint a = 1;\r\n\tint b = 2;"), "two lines with Windows line breaks and tab indents on the clipboard");
        rig.PlaceCaret(LineStart(1));
        rig.Press("shift DOWN");
        rig.Press("shift DOWN");
        rig.Press("shift DOWN");
        rig.Press("shift DOWN");
        rig.Press("meta V");
        See(seen, rig, "Two lines with Windows line breaks and tab indents pasted over lines 2 to 5");
        rig.Press("meta Z");
        See(seen, rig, "That paste undone");
        foreach (Seen one in seen)
        {
            AssertDrawnAsAfresh(one);
        }
    }

    private void A_line_typed_into_after_rows_scrolled_away_shows_what_was_typed()
    {
        EditorRig rig = Steady(string.Join('\n', SmallFile));
        // A row scrolled out of view above and none come into view below, as a scroll in a short file leaves it.
        rig.Editor.ScrollTo(new Vector(0, rig.Editor.LineHeight));
        Ui.Settle();
        rig.PlaceCaret(rig.Document.Snapshot.GetLineStart(4) + 2);
        Ui.Settle();
        rig.Type("x");
        List<Seen> seen = [];
        See(seen, rig, "A letter typed on line 5 with line 1 scrolled out of view");
        rig.Press("BACK_SPACE");
        See(seen, rig, "The letter deleted again");
        foreach (Seen one in seen)
        {
            AssertDrawnAsAfresh(one);
        }
    }

    private static readonly string[] SmallFile =
    [
        "// A new console program", "Console.WriteLine(\"Hello, World!\");", "", "int x = 1;", "int y = 2;", "Console.WriteLine(x + y);", "",
        "var z = x * y;", "Console.WriteLine(z);", "", "Console.WriteLine(\"Done\");", "return;",
    ];

    /// <summary>What an editor showed after a step: its pixels, and the text, selections and scroll it showed them for.</summary>
    private sealed record Seen(string What, byte[] Drawn, string Text, SelectionSet Selections, Vector Scroll);

    private static void See(List<Seen> seen, EditorRig rig, string what)
    {
        Ui.Settle();
        seen.Add(new Seen(what, Pixels(rig, rig.Editor), rig.Text, rig.Editor.Selections, rig.Editor.ScrollOffset));
    }

    /// <summary>Holds what an editor showed after a step to what a new editor opened on the same text, selections and scroll
    /// shows, set up <paramref name="like"/> it, its rows each drawn once. The new editor takes the keys, so it is made only
    /// once every step is seen.</summary>
    private static void AssertDrawnAsAfresh(Seen seen, Action<CodeEditor>? like = null)
    {
        EditorRig fresh = Steady(seen.Text);
        try
        {
            like?.Invoke(fresh.Editor);
            fresh.Editor.Selections = seen.Selections;
            fresh.Editor.ScrollTo(seen.Scroll);
            Ui.Settle();
            byte[] drawn = Pixels(fresh, fresh.Editor);
            int differs = seen.Drawn.AsSpan().CommonPrefixLength(drawn);
            Assert.True(differs == seen.Drawn.Length && drawn.Length == seen.Drawn.Length,
                $"{seen.What}: the view differs from an editor opened on the same text at {differs / 4 % PixelWidth(fresh, fresh.Editor)}, "
                + $"{differs / 4 / PixelWidth(fresh, fresh.Editor)} (pixels): a row the edit took away still shows what it showed before, over or under the row now there");
        }
        finally
        {
            fresh.Window.Close();
        }
    }

    /// <summary>An editor alone in a window on <paramref name="text"/>, its caret standing still: a view compared pixel for
    /// pixel with itself drawn again, or with another editor, would otherwise differ by the caret's blink between the two.</summary>
    private static EditorRig Steady(string text)
    {
        EditorRig rig = new(text);
        rig.Editor.CaretBlink = CaretBlink.Steady;
        Ui.Settle();
        return rig;
    }

    private static string Line(int i) => (i % 10) switch
    {
        9 => "        // " + string.Concat(Enumerable.Repeat("a note long enough to wrap at the window's edge, ", 3)),
        _ => string.Create(CultureInfo.InvariantCulture, $"        int unused{i} = Of(3, {i}) + total;\t// {i}"),
    };

    /// <summary>The width, in pixels, of the editor's part compared: its gutter and text, short of the scroll bar.</summary>
    private static int PixelWidth(EditorRig rig, CodeEditor editor) => PixelSize.FromSize(new Size(editor.Bounds.Width - 40, 1), rig.Window.RenderScaling).Width;

    /// <summary>The editor's gutter and text as the compositor last drew them, short of the scroll bar and its stripe.</summary>
    private static byte[] Pixels(EditorRig rig, CodeEditor editor) => Pixels(rig.Window, editor);

    private static byte[] Pixels(Window window, CodeEditor editor)
    {
        using Avalonia.Media.Imaging.WriteableBitmap frame = window.CaptureRenderedFrame()
            ?? throw new InvalidOperationException("The window has drawn no frame.");
        Point from = editor.TranslatePoint(new Point(0, 0), window)!.Value;
        PixelRect area = new(PixelPoint.FromPoint(from, window.RenderScaling),
            PixelSize.FromSize(new Size(editor.Bounds.Width - 40, editor.Bounds.Height), window.RenderScaling));
        byte[] bytes = new byte[area.Width * area.Height * 4];
        System.Runtime.InteropServices.GCHandle pinned = System.Runtime.InteropServices.GCHandle.Alloc(bytes, System.Runtime.InteropServices.GCHandleType.Pinned);
        try
        {
            frame.CopyPixels(area, pinned.AddrOfPinnedObject(), bytes.Length, area.Width * 4);
        }
        finally
        {
            pinned.Free();
        }
        return bytes;
    }
}
