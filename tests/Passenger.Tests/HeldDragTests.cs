using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.VisualTree;
using Passenger.App;
using Passenger.App.Database;
using Passenger.App.Docking;
using Passenger.App.Editors;
using Passenger.App.Explorer;
using Passenger.App.LiveTree;
using Passenger.App.Tables;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.Tests;

/// <summary>Escape pressed while something is dragged ends the drag there (<see cref="HeldDrag"/>): what was carried is where
/// it was, nothing is lit up, and letting go of the button moves nothing and is no click.</summary>
public sealed class HeldDragTests : IDisposable
{
    private readonly string folder = TestFolders.Create("held-drag-");

    public HeldDragTests()
    {
        TestFolders.Write(folder, "One.cs", "class One\n{\n}\n");
        TestFolders.Write(folder, "Two.cs", "class Two\n{\n}\n");
        TestFolders.Write(folder, Path.Combine("Inner", "Three.cs"), "class Three\n{\n}\n");
    }

    public void Dispose() => TestFolders.Delete(folder);

    [AvaloniaFact]
    public void Escape_ends_a_drag_and_letting_go_moves_nothing()
    {
        MainWindow window = Ui.OpenFolder(folder, width: 1400, height: 900, languageServer: false);
        try
        {
            window.OpenFile(Path.Combine(folder, "One.cs"), null);
            window.OpenFile(Path.Combine(folder, "Two.cs"), null);
            window.DockHost.Show(ToolWindowIds.Explorer);
            Ui.Settle();
            DockHost dock = window.DockHost;
            EditorGroup group = window.EditorArea.ActiveGroup;
            Flow.Step("an editor's tab dragged over the other half stays in its group, and the next drag moves it", () =>
            {
                Point tab = Ui.Centre(Tab(group, "Two.cs"), window);
                Point half = Ui.Centre(group.Editor, window) + new Vector((group.Editor.Bounds.Width / 2) - 20, 0);
                Escaped(window, tab, half);
                Assert.True(window.EditorArea.Groups.Count == 1, "The tab split the editor off once let go, though Escape had ended its drag");
                Ui.Drag(window, tab, half);
                Assert.Equal(2, window.EditorArea.Groups.Count);
            });
            Flow.Step("a tab dragged along its strip shows the line it would go in at, by its name beside the pointer, and goes there", () =>
            {
                // Both in one group again, One.cs first.
                window.EditorArea.Unsplit(window.EditorArea.ActiveGroup, all: true);
                window.OpenFile(Path.Combine(folder, "Inner", "Three.cs"), null);
                Ui.Settle();
                group = Assert.Single(window.EditorArea.Groups);
                string[] order = [.. group.Tabs.Select(t => t.Document.Name)];
                Control last = Tab(group, order[^1]);
                Rect first = new(Tab(group, order[0]).TranslatePoint(default, window)!.Value, Tab(group, order[0]).Bounds.Size);
                Point to = new(first.X + 6, first.Center.Y);
                Ui.DragHeld(window, Ui.Centre(last, window), to, () =>
                {
                    Border line = window.GetVisualDescendants().OfType<DropOverlay>().Single(o => o.IsVisible).GetVisualDescendants().OfType<Border>().First(b => b.Bounds.Width > 0);
                    double x = line.TranslatePoint(new Point(line.Bounds.Width / 2, 0), window)!.Value.X;
                    double strip = group.TabStrip.TranslatePoint(default, window)!.Value.X;
                    Assert.True(line.Bounds.Width < 10 && Math.Abs(x - first.X) < 6 && line.TranslatePoint(default, window)!.Value.X >= strip && Carried(window, to) == order[^1],
                        $"A tab carried before the first at {first.X:0} lights {line.Bounds.Width:0} px at {x:0}, by the name '{Carried(window, to)}'");
                    Color accent = Assert.IsAssignableFrom<ISolidColorBrush>(Tokens.Find(line, TokenKeys.Accent)).Color;
                    Assert.True(Ui.Pixels(window, [new Point(x - 1, first.Center.Y), new Point(x, first.Center.Y)]).Contains(accent), $"The line at {x:0} where the tab would go in is not drawn");
                    Assert.True(last.Opacity < 1, "The tab dragged stays as it was where it stood");
                });
                Ui.Settle();
                Assert.Equal([order[^1], .. order[..^1]], group.Tabs.Select(t => t.Document.Name));
                Assert.True(Carried(window, to) is null && last.Opacity == 1, "The tab's name stays beside the pointer once it was let go");
            });
            Flow.Step("a tab dragged off the editors says it would open in a new window, and Escape has none opened", () =>
            {
                string name = group.Tabs[0].Document.Name;
                Point off = Ui.Centre(window.ExplorerView, window);
                int windows = window.OwnedWindows.Count;
                Ui.DragHeld(window, Ui.Centre(Tab(group, name), window), off, () =>
                {
                    Assert.Equal(DockingWords.DropIn(name, DockingWords.NewWindow).Shown, Carried(window, off));
                    Ui.Press(window, "ESCAPE", settle: false);
                    Assert.Null(Carried(window, off));
                });
                Ui.Settle();
                Assert.True(window.OwnedWindows.Count == windows && group.Tabs[0].Document.Name == name, "Escape left the tab to open in a window of its own");
            });
            Flow.Step("a tab dragged to a group's side says which half it takes, as a tool window says its place", () =>
            {
                string name = group.Tabs[0].Document.Name;
                Point side = Ui.Centre(group.Editor, window) + new Vector((group.Editor.Bounds.Width / 2) - 20, 0);
                Ui.DragHeld(window, Ui.Centre(Tab(group, name), window), side, () =>
                {
                    Assert.True(Lit(window), "No half of the group is lit");
                    Assert.Equal(DockingWords.DropIn(name, DockingWords.RightHalf).Shown, Carried(window, side));
                    Ui.Press(window, "ESCAPE", settle: false);
                });
                Ui.Settle();
                Assert.Single(window.EditorArea.Groups);
            });
            Flow.Step("a tool window dragged by its header stays on its side", () =>
            {
                ToolAnchor stood = dock[ToolWindowIds.Explorer].Anchor;
                TextBlock header = window.DockHost.GetVisualDescendants().OfType<TextBlock>()
                    .First(t => t.Classes.Contains(StyleClasses.ToolTitle) && t.Text == dock[ToolWindowIds.Explorer].Title.Shown && t.IsEffectivelyVisible);
                Point right = new(window.Bounds.Width - 60, 200);
                Ui.DragHeld(window, Ui.Centre(header, window), right, () =>
                {
                    Assert.Equal(DockingWords.DropIn(dock[ToolWindowIds.Explorer].Title, ToolWindow.Name(ToolAnchor.RightTop)).Shown, Carried(window, right));
                    Ui.Press(window, "ESCAPE", settle: false);
                });
                Ui.Settle();
                Assert.True(dock[ToolWindowIds.Explorer].Anchor == stood && dock[ToolWindowIds.Explorer].IsShown, $"The Explorer went to {dock[ToolWindowIds.Explorer].Anchor}");
            });
            Flow.Step("a stripe's button carried off and back over itself is no click once Escape ended the drag", () =>
            {
                ToggleButton button = window.DockHost.GetVisualDescendants().OfType<ToggleButton>().First(b => Equals(b.Tag, ToolWindowIds.Explorer));
                Point at = Ui.Centre(button, window);
                Ui.DragHeld(window, at + new Vector(0, DragGesture.Threshold + 2), at, () => Ui.Press(window, "ESCAPE", settle: false));
                Ui.Settle();
                Assert.True(dock[ToolWindowIds.Explorer].IsShown, "Letting go over the button hid the Explorer, as a click does");
            });
            Flow.Step("a file dragged onto a folder in the Explorer stays where it is", () =>
            {
                Point Row(string name) => Ui.Centre(window.ExplorerView.GetVisualDescendants().OfType<ListBoxItem>()
                    .First(i => i.DataContext is ExplorerNode node && node.Path is { } path && Path.GetFileName(path) == name), window);
                Escaped(window, Row("One.cs"), Row("Inner"));
                Assert.True(File.Exists(Path.Combine(folder, "One.cs")) && !File.Exists(Path.Combine(folder, "Inner", "One.cs")), "The file was moved into the folder");
            });
        }
        finally
        {
            window.Close();
        }
    }

    /// <summary>What a drag changes as it goes is put back: a column's width, a diagram's box and its picture's place, a
    /// slider's value.</summary>
    [AvaloniaFact]
    public void Escape_puts_back_what_a_drag_changed_as_it_went()
    {
        Flow.Step("a table's column", () =>
        {
            CellGrid grid = new() { Table = new DatabaseRows(["Name", "Bench"], [["Fern", 1], ["Moss", 2]]) };
            Window window = Shown(grid);
            double was = grid.SortArrow(1).X;
            Point edge = In(window, grid, grid.SortArrow(1).Center + new Vector(14, 0));
            Ui.DragHeld(window, edge, edge + new Vector(80, 0), () =>
            {
                Assert.True(grid.SortArrow(1).X > was + 40, "The edge dragged widened no column, so nothing was checked");
                Ui.Press(window, "ESCAPE", settle: false);
            });
            Assert.Equal(was, grid.SortArrow(1).X, 1);
            window.Close();
        });
        Flow.Step("a diagram's box, and the diagram itself", () =>
        {
            TableShape plants = new("plants", [new ColumnShape("id", "int", false)], ["id"], [], []);
            DiagramCanvas canvas = new(new SchemaShape(DatabaseKind.Sqlite, "main", [plants], []), new Dictionary<string, (double X, double Y)>());
            int moved = 0;
            canvas.Moved += (_, _) => moved++;
            Window window = Shown(canvas);
            Ui.Settle();
            DiagramBox box = Assert.Single(canvas.Panel.Boxes);
            Point on = In(window, canvas, default(Point) + canvas.Offset + new Vector(box.X + 20, box.Y + 10));
            Ui.DragHeld(window, on, on + new Vector(90, 60), () =>
            {
                Assert.NotEmpty(canvas.Places);
                Ui.Press(window, "ESCAPE", settle: false);
            });
            Ui.Settle();
            Assert.True(canvas.Places.Count == 0 && moved == 0 && canvas.Panel.Boxes[0].X == box.X, $"The box stands at {canvas.Panel.Boxes[0].X:0}, not at {box.X:0}, told as moved {moved} times");
            Vector offset = canvas.Offset;
            Point ground = In(window, canvas, new Point(canvas.Bounds.Width - 30, canvas.Bounds.Height - 30));
            Ui.DragHeld(window, ground, ground - new Vector(90, 60), () => Ui.Press(window, "ESCAPE", settle: false));
            Assert.Equal(offset, canvas.Offset);
            window.Close();
        });
        Flow.Step("a slider", () =>
        {
            ValueSlider slider = new() { Width = 300 };
            slider.Show(0.25);
            List<double> told = [];
            slider.Committed += (_, value) => told.Add(value);
            Window window = Shown(slider);
            Point at = Ui.Centre(slider, window);
            Ui.DragHeld(window, at, at + new Vector(80, 0), () => Ui.Press(window, "ESCAPE", settle: false));
            Assert.Equal(0.25, slider.Value);
            Assert.Equal([0.25], told);
            window.Close();
        });
    }

    /// <summary>A dialog with something dragged in it takes Escape for the drag, and closes on the next.</summary>
    [AvaloniaFact]
    public void Escape_ends_the_drag_in_a_dialog_before_it_closes_it()
    {
        CellGrid grid = new() { Table = new DatabaseRows(["Name", "Bench"], [["Fern", 1]]) };
        Window window = Shown(new DockPanel { Children = { new Button { IsCancel = true, Content = "x", [DockPanel.DockProperty] = Dock.Bottom }, grid } });
        int cancelled = 0;
        window.GetVisualDescendants().OfType<Button>().First(b => b.IsCancel).Click += (_, _) => cancelled++;
        Point edge = In(window, grid, grid.SortArrow(1).Center + new Vector(14, 0));
        Ui.DragHeld(window, edge, edge + new Vector(80, 0), () => Ui.Press(window, "ESCAPE", settle: false));
        Assert.Equal(0, cancelled);
        Ui.Press(window, "ESCAPE");
        Assert.Equal(1, cancelled);
        window.Close();
    }

    /// <summary>A drag whose hand presses Escape over the place, then lets go: nothing is lit up from the key on.</summary>
    private static void Escaped(MainWindow window, Point from, Point to)
    {
        Ui.DragHeld(window, from, to, () =>
        {
            Assert.True(Lit(window), $"A drag from {from} to {to} lit no place up, so nothing was checked");
            Ui.Press(window, "ESCAPE", settle: false);
            Assert.False(Lit(window), "The place it would have landed stays lit up after Escape");
        });
        Ui.Settle();
    }

    /// <summary>What a drag carries, by the name beside a point the pointer is at; null where none stands there.</summary>
    private static string? Carried(MainWindow window, Point at) => window.GetVisualDescendants().OfType<OverlayPopupHost>().SelectMany(p => p.GetVisualDescendants()).OfType<TextBlock>()
        .FirstOrDefault(t => t.IsEffectivelyVisible && t.TranslatePoint(default, window) is { } stands && new Rect(stands, t.Bounds.Size).Inflate(40).Contains(at))?.Text;

    private static bool Lit(MainWindow window) => window.GetVisualDescendants().OfType<DropOverlay>().Any(o => o.IsVisible);

    private static Control Tab(EditorGroup group, string name) =>
        group.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == name && t.Classes.Contains(StyleClasses.TabName)).FindAncestorOfType<Border>()!;

    private static Point In(Window window, Control control, Point at) => control.TranslatePoint(at, window)!.Value;

    private static Window Shown(Control content)
    {
        Window window = new() { Width = 700, Height = 400, Content = content };
        window.Show();
        Ui.Settle();
        return window;
    }
}
