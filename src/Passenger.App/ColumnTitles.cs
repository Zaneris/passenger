using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Passenger.Core;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A table's column titles over its rule, one look in every table: muted words a row high
/// (<see cref="ListRow.Height"/>) over the separator's rule, docked at the table's top, each over its column where the
/// column's words start, a number's at its column's right, what a column holds in its title's tip (<see cref="Tips"/>).
/// Its rows take the same columns through <see cref="Row"/>, a number in a <see cref="Number"/> cell, or
/// <see cref="Ruled"/> where they are edited in place. UiRulesTests fails titles and ruled rows built by hand.</summary>
public sealed class ColumnTitles : Border
{
    /// <summary>Where a tree list's rows start inside it, so titles over a list stand over its columns.</summary>
    public const double OverList = ListRow.TextStart;

    private readonly string columns;
    private readonly Grid grid;
    private readonly TextBlock[] titles;

    private ColumnTitles(string columns, IReadOnlyList<Words> named, double inset, double cell, bool numbers)
    {
        this.columns = columns;
        grid = new Grid { ColumnDefinitions = new ColumnDefinitions(columns), Height = ListRow.Height, Margin = new Thickness(inset, 0) };
        titles = new TextBlock[named.Count];
        for (int i = 0; i < named.Count; i++)
        {
            bool number = numbers && i > 0;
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
    /// <param name="numbers">Whether every column after the first holds numbers, its title at its right.</param>
    public static ColumnTitles Of(string columns, IReadOnlyList<Words> titles, double inset = 0, double cell = Gaps.Normal, bool numbers = false) =>
        new(columns, titles, inset, cell, numbers);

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

    /// <summary>The rows' column widths, as their grid has them.</summary>
    public string Columns => columns;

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
        Grid row = new() { ColumnDefinitions = new ColumnDefinitions(columns) };
        for (int i = 0; i < cells.Length; i++)
        {
            Grid.SetColumn(cells[i], i);
            row.Children.Add(cells[i]);
        }
        return row;
    }
}
