using System.Text.Json;
using System.Text.RegularExpressions;
using Passenger.App.Theme;
using Passenger.Core;

namespace Passenger.App;

/// <summary>Where a theme's background picture is drawn: one or more of the window's areas.</summary>
[Flags]
public enum BackgroundPlaces
{
    /// <summary>Nowhere.</summary>
    None = 0,

    /// <summary>Over each editor's text, fitted to it.</summary>
    Editor = 1,

    /// <summary>Over each tool window's page, fitted to it.</summary>
    ToolWindows = 2,

    /// <summary>Over the window's frame (the toolbar, the stripes, the editor tabs' strip and the status bar), fitted to the
    /// window, so its parts show one picture.</summary>
    Frame = 4,

    /// <summary>Over the Welcome screen, fitted to it.</summary>
    Welcome = 8,
}

/// <summary>How a background picture fills its area.</summary>
public enum BackgroundFit
{
    /// <summary>Scaled to cover the whole area, its overflow cut off.</summary>
    Cover,

    /// <summary>Scaled to fit inside the area whole.</summary>
    Contain,

    /// <summary>At its own size, repeated across the area from its aligned place.</summary>
    Tile,

    /// <summary>At its own size, once.</summary>
    Centre,
}

/// <summary>A theme's background picture for one variant: its file beside the theme's, how much of it shows (0 to
/// <see cref="ThemeFiles.MostOpacity"/>), a colour washed over it at a strength (0 none, 1 the colour alone), where it is
/// drawn, how it fits and where it is aligned (0 left or top, 0.5 the middle, 1 right or bottom).</summary>
public sealed record BackgroundValue(string Image, double Opacity, uint TintArgb, double TintStrength, BackgroundPlaces Places, BackgroundFit Fit,
    double AlignX, double AlignY);

/// <summary>The fonts a theme gives: the code's family and size and the window's family, each null where it gives none.</summary>
public sealed record ThemeFonts(string? CodeFamily, double? CodeSize, string? WindowFamily)
{
    /// <summary>No fonts of the theme's own.</summary>
    public static ThemeFonts None { get; } = new(null, null, null);
}

/// <summary>The code's tokens a theme or scheme gives one language: for both variants and for Dark or Light alone.</summary>
public sealed record LanguageColours(IReadOnlyDictionary<string, TokenValue> Both, IReadOnlyDictionary<string, TokenValue> Dark,
    IReadOnlyDictionary<string, TokenValue> Light);

/// <summary>A theme's members beyond its tokens: <c>fonts</c>, <c>background</c>, <c>languages</c>, <c>layout</c>, <c>icons</c>,
/// <c>iconTheme</c>, and its base, <c>vscode</c> or <c>base</c> (docs/themes.md).</summary>
public static partial class ThemeFiles
{
    /// <summary>The most of a background picture that shows: every glyph keeps at least the rest of its difference from its
    /// ground, whatever the picture holds, as the picture is drawn over both alike.</summary>
    public const double MostOpacity = 0.3;

    /// <summary>The most a background picture's file may hold.</summary>
    public const int MostImageBytes = 8 * 1024 * 1024;

    /// <summary>The most pixels a background picture may have along either side.</summary>
    public const int MostImageSide = 8192;

    /// <summary>The most pixels a background picture may have in all, so a small file never decodes into a huge bitmap.</summary>
    public const long MostImagePixels = 4096L * 4096;

    /// <summary>The smallest size of the code's font, in points.</summary>
    public const double LeastFontSize = 6;

    /// <summary>The largest size of the code's font, in points.</summary>
    public const double MostFontSize = 48;

    /// <summary>The most an icon's SVG may hold.</summary>
    public const int MostIconBytes = 256 * 1024;

    private const double OwnOpacity = 0.15;
    private const int LongestLanguage = 40;

    private static readonly string[] Beyond = ["fonts", "background", "languages", "layout", "icons", Member.IconTheme, Member.VsCode, Member.Base];
    private static readonly string[] PictureTypes = [".png", ".jpg", ".jpeg", ".webp"];
    private static readonly (string Word, BackgroundPlaces Place)[] PlaceWords =
        [("editor", BackgroundPlaces.Editor), ("toolWindows", BackgroundPlaces.ToolWindows), ("frame", BackgroundPlaces.Frame), ("welcome", BackgroundPlaces.Welcome)];
    private static readonly (string Word, BackgroundFit Fit)[] FitWords =
        [("cover", BackgroundFit.Cover), ("contain", BackgroundFit.Contain), ("tile", BackgroundFit.Tile), ("centre", BackgroundFit.Centre)];

    /// <summary>The keys of the icons a theme may give in Passenger's place, as the App's icon sets name them; a key outside
    /// them is passed over and named. Empty, any key shaped as one (<c>Icon.Run</c>, <c>FileIcon.CSharp</c>) is taken.</summary>
    public static IReadOnlySet<string> IconNames { get; set; } = new HashSet<string>(StringComparer.Ordinal);

    /// <summary>The language ids a theme may give the code's colours for, as the App's languages name them; a language
    /// outside them is passed over and named. Empty, any id is taken.</summary>
    public static IReadOnlySet<string> LanguageIds { get; set; } = new HashSet<string>(StringComparer.Ordinal);

    private static ThemeFonts Fonts(Words file, JsonElement? fonts, List<Words> problems)
    {
        if (fonts is null)
        {
            return ThemeFonts.None;
        }
        if (fonts.Value.ValueKind != JsonValueKind.Object)
        {
            throw new ThemeRefusedException(ThemeWords.FontsNoObject(ThemeJson.Shown(fonts.Value)));
        }
        PassOver(file, fonts.Value, ["code", "window"], Words.Verbatim("fonts"), problems);
        JsonElement? code = Holder(fonts.Value, "code", ThemeWords.FontsCode);
        JsonElement? window = Holder(fonts.Value, "window", ThemeWords.FontsWindow);
        PassOver(file, code ?? default, ["family", "size"], ThemeWords.FontsCode, problems);
        PassOver(file, window ?? default, ["family"], ThemeWords.FontsWindow, problems);
        double? size = null;
        if (JsonMembers.Value(code, "size") is { } given)
        {
            size = Number(given, LeastFontSize, MostFontSize)
                ?? throw new ThemeRefusedException(ThemeWords.FontSizeOutside(ThemeJson.Shown(given), Written(LeastFontSize), Written(MostFontSize)));
        }
        return new ThemeFonts(Family(code, "code"), size, Family(window, "window"));

        static string? Family(JsonElement? holder, string what) =>
            holder is { } held && JsonMembers.Value(held, "family") is not null ? OneLine(held, "family", LongestName, needed: true) : null;
    }

    private static (BackgroundValue? Dark, BackgroundValue? Light) Background(Words file, JsonElement? background, List<Words> problems)
    {
        if (background is null)
        {
            return (null, null);
        }
        if (background.Value.ValueKind != JsonValueKind.Object)
        {
            throw new ThemeRefusedException(ThemeWords.BackgroundNoObject(ThemeJson.Shown(background.Value)));
        }
        string[] members = ["image", "opacity", "tint", "places", "fit", "align"];
        PassOver(file, background.Value, [.. members, "dark", "light"], Words.Verbatim("background"), problems);
        BackgroundValue? Variant(string name)
        {
            JsonElement? own = JsonMembers.Value(background.Value, name);
            if (own is { ValueKind: JsonValueKind.String } none && none.GetString() == "none")
            {
                return null;
            }
            if (own is { } given && given.ValueKind != JsonValueKind.Object)
            {
                throw new ThemeRefusedException(ThemeWords.BackgroundVariantNoObject(name, ThemeJson.Shown(given)));
            }
            PassOver(file, own ?? default, members, ThemeWords.BackgroundOf(name), problems);
            JsonElement? Of(string member) => JsonMembers.Value(own, member) ?? JsonMembers.Value(background.Value, member);
            return Picture(file, name, Of, problems);
        }
        BackgroundValue? dark = Variant("dark");
        BackgroundValue? light = Variant("light");
        if (dark is null && light is null && JsonMembers.Value(background.Value, "image") is null)
        {
            throw new ThemeRefusedException(ThemeWords.BackgroundNoImage);
        }
        return (dark, light);
    }

    private static BackgroundValue? Picture(Words file, string variant, Func<string, JsonElement?> of, List<Words> problems)
    {
        if (of("image") is not { } image)
        {
            return null;
        }
        if (image.ValueKind != JsonValueKind.String || !Inside(image.GetString()!, PictureTypes))
        {
            throw new ThemeRefusedException(ThemeWords.BackgroundImageOutside(variant, ThemeJson.Shown(image)));
        }
        double opacity = OwnOpacity;
        if (of("opacity") is { } shown)
        {
            opacity = Number(shown, 0, MostOpacity)
                ?? throw new ThemeRefusedException(ThemeWords.BackgroundOpacityOutside(variant, ThemeJson.Shown(shown), Written(MostOpacity)));
        }
        (uint tint, double strength) = (0, 0);
        if (of("tint") is { } washed)
        {
            PassOver(file, washed, ["colour", "strength"], ThemeWords.BackgroundTint, problems);
            if (washed.ValueKind != JsonValueKind.Object || JsonMembers.Text(washed, "colour") is not { } colour || Hex(colour) is not { } argb
                || (JsonMembers.Value(washed, "strength") is not { } given ? 0.5 : Number(given, 0, 1)) is not { } how)
            {
                throw new ThemeRefusedException(ThemeWords.BackgroundTintOther(variant, ThemeJson.Shown(washed)));
            }
            (tint, strength) = (argb, how);
        }
        BackgroundPlaces places = BackgroundPlaces.Editor;
        if (of("places") is { } where)
        {
            places = BackgroundPlaces.None;
            if (where.ValueKind != JsonValueKind.Array || where.GetArrayLength() == 0)
            {
                throw new ThemeRefusedException(ThemeWords.BackgroundPlacesNoList(variant, ThemeJson.Shown(where), Listed(PlaceWords.Select(p => p.Word))));
            }
            foreach (JsonElement item in where.EnumerateArray())
            {
                int found = item.ValueKind == JsonValueKind.String ? Array.FindIndex(PlaceWords, p => p.Word == item.GetString()) : -1;
                if (found < 0)
                {
                    throw new ThemeRefusedException(ThemeWords.BackgroundPlaceUnknown(ThemeJson.Shown(item), variant, Listed(PlaceWords.Select(p => p.Word))));
                }
                places |= PlaceWords[found].Place;
            }
        }
        BackgroundFit fit = BackgroundFit.Cover;
        if (of("fit") is { } fills)
        {
            int found = fills.ValueKind == JsonValueKind.String ? Array.FindIndex(FitWords, f => f.Word == fills.GetString()) : -1;
            fit = found >= 0 ? FitWords[found].Fit
                : throw new ThemeRefusedException(ThemeWords.BackgroundFitUnknown(variant, ThemeJson.Shown(fills), Listed(FitWords.Select(f => f.Word))));
        }
        (double x, double y) = (0.5, 0.5);
        if (of("align") is { } align)
        {
            (x, y) = Aligned(align.ValueKind == JsonValueKind.String ? align.GetString()! : null)
                ?? throw new ThemeRefusedException(ThemeWords.BackgroundAlignUnknown(variant, ThemeJson.Shown(align)));
        }
        return new BackgroundValue(image.GetString()!, opacity, tint, strength, places, fit, x, y);
    }

    /// <summary>Where words such as <c>bottom right</c> align a picture: each axis given at most once, the middle where not.</summary>
    private static (double X, double Y)? Aligned(string? words)
    {
        if (words is null)
        {
            return null;
        }
        double? x = null;
        double? y = null;
        string[] parts = words.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length is 0 or > 2)
        {
            return null;
        }
        foreach (string part in parts)
        {
            switch (part)
            {
                case "left" when x is null: x = 0; break;
                case "right" when x is null: x = 1; break;
                case "top" when y is null: y = 0; break;
                case "bottom" when y is null: y = 1; break;
                case "centre" when parts.Length == 1: return (0.5, 0.5);
                default: return null;
            }
        }
        return (x ?? 0.5, y ?? 0.5);
    }

    /// <summary>The icons a theme gives in Passenger's place under Dark and under Light, each key's SVG beside the theme's
    /// file, the same under both or <c>{"dark": …, "light": …}</c>, either of which may be left out.</summary>
    private static (Dictionary<string, string>? Dark, Dictionary<string, string>? Light) Icons(Words file, JsonElement? icons, List<Words> problems)
    {
        if (icons is null)
        {
            return (null, null);
        }
        if (icons.Value.ValueKind != JsonValueKind.Object || icons.Value.EnumerateObject().Count() > MostEntries)
        {
            throw new ThemeRefusedException(ThemeWords.IconsNoObject(ThemeJson.Shown(icons.Value), MostEntries));
        }
        Dictionary<string, string> dark = new(StringComparer.Ordinal);
        Dictionary<string, string> light = new(StringComparer.Ordinal);
        foreach (JsonProperty icon in icons.Value.EnumerateObject())
        {
            if (!(IconNames.Count == 0 ? IconKey().IsMatch(icon.Name) : IconNames.Contains(icon.Name)))
            {
                problems.Add(ThemeWords.IconPassedOver(file, icon.Name));
                continue;
            }
            if (icon.Value.ValueKind == JsonValueKind.Object)
            {
                PassOver(file, icon.Value, ["dark", "light"], ThemeWords.IconsOf(icon.Name), problems);
                foreach ((string variant, Dictionary<string, string> into) in ((string, Dictionary<string, string>)[])[("dark", dark), ("light", light)])
                {
                    if (JsonMembers.Value(icon.Value, variant) is { } given)
                    {
                        into[icon.Name] = Svg(ThemeWords.IconsOfUnder(icon.Name, variant), given);
                    }
                }
                continue;
            }
            dark[icon.Name] = light[icon.Name] = Svg(ThemeWords.IconsOf(icon.Name), icon.Value);
        }
        return (dark, light);

        static string Svg(Words where, JsonElement value) =>
            value.ValueKind == JsonValueKind.String && Inside(value.GetString()!, [".svg"]) ? value.GetString()!
            : throw new ThemeRefusedException(ThemeWords.IconOutside(where, ThemeJson.Shown(value)));
    }

    private static Dictionary<string, LanguageColours> Languages(Words file, JsonElement? languages, IReadOnlyDictionary<string, ThemeTokenKind> tokens, bool plain,
        List<Words> problems)
    {
        Dictionary<string, LanguageColours> read = new(StringComparer.Ordinal);
        if (languages is null)
        {
            return read;
        }
        if (languages.Value.ValueKind != JsonValueKind.Object)
        {
            throw new ThemeRefusedException(ThemeWords.LanguagesNoObject(ThemeJson.Shown(languages.Value)));
        }
        foreach (JsonProperty language in languages.Value.EnumerateObject())
        {
            if (language.Name.Length > LongestLanguage || language.Name.Any(char.IsControl) || (LanguageIds.Count > 0 && !LanguageIds.Contains(language.Name)))
            {
                problems.Add(ThemeWords.LanguagePassedOver(file, language.Name));
                continue;
            }
            if (language.Value.ValueKind != JsonValueKind.Object)
            {
                throw new ThemeRefusedException(ThemeWords.LanguageNoObject(language.Name, ThemeJson.Shown(language.Value)));
            }
            PassOver(file, language.Value, Sections, ThemeWords.LanguagesOf(language.Name), problems);
            Dictionary<string, TokenValue>[] sections = TokenSections(file, language.Value, tokens, code: true, language.Name, plain, problems);
            read[language.Name] = new LanguageColours(sections[0], sections[1], sections[2]);
        }
        return read;
    }

    /// <summary>The theme Passenger carries a file names as its <c>base</c>, or null where it names none or Passenger's own,
    /// which is under every theme; refused where it names another or a VS Code theme too.</summary>
    private static string? BuiltInBase(JsonElement root)
    {
        if (JsonMembers.Value(root, Member.Base) is not { } named)
        {
            return null;
        }
        string[] carried = [ThemeSource.Own, .. ThemeSource.Carried];
        string? name = named.ValueKind == JsonValueKind.String ? named.GetString() : null;
        if (name is null || !carried.Contains(name, StringComparer.Ordinal))
        {
            throw new ThemeRefusedException(name is not null && ThemeSource.FormerlyCarried.Contains(name, StringComparer.Ordinal)
                ? ThemeWords.BaseNoLongerCarried(ThemeJson.Shown(named), name, Listed(carried)) : ThemeWords.BaseNotCarried(ThemeJson.Shown(named), Listed(carried)));
        }
        if (JsonMembers.Value(root, Member.VsCode) is not null)
        {
            throw new ThemeRefusedException(ThemeWords.TwoBases);
        }
        return name == ThemeSource.Own ? null : name;
    }

    private static VsCodeBase? Base(Words file, JsonElement? named, List<Words> problems) =>
        Extension(file, named, Member.VsCode, ThemeWords.VsCodeThemeJson, problems);

    /// <summary>The VS Code file icon theme a theme draws its files and folders with under Dark and under Light: one for both,
    /// or <c>{"dark": …, "light": …}</c>, either of which may be left out.</summary>
    private static (VsCodeBase? Dark, VsCodeBase? Light) IconTheme(Words file, JsonElement? named, List<Words> problems)
    {
        if (named is { ValueKind: JsonValueKind.Object } given && (JsonMembers.Value(given, "dark") is not null || JsonMembers.Value(given, "light") is not null))
        {
            PassOver(file, given, ["dark", "light"], Words.Verbatim(Member.IconTheme), problems);
            return (IconThemeOf("dark"), IconThemeOf("light"));
        }
        VsCodeBase? both = IconThemeOf(null);
        return (both, both);

        VsCodeBase? IconThemeOf(string? variant) =>
            Extension(file, variant is null ? named : JsonMembers.Value(named!.Value, variant), variant is null ? Words.Verbatim(Member.IconTheme) : ThemeWords.IconThemeOf(Member.IconTheme, variant),
                ThemeWords.VsCodeIconThemeJson, problems);
    }

    /// <summary>A VS Code extension's theme a theme names under <paramref name="member"/>: by its extension's Open VSX id, its
    /// label (an icon theme's id too) and the version pinned, or by its JSON's file beside the theme's.</summary>
    private static VsCodeBase? Extension(Words file, JsonElement? named, Words member, Words json, List<Words> problems)
    {
        if (named is null)
        {
            return null;
        }
        if (named.Value.ValueKind != JsonValueKind.Object)
        {
            throw new ThemeRefusedException(ThemeWords.ExtensionNoObject(member, ThemeJson.Shown(named.Value), json));
        }
        PassOver(file, named.Value, [Member.Id, Member.Theme, Member.Version, Member.File], member, problems);
        if (JsonMembers.Value(named.Value, Member.File) is { } beside)
        {
            if (beside.ValueKind != JsonValueKind.String || !Inside(beside.GetString()!, [".json"]) || JsonMembers.Value(named.Value, Member.Id) is not null)
            {
                throw new ThemeRefusedException(ThemeWords.ExtensionFileOutside(member, ThemeJson.Shown(beside), json));
            }
            return new VsCodeBase(null, null, null, beside.GetString());
        }
        string id = OneLine(named.Value, Member.Id, LongestName * 4, needed: true);
        if (!ExtensionId().IsMatch(id))
        {
            throw new ThemeRefusedException(ThemeWords.ExtensionIdOther(member, id));
        }
        string theme = OneLine(named.Value, Member.Theme, LongestName * 2, needed: true);
        string? version = JsonMembers.Value(named.Value, Member.Version) is null ? null : OneLine(named.Value, Member.Version, LongestName, needed: true);
        if (version is not null && !IsVersion(version))
        {
            throw new ThemeRefusedException(ThemeWords.ExtensionVersionOther(member, version));
        }
        return new VsCodeBase(id, theme, version);
    }

    /// <summary>A theme laid over a VS Code theme and giving nothing of its own, written as <see cref="Base"/> reads it: format
    /// 1, its name (one <see cref="NameOf"/> made), and its base by its extension's id, its label and the version pinned where
    /// there is one, or by its file beside the theme's.</summary>
    public static byte[] Wrapping(string name, VsCodeBase based)
    {
        using MemoryStream written = new();
        using (Utf8JsonWriter json = new(written, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteNumber(Member.Format, Format);
            json.WriteString(Member.Name, name);
            json.WriteStartObject(Member.VsCode);
            if (based.File is { } file)
            {
                json.WriteString(Member.File, file);
            }
            else
            {
                json.WriteString(Member.Id, based.Id);
                json.WriteString(Member.Theme, based.Theme);
                if (based.Version is { } version)
                {
                    json.WriteString(Member.Version, version);
                }
            }
            json.WriteEndObject();
            json.WriteEndObject();
        }
        return written.ToArray();
    }

    /// <summary>A theme's name of some words and what follows them (<c>" (Extension)"</c>), as a theme file holds one: on one
    /// line, the words cut short with "…" where both are longer than its longest name, what follows kept whole where the
    /// words keep half of it, so a name with something after it is never the words' own.</summary>
    public static string NameOf(string words, string after = "")
    {
        if (words.Any(char.IsControl) || after.Any(char.IsControl))
        {
            return NameOf(OneLine(words), OneLine(after));
        }
        if (words.Length + after.Length <= LongestName)
        {
            return words + after;
        }
        string name = string.Concat(Cut(words, Math.Max(LongestName / 2, LongestName - 1 - after.Length)), after);
        return name.Length <= LongestName ? name : Cut(name, LongestName - 1);

        static string OneLine(string text) => new([.. text.Select(c => char.IsControl(c) ? ' ' : c)]);

        // Never half of a character written as two.
        static string Cut(string text, int kept) =>
            text.Length <= kept ? text : string.Concat(text.AsSpan(0, char.IsHighSurrogate(text[kept - 1]) ? kept - 1 : kept), "…");
    }

    /// <summary>Whether words are an extension's version as a theme pins it, as 2.25.1, never a name of one (latest).</summary>
    public static bool IsVersion(string words) => VersionWords().IsMatch(words);

    /// <summary>The members a theme over a VS Code theme gives, as <see cref="Wrapping"/> writes them and its read takes them.</summary>
    private static class Member
    {
        public const string Format = "format";
        public const string Name = "name";
        public const string VsCode = "vscode";
        public const string Id = "id";
        public const string Theme = "theme";
        public const string Version = "version";
        public const string File = "file";
        public const string Base = "base";
        public const string IconTheme = "iconTheme";
        public const string Descriptions = "descriptions";
    }

    /// <summary>Whether a file gives a token, for both variants or either.</summary>
    public static bool Gives(ThemeFile file, string token) => file.Both.ContainsKey(token) || file.Dark.ContainsKey(token) || file.Light.ContainsKey(token);

    /// <summary>A theme laid over another, as over its base: the one under giving every token the one over leaves out, and
    /// its fonts, pictures, layout, languages' tokens and icons where the one over gives none; the one over its name, words
    /// and what it gives; a token the one over gives one variant alone keeps the one under's value for the other. One that
    /// gives a frame of its own and none of the colours that follow others has those in its own colours too.</summary>
    public static ThemeFile Over(ThemeFile under, ThemeFile over)
    {
        if (Gives(over, "Frame") && !Follows.Any(f => Gives(over, f.Token)))
        {
            under = under with { Both = Followed(under.Both), Dark = Followed(under.Dark), Light = Followed(under.Light) };
        }
        (Dictionary<string, TokenValue> both, Dictionary<string, TokenValue> dark, Dictionary<string, TokenValue> light) =
            Laid(under.Both, under.Dark, under.Light, over.Both, over.Dark, over.Light);
        Dictionary<string, LanguageColours> languages = new(under.Languages, StringComparer.Ordinal);
        foreach ((string language, LanguageColours given) in over.Languages)
        {
            (Dictionary<string, TokenValue> Both, Dictionary<string, TokenValue> Dark, Dictionary<string, TokenValue> Light) laid = languages.TryGetValue(language, out LanguageColours? beneath)
                ? Laid(beneath.Both, beneath.Dark, beneath.Light, given.Both, given.Dark, given.Light)
                : (new(given.Both, StringComparer.Ordinal), new(given.Dark, StringComparer.Ordinal), new(given.Light, StringComparer.Ordinal));
            languages[language] = new LanguageColours(laid.Both, laid.Dark, laid.Light);
        }
        bool pictured = over.DarkBackground is not null || over.LightBackground is not null;
        return over with
        {
            Both = both,
            Dark = dark,
            Light = light,
            Shows = under.Shows,
            Fonts = new ThemeFonts(over.Fonts.CodeFamily ?? under.Fonts.CodeFamily, over.Fonts.CodeSize ?? under.Fonts.CodeSize, over.Fonts.WindowFamily ?? under.Fonts.WindowFamily),
            DarkBackground = pictured ? over.DarkBackground : under.DarkBackground,
            LightBackground = pictured ? over.LightBackground : under.LightBackground,
            Languages = languages,
            Layout = over.Layout ?? under.Layout,
            DarkIcons = Merged(under.DarkIcons, over.DarkIcons),
            LightIcons = Merged(under.LightIcons, over.LightIcons),
            DarkIconTheme = over.DarkIconTheme ?? under.DarkIconTheme,
            LightIconTheme = over.LightIconTheme ?? under.LightIconTheme,
        };

        static Dictionary<string, TokenValue> Followed(IReadOnlyDictionary<string, TokenValue> tokens) =>
            tokens.Where(t => !Follows.Any(f => f.Token == t.Key)).ToDictionary(t => t.Key, t => t.Value, StringComparer.Ordinal);

        static Dictionary<string, string> Merged(IReadOnlyDictionary<string, string> beneath, IReadOnlyDictionary<string, string> given)
        {
            Dictionary<string, string> icons = new(beneath, StringComparer.Ordinal);
            foreach ((string key, string path) in given)
            {
                icons[key] = path;
            }
            return icons;
        }
    }

    /// <summary>Tokens for both variants, Dark and Light, laid over others: a value for both variants the one over gives
    /// takes either variant's under it away, and one variant's moves a value for both under it to the other variant.</summary>
    private static (Dictionary<string, TokenValue> Both, Dictionary<string, TokenValue> Dark, Dictionary<string, TokenValue> Light) Laid(
        IReadOnlyDictionary<string, TokenValue> underBoth, IReadOnlyDictionary<string, TokenValue> underDark, IReadOnlyDictionary<string, TokenValue> underLight,
        IReadOnlyDictionary<string, TokenValue> overBoth, IReadOnlyDictionary<string, TokenValue> overDark, IReadOnlyDictionary<string, TokenValue> overLight)
    {
        Dictionary<string, TokenValue> both = new(underBoth, StringComparer.Ordinal);
        Dictionary<string, TokenValue> dark = new(underDark, StringComparer.Ordinal);
        Dictionary<string, TokenValue> light = new(underLight, StringComparer.Ordinal);
        foreach ((string token, TokenValue value) in overBoth)
        {
            both[token] = value;
            dark.Remove(token);
            light.Remove(token);
        }
        foreach ((Dictionary<string, TokenValue> variant, Dictionary<string, TokenValue> other, IReadOnlyDictionary<string, TokenValue> given) in
            ((Dictionary<string, TokenValue>, Dictionary<string, TokenValue>, IReadOnlyDictionary<string, TokenValue>)[])[(dark, light, overDark), (light, dark, overLight)])
        {
            foreach ((string token, TokenValue value) in given)
            {
                // A value for both variants would win over one variant's, so the one under's moves to the other's.
                if (both.Remove(token, out TokenValue? beneath))
                {
                    other.TryAdd(token, beneath);
                }
                variant[token] = value;
            }
        }
        return (both, dark, light);
    }

    /// <summary>The code's colours of a theme as a code colour scheme: its <c>Editor.*</c>, <c>Syntax.*</c>, <c>SyntaxStyle.*</c>
    /// and <c>Diff.*</c> tokens and its languages', nothing else of it.</summary>
    public static ThemeFile CodeOf(ThemeFile theme)
    {
        static Dictionary<string, TokenValue> Code(IReadOnlyDictionary<string, TokenValue> tokens) =>
            new(tokens.Where(t => IsCode(t.Key)), StringComparer.Ordinal);
        return new ThemeFile(theme.Name, theme.Description, Code(theme.Both), Code(theme.Dark), Code(theme.Light)) { Languages = theme.Languages, Descriptions = theme.Descriptions };
    }

    private static JsonElement? Holder(JsonElement root, string member, Words where)
    {
        JsonElement? value = JsonMembers.Value(root, member);
        if (value is { } given && given.ValueKind != JsonValueKind.Object)
        {
            throw new ThemeRefusedException(ThemeWords.MemberNoObject(where, ThemeJson.Shown(given), member));
        }
        return value;
    }

    /// <summary>Whether a path stays inside its source: its folders joined by /, no . or .., and one of the types given.</summary>
    private static bool Inside(string path, string[] types) =>
        path.Length <= 260 && types.Any(t => path.EndsWith(t, StringComparison.OrdinalIgnoreCase)) && path.IndexOfAny(['\\', ':']) < 0 && !path.Any(char.IsControl)
        && path.Split('/').All(name => name.Length > 0 && name is not ("." or ".."));

    // An extension's Open VSX id, publisher.name, each of letters, digits, '-' and '_'.
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9_-]*\.[A-Za-z0-9][A-Za-z0-9_-]*$")]
    private static partial Regex ExtensionId();

    [GeneratedRegex(@"^[0-9][0-9A-Za-z.+-]{0,63}$")]
    private static partial Regex VersionWords();

    // An icon's key as Passenger's icon sets name it.
    [GeneratedRegex(@"^(?:Icon|FileIcon)\.[A-Za-z0-9]{1,64}$")]
    private static partial Regex IconKey();

    private static Words Listed(IEnumerable<string> words) => Plural.Either([.. words.Select(w => Words.Verbatim($"\"{w}\""))]);
}
