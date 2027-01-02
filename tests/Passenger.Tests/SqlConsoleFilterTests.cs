using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Microsoft.Data.Sqlite;
using Passenger.App;
using Passenger.App.Database;
using Passenger.App.Tables;
using Passenger.App.ToolWindows;
using Passenger.TestTables;

namespace Passenger.Tests;

/// <summary>Filter Rows over a console's results: the rows searched off the window's thread once typing pauses, a search never
/// over a newer one, and a letter costing the window the same however wide the result.</summary>
public sealed class SqlConsoleFilterTests
{
    /// <summary>A view of 500 rows and so many columns, numbers and texts, each text naming its row and column.</summary>
    private static string Wide(int columns) => $"CREATE VIEW wide{columns} AS WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 500) SELECT "
        + string.Join(", ", Enumerable.Range(0, columns).Select(c => c % 3 == 0 ? $"i * {c + 1} AS c{c}" : $"'value ' || i || '-{c}' AS c{c}")) + " FROM n; ";

    [AvaloniaFact]
    public void Filter_Rows_searches_as_typing_pauses_and_no_late_search_comes_over_what_is_shown_since()
    {
        string folder = TestFolders.Create("console-filter");
        TestFolders.Write(folder, "Shop.csproj", TestProjects.Console());
        TestFolders.Write(folder, "Program.cs", "System.Console.WriteLine(1);");
        TestFolders.Write(folder, "appsettings.json", """{"ConnectionStrings":{"Shop":"Data Source=shop.db"}}""");
        using (SqliteConnection made = new($"Data Source={Path.Combine(folder, "shop.db")};Pooling=False"))
        {
            made.Open();
            using SqliteCommand command = made.CreateCommand();
            command.CommandText = Wide(60) + Wide(300);
            command.ExecuteNonQuery();
        }
        MainWindow window = new() { Width = 1400, Height = 880, StateFolder = TestFolders.Create("console-filter-state"), StartsLanguageServer = false };
        window.Show();
        window.OpenFolder(folder);
        Ui.Settle();
        try
        {
            window.ShowToolWindow(ToolWindowIds.Database);
            Ui.WaitFor(() => window.Database.Discovered && !window.Database.Busy, () => window.Database.Said.English);
            SqlConsole console = DatabaseTests.ConsoleOn(window, "Shop");
            SqlConsoleView view = window.EditorArea.ActiveGroup.Console!;
            CellGrid grid = view.Grid;
            TextBox filter = window.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "ConsoleFilter");

            Flow.Step("the rows holding what is typed are shown once typing pauses, Enter shows them at once, clearing shows every row at once, and the columns stand as wide throughout", () =>
            {
                Ran("SELECT * FROM wide60");
                double[] wide = Widths();
                filter.Focus();
                Type("VALUE 77-");
                Ui.WaitFor(() => grid.Table?.RowCount == 1, () => $"the one row of value 77, where {grid.Table?.RowCount} show");
                Assert.Equal(wide, Widths());
                using (view.HoldTyping())
                {
                    Cleared();
                    Assert.Equal(500, grid.Table?.RowCount);
                    Assert.Equal(wide, Widths());
                    Type("value 78-");
                    Assert.Equal(500, grid.Table?.RowCount);
                    Ui.Press(window, "ENTER");
                    Ui.WaitFor(() => grid.Table?.RowCount == 1 && grid.Table.Cell(0, 1).StartsWith("value 78-", StringComparison.Ordinal), "the row of value 78, no pause waited for");
                }
                Cleared();
            });

            Flow.Step("a search that comes late is dropped, where more was typed, the words were cleared, another result is shown or the statement ran again", () =>
            {
                Ran("SELECT * FROM wide60; SELECT * FROM wide300");
                DatabaseRows second = console.Results[1].Sets[0];
                filter.Focus();
                Late(() =>
                {
                    // "value 17-" then, which one row holds.
                    Type("7-");
                    Ui.Press(window, "ENTER");
                    Ui.WaitFor(() => grid.Table?.RowCount == 1, "the newer search's row");
                }, () => Assert.True(grid.Table?.RowCount == 1, $"The older search came over the newer: {grid.Table?.RowCount} rows"));
                Late(Cleared, () => Assert.Equal(500, grid.Table?.RowCount));
                Late(() => Ui.Click(Tab("ConsoleResult2")), () =>
                {
                    Assert.Same(second, ((DatabaseRows)grid.Table!.Unsorted).NarrowedFrom);
                    Assert.Equal(111, grid.Table.RowCount);
                });
                Late(() => Ran("SELECT 1 AS only"), () => Assert.Equal((0, 1), (grid.Table!.RowCount, grid.Table.ColumnCount)));
                filter.Focus();
                Cleared();
            });

            Flow.Step("a letter, and the rows it brings, cost the window's thread as much over 300 columns as over 60", () =>
            {
                (long narrowLetter, long narrowRows) = Costs(60);
                (long wideLetter, long wideRows) = Costs(300);
                Assert.True(wideLetter < 2 * narrowLetter + 100_000, $"A letter allocated {wideLetter:N0} bytes on the window's thread over 300 columns, {narrowLetter:N0} over 60");
                Assert.True(wideRows < 2 * narrowRows + 100_000, $"The rows found allocated {wideRows:N0} bytes on the window's thread over 300 columns, {narrowRows:N0} over 60");
            });

            void Ran(string sql)
            {
                window.EditorArea.CodeEditor.Focus();
                DatabaseTests.Replace(window, sql);
                Assert.True(window.Perform(AppActions.DatabaseRunFile), "Run SQL File did not run");
                Ui.WaitFor(() => !console.Running && console.Results.Count == sql.Split(';').Length && console.Results.All(r => r.Error is null), () => console.Said.English);
            }

            void Type(string text)
            {
                filter.Focus();
                foreach (char letter in text)
                {
                    window.KeyTextInput(letter.ToString());
                }
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            }

            void Cleared()
            {
                filter.Text = string.Empty;
                Ui.Settle();
            }

            Control Tab(string name) => window.GetVisualDescendants().OfType<Control>().Single(c => c.Name == name);

            // Where the first columns' titles end, which their widths set.
            double[] Widths() => [.. Enumerable.Range(0, 20).Select(c => grid.SortArrow(c).X)];

            // Holds back the search of "value 1", which finds 111 rows, until what is done meanwhile stands.
            void Late(Action meanwhile, Action check)
            {
                Cleared();
                TaskCompletionSource late = new(TaskCreationOptions.RunContinuationsAsynchronously);
                view.HoldSearch(late.Task);
                Type("value 1");
                Ui.Press(window, "ENTER", settle: false);
                Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                meanwhile();
                late.SetResult();
                Ui.Settle();
                check();
            }

            (long Letter, long Rows) Costs(int columns)
            {
                Ran($"SELECT * FROM wide{columns}");
                DatabaseRows set = console.Results[0].Sets[0];
                DatabaseRows found = set.Holding("value", TestContext.Current.CancellationToken);
                filter.Focus();
                using IDisposable held = view.HoldTyping();
                return (Least(() =>
                {
                    window.KeyTextInput("v");
                    Avalonia.Threading.Dispatcher.UIThread.RunJobs();
                }, Cleared), Least(() => grid.Table = found, () => grid.Table = set));
            }
        }
        finally
        {
            window.Close();
        }

        static long Least(Action work, Action back)
        {
            long least = long.MaxValue;
            for (int time = 0; time < 3; time++)
            {
                long before = GC.GetAllocatedBytesForCurrentThread();
                work();
                least = Math.Min(least, GC.GetAllocatedBytesForCurrentThread() - before);
                back();
            }
            return least;
        }
    }
}
