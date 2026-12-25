using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.App.ToolWindows;
using Passenger.App.Workspace;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App.Database;

/// <summary>A schema's tables and their foreign keys drawn as a diagram among the editors (<see cref="DiagramLayout"/>): a
/// box a table, its name over its columns, the primary key's marked, and a line a foreign key. It zooms and pans, its
/// boxes move where the person drags them, kept for the schema, a table opens from its box, and it is read again on asking.</summary>
public sealed class SchemaDiagramTab : IDatabaseTab
{
    private readonly DatabaseSource connection;
    private readonly Func<Task<SchemaShape?>> read;
    private readonly Action<TableShape> open;
    private readonly Func<IReadOnlyDictionary<string, (double X, double Y)>> places;
    private readonly Action<IReadOnlyDictionary<string, (double X, double Y)>> keep;
    private readonly Action<string> request;

    /// <param name="read">Reads the schema again, null where it failed or was stopped.</param>
    /// <param name="open">Opens a table's rows.</param>
    /// <param name="places">The places the person left its boxes at, kept for the schema.</param>
    /// <param name="keep">Keeps where the person left its boxes.</param>
    /// <param name="request">Asks for one of the window's actions, as its bar's buttons do.</param>
    public SchemaDiagramTab(DatabaseSource connection, string database, SchemaShape schema, Func<Task<SchemaShape?>> read, Action<TableShape> open,
        Func<IReadOnlyDictionary<string, (double X, double Y)>> places, Action<IReadOnlyDictionary<string, (double X, double Y)>> keep, Action<string> request)
    {
        this.request = request;
        this.connection = connection;
        this.read = read;
        this.open = open;
        this.places = places;
        this.keep = keep;
        Database = database;
        Schema = schema;
        Document = OpenDocument.OfDatabase(this, connection.Folder, "diagram");
    }

    public OpenDocument Document { get; }
    public Guid Connection => connection.Id;
    public string Database { get; }
    public SchemaShape Schema { get; private set; }

    /// <summary>Its view, once made.</summary>
    public DiagramCanvas? Shown { get; private set; }

    public Words Title => DatabaseWords.DiagramTitle(Containers.ContainerSecrets.InSaid(Schema.Schema.Length > 0 ? Schema.Schema : Database), Containers.ContainerSecrets.InSaid(connection.Named));

    public Words ShownAs => DatabaseWords.ShownAsDiagram;

    public bool Matches(DatabaseSource source, string database, string schema) => source.Id == connection.Id && Database == database && Schema.Schema == schema;

    public Control Make()
    {
        DiagramCanvas canvas = new(Schema, places()) { Name = "DatabaseDiagram" };
        Shown = canvas;
        canvas.Opened += (_, table) => open(table);
        canvas.Moved += (_, _) => keep(canvas.Places);
        DockPanel view = new();
        ToolFlow bar = new() { Margin = new Thickness(Gaps.Normal, Gaps.Hair), Spacing = Gaps.Hair };
        bar.Children.AddRange([
            ToolFlow.Spring(),
            .. ZoomBar.Parts(canvas),
            Named(ToolButtons.Of(AppActions.DatabaseDiagramReadAgain, IconKeys.Rerun, ActionTitles.DatabaseDiagramReadAgain, request), "DatabaseDiagramReadAgain"),
            Named(ToolButtons.Of(AppActions.DatabaseDiagramLayOut, IconKeys.Rollback, ActionTitles.DatabaseDiagramLayOut, request), "DatabaseDiagramLayOut"),
            ToolButtons.Of(AppActions.DatabaseDiagramMermaid, IconKeys.Copy, ActionTitles.DatabaseDiagramMermaid, request),
        ]);
        view.Children.Add(ToolBars.Top(bar));
        view.Children.Add(canvas);
        return view;

        static Button Named(Button button, string name)
        {
            button.Name = name;
            return button;
        }
    }

    /// <summary>Lays the boxes out as they first were, forgetting where the person left them.</summary>
    public void LayOutAgain()
    {
        if (Shown is { } canvas)
        {
            canvas.LayOutAgain();
            keep(canvas.Places);
        }
    }

    /// <summary>Reads the schema again and draws what it holds now, its boxes where the person left them.</summary>
    public async Task ReadAgainAsync()
    {
        if (await read() is { } shape)
        {
            Schema = shape;
            Shown?.Show(shape);
            Document.TitleChanged();
        }
    }

    public void Dispose()
    {
    }
}

/// <summary>A schema's diagram shown at a zoom and a place, a graph's picture as every graph is (<see cref="GraphPicture{TNode}"/>:
/// it pans and zooms, the arrow keys choose the nearest table that way, a table's tip says what it holds, and its lines run
/// the one router), drawn once in its own units (<see cref="DiagramPanel"/>): a click chooses a table, whose lines are drawn
/// over the rest; a drag on its box moves it, and a double click or Enter opens its rows.</summary>
public sealed class DiagramCanvas : GraphPicture<string>
{
    private readonly DiagramPanel panel;
    private (string Table, double X, double Y)? moving;

    /// <summary>Where the person had left the box picked up; null for one that stands where the layout put it.</summary>
    private (double X, double Y)? left;

    public DiagramCanvas(SchemaShape schema, IReadOnlyDictionary<string, (double X, double Y)> places)
    {
        View.Offset = new(Gaps.Wide, Gaps.Wide);
        panel = new DiagramPanel(schema, places);
        Layer.Children.Add(panel);
    }

    /// <summary>A table to open, double clicked or chosen as Enter was pressed.</summary>
    public event EventHandler<TableShape>? Opened;

    /// <summary>A box was moved where the person left it.</summary>
    public event EventHandler? Moved;

    public Vector Offset => View.Offset;
    public DiagramPanel Panel => panel;
    public IReadOnlyDictionary<string, (double X, double Y)> Places => panel.Moved;

    /// <summary>Draws the schema read again, its boxes where the person left them.</summary>
    public void Show(SchemaShape schema) => panel.Show(schema);

    /// <summary>Lays the boxes out as they first were, forgetting where the person left them.</summary>
    public void LayOutAgain() => panel.LayOutAgain();

    /// <summary>A point of the control in the diagram's own units.</summary>
    public Point ToDiagram(Point at) => View.ToContent(at);

    protected override IEnumerable<(string Node, Rect Box)> Placed => panel.Boxes.Select(box => (box.Table.Name, new Rect(box.X, box.Y, box.Width, box.Height)));

    protected override Rect Drawn => panel.Content;

    protected override Words NameOf(string node) => Words.Verbatim(node);

    protected override Words? TipOf(string node) => panel.Boxes.FirstOrDefault(b => b.Table.Name == node) is { Table: { } table }
        ? DatabaseWords.DiagramTableTip(table.Name, table.Columns.Count, table.ForeignKeys.Count, panel.Lines.Count(l => l.To == table.Name)) : null;

    public override string? Mermaid() => panel.Boxes.Count == 0 ? null : DiagramLayout.MermaidOf(panel.Schema);

    protected override void OnChosen() => panel.Chosen = Chosen;

    protected override void Open(string node)
    {
        if (panel.Boxes.FirstOrDefault(b => b.Table.Name == node) is { } box)
        {
            Opened?.Invoke(this, box.Table);
        }
    }

    /// <summary>A table pressed is chosen and picked up, so a drag moves its box.</summary>
    protected override void Pressed(string node, Point at)
    {
        Chosen = node;
        left = panel.Moved.TryGetValue(node, out (double X, double Y) place) ? place : null;
        moving = panel.Boxes.FirstOrDefault(b => b.Table.Name == node) is { } box ? (box.Table.Name, box.X, box.Y) : null;
    }

    protected override bool Dragged(string node, Vector moved)
    {
        if (moving is not { } box)
        {
            return false;
        }
        panel.MoveTo(box.Table, box.X + (moved.X / View.Zoom), box.Y + (moved.Y / View.Zoom));
        return true;
    }

    protected override void Abandoned(string node)
    {
        panel.PutBack(node, left);
        moving = null;
    }

    protected override void Released(string node, Point at, bool wasDragged)
    {
        if (wasDragged && moving is not null)
        {
            Moved?.Invoke(this, EventArgs.Empty);
        }
        moving = null;
    }
}

/// <summary>A schema's diagram in its own units: its tables' boxes, framed and filled, measured as they are drawn and placed
/// by <see cref="DiagramLayout"/> (a box the person moved where they left it), and its foreign keys' lines drawn beneath
/// them, a dot at the referring end, the chosen table's in the accent's colour over the rest.</summary>
public sealed class DiagramPanel : Panel
{
    private readonly Dictionary<string, Control> boxes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, (double X, double Y)> moved;
    private readonly DiagramLines lines;
    private SchemaShape schema;
    private string? chosen;

    public DiagramPanel(SchemaShape schema, IReadOnlyDictionary<string, (double X, double Y)> places)
    {
        this.schema = schema;
        moved = new Dictionary<string, (double X, double Y)>(places, StringComparer.Ordinal);
        lines = new DiagramLines(this);
        Children.Add(lines);
        Show(schema);
    }

    public IReadOnlyList<DiagramBox> Boxes { get; private set; } = [];
    public IReadOnlyList<DiagramLine> Lines { get; private set; } = [];

    /// <summary>The schema it draws.</summary>
    public SchemaShape Schema => schema;

    /// <summary>Where the person left the boxes they moved, by table.</summary>
    public IReadOnlyDictionary<string, (double X, double Y)> Moved => moved;

    /// <summary>What the boxes cover, in the diagram's units.</summary>
    public Rect Content => Boxes.Count == 0 ? default
        : new Rect(new Point(Boxes.Min(b => b.X), Boxes.Min(b => b.Y)), new Point(Boxes.Max(b => b.X + b.Width), Boxes.Max(b => b.Y + b.Height)));

    public string? Chosen
    {
        get => chosen;
        set
        {
            chosen = value;
            lines.InvalidateVisual();
        }
    }

    /// <summary>Draws a schema's tables, those it no longer holds gone and its new ones laid out.</summary>
    public void Show(SchemaShape shape)
    {
        schema = shape;
        foreach (Control box in boxes.Values)
        {
            Children.Remove(box);
        }
        boxes.Clear();
        foreach (TableShape table in shape.Tables)
        {
            Control box = Box(table);
            boxes[table.Name] = box;
            Children.Add(box);
        }
        InvalidateMeasure();
    }

    public void MoveTo(string table, double x, double y)
    {
        moved[table] = (x, y);
        InvalidateMeasure();
    }

    /// <summary>A box back where the person had left it, or where the layout puts it (null).</summary>
    public void PutBack(string table, (double X, double Y)? left)
    {
        if (left is { } place)
        {
            moved[table] = place;
        }
        else
        {
            moved.Remove(table);
        }
        InvalidateMeasure();
    }

    public void LayOutAgain()
    {
        moved.Clear();
        InvalidateMeasure();
    }

    /// <summary>The box at a point of the diagram, the one drawn last where boxes overlap.</summary>
    public DiagramBox? BoxAt(Point at) => Boxes.LastOrDefault(b => b.Contains(at.X, at.Y));

    protected override Size MeasureOverride(Size availableSize)
    {
        lines.Measure(Size.Infinity);
        foreach (Control box in boxes.Values)
        {
            box.Measure(Size.Infinity);
        }
        (Boxes, Lines) = DiagramLayout.Place(schema, table => boxes[table.Name].DesiredSize.Width, moved);
        lines.InvalidateVisual();
        return Boxes.Count == 0 ? default : new Size(Math.Max(0, Boxes.Max(b => b.X + b.Width)) + DiagramLayout.Across, Math.Max(0, Boxes.Max(b => b.Y + b.Height)) + DiagramLayout.Down);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        lines.Arrange(new Rect(finalSize));
        foreach (DiagramBox box in Boxes)
        {
            boxes[box.Table.Name].Arrange(new Rect(box.X, box.Y, box.Width, box.Height));
        }
        return finalSize;
    }

    /// <summary>The foreign keys' lines, beneath the boxes as the panel's first child, each along its lanes through the gaps
    /// between the tables (<see cref="DiagramLayout"/>), out of the referring column's row to the referenced key's, drawn as
    /// every graph's edge is (<see cref="GraphEdges.Draw"/>), its head at the table referred to; the chosen table's in the
    /// accent's colour over the rest.</summary>
    private sealed class DiagramLines : Control
    {
        private readonly DiagramPanel owner;

        public DiagramLines(DiagramPanel owner)
        {
            this.owner = owner;
            Tokens.Follow(this, InvalidateVisual);
        }

        public override void Render(DrawingContext context)
        {
            IBrush muted = Tokens.Brush(this, TokenKeys.TextMuted);
            IBrush accent = Tokens.Brush(this, TokenKeys.Accent);
            foreach (DiagramLine line in owner.Lines.Where(l => !Of(l)))
            {
                Draw(context, line, muted, 1);
            }
            foreach (DiagramLine line in owner.Lines.Where(Of))
            {
                Draw(context, line, accent, 2);
            }
        }

        private bool Of(DiagramLine line) => owner.chosen is { } table && (line.From == table || line.To == table);

        private static void Draw(DrawingContext context, DiagramLine line, IBrush brush, double thickness)
        {
            if (line.Points.Count < 2)
            {
                return;
            }
            EdgeWay way = new([.. line.Points.Select(point => new Point(point.X, point.Y))], Curved: false);
            GraphEdges.Draw(context, new Pen(brush, thickness), way);
            GraphEdges.Filled(context, brush, way.Before, way.End);
        }
    }

    /// <summary>A table's box: its name over a row a column, each its name and type, the primary key's marked by a key.</summary>
    private static Control Box(TableShape table)
    {
        StackPanel rows = new();
        rows.Children.Add(Row(RowIcon.Glyph(IconKeys.DatabaseTable), new TextBlock { Text = table.Name, Classes = { StyleClasses.Strong } }, null));
        foreach (ColumnShape column in table.Columns)
        {
            RowIcon? key = table.PrimaryKey.Contains(column.Name) ? RowIcon.Glyph(IconKeys.DatabaseKey) : null;
            rows.Children.Add(Row(key, new TextBlock { Text = column.Name }, MutedText.Of(column.Nullable ? Words.Verbatim(column.Type) : DatabaseWords.ColumnNotNull(column.Type))));
        }
        return new Border { Classes = { StyleClasses.Framed }, Child = rows };
    }

    private static Grid Row(RowIcon? icon, TextBlock name, TextBlock? type)
    {
        Grid row = new() { Height = DiagramLayout.RowHeight, ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*"), Margin = new Thickness(Gaps.Normal, 0) };
        // A row with no mark keeps its place, so every name starts in one column.
        RowIcon mark = icon ?? new RowIcon { Width = RowIcon.GlyphSize, Height = RowIcon.GlyphSize };
        mark.Margin = new Thickness(0, 0, Gaps.Small, 0);
        mark.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(mark);
        name.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(name, 1);
        row.Children.Add(name);
        if (type is not null)
        {
            type.VerticalAlignment = VerticalAlignment.Center;
            type.Margin = new Thickness(Gaps.Wide, 0, 0, 0);
            type.HorizontalAlignment = HorizontalAlignment.Right;
            Grid.SetColumn(type, 2);
            row.Children.Add(type);
        }
        return row;
    }
}
