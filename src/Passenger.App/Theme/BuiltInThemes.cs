using Avalonia.Platform;
using Passenger.App.Theme;
using Passenger.Core;

namespace Passenger.App;

/// <summary>The themes and code colour schemes Passenger carries: a source like any other, its index and files under
/// Theme/BuiltIn carried as the app's resources and read through <see cref="ThemeFiles"/>, each file once. Passenger's own
/// theme is Tokens.axaml, under every other, so this lists only themes beside it. Called on any thread.</summary>
public static class BuiltInThemes
{
    private static readonly Uri Root = new("avares://Passenger/Theme/BuiltIn/");
    private static readonly Lazy<ThemeRead<ThemeIndex>> index = new(() => ThemeFiles.ReadIndex(ThemeFiles.IndexFile, Read(ThemeFiles.IndexFile)));

    /// <summary>The built-in source's index, as read.</summary>
    public static ThemeRead<ThemeIndex> Index => index.Value;

    /// <summary>The built-in source as a source read: every file it lists, its tokens read against <paramref name="kinds"/>, read
    /// once for a table of kinds and kept, as what the app carries never changes while it runs.</summary>
    public static SourceRead Listed(IReadOnlyDictionary<string, ThemeTokenKind> kinds)
    {
        if (Volatile.Read(ref listing) is { } kept && ReferenceEquals(kept.Kinds, kinds))
        {
            return kept.Read;
        }
        SourceRead read = Index.Read is not { } listed
            ? new SourceRead(ThemeSource.BuiltIn, Index.Refused, [], Index.Problems)
            : new SourceRead(ThemeSource.BuiltIn, null, [.. listed.Themes.Select(p => File(p, false, kinds)).Concat(listed.CodeColours.Select(p => File(p, true, kinds)))], Index.Problems);
        Volatile.Write(ref listing, new Listing(kinds, read));
        return read;
    }

    /// <summary>The source as last read, with the table of kinds it was read against.</summary>
    private sealed record Listing(IReadOnlyDictionary<string, ThemeTokenKind> Kinds, SourceRead Read);

    private static Listing? listing;

    /// <summary>The file of a built-in theme or scheme of a name, or null where none is carried.</summary>
    public static byte[]? Bytes(bool code, string name) =>
        Listed(ThemeResources.Kinds).Listed.FirstOrDefault(l => l.Code == code && l.Read.Read?.Name == name)?.Bytes;

    /// <summary>A theme or scheme laid over the carried theme it names as its base (<see cref="ThemeFile.BuiltInBase"/>), a
    /// scheme over that theme's code alone (<see cref="ThemeFiles.CodeOf"/>); the file as it is where it names none; why
    /// not where the base is not carried or does not read.</summary>
    public static (ThemeFile? Whole, Words? Why) Under(ThemeFile file, bool code)
    {
        if (file.BuiltInBase is not { } named)
        {
            return (file, null);
        }
        // A carried theme over another is carried whole, never round in a ring.
        if (named == file.Name || Listed(ThemeResources.Kinds).Listed.FirstOrDefault(l => !l.Code && l.Read.Read?.Name == named)?.Read.Read is not { } carried
            || carried.BuiltInBase is not null)
        {
            return (null, ThemeWords.BaseNotCarriedWhole(file.Name, named));
        }
        return (ThemeFiles.Over(code ? ThemeFiles.CodeOf(carried) : carried, file), null);
    }

    /// <summary>A picture a built-in theme names, beside its file among the app's resources, or null where none is carried
    /// or it is no picture a background may be.</summary>
    public static byte[]? Image(bool code, string name, string image)
    {
        if (Listed(ThemeResources.Kinds).Listed.FirstOrDefault(l => l.Code == code && l.Read.Read?.Name == name) is not { } listed)
        {
            return null;
        }
        Uri place = new(Root, ThemeImages.Beside(listed.Path, image));
        if (!AssetLoader.Exists(place))
        {
            return null;
        }
        byte[] bytes = Read(ThemeImages.Beside(listed.Path, image));
        return ThemeImages.WhyNot(image, bytes) is null ? bytes : null;
    }

    /// <summary>A file a built-in theme names beside its own among the app's resources (an icon's SVG), as it is, or null where
    /// none is carried.</summary>
    public static byte[]? Beside(string name, string file)
    {
        if (Listed(ThemeResources.Kinds).Listed.FirstOrDefault(l => !l.Code && l.Read.Read?.Name == name) is not { } listed
            || !AssetLoader.Exists(new Uri(Root, ThemeImages.Beside(listed.Path, file))))
        {
            return null;
        }
        return Read(ThemeImages.Beside(listed.Path, file));
    }

    private static ListedTheme File(string path, bool code, IReadOnlyDictionary<string, ThemeTokenKind> kinds)
    {
        byte[] bytes = Read(path);
        ThemeRead<ThemeFile> read = code ? ThemeFiles.ReadCodeColours(path, bytes, kinds) : ThemeFiles.ReadTheme(path, bytes, kinds);
        return new ListedTheme(ThemeSource.BuiltIn, path, code, read, read.Read is null ? null : bytes);
    }

    private static byte[] Read(string path)
    {
        using Stream stream = AssetLoader.Open(new Uri(Root, path));
        using MemoryStream bytes = new();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }
}
