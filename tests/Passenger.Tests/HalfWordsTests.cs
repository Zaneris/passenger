using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Input.TextInput;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Tables;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>#3745: a word that an input method still composes as the keys leave its field is typed there as it stands, never thrown away nor typed where the keys go.</summary>
public sealed class HalfWordsTests
{
    private const string Half = "にほ";

    [AvaloniaFact]
    public void A_half_composed_word_is_typed_where_it_was_begun_as_the_keys_leave_for_another_field_or_window()
    {
        string folder = PathNames.Canonical(TestFolders.Create("half-words-"));
        string file = TestFolders.Write(folder, "words.txt", "a");
        MainWindow window = Ui.OpenFolder(folder, languageServer: false, autosaves: false), other = Ui.OpenFolder(TestFolders.Create("half-words-"), languageServer: false, autosaves: false);
        try
        {
            window.OpenFile(file);
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            TextBox filter = Filter(window), elsewhere = Filter(other);
            string Written() => editor.Document.Snapshot.ToString();

            Ui.Click(editor);
            Ui.Run(window, EditorActions.TextEnd);
            Compose(editor);
            Ui.Click(filter);
            Assert.Equal(("a" + Half, string.Empty, true), (Written(), filter.Text ?? string.Empty, filter.IsFocused));

            Compose(filter);
            Ui.Click(editor);
            Assert.Equal((Half, "a" + Half), (filter.Text, Written()));

            // One step of Undo, as a word composed to its end is.
            Ui.Run(window, EditorActions.Undo);
            Assert.Equal("a", Written());

            Ui.Run(window, EditorActions.TextEnd);
            Compose(editor);
            other.Activate();
            Ui.Click(elsewhere);
            Assert.Equal(("a" + Half, string.Empty), (Written(), elsewhere.Text ?? string.Empty));
            other.KeyTextInput("b");
            window.Activate();
            Ui.Click(editor);
            Assert.Equal(("a" + Half, "b"), (Written(), elsewhere.Text));

            // A cell takes its text as the keys leave it, so the word has to be in it by then.
            window.OpenFile(TestFolders.Write(folder, "Strings.resx", "<root>\n  <data name=\"Greeting\" xml:space=\"preserve\">\n    <value>Hello</value>\n  </data>\n</root>\n"));
            Ui.WaitFor(() => window.EditorArea.ActiveGroup.Table?.Table is not null, "the resource's table");
            CellGrid grid = window.EditorArea.ActiveGroup.Table!;
            Ui.Click(grid, grid.SortArrow(1).Center + new Vector(-20, ListRow.Height));
            window.KeyTextInput("x");
            Compose(grid.Writing!);
            Ui.Click(filter);
            Assert.Contains($"<value>x{Half}</value>", window.EditorArea.Active!.Text.Snapshot.ToString(), StringComparison.Ordinal);
        }
        finally
        {
            other.Close();
            window.Close();
        }
    }

    private static TextBox Filter(MainWindow window) => window.ExplorerView.GetVisualDescendants().OfType<TextBox>().First(box => box.IsEffectivelyVisible);

    /// <summary>What the platform's input method does with the field that has the keys, half a word in.</summary>
    private static void Compose(InputElement field)
    {
        Assert.True(field.IsFocused, "The field to compose in hasn't the keys");
        TextInputMethodClientRequestedEventArgs asked = new() { RoutedEvent = InputElement.TextInputMethodClientRequestedEvent };
        field.RaiseEvent(asked);
        asked.Client!.SetPreeditText(Half, null);
        Ui.Settle();
    }
}
