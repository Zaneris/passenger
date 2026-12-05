using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Editors;
using Passenger.App.Navigation;
using Passenger.Editor;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>The navigation bar over an editor, as a person uses it: it names where the caret rests in the file's outline
/// (a C# file's from its own parse, with no language server), each part listing what stands beside it to go to, by the
/// pointer and by the keys; Jump to Navigation Bar and Previous Region give it the keys, and with the setting off it is
/// gone, the action listing the caret's part itself; a JSON file of one line's bar follows the caret's column.</summary>
[SameOnEverySystem]
public sealed class NavigationBarTests : IDisposable
{
    private const string Cart = "namespace Contoso.Shop;\n\npublic sealed class Cart\n{\n    private readonly List<string> lines = [];\n\n"
        + "    public Cart(string customer)\n    {\n        Customer = customer;\n    }\n\n    public string Customer { get; }\n\n"
        + "    public void Add(string product, int quantity)\n    {\n        lines.Add(product);\n    }\n\n"
        + "    public bool Remove(string product) => lines.Remove(product);\n}\n\npublic sealed record CartLine(string Product, decimal Price);\n\n"
        + "public enum PaymentMethod\n{\n    Card,\n}\n";

    /// <summary>The line (from zero) between Add and Remove, and Remove's.</summary>
    private const int BetweenMembers = 17;
    private const int RemoveLine = 18;

    private readonly string folder = TestFolders.Create("navigation-bar-");

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>The navigation bar names the namespace, type and member the caret rests in, each part listing what
    /// stands beside it to go to, goes while the file declares nothing (Jump to Navigation Bar saying so) and comes as it
    /// declares again, Jump to Navigation Bar gives it the keys, and over a JSON file of one line it follows the caret's
    /// column.</summary>
    [AvaloniaFact]
    public void The_navigation_bar_names_where_the_caret_rests_and_takes_the_keys_to_go_along_it()
    {
        Flow.StepApart<NavigationBarTests>("the bar names the namespace, type and member the caret rests in, each part lists what stands beside it to go to, and it goes as the file declares nothing and comes as it declares again", t => t.The_bar_names_the_namespace_type_and_member_the_caret_rests_in_each_part_lists_what_stands_beside_it_and_it_comes_as_an_emptied_file_declares_again());
        Flow.StepApart<NavigationBarTests>("Jump to Navigation Bar gives it the keys to move along it and open a list, and with the bar off lists the caret's part itself", t => t.Jump_to_Navigation_Bar_gives_it_the_keys_to_move_along_it_and_open_a_list_and_with_the_bar_off_lists_the_caret_s_part_itself());
        Flow.StepApart<NavigationBarTests>("in a JSON file of one line the bar names the element the caret is in by its column, following it along the line", t => t.In_a_JSON_file_of_one_line_the_bar_names_the_element_the_caret_is_in_by_its_column_following_it_along_the_line());
    }

    /// <summary>A minified JSON file, its two hundred objects on one line: the bar names the object and key the caret is in,
    /// found by the caret's column, and follows it to another along the line (#2691). Its symbols are the JSON server's, so
    /// it skips without Node.js.</summary>
    private void In_a_JSON_file_of_one_line_the_bar_names_the_element_the_caret_is_in_by_its_column_following_it_along_the_line()
    {
        WebLanguagesTests.SkipWithoutNode();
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
        }
        finally
        {
            window.Close();
        }
    }

    private void The_bar_names_the_namespace_type_and_member_the_caret_rests_in_each_part_lists_what_stands_beside_it_and_it_comes_as_an_emptied_file_declares_again()
    {
        (MainWindow window, CodeEditor editor, NavigationBar bar) = OpenCart();
        try
        {
            Assert.Equal(["Contoso.Shop", "Cart", "Add(string, int)"], bar.Shown);
            Assert.False(bar.ListsMore, "With the caret in Add, the bar still offers a list of what Add holds, which is nothing");
            Assert.True(AutomationProperties.GetName(bar.Buttons[2]) == "Add(string, int), method",
                $"A screen reader hears the member's part as \"{AutomationProperties.GetName(bar.Buttons[2])}\", not by its name and kind");
            Button[] made = [.. bar.Buttons];
            Ui.Press(window, "RIGHT");
            Ui.Press(window, "LEFT");
            Assert.True(bar.Buttons.SequenceEqual(made), "A key moving the caret within Add made the bar's parts again");

            Ui.Click(bar.Buttons[2]);
            SymbolPopup beside = Assert.IsType<SymbolPopup>(window.Popup);
            Ui.WaitFor(() => beside.IsSettled, "Add's fellow members");
            Assert.Equal("Members of Cart", beside.Title.English);
            Assert.True(beside.Selected?.Name == "Add(string, int)", $"The member's list opened on {beside.Selected?.Name}, not on the member the caret is in");
            Ui.Press(window, "Escape");

            editor.GoTo(new TextPosition(BetweenMembers, 0));
            Ui.Settle();
            Assert.Equal(["Contoso.Shop", "Cart"], bar.Shown);
            Assert.True(bar.ListsMore, "Between Cart's members, the bar offers no list of them");
            Assert.True(bar.Buttons[1] == made[1], "The caret leaving Add for its type made the type's part again");

            Ui.Click(bar.Buttons[1]);
            SymbolPopup types = Assert.IsType<SymbolPopup>(window.Popup);
            Ui.WaitFor(() => types.IsSettled, "the namespace's types");
            Assert.Equal("In Contoso.Shop", types.Title.English);
            Assert.Equal(["Cart", "CartLine", "PaymentMethod"], types.Rows.Select(r => r.Name));
            Assert.True(types.Selected?.Name == "Cart", $"The type's list opened on {types.Selected?.Name}, not on the type the caret is in");
            Ui.Press(window, "Escape");
            Assert.Null(window.Popup);
            Assert.True(editor.IsKeyboardFocusWithin, "Given up, a list the pointer opened left the editor without the keys");

            Ui.Click(bar.Buttons[^1]);
            SymbolPopup members = Assert.IsType<SymbolPopup>(window.Popup);
            Ui.WaitFor(() => members.IsSettled, "Cart's members");
            Assert.Equal("Members of Cart", members.Title.English);
            Assert.Equal(["lines", "Cart(string)", "Customer", "Add(string, int)", "Remove(string)"], members.Rows.Select(r => r.Name));
            window.KeyTextInput("Rem");
            Ui.WaitFor(() => members.IsSettled && members.Rows.Count == 1, () => $"Cart's members narrowed to Remove, not {string.Join(", ", members.Rows.Select(r => r.Name))}");
            Ui.Press(window, "Enter");
            Assert.Null(window.Popup);
            Assert.True(editor.CaretPosition.Line == RemoveLine, $"Remove chosen, the caret went to line {editor.CaretPosition.Line + 1}, not Remove's");
            Assert.True(editor.IsKeyboardFocusWithin, "A member chosen from the bar's list left the editor without the keys");
            Ui.WaitFor(() => bar.Shown.Count == 3 && bar.Shown[2] == "Remove(string)", () => $"the bar following the caret to Remove, not {string.Join(" › ", bar.Shown)}");

            editor.Select(new TextRange(0, editor.Document.Snapshot.Length));
            Ui.Press(window, "BACKSPACE");
            Ui.WaitFor(() => !bar.Bar.IsVisible, "the bar gone once the file declares nothing");
            Assert.Null(window.Actions.Run(AppActions.JumpToNavigationBar)?.Shown);
            Ui.WaitFor(() => window.Status == Refusals.DeclaresNothing("Cart.cs").Shown, () => $"Jump to Navigation Bar in a file declaring nothing saying why, not '{window.Status}'");
            window.KeyTextInput("record Order;");
            Ui.WaitFor(() => bar.Bar.IsVisible && bar.Shown.SequenceEqual(["Order"]),
                () => $"the bar back naming the record typed into the emptied file, not {(bar.Bar.IsVisible ? string.Join(" › ", bar.Shown) : "hidden")}");

            // With no part holding the caret, the bar's one button names what it lists: the file's top level, by the file's name.
            Ui.Press(window, "HOME");
            Ui.Press(window, "ENTER");
            Ui.Press(window, "UP");
            Ui.WaitFor(() => bar.Shown.Count == 0 && bar.ListsMore, () => $"the bar listing the file's top with the caret above the record, not {string.Join(" › ", bar.Shown)}");
            string?[] read = [.. bar.Buttons.Select(b => b.GetVisualDescendants().OfType<TextBlock>().LastOrDefault(t => t.IsVisible)?.Text)];
            Assert.True(read is ["Cart.cs"], $"Alone on the bar, the button listing the file's top reads [{string.Join(", ", read)}], a mark of nothing, not the file's name");
        }
        finally
        {
            window.Close();
        }
    }

    private void Jump_to_Navigation_Bar_gives_it_the_keys_to_move_along_it_and_open_a_list_and_with_the_bar_off_lists_the_caret_s_part_itself()
    {
        (MainWindow window, CodeEditor editor, NavigationBar bar) = OpenCart();
        try
        {
            Assert.Null(window.Actions.Run(AppActions.JumpToNavigationBar)?.Shown);
            Ui.Settle();
            Assert.True(bar.Buttons[^1].IsKeyboardFocusWithin, "Jump to Navigation Bar left the bar's last part without the keys");
            Ui.Press(window, "LEFT");
            Assert.True(bar.Buttons[1].IsKeyboardFocusWithin, "Left in the bar did not move the keys to the type's part");
            Ui.Press(window, "DOWN");
            SymbolPopup types = Assert.IsType<SymbolPopup>(window.Popup);
            Ui.WaitFor(() => types.IsSettled, "the namespace's types");
            Assert.Equal("In Contoso.Shop", types.Title.English);
            Ui.Press(window, "Escape");
            Assert.Null(window.Popup);
            Assert.True(bar.Buttons[1].IsKeyboardFocusWithin, "Given up, a list the keys opened did not give the keys back to its part");
            Ui.Press(window, "Escape");
            Assert.True(editor.IsKeyboardFocusWithin, "Escape in the bar did not give the editor the keys back");

            Assert.Null(window.Actions.Run(AppActions.PreviousRegion)?.Shown);
            Ui.Settle();
            Assert.True(bar.Bar.IsKeyboardFocusWithin, "Previous Region from the editor passed over the bar above it");
            Ui.Press(window, "Escape");

            window.ApplySettings(window.Settings with { ShowNavigationBar = false });
            Ui.Settle();
            Assert.False(bar.Bar.IsVisible, "With the setting off, the bar still shows over the editor");
            Assert.Null(window.Actions.Run(AppActions.JumpToNavigationBar)?.Shown);
            Ui.WaitFor(() => window.Popup is SymbolPopup { IsSettled: true }, "the caret's part's list");
            SymbolPopup members = (SymbolPopup)window.Popup!;
            Assert.Equal("Members of Cart", members.Title.English);
            Assert.True(members.Selected?.Name == "Add(string, int)", $"The list of {string.Join(", ", members.Rows.Select(r => r.Name))} opened on {members.Selected?.Name}, not on the member the caret is in, at line {editor.CaretPosition.Line + 1}");
            Ui.Press(window, "Escape");

            window.ApplySettings(window.Settings with { ShowNavigationBar = true });
            Ui.WaitFor(() => bar.Bar.IsVisible && bar.Shown.Count == 3, () => $"the bar back, naming Add, not {string.Join(" › ", bar.Shown)}");
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A window on Cart.cs with no language server, the caret in Add and the bar naming it.</summary>
    private (MainWindow Window, CodeEditor Editor, NavigationBar Bar) OpenCart()
    {
        string path = Path.Combine(folder, "Cart.cs");
        File.WriteAllText(path, Cart);
        MainWindow window = Ui.OpenFolder(folder, languageServer: false);
        Assert.Null(window.OpenFile(path));
        CodeEditor editor = window.EditorArea.CodeEditor;
        NavigationBar bar = window.EditorArea.ActiveGroup.Navigation;
        Ui.PlaceAfter(editor, "lines.Add(");
        editor.Focus();
        Ui.WaitFor(() => bar.Shown.Count == 3, () => $"the path to Add, not {string.Join(" › ", bar.Shown)}");
        return (window, editor, bar);
    }
}
