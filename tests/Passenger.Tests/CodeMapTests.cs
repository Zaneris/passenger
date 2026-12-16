using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>The code map beside the error stripe: off until asked for, giving way in a narrow editor, showing the lines the
/// editor shows (a closed fold as its one line, a wrapped line as one), a click taking the view to the line under it and a
/// drag scrolling on, its edge dragging its width, and a key in a long file painting again only the line it changed.</summary>
[SameOnEverySystem]
public sealed class CodeMapTests
{
    private const int Lines = 4000;

    [AvaloniaFact]
    public void The_code_map_shows_the_lines_the_editor_shows_jumps_where_it_is_clicked_and_a_key_paints_only_its_line()
    {
        Flow.Step("the map is off until asked for, stands between the text and the scroll bar, and gives way in a narrow editor", The_map_is_off_until_asked_for_stands_beside_the_scroll_bar_and_gives_way_in_a_narrow_editor);
        Flow.Step("a click on the map takes the view to the line under it, and a drag from there scrolls on", A_click_on_the_map_takes_the_view_to_the_line_under_it_and_a_drag_scrolls_on);
        Flow.Step("a closed fold is its one line on the map, and a click past it lands on the line clicked", A_closed_fold_is_its_one_line_and_a_click_past_it_lands_on_the_line_clicked);
        Flow.Step("a line soft wrap breaks is one line on the map, and the slider and a click follow its rows", A_wrapped_line_is_one_line_and_the_slider_and_a_click_follow_its_rows);
        Flow.Step("a tab and a wide character take on the map the columns they take in the editor", A_tab_and_a_wide_character_take_the_columns_they_take_in_the_editor);
        Flow.Step("the map's edge drags its width, told once as the drag ends", The_maps_edge_drags_its_width_told_once_as_the_drag_ends);
        Flow.Step("a key in a long file paints again only the line it changed, a scroll only the lines come into view", A_key_in_a_long_file_paints_only_its_line_and_a_scroll_only_the_lines_come_into_view);
        Flow.Step("End on a long line scrolls the caret out from under the map", End_on_a_long_line_scrolls_the_caret_out_from_under_the_map);
        Flow.Step("the text ends where the map begins", The_text_ends_where_the_map_begins);
        Flow.Step("the blocks ease stronger under the pointer and back, the marks as strong as under the pointer throughout", The_blocks_ease_stronger_under_the_pointer_and_back_the_marks_as_strong_throughout);
    }

    private static EditorRig WithMap(string text)
    {
        EditorRig rig = new(text);
        rig.Editor.ShowCodeMap = true;
        Ui.Settle();
        return rig;
    }

    private static EditorRig LongFile() => WithMap(string.Concat(Enumerable.Range(0, Lines).Select(i => $"        int value{i} = {i};\n")));

    private static Point InWindow(EditorRig rig, Point inEditor) => rig.Editor.TranslatePoint(inEditor, rig.Window)!.Value;

    private static void Click(EditorRig rig, Point inEditor)
    {
        Point at = InWindow(rig, inEditor);
        rig.Window.MouseDown(at, MouseButton.Left);
        rig.Window.MouseUp(at, MouseButton.Left);
        Ui.Settle();
    }

    /// <summary>Clicks the map on a line's row and checks the view went there: the slider stands over that row, the line
    /// under the slider's middle the one clicked.</summary>
    private static void ClickLandsOn(EditorRig rig, int line, string what)
    {
        CodeEditor editor = rig.Editor;
        double y = editor.CodeMapYOf(line) ?? throw new InvalidOperationException($"The map shows no row for line {line} to click");
        Assert.Equal(line, editor.CodeMapLineAt(y));
        Click(rig, new Point(editor.CodeMapArea.Center.X, y));
        Rect slider = editor.CodeMapSlider;
        double now = editor.CodeMapYOf(line) ?? double.NaN;
        Assert.True(now >= slider.Top - 0.5 && now <= slider.Bottom + 0.5,
            $"{what}: a click on line {line}'s row left the slider at {slider.Top:0.#}–{slider.Bottom:0.#}, off the line's row at {now:0.#}");
        int middle = editor.CodeMapLineAt(slider.Center.Y);
        Assert.True(Math.Abs(middle - line) <= 2, $"{what}: a click on line {line} left the view's middle on line {middle}");
    }

    private void The_map_is_off_until_asked_for_stands_beside_the_scroll_bar_and_gives_way_in_a_narrow_editor()
    {
        EditorRig rig = new("class A\n{\n}\n");
        CodeEditor editor = rig.Editor;
        Assert.False(editor.CodeMapShown, "The code map shows before it was asked for: it is off by default");
        editor.ShowCodeMap = true;
        Ui.Settle();
        Assert.True(editor.CodeMapShown, "The code map asked for shows no map");
        Rect map = editor.CodeMapArea;
        Assert.Equal(CodeEditor.DefaultCodeMapWidth, map.Width);
        Assert.True(Math.Abs(map.Right - editor.StripeTrack.X) < 0.5, $"The map ends at {map.Right}, not at the scroll bar's edge, {editor.StripeTrack.X}");
        rig.Window.Width = 300;
        Ui.Settle();
        Assert.False(editor.CodeMapShown, "A narrow editor keeps the code map, leaving the text too little room");
        rig.Window.Width = 900;
        Ui.Settle();
        Assert.True(editor.CodeMapShown, "The code map stays hidden once the editor is wide again");
        rig.Window.Close();
    }

    private void A_click_on_the_map_takes_the_view_to_the_line_under_it_and_a_drag_scrolls_on()
    {
        EditorRig rig = LongFile();
        CodeEditor editor = rig.Editor;
        Rect map = editor.CodeMapArea;
        ClickLandsOn(rig, editor.CodeMapLineAt(map.Bottom - 20), "A long file");
        double clicked = editor.ScrollOffset.Y;
        Point press = InWindow(rig, new Point(map.Center.X, editor.CodeMapSlider.Center.Y));
        rig.Window.MouseDown(press, MouseButton.Left);
        rig.Window.MouseMove(press + new Vector(0, 10), RawInputModifiers.LeftMouseButton);
        Ui.Settle();
        rig.Window.MouseUp(press + new Vector(0, 10), MouseButton.Left);
        Ui.Settle();
        Assert.True(editor.ScrollOffset.Y > clicked, "A drag down the map's slider scrolled nothing");
        rig.Window.Close();
    }

    private void A_closed_fold_is_its_one_line_and_a_click_past_it_lands_on_the_line_clicked()
    {
        EditorRig rig = LongFile();
        CodeEditor editor = rig.Editor;
        TextSnapshot text = rig.Document.Snapshot;
        editor.SetFoldRegions([new FoldRegion(text.GetLine(10).End, text.GetLine(1000).End, "{...}", Folded: true)]);
        Ui.Settle();
        double row = (editor.CodeMapYOf(10) ?? 0) - (editor.CodeMapYOf(9) ?? 0);
        Assert.True(row > 0, "The map shows no rows for the lines before a fold");
        double? past = editor.CodeMapYOf(1001);
        Assert.True(past is { } y && Math.Abs(y - (editor.CodeMapYOf(10)!.Value + row)) < 0.5,
            $"The line after a closed fold stands at {past}, not on the row after its fold's line: the map draws the lines the fold hides");
        ClickLandsOn(rig, 1100, "Past a closed fold");
        rig.Window.Close();
    }

    private void A_wrapped_line_is_one_line_and_the_slider_and_a_click_follow_its_rows()
    {
        EditorRig rig = WithMap(string.Concat(Enumerable.Range(0, 600).Select(i => $"var v{i} = \"{new string('x', 300)}\";\n")));
        CodeEditor editor = rig.Editor;
        editor.SoftWrap = true;
        Ui.Settle();
        double row = editor.CodeMapYOf(1)!.Value - editor.CodeMapYOf(0)!.Value;
        Assert.True(Math.Abs((editor.CodeMapYOf(2)!.Value - editor.CodeMapYOf(1)!.Value) - row) < 0.01,
            "A wrapped line takes more than one row on the map");
        Rect slider = editor.CodeMapSlider;
        Assert.True(slider.Height < row * 12, $"The slider over a view of a few wrapped lines is {slider.Height / row:0.#} lines high");
        ClickLandsOn(rig, editor.CodeMapLineAt(editor.CodeMapArea.Bottom - 20), "Soft-wrapped lines");
        rig.Window.Close();
    }

    /// <summary>"\t好x  y" at a tab of four: the tab leaves columns 0–3 empty, 好 fills 4 and 5, x 6, the two spaces leave 7
    /// and 8 empty, y fills 9, one pixel a column at 100%.</summary>
    private void A_tab_and_a_wide_character_take_the_columns_they_take_in_the_editor()
    {
        EditorRig rig = WithMap("\t\u597Dx  y\n");
        CodeEditor editor = rig.Editor;
        Rect map = editor.CodeMapArea;
        double y = editor.CodeMapYOf(0)!.Value - 0.5;
        Avalonia.Media.Color At(int column) => Ui.Pixel(rig.Window, InWindow(rig, new Point(map.X + column + 0.5, y)));
        Avalonia.Media.Color ground = At(30);
        string Row() => string.Concat(Enumerable.Range(0, 11).Select(c => At(c) == ground ? '.' : '#'));
        // Column 0 is the map's edge line.
        Assert.Equal("#...###..#.", Row());
        rig.Window.Close();
    }

    private void The_maps_edge_drags_its_width_told_once_as_the_drag_ends()
    {
        EditorRig rig = LongFile();
        CodeEditor editor = rig.Editor;
        List<double> told = [];
        editor.CodeMapResized += (_, width) => told.Add(width);
        Rect map = editor.CodeMapArea;
        Point edge = InWindow(rig, new Point(map.X + 1, map.Y + 100));
        rig.Window.MouseDown(edge, MouseButton.Left);
        rig.Window.MouseMove(edge - new Vector(15, 0), RawInputModifiers.LeftMouseButton);
        Ui.Settle();
        rig.Window.MouseMove(edge - new Vector(30, 0), RawInputModifiers.LeftMouseButton);
        Ui.Settle();
        rig.Window.MouseUp(edge - new Vector(30, 0), MouseButton.Left);
        Ui.Settle();
        Assert.Equal(CodeEditor.DefaultCodeMapWidth + 30, editor.CodeMapWidth);
        Assert.Equal([CodeEditor.DefaultCodeMapWidth + 30], told);
        Assert.Equal(0, editor.ScrollOffset.Y);
        rig.Window.Close();
    }

    private void A_key_in_a_long_file_paints_only_its_line_and_a_scroll_only_the_lines_come_into_view()
    {
        EditorRig rig = LongFile();
        CodeEditor editor = rig.Editor;
        long before = editor.CodeMapRowsPainted;
        Assert.True(before > 100, $"The map painted {before} lines of a long file when shown");
        rig.Type("x");
        Ui.Settle();
        Assert.True(editor.CodeMapRowsPainted - before <= 2,
            $"A key painted {editor.CodeMapRowsPainted - before} of the map's lines, not the one it changed");
        before = editor.CodeMapRowsPainted;
        rig.Press("ENTER");
        Ui.Settle();
        Assert.True(editor.CodeMapRowsPainted - before <= 4,
            $"A line put in painted {editor.CodeMapRowsPainted - before} of the map's lines: those after it are only moved");
        before = editor.CodeMapRowsPainted;
        editor.ScrollTo(new Vector(0, editor.LineHeight * 10));
        Ui.Settle();
        long scrolled = editor.CodeMapRowsPainted - before;
        Assert.True(scrolled is > 0 and <= 30, $"A scroll of ten lines painted {scrolled} of the map's lines, not the few come into view");
        rig.Window.Close();
    }

    /// <summary>End on a long line the map stands beside: the editor scrolls sideways until the caret stands left of the map.</summary>
    private void End_on_a_long_line_scrolls_the_caret_out_from_under_the_map()
    {
        EditorRig rig = WithMap($"{new string('x', 2000)}\n");
        CodeEditor editor = rig.Editor;
        editor.CodeMapWidth = CodeEditor.MostCodeMapWidth / 2;
        Ui.Settle();
        rig.Press("END");
        Ui.Settle();
        double caret = editor.PointOf(rig.Document.Snapshot.GetLine(0).End).X;
        Assert.True(caret < editor.CodeMapArea.X, $"End left the caret at {caret:0.#}, under the map from {editor.CodeMapArea.X:0.#}");
        rig.Window.Close();
    }

    /// <summary>The text ends where the map begins: right of the map, a long line's row and its caret line show what an
    /// empty line's row does, no letter or line's ground of theirs.</summary>
    private void The_text_ends_where_the_map_begins()
    {
        EditorRig rig = WithMap($"{new string('W', 400)}\n\n{new string('W', 400)}\n");
        CodeEditor editor = rig.Editor;
        Rect map = editor.CodeMapArea;
        double x = map.Right + 1;
        Avalonia.Media.Color At(int line) => Ui.Pixel(rig.Window, InWindow(rig, new Point(x, editor.PointOf(rig.Document.Snapshot.GetLineStart(line)).Y + (editor.LineHeight / 2))));
        Assert.Equal(At(1), At(2));
        Assert.Equal(At(1), At(0));
        rig.Window.Close();
    }

    /// <summary>The code's blocks rest soft and ease stronger while the pointer is over the map, then back as it leaves; an
    /// error's mark stands as strong as the blocks under the pointer, at rest too, as it is what a person looks for (on a
    /// line out of view, so neither the slider nor the caret's mark is drawn over it).</summary>
    private void The_blocks_ease_stronger_under_the_pointer_and_back_the_marks_as_strong_throughout()
    {
        EditorRig rig = WithMap(string.Concat(Enumerable.Range(0, 200).Select(i => $"int value{i} = {i};\n")));
        CodeEditor editor = rig.Editor;
        const int Wrong = 150;
        int start = rig.Document.Snapshot.GetLineStart(Wrong);
        editor.SetMarkers([new Marker(TextRange.FromBounds(start, start + 3), MarkerKind.Error, "wrong")]);
        Ui.Settle();
        double rest = editor.CodeMapStrength;
        Rect map = editor.CodeMapArea;
        CodeEditor.StripeMark error = Assert.Single(editor.StripeMarks, m => m.Kind == StripeMarkKind.Error);
        Avalonia.Media.Color whole = ((Avalonia.Media.ISolidColorBrush)editor.StripeBrushOf(error)).Color;
        double y = editor.CodeMapYOf(Wrong) ?? throw new InvalidOperationException($"The map shows no row for line {Wrong}");
        Assert.True(y > editor.CodeMapSlider.Bottom, $"Line {Wrong}'s row at {y:0.#} is under the slider, which is drawn over it");
        Point mark = InWindow(rig, new Point(map.Right - 1.5, y));
        // The ground beside a short line's blocks, on the next line, which has no mark.
        Avalonia.Media.Color ground = Ui.Pixel(rig.Window, InWindow(rig, new Point(map.Right - 1.5, editor.CodeMapYOf(Wrong + 1)!.Value)));
        Avalonia.Media.Color atRest = Ui.Pixel(rig.Window, mark);
        AssertMarkAt(atRest, whole, ground, over: editor.CodeMapStrength, "at rest");

        rig.Window.MouseMove(InWindow(rig, new Point(map.Center.X, map.Bottom - 4)));
        Ui.Draw();
        double easing = editor.CodeMapStrength;
        Ui.Hold(TimeSpan.FromMilliseconds(500), "past the ease");
        Ui.Draw();
        double over = editor.CodeMapStrength;
        Assert.True(easing < over && over > rest, $"Under the pointer the blocks went from {rest} to {easing} in the first frame and {over} after the ease");

        Assert.Equal(atRest, Ui.Pixel(rig.Window, mark));

        rig.Window.MouseMove(InWindow(rig, new Point(map.X - 100, map.Bottom - 4)));
        Ui.Hold(TimeSpan.FromMilliseconds(500), "past the ease back");
        Ui.Draw();
        Assert.Equal(rest, editor.CodeMapStrength);
        rig.Window.Close();
    }

    /// <summary>A mark's pixel is its colour at the blocks' strength under the pointer over the ground, whatever the blocks'
    /// strength is now.</summary>
    private static void AssertMarkAt(Avalonia.Media.Color pixel, Avalonia.Media.Color whole, Avalonia.Media.Color ground, double over, string when)
    {
        const double Hover = 0.6;
        int Mix(byte top, byte under) => (int)Math.Round((top * Hover) + (under * (1 - Hover)));
        bool near = Math.Abs(pixel.R - Mix(whole.R, ground.R)) <= 2 && Math.Abs(pixel.G - Mix(whole.G, ground.G)) <= 2 && Math.Abs(pixel.B - Mix(whole.B, ground.B)) <= 2;
        Assert.True(near, $"{when}, with the blocks at {over}, an error's mark was {pixel}, not {whole} at {Hover} over {ground}");
    }

}
