using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Xml.Linq;
using Passenger.Core;

namespace Passenger.WpfPreview;

/// <summary>WPF's <c>ThemeMode</c>, the light or dark theme an application or a window asks for: looked up in the WPF the
/// previewer runs on, as .NET 8's has none.</summary>
internal static class ThemeModes
{
    public const string None = "None";
    public const string System = "System";
    private const string Property = "ThemeMode";

    private static readonly PropertyInfo? OfApplication = typeof(Application).GetProperty(Property);
    private static readonly PropertyInfo? OfWindow = typeof(Window).GetProperty(Property);

    /// <summary>The application's, which a dictionary of the theme among its resources says too.</summary>
    public static string InForce => OfApplication?.GetValue(Application.Current)?.ToString() ?? None;

    /// <summary>The theme a window asks for itself, which wins over the application's; none where it asks for none.</summary>
    public static string Of(Window window) => OfWindow?.GetValue(window)?.ToString() ?? None;

    /// <summary>The theme App.xaml's root asks for, as an attribute or an element of its own.</summary>
    public static string AskedBy(XElement root) =>
        root.Attribute(Property)?.Value ?? root.Elements().FirstOrDefault(e => e.Name.LocalName == $"{root.Name.LocalName}.{Property}")?.Value.Trim() ?? None;

    public static void Put(string mode)
    {
        if (OfApplication is not null)
        {
            OfApplication.SetValue(Application.Current, Activator.CreateInstance(OfApplication.PropertyType, mode));
        }
    }

    /// <summary>The theme a request is drawn in: the one the application asks for, light or dark in its place where the request
    /// chooses one; none for an application that asks for none.</summary>
    public static string Wanted(string asked, bool? dark) => asked == None || dark is null ? asked : dark.Value ? "Dark" : "Light";

    /// <summary>Whether a page's theme can be chosen, else why not (<see cref="PreviewThemes"/>).</summary>
    public static string Choice(object root, string asked) => OfApplication is null ? PreviewThemes.Missing
        : root is Window window && Of(window) != None ? PreviewThemes.Page
        : asked == None ? PreviewThemes.Unasked : PreviewThemes.Chosen;

    /// <summary>What the theme in force paints a window's ground and words with, which on Windows 11 it leaves to the system's
    /// material behind the window; null where none is in force.</summary>
    public static (Brush Ground, Brush Words)? Look(Window? window)
    {
        if (InForce == None && (window is null || Of(window) == None))
        {
            return null;
        }
        Brush Found(string key, Brush other) => (window is null ? Application.Current.TryFindResource(key) : window.TryFindResource(key)) as Brush ?? other;
        return (Found("WindowBackground", SystemColors.WindowBrush), Found("WindowForeground", SystemColors.WindowTextBrush));
    }
}
