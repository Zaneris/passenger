using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A menu's items one under another, the menu as wide as they and their keys need, up to what its window or its
/// screen gives it. An item holding a name, which may be of any length, asks for <see cref="NamedMost"/> at most, its words
/// giving way in what the menu then has (<see cref="MenuTrimming"/>): where it has no keys of its own, the room other items'
/// keys take too. Where the room is less than Passenger's own words and the keys need, the keys end sooner, in every item
/// alike, before any of those words do.</summary>
public sealed class MenuRows : StackPanel
{
    /// <summary>The widest a menu's items stand for a name one of them holds.</summary>
    public static readonly StyledProperty<double> NamedMostProperty = AvaloniaProperty.Register<MenuRows, double>(nameof(NamedMost), double.PositiveInfinity);

    static MenuRows() => AffectsMeasure<MenuRows>(NamedMostProperty);

    public double NamedMost
    {
        get => GetValue(NamedMostProperty);
        set => SetValue(NamedMostProperty, value);
    }

    /// <summary>The widest any item's keys want to be, read while nothing holds them.</summary>
    private double keysWhole;

    /// <summary>What holds the items' keys, in a room too narrow for the items.</summary>
    private double keysMost = double.PositiveInfinity;

    /// <summary>An item's words and its keys (empty where it has none), as its template lays them out, the words' column
    /// between its mark's and icon's and its keys' and chevron's.</summary>
    private readonly record struct Parts(MenuItem Item, Grid Row, ContentPresenter Words, TextBlock? Keys);

    /// <summary>What the columns the items share take, and the room round an item's own.</summary>
    private readonly record struct Taken(double Around, double Before, double Keys, double Chevrons);

    protected override Size MeasureOverride(Size availableSize)
    {
        double needed = 0;
        foreach (Control row in Children)
        {
            row.Measure(Size.Infinity);
            needed = HoldsName(row) ? needed : Math.Max(needed, row.DesiredSize.Width);
        }
        List<Parts> items = [.. Children.OfType<MenuItem>().Select(PartsOf).OfType<Parts>()];
        Taken taken = HoldKeys(items, availableSize.Width);
        double named = 0;
        foreach (Parts parts in items.Where(parts => HoldsName(parts.Item)))
        {
            named = Math.Max(named, GiveName(parts, taken));
        }
        double height = 0;
        double width = double.IsInfinity(keysMost) ? Math.Min(availableSize.Width, Math.Max(needed, Math.Min(named, NamedMost))) : availableSize.Width;
        foreach (Control row in Children)
        {
            RoomGiven.Measure(row, width, double.PositiveInfinity);
            height += row.DesiredSize.Height;
        }
        return new Size(width, height);
    }

    private static Parts? PartsOf(MenuItem item) =>
        item.GetVisualDescendants().OfType<ContentPresenter>().FirstOrDefault(part => part.Name == "PART_HeaderPresenter") is { } words && words.GetVisualParent() is Grid row
            ? new Parts(item, row, words, row.Children.OfType<TextBlock>().FirstOrDefault(part => part.Name == "PART_InputGestureText")) : null;

    /// <summary>Has an item's words give way inside the name they hold, and stand over the keys' and chevrons' columns where the
    /// item has neither, as a margin that takes nothing from the columns the other items share. Gives the width the item
    /// wants.</summary>
    private static double GiveName(Parts parts, Taken taken)
    {
        double words = parts.Words.DesiredSize.Width - parts.Words.Margin.Right;
        double own = parts.Keys is { Text.Length: > 0 } ? taken.Keys + taken.Chevrons : parts.Item.ItemCount > 0 ? taken.Chevrons : 0;
        parts.Words.Margin = new Thickness(0, 0, own - taken.Keys - taken.Chevrons, 0);
        parts.Words.TextTrimming = MenuTrimming.Of(ShownWords.Of(parts.Item, HeaderedSelectingItemsControl.HeaderProperty));
        return taken.Around + taken.Before + words + own;
    }

    /// <summary>Holds every item's keys to what the longest title of Passenger's own leaves them in a room too narrow for
    /// both: reckoned from what the parts of the items ask, each just measured with no bound, as the columns the items share
    /// are only as wide as those parts once a layout is done. Gives what those columns take.</summary>
    private Taken HoldKeys(List<Parts> items, double room)
    {
        double title = 0;
        double around = 0;
        Dictionary<int, double> before = [];
        Dictionary<int, double> chevrons = [];
        foreach ((MenuItem item, Grid row, ContentPresenter words, TextBlock? shown) in items)
        {
            title = HoldsName(item) ? title : Math.Max(title, words.DesiredSize.Width);
            around = Math.Max(around, item.Margin.Left + item.Margin.Right + item.Padding.Left + item.Padding.Right);
            foreach (Control part in row.Children.Where(part => part != words && part != shown))
            {
                int column = Grid.GetColumn(part);
                Dictionary<int, double> side = column < Grid.GetColumn(words) ? before : chevrons;
                side[column] = Math.Max(side.GetValueOrDefault(column), part.DesiredSize.Width);
            }
        }
        List<TextBlock> keys = [.. items.Select(parts => parts.Keys).OfType<TextBlock>()];
        if (double.IsInfinity(keysMost))
        {
            keysWhole = keys.Select(shown => shown.DesiredSize.Width).DefaultIfEmpty(0).Max();
        }
        double left = room - around - before.Values.Sum() - chevrons.Values.Sum() - title;
        double margin = keys.Select(shown => shown.Margin.Left + shown.Margin.Right).DefaultIfEmpty(0).Max();
        keysMost = keysWhole > 0 && left < keysWhole ? Math.Max(0, Math.Floor(left - margin)) : double.PositiveInfinity;
        foreach (TextBlock shown in keys)
        {
            shown.MaxWidth = keysMost;
        }
        return new Taken(around, before.Values.Sum(), Math.Min(keysWhole, keysMost + margin), chevrons.Values.Sum());
    }

    /// <summary>Whether an item's words hold a name (a file's, a branch's, a configuration's) rather than being Passenger's own alone.</summary>
    public static bool HoldsName(Control row) => row is MenuItem item && ShownWords.Of(item, HeaderedSelectingItemsControl.HeaderProperty) is not { IsFixed: true };
}
