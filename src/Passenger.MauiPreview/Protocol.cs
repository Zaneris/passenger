using Passenger.Core;

// What Passenger asks its MAUI previewer, one definition for both ends (the app compiles this file too); the rest of the
// wire, the answers and how a line is read, is every previewer's (PreviewWire).
namespace Passenger.MauiPreview;

/// <summary>A XAML file to draw (<see cref="PreviewRequest"/>), with the size of the screen it is drawn on in
/// device-independent units, the platform and idiom OnPlatform and OnIdiom read (as MAUI names them: Android, iOS,
/// MacCatalyst, WinUI; Phone, Tablet, Desktop), and the theme AppThemeBinding reads.</summary>
public sealed record MauiPreviewRequest : PreviewRequest
{
    public double Width { get; init; } = 390;

    public double Height { get; init; } = 844;

    public string Platform { get; init; } = MauiPreviewDevices.Android;

    public string Idiom { get; init; } = MauiPreviewDevices.Phone;

    /// <summary>Whether AppThemeBinding reads dark or light; null for the theme App.xaml asks for, else the system's.</summary>
    public bool? Dark { get; init; }

    public bool SystemDark { get; init; }

    /// <summary>The C# extension properties the file sets, which MAUI's runtime loader sets none of: the text sent leaves
    /// them out and the previewer sets each through its class.</summary>
    public IReadOnlyList<MauiPreviewExtension>? Extensions { get; init; }

    /// <summary>The project's own views the file includes, and those they include: each edited since the build drawn from
    /// its text as sent in place of the build's XAML, the rest drawn as built.</summary>
    public IReadOnlyList<MauiPreviewView>? Included { get; init; }
}

/// <summary>A view of the project's own a page includes (a ContentView of another file): its path, its text as the file's is
/// sent, the C# extension properties it sets (<see cref="MauiPreviewRequest.Extensions"/>), and whether its text differs
/// from what the build holds (open with unsaved changes, or saved since), which alone is drawn from its text; another's
/// text only places what it holds.</summary>
public sealed record MauiPreviewView(string Path, string Xaml, IReadOnlyList<MauiPreviewExtension>? Extensions, bool Edited);

/// <summary>A C# extension property set on the element made at a line, from its '&lt;' to its name's end (columns from 1, as
/// XML readers count the text sent): the static class declaring it, assembly-qualified, the type its extension block
/// extends, its name and the text of its value, which the property's type converts.</summary>
public sealed record MauiPreviewExtension(int Line, int From, int To, string Class, string Receiver, string Property, string Value);

/// <summary>The platforms and idioms a preview is drawn as, by the names MAUI's DevicePlatform and DeviceIdiom give them.</summary>
public static class MauiPreviewDevices
{
    public const string Android = "Android";
    public const string IOS = "iOS";
    public const string MacCatalyst = "MacCatalyst";
    public const string Windows = "WinUI";

    public const string Phone = "Phone";
    public const string Tablet = "Tablet";
    public const string Desktop = "Desktop";
}
