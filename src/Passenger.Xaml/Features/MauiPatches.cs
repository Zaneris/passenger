namespace Passenger.Xaml.Features;

/// <summary>What MAUI's XAML Incremental Hot Reload brings an open page to of a change to its file, as MAUI's source
/// generator writes the patch: it sets no C# extension property on an element it keeps or makes, so only the page made
/// again by its InitializeComponent, which sets them, shows such a change.</summary>
public static class MauiPatches
{
    /// <summary>Whether MAUI's patch passes over part of a change: a C# extension property set, changed or taken out, on an
    /// element kept or one made, as the extension properties each text sets differ, each by its element's name and x:Name,
    /// its class and name, and what is written.</summary>
    public static bool PassesOver(XamlFile before, XamlFile now) => !Said(before).SequenceEqual(Said(now), StringComparer.Ordinal);

    private static List<string> Said(XamlFile file) =>
        [.. MauiPreviewText.ExtensionsSet(file).Select(s => $"{s.Element.Name} {XamlFile.NameAttribute(s.Element)?.Value} {s.Property.Owner.FullName}.{s.Property.Name} "
            + file.Text[s.Written.Start..s.Written.End]).Order(StringComparer.Ordinal)];
}
