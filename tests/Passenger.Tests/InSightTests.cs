using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Containers;
using Passenger.App.Explorer;
using Passenger.App.Tables;
using Passenger.Editor;
using Passenger.TestTables;
using Passenger.Text;

namespace Passenger.Tests;

/// <summary>What a person works at stays in sight as its view's room shrinks, a tool window opening under it or the window
/// made smaller: the caret's line in the editor, the chosen row in a tree and in a table
/// (<see cref="HeldInSight"/>).</summary>
public sealed class InSightTests : IDisposable
{
    private readonly string folder = TestFolders.Create("in-sight-");

    public InSightTests()
    {
        for (int file = 1; file <= 40; file++)
        {
            File.WriteAllText(Path.Combine(folder, $"bench{file:00}.txt"), string.Concat(Enumerable.Range(1, 90).Select(line =>
                $"{line} {string.Join(' ', Enumerable.Repeat("water the two benches slowly", 5))}\n")));
        }
    }

    public void Dispose() => TestFolders.Delete(folder);

    [AvaloniaFact]
    public void The_carets_line_and_the_chosen_row_stay_in_sight_as_the_room_shrinks()
    {
        Flow.Step("a row in sight is followed only as far as it needs, and one out of sight is left", () => Cases.Each(
        [
            // The view, the row's top (10 high), the room before and now, and where the view then stands.
            ("at the foot", 0.0, 80.0, 100.0, 60.0, 30.0),
            ("above the new foot", 0, 20, 100, 60, 0),
            ("out of sight before", 0, 120, 100, 60, 0),
            ("scrolled past", 50, 20, 100, 60, 50),
            ("less room than a row", 0, 80, 100, 5, 80),
            ("more room", 30, 80, 60, 100, 30),
        ], row =>
        {
            (_, double at, double top, double was, double now, double stands) = row;
            double stood = HeldInSight.Sees(at, top, 10, was) ? HeldInSight.Follow(at, top, 10, now) : at;
            Assert.True(stood == stands, $"The view stands at {stood}, not {stands}");
        }, row => row.Item1));

        MainWindow window = Ui.OpenFolder(folder, width: 1100, height: 720, languageServer: false, autosaves: false,
            engine: new ContainerEngine(cli: Path.Combine(folder, "no-docker")));
        try
        {
            window.OpenFile(Path.Combine(folder, "bench20.txt"));
            window.DockHost.Show(ToolWindowIds.Explorer);
            window.ExplorerView.Reveal(Passenger.Core.PathNames.Canonical(Path.Combine(folder, "bench20.txt")));
            Ui.Settle();
            CodeEditor editor = window.EditorArea.CodeEditor;
            TreeList tree = window.ExplorerView.GetVisualDescendants().OfType<TreeList>().Single(t => t.Name == "Rows");
            ScrollViewer rows = tree.GetVisualDescendants().OfType<ScrollViewer>().First();

            Flow.Step("a tool window opened under them leaves the caret's line and the open file's row in sight", () =>
            {
                CaretAtFoot(editor);
                double before = editor.ScrollOffset.Y;
                window.DockHost.Show(ToolWindowIds.Build);
                Ui.Settle();
                Check("Build opened under them");
                Assert.True(editor.ScrollOffset.Y > before, "The caret stood where the smaller editor shows it anyway, so nothing was checked");
                window.DockHost.Hide(ToolWindowIds.Build);
                Ui.Settle();
            });

            Flow.Step("a window made smaller by hand leaves them in sight, and made large again moves neither view", () =>
            {
                CaretAtFoot(editor);
                window.Height = 420;
                Ui.Settle();
                Check("the window was made smaller");
                double at = editor.ScrollOffset.Y;
                window.Height = 720;
                Ui.Settle();
                Assert.True(Math.Abs(editor.ScrollOffset.Y - at) < 1, $"The window as large again, the editor stands at {editor.ScrollOffset.Y:0.#}, where it stood at {at:0.#}");
            });

            Flow.Step("a tool window opened beside a wrapped text, whose lines take more rows then, leaves the caret's line in sight", () =>
            {
                editor.SoftWrap = true;
                Ui.Settle();
                CaretAtFoot(editor);
                (double wide, double stood) = (editor.Bounds.Width, CaretsLine());
                window.DockHost.Show(ToolWindowIds.Database);
                Ui.Settle();
                Assert.True(editor.Bounds.Width < wide && CaretsLine() > Math.Max(stood, editor.Bounds.Height),
                    $"The text {editor.Bounds.Width:0.#} wide, where it was {wide:0.#}, has the caret's line at {CaretsLine():0.#} of its rows, where it was at {stood:0.#}: in sight anyway, so nothing was checked");
                Check("DB Deck opened beside the wrapped text");
            });

            // How far down the text's rows the caret's line stands.
            double CaretsLine() => editor.HeightOf(editor.Document.Snapshot.GetLineFromOffset(editor.Selections.Primary.Caret));

            void Check(string once)
            {
                double line = CaretsLine() - editor.ScrollOffset.Y;
                double foot = editor.Bounds.Height - editor.GetVisualChildren().OfType<ScrollBar>().Where(b => b is { IsVisible: true, Orientation: Avalonia.Layout.Orientation.Horizontal }).Sum(b => b.Bounds.Height);
                Assert.True(line > -1 && line + editor.LineHeight < foot + 1, $"Once {once}, the caret's line stands at {line:0.#} in an editor {foot:0.#} high: out of sight");
                Control? chosen = tree.ContainerFromIndex(tree.SelectedIndex);
                double top = chosen?.TranslatePoint(default, rows)?.Y ?? double.NaN;
                Assert.True((tree.SelectedItem as ExplorerNode)?.Name == "bench20.txt" && top > -1 && top + chosen!.Bounds.Height < rows.Bounds.Height + 1,
                    $"Once {once}, the row of {(tree.SelectedItem as ExplorerNode)?.Name ?? "nothing"} chosen in the Explorer stands at {top:0.#} in a list {rows.Bounds.Height:0.#} high: out of sight");
            }
        }
        finally
        {
            window.Close();
            Ui.Settle();
        }

        Flow.Step("rows come or gone above a tree's view leave it on the rows it shows, a view at the top staying there", () =>
        {
            // As a solution's projects are read again: rows taken out and put in as one change each.
            TreeRows<Row> rows = [];
            rows.InsertRange(0, Enumerable.Range(0, 60).Select(at => new Row(at)));
            TreeList tree = new() { ItemsSource = rows };
            Window own = new() { Width = 300, Height = 200, Content = tree };
            own.Show();
            Ui.Settle();
            tree.SelectedIndex = 30;
            Ui.Settle();
            double stood = PlaceOf(30);
            foreach ((string change, Action make) in ((string, Action)[])[("four rows gone", () => rows.RemoveRange(7, 4)), ("two rows come", () => rows.InsertRange(7, [new Row(100), new Row(101)])),
                ("both at once", () => { rows.RemoveRange(2, 3); rows.InsertRange(2, [new Row(102)]); }), ("rows come below", () => rows.InsertRange(rows.Count, [new Row(103)]))])
            {
                make();
                Ui.Settle();
                Assert.True(Math.Abs(PlaceOf(30) - stood) < 1, $"With {change} the row chosen stands at {PlaceOf(30):0.#}, where it stood at {stood:0.#}: the view shows other rows");
            }
            // None chosen, which a list scrolls to as its place among the rows changes.
            tree.SelectedIndex = -1;
            tree.Scroll!.Offset = default;
            Ui.Settle();
            rows.InsertRange(0, [new Row(104)]);
            Ui.Settle();
            Assert.True(tree.Scroll.Offset.Y == 0, $"A row come first in a tree at its top left it scrolled to {tree.Scroll.Offset.Y:0.#}, the row out of sight");
            own.Close();
            Ui.Settle();

            double PlaceOf(int number) => rows.FirstOrDefault(r => r.Number == number) is { } row && tree.ContainerFromItem(row) is { } shown
                ? shown.TranslatePoint(default, tree)!.Value.Y : double.NaN;
        });

        Flow.Step("a table's chosen row stays in sight as the table's room shrinks", () =>
        {
            TableColumn<int>[] columns = [new(ContainerWords.StatsContainer, day => $"day {day}")];
            ColumnTitles titles = ColumnTitles.Of("*", [columns[0].Title]);
            CellGrid grid = CellGrid.Under(titles);
            grid.Table = new ListedTable<int>(columns, [.. Enumerable.Range(1, 60)]);
            Window own = new() { Width = 400, Height = 400, Content = new DockPanel { Children = { titles, grid } } };
            own.Show();
            Ui.Settle();
            grid.Choose((12, 0), (12, 0));
            Assert.True(grid.WordsAt(12, 0) is { } before && before.Bottom <= grid.Bounds.Height && before.Bottom > 220, "The row chosen was out of sight before the table shrank, so nothing was checked");
            own.Height = 220;
            Ui.Settle();
            Rect? after = grid.WordsAt(12, 0);
            Assert.True(after is { } box && box.Top >= -1 && box.Bottom <= grid.Bounds.Height + 1, $"The table's chosen row stands at {after} in a table {grid.Bounds.Height:0.#} high: out of sight");
            own.Close();
            Ui.Settle();
        });
    }

    /// <summary>A tree's row of its number alone.</summary>
    private sealed class Row(int number) : ITreeRow
    {
        public int Number => number;

        public int Depth => 0;

        public bool Expands => false;

        public bool IsExpanded => false;

        public override string ToString() => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"row {number}");
    }

    /// <summary>Puts the caret on a line near the editor's foot, the view at the text's start.</summary>
    private static void CaretAtFoot(CodeEditor editor)
    {
        editor.ScrollTo(default);
        editor.GoTo(new TextPosition((int)editor.LineAtHeight(editor.Bounds.Height - (editor.LineHeight * 3)), 0));
        editor.ScrollTo(default);
        Ui.Settle();
    }
}
