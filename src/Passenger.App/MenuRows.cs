using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Passenger.Editor;

namespace Passenger.App;

/// <summary>A menu's items one under another, the menu as wide as they and their keys need, up to what its window or its
/// screen gives it. An item holding a name, which may be of any length, asks for <see cref="NamedMost"/> at most, its words
/// giving way in what the menu then has (<see cref="MenuTrimming"/>). Where the room is less than Passenger's own words and
/// the keys need, the keys end sooner, in every item alike, before any of those words do.</summary>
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

    protected override Size MeasureOverride(Size availableSize)
    {
        double needed = 0;
        double named = 0;
        foreach (Control row in Children)
        {
            row.Measure(Size.Infinity);
            if (HoldsName(row))
            {
                named = Math.Max(named, row.DesiredSize.Width);
            }
            else
            {
                needed = Math.Max(needed, row.DesiredSize.Width);
            }
        }
        double height = 0;
        double width = HoldKeys(availableSize.Width) ? availableSize.Width : Math.Min(availableSize.Width, Math.Max(needed, Math.Min(named, NamedMost)));
        foreach (Control row in Children)
        {
            RoomGiven.Measure(row, width, double.PositiveInfinity);
            height += row.DesiredSize.Height;
        }
        return new Size(width, height);
    }

    /// <summary>Holds every item's keys to what the longest title of Passenger's own leaves them in a room too narrow for both,
    /// whether it is: reckoned from what the parts of the items ask, each just measured with no bound, as the columns the
    /// items share are only as wide as those parts once a layout is done.</summary>
    private bool HoldKeys(double room)
    {
        double title = 0;
        double around = 0;
        Dictionary<int, double> columns = [];
        List<TextBlock> keys = [];
        foreach (MenuItem item in Children.OfType<MenuItem>())
        {
            if (item.GetVisualDescendants().OfType<ContentPresenter>().FirstOrDefault(part => part.Name == "PART_HeaderPresenter") is not { } words || words.GetVisualParent() is not Grid parts)
            {
                continue;
            }
            title = HoldsName(item) ? title : Math.Max(title, words.DesiredSize.Width);
            around = Math.Max(around, item.Margin.Left + item.Margin.Right + item.Padding.Left + item.Padding.Right);
            foreach (Control part in parts.Children.Where(part => part != words))
            {
                if (part is TextBlock { Name: "PART_InputGestureText" } shown)
                {
                    keys.Add(shown);
                    continue;
                }
                columns[Grid.GetColumn(part)] = Math.Max(columns.GetValueOrDefault(Grid.GetColumn(part)), part.DesiredSize.Width);
            }
        }
        if (double.IsInfinity(keysMost))
        {
            keysWhole = keys.Select(shown => shown.DesiredSize.Width).DefaultIfEmpty(0).Max();
        }
        double left = room - around - columns.Values.Sum() - title;
        double margin = keys.Select(shown => shown.Margin.Left + shown.Margin.Right).DefaultIfEmpty(0).Max();
        keysMost = keysWhole > 0 && left < keysWhole ? Math.Max(0, Math.Floor(left - margin)) : double.PositiveInfinity;
        foreach (TextBlock shown in keys)
        {
            shown.MaxWidth = keysMost;
        }
        return !double.IsInfinity(keysMost);
    }

    /// <summary>Whether an item's words hold a name (a file's, a branch's, a configuration's) rather than being Passenger's own alone.</summary>
    public static bool HoldsName(Control row) => row is MenuItem item && ShownWords.Of(item, HeaderedSelectingItemsControl.HeaderProperty) is not { IsFixed: true };
}
