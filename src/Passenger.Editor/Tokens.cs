using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace Passenger;

/// <summary>A token's brush (<see cref="TokenKeys"/>) as the theme a control, or the app, shows gives it, for code that draws
/// for itself where a binding cannot reach: read as it draws, and drawn again as the theme in force changes
/// (<see cref="Follow"/>), never read once and kept. A property takes a token by a binding to its resource, which follows
/// the theme by itself. UiRulesTests refuses a read whose control follows no change.</summary>
public static class Tokens
{
    /// <summary>The token's brush in <paramref name="host"/>'s theme, or Transparent where the theme gives none.</summary>
    public static IBrush Brush(IResourceHost host, string key) => Find(host, key) ?? Brushes.Transparent;

    /// <summary>The token's brush in <paramref name="host"/>'s theme, or null where the theme gives none.</summary>
    public static IBrush? Find(IResourceHost host, string key) =>
        host.TryFindResource(key, (host as IThemeVariantHost)?.ActualThemeVariant, out object? found) ? found as IBrush : null;

    /// <summary>Runs <paramref name="changed"/> as the theme in force changes what <paramref name="element"/>'s tokens give:
    /// its dark or light, or the resources laid over the app's (a theme, a code colour scheme, a palette), so what it drew
    /// or kept of them is drawn or read again.</summary>
    public static void Follow(StyledElement element, Action changed)
    {
        element.ActualThemeVariantChanged += (_, _) => changed();
        element.ResourcesChanged += (_, _) => changed();
    }
}
