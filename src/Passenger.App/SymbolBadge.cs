using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Passenger.App;

/// <summary>A code symbol's kind badge, made and shown one way wherever one marks a symbol (Go to Symbol and Structure,
/// the breadcrumbs, completion, Coverage, Code Metrics, the dependency map, Hierarchy, New Item's kinds): its kind's
/// letter on its kind's colour (<see cref="KindBadges"/>), the colour following the theme in force, a step before the
/// name, kept whole as the row narrows, and none on a row that stands for no symbol (a project, a total).</summary>
public sealed class SymbolBadge
{
    /// <summary>The room at the sides of an icon standing where other rows of its list have a badge, so the names of both
    /// begin at one place.</summary>
    public static readonly Thickness AsWide = new((Tags.KindSize - RowIcon.Size) / 2, 0, (Tags.KindSize - RowIcon.Size) / 2 + Gaps.Small, 0);

    private readonly TextBlock letter;
    private string? colour;

    private SymbolBadge(Border badge, TextBlock letter)
    {
        Badge = badge;
        this.letter = letter;
    }

    /// <summary>A row's badge, <paramref name="after"/> apart from the name after it, shown by <see cref="Show(BadgeKind?)"/>.</summary>
    public static SymbolBadge Of(double after = Gaps.Small)
    {
        Border badge = Tags.Kind(out TextBlock letter);
        badge.Margin = new Thickness(0, 0, after, 0);
        badge[DockPanel.DockProperty] = Dock.Left;
        ShrinkingRow.SetKeepsWidth(badge, true);
        return new SymbolBadge(badge, letter);
    }

    /// <summary>The badge, for its row to hold before the name.</summary>
    public Border Badge { get; }

    /// <summary>Shows a kind's badge, or none.</summary>
    public void Show(BadgeKind? kind) => Show(kind is { } shown ? KindBadges.Of(shown) : null);

    /// <summary>Shows a kind's letter on its colour's token as <see cref="KindBadges"/> gives them (a completion row's, read
    /// off the window's thread; a record's own letter), or none.</summary>
    public void Show((string Letter, string Brush)? marked)
    {
        Badge.IsVisible = marked is not null;
        if (marked is { } shown)
        {
            letter.Text = shown.Letter;
        }
        Badge.Resource(Border.BackgroundProperty, ref colour, marked?.Brush);
    }

    /// <summary>Shows a colour's own swatch where a kind's badge would stand, with no letter: a colour completion offers.</summary>
    public void ShowSwatch(IBrush swatch)
    {
        Badge.IsVisible = true;
        letter.Text = string.Empty;
        Badge.Resource(Border.BackgroundProperty, ref colour, null);
        Badge.Background = swatch;
    }
}
