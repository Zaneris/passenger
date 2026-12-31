using System.Collections.ObjectModel;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Passenger.App;
using Passenger.App.Tables;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Terminal;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>VoiceOver's reading of the code editor and the terminal through Passenger's own text areas
/// (<see cref="MacTextElements"/>), held by sending NSAccessibility's selectors to the element Avalonia's macOS bridge
/// makes for each control's peer, as AppKit does for VoiceOver: an Avalonia update that renames its element class, its
/// making or its value property fails here, as does an answer that strays from the control's text or a key that costs
/// more with a reader's element than its change.</summary>
[AboutMacOS]
public sealed partial class MacTextElementsTests
{
    /// <summary>VoiceOver reads the editor's element as a text area by line, range and character and moves its caret,
    /// hears what typing, deleting and moving the caret changed, reads the terminal's lines back while refusing changes
    /// and hearing new output alone, and costs a key on a long file what it does on a short one.</summary>
    [AvaloniaFact]
    public void VoiceOver_reads_the_editors_and_the_terminals_text_and_hears_what_changed()
    {
        Flow.StepApart<MacTextElementsTests>("the editor's element is a text area reading its text by line range and character and moving its caret", t => t.The_editors_element_is_a_text_area_reading_its_text_by_line_range_and_character_and_moving_its_caret());
        Flow.StepApart<MacTextElementsTests>("typing deleting and moving the caret tell VoiceOver what changed and where the caret went", t => t.Typing_deleting_and_moving_the_caret_tell_VoiceOver_what_changed_and_where_the_caret_went());
        Flow.StepApart<MacTextElementsTests>("the terminal's element reads its lines back refuses changes and tells new output alone", t => t.The_terminals_element_reads_its_lines_back_refuses_changes_and_tells_new_output_alone());
        Flow.StepApart<MacTextElementsTests>("a list's rows are its own children, in their order, and whatever is an element stays one", t => t.A_lists_rows_are_its_own_children_and_whatever_is_an_element_stays_one());
        Flow.StepApart<MacTextElementsTests>("a tree is an outline whose rows say their level, what is under them, whether they are open and which is chosen", t => t.A_tree_is_an_outline_of_rows());
        Flow.StepApart<MacTextElementsTests>("a list and a tree that gain a row tell their number of rows alone", t => t.A_list_that_gains_a_row_tells_their_number_alone());
        Flow.StepApart<MacTextElementsTests>("a step in a table tells the chosen cell with its column, and no move over letters", t => t.A_step_in_a_table_tells_the_chosen_cell());
        Flow.StepApart<MacTextElementsTests>("a key costs no more with VoiceOver's element on a long file than on a short one", t => t.A_key_costs_no_more_with_VoiceOvers_element_on_a_long_file_than_on_a_short_one());
    }

    private void The_editors_element_is_a_text_area_reading_its_text_by_line_range_and_character_and_moving_its_caret()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "NSAccessibility is macOS's");
        const string Third = "    int count = 10; // \U0001F469\u200D\U0001F4BB\n";
        const string Text = "class Shop\n{\n" + Third + "}\n";
        EditorRig rig = new(Text);
        using MacBridge.Pool pool = new();
        nint element = MacBridge.ElementOf(rig.Editor);

        Assert.True(MacBridge.ClassName(element) == MacTextElements.ClassName && MacBridge.String(MacBridge.Send(element, "accessibilityRole")) == "AXTextArea",
            $"Avalonia's element for the editor is a {MacBridge.ClassName(element)} whose role is {MacBridge.String(MacBridge.Send(element, "accessibilityRole"))}");
        Assert.True((int)MacBridge.Send(element, "accessibilityNumberOfCharacters") == Text.Length && MacBridge.String(MacBridge.Send(element, "accessibilityValue")) == Text,
            $"The element reads \"{MacBridge.String(MacBridge.Send(element, "accessibilityValue"))}\" of {(int)MacBridge.Send(element, "accessibilityNumberOfCharacters")} characters");
        int count = Text.IndexOf("count", StringComparison.Ordinal);
        MacBridge.NSRange line = MacBridge.RangeFor(element, "accessibilityRangeForLine:", 2);
        Assert.True(MacBridge.Send(element, "accessibilityLineForIndex:", count) == 2 && line == new MacBridge.NSRange(13, (nuint)Third.Length)
            && MacBridge.String(MacBridge.Send(element, "accessibilityStringForRange:", line)) == Third,
            $"\"count\" is on line {MacBridge.Send(element, "accessibilityLineForIndex:", count)}, whose range is {line}, reading \"{MacBridge.String(MacBridge.Send(element, "accessibilityStringForRange:", line))}\"");
        int emoji = Text.IndexOf("\U0001F469", StringComparison.Ordinal);
        Assert.True(MacBridge.RangeFor(element, "accessibilityRangeForIndex:", emoji + 3) == new MacBridge.NSRange((nuint)emoji, 5),
            $"The character holding the emoji's joiner is {MacBridge.RangeFor(element, "accessibilityRangeForIndex:", emoji + 3)}, where it should be the whole emoji at {emoji}");
        Assert.True(MacBridge.String(MacBridge.Send(MacBridge.Send(element, "accessibilityAttributedStringForRange:", new MacBridge.NSRange((nuint)count, 5)), "string")) == "count",
            "The attributed string of \"count\"'s range reads otherwise");
        Assert.True(MacBridge.RangeOf(element, "accessibilityVisibleCharacterRange") == new MacBridge.NSRange(0, (nuint)Text.Length),
            $"The visible range of a short file is {MacBridge.RangeOf(element, "accessibilityVisibleCharacterRange")}");

        rig.PlaceCaret(count);
        Ui.Settle();
        rig.Press("alt shift RIGHT");
        Assert.True(MacBridge.Send(element, "accessibilityInsertionPointLineNumber") == 2 && MacBridge.String(MacBridge.Send(element, "accessibilitySelectedText")) is "count" or "count "
            && MacBridge.RangeOf(element, "accessibilitySelectedTextRange").Location == (nuint)count,
            $"After choosing \"count\" the caret is on line {MacBridge.Send(element, "accessibilityInsertionPointLineNumber")}, the selection {MacBridge.RangeOf(element, "accessibilitySelectedTextRange")} reading \"{MacBridge.String(MacBridge.Send(element, "accessibilitySelectedText"))}\"");
        MacBridge.Send(element, "setAccessibilitySelectedTextRange:", new MacBridge.NSRange(6, 4));
        Ui.Settle();
        Assert.True(rig.Editor.AccessibleText.Selected is [var chosen] && rig.Text[chosen.Start..chosen.End] == "Shop",
            $"VoiceOver choosing \"Shop\" chose {string.Join(", ", rig.Editor.AccessibleText.Selected)}");
        MacBridge.Send(element, "setAccessibilitySelectedTextRange:", new MacBridge.NSRange((nuint)Text.IndexOf('}', StringComparison.Ordinal), 0));
        Ui.Settle();
        Assert.True(rig.Caret == Text.IndexOf('}', StringComparison.Ordinal) && MacBridge.Send(element, "accessibilityInsertionPointLineNumber") == 3,
            $"VoiceOver putting the caret before the closing brace put it at {rig.Caret}");

        MacBridge.CGRect first = MacBridge.FrameFor(element, new MacBridge.NSRange(0, 5));
        MacBridge.CGRect wider = MacBridge.FrameFor(element, new MacBridge.NSRange(0, 10));
        MacBridge.CGRect below = MacBridge.FrameFor(element, new MacBridge.NSRange((nuint)count, 5));
        Assert.True(first.Height > 0 && Math.Abs(wider.Width - (2 * first.Width)) < 1 && below.Y < first.Y - first.Height + 1 && below.X > first.X,
            $"\"class\" is drawn at {first}, \"class Shop\" at {wider} and \"count\" two lines below at {below}, where the screen's y grows upwards");
        MacBridge.CGPoint middle = new(below.X + (below.Width / 2), below.Y + (below.Height / 2));
        MacBridge.NSRange atMiddle = MacBridge.RangeAt(element, middle);
        Assert.True(atMiddle.Location >= (nuint)count && atMiddle.Location < (nuint)count + 5 && atMiddle.Length == 1,
            $"The character at the middle of \"count\" on the screen is {atMiddle}");

        Assert.True(MacBridge.Allows(element, "setAccessibilityValue:") && MacBridge.Allows(element, "setAccessibilitySelectedTextRange:"),
            "VoiceOver may not change the editor's text or choose a range of it");
        rig.Editor.IsReadOnly = true;
        Assert.True(!MacBridge.Allows(element, "setAccessibilityValue:") && !MacBridge.Allows(element, "setAccessibilitySelectedText:"),
            "VoiceOver may change a read-only editor's text");
    }

    private void A_lists_rows_are_its_own_children_and_whatever_is_an_element_stays_one()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "NSAccessibility is macOS's");
        ListBox inner = new() { ItemsSource = new[] { "one", "two" } };
        // A part is an element where the code says so.
        Border named = new() { Child = new Button { Content = "Inside" }, [AutomationProperties.NameProperty] = "Named", [AutomationProperties.IsControlElementOverrideProperty] = true };
        ListBox outer = new() { Items = { "first", new ListBoxItem { Content = inner }, new ListBoxItem { Content = named } } };
        Window window = new() { Content = outer, Width = 400, Height = 300 };
        window.Show();
        Ui.Settle();
        using MacBridge.Pool pool = new();
        nint list = MacBridge.ElementOf(outer), innerList = MacBridge.ElementOf(inner), group = MacBridge.ElementOf(named);

        nint[] rows = Children(list);
        Assert.Equal((string[])["first", "AXRow", "AXRow"], (string[])[Says(rows[0], "accessibilityTitle"), .. rows[1..].Select(row => Says(row, "accessibilityRole"))]);
        Assert.All(rows, row => Assert.Equal(list, MacBridge.Send(row, "accessibilityParent")));
        Assert.Equal((nint[])[innerList], Children(rows[1]));
        Assert.Equal((string[])["one", "two"], Children(innerList).Select(row => Says(row, "accessibilityTitle")));
        Assert.Equal((nint[])[group], Children(rows[2]));
        Assert.Equal((string[])["Inside"], Children(group).Select(each => Says(each, "accessibilityTitle")));
        window.Close();

        static string Says(nint element, string asked) => MacBridge.String(MacBridge.Send(element, asked)) ?? string.Empty;

        static nint[] Children(nint element) => All(MacBridge.Send(element, "accessibilityChildren"));
    }

    private void A_tree_is_an_outline_of_rows()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "NSAccessibility is macOS's");
        ObservableCollection<Row> shown = [new("folder", 0, true), new("inner", 1, true), new("b", 2), new("last", 0)];
        TreeList tree = new() { ItemsSource = shown, SelectedIndex = 1 };
        Window window = new() { Content = tree, Width = 400, Height = 300 };
        window.Show();
        Ui.Settle();
        using MacBridge.Pool pool = new();
        nint outline = MacBridge.ElementOf(tree);
        // One that comes later is made after the others, wherever it stands.
        shown.Insert(1, new Row("a", 1));
        Ui.Settle();

        Assert.Equal("AXOutline", MacBridge.String(MacBridge.Send(outline, "accessibilityRole")));
        nint[] rows = All(MacBridge.Send(outline, "accessibilityRows"));
        Assert.Equal(["AXRow"], rows.Select(row => MacBridge.String(MacBridge.Send(row, "accessibilityRole")) ?? string.Empty).Distinct());
        Assert.Equal("AXOutlineRow", MacBridge.String(MacBridge.Send(rows[0], "accessibilitySubrole")));
        Assert.Equal(new nint[] { 0, 1, 1, 2, 0 }, rows.Select(row => MacBridge.Send(row, "accessibilityDisclosureLevel")));
        Assert.Equal(new nint[] { 0, 1, 2, 3, 4 }, rows.Select(row => MacBridge.Send(row, "accessibilityIndex")));
        Assert.Equal(new nint[] { rows[2] }, All(MacBridge.Send(outline, "accessibilitySelectedRows")));
        Assert.Equal(new nint[] { rows[1], rows[2] }, All(MacBridge.Send(rows[0], "accessibilityDisclosedRows")));
        Assert.Empty(All(MacBridge.Send(rows[1], "accessibilityDisclosedRows")));
        Assert.Equal((rows[2], rows[0], 0), (MacBridge.Send(rows[3], "accessibilityDisclosedByRow"), MacBridge.Send(rows[1], "accessibilityDisclosedByRow"), MacBridge.Send(rows[4], "accessibilityDisclosedByRow")));
        Assert.True((byte)MacBridge.Send(rows[0], "isAccessibilityDisclosed") == 1 && (byte)MacBridge.Send(rows[1], "isAccessibilityDisclosed") == 0, "A row is told open that isn't, or shut that is open");
        window.Close();
    }

    private void A_step_in_a_table_tells_the_chosen_cell()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "NSAccessibility is macOS's");
        string folder = PathNames.Canonical(TestFolders.Create("cells-heard-"));
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        window.OpenFile(TestFolders.Write(folder, "list.csv", "Item,Count\nBread,2\nCheese,1\n"));
        Ui.WaitFor(() => window.EditorArea.ActiveGroup.Table?.Table is not null, "the table");
        CellGrid grid = window.EditorArea.ActiveGroup.Table!;
        using MacBridge.Pool pool = new();
        nint element = MacBridge.ElementOf(grid);
        // A reader has read it, before which nothing is told.
        Assert.Contains("Cheese", MacBridge.String(MacBridge.Send(element, "accessibilityValue")), StringComparison.Ordinal);
        List<MacTextElements.Told> told = [];
        EventHandler<MacTextElements.Told> heard = (_, said) => told.Add(said);
        MacTextElements.Posted += heard;
        try
        {
            grid.Focus();
            grid.Choose((0, 0), (0, 0));
            foreach ((string key, string cell) in new[] { ("RIGHT", "2, Count"), ("DOWN", "1, Count"), ("LEFT", "Cheese, Item") })
            {
                Ui.Press(window, key);
                Ui.WaitFor(() => (Announcer.Of(window)!.Region as LiveText)?.Text == cell, $"\"{cell}\" told after {key}");
            }
            Assert.DoesNotContain(told, said => said.Element == element);
        }
        finally
        {
            MacTextElements.Posted -= heard;
            window.Close();
        }
    }

    private void A_list_that_gains_a_row_tells_their_number_alone()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "NSAccessibility is macOS's");
        foreach (ListBox list in new[] { new ListBox(), new TreeList() })
        {
            ObservableCollection<Row> shown = [new("a", 0), new("b", 0)];
            list.ItemsSource = shown;
            Window window = new() { Content = list, Width = 400, Height = 300 };
            window.Show();
            Ui.Settle();
            using MacBridge.Pool pool = new();
            nint element = MacBridge.ElementOf(list);
            Assert.Equal(2, All(MacBridge.Send(element, "accessibilityChildren")).Length);
            List<(nint Element, string What)> told = [];
            Action<nint, string> hears = (holds, what) => told.Add((holds, what));
            MacRows.Told += hears;
            shown.Insert(0, new Row("first", 0));
            Ui.Settle();
            MacRows.Told -= hears;
            Assert.Contains((element, MacRows.RowsChanged), told);
            Assert.Equal(3, All(MacBridge.Send(element, "accessibilityChildren")).Length);
            window.Close();
        }
    }

    private static nint[] All(nint among) => [.. Enumerable.Range(0, among == 0 ? 0 : (int)MacBridge.Send(among, "count")).Select(i => MacBridge.Send(among, "objectAtIndex:", i))];

    private sealed record Row(string Name, int Depth, bool Expands = false) : ITreeRow
    {
        public bool IsExpanded => Expands;

        public override string ToString() => Name;
    }

    private void Typing_deleting_and_moving_the_caret_tell_VoiceOver_what_changed_and_where_the_caret_went()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "NSAccessibility is macOS's");
        EditorRig rig = new("int total;\nreturn total;\n");
        using MacBridge.Pool pool = new();
        nint element = MacBridge.ElementOf(rig.Editor);
        List<MacTextElements.Told> told = [];
        EventHandler<MacTextElements.Told> heard = (_, said) =>
        {
            if (said.Element == element)
            {
                told.Add(said);
            }
        };
        MacTextElements.Posted += heard;
        try
        {
            rig.PlaceCaret(4);
            Ui.Settle();
            told.Clear();
            rig.Type("x");
            Assert.True(told is [{ Notification: "AXValueChanged", Change: MacTextElements.Change.Edit, Edits: [{ Kind: MacTextElements.EditKind.Typing, Text: "x" }] },
                { Notification: "AXSelectedTextChanged", Change: MacTextElements.Change.Edit }],
                $"Typing \"x\" told {Said(told)}");

            told.Clear();
            rig.Press("BACK_SPACE");
            Assert.True(told is [{ Notification: "AXValueChanged", Edits: [{ Kind: MacTextElements.EditKind.Delete, Text: "x" }] }, { Notification: "AXSelectedTextChanged" }],
                $"Deleting \"x\" told {Said(told)}");

            told.Clear();
            rig.Press("RIGHT");
            Assert.True(told is [{ Notification: "AXSelectedTextChanged", Change: MacTextElements.Change.SelectionMove, Direction: MacTextElements.Direction.Next, Granularity: MacTextElements.Granularity.Character }],
                $"Moving right told {Said(told)}");
            told.Clear();
            rig.Press("DOWN");
            Assert.True(told is [{ Change: MacTextElements.Change.SelectionMove, Direction: MacTextElements.Direction.Next, Granularity: MacTextElements.Granularity.Line }],
                $"Moving down told {Said(told)}");
            told.Clear();
            rig.Press("shift LEFT");
            Assert.True(told is [{ Change: MacTextElements.Change.SelectionExtend, Direction: MacTextElements.Direction.Previous, Granularity: MacTextElements.Granularity.Character }],
                $"Choosing a character to the left told {Said(told)}");

            told.Clear();
            rig.PlaceCaret(rig.Text.IndexOf("total;", StringComparison.Ordinal));
            Ui.Settle();
            rig.Press("alt shift RIGHT");
            told.Clear();
            rig.Type("sum");
            Assert.True(told.Where(t => t.Notification == "AXValueChanged").SelectMany(t => t.Edits).ToList() is [{ Kind: MacTextElements.EditKind.Delete, Text: var gone }, { Kind: MacTextElements.EditKind.Typing, Text: "s" }, ..] && gone.StartsWith("total", StringComparison.Ordinal),
                $"Typing over \"total\" told {Said(told)}");
        }
        finally
        {
            MacTextElements.Posted -= heard;
        }
    }

    private void The_terminals_element_reads_its_lines_back_refuses_changes_and_tells_new_output_alone()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "NSAccessibility is macOS's");
        TerminalSession session = new(40, 5);
        TerminalView view = new() { Session = session };
        Window window = new() { Width = 500, Height = 200, Content = view };
        AutomationProperties.SetName(view, "Local");
        window.Show();
        using MacBridge.Pool pool = new();
        List<MacTextElements.Told> told = [];
        EventHandler<MacTextElements.Told> heard = (_, said) => told.Add(said);
        MacTextElements.Posted += heard;
        try
        {
            Ui.Settle();
            nint element = MacBridge.ElementOf(view);
            session.Say("$ ls\r\nREADME.md  src\r\n$ ");
            Ui.Settle();
            AccessibleText text = view.AccessibleText;
            string all = text.Read(0, text.Length);
            Assert.True(MacBridge.String(MacBridge.Send(element, "accessibilityValue")) == all && all.StartsWith("$ ls\nREADME.md  src\n$", StringComparison.Ordinal),
                $"The terminal's element reads \"{MacBridge.String(MacBridge.Send(element, "accessibilityValue"))}\", its text \"{all}\"");
            MacBridge.NSRange second = MacBridge.RangeFor(element, "accessibilityRangeForLine:", 1);
            Assert.True(MacBridge.String(MacBridge.Send(element, "accessibilityStringForRange:", second)) == "README.md  src\n",
                $"The terminal's second line is {second}, reading \"{MacBridge.String(MacBridge.Send(element, "accessibilityStringForRange:", second))}\"");
            Assert.True(MacBridge.Send(element, "accessibilityInsertionPointLineNumber") == 2, $"The cursor reads on line {MacBridge.Send(element, "accessibilityInsertionPointLineNumber")}");
            Assert.True(!MacBridge.Allows(element, "setAccessibilityValue:") && MacBridge.Allows(element, "setAccessibilitySelectedTextRange:"),
                "VoiceOver may change the terminal's text, or may not choose a range of it");

            told.Clear();
            session.Say("c");
            Ui.Settle();
            Assert.True(told.Where(t => t.Element == element && t.Notification == "AXValueChanged").SelectMany(t => t.Edits).ToList() is [{ Text: var echoed }] && echoed.Trim() == "c",
                $"A character the shell echoed after its prompt told {Said(told)}");
            told.Clear();
            session.Say("a");
            Ui.Settle();
            Assert.True(told.Where(t => t.Element == element && t.Notification == "AXValueChanged").SelectMany(t => t.Edits).ToList() is [{ Kind: MacTextElements.EditKind.Typing, Text: "a" }],
                $"A character the shell echoed told {Said(told)}");
            told.Clear();
            session.Say("t notes\r\nfirst note\r\n$ ");
            Ui.Settle();
            Assert.True(told.Where(t => t.Element == element && t.Notification == "AXValueChanged").SelectMany(t => t.Edits).ToList() is [{ Kind: MacTextElements.EditKind.Insert, Text: var output }]
                && output.Contains("first note", StringComparison.Ordinal) && !output.Contains("README", StringComparison.Ordinal),
                $"New output told {Said(told)}, where it should tell what came alone");
        }
        finally
        {
            MacTextElements.Posted -= heard;
            window.Close();
        }
    }

    private void A_key_costs_no_more_with_VoiceOvers_element_on_a_long_file_than_on_a_short_one()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "NSAccessibility is macOS's");
        using MacBridge.Pool pool = new();
        long small = EditorRig.KeyBytes(40, Reads), large = EditorRig.KeyBytes(40_000, Reads);
        TestContext.Current.TestOutputHelper?.WriteLine($"With VoiceOver's element, a key and what it told allocated {small:N0} bytes on the UI thread in 40 lines, {large:N0} in 40,000");
        Assert.True(large - small < 8 * 1024, $"A key with VoiceOver's element allocated {large:N0} bytes on the UI thread in 40,000 lines against {small:N0} in 40: the text was read whole");

        static void Reads(EditorRig rig) =>
            Assert.True(MacBridge.String(MacBridge.Send(MacBridge.ElementOf(rig.Editor), "accessibilityValue"))?.Length == rig.Text.Length, "The element read none of the text");
    }

    private static string Said(IEnumerable<MacTextElements.Told> told) =>
        string.Join("; ", told.Select(t => $"{t.Notification} {t.Change} {t.Direction} {t.Granularity} [{string.Join(", ", t.Edits.Select(e => $"{e.Kind} \"{e.Text}\""))}]"));
}
