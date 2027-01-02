using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Passenger.App.Theme;
using Passenger.Core;

namespace Passenger.App;

/// <summary>A theme or code colour scheme the command line names: Passenger's own (<see cref="Theme"/> null) or another.</summary>
public sealed record NamedTheme(SourcedTheme? Theme);

/// <summary>Puts a theme and a code colour scheme in force for the process, each named by its source and name: Passenger's
/// own theme is Tokens.axaml (App.axaml's), under every other; another's tokens and icons, made from its file as kept
/// (<see cref="KeptThemes"/>, or the built-in source's), laid over it in the application's resources, then the scheme's over
/// either, so the last laid wins. One named but not kept yet is fetched from its source, Passenger's own drawn meanwhile and
/// said so (<see cref="Said"/>), and laid once kept; one that cannot be fetched is said, never dropped from the settings.
/// While the system asks for high contrast and the settings follow it (<see cref="InHighContrast"/>), the carried High
/// Contrast is laid in their place, with no code colour scheme, in the system's dark or light. Fluent's palette takes the
/// theme's accent. UI thread only.</summary>
public static class Themes
{
    private static readonly List<IResourceProvider> laid = [];
    private static readonly Dictionary<(bool Code, SourcedTheme Theme), Task> fetching = [];
    private static readonly Dictionary<(bool Code, SourcedTheme Theme), Words> unfetched = [];
    private static readonly Dictionary<(bool Code, SourcedTheme Theme), ThemeFile> read = [];
    private static Application? applying;
    private static bool applied;
    private static ThemeVariant chosenVariant = ThemeVariant.Default;
    private static ThemeShows shows;
    private static ContrastAsked contrast = ContrastAsked.None;
    private static bool followsContrast = true;
    private static StatePalette states;

    /// <summary>The theme in force, or wanted while it is fetched; null for Passenger's own.</summary>
    public static SourcedTheme? Look { get; private set; }

    /// <summary>The code's colours in force, or wanted while they are fetched; null for the theme's own.</summary>
    public static SourcedTheme? Scheme { get; private set; }

    /// <summary>What the window says of the themes: one being fetched, or one that could not be and why; null for nothing.</summary>
    public static Words? Said { get; private set; }

    /// <summary>Whether <see cref="Said"/> is a problem rather than work under way.</summary>
    public static bool SaidProblem { get; private set; }

    /// <summary>What the window says of the themes changed.</summary>
    public static event EventHandler? SaidChanged;

    /// <summary>The fonts the theme in force gives, which a font Settings names wins over.</summary>
    public static ThemeFonts Fonts { get; private set; } = ThemeFonts.None;

    /// <summary>The theme in force gave other fonts.</summary>
    public static event EventHandler? FontsChanged;

    /// <summary>The variants the theme in force shows in: one alone where it is a VS Code theme's, whatever the setting.</summary>
    public static ThemeShows Shows => shows;

    /// <summary>Puts the dark or light the setting chooses in force, unless the theme in force shows in one alone or the
    /// system's high contrast is in force, whose own dark or light stands where it says one.</summary>
    public static void UseVariant(Application app, ThemeVariant chosen)
    {
        chosenVariant = chosen;
        app.RequestedThemeVariant = InHighContrast
            ? contrast.Dark switch
            {
                true => ThemeVariant.Dark,
                false => ThemeVariant.Light,
                null => chosen,
            }
            : shows switch
            {
                ThemeShows.Dark => ThemeVariant.Dark,
                ThemeShows.Light => ThemeVariant.Light,
                _ => chosen,
            };
    }

    /// <summary>Whether the system is dark, whatever theme is in force here; null where the system doesn't say.</summary>
    public static bool? SystemDark => Application.Current?.PlatformSettings?.GetColorValues().ThemeVariant switch
    {
        Avalonia.Platform.PlatformThemeVariant.Dark => true,
        Avalonia.Platform.PlatformThemeVariant.Light => false,
        _ => null,
    };

    /// <summary>Whether High Contrast is laid in the chosen theme's place: the system asks for high contrast and the
    /// settings follow it.</summary>
    public static bool InHighContrast => contrast.High && followsContrast;

    /// <summary>What the system asks of contrast, put in force where it changes what is laid (<see cref="SystemContrast"/>).</summary>
    public static void UseContrast(Application app, ContrastAsked asked) => Contrast(app, asked, followsContrast);

    /// <summary>Whether the settings follow the system's high contrast, put in force where it changes what is laid.</summary>
    public static void FollowContrast(Application app, bool follows) => Contrast(app, contrast, follows);

    /// <summary>The colours of tests', changes' and signatures' states, laid over the theme and the scheme in force, and over
    /// every one laid after.</summary>
    public static void UseStates(Application app, StatePalette palette)
    {
        if (palette == states)
        {
            return;
        }
        states = palette;
        if (ReferenceEquals(app, applying))
        {
            LayWanted();
        }
    }

    private static void Contrast(Application app, ContrastAsked asked, bool follows)
    {
        bool was = InHighContrast;
        ContrastAsked before = contrast;
        contrast = asked;
        followsContrast = follows;
        if (InHighContrast == was && (!was || asked == before))
        {
            return;
        }
        // Laid even where no theme was put in force yet (Passenger's own, a window keeping no settings).
        applying ??= app;
        LayWanted();
        UseVariant(app, chosenVariant);
    }

    /// <summary>The default layout the theme chosen gives, or null for Passenger's own; while that theme is not there
    /// (<see cref="LaysChosen"/>), the one before it.</summary>
    public static ThemeLayout? Layout { get; private set; }

    /// <summary>Whether the theme chosen is there to be worn, rather than being fetched or refused, its colours Passenger's
    /// own meanwhile.</summary>
    public static bool LaysChosen => Look is null || read.ContainsKey((false, Look));

    /// <summary>The theme in force gave another default layout.</summary>
    public static event EventHandler? LayoutChanged;

    /// <summary>Runs <paramref name="changed"/> as the theme in force gives another layout or other fonts while <paramref
    /// name="shown"/> is in a window, and as it is put in one once it gave others meanwhile (a page of Settings not shown):
    /// what says a theme's default says the new one's.</summary>
    public static void FollowDefaults(Visual shown, Action changed)
    {
        (ThemeLayout? Layout, ThemeFonts Fonts) said = (Layout, Fonts);
        void Say(object? sender, EventArgs e)
        {
            if (!ReferenceEquals(said.Layout, Layout) || said.Fonts != Fonts)
            {
                said = (Layout, Fonts);
                changed();
            }
        }
        shown.AttachedToVisualTree += (_, _) =>
        {
            LayoutChanged += Say;
            FontsChanged += Say;
            Say(null, EventArgs.Empty);
        };
        shown.DetachedFromVisualTree += (_, _) =>
        {
            LayoutChanged -= Say;
            FontsChanged -= Say;
        };
    }

    /// <summary>Puts a theme and a scheme in force over those before, each fetched first where it is not kept.</summary>
    public static void Apply(Application app, SourcedTheme? look, SourcedTheme? scheme)
    {
        if (applied && look == Look && scheme == Scheme && ReferenceEquals(app, applying))
        {
            return;
        }
        applying = app;
        applied = true;
        Look = look;
        Scheme = scheme;
        LayWanted();
    }

    /// <summary>Lays the wanted theme and scheme again, as a refresh kept newer copies of them.</summary>
    public static void Reload()
    {
        read.Clear();
        unfetched.Clear();
        if (applied)
        {
            LayWanted();
        }
    }

    /// <summary>Lays a theme and a scheme as read, for a check of their tokens alone; the next <see cref="Apply"/> lays what
    /// it names again.</summary>
    public static void Wear(Application app, ThemeFile? theme, ThemeFile? scheme)
    {
        Lay(app, theme, scheme, _ => null, _ => null, theme, theme?.Layout);
        applied = false;
    }

    /// <summary>A theme or scheme as kept, read once; null where it is not kept here (fetched in its place) or is refused,
    /// with why in <see cref="unfetched"/>.</summary>
    private static ThemeFile? Kept(bool code, SourcedTheme theme)
    {
        if (read.TryGetValue((code, theme), out ThemeFile? known))
        {
            return known;
        }
        if (theme.From is not { } source)
        {
            unfetched[(code, theme)] = ThemeWords.ComesFromNowhere(theme.Name, theme.Source);
            return null;
        }
        byte[]? bytes = source == ThemeSource.BuiltIn ? BuiltInThemes.Bytes(code, theme.Name) : KeptThemes.Bytes(source, code, theme.Name);
        if (bytes is null)
        {
            return null;
        }
        string file = KeptThemes.PathOf(source, code, theme.Name);
        ThemeRead<ThemeFile> got = code ? ThemeFiles.ReadCodeColours(file, bytes, ThemeResources.Kinds) : ThemeFiles.ReadTheme(file, bytes, ThemeResources.Kinds);
        if (got.Read is not { } whole || whole.Name != theme.Name)
        {
            unfetched[(code, theme)] = got.Refused ?? ThemeWords.HoldsOther(file, got.Read?.Name ?? string.Empty, theme.Name);
            return null;
        }
        (ThemeFile? carried, Words? uncarried) = BuiltInThemes.Under(whole, code);
        if (carried is null)
        {
            unfetched[(code, theme)] = ThemeWords.ThemeRefused(theme.Name, uncarried ?? Words.Verbatim(string.Empty));
            return null;
        }
        whole = carried;
        if (whole.Base is { } wanted)
        {
            // A base not kept beside the theme is fetched in its place.
            if (VsCodeBases.Kept(source, code, theme.Name, wanted, out Words? why) is not { } under)
            {
                if (why is not null)
                {
                    unfetched[(code, theme)] = ThemeWords.BaseOfRefused(theme.Name, ExtensionThemeNamed(wanted), why);
                }
                return null;
            }
            whole = ThemeFiles.Over(code ? VsCodeColours.ToScheme(under) : VsCodeColours.ToTheme(under), whole);
        }
        // An icon theme not kept beside the theme is fetched in its place, as a base is.
        Func<string, byte[]?> beside = BesideOf(theme, whole);
        foreach (VsCodeBase icons in whole.IconThemes)
        {
            if (VsCodeIconSets.Kept(icons, beside, out Words? why) is null)
            {
                if (why is not null)
                {
                    unfetched[(code, theme)] = ThemeWords.IconThemeOfRefused(theme.Name, ExtensionThemeNamed(icons), why);
                }
                return null;
            }
        }
        read[(code, theme)] = whole;
        return whole;
    }

    /// <summary>A VS Code theme a theme names: its file beside it, else its label and its extension's id.</summary>
    private static Words ExtensionThemeNamed(VsCodeBase named) => named.File is { } file ? Words.Verbatim(file) : ThemeWords.LabelOfExtension(named.Theme ?? string.Empty, named.Id ?? string.Empty);

    /// <summary>What reads a file kept beside a theme's, by its path there, or null for none: the theme's own, else the carried
    /// theme's it is laid over, whose pictures and icons it takes.</summary>
    private static Func<string, byte[]?> BesideOf(SourcedTheme? shown, ThemeFile? theme)
    {
        Func<string, byte[]?> own = theme is null || shown is not { From: { } from } named ? _ => null
            : from == ThemeSource.BuiltIn ? file => BuiltInThemes.Beside(named.Name, file)
            : file => KeptThemes.Beside(from, false, named.Name, file);
        return theme?.BuiltInBase is { } under ? file => own(file) ?? BuiltInThemes.Beside(under, file) : own;
    }

    private static void LayWanted()
    {
        if (applying is not { } app)
        {
            return;
        }
        SourcedTheme? wanted = InHighContrast ? SourcedTheme.BuiltIn(ThemeSource.HighContrast) : Look;
        ThemeFile? theme = wanted is { } look ? Kept(false, look) ?? Fetched(false, look) : null;
        ThemeFile? scheme = !InHighContrast && Scheme is { } colours ? Kept(true, colours) ?? Fetched(true, colours) : null;
        Func<string, byte[]?> own = theme is null || wanted is not { From: { } source } shown ? _ => null
            : source == ThemeSource.BuiltIn ? image => BuiltInThemes.Image(false, shown.Name, image)
            : image => KeptThemes.Image(source, false, shown.Name, image);
        // A picture or icon the theme takes from the carried theme it is laid over is the base's own.
        Func<string, byte[]?> images = theme?.BuiltInBase is { } carried ? image => own(image) ?? BuiltInThemes.Image(false, carried, image) : own;
        // High contrast changes the colours alone: the chosen theme's layout and fonts stand.
        ThemeFile? arranged = InHighContrast ? Look is { } chosen ? Kept(false, chosen) ?? Fetched(false, chosen) : null : theme;
        Lay(app, theme, scheme, images, BesideOf(wanted, theme), arranged, LaysChosen ? arranged?.Layout : Layout);
        Say();
    }

    /// <summary>Starts fetching one not kept, unless under way or refused already; null, for Passenger's own meanwhile.</summary>
    private static ThemeFile? Fetched(bool code, SourcedTheme theme)
    {
        if (fetching.ContainsKey((code, theme)) || unfetched.ContainsKey((code, theme)))
        {
            return null;
        }
        Task fetch = FetchAsync(code, theme);
        if (!fetch.IsCompleted)
        {
            fetching[(code, theme)] = fetch;
        }
        IdeErrors.Observe(fetch);
        return null;
    }

    private static async Task FetchAsync(bool code, SourcedTheme theme)
    {
        IReadOnlyDictionary<string, ThemeTokenKind> kinds = ThemeResources.Kinds;
        ThemeSource source = theme.From!;
        Words? why;
        try
        {
            byte[]? kept = source == ThemeSource.BuiltIn ? BuiltInThemes.Bytes(code, theme.Name) : KeptThemes.Bytes(source, code, theme.Name);
            ThemeFile? file = kept is null ? null : (code ? ThemeFiles.ReadCodeColours(theme.Name, kept, kinds) : ThemeFiles.ReadTheme(theme.Name, kept, kinds)).Read;
            why = file?.Base is { Id: not null } || file?.IconThemes.Any(i => i.Id is not null) == true
                ? await Passenger.Core.BackgroundWork.Run(async () => await VsCodeBases.KeepAsync(source, code, theme.Name, file, CancellationToken.None)
                    ?? await VsCodeIconSets.KeepAsync(source, code, theme.Name, file, CancellationToken.None))
                : source.Kind is ThemeSourceKind.BuiltIn or ThemeSourceKind.Added or ThemeSourceKind.OpenVsx
                ? source.Kind == ThemeSourceKind.OpenVsx ? ThemeWords.NoLongerKeptChoose(theme.Name, Settings.SettingsDialog.PlaceOf(Settings.SettingsDialog.Appearance))
                    : ThemeWords.NoLongerKeptAdd(theme.Name, Settings.SettingsDialog.PlaceOf(Settings.SettingsDialog.Appearance))
                : await Passenger.Core.BackgroundWork.Run(() => FetchOnceAsync(source, code, theme.Name, kinds));
        }
        finally
        {
            fetching.Remove((code, theme));
        }
        // What came and still isn't what the theme names is said, and never fetched again by itself.
        if (why is null && Kept(code, theme) is null && !unfetched.ContainsKey((code, theme)))
        {
            why = ThemeWords.FetchedIsOther(theme.Name);
        }
        if (why is not null)
        {
            unfetched[(code, theme)] = why;
            IdeErrors.Write($"Themes: {why.English}");
        }
        if (theme == (code ? Scheme : Look))
        {
            LayWanted();
        }
    }

    /// <summary>A theme of a name fetched from its source and kept; why not where it cannot be. Off the UI thread.</summary>
    public static async Task<Words?> FetchOnceAsync(ThemeSource source, bool code, string name, IReadOnlyDictionary<string, ThemeTokenKind> kinds)
    {
        ThemeSource reached;
        try
        {
            reached = source.Reached;
        }
        catch (ThemeRefusedException error)
        {
            return error.Why;
        }
        ThemeHistory history = new(source);
        (ThemeRead<ThemeIndex>? index, Words? why) = await ThemeSourceReads.IndexAsync(source, reached, history, CancellationToken.None);
        if (index?.Read is not { } listed)
        {
            return ThemeWords.NotFetched(name, source.Shown, index?.Refused ?? why ?? Words.Verbatim(string.Empty));
        }
        // The file named as the theme is tried first, as a source's files usually are.
        IReadOnlyList<string> paths = code ? listed.CodeColours : listed.Themes;
        foreach (string path in paths.OrderBy(p => Path.GetFileNameWithoutExtension(p) == name ? 0 : 1))
        {
            ListedTheme file = await ThemeSourceReads.FileAsync(source, reached, path, code, kinds, history, CancellationToken.None);
            if (file.Read.Read is { } theme && theme.Name == name && file.Bytes is { } whole)
            {
                (Dictionary<string, byte[]> images, Words? unseen) = await ThemeSourceReads.ImagesAsync(file, reached, CancellationToken.None);
                return unseen ?? await VsCodeBases.KeepAsync(source, code, name, theme, CancellationToken.None) ?? await VsCodeIconSets.KeepAsync(source, code, name, theme, CancellationToken.None)
                    ?? KeptThemes.Keep(source, code, name, whole, images);
            }
        }
        return ThemeWords.SourceListsNoneWhole(source.Shown, code ? "scheme" : "theme", name);
    }

    private static void Say()
    {
        Words? said = null;
        bool problem = false;
        foreach ((bool code, SourcedTheme? theme) in ((bool, SourcedTheme?)[])[(false, Look), (true, Scheme)])
        {
            if (theme is null || read.ContainsKey((code, theme)))
            {
                continue;
            }
            string own = code ? "scheme" : "theme";
            if (unfetched.TryGetValue((code, theme), out Words? why))
            {
                said = ThemeWords.OwnShowsMeanwhile(why, own);
                problem = true;
            }
            else if (fetching.ContainsKey((code, theme)))
            {
                said ??= ThemeWords.OwnShowsWhileFetched(theme.Name, theme.From?.Shown ?? Words.Verbatim(theme.Source), own);
            }
        }
        if (said == Said && problem == SaidProblem)
        {
            return;
        }
        Said = said;
        SaidProblem = problem;
        SaidChanged?.Invoke(null, EventArgs.Empty);
    }

    /// <param name="arranged">The theme whose fonts stand: the one laid, or under high contrast the one chosen.</param>
    /// <param name="layout">The default layout that stands.</param>
    private static void Lay(Application app, ThemeFile? theme, ThemeFile? scheme, Func<string, byte[]?> images, Func<string, byte[]?> beside, ThemeFile? arranged, ThemeLayout? layout)
    {
        // Made before those in force go; the scheme after the theme, so it wins; the theme's icons with them.
        ResourceDictionary[] next = [.. ((ThemeFile?[])[theme, scheme]).OfType<ThemeFile>().Select(ThemeResources.Dictionary),
            .. ((ResourceDictionary?[])[theme is null ? null : ThemeIcons.Dictionary(theme, beside)]).OfType<ResourceDictionary>()];
        IList<IResourceProvider> merged = app.Resources.MergedDictionaries;
        foreach (IResourceProvider was in laid)
        {
            merged.Remove(was);
        }
        laid.Clear();
        foreach (ResourceDictionary tokens in next)
        {
            laid.Add(tokens);
            merged.Add(tokens);
        }
        if (states == StatePalette.ColourBlindSafe && StatesOver(app, theme) is { } palette)
        {
            laid.Add(palette);
            merged.Add(palette);
        }
        ResourceDictionary followed = Followed(app, theme);
        laid.Add(followed);
        merged.Add(followed);
        TakeAccentFromTokens(app);
        if ((theme?.Shows ?? ThemeShows.Both) != shows)
        {
            shows = theme?.Shows ?? ThemeShows.Both;
            UseVariant(app, chosenVariant);
        }
        // Depths cycle through as many brace colours as the theme and the scheme give, from three to six.
        Editor.BraceLevels.InForce = Editor.BraceLevels.Given(level =>
            ((ThemeFile?[])[theme, scheme]).Any(file => file is not null && ThemeFiles.Gives(file, string.Create(CultureInfo.InvariantCulture, $"Syntax.Brace{level}"))));
        ThemeLanguages.Use(theme, scheme);
        ThemeBackdrops.Use(theme, images);
        ThemeFonts fonts = arranged?.Fonts ?? ThemeFonts.None;
        if (fonts != Fonts)
        {
            Fonts = fonts;
            FontsChanged?.Invoke(null, EventArgs.Empty);
        }
        if (!ReferenceEquals(layout, Layout))
        {
            Layout = layout;
            LayoutChanged?.Invoke(null, EventArgs.Empty);
        }
    }

    /// <summary>The colours the theme gives none of that follow another (<see cref="ThemeFiles.Follows"/>), each as that one
    /// stands in the resources just laid, in dark and light.</summary>
    private static ResourceDictionary Followed(Application app, ThemeFile? theme)
    {
        ResourceDictionary followed = [];
        foreach (ThemeVariant variant in (ThemeVariant[])[ThemeVariant.Dark, ThemeVariant.Light])
        {
            ResourceDictionary held = [];
            foreach ((string token, string from) in ThemeFiles.Follows)
            {
                if ((theme is null || !ThemeFiles.Gives(theme, token))
                    && (held.TryGetValue(ThemeResources.KeyOf(from), out object? found) || app.TryGetResource(ThemeResources.KeyOf(from), variant, out found)))
                {
                    held[ThemeResources.KeyOf(token)] = found;
                }
            }
            followed.ThemeDictionaries[variant] = held;
        }
        return followed;
    }

    /// <summary>The colour-blind safe palette worked out from the grounds and words the theme and scheme just laid give, in
    /// dark and light; null where one is no plain colour, so the theme's own stand.</summary>
    private static ResourceDictionary? StatesOver(Application app, ThemeFile? theme)
    {
        bool high = theme?.Name == ThemeSource.HighContrast;
        Dictionary<string, TokenValue>[] variants = [[], []];
        ThemeVariant[] both = [ThemeVariant.Dark, ThemeVariant.Light];
        for (int i = 0; i < both.Length; i++)
        {
            if (ThemeResources.Colours(app, both[i], StateColours.Read) is not { } given)
            {
                return null;
            }
            foreach ((string token, uint colour) in StateColours.Tokens(given, high))
            {
                variants[i][token] = new ColourValue(colour, 1);
            }
        }
        return ThemeResources.Dictionary(new ThemeFile(nameof(StatePalette.ColourBlindSafe), string.Empty, new Dictionary<string, TokenValue>(), variants[0], variants[1]));
    }

    /// <summary>Fluent's own accented parts (a ticked box, a chosen radio button, a focused drop-down) in the theme's
    /// Passenger.Accent: Fluent takes the system's accent otherwise (the user's on macOS, #0078D4 headless).</summary>
    public static void TakeAccentFromTokens(Application app)
    {
        FluentTheme fluent = app.Styles.OfType<FluentTheme>().Single();
        foreach (ThemeVariant variant in (ThemeVariant[])[ThemeVariant.Dark, ThemeVariant.Light])
        {
            if (app.TryGetResource(TokenKeys.Accent, variant, out object? found) && found is ISolidColorBrush accent)
            {
                fluent.Palettes[variant] = new ColorPaletteResources { Accent = accent.Color };
            }
        }
    }
}
