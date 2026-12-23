using Avalonia;
using Avalonia.Controls;

namespace Passenger.App;

/// <summary>Search Everywhere's place in the title bar while the toolbar stands in a row: a field's width while the bar has
/// the room, then narrower, its words ending sooner, then its magnifier alone, all before a name or a button beside it gives
/// way.</summary>
public sealed class TitleSearch : Decorator, IGivesWayFirst
{
    /// <summary>The field's width where the bar has the room, a search's in any bar.</summary>
    private static readonly double Whole = SearchBox.InBar.Most;

    /// <summary>The least that says what the field is for; narrower, only its magnifier shows.</summary>
    private const double LeastWords = 100;

    /// <summary>The magnifier alone, a toolbar button's width.</summary>
    private const double Magnifier = 28;

    public double LeastWidth => Magnifier;

    /// <summary>The bar's empty room it gives way to keep, which moves the window.</summary>
    public double LeavesFree { get; set; }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = availableSize.Width >= Whole ? Whole : availableSize.Width >= LeastWords ? availableSize.Width : Magnifier;
        Child?.Measure(availableSize.WithWidth(width));
        return new Size(width, Child?.DesiredSize.Height ?? 0);
    }
}
