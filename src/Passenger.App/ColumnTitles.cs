using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A table's column titles over its rule, one look in every table: muted words a row high
/// (<see cref="ListRow.Height"/>) over the separator's rule, docked at the table's top, each over its column where the
/// column's words start, a number's at its column's right, what a column holds in its title's tip (<see cref="Tips"/>).
/// Its rows take the same columns through <see cref="Row"/>, a number in a <see cref="Number"/> cell, or
/// <see cref="Ruled"/> where they are edited in place; a table whose rows take the widths it lays has each column of a
/// fixed width at least as wide as its title in every language (<see cref="Fitting"/>); a table wider than its place
/// scrolls sideways past its first column (<see cref="Across(ListBox, double)"/>). UiRulesTests fails titles and ruled rows built by hand.</summary>
public sealed class ColumnTitles : Border
{
    /// <summary>Where a tree list's rows start inside it, so titles over a list stand over its columns.</summary>
    public const double OverList = ListRow.TextStart;

    /// <summary>How far in from a table's sides a grid's rows' words start and end (<see cref="HoldRowRoom"/>), as a list's do.</summary>
    public const double RowWordsInset = OverList + Gaps.Normal;

    private string columns;
    private readonly FrozenCells grid;
    private readonly TextBlock[] titles;

    /// <summary>What stands in each column's place: its title, or the button a pressed title is (<see cref="Pressing"/>).</summary>
    private readonly Control[] cells;

    /// <summary>Each sorting title's arrow, shown on the column the rows are sorted by (<see cref="SortedBy"/>).</summary>
    private readonly RowIcon?[] marks;

    /// <summary>Each column's width as given, the least a column of a fixed width fits its title from; null while the
    /// titles keep the widths given.</summary>
    private double[]? least;

    /// <summary>Told the widths the titles laid as they change, while they fit their titles (<see cref="Fitting"/>).</summary>
    private Action<string>? laid;

    /// <summary>What scrolls the table sideways, while it does (<see cref="Across(ListBox, double)"/>).</summary>
    private Sideways? across;

    /// <summary>The room kept clear at the table's right edge for its rows' upright bar while it shows, past what their own
    /// inset leaves it.</summary>
    private double barRoom;

    /// <summary>The rows on the table's screen, laid again each time it scrolls sideways or the bar's room changes.</summary>
    private readonly List<FrozenCells> laidRows = [];

    /// <summary>How far past the first column's end each column's words begin, the least of the titles' and the rows' on
    /// screen; stale once any of theirs moves.</summary>
    private double[] reach = [];

    private bool reachStale = true;

    /// <summary>The grid's rows' part of <see cref="reach"/>, as it last drew them (<see cref="RowsReach"/>).</summary>
    private double[] gridReach = [];

    /// <summary>Whether each column holds numbers, its words at its right.</summary>
    private readonly bool[] numbered;

    /// <summary>Where each column's words start past its left edge and end short of its right, as the titles and the rows
    /// stand them.</summary>
    private (double Left, double Right)[] room;

    /// <summary>Each column's width as given, a fixed column given none being one its widest cell fits (<see cref="FitsCells"/>).</summary>
    private readonly double[] given;

    private ColumnTitles(string columns, IReadOnlyList<Words> named, double inset, double cell, Func<int, bool> numbers)
    {
        this.columns = columns;
        grid = new FrozenCells(this) { ColumnDefinitions = new ColumnDefinitions(columns), Height = ListRow.Height, Margin = new Thickness(inset, 0) };
        given = [.. grid.ColumnDefinitions.Select(c => c.Width.IsAbsolute ? c.Width.Value : -1)];
        numbered = [.. Enumerable.Range(0, grid.ColumnDefinitions.Count).Select(numbers)];
        room = [.. numbered.Select(number => number ? (0.0, cell) : (cell, cell))];
        titles = new TextBlock[named.Count];
        cells = new Control[named.Count];
        marks = new RowIcon?[named.Count];
        for (int i = 0; i < named.Count; i++)
        {
            bool number = numbers(i);
            TextBlock title = MutedText.Caption(named[i]);
            title.Margin = new Thickness(room[i].Left, 0, room[i].Right, 0);
            title.HorizontalAlignment = number ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
            title.TextAlignment = number ? TextAlignment.Right : TextAlignment.Left;
            Grid.SetColumn(title, i);
            grid.Children.Add(title);
            titles[i] = title;
            cells[i] = title;
        }
        DockPanel.SetDock(this, Dock.Top);
        BorderThickness = Hairlines.Below;
        Child = grid;
        this.Bind(BorderBrushProperty, this.GetResourceObservable(TokenKeys.Separator));
    }

    /// <summary>Styled as the Border it is.</summary>
    protected override Type StyleKeyOverride => typeof(Border);

    /// <param name="columns">The rows' column widths, as their grid has them.</param>
    /// <param name="titles">The columns' titles in order, empty for none; columns past them have none.</param>
    /// <param name="inset">Where the rows' grid starts from each side of the table: <see cref="OverList"/> over a tree list.</param>
    /// <param name="cell">Where words start inside a column, as the rows' cells have them.</param>
    /// <param name="numbers">Whether every column after the first holds numbers, its title at its right.</param> <param name="numbersAt">Which columns hold numbers, where others do.</param>
    public static ColumnTitles Of(string columns, IReadOnlyList<Words> titles, double inset = 0, double cell = Gaps.Normal, bool numbers = false,
        Func<int, bool>? numbersAt = null) =>
        new(columns, titles, inset, cell, numbersAt ?? (at => numbers && at > 0));

    /// <summary>A tree list's titles: its first column a name, taking the width the others leave, the rest numbers of the
    /// widths given, each in its <see cref="Number"/> cells.</summary>
    public static ColumnTitles OfNumbers(params (Words Title, double Width)[] columns) =>
        Of(string.Join(",", columns.Select((c, i) => i == 0 ? "*" : c.Width.ToString(System.Globalization.CultureInfo.InvariantCulture))),
            [.. columns.Select(c => c.Title)], OverList, cell: 0, numbers: true);

    /// <summary>A number's cell, as every table shows one: in the code's face, at its column's right.</summary>
    public static TextBlock Number() =>
        new() { Classes = { StyleClasses.Code }, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center };

    /// <summary>The titles' words, in their columns' order.</summary>
    public IReadOnlyList<TextBlock> Titles => titles;

    /// <summary>Where a column's words start past its left edge and end short of its right, in the titles and the rows.</summary>
    public (double Left, double Right) RoomOf(int column) => column < room.Length ? room[column] : default;

    /// <summary>Whether a column, given no width of its own, is as wide as its title or its widest cell (<see cref="Fit"/>).</summary>
    public bool FitsCells(int column) => least is not null && column < given.Length && given[column] == 0;

    /// <summary>Raised each time the titles lay their columns, which a grid drawing its rows under them follows.</summary>
    public event EventHandler? Laid;

    /// <summary>Each column's left edge as the titles lay it, then the last's right, in <paramref name="to"/>'s coordinates.</summary>
    public double[] Edges(Visual to)
    {
        double[] edges = new double[grid.ColumnDefinitions.Count + 1];
        double x = this.TranslatePoint(new Point(grid.Margin.Left, 0), to)?.X ?? grid.Margin.Left;
        edges[0] = x;
        for (int i = 0; i < grid.ColumnDefinitions.Count; i++)
        {
            x += grid.ColumnDefinitions[i].ActualWidth;
            edges[i + 1] = x;
        }
        return edges;
    }

    /// <summary>The rows' column widths, as their grid has them: as given, or as their titles widened them (<see cref="Fitting"/>).</summary>
    public string Columns => columns;

    /// <summary>Each column of a fixed width laid at least as wide as its title, in whatever language it is said, a number's
    /// title a cell's room clear of the number's title before it, never narrower than given; <paramref name="widened"/> is told the widths the rows are to take each time they change,
    /// once the titles are laid out, outside the layout that laid them.</summary>
    public ColumnTitles Fitting(Action<string> widened)
    {
        least = [.. grid.ColumnDefinitions.Select(c => c.Width.IsAbsolute ? c.Width.Value : 0)];
        laid = widened;
        return this;
    }

    /// <summary>The table, these titles over its <paramref name="rows"/>, scrolled sideways as one where its place is
    /// narrower than its columns, the first keeping at least <paramref name="firstLeast"/> and, where it takes at most half
    /// the place, in place as the others scroll past it: a row's name stays beside its numbers however far the table is
    /// scrolled, and every column stays in reach.
    /// For a table whose columns after the first are of the widths given.</summary>
    public ScrollViewer Across(ListBox rows, double firstLeast) => across = new Sideways(this, rows, firstLeast);

    /// <inheritdoc cref="Across(ListBox, double)"/>
    public ScrollViewer Across(Tables.CellGrid rows, double firstLeast) => across = new Sideways(this, rows, firstLeast);

    /// <summary>How far the first column stands from the table's start (<see cref="Sideways.Held"/>), 0 where it is not scrolled.</summary>
    internal double Held => across?.Held ?? 0;

    /// <summary>Whether the table scrolls sideways (<see cref="Across(ListBox, double)"/>), its first column held in place.</summary>
    internal bool IsAcross => across is not null;

    /// <summary>Whether a column's words are gone while the table holds its first column, which now reaches them
    /// (<see cref="ReachOf"/>), in the titles and every row at once.</summary>
    internal bool Gone(int column) => across is not null && Held >= 0.5 && ReachOf(column) < Held - 0.5;

    /// <summary>Where the words of each column of a grid's rows on screen begin past the first column's end, which the
    /// titles and every row then go by (<see cref="ReachOf"/>), laid again once the rows are drawn, as they tell it while
    /// they draw.</summary>
    internal void RowsReach(double[] reached)
    {
        if (reached.AsSpan().SequenceEqual(gridReach))
        {
            return;
        }
        gridReach = [.. reached];
        UiThread.Post(ReachMoved);
    }

    /// <summary>The titles and every row on screen laid again, <paramref name="measured"/> again too.</summary>
    private void LayAgain(bool measured)
    {
        grid.Freeze(measured);
        foreach (FrozenCells row in laidRows)
        {
            row.Freeze(measured);
        }
    }

    /// <summary>Where the words of <paramref name="column"/> begin past the first column's end, nearest of any the titles or
    /// the rows on screen hold.</summary>
    private double ReachOf(int column)
    {
        if (reachStale)
        {
            reachStale = false;
            if (reach.Length != grid.ColumnDefinitions.Count)
            {
                reach = new double[grid.ColumnDefinitions.Count];
            }
            Array.Fill(reach, double.PositiveInfinity);
            grid.Reaching(reach);
            for (int i = 0; i < gridReach.Length && i < reach.Length; i++)
            {
                reach[i] = Math.Min(reach[i], gridReach[i]);
            }
            foreach (FrozenCells row in laidRows)
            {
                if (row.IsEffectivelyVisible)
                {
                    row.Reaching(reach);
                }
            }
        }
        return column < reach.Length ? reach[column] : double.PositiveInfinity;
    }

    /// <summary>Some words moved: whether each column shows is decided again, in the titles and every row at once.</summary>
    private void ReachMoved()
    {
        reachStale = true;
        LayAgain(false);
    }

    /// <summary>The least the table's columns take, the first at <paramref name="firstLeast"/>, the rest as laid, beside the
    /// bar's room.</summary>
    private double LeastWidth(double firstLeast) =>
        firstLeast + grid.Margin.Left + grid.Margin.Right + barRoom + grid.ColumnDefinitions.Skip(1).Sum(c => c.Width.IsAbsolute ? c.Width.Value : 0);

    /// <summary>A column of a fixed width laid at least <paramref name="width"/> wide beside its title's own least, as its
    /// widest cell asks, while the titles fit their columns (<see cref="Fitting"/>).</summary>
    public void Fit(int column, double width)
    {
        if (!FitsCells(column) || least![column] == width)
        {
            return;
        }
        least[column] = width;
        InvalidateMeasure();
    }

    /// <summary>Keeps room at the table's right edge for its rows' upright bar while it shows (<paramref name="barWidth"/>,
    /// none while hidden), past what the titles' own inset leaves it, as a grid of the rows asks.</summary>
    public void KeepBarRoom(double barWidth) => KeepRoom(Math.Max(0, barWidth - grid.Margin.Right));

    /// <summary>The room a grid's rows need (<see cref="Tables.CellGrid.Under"/>), held whatever the titles were given: their
    /// inset over the rows' chosen mark and ground, the first column's words a list's start past it and the last's ending
    /// as far short of the rows' bar, and a list's gap between a column's numbers at its right and the next one's words at
    /// its left, which would else meet; the cells' own room between the rest.</summary>
    public void HoldRowRoom()
    {
        if (grid.Margin.Left < OverList)
        {
            grid.Margin = new Thickness(OverList, 0);
        }
        int last = room.Length - 1;
        for (int i = 0; i <= last; i++)
        {
            (double left, double right) = room[i];
            bool wordsAfterNumbers = i > 0 && numbered[i - 1] && !numbered[i];
            bool numbersBeforeWords = i < last && numbered[i] && !numbered[i + 1];
            room[i] = (i == 0 || wordsAfterNumbers ? Math.Max(left, RowWordsInset - OverList) : left, i == last || numbersBeforeWords ? Math.Max(right, RowWordsInset - OverList) : right);
            if (i < titles.Length)
            {
                Control title = cells[i];
                title.Margin = new Thickness(numbered[i] ? title.Margin.Left : room[i].Left, 0, room[i].Right, 0);
            }
        }
    }

    /// <summary>Keeps <paramref name="room"/> clear at the table's right edge, the titles and every row laid again within the rest.</summary>
    private void KeepRoom(double room)
    {
        if (Math.Abs(room - barRoom) < 0.5)
        {
            return;
        }
        barRoom = room;
        grid.InvalidateMeasure();
        across?.InvalidateMeasure();
        LayAgain(true);
    }

    /// <summary>A table scrolled sideways as one (<see cref="Across(ListBox, double)"/>): as wide as its place, or as its columns' least where
    /// that is more, whatever names its rows in view hold, so its columns stand still as the rows scroll; its first column and
    /// a chosen row's mark kept at its left edge where the first column takes at most half the place (<see cref="Held"/>), and
    /// its rows' upright bar at the place's right edge, however far it is scrolled, its last column ending clear of the bar.</summary>
    private sealed class Sideways : ScrollViewer
    {
        private readonly ColumnTitles titles;
        private readonly Control rows;
        private readonly double firstLeast;
        private readonly DockPanel table;

        /// <summary>Where the rows' upright bar stands from their right edge: at the place's.</summary>
        private readonly TranslateTransform kept = new();

        /// <summary>Where a chosen row's mark stands from its start: at the table's left edge, beside the first column.</summary>
        private readonly TranslateTransform marks = new();

        /// <summary>The rows' upright bar, as their scroller's template made it.</summary>
        private ScrollBar? bar;

        public Sideways(ColumnTitles titles, Control rows, double firstLeast)
        {
            this.titles = titles;
            this.rows = rows;
            this.firstLeast = firstLeast;
            table = new DockPanel { Children = { titles, rows } };
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto;
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            HorizontalContentAlignment = HorizontalAlignment.Stretch;
            VerticalContentAlignment = VerticalAlignment.Stretch;
            Content = table;
            // A list's chosen mark stands where the first column does; a grid draws its own there.
            rows.Styles.Add(new Style(x => x.Is<ListBoxItem>().Template().OfType<ChosenMark>())
            {
                Setters = { new Setter(RenderTransformProperty, marks) },
            });
            // Rows are brought into view upright by their own scroller, a list's or a grid's; sideways the table stays where the person scrolled it.
            table.AddHandler(RequestBringIntoViewEvent, (_, e) => e.Handled |= e.TargetObject is ListBoxItem || ReferenceEquals(e.TargetObject, rows));
        }

        protected override Type StyleKeyOverride => typeof(ScrollViewer);

        /// <summary>How far the first column stands from the table's start: as far as it is scrolled, where the first column
        /// takes at most half the place; else nothing, so in a narrow place the table scrolls as one and every column comes
        /// whole into view.</summary>
        public double Held => firstLeast <= Viewport.Width / 2 ? Offset.X : 0;

        protected override Size MeasureOverride(Size availableSize)
        {
            double least = titles.LeastWidth(firstLeast);
            table.Width = double.IsFinite(availableSize.Width) ? Math.Max(availableSize.Width, least) : least;
            return base.MeasureOverride(availableSize);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            Size laid = base.ArrangeOverride(finalSize);
            KeepBar();
            return laid;
        }

        protected override void OnScrollChanged(ScrollChangedEventArgs e)
        {
            base.OnScrollChanged(e);
            KeepBar();
            marks.X = Held;
            titles.LayAgain(false);
        }

        private void KeepBar()
        {
            // A list's bar is its scroller's, a grid's its own.
            ScrollViewer? listed = rows is ListBox list ? list.Scroll as ScrollViewer : null;
            Control? scroller = rows is Tables.CellGrid ? rows : listed;
            if (scroller is null)
            {
                return;
            }
            ScrollBar? upright = rows is Tables.CellGrid grid ? grid.UprightBar
                : bar?.FindAncestorOfType<ScrollViewer>() == listed ? bar : listed!.GetTemplateDescendants().OfType<ScrollBar>().FirstOrDefault(b => b.Orientation == Orientation.Vertical);
            if (upright != bar)
            {
                if (bar is not null)
                {
                    bar.PropertyChanged -= BarChanged;
                }
                bar = upright;
                if (bar is not null)
                {
                    bar.PropertyChanged += BarChanged;
                }
            }
            if (bar is null)
            {
                return;
            }
            double rowsRight = scroller.TranslatePoint(new Point(scroller.Bounds.Width, 0), table)?.X ?? table.Bounds.Width;
            kept.X = Math.Min(0, Offset.X + Viewport.Width - rowsRight);
            bar.RenderTransform = kept;
            // The rows end as far inside the table as the titles do, so the bar takes only what it needs past that.
            titles.KeepRoom(bar.IsVisible ? Math.Max(0, bar.Bounds.Width - titles.grid.Margin.Right) : 0);
        }

        /// <summary>The bar shown, hidden or resized as the rows change, which no layout of the table follows.</summary>
        private void BarChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property == IsVisibleProperty || e.Property == BoundsProperty)
            {
                KeepBar();
            }
        }
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        if (least is not null)
        {
            bool changed = false;
            for (int i = 0; i < titles.Length && i < least.Length; i++)
            {
                ColumnDefinition column = grid.ColumnDefinitions[i];
                if (!column.Width.IsAbsolute)
                {
                    continue;
                }
                // A pressed title's margin is its button's.
                Control title = cells[i];
                title.Measure(Size.Infinity);
                // A number's title widening its column keeps a cell's room from the number's title before it, which it would meet.
                double apart = i > 0 && numbered[i] && numbered[i - 1] ? Gaps.Normal : 0;
                double wide = Math.Max(least[i], Math.Ceiling(title.DesiredSize.Width) + apart);
                if (wide != column.Width.Value)
                {
                    column.Width = new GridLength(wide);
                    changed = true;
                }
            }
            if (changed)
            {
                columns = string.Join(",", grid.ColumnDefinitions.Select(Written));
                string now = columns;
                UiThread.Post(() => laid?.Invoke(now));
            }
        }
        return base.MeasureOverride(availableSize);
    }

    /// <summary>A column's width as a grid's columns are written: a number of pixels, Auto, or a share of the rest.</summary>
    private static string Written(ColumnDefinition column) => column.Width switch
    {
        { IsAuto: true } => "Auto",
        { IsStar: true, Value: 1 } => "*",
        { IsStar: true } star => $"{star.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}*",
        var pixels => pixels.Value.ToString(System.Globalization.CultureInfo.InvariantCulture),
    };

    /// <summary>Each title a button that sorts the table by its column, its tip (<see cref="Tips"/>) going with it, and an
    /// arrow beside its words, toward the column's own side, while the rows are sorted by it (<see cref="SortedBy"/>).</summary>
    public ColumnTitles Sorting(Action<int> sort) => Pressed(sort, null, sorts: true);

    /// <summary>Marks the title of the column the rows are sorted by with its arrow, down where the most comes first, up where
    /// the least does, and names it so to a screen reader; none for a column of none (the rows' own order).</summary>
    public void SortedBy(int column, bool descending)
    {
        for (int i = 0; i < marks.Length; i++)
        {
            if (marks[i] is { } mark)
            {
                mark.IsVisible = i == column;
                mark.DataKey = descending ? IconKeys.ArrowDown : IconKeys.ArrowUp;
                Words? title = ShownWords.Of(titles[i], TextBlock.TextProperty);
                ShownWords.SetName(cells[i], i == column && title is not null ? SortedSaid(title, descending) : title);
            }
        }
    }

    /// <summary>A sorted column's title as a screen reader hears it, its arrow in words.</summary>
    public static Words SortedSaid(Words title, bool descending) => descending ? Tables.TableWords.SortedDescending(title) : Tables.TableWords.SortedAscending(title);

    /// <summary>Each title <paramref name="pressable"/> takes (every one without it) a button that does what its column
    /// offers (sorts by it, plots it), its tip (<see cref="Tips"/>) going with it.</summary>
    public ColumnTitles Pressing(Action<int> press, Func<int, bool>? pressable = null) => Pressed(press, pressable, sorts: false);

    private ColumnTitles Pressed(Action<int> press, Func<int, bool>? pressable, bool sorts)
    {
        for (int i = 0; i < titles.Length; i++)
        {
            if (pressable?.Invoke(i) is false)
            {
                continue;
            }
            TextBlock title = titles[i];
            int column = i;
            grid.Children.Remove(title);
            Control content = title;
            if (sorts)
            {
                // The arrow stays whole as the words give way, on the side away from the column's edge its words keep to.
                RowIcon mark = RowIcon.Glyph(IconKeys.ArrowDown);
                mark.IsVisible = false;
                mark.VerticalAlignment = VerticalAlignment.Center;
                ShrinkingRow.SetKeepsWidth(mark, true);
                content = new ShrinkingRow { Spacing = Gaps.Hair, HorizontalAlignment = title.HorizontalAlignment, Children = { numbered[i] ? mark : title, numbered[i] ? title : mark } };
                marks[i] = mark;
            }
            Button button = new() { Classes = { StyleClasses.Crumb }, Content = content, Padding = new Thickness(0), HorizontalAlignment = title.HorizontalAlignment,
                VerticalAlignment = VerticalAlignment.Center };
            button.Margin = title.Margin;
            title.Margin = default;
            button.Click += (_, _) => press(column);
            Grid.SetColumn(button, column);
            grid.Children.Add(button);
            cells[i] = button;
            if (ShownWords.Of(title, ToolTip.TipProperty) is { } tip)
            {
                ShownWords.Set(title, ToolTip.TipProperty, null);
                title.ClearValue(ToolTip.PlacementProperty);
                title.ClearValue(ToolTip.VerticalOffsetProperty);
                Tip(button, tip);
            }
        }
        return this;
    }

    /// <summary>What each column holds, said where <paramref name="tipForColumn"/> gives words for it: a tip on its title,
    /// whether the titles sort the table or not, opening above them so it covers none of the rows.</summary>
    public ColumnTitles Tips(Func<int, Words?> tipForColumn)
    {
        for (int i = 0; i < titles.Length; i++)
        {
            if (tipForColumn(i) is { } tip)
            {
                Tip(cells[i], tip);
            }
        }
        return this;
    }

    private static void Tip(Control title, Words tip)
    {
        ShownWords.Set(title, ToolTip.TipProperty, tip);
        ToolTip.SetPlacement(title, PlacementMode.Top);
        ToolTip.SetVerticalOffset(title, -Gaps.Tight);
    }

    /// <summary>A row of the table: its cells in the titles' columns, a row high.</summary>
    public Grid Row(params Control[] cells)
    {
        Grid row = Cells(cells);
        row.Height = ListRow.Height;
        return row;
    }

    /// <summary>A row of the table whose cells may run onto more lines (an action's shortcuts, wrapping in their column): its
    /// cells in the titles' columns, a row high, or as tall as its cells where they need more.</summary>
    public Grid Growing(params Control[] cells)
    {
        Grid row = Cells(cells);
        row.MinHeight = ListRow.Height;
        return row;
    }

    /// <summary>A row of a table edited in place (<see cref="EditableTable"/>): its cells in the titles' columns, at least a
    /// row high and as tall as its fields, over a rule as the titles are, each field named by the title over it.</summary>
    public Border Ruled(params Control[] cells)
    {
        for (int i = 0; i < Math.Min(cells.Length, titles.Length); i++)
        {
            if (titles[i].Text is { Length: > 0 } && (FormRows.TakesValue(cells[i]) || cells[i] is Panel))
            {
                FormRows.Label(cells[i], titles[i]);
            }
        }
        Grid row = Cells(cells);
        row.MinHeight = ListRow.Height;
        Border ruled = new() { Child = row, BorderThickness = Hairlines.Below };
        ruled.Bind(BorderBrushProperty, ruled.GetResourceObservable(TokenKeys.Separator));
        return ruled;
    }

    private Grid Cells(Control[] cells)
    {
        FrozenCells row = new(this) { ColumnDefinitions = new ColumnDefinitions(columns) };
        for (int i = 0; i < cells.Length; i++)
        {
            Grid.SetColumn(cells[i], i);
            row.Children.Add(cells[i]);
        }
        row.AttachedToVisualTree += (_, _) =>
        {
            // Only a table that scrolls sideways has a first column to keep in place.
            if (across is not null)
            {
                laidRows.Add(row);
                ReachMoved();
            }
        };
        row.DetachedFromVisualTree += (_, _) =>
        {
            if (laidRows.Remove(row))
            {
                ReachMoved();
            }
        };
        return row;
    }

    /// <summary>The titles' or a row's cells, clear of the bar's room at the table's right edge: while the table holds its
    /// first column (<see cref="Held"/>), the first column's laid where the table's left edge is, and each other column gone
    /// whole once the first column's end reaches the words it draws, its title's or the widest number on screen
    /// (<see cref="ReachOf"/>), in the titles and every row at once, so no number stands in part beside a name; as the grid
    /// lays them otherwise.</summary>
    private sealed class FrozenCells(ColumnTitles table) : Grid
    {
        /// <summary>Whether the cells were laid for the table scrolled sideways, to be laid as the grid lays them once it is not.</summary>
        private bool shifted;

        /// <summary>The clip of every cell of a column gone.</summary>
        private RectangleGeometry? gone;

        /// <summary>How far past the first column's end each column's words begin here, as last measured.</summary>
        private double[] reaches = [];

        /// <summary>The next measure's <see cref="reaches"/>, kept to be compared with them.</summary>
        private double[] measuring = [];

        /// <summary>Lays the cells again where the table now stands, <paramref name="measured"/> again too where the bar's room changed.</summary>
        public void Freeze(bool measured)
        {
            if (measured)
            {
                InvalidateMeasure();
            }
            else
            {
                InvalidateArrange();
            }
        }

        /// <summary>Takes this row's words into <paramref name="reach"/>, each column's the nearer.</summary>
        public void Reaching(double[] reach)
        {
            for (int i = 0; i < reaches.Length && i < reach.Length; i++)
            {
                reach[i] = Math.Min(reach[i], reaches[i]);
            }
        }

        protected override Size MeasureOverride(Size availableSize)
        {
            Size desired = base.MeasureOverride(availableSize.WithWidth(Math.Max(0, availableSize.Width - table.barRoom)));
            if (table.across is not null && Measured())
            {
                table.ReachMoved();
            }
            return desired.WithWidth(desired.Width + table.barRoom);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            Size arranged = base.ArrangeOverride(finalSize.WithWidth(Math.Max(0, finalSize.Width - table.barRoom)));
            if (ReferenceEquals(table.grid, this))
            {
                table.Laid?.Invoke(table, EventArgs.Empty);
            }
            double held = table.Held;
            if (held < 0.5 && !shifted)
            {
                return finalSize;
            }
            shifted = held >= 0.5;
            double first = ColumnDefinitions.Count > 0 ? ColumnDefinitions[0].ActualWidth : 0;
            foreach (Control cell in Children)
            {
                int column = Grid.GetColumn(cell);
                if (column == 0)
                {
                    if (shifted)
                    {
                        cell.Arrange(new Rect(held, 0, first, arranged.Height));
                    }
                }
                else
                {
                    cell.Clip = shifted && table.ReachOf(column) < held - 0.5 ? gone ??= new RectangleGeometry() : null;
                }
            }
            return finalSize;
        }

        /// <summary>Where each column's words begin past the first column's end, from what its cells asked; whether any moved.</summary>
        private bool Measured()
        {
            if (measuring.Length != ColumnDefinitions.Count)
            {
                measuring = new double[ColumnDefinitions.Count];
            }
            Array.Fill(measuring, double.PositiveInfinity);
            foreach (Control cell in Children)
            {
                int column = Grid.GetColumn(cell);
                if (column > 0 && column < measuring.Length && cell.IsVisible)
                {
                    measuring[column] = Math.Min(measuring[column], WordsFrom(cell, column));
                }
            }
            if (measuring.AsSpan().SequenceEqual(reaches))
            {
                return false;
            }
            (reaches, measuring) = (measuring, reaches);
            return true;
        }

        /// <summary>How far past the first column's end a cell's words begin: at its column's right, as wide as it asks, where
        /// it stands there (a number, a number's title); else at its column's start.</summary>
        private double WordsFrom(Control cell, int column)
        {
            double start = Before(column);
            bool atRight = cell.HorizontalAlignment == HorizontalAlignment.Right || cell is TextBlock { TextAlignment: TextAlignment.Right };
            return atRight ? Math.Max(start, Before(column + 1) - (cell.DesiredSize.Width - cell.Margin.Left)) : start + cell.Margin.Left;
        }

        /// <summary>How far a column starts past the first column's end, the same in the titles and every row.</summary>
        private double Before(int column)
        {
            double before = 0;
            for (int i = 1; i < column && i < ColumnDefinitions.Count; i++)
            {
                GridLength width = ColumnDefinitions[i].Width;
                before += width.IsAbsolute ? width.Value : ColumnDefinitions[i].ActualWidth;
            }
            return before;
        }
    }
}
