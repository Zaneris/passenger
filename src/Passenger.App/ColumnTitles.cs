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
/// scrolls sideways past its first column (<see cref="Across"/>). UiRulesTests fails titles and ruled rows built by hand.</summary>
public sealed class ColumnTitles : Border
{
    /// <summary>Where a tree list's rows start inside it, so titles over a list stand over its columns.</summary>
    public const double OverList = ListRow.TextStart;

    private string columns;
    private readonly FrozenCells grid;
    private readonly TextBlock[] titles;

    /// <summary>Each column's width as given, the least a column of a fixed width fits its title from; null while the
    /// titles keep the widths given.</summary>
    private double[]? least;

    /// <summary>Told the widths the titles laid as they change, while they fit their titles (<see cref="Fitting"/>).</summary>
    private Action<string>? laid;

    /// <summary>What scrolls the table sideways, while it does (<see cref="Across"/>).</summary>
    private Sideways? across;

    /// <summary>The room kept clear at the table's right edge for its rows' upright bar while it shows, past what their own
    /// inset leaves it.</summary>
    private double barRoom;

    /// <summary>Told the rows on screen to lay their cells again, each time the table scrolls sideways (false) or the bar's
    /// room changes (true, measured again).</summary>
    private event Action<bool>? LayAgain;

    private ColumnTitles(string columns, IReadOnlyList<Words> named, double inset, double cell, Func<int, bool> numbers)
    {
        this.columns = columns;
        grid = new FrozenCells(this) { ColumnDefinitions = new ColumnDefinitions(columns), Height = ListRow.Height, Margin = new Thickness(inset, 0) };
        titles = new TextBlock[named.Count];
        for (int i = 0; i < named.Count; i++)
        {
            bool number = numbers(i);
            TextBlock title = MutedText.Caption(named[i]);
            title.Margin = number ? new Thickness(0, 0, cell, 0) : new Thickness(cell, 0);
            title.HorizontalAlignment = number ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
            title.TextAlignment = number ? TextAlignment.Right : TextAlignment.Left;
            Grid.SetColumn(title, i);
            grid.Children.Add(title);
            titles[i] = title;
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

    /// <summary>The rows' column widths, as their grid has them: as given, or as their titles widened them (<see cref="Fitting"/>).</summary>
    public string Columns => columns;

    /// <summary>Each column of a fixed width laid at least as wide as its title, in whatever language it is said, never
    /// narrower than given; <paramref name="widened"/> is told the widths the rows are to take each time they change,
    /// once the titles are laid out, outside the layout that laid them.</summary>
    public ColumnTitles Fitting(Action<string> widened)
    {
        least = [.. grid.ColumnDefinitions.Select(c => c.Width.IsAbsolute ? c.Width.Value : 0)];
        laid = widened;
        return this;
    }

    /// <summary>The table, these titles over its <paramref name="rows"/>, scrolled sideways as one where its place is
    /// narrower than its columns, the first keeping at least <paramref name="firstLeast"/> and in place as the others scroll
    /// past it: a row's name stays beside its numbers however far the table is scrolled, and every column stays in reach.
    /// For a table whose columns after the first are of the widths given.</summary>
    public ScrollViewer Across(ListBox rows, double firstLeast) => across = new Sideways(this, rows, firstLeast);

    /// <summary>How far the table is scrolled sideways, 0 where it is not.</summary>
    private double Offset => across?.Offset.X ?? 0;

    /// <summary>The least the table's columns take, the first at <paramref name="firstLeast"/>, the rest as laid, beside the
    /// bar's room.</summary>
    private double LeastWidth(double firstLeast) =>
        firstLeast + grid.Margin.Left + grid.Margin.Right + barRoom + grid.ColumnDefinitions.Skip(1).Sum(c => c.Width.IsAbsolute ? c.Width.Value : 0);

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
        LayAgain?.Invoke(true);
    }

    /// <summary>A table scrolled sideways as one (<see cref="Across"/>): as wide as its place, or as its columns' least where
    /// that is more, whatever names its rows in view hold, so its columns stand still as the rows scroll; its first column and
    /// a chosen row's mark kept at its left edge, and its rows' upright bar at the place's right edge, however far it is
    /// scrolled, its last column ending clear of the bar.</summary>
    private sealed class Sideways : ScrollViewer
    {
        private readonly ColumnTitles titles;
        private readonly ListBox rows;
        private readonly double firstLeast;
        private readonly DockPanel table;

        /// <summary>Where the rows' upright bar stands from their right edge: at the place's.</summary>
        private readonly TranslateTransform kept = new();

        /// <summary>Where a chosen row's mark stands from its start: at the table's left edge, beside the first column.</summary>
        private readonly TranslateTransform marks = new();

        /// <summary>The rows' upright bar, as their scroller's template made it.</summary>
        private ScrollBar? bar;

        public Sideways(ColumnTitles titles, ListBox rows, double firstLeast)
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
            rows.Styles.Add(new Style(x => x.Is<ListBoxItem>().Template().OfType<ChosenMark>())
            {
                Setters = { new Setter(RenderTransformProperty, marks) },
            });
            // A row is brought into view upright by its own scroller; sideways the table stays where the person scrolled it.
            table.AddHandler(RequestBringIntoViewEvent, (_, e) => e.Handled |= e.TargetObject is ListBoxItem);
        }

        protected override Type StyleKeyOverride => typeof(ScrollViewer);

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
            marks.X = Offset.X;
            titles.grid.Freeze(false);
            titles.LayAgain?.Invoke(false);
        }

        private void KeepBar()
        {
            if (rows.Scroll is not ScrollViewer scroller)
            {
                return;
            }
            if (bar?.FindAncestorOfType<ScrollViewer>() != scroller)
            {
                if (bar is not null)
                {
                    bar.PropertyChanged -= BarChanged;
                }
                bar = scroller.GetTemplateDescendants().OfType<ScrollBar>().FirstOrDefault(b => b.Orientation == Orientation.Vertical);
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
                Control title = titles[i].Parent as Button ?? (Control)titles[i];
                title.Measure(Size.Infinity);
                double wide = Math.Max(least[i], Math.Ceiling(title.DesiredSize.Width));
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

    /// <summary>Each title a button that sorts the table by its column, its tip (<see cref="Tips"/>) going with it.</summary>
    public ColumnTitles Sorting(Action<int> sort) => Pressing(sort);

    /// <summary>Each title <paramref name="pressable"/> takes (every one without it) a button that does what its column
    /// offers (sorts by it, plots it), its tip (<see cref="Tips"/>) going with it.</summary>
    public ColumnTitles Pressing(Action<int> press, Func<int, bool>? pressable = null)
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
            Button button = new() { Classes = { StyleClasses.Crumb }, Content = title, Padding = new Thickness(0), HorizontalAlignment = title.HorizontalAlignment,
                VerticalAlignment = VerticalAlignment.Center };
            button.Margin = title.Margin;
            title.Margin = default;
            button.Click += (_, _) => press(column);
            Grid.SetColumn(button, column);
            grid.Children.Add(button);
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
                Tip(titles[i].Parent as Button ?? (Control)titles[i], tip);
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
    /// row high and as tall as its fields, over a rule as the titles are.</summary>
    public Border Ruled(params Control[] cells)
    {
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
        Action<bool> freeze = row.Freeze;
        row.AttachedToVisualTree += (_, _) =>
        {
            // Only a table that scrolls sideways has a first column to keep in place.
            if (across is not null)
            {
                LayAgain += freeze;
                row.Freeze(false);
            }
        };
        row.DetachedFromVisualTree += (_, _) => LayAgain -= freeze;
        return row;
    }

    /// <summary>The titles' or a row's cells, clear of the bar's room at the table's right edge: while the table is scrolled
    /// sideways, its first column's laid where the table's left edge is, and each other column gone whole once the table is
    /// scrolled past its start, so no number stands in part beside a name; as the grid lays them otherwise.</summary>
    private sealed class FrozenCells(ColumnTitles table) : Grid
    {
        /// <summary>Whether the cells were laid for the table scrolled sideways, to be laid as the grid lays them once it is not.</summary>
        private bool shifted;

        /// <summary>The clip of every cell of a column gone.</summary>
        private RectangleGeometry? gone;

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

        protected override Size MeasureOverride(Size availableSize)
        {
            Size desired = base.MeasureOverride(availableSize.WithWidth(Math.Max(0, availableSize.Width - table.barRoom)));
            return desired.WithWidth(desired.Width + table.barRoom);
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            Size arranged = base.ArrangeOverride(finalSize.WithWidth(Math.Max(0, finalSize.Width - table.barRoom)));
            double offset = table.Offset;
            if (offset < 0.5 && !shifted)
            {
                return finalSize;
            }
            shifted = offset >= 0.5;
            double first = ColumnDefinitions.Count > 0 ? ColumnDefinitions[0].ActualWidth : 0;
            foreach (Control cell in Children)
            {
                int column = Grid.GetColumn(cell);
                if (column == 0)
                {
                    if (shifted)
                    {
                        cell.Arrange(new Rect(offset, 0, first, arranged.Height));
                    }
                }
                else
                {
                    cell.Clip = shifted && Before(column) < offset - 0.5 ? gone ??= new RectangleGeometry() : null;
                }
            }
            return finalSize;
        }

        /// <summary>How far a column starts past the first column's end, the same in the titles and every row.</summary>
        private double Before(int column)
        {
            double before = 0;
            for (int i = 1; i < column && i < ColumnDefinitions.Count; i++)
            {
                before += ColumnDefinitions[i].ActualWidth;
            }
            return before;
        }
    }
}
