using System.IO.Compression;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using Passenger.App;
using Passenger.App.Containers;
using Passenger.App.Database;
using Passenger.App.Docking;
using Passenger.App.Tables;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;
using Passenger.Text;
using Passenger.TestTables;

namespace Passenger.Tests;

/// <summary>DB Deck over a folder's SQLite database: connections found without connecting, the explorer read as
/// it is opened, a table's data among the editors, an object's DDL and scripts, a console's parameters, history, files run
/// whole and SQL laid out, rows copied, exported (a million of them streamed) and imported, and a connection made by hand
/// kept with its password in the system's credential store (the test run's own, in memory).</summary>
public sealed partial class DatabaseTests
{
    [AvaloniaFact]
    public void The_database_window_finds_explores_and_opens_a_folders_databases()
    {
        string folder = TestFolders.Create("database");
        // Run in Development with a UserSecretsId this machine keeps no secrets for, as a clone on a new machine is.
        TestFolders.Write(folder, "Shop.csproj", TestProjects.Console($"<UserSecretsId>{Guid.NewGuid():N}</UserSecretsId>"));
        TestFolders.Write(folder, "Properties/launchSettings.json",
            """{"profiles":{"Shop":{"commandName":"Project","environmentVariables":{"DOTNET_ENVIRONMENT":"Development"}}}}""");
        TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
        TestFolders.Write(folder, "seed.sql", "update Products set Note = 'seeded' where Id = 7;\r\nselect Note from Products where Id = 7 and Name is not null;\r\n");
        TestFolders.Write(folder, ".editorconfig", "[*.sql]\nindent_size = 2\n");
        TestFolders.Write(folder, "appsettings.json", """
            {"ConnectionStrings":{
                "Shop":"Data Source=shop.db",
                "Missing":"Data Source=missing.db",
                "Cache":"localhost:6379",
                "Orders":"Host=localhost;Database=orders;Username=app;Password=database-test-secret"
            }}
            """);
        Sql(folder, """
            CREATE TABLE Products (Id INTEGER PRIMARY KEY, Name TEXT NOT NULL, Note TEXT);
            CREATE INDEX ProductNames ON Products(Name);
            CREATE TABLE Orders (Id INTEGER PRIMARY KEY, Product INTEGER REFERENCES Products(Id));
            CREATE VIEW Cheap AS SELECT * FROM Products WHERE Id < 3;
            CREATE TRIGGER Noted AFTER INSERT ON Orders BEGIN UPDATE Products SET Note = 'ordered' WHERE Id = NEW.Product; END;
            WITH RECURSIVE n(x) AS (SELECT 1 UNION ALL SELECT x+1 FROM n WHERE x<105)
            INSERT INTO Products SELECT x, 'Product '||x, NULL FROM n;
            UPDATE Products SET Note = 'https://alice:kept-in-cell@example.com/old' WHERE Id = 5;
            """);
        string settings = TestFolders.Create("database-settings-");
        MainWindow window = Open(folder, settings);
        try
        {
            Flow.Step("the folder's connections are found, its user secrets kept nowhere yet, and none is opened, nor a missing SQLite file made", () =>
            {
                window.ShowToolWindow(ToolWindowIds.Database);
                Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy, () => window.Database.Said.English);
                Assert.Equal(["Shop", "Missing", "Orders"], window.Database.Sources.Select(s => s.Name));
                Assert.Equal([DatabaseKind.Sqlite, DatabaseKind.Sqlite, DatabaseKind.Postgres], window.Database.Sources.Select(s => s.Kind));
                Assert.DoesNotContain(window.Database.Sources, s => window.Database.IsConnected(s));
                Assert.False(File.Exists(Path.Combine(folder, "missing.db")), "Finding the connections made a SQLite file the folder names");
                Assert.All(Explorer(window).Rows, r => Assert.DoesNotContain("database-test-secret", r.Title + r.Detail, StringComparison.Ordinal));
                // DB Deck heads the window, its actions' group and its Tools submenu, and Find Action finds them by the older name too.
                Assert.Contains("DB Deck", window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Classes.Contains(StyleClasses.ToolTitle) && t.Text is not null).Select(t => Ui.WordsOf(t)));
                Assert.True(window.Perform(AppActions.FindAction));
                Ui.Settle();
                Passenger.App.Navigation.ActionPopup find = Assert.IsType<Passenger.App.Navigation.ActionPopup>(window.Popup);
                find.Query = "database";
                Ui.Settle();
                Assert.True(find.Rows.Any(a => a.Id == AppActions.ShowDatabase && a.Title.English == "DB Deck"),
                    $"Find Action, asked for database, lists no DB Deck: {string.Join(", ", find.Rows.Select(a => a.Title.English))}");
                Assert.True(find.Rows.Any(a => a.Id == AppActions.DatabaseRun && a.Group.English == "DB Deck"),
                    $"Find Action, asked for database, lists no action of DB Deck's group: {string.Join(", ", find.Rows.Select(a => $"{a.Title.English} [{a.Group.English}]"))}");
                Ui.Press(window, "ESCAPE");
                Assert.Contains("DB Deck", Ui.Submenu(window.MenuBar, "Tools").Items.OfType<NativeMenuItem>().Select(i => i.Header));
            });
            Flow.Step("opening a connection reads its tables and views, and a table its columns keys and indexes", () =>
            {
                Open(window, "Shop");
                Assert.Equal(["Tables", "Views"], Under(window, "Shop").Select(r => r.Title));
                Open(window, "Tables");
                Assert.Equal(["Orders", "Products"], Explorer(window).Rows.Where(r => r.Kind == DatabaseNodeKind.Table).Select(r => r.Title));
                Open(window, "Products");
                Open(window, "Columns");
                DatabaseNode id = Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Column && r.Title == "Id");
                Assert.Contains("primary key", id.Detail.English, StringComparison.Ordinal);
                Open(window, "Indexes");
                Assert.Contains(Explorer(window).Rows, r => r.Kind == DatabaseNodeKind.Index && r.Title.Contains("ProductNames", StringComparison.Ordinal));
                Assert.True(window.Database.IsConnected(window.Database.Sources[0]));
            });
            Flow.Step("a missing SQLite database fails to open, said and logged, and is never made", () =>
            {
                DatabaseNode missing = Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Missing");
                Explorer(window).Choose(missing);
                Ui.Await(Explorer(window).ToggleAsync(missing), "Missing to fail to open");
                Assert.False(missing.IsExpanded);
                Assert.Contains("Database operation failed", LogsTests.WholeIdeLog(), StringComparison.Ordinal);
                // Said once, in the status bar, where a line at the tree's foot said it again.
                Assert.Equal(window.Database.Said.Shown, window.Status);
                Assert.DoesNotContain(Explorer(window).GetVisualDescendants().OfType<TextBlock>(), t => t.Text == window.Database.Said.Shown);
                Assert.False(File.Exists(Path.Combine(folder, "missing.db")));
            });
            Flow.Step("typing in the tree filters the rows read to those whose names hold the words, Down gives the tree the keys on the first, "
                + "a filter naming none says nothing read fits, and Escape lists them all with the keys on the row chosen", () =>
            {
                ListBox tree = Explorer(window).GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "DatabaseTree");
                TextBox search = Explorer(window).GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "DatabaseSearch");
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Title == "Products"));
                Ui.Settle();
                Ui.Click(tree.GetVisualDescendants().OfType<ListBoxItem>().Single(i => i.DataContext == tree.SelectedItem));
                window.KeyTextInput("ord");
                Ui.Settle();
                Assert.True(search.Text == "ord" && search.IsKeyboardFocusWithin, $"Typing in the tree left \"{search.Text}\" in the filter, the keys with {window.FocusManager?.GetFocusedElement()}");
                Assert.Contains(Explorer(window).Rows, r => r.Title == "Orders");
                Assert.DoesNotContain(Explorer(window).Rows, r => r.Title == "Products");
                DatabaseNode first = Assert.IsType<DatabaseNode>(Explorer(window).Chosen);
                Ui.Press(window, "DOWN");
                Assert.True(window.FocusManager?.GetFocusedElement() is ListBoxItem { DataContext: DatabaseNode held } && held == first,
                    $"Down in the filter left the keys with {window.FocusManager?.GetFocusedElement()}, where the tree takes them on {first.Title}, the first row it names");

                window.KeyTextInput("zzz");
                Ui.Settle();
                Passenger.App.ToolWindows.EmptyState none = Explorer(window).GetVisualDescendants().OfType<Passenger.App.ToolWindows.EmptyState>().Single();
                Assert.True(search.Text == "ordzzz" && none.IsEffectivelyVisible && none.Text == DatabaseWords.NothingReadFits.Shown,
                    $"A filter naming no row read, \"{search.Text}\", left the tree saying {(none.IsEffectivelyVisible ? none.Text : "nothing")}");

                for (int typed = 0; typed < 3; typed++)
                {
                    Ui.Press(window, "BACK_SPACE");
                }
                Ui.Settle();
                Assert.False(none.IsEffectivelyVisible, $"The tree still says nothing fits once the filter, \"{search.Text}\", names rows again");
                Ui.Press(window, "ESCAPE");
                Ui.Settle();
                Assert.Contains(Explorer(window).Rows, r => r.Title == "Products");
                object? keys = window.FocusManager?.GetFocusedElement();
                DatabaseNode? chosen = Explorer(window).Chosen;
                Assert.True(search.Text?.Length == 0 && keys is ListBoxItem { DataContext: DatabaseNode on } && on == Explorer(window).Chosen,
                    $"Escape in the filter left \"{search.Text}\" in it and the keys on {(keys as ListBoxItem)?.DataContext ?? keys} with {Explorer(window).Chosen?.Title} chosen, "
                    + "where every row is listed again and the keys go back to the row chosen");

                // A table found in a closed group stands under it once, however often the group is opened and closed, which is then as the person left it.
                DatabaseNode tables = Explorer(window).Rows.First(r => r.Kind == DatabaseNodeKind.Group && r.Title == "Tables");
                Ui.Await(Explorer(window).ToggleAsync(tables), "Tables closed");
                Assert.False(tables.IsExpanded);
                search.Text = "ord";
                Ui.Settle();
                foreach (bool open in (bool[])[true, false, true, false])
                {
                    Assert.Equal(open, tables.IsExpanded);
                    Assert.Equal(open ? 1 : 0, Explorer(window).Rows.Count(r => r.Kind == DatabaseNodeKind.Table && r.Title == "Orders"));
                    Assert.Equal(Explorer(window).Rows.Distinct().Count(), Explorer(window).Rows.Count);
                    Ui.Await(Explorer(window).ToggleAsync(tables), "Tables opened or closed under the filter");
                }
                search.Text = string.Empty;
                Ui.Settle();
                Assert.True(tables.IsExpanded, "Clearing the filter closed a group the person had opened under it");
                Assert.Equal(Explorer(window).Rows.Distinct().Count(), Explorer(window).Rows.Count);
                Explorer(window).Choose(chosen!);
            });
            Flow.Step("a table's data opens among the editors, paged, sorted by its header and filtered", () =>
            {
                // Wide enough for the whole bar, the pager's buttons each shown to click.
                window.Width = 2400;
                Ui.Settle();
                // A first page that cannot be read says why in the grid's place, as a table file's does, until read again whole.
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "Orders"));
                Sql(folder, "ALTER TABLE Orders RENAME TO OrdersMoved");
                Assert.True(window.Perform(AppActions.DatabaseOpenTable), "Open Table Data did not run on Orders");
                Ui.WaitFor(() => window.GetVisualDescendants().OfType<GridPlace>().Any(p => p.Name == "DatabaseTabPlace"), "Orders' tab among the editors");
                GridPlace place = Tab<GridPlace>(window, "DatabaseTabPlace");
                Ui.WaitFor(() => Data(window) is { Reading: false } failed && failed.Rows is null && place.Said is { Length: > 0 } said && said == failed.Said.Shown && !place.Grid.IsVisible,
                    () => $"the grid's place to say why Orders' first page could not be read: it says {place.Said ?? "nothing"}, the tab {Data(window)?.Said.English}");
                // The first hundred rows are cheap, counting the whole product takes until Stop interrupts it.
                const string longName = "ProductIdentifierFromAnotherDepartment";
                Sql(folder, $"CREATE VIEW Orders AS SELECT p.Id, q.Id AS {longName} FROM Products p CROSS JOIN Products q CROSS JOIN Products r CROSS JOIN Products s CROSS JOIN Products t");
                Assert.True(window.Perform(AppActions.DatabaseTableReadAgain), "Read Again did not run on Orders");
                Ui.WaitFor(() => Data(window)?.Rows is not null && place.Said is null && place.Grid.IsVisible, "Orders' first page in the grid read again");
                // A long column name and a change of filter mode both leave the same buttons under the pointer.
                ComboBox column = Tab<ComboBox>(window, "DatabaseFilterColumn");
                ComboBox filterMode = Tab<ComboBox>(window, "DatabaseFilterMode");
                TextBox value = Tab<TextBox>(window, "DatabaseFilterValue");
                double Left(Control part) => Avalonia.VisualExtensions.TranslatePoint(part, default, window)!.Value.X;
                double[] Buttons() => [Left(Tab<Button>(window, "DatabaseApplyFilter")), Left(Tab<Button>(window, "DatabaseClearFilter")), Left(Tab<Button>(window, "DatabaseTableMore"))];
                Ui.Settle();
                double[] positions = Buttons();
                double columnWidth = column.Bounds.Width;
                column.SelectedItem = longName;
                Ui.Settle();
                Assert.Equal(longName, column.SelectedItem);
                Assert.Equal(columnWidth, column.Bounds.Width);
                Assert.Equal(positions, Buttons());
                double simpleWidth = Left(value) + value.Bounds.Width - Left(column);
                filterMode.SelectedIndex = 1;
                Ui.Settle();
                Assert.Equal(simpleWidth, Tab<TextBox>(window, "DatabaseFilterSql").Bounds.Width);
                Assert.Equal(positions, Buttons());
                filterMode.SelectedIndex = 0;
                Ui.Settle();
                Assert.Equal(positions, Buttons());
                DatabaseRows? uncounted = Data(window)!.Rows;
                Ui.Click(Tab<Button>(window, "DatabaseCountRows"), settle: false);
                Ui.PumpUntil(() => Data(window)!.Reading, "the count under way");
                Ui.Click(Tab<Button>(window, "DatabaseTableCancel"), settle: false);
                Ui.WaitFor(() => !Data(window)!.Reading, "Stop to end the count");
                Assert.Equal(DatabaseWords.TableOperationCancelled, Data(window)!.Said);
                Assert.Same(uncounted, Data(window)!.Rows);
                Assert.False(Tab<Button>(window, "DatabaseLastPage").IsEnabled);
                Tab<ComboBox>(window, "DatabasePageSize").SelectedIndex = 0;
                Ui.WaitFor(() => Data(window)?.Rows?.RowCount == 50, "Orders' own page size");
                Assert.True(window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, Data(window)!.Document), "Orders' tab did not close");
                // The trigger written again as it was, which SQLite's rename wrote with the table's name quoted.
                Sql(folder, "DROP VIEW Orders; ALTER TABLE OrdersMoved RENAME TO Orders; DROP TRIGGER Noted; "
                    + "CREATE TRIGGER Noted AFTER INSERT ON Orders BEGIN UPDATE Products SET Note = 'ordered' WHERE Id = NEW.Product; END;");
                Ui.Settle();
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Title == "Products"));
                Assert.True(window.Perform(AppActions.DatabaseOpenTable), "Open Table Data did not run");
                Ui.WaitFor(() => Data(window)?.Rows?.RowCount == 100, "the first page of Products among the editors");
                // The read's stage ends with it, the status bar saying what it came to.
                Ui.Settle();
                string? status = window.FindControl<TextBlock>("StatusText")?.Text;
                Assert.True(status == Data(window)!.Said.Shown, $"The status bar says '{status}' once Products' first page shows, where its read said '{Data(window)!.Said.Shown}'");
                Assert.DoesNotContain(window.EditorArea.Active, window.EditorArea.Documents);
                Assert.True(Data(window)!.Rows!.More);
                // The bar greys what cannot act on the first page saying why, as its More menu does.
                Button previous = Tab<Button>(window, "DatabasePreviousPage");
                Assert.True(!previous.IsEnabled && ToolTip.GetTip(previous) is string why && why.Contains(Refusals.NoPreviousPage.Shown, StringComparison.Ordinal),
                    $"Previous Page on the first page: enabled {previous.IsEnabled}, its tip {ToolTip.GetTip(previous)}");
                Ui.Click(Tab<Button>(window, "DatabaseNextPage"));
                Ui.WaitFor(() => Data(window)?.Rows is { RowCount: 5, Offset: 100 }, "the second page of Products");
                Assert.True(window.Perform(AppActions.DatabaseOpenTable));
                Ui.Settle();
                Assert.Single(window.EditorArea.Groups.SelectMany(g => g.Tabs), t => t.Document.DatabaseTable is not null);
                ComboBox size = Tab<ComboBox>(window, "DatabasePageSize");
                Button last = Tab<Button>(window, "DatabaseLastPage");
                Button count = Tab<Button>(window, "DatabaseCountRows");
                NumericUpDown page = Tab<NumericUpDown>(window, "DatabasePageNumber");
                TextBlock pages = Tab<TextBlock>(window, "DatabasePageCount");
                string Showing() => $"{page.Value} {(pages.IsVisible ? Ui.WordsOf(pages) : string.Empty)} · {Ui.WordsOf(count)}";
                // The pager as it reads: the page shown, of how many once counted, and the rows counted or Count's own words.
                string Shows(long at, long? of, long? rows) => $"{at} {(of is { } all ? DatabaseWords.PageTotal(all).English : string.Empty)} · "
                    + (rows is { } counted ? DatabaseWords.RowsCount(counted) : DatabaseWords.CountRows).English;
                Assert.False(Tab<TextBlock>(window, "DatabaseTabSummary").IsVisible, "The page was repeated below the toolbar");
                Assert.Equal(2, page.Value);
                Assert.False(pages.IsVisible);
                Assert.False(last.IsEnabled, "Last Page was available before a count was requested");
                size.SelectedIndex = 0;
                Ui.WaitFor(() => page.Value == 3 && Data(window)?.Rows is { RowCount: 5, Offset: 100 }, Showing);
                Ui.Click(Tab<Button>(window, "DatabaseFirstPage"));
                Ui.WaitFor(() => Data(window)?.Rows is { RowCount: 50, Offset: 0, More: true }, Showing);
                CellGrid products = Tab<CellGrid>(window, "DatabaseTabResults");
                Ui.Click(products, products.SortArrow(0).Center);
                Ui.Click(products, products.SortArrow(0).Center);
                Ui.WaitFor(() => products.Table?.Cell(0, 0) == "105", "the highest id first");
                Write(window, products, (0, 1), "Pending on page one");
                void Jump(string number)
                {
                    TextBox typed = page.GetVisualDescendants().OfType<TextBox>().Single();
                    typed.Focus();
                    typed.SelectAll();
                    window.KeyTextInput(number);
                    Ui.Press(window, "ENTER");
                }
                Jump("2");
                Ui.WaitFor(() => Data(window)?.Rows is { RowCount: 50, Offset: 50 } && products.Table?.Cell(0, 0) == "55", Showing);
                Assert.False(last.IsEnabled, "Changing the page or its size asked for a count");
                Jump("1");
                Assert.Equal("Pending on page one", products.Table!.Cell(0, 1));
                Assert.True(window.Perform(AppActions.DatabaseRevert), "Revert did not run");
                Ui.Click(products, products.SortArrow(0).Center);
                Jump("2");
                Ui.Click(count);
                Ui.WaitFor(() => last.IsEnabled, Showing);
                Ui.Click(last);
                Ui.WaitFor(() => Showing() == Shows(3, 3, 105) && Data(window)?.Rows is { RowCount: 5, Offset: 100 }, Showing);
                Assert.False(Tab<Button>(window, "DatabaseNextPage").IsEnabled);
                // A page past the last is the last, one before the first the first, as a number box keeps to its bounds.
                foreach (string past in (string[])["4", "9999999999999999999"])
                {
                    Jump(past);
                    Ui.Settle();
                    Assert.Equal(Shows(3, 3, 105), Showing());
                }
                Jump("0");
                Ui.WaitFor(() => Showing() == Shows(1, 3, 105) && Data(window)?.Rows is { Offset: 0 }, Showing);
                Ui.Click(Tab<Button>(window, "DatabaseNextPage"));
                Ui.WaitFor(() => Showing() == Shows(2, 3, 105), Showing);
                // Another writer removes the last page, leaving exactly two pages.
                Ui.Click(last);
                Sql(folder, "CREATE TABLE Tail AS SELECT * FROM Products WHERE Id > 100; DELETE FROM Products WHERE Id > 100");
                Ui.Click(count);
                Ui.WaitFor(() => Showing() == Shows(1, 2, 100), Showing);
                Ui.Click(last);
                Assert.Equal(Shows(2, 2, 100), Showing());
                Assert.False(Tab<Button>(window, "DatabaseNextPage").IsEnabled);
                Sql(folder, "INSERT INTO Products SELECT * FROM Tail; DROP TABLE Tail");
                Ui.Click(Tab<Button>(window, "DatabaseReadAgain"));
                Ui.WaitFor(() => !last.IsEnabled && Data(window)?.Rows is { RowCount: 50, Offset: 50 }, Showing);
                Ui.Click(count);
                Tab<ComboBox>(window, "DatabaseFilterColumn").SelectedItem = "Name";
                Filter(window, "product 10");
                Ui.WaitFor(() => Data(window)?.Rows?.RowCount == 7, "Products whose names hold product 10");
                FilterChip inForce = Tab<FilterChip>(window, "DatabaseTabFilter");
                Assert.True(inForce.IsEffectivelyVisible && inForce.Words?.English == DatabaseWords.FilterHolds("Name", "product 10").English,
                    $"The filter in force reads {inForce.Words?.English ?? "nothing"} over the rows");
                Assert.False(pages.IsVisible);
                Assert.Equal(DatabaseWords.CountRows.English, Ui.WordsOf(count));
                Ui.Click(count);
                Ui.WaitFor(() => Showing() == Shows(1, 1, 7), Showing);
                Filter(window, "%");
                Ui.WaitFor(() => Data(window)?.Rows?.RowCount == 0, "a filter's % taken as itself");
                Ui.Click(count);
                Assert.Equal(DatabaseWords.RowsCount(0).English, Ui.WordsOf(count));
                Assert.False(pages.IsVisible);
                Assert.False(last.IsEnabled);
                size.SelectedIndex = 1;
                Ui.Settle();
                Filter(window, string.Empty);
                Ui.WaitFor(() => Data(window)?.Rows?.RowCount == 100, "Products unfiltered");
                Assert.False(inForce.IsEffectivelyVisible, "A filter holding nothing still shows as in force");
                ComboBox mode = Tab<ComboBox>(window, "DatabaseFilterMode");
                Assert.Equal(0, mode.SelectedIndex);
                mode.SelectedIndex = 1;
                Ui.Settle();
                TextBox condition = Tab<TextBox>(window, "DatabaseFilterSql");
                condition.Focus();
                window.KeyTextInput("Na");
                Ui.Settle();
                Ui.Press(window, "TAB");
                Assert.Equal("Name", condition.Text);
                // Completion's own keys list every column where nothing is typed yet.
                condition.Text = string.Empty;
                Ui.Settle();
                Ui.Press(window, Ui.Shortcut(AppActions.Complete));
                ListBox offered = window.GetLogicalDescendants().OfType<ListBox>().Single(l => l.Name == "DatabaseFilterColumns");
                Assert.Equal(["Id", "Name", "Note"], offered.Items.OfType<string>());
                Ui.Press(window, "ESCAPE");
                Assert.True(!offered.IsAttachedToVisualTree() && condition.IsKeyboardFocusWithin && condition.Text!.Length == 0, "Escape did more than close the columns offered");
                Ui.Press(window, Ui.Shortcut(AppActions.Complete));
                Ui.Press(window, "TAB");
                Assert.Equal("Id", condition.Text);
                condition.Text = "Id > 2 AND (Note IS NULL OR Id = 5)";
                Ui.Settle();
                Assert.Equal(100, Data(window)!.Rows!.RowCount);
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => Data(window)?.Rows?.Cell(0, 0) == "3", "the SQL condition applied to Products");
                Ui.Click(count);
                Ui.WaitFor(() => Showing() == Shows(1, 2, 103), Showing);
                // Applying the same condition reads a fresh first page. Only Count asks for a fresh total.
                Ui.Click(last);
                Ui.WaitFor(() => Data(window)?.Rows?.Offset == 100, Showing);
                Ui.Click(Tab<Button>(window, "DatabaseApplyFilter"));
                Ui.WaitFor(() => Data(window) is { Reading: false, Rows.Offset: 0 }, Showing);
                Assert.Equal(Shows(1, null, null), Showing());
                Assert.False(last.IsEnabled);
                Ui.Click(count);
                Ui.WaitFor(() => Showing() == Shows(1, 2, 103), Showing);
                products.Focus();
                string file = Path.Combine(TestFolders.Create("sql-condition-"), "filtered.json");
                Assert.True(window.Perform(AppActions.DatabaseExport), "Export Data did not run on the filtered table");
                DatabaseExportDialog export = Dialog<DatabaseExportDialog>(window);
                Field<ComboBox>(export, "ExportFormat").SelectedIndex = (int)ExportFormat.Json;
                Field<TextBox>(export, "ExportFile").Text = file;
                Ui.ClickButton(export, DatabaseWords.ExportButton.English);
                Ui.WaitFor(() => File.Exists(file), "the filtered export");
                using (JsonDocument result = JsonDocument.Parse(File.ReadAllText(file)))
                {
                    Assert.Equal(103, result.RootElement.GetArrayLength());
                }
                Ui.Click(last);
                Ui.WaitFor(() => Data(window)?.Rows is { RowCount: 3, Offset: 100 }, Showing);
                Write(window, products, (0, 1), "Pending after filtering");
                DatabaseRows? before = Data(window)!.Rows;
                TextBlock error = Tab<TextBlock>(window, "DatabaseFilterError");
                condition.Text = "Id = 1; DELETE FROM Products";
                Ui.Click(Tab<Button>(window, "DatabaseApplyFilter"));
                Ui.WaitFor(() => error.IsEffectivelyVisible && error.Text == DatabaseWords.OneReadCondition.Shown, "a second statement refused at the filter");
                Assert.Same(before, Data(window)!.Rows);
                Assert.Equal(105L, Count(folder, "Products"));
                condition.Text = "MissingColumn = 7";
                Ui.Click(Tab<Button>(window, "DatabaseApplyFilter"));
                Ui.WaitFor(() => error.IsEffectivelyVisible && error.Text?.Contains("MissingColumn", StringComparison.Ordinal) == true, "the server's error at the filter");
                Assert.Same(before, Data(window)!.Rows);
                Assert.Equal(Shows(2, 2, 103), Showing());
                Assert.Equal("Pending after filtering", products.Table!.Cell(0, 1));
                Assert.True(window.Perform(AppActions.DatabaseRevert), "Revert did not run");
                Ui.Click(Tab<Button>(window, "DatabaseFirstPage"));
                Ui.WaitFor(() => Data(window)?.Rows?.Cell(0, 0) == "3", "paging still uses the last successful condition");
                Ui.Click(products, products.SortArrow(0).Center);
                Ui.Click(products, products.SortArrow(0).Center);
                Ui.WaitFor(() => products.Table?.Cell(0, 0) == "105", "the filtered rows sorted by descending id");
                Ui.Click(Tab<Button>(window, "DatabaseReadAgain"));
                Ui.Click(Tab<Button>(window, "DatabaseNextPage"));
                Ui.WaitFor(() => Data(window)?.Rows is { RowCount: 3, Offset: 100 } && products.Table?.Cell(2, 0) == "3", "the same filter and order after a refresh");
                Ui.Click(products, products.SortArrow(0).Center);
                Ui.Click(Tab<Button>(window, "DatabaseClearFilter"));
                Ui.WaitFor(() => Data(window)?.Rows is { RowCount: 100, Offset: 0 } && !pages.IsVisible, Showing);
                mode.SelectedIndex = 0;
                // Narrow, a button stands in the fields' place and opens them; a filter applied gives the rows the keys, and Find's keys the field.
                window.Width = MainWindow.SmallestWidth;
                Ui.Settle();
                TextBox sought = Tab<TextBox>(window, "DatabaseFilterValue");
                ToggleButton filterButton = Tab<ToggleButton>(window, "DatabaseFilterButton");
                Assert.True(ShrinkingRow.HasGone(Tab<Control>(window, "DatabaseFilterPlace")) && !ShrinkingRow.HasGone(filterButton) && filterButton.Bounds.Width > 0 && filterButton.IsChecked == false,
                    "At the window's narrowest the filter shows neither its fields nor its button");
                // From DB Deck, where the keys stay as a table opens from it.
                ListBox deck = Explorer(window).GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "DatabaseTree");
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Title == "Products"));
                Ui.Settle();
                Ui.Click(deck.GetVisualDescendants().OfType<ListBoxItem>().Single(i => i.DataContext == deck.SelectedItem));
                Assert.True(deck.IsKeyboardFocusWithin, "DB Deck's tree did not take the keys");
                Ui.Click(filterButton);
                Ui.Settle();
                Assert.True(!ShrinkingRow.HasGone(filterButton) && filterButton.Opacity == 1, "The filter's button leaves the bar as its fields open under it");
                sought.Text = "product 10";
                sought.Focus();
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => Data(window) is { Reading: false, Rows.RowCount: 7 }, "the rows the narrow bar's filter keeps");
                Ui.Settle();
                Assert.True(filterButton.IsChecked == true, "The filter's button isn't marked while one is in force");
                (int Row, int Column) stood = products.Caret;
                Ui.Press(window, "DOWN");
                Assert.True(products.IsFocused && products.Caret == (stood.Row + 1, stood.Column), $"After a filter Down went from {stood} to {products.Caret}, the keys with {window.FocusManager?.GetFocusedElement()}");
                Ui.Press(window, Ui.Shortcut(AppActions.Find));
                Assert.True(sought.IsKeyboardFocusWithin, $"Find's keys left the keys with {window.FocusManager?.GetFocusedElement()}");
                sought.Text = "product 100";
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => Data(window) is { Reading: false, Rows.RowCount: 1 }, "the rows of the filter changed by keys alone");
                Assert.True(window.Perform(AppActions.DatabaseTableClearFilter), "Clear Filter did not run");
                Ui.WaitFor(() => Data(window) is { Reading: false, Rows.RowCount: 100 }, "Products unfiltered again");
                // Submit and Revert, let go of while nothing waited, come back in sight with the first change.
                Button[] kept = [Tab<Button>(window, "DatabaseSubmit"), Tab<Button>(window, "DatabaseRevert")];
                Assert.All(kept, button => Assert.True(ShrinkingRow.HasGone(button)));
                Write(window, products, (0, 1), "Waiting");
                Ui.Settle();
                Assert.All(kept, button => Assert.True(!ShrinkingRow.HasGone(button) && button.Opacity == 1 && button.Bounds.Width > 0, $"{button.Name} is out of sight with a change waiting"));
                Assert.True(window.Perform(AppActions.DatabaseRevert), "Revert did not run");
                window.Width = 1200;
                Ui.Settle();
                Assert.True(!ShrinkingRow.HasGone(Tab<Control>(window, "DatabaseFilterPlace")) ^ !ShrinkingRow.HasGone(filterButton), "The filter shows both its fields and its button, or neither");
            });
            Flow.Step("cells written, rows added and deleted wait as changes, Undo and Redo stepping through them, until Submit writes them as one", () =>
            {
                CellGrid grid = Tab<CellGrid>(window, "DatabaseTabResults");
                DatabaseTableTab data = Data(window)!;
                Write(window, grid, (0, 1), "New product");
                Write(window, grid, (1, 2), "a note");
                Assert.Equal(CellMark.Changed, data.Shown!.MarkOf(0, 1));
                Assert.True(data.Shown.IsNull(2, 2) && !data.Shown.IsNull(1, 2) && !data.Shown.IsNull(100, 2), "NULL is not told from a value, or an empty row's cell is taken for it");
                Assert.Equal("Product 1", Scalar(folder, "SELECT Name FROM Products WHERE Id=1"));
                Assert.True(data.Document.HasPending, "A table with changes not written shows no mark on its tab");
                grid.Choose((3, 0), (3, 0));
                Assert.True(window.Perform(AppActions.DatabaseDeleteRows), "Delete Rows did not run");
                Assert.Equal(CellMark.Deleted, data.Shown.RowMark(3));
                Assert.True(window.Perform(AppActions.DatabaseAddRow), "Add Row did not run");
                Assert.NotNull(grid.Writing);
                grid.Writing!.Text = "500";
                Ui.Press(window, "ENTER");
                Assert.True(grid.BeginWriting(), "The added row's next cell could not be written");
                grid.Writing!.Text = "Added";
                Ui.Press(window, "ENTER");
                Assert.Equal(CellMark.Added, data.Shown.RowMark(100));
                Assert.Equal("Added", data.Shown.Cell(100, 1));
                Assert.True(data.Shown.IsNumber(100, 0), "An added row's Id does not stand where its column's numbers do");
                ShrinkingRow bar = Tab<ShrinkingRow>(window, "DatabaseTableBar");
                TextBlock changes = Tab<TextBlock>(window, "DatabaseTabSummary");
                Assert.True(changes.IsEffectivelyVisible && changes.Text == data.EditsSaid.Shown, $"The pending edits read '{changes.Text}'");
                // What the bar lets go of goes in this order, Submit and Revert kept while changes wait.
                string[] givesWay = ["DatabaseLastPage", "DatabaseFirstPage", "DatabasePageSize", "DatabaseCountRows", "DatabaseFilterPlace", "DatabaseExport",
                    "DatabaseDeleteRows", "DatabaseAddRow", "DatabaseTableCancel", "DatabaseReadAgain"];
                void CheckToolbar()
                {
                    NumericUpDown number = Tab<NumericUpDown>(window, "DatabasePageNumber");
                    Avalonia.Point at = Avalonia.VisualExtensions.TranslatePoint(number, default, bar)!.Value;
                    double tools = Avalonia.VisualExtensions.TranslatePoint(Tab<Button>(window, "DatabaseTableMore"), default, bar)!.Value.X;
                    Assert.True(number.IsEffectivelyVisible && number.Bounds.Width > 0 && at.X > tools && at.Y >= 0 && at.Y + number.Bounds.Height <= bar.Bounds.Height,
                        $"The page field at {at} should be level with and to the right of the table tools, More at {tools}, in {bar.Bounds}");
                    string[] gone = [.. givesWay.Where(name => ShrinkingRow.HasGone(Tab<Control>(window, name)))];
                    Assert.True(gone.SequenceEqual(givesWay.Take(gone.Length)) && gone.Contains("DatabaseLastPage") == gone.Contains("DatabaseFirstPage")
                        && !ShrinkingRow.HasGone(Tab<Control>(window, "DatabaseSubmit")) && !ShrinkingRow.HasGone(Tab<Control>(window, "DatabaseRevert")),
                        $"The bar let go of [{string.Join(", ", gone)}] with changes waiting, where it gives way as [{string.Join(", ", givesWay)}] and keeps Submit and Revert");
                }
                window.Width = 2400;
                Ui.Settle();
                CheckToolbar();
                Assert.DoesNotContain(bar.Children, part => ShrinkingRow.HasGone(part) && ShrinkingRow.GetStandsInFor(part) is null);
                window.Width = MainWindow.SmallestWidth;
                Ui.Settle();
                CheckToolbar();
                Assert.Contains(bar.Children, ShrinkingRow.HasGone);
                Assert.True(bar.Bounds.Height < 2 * Tab<Button>(window, "DatabaseTableMore").Bounds.Height, $"The table's bar stands {bar.Bounds.Height} high, in rows, at the window's narrowest");
                window.Width = 1200;
                Ui.Settle();
                Assert.True(window.Perform(Passenger.Editor.EditorActions.Undo), "Undo did not run in the table");
                Assert.Equal(string.Empty, data.Shown.Cell(100, 1));
                Assert.True(window.Perform(Passenger.Editor.EditorActions.Redo), "Redo did not run in the table");
                Assert.Equal("Added", data.Shown.Cell(100, 1));
                Assert.True(window.Perform(AppActions.DatabaseRevert), "Revert did not run");
                Assert.True(data.Edits.IsEmpty);
                Assert.True(window.Perform(Passenger.Editor.EditorActions.Undo), "Undo did not take back the revert");
                Assert.Equal(DatabaseWords.ChangesPending(Words.Verbatim("2 rows changed, 1 row deleted, 1 row added")).English, data.EditsSaid.English);
                Assert.Equal("Product 1", Scalar(folder, "SELECT Name FROM Products WHERE Id=1"));
                // A cell shown with a secret masked is written as shown, what the mask hid kept where the mask still stands.
                int masked = Enumerable.Range(0, data.Shown.RowCount).First(r => data.Shown.Cell(r, 0) == "5");
                grid.Choose((masked, 2), (masked, 2));
                Assert.True(grid.BeginWriting(), "The masked cell could not be written");
                Assert.Equal($"https://alice:{ContainerSecrets.Masked}@example.com/old", grid.Writing!.Text);
                grid.Writing.Text = grid.Writing.Text.Replace("/old", "/new", StringComparison.Ordinal);
                Ui.Press(window, "ENTER");
                grid.Focus();
                Ui.Press(window, window.Actions.Keymap.ShortcutsFor(AppActions.KeysIn(AppActions.DatabaseSubmit))[0].First.Notation());
                Ui.WaitFor(() => data.Edits.IsEmpty && !data.Reading, () => data.Said.English);
                Assert.Equal(100, data.Rows?.RowCount);
                Assert.False(data.Document.HasPending);
                Assert.Equal("New product", Scalar(folder, "SELECT Name FROM Products WHERE Id=1"));
                Assert.Equal("a note", Scalar(folder, "SELECT Note FROM Products WHERE Id=2"));
                Assert.Null(Scalar(folder, "SELECT Name FROM Products WHERE Id=4"));
                Assert.Equal("Added", Scalar(folder, "SELECT Name FROM Products WHERE Id=500"));
                Assert.Equal("https://alice:kept-in-cell@example.com/new", Scalar(folder, "SELECT Note FROM Products WHERE Id=5"));
            });
            Flow.Step("a row changed elsewhere since it was read refuses the changes, none written, and the tab asks before it closes with them", () =>
            {
                CellGrid grid = Tab<CellGrid>(window, "DatabaseTabResults");
                DatabaseTableTab data = Data(window)!;
                Write(window, grid, (1, 1), "Not this either");
                Write(window, grid, (0, 1), "Must not overwrite");
                Sql(folder, "UPDATE Products SET Name='Changed elsewhere' WHERE Id=1");
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.WaitFor(() => window.Status?.Contains("changed since it was read", StringComparison.Ordinal) == true, () => $"{data.Said.English}, the status bar saying '{window.Status}'");
                Assert.Equal("Changed elsewhere", Scalar(folder, "SELECT Name FROM Products WHERE Id=1"));
                Assert.Equal("Product 2", Scalar(folder, "SELECT Name FROM Products WHERE Id=2"));
                Assert.False(data.Edits.IsEmpty, "The changes refused were dropped");
                Assert.NotNull(window.CloseSolution());
                Ui.ClickButton(Question(window), "Cancel");
                Ui.Settle();
                Assert.True(window.Folder is not null && !data.Edits.IsEmpty, "Close Solution dropped the table's changes not written");
                Assert.False(window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, data.Document), "The tab closed with changes not written");
                Ui.ClickButton(Question(window), "Discard");
                Ui.WaitFor(() => window.EditorArea.Groups.SelectMany(g => g.Tabs).All(t => t.Document.DatabaseTable is null), "the table's tab closed");
                Assert.Equal("Product 2", Scalar(folder, "SELECT Name FROM Products WHERE Id=2"));
            });
            Flow.Step("a connection's console runs the statement at the caret on Run Statement's keys, its rows in a grid under it", () =>
            {
                string console = Path.Combine(Passenger.App.State.ProjectState.FolderOf(settings, folder), "consoles", "Shop.sql");
                Directory.CreateDirectory(Path.GetDirectoryName(console)!);
                File.WriteAllText(console, "SELECT Name FROM Products WHERE Id < 4 ORDER BY Id;\nSELECT COUNT(*) AS n FROM Orders;\nSELECT * FROM Nope;\n");
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Shop"));
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.Active?.Path == PathNames.Canonical(console) && window.EditorArea.ActiveGroup.Console is not null, "Shop's console with its results under it");
                Assert.True(window.EditorArea.ActiveGroup.SideUnder, "A console's results stand beside its SQL, not under it");
                // Before anything runs, its Output tab says what fills it, and its drop-downs are named for a screen reader.
                Passenger.App.ToolWindows.EmptyState idle = Tab<Passenger.App.ToolWindows.EmptyState>(window, "ConsoleNoOutput");
                Assert.True(idle.IsEffectivelyVisible && idle.Text == DatabaseWords.ConsoleIdle.Shown, $"A console's Output tab before a run says {(idle.IsEffectivelyVisible ? idle.Text : "nothing")}");
                Assert.Equal(["Connection", "Commit"], new[] { "ConsoleConnection", "ConsoleCommit" }.Select(n => AutomationProperties.GetName(Tab<ComboBox>(window, n))));
                CodeEditor editor = window.EditorArea.CodeEditor;
                editor.Selections = SelectionSet.Single(5);
                string keys = window.Actions.Keymap.ShortcutsFor(AppActions.KeysIn(AppActions.DatabaseRun))[0].First.Notation();
                Ui.Press(window, keys);
                SqlConsole sql = window.EditorArea.ActiveGroup.Console!.Console!;
                Ui.WaitFor(() => !sql.Running && sql.Results.Count == 1, () => sql.Said.English);
                Assert.Equal(["Changed elsewhere", "Product 2", "Product 3"], Enumerable.Range(0, 3).Select(r => sql.Results[0].Sets[0].Cell(r, 0)));
                Assert.True(editor.Document.Snapshot.ToString().Count(c => c == '\n') == 3, "Run Statement's keys also broke the console's line");
                CellGrid grid = window.EditorArea.ActiveGroup.Console!.Grid;
                Ui.WaitFor(() => grid.IsVisible && grid.Table?.RowCount == 3, "the result's grid");
                grid.Choose((0, 0), (2, 0));
                Assert.Equal("Changed elsewhere\nProduct 2\nProduct 3", grid.ChosenText().ReplaceLineEndings("\n").TrimEnd());
                // Its header sorts the result as a table file's does, then back to the order it came in.
                Ui.Click(grid, grid.SortArrow(0).Center);
                Ui.WaitFor(() => grid.Table?.Sort == (0, false), "the result sorted by Name");
                Ui.Click(grid, grid.SortArrow(0).Center);
                Ui.WaitFor(() => grid.Table is { Sort: { Column: 0, Descending: true } } sorted && sorted.Cell(0, 0) == "Product 3", () => $"the result sorted by Name, last first: {grid.Table?.Cell(0, 0)}");
                Ui.Click(grid, grid.SortArrow(0).Center);
                Ui.WaitFor(() => grid.Table is { Sort: null } unsorted && unsorted.Cell(0, 0) == "Changed elsewhere", "the result in the order it came in");
                editor.Focus();
                Ui.WaitFor(() => editor.IsKeyboardFocusWithin, "the keys back in the console's SQL");
            });
            Flow.Step("New Query Console gives the same connection another blank tab, and Open follows the last tab used", () =>
            {
                Passenger.App.Workspace.OpenDocument first = window.EditorArea.Active!;
                SqlConsole original = window.EditorArea.ActiveGroup.Console!.Console!;
                string text = first.Text.Snapshot.ToString();
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Shop"));
                ListBox tree = Explorer(window).GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "DatabaseTree");
                Ui.ChooseFromMenu(tree, ActionTitles.DatabaseNewConsole.English);
                Ui.WaitFor(() => window.EditorArea.Active != first && window.EditorArea.ActiveGroup.Console?.Console is not null, "a second console for Shop");
                Passenger.App.Workspace.OpenDocument second = window.EditorArea.Active!;
                SqlConsole other = window.EditorArea.ActiveGroup.Console!.Console!;
                Assert.NotEqual(first.Name, second.Name);
                Assert.Equal(original.Connection, other.Connection);
                Assert.Equal(string.Empty, second.Text.Snapshot.ToString());
                Assert.Empty(other.Results);
                Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 1;
                Run(window, "SELECT 42");
                Assert.Equal("42", Assert.Single(other.Results).Sets[0].Cell(0, 0));
                Assert.True(other.InTransaction, other.Said.English);
                Assert.False(original.InTransaction);
                Assert.True(window.Perform(AppActions.DatabaseRollback), "Rollback did not run");
                Ui.WaitFor(() => !other.InTransaction && !other.Running, () => other.Said.English);
                Assert.True(window.EditorArea.Save(second));
                Assert.Same(other, ConsoleOn(window, "Shop"));
                window.EditorArea.Activate(first);
                Assert.Same(original, ConsoleOn(window, "Shop"));
                Assert.Equal(text, first.Text.Snapshot.ToString());
                Assert.Equal("Changed elsewhere", Assert.Single(original.Results).Sets[0].Cell(0, 0));
                Assert.True(window.EditorArea.Close(second));
                Ui.Settle();
                window.EditorArea.CodeEditor.Focus();
            });
            Flow.Step("a closed query console is listed in Recent Files under its connection's name, found by it and opened again", () =>
            {
                // Shop's second console, closed by the step before, its first shown.
                Passenger.App.Workspace.OpenDocument shown = window.EditorArea.Active!;
                const string name = "Shop 2.sql";
                string path = Path.Combine(Path.GetDirectoryName(shown.Path)!, name);
                Assert.True(window.EditorArea.Find(path) is null, $"{name} is still open");
                Passenger.App.Navigation.SymbolPopup recent = window.ShowRecentFiles();
                Ui.WaitFor(() => recent.Rows.Any(r => r.Name == name), () => $"the closed console {name} among Recent Files ({string.Join(", ", recent.Rows.Select(r => r.Name))})");
                Assert.Equal("Shop", recent.Rows.First(r => r.Name == name).Where?.English);
                recent.Query = "Shop";
                Ui.WaitFor(() => recent.Rows.FirstOrDefault()?.Name == name, () => $"the closed console first among Recent Files found by its connection's name ({string.Join(", ", recent.Rows.Select(r => r.Name))})");
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => window.EditorArea.ActiveFile is { } opened && Passenger.Core.PathNames.Same(opened.Path, path), "the closed console open again");
                Assert.True(window.EditorArea.Close(window.EditorArea.ActiveFile!));
                window.EditorArea.Activate(shown);
                Ui.Settle();
                window.EditorArea.CodeEditor.Focus();
            });
            Flow.Step("statements chosen run in turn, each set in its own grid, a failure ending the run said under them", () =>
            {
                // A view over a table since dropped, which SQLite can't read, costs completion its own columns alone once this run has it read again.
                Sql(folder, "CREATE TABLE Gone (x); CREATE VIEW Older AS SELECT x FROM Gone; DROP TABLE Gone");
                CodeEditor editor = window.EditorArea.CodeEditor;
                editor.Select(new TextRange(0, editor.Document.Snapshot.Length));
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                SqlConsole sql = window.EditorArea.ActiveGroup.Console!.Console!;
                Ui.WaitFor(() => !sql.Running && sql.Results.Count == 3, () => sql.Said.English);
                Assert.Equal("0", sql.Results[1].Sets[0].Cell(0, 0));
                Assert.Contains("Nope", sql.Results[2].Error?.English, StringComparison.Ordinal);
                Assert.Contains("Failed after 2 statements", sql.Said.English, StringComparison.Ordinal);
                SqlConsoleView view = window.EditorArea.ActiveGroup.Console!;
                // Said once, in the status bar, where the console's run bar said it again.
                Assert.Equal(sql.Said.Shown, window.Status);
                Assert.DoesNotContain(view.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == sql.Said.Shown);
                Assert.Equal(["ConsoleResult1", "ConsoleResult2", "ConsoleOutputTab", "ConsoleHistoryTab"], view.GetVisualDescendants().OfType<ToggleButton>().Where(t => t.Name?.StartsWith("Console", StringComparison.Ordinal) == true).Select(t => t.Name));
                Assert.Contains("no such table: Nope", view.GetVisualDescendants().OfType<SelectableTextBlock>().Single(t => t.Name == "ConsoleOutput").Text, StringComparison.Ordinal);
            });
            Flow.Step("completion offers the live schema: a table's columns after its alias, and the tables its statement may name", () =>
            {
                CodeEditor editor = window.EditorArea.CodeEditor;
                editor.Select(new TextRange(0, editor.Document.Snapshot.Length));
                window.KeyTextInput("SELECT  FROM Products p");
                Ui.Press(window, "ESCAPE");
                editor.Selections = SelectionSet.Single("SELECT ".Length);
                window.KeyTextInput("p");
                window.KeyTextInput(".");
                Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Name") && window.Assist.CompletionLabels.Contains("Note"),
                    () => $"Products' columns after p., where the list shows {string.Join(", ", window.Assist.CompletionLabels.Take(8))}");
                Assert.DoesNotContain("Orders", window.Assist.CompletionLabels);
                Ui.Press(window, "ESCAPE");
                editor.Selections = SelectionSet.Single(editor.Document.Snapshot.Length);
                window.KeyTextInput(" JOIN ");
                window.KeyTextInput("O");
                Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Orders") && window.Assist.CompletionLabels.Contains("Older"), () => $"the tables, where the list shows {string.Join(", ", window.Assist.CompletionLabels.Take(8))}");
                Ui.Press(window, "ESCAPE");
                // Asked for by its action too, whatever language the file is in.
                Ui.Run(window, AppActions.Complete);
                Ui.WaitFor(() => window.Assist.CompletionLabels.Contains("Orders"), () => $"the tables asked for by the keys, where the status bar says {window.Status}");
                Ui.Press(window, "ESCAPE");
                Sql(folder, "DROP VIEW Older");
                // Typed on before the schema came, the name has its list all the same: no later letter asks for one.
                Func<OpenDocument, (DatabaseKind Kind, Task<SqlCatalog?> Catalog)?>? live = window.Assist.SqlLive;
                TaskCompletionSource read = new(TaskCreationOptions.RunContinuationsAsynchronously);
                try
                {
                    window.Assist.SqlLive = document => live?.Invoke(document) is { } known ? (known.Kind, Late(known.Catalog, read.Task)) : null;
                    Ui.Press(window, "BACK_SPACE");
                    foreach (char letter in "Ord")
                    {
                        window.KeyTextInput(letter.ToString());
                    }
                    read.SetResult();
                    Ui.WaitFor(() => window.Assist.CompletionLabels.FirstOrDefault() == "Orders",
                        () => $"Orders for Ord typed before the schema came, where the list shows [{string.Join(", ", window.Assist.CompletionLabels.Take(8))}]");
                }
                finally
                {
                    read.TrySetResult();
                    window.Assist.SqlLive = live;
                }
                Ui.Press(window, "ESCAPE");

                static async Task<SqlCatalog?> Late(Task<SqlCatalog?> catalog, Task until)
                {
                    await until;
                    return await catalog;
                }
            });
            Flow.Step("an object's DDL opens read-only as SQL, a table's triggers are listed, and its scripts are written into the console, never run", () =>
            {
                Open(window, "Orders");
                Open(window, "Triggers");
                DatabaseNode trigger = Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Trigger);
                Assert.Equal(("Noted", "after insert"), (trigger.Title, trigger.Detail.English));
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "Products"));
                Assert.True(window.Perform(AppActions.DatabaseShowDdl), "Show DDL did not run");
                Ui.WaitFor(() => window.EditorArea.Active?.Name == "Products.sql" && !window.Database.Busy, () => window.Database.Said.English);
                Passenger.App.Workspace.OpenDocument ddl = window.EditorArea.Active!;
                Assert.Equal("CREATE TABLE Products (Id INTEGER PRIMARY KEY, Name TEXT NOT NULL, Note TEXT);\n\nCREATE INDEX ProductNames ON Products(Name);\n",
                    ddl.Text.Snapshot.ToString());
                Assert.True(ddl.IsReadOnly, "A table's DDL opened for writing");
                Assert.Equal(Passenger.Languages.Language.Sql, ddl.Language);
                ListBox tree = Explorer(window).GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "DatabaseTree");
                Explorer(window).Choose(trigger);
                Ui.Settle();
                Ui.Click(tree.GetVisualDescendants().OfType<ListBoxItem>().Single(i => i.DataContext == trigger));
                Ui.Press(window, window.Actions.Keymap.ShortcutsFor(AppActions.GoToDeclaration)[0].First.Notation());
                Ui.WaitFor(() => window.EditorArea.Active?.Name == "Orders.Noted.sql" && !window.Database.Busy, () => window.Database.Said.English);
                Assert.StartsWith("CREATE TRIGGER Noted AFTER INSERT ON Orders", window.EditorArea.Active!.Text.Snapshot.ToString(), StringComparison.Ordinal);
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Index && r.Title.StartsWith("ProductNames", StringComparison.Ordinal)));
                Assert.True(window.Perform(AppActions.DatabaseScriptDrop), "Generate Drop Script did not run");
                Ui.WaitFor(() => window.EditorArea.Active?.Name == "Shop.sql" && !window.Database.Busy, () => window.Database.Said.English);
                CodeEditor editor = window.EditorArea.CodeEditor;
                Assert.EndsWith("\nDROP INDEX \"ProductNames\";\n", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
                Selection written = editor.Selections.Primary;
                Assert.True("DROP INDEX \"ProductNames\";" == editor.Document.Snapshot.ToString()[written.Start..written.End],
                    $"The script written is not what is chosen: {written} of {editor.Document.Snapshot.Length} in {editor.Document.Snapshot.ToString().ReplaceLineEndings("⏎")}");
                Assert.Equal("ProductNames", Scalar(folder, "SELECT name FROM sqlite_schema WHERE type = 'index' AND name = 'ProductNames'"));
                Open(window, "Views");
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.View && r.Title == "Cheap"));
                Assert.True(window.Perform(AppActions.DatabaseScriptAlter), "Generate Alter Script did not run");
                Ui.WaitFor(() => !window.Database.Busy && editor.Document.Snapshot.ToString().Contains("DROP VIEW", StringComparison.Ordinal), () => window.Database.Said.English);
                Assert.EndsWith("DROP VIEW \"Cheap\";\nCREATE VIEW Cheap AS SELECT * FROM Products WHERE Id < 3;\n", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);

                // An agent reads a view's and a trigger's definition as Show DDL does.
                Passenger.App.Mcp.PassengerTools tools = new(window);
                Passenger.App.Mcp.DatabaseTableInfo cheap = Assert.IsType<Passenger.App.Mcp.DatabaseTableInfo>(Ui.Await(tools.Database(connection: "Shop", table: "Cheap"), "an agent's read of Cheap"));
                Assert.Equal(("view", "CREATE VIEW Cheap AS SELECT * FROM Products WHERE Id < 3;\n"), (cheap.Kind, cheap.Definition));
                Passenger.App.Mcp.DatabaseTableInfo ordered = Assert.IsType<Passenger.App.Mcp.DatabaseTableInfo>(Ui.Await(tools.Database(connection: "Shop", table: "Orders"), "an agent's read of Orders"));
                Assert.StartsWith("CREATE TRIGGER Noted AFTER INSERT ON Orders", Assert.Single(ordered.Triggers).Definition, StringComparison.Ordinal);
            });
            Flow.Step("the schema diagram chooses a table by the arrows, the nearest that way, copies as Mermaid and opens a table on Enter", () =>
            {
                Passenger.App.Workspace.OpenDocument console = window.EditorArea.Active!;
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Shop"));
                Assert.True(window.Perform(AppActions.DatabaseDiagram), "Show Schema Diagram did not run");
                Ui.WaitFor(() => window.EditorArea.Active?.DatabaseTab is SchemaDiagramTab { Shown.Panel.Boxes.Count: > 0 }, () => window.Database.Said.English);
                SchemaDiagramTab diagram = (SchemaDiagramTab)window.EditorArea.Active!.DatabaseTab!;
                DiagramCanvas canvas = diagram.Shown!;
                canvas.Focus();
                List<string?> chosen = [];
                foreach (string key in (string[])["RIGHT", "RIGHT", "RIGHT", "LEFT"])
                {
                    Ui.Press(window, key);
                    chosen.Add(canvas.Chosen);
                }
                Assert.Equal(["Products", "Orders", "Orders", "Products"], chosen);
                // A table's tip says what it holds, as every graph's node says itself; a screen reader hears the table chosen.
                Avalonia.Rect products = canvas.Shown("Products")!.Value;
                Ui.Hover(canvas, products.Center);
                Assert.Equal(DatabaseWords.DiagramTableTip("Products", diagram.Schema.Tables.Single(t => t.Name == "Products").Columns.Count, 0,
                    canvas.Panel.Lines.Count(l => l.To == "Products")).Shown, ToolTip.GetTip(canvas));
                Assert.Equal("Products", Avalonia.Automation.Peers.ControlAutomationPeer.CreatePeerForElement(canvas).GetName());
                // The zoom's keys and its bar are every zoomed view's, the zoom shown after its buttons.
                Ui.Press(window, Ui.Command("EQUALS"));
                TextBlock zoomShown = window.EditorArea.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "ZoomShown" && t.IsEffectivelyVisible);
                Assert.True(zoomShown.Text == Numbers.Percent(canvas.Zoom * 100, 0).Shown && canvas.Zoom > 1,
                    $"Zoomed in, the diagram is at {canvas.Zoom:P0} and its bar says '{zoomShown.Text}', where its zoom is shown as every zoomed view's is");
                Assert.True(window.Perform(AppActions.DatabaseDiagramLayOut), $"Lay Out Schema Diagram Again did not run: {Ui.Said(window)}");
                // Copied as Mermaid, as Aspire's graph is: a table an entity, a foreign key a line from the table it refers to.
                Ui.Click(window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == AppActions.DatabaseDiagramMermaid));
                string mermaid = window.Copied.FirstOrDefault().Text ?? string.Empty;
                Assert.True(mermaid.StartsWith("erDiagram\n", StringComparison.Ordinal) && mermaid.Contains("[\"Products\"] {", StringComparison.Ordinal)
                    && System.Text.RegularExpressions.Regex.IsMatch(mermaid, "\n    e[01] \\|o--o\\{ e[01] : "), $"The diagram copied as Mermaid: {mermaid}");
                canvas.Focus();
                Ui.Press(window, "RIGHT");
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => Data(window) is { Reading: false, Table.Name: "Orders" }, () => window.Database.Said.English);
                window.EditorArea.Close(window.EditorArea.Active!);
                window.EditorArea.Close(diagram.Document);
                window.EditorArea.Activate(console);
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "the console again");
            });
            Flow.Step("a statement's parameters are asked for before it runs and remembered, a file runs whole to its first failure, and the history runs one again", () =>
            {
                SqlConsole sql = window.EditorArea.ActiveGroup.Console!.Console!;
                Replace(window, "SELECT Name FROM Products WHERE Id = :id");
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                ConfirmDialog asked = Confirm(window);
                TextBox id = asked.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "SqlParameter0");
                Assert.Equal(string.Empty, id.Text);
                id.Text = "2";
                Ui.ClickButton(asked, "Run");
                Ui.WaitFor(() => !sql.Running && sql.Results is [{ Error: null }], () => sql.Said.English);
                Assert.Equal("Product 2", sql.Results[0].Sets[0].Cell(0, 0));
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                asked = Confirm(window);
                Assert.Equal("2", asked.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "SqlParameter0").Text);
                Ui.ClickButton(asked, "Cancel");
                Ui.WaitFor(() => sql.Said.English == "Not run.", () => sql.Said.English);

                // Each statement's numbered places are its own, SQLite refusing one whose first place is never bound.
                Replace(window, "SELECT Name FROM Products WHERE Id = ?;\nSELECT Name FROM Products WHERE Id = ?5;");
                window.EditorArea.CodeEditor.Selections = SelectionSet.Single(0);
                Assert.True(window.Perform(AppActions.DatabaseRunFile), "Run SQL File did not run");
                asked = Confirm(window);
                asked.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "SqlParameter0").Text = "3";
                asked.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "SqlParameter1").Text = "6";
                Ui.ClickButton(asked, "Run");
                Ui.WaitFor(() => !sql.Running && sql.Results.Count == 2, () => sql.Said.English);
                Assert.Equal(["Product 3", "Product 6"], sql.Results.Select(r => r.Error?.English ?? r.Sets[0].Cell(0, 0)));

                Replace(window, "UPDATE Products SET Note = 'one' WHERE Id = 3;\nSELECT Note FROM Products WHERE Id = 3;\nSELECT * FROM Nope;\nUPDATE Products SET Note = 'never' WHERE Id = 3;");
                window.EditorArea.CodeEditor.Selections = SelectionSet.Single(0);
                Assert.True(window.Perform(AppActions.DatabaseRunFile), "Run SQL File did not run");
                Ui.WaitFor(() => !sql.Running && sql.Results.Count == 3, () => sql.Said.English);
                Assert.Equal("one", Scalar(folder, "SELECT Note FROM Products WHERE Id = 3"));
                Assert.Contains("Failed after 2 statements", sql.Said.English, StringComparison.Ordinal);
                string output = Tab<SelectableTextBlock>(window, "ConsoleOutput").Text ?? string.Empty;
                Assert.Contains("-- 1 row changed", output, StringComparison.Ordinal);
                Assert.Contains("no such table: Nope", output, StringComparison.Ordinal);

                Ui.Press(window, window.Actions.Keymap.ShortcutsFor(AppActions.KeysIn(AppActions.DatabaseHistory))[0].First.Notation());
                SqlConsoleView view = window.EditorArea.ActiveGroup.Console!;
                Ui.WaitFor(() => Tab<ListBox>(window, "ConsoleHistory").IsEffectivelyVisible, "the console's history");
                Assert.Equal(["SELECT * FROM Nope", "SELECT Note FROM Products WHERE Id = 3", "UPDATE Products SET Note = 'one' WHERE Id = 3"],
                    view.HistoryShown.Take(3).Select(r => r.Statement));
                Assert.True(view.HistoryShown[0].Failed, "The failed statement is not kept as failed");
                Tab<TextBox>(window, "ConsoleFilter").Text = "count";
                Ui.Settle();
                SqlRan counted = Assert.Single(view.HistoryShown);
                Assert.Equal("SELECT COUNT(*) AS n FROM Orders", counted.Statement);
                ListBox history = Tab<ListBox>(window, "ConsoleHistory");
                history.SelectedItem = counted;
                Ui.Settle();
                Ui.Click(history.GetVisualDescendants().OfType<ListBoxItem>().Single(i => Equals(i.DataContext, counted)));
                Ui.Press(window, "ENTER");
                CodeEditor editor = window.EditorArea.CodeEditor;
                Assert.EndsWith("\n\nSELECT COUNT(*) AS n FROM Orders;\n", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                Ui.WaitFor(() => !sql.Running && sql.Results is [{ Error: null, Statement: "SELECT COUNT(*) AS n FROM Orders" }], () => sql.Said.English);
                Tab<TextBox>(window, "ConsoleFilter").Text = string.Empty;
            });
            Flow.Step("a SQL file runs whole from the Explorer's menu, asked first which connection it runs against, and lays out by its .editorconfig and breaks", () =>
            {
                Passenger.App.Workspace.OpenDocument console = window.EditorArea.Active!;
                window.ShowToolWindow(ToolWindowIds.Explorer);
                Ui.WaitFor(() => window.ExplorerView.Tree.Rows.Any(r => r.Name == "seed.sql"), "seed.sql in the Explorer");
                Ui.ChooseFromRowMenu(window, window.ExplorerView.Tree.Rows.First(r => r.Name == "seed.sql"), "Run SQL File");
                Ui.ClickButton(Question(window), window.Database.Sources.Single(s => s.Name == "Shop").ToString());
                Ui.WaitFor(() => window.EditorArea.Active?.Name == "seed.sql" && window.EditorArea.ActiveGroup.Console?.Console is { Running: false, Results.Count: 2 },
                    () => window.EditorArea.ActiveGroup.Console?.Console?.Said.English ?? window.Status ?? string.Empty);
                Assert.Equal("seeded", window.EditorArea.ActiveGroup.Console!.Console!.Results[1].Sets[0].Cell(0, 0));
                Assert.Equal("seeded", Scalar(folder, "SELECT Note FROM Products WHERE Id = 7"));
                Assert.True(window.Perform(AppActions.Reformat), "Reformat Code did not run");
                Ui.WaitFor(() => window.EditorArea.CodeEditor.Document.Snapshot.ToString().StartsWith("UPDATE", StringComparison.Ordinal), "seed.sql laid out");
                Assert.Equal("UPDATE Products\r\nSET Note = 'seeded'\r\nWHERE Id = 7;\r\nSELECT Note\r\nFROM Products\r\nWHERE Id = 7\r\n  AND Name IS NOT NULL;\r\n",
                    window.EditorArea.CodeEditor.Document.Snapshot.ToString());
                Assert.True(window.Perform(AppActions.Save), "Save did not run");
                window.EditorArea.Activate(console);
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "the console again");
                window.EditorArea.CodeEditor.Focus();
            });
            Flow.Step("a console marks a column its connection's schema lacks, and explains a statement as a plan's tree without running it", () =>
            {
                Passenger.App.Workspace.OpenDocument file = window.EditorArea.Active!;
                Replace(window, "SELECT Nme FROM Products WHERE Id = 2");
                Ui.WaitFor(() => file.Markers.Any(m => m.Message.Contains("Nme", StringComparison.Ordinal)), () => $"the unknown column marked, where the marks are {string.Join("; ", file.Markers.Select(m => m.Message))}");
                Marker unknown = file.Markers.Single();
                Assert.Equal("Nme", file.Text.Snapshot.ToString()[unknown.Range.Start..unknown.Range.End]);
                Replace(window, "UPDATE Products SET Note = 'planned' WHERE Id = 2");
                Ui.WaitFor(() => file.Markers.Count == 0, () => string.Join("; ", file.Markers.Select(m => m.Message)));
                Assert.True(window.Perform(AppActions.DatabaseExplain), "Explain Plan did not run");
                SqlConsole sql = window.EditorArea.ActiveGroup.Console!.Console!;
                SqlConsoleView view = window.EditorArea.ActiveGroup.Console!;
                Ui.WaitFor(() => !sql.Running && sql.Plan is not null && Tab<TreeList>(window, "ConsolePlan").IsEffectivelyVisible, () => sql.Said.English);
                Assert.Contains(view.PlanShown, r => r.Step.Operation.English.StartsWith("SEARCH Products", StringComparison.Ordinal));
                Assert.Equal("a note", Scalar(folder, "SELECT Note FROM Products WHERE Id = 2"));
            });
            Flow.Step("Reformat Code lays a console's SQL out, its comments and strings as written", () =>
            {
                Replace(window, "select Name, 'a;b' from Products -- kept\nwhere Id = 1 and Note is null");
                Assert.True(window.Perform(AppActions.Reformat), "Reformat Code did not run");
                Ui.WaitFor(() => window.EditorArea.CodeEditor.Document.Snapshot.ToString().StartsWith("SELECT", StringComparison.Ordinal), "the statement laid out");
                Assert.Equal("SELECT Name,\n       'a;b'\nFROM Products -- kept\nWHERE Id = 1\n    AND Note IS NULL", window.EditorArea.CodeEditor.Document.Snapshot.ToString());
            });
            Flow.Step("a moment kept with its zone shows in this machine's time zone and a reading kept with none as it was read", () =>
            {
                DateTime utc = new DateTime(2026, 12, 5, 18, 39, 49, DateTimeKind.Utc).AddTicks(5_587_420);
                DatabaseRows moments = new(["sold", "stocked"], [[utc, DateTime.SpecifyKind(utc, DateTimeKind.Unspecified)]]);
                Assert.Equal([Moments.Words(new DateTimeOffset(utc), MomentParts.Exact).Shown, Moments.Read(utc).Shown], [moments.Text(0, 0), moments.Text(0, 1)]);
            });
            Flow.Step("a table's chosen cells copy as CSV, tab-separated, JSON and SQL inserts, and the inserts pasted into its console add the rows again", () =>
            {
                Passenger.App.Workspace.OpenDocument console = window.EditorArea.Active!;
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "Products"));
                Assert.True(window.Perform(AppActions.DatabaseOpenTable), "Open Table Data did not run");
                Ui.WaitFor(() => Data(window) is { Reading: false, Rows.RowCount: 100 }, "Products' first page");
                CellGrid grid = Tab<CellGrid>(window, "DatabaseTabResults");
                grid.Focus();
                grid.Choose((0, 0), (1, 2));
                Assert.Equal("Id,Name,Note\n1,Changed elsewhere,\n2,Product 2,a note\n", grid.CopiedAs(AppActions.CopyAsCsv)?.ReplaceLineEndings("\n"));
                Assert.Equal("1\tChanged elsewhere\tNULL\n2\tProduct 2\ta note\n", grid.CopiedAs(AppActions.CopyAsTsv)?.ReplaceLineEndings("\n"));
                Assert.Equal("[\n  {\"Id\":1,\"Name\":\"Changed elsewhere\",\"Note\":null},\n  {\"Id\":2,\"Name\":\"Product 2\",\"Note\":\"a note\"}\n]\n",
                    grid.CopiedAs(AppActions.CopyAsJson)?.ReplaceLineEndings("\n"));
                grid.RaiseEvent(new Avalonia.Input.ContextRequestedEventArgs());
                Ui.Settle();
                Ui.Choose(grid.Menu, "Copy As", "SQL Inserts");
                const string Inserts = "INSERT INTO \"Products\" (\"Id\", \"Name\", \"Note\") VALUES (1, 'Changed elsewhere', NULL);\n"
                    + "INSERT INTO \"Products\" (\"Id\", \"Name\", \"Note\") VALUES (2, 'Product 2', 'a note');\n";
                Ui.WaitFor(() => Ui.Clipboard(window)?.ReplaceLineEndings("\n") == Inserts, () => $"the rows as inserts on the clipboard, where it holds {Ui.Clipboard(window)}");
                Sql(folder, "DELETE FROM Products WHERE Id IN (1, 2)");
                window.EditorArea.Activate(console);
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "the console again");
                CodeEditor editor = window.EditorArea.CodeEditor;
                editor.Focus();
                Assert.Equal(Refusals.NoTableCells.Shown, window.Actions.Run(AppActions.CopyAsJson)?.Shown);
                editor.Select(new TextRange(0, editor.Document.Snapshot.Length));
                Assert.True(window.Perform(EditorActions.Paste), "Paste did not run in the console");
                Ui.WaitFor(() => editor.Document.Snapshot.ToString().ReplaceLineEndings("\n") == Inserts, () => editor.Document.Snapshot.ToString());
                SqlConsole sql = window.EditorArea.ActiveGroup.Console!.Console!;
                Assert.True(window.Perform(AppActions.DatabaseRunFile), "Run SQL File did not run");
                Ui.WaitFor(() => !sql.Running && sql.Results is [{ Error: null }, { Error: null }], () => sql.Said.English);
                Assert.Equal("Changed elsewhere", Scalar(folder, "SELECT Name FROM Products WHERE Id = 1"));
                Assert.Equal("a note", Scalar(folder, "SELECT Note FROM Products WHERE Id = 2"));
            });
            Flow.Step("a table, a filtered table and a result export to CSV, JSON and SQL inserts, one over a CSV of the folder is one command of Undo with Local History keeping what it held, a million rows streamed holding a row at a time, Stop leaves the file as it was, and one over a CSV larger than Local History keeps is undone from the Trash", () =>
            {
                string exports = TestFolders.Create("database-exports-");
                List<string> told = Told(window);
                ListBox tree = Explorer(window).GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "DatabaseTree");
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "Products"));
                Ui.ChooseFromMenu(tree, "Export Data…");
                DatabaseExportDialog dialog = Dialog<DatabaseExportDialog>(window);
                DialogButtonsTests.Check(dialog);
                Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Writes every row of Products to a file, reading them from Shop a row at a time.");
                Field<ComboBox>(dialog, "ExportFormat").SelectedIndex = (int)ExportFormat.Inserts;
                Assert.Contains("SQLite's SQL", dialog.Holds, StringComparison.Ordinal);
                Field<TextBox>(dialog, "ExportTable").Text = "Copied";
                Assert.Equal(".sql", Path.GetExtension(Field<TextBox>(dialog, "ExportFile").Text));
                Field<TextBox>(dialog, "ExportFile").Text = Path.Combine(exports, "products.sql");
                Ui.ClickButton(dialog, "Export");
                Ui.WaitFor(() => told.Any(t => t.StartsWith("Exported 105 rows of Products to products.sql", StringComparison.Ordinal)), () => string.Join("; ", told));
                Sql(folder, "CREATE TABLE Copied (Id INTEGER PRIMARY KEY, Name TEXT NOT NULL, Note TEXT);\n" + File.ReadAllText(Path.Combine(exports, "products.sql")));
                Assert.Equal(105L, Count(folder, "Copied"));
                Assert.Equal("a note", Scalar(folder, "SELECT Note FROM Copied WHERE Id = 2"));

                window.EditorArea.Activate(window.EditorArea.Groups.SelectMany(g => g.Tabs).Select(t => t.Document).Single(d => d.DatabaseTable?.Table.Name == "Products"));
                Tab<ComboBox>(window, "DatabaseFilterColumn").SelectedItem = "Name";
                Filter(window, "product 1");
                Ui.WaitFor(() => Data(window) is { Reading: false, Rows.RowCount: 16 }, "Products whose names hold product 1");
                Tab<CellGrid>(window, "DatabaseTabResults").Focus();
                // The table's tab is shown, but no file: an action on the file shown greys, one on the tab stays.
                ActionContext shown = window.Actions.Context();
                Assert.True((window.Actions.WhyNot(AppActions.ShowFilePath, shown)?.Shown, window.Actions.WhyNot(AppActions.CloseTab, shown)?.Shown) == (Refusals.NoFile.Shown, null),
                    $"With the table's tab shown, File Path says {window.Actions.WhyNot(AppActions.ShowFilePath, shown)?.Shown ?? "nothing"} and Close Tab {window.Actions.WhyNot(AppActions.CloseTab, shown)?.Shown ?? "nothing"}");
                NamesNoMadeUpFile(window, folder);
                Tab<CellGrid>(window, "DatabaseTabResults").Focus();
                Assert.True(window.Perform(AppActions.DatabaseExport), "Export Data did not run from the table");
                dialog = Dialog<DatabaseExportDialog>(window);
                Field<ComboBox>(dialog, "ExportFormat").SelectedIndex = (int)ExportFormat.Json;
                Field<TextBox>(dialog, "ExportFile").Text = Path.Combine(exports, "products.json");
                Ui.ClickButton(dialog, "Export");
                Ui.WaitFor(() => told.Any(t => t.StartsWith("Exported 16 rows of Products to products.json", StringComparison.Ordinal)), () => string.Join("; ", told));
                using (JsonDocument exported = JsonDocument.Parse(File.ReadAllText(Path.Combine(exports, "products.json"))))
                {
                    Assert.Equal(16, exported.RootElement.GetArrayLength());
                    Assert.Equal("Product 10", exported.RootElement[0].GetProperty("Name").GetString());
                }
                Filter(window, string.Empty);

                // A file there now that the dialog offers: it says the export replaces it, and opens on its File field.
                Assert.True(window.Perform(AppActions.DatabaseExport), "Export Data did not run from the table again");
                DatabaseExportDialog offering = Dialog<DatabaseExportDialog>(window);
                string offered = Path.GetFullPath(Field<TextBox>(offering, "ExportFile").Text!, folder);
                if (!File.Exists(offered))
                {
                    offering.Close();
                    Ui.Settle();
                    File.WriteAllText(offered, "Id\n");
                    Assert.True(window.Perform(AppActions.DatabaseExport), "Export Data did not run from the table again");
                    offering = Dialog<DatabaseExportDialog>(window);
                }
                Ui.Settle();
                Assert.True(ReferenceEquals(DialogButtonsTests.Keyed(offering).FocusManager?.GetFocusedElement(), Field<TextBox>(offering, "ExportFile")),
                    $"Export Data offering {offered}, there now, opened on {offering.FocusManager?.GetFocusedElement()}, not its File field, so Enter writes over it unseen");
                Assert.Equal(DatabaseWords.ExportReplaces(Words.Verbatim(Path.GetFileName(offered))).Shown, offering.Replaces);
                offering.Close();
                Ui.Settle();

                // Over a CSV of the folder: one command of Undo, Local History keeping what the file held.
                string over = PathNames.Canonical(Path.Combine(folder, "products.csv"));
                const string HeldBefore = "Id,Name\r\n1,Kept by hand\r\n";
                File.WriteAllText(over, HeldBefore);
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "Products"));
                Ui.ChooseFromMenu(tree, "Export Data…");
                dialog = Dialog<DatabaseExportDialog>(window);
                Field<ComboBox>(dialog, "ExportFormat").SelectedIndex = (int)ExportFormat.Csv;
                Field<TextBox>(dialog, "ExportFile").Text = over;
                Ui.WaitFor(() => dialog.Replaces == DatabaseWords.ExportReplaces(Words.Verbatim("products.csv")).Shown, () => $"Export Data to say it replaces products.csv, where it says \"{dialog.Replaces}\"");
                Ui.ClickButton(dialog, "Export");
                Ui.WaitFor(() => told.Any(t => t.StartsWith("Exported 105 rows of Products to products.csv", StringComparison.Ordinal)), () => string.Join("; ", told));
                Assert.Equal("Id,Name,Note", File.ReadLines(over).First());
                Passenger.App.Editors.CommandHistory.Command done = window.EditorArea.Commands.ToUndo(null)
                    ?? throw new Xunit.Sdk.XunitException($"The export over products.csv left no command for Undo to take back: {window.Status}");
                Assert.Equal("Export Data", done.Name.English);
                Passenger.App.History.LocalHistory history = window.LocalHistory!;
                Ui.WaitFor(() => history.Snapshot().Events.Any(e => e.Kind == Passenger.App.History.HistoryKind.Changed && e.Path == over), "Local History to keep the export over products.csv");
                string? before = history.Snapshot().Events.Last(e => e.Kind == Passenger.App.History.HistoryKind.Changed && e.Path == over).Before;
                string? kept = before is not null && history.Content(before) is { } content ? System.Text.Encoding.UTF8.GetString(content) : null;
                Assert.True(kept == HeldBefore, $"Local History kept {kept ?? "nothing"} as what products.csv held before the export, not {HeldBefore}");
                window.Confirm = (_, _, _) => Task.FromResult(true);
                try
                {
                    window.ExplorerView.Reveal(Path.Combine(folder, "Program.cs"));
                    Ui.Settle();
                    Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Name == "Program.cs"));
                    Ui.Run(window, EditorActions.Undo);
                    Ui.WaitFor(() => File.ReadAllText(over) == HeldBefore, () => $"Undo of the export to put back what products.csv held: {window.Status}");
                }
                finally
                {
                    window.Confirm = null!;
                }

                Sql(folder, "CREATE TABLE Big (Id INTEGER PRIMARY KEY, Name TEXT NOT NULL, Price REAL); WITH RECURSIVE n(x) AS (SELECT 1 UNION ALL SELECT x + 1 FROM n WHERE x < 1000000) "
                    + "INSERT INTO Big SELECT x, 'Item ' || x, x * 0.25 FROM n;");
                window.EditorArea.Activate(window.EditorArea.Documents.Single(d => d.Name == "Shop.sql"));
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "the console again");
                window.EditorArea.CodeEditor.Focus();
                Run(window, "SELECT Id, Name, Price FROM Big ORDER BY Id");
                SqlConsoleView view = window.EditorArea.ActiveGroup.Console!;
                Assert.True(view.ChosenResult is { Rows.More: true }, "The million rows' result was not cut at its first rows");
                TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
                Task<RowExport> held = window.Database.HoldExport(500_000, release.Task);
                Ui.Click(Tab<Button>(window, "ConsoleExport"));
                dialog = Dialog<DatabaseExportDialog>(window);
                Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.StartsWith("Writes every row its statement returns to a file, running it again on Shop", StringComparison.Ordinal) == true);
                string big = Path.Combine(exports, "big.csv");
                Field<ComboBox>(dialog, "ExportFormat").SelectedIndex = (int)ExportFormat.Csv;
                Field<TextBox>(dialog, "ExportFile").Text = big;
                ExportUnsettled(dialog);
                RowExport export = Ui.AwaitPumped(held, "the export held halfway");
                Ui.PumpUntil(() => window.Actions.Work.Of(AppActions.DatabaseExport)?.Stage.Shown.Contains("500,000 rows written", StringComparison.Ordinal) == true,
                    "the export saying the rows it has written");
                (long bytes, string most) = HeldBytes.Of(export, o => o is Avalonia.AvaloniaObject or Delegate or DatabaseSource);
                Assert.True(bytes < 4 << 20, $"Halfway through a million rows the export holds {bytes:N0} bytes, the most in {most}: it holds rows it has written");
                string writing = Assert.Single(Directory.GetFiles(exports, "*" + FileText.SaveSuffix));
                TestContext.Current.TestOutputHelper?.WriteLine($"Halfway through a million rows the export held {bytes:N0} bytes (the most in {most}), {new FileInfo(writing).Length:N0} on disk");
                Assert.True(new FileInfo(writing).Length > 8 << 20, $"Halfway through a million rows only {new FileInfo(writing).Length:N0} bytes are on disk: the rows are not written as they come");
                Assert.False(File.Exists(big), "The file is there before the export has written it whole");
                release.SetResult();
                Ui.WaitFor(() => told.Any(t => t.StartsWith("Exported 1,000,000 rows of Result 1 to big.csv", StringComparison.Ordinal)), () => string.Join("; ", told), TimeSpan.FromMinutes(2));
                long lines = 0;
                string? firstLine = null;
                string? lastLine = null;
                foreach (string line in File.ReadLines(big))
                {
                    if (lines == 0)
                    {
                        firstLine = line;
                    }
                    lastLine = line;
                    lines++;
                }
                Assert.Equal(1_000_001, lines);
                Assert.Equal("Id,Name,Price", firstLine);
                Assert.Equal("1000000,Item 1000000,250000", lastLine);

                long written = new FileInfo(big).Length;
                TaskCompletionSource again = new(TaskCreationOptions.RunContinuationsAsynchronously);
                held = window.Database.HoldExport(100_000, again.Task);
                Ui.Click(Tab<Button>(window, "ConsoleExport"));
                dialog = Dialog<DatabaseExportDialog>(window);
                Assert.Equal(exports, Path.GetDirectoryName(Field<TextBox>(dialog, "ExportFile").Text));
                Field<TextBox>(dialog, "ExportFile").Text = big;
                ExportUnsettled(dialog);
                Ui.AwaitPumped(held, "the second export held");
                // Stop is for programs and builds (#3809), an agent's too: an export is ended by the status bar's own, or by leaving, which asks.
                Working exporting = window.Actions.Work.Of(AppActions.DatabaseExport)!;
                Assert.True(!window.Perform(AppActions.Stop) && window.Builds.WhyNotStop() is not null, "Stop is offered while nothing but an export is under way");
                Ui.AwaitPumped(window.Builds.StopAllAsync(), "an agent's stop");
                Assert.False(exporting.IsStopped, "An agent's stop ended the export");
                List<string> asked = [];
                bool agrees = false;
                window.Confirm = (title, _, _) =>
                {
                    asked.Add(title);
                    return Task.FromResult(agrees);
                };
                Assert.Equal(WindowWords.ClosesOnceDatabaseAnswered.English, window.CloseSolution()?.English);
                agrees = true;
                Assert.True(asked is [var title] && title == DatabaseWords.WorkUnderWay.Shown && !exporting.IsStopped && window.Folder is not null, $"Closing the solution over an export asked [{string.Join(", ", asked)}]");
                Button stop = window.FindControl<Button>("StopWorkButton")!;
                Ui.PumpUntil(() => stop.IsEffectivelyVisible && stop.Bounds.Width > 0, "the status bar's Stop for the export it says is under way");
                // Right after the words it is for, and there still where those are cut in the narrowest window; gone while they are a build's.
                Button words = window.FindControl<Button>("StatusMessage")!;
                (double wide, Words stage) = (window.Width, exporting.Stage);
                foreach ((double width, Words said) in ((double, Words)[])[(wide, stage), (MainWindow.SmallestWidth, stage), (MainWindow.SmallestWidth, Words.Verbatim(new string('w', 300)))])
                {
                    window.Width = width;
                    exporting.Say(said);
                    Ui.PumpUntil(() => stop.TranslatePoint(default, window) is { } at && words.TranslatePoint(new Point(words.Bounds.Width, 0), window) is { } end
                        && words.Bounds.Width > 0 && Math.Abs(at.X - end.X) < 1 && stop.Bounds.Width >= 20
                        && window.InputHitTest(at + new Point(stop.Bounds.Width / 2, stop.Bounds.Height / 2)) is Visual hit && (hit == stop || stop.IsVisualAncestorOf(hit)),
                        $"the status bar's Stop right after the words of its work, {width} wide");
                }
                window.Width = wide;
                exporting.Say(stage);
                using (Working building = window.Actions.Work.Begin(AppActions.Build, "Building")!)
                {
                    Assert.False(stop.IsVisible, "The status bar's Stop, which ends the export, stands after a build's words");
                }
                Ui.PumpUntil(() => stop.IsEffectivelyVisible && stop.Bounds.Width > 0, "the status bar's Stop again once the build is over");
                Ui.Click(stop, settle: false);
                Ui.PumpUntil(() => exporting.IsStopped, "the status bar's Stop to end the export");
                again.SetResult();
                Ui.WaitFor(() => told.Contains("Export stopped: big.csv is as it was"), () => string.Join("; ", told));
                Assert.Equal(written, new FileInfo(big).Length);
                Assert.Empty(Directory.GetFiles(exports, "*" + FileText.SaveSuffix));

                // Over a CSV larger than Local History keeps: Undo brings the one there back from the Trash, Redo puts it there again.
                string trash = TestFolders.Create("database-trash-");
                Trash.Folder = trash;
                window.Confirm = (_, _, _) => Task.FromResult(true);
                try
                {
                    string large = Path.Combine(exports, "large.csv");
                    string chunk = string.Concat(Enumerable.Repeat("kept,by,the,person,30\n", 1000));
                    using (StreamWriter writer = new(large))
                    {
                        for (int batch = 0; batch < 1_400; batch++)
                        {
                            writer.Write(chunk);
                        }
                    }
                    long largeHeld = new FileInfo(large).Length;
                    Assert.True(largeHeld > FileText.KeptLimit, $"large.csv holds {largeHeld:N0} bytes, no more than Local History keeps");
                    Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "Products"));
                    Ui.ChooseFromMenu(tree, "Export Data…");
                    dialog = Dialog<DatabaseExportDialog>(window);
                    Field<ComboBox>(dialog, "ExportFormat").SelectedIndex = (int)ExportFormat.Csv;
                    Field<TextBox>(dialog, "ExportFile").Text = large;
                    Ui.ClickButton(dialog, "Export");
                    Ui.WaitFor(() => told.Any(t => t.StartsWith("Exported 105 rows of Products to large.csv", StringComparison.Ordinal)), () => string.Join("; ", told));
                    Assert.Equal("Id,Name,Note", File.ReadLines(large).First());
                    Passenger.App.Editors.CommandHistory.Command replaced = window.EditorArea.Commands.ToUndo(null)
                        ?? throw new Xunit.Sdk.XunitException($"The export over large.csv left no command for Undo to take back: {window.Status}");
                    Assert.True(replaced.Name.English == "Export Data" && Directory.GetFiles(trash).Select(f => new FileInfo(f).Length).SequenceEqual([largeHeld]),
                        $"The export over large.csv is {replaced.Name.English} for Undo and the Trash holds {string.Join(", ", Directory.GetFiles(trash).Select(f => $"{Path.GetFileName(f)} ({new FileInfo(f).Length:N0} bytes)"))}");
                    long exportLength = new FileInfo(large).Length;
                    window.ExplorerView.Reveal(Path.Combine(folder, "Program.cs"));
                    Ui.Settle();
                    Ui.ClickRow(window, window.ExplorerView.Tree.Rows.First(r => r.Name == "Program.cs"));
                    Ui.Run(window, EditorActions.Undo);
                    Ui.WaitFor(() => File.Exists(large) && new FileInfo(large).Length == largeHeld && Directory.GetFiles(trash).Select(f => new FileInfo(f).Length).SequenceEqual([exportLength]),
                        () => $"Undo of the export to bring large.csv back from the Trash, the export going there: {window.Status}");
                    Ui.Run(window, EditorActions.Redo);
                    Ui.WaitFor(() => File.Exists(large) && new FileInfo(large).Length == exportLength && Directory.GetFiles(trash).Select(f => new FileInfo(f).Length).SequenceEqual([largeHeld]),
                        () => $"Redo of the export to put large.csv in the Trash again and the export back: {window.Status}");
                    Assert.Equal("Id,Name,Note", File.ReadLines(large).First());
                }
                finally
                {
                    window.Confirm = null!;
                    Trash.Folder = null;
                }
            });
            Flow.Step("a named instance of SQL Server is connected to by its name, where the port was left at the usual one", () =>
            {
                Cases.Each(new (string Host, int Port, string? Was, string Source)[]
                {
                    (@".\SQLEXPRESS", 1433, null, @".\SQLEXPRESS"),
                    (@".\SQLEXPRESS", 1434, null, @".\SQLEXPRESS,1434"),
                    (@"(localdb)\MSSQLLocalDB", 1433, null, @"(localdb)\MSSQLLocalDB"),
                    (@".\OTHER", 1433, @".\SQLEXPRESS", @".\OTHER"),
                    (@".\SQLEXPRESS", 1433, @".\SQLEXPRESS,1433", @".\SQLEXPRESS,1433"),
                    ("shop", 1433, null, "shop,1433"),
                    ("shop", 1433, "shop", "shop"),
                }, row => Assert.Equal(row.Source, new Microsoft.Data.SqlClient.SqlConnectionStringBuilder(DatabaseKind.SqlServer.Engine.AtHost(row.Host, row.Port,
                    row.Was is null ? null : $"Data Source={row.Was}")).DataSource), row => $"{row.Host} at {row.Port}, was {row.Was ?? "new"}");
            });
            Flow.Step("a CSV imports into an existing table by its columns' names, a JSON file into a new table typed from its rows, and the first refused row writes nothing", () =>
            {
                string imports = TestFolders.Create("database-imports-");
                List<string> told = Told(window);
                File.WriteAllText(Path.Combine(imports, "more.csv"), "Name,Note,Id\r\n\"Imported, one\",\"has \"\"quotes\"\"\",900\r\nTwo,,901\r\n");
                window.EditorArea.Activate(window.EditorArea.Groups.SelectMany(g => g.Tabs).Select(t => t.Document).Single(d => d.DatabaseTable?.Table.Name == "Products"));
                Tab<CellGrid>(window, "DatabaseTabResults").Focus();
                Assert.True(window.Perform(AppActions.DatabaseImport), "Import Data did not run from the table");
                DatabaseImportDialog dialog = Dialog<DatabaseImportDialog>(window);
                DialogButtonsTests.Check(dialog);
                Assert.Equal("Products", Field<ComboBox>(dialog, "ImportInto").SelectedItem);
                dialog.File = Path.Combine(imports, "more.csv");
                Ui.WaitFor(() => !dialog.IsReading && dialog.Preview is not null && dialog.Columns.Count == 3, () => dialog.Problem);
                Assert.Equal("Name, Note, Id", string.Join(", ", dialog.Columns.Select(c => c.Into)));
                Assert.Equal("has \"quotes\"", dialog.Preview!.Rows[0][1]);
                Ui.ClickButton(dialog, "Import");
                Ui.WaitFor(() => told.Contains("Imported 2 rows of more.csv into Products"), () => string.Join("; ", told));
                Assert.Equal("Imported, one", Scalar(folder, "SELECT Name FROM Products WHERE Id = 900"));
                Assert.Equal("has \"quotes\"", Scalar(folder, "SELECT Note FROM Products WHERE Id = 900"));
                Assert.Null(Value(folder, "SELECT Note FROM Products WHERE Id = 901"));

                // The columns are the table chosen last's, however late an earlier choice's read answers.
                TaskCompletionSource<DatabaseSchema> slow = new(TaskCreationOptions.RunContinuationsAsynchronously);
                DatabaseTable[] two = [new(string.Empty, "Early"), new(string.Empty, "Late")];
                DatabaseImportDialog racing = new(DatabaseKind.Sqlite, imports, string.Empty, two, two[0], (table, _) => table == two[0] ? slow.Task
                    : Task.FromResult(new DatabaseSchema(table, [new DatabaseColumn("Note", "TEXT", true, false, false)], [], [])));
                racing.Show(window);
                Ui.Settle();
                racing.File = Path.Combine(imports, "more.csv");
                Field<ComboBox>(racing, "ImportInto").SelectedIndex = 2;
                Ui.WaitFor(() => !racing.IsReading && racing.Columns.Count == 3, () => $"the file and Late read: {racing.Problem}");
                slow.SetResult(new DatabaseSchema(two[0], [new DatabaseColumn("Name", "TEXT", true, false, false)], [], []));
                Ui.Settle();
                Assert.Equal(", Note, ", string.Join(", ", racing.Columns.Select(c => c.Into)));
                racing.Close();

                // Times written with an offset, going into a type that holds none, are said to lose it, and only there.
                File.WriteAllText(Path.Combine(imports, "zoned.csv"), "At,Until\n2027-01-01 10:00:00 +02:00,2027-01-01 11:00:00\n");
                DatabaseTable visits = new("dbo", "Visits");
                DatabaseImportDialog zoned = new(DatabaseKind.SqlServer, imports, "dbo", [visits], visits, (table, _) => Task.FromResult(new DatabaseSchema(table,
                    [new DatabaseColumn("At", "datetime2(7)", true, false, false), new DatabaseColumn("Until", "datetime2(7)", true, false, false)], [], [])));
                zoned.Show(window);
                zoned.File = Path.Combine(imports, "zoned.csv");
                Ui.WaitFor(() => !zoned.IsReading && zoned.Columns.Count(c => c.Into is not null) == 2, () => zoned.Problem);
                string said = zoned.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text?.Contains(DatabaseWords.ImportHolds.Shown, StringComparison.Ordinal) == true).Text!;
                Assert.EndsWith("\n" + DatabaseWords.ImportDropsOffset("At", "datetime2(7)").Shown, said, StringComparison.Ordinal);
                Assert.DoesNotContain(DatabaseWords.ImportDropsOffset("Until", "datetime2(7)").Shown, said, StringComparison.Ordinal);
                zoned.Close();

                // Days that read two ways are asked about once, for all of the file's columns; one past 12 anywhere answers for its column.
                DatabaseTable sales = new("dbo", "Sales");
                foreach ((string rows, bool asks, bool?[] order, string[] mixed) in ((string, bool, bool?[], string[])[])[("03.04.2025,2025-04-03\n05.04.2025,2025-04-05\n", true, [true, null], []),
                    ("03.04.2025,04/05/2025\n25.04.2025,04/25/2025\n", false, [true, false], []), ("25.04.2025,1.2.2025\n04.25.2025,13.2.2025\n", false, [null, true], ["Sold"])])
                {
                    File.WriteAllText(Path.Combine(imports, "sold.csv"), "Sold,Paid\n" + rows);
                    DatabaseImportDialog dated = new(DatabaseKind.SqlServer, imports, "dbo", [sales], sales, (table, _) => Task.FromResult(new DatabaseSchema(table,
                        [new DatabaseColumn("Sold", "date", true, false, false), new DatabaseColumn("Paid", "date", true, false, false)], [], [])));
                    Task<ImportChoice?> chosen = dated.ShowDialog<ImportChoice?>(window);
                    dated.File = Path.Combine(imports, "sold.csv");
                    Ui.WaitFor(() => !dated.IsReading && dated.Columns.Count(c => c.Into is not null) == 2, () => dated.Problem);
                    Ui.ClickButton(dated, DatabaseWords.ImportButton.Shown);
                    if (asks)
                    {
                        Ui.WaitFor(() => dated.OwnedWindows.OfType<ChoiceDialog>().Any(d => d.IsVisible), "the question which of a date's figures is its day");
                        ChoiceDialog which = DialogButtonsTests.Check(dated.OwnedWindows.OfType<ChoiceDialog>().Single());
                        Ui.ClickButton(which, DatabaseWords.DayFirst(Moments.Read(new DateOnly(2025, 4, 3))).Shown);
                    }
                    ImportChoice made = Ui.Await(chosen, "the import's choice, with its order of days")!;
                    Assert.Equal(order, made.Columns.Select(c => c.DayFirst));
                    Assert.Equal(mixed, made.MixedDates);
                }

                // Dates a file writes in both orders are the database's to read each, which the import's outcome says.
                File.WriteAllText(Path.Combine(imports, "both.csv"), "Id,Name\n7000000,25.04.2025\n7000001,04.25.2025\n");
                Assert.Null(Ui.Await(window.Database.ImportAsync(window.Database.Sources.Single(s => s.Name == "Shop"), new ImportChoice(new ImportFile(Path.Combine(imports, "both.csv"), false, ',', true),
                    new DatabaseTable(string.Empty, "Products"), false, [new ImportColumn("Id", "Id", "INTEGER"), new ImportColumn("Name", "Name", "TEXT")]) { MixedDates = ["Name"] }), "the import of both orders"));
                Assert.Equal(DatabaseWords.ImportedMixedDates(said: DatabaseWords.Imported(2, "both.csv", "Products"), columns: FewNames.Of(["Name"]), database: DatabaseKind.Sqlite.Engine.Title).English, told[^1]);
                Sql(folder, "DELETE FROM Products WHERE Id >= 7000000");

                // A file of Windows' ANSI code page is read as the editor reads it, its first such letter past the rows shown or not.
                string[] names = [.. Enumerable.Range(0, 200).Select(i => i == 0 ? "Müller" : i == 199 ? "Zoë" : $"Plain {i}")];
                File.WriteAllBytes(Path.Combine(imports, "ansi.csv"), System.Text.Encoding.Latin1.GetBytes("Id,Name\n" + string.Concat(names.Select((name, i) => $"{7000000 + i},{name}\n"))));
                Assert.True(window.Perform(AppActions.DatabaseImport), "Import Data did not run on a file of the ANSI code page");
                dialog = Dialog<DatabaseImportDialog>(window);
                dialog.File = Path.Combine(imports, "ansi.csv");
                Ui.WaitFor(() => !dialog.IsReading && dialog.Columns.Count == 2, () => dialog.Problem);
                Assert.Equal("Müller", dialog.Preview!.Rows[0][1]);
                Ui.ClickButton(dialog, "Import");
                Ui.WaitFor(() => Value(folder, "SELECT COUNT(*) FROM Products WHERE Id >= 7000000") is 200L, () => string.Join("; ", told));
                Assert.Equal(("Müller", "Zoë"), (Scalar(folder, "SELECT Name FROM Products WHERE Id = 7000000"), Scalar(folder, "SELECT Name FROM Products WHERE Id = 7000199")));
                Sql(folder, "DELETE FROM Products WHERE Id >= 7000000");

                // A byte its encoding doesn't read stops it, its line named, before anything is asked or written.
                File.WriteAllBytes(Path.Combine(imports, "broken.csv"), [0xEF, 0xBB, 0xBF, .. "Id,Name\n2000,Fine\n2001,"u8, 0xFF, (byte)'\n']);
                DatabaseImportDialog broken = new(DatabaseKind.Sqlite, imports, string.Empty, [], null, (table, _) => Task.FromResult(new DatabaseSchema(table, [], [], [])));
                broken.Show(window);
                broken.File = Path.Combine(imports, "broken.csv");
                string unread = Passenger.Text.TextWords.UnreadBytes(file: "broken.csv", line: Numbers.Words(3)).Shown;
                Ui.WaitFor(() => !broken.IsReading && broken.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == unread), () => $"{unread}, where it says: {broken.Problem}");
                broken.Close();

                File.WriteAllText(Path.Combine(imports, "again.csv"), "Id,Name\n902,Fine\n900,Taken\n");
                Assert.True(window.Perform(AppActions.DatabaseImport), "Import Data did not run again");
                dialog = Dialog<DatabaseImportDialog>(window);
                dialog.File = Path.Combine(imports, "again.csv");
                Ui.WaitFor(() => !dialog.IsReading && dialog.Columns.Count == 2, () => dialog.Problem);
                Ui.ClickButton(dialog, "Import");
                Ui.WaitFor(() => told.Any(t => t.StartsWith("Row 2 of again.csv was refused, so nothing was written: ", StringComparison.Ordinal)), () => string.Join("; ", told));
                Assert.Contains("UNIQUE", told[^1], StringComparison.Ordinal);
                Assert.Null(Scalar(folder, "SELECT Name FROM Products WHERE Id = 902"));

                File.WriteAllText(Path.Combine(imports, "stock.json"), """
                    [{"code": "A1", "qty": 3, "price": 2.5, "when": "2024-05-01", "ok": true},
                     {"code": "B2", "qty": 12, "price": 10, "when": "2024-06-30", "ok": false, "late": "yes"}]
                    """);
                ListBox tree = Explorer(window).GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "DatabaseTree");
                Explorer(window).Choose(Explorer(window).Rows.First(r => r.Kind == DatabaseNodeKind.Group && r.Title == "Tables"));
                Ui.ChooseFromMenu(tree, "Import Data…");
                dialog = Dialog<DatabaseImportDialog>(window);
                Assert.Equal(DatabaseWords.NewTableChoice.English, Ui.WordsOf(Assert.IsType<ComboBoxItem>(Field<ComboBox>(dialog, "ImportInto").SelectedItem)));
                dialog.File = Path.Combine(imports, "stock.json");
                Ui.WaitFor(() => !dialog.IsReading && dialog.Columns.Count == 6, () => dialog.Problem);
                Assert.Equal("stock", Field<TextBox>(dialog, "ImportTableName").Text);
                Assert.Equal(["TEXT", "INTEGER", "REAL", "DATE", "BOOLEAN", "TEXT"], dialog.Columns.Select(c => c.Type));
                Ui.ClickButton(dialog, "Import");
                Ui.WaitFor(() => told.Contains("Imported 2 rows of stock.json into the new table stock"), () => string.Join("; ", told));
                Ui.WaitFor(() => Explorer(window).Rows.Any(r => r.Kind == DatabaseNodeKind.Table && r.Title == "stock"), "the new table in the tree, the tree as it was open");
                Assert.Equal(12L, Value(folder, "SELECT qty FROM stock WHERE code = 'B2'"));
                Assert.Equal(0L, Value(folder, "SELECT ok FROM stock WHERE code = 'B2'"));
                Assert.Null(Value(folder, "SELECT late FROM stock WHERE code = 'A1'"));
                window.EditorArea.Activate(window.EditorArea.Documents.Single(d => d.Name == "Shop.sql"));
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "the console again");
                window.EditorArea.CodeEditor.Focus();
            });
            Flow.Step("a value that doesn't fit its column is marked as its cell is left and gone to at Submit, an import asks what is done with such rows, "
                + "and typing over the whole table chosen begins no row", () =>
            {
                string imports = TestFolders.Create("database-unfit-");
                List<string> told = Told(window);
                Sql(folder, "CREATE TABLE Orchards (Id INTEGER PRIMARY KEY, Name TEXT, Acres REAL, Rows INTEGER NOT NULL DEFAULT 1); INSERT INTO Orchards VALUES (1, 'North', 2.5, 3), (2, 'South', 4, 5)");
                DatabaseSource shop = window.Database.Sources.Single(s => s.Name == "Shop");
                Ui.Await(Explorer(window).ReadAgainAsync(shop, shop.Database), "Shop read again with its new table");
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "Orchards"));
                Assert.True(window.Perform(AppActions.DatabaseOpenTable), "Open Table Data did not run");
                Ui.WaitFor(() => Data(window) is { Reading: false, Table.Name: "Orchards", Rows.RowCount: 2 }, "Orchards' rows");
                DatabaseTableTab data = Data(window)!;
                CellGrid grid = Tab<CellGrid>(window, "DatabaseTabResults");

                // The order with no sort is a table's, never a file's.
                grid.Focus();
                grid.RaiseEvent(new ContextRequestedEventArgs());
                Ui.Settle();
                Assert.Contains(grid.Menu!.Items.OfType<MenuItem>(), item => item.Header as string == TableWords.TableOrder.Shown);
                grid.Menu.Close();
                Ui.Settle();
                grid.Focus();
                Ui.Press(window, Ui.Shortcut(EditorActions.SelectAll));
                window.KeyTextInput("1");
                Ui.Settle();
                Assert.True(grid.Writing is null && data.Edits.IsEmpty, $"A character typed over the whole table chosen began writing in {grid.Caret}");
                Assert.Equal(Refusals.OneCellToWrite.Shown, window.Status);
                Ui.Press(window, Ui.Shortcut(EditorActions.Delete));
                Assert.True(data.Edits.IsEmpty, $"Delete over the whole table chosen left {data.EditsSaid.English}");
                Assert.Equal(Refusals.DeleteClearsOneCell(data.Shown!.DeleteTitle(2)!).Shown, window.Status);

                // Delete clears one cell to what its column takes: NULL a number, empty text a text, and a number that takes no NULL says so.
                void Clear(int column)
                {
                    grid.Focus();
                    grid.Choose((1, column), (1, column));
                    Ui.Press(window, Ui.Shortcut(EditorActions.Delete));
                }
                Clear(2);
                Clear(1);
                Assert.True(data.Shown!.IsNull(1, 2) && data.Shown.ValueAt(1, 1) is "", $"Delete left the cells holding {data.Shown.ValueAt(1, 1) ?? "NULL"} and {data.Shown.ValueAt(1, 2) ?? "NULL"}");
                PendingEdits cleared = data.Edits;
                Clear(3);
                Assert.Equal(Refusals.UnfitAt(2, new ColumnFit(DatabaseKind.Sqlite, "Rows", "INTEGER", nullable: false).WhyNot(string.Empty)!).Shown, window.Status);
                Clear(0);
                Assert.Equal(Refusals.KeyCellNotWritten("Id").Shown, window.Status);
                Assert.Same(cleared, data.Edits);
                Assert.True(window.Perform(EditorActions.Undo) && window.Perform(EditorActions.Undo) && data.Edits.IsEmpty, "Undo did not take back the cells cleared");
                Write(window, grid, (1, 2), "tall");
                Words why = new ColumnFit(DatabaseKind.Sqlite, "Acres", "REAL").WhyNot("tall")!;
                Assert.Equal(why, data.Shown!.WhyUnfit(1, 2));
                Assert.Equal(Refusals.UnfitAt(2, why).Shown, window.Status);
                Ui.Hover(grid, new Avalonia.Point(grid.SortArrow(2).X, 2.5 * ListRow.Height));
                Assert.Equal(why.Shown, ToolTip.GetTip(grid) as string);
                grid.Choose((0, 1), (0, 1));
                Hearing heard = ActionWork.Hear();
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.Press(DialogButtonsTests.Check(Confirm(window)), "ENTER");
                Ui.Settle();
                heard.Ran();
                Assert.Equal((true, Refusals.UnfitAt(2, why)), heard.Outcome);
                Assert.True(grid.Caret == (1, 2) && !data.Edits.IsEmpty, $"Submit called off left the grid at {grid.Caret}, {data.EditsSaid.English}");
                Assert.Equal("real", Scalar(folder, "SELECT typeof(Acres) FROM Orchards WHERE Id = 2"));
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run again");
                Ui.ClickButton(Confirm(window), DatabaseWords.SubmitAnyway.Shown);
                Ui.WaitFor(() => data is { Reading: false, Edits.IsEmpty: true }, () => data.Said.English);
                Assert.Equal("text", Scalar(folder, "SELECT typeof(Acres) FROM Orchards WHERE Id = 2"));
                Write(window, grid, (1, 2), "4.5");
                Assert.Null(data.Shown!.WhyUnfit(1, 2));
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run on a value that fits");
                Ui.WaitFor(() => data is { Reading: false, Edits.IsEmpty: true }, () => data.Said.English);
                Assert.Equal("real", Scalar(folder, "SELECT typeof(Acres) FROM Orchards WHERE Id = 2"));

                // A row changed or deleted elsewhere since is named by its key, and then its table.
                foreach ((string meanwhile, string back, Words refused) in ((string, string, Words)[])[
                    ("UPDATE Orchards SET Acres = 9 WHERE Id = 2", "UPDATE Orchards SET Acres = 4.5 WHERE Id = 2", Refusals.RowChanged(key: "2", table: data.Table.ToString())),
                    ("UPDATE Orchards SET Id = 99 WHERE Id = 2", "UPDATE Orchards SET Id = 2 WHERE Id = 99", Refusals.RowGone(key: "2", table: data.Table.ToString()))])
                {
                    Write(window, grid, (1, 2), "5.5");
                    Sql(folder, meanwhile);
                    Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run on a row changed elsewhere");
                    Ui.WaitFor(() => !data.Reading, () => data.Said.English);
                    Assert.Contains(refused.English, data.Said.English, StringComparison.Ordinal);
                    Assert.True(window.Perform(AppActions.DatabaseRevert), "Revert did not run");
                    Sql(folder, back);
                }

                // Submit's keys in a cell still being written submit it too, asking of one that doesn't fit as of one left.
                void SubmitUnleft(string text)
                {
                    grid.Choose((1, 2), (1, 2));
                    Assert.True(grid.BeginWriting(), "The cell could not be written");
                    grid.Writing!.Text = text;
                    Ui.Press(window, Ui.Shortcut(AppActions.KeysIn(AppActions.DatabaseSubmit)));
                    Assert.Null(grid.Writing);
                }
                SubmitUnleft("tall");
                Assert.Equal(why, data.Shown!.WhyUnfit(1, 2));
                Ui.Press(DialogButtonsTests.Check(Confirm(window)), "ENTER");
                Ui.Settle();
                Assert.Equal("4.5", Scalar(folder, "SELECT CAST(Acres AS TEXT) FROM Orchards WHERE Id = 2"));
                SubmitUnleft("6.5");
                Ui.WaitFor(() => data is { Reading: false, Edits.IsEmpty: true }, () => data.Said.English);
                Assert.Equal("6.5", Scalar(folder, "SELECT CAST(Acres AS TEXT) FROM Orchards WHERE Id = 2"));

                File.WriteAllText(Path.Combine(imports, "orchards.csv"), "Id,Name,Acres\n10,West,3.5\n11,East,lots\n12,Far,\n");
                DatabaseImportDialog Importing(string file)
                {
                    Assert.True(window.Perform(AppActions.DatabaseImport), "Import Data did not run");
                    DatabaseImportDialog opened = Dialog<DatabaseImportDialog>(window);
                    opened.File = Path.Combine(imports, file);
                    Ui.WaitFor(() => !opened.IsReading && opened.Columns.Count == 3, () => opened.Problem);
                    return opened;
                }
                ChoiceDialog Asked(DatabaseImportDialog importing)
                {
                    Ui.ClickButton(importing, DatabaseWords.ImportButton.Shown);
                    Ui.WaitFor(() => importing.OwnedWindows.OfType<ChoiceDialog>().Any(d => d.IsVisible), () => $"the question about a row that doesn't fit: {importing.Problem}");
                    return importing.OwnedWindows.OfType<ChoiceDialog>().Single(d => d.IsVisible);
                }
                DatabaseImportDialog dialog = Importing("orchards.csv");
                Table preview = Field<CellGrid>(dialog, "ImportPreview").Table!;
                Assert.Equal((null, new ColumnFit(DatabaseKind.Sqlite, "Acres", "REAL").WhyNot("lots"), null), (preview.WhyUnfit(0, 2), preview.WhyUnfit(1, 2), preview.WhyUnfit(2, 2)));
                // Enter calls the import off, the dialog still there to choose another column.
                Ui.Press(DialogButtonsTests.Check(Asked(dialog)), "ENTER");
                Ui.Settle();
                Assert.True(dialog.IsVisible, "The import dialog closed as its question was called off");
                Ui.ClickButton(Asked(dialog), DatabaseWords.LeaveRowsOut(1).Shown);
                Ui.WaitFor(() => told.Contains(DatabaseWords.ImportedLeavingOut(DatabaseWords.Imported(2, "orchards.csv", "Orchards"), 1).Shown), () => string.Join("; ", told));
                Assert.Equal("10,12", Scalar(folder, "SELECT group_concat(Id) FROM (SELECT Id FROM Orchards WHERE Id > 9 ORDER BY Id)"));
                File.WriteAllText(Path.Combine(imports, "lots.csv"), "Id,Name,Acres\n20,Wide,lots\n");
                Ui.ClickButton(Asked(Importing("lots.csv")), DatabaseWords.WriteAsTheyAre(1).Shown);
                Ui.WaitFor(() => told.Contains(DatabaseWords.Imported(1, "lots.csv", "Orchards").Shown), () => string.Join("; ", told));
                Assert.Equal("text", Scalar(folder, "SELECT typeof(Acres) FROM Orchards WHERE Id = 20"));

                // A separator left unquoted past the rows shown makes a cell too many, whose words are not dropped unasked.
                File.WriteAllText(Path.Combine(imports, "beyond.csv"), $"Id,Acres,Name\n{string.Concat(Enumerable.Range(100, 100).Select(id => $"{id},1,Plain\n"))}200,2,hello, world\n201,2,empty,\n");
                Ui.ClickButton(Asked(Importing("beyond.csv")), DatabaseWords.LeaveRowsOut(1).Shown);
                Ui.WaitFor(() => told.Contains(DatabaseWords.ImportedLeavingOut(DatabaseWords.Imported(101, "beyond.csv", "Orchards"), 1).Shown), () => string.Join("; ", told));
                Assert.Equal("201", Scalar(folder, "SELECT group_concat(Id) FROM Orchards WHERE Id > 199"));

                // Written again by another program with its columns in another order, the file is read again for the person to look over.
                File.WriteAllText(Path.Combine(imports, "moved.csv"), "Id,Name,Acres\n300,First,1.5\n");
                dialog = Importing("moved.csv");
                File.WriteAllText(Path.Combine(imports, "moved.csv"), "Id,Acres,Name\n300,1.5,First\n");
                Ui.ClickButton(dialog, DatabaseWords.ImportButton.Shown);
                Ui.WaitFor(() => dialog.Problem == Refusals.ImportColumnsMoved("moved.csv").Shown, () => $"the file said to have moved: {dialog.Problem}");
                Assert.True(dialog.IsVisible && !dialog.IsReading, "The dialog closed on a file whose columns moved");
                Assert.Equal(["Id", "Acres", "Name"], dialog.Columns.Select(c => c.Name));
                Ui.ClickButton(dialog, DatabaseWords.ImportButton.Shown);
                Ui.WaitFor(() => told.Contains(DatabaseWords.Imported(1, "moved.csv", "Orchards").Shown), () => string.Join("; ", told));
                Assert.Equal("First", Scalar(folder, "SELECT Name FROM Orchards WHERE Id = 300 AND Acres = 1.5"));

                window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, data.Document);
                Sql(folder, "DROP TABLE Orchards");
                window.EditorArea.Activate(window.EditorArea.Documents.Single(d => d.Name == "Shop.sql"));
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "the console again");
                window.EditorArea.CodeEditor.Focus();
            });
            Flow.Step("a console in manual commit holds its transaction across statements until Commit or Rollback, and asks before it closes with one open", () =>
            {
                SqlConsole sql = window.EditorArea.ActiveGroup.Console!.Console!;
                Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 1;
                Assert.True(sql.Manual, "Manual commit was not taken");
                Run(window, "UPDATE Products SET Note='held' WHERE Id=2");
                Assert.True(sql.InTransaction, sql.Said.English);
                Assert.True(Tab<Border>(window, "ConsoleTransaction").IsVisible, "The console does not show its transaction open");
                Assert.Equal("a note", Scalar(folder, "SELECT Note FROM Products WHERE Id=2"));
                Assert.True(window.Perform(AppActions.DatabaseRollback), "Rollback did not run");
                Ui.WaitFor(() => !sql.InTransaction && !sql.Running, () => sql.Said.English);
                Run(window, "SELECT Note FROM Products WHERE Id=2");
                Assert.Equal("a note", sql.Results[0].Sets[0].Cell(0, 0));
                Run(window, "UPDATE Products SET Note='held' WHERE Id=2");
                Run(window, "COMMIT");
                Assert.False(sql.InTransaction, $"COMMIT run in the console left its transaction open: {sql.Said}");
                Assert.Equal("held", Scalar(folder, "SELECT Note FROM Products WHERE Id=2"));
                Run(window, "UPDATE Products SET Note='by keys' WHERE Id=2");
                Ui.Press(window, window.Actions.Keymap.ShortcutsFor(AppActions.DatabaseCommit)[0].First.Notation());
                Ui.WaitFor(() => !sql.InTransaction && !sql.Running, () => sql.Said.English);
                Assert.Equal("by keys", Scalar(folder, "SELECT Note FROM Products WHERE Id=2"));
                Run(window, "WITH RECURSIVE n(x) AS (SELECT 1 UNION ALL SELECT x + 1 FROM n) SELECT COUNT(*) FROM n", settle: false);
                Ui.PumpUntil(() => sql.Running, "the endless statement running");
                Ui.Press(window, window.Actions.Keymap.ShortcutsFor(AppActions.KeysIn(AppActions.DatabaseRunStop))[0].First.Notation(), settle: false);
                Ui.WaitFor(() => !sql.Running, () => sql.Said.English);
                Assert.Equal("Stopped.", sql.Said.English);
                if (sql.InTransaction)
                {
                    Assert.True(window.Perform(AppActions.DatabaseRollback), "Rollback did not run");
                    Ui.WaitFor(() => !sql.InTransaction && !sql.Running, () => sql.Said.English);
                }
                Run(window, "UPDATE Products SET Note='kept' WHERE Id=2");
                window.Close();
                Ui.ClickButton(Question(window), "Cancel");
                Ui.Settle();
                Assert.True(window.IsVisible && sql.InTransaction, "Closing the window dropped the console's open transaction");
                Passenger.App.Workspace.OpenDocument console = window.EditorArea.Active!;
                Assert.False(window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, console), "The console closed with its transaction open");
                Ui.ClickButton(Question(window), "Commit");
                Ui.WaitFor(() => window.EditorArea.Active != console, "the console closed once committed");
                Assert.Equal("kept", Scalar(folder, "SELECT Note FROM Products WHERE Id=2"));
            });
            Flow.Step("in manual commit a COMMIT among a file's statements, or a transaction SQLite ends itself, leaves the next statement one to take back, and nothing runs while the drop-down says otherwise", () =>
            {
                Sql(folder, "CREATE TABLE Held (Id INTEGER PRIMARY KEY)");
                SqlConsole sql = ConsoleOn(window, "Shop");
                Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 1;
                Assert.True(sql.Manual, "Manual commit was not taken");
                Replace(window, "BEGIN; INSERT INTO Held VALUES (1); COMMIT; INSERT INTO Held VALUES (2)");
                Assert.True(window.Perform(AppActions.DatabaseRunFile), "Run SQL File did not run");
                Ui.WaitFor(() => !sql.Running && sql.Results.Count == 4, () => sql.Said.English);
                Assert.True(sql.Results.All(r => r.Error is null) && sql.InTransaction, sql.Said.English);
                Assert.Equal("1", Scalar(folder, "SELECT group_concat(Id) FROM Held"));
                Words none = Words.Verbatim(string.Empty);
                Assert.EndsWith(DatabaseWords.TransactionOpenSaid(DatabaseWords.EndedInRun(none, "commit", 1, Words.Verbatim("SQLite")), 1, 1).English, sql.Said.English, StringComparison.Ordinal);
                Assert.Contains("goes to manual commit", LogsTests.WholeIdeLog(), StringComparison.Ordinal);
                Run(window, "INSERT OR ROLLBACK INTO Held VALUES (1)");
                Assert.True(sql.Results[0].Error is not null && !sql.InTransaction, $"A transaction SQLite rolled back is still shown open: {sql.Said.English}");
                Assert.EndsWith(DatabaseWords.EndedInRun(none, "undone", 1, Words.Verbatim("SQLite")).English, sql.Said.English, StringComparison.Ordinal);
                Run(window, "INSERT INTO Held VALUES (3)");
                Assert.True(sql.InTransaction && sql.Results is [{ Error: null }], sql.Said.English);
                Assert.Equal("1", Scalar(folder, "SELECT group_concat(Id) FROM Held"));
                Assert.True(window.Perform(AppActions.DatabaseRollback), "Rollback did not run");
                Ui.WaitFor(() => !sql.InTransaction && !sql.Running, () => sql.Said.English);
                Replace(window, "INSERT INTO Held VALUES (4)");
                // No way is known for the two to part, so the console is changed under its drop-down, with no news on its way that would bring them together.
                Ui.Settle();
                typeof(SqlConsole).GetProperty(nameof(SqlConsole.Manual))!.SetValue(sql, false);
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                Ui.WaitFor(() => !sql.Running, () => sql.Said.English);
                Assert.Equal(Refusals.CommitShownOtherwise(DatabaseWords.AutoCommit), sql.Said);
                Assert.Equal(0, Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex);
                Assert.Equal("1", Scalar(folder, "SELECT group_concat(Id) FROM Held"));
                Sql(folder, "DROP TABLE Held");
                window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, window.EditorArea.Active!);
            });
            Flow.Step("in automatic commit a BEGIN left open or a ROLLBACK of nothing is asked about before anything runs, and holds once the console goes to manual commit", () =>
            {
                Sql(folder, "CREATE TABLE Begun (Id INTEGER PRIMARY KEY); INSERT INTO Begun VALUES (1), (2)");
                SqlConsole sql = ConsoleOn(window, "Shop");
                ComboBox commits = Tab<ComboBox>(window, "ConsoleCommit");
                commits.SelectedIndex = 0;
                string? Left() => Scalar(folder, "SELECT group_concat(Id) FROM Begun");
                ChoiceDialog Asked(string file)
                {
                    Replace(window, file);
                    Assert.True(window.Perform(AppActions.DatabaseRunFile), "Run SQL File did not run");
                    return Question(window);
                }
                Ui.Press(DialogButtonsTests.Check(Asked("DELETE FROM Begun WHERE Id = 1; ROLLBACK")), "ENTER");
                Ui.WaitFor(() => sql.Said == DatabaseWords.NotRun, () => sql.Said.English);
                Assert.Equal("1,2", Left());
                Ui.ClickButton(Asked("DELETE FROM Begun WHERE Id = 1; ROLLBACK"), DatabaseWords.RunInManualCommit.Shown);
                Ui.WaitFor(() => !sql.Running && sql.Results.Count == 2, () => sql.Said.English);
                Assert.Equal((true, 1, false, "1,2"), (sql.Manual, commits.SelectedIndex, sql.InTransaction, Left()));
                commits.SelectedIndex = 0;
                Ui.ClickButton(Asked("BEGIN; DELETE FROM Begun WHERE Id = 1"), DatabaseWords.RunAsItIs.Shown);
                Ui.WaitFor(() => !sql.Running && sql.Results is [_, { Affected: 1 }], () => sql.Said.English);
                Assert.Equal((false, "1,2"), (sql.Manual, Left()));
                Run(window, "ROLLBACK");
                Assert.Equal(Refusals.AutoCommits, sql.Said);
                // BEGIN by itself, then what it is to hold, each run apart.
                Replace(window, "BEGIN");
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                Ui.ClickButton(DialogButtonsTests.Check(Question(window)), DatabaseWords.ToManualCommit.Shown);
                Ui.WaitFor(() => sql.Manual && !sql.Running, () => sql.Said.English);
                Run(window, "DELETE FROM Begun WHERE Id = 1");
                Assert.Equal((true, "1,2"), (sql.InTransaction, Left()));
                Run(window, "ROLLBACK");
                Ui.WaitFor(() => !sql.InTransaction && !sql.Running, () => sql.Said.English);
                Assert.Equal("1,2", Left());
                commits.SelectedIndex = 0;
                window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, window.EditorArea.Active!);
            });
            Flow.Step("closing over a statement that runs says so, and stops it before its transaction is committed or rolled back", () =>
            {
                const string Endless = "WITH RECURSIVE n(x) AS (SELECT 1 UNION ALL SELECT x + 1 FROM n) ";
                SqlConsole sql = ConsoleOn(window, "Shop");
                Passenger.App.Workspace.OpenDocument console = window.EditorArea.Active!;
                string? Left() => Scalar(folder, "SELECT group_concat(Id) FROM Begun");
                void Started(string statement)
                {
                    Run(window, statement, settle: false);
                    Ui.PumpUntil(() => sql.Running, "the endless statement running");
                }
                // SQLite takes the transaction back only with a write it has begun, which its file shows, grown past what it holds in memory.
                void Writing(string statement)
                {
                    long before = Length();
                    Started(statement);
                    Ui.PumpUntil(() => Length() > before, "SQLite writing the endless rows");
                }
                // Asked of the disk, never through a file opened: on macOS SQLite's lock refuses that, and its close would take the lock away.
                long Length() => new FileInfo(Path.Combine(folder, "shop.db")).Length;
                // What settles waits for the statement, which ends only as it is stopped.
                void Answer(Words answer)
                {
                    Button? button = null;
                    Ui.PumpUntil(() => (button = window.OwnedWindows.Where(d => d.IsVisible).SelectMany(d => d.GetVisualDescendants().OfType<Button>())
                        .FirstOrDefault(b => b.Content as string == answer.Shown && b.Bounds.Width > 0)) is not null, $"the question of the statement running, answered by {answer.Shown}");
                    Ui.Click(button!, settle: false);
                }
                Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 1;
                Run(window, "DELETE FROM Begun WHERE Id = 1");
                Started(Endless + "SELECT COUNT(*) FROM n");
                Assert.False(window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, console), "The console closed over its statement");
                Answer(SharedWords.Cancel);
                Ui.PumpUntil(() => !window.OwnedWindows.Any(d => d.IsVisible), "the question gone");
                Assert.True(sql is { Running: true, InTransaction: true }, $"Calling the close off stopped the statement: {sql.Said.English}");
                window.Close();
                Answer(DatabaseWords.StopAndGoOn);
                Ui.WaitFor(() => !sql.Running, () => sql.Said.English);
                Ui.ClickButton(Question(window), "Cancel");
                Ui.Settle();
                Assert.True(window.IsVisible && sql.InTransaction, $"The transaction went with the statement stopped: {sql.Said.English}");
                Started(Endless + "SELECT COUNT(*) FROM n");
                Assert.False(window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, console), "The console closed over its statement");
                Answer(DatabaseWords.StopAndCommit);
                Ui.WaitFor(() => window.EditorArea.Active != console, () => $"the console closed once its statement was stopped: {sql.Said.English}");
                Assert.Equal("2", Left());

                // SQLite takes a whole transaction back with a write that is stopped: said, in place of a commit of nothing.
                sql = ConsoleOn(window, "Shop");
                console = window.EditorArea.Active!;
                Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 1;
                Run(window, "INSERT INTO Begun VALUES (3)");
                Writing("INSERT INTO Begun " + Endless + "SELECT x + 10 FROM n");
                window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, console);
                Answer(DatabaseWords.StopAndCommit);
                Ui.WaitFor(() => !sql.Running, () => sql.Said.English);
                Ui.Settle();
                Assert.Equal((DatabaseWords.EndedInRun(DatabaseWords.Stopped, "undone", 1, Words.Verbatim("SQLite")).English, true, "2"),
                    (sql.Said.English, window.EditorArea.Active == console, Left()));

                // In automatic commit a write is asked about, a read stopped as the tab goes.
                Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 0;
                Writing("INSERT INTO Begun " + Endless + "SELECT x + 10 FROM n");
                Assert.False(window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, console), "The console closed over a write");
                Answer(DatabaseWords.StopAndGoOn);
                Ui.WaitFor(() => window.EditorArea.Active != console && !sql.Running, () => sql.Said.English);
                sql = ConsoleOn(window, "Shop");
                console = window.EditorArea.Active!;
                Started(Endless + "SELECT COUNT(*) FROM n");
                Assert.True(window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, console), "A read kept its console from closing");
                Ui.WaitFor(() => !sql.Running, () => sql.Said.English);
                Assert.Equal("2", Left());
                Sql(folder, "DROP TABLE Begun");
            });
            Flow.Step("an UPDATE that reaches every row is marked as it is written and asked about with its table's rows, once where the answer is to hold, and not in manual commit", () =>
            {
                Sql(folder, "CREATE TABLE Bulk (Id INTEGER PRIMARY KEY, Note TEXT); INSERT INTO Bulk VALUES (1, 'a'), (2, 'b'), (3, 'c')");
                SqlConsole sql = ConsoleOn(window, "Shop");
                Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 0;
                const string Every = "UPDATE Bulk SET Note = 'x where'";
                Replace(window, Every);
                Words said = new SqlWholeTable(0, 0, Deletes: false, "Bulk", Alone: true).Said(rows: null);
                Passenger.App.Workspace.OpenDocument console = window.EditorArea.Active!;
                Ui.WaitFor(() => console.Markers.Any(m => m.Kind == MarkerKind.Info && m.Worded == said), () => $"the UPDATE's quiet mark: {string.Join("; ", console.Markers.Select(m => m.Message))}");
                ConfirmDialog Asked()
                {
                    Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                    return Confirm(window);
                }
                ConfirmDialog asked = DialogButtonsTests.Check(Asked());
                Assert.Equal(DatabaseWords.EveryRowTitle("false").Shown, asked.Title);
                Assert.Contains(asked.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == DatabaseWords.EveryRowAsked(DatabaseWords.EveryRow("false", 3, "Bulk")).Shown);
                Ui.Press(asked, "ENTER");
                Ui.WaitFor(() => sql.Said == DatabaseWords.NotRun, () => sql.Said.English);
                Assert.Equal("a", Scalar(folder, "SELECT Note FROM Bulk WHERE Id = 1"));
                Replace(window, "DELETE FROM Bulk");
                asked = Asked();
                Assert.Equal(DatabaseWords.EveryRowTitle("true").Shown, asked.Title);
                Ui.Press(asked, "ENTER");
                Ui.WaitFor(() => sql.Said == DatabaseWords.NotRun && !asked.IsVisible, () => sql.Said.English);
                // In manual commit Roll Back takes it back, so nothing is asked.
                Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 1;
                Run(window, "UPDATE Products SET Note = 'all'");
                Assert.True(sql.InTransaction, sql.Said.English);
                // Its output offers the rollback while there is one, and no longer.
                Assert.Contains(ActionTitles.DatabaseRollback.Shown, Tab<SelectableWords>(window, "ConsoleOutput").Text!, StringComparison.Ordinal);
                Assert.True(window.Perform(AppActions.DatabaseRollback), "Rollback did not run");
                Ui.WaitFor(() => !sql.InTransaction && !sql.Running, () => sql.Said.English);
                Assert.DoesNotContain(ActionTitles.DatabaseRollback.Shown, Tab<SelectableWords>(window, "ConsoleOutput").Text!, StringComparison.Ordinal);
                Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 0;
                Replace(window, Every);
                asked = Asked();
                asked.GetVisualDescendants().OfType<CheckBox>().Single().IsChecked = true;
                Ui.ClickButton(asked, DatabaseWords.Run.Shown);
                Ui.WaitFor(() => !sql.Running && sql.Results is [{ Error: null, Affected: 3 }], () => sql.Said.English);
                Run(window, "DELETE FROM Bulk");
                Assert.True(sql.Results is [{ Error: null, Affected: 3 }], $"A statement the console's answer holds for came to {sql.Said.English}");
                Sql(folder, "DROP TABLE Bulk");
                window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, console);
            });
            Flow.Step("changes written are said written where the table can't be read again after them, and a connection is made read-only once its open transaction is ended as the person says", () =>
            {
                Sql(folder, "CREATE TABLE Tags (Id INTEGER PRIMARY KEY, Note TEXT); INSERT INTO Tags VALUES (1, '{\"a\":1}')");
                DatabaseSource shop = window.Database.Sources.Single(s => s.Name == "Shop");
                Ui.Await(Explorer(window).ReadAgainAsync(shop, shop.Database), "Shop read again with its new table");
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "Tags"));
                Assert.True(window.Perform(AppActions.DatabaseOpenTable), "Open Table Data did not run");
                Ui.WaitFor(() => Data(window) is { Reading: false, Table.Name: "Tags", Rows.RowCount: 1 }, "Tags' row");
                DatabaseTableTab data = Data(window)!;
                // A condition that fails on what is written, as the page is read again through it.
                Tab<ComboBox>(window, "DatabaseFilterMode").SelectedIndex = 1;
                Tab<TextBox>(window, "DatabaseFilterSql").Text = "json_extract(Note, '$.a') = 1";
                Assert.True(window.Perform(AppActions.DatabaseTableFilter), "Apply Table Data Filter did not run on Tags");
                Ui.WaitFor(() => data is { Reading: false, Rows.RowCount: 1 }, () => data.Said.English);
                CellGrid grid = Tab<CellGrid>(window, "DatabaseTabResults");
                grid.Choose((0, 1), (0, 1));
                Assert.True(grid.BeginWriting(), "Tags' note could not be written");
                grid.Writing!.Text = "broken";
                Ui.Press(window, "ENTER");
                Words written = data.Edits.Written(DatabaseNouns.Row);
                Assert.True(window.Perform(AppActions.DatabaseSubmit), "Submit did not run");
                Ui.WaitFor(() => data is { Reading: false, Edits.IsEmpty: true }, () => data.Said.English);
                Assert.Equal("broken", Scalar(folder, "SELECT Note FROM Tags"));
                Assert.StartsWith(DatabaseWords.WrittenNotRead(written, Words.Verbatim(string.Empty)).English, data.Said.English, StringComparison.Ordinal);
                window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, data.Document);
                Sql(folder, "DROP TABLE Tags");

                SqlConsole sql = ConsoleOn(window, "Shop");
                Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 1;
                Run(window, "UPDATE Products SET Note = 'held' WHERE Id = 3");
                Assert.True(sql.InTransaction, sql.Said.English);
                DatabaseMark Marked() => window.Database.Sources.Single(s => s.Name == "Shop").Mark;
                void MarkReadOnly()
                {
                    Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Shop"));
                    Assert.True(window.Perform(AppActions.DatabaseReadOnly), "Read-Only Connection did not run");
                }
                MarkReadOnly();
                Ui.Press(DialogButtonsTests.Check(Question(window)), "ESCAPE");
                Ui.Settle();
                Assert.Equal((DatabaseMark.None, true), (Marked(), sql.InTransaction));
                MarkReadOnly();
                Ui.ClickButton(Question(window), ActionTitles.DatabaseRollback.Shown);
                Ui.WaitFor(() => Marked() == DatabaseMark.ReadOnly, () => window.Database.Said.English);
                Assert.False(sql.InTransaction, "The connection is read-only with a transaction open that could still be written in");
                Run(window, "SELECT Note FROM Products WHERE Id = 3");
                Assert.NotEqual("held", sql.Results[0].Sets[0].Cell(0, 0));
                // A read holds a transaction too, which would keep the console from closing.
                Assert.True(window.Perform(AppActions.DatabaseRollback), "Rollback did not run");
                Ui.WaitFor(() => !sql.InTransaction && !sql.Running, () => sql.Said.English);
                MarkReadOnly();
                Ui.Settle();
                Assert.Equal(DatabaseMark.None, Marked());
                Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 0;
                Assert.True(window.EditorArea.CloseTab(window.EditorArea.ActiveGroup, window.EditorArea.Active!), "The console did not close");
            });
            Flow.Step("a connection marked production asks before a statement that changes data, and one marked read-only refuses it", () =>
            {
                ListBox tree = Explorer(window).GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "DatabaseTree");
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Shop"));
                Ui.ChooseFromMenu(tree, "Production Connection");
                Assert.Equal(DatabaseMark.Production, window.Database.Sources.Single(s => s.Name == "Shop").Mark);
                Assert.Equal(DatabaseMark.Production, Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Shop").Mark);
                // The row's menu is its actions': the mark ticked, F2 and Delete beside Edit and Remove; Stop, idle, greyed saying why.
                Assert.True(RowMenuItem(window, "Production Connection").Ticked, "The connection's menu does not tick Production Connection on a production connection");
                Assert.False(RowMenuItem(window, "Read-Only Connection").Ticked, "The connection's menu ticks Read-Only Connection on a production connection");
                Assert.Equal(Key.F2, RowMenuItem(window, "Edit Database Connection…").Key);
                Assert.Equal(ListKeys.RemoveKey, RowMenuItem(window, "Remove Database Connection…").Key);
                Button stop = Explorer(window).GetVisualDescendants().OfType<Button>().Single(b => b.Name == AppActions.DatabaseCancel);
                Assert.False(stop.IsEnabled, "DB Deck's Stop is enabled with nothing running");
                Assert.Contains(Refusals.NoDatabaseOperation.Shown, ToolTip.GetTip(stop) as string ?? string.Empty, StringComparison.Ordinal);
                Ui.ChooseFromMenu(tree, "Open Query Console");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console is not null, "Shop's console");
                Assert.Equal(DatabaseMark.Production, window.EditorArea.MarkOf!(window.EditorArea.Active!));
                Assert.Contains("production", Tab<Banner>(window, "ConsoleMark").Said, StringComparison.Ordinal);
                Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 0;
                SqlConsole sql = window.EditorArea.ActiveGroup.Console!.Console!;
                Run(window, "SELECT COUNT(*) FROM Products");
                Assert.DoesNotContain(window.OwnedWindows.OfType<ConfirmDialog>(), d => d.IsVisible);
                Replace(window, "UPDATE Products SET Note='production' WHERE Id=2");
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                // A change on production lasts past Undo, so Enter on the question cancels it (#3234).
                Ui.Press(DialogButtonsTests.Check(Confirm(window)), "ENTER");
                Ui.WaitFor(() => sql.Said.English == "Not run.", () => sql.Said.English);
                Assert.Equal("kept", Scalar(folder, "SELECT Note FROM Products WHERE Id=2"));
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                // Its action takes the button's own Space, once Tab has reached it.
                ConfirmDialog lasting = Confirm(window);
                Button agree = lasting.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Run");
                for (int tabs = 0; tabs < 4 && !agree.IsFocused; tabs++)
                {
                    Ui.Press(lasting, "TAB");
                }
                Assert.True(agree.IsFocused, "Tab did not reach Run in the question before a change on production");
                Ui.Press(lasting, "SPACE");
                Ui.WaitFor(() => !sql.Running && sql.Results is [{ Error: null } ran] && ran.Statement.StartsWith("UPDATE", StringComparison.Ordinal), () => sql.Said.English);
                Assert.Equal("production", Scalar(folder, "SELECT Note FROM Products WHERE Id=2"));
                Assert.True(window.Perform(AppActions.DatabaseReadOnly), "Read-Only Connection did not run");
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                Assert.Equal(Refusals.ReadOnlyConnection("Shop").Shown, sql.Said.English);
                Assert.DoesNotContain(window.OwnedWindows.OfType<ConfirmDialog>(), d => d.IsVisible);
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Title == "Products"));
                Assert.True(window.Perform(AppActions.DatabaseOpenTable), "Open Table Data did not run");
                Ui.WaitFor(() => Data(window) is { Reading: false, Rows.RowCount: 100 }, "Products read-only");
                CellGrid grid = Tab<CellGrid>(window, "DatabaseTabResults");
                grid.Choose((0, 1), (0, 1));
                Assert.False(grid.BeginWriting(), "A cell of a read-only connection's table opened for writing");
                Assert.Equal(Refusals.ReadOnlyConnection("Shop").Shown, window.Status);
                Assert.False(Tab<TextBlock>(window, "DatabaseTabSummary").IsVisible, "A read-only table repeats its page above the grid");
                Assert.Equal(Refusals.ReadOnlyConnection("Shop").Shown, window.Actions.Run(AppActions.DatabaseAddRow)?.Shown);
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Shop"));
                Assert.True(window.Perform(AppActions.DatabaseProduction), "Production Connection did not run");
                Assert.Equal(DatabaseMark.Production, window.Database.Sources.Single(s => s.Name == "Shop").Mark);
            });
            Flow.Step("choosing Entra ID's sign-in gives its line its place at once, saying the accounts are read, so Connect stands still as they land, "
                + "and its account's drop-down starts where the form's fields do, Sign In at its end", () =>
            {
                // No account signed in, as on a machine that never signed one in: the line then asks for a sign-in.
                Ui.Await(Waiting.Apart(() => AzureSignIn.SignOutAsync(null)), "every Entra ID account signed out");
                Assert.True(window.Perform(AppActions.DatabaseAdd), "New Database Connection did not run");
                Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseConnectionDialog>().Any(d => d.IsVisible), "the connection dialog");
                DatabaseConnectionDialog dialog = window.OwnedWindows.OfType<DatabaseConnectionDialog>().Single(d => d.IsVisible);
                Ui.Settle();
                T Field<T>(string name) where T : Control => dialog.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
                Field<ComboBox>("DatabaseProvider").SelectedIndex = (int)DatabaseKind.Postgres;
                Ui.Click(Field<Button>("DatabaseSignInSection"));
                Button connect = Field<Button>("DatabaseConnectionConnect");
                TextBlock said = Field<TextBlock>("DatabaseEntraSaid");
                Avalonia.Point? ConnectAt() => Avalonia.VisualExtensions.TranslatePoint(connect, default, dialog);
                TaskCompletionSource read = new(TaskCreationOptions.RunContinuationsAsynchronously);
                dialog.HoldAccounts(read.Task);
                Field<ComboBox>("DatabaseSignIn").SelectedIndex = (int)CloudSignInKind.AzureEntra + 1;
                Ui.Settle();
                Avalonia.Point? chosen = ConnectAt();
                string? reading = said.IsEffectivelyVisible ? Ui.WordsOf(said) : null;
                read.SetResult();
                Ui.Settle();
                Assert.True(chosen == ConnectAt(), $"Connect moved from {chosen} to {ConnectAt()} as the accounts' read landed, so a click aimed at it as Entra ID was chosen misses it");
                Assert.Equal(DatabaseWords.ReadingAccounts.English, reading);
                Assert.Equal(DatabaseWords.SignInToList.English, Ui.WordsOf(said));
                // The account's drop-down starts where the form's other fields do, its Sign In ending where a whole row's field ends.
                double Edge(string name, double across)
                {
                    Control field = Field<Control>(name);
                    return Avalonia.VisualExtensions.TranslatePoint(field, new Avalonia.Point(across * field.Bounds.Width, 0), dialog)!.Value.X;
                }
                Assert.True(Edge("DatabaseEntraAccount", 0) == Edge("DatabaseEntraServer", 0),
                    $"The account's drop-down starts at {Edge("DatabaseEntraAccount", 0)}, where the Server's and the form's other fields start at {Edge("DatabaseEntraServer", 0)}");
                Assert.True(Edge("DatabaseEntraSignIn", 1) == Edge("DatabaseEntraTenant", 1),
                    $"Sign In ends at {Edge("DatabaseEntraSignIn", 1)}, where the Tenant's field, a whole row's, ends at {Edge("DatabaseEntraTenant", 1)}");
                Ui.ClickButton(dialog, "Cancel");
                Ui.WaitFor(() => !dialog.IsVisible, "the connection dialog closed");
            });
            Flow.Step("the folder keeps a renamed connection and the last console used, with passwords in the credential store and never in the state", () =>
            {
                Assert.True(window.Perform(AppActions.DatabaseAdd), "New Database Connection did not run");
                Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseConnectionDialog>().Any(d => d.IsVisible), "the connection dialog");
                DatabaseConnectionDialog dialog = window.OwnedWindows.OfType<DatabaseConnectionDialog>().Single(d => d.IsVisible);
                Ui.Settle();
                DialogButtonsTests.Check(dialog);
                T Field<T>(string name) where T : Control => dialog.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
                Assert.False(Field<TextBox>("DatabasePassword").RevealPassword);
                Ui.ClickButton(dialog, "Connect");
                Assert.True(dialog.IsVisible, "The dialog closed with no host or database");
                // Why stands where every dialog's problem does, at its footer's start, said as one.
                TextBlock problem = Field<TextBlock>("DatabaseConnectionError");
                Assert.True(problem.IsVisible && problem.Classes.Contains(StyleClasses.Error)
                    && problem.GetVisualAncestors().OfType<Border>().Any(b => b.Classes.Contains(StyleClasses.FooterBar)),
                    $"The connection dialog said why it did not connect ({problem.Text}) outside its footer's problem place");
                Field<ComboBox>("DatabaseProvider").SelectedIndex = (int)DatabaseKind.SqlServer;
                Assert.Equal(1433m, Field<NumericUpDown>("DatabasePort").Value);
                Field<ComboBox>("DatabaseProvider").SelectedIndex = (int)DatabaseKind.Netezza;
                Assert.Equal(5480m, Field<NumericUpDown>("DatabasePort").Value);
                Field<ComboBox>("DatabaseProvider").SelectedIndex = (int)DatabaseKind.Postgres;
                Field<TextBox>("DatabaseConnectionName").Text = "Reports";
                Field<TextBox>("DatabaseHost").Text = "127.0.0.1";
                Field<NumericUpDown>("DatabasePort").Value = 9;
                Field<TextBox>("DatabaseName").Text = "reports";
                Field<TextBox>("DatabaseUser").Text = "app";
                Field<TextBox>("DatabasePassword").Text = "kept-elsewhere-secret";
                // A test run keeps secrets in memory, as a system with no credential store does: the dialog and the window say so.
                Assert.Contains(dialog.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("kept for this session alone", StringComparison.Ordinal) == true);
                List<string> said = [];
                window.Database.Changed += (_, _) => said.Add(window.Database.Said.English);
                Ui.ClickButton(dialog, "Connect");
                Ui.WaitFor(() => !window.Database.Busy && window.Database.Sources.Any(s => s.Name == "Reports"), () => window.Database.Said.English);
                Assert.Contains(said, s => s.StartsWith("Reports's secrets are kept for this session alone", StringComparison.Ordinal));
                DatabaseSource reports = window.Database.Sources.Single(s => s.Name == "Reports");
                Assert.Contains("kept-elsewhere-secret", SystemCredentials.Read(DatabaseController.CredentialService, reports.Account), StringComparison.Ordinal);
                Assert.DoesNotContain("kept-elsewhere-secret", window.Database.Said.English, StringComparison.Ordinal);
                // Renamed from its row's menu in the naming popup every rename of a name in place takes.
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Reports"));
                Ui.ChooseFromMenu(Explorer(window).GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "DatabaseTree"), "Rename Database Connection…");
                Assert.IsType<Passenger.App.Vcs.NamePopup>(window.Popup).Text = string.Empty;
                window.KeyTextInput("Monthly Reports");
                Ui.Press(window, "ENTER");
                Assert.Equal("Monthly Reports", window.Database.Find(reports.Id)?.Name);
                // A password written inside a MongoDB URI or a Redis configuration is kept apart as one in a field of its own.
                foreach ((DatabaseKind kind, string name, string written) in (ReadOnlySpan<(DatabaseKind, string, string)>)[
                    (DatabaseKind.MongoDb, "Docs", "mongodb://app:kept-in-uri@127.0.0.1:9/shop"), (DatabaseKind.Redis, "Keys", "127.0.0.1:9,password=kept-in-configuration,connectRetry=0")])
                {
                    Assert.True(window.Perform(AppActions.DatabaseAdd), "New Database Connection did not run");
                    Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseConnectionDialog>().Any(d => d.IsVisible), "the connection dialog");
                    dialog = window.OwnedWindows.OfType<DatabaseConnectionDialog>().Single(d => d.IsVisible);
                    Field<ComboBox>("DatabaseProvider").SelectedIndex = (int)kind;
                    Field<TextBox>("DatabaseConnectionName").Text = name;
                    Field<TextBox>("DatabaseConnectionString").Text = written;
                    Ui.Click(Field<Button>("DatabaseConnectionConnect"), settle: false);
                    Ui.PumpUntil(() => window.Database.Sources.Any(s => s.Name == name), $"{name} to be added");
                    if (kind == DatabaseKind.MongoDb && window.Database.Busy)
                    {
                        window.Perform(AppActions.DatabaseCancel);
                    }
                    Ui.WaitFor(() => !window.Database.Busy && window.Database.Sources.Any(s => s.Name == name), () => window.Database.Said.English);
                }
                Assert.Contains("kept-in-uri", SystemCredentials.Read(DatabaseController.CredentialService, window.Database.Sources.Single(s => s.Name == "Docs").Account),
                    StringComparison.Ordinal);
                // A fresh console leaves both earlier files alone, even the one whose tab was closed.
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Shop"));
                Assert.True(window.Perform(AppActions.DatabaseNewConsole), "New Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.Active?.Name == "Shop 3.sql", "a third console for Shop");
                Passenger.App.Workspace.OpenDocument third = window.EditorArea.Active!;
                Assert.Equal(string.Empty, third.Text.Snapshot.ToString());
                Replace(window, "SELECT 73");
                Assert.True(window.EditorArea.Save(third));
                // The last tab used need not be the last opened, nor the last that Close Solution closes.
                Assert.Null(window.EditorArea.Open(Path.Combine(Path.GetDirectoryName(third.Path)!, "Shop 2.sql")));
                Assert.Equal("SELECT 42", window.EditorArea.Active!.Text.Snapshot.ToString());
                window.EditorArea.Activate(third);
                Assert.Null(window.CloseSolution());
                window.Close();
                Ui.Settle();
                string kept = File.ReadAllText(Assert.Single(Directory.GetFiles(Path.Combine(settings, "workspaces"), "database.json", SearchOption.AllDirectories)));
                Assert.Contains("Reports", kept, StringComparison.Ordinal);
                Assert.DoesNotContain("kept-elsewhere-secret", kept, StringComparison.Ordinal);
                Assert.DoesNotContain("kept-in-uri", kept, StringComparison.Ordinal);
                Assert.DoesNotContain("kept-in-configuration", kept, StringComparison.Ordinal);
                Assert.Contains("mongodb://app@127.0.0.1:9/shop", kept, StringComparison.Ordinal);
                Assert.DoesNotContain("Password", JsonDocument.Parse(kept).RootElement.ToString(), StringComparison.OrdinalIgnoreCase);
                window = Open(folder, settings);
                window.ShowToolWindow(ToolWindowIds.Database);
                Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy, () => window.Database.Said.English);
                Assert.Equal(["Monthly Reports", "Docs", "Keys"], window.Database.Sources.Take(3).Select(s => s.Name));
                Assert.True(window.Database.Sources[0].SecretKept);
                Ui.WaitFor(() => !window.Database.Busy && window.Database.Sources.Any(s => s.Name == "Shop"),
                    () => $"{window.Database.Said} [{string.Join(", ", window.Database.Sources.Select(s => s.Name))}] of {window.Session.Projects.Count} projects");
                Assert.Equal(DatabaseMark.Production, window.Database.Sources.Single(s => s.Name == "Shop").Mark);
                SqlConsole last = ConsoleOn(window, "Shop");
                Assert.Equal("Shop 3.sql", Path.GetFileName(last.Path));
                Assert.Equal("SELECT 73", window.EditorArea.Active!.Text.Snapshot.ToString());
            });
            Flow.Step("Go to Declaration follows a view to its table, Back keeps both places and the results, and Generate Alter Script opens a separate console", () =>
            {
                const string query = "SELECT p.Name FROM Products p JOIN main.[Cheap] c ON p.Id = c.Id";
                SqlConsole console = ConsoleOn(window, "Shop");
                Passenger.App.Workspace.OpenDocument original = window.EditorArea.Active!;
                Run(window, query);
                SqlResult result = Assert.Single(console.Results);
                Assert.Null(result.Error);
                int at = query.IndexOf("Cheap", StringComparison.Ordinal) + 1;
                string go = window.Actions.Keymap.ShortcutsFor(AppActions.GoToDeclaration)[0].First.Notation();
                CodeEditor editor = window.EditorArea.CodeEditor;
                editor.Focus();
                editor.Selections = SelectionSet.Single(at);
                Ui.Press(window, go);
                Ui.WaitFor(() => window.EditorArea.Active?.Name == "Cheap.sql" && !window.Database.Busy, () => window.Database.Said.English);
                OpenDocument definition = window.EditorArea.Active!;
                Assert.True(definition.IsReadOnly);
                int table = definition.Text.Snapshot.ToString().IndexOf("Products", StringComparison.Ordinal);
                Assert.True(table >= 0, "The view's definition did not name Products");
                editor.Selections = SelectionSet.Single(table);
                Ui.Press(window, go);
                Ui.WaitFor(() => window.EditorArea.Active?.Name == "Products.sql" && !window.Database.Busy,
                    () => $"Go to Declaration from Cheap to Products, showing {window.EditorArea.Active?.Name} ({window.Database.Said})");
                Assert.True(window.EditorArea.Active!.IsReadOnly);
                Assert.Contains("CREATE TABLE Products", window.EditorArea.Active.Text.Snapshot.ToString(), StringComparison.Ordinal);
                Ui.Run(window, AppActions.Back);
                Ui.WaitFor(() => window.EditorArea.Active == definition, "Back to the view's definition");
                Assert.Equal(table, editor.Selections.Primary.Caret);
                Ui.Run(window, AppActions.Back);
                Ui.WaitFor(() => window.EditorArea.Active == original, "Back to the original console");
                Assert.Equal(at, editor.Selections.Primary.Caret);
                Assert.Same(result, Assert.Single(console.Results));
                Assert.Null(window.EditorArea.ActiveGroup.BannerLink);
                Avalonia.Point view = editor.PointOf(at);
                Ui.Click(editor, view + new Avalonia.Point(1, editor.LineHeight / 2), (RawInputModifiers)Keystroke.Command);
                Ui.WaitFor(() => window.EditorArea.Active?.Name == "Cheap.sql" && !window.Database.Busy, () => window.Database.Said.English);
                Assert.Same(definition, window.EditorArea.Active);
                Assert.Equal(ActionTitles.DatabaseScriptAlter.Shown, window.EditorArea.ActiveGroup.BannerLink);
                Ui.Click(window.EditorArea.ActiveGroup.BannerLinkControl);
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is { } fresh && fresh != console && !window.Database.Busy,
                    "the view's script in a fresh console");
                SqlConsole script = window.EditorArea.ActiveGroup.Console!.Console!;
                Assert.Equal(console.Connection, script.Connection);
                Assert.Empty(script.Results);
                Assert.True(definition.IsReadOnly);
                Assert.Null(window.EditorArea.ActiveGroup.BannerLink);
                Assert.Contains("CREATE VIEW Cheap", editor.Document.Snapshot.ToString(), StringComparison.Ordinal);
                Assert.Equal(query, original.Text.Snapshot.ToString());
                Replace(window, "SELECT * FROM [MissingTable]");
                editor.Selections = SelectionSet.Single("SELECT * FROM [M".Length);
                Ui.Run(window, AppActions.GoToDeclaration);
                Ui.WaitFor(() => window.Status == Refusals.NoDefinition("MissingTable").Shown, () => window.Status ?? string.Empty);
                Assert.Same(script, window.EditorArea.ActiveGroup.Console!.Console);
            });
            Flow.Step("connections of one name are told apart, each run and given a console as its own; an edited one's held session opened again; and a failed commit keeps the folder", () =>
            {
                foreach ((string file, string value) in (ReadOnlySpan<(string, string)>)[("a.db", "a"), ("b.db", "b")])
                {
                    using SqliteConnection seeded = new($"Data Source={Path.Combine(folder, file)};Pooling=False");
                    seeded.Open();
                    using SqliteCommand command = seeded.CreateCommand();
                    command.CommandText = $"CREATE TABLE t (v TEXT); INSERT INTO t VALUES ('{value}'); CREATE TABLE parent (id INTEGER PRIMARY KEY); "
                        + "CREATE TABLE child (p INTEGER REFERENCES parent(id) DEFERRABLE INITIALLY DEFERRED);";
                    command.ExecuteNonQuery();
                }
                T Field<T>(DatabaseConnectionDialog dialog, string name) where T : Control => dialog.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);
                DatabaseConnectionDialog AskedConnection()
                {
                    Ui.WaitFor(() => window.OwnedWindows.OfType<DatabaseConnectionDialog>().Any(d => d.IsVisible), "the connection dialog");
                    return window.OwnedWindows.OfType<DatabaseConnectionDialog>().Single(d => d.IsVisible);
                }
                Assert.True(window.Perform(AppActions.DatabaseAdd), "New Database Connection did not run");
                DatabaseConnectionDialog dialog = AskedConnection();
                Field<ComboBox>(dialog, "DatabaseProvider").SelectedIndex = (int)DatabaseKind.Sqlite;
                Field<TextBox>(dialog, "DatabaseConnectionName").Text = "Shop";
                Field<TextBox>(dialog, "DatabaseConnectionString").Text = "Data Source=a.db;Foreign Keys=True";
                Ui.ClickButton(dialog, "Connect");
                Ui.WaitFor(() => !window.Database.Busy && window.Database.Sources.Count(s => s.Name == "Shop") == 2, () => window.Database.Said.English);
                DatabaseSource made = window.Database.Sources.Single(s => s.Name == "Shop" && s.Found is null);
                DatabaseSource found = window.Database.Sources.Single(s => s.Name == "Shop" && s.Found is not null);

                // A file run first asks which connection, each of one name told apart, and runs against the one chosen.
                TestFolders.Write(folder, "pick.sql", "SELECT v FROM t;\n");
                Assert.Null(window.EditorArea.Open(Path.Combine(folder, "pick.sql")));
                window.EditorArea.CodeEditor.Selections = SelectionSet.Single(0);
                Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
                ChoiceDialog which = Question(window);
                string[] shops = [.. which.GetVisualDescendants().OfType<Button>().Select(b => b.Content as string).OfType<string>().Where(c => c.StartsWith("Shop", StringComparison.Ordinal))];
                Assert.Equal(["Shop (made by hand) · SQLite", $"Shop ({found.Found}) · SQLite"], shops);
                Ui.ClickButton(which, "Shop (made by hand) · SQLite");
                SqlConsole picked = window.Database.ConsoleOf(Path.Combine(folder, "pick.sql"))!;
                Ui.WaitFor(() => !picked.Running && picked.Results.Count == 1, () => picked.Said.English);
                Assert.Equal((made.Id, "a"), (picked.Connection!.Value, picked.Results[0].Sets[0].Cell(0, 0)));

                // Each of them opens a console of its own.
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Id == made.Id));
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                // pick.sql's console is on that connection too, and in front until the new one's file is made.
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is { } opened && opened != picked && opened.Connection == made.Id, "the console of the Shop made by hand");
                SqlConsole own = window.EditorArea.ActiveGroup.Console!.Console!;
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Id == found.Id));
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console?.Connection == found.Id, "the console of the Shop found");
                Assert.NotEqual(own.Path, window.EditorArea.ActiveGroup.Console!.Console!.Path);
                Assert.Equal(made.Id, own.Connection);

                // A session held in manual commit, its transaction ended, is opened again on the connection as it was edited.
                window.EditorArea.Activate(window.EditorArea.Documents.Single(d => PathNames.Same(d.Path, own.Path)));
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console == own, "the console of the Shop made by hand again");
                Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 1;
                Assert.True(own.Manual, $"Manual commit was not taken: {window.Status}, {Path.GetFileName(own.Path)} chosen for, {Path.GetFileName(window.EditorArea.Active?.Path)} in front");
                Run(window, "SELECT v FROM t");
                Assert.True(own.InTransaction, own.Said.English);
                Assert.Equal("a", own.Results[0].Sets[0].Cell(0, 0));
                Assert.True(window.Perform(AppActions.DatabaseCommit), "Commit did not run");
                Ui.WaitFor(() => !own.InTransaction && !own.Running, () => own.Said.English);
                // F2 on the connection's row edits it, as its menu says.
                ListBox tree = Explorer(window).GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "DatabaseTree");
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Id == made.Id));
                Ui.Settle();
                Ui.Click(tree.GetVisualDescendants().OfType<ListBoxItem>().Single(i => i.DataContext == tree.SelectedItem));
                Ui.Press(window, "F2");
                dialog = AskedConnection();
                Field<TextBox>(dialog, "DatabaseConnectionString").Text = "Data Source=b.db;Foreign Keys=True";
                Ui.ClickButton(dialog, "Save and Connect");
                Ui.WaitFor(() => !window.Database.Busy && window.Database.Find(made.Id)?.Database == "b.db", () => window.Database.Said.English);
                window.EditorArea.Activate(window.EditorArea.Documents.Single(d => PathNames.Same(d.Path, own.Path)));
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console == own, "the console of the Shop made by hand again");
                Assert.True(own.Manual && Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex == 1, $"Editing the connection left the console in manual commit: {own.Manual}, its drop-down at {Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex}");
                Run(window, "SELECT v FROM t");
                Assert.True(own.InTransaction, own.Said.English);
                Assert.Equal("b", own.Results[0].Sets[0].Cell(0, 0));

                // A commit the database refuses keeps the folder open, said, where it went on as if committed.
                Run(window, "INSERT INTO child VALUES (99)");
                Assert.True(own.InTransaction, $"{own.Said.English}, the console in manual commit: {own.Manual}, its drop-down at {Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex}");
                Assert.NotNull(window.CloseSolution());
                Ui.ClickButton(Question(window), "Write and Commit");
                Ui.WaitFor(() => !own.Running && !own.InTransaction, () => own.Said.English);
                Ui.Settle();
                Assert.NotNull(window.Folder);
                Assert.Contains("FOREIGN KEY", own.Said.English, StringComparison.Ordinal);
                Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 0;
                // Delete on its row removes it, as its menu says, once asked.
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Id == made.Id));
                Ui.Settle();
                Ui.Click(tree.GetVisualDescendants().OfType<ListBoxItem>().Single(i => i.DataContext == tree.SelectedItem));
                Ui.Press(window, new Keystroke(ListKeys.RemoveKey, KeyModifiers.None).Notation());
                Ui.ClickButton(Confirm(window), "Remove");
                Ui.WaitFor(() => window.Database.Find(made.Id) is null, "the Shop made by hand removed");
                // Its console, its connection gone, says to choose one where it showed an empty box.
                window.EditorArea.Activate(window.EditorArea.Documents.Single(d => PathNames.Same(d.Path, own.Path)));
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console == own, "the console of the Shop made by hand, its connection removed");
                ComboBox connection = Tab<ComboBox>(window, "ConsoleConnection");
                Assert.Equal((null, DatabaseWords.NoConsoleConnection.Shown), (connection.SelectedItem, connection.PlaceholderText));
            });
            Flow.Step("a DuckDB file of the folder opens down to its table's columns, and the folder's CSV reads through it as a table and in its console by its full path", () =>
            {
                using (DuckDB.NET.Data.DuckDBConnection duck = new($"Data Source={Path.Combine(folder, "stock.duckdb")}"))
                {
                    duck.Open();
                    using DuckDB.NET.Data.DuckDBCommand made = duck.CreateCommand();
                    made.CommandText = "CREATE TABLE stock (id INTEGER PRIMARY KEY, item VARCHAR NOT NULL, count INTEGER); INSERT INTO stock VALUES (1, 'bolt', 40), (2, 'nut', 12);"
                        + " CREATE SCHEMA north; CREATE SCHEMA south; CREATE TABLE north.stock (n INTEGER);"
                        + " CREATE TABLE north.prices (n INTEGER); CREATE TABLE south.prices (s INTEGER);";
                    made.ExecuteNonQuery();
                }
                TestFolders.Write(folder, "data/sales.csv", "item,sold,tag\nbolt,3,$take\nnut,5,@take\nwasher,7,@offset\n");
                Assert.True(window.Perform(AppActions.DatabaseRefresh), $"Refresh Database Connections did not run: {window.Status}");
                Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Any(s => s.Kind == DatabaseKind.DuckDb && s.Name == "stock.duckdb"), () => window.Database.Said.English);
                DatabaseSource stock = Assert.Single(window.Database.Sources, s => s.Kind == DatabaseKind.DuckDb);
                Assert.Equal(("stock.duckdb", "found in the folder"), (stock.Name, stock.Found));
                foreach (string row in (string[])["stock.duckdb", "main", "Tables", "stock", "Columns"])
                {
                    Open(window, row);
                }
                Assert.Contains(Explorer(window).Rows, r => r.Kind == DatabaseNodeKind.Column && r.Title == "id" && r.Detail.English.Contains("primary key", StringComparison.Ordinal));
                Assert.Contains(Explorer(window).Rows, r => r.Kind == DatabaseNodeKind.Column && r.Title == "item" && r.Detail.English.Contains("not null", StringComparison.Ordinal));
                Open(window, DuckDbFiles.Schema);
                // The folder's files read in the person's language, though agents and what is kept name them in English.
                Assert.True(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Schema && r.Title == DuckDbFiles.Schema).Said == DatabaseWords.FolderFiles
                    && new DatabaseSource(DuckDbFiles.Schema, DatabaseKind.DuckDb, folder) { FoundWhere = DatabaseWords.FoundInFolderFiles }.Named == DatabaseWords.FolderFiles,
                    "The folder's files are named in English in DB Deck whatever the language, as their schema's and connection's name is");
                Open(window, "Files");
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Title == "data/sales.csv"));
                Assert.True(window.Perform(AppActions.DatabaseOpenTable), $"Open Table Data did not run: {window.Status}");
                Ui.WaitFor(() => Data(window)?.Rows?.RowCount == 3, () => $"sales.csv's rows among the editors ({window.Database.Said})");
                Assert.NotNull(Data(window)!.WhyNotEdited?.Shown);
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "stock.duckdb"));
                // Its menu greys what DuckDB's connection refuses, saying why, where it offered it.
                Assert.Equal((false, Refusals.NoSchemaReads(DatabaseKind.DuckDb.Engine.Title).Shown), RowMenuItem(window, "Show Schema Diagram") is var diagram
                    ? (diagram.Enabled, diagram.Why) : default);
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is not null, "stock.duckdb's console");
                Run(window, $"SELECT s.item, s.sold * k.count AS worth FROM '{Path.Combine(PathNames.Canonical(folder), "data", "sales.csv")}' s JOIN stock k USING (item) ORDER BY 1;");
                SqlConsole duckConsole = window.EditorArea.ActiveGroup.Console!.Console!;
                Assert.True(duckConsole.Results is [{ Error: null }], duckConsole.Said.English);
                Assert.Equal(["bolt 120", "nut 60"], Enumerable.Range(0, 2).Select(r => $"{duckConsole.Results[0].Sets[0].Cell(r, 0)} {duckConsole.Results[0].Sets[0].Cell(r, 1)}"));
                // DuckDB's lists and structs show and copy as DuckDB writes them, a list holding a NULL too.
                Run(window, "SELECT ['steel', 'm 6', 'a,b'] AS tags, [1, NULL] AS sizes, {'size': 6} AS fit;");
                Assert.True(duckConsole.Results is [{ Error: null }], duckConsole.Said.English);
                Assert.Equal(["[steel, m 6, 'a,b']", "[1, NULL]", "{'size': 6}"], Enumerable.Range(0, 3).Select(c => duckConsole.Results[0].Sets[0].Cell(0, c)));
                CellGrid lists = Tab<CellGrid>(window, "ConsoleResults");
                lists.Choose((0, 0), (0, 2));
                Assert.Equal(("tags,sizes,fit" + Environment.NewLine + "\"[steel, m 6, 'a,b']\",\"[1, NULL]\",{'size': 6}" + Environment.NewLine,
                    "[" + Environment.NewLine + "  {\"tags\":[\"steel\",\"m 6\",\"a,b\"],\"sizes\":[1,null],\"fit\":{\"size\":6}}" + Environment.NewLine + "]" + Environment.NewLine),
                    (lists.CopiedAs(AppActions.CopyAsCsv), lists.CopiedAs(AppActions.CopyAsJson)));

                // The session reads main.stock, even with another stock in north.
                window.EditorArea.CodeEditor.Focus();
                Replace(window, "SELECT * FROM stock");
                window.EditorArea.CodeEditor.Selections = SelectionSet.Single("SELECT * FROM s".Length);
                Ui.Run(window, AppActions.GoToDeclaration);
                Ui.WaitFor(() => window.Popup is Passenger.App.Vcs.ChoicePopup || window.EditorArea.Active?.Name == "main.stock.sql" && !window.Database.Busy,
                    "Go to Declaration to resolve stock");
                Assert.False(window.Popup is Passenger.App.Vcs.ChoicePopup, "A bare name with a match in the session's schema asked which table to open");
                Assert.Equal("main.stock.sql", window.EditorArea.Active?.Name);
                Ui.Run(window, AppActions.Back);
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console == duckConsole, "Back to the DuckDB console");

                // A different database of a file connection must never fall through to the local table of that name.
                Replace(window, "SELECT * FROM \"Archive\".main.stock");
                window.EditorArea.CodeEditor.Selections = SelectionSet.Single("SELECT * FROM \"Archive\".main.s".Length);
                Ui.Run(window, AppActions.GoToDeclaration);
                Ui.WaitFor(() => window.Status == Refusals.DefinitionInAnotherDatabase("Archive").Shown, () => window.Status ?? string.Empty);
                Assert.Same(duckConsole, window.EditorArea.ActiveGroup.Console?.Console);

                // Neither declaration of prices is in the session's schema.
                Replace(window, "SELECT * FROM prices");
                window.EditorArea.CodeEditor.Selections = SelectionSet.Single("SELECT * FROM p".Length);
                Ui.Run(window, AppActions.GoToDeclaration);
                Ui.WaitFor(() => window.Popup is Passenger.App.Vcs.ChoicePopup, "the two declarations of prices");
                Passenger.App.Vcs.ChoicePopup choices = (Passenger.App.Vcs.ChoicePopup)window.Popup!;
                Assert.Equal(["north.prices", "south.prices"], choices.Rows.Select(r => r.Label.English).Order(StringComparer.Ordinal));
                choices.Query = "south";
                Ui.WaitFor(() => choices.Rows.Count == 1, "the south schema alone");
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => window.EditorArea.Active?.Name == "south.prices.sql" && !window.Database.Busy, () => window.Database.Said.English);
                Assert.True(window.EditorArea.Active!.IsReadOnly);

                // DuckDB binds an import's values, and a filtered table's export its filter, at its own $name places.
                string duckFiles = TestFolders.Create("database-duck-");
                File.WriteAllText(Path.Combine(duckFiles, "more.csv"), "id,item,count\n3,washer,9\n");
                List<string> told = Told(window);
                ListBox tree = Explorer(window).GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "DatabaseTree");
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "stock" && r.Source.Kind == DatabaseKind.DuckDb));
                Ui.ChooseFromMenu(tree, "Import Data…");
                DatabaseImportDialog importing = Dialog<DatabaseImportDialog>(window);
                importing.File = Path.Combine(duckFiles, "more.csv");
                Ui.WaitFor(() => !importing.IsReading && importing.Columns.Count == 3, () => importing.Problem);
                Ui.ClickButton(importing, "Import");
                Ui.WaitFor(() => told.Any(t => t.StartsWith("Imported 1 row of more.csv into", StringComparison.Ordinal)), () => string.Join("; ", told));
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "stock" && r.Source.Kind == DatabaseKind.DuckDb));
                Assert.True(window.Perform(AppActions.DatabaseOpenTable), $"Open Table Data did not run: {window.Status}");
                Ui.WaitFor(() => Data(window) is { Reading: false, Rows.RowCount: 3 }, () => $"stock's rows among the editors ({window.Database.Said})");
                // A condition that reads another file resolves its name in the open folder, as a console does.
                ComboBox mode = Tab<ComboBox>(window, "DatabaseFilterMode");
                mode.SelectedIndex = 1;
                // These are literal tags, even though the page's own parameters have the same names.
                Tab<TextBox>(window, "DatabaseFilterSql").Text = "item IN (SELECT item FROM 'data/sales.csv' WHERE tag IN ('@take', '@offset'))";
                Assert.True(window.Perform(AppActions.DatabaseTableFilter), "Apply Table Data Filter did not run on stock");
                Ui.WaitFor(() => Data(window) is { Reading: false, Rows.RowCount: 2 }, () => Data(window)!.Said.English);
                Assert.Equal(["nut", "washer"], Enumerable.Range(0, 2).Select(row => Data(window)!.Rows!.Cell(row, 1)));
                Assert.True(window.Perform(AppActions.DatabaseTableCount), "Count Matching Rows did not run on stock");
                Ui.WaitFor(() => Data(window) is { Reading: false } && Data(window)!.Said == DatabaseWords.RowsCount(2), () => Data(window)!.Said.English);
                mode.SelectedIndex = 0;
                Tab<ComboBox>(window, "DatabaseFilterColumn").SelectedItem = "item";
                // Applied while another table is being read, it waits for that, no summary in red meanwhile (#4011).
                using (Working other = window.Actions.Work.Begin(AppActions.DatabaseOpenTable, DatabaseWords.CountingRows("another"))!)
                {
                    Filter(window, "wash");
                    Assert.False(Tab<TextBlock>(window, "DatabaseFilterError").IsVisible, $"A filter that waits for another table's read says \"{Tab<TextBlock>(window, "DatabaseFilterError").Text}\" as its error");
                }
                Ui.WaitFor(() => Data(window) is { Reading: false, Rows.RowCount: 1 }, "stock's washer alone");
                Tab<CellGrid>(window, "DatabaseTabResults").Focus();
                Assert.True(window.Perform(AppActions.DatabaseExport), "Export Data did not run from the table");
                DatabaseExportDialog exporting = Dialog<DatabaseExportDialog>(window);
                Field<ComboBox>(exporting, "ExportFormat").SelectedIndex = (int)ExportFormat.Csv;
                Field<TextBox>(exporting, "ExportFile").Text = Path.Combine(duckFiles, "washers.csv");
                Ui.ClickButton(exporting, "Export");
                Ui.WaitFor(() => told.Any(t => t.StartsWith("Exported 1 row of ", StringComparison.Ordinal) && t.Contains("washers.csv", StringComparison.Ordinal)),
                    () => string.Join("; ", told));
                Assert.Equal("id,item,count\n3,washer,9\n", File.ReadAllText(Path.Combine(duckFiles, "washers.csv")).ReplaceLineEndings("\n"));
            });
            Flow.Step("a database file no settings name is found by its header as it comes, moves and goes, an agent reads it, and opened from the Explorer "
                + "or Go to File it shows in DB Deck down to its tables, a file only named like one opening as text", () =>
            {
                string Named() => string.Join(", ", window.Database.Sources.Select(s => $"{s.Name} ({s.Kind}, {s.Found})"));
                string weatherFile = Path.Combine(PathNames.Canonical(folder), "data", "weather.db");
                Directory.CreateDirectory(Path.GetDirectoryName(weatherFile)!);
                using (SqliteConnection made = new($"Data Source={weatherFile};Pooling=False"))
                {
                    made.Open();
                    using SqliteCommand create = made.CreateCommand();
                    create.CommandText = "CREATE TABLE forecast (day TEXT PRIMARY KEY, high REAL); INSERT INTO forecast VALUES ('mon', 21.5), ('tue', 19);";
                    create.ExecuteNonQuery();
                }
                // DuckDB's file by its header whatever its name, and a file named like a database that holds none.
                using (DuckDB.NET.Data.DuckDBConnection ledger = new($"Data Source={Path.Combine(folder, "ledger.db")}"))
                {
                    ledger.Open();
                    using DuckDB.NET.Data.DuckDBCommand create = ledger.CreateCommand();
                    create.CommandText = "CREATE TABLE entries (id INTEGER);";
                    create.ExecuteNonQuery();
                }
                TestFolders.Write(folder, "notes.db", "Not a database, though named like one.\n");
                Ui.WaitFor(() => window.Database.Sources.Any(s => s.Name == "data/weather.db") && window.Database.Sources.Any(s => s.Name == "ledger.db"),
                    () => $"data/weather.db and ledger.db among DB Deck's connections, no Refresh asked: {Named()}");
                DatabaseSource weather = window.Database.Sources.Single(s => s.Name == "data/weather.db");
                Assert.Equal((DatabaseKind.Sqlite, "found in the folder"), (weather.Kind, weather.Found));
                Assert.Equal(DatabaseKind.DuckDb, window.Database.Sources.Single(s => s.Name == "ledger.db").Kind);
                Assert.True(!window.Database.Sources.Any(s => s.Name == "notes.db") && window.Database.Sources.Count(s => s.Database == "shop.db") == 1,
                    $"DB Deck listed a file named like a database that holds none, or shop.db, which the settings name, twice: {Named()}");

                // An agent reads it as DB Deck lists it.
                Passenger.App.Mcp.PassengerTools tools = new(window);
                Assert.Contains(Assert.IsType<Passenger.App.Mcp.DatabaseConnections>(Ui.Await(tools.Database(), "the agent's list of connections")).Connections,
                    c => c is { Name: "data/weather.db", Kind: "SQLite", Found: "found in the folder" });
                Assert.True(Ui.Await(tools.Database(connection: "data/weather.db", sql: "SELECT count(*) AS days FROM forecast"), "the agent's read of data/weather.db")
                    is Passenger.App.Mcp.DatabaseQueryResult[] and [{ Error: null, Sets: [{ Rows: [["2"]] }] }], "The agent's read of data/weather.db counted no two days");

                // A double click on its row in the Explorer shows DB Deck down to its tables, never its bytes in an editor.
                window.ExplorerView.Reveal(weatherFile);
                Ui.Settle();
                Ui.DoubleClick(Ui.Row(window.ExplorerView, window.ExplorerView.Tree.Rows.First(r => r.Path is { } path && PathNames.Same(path, weatherFile))));
                Ui.WaitFor(() => Explorer(window).Chosen is { Kind: DatabaseNodeKind.Connection, IsExpanded: true } chosen && chosen.Source.Id == weather.Id
                    && Explorer(window).Rows.Any(r => r.Kind == DatabaseNodeKind.Table && r.Title == "forecast" && r.Source.Id == weather.Id),
                    () => $"data/weather.db chosen in DB Deck, open down to its forecast table ({window.Status}; {window.Database.Said})");
                Assert.DoesNotContain(window.EditorArea.Documents, d => PathNames.Same(d.Path, weatherFile));
                // Go to File's Enter on a DuckDB file does the same, through its schema.
                DatabaseSource stock = window.Database.Sources.Single(s => s.Name == "stock.duckdb");
                DatabaseNode stockRow = Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Id == stock.Id);
                if (stockRow.IsExpanded)
                {
                    Ui.Await(Explorer(window).ToggleAsync(stockRow), "stock.duckdb to close");
                }
                Explorer(window).Forget(stock);
                Ui.Press(window, Ui.Shortcut(AppActions.GoToFile));
                window.KeyTextInput("stock.duckdb");
                Ui.Settle();
                Ui.Press(window, "ENTER");
                Ui.WaitFor(() => Explorer(window).Chosen == stockRow && stockRow.IsExpanded
                    && Explorer(window).Rows.Any(r => r.Kind == DatabaseNodeKind.Table && r.Title == "stock" && r.Source.Id == stock.Id),
                    () => $"stock.duckdb chosen in DB Deck, open down to its stock table ({window.Status}; {window.Database.Said})");
                Assert.DoesNotContain(window.EditorArea.Documents, d => d.Path.EndsWith("stock.duckdb", StringComparison.Ordinal));
                string notes = Path.Combine(PathNames.Canonical(folder), "notes.db");
                window.ExplorerView.Reveal(notes);
                Ui.Settle();
                Ui.DoubleClick(Ui.Row(window.ExplorerView, window.ExplorerView.Tree.Rows.First(r => r.Path is { } path && PathNames.Same(path, notes))));
                Ui.WaitFor(() => window.EditorArea.Active?.Path is { } shown && PathNames.Same(shown, notes), "notes.db, no database, opened in the editor");

                // Moved and deleted, it is followed with no Refresh asked.
                File.Move(weatherFile, Path.Combine(Path.GetDirectoryName(weatherFile)!, "forecast.db"));
                Ui.WaitFor(() => window.Database.Sources.Any(s => s.Name == "data/forecast.db") && window.Database.Sources.All(s => s.Name != "data/weather.db"),
                    () => $"data/weather.db, moved to data/forecast.db, followed in DB Deck: {Named()}");
                File.Delete(Path.Combine(Path.GetDirectoryName(weatherFile)!, "forecast.db"));
                File.Delete(Path.Combine(folder, "ledger.db"));
                Ui.WaitFor(() => window.Database.Sources.All(s => s.Name is not ("data/forecast.db" or "ledger.db")), () => $"data/forecast.db and ledger.db, deleted, gone from DB Deck: {Named()}");
            });
            Flow.Step("a release downloads DuckDB's engine as a DuckDB connection first opens, checked against its SHA256SUMS, a wrong one refused and Stop ending one, and keeps it", () =>
            {
                string carried = DuckDbNative.Default(Passenger.App.Updates.ReleaseFeed.Default).CarriedLibrary ?? throw new Xunit.Sdk.XunitException("This build carries no DuckDB engine for its stand-in release to serve");
                using UpdatesTests.StandIn github = new();
                string tag = $"v{Product.Version}";
                byte[] engine = Packed(carried);
                github.Serve(tag, DuckDbNative.Asset, engine);
                github.Serve(tag, "SHA256SUMS", System.Text.Encoding.UTF8.GetBytes($"{Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData((byte[])[1, 2, 3]))}  {DuckDbNative.Asset}\n"));
                string cache = TestFolders.Create("duckdb-cache-");
                DuckDbNative given = new(Path.Combine(cache, "carried-none"), new Passenger.App.Updates.ReleaseFeed(github.Listing, TimeSpan.FromSeconds(5)), cache);
                DuckDbNative.Given = given;
                try
                {
                    DatabaseSource stock = window.Database.Sources.Single(s => s.Kind == DatabaseKind.DuckDb);
                    DatabaseNode row = Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Id == stock.Id);
                    if (row.IsExpanded)
                    {
                        Ui.Await(Explorer(window).ToggleAsync(row), "stock.duckdb to close");
                    }
                    Explorer(window).Forget(stock);
                    Ui.Await(Explorer(window).ToggleAsync(row), "stock.duckdb's open, its engine's download refused");
                    Assert.Equal(Refusals.NoDuckDbEngine($"{DatabaseWords.DuckDbEngineFor(DuckDbNative.Rid).English} downloaded from the {tag} release did not match its SHA256SUMS, and nothing of it was used").English,
                        window.Database.Said.English);
                    Assert.False(row.IsExpanded, "stock.duckdb opened on an engine whose download did not match its SHA256SUMS");
                    Assert.False(File.Exists(Path.Combine(given.Downloaded, DuckDbNative.Library)), "An engine whose download did not match was kept");

                    // The download held half sent: the work says what it is doing, and Stop ends it, keeping nothing.
                    github.Serve(tag, "SHA256SUMS", System.Text.Encoding.UTF8.GetBytes($"{Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(engine))}  {DuckDbNative.Asset}\n"));
                    github.Hold(DuckDbNative.Asset);
                    Task opening = Explorer(window).ToggleAsync(row);
                    Ui.PumpUntil(() => window.Actions.Work.Of(AppActions.DatabaseConnect)?.Stage.English.StartsWith($"Downloading {DatabaseWords.DuckDbEngineFor(DuckDbNative.Rid).English}", StringComparison.Ordinal) == true
                        || opening.IsCompleted, "the open's work to say it is downloading DuckDB's engine", TimeSpan.FromMinutes(1));
                    Assert.False(opening.IsCompleted, $"stock.duckdb's open ended before it downloaded its engine: {window.Database.Said}");
                    // Meanwhile another row's chevron, Right or Enter is refused saying why, and Stop is there to end the read.
                    DatabaseNode missing = Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Missing");
                    Ui.Await(Explorer(window).ToggleAsync(missing), "Missing's open to be refused while stock.duckdb's runs");
                    Assert.Equal(Refusals.DatabaseBusy.Shown, window.Database.Said.English);
                    Assert.True(Explorer(window).GetVisualDescendants().OfType<Button>().Single(b => b.Name == AppActions.DatabaseCancel).IsEnabled,
                        "DB Deck's Stop is greyed while a read runs");
                    Assert.True(window.Perform(AppActions.DatabaseCancel), "Stop Database Operation did not run");
                    github.Let();
                    Ui.Await(opening, "stock.duckdb's open to end at Stop as its engine downloaded");
                    Assert.Equal("Database operation stopped.", window.Database.Said.English);
                    Assert.False(File.Exists(Path.Combine(given.Downloaded, DuckDbNative.Library)), "A download Stop ended was kept");

                    int asked = github.RequestsFor(DuckDbNative.Asset).Length;
                    Ui.Await(Explorer(window).ToggleAsync(row), "stock.duckdb's open on its engine downloaded");
                    Assert.True(row.IsExpanded, $"stock.duckdb did not open on its engine downloaded: {window.Database.Said}");
                    Assert.True(File.Exists(Path.Combine(given.Downloaded, DuckDbNative.Library)), $"The engine downloaded was not kept in {given.Downloaded}");
                    Assert.Equal(asked + 1, github.RequestsFor(DuckDbNative.Asset).Length);
                    Ui.Await(Explorer(window).ToggleAsync(row), "stock.duckdb to close");
                    Explorer(window).Forget(stock);
                    Ui.Await(Explorer(window).ToggleAsync(row), "stock.duckdb's open on its engine kept");
                    Assert.True(row.IsExpanded && github.RequestsFor(DuckDbNative.Asset).Length == asked + 1, "DuckDB's engine was downloaded again where the cache kept it");
                }
                finally
                {
                    DuckDbNative.Given = null;
                }
            });
            Flow.Step("a console's in-process database reaches files only inside the open folder, a relative path read there: outside it, through a link, the network, an extension, a setting and an attach refused; an agent opens a table as a double click does, and its read leaves the person's console writing", () =>
            {
                // An agent opens what the person's double click opens, a table's data, as nothing there asks; a console stays the person's.
                DatabaseSource stock = window.Database.Sources.Single(s => s.Kind == DatabaseKind.DuckDb);
                foreach (string title in (string[])["main", "Tables"])
                {
                    DatabaseNode under = Explorer(window).Rows.First(r => r.Source.Id == stock.Id && r.Title == title && r.Expands);
                    if (!under.IsExpanded)
                    {
                        Explorer(window).Choose(under);
                        Ui.Await(Explorer(window).ToggleAsync(under), $"stock.duckdb's {title} to open");
                    }
                }
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Table && r.Title == "stock" && r.Source.Id == stock.Id));
                // The agent's call in a context of its own, which the person's actions after it are not served in.
                ExecutionContext.Run(ExecutionContext.Capture()!, _ =>
                {
                    Passenger.App.Mcp.AgentCall call = Passenger.App.Mcp.AgentCall.Begin(null, null, null, Passenger.App.Mcp.McpTools.IdeAction, "IDE Action", "a test's agent", "the test", traced: false);
                    try
                    {
                        Assert.Equal<(string?, string?)>((null, Refusals.AsksThePerson.Shown),
                            (window.Actions.WhyNot(AppActions.DatabaseOpenTable, window.Actions.Context())?.Shown, window.Actions.WhyNot(AppActions.DatabaseConsole, window.Actions.Context())?.Shown));
                        Assert.Equal(Refusals.AsksThePerson.Shown, window.Actions.WhyNot(AppActions.DatabaseNewConsole, window.Actions.Context())?.Shown);
                    }
                    finally
                    {
                        Ui.Await(call.DisposeAsync().AsTask().ContinueWith(_ => true, TaskScheduler.Default), "the agent's call to end");
                    }
                }, null);
                Assert.Null(window.Actions.WhyNot(AppActions.DatabaseConsole, window.Actions.Context()));
                Assert.Null(window.Actions.WhyNot(AppActions.DatabaseNewConsole, window.Actions.Context()));

                string outside = TestFolders.Create("database-outside-");
                string secret = Path.Combine(outside, "secret.txt");
                File.WriteAllText(secret, "kept outside the folder\n");
                string inside = PathNames.Canonical(folder);
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Id == stock.Id));
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is { Connection: { } id } && id == stock.Id, "stock.duckdb's console");
                SqlConsole duck = window.EditorArea.ActiveGroup.Console!.Console!;
                // A link in the folder leading out of it is refused as where it leads is, named by the path written.
                bool links = !OperatingSystem.IsWindows();
                if (links)
                {
                    File.CreateSymbolicLink(Path.Combine(inside, "secret-link.txt"), secret);
                    Directory.CreateSymbolicLink(Path.Combine(inside, "out"), outside);
                }
                foreach ((string statement, string refused) in new[]
                {
                    ($"SELECT content FROM read_text('{secret}')", Refusals.DuckDbFileOutside(secret).Shown),
                    ("SELECT * FROM read_csv('https://example.invalid/sales.csv')", Refusals.DuckDbFileOutside("https://example.invalid/sales.csv").Shown),
                    ($"COPY (SELECT 1 AS a) TO '{Path.Combine(outside, "copied.csv")}'", Refusals.DuckDbFileOutside(Path.Combine(outside, "copied.csv")).Shown),
                    ($"SET log_query_path = '{Path.Combine(outside, "log.txt")}'", "the configuration has been locked"),
                    ("LOAD httpfs", "Loading external extensions is disabled"),
                }.Concat(links ? [
                    ("SELECT content FROM read_text('secret-link.txt')", Refusals.DuckDbLinkOutside(Path.Join(inside, "secret-link.txt")).Shown),
                    ("COPY (SELECT 1 AS a) TO 'out/copied.csv'", Refusals.DuckDbLinkOutside(Path.Join(inside, "out/copied.csv")).Shown),
                ] : []))
                {
                    Run(window, statement);
                    Assert.True(duck.Results is [{ Error: { } error }] && error.Shown.Contains(refused, StringComparison.Ordinal),
                        $"DuckDB's console ran {statement}, which reaches outside the open folder: {(duck.Results is [{ Error: { } said }] ? said.Shown : "no failure")}");
                }
                Run(window, "SELECT 1 AS after_locked_settings");
                Assert.True(duck.Results is [{ Error: null }], $"A statement after the refused ones failed, as a query log set outside the folder would fail it: {duck.Said.English}");
                // A relative path is read in the open folder, never in Passenger's own working folder.
                Run(window, "SELECT sum(sold) AS sold FROM 'data/sales.csv'");
                Assert.True(duck.Results is [{ Error: null, Sets: [var sold] }] && sold.Cell(0, 0) == "15",
                    $"DuckDB's console read no data/sales.csv in the open folder by its relative path: {duck.Said.English}");
                if (!OperatingSystem.IsWindows())
                {
                    // An agent's read held open (on a pipe it waits for) opens the file as the person's console does, so the console still writes.
                    string held = Path.Combine(inside, "held.fifo");
                    Assert.True(MakeFifo(held, Convert.ToUInt32("600", 8)) == 0, $"No FIFO could be made at {held}: error {System.Runtime.InteropServices.Marshal.GetLastPInvokeError()}");
                    Task<object> reading = new Passenger.App.Mcp.PassengerTools(window).Database(connection: "stock.duckdb", sql: "SELECT length(content) AS held FROM read_text('held.fifo')");
                    Task<FileStream> opened = Waiting.Apart(() => new FileStream(held, FileMode.Open, FileAccess.Write));
                    Ui.WaitFor(() => opened.IsCompleted || reading.IsCompleted, "the agent's read to open the pipe it waits on");
                    if (!opened.IsCompleted)
                    {
                        // The read ended without opening the pipe: its writer is let go before saying why.
                        using (new FileStream(held, FileMode.Open, FileAccess.Read))
                        {
                            Ui.Await(opened, "the pipe's writing end let go").Dispose();
                        }
                        Assert.Fail($"The agent's read ended without opening the pipe in the folder: {reading.Exception?.InnerException?.Message ?? "it answered without reading it"}");
                    }
                    using (FileStream writer = Ui.Await(opened, "the pipe's writing end"))
                    {
                        Run(window, "INSERT INTO stock VALUES (4, 'pin', 1)");
                        Assert.True(duck.Results is [{ Error: null }], $"The person's DuckDB console, run while an agent read its file, could not write: {duck.Said.English}");
                        writer.Write("held"u8);
                    }
                    Assert.True(Ui.Await(reading, "the agent's read of the pipe") is Passenger.App.Mcp.DatabaseQueryResult[] and [{ Error: null, Sets: [{ Rows: [["4"]] }] }],
                        "The agent's read of the pipe in the folder, by its relative path, did not read what was written to it");
                    File.Delete(held);
                }

                // SQLite's console attaches, and vacuums into, a database inside the folder alone.
                string elsewhere = Path.Combine(outside, "elsewhere.db");
                using (SqliteConnection made = new($"Data Source={elsewhere};Pooling=False"))
                {
                    made.Open();
                    using SqliteCommand create = made.CreateCommand();
                    create.CommandText = "CREATE TABLE kept (secret TEXT); INSERT INTO kept VALUES ('outside')";
                    create.ExecuteNonQuery();
                }
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Shop"));
                if (window.Database.Sources.Single(s => s.Name == "Shop").Mark == DatabaseMark.Production)
                {
                    Assert.True(window.Perform(AppActions.DatabaseProduction), "Production Connection did not run to take the mark off");
                }
                Assert.Equal(DatabaseMark.None, window.Database.Sources.Single(s => s.Name == "Shop").Mark);
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is { Connection: { } id } && window.Database.Find(id)?.Name == "Shop", "Shop's console");
                SqlConsole shop = window.EditorArea.ActiveGroup.Console!.Console!;
                Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 0;
                foreach (string statement in new[] { $"ATTACH '{elsewhere}' AS elsewhere", $"ATTACH ('{outside}' || '{Path.DirectorySeparatorChar}elsewhere.db') AS elsewhere", $"VACUUM INTO '{Path.Combine(outside, "vacuumed.db")}'", $"PRAGMA temp_store_directory = '{outside}'" })
                {
                    Run(window, statement);
                    Assert.True(shop.Results is [{ Error: { } error }] && error.Shown == Refusals.SqliteReachOutside.Shown,
                        $"SQLite's console ran {statement}, which reaches outside the open folder: {(shop.Results is [{ Error: { } said }] ? said.Shown : "no failure")}");
                }
                Run(window, "SELECT load_extension('/nowhere/extension')");
                Assert.True(shop.Results is [{ Error: { } loaded }] && loaded.Shown.Contains("not authorized", StringComparison.Ordinal), $"SQLite's console loaded an extension: {shop.Said.English}");
                Assert.Equal(["elsewhere.db", "secret.txt"], Directory.GetFileSystemEntries(outside).Select(Path.GetFileName).Order(StringComparer.Ordinal));

                // Its own file vacuumed, which SQLite does through a database of no name, and a temporary one attached so.
                foreach (string statement in (string[])["VACUUM", "ATTACH '' AS scratch"])
                {
                    Run(window, statement);
                    Assert.True(shop.Results.All(result => result.Error is null), $"SQLite's console refused {statement}, which reaches nothing outside its own file: {shop.Said.English}");
                }

                // Inside the folder each console writes as its database allows; last, as a file written there has DB Deck read its connections again.
                Run(window, $"VACUUM INTO '{Path.Combine(inside, "vacuumed.db")}'");
                Assert.True(shop.Results is [{ Error: null }] && File.Exists(Path.Combine(inside, "vacuumed.db")), $"SQLite's console vacuumed into no file inside the open folder: {shop.Said.English}");
                window.EditorArea.Activate(window.EditorArea.Documents.Single(d => PathNames.Same(d.Path, duck.Path)));
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console == duck, "stock.duckdb's console again");
                Run(window, $"COPY (SELECT 1 AS a) TO '{Path.Combine(inside, "copied.csv")}'");
                Assert.True(duck.Results is [{ Error: null }] && File.Exists(Path.Combine(inside, "copied.csv")), $"DuckDB's console wrote no file inside the open folder: {duck.Said.English}");
            });
            Flow.Step("a server connection an agent's edit wrote is connected by an agent only once the person has connected it, the folder's others still read", () =>
            {
                // A port nothing listens on, so no server is reached whoever connects.
                System.Net.Sockets.TcpListener free = new(System.Net.IPAddress.Loopback, 0);
                free.Start();
                int port = ((System.Net.IPEndPoint)free.LocalEndpoint).Port;
                free.Stop();
                string server = $"Host=127.0.0.1;Port={port}";
                // The person's own server in the folder's settings, then the agent's edit beside it.
                string settings = File.ReadAllText(Path.Combine(folder, "appsettings.json"));
                TestFolders.Write(folder, "appsettings.json", settings.Replace("\"Shop\":", $"\"Kept\":\"{server};Database=kept;Username=app;Password=person-kept\",\n\"Shop\":", StringComparison.Ordinal));
                Passenger.App.Mcp.PassengerTools tools = new(window);
                // The agent's edit, in a call of its own, adds a server beside the person's connections.
                ExecutionContext.Run(ExecutionContext.Capture()!, _ =>
                {
                    Passenger.App.Mcp.AgentCall call = Passenger.App.Mcp.AgentCall.Begin(null, null, null, Passenger.App.Mcp.McpTools.CodeEdit, "Edit", "a test's agent", "the test", traced: false);
                    try
                    {
                        Ui.Await(tools.Edit("appsettings.json", "\"Shop\":\"Data Source=shop.db\",",
                            $"\"Shop\":\"Data Source=shop.db\",\n\"Agents\":\"{server};Database=agents;Username=app;Password=agent-chosen\","), "the agent's edit of appsettings.json");
                    }
                    finally
                    {
                        Ui.Await(call.DisposeAsync().AsTask().ContinueWith(_ => true, TaskScheduler.Default), "the agent's call to end");
                    }
                }, null);
                Ui.WaitFor(() => !window.Database.Busy, () => window.Database.Said.English);
                Assert.True(window.Perform(AppActions.DatabaseRefresh), $"Refresh Database Connections did not run: {window.Status}");
                Ui.WaitFor(() => !window.Database.Busy && window.Database.Sources.Any(s => s.Name == "Agents") && window.Database.Sources.Any(s => s.Name == "Kept"), () => window.Database.Said.English);
                DatabaseSource agents = window.Database.Sources.Single(s => s.Name == "Agents");
                string written = Refusals.AgentWroteConnection(agents.Named).English;
                // What the agent's read was answered: its failure's words, as the agent hears them.
                string Read(string connection)
                {
                    Task<object> reading = tools.Database(connection: connection, sql: "SELECT 1");
                    Ui.WaitFor(() => reading.IsCompleted, $"the agent's read of {connection}");
                    return reading.Exception?.InnerException?.Message ?? "it answered";
                }
                Assert.True(Read("Agents") is var refused && refused == written, $"An agent connected a server its own edit wrote, which the person never connected: {refused}");
                // The person's server in the same file stays theirs to the agent, which tries it, though nothing listens there.
                Assert.True(Read("Kept") is var kept && kept != Refusals.AgentWroteConnection("Kept").English && kept != "it answered",
                    $"The agent's edit of appsettings.json kept it from the person's own server there: {kept}");
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Id == agents.Id));
                Assert.True(window.Perform(AppActions.DatabaseConnect), $"Connect did not run: {window.Status}");
                Ui.WaitFor(() => !window.Database.Busy, () => window.Database.Said.English);
                Assert.True(Read("Agents") is var connected && connected != written && connected != "it answered",
                    $"Once the person connected Agents, the agent's read of it was still refused, or answered where nothing listens: {connected}");
            });
            Flow.Step("the folder's connections are found again as their files change, no Refresh asked, one written anew keeping its console and the transaction open there", () =>
            {
                string settingsFile = Path.Combine(folder, "appsettings.json");
                string Named() => string.Join(", ", window.Database.Sources.Select(s => $"{s.Name} ({s.Database})"));
                TestFolders.Write(folder, "appsettings.json", File.ReadAllText(settingsFile).Replace("\"Shop\":", "\"Added\":\"Data Source=added.db\",\n\"Shop\":", StringComparison.Ordinal));
                Ui.WaitFor(() => window.Database.Sources.Any(s => s.Name == "Added"), () => $"Added, written into appsettings.json, among DB Deck's connections with no Refresh asked: {Named()}");
                DatabaseSource added = window.Database.Sources.Single(s => s.Name == "Added");
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Id == added.Id));
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is { Connection: { } id } && id == added.Id, "Added's console");
                SqlConsole addedConsole = window.EditorArea.ActiveGroup.Console!.Console!;
                TestFolders.Write(folder, "appsettings.json", File.ReadAllText(settingsFile).Replace("added.db", "renamed.db", StringComparison.Ordinal));
                Ui.WaitFor(() => window.Database.Sources.Any(s => s.Name == "Added" && s.Database == "renamed.db"), () => $"Added written anew, found again: {Named()}");
                Assert.True(window.Database.Sources.Single(s => s.Name == "Added").Id == added.Id && addedConsole.Connection == added.Id,
                    "A connection written anew in its file was taken for another, its console left with none");

                // Shop's console holds a change in its transaction as Shop is written anew: the transaction stays the console's.
                DatabaseSource shop = window.Database.Sources.Single(s => s.Name == "Shop");
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Id == shop.Id));
                Assert.True(window.Perform(AppActions.DatabaseConnect), $"Connect did not run: {window.Status}");
                Ui.WaitFor(() => !window.Database.Busy && window.Database.IsConnected(shop), () => window.Database.Said.English);
                Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is { Connection: { } id } && id == shop.Id, "Shop's console");
                SqlConsole held = window.EditorArea.ActiveGroup.Console!.Console!;
                Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 1;
                string? note = Scalar(folder, "SELECT Note FROM Products WHERE Id=3");
                Run(window, "UPDATE Products SET Note='held anew' WHERE Id=3");
                Assert.True(held.InTransaction, held.Said.English);
                // Added goes in the same write, which says the files were read again.
                TestFolders.Write(folder, "appsettings.json", File.ReadAllText(settingsFile).Replace("\"Data Source=shop.db\"", "\"Data Source=shop.db;Cache=Shared\"", StringComparison.Ordinal)
                    .Replace("\"Added\":\"Data Source=renamed.db\",\n", string.Empty, StringComparison.Ordinal));
                Ui.WaitFor(() => window.Database.Sources.All(s => s.Name != "Added"), () => $"Added, taken out of appsettings.json, gone from DB Deck's connections: {Named()}");
                Assert.True(window.Database.Sources.Single(s => s.Name == "Shop") == shop && window.Database.IsConnected(shop) && held.Connection == shop.Id && held.InTransaction,
                    "Shop written anew in its file was taken in under its console's open transaction, whose next statement goes on where that began");
                Assert.True(window.Perform(AppActions.DatabaseRollback), "Rollback did not run");
                Ui.WaitFor(() => !held.InTransaction && !held.Running, () => held.Said.English);
                Ui.WaitFor(() => window.Database.Find(shop.Id) is { } anew && anew != shop && !window.Database.IsConnected(anew), () => $"Shop written anew, taken in once the transaction ended: {window.Database.Said.English}");
                Assert.Equal(note, Scalar(folder, "SELECT Note FROM Products WHERE Id=3"));
                Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 0;

                // XPO's XpoProvider names the engine and is left out of the string; a keyword its driver refuses still lists.
                string foundRows = "\"Legacy\":\"XpoProvider=MySql;Server=db.example.com;Database=legacy;User Id=app\",\n\"Reports\":\"Server=reports.example.com;Initial Catalog=sales;Retired=yes\",\n";
                TestFolders.Write(folder, "appsettings.json", File.ReadAllText(settingsFile).Replace("\"Shop\":", foundRows + "\"Shop\":", StringComparison.Ordinal));
                Ui.WaitFor(() => Explorer(window).Rows.Any(r => r.Title == "Legacy") && Explorer(window).Rows.Any(r => r.Title == "Reports"), () => $"Legacy and Reports listed: {Named()}");
                DatabaseSource legacy = window.Database.Sources.Single(s => s.Name == "Legacy");
                Assert.True(legacy is { Kind: DatabaseKind.MySql, Database: "legacy" }, $"XPO's MySQL string was found as {legacy.Kind}'s, its database {legacy.Database}");
                Assert.True(DatabaseKinds.Xpo("XpoProvider=MySql;Server=db.example.com;Database=legacy") is (DatabaseKind.MySql, var driver)
                    && !driver.Contains("XpoProvider", StringComparison.OrdinalIgnoreCase) && DatabaseKinds.Value(driver, "Database") == "legacy", "XpoProvider was left in the string a driver is given");
                Assert.Equal("sales", window.Database.Sources.Single(s => s.Name == "Reports").Database);
                TestFolders.Write(folder, "appsettings.json", File.ReadAllText(settingsFile).Replace(foundRows, string.Empty, StringComparison.Ordinal));
                Ui.WaitFor(() => window.Database.Sources.All(s => s.Name is not ("Legacy" or "Reports")), () => $"Legacy and Reports gone: {Named()}");
            });
            Flow.Step("a DuckDB connection marked read-only reads in DuckDB's read-only transaction, the person's other connection to its file writing beside it, "
                + "the folder's own connection to the file giving way to the settings naming it, and a DuckDB file they may not write opens read-only", () =>
            {
                // Two connections to the folder's DuckDB file, by settings of their own, and a DuckDB file no one may write.
                string settingsFile = Path.Combine(folder, "appsettings.json");
                TestFolders.Write(folder, "appsettings.json", File.ReadAllText(settingsFile).Replace("\"Shop\":",
                    "\"Stock\":\"Data Source=stock.duckdb;threads=2\",\n\"Stocking\":\"Data Source=stock.duckdb\",\n\"Shop\":", StringComparison.Ordinal));
                string frozen = Path.Combine(folder, "frozen.duckdb");
                using (DuckDB.NET.Data.DuckDBConnection made = new($"Data Source={frozen}"))
                {
                    made.Open();
                    using DuckDB.NET.Data.DuckDBCommand create = made.CreateCommand();
                    create.CommandText = "CREATE TABLE kept (id INTEGER); INSERT INTO kept VALUES (1);";
                    create.ExecuteNonQuery();
                }
                Writable(frozen, false);
                try
                {
                    Ui.WaitFor(() => window.Database.Sources.Any(s => s.Name == "Stock") && window.Database.Sources.Any(s => s.Name == "Stocking")
                        && window.Database.Sources.Any(s => s.Name == "frozen.duckdb") && window.Database.Sources.All(s => s.Name != "stock.duckdb"),
                        () => $"Stock, Stocking and frozen.duckdb among DB Deck's connections, the folder's stock.duckdb no more: {string.Join(", ", window.Database.Sources.Select(s => s.Name))}");
                    foreach (string name in (string[])["Stock", "frozen.duckdb"])
                    {
                        Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == name));
                        Assert.True(window.Perform(AppActions.DatabaseReadOnly), $"Read-Only Connection did not run on {name}");
                    }
                    // Stock's console in manual commit holds its connection to the file open.
                    DatabaseSource stock = window.Database.Sources.Single(s => s.Name == "Stock");
                    Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Id == stock.Id));
                    Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                    Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is { Connection: { } id } && id == stock.Id, "Stock's console");
                    SqlConsole reading = window.EditorArea.ActiveGroup.Console!.Console!;
                    Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 1;
                    Run(window, "SELECT count(*) AS counted FROM stock");
                    Assert.True(reading.Results is [{ Error: null, Sets: [_] }], reading.Said.English);
                    long before = long.Parse(reading.Results[0].Sets[0].Cell(0, 0), System.Globalization.CultureInfo.InvariantCulture);

                    DatabaseSource own = window.Database.Sources.Single(s => s.Name == "Stocking");
                    Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Id == own.Id));
                    Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                    Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is { Connection: { } id } && id == own.Id, "Stocking's console");
                    SqlConsole writing = window.EditorArea.ActiveGroup.Console!.Console!;
                    Run(window, "INSERT INTO stock VALUES (9, 'clip', 2)");
                    Assert.True(writing.Results is [{ Error: null }], $"Stocking's console could not write while a read-only connection to its file held it open: {writing.Said.English}");

                    // The read-only console reads what was written since, and refuses a change.
                    Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Source.Id == stock.Id));
                    Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
                    Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console == reading, "Stock's console again");
                    Run(window, "SELECT count(*) AS counted FROM stock");
                    Assert.True(reading.Results is [{ Error: null, Sets: [var after] }] && after.Cell(0, 0) == (before + 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                        $"Stock's read-only console read no row written since its last run: {reading.Said.English}");
                    Run(window, "DELETE FROM stock WHERE id = 9");
                    Assert.Equal(Refusals.ReadOnlyConnection("Stock").Shown, reading.Said.English);
                    Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 0;

                    Open(window, "frozen.duckdb");
                    Assert.True(window.Database.IsConnected(window.Database.Sources.Single(s => s.Name == "frozen.duckdb")),
                        $"A DuckDB file marked read-only that no one may write did not open: {window.Database.Said.English}");
                }
                finally
                {
                    Writable(frozen, true);
                }

                static void Writable(string file, bool writable)
                {
                    if (OperatingSystem.IsWindows())
                    {
                        File.SetAttributes(file, writable ? FileAttributes.Normal : FileAttributes.ReadOnly);
                    }
                    else
                    {
                        File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.GroupRead | UnixFileMode.OtherRead | (writable ? UnixFileMode.UserWrite : UnixFileMode.None));
                    }
                }
            });
            Flow.Step("a console asked for opens in a tab behind where the person went to another as its file was made, which keeps what they choose, and in front where they stayed", () =>
            {
                SqlConsole front = ConsoleOn(window, "Stocking");
                OpenDocument stays = window.EditorArea.Active!;
                Assert.NotSame(front, ConsoleOn(window, "Stock"));
                Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "Stocking"));
                OpenDocument[] before = [.. window.EditorArea.Documents];
                Assert.True(window.Perform(AppActions.DatabaseNewConsole), "New Query Console did not run");
                // Its file is made off the window's thread, so this comes first, as a person's own click may.
                window.EditorArea.Activate(stays);
                Ui.WaitFor(() => window.EditorArea.Documents.Any(d => !before.Contains(d)), "the new console's tab");
                SqlConsole late = window.Database.ConsoleOf(window.EditorArea.Documents.Single(d => !before.Contains(d)).Path)!;
                Assert.Same(stays, window.EditorArea.Active);
                Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 1;
                Assert.True(front.Manual && !late.Manual, "Manual commit chosen for the console in front went to the one that came late");
                Tab<ComboBox>(window, "ConsoleCommit").SelectedIndex = 0;
                Assert.True(window.Perform(AppActions.DatabaseNewConsole), "New Query Console did not run");
                Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console is { } asked && asked != front && asked != late, "a new console in front of the tab it was asked for from");
            });
            Flow.Step("a folder not trusted lists its database file greyed, its tip saying why, opened from the Explorer chosen and refused so, until the folder is trusted", () =>
            {
                string untrusted = PathNames.Canonical(TestFolders.Create("database-untrusted-"));
                string weather = Path.Combine(untrusted, "weather.db");
                using (SqliteConnection made = new($"Data Source={weather};Pooling=False"))
                {
                    made.Open();
                    using SqliteCommand create = made.CreateCommand();
                    create.CommandText = "CREATE TABLE forecast (day TEXT PRIMARY KEY, high REAL);";
                    create.ExecuteNonQuery();
                }
                using IDisposable asked = WorkspaceTrust.Ask(untrusted);
                MainWindow held = Open(untrusted, TestFolders.Create("database-untrusted-settings-"));
                try
                {
                    Ui.WaitFor(() => held.AskingTrust is { IsVisible: true }, "the trust question");
                    Ui.ClickButton(held.AskingTrust!, WindowWords.OpenWithoutTrusting.English);
                    held.ShowToolWindow(ToolWindowIds.Database);
                    Ui.WaitFor(() => held.Database.Discovered && !held.Database.Busy && held.Database.Sources.Any(s => s.Name == "weather.db"),
                        () => $"weather.db among DB Deck's connections in a folder not trusted: {held.Database.Said}");
                    DatabaseNode row = held.DatabaseExplorer.Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == "weather.db");
                    ListBox tree = held.DatabaseExplorer.GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "DatabaseTree");
                    Ui.Settle();
                    Control shown = Ui.Row(tree, row);
                    Assert.True(shown.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "weather.db").Classes.Contains(StyleClasses.Muted)
                        && shown.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => ToolTip.GetTip(c) is not null) is { } tipped
                        && Ui.WordsOf(tipped, ToolTip.TipProperty) == Refusals.Untrusted.English,
                        "weather.db's row in a folder not trusted is not greyed, its tip saying why");

                    // Opened from the Explorer, its row is chosen and its opening refused, saying why.
                    held.ExplorerView.Reveal(weather);
                    Ui.Settle();
                    Ui.DoubleClick(Ui.Row(held.ExplorerView, held.ExplorerView.Tree.Rows.First(r => r.Path is { } path && PathNames.Same(path, weather))));
                    Ui.WaitFor(() => held.DatabaseExplorer.Chosen == row && held.Status == Refusals.Untrusted.Shown,
                        () => $"weather.db chosen in DB Deck, its opening refused as the folder is not trusted ({held.Status})");
                    Assert.False(row.IsExpanded || held.Database.IsConnected(row.Source), "weather.db opened in a folder not trusted");
                    Assert.DoesNotContain(held.EditorArea.Documents, d => PathNames.Same(d.Path, weather));

                    // Nor does its settings' Test Connection open it.
                    Assert.True(held.Perform(AppActions.DatabaseConnectionEdit), "Edit Database Connection did not run");
                    Ui.WaitFor(() => held.OwnedWindows.OfType<DatabaseConnectionDialog>().Any(d => d.IsVisible), "weather.db's settings");
                    DatabaseConnectionDialog settings = held.OwnedWindows.OfType<DatabaseConnectionDialog>().Single(d => d.IsVisible);
                    Ui.Click(Field<Button>(settings, "DatabaseConnectionTest"));
                    Finished(settings);
                    Assert.Equal(Refusals.Untrusted.English, Said(settings, "DatabaseConnectionError"));
                    Ui.ClickButton(settings, "Cancel");

                    // Trusted, its row is no longer greyed and opens.
                    Ui.ClickButton(held, held.Actions[AppActions.TrustFolder]!.Title.English);
                    Ui.WaitFor(() => row.Waits is null, "weather.db's row no longer greyed once the folder is trusted");
                    Open(held, "weather.db");
                    Assert.Contains(held.DatabaseExplorer.Rows, r => r.Title == "Tables");
                }
                finally
                {
                    held.Close();
                }
            });
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>A window on the folder keeping its state in <paramref name="settings"/>, seen, as a person's is, so what would
    /// lose a table's changes or a transaction asks.</summary>
    private static MainWindow Open(string folder, string settings)
    {
        MainWindow window = new() { Width = 1200, Height = 800, StateFolder = settings, StartsLanguageServer = false, Unseen = false };
        window.Show();
        window.KeepLayout();
        window.OpenFolder(folder);
        Ui.Settle();
        return window;
    }

    [AvaloniaFact]
    public void A_server_asking_for_a_file_is_refused_beside_its_statement_and_its_rows_are_read()
    {
        string folder = TestFolders.Create("database-netezza-file");
        string kept = Path.Combine(folder, "kept.txt");
        // The catalog a console's completion reads holds nothing here.
        StandInNetezza server = new((client, statement) => statement.StartsWith("SELECT city", StringComparison.Ordinal) ? client.WriteRowsAsync("CITY", "Oslo", "Lima")
            : statement.StartsWith("CREATE", StringComparison.Ordinal) ? client.ReadFileAsync(kept) : Task.CompletedTask);
        TestFolders.Write(folder, "kept.txt", "a made-up line no server is sent");
        TestFolders.Write(folder, "Shop.csproj", TestProjects.Console().With("  <ItemGroup>\n    <PackageReference Include=\"JustyBase.NetezzaDriver\" Version=\"1.14.2\" />\n  </ItemGroup>\n"));
        TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
        TestFolders.Write(folder, "appsettings.json", $$$"""{"ConnectionStrings":{"Warehouse":"{{{server.ConnectionString}}}"}}""");
        MainWindow window = Open(folder, TestFolders.Create("database-netezza-file-settings-"));
        try
        {
            window.ShowToolWindow(ToolWindowIds.Database);
            Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy && window.Database.Sources.Any(s => s is { Name: "Warehouse", Kind: DatabaseKind.Netezza }), () => window.Database.Said.English);
            SqlConsole console = ConsoleOn(window, "Warehouse");
            Run(window, "SELECT city FROM orders");
            Assert.True(console.Results is [{ Error: null, Sets: [{ RowCount: 2 } rows] }] && rows.Cell(1, 0) == "Lima", $"A Netezza statement's rows were not read: {console.Said.English}");
            Run(window, "CREATE EXTERNAL TABLE 'orders.txt' AS SELECT city FROM orders");
            Assert.True(console.Results is [{ Error: { } error }] && error.English == ServerAskedFileException.Said(DatabaseKind.Netezza).English,
                $"A server's asking for a file reads {console.Results.LastOrDefault()?.Error?.English ?? "as no failure"} beside its statement");
            byte[] sent = Ui.Await(server.SentBackAsync(), "the stand-in's client to leave");
            Assert.True(sent.Length == 0, $"The server was sent {sent.Length} bytes once it asked for a file");
        }
        finally
        {
            window.Close();
            Ui.Await(server.DisposeAsync().AsTask().ContinueWith(_ => true, TaskScheduler.Default), "the stand-in's end");
        }
    }

    private static DatabaseExplorer Explorer(MainWindow window) => window.DatabaseExplorer;

    [System.Runtime.InteropServices.LibraryImport("libc", EntryPoint = "mkfifo", SetLastError = true, StringMarshalling = System.Runtime.InteropServices.StringMarshalling.Utf8)]
    private static partial int MakeFifo(string path, uint mode);

    /// <summary>The item headed <paramref name="header"/> of the explorer's chosen row's menu as it shows while open: whether
    /// it runs, why not, whether it is ticked and the key beside it.</summary>
    internal static (bool Enabled, string? Why, bool Ticked, Key? Key) RowMenuItem(MainWindow window, string header)
    {
        ListBox tree = Explorer(window).GetVisualDescendants().OfType<ListBox>().Single(l => l.Name == "DatabaseTree");
        ContextMenu menu = tree.ContextMenu ?? throw new Xunit.Sdk.XunitException($"The chosen row {Explorer(window).Chosen?.Title} has no menu");
        tree.RaiseEvent(new ContextRequestedEventArgs());
        Ui.Settle();
        try
        {
            MenuItem item = menu.Items.OfType<MenuItem>().SingleOrDefault(i => i.Header as string == header)
                ?? throw new Xunit.Sdk.XunitException($"The menu of {Explorer(window).Chosen?.Title} has no {header}: [{string.Join(", ", menu.Items.OfType<MenuItem>().Select(i => i.Header))}]");
            return (item.IsEnabled, item.IsEnabled ? null : ToolTip.GetTip(item) as string, item.IsChecked, item.InputGesture?.Key);
        }
        finally
        {
            menu.Close();
            Ui.Settle();
        }
    }

    private static DatabaseTableTab? Data(MainWindow window) => window.EditorArea.Active?.DatabaseTable;

    private static T Tab<T>(MainWindow window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    /// <summary>The rows directly under the row titled <paramref name="title"/>.</summary>
    private static IEnumerable<DatabaseNode> Under(MainWindow window, string title) =>
        Explorer(window).Rows.Single(r => r.Title == title).Children ?? [];

    /// <summary>Opens the first closed row titled <paramref name="title"/> as the person does, waiting for what it reads.</summary>
    internal static void Open(MainWindow window, string title)
    {
        DatabaseNode node = Explorer(window).Rows.First(r => r.Title == title && r.Expands && !r.IsExpanded);
        Explorer(window).Choose(node);
        Ui.Await(Explorer(window).ToggleAsync(node), $"{title} to open");
        Assert.True(node.IsExpanded, $"{title} did not open: {window.Database.Said}");
    }

    /// <summary>Filters the table's rows by the words given, as Enter in the filter's box does, on a bar narrow enough to
    /// have let go of its Apply.</summary>
    private static void Filter(MainWindow window, string words)
    {
        TextBox value = Tab<TextBox>(window, "DatabaseFilterValue");
        value.Text = words;
        value.Focus();
        Ui.Press(window, "ENTER");
    }

    /// <summary>Writes a cell as the person does: chosen, opened for writing, its text and Enter.</summary>
    internal static void Write(MainWindow window, CellGrid grid, (int Row, int Column) cell, string text)
    {
        grid.Choose(cell, cell);
        Assert.True(grid.BeginWriting(), $"The cell {cell} could not be written");
        grid.Writing!.Text = text;
        Ui.Press(window, "ENTER");
    }

    /// <summary>The console's text replaced by what is typed, a line at a time with Enter between, the caret after it.</summary>
    internal static void Replace(MainWindow window, string statement)
    {
        CodeEditor editor = window.EditorArea.CodeEditor;
        editor.Select(new TextRange(0, editor.Document.Snapshot.Length));
        string[] lines = statement.Split('\n');
        for (int i = 0; i < lines.Length; i++)
        {
            if (i > 0)
            {
                Ui.Press(window, "ENTER");
            }
            window.KeyTextInput(lines[i]);
        }
        Ui.Press(window, "ESCAPE");
        Assert.Equal(statement, editor.Document.Snapshot.ToString());
    }

    /// <summary>Runs one statement in the console shown, waiting for what it came to unless it is left running.</summary>
    internal static void Run(MainWindow window, string statement, bool settle = true)
    {
        Replace(window, statement);
        SqlConsole sql = window.EditorArea.ActiveGroup.Console!.Console!;
        Assert.True(window.Perform(AppActions.DatabaseRun), "Run Statement did not run");
        if (settle)
        {
            Ui.WaitFor(() => !sql.Running, () => sql.Said.English);
        }
    }

    /// <summary>The console of the connection of that name, opened from its row in the explorer.</summary>
    internal static SqlConsole ConsoleOn(MainWindow window, string connection)
    {
        Explorer(window).Choose(Explorer(window).Rows.Single(r => r.Kind == DatabaseNodeKind.Connection && r.Title == connection));
        Assert.True(window.Perform(AppActions.DatabaseConsole), "Open Query Console did not run");
        Guid id = window.Database.Sources.Single(s => s.Name == connection).Id;
        Ui.WaitFor(() => window.EditorArea.ActiveGroup.Console?.Console?.Connection == id, $"{connection}'s console");
        return window.EditorArea.ActiveGroup.Console!.Console!;
    }

    /// <summary>With a table's tab brought to the front after a file's, no words name the path made up for it: the window's
    /// words and tips, Structure's among them, and what each greyed action says name the tab by its title or not at all.
    /// Problems' File tab keeps the file it listed until that is closed, the status bar counts no file's problems, and
    /// Recent Files lists the file, which is not the one shown.</summary>
    private static void NamesNoMadeUpFile(MainWindow window, string folder)
    {
        DockHost dock = window.DockHost;
        string[] before = [.. dock.Windows.Where(w => w.IsShown).Select(w => w.Id)];
        OpenDocument table = window.EditorArea.Active!;
        Assert.True(table.DatabaseTable is not null, $"{table.Title} is no table's tab");
        dock.Show(ToolWindowIds.Problems);
        dock.Show(ToolWindowIds.Structure);
        string file = Path.Combine(folder, "Listed.txt");
        File.WriteAllText(file, "listed\n");
        window.OpenFile(file);
        Ui.Settle();
        string? listed = Ui.ProblemsFileTab(window);
        window.EditorArea.Activate(table);
        Ui.Settle();

        ActionContext context = window.Actions.Context();
        string madeUp = Path.GetFileName(table.Path);
        string[] said = [.. window.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible)
            .SelectMany(c => (string?[])[(c as TextBlock)?.Text, ToolTip.GetTip(c) as string, AutomationProperties.GetName(c)]).OfType<string>(),
            .. window.Actions.All.Select(a => window.Actions.WhyNot(a.Id, context)?.Shown).OfType<string>()];
        string[] named = [.. said.Where(words => words.Contains(madeUp, StringComparison.Ordinal)).Distinct()];
        Assert.True(named.Length == 0, $"{table.Title}'s tab shown is named by the path made up for it: {string.Join("; ", named)}");
        Assert.Equal(listed, Ui.ProblemsFileTab(window));
        Assert.False(window.FindControl<Button>("FileProblemsButton")!.IsVisible, "The status bar counts a file's problems with a table's tab shown");
        Passenger.App.Navigation.SymbolPopup recent = window.ShowRecentFiles();
        Ui.WaitFor(() => recent.Rows.FirstOrDefault()?.Name == Path.GetFileName(file),
            () => $"the file shown before the table first among Recent Files ({string.Join(", ", recent.Rows.Select(r => r.Name))})");
        Ui.Press(window, "ESCAPE");

        window.EditorArea.Close(window.EditorArea.Documents.Single(d => PathNames.Same(d.Path, file)));
        Ui.Settle();
        Assert.NotEqual(listed, Ui.ProblemsFileTab(window));
        File.Delete(file);
        foreach (ToolWindow opened in dock.Windows.Where(w => w.IsShown && !before.Contains(w.Id)).ToList())
        {
            dock.Hide(opened.Id);
        }
        foreach (string id in before)
        {
            dock.Show(id);
        }
        Ui.Settle();
    }

    /// <summary>What each work of the window's tells it came to from now on, in turn.</summary>
    private static List<string> Told(MainWindow window)
    {
        List<string> told = [];
        window.Actions.Work.Told += (_, outcome) => told.Add(outcome.Said.Shown);
        return told;
    }

    private static T Dialog<T>(MainWindow window) where T : Window
    {
        Ui.WaitFor(() => window.OwnedWindows.OfType<T>().Any(d => d.IsVisible), () => window.Status ?? string.Empty);
        Ui.Settle();
        return window.OwnedWindows.OfType<T>().Single(d => d.IsVisible);
    }

    /// <summary>Export pressed while the export it starts is held, which the test pumps through itself.</summary>
    private static void ExportUnsettled(DatabaseExportDialog dialog) =>
        Ui.Click(dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Export"), settle: false);

    private static T Field<T>(Window dialog, string name) where T : Control => dialog.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static ConfirmDialog Confirm(MainWindow window)
    {
        Ui.WaitFor(() => window.OwnedWindows.OfType<ConfirmDialog>().Any(d => d.IsVisible), () => window.Database.Said.English);
        return window.OwnedWindows.OfType<ConfirmDialog>().Single(d => d.IsVisible);
    }

    private static ChoiceDialog Question(MainWindow window)
    {
        Ui.WaitFor(() => window.OwnedWindows.OfType<ChoiceDialog>().Any(d => d.IsVisible), () => window.Database.Said.English);
        return window.OwnedWindows.OfType<ChoiceDialog>().Single(d => d.IsVisible);
    }

    /// <summary>A slice of DuckDB's carried library packed as its release file is for this system: zipped for Windows, else
    /// in a gzipped tar; the carried copy is already loaded in this process, so the test checks download and unpacking
    /// without compressing tens of megabytes.</summary>
    private static byte[] Packed(string library)
    {
        int length = (int)Math.Min(new FileInfo(library).Length, 64 * 1024);
        Assert.True(length > 0, $"DuckDB's carried library {library} was empty");
        byte[] slice = new byte[length];
        using (FileStream source = File.OpenRead(library))
        {
            source.ReadExactly(slice);
        }
        using MemoryStream packed = new();
        if (OperatingSystem.IsWindows())
        {
            using (ZipArchive zip = new(packed, ZipArchiveMode.Create, leaveOpen: true))
            {
                ZipArchiveEntry entry = zip.CreateEntry(DuckDbNative.Library, CompressionLevel.Fastest);
                using Stream content = entry.Open();
                content.Write(slice);
            }
            return packed.ToArray();
        }
        using (GZipStream zipped = new(packed, CompressionLevel.Fastest, leaveOpen: true))
        using (System.Formats.Tar.TarWriter tar = new(zipped))
        using (MemoryStream data = new(slice))
        {
            System.Formats.Tar.PaxTarEntry entry = new(System.Formats.Tar.TarEntryType.RegularFile, DuckDbNative.Library) { DataStream = data };
            tar.WriteEntry(entry);
        }
        return packed.ToArray();
    }

    private static void Sql(string folder, string sql)
    {
        using SqliteConnection connection = new($"Data Source={Path.Combine(folder, "shop.db")};Pooling=False");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static long Count(string folder, string table) => (long)Value(folder, $"SELECT COUNT(*) FROM {table}")!;

    private static object? Value(string folder, string sql)
    {
        using SqliteConnection connection = new($"Data Source={Path.Combine(folder, "shop.db")};Pooling=False");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar() is { } value and not DBNull ? value : null;
    }

    private static string? Scalar(string folder, string sql)
    {
        using SqliteConnection connection = new($"Data Source={Path.Combine(folder, "shop.db")};Pooling=False");
        connection.Open();
        using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar() as string;
    }
}
