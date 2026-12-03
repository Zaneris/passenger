using Avalonia;
using Avalonia.Controls;

namespace Passenger.App;

/// <summary>A code symbol's kind badge in a row of a list of code symbols (Coverage, Code Metrics, the dependency map,
/// Hierarchy), made and shown one way, as Structure's and Go to Symbol's rows show theirs: its kind's letter on its kind's
/// colour (<see cref="KindBadges"/>) a small step before the name, kept whole as the row narrows, and none on a row that
/// stands for no symbol (a project, a total).</summary>
public sealed class SymbolBadge
{
    private readonly TextBlock letter;
    private string? colour;

    private SymbolBadge(Border badge, TextBlock letter)
    {
        Badge = badge;
        this.letter = letter;
    }

    /// <summary>A row's badge, shown by <see cref="Show"/>.</summary>
    public static SymbolBadge Of()
    {
        Border badge = Tags.Kind(out TextBlock letter);
        badge.Margin = new Thickness(0, 0, Gaps.Small, 0);
        badge[DockPanel.DockProperty] = Dock.Left;
        ShrinkingRow.SetKeepsWidth(badge, true);
        return new SymbolBadge(badge, letter);
    }

    /// <summary>The badge, for its row to hold before the name.</summary>
    public Border Badge { get; }

    /// <summary>Shows a kind's badge, or none.</summary>
    public void Show(BadgeKind? kind)
    {
        Badge.IsVisible = kind is not null;
        string? brush = null;
        if (kind is { } shown)
        {
            (letter.Text, brush) = KindBadges.Of(shown);
        }
        Badge.Resource(Border.BackgroundProperty, ref colour, brush);
    }
}
