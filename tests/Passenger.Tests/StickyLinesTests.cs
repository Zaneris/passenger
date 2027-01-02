using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Passenger.App;
using Passenger.Editor;
using Passenger.TestTables;
using Passenger.Text;
using Passenger.Workspace;

namespace Passenger.Tests;

/// <summary>The sticky lines: the headings of the blocks the first line in sight is inside, pinned at the editor's top. They
/// stand over rows of the text, so what a person goes to, pages through or presses is held to what is in sight below
/// them, whichever way they went there.</summary>
public sealed class StickyLinesTests
{
    [AvaloniaFact]
    public void The_sticky_lines_pin_the_blocks_around_the_code_and_nothing_a_person_goes_to_lands_under_them()
    {
        Flow.Step("the lines pinned are the headings of the first line in sight below them, never over the text's last line", The_lines_pinned_are_the_headings_of_the_first_line_in_sight);
        Flow.Step("a jump, a selection, the arrows, a page and the file's start and end leave the caret's line in sight", Every_way_of_going_to_a_line_leaves_it_in_sight);
        Flow.Step("reading down and up by pages passes over no line", Reading_by_pages_passes_over_no_line);
        Flow.Step("in Vim mode H, Ctrl+E, Ctrl+Y, Ctrl+F and Ctrl+B count from the first line in sight", Vim_mode_counts_from_the_first_line_in_sight);
        Flow.Step("a pinned line takes the pointer: a press goes to it, and none reaches the text or the gutter it covers", A_pinned_line_takes_the_pointer_from_what_it_covers);
        Flow.Step("folds that come while the caret stands at the top leave its line in sight", Folds_that_come_leave_the_carets_line_in_sight);
        Flow.Step("a screen reader is given the document's text, what is in sight beginning below the pinned lines", A_screen_reader_is_given_the_lines_in_sight_alone);
    }

    /// <summary>Methods of three nested blocks each, with a signature over two lines, their braces on lines of their own.</summary>
    internal static string Nested(int methods)
    {
        StringBuilder text = new("public class Shop\n{\n");
        for (int i = 0; i < methods; i++)
        {
            text.Append(CultureInfo.InvariantCulture, $"    public void Sell{i}(int count,\n        int price)\n    {{\n        Open({i});\n        if (count > {i})\n        {{\n");
            text.Append(CultureInfo.InvariantCulture, $"            foreach (int one in Many)\n            {{\n{string.Concat(Enumerable.Repeat("                Take(one);\n", 6))}            }}\n            Close({i});\n        }}\n    }}\n\n");
        }
        return text.Append("}\n").ToString();
    }

    /// <summary>The line of the second method's loop's opening brace, its body the six after it: each method takes 19 lines from
    /// line 2.</summary>
    private const int InSecondLoop = 28;

    internal static EditorRig Pinning(string text, double height = 700)
    {
        EditorRig rig = new(text, height: height);
        rig.Editor.SetGuideSource(BlockReading.Brackets, null);
        rig.Editor.StickyLineLimit = 3;
        Ui.Settle();
        return rig;
    }

    private static double Covered(CodeEditor editor) => editor.StickyLines.Count * editor.LineHeight;

    /// <summary>The line the first row whole in sight below the pinned lines shows.</summary>
    internal static int FirstInSight(CodeEditor editor) =>
        editor.Document.Snapshot.GetLineFromOffset(editor.AccessibleText.OffsetAt(new Point(editor.Bounds.Width / 2, Covered(editor) + editor.LineHeight - 1)));

    internal static void InSight(EditorRig rig, string how)
    {
        CodeEditor editor = rig.Editor;
        double top = editor.PointOf(rig.Caret).Y;
        Assert.True(top >= Covered(editor) - 0.5 && top + editor.LineHeight <= editor.Bounds.Height + 0.5,
            $"{how} left the caret's line {editor.CaretPosition.Line} at {top:0.#}, where {editor.StickyLines.Count} pinned lines cover the view down to {Covered(editor):0.#}: the person went to a line they cannot see");
    }

    private void The_lines_pinned_are_the_headings_of_the_first_line_in_sight()
    {
        EditorRig rig = Pinning(Nested(6));
        CodeEditor editor = rig.Editor;
        TextSnapshot text = rig.Document.Snapshot;
        string[] Pinned() => [.. editor.StickyLines.Select(line => text.GetText(text.GetLine(line).Start, text.GetLine(line).Length).Trim())];
        void ScrollTo(int line)
        {
            editor.ScrollTo(new Vector(0, line * editor.LineHeight));
            Ui.Settle();
        }
        Assert.Empty(Pinned());
        ScrollTo(InSecondLoop);
        Assert.Equal(["public void Sell1(int count,", "if (count > 1)", "foreach (int one in Many)"], Pinned());
        ScrollTo(InSecondLoop + 9);
        Assert.True(Pinned() is ["public class Shop"], $"Past a method's end {string.Join(" | ", Pinned())} is pinned, where only the class still holds the line in sight");
        editor.StickyLineLimit = 1;
        ScrollTo(InSecondLoop);
        Assert.Equal(["foreach (int one in Many)"], Pinned());
        editor.StickyLineLimit = 3;
        ScrollTo(text.LineCount);
        Assert.True(Covered(editor) + editor.ScrollOffset.Y <= (text.LineCount - 1) * editor.LineHeight + 0.5, "The text's last line, at the view's top, stands under the pinned lines");
        rig.Window.Height = editor.LineHeight * 2.5;
        ScrollTo(InSecondLoop);
        Assert.Empty(Pinned());
        rig.Window.Close();
    }

    private void Every_way_of_going_to_a_line_leaves_it_in_sight()
    {
        EditorRig rig = Pinning(Nested(12), height: 420);
        CodeEditor editor = rig.Editor;
        TextSnapshot text = rig.Document.Snapshot;
        Random random = new(3226);
        for (int round = 0; round < 60; round++)
        {
            int line = random.Next(text.LineCount);
            editor.ScrollTo(new Vector(0, random.Next(text.LineCount) * editor.LineHeight * (round % 3 == 0 ? 0.97 : 1)));
            Ui.Settle();
            TextRange word = TextRange.FromBounds(TextNavigation.IndentEnd(text, text.GetLine(line)), text.GetLine(line).End);
            string how;
            switch (round % 4)
            {
                case 0:
                    editor.GoTo(new TextPosition(line, 0));
                    how = "A jump";
                    break;
                case 1:
                    editor.GoTo(word);
                    how = "A jump to a range";
                    break;
                case 2:
                    editor.Select(word);
                    how = "A match selected";
                    break;
                default:
                    rig.PlaceCaret(text.GetLineStart(line));
                    rig.Press("DOWN");
                    how = "An arrow from a caret out of sight";
                    break;
            }
            Ui.Settle();
            InSight(rig, $"{how} to line {line}, in round {round},");
            editor.ScrollDownKeeping(rig.Caret, random.Next(1, 40) * editor.LineHeight);
            Ui.Settle();
            InSight(rig, $"A popup making room under line {line}");
            string key = (round % 3) switch { 0 => "PAGE_UP", 1 => "PAGE_DOWN", _ => "UP" };
            for (int i = 0; i < 6; i++)
            {
                rig.Press(key);
                InSight(rig, $"{key}, pressed {i + 1} times from line {line},");
            }
        }
        rig.Press("meta END");
        InSight(rig, "The file's end");
        rig.Press("meta HOME");
        InSight(rig, "The file's start");
        Assert.Equal(0, editor.ScrollOffset.Y);
        rig.Window.Close();
    }

    private void Reading_by_pages_passes_over_no_line()
    {
        EditorRig rig = Pinning(Nested(20), height: 420);
        CodeEditor editor = rig.Editor;
        int count = rig.Document.Snapshot.LineCount;
        int Last() => Math.Min(count - 1, (int)((editor.ScrollOffset.Y + editor.Bounds.Height + 0.5) / editor.LineHeight) - 1);
        int read = Last();
        for (int page = 0; read < count - 1; page++)
        {
            Assert.True(page < count, "Page Down never came to the text's end");
            rig.Press("PAGE_DOWN");
            Assert.True(FirstInSight(editor) <= read + 1, $"Page Down went from line {read}, the last in sight, to {FirstInSight(editor)}: the lines between were never shown but under the pinned ones");
            read = Last();
        }
        read = FirstInSight(editor);
        for (int page = 0; read > 0; page++)
        {
            Assert.True(page < count, "Page Up never came to the text's start");
            rig.Press("PAGE_UP");
            Assert.True(Last() >= read - 1, $"Page Up went from line {read}, the first in sight, to a page ending at {Last()}: the lines between were never shown");
            read = FirstInSight(editor);
        }
        rig.Window.Close();
    }

    private void Vim_mode_counts_from_the_first_line_in_sight()
    {
        EditorRig rig = Pinning(Nested(20), height: 420);
        CodeEditor editor = rig.Editor;
        editor.UsesVim = true;
        editor.GoTo(new TextPosition(100, 0));
        Ui.Settle();
        rig.Press("shift H");
        Assert.True(editor.StickyLines.Count > 0 && editor.CaretPosition.Line == FirstInSight(editor), $"H went to line {editor.CaretPosition.Line}, where the first in sight below the {editor.StickyLines.Count} pinned is {FirstInSight(editor)}");
        foreach (string key in new[] { "control E", "control Y", "control F", "control B", "control D", "control U" })
        {
            for (int i = 0; i < 12; i++)
            {
                rig.Press(key);
                InSight(rig, $"{key}, pressed {i + 1} times,");
            }
        }
        rig.Window.Close();
    }

    private void A_pinned_line_takes_the_pointer_from_what_it_covers()
    {
        EditorRig rig = Pinning(Nested(6));
        CodeEditor editor = rig.Editor;
        List<int> pressed = [];
        int hovered = 0;
        editor.GutterClicked += (_, click) => pressed.Add(click.Line);
        editor.Hovered += (_, _) => hovered++;
        void Away()
        {
            editor.ScrollTo(new Vector(0, InSecondLoop * editor.LineHeight));
            Ui.Settle();
        }
        Point At(double x, int row) => editor.TranslatePoint(new Point(x, (row + 0.5) * editor.LineHeight), rig.Window)!.Value;
        Away();
        int method = editor.StickyLines[0];
        rig.Window.MouseMove(At(300, 1));
        Ui.Hold(TimeSpan.FromMilliseconds(700), "a rest on a pinned line");
        Assert.True(hovered == 0, "A rest on a pinned line asked for a card about the code it covers");
        rig.Window.MouseDown(At(300, 1), MouseButton.Right);
        rig.Window.MouseUp(At(300, 1), MouseButton.Right);
        Ui.Settle();
        Assert.Equal(0, rig.Caret);

        // On the gutter's side: a breakpoint would land on a line that is not there.
        rig.Window.MouseDown(At(4, 0), MouseButton.Left);
        rig.Window.MouseUp(At(4, 0), MouseButton.Left);
        Ui.Settle();
        Assert.True(pressed.Count == 0, $"A press on the gutter beside a pinned line was the gutter's at line {string.Join(", ", pressed)}, a line it covers");
        Assert.Equal(new TextPosition(method, 4), editor.CaretPosition);
        InSight(rig, "A press on a pinned line");
        Assert.True(Math.Abs(editor.PointOf(rig.Caret).Y - Covered(editor)) < 1, $"The line pressed stands at {editor.PointOf(rig.Caret).Y:0.#}, not right under the pinned lines at {Covered(editor):0.#}");
        Away();
        Point under = At(4, editor.StickyLines.Count);
        rig.Window.MouseDown(under, MouseButton.Left);
        rig.Window.MouseUp(under, MouseButton.Left);
        Ui.Settle();
        Assert.Equal([InSecondLoop + editor.StickyLines.Count], pressed);
        rig.Window.Close();
    }

    private void Folds_that_come_leave_the_carets_line_in_sight()
    {
        // Blocks no reading of the text tells: only the language's folds do, which come later.
        EditorRig rig = Pinning(string.Concat(Enumerable.Range(0, 200).Select(i => $"line {i}\n")));
        CodeEditor editor = rig.Editor;
        TextSnapshot text = rig.Document.Snapshot;
        editor.ScrollTo(new Vector(0, 50 * editor.LineHeight));
        rig.PlaceCaret(text.GetLineStart(51));
        Ui.Settle();
        Assert.Empty(editor.StickyLines);
        editor.SetFoldRegions([.. Enumerable.Range(0, 3).Select(i => new FoldRegion(text.GetLine(10 + i).End, text.GetLine(180 - i).End, "..."))]);
        Ui.Settle();
        Assert.Equal([10, 11, 12], editor.StickyLines);
        Assert.Equal(51, editor.CaretPosition.Line);
        InSight(rig, "Folds that came");
        double stood = editor.ScrollOffset.Y;
        editor.ScrollTo(new Vector(0, stood + (3 * editor.LineHeight)));
        Ui.Settle();
        Assert.True(editor.ScrollOffset.Y > stood, "The view does not scroll on past the caret's line");
        rig.Window.Close();
    }

    private void A_screen_reader_is_given_the_lines_in_sight_alone()
    {
        EditorRig rig = Pinning(Nested(6));
        CodeEditor editor = rig.Editor;
        editor.ScrollTo(new Vector(0, InSecondLoop * editor.LineHeight));
        Ui.Settle();
        AccessibleText heard = editor.AccessibleText;
        Assert.Equal(rig.Text, heard.Read(0, rig.Text.Length));
        Assert.Equal(FirstInSight(editor), rig.Document.Snapshot.GetLineFromOffset(heard.Shown.Start));
        Assert.True(heard.BoundsOf(new TextRange(rig.Document.Snapshot.GetLineStart(InSecondLoop), 4)).Count == 0, "A line under the pinned ones is told as shown");
        rig.Window.Close();
    }

    /// <summary>At the limit the member a person is in keeps its place, the rest going to the innermost blocks, the type's
    /// back wherever there is room: what each language tells of its members, a local function or a call's lambda none.</summary>
    [AvaloniaFact]
    public void The_member_a_person_is_in_is_always_pinned_and_the_innermost_blocks_after_it()
    {
        const string Body = "@";
        string folder = TestFolders.Create("sticky-members-");
        MainWindow? window = null;
        try
        {
            (string What, string File, string Code, string[] Three, string[] Two, string[] One)[] rows =
            [
                ("a method's nested statements", "Deep.cs", "class Shop\n{\n    void Sell()\n    {\n        if (a)\n        {\n            while (b)\n            {\n                lock (c)\n                {\n@                }\n            }\n        }\n    }\n}\n",
                    ["void Sell()", "while (b)", "lock (c)"], ["void Sell()", "lock (c)"], ["void Sell()"]),
                ("room for the type", "Shallow.cs", "class Shop\n{\n    void Sell()\n    {\n        if (a)\n        {\n@        }\n    }\n}\n",
                    ["class Shop", "void Sell()", "if (a)"], ["void Sell()", "if (a)"], ["void Sell()"]),
                ("a member of a nested type", "Nested.cs", "class Shop\n{\n    class Till\n    {\n        void Open(\n            int count)\n        {\n            if (a)\n            {\n                if (b)\n                {\n@                }\n            }\n        }\n    }\n}\n",
                    ["void Open(", "if (a)", "if (b)"], ["void Open(", "if (b)"], ["void Open("]),
                ("a property's accessor", "Property.cs", "class Shop\n{\n    int Total\n    {\n        get\n        {\n            if (a)\n            {\n@            }\n            return 1;\n        }\n    }\n}\n",
                    ["int Total", "get", "if (a)"], ["int Total", "if (a)"], ["int Total"]),
                ("a local function and a lambda in a method written as an expression", "Local.cs", "class Shop\n{\n    void Sell() => Run(() =>\n    {\n        void Take()\n        {\n            if (a)\n            {\n                if (b)\n                {\n@                }\n            }\n        }\n    });\n}\n",
                    ["void Sell() => Run(() =>", "if (a)", "if (b)"], ["void Sell() => Run(() =>", "if (b)"], ["void Sell() => Run(() =>"]),
                ("a function in TypeScript", "shop.ts", "class Shop {\n  sell(a: boolean) {\n    if (a) {\n      while (a) {\n        if (a) {\n@        }\n      }\n    }\n  }\n}\n",
                    ["sell(a: boolean) {", "while (a) {", "if (a) {"], ["sell(a: boolean) {", "if (a) {"], ["sell(a: boolean) {"]),
                ("an arrow function given to a constant, and one a call is given", "page.ts", "export const Page = () => {\n  run(() => {\n    if (a) {\n      while (a) {\n@      }\n    }\n  });\n};\n",
                    ["export const Page = () => {", "if (a) {", "while (a) {"], ["export const Page = () => {", "while (a) {"], ["export const Page = () => {"]),
                ("a function in GDScript", "shop.gd", "class Till:\n\tstatic func sell(a):\n\t\tif a:\n\t\t\twhile a:\n\t\t\t\tif a:\n@",
                    ["static func sell(a):", "while a:", "if a:"], ["static func sell(a):", "if a:"], ["static func sell(a):"]),
                ("a function within one in Python", "shop.py", "class Shop:\n    def sell(self):\n        def take():\n            if a:\n                while a:\n@",
                    ["def sell(self):", "if a:", "while a:"], ["def sell(self):", "while a:"], ["def sell(self):"]),
                ("a language that tells no members", "shop.json", "{\n  \"a\": {\n    \"b\": {\n      \"c\": {\n        \"d\": [\n@        ]\n      }\n    }\n  }\n}\n",
                    ["\"b\": {", "\"c\": {", "\"d\": ["], ["\"c\": {", "\"d\": ["], ["\"d\": ["]),
            ];
            foreach ((_, string file, string code, _, _, _) in rows)
            {
                string opening = code[..code.IndexOf(Body, StringComparison.Ordinal)].TrimEnd('\n').Split('\n')[^1];
                string indent = opening[..(opening.Length - opening.TrimStart().Length)] + (file.EndsWith(GodotFileKinds.Script, StringComparison.Ordinal) ? "\t" : "  ");
                string line = file.EndsWith(".json", StringComparison.Ordinal) ? $"{indent}1,\n" : $"{indent}work(){(file.EndsWith('s') ? ";" : "")}\n";
                TestFolders.Write(folder, file, code.Replace(Body, string.Concat(Enumerable.Repeat(line, 80)), StringComparison.Ordinal));
            }
            string lines = string.Concat(Enumerable.Repeat("            work();\n", 80));
            TestFolders.Write(folder, "Folded.cs", $"class Shop\n{{\n    void Sell()\n    {{\n        if (a)\n        {{\n{lines}        }}\n        while (b)\n        {{\n{lines}        }}\n    }}\n}}\n");
            window = Ui.OpenFolder(folder, languageServer: false);
            MainWindow opened = window;
            Cases.Each(rows, row =>
            {
                opened.OpenFile(Path.Combine(folder, row.File), null);
                Ui.Settle();
                CodeEditor editor = opened.EditorArea.CodeEditor;
                TextSnapshot text = editor.Document.Snapshot;
                editor.ScrollTo(new Vector(0, 40 * editor.LineHeight));
                foreach ((int limit, string[] expected) in new[] { (3, row.Three), (2, row.Two), (1, row.One) })
                {
                    editor.StickyLineLimit = limit;
                    Ui.Settle();
                    string[] pinned = [.. editor.StickyLines.Select(line => text.GetLineText(line).Trim())];
                    Assert.True(pinned.SequenceEqual(expected), $"With {limit} at most, [{string.Join(" | ", pinned)}] is pinned, not [{string.Join(" | ", expected)}]");
                }
            }, row => row.What);

            opened.OpenFile(Path.Combine(folder, "Folded.cs"), null);
            Ui.Settle();
            CodeEditor folded = opened.EditorArea.CodeEditor;
            folded.StickyLineLimit = 3;
            folded.GoTo(new TextPosition(4, 8));
            Ui.Run(opened, EditorActions.Fold);
            Assert.True(folded.RowsShown < folded.Document.Snapshot.LineCount - 70, "The if's block did not fold");
            folded.ScrollTo(new Vector(0, 40 * folded.LineHeight));
            Ui.Settle();
            string[] left = [.. folded.StickyLines.Select(line => folded.Document.Snapshot.GetLineText(line).Trim())];
            Assert.True(left is ["class Shop", "void Sell()", "while (b)"], $"Past a folded block, {string.Join(" | ", left)} is pinned, not the class, the method and the loop in sight");
        }
        finally
        {
            window?.Close();
            TestFolders.Delete(folder);
        }
    }

    /// <summary>In the window: on by default in a file's editor, three lines, and in neither side of a diff nor a Markdown
    /// file; Settings turns them off at once.</summary>
    [AvaloniaFact]
    public void A_files_editor_pins_three_lines_by_default_and_settings_turns_them_off()
    {
        string folder = TestFolders.Create("sticky-lines-");
        try
        {
            TestFolders.Write(folder, "Shop.py", "class Shop:\n    def sell(self):\n" + string.Concat(Enumerable.Range(0, 200).Select(i => $"        take({i})\n")));
            TestFolders.Write(folder, "Notes.md", "```\nif (ready) {\n" + string.Concat(Enumerable.Range(0, 200).Select(i => $"    take({i})\n")) + "}\n```\n");
            MainWindow window = Ui.OpenFolder(folder, languageServer: false);
            foreach ((string file, int[] pinned) in new (string, int[])[] { ("Shop.py", [0, 1]), ("Notes.md", []) })
            {
                window.OpenFile(Path.Combine(folder, file), null);
                Ui.Settle();
                CodeEditor editor = window.EditorArea.CodeEditor;
                editor.ScrollTo(new Vector(0, 100 * editor.LineHeight));
                Ui.Settle();
                Assert.True(editor.StickyLines.SequenceEqual(pinned), $"{file} pins the lines {string.Join(", ", editor.StickyLines)}, not {string.Join(", ", pinned)}");
            }
            window.OpenFile(Path.Combine(folder, "Shop.py"), null);
            Ui.Settle();
            window.ApplySettings(window.Settings with { StickyLines = false });
            Ui.Settle();
            Assert.Empty(window.EditorArea.CodeEditor.StickyLines);
            window.Close();
        }
        finally
        {
            TestFolders.Delete(folder);
        }
    }
}
