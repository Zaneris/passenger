using System.Globalization;
using System.IO.Compression;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Database;
using Passenger.App.Settings;
using Passenger.App.Tables;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Xaml.Localization;

namespace Passenger.Tests;

/// <summary>CSV, TSV and Excel files open as tables: their cells in rows and columns under a header, a CSV's Text a click
/// away and its edits in the Table, a workbook's sheets chosen above it with their numbers as Excel formats them, and the
/// chosen cells copied as Excel copies them.</summary>
public sealed class TablesTests : IDisposable
{
    private readonly string folder = TestFolders.Create("tables-");

    public void Dispose() => TestFolders.Delete(folder);

    /// <summary>A CSV, a .resx and an XLIFF file open as tables: a CSV under its first row's names, its text's edits
    /// showing in the table and an empty one's header raising no error, a .resx's cells and keys and an XLIFF's targets
    /// written as ResourceFiles writes them, and rows sorted by a column's title both ways and back leaving the file as
    /// it was.</summary>
    [AvaloniaFact]
    public void A_CSV_a_resx_and_an_XLIFF_file_open_as_tables_whose_edits_write_the_file_as_written()
    {
        Flow.StepApart<TablesTests>("a CSV opens as its table under its first row's names and its Text edits show in the Table", t => t.A_CSV_opens_as_its_table_under_its_first_rows_names_and_its_Text_edits_show_in_the_Table());
        Flow.StepApart<TablesTests>("a .resx opens as a table of its keys whose cells written and keys added change its text as ResourceFiles writes it", t => t.A_resx_opens_as_a_table_of_its_keys_whose_cells_written_and_keys_added_change_its_text_as_ResourceFiles_writes_it());
        Flow.StepApart<TablesTests>("an XLIFF file's units open as a table whose target written is translated as ResourceFiles writes it", t => t.An_XLIFF_files_units_open_as_a_table_whose_target_written_is_translated_as_ResourceFiles_writes_it());
        Flow.StepApart<TablesTests>("a table's rows sort by a column's title numbers and dates by value both ways and back leaving the file as it was", t => t.A_tables_rows_sort_by_a_columns_title_numbers_and_dates_by_value_both_ways_and_back_leaving_the_file_as_it_was());
        Flow.StepApart<TablesTests>("the pointer over an empty CSV's header finds no column edge and raises no error", t => t.The_pointer_over_an_empty_CSVs_header_finds_no_column_edge_and_raises_no_error());
    }

    /// <summary>A workbook shows each sheet as Excel formats its numbers and is never written, showing its new cells
    /// once another program saves it again, or alone in the table's place why it can't be read; keys choose a range of
    /// cells that Copy writes as tab-separated lines, and Find searches the table's cells.</summary>
    [AvaloniaFact]
    public void A_workbook_shows_its_sheets_as_tables_never_written_and_its_cells_are_copied_and_found()
    {
        Flow.StepApart<TablesTests>("a workbook shows each sheet with its numbers formatted as Excel shows them and is never written", t => t.A_workbook_shows_each_sheet_with_its_numbers_formatted_as_Excel_shows_them_and_is_never_written());
        Flow.StepApart<TablesTests>("a workbook saved again by another program shows its new cells or why not alone and no text's storage in the status bar", t => t.A_workbook_saved_again_by_another_program_shows_its_new_cells_or_why_not_alone_and_no_texts_storage_in_the_status_bar());
        Flow.StepApart<TablesTests>("keys choose a range of cells that Copy writes as tab separated lines and a screen reader reads each row's cells", t => t.Keys_choose_a_range_of_cells_that_Copy_writes_as_tab_separated_lines_and_a_screen_reader_reads_each_rows_cells());
        Flow.StepApart<TablesTests>("a column named as a secret is painted over in an agent's picture under its title", t => t.A_column_named_as_a_secret_is_painted_over_in_an_agents_picture_under_its_title());
        Flow.StepApart<TablesTests>("Find searches the table's cells and enter walks them not the text under it", t => t.Find_searches_the_tables_cells_and_enter_walks_them_not_the_text_under_it());
        Flow.StepApart<TablesTests>("a table's columns are fitted again to its dates as the language changes but one sized by its edge", t => t.A_tables_columns_are_fitted_again_to_its_dates_as_the_language_changes_but_one_sized_by_its_edge());
    }

    /// <summary>A database's dates read longer or shorter in another language: their column is as wide as in a table opened
    /// in it, and a column a person sized is as they left it.</summary>
    private void A_tables_columns_are_fitted_again_to_its_dates_as_the_language_changes_but_one_sized_by_its_edge()
    {
        DatabaseRows rows = new(["Due", "Paid"], [.. Enumerable.Range(5, 4).Select(day => new object?[] { new DateTime(2026, 10, day, 21, 12, 0), new DateTime(2026, 11, day, 21, 12, 0) })]);
        CellGrid grid = new() { Table = rows };
        Window window = new() { Width = 700, Height = 200, Content = grid };
        window.Show();
        Ui.Settle();
        try
        {
            Point edge = grid.SortArrow(1).Center + new Vector(14, 0);
            Ui.Drag(window, grid.TranslatePoint(edge, window)!.Value, grid.TranslatePoint(edge + new Vector(60, 0), window)!.Value);
            double sized = Wide(grid, 1);
            HashSet<double> fitted = [Wide(grid, 0)];
            foreach (string tag in (string[])["hi", "tr", "ja", "de"])
            {
                UiLanguage.Put(UiLanguage.Of(tag, LanguageSetting.Carried)!);
                Ui.Settle();
                CellGrid opened = new() { Table = rows };
                Window beside = new() { Width = 700, Height = 200, Content = opened };
                beside.Show();
                Ui.Settle();
                fitted.Add(Wide(opened, 0));
                Assert.True(Alike(Wide(grid, 0), Wide(opened, 0)) && Alike(Wide(grid, 1), sized),
                    $"In {tag} the dates' columns are {Wide(grid, 0):0} and, sized to {sized:0}, {Wide(grid, 1):0} wide, where a table opened in it fits them in {Wide(opened, 0):0}");
                beside.Close();
            }
            Assert.True(fitted.Count > 1, "The dates read as long in every language, so no column was fitted anew");
        }
        finally
        {
            UiLanguage.Put(LanguageSetting.InForce(null));
            window.Close();
        }

        // Told apart by where the columns begin, whose sums round otherwise beside a first column of another width.
        static bool Alike(double one, double other) => Math.Abs(one - other) < 0.01;

        static double Wide(CellGrid grid, int column) => grid.SortArrow(column).X - (column == 0 ? 0 : grid.SortArrow(column - 1).X);
    }

    private void A_CSV_opens_as_its_table_under_its_first_rows_names_and_its_Text_edits_show_in_the_Table()
    {
        string path = Path.Combine(folder, "people.csv");
        File.WriteAllText(path, "Name,City,Note,Total\nAda,London,\"Wrote the \"\"first\"\" program\",\"1,234.50\"\nAlan,\"Wilmslow, Cheshire\",\"two\nlines\",980\n");
        MainWindow window = Open(path);

        CellGrid grid = Grid(window);
        Table table = grid.Table!;
        Assert.Equal(["Name", "City", "Note", "Total"], Enumerable.Range(0, table.ColumnCount).Select(table.Header));
        Assert.True(table.RowCount == 2, $"The header row should not be a row of the table, but it has {table.RowCount} rows");
        Assert.Equal("Wrote the \"first\" program", table.Cell(0, 2));
        Assert.Equal("Wilmslow, Cheshire", table.Cell(1, 1));
        Assert.Equal("two\nlines", table.Cell(1, 2));
        Assert.True(table.IsNumber(0, 3) && table.IsNumber(1, 3),
            "A number quoted for its thousands' commas should be drawn against the cell's right edge as an unquoted one is, as Excel reads both");
        Assert.False(table.IsNumber(1, 1), "Text that happens to be quoted should stay text");

        Ui.Click(Named(window, "ShowText"));
        Assert.Null(window.EditorArea.ActiveGroup.Table);
        Assert.True(window.EditorArea.CodeEditor.IsFocused, "Text should give the editor the focus, so typing edits the file");
        Ui.Type(window, "Z", "Z");

        Ui.Click(Named(window, "ShowTable"));
        Ui.WaitFor(() => Grid(window).Table?.Header(0) == "ZName", "the Table to show the header the Text was given");
        Assert.True(Grid(window).IsFocused, "The Table should take the focus back, so the keys move among its cells");
        window.Close();
    }

    /// <summary>A .resx opens as a table of its keys, values and comments, written in place as ResourceFiles writes them:
    /// a value written over, a key made in the row standing for a new one and given its value, a name another key has
    /// refused saying why, a key taken out from the menu, each one edit Undo takes back, the XML a click away.</summary>
    private void A_resx_opens_as_a_table_of_its_keys_whose_cells_written_and_keys_added_change_its_text_as_ResourceFiles_writes_it()
    {
        string path = Path.Combine(folder, "Strings.resx");
        const string Text = """
            <?xml version="1.0" encoding="utf-8"?>
            <root>
              <resheader name="resmimetype">
                <value>text/microsoft-resx</value>
              </resheader>
              <data name="Greeting" xml:space="preserve">
                <value>Hello</value>
                <comment>On the first page</comment>
              </data>
              <data name="Title" xml:space="preserve">
                <value>Shop</value>
              </data>
            </root>

            """;
        File.WriteAllText(path, Text);
        MainWindow window = Open(path);
        CellGrid grid = Grid(window);
        Table table = grid.Table!;
        Assert.Equal(["Name", "Value", "Comment"], Enumerable.Range(0, table.ColumnCount).Select(table.Header));
        Assert.Equal([("Greeting", "Hello", "On the first page", "1"), ("Title", "Shop", "", "2"), ("", "", "", "+")],
            Enumerable.Range(0, table.RowCount).Select(row => (table.Cell(row, 0), table.Cell(row, 1), table.Cell(row, 2), table.RowLabel(row))));
        Assert.Equal("2 rows × 3 columns", Size(window));
        Point Cell(int row, int column) => grid.SortArrow(column).Center + new Vector(-20, ListRow.Height * (row + 1));
        string expected = Text;
        ResourceEntry EntryOf(string text, string key) => ResourceFiles.Parse(path, string.Empty, ResourceFormat.Resx, text).Entry(key)!;
        string Shown() => window.EditorArea.Active!.Text.Snapshot.ToString();

        Ui.Click(grid, Cell(0, 1));
        Ui.Press(window, "ENTER");
        TextBox box = grid.Writing ?? throw new Xunit.Sdk.XunitException("Enter on a value opened no box to write it in");
        Assert.Equal("Hello", box.Text);
        Assert.True(box.IsFocused, "The cell's box did not take the keys");
        box.SelectAll();
        window.KeyTextInput("Hello & welcome");
        Ui.Press(window, "ENTER");
        expected = ResourceFiles.WithValue(expected, EntryOf(expected, "Greeting"), "Hello & welcome")!;
        Assert.Equal(expected, Shown());
        Ui.WaitFor(() => grid.Table?.Cell(0, 1) == "Hello & welcome", "the table read again with the value written");
        Assert.Equal((1, 1), grid.Caret);

        Ui.Click(grid, Cell(2, 0));
        window.KeyTextInput("Farewell");
        Assert.Equal("Farewell", grid.Writing?.Text);
        Ui.Press(window, "ENTER");
        expected = ResourceFiles.WithEntry(expected, "Farewell", string.Empty)!;
        Assert.Equal(expected, Shown());
        Ui.WaitFor(() => grid.Table?.RowCount == 4 && grid.Table.Cell(2, 0) == "Farewell", "the key made in the new row, and a new row below it");
        Assert.Equal("3 rows × 3 columns", Size(window));
        Assert.Equal((2, 1), grid.Caret);
        Ui.Press(window, "ENTER");
        window.KeyTextInput("Goodbye");
        Ui.Press(window, "ENTER");
        expected = ResourceFiles.WithValue(expected, EntryOf(expected, "Farewell"), "Goodbye")!;
        Assert.Equal(expected, Shown());
        Ui.WaitFor(() => grid.Table?.Cell(2, 1) == "Goodbye", "the new key's value in the table");

        Ui.Click(grid, Cell(1, 0));
        Ui.Press(window, "F2");
        grid.Writing!.SelectAll();
        window.KeyTextInput("Greeting");
        Ui.Press(window, "ENTER");
        Assert.Equal("'Greeting' is a key of Strings.resx already", window.Status);
        Assert.Equal(expected, Shown());

        Ui.Press(window, Ui.Shortcut(EditorActions.Undo));
        Assert.Equal(ResourceFiles.WithEntry(ResourceFiles.WithValue(Text, EntryOf(Text, "Greeting"), "Hello & welcome")!, "Farewell", string.Empty), Shown());
        Ui.WaitFor(() => grid.Table?.Cell(2, 1) == string.Empty, "Undo's value in the table");
        Ui.Press(window, Ui.Shortcut(EditorActions.Redo));
        Assert.Equal(expected, Shown());

        Ui.RightClick(grid, Cell(1, 1));
        Ui.Choose(grid.Menu, "Delete Key");
        expected = ResourceFiles.Without(expected, [EntryOf(expected, "Title")])!;
        Assert.Equal(expected, Shown());
        Ui.WaitFor(() => grid.Table?.RowCount == 3 && grid.Table.Cell(1, 0) == "Farewell", "the table without the key taken out");

        Ui.Click(Named(window, "ShowText"));
        Assert.Null(window.EditorArea.ActiveGroup.Table);
        Assert.Contains("<value>Goodbye</value>", window.EditorArea.CodeEditor.Document.Snapshot.ToString(), StringComparison.Ordinal);
        Ui.Click(Named(window, "ShowTable"));

        grid = Grid(window);
        // A cell written and not yet left is in the file its keys save, and in the one its window's close does.
        foreach ((string value, Action asked) in new (string, Action)[] { ("Saved", () => Ui.Press(window, Ui.Shortcut(AppActions.Save))), ("Closed", window.Close) })
        {
            Ui.Click(grid, Cell(1, 1));
            window.KeyTextInput(value);
            // The cell's own keys leave it being written, and so does what an agent asks.
            Ui.Press(window, Ui.Shortcut(EditorActions.SelectAll));
            Ui.Press(window, Ui.Shortcut(EditorActions.Copy));
            window.Actions.RunForAgent(AppActions.SaveAll);
            Assert.Equal(value, grid.Writing?.Text);
            asked();
            expected = ResourceFiles.WithValue(expected, EntryOf(expected, "Farewell"), value)!;
            Ui.WaitFor(() => File.ReadAllText(path) == expected, () => $"the cell's {value} in the file, where the status bar says {window.Status}");
        }
    }

    /// <summary>A resource's XLIFF file opens as a table of its units, of which a target written is translated as
    /// ResourceFiles writes it, its state following; the source, written by the build from the .resx, is not written.</summary>
    private void An_XLIFF_files_units_open_as_a_table_whose_target_written_is_translated_as_ResourceFiles_writes_it()
    {
        Directory.CreateDirectory(Path.Combine(folder, "xlf"));
        string path = Path.Combine(folder, "xlf", "Strings.fr.xlf");
        const string Text = """
            <?xml version="1.0" encoding="utf-8"?>
            <xliff xmlns="urn:oasis:names:tc:xliff:document:1.2" version="1.2">
              <file datatype="xml" source-language="en" target-language="fr" original="../Strings.resx">
                <body>
                  <trans-unit id="Greeting">
                    <source>Hello</source>
                    <target state="new">Hello</target>
                    <note>On the first page</note>
                  </trans-unit>
                </body>
              </file>
            </xliff>

            """;
        File.WriteAllText(path, Text);
        MainWindow window = Open(path);
        CellGrid grid = Grid(window);
        Table table = grid.Table!;
        Assert.Equal(["ID", "Source", "Target", "State", "Note"], Enumerable.Range(0, table.ColumnCount).Select(table.Header));
        Assert.Equal(["Greeting", "Hello", "Hello", "new", "On the first page"], Enumerable.Range(0, table.ColumnCount).Select(column => table.Cell(0, column)));
        Assert.Equal(1, table.RowCount);
        Assert.Equal("1 row × 5 columns", Size(window));
        Assert.True(window.EditorArea.Active!.Language == Passenger.Languages.Language.Xml, $"An XLIFF file opened as {window.EditorArea.Active.Language.Name}, not as XML");

        Ui.Click(grid, grid.SortArrow(1).Center + new Vector(-20, ListRow.Height));
        Ui.Press(window, "ENTER");
        Assert.Null(grid.Writing);
        Ui.Press(window, "RIGHT");
        Ui.Press(window, "ENTER");
        TextBox box = grid.Writing ?? throw new Xunit.Sdk.XunitException("Enter on a unit's target opened no box to write it in");
        box.SelectAll();
        window.KeyTextInput("Bonjour");
        Ui.Press(window, "ENTER");
        Assert.Equal(ResourceFiles.WithTarget(Text, "Greeting", "Bonjour", "Hello", "On the first page"), window.EditorArea.Active!.Text.Snapshot.ToString());
        Ui.WaitFor(() => grid.Table?.Cell(0, 3) == "translated", "the unit's state in the table once its target was written");

        // A cell still being written as the system ends the session is in the file, nothing held up for it.
        string before = window.EditorArea.Active!.Text.Snapshot.ToString();
        Ui.Click(grid, grid.SortArrow(2).Center + new Vector(-20, ListRow.Height));
        window.KeyTextInput("Salut");
        Assert.Equal("Salut", grid.Writing?.Text);
        Ui.CloseAsSessionEnds(window);
        Assert.False(window.IsVisible, "The window held up the system's end of the session");
        Assert.Equal(ResourceFiles.WithTarget(before, "Greeting", "Salut", "Hello", "On the first page"), File.ReadAllText(path));
    }

    /// <summary>A CSV sorted by a column's title, as a person clicks its arrow: a column of numbers by their values, then
    /// the other way, then in the file's order again, each row numbered as in the file; a column of dates by when they are;
    /// and the file's text never changed.</summary>
    private void A_tables_rows_sort_by_a_columns_title_numbers_and_dates_by_value_both_ways_and_back_leaving_the_file_as_it_was()
    {
        string path = Path.Combine(folder, "orders.csv");
        string text = "Name,Total,When\nAda,980,2024-03-01\nAlan,\"1,234.50\",2023-12-31\nGrace,75,2024-01-15\nEdsger,,2024-02-29\n";
        File.WriteAllText(path, text);
        MainWindow window = Open(path);
        CellGrid grid = Grid(window);
        string[] Names() => [.. Enumerable.Range(0, grid.Table!.RowCount).Select(row => grid.Table.Cell(row, 0))];
        long[] Numbers() => [.. Enumerable.Range(0, grid.Table!.RowCount).Select(row => grid.Table.RowNumber(row))];
        void SortBy(int column, (int, bool)? sorted)
        {
            Ui.Click(grid, grid.SortArrow(column).Center);
            Ui.WaitFor(() => grid.Table?.Sort == sorted, $"the table sorted {sorted?.ToString() ?? "in the file's order"}");
        }

        SortBy(1, (1, false));
        Assert.Equal(["Grace", "Ada", "Alan", "Edsger"], Names());
        Assert.Equal([3, 1, 2, 4], Numbers());
        SortBy(1, (1, true));
        Assert.Equal(["Alan", "Ada", "Grace", "Edsger"], Names());
        SortBy(1, null);
        Assert.Equal(["Ada", "Alan", "Grace", "Edsger"], Names());
        Assert.Equal([1, 2, 3, 4], Numbers());
        SortBy(2, (2, false));
        Assert.Equal(["Alan", "Grace", "Edsger", "Ada"], Names());

        Assert.False(window.EditorArea.Active!.IsModified, "Sorting the table changed the file's text");
        window.Perform(AppActions.SaveAll);
        Ui.Settle();
        window.Close();
        Assert.Equal(text, File.ReadAllText(path));
    }

    private void A_workbook_shows_each_sheet_with_its_numbers_formatted_as_Excel_shows_them_and_is_never_written()
    {
        string path = Path.Combine(folder, "sales.xlsx");
        WriteWorkbook(path);
        byte[] before = File.ReadAllBytes(path);
        MainWindow window = Open(path);

        Table sales = Grid(window).Table!;
        CultureInfo culture = CultureInfo.CurrentCulture;
        Assert.Equal("A", sales.Header(0));
        Assert.Equal("Widget", sales.Cell(1, 0));
        Assert.Equal(1234.5.ToString("\\$#,##0.00", culture), sales.Cell(1, 1));
        Assert.True(sales.IsNumber(1, 1), "A price should be a number, drawn against its cell's right edge");
        Assert.Equal("2023-03-15", sales.Cell(1, 2));
        Assert.Equal(0.1234.ToString("0.00%", culture), sales.Cell(1, 3));
        Assert.Equal("TRUE", sales.Cell(3, 4));
        Assert.True(sales.RowCount == 4, $"The sheet's empty third row should be kept as a row, but it has {sales.RowCount}");
        Assert.Equal(string.Empty, sales.Cell(2, 0));
        Assert.True(window.EditorArea.Active!.IsReadOnly, "A workbook's tab should be read-only, since it holds no text of the file");

        ToggleButton other = window.EditorArea.ActiveGroup.GetVisualDescendants().OfType<ToggleButton>().First(b => b.Content as string == "Other");
        Assert.DoesNotContain(window.EditorArea.ActiveGroup.GetVisualDescendants().OfType<ToggleButton>(), b => b.Content as string == "Hidden");
        Ui.Click(other);
        Ui.WaitFor(() => Grid(window).Table is { RowCount: 2 } table && table.Cell(1, 1) == "42", "the Other sheet's cells");

        window.Perform(AppActions.SaveAll);
        Ui.Settle();
        window.Close();
        Assert.True(before.AsSpan().SequenceEqual(File.ReadAllBytes(path)), "The workbook should never be written over");
    }

    private void A_workbook_saved_again_by_another_program_shows_its_new_cells_or_why_not_alone_and_no_texts_storage_in_the_status_bar()
    {
        string path = Path.Combine(folder, "sales.xlsx");
        WriteWorkbook(path);
        MainWindow window = Open(path);
        Assert.False(Status(window, "EncodingButton").IsVisible || Status(window, "LineSeparatorButton").IsVisible,
            "A workbook's tab holds no text, so the status bar should offer no encoding or line separator to change");
        Assert.True(string.IsNullOrEmpty(((TextBlock)Status(window, "IndentText")).Text) && string.IsNullOrEmpty(((TextBlock)Status(window, "CaretText")).Text),
            "A workbook's tab holds no text, so the status bar should show no indent or caret");

        // As Excel saves: a new file put in the old one's place.
        string saved = Path.Combine(folder, "saved.tmp");
        WriteWorkbook(saved, price: 99);
        File.Move(saved, path, overwrite: true);
        string price = 99.0.ToString("\\$#,##0.00", CultureInfo.CurrentCulture);
        Ui.WaitFor(() => Grid(window).Table?.Cell(1, 1) == price, "the table to show the price the workbook was saved with");

        // Saved as no workbook: why stands alone in the table's place, the text under it hidden and out of the keys' reach.
        File.WriteAllText(saved, "no workbook");
        File.Move(saved, path, overwrite: true);
        CellGrid grid = Grid(window);
        Panel place = (Panel)grid.Parent!;
        Ui.WaitFor(() => !grid.IsVisible && place.GetVisualDescendants().OfType<TextBlock>()
            .Any(t => t.IsEffectivelyVisible && t.Text?.StartsWith("sales.xlsx could not be read as a table", StringComparison.Ordinal) == true), "the table's place to say why the workbook could not be read");
        CodeEditor editor = window.EditorArea.CodeEditor;
        Point top = editor.TranslatePoint(new Point(editor.Bounds.Width / 2, 8), window)!.Value;
        Assert.True(window.InputHitTest(top) is Visual hit && (hit == place || place.IsVisualAncestorOf(hit)) && place.Background == Tokens.Brush(place, TokenKeys.Editor_Background),
            "The empty text under a workbook that could not be read showed through the table's place, its first line above why");
        editor.Focus();
        Assert.True(place.IsFocused, "The keys went to the text under a workbook that could not be read, not to the table's place");

        WriteWorkbook(saved, price: 7);
        File.Move(saved, path, overwrite: true);
        string again = 7.0.ToString("\\$#,##0.00", CultureInfo.CurrentCulture);
        Ui.WaitFor(() => grid.IsVisible && grid.Table?.Cell(1, 1) == again, "the table to show the workbook saved whole again");
        Assert.True(grid.IsFocused, "The table read again in the place that held the keys did not take them");
        window.Close();
    }

    /// <summary>Shift and the arrows choose a range that Copy writes as Excel copies it; a screen reader meets the table as
    /// read-only text named as its tab is, a line of its titles and one of each row's cells, standing on the chosen cell's
    /// row as the keys move it.</summary>
    private void Keys_choose_a_range_of_cells_that_Copy_writes_as_tab_separated_lines_and_a_screen_reader_reads_each_rows_cells()
    {
        string path = Path.Combine(folder, "numbers.tsv");
        File.WriteAllText(path, "a\tb\tc\n1\t2\t3\n4\t5\t6\n");
        MainWindow window = Open(path);
        CellGrid grid = Grid(window);
        Ui.Click(grid, new Point(60, ListRow.Height * 1.5));
        Assert.Equal((0, 0), grid.Caret);
        AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(grid);
        Assert.True(peer is AccessibleTextPeer { IsReadOnly: true } && peer.GetName() == window.EditorArea.ActiveFile!.Title,
            $"A screen reader meets the table as {peer.GetType().Name} \"{peer.GetName()}\", not as read-only text named as its tab");
        AccessibleTextPeer read = (AccessibleTextPeer)peer;
        Table table = grid.Table!;
        string Row(int row) => string.Join('\t', Enumerable.Range(0, table.ColumnCount).Select(c => table.Cell(row, c)));
        Assert.Equal(string.Join('\n', [string.Join('\t', Enumerable.Range(0, table.ColumnCount).Select(table.Header)), Row(0), Row(1)]), read.Text.Read(read.Text.Shown));
        Assert.True(read.Value == Row(0), $"A screen reader reads \"{read.Value}\" at the first cell, not its row's cells");
        // An agent's picture paints over the row whose words are masked, and no other.
        Passenger.Inspector.Box painted = Assert.Single(Passenger.App.Mcp.AppSecrets.DrawnIn(window, line => line == Row(1) ? string.Empty : line, _ => true));
        Point second = grid.TranslatePoint(read.Text.BoundsOf(read.Text.LineAt(read.Text.Line(2).Start))[0].TopLeft, window)!.Value;
        Assert.True(Math.Abs(painted.X - second.X) < 1 && Math.Abs(painted.Y - second.Y) < 1, $"The table's second row, drawn at {second}, is painted over at {painted}");

        Ui.Press(window, "shift DOWN");
        Ui.Press(window, "shift RIGHT");
        Assert.True(read.Value == Row(1), $"A screen reader reads \"{read.Value}\" once the keys chose a cell of the second row, not that row's cells");
        Ui.Press(window, Ui.Shortcut(EditorActions.Copy));
        Assert.Equal($"1\t2{Environment.NewLine}4\t5{Environment.NewLine}", Ui.Clipboard(window));
        window.Close();
    }

    /// <summary>A column named as a secret is painted over in an agent's picture whatever its values look like, under its title
    /// and no wider than itself, the columns beside it left.</summary>
    private void A_column_named_as_a_secret_is_painted_over_in_an_agents_picture_under_its_title()
    {
        string path = Path.Combine(folder, "people.csv");
        File.WriteAllText(path, "Name,Password,City\nAda,abc,London\nBob,def,Paris\n");
        MainWindow window = Open(path);
        CellGrid grid = Grid(window);
        Passenger.Inspector.Box painted = Assert.Single(Passenger.App.Mcp.AppSecrets.DrawnIn(window, line => line, _ => true));
        Point at = grid.TranslatePoint(default, window)!.Value;
        int[] columns = [.. new[] { painted.X + 2, painted.X + painted.Width - 2 }.Select(x =>
        {
            Ui.Click(grid, new Point(x - at.X, painted.Y - at.Y + 2));
            return grid.Caret.Column;
        })];
        Assert.True(columns is [1, 1] && Math.Abs(painted.Y - at.Y - ListRow.Height) < 1 && Math.Abs(painted.Height - (2 * ListRow.Height)) < 1,
            $"The two passwords are painted over at {painted}, from column {columns[0]} to {columns[1]}, in the table at {at}");
        window.Close();
    }

    /// <summary>An empty CSV shows a header of no columns: the pointer moved, pressed and double-clicked on it finds no
    /// column's edge to size.</summary>
    private void The_pointer_over_an_empty_CSVs_header_finds_no_column_edge_and_raises_no_error()
    {
        string path = Path.Combine(folder, "empty.csv");
        File.WriteAllText(path, string.Empty);
        MainWindow window = Open(path);
        CellGrid grid = Grid(window);
        Assert.True(grid.Table is { ColumnCount: 0, RowCount: 0 }, $"An empty CSV should show a table of no cells, not {grid.Table?.RowCount} rows of {grid.Table?.ColumnCount} columns");

        foreach (double x in new[] { 30.0, 45.0, 60.0, 200.0 })
        {
            window.MouseMove(grid.TranslatePoint(new Point(x, ListRow.Height / 2), window)!.Value, RawInputModifiers.None);
        }
        Ui.Settle();
        Assert.True(grid.Cursor is null, "The pointer over an empty table's header should find no column's edge to size, but shows the sizing cursor");
        Ui.Click(grid, new Point(60, ListRow.Height / 2));
        Ui.DoubleClick(grid, new Point(60, ListRow.Height / 2));
        Ui.Drag(window, grid.TranslatePoint(new Point(60, ListRow.Height / 2), window)!.Value, grid.TranslatePoint(new Point(160, ListRow.Height / 2), window)!.Value);
        Assert.True(grid.Table is { ColumnCount: 0 }, "Pressing an empty table's header should change nothing");
        window.Close();
    }

    private void Find_searches_the_tables_cells_and_enter_walks_them_not_the_text_under_it()
    {
        string path = Path.Combine(folder, "cities.csv");
        File.WriteAllText(path, "Name,City\nAda,London\nBob,Paris\nLonny,Leeds\n");
        MainWindow window = Open(path);
        CellGrid grid = Grid(window);
        grid.Focus();

        Ui.Press(window, Ui.Shortcut(AppActions.Find));
        window.KeyTextInput("lon");
        Ui.Settle();
        Assert.True(grid.Caret == (0, 1), $"Find should choose the first cell holding the query, London, but chose {grid.Caret}");
        Assert.Equal("1/2", window.EditorArea.FindBar.CountText);
        Assert.Empty(window.EditorArea.CodeEditor.Highlights);
        Assert.False(window.EditorArea.FindBar.FindControl<ToggleButton>("InSelection")!.IsVisible,
            "A table's Find offered In Selection, which keeps a search inside an editor's text and does nothing over its cells");

        List<(string Words, Avalonia.Automation.AutomationLiveSetting Live)> heard = AccessibilityTests.Listen(window);
        Ui.Press(window, "ENTER");
        Ui.Settle();
        string said = Passenger.Core.Words.Joined(": ", Passenger.App.Editors.EditorWords.MatchHeard(at: 2, count: 2), Passenger.Core.Words.Verbatim("Lonny")).Shown;
        Assert.True(heard.Any(h => h.Words == said), $"Enter to a table's next cell was heard as {AccessibilityTests.Said(heard)}, not \"{said}\"");
        Assert.True(grid.Caret == (2, 0), $"Enter should go to the next cell holding the query, Lonny, but chose {grid.Caret}");
        Assert.Equal("2/2", window.EditorArea.FindBar.CountText);
        Ui.Press(window, "shift ENTER");
        Assert.Equal((0, 1), grid.Caret);

        Ui.Press(window, "ESCAPE");
        Assert.False(window.EditorArea.FindBar.IsVisible);
        Assert.True(grid.IsFocused, "Closing Find should give the table its focus back");
        window.Close();
    }

    private MainWindow Open(string path)
    {
        MainWindow window = Ui.OpenFolder(folder);
        window.OpenFile(path);
        Ui.WaitFor(() => window.EditorArea.ActiveGroup.Table?.Table is not null, $"{Path.GetFileName(path)}'s table to be read");
        return window;
    }

    private static CellGrid Grid(MainWindow window) =>
        window.EditorArea.ActiveGroup.Table ?? throw new InvalidOperationException("The file shows no table");

    private static Control Status(MainWindow window, string name) =>
        window.FindControl<Control>(name) ?? throw new InvalidOperationException($"The status bar has no {name}");

    private static Control Named(MainWindow window, string name) =>
        window.EditorArea.ActiveGroup.GetVisualDescendants().OfType<Control>().First(c => c.Name == name);

    /// <summary>A workbook as Excel writes one: shared strings, a currency, a date and a percent style, an empty row, a
    /// formula's value, a boolean, and a hidden sheet.</summary>
    private static void WriteWorkbook(string path, double price = 1234.5)
    {
        const string Ns = "xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"";
        using ZipArchive zip = ZipFile.Open(path, ZipArchiveMode.Create);
        void Part(string name, string xml)
        {
            using StreamWriter writer = new(zip.CreateEntry(name).Open());
            writer.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" + xml);
        }
        Part("xl/workbook.xml", $"<workbook {Ns}><sheets><sheet name=\"Sales\" sheetId=\"1\" r:id=\"rId1\"/><sheet name=\"Other\" sheetId=\"2\" r:id=\"rId2\"/>"
            + "<sheet name=\"Hidden\" sheetId=\"3\" state=\"hidden\" r:id=\"rId2\"/></sheets></workbook>");
        Part("xl/_rels/workbook.xml.rels", "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
            + "<Relationship Id=\"rId1\" Type=\"ws\" Target=\"worksheets/sheet1.xml\"/><Relationship Id=\"rId2\" Type=\"ws\" Target=\"/xl/worksheets/sheet2.xml\"/></Relationships>");
        Part("xl/sharedStrings.xml", $"<sst {Ns}><si><t>Product</t></si><si><r><t>Wid</t></r><r><t>get</t></r><rPh><t>x</t></rPh></si><si><t>Total</t></si></sst>");
        Part("xl/styles.xml", $"<styleSheet {Ns}><numFmts><numFmt numFmtId=\"164\" formatCode=\"&quot;$&quot;#,##0.00;[Red]\\-&quot;$&quot;#,##0.00\"/>"
            + "<numFmt numFmtId=\"165\" formatCode=\"yyyy\\-mm\\-dd\"/></numFmts><cellXfs><xf numFmtId=\"0\"/><xf numFmtId=\"164\"/><xf numFmtId=\"165\"/><xf numFmtId=\"10\"/></cellXfs></styleSheet>");
        Part("xl/worksheets/sheet1.xml", $"<worksheet {Ns}><sheetData><row r=\"1\"><c r=\"A1\" t=\"s\"><v>0</v></c></row>"
            + $"<row r=\"2\"><c r=\"A2\" t=\"s\"><v>1</v></c><c r=\"B2\" s=\"1\"><v>{price.ToString(CultureInfo.InvariantCulture)}</v></c><c r=\"C2\" s=\"2\"><v>45000</v></c><c r=\"D2\" s=\"3\"><v>0.1234</v></c></row>"
            + "<row r=\"4\"><c r=\"A4\" t=\"s\"><v>2</v></c><c r=\"B4\" s=\"1\"><f>SUM(B2:B3)</f><v>1234.5</v></c><c r=\"E4\" t=\"b\"><v>1</v></c></row>"
            + "<row r=\"9\" ht=\"20\" customHeight=\"1\"/></sheetData></worksheet>");
        Part("xl/worksheets/sheet2.xml", $"<worksheet {Ns}><sheetData><row r=\"2\"><c r=\"B2\"><v>42</v></c></row></sheetData></worksheet>");
    }

    /// <summary>The table's size, as the line over it says it.</summary>
    private static string Size(MainWindow window) =>
        window.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.IsEffectivelyVisible && t.Text?.EndsWith(" columns", StringComparison.Ordinal) == true)?.Text ?? "no size shown";
}
