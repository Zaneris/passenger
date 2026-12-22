using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>The error stripe on the editor's scrollbar, its problems set as the language server sets them: what a mark
/// says under the pointer, how it is drawn, and that keeping the marks costs a change, not a frame.</summary>
[SameOnEverySystem]
public sealed class ErrorStripeTests
{
    private const string Unused = "CS0219: The variable is assigned but its value is never used";

    /// <summary>The error stripe on the scrollbar: its thumb drags over the marks, its track pages, a click on a mark
    /// goes to its line in the middle of the view; and thousands of marks are worked out once and drawn at what forty
    /// cost.</summary>
    [AvaloniaFact]
    public void The_error_stripe_goes_to_a_marks_line_and_keeping_thousands_of_marks_costs_a_change_not_a_frame()
    {
        Flow.Step("the scrollbar's thumb drags from over the marks, its track pages beside a change, and a click on a mark goes to its line", The_scrollbars_thumb_drags_from_over_the_marks_its_track_pages_beside_a_change_and_a_click_on_a_mark_goes_to_its_line);
        Flow.Step("a use's mark lies where the thumb's middle is with its line in the middle of the view, wrapped and folded too", A_uses_mark_lies_where_the_thumbs_middle_is_with_its_line_in_the_middle_of_the_view_wrapped_and_folded_too);
        Flow.Step("the thumb and a mark take the view's new height as a tool window opens under the editor", The_thumb_and_a_mark_take_the_views_new_height_as_a_tool_window_opens_under_the_editor);
        Flow.Step("a mark stands on its line's row as rows above lines go to as many other lines", A_mark_stands_on_its_lines_row_as_rows_above_lines_go_to_as_many_other_lines);
        Flow.Step("hovering the stripe of a file with thousands of warnings works its marks out once, and again only after a change", Hovering_the_stripe_of_a_file_with_thousands_of_warnings_works_its_marks_out_once_and_again_only_after_a_change);
        Flow.Step("a frame over four thousand decorated lines costs what it does over forty", A_frame_over_four_thousand_decorated_lines_costs_what_it_does_over_forty);
        Flow.Step("the sideways scrollbar shows only while a line is wider than the view", The_sideways_scrollbar_shows_only_while_a_line_is_wider_than_the_view);
    }

    /// <summary>The sideways scrollbar shows only while a line is wider than the view: none over an empty text laid out
    /// narrower than its margin and then given its room (as a pane opening first lays out what it holds), one once a line
    /// typed runs past the view's edge, none once that line wraps.</summary>
    private void The_sideways_scrollbar_shows_only_while_a_line_is_wider_than_the_view()
    {
        EditorRig rig = new(string.Empty);
        ScrollBar Sideways() => rig.Editor.GetVisualDescendants().OfType<ScrollBar>().Single(b => b.Orientation == Orientation.Horizontal);
        double room = rig.Window.Width;
        rig.Window.Width = 4;
        Ui.Settle();
        // Laid out again as narrow, its bars set from that width, before its room comes.
        rig.Editor.InvalidateArrange();
        Ui.Settle();
        Assert.True(Sideways().IsVisible, "An empty editor narrower than its own margin shows no sideways scrollbar to reach the caret's place");
        rig.Window.Width = room;
        Ui.Settle();
        Assert.False(Sideways().IsVisible, "An empty editor laid out narrow, then given its room, keeps a sideways scrollbar with nothing to scroll: its bars were set from the size it had before that layout");
        rig.Type(string.Concat(Enumerable.Repeat("words ", 40)));
        Assert.True(Sideways().IsVisible, "A line typed past the view's edge shows no sideways scrollbar to reach its end");
        rig.Editor.SoftWrap = true;
        Ui.Settle();
        Assert.False(Sideways().IsVisible, "A line soft-wrapped to the view keeps a sideways scrollbar with nothing left to scroll");
        rig.Window.Close();
    }

    private void Hovering_the_stripe_of_a_file_with_thousands_of_warnings_works_its_marks_out_once_and_again_only_after_a_change()
    {
        const int Lines = 4000;
        EditorRig rig = new(string.Concat(Enumerable.Range(0, Lines).Select(i => $"        int value{i} = {i};\n")));
        CodeEditor editor = rig.Editor;
        TextSnapshot text = rig.Document.Snapshot;
        int built = editor.StripeMarksBuilt;
        editor.SetMarkers([.. Enumerable.Range(0, Lines).Select(i => new Marker(new TextRange(text.GetLineStart(i) + 12, 5), MarkerKind.Warning, Unused))]);
        Ui.Settle();
        Assert.Equal((0, Lines), editor.ProblemCount);
        List<CodeEditor.StripeMark> warnings = [.. editor.StripeMarks.Where(m => m.Kind == StripeMarkKind.Warning)];
        Assert.Equal(Lines, warnings.Count);

        Point middle = editor.TranslatePoint(editor.StripePoint(warnings[Lines / 2]), rig.Window)!.Value;
        Color colour = Ui.Pixel(rig.Window, middle);
        Assert.True(colour.R > 180 && colour.G is > 120 and < 200 && colour.B < 110, $"The warnings' marks are {colour}, not the warning colour");

        // Up the stripe, since its tooltip opens below the pointer.
        for (int i = Lines - 100; i > 0; i -= 100)
        {
            Point at = editor.TranslatePoint(editor.StripePoint(warnings[i]), rig.Window)!.Value;
            rig.Window.MouseMove(at);
            Ui.Settle();
            Assert.Equal(Unused, ToolTip.GetTip((Control)rig.Window.InputHitTest(at)!));
            editor.InvalidateVisual();
            Ui.Settle();
        }

        editor.Focus();
        for (int i = 0; i < 5; i++)
        {
            rig.Press("DOWN");
        }
        Assert.Equal(5, Assert.Single(editor.StripeMarks, m => m.Kind == StripeMarkKind.Caret).Row);
        Assert.True(editor.StripeMarksBuilt == built + 1,
            $"The stripe's marks were worked out {editor.StripeMarksBuilt - built} times for one set of warnings: every frame and pointer move pays for thousands of them");

        // A key that leaves every line where it was leaves every mark where it was; a line put in works them out once more.
        rig.Type("x");
        Assert.True(editor.StripeMarksBuilt == built + 1,
            $"The stripe's marks were worked out {editor.StripeMarksBuilt - built - 1} times after a key that moved no line, which left each where it was");
        rig.Press("ENTER");
        for (int i = 0; i < 10; i++)
        {
            rig.Window.MouseMove(middle + new Vector(0, i));
            Ui.Settle();
        }
        Assert.Equal(Lines, editor.StripeMarks.Count(m => m.Kind == StripeMarkKind.Warning));
        Assert.True(editor.StripeMarksBuilt == built + 2,
            $"The stripe's marks were worked out {editor.StripeMarksBuilt - built - 1} times after a line was put in, not once");
    }

    /// <summary>A frame over a file with a warning, an annotation, a change bar and a bookmark on each of 4,000 lines
    /// allocates on the UI thread under twice what it does over 40: what is drawn on the text is read for the lines on
    /// screen.</summary>
    private void A_frame_over_four_thousand_decorated_lines_costs_what_it_does_over_forty()
    {
        long few = BytesPerFrame(40);
        long many = BytesPerFrame(4000);
        TestContext.Current.TestOutputHelper?.WriteLine($"A frame allocated {few:N0} bytes over 40 decorated lines, {many:N0} over 4,000.");
        Assert.True(many < few * 2,
            $"A frame over 4,000 decorated lines allocated {many / 1024:N0} KB on the UI thread, over 40 {few / 1024:N0} KB: what it draws was read from every line's decorations");
    }

    /// <summary>What a blink of the caret in the middle of a file of decorated lines allocates on the UI thread.</summary>
    private static long BytesPerFrame(int lines)
    {
        EditorRig rig = new(string.Concat(Enumerable.Range(0, lines).Select(i => $"        int value{i} = {i};\n")));
        CodeEditor editor = rig.Editor;
        TextSnapshot text = rig.Document.Snapshot;
        editor.SetMarkers([.. Enumerable.Range(0, lines).Select(i => new Marker(new TextRange(text.GetLineStart(i) + 12, 5), MarkerKind.Warning, Unused))]);
        editor.SetLineAnnotations([.. Enumerable.Range(0, lines).Select(i => new LineAnnotation(i, "value = 1", LineAnnotationLook.Muted))]);
        editor.SetChangeMarks([.. Enumerable.Range(0, lines).Select(i => new ChangeMark(i, 1, i % 2 == 0 ? ChangeMarkKind.Added : ChangeMarkKind.Modified))]);
        editor.SetBookmarks([.. Enumerable.Range(0, lines)]);
        editor.Focus();
        editor.GoTo(new TextPosition(lines / 2, 0));
        return Ui.BlinkBytes(editor);
    }

    /// <summary>A warning on each line on screen and a change down the whole file, as Git marks a new one: a click on the
    /// thumb over a warning goes to it, a drag from there drags the thumb, the track beside the change pages, and a
    /// warning's tick and the change's strip off the thumb take the caret to their lines.</summary>
    private void The_scrollbars_thumb_drags_from_over_the_marks_its_track_pages_beside_a_change_and_a_click_on_a_mark_goes_to_its_line()
    {
        const int Lines = 400;
        EditorRig rig = new(string.Concat(Enumerable.Range(0, Lines).Select(i => $"        int value{i} = {i};\n")));
        CodeEditor editor = rig.Editor;
        TextSnapshot text = rig.Document.Snapshot;
        editor.SetMarkers([.. Enumerable.Range(0, 30).Select(i => new Marker(new TextRange(text.GetLineStart(i) + 12, 5), MarkerKind.Warning, Unused))]);
        editor.SetChangeMarks([new ChangeMark(0, Lines, ChangeMarkKind.Added)]);
        Ui.Settle();
        Thumb thumb = ThumbOf(editor);
        Point grip = Centre(thumb, editor);
        Assert.Contains(editor.StripeMarks, m => m.Kind == StripeMarkKind.Warning && Math.Abs(editor.StripePoint(m).Y - grip.Y) <= 2);
        Ui.Click(editor, grip);
        int line = editor.CaretPosition.Line;
        Assert.True(line < 30 && editor.Selections.Primary.Caret == text.GetLineStart(line) + 12,
            $"A click on the thumb over the warnings left the caret at {editor.CaretPosition}, not at a warning");

        CheckBarTakesItsPresses(editor);

        // The last warning, drawn over its neighbours' ticks.
        Ui.Click(editor, editor.StripePoint(editor.StripeMarks.Last(m => m.Kind == StripeMarkKind.Warning)));
        Assert.True(editor.Selections.Primary.Caret == text.GetLineStart(29) + 12,
            $"A click on line 30's warning on the stripe left the caret on line {editor.CaretPosition.Line + 1}, not at the warning");
        editor.GoTo(new TextPosition(Lines - 1, 0));
        Ui.Settle();
        Ui.Click(editor, editor.StripePoint(Assert.Single(editor.StripeMarks, m => m.Kind == StripeMarkKind.Change)));
        Assert.True(editor.CaretPosition.Line == 0, $"A click on the change's strip left the caret on line {editor.CaretPosition.Line + 1}, not at the change's first line");
    }

    /// <summary>Holds an editor's scrollbar to taking its own presses under the stripe's marks: its thumb, pressed at its
    /// middle, drags the text down 100 px of track, a drag from beside it chooses no text, and the track below it, pressed
    /// at its middle beside a change's strip, pages it down, the caret staying where it was through all three.</summary>
    internal static void CheckBarTakesItsPresses(CodeEditor editor)
    {
        TopLevel window = TopLevel.GetTopLevel(editor)!;
        Thumb thumb = ThumbOf(editor);
        int caret = editor.Selections.Primary.Caret;
        double scrolled = editor.ScrollOffset.Y;
        Point grip = Centre(thumb, window);
        Ui.Drag(window, grip, grip + new Point(0, 100));
        double moved = Centre(thumb, window).Y - grip.Y;
        Assert.True(Math.Abs(moved - 100) <= 2,
            $"The thumb dragged 100 px down from over the stripe's marks moved {moved:0} px: the press on it was taken by a mark under it");
        Assert.True(editor.ScrollOffset.Y > scrolled, "Dragging the thumb from over the stripe's marks left the text where it was");
        Assert.True(editor.Selections.Primary.Caret == caret, $"Dragging the thumb took the caret to line {editor.CaretPosition.Line + 1}, a mark's under the thumb");

        ScrollBar bar = thumb.FindAncestorOfType<ScrollBar>()!;
        Point beside = new(Bounds(bar, window).Right - 1.5, Centre(thumb, window).Y);
        Ui.Drag(window, beside, beside + new Point(-300, 60));
        Assert.True(editor.Selections.Primary.Caret == caret && editor.Selections.Primary.IsEmpty,
            $"A drag from the bar beside its thumb chose {editor.Selections.Primary.Length} characters of the text under the bar, to line {editor.CaretPosition.Line + 1}");

        RepeatButton below = bar.GetVisualDescendants().OfType<RepeatButton>().Single(b => b.Name == "PART_PageDownButton");
        scrolled = editor.ScrollOffset.Y;
        Ui.Click(below, new Point(below.Bounds.Width / 2, 20));
        double paged = editor.ScrollOffset.Y - scrolled;
        Assert.True(paged > editor.Bounds.Height / 2, $"A click on the track below the thumb, beside a change's strip, scrolled {paged:0} px, not a page");
        Assert.True(editor.Selections.Primary.Caret == caret, $"A click on the track took the caret to line {editor.CaretPosition.Line + 1}, a mark's beside it");
    }

    /// <summary>Each use's mark lies where the thumb's middle is when its line stands in the middle of the view, so a line on
    /// screen has its mark on the thumb where the line is in the view: in a file a few screens long, in one of thousands of
    /// lines (the thumb at its least length), and with lines wrapped and a fold shut above the uses.</summary>
    private void A_uses_mark_lies_where_the_thumbs_middle_is_with_its_line_in_the_middle_of_the_view_wrapped_and_folded_too()
    {
        foreach ((int lines, bool bent) in (ReadOnlySpan<(int, bool)>)[(60, false), (5000, false), (120, true)])
        {
            string words = string.Concat(Enumerable.Repeat("words ", 40));
            EditorRig rig = new(string.Concat(Enumerable.Range(0, lines).Select(i => i % 9 == 4
                ? $"        total += value{i};{(bent && i % 2 == 0 ? " // " + words : string.Empty)}\n"
                : $"        int value{i} = {i};{(bent && i % 3 == 0 ? " // " + words : string.Empty)}\n")));
            CodeEditor editor = rig.Editor;
            TextSnapshot text = rig.Document.Snapshot;
            if (bent)
            {
                editor.SoftWrap = true;
                editor.SetFoldRegions([new FoldRegion(text.GetLine(1).End, text.GetLine(12).End, "...", Folded: true)]);
            }
            string all = text.ToString();
            editor.SetUsageHighlights([.. Enumerable.Range(0, all.Length - 5).Where(at => string.CompareOrdinal(all, at, "total", 0, 5) == 0)
                .Select(at => new UsageHighlight(new TextRange(at, 5), IsWrite: true))]);
            Ui.Settle();
            ScrollBar bar = editor.GetVisualDescendants().OfType<ScrollBar>().First(b => b.Orientation == Orientation.Vertical);
            List<CodeEditor.StripeMark> marks = [.. editor.StripeMarks.Where(m => m.Kind == StripeMarkKind.WriteUsage)];
            Assert.Equal(editor.UsageHighlights.Count, marks.Count);
            int held = 0;
            foreach (CodeEditor.StripeMark mark in marks.Where((_, i) => i % Math.Max(1, marks.Count / 12) == 0))
            {
                double middle = ((mark.Row + 0.5) * editor.LineHeight) - (bar.ViewportSize / 2);
                if (middle < 0 || middle > bar.Maximum)
                {
                    continue;
                }
                editor.ScrollTo(new Vector(0, middle));
                Ui.Settle();
                int use = editor.UsageHighlights[mark.Item].Range.Start;
                double line = editor.PointOf(use).Y + (editor.LineHeight / 2);
                Assert.True(Math.Abs(line - (bar.ViewportSize / 2)) < 1,
                    $"In {lines} lines{(bent ? ", wrapped and folded," : string.Empty)} the use on line {text.GetLineFromOffset(use) + 1} stood {line:0.#} px down the view with its mark's row in its middle, {bar.ViewportSize / 2:0.#}: the mark is of another row");
                double thumb = Centre(ThumbOf(editor), editor).Y;
                double drawn = editor.StripePoint(mark).Y;
                Assert.True(Math.Abs(drawn - thumb) <= 2,
                    $"In {lines} lines{(bent ? ", wrapped and folded," : string.Empty)} the use on line {text.GetLineFromOffset(use) + 1}, in the middle of the view, has its mark {drawn:0.#} px down the stripe, where the thumb's middle is {thumb:0.#}: the mark is off its line's place");
                held++;
            }
            Assert.True(held >= 3, $"Only {held} of {lines} lines' uses could stand in the middle of the view");
            rig.Window.Close();
        }
    }

    /// <summary>An editor made shorter, as a tool window opening under it makes it, and taller again has its thumb as long as
    /// its view is of the text and each mark on the thumb's scale at once, where both stood as in the view before until the
    /// next scroll laid them again.</summary>
    private void The_thumb_and_a_mark_take_the_views_new_height_as_a_tool_window_opens_under_the_editor()
    {
        EditorRig rig = new(string.Concat(Enumerable.Range(0, 60).Select(i => $"        int value{i} = {i};\n")));
        CodeEditor editor = rig.Editor;
        editor.SetMarkers([new Marker(new TextRange(rig.Document.Snapshot.GetLineStart(8) + 12, 5), MarkerKind.Warning, Unused)]);
        Ui.Settle();
        double tall = rig.Window.Height;
        foreach (double height in (double[])[tall * 0.6, tall])
        {
            rig.Window.Height = height;
            Ui.Settle();
            (double thumb, double mark) = Placed();
            // A scroll there and back lays the thumb out again whatever changed.
            editor.ScrollTo(new Vector(0, 5 * editor.LineHeight));
            Ui.Settle();
            editor.ScrollTo(default);
            Ui.Settle();
            (double thumbAgain, double markAgain) = Placed();
            Assert.True(Math.Abs(thumb - thumbAgain) < 0.5 && Math.Abs(mark - markAgain) < 0.5,
                $"In an editor made {height:0} px tall the thumb was {thumb:0.#} px long and the warning's mark {mark:0.#} px down, and {thumbAgain:0.#} and {markAgain:0.#} px once scrolled there and back: they stood as in the view before");
        }
        rig.Window.Close();

        (double Thumb, double Mark) Placed() =>
            (ThumbOf(editor).Bounds.Height, editor.StripePoint(Assert.Single(editor.StripeMarks, m => m.Kind == StripeMarkKind.Warning)).Y);
    }

    /// <summary>A mark goes with its line where rows above lines (the signposts' words) are set above as many other lines, as
    /// a server started again counts them: every line between the two is on another row, though the rows are as many.</summary>
    private void A_mark_stands_on_its_lines_row_as_rows_above_lines_go_to_as_many_other_lines()
    {
        EditorRig rig = new(string.Concat(Enumerable.Range(0, 60).Select(i => $"        int value{i} = {i};\n")));
        CodeEditor editor = rig.Editor;
        TextSnapshot text = rig.Document.Snapshot;
        editor.SetMarkers([new Marker(new TextRange(text.GetLineStart(30) + 12, 5), MarkerKind.Warning, Unused)]);
        foreach (int first in (int[])[2, 40, 4])
        {
            editor.SetRowsAbove([.. Enumerable.Range(first, 8).Select(line => new RowAbove(text.GetLineStart(line) + 8, [new RowAboveWord("1 usage")]))]);
            Ui.Settle();
            int row = (int)Math.Round((editor.PointOf(text.GetLineStart(30)).Y + editor.ScrollOffset.Y) / editor.LineHeight);
            CodeEditor.StripeMark warning = Assert.Single(editor.StripeMarks, m => m.Kind == StripeMarkKind.Warning);
            Assert.True(warning.Row == row,
                $"With the 8 rows above lines from line {first + 1} on, line 31 is on row {row} and its warning's mark on row {warning.Row}: the mark stands where the rows above lines were before");
            Color drawn = Ui.Pixel(rig.Window, editor.TranslatePoint(editor.StripePoint(warning), rig.Window)!.Value);
            Assert.True(drawn.R > 180 && drawn.G is > 120 and < 200 && drawn.B < 110, $"The warning's mark is not drawn at its row's place on the stripe with the rows above lines from line {first + 1} on, which is {drawn}");
        }
        rig.Window.Close();
    }

    private static Thumb ThumbOf(CodeEditor editor) =>
        editor.GetVisualDescendants().OfType<ScrollBar>().First(b => b.Orientation == Orientation.Vertical).GetVisualDescendants().OfType<Thumb>().First();

    private static Point Centre(Control control, Visual within) => Bounds(control, within).Center;

    private static Rect Bounds(Control control, Visual within) =>
        new(control.TranslatePoint(default, within) ?? throw new Xunit.Sdk.XunitException($"{control.GetType().Name} is not laid out"), control.Bounds.Size);

    private static Color Warning(ThemeVariant theme) =>
        Application.Current!.TryFindResource(TokenKeys.Editor_Warning, theme, out object? brush) && brush is ISolidColorBrush solid
            ? solid.Color
            : throw new InvalidOperationException($"The {theme} theme has no warning colour");
}
