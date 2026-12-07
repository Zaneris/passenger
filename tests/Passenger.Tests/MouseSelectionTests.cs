using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Passenger.App;
using Passenger.App.ToolWindows;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>A selection made with the mouse, in the editor and in the Run and Debug consoles, as a person sees and uses it:
/// drawn in the selection's colour wherever a drag or a key grows it, right-to-left text's reversed runs too, and copied by
/// every key the keymap in force gives Copy, in each keymap.</summary>
public sealed class MouseSelectionTests : IDisposable
{
    private const string Lines = "first line of the notes\nalpha beta gamma delta epsilon zeta eta theta\niota kappa lambda mu nu xi omicron pi\nrho sigma tau upsilon phi chi psi omega\n";

    /// <summary>Persian in a string and Hebrew and Persian in a comment, each among Latin and digits: right-to-left runs the
    /// formatter draws reversed inside left-to-right lines.</summary>
    private const string RightToLeft = "namespace Probe;\n\npublic static class Greetings\n{\n    public const string Persian = \"ab کتاب دنیا خوب 42 cd\";\n    // שלום עולם 2026 and کتاب دنیا خوب\n    // שלום\fX\n}\n";

    private readonly string folder = TestFolders.Create("mouse-selection-");

    public void Dispose() => TestFolders.Delete(folder);

    internal void A_selection_grown_forward_along_a_line_is_drawn_in_the_selections_colour_in_the_editor_and_a_console()
    {
        string notes = Path.Combine(folder, "notes.txt");
        File.WriteAllText(notes, Lines);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.OpenFile(notes);
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            TextSnapshot text = editor.Document.Snapshot;
            int from = text.GetLineStart(1) + "alpha ".Length;
            int to = from + "beta gamma delta epsilon".Length;
            Ui.DragDrawn(window, Place(window, editor, from), Place(window, editor, to));
            AssertDrawnSelected(window, editor, from, to, "A drag forward along line 2 of the editor");

            // Shift+Right grows a selection forward along its line as a drag does, a key at a time.
            int caret = text.GetLineStart(2) + "iota ".Length;
            editor.Selections = SelectionSet.Single(caret);
            Ui.Settle();
            for (int i = 0; i < "kappa lambda".Length; i++)
            {
                Ui.Press(window, "shift RIGHT");
            }
            AssertDrawnSelected(window, editor, caret, caret + "kappa lambda".Length, "Shift+Right pressed along line 3 of the editor");

            OutputView run = window.BottomPanel.Run;
            run.Append(Lines);
            window.DockHost.Show(ToolWindowIds.Run);
            Ui.Settle();
            TextSnapshot output = run.Document.Snapshot;
            int start = output.GetLineStart(3) + "rho ".Length;
            int end = start + "sigma tau upsilon phi".Length;
            Ui.DragDrawn(window, Place(window, run.Editor, start), Place(window, run.Editor, end));
            AssertDrawnSelected(window, run.Editor, start, end, "A drag forward along line 4 of the Run console");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>In right-to-left text a selection grown by a drag or by Shift+Right is drawn over the characters it holds and
    /// none beside them, wherever the reversed run puts them; a click on a character's right half puts the caret before it
    /// and on its left half after it; Find's marks sit on their matches (#2703); and a control character's mark after a
    /// Hebrew word stands right of it, where its character stands in the line's own direction (#2730).</summary>
    internal void Right_to_left_text_is_drawn_selected_clicked_and_found_where_its_characters_stand()
    {
        string file = Path.Combine(folder, "Greetings.cs");
        File.WriteAllText(file, RightToLeft);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.OpenFile(file);
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            string written = editor.Document.Snapshot.GetText(0, editor.Document.Snapshot.Length);
            int persian = written.IndexOf("کتاب", StringComparison.Ordinal);
            int hebrew = written.IndexOf("שלום", StringComparison.Ordinal);
            for (int at = persian; at < persian + "کتاب دنیا".Length; at++)
            {
                Assert.True(editor.PointOf(at + 1).X < editor.PointOf(at).X,
                    $"The caret after character {at - persian + 1} of \"کتاب دنیا\" stands at {editor.PointOf(at + 1).X}, not left of the one before it at {editor.PointOf(at).X}: the editor places right-to-left text's columns left to right, where it is not drawn");
            }

            // From inside کتاب to inside دنیا: the run's reversal leaves ک and ی unselected on either side.
            int from = persian + 1;
            int to = persian + "کتاب دن".Length;
            Ui.DragDrawn(window, Place(window, editor, from), Place(window, editor, to));
            AssertDrawnSelected(window, editor, from, to, "A drag across part of a Persian string");

            int formFeed = written.IndexOf('\f');
            int word = formFeed - "שלום".Length;
            double hebrewRight = Enumerable.Range(word + 1, "שלום".Length - 1).Max(at => editor.PointOf(at).X);
            (double markLeft, double markRight) = Cell(editor, formFeed);
            (double xLeft, _) = Cell(editor, formFeed + 1);
            Assert.True(markLeft > hebrewRight && markRight > markLeft && xLeft >= markRight - 0.5,
                $"\"שלום\" then a form feed and X: the form feed's mark ^L is drawn from {markLeft} to {markRight}, the Hebrew's letters reaching {hebrewRight} and X from {xLeft}, "
                + "where the mark stands right of the Hebrew word and left of X, as its character stands in the line's left-to-right order");

            int caret = hebrew + 1;
            editor.Selections = SelectionSet.Single(caret);
            Ui.Settle();
            for (int i = 0; i < "לום ע".Length; i++)
            {
                Ui.Press(window, "shift RIGHT");
            }
            AssertDrawnSelected(window, editor, caret, caret + "לום ע".Length, "Shift+Right pressed along a Hebrew comment");

            int letter = persian + "کتا".Length;
            (double left, double right) = Cell(editor, letter);
            double middle = editor.PointOf(letter).Y + (editor.LineHeight / 2);
            Ui.Click(editor, new Point(right - ((right - left) / 4), middle));
            Assert.True(editor.Selections.Primary.Caret == letter,
                $"A click on the right half of ب in کتاب put the caret at {editor.Selections.Primary.Caret}, not before ب at {letter}: in right-to-left text the caret lands away from where the person clicked");
            Ui.Click(editor, new Point(left + ((right - left) / 4), middle));
            Assert.True(editor.Selections.Primary.Caret == letter + 1,
                $"A click on the left half of ب in کتاب put the caret at {editor.Selections.Primary.Caret}, not after ب at {letter + 1}: in right-to-left text the caret lands away from where the person clicked");

            // From the text's start the string's match is the nearest, which Find selects; the comment's is the other.
            editor.Selections = SelectionSet.Single(0);
            Ui.Settle();
            Ui.Press(window, Ui.Shortcut(AppActions.Find));
            window.KeyTextInput("دنیا");
            Ui.Settle();
            int current = written.IndexOf("دنیا", StringComparison.Ordinal);
            int other = written.LastIndexOf("دنیا", StringComparison.Ordinal);
            Assert.True(editor.Selections.Primary.Range == new TextRange(current, "دنیا".Length),
                $"Find selected {editor.Selections.Primary.Range}, not the string's دنیا at {current}");
            AssertDrawnOver(window, editor, current, current + "دنیا".Length, TokenKeys.Editor_SearchCurrent, "Find's current match in a Persian string");
            AssertDrawnOver(window, editor, other, other + "دنیا".Length, TokenKeys.Editor_SearchMatch, "Find's other match in a Persian comment");
            Ui.Press(window, "ESCAPE");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>Where right-to-left text meets a quote, one column has two places, one at each end of the run: a caret put
    /// there by a click, by Right past the opening quote, or by typing Arabic before the closing quote stands beside what it
    /// was put against, and one put at the run's other end stands there (#2717).</summary>
    internal void A_caret_at_either_end_of_a_right_to_left_run_stands_where_it_was_put_by_a_click_a_key_or_typing()
    {
        string file = Path.Combine(folder, "Greetings.cs");
        File.WriteAllText(file, "namespace Probe;\n\npublic static class Greetings\n{\n    public const string Arabic = \"مرحبا بالعالم\";\n}\n");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        try
        {
            window.OpenFile(file);
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            string written = editor.Document.Snapshot.GetText(0, editor.Document.Snapshot.Length);
            int start = written.IndexOf("مرحبا", StringComparison.Ordinal);
            int end = start + "مرحبا بالعالم".Length;
            // The run lies between the quotes: its left end is the opening quote's right edge, its right end the closing one's left.
            double right = editor.PointOf(end).X;
            double quote = editor.PointOf(end + 1).X - right;
            double left = editor.PointOf(start - 1).X + quote;
            double lastLetter = editor.PointOf(end - 1).X;
            double firstLetter = editor.PointOf(start + 1).X;
            double middle = editor.PointOf(start).Y + (editor.LineHeight / 2);
            Assert.True(left < lastLetter && firstLetter < right && Math.Abs(editor.PointOf(start).X - right) < 1,
                $"\"مرحبا بالعالم\" runs from {left} to {right}, its last letter's right edge at {lastLetter}, its first's left at {firstLetter}: not drawn right to left between its quotes");

            void Put(string how, int caret, double at)
            {
                Ui.Settle();
                Assert.True(editor.Selections.Primary.Caret == caret && Math.Abs(editor.PointOf(caret).X - at) < 1,
                    $"{how} put the caret at {editor.Selections.Primary.Caret}, drawn at {editor.PointOf(editor.Selections.Primary.Caret).X}, where it stands at {caret}, drawn at {at}: "
                    + $"the caret jumps to the other end of the run, which runs from {left} to {right}");
            }

            Ui.Click(editor, new Point(left + ((lastLetter - left) / 4), middle));
            Put("A click just left of the last letter of \"مرحبا بالعالم\"", end, left);
            Ui.Click(editor, new Point(left - (quote / 4), middle));
            Put("A click on the right of its opening quote", start, left);
            Ui.Click(editor, new Point(right - ((right - firstLetter) / 4), middle));
            Put("A click just right of its first letter", start, right);
            Ui.Click(editor, new Point(right + (quote / 4), middle));
            Put("A click on the left of its closing quote", end, right);

            editor.Selections = SelectionSet.Single(start - 1);
            Ui.Press(window, "RIGHT");
            Put("Right from before its opening quote", start, left);

            editor.Selections = SelectionSet.Single(end);
            window.KeyTextInput("ي");
            Put("ي typed before its closing quote", end + 1, left);
            window.KeyTextInput("ة");
            Put("ة typed after it", end + 2, left);
            Ui.Press(window, "RIGHT");
            Ui.Press(window, "LEFT");
            Put("Left from after its closing quote", end + 2, editor.PointOf(end + 3).X - quote);
        }
        finally
        {
            window.Close();
        }
    }

    internal void Every_key_a_keymap_gives_Copy_copies_what_the_mouse_selected_in_the_Run_and_Debug_consoles()
    {
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        ToolViews bottom = window.BottomPanel;
        try
        {
            bottom.Run.Append(Lines);
            window.DockHost.Show(ToolWindowIds.Run);
            Ui.Settle();
            CopiesInEveryKeymap(window, bottom.Run, "the Run console");

            List<string> sent = [];
            bottom.Run.Input = new ConsoleInput(sent.Add, () => { });
            Ui.Click(bottom.Run.Editor, Place(bottom.Run.Editor, bottom.Run.Document.Snapshot.Length));
            window.KeyTextInput("typed");
            Ui.Press(window, "ENTER");
            Assert.True(sent is ["typed\n"], $"Enter in the Run console, its program reading its input, sent [{string.Join(", ", sent)}], not the line typed");
            CopiesInEveryKeymap(window, bottom.Run, "the Run console, its program reading its input");
            bottom.Run.Input = null;

            bottom.Debug.Sessions.Add(new DebugTab("Hello", bottom.Debug.FirstConsole));
            bottom.Debug.FirstConsole.Append(Lines);
            bottom.Debug.ShowTab(console: true);
            window.DockHost.Show(ToolWindowIds.Debug);
            Ui.Settle();
            CopiesInEveryKeymap(window, bottom.Debug.FirstConsole, "the Debug window's console");
        }
        finally
        {
            // The keymap in force is the process's; the next test starts on the platform's own.
            window.ApplySettings(window.Settings with { Keymap = KeymapPreset.VisualStudio });
            window.Close();
        }
    }

    /// <summary>Selects a stretch of a console's text with the mouse, then presses each key the keymap gives Copy, in each
    /// keymap, the clipboard emptied before each: each must leave the stretch there.</summary>
    private static void CopiesInEveryKeymap(MainWindow window, OutputView console, string where)
    {
        CodeEditor editor = console.Editor;
        TextSnapshot text = console.Document.Snapshot;
        int start = text.GetLineStart(1) + "alpha ".Length;
        int end = start + "beta gamma".Length;
        Ui.Drag(window, Place(window, editor, start), Place(window, editor, end));
        Assert.True(editor.Selections.Primary.Range == TextRange.FromBounds(start, end),
            $"A drag in {where} selected {editor.Selections.Primary.Range}, not \"beta gamma\" at {TextRange.FromBounds(start, end)}");
        foreach (KeymapPreset preset in Enum.GetValues<KeymapPreset>())
        {
            window.ApplySettings(window.Settings with { Keymap = preset });
            Ui.Settle();
            foreach (Shortcut copy in AppActions.Keymap().ShortcutsFor(EditorActions.Copy))
            {
                Ui.Await(window.Clipboard!.SetTextAsync("nothing copied"), "the clipboard emptied");
                Ui.Press(window, copy.Notation());
                string? copied = Ui.Clipboard(window);
                Assert.True(copied == "beta gamma",
                    $"{copy.Display().Shown}, Copy's key in {DefaultKeymaps.NameOf(preset)}'s keymap, left \"{copied}\" on the clipboard with \"beta gamma\" selected in {where}: a console's selection cannot be copied by its keys");
            }
        }
        window.ApplySettings(window.Settings with { Keymap = KeymapPreset.VisualStudio });
        Ui.Settle();
    }

    /// <summary>Fails unless the editor draws every character of a stretch it has selected in the selection's colour, and
    /// the characters either side of it without, read from the window's last frame at the top of each character's cell,
    /// where no glyph reaches.</summary>
    private static void AssertDrawnSelected(MainWindow window, CodeEditor editor, int start, int end, string what)
    {
        Ui.Settle();
        Assert.True(editor.Selections.Primary.Range == TextRange.FromBounds(start, end),
            $"{what} selected {editor.Selections.Primary.Range}, not {TextRange.FromBounds(start, end)}");
        AssertDrawnOver(window, editor, start, end, TokenKeys.Editor_Selection, what);
    }

    /// <summary>Fails unless every character of a stretch is drawn on a token's colour and the characters either side of it
    /// are not, each read at the top of its cell, between where its caret places stand, so wherever right-to-left text is
    /// drawn reversed, and clear of a caret, which stands over the text (a narrow letter's cell at a drag's end).</summary>
    private static void AssertDrawnOver(MainWindow window, CodeEditor editor, int start, int end, string token, string what)
    {
        Color colour = Application.Current!.TryFindResource(token, window.ActualThemeVariant, out object? brush) && brush is ISolidColorBrush solid
            ? solid.Color
            : throw new InvalidOperationException($"The {window.ActualThemeVariant} theme has no {token}");
        int[] offsets = [start - 1, .. Enumerable.Range(start, end - start), end];
        Color[] drawn = Ui.Pixels(window, [.. offsets.Select(at =>
        {
            (double left, double right) = Cell(editor, at);
            double y = editor.PointOf(at).Y;
            // A caret on the row covers its width rightward from its place, as the editor draws it.
            foreach (Selection selection in editor.Selections.Items)
            {
                Point caret = editor.PointOf(selection.Caret);
                (double from, double to) = (Math.Round(caret.X), Math.Round(caret.X) + editor.CaretWidth);
                if (caret.Y == y && from < right && to > left)
                {
                    (left, right) = from - left >= right - to ? (left, from) : (to, right);
                }
            }
            return editor.TranslatePoint(new Point((left + right) / 2, y + 2), window)!.Value;
        })]);
        int[] bare = [.. Enumerable.Range(1, drawn.Length - 2).Where(i => drawn[i] != colour)];
        Assert.True(bare.Length == 0,
            $"{what} holds \"{editor.Document.Snapshot.GetText(start, end - start)}\", but {bare.Length} of its {drawn.Length - 2} characters are drawn "
            + $"without {token}'s colour {colour} (the first, character {bare.FirstOrDefault()}, in {drawn[bare.FirstOrDefault()]}): "
            + "a person sees no mark on text that has it");
        int[] beside = [.. new[] { 0, drawn.Length - 1 }.Where(i => drawn[i] == colour)];
        Assert.True(beside.Length == 0,
            $"{what} holds \"{editor.Document.Snapshot.GetText(start, end - start)}\", but the character {(beside.FirstOrDefault() == 0 ? "before" : "after")} it, "
            + $"'{editor.Document.Snapshot.GetText(offsets[beside.FirstOrDefault()], 1)}', is drawn on {token}'s colour {colour}: a person sees the mark on text that lacks it");
    }

    /// <summary>The left and right of the cell a character is drawn in, from the caret places before and after it, which
    /// right-to-left text puts the other way round.</summary>
    private static (double Left, double Right) Cell(CodeEditor editor, int offset)
    {
        double before = editor.PointOf(offset).X;
        double after = editor.PointOf(offset + 1).X;
        return (Math.Min(before, after), Math.Max(before, after));
    }

    /// <summary>Where a press lands on an offset's character, in the window: its left edge, the middle of its row.</summary>
    private static Point Place(MainWindow window, CodeEditor editor, int offset) =>
        editor.TranslatePoint(Place(editor, offset), window)!.Value;

    private static Point Place(CodeEditor editor, int offset) => editor.PointOf(offset) + new Vector(1, editor.LineHeight / 2);
}
