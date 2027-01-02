using Passenger.Core;

// What Passenger asks its WPF previewer, one definition for both ends (the app compiles this file too); the rest of the
// wire, the answers and how a line is read, is every previewer's (PreviewWire).
namespace Passenger.WpfPreview;

/// <summary>A XAML file to draw (<see cref="PreviewRequest"/>), with the pack URI it has in its project's assembly: what
/// relative URIs in it resolve against, as they would in the build; App.xaml comes with its own.</summary>
public sealed record WpfPreviewRequest : PreviewRequest
{
    public required string BaseUri { get; init; }

    /// <summary>The ThemeMode the application's own code sets; null for none.</summary>
    public CodeTheme? ApplicationTheme { get; init; }

    /// <summary>The one the page's own code sets, where the page is a window.</summary>
    public CodeTheme? PageTheme { get; init; }
}

/// <summary>A ThemeMode a class's code sets, which the previewer runs none of.</summary>
/// <param name="Mode">The one it sets; null where it sets several, or one its text doesn't tell.</param>
/// <param name="AfterXaml">Whether it is set once the class's XAML was read, so wins over what that asks for.</param>
public sealed record CodeTheme(string? Mode, bool AfterXaml);
